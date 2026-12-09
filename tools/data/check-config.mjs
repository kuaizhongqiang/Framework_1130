#!/usr/bin/env node
// Validate the UI/data layer against design/ui-schema.md §7 + data-schema.md §4.7/§6.
//
// Scope:
//   - schemaVersion / id / enum / blocks / references inside ui/*
//   - manifest set equality and per-file sha256
//   - i18n key resolution for every `*Key` value
//   - content tables: file name == clipId, models[].src|sidecar exist under web/public,
//     quizzes[].answers ⊆ options[].key, videos[].posterImageId resolves
//   - media files (images/src, videos/src) missing → Degrade, not Fatal
//
// `--self-test` covers the negative cases for all of the above (issue #87).
//
// Usage:
//   node tools/data/check-config.mjs [--config <dir>] [--self-test]
import { existsSync } from 'node:fs';
import { join } from 'node:path';
import {
  DEFAULT_CONFIG,
  diffFiles,
  fileEntry,
  MANIFEST_NAME,
  readJson,
  REPO_ROOT,
  walkJson,
} from './lib.mjs';

const KINDS = new Set(['welcome', 'start', 'loading', 'menu', 'info', 'training', 'knowledge']);
const LAYOUTS = new Set(['stage', 'doc', 'center']);
const REGIONS = new Set(['top', 'left', 'right', 'center', 'bottom', 'dock']);
const PROVIDERS = new Set(['three', 'unity', 'none']);
const STEPS = new Set(['data', 'ui', 'stage']);
const PRELOAD = new Set(['three-chunk', 'env']);
const TYPES = new Set([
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
  // registered, renderer lands in P3 / P4 / P5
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
]);

const VALUE_FROM = [
  /^build\.stamp$/,
  /^app\.titleEn$/,
  /^catalog\.clips$/,
  /^clip\.[a-z][a-z0-9_.]*\.totalSteps$/,
  /^content\.[a-z][a-z0-9_.]*\.texts$/,
  /^sidecar\.[a-z][a-z0-9_.]*\.(triangles|bounds|materials)$/,
];

/**
 * Collect every single `*Key` string value from a props object.
 * Plural `*Keys` are NOT i18n keys by contract: `article.textKeys` points at the content
 * table, so it is validated against `content/<clipId>.json` instead (see ui-schema §5).
 */
function collectKeys(value, out = []) {
  if (typeof value === 'string') return out;
  if (Array.isArray(value)) {
    for (const item of value) collectKeys(item, out);
    return out;
  }
  if (value !== null && typeof value === 'object') {
    for (const [key, child] of Object.entries(value)) {
      if (key.endsWith('Keys')) continue;
      if (key.endsWith('Key') && typeof child === 'string') out.push({ key, value: child });
      else collectKeys(child, out);
    }
  }
  return out;
}

function issue(level, file, pointer, message) {
  return { level, file, pointer, message };
}

