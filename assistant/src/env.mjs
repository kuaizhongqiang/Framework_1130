// Minimal .env loader (zero dependencies). Only fills variables that are not already set,
// so a real process environment always wins. `.env` is never shipped to the web bundle.
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { ROOT } from './contract.mjs';

export const ENV_FILE = 'ASSISTANT_ENV_FILE';

/** Parse `KEY=VALUE` lines; ignores blanks and `#` comments; strips one pair of quotes. */
export function parseEnvFile(text) {
  const out = {};
  for (const raw of String(text ?? '').split(/\r?\n/)) {
    const line = raw.trim();
    if (!line || line.startsWith('#')) continue;
    const eq = line.indexOf('=');
    if (eq <= 0) continue;
    const key = line.slice(0, eq).trim();
    if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(key)) continue;
    let value = line.slice(eq + 1).trim();
    if ((value.startsWith('"') && value.endsWith('"')) || (value.startsWith("'") && value.endsWith("'"))) {
      value = value.slice(1, -1);
    }
    out[key] = value;
  }
  return out;
}

export function envFilePath(env = process.env) {
  const explicit = env[ENV_FILE];
  return explicit && explicit.trim() ? explicit : join(ROOT, '.env');
}

/**
 * Load the env file into `process.env` without overriding existing values.
 * Returns the parsed map so callers can report what was read (never the values).
 */
export function loadEnvFile({ env = process.env, file = envFilePath(env) } = {}) {
  if (!existsSync(file)) return {};
  let parsed;
  try {
    parsed = parseEnvFile(readFileSync(file, 'utf8'));
  } catch {
    return {};
  }
  for (const [key, value] of Object.entries(parsed)) {
    if (env[key] === undefined) env[key] = value;
  }
  return parsed;
}
