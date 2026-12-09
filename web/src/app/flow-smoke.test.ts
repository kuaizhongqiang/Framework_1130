// @vitest-environment happy-dom
// DOM smoke test for the P1 flow: shell skeleton, layout switching and the four pages
// rendered from the real Config/ data (ui/pages/*.json + i18n).
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { createShell } from './shell';
import { viewOfPage } from './flow';
import { parseUi } from '../ui-schema/loader';
import type { UiModel, UiState } from '../ui-schema/types';
import { mountView, REGISTRY, unmountView } from '../views';
import type { SessionState } from '../stores/state';
import type { ViewContext, ViewId } from '../views/view';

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
const READY_UI: UiState = { status: 'ready', model: MODEL, progress: 1 };
const READY: SessionState = { status: 'ready', dataProgress: 1, unityProgress: 1 };

function mount(id: ViewId, options: { ui?: UiState; state?: SessionState } = {}) {
  const host = document.createElement('div');
  document.body.append(host);
  const shell = createShell(host);
  const visited: ViewId[] = [];
  const stateListeners = new Set<(next: SessionState) => void>();
  const uiListeners = new Set<(next: UiState) => void>();
  let state = options.state ?? READY;
  let ui = options.ui ?? READY_UI;

  const stageHost = document.createElement('div');
  stageHost.className = 'fw-stage';

  const ctx: ViewContext = {
    get state() {
      return state;
    },
    get ui() {
      return ui;
    },
    data: FILES,
    buildStamp: '20261209.1',
    stageHost,
    showStage: () => undefined,
    ensureUnity: () => Promise.resolve(),
    unityStatus: () => state.status,
    onBridge: () => () => undefined,
    sendBridge: () => undefined,
    sendCommand: () => Promise.resolve({ ok: true, code: '', message: '' }),
    navigate: (next) => visited.push(next),
    subscribe: (listener) => {
      stateListeners.add(listener);
      return () => stateListeners.delete(listener);
    },
    subscribeUi: (listener) => {
      uiListeners.add(listener);
      return () => uiListeners.delete(listener);
    },
  };

  mountView(shell.viewRoot, id, ctx);

  const setUi = (next: UiState) => {
    ui = next;
    for (const listener of [...uiListeners]) listener(ui);
  };

  /** Remount through the real registry, exactly like `go()` does in main.ts. */
  const switchTo = (next: ViewId) => {
    mountView(shell.viewRoot, next, ctx);
  };

  return { host, shell, visited, setUi, switchTo, stageHost };
}

afterEach(() => {
  unmountView();
  document.body.innerHTML = '';
});

describe('shell skeleton', () => {
  it('keeps the stage layer and the page layer as siblings', () => {
    const { host, shell } = mount('welcome');
    expect(host.querySelector('.fw-app')).not.toBeNull();
    expect(host.querySelector('.fw-app > .fw-stage')).not.toBeNull();
    expect(host.querySelector('.fw-app > .fw-page')).not.toBeNull();
    expect(shell.canvas.id).toBe('unity-canvas');
  });

  it('switches layout without rebuilding or detaching the canvas', () => {
    const { shell } = mount('welcome');
    const canvas = shell.canvas;

    shell.setLayout('stage');
    expect(shell.viewRoot.dataset.layout).toBe('stage');

    shell.setLayout('center');
    expect(shell.viewRoot.dataset.layout).toBe('center');
    expect(shell.canvas).toBe(canvas);
    expect(canvas.isConnected).toBe(true);
  });

  it('hides the stage with visibility so Unity keeps a non-zero client size', () => {
    const { shell } = mount('welcome');

    shell.showStage(false);
    expect(shell.stage.style.visibility).toBe('hidden');
    expect(shell.stage.style.display).not.toBe('none');

    shell.showStage(true);
    expect(shell.stage.style.visibility).toBe('');
  });
});

