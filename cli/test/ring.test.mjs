import assert from 'node:assert/strict';
import test from 'node:test';
import { Ring } from '../src/core/ring.mjs';

test('ring pushes monotonic seq and reads by cursor', () => {
  const ring = new Ring(10);
  assert.equal(ring.push({ a: 1 }), 1);
  assert.equal(ring.push({ a: 2 }), 2);
  const page = ring.since(0);
  assert.deepEqual(page.items, [{ a: 1 }, { a: 2 }]);
  assert.equal(page.cursor, 2);
  assert.equal(page.overflow, false);

  const second = ring.since(1);
  assert.deepEqual(second.items, [{ a: 2 }]);
  assert.equal(second.cursor, 2);
});

test('ring drops oldest entries beyond the limit and reports overflow', () => {
  const ring = new Ring(3);
  for (let i = 0; i < 5; i += 1) ring.push({ i });
  assert.equal(ring.size(), 3);
  assert.equal(ring.dropped, 2);

  const fresh = ring.since(0); // cursor 0 means "give me everything I can"
  assert.equal(fresh.overflow, false);
  assert.equal(fresh.items.length, 3);

  const behind = ring.since(1); // seq 2 was evicted
  assert.equal(behind.overflow, true);
  assert.deepEqual(behind.items, [{ i: 2 }, { i: 3 }, { i: 4 }]);
});

test('empty ring keeps the cursor stable', () => {
  const ring = new Ring(3);
  const page = ring.since(7);
  assert.deepEqual(page.items, []);
  assert.equal(page.cursor, 7);
  assert.equal(page.overflow, false);
});
