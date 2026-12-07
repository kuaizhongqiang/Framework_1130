import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { CHANNELS, COMMANDS, ERROR_CODES, EVENTS, PROTOCOL, SCHEMA_VERSION } from '../src/schema/cli.gen.mjs';

const CONTRACT_PATH = fileURLToPath(new URL('../../contracts/bridge.json', import.meta.url));
const contract = JSON.parse(readFileSync(CONTRACT_PATH, 'utf8'));

const cliMessages = contract.messages.filter((message) => message.channel === 'cli' || message.channel === 'both');
const downstream = cliMessages.filter((message) => message.dir === 'downstream');
const upstream = cliMessages.filter((message) => message.dir === 'upstream');

test('generated protocol and schema versions follow the contract', () => {
  assert.equal(PROTOCOL, contract.envelope.v.value);
  assert.equal(SCHEMA_VERSION, contract.schemaVersion);
  assert.deepEqual(CHANNELS, contract.channels);
});

test('generated command set matches every cli downstream message', () => {
  assert.deepEqual(Object.keys(COMMANDS).sort(), downstream.map((message) => message.type).sort());
  for (const message of downstream) {
    const badge = COMMANDS[message.type];
    assert.equal(badge.kind, message.kind);
    assert.equal(badge.permission, message.permission);
    assert.equal(badge.channel, message.channel);
    assert.equal(badge.requiresId, Boolean(message.requiresId));
  }
});

test('generated event set matches every cli upstream message', () => {
  assert.deepEqual(Object.keys(EVENTS).sort(), upstream.map((message) => message.type).sort());
});

test('error codes are generated verbatim and stay snake_case', () => {
  assert.deepEqual(ERROR_CODES, contract.errorCodes);
  for (const code of ERROR_CODES) assert.match(code, /^[a-z][a-z0-9_]*$/);
});

test('command.result and error.report carry a string code (Q-CLI-03)', () => {
  for (const type of ['command.result', 'error.report']) {
    const message = contract.messages.find((item) => item.type === type);
    assert.equal(message.payload.code, 'string');
  }
});

test('every message declares a channel from the contract vocabulary', () => {
  for (const message of contract.messages) {
    assert.ok(contract.channels.includes(message.channel), `${message.type} has bad channel ${message.channel}`);
  }
});
