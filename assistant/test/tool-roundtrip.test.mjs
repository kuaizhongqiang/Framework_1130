import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

/** A model whose answers are scripted per model call; records what it was shown. */
function scriptedModel(steps) {
  const seen = [];
  const model = createFakeModel({
    script: async function* ({ messages, tools }) {
      seen.push({ messages: structuredClone(messages), tools: tools.map((tool) => tool.function.name) });
      const chunks = steps[Math.min(seen.length - 1, steps.length - 1)];
      for (const chunk of chunks) yield chunk;
    },
  });
  model.seen = seen;
  return model;
}

async function startApp({ model, config: patch = {}, limits = {} } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-tools-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  Object.assign(config, patch);
  Object.assign(config.limits, limits);
  const app = createAssistantServer({
    config,
    sessionsDir: join(root, 'sessions'),
    model,
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  return {
    url,
    config,
    async close() {
      await app.close();
      rmSync(root, { recursive: true, force: true });
    },
  };
}

const usage = (input, output) => ({ in: input, out: output, cacheHit: 0, cacheMiss: input, estimated: true });

const navigateThenAnswer = (answer) => [
  [
    { type: 'delta', text: '我来跳转。' },
    { type: 'tool_call', callId: 'c1', name: 'ui.navigate', args: { view: 'knowledge' } },
    { type: 'finish', reason: 'stop', usage: usage(10, 4) },
  ],
  [{ type: 'delta', text: answer }, { type: 'finish', reason: 'stop', usage: usage(20, 6) }],
];

test('client tool call round-trips: call, wait for page result, continue the same turn', async () => {
  const model = scriptedModel(navigateThenAnswer('已跳到知识页。'));
  const harness = await startApp({ model });
  try {
    const sessionId = await createSession(harness.url);
    const response = await postJson(harness.url, '/v1/chat', { sessionId, text: '去知识页' });

    let turnId = null;
    let answered = 0;
    const frames = await streamFrames(response, async (frame) => {
      if (frame.event === 'turn.start') turnId = frame.data.turnId;
      if (frame.event !== 'tool.call' || answered > 0 || !turnId) return;
      answered += 1;
      const result = await postJson(harness.url, '/v1/chat/tool-result', {
        turnId,
        callId: frame.data.callId,
        outcome: 'ok',
        value: { ok: true, view: 'knowledge' },
      });
      assert.equal(result.status, 200);
      assert.equal((await result.json()).accepted, true);
    });

    const events = frames.map((frame) => frame.event);
    for (const required of ['turn.start', 'tool.call', 'tool.result', 'usage', 'message.done']) {
      assert.ok(events.includes(required), `missing ${required} in ${events.join(',')}`);
    }
    assert.equal(events.filter((name) => name === 'usage').length, 2, 'usage is emitted per model request');
    assert.equal(frames.find((frame) => frame.event === 'tool.result').data.outcome, 'ok');
    assert.equal(frames.at(-1).data.finishReason, 'stop');

    const text = frames
      .filter((frame) => frame.event === 'message.delta')
      .map((frame) => frame.data.text)
      .join('');
    assert.equal(text, '我来跳转。已跳到知识页。');

    // second model call must see the assistant tool_call message and the tool result message
    assert.equal(model.seen.length, 2);
    const second = model.seen[1].messages;
    const assistantCall = second.find((message) => message.role === 'assistant' && message.tool_calls);
    assert.ok(assistantCall, 'tool_calls assistant message must be replayed verbatim');
    assert.equal(assistantCall.tool_calls[0].function.name, 'ui.navigate');
    const toolMessage = second.find((message) => message.role === 'tool');
    assert.equal(toolMessage.tool_call_id, 'c1');
    assert.match(toolMessage.content, /"outcome":"ok"/);

    const page = await (await fetch(`${harness.url}/v1/session/${sessionId}`)).json();
    const types = page.events.map((event) => event.type);
    assert.ok(types.includes('tool'));
    assert.equal(page.events.find((event) => event.type === 'tool').callId, 'c1');
  } finally {
    await harness.close();
  }
});

test('denied tool result reaches the model and is not retried', async () => {
  const model = scriptedModel(navigateThenAnswer('好，已取消。'));
  const harness = await startApp({ model });
  try {
    const sessionId = await createSession(harness.url);
    const response = await postJson(harness.url, '/v1/chat', { sessionId, text: '去知识页' });

    let turnId = null;
    let answered = 0;
    const frames = await streamFrames(response, async (frame) => {
      if (frame.event === 'turn.start') turnId = frame.data.turnId;
      if (frame.event !== 'tool.call' || answered > 0 || !turnId) return;
      answered += 1;
      await postJson(harness.url, '/v1/chat/tool-result', {
        turnId,
        callId: frame.data.callId,
        outcome: 'denied',
        code: 'permission_denied',
      });
    });

    const calls = frames.filter((frame) => frame.event === 'tool.call');
    assert.equal(calls.length, 1, 'a denied action must not be retried in the same turn');
    const result = frames.find((frame) => frame.event === 'tool.result');
    assert.equal(result.data.outcome, 'denied');
    assert.equal(result.data.code, 'permission_denied');
    assert.equal(frames.at(-1).data.finishReason, 'stop');

    const toolMessage = model.seen[1].messages.find((message) => message.role === 'tool');
    assert.match(toolMessage.content, /"outcome":"denied"/);
  } finally {
    await harness.close();
  }
});

test('unanswered client tool times out and the turn still finishes', async () => {
  const model = scriptedModel(navigateThenAnswer('页面没有响应。'));
  const harness = await startApp({ model, limits: { toolTimeoutMs: 30 } });
  try {
    const sessionId = await createSession(harness.url);
    const frames = await streamFrames(
      await postJson(harness.url, '/v1/chat', { sessionId, text: '去知识页' }),
    );
    const result = frames.find((frame) => frame.event === 'tool.result');
    assert.equal(result.data.outcome, 'error');
    assert.equal(result.data.code, 'timeout');
    assert.equal(frames.at(-1).data.finishReason, 'stop');
  } finally {
    await harness.close();
  }
});

test('stale or duplicate tool-result is rejected with 409', async () => {
  const model = scriptedModel(navigateThenAnswer('好。'));
  const harness = await startApp({ model });
  try {
    const sessionId = await createSession(harness.url);
    const duplicate = await postJson(harness.url, '/v1/chat/tool-result', {
      turnId: 't-unknown',
      callId: 'c1',
      outcome: 'ok',
    });
    assert.equal(duplicate.status, 409);
    assert.equal((await duplicate.json()).accepted, false);
  } finally {
    await harness.close();
  }
});

test('vision gate removes ui.screenshot from the model-visible tool set', async () => {
  const answerOnly = [[{ type: 'delta', text: 'ok' }, { type: 'finish', reason: 'stop', usage: usage(1, 1) }]];

  const offModel = scriptedModel(answerOnly);
  const offHarness = await startApp({ model: offModel });
  try {
    const sessionId = await createSession(offHarness.url);
    await (await postJson(offHarness.url, '/v1/chat', { sessionId, text: 'hi' })).text();
    assert.equal(offModel.seen[0].tools.includes('ui.screenshot'), false);
    const health = await (await fetch(`${offHarness.url}/v1/health`)).json();
    assert.equal(health.tools, 16);
    assert.equal(health.toolsVisible, 15);
  } finally {
    await offHarness.close();
  }

  const onModel = scriptedModel(answerOnly);
  const onHarness = await startApp({ model: onModel, config: { vision: { enabled: true } } });
  try {
    const sessionId = await createSession(onHarness.url);
    await (await postJson(onHarness.url, '/v1/chat', { sessionId, text: 'hi' })).text();
    assert.equal(onModel.seen[0].tools.includes('ui.screenshot'), true);
    const health = await (await fetch(`${onHarness.url}/v1/health`)).json();
    assert.equal(health.toolsVisible, 16);
  } finally {
    await onHarness.close();
  }
});
