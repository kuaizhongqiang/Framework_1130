// Runtime config loader. The file lives OUTSIDE the repository so secrets, quota
// state and per-machine paths never reach either VCS.
// Default path: %LOCALAPPDATA%/Framework1130/assistant/config.json (override: ASSISTANT_CONFIG).
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

export const CONFIG_DIR_ENV = 'ASSISTANT_CONFIG';
export const API_KEY_ENV = 'ASSISTANT_API_KEY';

const BANNED_KNOWLEDGE_ROOTS = ['docs', 'contracts', 'assets', '.plastic', 'library', 'temp', 'logs'];

export const DEFAULTS = {
  activeProvider: null,
  providers: {},
  defaultModel: null,
  limits: {
    maxSteps: 8,
    toolTimeoutMs: 10000,
    turnTimeoutMs: 90000,
    maxOutputTokens: 2048,
    maxTurns: 40,
  },
  tools: { defaultPolicy: 'auto', policy: {}, governedByToggle: { 'ui.screenshot': 'vision.enabled' } },
  knowledge: { roots: [], maxSnippetBytes: 6144, maxReadBytes: 8192 },
  vision: {
    enabled: false,
    toggleIsPermission: true,
    maxEdgePx: 1280,
    jpegQuality: 0.7,
    maxBytes: 307200,
    retainInHistory: true,
    maxHistoryImages: 3,
    targets: { canvas: true, viewport: false, domSnapshot: true },
  },
  voice: { enabled: false, provider: 'browser', rate: 1.0, voiceId: null, lang: 'zh-CN', scope: 'final' },
  history: { appendOnly: true, injectContextAs: 'user' },
  pricing: {},
  quota: { mode: 'none', limitCredit: 0, warnAtPct: 80 },
};

/** Default config path: %LOCALAPPDATA%/Framework1130/assistant/config.json. */
export function defaultConfigPath(env = process.env) {
  const base = env.LOCALAPPDATA ?? env.HOME ?? process.cwd();
  return join(base, 'Framework1130', 'assistant', 'config.json');
}

export function configPath(env = process.env) {
  const explicit = env[CONFIG_DIR_ENV];
  return explicit && explicit.trim() ? explicit : defaultConfigPath(env);
}

const isPlainObject = (value) => typeof value === 'object' && value !== null && !Array.isArray(value);

/** Shallow-merge objects two levels deep; arrays and scalars replace. */
function merge(defaults, patch) {
  if (!isPlainObject(patch)) return defaults;
  const out = { ...defaults };
  for (const [key, value] of Object.entries(patch)) {
    out[key] = isPlainObject(value) && isPlainObject(defaults[key]) ? merge(defaults[key], value) : value;
  }
  return out;
}

/**
 * True when a knowledge root points at a directory the assistant must not read.
 * Only the last two segments are examined: roots may live under temp dirs, but
 * `Docs` / `Assets` / `contracts` / `Library` must never become asset roots.
 */
export function isBannedKnowledgeRoot(path) {
  const tail = String(path ?? '').split(/[\\/]/).filter(Boolean).slice(-2).map((part) => part.toLowerCase());
  return BANNED_KNOWLEDGE_ROOTS.some((name) => tail.includes(name));
}

/**
 * Load config. Missing file => full defaults (service still starts, model calls fail
 * with assistant.no_provider). Banned knowledge roots are dropped with a warning.
 */
export function loadConfig(env = process.env) {
  const path = configPath(env);
  let raw = {};
  if (existsSync(path)) raw = JSON.parse(readFileSync(path, 'utf8'));

  const config = merge(DEFAULTS, raw);
  config.apiKey = env[API_KEY_ENV] ?? null;
  config.configPath = path;

  const kept = [];
  const rejected = [];
  for (const root of config.knowledge.roots) {
    if (!root || typeof root.path !== 'string') continue;
    if (isBannedKnowledgeRoot(root.path)) rejected.push(root.path);
    else kept.push(root);
  }
  config.knowledge.roots = kept;
  config.knowledge.rejectedRoots = rejected;
  return config;
}

/**
 * Structural validation of the metering keys. Returns human-readable warnings; it never
 * throws, because a bad price table must not stop a local assistant from starting.
 */
export function validateMetering(config) {
  const warnings = [];
  const quota = config?.quota ?? {};
  if (!['none', 'session', 'daily'].includes(quota.mode)) {
    warnings.push(`quota.mode "${quota.mode}" is not one of none|session|daily (treated as none)`);
  }
  if (Number(quota.limitCredit) < 0 || !Number.isFinite(Number(quota.limitCredit))) {
    warnings.push('quota.limitCredit must be a non-negative number (treated as 0)');
  }
  if (Number(quota.warnAtPct) < 0 || Number(quota.warnAtPct) > 100) {
    warnings.push('quota.warnAtPct must be within 0..100');
  }
  for (const [model, price] of Object.entries(config?.pricing ?? {})) {
    if (!isPlainObject(price)) {
      warnings.push(`pricing["${model}"] must be an object {inRate, outRate, multiplier}`);
      continue;
    }
    if (Number(price.inRate) < 0 || Number(price.outRate) < 0) {
      warnings.push(`pricing["${model}"] rates must be non-negative`);
    }
    if (price.multiplier !== undefined && !(Number(price.multiplier) > 0)) {
      warnings.push(`pricing["${model}"].multiplier must be > 0`);
    }
  }
  return warnings;
}

/** Resolve the active model entry, or null when the provider/model pair is unusable. */
export function activeModel(config) {
  const provider = config.providers?.[config.activeProvider];
  if (!provider) return null;
  const model = (provider.models ?? []).find((entry) => entry.id === config.defaultModel) ?? null;
  if (!model) return null;
  return { providerId: config.activeProvider, provider, model };
}
