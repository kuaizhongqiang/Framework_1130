#!/usr/bin/env node
// One-way sha256 reconciliation between the authoritative side (Assets) and the dispatched
// copy (web/public). Plan §3.7 rule 3: read `baked/manifest.json`, never scan directories,
// and skip `*.meta` entirely (Unity generates those; they exist only on the Assets side).
//
// Usage:
//   node tools/model/check-sync.mjs [--baked Assets/Art/Models/baked] [--web web/public]
import { createHash } from 'node:crypto';
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

function sha256(path) {
  return createHash('sha256').update(readFileSync(path)).digest('hex');
}

function parseArgs(argv) {
  const options = { baked: 'Assets/Art/Models/baked', web: 'web/public' };
  for (let index = 0; index < argv.length; index += 1) {
    if (argv[index] === '--baked') options.baked = argv[index + 1];
    else if (argv[index] === '--web') options.web = argv[index + 1];
  }
  return options;
}

function main() {
  const options = parseArgs(process.argv.slice(2));
  const manifestPath = join(options.baked, 'manifest.json');
  if (!existsSync(manifestPath)) {
    console.error(`[FAIL] 缺少 ${manifestPath}（先跑 import-demo / build-models）`);
    process.exit(2);
  }

  const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
  const problems = [];

  for (const file of manifest.files ?? []) {
    const authoritative = join(options.baked, file.baked);
    const dispatched = join(options.web, file.path);
    if (!existsSync(authoritative)) {
      problems.push(`权威侧缺失：${file.baked}`);
      continue;
    }
    if (!existsSync(dispatched)) {
      problems.push(`派发侧缺失：${file.path}`);
      continue;
    }
    const left = sha256(authoritative);
    const right = sha256(dispatched);
    if (left !== right) problems.push(`sha256 不一致：${file.baked} ↔ ${file.path}`);
    else if (left !== file.sha256) problems.push(`清单记录过期：${file.baked}`);
  }

  for (const entry of manifest.env ?? []) {
    const authoritative = join('Assets/Art/Models', entry.path);
    const dispatched = join(options.web, entry.path);
    if (!existsSync(authoritative) || !existsSync(dispatched)) {
      problems.push(`环境图缺失：${entry.path}`);
      continue;
    }
    if (sha256(authoritative) !== sha256(dispatched)) problems.push(`环境图不一致：${entry.path}`);
  }

  if (problems.length > 0) {
    for (const problem of problems) console.error(`[FAIL] ${problem}`);
    process.exit(1);
  }

  const count = (manifest.files ?? []).length + (manifest.env ?? []).length;
  console.log(`[OK] 两侧一致：${count} 个产物 sha256 全对（已排除 *.meta）`);
}

main();
