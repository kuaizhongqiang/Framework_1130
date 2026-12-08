#!/usr/bin/env node
// Web channel gate: contract <-> generated web types, artifact hygiene, shell coupling.
// Zero dependencies. Rule bodies live here; .github/scripts/check.mjs only invokes it.
// Usage: node .github/scripts/check-web.mjs [--self-test]
// Contract: Assets/Framework/Docs/design/web.md (planned), design/bridge.md §7

import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, relative } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const GENERATED = 'web/contracts/index.ts';
const BASE_TS = 'web/src/data/base.ts';

const failures = [];
const warnings = [];
const ok = (message) => console.log(`[OK] ${message}`);
const fail = (message) => {
  failures.push(message);
  console.log(`[FAIL] ${message}`);
};
const warn = (message) => {
  warnings.push(message);
  console.log(`[WARN] ${message}`);
};

function listFiles(dir, acc = []) {
  if (!existsSync(dir)) return acc;
  for (const name of readdirSync(dir)) {
    if (name === 'node_modules' || name === 'dist' || name === 'public') continue;
    const full = join(dir, name);
    const stat = statSync(full);
    if (stat.isDirectory()) listFiles(full, acc);
    else acc.push(full);
  }
  return acc;
}

function readText(path) {
  return readFileSync(path, 'utf8');
}

// ------------------------------------------------------------------ rule bodies

/** Generated web types must equal what the contract generates right now. */
export function checkGenerated(root = ROOT) {
  const generated = join(root, GENERATED);
  if (!existsSync(generated)) {
    fail(`${GENERATED} is missing (run: cd cli && npm run gen)`);
    return;
  }
  const genScript = join(root, 'cli', 'scripts', 'gen.mjs');
  if (!existsSync(genScript)) {
    fail('cli/scripts/gen.mjs is missing but the web gate is declared');
    return;
  }
  try {
    execFileSync(process.execPath, [genScript, '--check'], { cwd: root, encoding: 'utf8' });
    ok('web contract <-> generated types match (gen --check)');
  } catch (error) {
    const out = `${error.stdout ?? ''}${error.stderr ?? ''}`.trim();
    if (out) console.log(out.split('\n').map((line) => `  | ${line}`).join('\n'));
    fail('web contract drifted from generated types (run: cd cli && npm run gen)');
  }
}

/** Generated file must carry the do-not-edit banner and the four bridge names. */
export function checkBridgeNames(root = ROOT) {
  const path = join(root, GENERATED);
  if (!existsSync(path)) return;
  const text = readText(path);
  if (!text.includes('Do not edit.')) fail(`${GENERATED} lost its "Do not edit" banner`);
  for (const key of ['gameObject', 'entryMethod', 'pageHost', 'pageHostMethod']) {
    if (!text.includes(`${key}:`)) fail(`${GENERATED} is missing bridgeNames.${key} (four-name contract)`);
  }
  if (failures.length === 0) ok('generated types expose the four bridge names');
}

/** Runtime dependencies and build artifacts must never be tracked. */
export function checkArtifacts(root = ROOT) {
  let tracked = '';
  try {
    tracked = execFileSync('git', ['ls-files', '-z'], { cwd: root, encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 });
  } catch {
    warn('not a git repository; skipped artifact check');
    return;
  }
  const forbidden = tracked
    .split('\0')
    .filter(Boolean)
    .map((path) => path.split('\\').join('/'))
    .filter(
      (path) =>
        path.startsWith('web/node_modules/') ||
        path.startsWith('web/dist/') ||
        path.startsWith('web/public/unity/') ||
        path.startsWith('desktop/node_modules/') ||
        path.startsWith('desktop/release/') ||
        path.startsWith('BuildTools/'),
    );
  if (forbidden.length > 0) fail(`web/desktop artifacts must not be tracked: ${forbidden.slice(0, 5).join(', ')}`);
  else ok('no web/desktop artifact is tracked');
}

/** web/src must not import electron or hardcode paths the contract owns. */
export function checkSources(root = ROOT) {
  const srcDir = join(root, 'web', 'src');
  if (!existsSync(srcDir)) {
    warn('web/src does not exist yet; source rules skipped');
    return;
  }
  const files = listFiles(srcDir).filter((file) => /\.(ts|js|mjs)$/.test(file));
  let broken = false;
  for (const file of files) {
    const rel = relative(join(root, 'web'), file).split('\\').join('/');
    // Tests may spell URLs literally; the runtime path owner rule only covers product code.
    if (rel.endsWith('.test.ts')) continue;
    const text = readText(file);
    if (/from\s+['"]electron['"]|require\(\s*['"]electron['"]\s*\)/.test(text)) {
      fail(`shell coupling: ${rel} imports electron (use window.__frameworkShell)`);
      broken = true;
    }
    const streamingHits = text.match(/StreamingAssets/g) ?? [];
    if (streamingHits.length > 0 && `web/${rel}` !== BASE_TS) {
      fail(`path literal: ${rel} mentions StreamingAssets (only ${BASE_TS} may own it)`);
      broken = true;
    }
    if (/window\.__frameworkBridge/.test(text) && !rel.startsWith('src/unity/')) {
      fail(`bridge host literal outside web/src/unity: ${rel} (import BRIDGE_NAMES instead)`);
      broken = true;
    }
  }
  if (!broken) ok('web sources keep the shell boundary and single path owner');
}

/** A second, hand-maintained data copy must never appear under web/public. */
export function checkNoSecondData(root = ROOT) {
  if (existsSync(join(root, 'web', 'public', 'StreamingAssets'))) {
    fail('web/public/StreamingAssets exists: that would be a second data copy');
    return;
  }
  ok('no second StreamingAssets copy under web/public');
}

// ------------------------------------------------------------------- self test

function runSelfTest() {
  const sandbox = mkdtempSync(join(tmpdir(), 'check-web-'));
  try {
    mkdirSync(join(sandbox, 'web', 'src', 'unity'), { recursive: true });
    writeFileSync(join(sandbox, 'web', 'src', 'unity', 'bridge.ts'), "export const host = BRIDGE_NAMES.pageHost;\n", 'utf8');
    checkSources(sandbox);
    const positive = failures.length;

    // negative fixture: electron import + stray StreamingAssets literal
    writeFileSync(join(sandbox, 'web', 'src', 'bad.ts'), "import x from 'electron';\nconst p = 'StreamingAssets';\n", 'utf8');
    checkSources(sandbox);
    const negative = failures.length - positive;
    return { positive, negative };
  } finally {
    rmSync(sandbox, { recursive: true, force: true });
  }
}

if (process.argv.includes('--self-test')) {
  const result = runSelfTest();
  if (result.positive === 0 && result.negative >= 2) {
    console.log(`[OK] self-test: clean fixture 0 hits, seeded fixture ${result.negative} hits`);
    process.exit(0);
  }
  console.log(`[FAIL] self-test: clean=${result.positive} seeded=${result.negative} (expected 0 / >=2)`);
  process.exit(1);
}

checkGenerated();
checkBridgeNames();
checkArtifacts();
checkSources();
checkNoSecondData();

console.log('');
console.log(
  failures.length === 0
    ? `[gate] web PASS ${warnings.length} warning(s)`
    : `[gate] web FAIL ${failures.length}`,
);
process.exit(failures.length === 0 ? 0 : 1);
