// Runs the runtime parser against the real Config/ files, then breaks copies of them to
// prove every fatal rule fires. Same rules as tools/data/check-config.mjs (ui-schema §7).
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { describe, expect, it } from 'vitest';
import { parseUi, translate } from './loader';
import { renderBlocks, type RenderEnv } from './render';
import type { UiModel } from './types';

const CONFIG = join(process.cwd(), '..', 'Assets', 'StreamingAssets', 'Config');

function toPosix(path: string): string {
  return path.split(sep).join('/');
}

function loadRealFiles(): Record<string, unknown> {
  const files: Record<string, unknown> = {};
  const visit = (dir: string) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      if (entry.name.endsWith('.meta') || entry.name === 'manifest.json') continue;
      const full = join(dir, entry.name);
      if (entry.isDirectory()) visit(full);
      else if (entry.name.endsWith('.json')) {
        files[toPosix(relative(CONFIG, full))] = JSON.parse(readFileSync(full, 'utf8'));
      }
    }
  };
  visit(CONFIG);
  return files;
}

function clone(files: Record<string, unknown>): Record<string, unknown> {
  return JSON.parse(JSON.stringify(files));
}

/** Content tables straight from the real files, so P5 blocks see real texts/images/videos. */
function realContents(): RenderEnv['contents'] {
  const out: RenderEnv['contents'] = {};
  for (const [path, value] of Object.entries(real)) {
    if (!path.startsWith('content/') || typeof value !== 'object' || value === null) continue;
    const content = value as { clipId?: string; texts?: unknown[]; images?: unknown[]; videos?: unknown[] };
    if (typeof content.clipId !== 'string') continue;
    out[content.clipId] = { texts: content.texts, images: content.images, videos: content.videos };
  }
  return out;
}

function envFor(model: UiModel, overrides: Partial<RenderEnv> = {}): RenderEnv {
  return {
    model,
    status: 'ready',
    buildStamp: '20261209.1',
    catalogClips: 3,
    clips: { crane: { totalSteps: 15 } },
    contents: realContents(),
    progress: 1,
    ...overrides,
  };
}

const real = loadRealFiles();

describe('parseUi (real data)', () => {
  it('parses every page with no fatal issue', () => {
    const { model, issues } = parseUi(real);
    expect(issues.filter((item) => item.level === 'fatal')).toEqual([]);
    expect(model).not.toBeNull();
    expect(Object.keys(model?.pages ?? {}).sort()).toEqual([
      'info.models',
      'knowledge.article',
      'knowledge.list',
      'loading',
      'menu',
      'start',
      'training.crane',
      'welcome',
    ]);
  });

  it('keeps the entry flow readable', () => {
    const { model } = parseUi(real);
    expect(model?.app.flow.entry).toBe('welcome');
    expect(model?.app.flow.entrySecond).toBe('start');
    expect(model?.app.flow.home).toBe('menu');
    expect(model?.app.loading.steps).toEqual(['data', 'ui']);
  });

  it('renders the menu card-grid from data', () => {
    const { model } = parseUi(real);
    const page = model!.pages.menu;
    const html = renderBlocks(page, envFor(model!));
    expect(html).toContain('data-nav="knowledge.list"');
    // P3/P4 enabled every task, so the menu has no gated cards left.
    expect(html).not.toContain('disabled');
    expect(html).toContain('任务条目');
  });

  it('renders stage pages into named regions', () => {
    const { model } = parseUi(real);
    const page = model!.pages['info.models'];
    const html = renderBlocks(page, envFor(model!));
    for (const region of ['top', 'left', 'right', 'dock']) {
      expect(html, region).toContain(`data-region="${region}"`);
    }
  });

  it('renders the P5 reading blocks from the content table', () => {
    const { model } = parseUi(real);
    const html = renderBlocks(model!.pages['knowledge.article'], envFor(model!));
    expect(html).toContain('低压电器基础');
    expect(html).toContain('id="kb-kb-intro"');
    expect(html).toContain('media/kb/lv-02.webp');
    // The demo clip is not in the repo yet: the video block still renders with a poster.
    expect(html).toContain('media/kb/clip-01.mp4');
    expect(html).toContain('data-media-note');
  });

  it('renders the directory tree and gallery', () => {
    const { model } = parseUi(real);
    const html = renderBlocks(model!.pages['knowledge.list'], envFor(model!));
    expect(html).toContain('data-nav="knowledge.article"');
    expect(html).toContain('data-anchor="kb-kb-tools"');
    expect(html).toContain('media/kb/lv-01.webp');
  });
});

