#!/usr/bin/env node
// CLI channel gate: contract <-> generated TS <-> generated C# <-> handler registry,
// plus "artifacts never tracked". Zero dependencies.
// Usage: node .github/scripts/check-cli.mjs
// Contract: Assets/Framework/Docs/design/cli.md §13

import { execFileSync } from 'node:child_process';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const CONTRACT = join(ROOT, 'contracts', 'bridge.json');
const TS_GEN = join(ROOT, 'cli', 'src', 'schema', 'cli.gen.mjs');
const CS_GEN = join(ROOT, 'Assets', 'Framework', 'Cli', 'CliGen.cs');
const CLI_SRC = join(ROOT, 'Assets', 'Framework', 'Cli');

// Commands owned by the web bridge (no CLI handler expected in v1).
const BRIDGE_OWNED = new Set(['bridge.hello', 'app.pause']);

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

if (!existsSync(CONTRACT)) fail('contracts/bridge.json is missing');
if (!existsSync(TS_GEN)) fail('cli/src/schema/cli.gen.mjs is missing (run: cd cli && npm run gen)');
if (!existsSync(CS_GEN)) fail('Assets/Framework/Cli/CliGen.cs is missing (run: cd cli && npm run gen)');
if (failures.length > 0) {
  console.log(`[gate] cli FAIL ${failures.length}`);
  process.exit(1);
}

const contract = JSON.parse(readFileSync(CONTRACT, 'utf8'));

// ---------------------------------------------------------------- contract sanity

const channels = new Set(contract.channels ?? []);
for (const message of contract.messages) {
  if (!channels.has(message.channel)) fail(`contract: ${message.type}/${message.dir} has bad channel ${message.channel}`);
  if (!message.payload || typeof message.payload !== 'object') fail(`contract: ${message.type}/${message.dir} has no payload shape`);
  if (message.permission && !['read', 'control', 'destructive'].includes(message.permission)) {
    fail(`contract: ${message.type}/${message.dir} has bad permission ${message.permission}`);
  }
  if (message.type === 'command.result' || message.type === 'error.report') {
    if (message.payload.code !== 'string') fail(`contract: ${message.type}.payload.code must be "string" (Q-CLI-03)`);
  }
}
if (!Array.isArray(contract.errorCodes) || contract.errorCodes.length === 0) fail('contract: errorCodes is empty');
if (contract.generatedTargets?.csharpCliConstants !== 'Assets/Framework/Cli/CliGen.cs (generated, do not edit)') {
  fail('contract: generatedTargets.csharpCliConstants does not point at CliGen.cs');
}

const cliMessages = contract.messages.filter((m) => m.channel === 'cli' || m.channel === 'both');
const contractCommands = cliMessages.filter((m) => m.dir === 'downstream').map((m) => m.type).sort();
const contractEvents = cliMessages.filter((m) => m.dir === 'upstream').map((m) => m.type).sort();

// ------------------------------------------------------------------ generated TS

const generated = await import(pathToFileURL(TS_GEN).href);
const tsCommands = Object.keys(generated.COMMANDS ?? {}).sort();
const tsEvents = Object.keys(generated.EVENTS ?? {}).sort();

if (JSON.stringify(tsCommands) !== JSON.stringify(contractCommands)) {
  fail(`ts generated commands drifted: contract=[${contractCommands}] generated=[${tsCommands}]`);
} else {
  ok(`ts commands match contract (${contractCommands.length})`);
}

if (JSON.stringify(tsEvents) !== JSON.stringify(contractEvents)) {
  fail(`ts generated events drifted: contract=[${contractEvents}] generated=[${tsEvents}]`);
} else {
  ok(`ts events match contract (${contractEvents.length})`);
}

if (JSON.stringify(generated.ERROR_CODES ?? []) !== JSON.stringify(contract.errorCodes)) {
  fail('ts generated error codes drifted from contract.errorCodes');
} else {
  ok(`ts error codes match contract (${contract.errorCodes.length})`);
}

if (generated.PROTOCOL !== contract.envelope.v.value) fail('ts generated PROTOCOL differs from contract.envelope.v.value');
if (generated.SCHEMA_VERSION !== contract.schemaVersion) fail('ts generated SCHEMA_VERSION differs from contract.schemaVersion');

// ------------------------------------------------------------------ generated C#

