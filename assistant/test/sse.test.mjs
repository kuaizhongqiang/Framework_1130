import assert from 'node:assert/strict';
import test from 'node:test';
import { encodeSse, parseSse } from '../src/sse.mjs';

test('encodeSse emits the contract frame shape', () => {
  assert.equal(encodeSse('message.delta', { text: 'hi' }), 'event: message.delta\ndata: {"text":"hi"}\n\n');
});

test('parseSse round-trips multiple frames and skips comments', () => {
  const body = `: comment\n\n${encodeSse('turn.start', { turnId: 't-1' })}${encodeSse('message.delta', { text: 'a' })}${encodeSse('message.done', { finishReason: 'stop', usage: { in: 1, out: 2 }, sources: [] })}`;
  const frames = parseSse(body);
  assert.deepEqual(frames.map((frame) => frame.event), ['turn.start', 'message.delta', 'message.done']);
  assert.equal(frames[0].data.turnId, 't-1');
  assert.equal(frames[2].data.finishReason, 'stop');
});

test('parseSse tolerates CRLF and multi-line data', () => {
  const frames = parseSse('event: x\r\ndata: {"a":\r\ndata: 1}\r\n\r\n');
  assert.equal(frames.length, 1);
  assert.deepEqual(frames[0].data, { a: 1 });
});
