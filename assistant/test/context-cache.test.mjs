import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { contextMessage } from '../src/context.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { SYSTEM_PROMPT } from '../src/prompt.mjs';
import { canonicalMessage, cachePolicyVersion, serializeChatRequest, visibleTools } from '../src/request.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSessionStore } from '../src/session.mjs';
import { done, send, sseHead, startGateway } from '../test-support/mock-gateway.mjs';
import { createSession, postJson } from '../test-support/sse-client.mjs';

const usage = () => ({ in: 3, out: 1, cacheHit: 0, cacheMiss: 3, estimated: true });

test('serializeChatRequest is byte-identical for identical inputs and carries no volatile fields', () => {
  const messages = [
    { role: 'user', content: '[context] view=home bridge=off' },
    { role: 'user', content: '你好' },
    { role: 'assistant', content: null, tool_calls: [{ id: 'c1', type: 'function', function: { name: 'ui.navigate', arguments: '{"view":"home"}' } }] },
    { role: 'tool', tool_call_id: 'c1', content: '{"outcome":"ok"}' },
  ];
  const tools = [{ type: 'function', function: { name: 'ui.navigate', description: 'x', parameters: { type: 'object', properties: {} } } }];

  const first = serializeChatRequest({ model: 'm', messages, tools, maxOutputTokens: 128 });
  const second = serializeChatRequest({ model: 'm', messages: structuredClone(messages), tools: structuredClone(tools), maxOutputTokens: 128 });
  assert.equal(first, second, 'same prefix must serialize to the same bytes');

  assert.equal(first, JSON.stringify(JSON.parse(first)), 'key order must be construction order, not incidental');
  assert.doesNotMatch(first, /\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/, 'no timestamps in the request body');
  assert.doesNotMatch(first, /"[0-9a-f]{8}-[0-9a-f]{4}-/, 'no random ids in the request body');
});

test('message key order is canonical regardless of how the object was built', () => {
  const a = canonicalMessage({ content: 'x', tool_call_id: 'c1', role: 'tool' });
  const b = canonicalMessage({ role: 'tool', tool_call_id: 'c1', content: 'x' });
  assert.equal(JSON.stringify(a), JSON.stringify(b));
});

test('context line is deterministic and placed before the user turn, once per turn', () => {
  assert.equal(contextMessage({ view: 'home', bridge: false }), '[context] view=home bridge=off');
  assert.equal(contextMessage({ view: { id: 'quiz' }, bridge: true }), '[context] view=quiz bridge=on');
  assert.equal(contextMessage({}), '[context] view=unknown bridge=off');

  const dir = mkdtempSync(join(tmpdir(), 'assistant-ctx-'));
  try {
    const sessions = createSessionStore({ dir });
    const id = sessions.create();
    sessions.append(id, { type: 'context', text: contextMessage({ view: 'home' }) });
    sessions.append(id, { type: 'user', text: '第一轮' });
    sessions.append(id, { type: 'assistant', text: '好' });

    const firstHistory = sessions.history(id);
    assert.deepEqual(firstHistory.map((message) => message.role), ['user', 'user', 'assistant']);
    assert.equal(firstHistory[0].content, '[context] view=home bridge=off');

    // second turn appends a new context; the first one must stay byte-identical
    sessions.append(id, { type: 'context', text: contextMessage({ view: 'quiz' }) });
    sessions.append(id, { type: 'user', text: '第二轮' });
    const secondHistory = sessions.history(id);
    assert.deepEqual(secondHistory.map((message) => message.role), ['user', 'user', 'assistant', 'user', 'user']);
    assert.equal(secondHistory[0].content, firstHistory[0].content, 'earlier prefix must not be rewritten');
    assert.equal(secondHistory[3].content, '[context] view=quiz bridge=off');

    // the previous request's message list is an exact prefix of the new one (cache hit condition)
    const previous = JSON.parse(serializeChatRequest({ model: 'm', messages: firstHistory })).messages;
    const next = JSON.parse(serializeChatRequest({ model: 'm', messages: secondHistory })).messages;
    assert.deepEqual(next.slice(0, previous.length), previous, 'new request extends the old message prefix');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('every tool name sent to a provider matches the function-name pattern', () => {
  const config = loadConfig({ LOCALAPPDATA: 'C:/tmp/assistant-wire' });
  const body = JSON.parse(
    serializeChatRequest({ model: 'm', messages: [{ role: 'user', content: 'hi' }], tools: visibleTools(config) }),
  );
  assert.equal(body.tools.length, 15);
  for (const tool of body.tools) {
    assert.match(tool.function.name, /^[A-Za-z0-9_-]+$/, `${tool.function.name} is not a valid provider function name`);
  }
  const names = body.tools.map((tool) => tool.function.name);
  assert.ok(names.includes('ui_navigate'));
  assert.equal(names.includes('ui.navigate'), false);
});

test('cachePolicyVersion is stable and changes when the model-visible tool set changes', () => {
  const base = loadConfig({ LOCALAPPDATA: 'C:/tmp/assistant-cache' });
  const off = { ...base, vision: { ...base.vision, enabled: false } };
  const on = { ...base, vision: { ...base.vision, enabled: true } };

  assert.equal(cachePolicyVersion(off), cachePolicyVersion(off));
  assert.notEqual(cachePolicyVersion(off), cachePolicyVersion(on));
  assert.equal(visibleTools(off).length, 15);
  assert.equal(visibleTools(on).length, 16);
});

test('turn appends a context event and the provider receives usage cache counters', async () => {
  const gateway = await startGateway((_request, response) => {
    sseHead(response);
    send(response, { choices: [{ delta: { content: 'ok' } }] });
    send(response, {
      choices: [{ delta: {}, finish_reason: 'stop' }],
      usage: { prompt_tokens: 9, completion_tokens: 1, prompt_cache_hit_tokens: 7, prompt_cache_miss_tokens: 2 },
    });
    done(response);
  });

  const root = mkdtempSync(join(tmpdir(), 'assistant-cache-srv-'));
  try {
    const config = loadConfig({ LOCALAPPDATA: root });
    config.activeProvider = 'gw';
    config.defaultModel = 'm1';
    config.apiKey = 'k';
    config.providers = {
      gw: {
        protocol: 'openai-completions',
        baseURL: gateway.url,
        models: [{ id: 'm1', contextWindow: 1000, maxOutput: 100, input: ['text'] }],
      },
    };

    const app = createAssistantServer({ config, sessionsDir: join(root, 'sessions'), port: 0, keepaliveMs: 0 });
    const { url } = await app.listen();
    try {
      const sessionId = await createSession(url);
      const response = await postJson(url, '/v1/chat', { sessionId, text: 'hi', view: 'home', bridge: false });
      const text = await response.text();
      assert.match(text, /"cacheHit":7/);
      assert.match(text, /"cacheMiss":2/);

      const page = await (await fetch(`${url}/v1/session/${sessionId}`)).json();
      const types = page.events.map((event) => event.type);
      // usage is appended per model request (P7), so it precedes the final assistant event
      assert.deepEqual(types, ['session', 'context', 'user', 'usage', 'assistant']);
      assert.equal(page.events[1].text, '[context] view=home bridge=off');

      const summed = await (await fetch(`${url}/v1/session/${sessionId}/usage`)).json();
      assert.equal(summed.usage.cacheHit, 7);
      assert.equal(summed.usage.cacheMiss, 2);

      const sentBody = JSON.parse(gateway.requests[0].body ? JSON.stringify(gateway.requests[0].body) : '{}');
      assert.equal(sentBody.messages[0].role, 'system', 'stable prompt is always the first message');
      assert.equal(sentBody.messages[0].content, SYSTEM_PROMPT);
      assert.equal(sentBody.messages[1].content, '[context] view=home bridge=off');
    } finally {
      await app.close();
    }
  } finally {
    await gateway.close();
    rmSync(root, { recursive: true, force: true });
  }
});

test('no fake model is used silently when a provider is configured but broken', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-cache-srv-'));
  try {
    const config = loadConfig({ LOCALAPPDATA: root });
    config.activeProvider = 'gw';
    config.defaultModel = 'm1';
    config.apiKey = null;
    config.providers = {
      gw: { protocol: 'openai-completions', baseURL: 'http://127.0.0.1:1/v1', apiKeyEnv: 'MISSING_KEY', models: [{ id: 'm1' }] },
    };
    const app = createAssistantServer({ config, sessionsDir: join(root, 'sessions'), model: undefined, port: 0 });
    const { url } = await app.listen();
    try {
      const health = await (await fetch(`${url}/v1/health`)).json();
      assert.equal(health.model, null);
      assert.equal(health.modelSource, null);
      assert.equal(health.modelDetail.includes('API key'), true);
      const sessionId = await createSession(url);
      const response = await postJson(url, '/v1/chat', { sessionId, text: 'hi' });
      assert.equal(response.status, 503);
    } finally {
      await app.close();
    }
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test('system prompt is byte-stable and its version participates in the cache fingerprint', () => {
  const config = loadConfig({ LOCALAPPDATA: 'C:/tmp/assistant-prompt' });
  const first = serializeChatRequest({
    model: 'm',
    messages: [{ role: 'system', content: SYSTEM_PROMPT }, { role: 'user', content: '你好' }],
  });
  const second = serializeChatRequest({
    model: 'm',
    messages: [{ role: 'system', content: SYSTEM_PROMPT }, { role: 'user', content: '你好' }],
  });
  assert.equal(first, second, 'the system message must serialize identically every turn');

  assert.equal(cachePolicyVersion(config, 1), cachePolicyVersion(config, 1));
  assert.notEqual(cachePolicyVersion(config, 1), cachePolicyVersion(config, 2), 'prompt edits must rebuild the cache once');
});

// keeps the fake model import meaningful for future context tests
void createFakeModel;
void usage;
