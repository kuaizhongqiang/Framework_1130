// Runtime config loader. The file lives OUTSIDE the repository so secrets, quota
// state and per-machine paths never reach either VCS.
// Default path: %LOCALAPPDATA%/Framework1130/assistant/config.json (override: ASSISTANT_CONFIG).
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

export const CONFIG_DIR_ENV = 'ASSISTANT_CONFIG';
export const API_KEY_ENV = 'ASSISTANT_API_KEY';

/**
 * Development trees that must never be exposed as asset roots. Matched against **any**
 * path segment so deep nesting (`Assets/Framework/Docs/design/sub`) cannot slip through.
 * `temp` / `logs` are deliberately absent: tests and dev machines legitimately run under
 * `%TEMP%`, and matching those produced false positives (issue #49).
 */
const BANNED_KNOWLEDGE_ROOTS = ['docs', 'contracts', 'assets', '.plastic', 'library'];

export const DEFAULTS = {
  activeProvider: null,
  providers: {},
  defaultModel: null,
  limits: {
    maxSteps: 8,
    toolTimeoutMs: 10000,
    // How long a timed-out runtime write may still report its real result (issue #53).
    toolResultGraceMs: 30000,
    turnTimeoutMs: 90000,
    maxOutputTokens: 2048,
    maxTurns: 40,
  },
  tools: { defaultPolicy: 'auto', policy: {}, governedByToggle: { 'ui.screenshot': 'vision.enabled' } },
  knowledge: {
    // Documented default root (design §7 / Q-AS-15): relative paths resolve against the
    // config directory first, then the repo/resources root. A missing directory is not an
    // error (`missing: true`, `fileCount: 0`), so a fresh install never crashes.
    roots: [
      {
        id: 'main',
        path: 'knowledge',
        include: ['**/*.md', '**/*.txt', '**/*.json'],
        maxFileBytes: 2 * 1024 * 1024,
      },
    ],
    maxSnippetBytes: 6144,
    maxReadBytes: 8192,
  },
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
  // DeepSeek TTS proxy (design §9): the page never sees the key, it only receives audio/wav.
  // enabled is the server-side capability switch; the panel toggle only decides whether to read.
  voice: { enabled: true, provider: 'deepseek', rate: 1.0, voiceId: 'stella', format: 'wav', maxChars: 400, lang: 'zh-CN', scope: 'final' },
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

/** Provider shapes that can be described by environment variables alone (no config.json). */
const PROVIDER_DEFAULTS = {
  deepseek: { baseURL: 'https://api.deepseek.com/v1', model: 'deepseek-flash' },
};

/**
 * Build a provider block from env. The API key itself is never read here — only the NAME
 * of the variable that holds it (`apiKeyEnv`), so nothing secret is copied into config.
 */
export function providerFromEnv(env = process.env) {
  const id = String(env.ASSISTANT_PROVIDER ?? '').trim();
  const fallback = PROVIDER_DEFAULTS[id] ?? null;
  const baseURL = String(env.ASSISTANT_BASE_URL ?? '').trim() || fallback?.baseURL || '';
  const model = String(env.ASSISTANT_MODEL ?? '').trim() || fallback?.model || '';
  if (!id || !baseURL || !model) return null;

  const protocol = String(env.ASSISTANT_PROTOCOL ?? '').trim() || 'openai-completions';
  // Text only unless the operator opts in (issue #46): a wrong `image` claim costs a
  // screenshot and hides image_unsupported behind an upstream 400.
  const declared = String(env.ASSISTANT_INPUT ?? '')
    .split(',')
    .map((part) => part.trim().toLowerCase())
    .filter((part) => part === 'text' || part === 'image');
  const input = declared.includes('image') ? ['text', 'image'] : ['text'];
  return {
    activeProvider: id,
    defaultModel: model,
    providers: {
      [id]: {
        protocol,
        baseURL,
        apiKeyEnv: API_KEY_ENV,
        models: [{ id: model, contextWindow: 131072, maxOutput: 8192, input }],
      },
    },
  };
}

/**
 * Read the key for the active provider from the environment (never from config).
 * `providers.*.apiKeyEnv` decides which variable; default ASSISTANT_API_KEY.
 */
export function apiKeyFor(config, env = process.env) {
  const provider = config?.providers?.[config?.activeProvider] ?? null;
  if (!provider) return null;
  const name = typeof provider.apiKeyEnv === 'string' && provider.apiKeyEnv.trim() ? provider.apiKeyEnv.trim() : API_KEY_ENV;
  const value = env[name];
  return typeof value === 'string' && value.length > 0 ? value : null;
}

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
 * True when a knowledge root points into a development tree the assistant must not read.
 * Single implementation: `knowledge.mjs` imports this one (issue #49).
 */
export function isBannedKnowledgeRoot(path) {
  const segments = String(path ?? '').split(/[\\/]/).filter(Boolean).map((part) => part.toLowerCase());
  return BANNED_KNOWLEDGE_ROOTS.some((name) => segments.includes(name));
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

  // No config.json (or it declares no provider): let env describe one. Existing file fields win.
  const fromEnv = config.activeProvider ? null : providerFromEnv(env);
  if (fromEnv) {
    config.activeProvider = fromEnv.activeProvider;
    config.defaultModel = fromEnv.defaultModel;
    config.providers = { ...fromEnv.providers, ...(config.providers ?? {}) };
  }

  // The secret itself never enters the config object (issue #47): callers ask apiKeyFor().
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
