import { describe, expect, it } from 'vitest';
import { emptyStats, parseUpstream, serializeDownstream, shouldSend, MIN_FRAME_INTERVAL_MS } from './envelope';
import { parseBuildInfo } from './buildInfo';

describe('envelope', () => {
  it('accepts a boot.ready with empty payload', () => {
    const result = parseUpstream('{"v":1,"type":"boot.ready","payload":{}}');
    expect(result.ok).toBe(true);
    if (result.ok) expect(result.envelope.type).toBe('boot.ready');
  });

  it('treats wrong version / missing payload / bad json as malformed', () => {
    for (const raw of ['{"v":2,"type":"boot.ready","payload":{}}', '{"v":1,"type":"boot.ready"}', 'not-json']) {
      const result = parseUpstream(raw);
      expect(result.ok, raw).toBe(false);
      if (!result.ok) expect(result.reason, raw).toBe('malformed');
    }
  });

  it('counts an unregistered type as unknown, not malformed', () => {
    const result = parseUpstream('{"v":1,"type":"room.entered","payload":{}}');
    expect(result.ok).toBe(false);
    if (!result.ok) expect(result.reason).toBe('unknown');
  });

  it('rejects a known type that misses a required payload field', () => {
    const result = parseUpstream('{"v":1,"type":"hud.panel.confirm","payload":{}}');
    expect(result.ok).toBe(false);
  });

  it('serializes downstream with an optional id', () => {
    expect(serializeDownstream('step.next', { stepId: 'a' })).toBe('{"v":1,"type":"step.next","payload":{"stepId":"a"}}');
    expect(serializeDownstream('step.next', {}, 'c:1')).toBe('{"v":1,"type":"step.next","payload":{},"id":"c:1"}');
  });

  it('drops duplicates and throttles within the frame window', () => {
    const json = serializeDownstream('app.pause', { paused: true });
    expect(shouldSend(undefined, json, 1000)).toEqual({ send: true, duplicate: false, throttled: false });
    expect(shouldSend({ lastSentAt: 1000, lastPayload: json }, json, 1100)).toEqual({
      send: false,
      duplicate: true,
      throttled: false,
    });
    expect(shouldSend({ lastSentAt: 1000, lastPayload: 'other' }, json, 1000 + MIN_FRAME_INTERVAL_MS - 1)).toEqual({
      send: false,
      duplicate: false,
      throttled: true,
    });
  });

  it('starts every counter at zero', () => {
    expect(emptyStats()).toEqual({ sent: 0, dropped: 0, unattached: 0, malformed: 0, unknown: 0 });
  });
});

describe('buildInfo', () => {
  it('whitelists the four known fields and falls back for name/buildPath', () => {
    expect(parseBuildInfo({ name: 'WebGL', buildPath: 'Build', buildStamp: 'abc', extra: 1 }, 'framework')).toEqual({
      name: 'WebGL',
      buildPath: 'Build',
      buildStamp: 'abc',
    });
    expect(parseBuildInfo({}, 'framework')).toEqual({ name: 'framework', buildPath: 'Build', buildStamp: '' });
    expect(parseBuildInfo('nope', 'framework')).toBeNull();
  });
});
