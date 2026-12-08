#!/usr/bin/env node
// Static gate for the GitHub text channel. Zero dependencies.
// Usage: node .github/scripts/check.mjs [--ci]
// Maintenance: add new checks here, not in the workflow YAML.

import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const SKIP_DIRS = new Set([
  '.git', 'node_modules', 'Library', 'Temp', 'Logs', 'UserSettings', 'obj',
  '.plastic', 'Build', 'build', 'Builds', 'builds', '.vs', 'dist', 'bin',
]);
const TEXT_EXT = /\.(md|txt|ya?ml|json|cs|asmdef|asmref|shader|hlsl|css|js|mjs|cjs|ts|tsx|html)$/i;
const ASSET_EXT = /\.(cs|asmdef|asmref|scene|prefab|asset|mat|shader|shadergraph|unity)$/i;
const SCAN_ROOTS = ['AGENTS.md', 'CLAUDE.md', 'README.md', '.agents', '.github', 'Assets', 'ui-mockups'];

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

function git(args) {
  try {
    return execFileSync('git', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024 });
  } catch {
    return null;
  }
}

const inGit = existsSync(join(ROOT, '.git'))
  && (git(['rev-parse', '--is-inside-work-tree']) ?? '').trim() === 'true';

function trackedFiles() {
  const out = git(['ls-files', '-z']);
  return out.split('\0').filter(Boolean).map((path) => path.split('\\').join('/'));
}

function walk(relPath, acc) {
  const abs = join(ROOT, relPath);
  if (!existsSync(abs)) return acc;
  if (statSync(abs).isFile()) {
    acc.push(relPath.split('\\').join('/'));
    return acc;
  }
  for (const name of readdirSync(abs)) {
    if (SKIP_DIRS.has(name)) continue;
    walk(relPath ? `${relPath}/${name}` : name, acc);
  }
  return acc;
}

const tracked = inGit ? trackedFiles() : SCAN_ROOTS.flatMap((root) => walk(root, []));
// Git index may still list a file that has been removed from the worktree;
// skip such entries so the gate does not crash on ENOENT.
const missing = tracked.filter((file) => !existsSync(join(ROOT, file)));
if (missing.length) warn(`skip ${missing.length} tracked-but-missing file(s) (git index not yet refreshed)`);
const files = tracked.filter((file) => existsSync(join(ROOT, file)));

if (!inGit) warn('not a git repository; scanning text-channel whitelist only');
if (files.length === 0) fail('no files to check');

const buffers = new Map();
function bytes(file) {
  if (!buffers.has(file)) buffers.set(file, readFileSync(join(ROOT, file)));
  return buffers.get(file);
}
function text(file) {
  return bytes(file).toString('utf8');
}

// 1. Generated and project-local files must never be tracked.
if (inGit) {
  const forbidden = [
    /^Library\//, /^Temp\//, /^Logs\//, /^UserSettings\//, /^obj\//, /^\.plastic\//,
    /(^|\/)\.vs\//, /\.csproj$/i, /\.sln$/i, /\.apk$/i, /\.aab$/i, /\.unitypackage$/i,
  ];
  const bad = files.filter((file) => forbidden.some((re) => re.test(file)));
  if (bad.length) bad.forEach((file) => fail(`forbidden tracked path: ${file}`));
  else ok('no generated or project-local files are tracked');
}

// 2. Text files must be UTF-8 without BOM.
let encodingOk = true;
for (const file of files) {
  if (!TEXT_EXT.test(file)) continue;
  const buf = bytes(file);
  if (buf[0] === 0xef && buf[1] === 0xbb && buf[2] === 0xbf) {
    fail(`UTF-8 BOM: ${file}`);
    encodingOk = false;
    continue;
  }
  try {
    new TextDecoder('utf-8', { fatal: true }).decode(buf);
  } catch {
    fail(`invalid UTF-8: ${file}`);
    encodingOk = false;
  }
}
if (encodingOk) ok('text files are UTF-8 without BOM');

// 3. asmdef files must be valid JSON.
let asmdefOk = true;
for (const file of files.filter((name) => name.endsWith('.asmdef'))) {
  try {
    JSON.parse(text(file));
  } catch {
    fail(`invalid asmdef JSON: ${file}`);
    asmdefOk = false;
  }
}
if (asmdefOk) ok('all .asmdef files are valid JSON');

