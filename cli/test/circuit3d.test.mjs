import assert from 'node:assert/strict';
import test from 'node:test';
import { operate, OP_KINDS } from '../src/commands/circuit3d.mjs';
import { EXIT } from '../src/core/protocol.mjs';

function fakeClient(result = { ok: true, code: 'ok', message: '', data: undefined }) {
  const calls = [];
  return {
    calls,
    async command(type, payload, options) {
      calls.push({ type, payload, options });
      return result;
    },
  };
}

test('circuit3d operate sends element id and opKind through the contract command', async () => {
  const client = fakeClient();
  const previousLog = console.log;
  const lines = [];
  console.log = (line) => lines.push(String(line));
  try {
    assert.equal(await operate(client, { json: true, instance: 'ed1', wait: true, timeoutMs: 3000 }, ['1', 'SwitchClose']), EXIT.ok);
  } finally {
    console.log = previousLog;
  }
  assert.equal(client.calls.length, 1);
  assert.equal(client.calls[0].type, 'circuit3d.operate');
  assert.deepEqual(client.calls[0].payload, { id: 1, opKind: 'SwitchClose' });
  assert.equal(client.calls[0].options.instance, 'ed1');
  assert.deepEqual(OP_KINDS, ['SwitchClose', 'SwitchOpen', 'ButtonPress', 'ButtonRelease', 'FrReset']);
});

test('circuit3d operate rejects malformed arguments before contacting Unity', async () => {
  for (const args of [[], ['abc', 'SwitchClose'], ['1', 'Jump'], ['1']]) {
    const client = fakeClient();
    const stderrWrite = process.stderr.write;
    process.stderr.write = () => true;
    let code;
    try {
      code = await operate(client, { json: true }, args);
    } finally {
      process.stderr.write = stderrWrite;
    }
    assert.equal(code, EXIT.usage);
    assert.equal(client.calls.length, 0);
  }
});

test('circuit3d operate maps a rejected command code to its exit code', async () => {
  const client = fakeClient({ ok: false, code: 'not_ready', message: 'circuit3d is not ready' });
  const stderrWrite = process.stderr.write;
  process.stderr.write = () => true;
  let code;
  try {
    code = await operate(client, { json: true }, ['10', 'ButtonPress']);
  } finally {
    process.stderr.write = stderrWrite;
  }
  assert.equal(code, EXIT.unreachable);
});
