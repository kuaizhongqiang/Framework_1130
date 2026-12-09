// @vitest-environment happy-dom
// DOM smoke test for the knowledge pages: directory → article, plus media degradation.
// happy-dom never loads resources, so images report naturalWidth 0 — exactly the "file
// missing" path the page must survive (plan §5.3 / P5 判据).
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { parseUi } from '../ui-schema/loader';
import type { UiModel, UiState } from '../ui-schema/types';
import { mountView, unmountView } from './index';
import type { SessionState } from '../stores/state';
import type { ViewContext, ViewId } from './view';

const CONFIG = join(process.cwd(), '..', 'Assets', 'StreamingAssets', 'Config');

function loadFiles(): Record<string, unknown> {
  const files: Record<string, unknown> = {};
  const visit = (dir: string) => {
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      if (entry.name.endsWith('.meta') || entry.name === 'manifest.json') continue;
      const full = join(dir, entry.name);
      if (entry.isDirectory()) visit(full);
      else if (entry.name.endsWith('.json')) {
        files[relative(CONFIG, full).split(sep).join('/')] = JSON.parse(readFileSync(full, 'utf8'));
      }
    }
  };
  visit(CONFIG);
  return files;
}

const FILES = loadFiles();
const MODEL: UiModel = parseUi(FILES).model as UiModel;
const UI: UiState = { status: 'ready', model: MODEL, progress: 1 };
const READY: SessionState = { status: 'ready', dataProgress: 1, unityProgress: 1 };

function mountKnowledge(id: ViewId) {
  const root = document.createElement('div');
  const host = document.createElement('div');
  document.body.append(root, host);
  const visited: ViewId[] = [];

  const ctx: ViewContext = {
    state: READY,
    ui: UI,
    data: FILES,
    buildStamp: 'test',
    stageHost: host,
    showStage: () => undefined,
    ensureUnity: () => Promise.resolve(),
    unityStatus: () => 'boot',
    onBridge: () => () => undefined,
    sendBridge: () => undefined,
    sendCommand: () => Promise.resolve({ ok: true, code: '', message: '' }),
    navigate: (next) => visited.push(next),
    subscribe: () => () => undefined,
    subscribeUi: () => () => undefined,
  };

  mountView(root, id, ctx);
  return { root, visited };
}

afterEach(() => {
  unmountView();
  document.body.innerHTML = '';
});

describe('knowledge.list', () => {
  it('lists every content entry as a directory item', () => {
    const { root } = mountKnowledge('knowledge.list');
    const items = [...root.querySelectorAll('[data-anchor]')];
    expect(items).toHaveLength(3);
    expect(root.textContent).toContain('低压电器基础');
    expect(root.textContent).toContain('安全须知');
  });

  it('navigates to the article page from an item', () => {
    const { root, visited } = mountKnowledge('knowledge.list');
    (root.querySelector('[data-anchor]') as HTMLButtonElement).click();
    expect(visited).toEqual(['knowledge.article']);
  });

  it('renders the gallery with a placeholder behind every image', () => {
    const { root } = mountKnowledge('knowledge.list');
    const images = [...root.querySelectorAll('img[data-media-guard]')];
    expect(images).toHaveLength(2);
    expect(root.querySelectorAll('[data-media-fallback]')).toHaveLength(2);
  });
});

describe('knowledge.article', () => {
  it('renders one section per text key with stable anchors', () => {
    const { root } = mountKnowledge('knowledge.article');
    const sections = [...root.querySelectorAll('.k-art__sec')];
    expect(sections).toHaveLength(3);
    expect(root.querySelector('#kb-kb-intro')).not.toBeNull();
    expect(root.querySelector('#kb-kb-safety')).not.toBeNull();
    expect(root.textContent).toContain('测量前必须断电并放电');
  });

  it('swaps a broken image for its placeholder instead of leaving a hole', () => {
    const { root } = mountKnowledge('knowledge.article');
    const image = root.querySelector('img[data-media-guard]') as HTMLImageElement;
    const fallback = image.parentElement?.querySelector('[data-media-fallback]') as HTMLElement | null;

    image.dispatchEvent(new Event('error'));

    expect(image.hidden).toBe(true);
    expect(fallback?.hidden).toBe(false);
  });

  it('degrades an unplayable video to poster plus a badge', () => {
    const { root } = mountKnowledge('knowledge.article');
    const video = root.querySelector('video[data-media-guard]') as HTMLVideoElement;
    const scope = video.closest('[data-video-guard]') as HTMLElement;
    const note = scope.querySelector('[data-media-note]') as HTMLElement;

    expect(note.hidden).toBe(true);
    video.dispatchEvent(new Event('error'));

    expect(video.hidden).toBe(true);
    expect(note.hidden).toBe(false);
    expect(root.textContent).toContain('暂不可播放');
  });
});
