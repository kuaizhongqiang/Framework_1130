// @vitest-environment happy-dom
// DOM smoke test for the training page: the bridge drives the rail / panel / quiz, and
// the page answers through the same bridge. No Unity needed.
import { readFileSync, readdirSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { afterEach, describe, expect, it } from 'vitest';
import { parseUi } from '../ui-schema/loader';
import type { UiModel, UiState } from '../ui-schema/types';
import { mountView, unmountView } from './index';
import type { SessionState } from '../stores/state';
import type { ViewContext } from './view';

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
const FAILED: SessionState = { status: 'failed', reason: 'missing', message: 'Unity 产物缺失', dataProgress: 1, unityProgress: 0 };

function mountTraining(state: SessionState, initialData: Record<string, unknown> = FILES) {
  const root = document.createElement('div');
  const host = document.createElement('div');
  document.body.append(root, host);

  const bridge = new Map<string, Array<(payload: Record<string, unknown>) => void>>();
  const sent: Array<{ type: string; payload: Record<string, unknown> }> = [];
  const commands: Array<{ type: string; payload: Record<string, unknown> }> = [];
  const uiListeners = new Set<(next: UiState) => void>();
  let data = initialData;

  const ctx: ViewContext = {
    get state() {
      return state;
    },
    ui: UI,
    get data() {
      return data;
    },
    buildStamp: 'test',
    stageHost: host,
    showStage: () => undefined,
    ensureUnity: () => Promise.resolve(),
    unityStatus: () => state.status,
    onBridge: (type, handler) => {
      const list = bridge.get(type) ?? [];
      list.push(handler);
      bridge.set(type, list);
      return () => {
        const current = bridge.get(type) ?? [];
        bridge.set(
          type,
          current.filter((item) => item !== handler),
        );
      };
    },
    sendBridge: (type, payload) => sent.push({ type, payload }),
    sendCommand: (type, payload) => {
      commands.push({ type, payload });
      return Promise.resolve({ ok: true, code: '', message: '' });
    },
    navigate: () => undefined,
    subscribe: () => () => undefined,
    subscribeUi: (listener) => {
      uiListeners.add(listener);
      return () => uiListeners.delete(listener);
    },
  };

  mountView(root, 'training', ctx);
  const emit = (type: string, payload: Record<string, unknown>) => {
    for (const handler of bridge.get(type) ?? []) handler(payload);
  };
  /** Simulate the 18 data files landing after the view mounted (cold deep link). */
  const setData = (next: Record<string, unknown>) => {
    data = next;
    for (const listener of [...uiListeners]) listener(UI);
  };
  return { root, emit, sent, commands, setData };
}

afterEach(() => {
  unmountView();
  document.body.innerHTML = '';
});

describe('training page', () => {
  it('says it is waiting when the runtime is absent', () => {
    const { root } = mountTraining(FAILED);
    expect(root.textContent).toContain('等待');
    expect(root.textContent).toContain('Unity 未就绪');
  });

  it('draws the rail from chain.started and step.enter', () => {
    const { root, emit } = mountTraining(FAILED);
    emit('chain.started', { clipId: 'crane', processCount: 3, totalSteps: 5 });
    emit('step.enter', { stepId: 's2', displayId: 'crane.p1.s2', processIndex: 0, stepIndex: 1, index: 2, total: 5 });

    const items = [...root.querySelectorAll('[data-step-jump]')];
    expect(items).toHaveLength(5);
    expect(root.textContent).toContain('步骤 2 / 5');
    expect(root.textContent).toContain('crane.p1.s2');
    // items[0] = step 1, items[1] = step 2 (the current one)
    expect(items[0]?.getAttribute('data-s')).toBe('done');
    expect(items[1]?.getAttribute('data-s')).toBe('run');
    expect(items[2]?.getAttribute('data-s')).toBe('todo');
  });

  it('shows a panel from the content table and confirms it', () => {
    const { root, emit, sent } = mountTraining(FAILED);
    emit('hud.panel.show', { displayId: 'd', panelId: 'p1', contentId: 'crane.p01.intro' });
    expect(root.textContent).toContain('进程 1 · 准备');

    (root.querySelector('[data-panel-confirm]') as HTMLButtonElement).click();
    expect(sent.at(-1)).toEqual({ type: 'hud.panel.confirm', payload: { panelId: 'p1' } });
  });

  it('renders quiz options from the content table and submits the selection', () => {
    const { root, emit, commands } = mountTraining(FAILED);
    emit('quiz.show', { displayId: 'd', questionId: 'q1' });
    const options = [...root.querySelectorAll('[data-quiz-key]')];
    expect(options).toHaveLength(2);

    (options[0] as HTMLButtonElement).click();
    (root.querySelector('[data-quiz-submit]') as HTMLButtonElement).click();
    expect(commands.at(-1)).toEqual({ type: 'quiz.submit', payload: { questionId: 'q1', selected: ['a'] } });
  });

  it('shows the step text by displayId and keeps a missing panel image as a placeholder', () => {
    const { root, emit } = mountTraining(FAILED);
    emit('chain.started', { clipId: 'crane', processCount: 3, totalSteps: 15 });
    emit('step.enter', { stepId: 's2', displayId: 'crane.p01.s02', processIndex: 0, stepIndex: 1, index: 2, total: 15 });
    // `displayId` is `<clipId>.pNN.sMM`, the same shape as the content keys (issue #85).
    expect(root.textContent).toContain('第 2 步 · 泄压');

    emit('hud.panel.show', { panelId: 'structure', contentId: 'crane.p02.structure', imageId: 'valve_structure' });
    expect(root.textContent).toContain('阀门结构');
    expect(root.querySelector('.k-dfig figcaption')?.textContent).toBe('valve_structure');
  });

  it('resolves the panel text when data arrives after mount (issue #73)', () => {
    const { root, emit, setData } = mountTraining(FAILED, {});
    emit('hud.panel.show', { displayId: 'd', panelId: 'p1', contentId: 'crane.p01.intro' });
    expect(root.textContent).toContain('内容表未登记');

    setData(FILES);
    expect(root.textContent).toContain('进程 1 · 准备');
    expect(root.textContent).toContain('观察设备外观');
  });

  it('restores only the current step from a snapshot', () => {
    const { root, emit } = mountTraining(FAILED);
    emit('chain.started', { clipId: 'crane', processCount: 3, totalSteps: 5 });
    emit('step.enter', { stepId: 's2', displayId: 's2', processIndex: 0, stepIndex: 1, index: 2, total: 5 });
    emit('state.snapshot', { phase: 'paused', playing: false, clipId: 'crane', taskType: 'training', stepId: 's4', bridge: {} });

    expect(root.textContent).toContain('断线期间进度未知');
    expect(root.textContent).toContain('s4');
    const items = [...root.querySelectorAll('[data-step-jump]')];
    expect(items.every((item) => item.getAttribute('data-s') === 'todo')).toBe(true);
  });
});
