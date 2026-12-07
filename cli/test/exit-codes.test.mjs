import assert from 'node:assert/strict';
import test from 'node:test';
import { EXIT, exitCodeForErrorCode } from '../src/core/protocol.mjs';

test('failed commands never map to exit 0', () => {
  for (const code of ['unknown_command', 'missing_param', 'bad_param', 'not_ready', 'permission_denied', 'pending', 'timeout', 'exception', 'step_mismatch', 'duplicate_editor']) {
    assert.notEqual(exitCodeForErrorCode(code), EXIT.ok, `${code} must not exit 0`);
  }
});

test('stable codes map to the documented exit codes', () => {
  assert.equal(exitCodeForErrorCode('unknown_command'), EXIT.usage);
  assert.equal(exitCodeForErrorCode('bad_param'), EXIT.usage);
  assert.equal(exitCodeForErrorCode('pending'), EXIT.timeout);
  assert.equal(exitCodeForErrorCode('timeout'), EXIT.timeout);
  assert.equal(exitCodeForErrorCode('not_ready'), EXIT.unreachable);
  assert.equal(exitCodeForErrorCode('duplicate_editor'), EXIT.unreachable);
  assert.equal(exitCodeForErrorCode('permission_denied'), EXIT.denied);
  assert.equal(exitCodeForErrorCode('step_mismatch'), EXIT.assertion);
  assert.equal(exitCodeForErrorCode('exception'), 1);
});
