#!/usr/bin/env node
// Assistant gate: contract <-> generated schema/web types <-> server routes <-> tool registry.
// Zero dependencies. Usage: node .github/scripts/check-assistant.mjs [--self-test]
// Rule bodies live here; check.mjs only invokes this file (same pattern as cli/web gates).
import { existsSync, readFileSync, readdirSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { DEFAULTS, isBannedKnowledgeRoot } from '../../assistant/src/config.mjs';
import { ROOT, endpointIds, loadContract, sseEventNames, toolNames } from '../../assistant/src/contract.mjs';
import { renderAll } from '../../assistant/scripts/gen.mjs';
import { ROUTES } from '../../assistant/src/server.mjs';
import * as registry from '../../assistant/src/tools/registry.mjs';

const CONTRACT_REL = 'contracts/assistant.json';
const BRIDGE_REL = 'contracts/bridge.json';

const failures = [];
const fail = (message) => failures.push(message);

const readMaybe = (relPath) => {
  const abs = join(ROOT, relPath);
  return existsSync(abs) ? readFileSync(abs, 'utf8') : null;
};

const duplicates = (values) => values.filter((value, index) => values.indexOf(value) !== index);

/** 1. Generated artifacts must be byte-identical to a fresh render of the contract. */
export function checkGenerated(contract, rendered, read = readMaybe) {
  const problems = [];
  for (const [relPath, text] of rendered) {
    const current = read(relPath);
    if (current === null) problems.push(`generated file is missing: ${relPath} (run: node assistant/scripts/gen.mjs)`);
    else if (current !== text) problems.push(`generated file is stale: ${relPath} (run: node assistant/scripts/gen.mjs)`);
  }
  return problems;
}

/** 2. Registry must expose exactly the contract's tool names. */
export function checkRegistry(contract, registeredNames) {
  const expected = toolNames(contract);
  const missing = expected.filter((name) => !registeredNames.includes(name));
  const extra = registeredNames.filter((name) => !expected.includes(name));
  const problems = [];
  if (missing.length) problems.push(`tool(s) declared in contract but not registered: ${missing.join(', ')}`);
  if (extra.length) problems.push(`tool(s) registered but not declared in contract: ${extra.join(', ')}`);
  return problems;
}

/** 3. Server route table must be exactly the contract's endpoint set. */
export function checkRoutes(contract, routes) {
  const expected = contract.endpoints.map((endpoint) => `${endpoint.id} ${endpoint.method} ${endpoint.path}`);
  const actual = routes.map((route) => `${route.id} ${route.method} ${route.path}`);
  const missing = expected.filter((entry) => !actual.includes(entry));
  const extra = actual.filter((entry) => !expected.includes(entry));
  const problems = [];
  if (missing.length) problems.push(`endpoint(s) declared but not routed: ${missing.join(' | ')}`);
  if (extra.length) problems.push(`route(s) declared but not in contract: ${extra.join(' | ')}`);
  return problems;
}

/** 4. Registered tools must keep the contract's exec/policy/permission metadata. */
export function checkToolMetadata(contract, registeredTools) {
  if (!registeredTools) return []; // names-only registry: check 2 already covers the set
  const problems = [];
  for (const tool of contract.tools) {
    const registered = registeredTools.find((entry) => entry.name === tool.name);
    if (!registered) continue;
    for (const field of ['exec', 'policy', 'permission']) {
      if (registered[field] !== tool[field]) {
        problems.push(`tool ${tool.name}: ${field} is "${registered[field]}" but contract says "${tool[field]}"`);
      }
    }
  }
  return problems;
}

/** 5. The assistant must never poll the CLI command queue (single consumer: Unity owns it). */
export function checkNoCommandsPolling(files, read = readMaybe) {
  return files
    .filter((file) => (read(file) ?? '').includes('/v1/commands'))
    .map((file) => `forbidden CLI poll endpoint referenced in ${file}: /v1/commands (single consumer)`);
}

function assistantSourceFiles() {
  const out = [];
  const walk = (rel) => {
    const abs = join(ROOT, rel);
    if (!existsSync(abs)) return;
    if (statSync(abs).isDirectory()) {
      for (const name of readdirSync(abs)) walk(`${rel}/${name}`);
      return;
    }
    if (/\.(mjs|js|ts)$/.test(rel)) out.push(rel);
  };
  walk('assistant/src');
  walk('assistant/scripts');
  return out;
}

/** 6. Forbidden tools must never be registered. */
export function checkForbidden(contract, registeredNames) {
  return (contract.forbiddenTools ?? [])
    .filter((name) => registeredNames.includes(name))
    .map((name) => `forbidden tool is registered: ${name}`);
}

/** 6. Cross-contract: cli.command whitelist entries must be real control commands in bridge.json. */
export function checkCliWhitelist(contract, bridge) {
  if (!bridge) return ['contracts/bridge.json is missing; cannot verify cli.command whitelist'];
  const messages = bridge.messages ?? [];
  const problems = [];
  for (const type of contract.cliCommandWhitelist ?? []) {
    const entry = messages.find((message) => message.type === type && message.dir === 'downstream');
    if (!entry) problems.push(`cli.command whitelist entry is not a downstream bridge message: ${type}`);
    else if (entry.permission !== 'control') problems.push(`cli.command whitelist entry is not permission=control: ${type}`);
    else if (entry.kind !== 'command') problems.push(`cli.command whitelist entry is not kind=command: ${type}`);
  }
  return problems;
}

/** 7. Contract self-consistency: uniqueness and toggle-gated keys resolve to tools. */
export function checkSelfConsistency(contract) {
  const problems = [];
  const dupTools = duplicates(toolNames(contract));
  if (dupTools.length) problems.push(`duplicate tool name(s): ${dupTools.join(', ')}`);
  const dupEvents = duplicates(sseEventNames(contract));
  if (dupEvents.length) problems.push(`duplicate sse event name(s): ${dupEvents.join(', ')}`);
  const dupCodes = duplicates(contract.assistantErrorCodes ?? []);
  if (dupCodes.length) problems.push(`duplicate assistant error code(s): ${dupCodes.join(', ')}`);
  const dupEndpoints = duplicates(endpointIds(contract));
  if (dupEndpoints.length) problems.push(`duplicate endpoint id(s): ${dupEndpoints.join(', ')}`);
  for (const toolName of Object.keys(contract.toggleGatedTools ?? {})) {
    if (!toolNames(contract).includes(toolName)) {
      problems.push(`toggle-gated entry references unknown tool: ${toolName}`);
    }
  }
  for (const policy of contract.toolPolicies ?? []) {
    if (!['auto', 'ask'].includes(policy)) problems.push(`unknown tool policy: ${policy}`);
  }
  for (const tool of contract.tools) {
    if (!['server', 'client'].includes(tool.exec)) problems.push(`tool ${tool.name}: unknown exec "${tool.exec}"`);
    if (!['auto', 'ask', 'toggle'].includes(tool.policy)) problems.push(`tool ${tool.name}: unknown policy "${tool.policy}"`);
    if (!['read', 'control'].includes(tool.permission)) problems.push(`tool ${tool.name}: unknown permission "${tool.permission}"`);
    if (tool.policy === 'toggle' && !tool.gatedBy) problems.push(`tool ${tool.name}: policy toggle requires gatedBy`);
    if (!tool.output) problems.push(`tool ${tool.name}: missing output schema`);
    if (typeof tool.description !== 'string' || !tool.description.trim()) {
      problems.push(`tool ${tool.name}: missing model-facing description`);
    }
    if (!tool.parameters || tool.parameters.type !== 'object') {
      problems.push(`tool ${tool.name}: parameters must be a JSON Schema object`);
    }
  }
  return problems;
}

/** 6. Every declared SSE event must actually be emitted by the server (issue #48). */
export function checkEventEmission(contract, files, read = readMaybe, allow = ['keepalive', 'error', 'usage', 'message.delta', 'message.done', 'tool.call', 'tool.result', 'turn.start', 'image.taken']) {
  const problems = [];
  const sources = files.map((file) => read(file) ?? '').join('\n');
  for (const event of sseEventNames(contract)) {
    if (sources.includes(`write('${event}'`) || sources.includes(`write("${event}"`)) continue;
    if (allow.includes(event) && sources.includes(`'${event}'`)) continue;
    problems.push(`event ${event} is declared in the contract but never emitted (no write('<event>' in assistant/src)`);
  }
  return problems;
}

/** 7. Knowledge roots must not point into development trees (issue #48). */
export function checkKnowledgeRoots(config, isBanned, read = readMaybe) {
  const problems = [];
  const roots = config?.knowledge?.roots ?? [];
  // A fresh install must see the shipped knowledge/ assets (issue #59): an empty default
  // root is a blocking issue, not an empty loop that silently passes.
  if (roots.length === 0) {
    problems.push('default knowledge roots are empty: fresh installs would answer kb_miss for every query');
  }
  for (const root of roots) {
    if (typeof root?.path !== 'string') continue;
    if (isBanned(root.path)) problems.push(`knowledge root "${root.path}" points into a banned tree (Docs/contracts/Assets/Library/.plastic)`);
  }
  for (const rejected of config?.knowledge?.rejectedRoots ?? []) {
    problems.push(`knowledge root "${rejected}" was rejected at load time (banned tree)`);
  }
  void read;
  return problems;
}

/**
 * 7b. Pin the ban rule itself (issue #48 follow-up): the runtime config lives outside the
 * repo, so walking it is always empty. Without this, weakening `isBannedKnowledgeRoot`
 * (e.g. back to "last two segments") would keep the gate green forever.
 */
export function checkBannedRule(isBanned) {
  const mustBan = [
    'Assets',
    'Assets/Framework/Docs',
    'Assets/Framework/Docs/design/sub',
    'Docs/design',
    'contracts',
    'framework/Library',
    'repo/.plastic/changesets',
  ];
  const mustAllow = ['knowledge', 'knowledge/sub', 'C:/Users/x/AppData/Local/Temp/kb-main', 'D:/share/kb-main'];
  const problems = [];
  for (const path of mustBan) {
    if (!isBanned(path)) problems.push(`banned-tree rule no longer rejects "${path}" (deep nesting must stay blocked)`);
  }
  for (const path of mustAllow) {
    if (isBanned(path)) problems.push(`banned-tree rule now rejects a legitimate root: "${path}"`);
  }
  return problems;
}

/** 8. Every client tool must have a page-side implementation (issue #48). */
export function checkWebToolCoverage(contract, files, read = readMaybe) {
  const problems = [];
  const executor = files.map((file) => read(file) ?? '').join('\n');
  for (const tool of contract.tools) {
    if (tool.exec !== 'client') continue;
    if (executor.includes(`'${tool.name}'`) || executor.includes(`"${tool.name}"`)) continue;
    problems.push(`client tool ${tool.name} has no page-side implementation in web/src/assistant/executor.ts`);
  }
  return problems;
}

function runAll(contract, registeredNames, registeredTools, rendered) {
  const bridge = (() => {
    const raw = readMaybe(BRIDGE_REL);
    return raw ? JSON.parse(raw) : null;
  })();
  return [
    ...checkGenerated(contract, rendered),
    ...checkRegistry(contract, registeredNames),
    ...checkRoutes(contract, ROUTES),
    ...checkToolMetadata(contract, registeredTools),
    ...checkForbidden(contract, registeredNames),
    ...checkNoCommandsPolling(assistantSourceFiles()),
    ...checkCliWhitelist(contract, bridge),
    ...checkSelfConsistency(contract),
    ...checkEventEmission(contract, assistantSourceFiles()),
    ...checkKnowledgeRoots(DEFAULTS, isBannedKnowledgeRoot),
    ...checkBannedRule(isBannedKnowledgeRoot),
    ...checkWebToolCoverage(contract, ['web/src/assistant/executor.ts']),
  ];
}

function selfTest() {
  const contract = loadContract();
  const rendered = renderAll(contract);
  const names = toolNames(contract);
  const clean = runAll(contract, names, registry.TOOLS ?? null, rendered);
  if (clean.length) {
    console.log('[FAIL] self-test: baseline contract is already inconsistent');
    for (const problem of clean) console.log(`  | ${problem}`);
    return false;
  }

  const cases = [
    ['stale generated file', () => checkGenerated(contract, new Map([['x', 'y']]), () => 'other')],
    ['missing tool', () => checkRegistry(contract, names.slice(1))],
    ['extra tool', () => checkRegistry(contract, [...names, 'fake.tool'])],
    ['missing route', () => checkRoutes(contract, ROUTES.slice(1))],
    ['policy drift', () => checkToolMetadata(contract, [{ name: 'ui.navigate', exec: 'client', policy: 'ask', permission: 'control' }])],
    ['forbidden tool', () => checkForbidden(contract, ['quiz.submit'])],
    ['cli command polling', () => checkNoCommandsPolling(['fake.mjs'], () => 'fetch("/v1/commands")')],
    ['event never emitted', () => checkEventEmission(contract, ['fake.mjs'], () => 'nothing here')],
    ['banned knowledge root', () => checkKnowledgeRoots({ knowledge: { roots: [{ path: 'Assets/Framework/Docs/design/sub' }], rejectedRoots: [] } }, () => true)],
    ['weakened banned-tree rule', () => checkBannedRule((path) => String(path).endsWith('docs'))],
    ['client tool without page impl', () => checkWebToolCoverage(contract, ['fake.mjs'], () => '')],
    ['whitelist not a bridge command', () => checkCliWhitelist(contract, { messages: [] })],
    [
      'duplicate tool',
      () => {
        const clone = structuredClone(contract);
        clone.tools.push({ ...clone.tools[0] });
        return checkSelfConsistency(clone);
      },
    ],
  ];

  let ok = true;
  for (const [label, run] of cases) {
    const problems = run();
    if (!problems.length) {
      console.log(`[FAIL] self-test did not detect: ${label}`);
      ok = false;
    } else {
      console.log(`[OK] self-test detected: ${label}`);
    }
  }
  return ok;
}

if (process.argv.includes('--self-test')) {
  const ok = selfTest();
  console.log(ok ? '[OK] assistant gate self-test passed' : '[FAIL] assistant gate self-test failed');
  process.exit(ok ? 0 : 1);
}

if (!existsSync(join(ROOT, CONTRACT_REL))) {
  console.log(`[FAIL] assistant contract is missing: ${CONTRACT_REL}`);
  process.exit(1);
}
if (!existsSync(join(ROOT, 'assistant'))) {
  console.log('[FAIL] assistant/ tree is missing but the assistant gate is declared');
  process.exit(1);
}

const contract = loadContract();
const rendered = renderAll(contract);
const problems = runAll(contract, registry.TOOL_NAMES ?? [], registry.TOOLS ?? null, rendered);

if (problems.length) {
  for (const problem of problems) console.log(`[FAIL] ${problem}`);
  console.log(`[FAIL] assistant gate: ${problems.length} blocking issue(s)`);
  process.exit(1);
}
console.log(`[OK] assistant gate passed (contract / generated / routes / registry; ${toolNames(contract).length} tools, ${contract.endpoints.length} endpoints)`);