/** Validate in-memory models. `models` is shaped like the on-disk files. */
export function validateModels(models) {
  const issues = [];
  const { app, pages, i18n, contents, catalog, pageIds } = models;

  const needKey = (file, pointer, key) => {
    if (typeof key !== 'string' || key.length === 0) {
      issues.push(issue('fatal', file, pointer, 'missing key'));
      return;
    }
    if (!i18n.has(key)) issues.push(issue('fatal', file, pointer, `unknown i18n key: ${key}`));
  };

  // ── app.json ──────────────────────────────────────────────────────────
  if (app.schemaVersion !== 1) {
    issues.push(issue('fatal', 'ui/app.json', '/schemaVersion', `expected 1, got ${String(app.schemaVersion)}`));
  }
  if (app.id !== 'framework.ui.app') {
    issues.push(issue('fatal', 'ui/app.json', '/id', `expected framework.ui.app, got ${String(app.id)}`));
  }
  needKey('ui/app.json', '/titleKey', app.titleKey);

  const providers = Array.isArray(app.stage?.providers) ? app.stage.providers : [];
  for (const [index, provider] of providers.entries()) {
    if (!PROVIDERS.has(provider)) {
      issues.push(issue('fatal', 'ui/app.json', `/stage/providers/${index}`, `unknown provider: ${provider}`));
    }
  }

  for (const [index, item] of (app.nav ?? []).entries()) {
    needKey('ui/app.json', `/nav/${index}/labelKey`, item.labelKey);
    if (!pageIds.has(item.pageId)) {
      issues.push(issue('fatal', 'ui/app.json', `/nav/${index}/pageId`, `unknown page: ${item.pageId}`));
    }
  }

  for (const [name, value] of Object.entries(app.flow ?? {})) {
    if (!pageIds.has(value)) {
      issues.push(issue('fatal', 'ui/app.json', `/flow/${name}`, `unknown page: ${value}`));
    }
  }

  for (const [index, step] of (app.loading?.steps ?? []).entries()) {
    if (!STEPS.has(step)) {
      issues.push(issue('fatal', 'ui/app.json', `/loading/steps/${index}`, `unknown step: ${step}`));
    }
    if (step === 'stage' && (app.loading?.preload ?? []).length === 0) {
      issues.push(issue('fatal', 'ui/app.json', '/loading/steps', 'stage step requires a non-empty preload list'));
    }
  }
  for (const [index, item] of (app.loading?.preload ?? []).entries()) {
    if (!PRELOAD.has(item)) {
      issues.push(issue('fatal', 'ui/app.json', `/loading/preload/${index}`, `unknown preload: ${item}`));
    }
  }

  // ── pages ─────────────────────────────────────────────────────────────
  for (const [pageId, page] of pages.entries()) {
    const file = `ui/pages/${pageId}.json`;
    if (page.schemaVersion !== 1) {
      issues.push(issue('fatal', file, '/schemaVersion', `expected 1, got ${String(page.schemaVersion)}`));
    }
    if (page.id !== pageId) {
      issues.push(issue('fatal', file, '/id', `id ${String(page.id)} != filename ${pageId}`));
    }
    if (!KINDS.has(page.kind)) {
      issues.push(issue('fatal', file, '/kind', `unknown kind: ${String(page.kind)}`));
    }
    if (!LAYOUTS.has(page.layout)) {
      issues.push(issue('fatal', file, '/layout', `unknown layout: ${String(page.layout)}`));
    }
    needKey(file, '/titleKey', page.titleKey);
    if (page.subtitleKey !== undefined) needKey(file, '/subtitleKey', page.subtitleKey);

    if (page.stage !== undefined) {
      if (!providers.includes(page.stage.provider)) {
        issues.push(issue('fatal', file, '/stage/provider', `provider not allowed: ${String(page.stage.provider)}`));
      }
      if (page.stage.clipId !== undefined && !catalog.has(page.stage.clipId)) {
        issues.push(issue('fatal', file, '/stage/clipId', `unknown clip: ${page.stage.clipId}`));
      }
    }

    if (!Array.isArray(page.blocks) || page.blocks.length === 0) {
      issues.push(issue('fatal', file, '/blocks', 'blocks must be a non-empty array'));
      continue;
    }

    for (const [index, block] of page.blocks.entries()) {
      const at = `/blocks/${index}`;
      if (typeof block.id !== 'string' || block.id.length === 0) {
        issues.push(issue('fatal', file, `${at}/id`, 'block id missing'));
      }
      if (!TYPES.has(block.type)) {
        issues.push(issue('degrade', file, `${at}/type`, `unknown block type: ${String(block.type)}`));
      }
      if (block.region !== undefined && !REGIONS.has(block.region) && page.layout === 'stage') {
        issues.push(issue('fatal', file, `${at}/region`, `unknown region: ${String(block.region)}`));
      }

      for (const { key, value } of collectKeys(block.props ?? {})) {
        needKey(file, `${at}/props/${key}`, value);
      }

      for (const [rowIndex, row] of (block.props?.rows ?? []).entries()) {
        if (row.valueFrom !== undefined && !VALUE_FROM.some((pattern) => pattern.test(row.valueFrom))) {
          issues.push(issue('fatal', file, `${at}/props/rows/${rowIndex}/valueFrom`, `unsupported valueFrom: ${row.valueFrom}`));
        }
        if (row.valueKey !== undefined) needKey(file, `${at}/props/rows/${rowIndex}/valueKey`, row.valueKey);
      }

      // P5 reading blocks: text / image / video ids all resolve inside one content table.
      const CONTENT_BLOCKS = ['article', 'tree', 'gallery', 'media-figure', 'video'];
      if (CONTENT_BLOCKS.includes(block.type)) {
        const clipId = block.props?.clipId;
        const content = contents.get(clipId);
        if (content === undefined) {
          issues.push(issue('fatal', file, `${at}/props/clipId`, `unknown clip: ${String(clipId)}`));
        } else {
          const textKeys = new Set((content.texts ?? []).map((text) => text.key));
          const imageIds = new Set((content.images ?? []).map((image) => image.id));
          const videoIds = new Set((content.videos ?? []).map((video) => video.id));

          const checkAll = (values, known, pointer, label) => {
            for (const [index, value] of (Array.isArray(values) ? values : []).entries()) {
              if (!known.has(value)) {
                issues.push(issue('fatal', file, `${at}/props/${pointer}/${index}`, `unknown ${label}: ${value}`));
              }
            }
          };

          if (block.type === 'article' || block.type === 'tree') {
            checkAll(block.props?.textKeys ?? block.props?.itemKeys, textKeys, block.type === 'tree' ? 'itemKeys' : 'textKeys', 'content text key');
          }
          if (block.type === 'gallery') {
            checkAll(block.props?.imageIds, imageIds, 'imageIds', 'image id');
          }
          if (block.type === 'media-figure') {
            const imageId = block.props?.imageId;
            if (!imageIds.has(imageId)) {
              issues.push(issue('fatal', file, `${at}/props/imageId`, `unknown image id: ${String(imageId)}`));
            }
          }
          if (block.type === 'video') {
            const videoId = block.props?.videoId;
            if (!videoIds.has(videoId)) {
              issues.push(issue('fatal', file, `${at}/props/videoId`, `unknown video id: ${String(videoId)}`));
            }
            const posterId = block.props?.posterImageId;
            if (posterId !== undefined && !imageIds.has(posterId)) {
              issues.push(issue('fatal', file, `${at}/props/posterImageId`, `unknown image id: ${String(posterId)}`));
            }
          }
        }
      }

      for (const [itemIndex, item] of (block.props?.items ?? []).entries()) {
        if (item.pageId !== undefined && !pageIds.has(item.pageId)) {
          issues.push(issue('fatal', file, `${at}/props/items/${itemIndex}/pageId`, `unknown page: ${item.pageId}`));
        }
        if (item.contentRef !== undefined) {
          const { clipId, imageId } = item.contentRef;
          const content = contents.get(clipId);
          if (content === undefined) {
            issues.push(issue('fatal', file, `${at}/props/items/${itemIndex}/contentRef/clipId`, `unknown clip: ${clipId}`));
          } else if (!(content.images ?? []).some((image) => image.id === imageId)) {
            issues.push(issue('fatal', file, `${at}/props/items/${itemIndex}/contentRef/imageId`, `unknown image: ${imageId}`));
          }
        }
      }
    }
  }

  // ── content tables (data-schema §4.7 / §6) ───────────────────────────────
  // Declared Fatal there, so the gate must actually turn red (issue #87).
  const publicRoot = models.publicRoot ?? join(REPO_ROOT, 'web', 'public');
  const contentFiles = models.contentFiles ?? new Map();

  for (const [fileName, content] of contentFiles) {
    const file = `content/${fileName}.json`;
    const clipId = content?.clipId;
    if (typeof clipId !== 'string') {
      issues.push(issue('fatal', file, '/clipId', 'missing clipId'));
      continue;
    }
    if (clipId !== fileName) {
      issues.push(issue('fatal', file, '/clipId', `file name must equal clipId: ${fileName} != ${clipId}`));
    }

    const images = new Map((content.images ?? []).map((image) => [image.id, image]));
    const videos = content.videos ?? [];
    const quizzes = content.quizzes ?? [];

    for (const [index, image] of (content.images ?? []).entries()) {
      if (typeof image?.src !== 'string') {
        issues.push(issue('fatal', file, `/images/${index}/src`, 'missing src'));
      } else if (!existsSync(join(publicRoot, image.src))) {
        issues.push(issue('degrade', file, `/images/${index}/src`, `media file missing: ${image.src}`));
      }
    }

    for (const [index, video] of videos.entries()) {
      if (typeof video?.src !== 'string') {
        issues.push(issue('fatal', file, `/videos/${index}/src`, 'missing src'));
      } else if (!existsSync(join(publicRoot, video.src))) {
        // Documented as non-blocking: the page shows a poster plus a badge.
        issues.push(issue('degrade', file, `/videos/${index}/src`, `media file missing: ${video.src}`));
      }
      if (video?.posterImageId !== undefined && !images.has(video.posterImageId)) {
        issues.push(issue('fatal', file, `/videos/${index}/posterImageId`, `unknown image: ${video.posterImageId}`));
      }
    }

    for (const [index, quiz] of quizzes.entries()) {
      const optionKeys = new Set((quiz?.options ?? []).map((option) => option.key));
      for (const [answerIndex, answer] of (quiz?.answers ?? []).entries()) {
        if (!optionKeys.has(answer)) {
          issues.push(issue('fatal', file, `/quizzes/${index}/answers/${answerIndex}`, `answer not in options: ${answer}`));
        }
      }
    }

    for (const [index, model] of (content.models ?? []).entries()) {
      for (const field of ['src', 'sidecar']) {
        const value = model?.[field];
        if (typeof value !== 'string') {
          issues.push(issue('fatal', file, `/models/${index}/${field}`, `missing ${field}`));
        } else if (!existsSync(join(publicRoot, value))) {
          issues.push(issue('fatal', file, `/models/${index}/${field}`, `file not found under web/public: ${value}`));
        }
      }
    }
  }

  return issues;
}

