// #53: a timed-out runtime write keeps a grace window for its real answer, and blocks
// further writes until the model knows what actually happened.
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

const usage = { in: 5, out: 2, cacheHit: 0, cacheMiss: 5, estimated: true };

function harness({ script, limits }) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-grace-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.activeProvider = 'mock';
  config.defaultModel = 'mock-model';
  config.providers = {
    mock: {
      protocol: 'openai-completions',
      baseURL: 'http://127.0.0.1:1/v1',
      apiKeyEnv: 'ASSISTANT_API_KEY',
      models: [{ id: 'mock-model', input: ['text'] }],
    },
  };
  config.limits = { ...config.limits, ...limits };
  const app = createAssistantServer({
    config,
    env: { ASSISTANT_API_KEY: 'k' },
    sessionsDir: join(root, 'sessions'),
    model: createFakeModel({ script }),
    port: 0,
    keepaliveMs: 0,
  });
  return { root, app };
}

async function withHarness(options, run) {
  const handle = harness(options);
  const { url } = await handle.app.listen();
  try {
    return await run({ url, ...handle });
  } finally {
    await handle.app.close();
    rmSync(handle.root, { recursive: true, force: true });
  }
}

/** The model calls the tool once, then answers; each `stream()` invocation is one step. */
const scriptStepThenAnswer = (name, args) => {
  let step = 0;
  return async function* () {
    step += 1;
    if (step === 1) {
      yield { type: 'tool_call', callId: 'c1', name, args };
      return;
    }
    yield { type: 'delta', text: '已尝试。' };
    yield { type: 'finish', reason: 'stop', usage };
  };
};

test('a late receipt inside the grace window is accepted and audited (tool.late) (#53)', async () => {
  await withHarness(
    { script: scriptStepThenAnswer('step.next', {}), limits: { toolTimeoutMs: 30, toolResultGraceMs: 5000 } },
    async ({ url }) => {
      const sessionId = await createSession(url);
      const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '下一步' }));

      const result = frames.find((frame) => frame.event === 'tool.result');
      assert.equal(result.data.code, 'timeout', 'the page never answered in time');
      const turnId = frames.find((frame) => frame.event === 'turn.start').data.turnId;

      const late = await fetch(`${url}/v1/chat/tool-result`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ turnId, callId: 'c1', outcome: 'ok', code: 'ok', value: { ok: true } }),
      });
      assert.equal(late.status, 200);
      assert.deepEqual(await late.json(), { turnId, callId: 'c1', accepted: true, late: true });

      const page = await (await fetch(`${url}/v1/session/${sessionId}`)).json();
      const lateEvent = page.events.find((event) => event.type === 'tool.late');
      assert.ok(lateEvent, 'the audit trail records the real outcome');
      assert.equal(lateEvent.name, 'step.next');
      assert.equal(lateEvent.outcome, 'ok');
    },
  );
});

test('a receipt after the grace window is refused (409), not silently dropped', async () => {
  await withHarness(
    { script: scriptStepThenAnswer('step.next', {}), limits: { toolTimeoutMs: 20, toolResultGraceMs: 30 } },
    async ({ url }) => {
      const sessionId = await createSession(url);
      const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '下一步' }));
      const turnId = frames.find((frame) => frame.event === 'turn.start').data.turnId;
      await new Promise((resolve) => setTimeout(resolve, 120));

      const late = await fetch(`${url}/v1/chat/tool-result`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ turnId, callId: 'c1', outcome: 'ok', code: 'ok' }),
      });
      assert.equal(late.status, 409);
    },
  );
});

test('after an unknown timeout, a second runtime write is refused without touching the page (#53)', async () => {
  let step = 0;
  const script = function* () {
    step += 1;
    if (step === 1) {
      yield { type: 'tool_call', callId: 'c1', name: 'step.next', args: {} };
      return;
    }
    if (step === 2) {
      yield { type: 'tool_call', callId: 'c2', name: 'step.jump', args: { process: 1, step: 2 } };
      return;
    }
    yield { type: 'delta', text: '先读状态再说。' };
    yield { type: 'finish', reason: 'stop', usage };
  };

  await withHarness(
    { script, limits: { toolTimeoutMs: 30, toolResultGraceMs: 5000, maxSteps: 4 } },
    async ({ url }) => {
      const sessionId = await createSession(url);
      const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '往下走' }));
      const calls = frames.filter((frame) => frame.event === 'tool.call');
      const results = frames.filter((frame) => frame.event === 'tool.result');

      assert.equal(calls.length, 2);
      assert.equal(calls[0].data.exec, 'client', 'first write goes to the page');
      assert.equal(calls[0].data.policy, 'ask');
      assert.equal(calls[1].data.exec, 'server', 'second write must not reach the page at all');
      assert.equal(results[0].data.code, 'timeout');
      assert.equal(results[1].data.code, 'permission_denied');
      assert.match(results[1].data.message ?? '', /unknown/);
    },
  );
});
