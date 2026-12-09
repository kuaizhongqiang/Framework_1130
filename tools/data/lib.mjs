// Shared helpers for the data tooling. Zero dependencies, plain Node ESM.
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { dirname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Repo root derived from this file, so the scripts work from any cwd (npm scripts run in web/). */
export const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..', '..');
export const DEFAULT_CONFIG = join(REPO_ROOT, 'Assets', 'StreamingAssets', 'Config');
export const MANIFEST_NAME = 'manifest.json';

/** Normalise a Windows path to the forward-slash form used inside JSON. */
export function toPosix(path) {
  return path.split(sep).join('/');
}

/** Every `.json` under `root`, excluding the manifest itself and Unity `.meta` files. */
export function walkJson(root, skip = [MANIFEST_NAME]) {
  const found = [];
  const visit = (dir) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      if (entry.name.endsWith('.meta')) continue;
      const full = join(dir, entry.name);
      if (entry.isDirectory()) {
        visit(full);
        continue;
      }
      if (!entry.name.endsWith('.json')) continue;
      const rel = toPosix(relative(root, full));
      if (skip.includes(rel) || skip.includes(entry.name)) continue;
      found.push(rel);
    }
  };
  visit(root);
  found.sort();
  return found;
}

export function sha256(buffer) {
  return createHash('sha256').update(buffer).digest('hex');
}

/** `{path, bytes, sha256}` for one file, relative to `root`. */
export function fileEntry(root, rel) {
  const buffer = readFileSync(join(root, rel));
  return { path: rel, bytes: statSync(join(root, rel)).size, sha256: sha256(buffer) };
}

/** Stable data version derived from the file list (path + hash). */
export function computeDataVersion(files) {
  const seed = files.map((file) => `${file.path}:${file.sha256}`).join('\n');
  return sha256(Buffer.from(seed, 'utf8')).slice(0, 16);
}

export function readJson(path) {
  return JSON.parse(readFileSync(path, 'utf8'));
}

/** Compare two file lists by path set and per-file hash; returns human-readable diffs. */
export function diffFiles(expected, actual) {
  const problems = [];
  const byPath = new Map(actual.map((file) => [file.path, file]));

  for (const file of expected) {
    const other = byPath.get(file.path);
    if (other === undefined) {
      problems.push(`missing in manifest: ${file.path}`);
      continue;
    }
    if (other.sha256 !== file.sha256) {
      problems.push(`sha256 mismatch: ${file.path}`);
    } else if (other.bytes !== file.bytes) {
      problems.push(`bytes mismatch: ${file.path}`);
    }
    byPath.delete(file.path);
  }

  for (const leftover of byPath.keys()) {
    problems.push(`extra in manifest: ${leftover}`);
  }
  return problems;
}
