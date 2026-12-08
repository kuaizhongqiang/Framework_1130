// #59 default knowledge root must exist on a fresh install; #60 message.done.usage carries
// the four counters plus the cache policy version.
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

const usage = { in: 5, out: 2, cacheHit: 3, cacheMiss: 2, estimated: false };

function freshConfig(root) {
  // No config.json at all: exactly the "new machine / CI" path from issue #59.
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
  return config;
}

async function withServer(config, model, run) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-defaults-'));
  const app = createAssistantServer({
    config,
    env: { ASSISTANT_API_KEY: 'k' },
    sessionsDir: join(root, 'sessions'),
    model,
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  try {
    return await run({ url });
  } finally {
    await app.close();
    rmSync(root, { recursive: true, force: true });
  }
}

test('a fresh install gets the shipped knowledge/ root and can list its files (#59)', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-noconfig-'));
  try {
    const config = freshConfig(join(root, 'empty-localappdata'));
    assert.equal(config.knowledge.roots.length, 1, 'DEFAULTS must declare one root');
    assert.equal(config.knowledge.roots[0].path, 'knowledge');

    await withServer(config, createFakeModel({ chunks: 1 }), async ({ url }) => {
      const tree = await (await fetch(`${url}/v1/knowledge/tree?root=main`)).json();
      const paths = (tree.entries ?? []).map((entry) => entry.path).sort();
      assert.ok(paths.includes('_example.md'), `expected _example.md in ${paths.join(',')}`);
      assert.ok(paths.includes('README.md'), `expected README.md in ${paths.join(',')}`);

      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.ok(health.knowledge.roots[0].fileCount >= 2, 'health must report real file counts');

      const search = await (
        await fetch(`${url}/v1/knowledge/search`, {
          method: 'POST',
          headers: { 'content-type': 'application/json' },
          body: JSON.stringify({ query: '实验' }),
        })
      ).json();
      assert.ok(search.hits.length >= 1, 'kb.search must hit shipped assets');
    });
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test('message.done.usage is the four-field sum of every step, with cachePolicyVersion (#60)', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-totals-'));
  try {
    const config = freshConfig(join(root, 'localappdata'));
    let step = 0;
    const model = createFakeModel({
      script: async function* () {
        step += 1;
        if (step === 1) {
          yield { type: 'tool_call', callId: 'c1', name: 'kb.list', args: {} };
          yield { type: 'finish', reason: 'tool_calls', usage };
          return;
        }
        yield { type: 'delta', text: '好。' };
        yield { type: 'finish', reason: 'stop', usage };
      },
    });

    await withServer(config, model, async ({ url }) => {
      const sessionId = await createSession(url);
      const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '看看资料' }));

      const perStep = frames.filter((frame) => frame.event === 'usage').map((frame) => frame.data);
      assert.equal(perStep.length, 2, 'one usage event per model request');

      const done = frames.find((frame) => frame.event === 'message.done').data;
      assert.deepEqual(done.usage, {
        in: perStep.reduce((sum, entry) => sum + entry.in, 0),
        out: perStep.reduce((sum, entry) => sum + entry.out, 0),
        cacheHit: perStep.reduce((sum, entry) => sum + entry.cacheHit, 0),
        cacheMiss: perStep.reduce((sum, entry) => sum + entry.cacheMiss, 0),
        estimated: false,
      });

      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.equal(done.cachePolicyVersion, health.cachePolicyVersion, 'same source as /v1/health');
    });
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