describe('flow pages (data driven)', () => {
  it('renders welcome from ui/pages/welcome.json', () => {
    const { shell } = mount('welcome');
    expect(shell.viewRoot.textContent).toContain('实训框架');
    expect(shell.viewRoot.textContent).toContain('模型展示');
    expect(shell.viewRoot.querySelector('[data-nav="start"]')).not.toBeNull();
  });

  it('renders start with the hero image and the real progress', () => {
    const { shell } = mount('start', { ui: { status: 'loading', model: MODEL, progress: 0.42 } });
    expect(shell.viewRoot.querySelector('.fw-hero__img')?.getAttribute('src')).toContain('start-hero.webp');
    expect(shell.viewRoot.querySelector('.fw-start')?.getAttribute('data-status')).toBe('loading');
    // Two real segments: data = completed files, ui = first render (issue #77).
    expect(shell.viewRoot.textContent).toMatch(/\d+ \/ \d+ 文件/);
    expect(
      shell.viewRoot.querySelector('[data-step="data"] .fw-progress__bar')?.getAttribute('style'),
    ).toContain('--progress:42%');
    // The start poster only reports the `data` segment; the loading overlay adds `ui`.
    expect(shell.viewRoot.querySelectorAll('.fw-step')).toHaveLength(1);

    const enter = shell.viewRoot.querySelector('[data-nav="menu"]') as HTMLButtonElement | null;
    expect(enter).not.toBeNull();
    expect(enter?.disabled).toBe(true);
  });

  it('enables the start button when the data becomes ready', () => {
    const { shell, setUi } = mount('start', { ui: { status: 'loading', model: MODEL, progress: 0.2 } });
    const enter = () => shell.viewRoot.querySelector('[data-nav="menu"]') as HTMLButtonElement;
    expect(enter().disabled).toBe(true);

    setUi(READY_UI);
    expect(enter().disabled).toBe(false);
    expect(shell.viewRoot.querySelector('.fw-start')?.getAttribute('data-status')).toBe('ready');
  });

  it('shows the failure code on the start page', () => {
    const { shell } = mount('start', {
      ui: { status: 'failed', model: MODEL, progress: 1, reason: 'missing', message: '数据尚未就位' },
    });
    const text = shell.viewRoot.textContent ?? '';
    expect(text).toContain('数据尚未就位');
    // `error-panel.codeFrom` prefixes the namespace (issue #72): E_DATA_* for data failures.
    expect(text).toContain('E_DATA_MISSING');
  });

  it('renders menu cards from data and disables the ones not implemented yet', () => {
    const { shell } = mount('menu');
    const card = (id: string) => shell.viewRoot.querySelector(`[data-nav="${id}"]`) as HTMLButtonElement | null;
    expect(card('knowledge.list')).not.toBeNull();
    expect(card('knowledge.list')?.disabled).toBe(false);

    // P3/P4 enabled every task; nothing should be gated any more.
    const disabled = [...shell.viewRoot.querySelectorAll('.fw-menu__card[disabled]')];
    expect(disabled.length).toBe(0);
    expect(card('info.models')?.disabled).toBe(false);
    expect(card('training.crane')?.disabled).toBe(false);
  });

  it('only makes clickable links to views that are actually registered', () => {
    const { shell } = mount('menu');
    const clickable = [...shell.viewRoot.querySelectorAll('[data-nav]')].filter(
      (element) => !(element as HTMLButtonElement).disabled,
    );
    expect(clickable.length).toBeGreaterThan(0);
    for (const element of clickable) {
      const target = (element as HTMLElement).dataset.nav ?? '';
      const view = viewOfPage(target);
      expect(REGISTRY[view], `${target} -> ${view}`).toBeDefined();
    }
  });

  it('renders loading progress and the failure panel', () => {
    const { shell } = mount('loading', { ui: { status: 'loading', model: MODEL, progress: 0.5 } });
    expect(shell.viewRoot.textContent).toMatch(/\d+ \/ \d+ 文件/);
    expect(shell.viewRoot.querySelectorAll('.fw-step')).toHaveLength(2);
    expect(shell.viewRoot.textContent).not.toContain('stage');
  });

  it('shows a readable placeholder when the data model is missing', () => {
    const { shell } = mount('menu', { ui: { status: 'idle', model: null, progress: 0 } });
    expect(shell.viewRoot.textContent).toContain('页面数据尚未就位');
  });

  it('navigates through the delegated listener', () => {
    const { shell, visited } = mount('welcome');
    (shell.viewRoot.querySelector('[data-nav="start"]') as HTMLButtonElement).click();
    expect(visited).toEqual(['start']);
  });
});

describe('stage ownership (plan §4.6)', () => {
  it('creates the three host on the info page and removes it on leave', () => {
    const { stageHost, switchTo } = mount('info');
    expect(stageHost.querySelector('.fw-three-host')).not.toBeNull();

    switchTo('menu');
    expect(stageHost.querySelector('.fw-three-host')).toBeNull();
  });

  it('keeps the Unity canvas mounted across info → training → menu', () => {
    const { shell, switchTo } = mount('info');
    const canvas = shell.canvas;
    expect(canvas.isConnected).toBe(true);

    switchTo('training');
    expect(shell.canvas).toBe(canvas);
    expect(canvas.isConnected).toBe(true);

    switchTo('menu');
    expect(shell.canvas).toBe(canvas);
    expect(canvas.isConnected).toBe(true);
  });
});

describe('registry', () => {
  it('registers the four P0 pages', () => {
    for (const id of ['welcome', 'start', 'menu', 'loading'] as ViewId[]) {
      expect(REGISTRY[id], id).toBeDefined();
    }
  });
});
