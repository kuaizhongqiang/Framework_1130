import assert from 'node:assert/strict';
import test from 'node:test';
import { decodeNdjson, encodeNdjson } from '../src/core/ndjson.mjs';

test('ndjson round-trips values', () => {
  const values = [{ id: 'a' }, { id: 'b', nested: { ok: true } }];
  const text = encodeNdjson(values);
  assert.equal(text, '{"id":"a"}\n{"id":"b","nested":{"ok":true}}\n');
  assert.deepEqual(decodeNdjson(text), values);
});

test('empty page encodes to an empty body', () => {
  assert.equal(encodeNdjson([]), '');
  assert.deepEqual(decodeNdjson(''), []);
});

test('a truncated trailing line is dropped, complete lines survive', () => {
  const text = '{"id":"a"}\n{"id":"b"}\n{"id":"c","na';
  assert.deepEqual(decodeNdjson(text), [{ id: 'a' }, { id: 'b' }]);
});

test('a body truncated in the middle of a multibyte character is dropped', () => {
  const good = encodeNdjson([{ note: 'hi' }]);
  const broken = good + '{"note":"\u4f60';
  assert.deepEqual(decodeNdjson(broken), [{ note: 'hi' }]);
});
