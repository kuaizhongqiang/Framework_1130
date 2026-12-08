import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { parseSse } from '../src/sse.mjs';
import { done, send, sseHead, startGateway } from '../test-support/mock-gateway.mjs';

function providerConfig(root, baseURL, { apiKey = 'test-key' } = {}) {
  const config = loadConfig({ LOCALAPPDATA: root });
  config.activeProvider = 'gw';
  config.defaultModel = 'm1';
  // Keys live in the environment, never in the config object (issue #47).
  if (apiKey) process.env.ASSISTANT_API_KEY = apiKey;
  else delete process.env.ASSISTANT_API_KEY;
  config.providers = {
    gw: {
      protocol: 'openai-completions',
      baseURL,
      apiKeyEnv: 'ASSISTANT_API_KEY',
      models: [{ id: 'm1', contextWindow: 131072, maxOutput: 8192, input: ['text'] }],
    },
  };
  return config;
}

async function withServer(config, run) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-provider-'));
  const app = createAssistantServer({
    config,
    sessionsDir: join(root, 'sessions'),
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  try {
    return await run({ url, app });
  } finally {
    await app.close();
    rmSync(root, { recursive: true, force: true });
  }
}

const postJson = (url, path, body) =>
  fetch(`${url}${path}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });

test('chat goes through the provider adapter end to end', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { content: 'Hi ' } }] });
    send(response, { choices: [{ delta: { content: 'there' } }] });
    send(response, {
      choices: [{ delta: {}, finish_reason: 'stop' }],
      usage: { prompt_tokens: 11, completion_tokens: 3, prompt_cache_hit_tokens: 8, prompt_cache_miss_tokens: 3 },
    });
    done(response);
  });

  const root = mkdtempSync(join(tmpdir(), 'assistant-provider-cfg-'));
  try {
    const config = providerConfig(root, gateway.url);
    await withServer(config, async ({ url }) => {
      const created = await (await fetch(`${url}/v1/session`, { method: 'POST' })).json();
      const frames = parseSse(
        await (await postJson(url, '/v1/chat', { sessionId: created.sessionId, text: 'hello' })).text(),
      );

      const text = frames
        .filter((frame) => frame.event === 'message.delta')
        .map((frame) => frame.data.text)
        .join('');
      assert.equal(text, 'Hi there');

      const usage = frames.find((frame) => frame.event === 'usage').data;
      assert.equal(usage.in, 11);
      assert.equal(usage.cacheHit, 8);
      assert.equal(frames.at(-1).data.finishReason, 'stop');

      const sent = gateway.requests[0];
      assert.equal(sent.headers.authorization, 'Bearer test-key');
      assert.equal(sent.body.model, 'm1');
      assert.equal(sent.body.messages.at(-1).content, 'hello');
      assert.ok(sent.body.max_tokens > 0);
    });
  } finally {
    await gateway.close();
    rmSync(root, { recursive: true, force: true });
  }
});

test('provider 401 surfaces as assistant.auth_failed inside the stream', async () => {
  const gateway = await startGateway((_request, response) => {
    response.writeHead(401, { 'content-type': 'application/json' });
    response.end(JSON.stringify({ error: { message: 'bad key' } }));
  });

  const root = mkdtempSync(join(tmpdir(), 'assistant-provider-cfg-'));
  try {
    await withServer(providerConfig(root, gateway.url), async ({ url }) => {
      const created = await (await fetch(`${url}/v1/session`, { method: 'POST' })).json();
      const frames = parseSse(await (await postJson(url, '/v1/chat', { sessionId: created.sessionId, text: 'x' })).text());

      const error = frames.find((frame) => frame.event === 'error');
      assert.equal(error.data.code, 'assistant.auth_failed');
      assert.equal(frames.at(-1).data.finishReason, 'error');
      assert.doesNotMatch(JSON.stringify(frames), /test-key/, 'credentials must never appear in the stream');
    });
  } finally {
    await gateway.close();
    rmSync(root, { recursive: true, force: true });
  }
});

test('chat without a provider answers 503 with the resolution code', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-provider-cfg-'));
  try {
    const config = loadConfig({ LOCALAPPDATA: root });
    await withServer(config, async ({ url }) => {
      const created = await (await fetch(`${url}/v1/session`, { method: 'POST' })).json();
      const response = await postJson(url, '/v1/chat', { sessionId: created.sessionId, text: 'x' });
      assert.equal(response.status, 503);
      assert.equal((await response.json()).code, 'assistant.no_provider');
    });
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test('health reports provider protocol, model source and no detail when usable', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    done(response);
  });
  const root = mkdtempSync(join(tmpdir(), 'assistant-provider-cfg-'));
  try {
    await withServer(providerConfig(root, gateway.url), async ({ url }) => {
      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.equal(health.provider, 'gw');
      assert.equal(health.protocol, 'openai-completions');
      assert.equal(health.model, 'm1');
      assert.equal(health.modelSource, 'provider');
      assert.equal(health.modelDetail, null);
    });
  } finally {
    await gateway.close();
    rmSync(root, { recursive: true, force: true });
  }
});