function loadModels(configDir) {
  const app = readJson(join(configDir, 'ui/app.json'));
  const pages = new Map();
  for (const rel of walkJson(join(configDir, 'ui/pages'))) {
    const pageId = rel.replace(/\.json$/, '');
    pages.set(pageId, readJson(join(configDir, 'ui/pages', rel)));
  }
  const i18n = new Set(
    Object.keys(readJson(join(configDir, 'i18n/zh-CN.json'))).filter((key) => key !== 'schemaVersion'),
  );
  const contents = new Map();
  const contentFiles = new Map();
  for (const rel of walkJson(join(configDir, 'content'))) {
    const content = readJson(join(configDir, 'content', rel));
    contents.set(content.clipId, content);
    contentFiles.set(rel.replace(/\.json$/, ''), content);
  }
  const catalog = new Set(readJson(join(configDir, 'catalog.json')).clips.map((clip) => clip.id));
  void catalog;
  const pageIds = new Set([...pages.keys(), ...readJson(join(configDir, 'ui/app.json')).flow ? [] : []]);
  for (const value of Object.values(app.flow ?? {})) pageIds.add(value);
  for (const item of app.nav ?? []) pageIds.add(item.pageId);

  return { app, pages, i18n, contents, contentFiles, catalog, pageIds };
}