describe('parseUi (negative cases)', () => {
  it('rejects a wrong schemaVersion', () => {
    const files = clone(real);
    (files['ui/app.json'] as Record<string, unknown>).schemaVersion = 2;
    expect(parseUi(files).issues.some((item) => item.level === 'fatal')).toBe(true);
  });

  it('rejects a page id that differs from its filename', () => {
    const files = clone(real);
    (files['ui/pages/menu.json'] as Record<string, unknown>).id = 'other';
    expect(parseUi(files).issues.some((item) => item.pointer === '/id')).toBe(true);
  });

  it('rejects an unknown layout', () => {
    const files = clone(real);
    (files['ui/pages/menu.json'] as Record<string, unknown>).layout = 'grid';
    expect(parseUi(files).issues.some((item) => item.pointer === '/layout')).toBe(true);
  });

  it('rejects empty blocks', () => {
    const files = clone(real);
    (files['ui/pages/menu.json'] as Record<string, unknown>).blocks = [];
    expect(parseUi(files).issues.some((item) => item.pointer === '/blocks')).toBe(true);
  });

  it('degrades an unknown block type instead of failing the page', () => {
    const files = clone(real);
    const page = files['ui/pages/menu.json'] as Record<string, unknown>;
    (page.blocks as Array<Record<string, unknown>>)[0].type = 'nope';
    const issues = parseUi(files).issues;
    expect(issues.some((item) => item.level === 'degrade')).toBe(true);
    expect(issues.some((item) => item.level === 'fatal')).toBe(false);
  });

  it('rejects a provider the app does not allow', () => {
    const files = clone(real);
    (files['ui/pages/training.crane.json'] as Record<string, unknown>).stage = { provider: 'cuber' };
    expect(parseUi(files).issues.some((item) => item.pointer === '/stage/provider')).toBe(true);
  });

  it('rejects a dangling nav pageId', () => {
    const files = clone(real);
    const app = files['ui/app.json'] as Record<string, unknown>;
    (app.nav as Array<Record<string, unknown>>)[0].pageId = 'ghost';
    expect(parseUi(files).issues.some((item) => item.pointer.startsWith('/nav/0/pageId'))).toBe(true);
  });

  it('rejects an unsupported valueFrom and a dangling i18n key', () => {
    const files = clone(real);
    const page = files['ui/pages/menu.json'] as Record<string, unknown>;
    const blocks = page.blocks as Array<Record<string, unknown>>;
    const stats = blocks.find((block) => block.type === 'stat-grid') as Record<string, unknown>;
    const rows = (stats.props as Record<string, unknown>).rows as Array<Record<string, unknown>>;
    rows[0].valueFrom = 'catalog.ghost';
    const issues = parseUi(files).issues;
    expect(issues.some((item) => item.pointer.includes('/valueFrom'))).toBe(true);

    const files2 = clone(real);
    const page2 = files2['ui/pages/menu.json'] as Record<string, unknown>;
    const blocks2 = page2.blocks as Array<Record<string, unknown>>;
    ((blocks2[0].props as Record<string, unknown>).titleKey as string) = 'ghost.title';
    expect(parseUi(files2).issues.some((item) => item.message.includes('ghost.title'))).toBe(true);
  });
});

describe('translate', () => {
  it('returns the text for a known key', () => {
    const { model } = parseUi(real);
    expect(translate(model, 'app.title')).toBe('实训框架');
  });

  it('marks an unknown key instead of rendering blank', () => {
    expect(translate(null, 'nope.title')).toBe('[nope.title]');
  });
});