// 4. Unity assets under Assets/ must have a sibling .meta.
const assetFiles = files.filter((file) => file.startsWith('Assets/') && ASSET_EXT.test(file));
const missingMeta = assetFiles.filter((file) => !existsSync(join(ROOT, `${file}.meta`)));
if (missingMeta.length) missingMeta.forEach((file) => fail(`missing .meta for tracked asset: ${file}`));
else ok('tracked Unity assets have .meta');

// 5. CLAUDE.md must stay a pointer to AGENTS.md.
if (!existsSync(join(ROOT, 'CLAUDE.md'))) {
  fail('CLAUDE.md is missing');
} else {
  const source = readFileSync(join(ROOT, 'CLAUDE.md'), 'utf8');
  const nonEmpty = source.split(/\r?\n/).filter((line) => line.trim());
  if (!source.includes('AGENTS.md')) fail('CLAUDE.md must point to AGENTS.md');
  else if (nonEmpty.length > 6) fail(`CLAUDE.md must stay a pointer (found ${nonEmpty.length} non-empty lines)`);
  else ok('CLAUDE.md is a pointer to AGENTS.md');
}

// 6. No emoji in text files (arrows and typographic dashes are allowed).
const emoji = /[\u{1F000}-\u{1FAFF}\u{2600}-\u{26FF}\u{2700}-\u{27BF}\u{FE0F}]/u;
let emojiOk = true;
for (const file of files) {
  if (!TEXT_EXT.test(file)) continue;
  const match = text(file).match(emoji);
  if (match) {
    const cp = match[0].codePointAt(0).toString(16).toUpperCase();
    fail(`emoji found in ${file}: U+${cp}`);
    emojiOk = false;
  }
}
if (emojiOk) ok('no emoji in text files');

// 7. Business code must not call Debug.Log directly.
let logOk = true;
for (const file of files.filter((name) => name.endsWith('.cs') && !name.endsWith('/Log.cs'))) {
  if (/Debug\.(Log|LogWarning|LogError|LogException)/.test(text(file))) {
    fail(`direct Debug.Log outside Log.cs: ${file}`);
    logOk = false;
  }
}
if (logOk) ok('business code does not call Debug.Log directly');

// 8. .agents/README.md index must match the skill and note files.
function checkAgentsIndex() {
  const indexPath = '.agents/README.md';
  const absIndex = join(ROOT, indexPath);
  if (!existsSync(absIndex)) {
    warn('.agents/README.md is missing; skip index check');
    return;
  }
  const index = readFileSync(absIndex, 'utf8');
  let indexOk = true;
  for (const dir of ['skills', 'notes']) {
    const absDir = join(ROOT, '.agents', dir);
    if (!existsSync(absDir)) continue;
    const actual = readdirSync(absDir).filter((name) => name.endsWith('.md'));
    for (const name of actual) {
      if (!index.includes(`${dir}/${name}`)) {
        fail(`.agents/${dir}/${name} is not listed in .agents/README.md`);
        indexOk = false;
      }
    }
    const pattern = new RegExp(`${dir}/([A-Za-z0-9._-]+\\.md)`, 'g');
    for (const match of index.matchAll(pattern)) {
      if (!existsSync(join(absDir, match[1]))) {
        fail(`.agents/README.md references missing file: ${dir}/${match[1]}`);
        indexOk = false;
      }
    }
  }
  if (indexOk) ok('.agents index matches files');
}
checkAgentsIndex();

// 9. Obvious secrets must not be committed.
const secretPatterns = [
  /ghp_[A-Za-z0-9]{20,}/,
  /github_pat_[A-Za-z0-9_]{20,}/,
  /AKIA[0-9A-Z]{16}/,
  /-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----/,
];
let secretOk = true;
for (const file of files) {
  if (!TEXT_EXT.test(file) || file === '.github/scripts/check.mjs') continue;
  if (secretPatterns.some((re) => re.test(text(file)))) {
    fail(`possible secret in ${file}`);
    secretOk = false;
  }
}
if (secretOk) ok('no obvious secrets in text files');

