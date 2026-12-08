// Regression tests for the review batch (issues #40 #41 #42 #46 #47 #49 #52).
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { request } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { isBannedKnowledgeRoot, loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { resolveModel } from '../src/model/resolve.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';
import { done, send, sseHead, startGateway } from '../test-support/mock-gateway.mjs';

const usage = { in: 5, out: 2, cacheHit: 0, cacheMiss: 5, estimated: true };

function harness({ model, knowledgeRoot, input = ['text'], vision = false, env = { ASSISTANT_API_KEY: 'k' } } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-review-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.activeProvider = 'mock';
  config.defaultModel = 'mock-model';
  config.providers = {
    mock: {
      protocol: 'openai-completions',
      baseURL: 'http://127.0.0.1:1/v1',
      apiKeyEnv: 'ASSISTANT_API_KEY',
      models: [{ id: 'mock-model', input }],
    },
  };
  config.knowledge = { ...config.knowledge, roots: knowledgeRoot ? [{ id: 'main', path: knowledgeRoot }] : [] };
  config.vision = { ...config.vision, enabled: vision };
  const app = createAssistantServer({
    config,
    env,
    sessionsDir: join(root, 'sessions'),
    model: model ?? createFakeModel({ chunks: 1 }),
    fetchImpl: (...args) => fetch(...args),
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

test('banned knowledge roots reject every ancestor segment, deep nesting included (#49)', () => {
  for (const path of [
    'F:/Project/Framework_1130/Assets/Framework/Docs',
    'F:/Project/Framework_1130/Assets/Framework/Docs/design/sub',
    'F:/Project/Framework_1130/contracts',
    'F:/Project/Framework_1130/Library',
    'C:/repo/.plastic/changesets',
  ]) {
    assert.equal(isBannedKnowledgeRoot(path), true, path);
  }
  for (const path of ['C:/Users/x/AppData/Local/Temp/assistant-kb', 'F:/Project/Framework_1130/knowledge', 'D:/share/kb-main']) {
    assert.equal(isBannedKnowledgeRoot(path), false, path);
  }
});

test('Host must be loopback; missing Origin is an explicit local-process path (#52)', async () => {
  await withHarness({}, async ({ url }) => {
    const port = new URL(url).port;
    const status = (headers) =>
      new Promise((resolve, reject) => {
        const req = request({ hostname: '127.0.0.1', port, path: '/v1/session', method: 'POST', headers }, (res) => {
          res.resume();
          resolve(res.statusCode);
        });
        req.on('error', reject);
        req.end();
      });

    assert.equal(await status({ host: 'evil.example' }), 403, 'non-loopback Host is refused');
    assert.equal(await status({ host: `127.0.0.1:${port}`, origin: 'http://evil.example' }), 403, 'cross-site Origin is refused');
    assert.equal(await status({ host: `127.0.0.1:${port}` }), 200, 'local process without Origin is allowed');
  });
});

test('tool-step text is not duplicated in the session log (#40)', async () => {
  let step = 0;
  const model = createFakeModel({
    script: async function* () {
      step += 1;
      if (step === 1) {
        yield { type: 'delta', text: 'STEP-ONE ' };
        yield { type: 'tool_call', callId: 'c1', name: 'kb.list', args: {} };
        return;
      }
      yield { type: 'delta', text: 'STEP-TWO' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  await withHarness({ model }, async ({ url }) => {
    const sessionId = await createSession(url);
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: 'go' }));
    const deltas = frames.filter((frame) => frame.event === 'message.delta').map((frame) => frame.data.text).join('');
    const page = await (await fetch(`${url}/v1/session/${sessionId}`)).json();
    const stored = page.events.filter((event) => event.type === 'assistant').map((event) => event.text ?? '').join('');

    assert.equal(stored, deltas, 'session text must equal what the page was streamed');
    assert.equal(stored.split('STEP-ONE').length - 1, 1, 'no duplicated step text');
  });
});

test('message.done.sources lists kb hits with relative paths only (#42)', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-kb-src-'));
  mkdirSync(root, { recursive: true });
  writeFileSync(join(root, 'a.md'), '# 进度\n\n这一页会记录进度。\n', 'utf8');
  let step = 0;
  const model = createFakeModel({
    script: async function* () {
      step += 1;
      if (step === 1) {
        yield { type: 'tool_call', callId: 'c1', name: 'kb.search', args: { query: '记录' } };
        return;
      }
      yield { type: 'delta', text: '见资料。' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  try {
    await withHarness({ model, knowledgeRoot: root }, async ({ url }) => {
      const sessionId = await createSession(url);
      const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '查一下' }));
      const doneFrame = frames.find((frame) => frame.event === 'message.done');
      const sources = doneFrame.data.sources;
      assert.ok(Array.isArray(sources) && sources.length >= 1, 'sources must not be empty');
      assert.equal(sources[0].path, 'a.md');
      assert.ok(Number.isInteger(sources[0].line) && sources[0].line >= 1);
      assert.equal(/[A-Za-z]:\\/.test(JSON.stringify(sources)), false, 'no absolute paths');
    });
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test('image.taken carries metadata only, never base64 (#41)', async () => {
  let step = 0;
  const model = createFakeModel({
    script: async function* () {
      step += 1;
      if (step === 1) {
        yield { type: 'tool_call', callId: 'c1', name: 'ui.screenshot', args: {} };
        return;
      }
      yield { type: 'delta', text: '看到了。' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  await withHarness({ model, input: ['text', 'image'], vision: true }, async ({ url }) => {
    const sessionId = await createSession(url);
    let answered = false;
    let turnId = null;
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '看画面' }), async (frame) => {
      if (frame.event === 'turn.start') turnId = frame.data.turnId;
      if (frame.event !== 'tool.call' || answered || !turnId) return;
      answered = true;
      await postJson(url, '/v1/chat/tool-result', {
        turnId,
        callId: frame.data.callId,
        outcome: 'ok',
        code: 'ok',
        value: { ok: true, mimeType: 'image/jpeg', bytes: 3, width: 10, height: 10, imageDataUrl: 'data:image/jpeg;base64,AAAA' },
      });
    });

    const taken = frames.find((frame) => frame.event === 'image.taken');
    assert.ok(taken, 'image.taken must be emitted');
    assert.deepEqual(taken.data, { callId: 'c1', mimeType: 'image/jpeg', bytes: 3, width: 10, height: 10 });
    assert.equal(JSON.stringify(frames).includes('data:image'), false, 'no base64 on the wire');
  });
});

test('a text-only model never triggers a capture: image_unsupported with a server-side call (#46)', async () => {
  let step = 0;
  const model = createFakeModel({
    script: async function* () {
      step += 1;
      if (step === 1) {
        yield { type: 'tool_call', callId: 'c1', name: 'ui.screenshot', args: {} };
        return;
      }
      yield { type: 'delta', text: '看不了图。' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  await withHarness({ model, input: ['text'], vision: true }, async ({ url }) => {
    const sessionId = await createSession(url);
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '看画面' }));
    const call = frames.find((frame) => frame.event === 'tool.call');
    const result = frames.find((frame) => frame.event === 'tool.result');
    assert.equal(call.data.exec, 'server', 'page must not execute a deny-only call');
    assert.equal(result.data.code, 'assistant.image_unsupported');
    assert.equal(frames.some((frame) => frame.event === 'image.taken'), false);
  });
});

test('each provider reads its own apiKeyEnv, and config never holds the secret (#47)', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { content: 'ok' } }] });
    send(response, { choices: [{ delta: {}, finish_reason: 'stop' }], usage: { prompt_tokens: 1, completion_tokens: 1 } });
    done(response);
  });
  try {
    const base = loadConfig({ LOCALAPPDATA: 'C:/tmp/assistant-key-env' });
    const config = {
      ...base,
      activeProvider: 'gw',
      defaultModel: 'm1',
      providers: {
        gw: { protocol: 'openai-completions', baseURL: gateway.url, apiKeyEnv: 'GW_KEY', models: [{ id: 'm1', input: ['text'] }] },
        ds: { protocol: 'openai-completions', baseURL: gateway.url, apiKeyEnv: 'DS_KEY', models: [{ id: 'm1', input: ['text'] }] },
      },
    };
    const env = { GW_KEY: 'gw-secret', DS_KEY: 'ds-secret' };
    assert.equal('apiKey' in config, false);

    for (const [provider, expected] of [['gw', 'Bearer gw-secret'], ['ds', 'Bearer ds-secret']]) {
      gateway.requests.length = 0;
      const resolved = resolveModel({ ...config, activeProvider: provider }, { env });
      assert.ok(resolved.model, resolved.detail);
      for await (const _chunk of resolved.model.stream({ messages: [{ role: 'user', content: 'hi' }] })) {
        /* drain */
      }
      assert.equal(gateway.requests[0].headers.authorization, expected, provider);
    }
  } finally {
    await gateway.close();
  }
});

test('env-derived providers declare text input unless ASSISTANT_INPUT opts into image (#46)', async () => {
  const { providerFromEnv } = await import('../src/config.mjs');
  const base = { ASSISTANT_PROVIDER: 'deepseek', ASSISTANT_MODEL: 'deepseek-flash', ASSISTANT_BASE_URL: 'https://api.deepseek.com/v1' };
  assert.deepEqual(providerFromEnv(base).providers.deepseek.models[0].input, ['text']);
  assert.deepEqual(providerFromEnv({ ...base, ASSISTANT_INPUT: 'text,image' }).providers.deepseek.models[0].input, ['text', 'image']);
});
