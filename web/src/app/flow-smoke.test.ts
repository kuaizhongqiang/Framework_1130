// @vitest-environment happy-dom
// DOM smoke test for the P0 flow: shell skeleton, layout switching and the four pages.
// It replaces manual clicking; the browser is only needed for visual review.
import { afterEach, describe, expect, it } from 'vitest';
import { createShell } from './shell';
import { mountView, REGISTRY, unmountView } from '../views';
import type { SessionState } from '../stores/state';
import type { ViewContext, ViewId } from '../views/view';

const READY: SessionState = { status: 'ready', dataProgress: 1, unityProgress: 1 };
const LOADING: SessionState = { status: 'loading', dataProgress: 0.42, unityProgress: 0 };

function mount(id: ViewId, initial: SessionState = READY) {
  const host = document.createElement('div');
  document.body.append(host);
  const shell = createShell(host);
  const visited: ViewId[] = [];
  const listeners = new Set<(next: SessionState) => void>();
  let state = initial;

  const ctx: ViewContext = {
    get state() {
      return state;
    },
    navigate: (next) => visited.push(next),
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
  };

  mountView(shell.viewRoot, id, ctx);

  /** Push a new snapshot the way the store does. */
  const setState = (next: SessionState) => {
    state = next;
    for (const listener of [...listeners]) listener(state);
  };

  return { host, shell, visited, setState };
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

describe('flow pages', () => {
  it('renders welcome with a link to start', () => {
    const { shell } = mount('welcome');
    expect(shell.viewRoot.querySelector('[data-nav="start"]')).not.toBeNull();
    expect(shell.viewRoot.textContent).toContain('实训框架');
  });

  it('renders start with the hero image and keeps the button disabled while loading', () => {
    const { shell } = mount('start', LOADING);
    expect(shell.viewRoot.querySelector('.fw-hero__img')?.getAttribute('src')).toContain('start-hero.webp');
    expect(shell.viewRoot.querySelector('.fw-start')?.getAttribute('data-status')).toBe('loading');

    const enter = shell.viewRoot.querySelector('[data-nav="menu"]') as HTMLButtonElement | null;
    expect(enter?.disabled).toBe(true);
    expect(shell.viewRoot.textContent).toContain('42%');
  });

  it('enables the start button when the session becomes ready', () => {
    const { shell, setState } = mount('start', LOADING);
    const enter = () => shell.viewRoot.querySelector('[data-el="enter"]') as HTMLButtonElement;

    expect(enter().disabled).toBe(true);
    setState(READY);
    expect(enter().disabled).toBe(false);
    expect(shell.viewRoot.querySelector('.fw-start')?.getAttribute('data-status')).toBe('ready');
  });

  it('shows the failure code and a retry button on the start page', () => {
    const { shell, setState } = mount('start', LOADING);
    setState({ status: 'failed', reason: 'missing', message: '数据尚未就位', dataProgress: 0, unityProgress: 0 });

    const error = shell.viewRoot.querySelector('[data-el="error"]');
    expect(error?.hasAttribute('hidden')).toBe(false);
    expect(error?.textContent).toContain('E_DATA_MISSING');
    expect(error?.querySelector('[data-nav="start"]')).not.toBeNull();
  });

  it('renders menu with a link per task and disables the ones not implemented yet', () => {
    const { shell } = mount('menu');
    for (const id of ['info', 'training', 'knowledge']) {
      expect(shell.viewRoot.querySelector(`[data-nav="${id}"]`), id).not.toBeNull();
    }
    expect((shell.viewRoot.querySelector('[data-nav="info"]') as HTMLButtonElement).disabled).toBe(true);
    expect((shell.viewRoot.querySelector('[data-nav="training"]') as HTMLButtonElement).disabled).toBe(true);
    expect((shell.viewRoot.querySelector('[data-nav="knowledge"]') as HTMLButtonElement).disabled).toBe(false);
  });

  it('only makes clickable links to views that are actually registered', () => {
    const { shell } = mount('menu');
    const clickable = [...shell.viewRoot.querySelectorAll('[data-nav]')].filter(
      (element) => !(element as HTMLButtonElement).disabled,
    );
    expect(clickable.length).toBeGreaterThan(0);
    for (const element of clickable) {
      const target = (element as HTMLElement).dataset.nav as ViewId;
      expect(REGISTRY[target], target).toBeDefined();
    }
  });

  it('renders loading without a fake stage percentage', () => {
    const { shell } = mount('loading', { status: 'loading', dataProgress: 0.5, unityProgress: 0 });
    const text = shell.viewRoot.textContent ?? '';
    expect(text).toContain('data');
    expect(text).toContain('50%');
    expect(text).not.toContain('stage');
  });

  it('renders loading with a failure panel when the session failed', () => {
    const { shell } = mount('loading', {
      status: 'failed',
      reason: 'missing',
      message: '数据尚未就位',
      dataProgress: 0,
      unityProgress: 0,
    });
    expect(shell.viewRoot.textContent).toContain('加载失败');
    expect(shell.viewRoot.textContent).toContain('E_DATA_MISSING');
  });

  it('navigates through the delegated listener', () => {
    const { shell, visited } = mount('welcome');
    (shell.viewRoot.querySelector('[data-nav="start"]') as HTMLButtonElement).click();
    expect(visited).toEqual(['start']);
  });
});

describe('registry', () => {
  it('registers the four P0 pages', () => {
    for (const id of ['welcome', 'start', 'menu', 'loading'] as ViewId[]) {
      expect(REGISTRY[id], id).toBeDefined();
    }
  });
});
