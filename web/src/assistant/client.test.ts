import { describe, expect, it } from 'vitest';
import { parseSseChunk } from './client';

describe('parseSseChunk', () => {
  it('parses complete frames and keeps the remainder', () => {
    const buffer = 'event: turn.start\ndata: {"turnId":"t-1"}\n\nevent: message.delta\ndata: {"text":"你';
    const { frames, rest } = parseSseChunk(buffer);
    expect(frames).toHaveLength(1);
    expect(frames[0].event).toBe('turn.start');
    expect(frames[0].data).toEqual({ turnId: 't-1' });
    expect(rest).toBe('event: message.delta\ndata: {"text":"你');
  });

  it('tolerates CRLF and multi-line data', () => {
    const { frames } = parseSseChunk('event: usage\r\ndata: {"in":1,\r\ndata: "out":2}\r\n\r\n');
    expect(frames).toHaveLength(1);
    expect(frames[0].data).toEqual({ in: 1, out: 2 });
  });

  it('keeps malformed payloads visible instead of dropping the frame', () => {
    const { frames } = parseSseChunk('event: message.delta\ndata: {oops\n\n');
    expect(frames[0].event).toBe('message.delta');
    expect(frames[0].data).toEqual({ raw: '{oops' });
  });

  it('ignores comment-only blocks and fields without an event name', () => {
    expect(parseSseChunk(': keepalive\n\ndata: {"x":1}\n\n').frames).toHaveLength(0);
  });
});
