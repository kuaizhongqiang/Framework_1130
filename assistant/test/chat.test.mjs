import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { parseSse } from '../src/sse.mjs';

async function startApp({ model } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-chat-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  const app = createAssistantServer({
    config,
    sessionsDir: join(root, 'sessions'),
    model: model ?? createFakeModel({ chunks: 3 }),
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  return {
    app,
    url,
    async close() {
      await app.close();
      rmSync(root, { recursive: true, force: true });
    },
  };
}

const postJson = (url, path, body) =>
  fetch(`${url}${path}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });

test('chat streams turn.start -> delta -> usage -> message.done and persists the session', async () => {
  const harness = await startApp();
  try {
    const created = await (await fetch(`${harness.url}/v1/session`, { method: 'POST' })).json();
    assert.match(created.sessionId, /^s-[a-z0-9]+-[0-9a-f]{8}$/);

    const response = await postJson(harness.url, '/v1/chat', {
      sessionId: created.sessionId,
      text: 'hello world',
      view: 'home',
    });
    assert.equal(response.status, 200);
    assert.match(response.headers.get('content-type'), /text\/event-stream/);

    const frames = parseSse(await response.text());
    const names = frames.map((frame) => frame.event);
    assert.equal(names[0], 'turn.start');
    assert.ok(names.includes('message.delta'));
    assert.ok(names.includes('usage'));
    assert.equal(names.at(-1), 'message.done');

    const text = frames
      .filter((frame) => frame.event === 'message.delta')
      .map((frame) => frame.data.text)
      .join('');
    assert.equal(text, 'hello world');

    const done = frames.at(-1).data;
    assert.equal(done.finishReason, 'stop');
    assert.equal(done.usage.out, Math.ceil('hello world'.length / 4));
    assert.deepEqual(done.sources, []);

    const page = await (await fetch(`${harness.url}/v1/session/${created.sessionId}`)).json();
    const types = page.events.map((event) => event.type);
    assert.deepEqual(types, ['session', 'context', 'user', 'assistant', 'usage']);
    assert.equal(page.events[1].text, '[context] view=home bridge=off');
    assert.equal(page.events[2].view, 'home');

    const usage = await (await fetch(`${harness.url}/v1/session/${created.sessionId}/usage`)).json();
    assert.ok(usage.usage.out > 0);
    assert.equal(usage.usage.estimated, true);
  } finally {
    await harness.close();
  }
});

test('chat rejects unknown session and empty text before opening the stream', async () => {
  const harness = await startApp();
  try {
    const unknown = await postJson(harness.url, '/v1/chat', { sessionId: 's-bogus-00000000', text: 'x' });
    assert.equal(unknown.status, 400);
    assert.equal((await unknown.json()).code, 'bad_param');

    const created = await (await fetch(`${harness.url}/v1/session`, { method: 'POST' })).json();
    const empty = await postJson(harness.url, '/v1/chat', { sessionId: created.sessionId, text: '   ' });
    assert.equal(empty.status, 400);
  } finally {
    await harness.close();
  }
});

test('session delete removes history and usage', async () => {
  const harness = await startApp();
  try {
    const created = await (await fetch(`${harness.url}/v1/session`, { method: 'POST' })).json();
    const deleted = await fetch(`${harness.url}/v1/session/${created.sessionId}`, { method: 'DELETE' });
    assert.equal(deleted.status, 200);
    const gone = await fetch(`${harness.url}/v1/session/${created.sessionId}`);
    assert.equal(gone.status, 404);
  } finally {
    await harness.close();
  }
});

test('health reports the fake model and tool counts while no provider is configured', async () => {
  const harness = await startApp();
  try {
    const health = await (await fetch(`${harness.url}/v1/health`)).json();
    assert.equal(health.ok, true);
    assert.equal(health.provider, null);
    assert.equal(health.model, 'fake-echo');
    assert.equal(health.tools, 16);
    assert.equal(health.toolsExpected, 16);
    assert.equal(health.stage, 'P1-skeleton');
  } finally {
    await harness.close();
  }
});

test('unknown tool call is rejected with tool_unknown', async () => {
  const model = createFakeModel({
    script: async function* () {
      yield { type: 'tool_call', callId: 'c-1', name: 'fake.unknown', args: {} };
    },
  });
  const harness = await startApp({ model });
  try {
    const created = await (await fetch(`${harness.url}/v1/session`, { method: 'POST' })).json();
    const frames = parseSse(
      await (
        await postJson(harness.url, '/v1/chat', { sessionId: created.sessionId, text: 'go' })
      ).text(),
    );
    const names = frames.map((frame) => frame.event);
    assert.ok(names.includes('tool.call'));
    const result = frames.find((frame) => frame.event === 'tool.result');
    assert.equal(result.data.outcome, 'error');
    assert.equal(result.data.code, 'assistant.tool_unknown');
    assert.equal(frames.at(-1).data.finishReason, 'tool-error');
  } finally {
    await harness.close();
  }
});
