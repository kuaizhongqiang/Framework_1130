// #39 (single vision switch), #44 (context budget / step limit / window shift), #50 (builtAt).
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { contextBudget, estimateTokens } from '../src/tokens.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

const usage = { in: 5, out: 2, cacheHit: 0, cacheMiss: 5, estimated: true };

function harness({ model, input = ['text', 'image'], contextWindow, limits = {}, configPatch = () => {} } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-settings-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.activeProvider = 'mock';
  config.defaultModel = 'mock-model';
  config.providers = {
    mock: {
      protocol: 'openai-completions',
      baseURL: 'http://127.0.0.1:1/v1',
      apiKeyEnv: 'ASSISTANT_API_KEY',
      models: [{ id: 'mock-model', input, ...(contextWindow ? { contextWindow, maxOutput: 1000 } : {}) }],
    },
  };
  config.limits = { ...config.limits, ...limits };
  configPatch(config);
  const app = createAssistantServer({
    config,
    env: { ASSISTANT_API_KEY: 'k' },
    sessionsDir: join(root, 'sessions'),
    model: model ?? createFakeModel({ chunks: 1 }),
    port: 0,
    keepaliveMs: 0,
  });
  return { root, app, config };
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

test('the vision toggle is one server setting: 15 -> 16 tools and back (#39)', async () => {
  await withHarness({}, async ({ url }) => {
    const before = await (await fetch(`${url}/v1/health`)).json();
    assert.equal(before.vision.enabled, false);
    assert.equal(before.toolsVisible, 15);

    const on = await fetch(`${url}/v1/settings`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ visionEnabled: true }),
    });
    assert.equal(on.status, 200);
    const applied = await on.json();
    assert.equal(applied.vision.enabled, true);
    assert.equal(applied.toolsVisible, 16);

    const after = await (await fetch(`${url}/v1/health`)).json();
    assert.equal(after.vision.enabled, true);
    assert.equal(after.toolsVisible, 16, 'health must reflect the same single source');

    const bad = await fetch(`${url}/v1/settings`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ visionEnabled: 'yes' }),
    });
    assert.equal(bad.status, 400);

    const off = await fetch(`${url}/v1/settings`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ visionEnabled: false }),
    });
    assert.equal((await off.json()).toolsVisible, 15);
  });
});

test('token estimate charges CJK heavier than ASCII and keeps a reserve', () => {
  assert.ok(estimateTokens([{ role: 'user', content: '中文中文' }]) > estimateTokens([{ role: 'user', content: 'abcd' }]));
  assert.equal(contextBudget({ contextWindow: 1000, maxOutput: 100 }), 1024, 'clamped to a sane floor');
  assert.equal(contextBudget({ contextWindow: 100000, maxOutput: 8192 }), 91808);
});

test('an oversized context is refused before calling the provider (#44)', async () => {
  let upstreamCalls = 0;
  const model = createFakeModel({
    script: async function* () {
      upstreamCalls += 1;
      yield { type: 'delta', text: 'should not run' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  await withHarness({ model, contextWindow: 2000 }, async ({ url }) => {
    const sessionId = await createSession(url);
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '长'.repeat(4000) }));
    const error = frames.find((frame) => frame.event === 'error');
    assert.equal(error.data.code, 'assistant.context_overflow');
    assert.equal(upstreamCalls, 0, 'no provider request for an over-budget context');
  });
});

test('step budget has its own error code, not context_overflow (#44)', async () => {
  const model = createFakeModel({
    script: async function* () {
      yield { type: 'tool_call', callId: 'c1', name: 'kb.list', args: {} };
    },
  });

  await withHarness({ model, limits: { maxSteps: 1 } }, async ({ url }) => {
    const sessionId = await createSession(url);
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: 'loop' }));
    const codes = frames.filter((frame) => frame.event === 'error').map((frame) => frame.data.code);
    assert.deepEqual(codes, ['assistant.step_limit']);
  });
});

test('a shifted history window is reported instead of silently losing the cache (#44)', async () => {
  const model = createFakeModel({ chunks: 1 });
  await withHarness({ model, limits: { maxTurns: 1 } }, async ({ url }) => {
    const sessionId = await createSession(url);
    const first = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: 'one' }));
    assert.equal(first.find((frame) => frame.event === 'message.done').data.windowShifted, undefined);

    const second = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: 'two' }));
    assert.equal(second.find((frame) => frame.event === 'message.done').data.windowShifted, true);
  });
});

test('health reports the real knowledge index time after a scan (#50)', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-kb-built-'));
  const { writeFileSync } = await import('node:fs');
  writeFileSync(join(root, 'a.md'), '# a\n', 'utf8');
  try {
    await withHarness(
      {
        configPatch: (config) => {
          config.knowledge = { ...config.knowledge, roots: [{ id: 'main', path: root }] };
        },
      },
      async ({ url }) => {
        await (await fetch(`${url}/v1/knowledge/tree?root=main`)).json();
        const after = await (await fetch(`${url}/v1/health`)).json();
        assert.match(after.knowledge.builtAt, /^\d{4}-\d{2}-\d{2}T/, 'builtAt must be a real timestamp after a scan');
      },
    );
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
