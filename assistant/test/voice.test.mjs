import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { billedChars, cleanForSpeech, ttsEndpoint } from '../src/voice.mjs';
import { startMockTts, WAV_BYTES } from '../test-support/mock-tts.mjs';

async function withServer({ tts, voice = {}, apiKey = 'sk-test', model } = {}, run) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-voice-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.activeProvider = 'mock';
  config.defaultModel = 'mock-model';
  const env = apiKey ? { ASSISTANT_API_KEY: apiKey } : {};
  config.providers = {
    mock: {
      protocol: 'openai-completions',
      baseURL: `${tts.url}/v1`,
      apiKeyEnv: 'ASSISTANT_API_KEY',
      models: [{ id: 'mock-model', input: ['text'] }],
    },
  };
  config.voice = { ...config.voice, enabled: true, voiceId: 'stella', format: 'wav', maxChars: 400, ...voice };

  const app = createAssistantServer({
    config,
    env,
    sessionsDir: join(root, 'sessions'),
    model: model ?? createFakeModel({ chunks: 1 }),
    fetchImpl: (...args) => fetch(...args),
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

const speak = (url, body) =>
  fetch(`${url}/v1/voice/speak`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });

test('voice.speak proxies to DeepSeek TTS and returns audio/wav unmodified', async () => {
  const tts = await startMockTts();
  try {
    await withServer({ tts }, async ({ url }) => {
      const response = await speak(url, { text: '**你好**，这是[测试](https://example.com)。knowledge/x.md:12' });
      assert.equal(response.status, 200);
      assert.match(response.headers.get('content-type') ?? '', /audio\/wav/);
      const audio = Buffer.from(await response.arrayBuffer());
      assert.deepEqual(audio, WAV_BYTES, 'audio bytes must pass through untouched');

      const upstream = tts.requests[0];
      assert.equal(upstream.url, '/v1/tools/tts');
      assert.equal(upstream.method, 'POST');
      assert.equal(upstream.headers.authorization, 'Bearer sk-test', 'the key never leaves the server');
      assert.deepEqual(upstream.body, {
        text: '你好，这是测试。',
        voice_id: 'stella',
        format: 'wav',
        filter_markdown: true,
      });
    });
  } finally {
    await tts.close();
  }
});

test('the service refuses to speak when the toggle is off or the key is missing', async () => {
  const tts = await startMockTts();
  try {
    await withServer({ tts, voice: { enabled: false } }, async ({ url }) => {
      const response = await speak(url, { text: '你好' });
      assert.equal(response.status, 403);
      assert.equal((await response.json()).code, 'assistant.voice_unsupported');
    });
    await withServer({ tts, apiKey: null }, async ({ url }) => {
      const response = await speak(url, { text: '你好' });
      assert.equal(response.status, 503);
      assert.equal((await response.json()).code, 'assistant.no_provider');
    });
    assert.equal(tts.requests.length, 0, 'no upstream call without permission/key');
  } finally {
    await tts.close();
  }
});

test('upstream 400 maps to voice_rejected and 429 to rate_limited', async () => {
  const rejected = await startMockTts({ status: 400 });
  try {
    await withServer({ tts: rejected }, async ({ url }) => {
      const response = await speak(url, { text: '有风险的文本' });
      assert.equal(response.status, 400);
      assert.equal((await response.json()).code, 'assistant.voice_rejected');
    });
  } finally {
    await rejected.close();
  }

  const busy = await startMockTts({ status: 429 });
  try {
    await withServer({ tts: busy }, async ({ url }) => {
      const response = await speak(url, { text: '你好' });
      assert.equal(response.status, 429);
      assert.equal((await response.json()).code, 'assistant.rate_limited');
    });
  } finally {
    await busy.close();
  }
});

test('long answers are clipped before billing and never exceed the body limit', async () => {
  const tts = await startMockTts();
  const long = '讲解。'.repeat(2000);
  try {
    await withServer({ tts }, async ({ url }) => {
      const response = await speak(url, { text: long });
      assert.equal(response.status, 200);
      const sent = tts.requests[0].body.text;
      assert.ok(sent.length <= 400, `clipped text is ${sent.length} chars`);
      assert.ok(billedChars(sent) <= 10_000);
    });
  } finally {
    await tts.close();
  }
});

test('health reports voice availability from config + key', async () => {
  const tts = await startMockTts();
  try {
    await withServer({ tts }, async ({ url }) => {
      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.equal(health.voice.enabled, true);
      assert.equal(health.voice.supported, true);
      assert.equal(health.voice.provider, 'deepseek');
      assert.equal(health.voice.voiceId, 'stella');
    });
    await withServer({ tts, apiKey: null }, async ({ url }) => {
      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.equal(health.voice.supported, false);
    });
  } finally {
    await tts.close();
  }
});

test('ttsEndpoint derives from the chat baseURL and billedChars doubles han characters', () => {
  assert.equal(ttsEndpoint('https://api.deepseek.com/v1'), 'https://api.deepseek.com/v1/tools/tts');
  assert.equal(ttsEndpoint('https://gw.example/'), 'https://gw.example/v1/tools/tts');
  assert.equal(ttsEndpoint(''), null);
  assert.equal(billedChars('中文ab'), 6, 'han = 2, ascii = 1');
  assert.equal(cleanForSpeech('```js\ncode\n```\n**结论**'), '结论');
});
