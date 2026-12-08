import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig, providerFromEnv } from '../src/config.mjs';
import { loadEnvFile, parseEnvFile } from '../src/env.mjs';
import { resolveModel } from '../src/model/resolve.mjs';

test('parseEnvFile handles comments, quotes, blanks and malformed lines', () => {
  const parsed = parseEnvFile(
    [
      '# comment',
      '',
      'ASSISTANT_API_KEY=sk-test',
      'QUOTED="a b"',
      "SINGLE='x=y'",
      'BAD LINE',
      '=novalue',
      '1NUM=no',
      'EMPTY=',
    ].join('\n'),
  );
  assert.deepEqual(parsed, {
    ASSISTANT_API_KEY: 'sk-test',
    QUOTED: 'a b',
    SINGLE: 'x=y',
    EMPTY: '',
  });
});

test('loadEnvFile fills only missing variables and never overrides the process env', () => {
  const dir = mkdtempSync(join(tmpdir(), 'assistant-env-'));
  try {
    const file = join(dir, '.env');
    writeFileSync(file, 'ASSISTANT_API_KEY=from-file\nASSISTANT_MODEL=model-from-file\n', 'utf8');
    const env = { ASSISTANT_API_KEY: 'from-process' };
    const injected = loadEnvFile({ env, file });
    assert.equal(injected.ASSISTANT_MODEL, 'model-from-file');
    assert.equal(env.ASSISTANT_API_KEY, 'from-process');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('providerFromEnv builds a deepseek block without copying the secret', () => {
  const block = providerFromEnv({
    ASSISTANT_PROVIDER: 'deepseek',
    ASSISTANT_MODEL: 'deepseek-flash',
    ASSISTANT_BASE_URL: 'https://api.deepseek.com/v1',
    ASSISTANT_API_KEY: 'sk-should-not-be-copied',
  });
  assert.equal(block.activeProvider, 'deepseek');
  assert.equal(block.defaultModel, 'deepseek-flash');
  const provider = block.providers.deepseek;
  assert.equal(provider.protocol, 'openai-completions');
  assert.equal(provider.apiKeyEnv, 'ASSISTANT_API_KEY');
  assert.equal(JSON.stringify(block).includes('sk-should-not-be-copied'), false, 'the key stays in env only');
});

test('loadConfig picks the env provider when config.json declares none', () => {
  const dir = mkdtempSync(join(tmpdir(), 'assistant-env-config-'));
  try {
    const config = loadConfig({
      LOCALAPPDATA: dir,
      ASSISTANT_PROVIDER: 'deepseek',
      ASSISTANT_MODEL: 'deepseek-flash',
      ASSISTANT_BASE_URL: 'https://api.deepseek.com/v1',
      ASSISTANT_API_KEY: 'sk-test',
    });
    assert.equal(config.activeProvider, 'deepseek');
    assert.equal(config.defaultModel, 'deepseek-flash');
    // The key is read from the environment at call time, never stored on the config.
    assert.equal('apiKey' in config, false);
    const resolved = resolveModel(config, { env: { ASSISTANT_API_KEY: 'sk-test' } });
    assert.equal(resolved.model?.id, 'deepseek-flash');
    assert.equal(resolved.model?.endpoint, 'https://api.deepseek.com/v1/chat/completions');
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('env provider without a key still resolves to no_provider (never a fake model)', () => {
  const dir = mkdtempSync(join(tmpdir(), 'assistant-env-nokey-'));
  try {
    const config = loadConfig({
      LOCALAPPDATA: dir,
      ASSISTANT_PROVIDER: 'deepseek',
      ASSISTANT_MODEL: 'deepseek-flash',
    });
    assert.equal(config.activeProvider, 'deepseek');
    assert.equal('apiKey' in config, false);
    const resolved = resolveModel(config, { env: {} });
    assert.equal(resolved.code, 'assistant.no_provider');
    assert.match(resolved.detail ?? '', /API key/i);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
