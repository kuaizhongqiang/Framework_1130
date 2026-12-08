#!/usr/bin/env node
// Soft lint for knowledge assets: ALWAYS exits 0, only prints [WARN].
// Content belongs to editors; the framework must never block them on style.
// Usage: node assistant/scripts/lint-knowledge.mjs [--dir <path>] [--json]
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { extname, join, relative, resolve } from 'node:path';
import { ROOT } from '../src/contract.mjs';

const args = process.argv.slice(2);
const valueOf = (flag, fallback) => {
  const index = args.indexOf(flag);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
};

const dir = resolve(valueOf('--dir', join(ROOT, 'knowledge')));
const asJson = args.includes('--json');
const EXT = new Set(['.md', '.txt', '.json']);
const MAX_BYTES = 512 * 1024;

const warnings = [];
const seen = new Map();

function decodeStrict(buffer) {
  try {
    return new TextDecoder('utf-8', { fatal: true }).decode(buffer);
  } catch {
    return null;
  }
}

function walk(current) {
  for (const name of readdirSync(current)) {
    if (name.startsWith('.') || name === 'node_modules') continue;
    const abs = join(current, name);
    const info = statSync(abs);
    if (info.isDirectory()) {
      walk(abs);
      continue;
    }
    if (!EXT.has(extname(name).toLowerCase())) continue;
    const rel = relative(dir, abs).split('\\').join('/');
    const count = (seen.get(name) ?? 0) + 1;
    seen.set(name, count);
    if (count > 1) warnings.push(`${rel}: duplicate file name "${name}" (search hits become ambiguous)`);
    if (info.size > MAX_BYTES) warnings.push(`${rel}: ${info.size} bytes exceeds the 512 KB soft limit`);

    const buffer = readFileSync(abs);
    const text = decodeStrict(buffer);
    if (text === null) {
      warnings.push(`${rel}: not valid UTF-8`);
      continue;
    }
    const firstLine = text.split('\n').find((line) => line.trim()) ?? '';
    if (!firstLine.trimStart().startsWith('#')) {
      warnings.push(`${rel}: first line is not a "# title" (search snippets will start mid-sentence)`);
    }
  }
}

if (!existsSync(dir)) {
  console.log(`[WARN] knowledge dir not found: ${dir} (nothing to lint)`);
  process.exit(0);
}

walk(dir);

if (asJson) {
  console.log(JSON.stringify({ dir, warnings, checked: seen.size }, null, 2));
} else if (warnings.length === 0) {
  console.log(`[OK] knowledge lint: ${seen.size} file(s), no warnings`);
} else {
  for (const warning of warnings) console.log(`[WARN] ${warning}`);
  console.log(`[WARN] knowledge lint: ${warnings.length} warning(s) in ${seen.size} file(s) (exit 0 by design)`);
}
process.exit(0);
