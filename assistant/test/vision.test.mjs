import assert from 'node:assert/strict';
import { mkdtempSync, readdirSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

const DATA_URL = 'data:image/jpeg;base64,AAAA';

function scriptedModel(steps) {
  const seen = [];
  const model = createFakeModel({
    script: async function* ({ messages }) {
      seen.push(structuredClone(messages));
      for (const chunk of steps[Math.min(seen.length - 1, steps.length - 1)]) yield chunk;
    },
  });
  model.seen = seen;
  return model;
}

const shotStep = [{ type: 'tool_call', callId: 'c1', name: 'ui.screenshot', args: { target: 'canvas' } }];
const answerStep = [
  { type: 'delta', text: '看到画面了' },
  { type: 'finish', reason: 'stop', usage: { in: 3, out: 2, cacheHit: 0, cacheMiss: 3, estimated: true } },
];

async function startApp({ model, vision = true, supportsImage = true }) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-vision-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  config.vision = { ...config.vision, enabled: vision };
  const sessionsDir = join(root, 'sessions');
  const app = createAssistantServer({ config, sessionsDir, model, supportsImage, port: 0, keepaliveMs: 0 });
  const { url } = await app.listen();
  return {
    url,
    sessionsDir,
    async close() {
      await app.close();
      rmSync(root, { recursive: true, force: true });
    },
  };
}

async function runShotTurn(url) {
  const sessionId = await createSession(url);
  let turnId = null;
  let answered = false;
  const frames = await streamFrames(await postJson(url, '/v1/chat', { sessionId, text: '画面上是什么' }), async (frame) => {
    if (frame.event === 'turn.start') turnId = frame.data.turnId;
    if (!answered && frame.event === 'tool.call' && turnId) {
      answered = true;
      await postJson(url, '/v1/chat/tool-result', {
        turnId,
        callId: frame.data.callId,
        outcome: 'ok',
        code: 'ok',
        value: { ok: true, mimeType: 'image/jpeg', bytes: 3, width: 10, height: 10, imageDataUrl: DATA_URL },
      });
    }
  });
  return { sessionId, frames };
}

const hasImageBlock = (messages) =>
  messages.some(
    (message) => Array.isArray(message.content) && message.content.some((block) => block?.type === 'image_url'),
  );

test('screenshot is injected for the next model step but never reaches disk or the SSE stream', async () => {
  const model = scriptedModel([shotStep, answerStep]);
  const harness = await startApp({ model });
  try {
    const { sessionId, frames } = await runShotTurn(harness.url);
    assert.equal(frames.at(-1).data.finishReason, 'stop');

    assert.equal(model.seen.length, 2);
    assert.equal(hasImageBlock(model.seen[0]), false, 'first step has no image yet');
    assert.equal(hasImageBlock(model.seen[1]), true, 'second step carries the screenshot');

    const streamText = JSON.stringify(frames);
    assert.equal(streamText.includes('imageDataUrl'), false, 'the SSE stream must not carry base64');
    assert.equal(streamText.includes(DATA_URL), false);

    const file = readdirSync(harness.sessionsDir).find((name) => name.startsWith(sessionId));
    const log = readFileSync(join(harness.sessionsDir, file), 'utf8');
    assert.equal(log.includes('imageDataUrl'), false, 'screenshots are never persisted');
    assert.equal(log.includes(DATA_URL), false);
    assert.match(log, /"bytes":3/, 'metadata survives so the transcript still shows what happened');
  } finally {
    await harness.close();
  }
});

test('a model without image input never receives the block', async () => {
  const model = scriptedModel([shotStep, answerStep]);
  const harness = await startApp({ model, supportsImage: false });
  try {
    await runShotTurn(harness.url);
    assert.equal(hasImageBlock(model.seen[1]), false);
  } finally {
    await harness.close();
  }
});
