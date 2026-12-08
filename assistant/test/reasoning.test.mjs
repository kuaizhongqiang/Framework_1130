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

test('reasoning is persisted with tool_calls, replayed to the provider, and never streamed', async () => {
  const seen = [];
  const model = createFakeModel({
    script: async function* ({ messages }) {
      seen.push(structuredClone(messages));
      if (seen.length === 1) {
        yield { type: 'reasoning', text: '先查一下列表。' };
        yield { type: 'tool_call', callId: 'c1', name: 'kb.list', args: {} };
        return;
      }
      yield { type: 'delta', text: '资料为空。' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });

  const root = mkdtempSync(join(tmpdir(), 'assistant-reasoning-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.knowledge = { ...config.knowledge, roots: [] };
  const app = createAssistantServer({ config, sessionsDir: join(root, 'sessions'), model, port: 0, keepaliveMs: 0 });
  const { url } = await app.listen();
  try {
    const sessionId = await createSession(url);
    const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '有什么资料' }));
    assert.equal(frames.at(-1).data.finishReason, 'stop');

    const second = seen[1] ?? [];
    const assistant = second.find((message) => message.role === 'assistant' && message.tool_calls);
    assert.ok(assistant, 'tool_calls assistant message must be replayed');
    assert.equal(assistant.reasoning_content, '先查一下列表。', 'thinking-mode reasoning must be echoed back');

    const streamed = JSON.stringify(frames);
    assert.equal(streamed.includes('先查一下列表'), false, 'reasoning is not part of the SSE contract');

    const page = await (await fetch(`${url}/v1/session/${sessionId}`)).json();
    const assistantEvent = page.events.find((event) => event.type === 'assistant' && event.reasoning);
    assert.equal(assistantEvent.reasoning, '先查一下列表。');
  } finally {
    await app.close();
    rmSync(root, { recursive: true, force: true });
  }
});

test('without reasoning the assistant message stays clean (no empty reasoning_content)', async () => {
  const seen = [];
  const model = createFakeModel({
    script: async function* ({ messages }) {
      seen.push(structuredClone(messages));
      if (seen.length === 1) {
        yield { type: 'tool_call', callId: 'c1', name: 'kb.list', args: {} };
        return;
      }
      yield { type: 'delta', text: '好。' };
      yield { type: 'finish', reason: 'stop', usage };
    },
  });
  const root = mkdtempSync(join(tmpdir(), 'assistant-reasoning-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.knowledge = { ...config.knowledge, roots: [] };
  const app = createAssistantServer({ config, sessionsDir: join(root, 'sessions'), model, port: 0, keepaliveMs: 0 });
  const { url } = await app.listen();
  try {
    const sessionId = await createSession(url);
    await (await postJson(url, '/v1/chat', { sessionId, text: 'x' })).text();
    const assistant = (seen[1] ?? []).find((message) => message.role === 'assistant' && message.tool_calls);
    assert.equal('reasoning_content' in assistant, false);
  } finally {
    await app.close();
    rmSync(root, { recursive: true, force: true });
  }
});