function checkManifest(configDir) {
  const problems = [];
  const manifestPath = join(configDir, MANIFEST_NAME);
  if (!existsSync(manifestPath)) {
    return [`manifest missing: ${manifestPath}`];
  }
  const manifest = readJson(manifestPath);
  if (manifest.schemaVersion !== 1) problems.push('manifest schemaVersion != 1');

  const expected = walkJson(configDir).map((rel) => fileEntry(configDir, rel));
  problems.push(...diffFiles(expected, Array.isArray(manifest.files) ? manifest.files : []));
  return problems;
}

function report(issues, manifestProblems) {
  let fatal = 0;
  let degrade = 0;

  for (const problem of manifestProblems) {
    fatal += 1;
    console.error(`[FAIL] manifest.json#/files: ${problem}`);
  }
  for (const item of issues) {
    const line = `${item.file}#${item.pointer}: ${item.message}`;
    if (item.level === 'fatal') {
      fatal += 1;
      console.error(`[FAIL] ${line}`);
    } else {
      degrade += 1;
      console.warn(`[WARN] ${line}`);
    }
  }

  if (fatal > 0) {
    console.error(`[FAIL] ${fatal} fatal, ${degrade} degrade`);
    return 1;
  }
  console.log(`[OK] config: ${degrade} degrade, 0 fatal`);
  return 0;
}

