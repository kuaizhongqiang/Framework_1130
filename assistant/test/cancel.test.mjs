import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { parseSse } from '../src/sse.mjs';

/** Read an SSE body frame by frame; `onFrame` may issue side requests (e.g. cancel). */
async function streamFrames(response, onFrame) {
  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  const frames = [];
  let buffer = '';
  for (;;) {
    const { value, done } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    let boundary;
    while ((boundary = buffer.indexOf('\n\n')) >= 0) {
      const block = buffer.slice(0, boundary + 2);
      buffer = buffer.slice(boundary + 2);
      for (const frame of parseSse(block)) {
        frames.push(frame);
        if (onFrame) await onFrame(frame);
      }
    }
  }
  return frames;
}

async function startApp(model) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-cancel-'));
  const config = loadConfig({ LOCALAPPDATA: root });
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
    async close() {
      await app.close();
      rmSync(root, { recursive: true, force: true });
    },
  };
}

test('cancel aborts a streaming turn and reports assistant.cancelled', async () => {
  const model = createFakeModel({ chunks: 12, delayMs: 25 });
  const harness = await startApp(model);
  try {
    const created = await (await fetch(`${harness.url}/v1/session`, { method: 'POST' })).json();
    const response = await fetch(`${harness.url}/v1/chat`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ sessionId: created.sessionId, text: 'x'.repeat(400) }),
    });

    let turnId = null;
    let cancelAborted = null;
    const frames = await streamFrames(response, async (frame) => {
      if (frame.event === 'turn.start') turnId = frame.data.turnId;
      if (cancelAborted !== null || frame.event !== 'message.delta' || !turnId) return;
      const cancel = await fetch(`${harness.url}/v1/chat/cancel`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ turnId }),
      });
      assert.equal(cancel.status, 200);
      cancelAborted = (await cancel.json()).aborted;
    });

    assert.equal(cancelAborted, true, 'cancel should target the active turn');
    const error = frames.find((frame) => frame.event === 'error');
    assert.ok(error, 'expected an error frame');
    assert.equal(error.data.code, 'assistant.cancelled');
    assert.equal(frames.at(-1).event, 'message.done');
    assert.equal(frames.at(-1).data.finishReason, 'cancelled');
  } finally {
    await harness.close();
  }
});

test('cancel with an unknown turnId is a no-op', async () => {
  const harness = await startApp(createFakeModel({ chunks: 1 }));
  try {
    const response = await fetch(`${harness.url}/v1/chat/cancel`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ turnId: 't-deadbeef' }),
    });
    assert.equal((await response.json()).aborted, false);
  } finally {
    await harness.close();
  }
});