const csText = readFileSync(CS_GEN, 'utf8');
const csSections = {};
let currentSection = '';
for (const line of csText.split('\n')) {
  const section = line.match(/public static class (\w+)/);
  if (section) {
    currentSection = section[1];
    csSections[currentSection] = csSections[currentSection] ?? [];
    continue;
  }
  const constant = line.match(/public const string (\w+) = "([^"]+)";/);
  if (constant && currentSection) csSections[currentSection].push(constant[2]);
}

for (const section of ['Commands', 'Events', 'ErrorCodes']) {
  if (!csSections[section]) fail(`CliGen.cs: missing static class ${section}`);
}
if (csSections.Commands) {
  const csCommands = [...csSections.Commands].sort();
  if (JSON.stringify(csCommands) !== JSON.stringify(contractCommands)) {
    fail(`CliGen.cs commands drifted: contract=[${contractCommands}] generated=[${csCommands}]`);
  } else {
    ok(`c# commands match contract (${csCommands.length})`);
  }
}
if (csSections.Events) {
  const csEvents = [...csSections.Events].sort();
  if (JSON.stringify(csEvents) !== JSON.stringify(contractEvents)) {
    fail(`CliGen.cs events drifted: contract=[${contractEvents}] generated=[${csEvents}]`);
  } else {
    ok(`c# events match contract (${csEvents.length})`);
  }
}
if (csSections.ErrorCodes) {
  const csCodes = [...csSections.ErrorCodes].sort();
  const codes = [...contract.errorCodes].sort();
  if (JSON.stringify(csCodes) !== JSON.stringify(codes)) {
    fail(`CliGen.cs error codes drifted: contract=[${codes}] generated=[${csCodes}]`);
  } else {
    ok(`c# error codes match contract (${csCodes.length})`);
  }
}

// --------------------------------------------------------------- handler registry

const csFiles = readdirSync(CLI_SRC).filter((name) => name.endsWith('.cs'));
const handled = new Set();
for (const name of csFiles) {
  const text = readFileSync(join(CLI_SRC, name), 'utf8');
  for (const match of text.matchAll(/get\s*\{\s*return\s+CliGen\.Commands\.(\w+);/g)) {
    const constant = match[1];
    const resolved = (csSections.Commands ?? []).find((type) => type.split('.').map((part) => part[0].toUpperCase() + part.slice(1)).join('') === constant);
    if (!resolved) {
      fail(`handler ${name}: CliGen.Commands.${constant} does not exist in the generated constants`);
      continue;
    }
    if (handled.has(resolved)) fail(`handler ${name}: ${resolved} is implemented twice`);
    handled.add(resolved);
  }
}

for (const type of contractCommands) {
  if (handled.has(type)) continue;
  if (BRIDGE_OWNED.has(type)) {
    warn(`command ${type} is bridge-owned and has no cli handler (expected in v1)`);
    continue;
  }
  fail(`command ${type} has no handler in Assets/Framework/Cli (add ICliCommandHandler or declare it in BRIDGE_OWNED)`);
}
for (const type of handled) {
  if (!contractCommands.includes(type)) fail(`handler ${type} is not declared in the contract`);
}
ok(`handlers registered: ${[...handled].sort().join(', ')}`);

// ------------------------------------------------------- artifacts never tracked

function git(args) {
  try {
    return execFileSync('git', args, { cwd: ROOT, encoding: 'utf8', maxBuffer: 32 * 1024 * 1024 });
  } catch {
    return null;
  }
}

const tracked = git(['ls-files', '-z']);
if (tracked === null) {
  warn('not a git repository; skipped tracked-artifact check');
} else {
  const forbidden = tracked
    .split('\0')
    .filter(Boolean)
    .map((path) => path.split('\\').join('/'))
    .filter(
      (path) =>
        path.startsWith('cli/node_modules/') ||
        path.startsWith('cli/dist/') ||
        path.startsWith('Assets/StreamingAssets/cli/') ||
        path.endsWith('/port.json') ||
        path === 'port.json',
    );
  if (forbidden.length > 0) fail(`cli artifacts must not be tracked: ${forbidden.join(', ')}`);
  else ok('no cli artifact is tracked');
}

console.log(
  failures.length === 0
    ? `[gate] cli PASS ${warnings.length} warning(s)`
    : `[gate] cli FAIL ${failures.length}`,
);
process.exit(failures.length === 0 ? 0 : 1);