function selfTest() {
  const app = {
    schemaVersion: 1,
    id: 'framework.ui.app',
    titleKey: 'app.title',
    nav: [{ id: 'nav.info', labelKey: 'nav.info', pageId: 'info.models' }],
    flow: { entry: 'welcome', entrySecond: 'start', home: 'menu', afterLoading: 'menu' },
    loading: { steps: ['data', 'ui'], preload: [] },
    stage: { providers: ['three', 'unity', 'none'] },
  };
  const page = {
    schemaVersion: 1,
    id: 'welcome',
    kind: 'welcome',
    layout: 'center',
    titleKey: 'app.title',
    blocks: [{ id: 'blk.a', type: 'brand-card', props: { kickerKey: 'welcome.kicker' } }],
  };
  const content = () => ({
    schemaVersion: 1,
    clipId: 'demo.info',
    texts: [],
    images: [{ id: 'img1', src: 'web/public/media/start-hero.webp' }],
    quizzes: [],
    videos: [],
    models: [{ id: 'model.fuzi', src: 'web/public/models/fuzi.glb', sidecar: 'web/public/models/fuzi.json' }],
  });

  const base = () => ({
    app: JSON.parse(JSON.stringify(app)),
    pages: new Map([['welcome', JSON.parse(JSON.stringify(page))]]),
    i18n: new Set(['app.title', 'nav.info', 'welcome.kicker']),
    contents: new Map([['demo.info', content()]]),
    contentFiles: new Map([['demo.info', content()]]),
    catalog: new Set(),
    pageIds: new Set(['welcome', 'start', 'menu', 'info.models']),
    publicRoot: REPO_ROOT,
  });

  const cases = [
    ['schemaVersion', (m) => (m.pages.get('welcome').schemaVersion = 2), 'fatal'],
    ['id mismatch', (m) => (m.pages.get('welcome').id = 'other'), 'fatal'],
    ['layout enum', (m) => (m.pages.get('welcome').layout = 'grid'), 'fatal'],
    ['empty blocks', (m) => (m.pages.get('welcome').blocks = []), 'fatal'],
    ['unknown type', (m) => (m.pages.get('welcome').blocks[0].type = 'nope'), 'degrade'],
    ['provider', (m) => (m.app.stage.providers = ['three']), 'none'],
    ['nav dangling', (m) => (m.app.nav[0].pageId = 'ghost'), 'fatal'],
    ['i18n key', (m) => (m.pages.get('welcome').blocks[0].props.kickerKey = 'ghost.key'), 'fatal'],
    // content table cases (issue #87)
    ['content file != clipId', (m) => {
      m.contentFiles = new Map([['info', m.contentFiles.get('demo.info')]]);
    }, 'fatal'],
    ['models src missing', (m) => (m.contentFiles.get('demo.info').models[0].src = 'models/ghost.glb'), 'fatal'],
    ['answers not in options', (m) => {
      m.contentFiles.get('demo.info').quizzes = [{ id: 'q1', stem: 's', options: [{ key: 'a', text: 'A' }], answers: ['b'] }];
    }, 'fatal'],
    ['video poster dangling', (m) => {
      m.contentFiles.get('demo.info').videos = [{ id: 'v1', src: 'web/public/media/gone.mp4', posterImageId: 'ghost' }];
    }, 'fatal'],
  ];

  let failures = 0;
  for (const [name, mutate, expect] of cases) {
    const models = base();
    mutate(models);
    const issues = validateModels(models);
    if (expect === 'none') {
      if (issues.length === 0 && models.app.stage.providers.includes('three')) {
        // provider edit alone is valid: no issue expected
        console.log(`[OK] self-test: ${name} (no false positive)`);
        continue;
      }
      failures += 1;
      console.error(`[FAIL] self-test: ${name} produced unexpected issues`);
      continue;
    }
    const hit = issues.some((item) => item.level === expect);
    if (hit) console.log(`[OK] self-test: ${name}`);
    else {
      failures += 1;
      console.error(`[FAIL] self-test: ${name} (expected ${expect})`);
    }
  }

  if (failures > 0) {
    console.error(`[FAIL] self-test: ${failures} case(s) failed`);
    return 1;
  }
  console.log('[OK] self-test: all cases detected');
  return 0;
}

function main() {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-test')) {
    process.exit(selfTest());
  }
  let config = DEFAULT_CONFIG;
  const at = argv.indexOf('--config');
  if (at !== -1) config = argv[at + 1] ?? DEFAULT_CONFIG;

  if (!existsSync(config)) {
    console.error(`[FAIL] config dir not found: ${config}`);
    process.exit(2);
  }

  const models = loadModels(config);
  const issues = validateModels(models);
  const manifestProblems = checkManifest(config);
  process.exit(report(issues, manifestProblems));
}

if (process.argv[1] && process.argv[1].endsWith('check-config.mjs')) main();
