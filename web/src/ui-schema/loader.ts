// Parse + validate the UI data files into a UiModel. Pure functions only: the same rules
// as tools/data/check-config.mjs, so build-time and runtime agree (design/ui-schema.md §7).
import type {
  AppModel,
  BlockModel,
  Layout,
  PageKind,
  PageModel,
  Provider,
  Region,
  SchemaIssue,
  UiModel,
  UiParseResult,
} from './types';

export const UI_APP_PATH = 'ui/app.json';
export const UI_PAGES_PREFIX = 'ui/pages/';
export const I18N_PATH = 'i18n/zh-CN.json';

const KINDS: readonly PageKind[] = ['welcome', 'start', 'loading', 'menu', 'info', 'training', 'knowledge'];
const LAYOUTS: readonly Layout[] = ['stage', 'doc', 'center'];
const REGIONS: readonly Region[] = ['top', 'left', 'right', 'center', 'bottom', 'dock'];
const PROVIDERS: readonly Provider[] = ['three', 'unity', 'none'];

/** Registered block types; render.ts renders the ones it knows and degrades the rest. */
export const BLOCK_TYPES: readonly string[] = [
  'page-header',
  'brand-card',
  'hero-title',
  'kv-list',
  'action-row',
  'task-preview',
  'progress-steps',
  'error-panel',
  'card-grid',
  'stat-grid',
  'model-tree',
  'model-toolbar',
  'step-rail',
  'step-panel',
  'quiz-panel',
  'subtitle',
  'tree',
  'article',
  'media-figure',
  'gallery',
  'video',
];

const VALUE_FROM: readonly RegExp[] = [
  /^build\.stamp$/,
  /^app\.titleEn$/,
  /^catalog\.clips$/,
  /^clip\.[a-z][a-z0-9_.]*\.totalSteps$/,
  /^content\.[a-z][a-z0-9_.]*\.texts$/,
  /^sidecar\.[a-z][a-z0-9_.]*\.(triangles|bounds|materials)$/,
];