// 10. ui-mockups gate. Rule bodies live in ui-mockups/tools/check-ui.mjs; this file only invokes it.
// Both the negative self-test and the full scan must exit 0. A missing script is a failure, never a skip.
function runUiGate() {
  const script = 'ui-mockups/tools/check-ui.mjs';
  const abs = join(ROOT, script);
  if (!existsSync(abs)) {
    fail(`ui gate script is missing: ${script}`);
    return;
  }
  for (const args of [['--self-test'], []]) {
    const label = `node ${script}${args.length ? ` ${args.join(' ')}` : ''}`;
    const res = spawnSync(process.execPath, [abs, ...args], { cwd: ROOT, encoding: 'utf8' });
    const out = `${res.stdout ?? ''}${res.stderr ?? ''}`.trimEnd();
    if (out) console.log(out.split('\n').map((line) => `  | ${line}`).join('\n'));
    if (res.status !== 0) {
      fail(`ui gate failed: ${label} (exit ${res.status ?? 'null'})`);
      return;
    }
  }
  ok('ui-mockups gate passed (self-test + full scan)');
}
runUiGate();

// 11. cli gate. Rule bodies live in .github/scripts/check-cli.mjs (contract <-> generated TS <-> generated C# <-> handlers).
// A missing cli/ tree is a failure once the channel is declared: artifacts exist but the gate does not.
function runCliGate() {
  const script = '.github/scripts/check-cli.mjs';
  const abs = join(ROOT, script);
  if (!existsSync(abs)) {
    fail(`cli gate script is missing: ${script}`);
    return;
  }
  if (!existsSync(join(ROOT, 'cli'))) {
    fail('cli/ tree is missing but the cli gate is declared');
    return;
  }
  const res = spawnSync(process.execPath, [abs], { cwd: ROOT, encoding: 'utf8' });
  const out = `${res.stdout ?? ''}${res.stderr ?? ''}`.trimEnd();
  if (out) console.log(out.split('\n').map((line) => `  | ${line}`).join('\n'));
  if (res.status !== 0) {
    fail(`cli gate failed: node ${script} (exit ${res.status ?? 'null'})`);
    return;
  }
  ok('cli gate passed (contract / ts / c# / handlers / artifacts)');
}
runCliGate();

// 12. web gate. Rule bodies live in .github/scripts/check-web.mjs (contract <-> generated web types,
// artifact hygiene, shell boundary). Declared channel: a missing script is a failure, never a skip.
function runWebGate() {
  const script = '.github/scripts/check-web.mjs';
  const abs = join(ROOT, script);
  if (!existsSync(abs)) {
    fail(`web gate script is missing: ${script}`);
    return;
  }
  for (const args of [['--self-test'], []]) {
    const label = `node ${script}${args.length ? ` ${args.join(' ')}` : ''}`;
    const res = spawnSync(process.execPath, [abs, ...args], { cwd: ROOT, encoding: 'utf8' });
    const out = `${res.stdout ?? ''}${res.stderr ?? ''}`.trimEnd();
    if (out) console.log(out.split('\n').map((line) => `  | ${line}`).join('\n'));
    if (res.status !== 0) {
      fail(`web gate failed: ${label} (exit ${res.status ?? 'null'})`);
      return;
    }
  }
  ok('web gate passed (contract / generated / artifacts / shell boundary)');
}
runWebGate();

// 13. assistant gate. Rule bodies live in .github/scripts/check-assistant.mjs
// (contract <-> generated schema/web types <-> server routes <-> tool registry).
// Both the negative self-test and the full scan must exit 0; a missing script is a failure.
function runAssistantGate() {
  const script = '.github/scripts/check-assistant.mjs';
  const abs = join(ROOT, script);
  if (!existsSync(abs)) {
    fail(`assistant gate script is missing: ${script}`);
    return;
  }
  for (const args of [['--self-test'], []]) {
    const label = `node ${script}${args.length ? ` ${args.join(' ')}` : ''}`;
    const res = spawnSync(process.execPath, [abs, ...args], { cwd: ROOT, encoding: 'utf8' });
    const out = `${res.stdout ?? ''}${res.stderr ?? ''}`.trimEnd();
    if (out) console.log(out.split('\n').map((line) => `  | ${line}`).join('\n'));
    if (res.status !== 0) {
      fail(`assistant gate failed: ${label} (exit ${res.status ?? 'null'})`);
      return;
    }
  }
  ok('assistant gate passed (contract / generated / routes / registry)');
}
runAssistantGate();

console.log('');
if (failures.length) {
  console.log(`[FAIL] gate: ${failures.length} blocking issue(s)`);
  process.exit(1);
}
console.log(`[OK] gate: passed (${warnings.length} warning(s))`);
