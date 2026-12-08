// Test helpers: read an SSE response frame by frame and post JSON to the assistant service.
import { parseSse } from '../src/sse.mjs';

export async function streamFrames(response, onFrame) {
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
        if (onFrame) await onFrame(frame, frames);
      }
    }
  }
  return frames;
}

export function postJson(base, path, body) {
  return fetch(`${base}${path}`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify(body),
  });
}

export async function createSession(base) {
  return (await (await fetch(`${base}/v1/session`, { method: 'POST' })).json()).sessionId;
}