export function isValueFromSupported(value: string): boolean {
  return VALUE_FROM.some((pattern) => pattern.test(value));
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function fatal(file: string, pointer: string, message: string): SchemaIssue {
  return { level: 'fatal', file, pointer, message };
}

function degrade(file: string, pointer: string, message: string): SchemaIssue {
  return { level: 'degrade', file, pointer, message };
}

/** Every `*Key` value inside a props object (plural `*Keys` are content-table keys). */
function collectKeys(value: unknown, out: string[] = []): string[] {
  if (Array.isArray(value)) {
    for (const item of value) collectKeys(item, out);
    return out;
  }
  if (isObject(value)) {
    for (const [key, child] of Object.entries(value)) {
      if (key.endsWith('Keys')) continue;
      if (key.endsWith('Key') && typeof child === 'string') out.push(child);
      else collectKeys(child, out);
    }
  }
  return out;
}

function asString(value: unknown): string | null {
  return typeof value === 'string' && value.length > 0 ? value : null;
}

function parseApp(raw: unknown, issues: SchemaIssue[]): AppModel | null {
  const file = UI_APP_PATH;
  if (!isObject(raw)) {
    issues.push(fatal(file, '/', 'app.json is not an object'));
    return null;
  }
  if (raw.schemaVersion !== 1) {
    issues.push(fatal(file, '/schemaVersion', `expected 1, got ${String(raw.schemaVersion)}`));
  }

  const id = asString(raw.id);
  if (id !== 'framework.ui.app') {
    issues.push(fatal(file, '/id', `expected framework.ui.app, got ${String(raw.id)}`));
  }

  const titleKey = asString(raw.titleKey) ?? '';
  const navRaw = Array.isArray(raw.nav) ? raw.nav : [];
  const nav = navRaw.filter(isObject).map((item) => ({
    id: asString(item.id) ?? '',
    labelKey: asString(item.labelKey) ?? '',
    pageId: asString(item.pageId) ?? '',
    ...(typeof item.iconId === 'string' ? { iconId: item.iconId } : {}),
  }));

  const flowRaw = isObject(raw.flow) ? raw.flow : {};
  const flow = {
    entry: asString(flowRaw.entry) ?? 'welcome',
    entrySecond: asString(flowRaw.entrySecond) ?? 'start',
    home: asString(flowRaw.home) ?? 'menu',
    afterLoading: asString(flowRaw.afterLoading) ?? 'menu',
  };

  const loadingRaw = isObject(raw.loading) ? raw.loading : {};
  const loading = {
    steps: Array.isArray(loadingRaw.steps) ? loadingRaw.steps.filter((step): step is string => typeof step === 'string') : ['data', 'ui'],
    preload: Array.isArray(loadingRaw.preload)
      ? loadingRaw.preload.filter((step): step is string => typeof step === 'string')
      : [],
    minVisibleMs: typeof loadingRaw.minVisibleMs === 'number' ? loadingRaw.minVisibleMs : 450,
    timeoutMs: typeof loadingRaw.timeoutMs === 'number' ? loadingRaw.timeoutMs : 20000,
  };

  const stageRaw = isObject(raw.stage) ? raw.stage : {};
  const providers = Array.isArray(stageRaw.providers)
    ? stageRaw.providers.filter((provider): provider is Provider => PROVIDERS.includes(provider as Provider))
    : [];
  if (providers.length === 0) {
    issues.push(fatal(file, '/stage/providers', 'no usable provider'));
  }

  const localeRaw = isObject(raw.locale) ? raw.locale : {};
  const themeRaw = isObject(raw.theme) ? raw.theme : {};
  const featuresRaw = isObject(raw.features) ? raw.features : {};

  return {
    schemaVersion: 1,
    id: 'framework.ui.app',
    titleKey,
    ...(typeof raw.titleEn === 'string' ? { titleEn: raw.titleEn } : {}),
    locale: {
      default: asString(localeRaw.default) ?? 'zh-CN',
      fallback: asString(localeRaw.fallback) ?? 'zh-CN',
    },
    theme: {
      default: asString(themeRaw.default) ?? 'dark',
      allowToggle: themeRaw.allowToggle !== false,
    },
    nav,
    flow,
    loading,
    stage: {
      providers,
      ...(typeof stageRaw.environmentUrl === 'string' ? { environmentUrl: stageRaw.environmentUrl } : {}),
    },
    features: {
      assistant: featuresRaw.assistant !== false,
      bridge: featuresRaw.bridge !== false,
    },
  };
}

function parsePage(pageId: string, raw: unknown, app: AppModel | null, i18n: Set<string>, pageIds: Set<string>, issues: SchemaIssue[]): PageModel | null {
  const file = `${UI_PAGES_PREFIX}${pageId}.json`;
  if (!isObject(raw)) {
    issues.push(fatal(file, '/', 'page is not an object'));
    return null;
  }
  if (raw.schemaVersion !== 1) {
    issues.push(fatal(file, '/schemaVersion', `expected 1, got ${String(raw.schemaVersion)}`));
  }
  if (raw.id !== pageId) {
    issues.push(fatal(file, '/id', `id ${String(raw.id)} != filename ${pageId}`));
  }
  if (!KINDS.includes(raw.kind as PageKind)) {
    issues.push(fatal(file, '/kind', `unknown kind: ${String(raw.kind)}`));
  }
  if (!LAYOUTS.includes(raw.layout as Layout)) {
    issues.push(fatal(file, '/layout', `unknown layout: ${String(raw.layout)}`));
  }

  const titleKey = asString(raw.titleKey) ?? '';
  if (!i18n.has(titleKey)) issues.push(fatal(file, '/titleKey', `unknown i18n key: ${titleKey}`));
  const subtitleKey = asString(raw.subtitleKey);
  if (subtitleKey !== null && !i18n.has(subtitleKey)) {
    issues.push(fatal(file, '/subtitleKey', `unknown i18n key: ${subtitleKey}`));
  }

  let stage: PageModel['stage'];
  if (isObject(raw.stage)) {
    const provider = raw.stage.provider as Provider;
    if (!PROVIDERS.includes(provider)) {
      issues.push(fatal(file, '/stage/provider', `unknown provider: ${String(raw.stage.provider)}`));
    } else if (app !== null && !app.stage.providers.includes(provider)) {
      issues.push(fatal(file, '/stage/provider', `provider not allowed by app: ${provider}`));
    }
    stage = {
      provider,
      ...(typeof raw.stage.assetId === 'string' ? { assetId: raw.stage.assetId } : {}),
      ...(typeof raw.stage.clipId === 'string' ? { clipId: raw.stage.clipId } : {}),
    };
  }

  let hero: PageModel['hero'];
  if (isObject(raw.hero)) {
    hero = {
      ...(typeof raw.hero.imageId === 'string' ? { imageId: raw.hero.imageId } : {}),
      ...(isObject(raw.hero.blurStates)
        ? {
            blurStates: Object.fromEntries(
              Object.entries(raw.hero.blurStates).filter((entry): entry is [string, number] => typeof entry[1] === 'number'),
            ),
          }
        : {}),
    };
  }

  const blocksRaw = Array.isArray(raw.blocks) ? raw.blocks : [];
  if (blocksRaw.length === 0) {
    issues.push(fatal(file, '/blocks', 'blocks must be a non-empty array'));
  }

  const blocks: BlockModel[] = [];
  blocksRaw.forEach((entry, index) => {
    const at = `/blocks/${index}`;
    if (!isObject(entry)) {
      issues.push(fatal(file, at, 'block is not an object'));
      return;
    }
    const type = asString(entry.type) ?? '';
    if (!BLOCK_TYPES.includes(type)) {
      // Known-but-unrendered types degrade; unknown types also degrade (never blank).
      issues.push(degrade(file, `${at}/type`, `unknown block type: ${type}`));
    }
    const region = entry.region as Region | undefined;
    if (region !== undefined && !REGIONS.includes(region) && raw.layout === 'stage') {
      issues.push(fatal(file, `${at}/region`, `unknown region: ${String(region)}`));
    }

    const props = isObject(entry.props) ? entry.props : {};
    for (const key of collectKeys(props)) {
      if (!i18n.has(key)) issues.push(fatal(file, `${at}/props`, `unknown i18n key: ${key}`));
    }
    for (const [rowIndex, row] of asRows(props.rows).entries()) {
      if (row.valueFrom !== undefined && !isValueFromSupported(row.valueFrom)) {
        issues.push(fatal(file, `${at}/props/rows/${rowIndex}/valueFrom`, `unsupported valueFrom: ${row.valueFrom}`));
      }
    }
    for (const [itemIndex, item] of asItems(props.items).entries()) {
      if (item.pageId !== undefined && !pageIds.has(item.pageId)) {
        issues.push(fatal(file, `${at}/props/items/${itemIndex}/pageId`, `unknown page: ${item.pageId}`));
      }
    }

    blocks.push({
      id: asString(entry.id) ?? `blk.${index}`,
      type,
      ...(region !== undefined ? { region } : {}),
      props,
      ...(isObject(entry.when) ? { when: entry.when as BlockModel['when'] } : {}),
    });
  });

  return {
    schemaVersion: 1,
    id: pageId,
    kind: raw.kind as PageKind,
    layout: raw.layout as Layout,
    titleKey,
    ...(subtitleKey !== null ? { subtitleKey } : {}),
    ...(stage !== undefined ? { stage } : {}),
    ...(hero !== undefined ? { hero } : {}),
    blocks,
  };
}

function asRows(value: unknown): Array<{ valueFrom?: string }> {
  return Array.isArray(value) ? value.filter(isObject).map((row) => ({ valueFrom: asString(row.valueFrom) ?? undefined })) : [];
}

function asItems(value: unknown): Array<{ pageId?: string }> {
  return Array.isArray(value) ? value.filter(isObject).map((item) => ({ pageId: asString(item.pageId) ?? undefined })) : [];
}

/**
 * Parse every UI file out of the already-loaded data map (`LoadedData.files`).
 * `files` keys are manifest paths, e.g. `ui/app.json` / `ui/pages/menu.json`.
 */
export function parseUi(files: Record<string, unknown>): UiParseResult {
  const issues: SchemaIssue[] = [];

  const i18nRaw = isObject(files[I18N_PATH]) ? (files[I18N_PATH] as Record<string, unknown>) : {};
  const i18n: Record<string, string> = {};
  for (const [key, value] of Object.entries(i18nRaw)) {
    if (key !== 'schemaVersion' && typeof value === 'string') i18n[key] = value;
  }
  if (Object.keys(i18n).length === 0) {
    issues.push(fatal(I18N_PATH, '/', 'i18n table missing or empty'));
  }

  const app = parseApp(files[UI_APP_PATH], issues);

  const pageIds = new Set<string>();
  for (const path of Object.keys(files)) {
    if (path.startsWith(UI_PAGES_PREFIX) && path.endsWith('.json')) {
      pageIds.add(path.slice(UI_PAGES_PREFIX.length, -'.json'.length));
    }
  }

  const pages: Record<string, PageModel> = {};
  for (const pageId of pageIds) {
    const page = parsePage(pageId, files[`${UI_PAGES_PREFIX}${pageId}.json`], app, new Set(Object.keys(i18n)), pageIds, issues);
    if (page !== null) pages[pageId] = page;
  }

  if (app !== null) {
    for (const [index, item] of app.nav.entries()) {
      if (!pageIds.has(item.pageId)) {
        issues.push(fatal(UI_APP_PATH, `/nav/${index}/pageId`, `unknown page: ${item.pageId}`));
      }
      if (!i18n[item.labelKey]) {
        issues.push(fatal(UI_APP_PATH, `/nav/${index}/labelKey`, `unknown i18n key: ${item.labelKey}`));
      }
    }
    for (const [name, value] of Object.entries(app.flow)) {
      if (!pageIds.has(value)) issues.push(fatal(UI_APP_PATH, `/flow/${name}`, `unknown page: ${value}`));
    }
    if (!i18n[app.titleKey]) issues.push(fatal(UI_APP_PATH, '/titleKey', `unknown i18n key: ${app.titleKey}`));
  }

  const hasFatal = issues.some((item) => item.level === 'fatal');
  const model: UiModel | null = app === null || hasFatal ? null : { app, pages, i18n };
  return { model, issues };
}

/** Resolve a text key; missing keys render as the key wrapped in brackets (visible, not blank). */
export function translate(model: UiModel | null, key: string | undefined): string {
  if (key === undefined) return '';
  const value = model?.i18n[key];
  return value ?? `[${key}]`;
}
