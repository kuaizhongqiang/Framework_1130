// port.json lives outside the repository: the service owns it, Unity and the
// CLI client only read it (design/cli.md §4).

import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';
import { ENV_STATE_DIR } from './protocol.mjs';

export function stateDir() {
  const override = process.env[ENV_STATE_DIR];
  if (override) return override;
  if (process.platform === 'win32') {
    const base = process.env.LOCALAPPDATA || join(homedir(), 'AppData', 'Local');
    return join(base, 'Framework1130', 'cli');
  }
  return join(homedir(), '.framework1130', 'cli');
}

export function portFilePath() {
  return join(stateDir(), 'port.json');
}

export function writePortFile(data) {
  const dir = stateDir();
  mkdirSync(dir, { recursive: true });
  const file = portFilePath();
  writeFileSync(file, JSON.stringify(data, null, 2) + '\n', 'utf8');
  return file;
}

export function readPortFile() {
  const file = portFilePath();
  if (!existsSync(file)) return null;
  try {
    const parsed = JSON.parse(readFileSync(file, 'utf8'));
    return parsed && typeof parsed === 'object' ? parsed : null;
  } catch {
    return null;
  }
}

export function clearPortFile() {
  const file = portFilePath();
  if (!existsSync(file)) return;
  try {
    rmSync(file);
  } catch {
    // best effort: a stale port.json is tolerated, /health decides
  }
}
