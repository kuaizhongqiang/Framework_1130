#!/usr/bin/env node
// Generate (or verify) Assets/StreamingAssets/Config/manifest.json.
//
// Rules (design/ui-schema.md §2, data-schema.md §4.1):
// - the manifest never lists itself, nor any Unity `.meta` file;
// - `files[]` covers every `.json` under Config/;
// - `dataVersion` is derived from the file list, so a changed file always bumps it.
//
// Usage:
//   node tools/data/gen-manifest.mjs [--config <dir>] [--check]
//   --check  compare only, exit 1 on any drift (wired into predev / prebuild)
import { existsSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import {
  computeDataVersion,
  DEFAULT_CONFIG,
  diffFiles,
  fileEntry,
  MANIFEST_NAME,
  readJson,
  walkJson,
} from './lib.mjs';

function parseArgs(argv) {
  const options = { config: DEFAULT_CONFIG, check: false };
  for (let index = 0; index < argv.length; index += 1) {
    const arg = argv[index];
    if (arg === '--check') options.check = true;
    else if (arg === '--config') options.config = argv[++index] ?? DEFAULT_CONFIG;
    else if (arg.startsWith('--config=')) options.config = arg.slice('--config='.length);
  }
  return options;
}

function buildFiles(configDir) {
  return walkJson(configDir).map((rel) => fileEntry(configDir, rel));
}

function main() {
  const { config, check } = parseArgs(process.argv.slice(2));
  if (!existsSync(config)) {
    console.error(`[FAIL] config dir not found: ${config}`);
    process.exit(2);
  }

  const files = buildFiles(config);
  if (files.length === 0) {
    console.error(`[FAIL] no data files under ${config}`);
    process.exit(2);
  }

  const manifestPath = join(config, MANIFEST_NAME);
  const next = { schemaVersion: 1, dataVersion: computeDataVersion(files), files };

  if (check) {
    if (!existsSync(manifestPath)) {
      console.error(`[FAIL] manifest missing: ${manifestPath} (run without --check)`);
      process.exit(1);
    }
    const current = readJson(manifestPath);
    const problems = diffFiles(files, Array.isArray(current.files) ? current.files : []);
    if (problems.length > 0) {
      console.error('[FAIL] manifest is stale:');
      for (const problem of problems) console.error(`  - ${problem}`);
      console.error('  run: node tools/data/gen-manifest.mjs');
      process.exit(1);
    }
    console.log(`[OK] manifest up to date: ${files.length} files, dataVersion ${current.dataVersion}`);
    return;
  }

  writeFileSync(manifestPath, `${JSON.stringify(next, null, 2)}\n`, 'utf8');
  console.log(`[OK] wrote ${manifestPath}: ${files.length} files, dataVersion ${next.dataVersion}`);
}

main();
