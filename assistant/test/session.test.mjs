import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { createSessionStore, isSessionId } from '../src/session.mjs';

function withStore(run) {
  const dir = mkdtempSync(join(tmpdir(), 'assistant-sessions-'));
  try {
    return run(createSessionStore({ dir, maxTurns: 4 }), dir);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
}

test('create makes a valid id and a first seq-1 event', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    assert.equal(isSessionId(sessionId), true);
    const page = sessions.read(sessionId);
    assert.equal(page.events.length, 1);
    assert.equal(page.events[0].seq, 1);
    assert.equal(page.events[0].type, 'session');
  });
});

test('append keeps seq strictly increasing and never rewrites earlier lines', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    const second = sessions.append(sessionId, { type: 'user', text: 'a' });
    const third = sessions.append(sessionId, { type: 'assistant', text: 'b' });
    assert.equal(second.seq, 2);
    assert.equal(third.seq, 3);
    const page = sessions.read(sessionId);
    assert.deepEqual(page.events.map((event) => event.seq), [1, 2, 3]);
  });
});

test('read pages backwards from before and reports hasMore', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    for (let index = 0; index < 5; index += 1) sessions.append(sessionId, { type: 'user', text: `m${index}` });
    const tail = sessions.read(sessionId, { limit: 3 });
    assert.deepEqual(tail.events.map((event) => event.seq), [4, 5, 6]);
    assert.equal(tail.hasMore, true);
    const earlier = sessions.read(sessionId, { before: 4, limit: 3 });
    assert.deepEqual(earlier.events.map((event) => event.seq), [1, 2, 3]);
  });
});

test('history returns chat messages in order and respects maxTurns window', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    for (let index = 0; index < 6; index += 1) {
      sessions.append(sessionId, { type: 'user', text: `u${index}` });
      sessions.append(sessionId, { type: 'assistant', text: `a${index}` });
    }
    const history = sessions.history(sessionId);
    assert.equal(history.length, 8); // maxTurns 4 => 8 messages
    assert.deepEqual(history[0], { role: 'user', content: 'u2' });
    assert.deepEqual(history.at(-1), { role: 'assistant', content: 'a5' });
  });
});

test('usage sums tokens and flags estimates', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    sessions.append(sessionId, { type: 'usage', in: 10, out: 5, cacheHit: 4, cacheMiss: 6, estimated: false });
    sessions.append(sessionId, { type: 'usage', in: 2, out: 1, cacheHit: 0, cacheMiss: 2, estimated: true });
    assert.deepEqual(sessions.usage(sessionId), { in: 12, out: 6, cacheHit: 4, cacheMiss: 8, estimated: true });
  });
});

test('remove deletes the file and reports existence', () => {
  withStore((sessions) => {
    const sessionId = sessions.create();
    assert.equal(sessions.exists(sessionId), true);
    assert.equal(sessions.remove(sessionId), true);
    assert.equal(sessions.exists(sessionId), false);
    assert.equal(sessions.remove(sessionId), false);
    assert.equal(sessions.read(sessionId), null);
  });
});
