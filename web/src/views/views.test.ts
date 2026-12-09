import { afterEach, describe, expect, it } from 'vitest';
import { mountView, REGISTRY, unmountView } from './index';
import type { ViewContext, ViewId } from './view';
import type { SessionState } from '../stores/state';

class FakeRoot {
  html = '';
  dataset: Record<string, string> = {};
  set innerHTML(value: string) {
    this.html = value;
  }
  get innerHTML(): string {
    return this.html;
  }
  querySelectorAll(): unknown[] {
    return [];
  }
}

const READY: SessionState = { status: 'ready', dataProgress: 1, unityProgress: 1 };

function makeContext(state: SessionState = READY) {
  const listeners = new Set<(next: SessionState) => void>();
  const ctx: ViewContext = {
    get state() {
      return state;
    },
    navigate: () => {
      /* navigation is exercised through mountView in these tests */
    },
    ui: { status: 'idle', model: null, progress: 0 },
    data: {},
    buildStamp: 'test',
    stageHost: {} as HTMLElement,
    showStage: () => undefined,
    ensureUnity: () => Promise.resolve(),
    unityStatus: () => 'boot',
    onBridge: () => () => undefined,
    sendBridge: () => undefined,
    sendCommand: () => Promise.resolve({ ok: true, code: '', message: '' }),
    subscribe(listener) {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
    subscribeUi: () => () => undefined,
  };
  return { ctx, listeners };
}

afterEach(() => unmountView());

describe('view registry', () => {
  it('keeps the legacy nine views registered', () => {
    const ids: ViewId[] = ['boot', 'home', 'unit', 'session', 'quiz', 'table', 'knowledge', 'doc', 'records'];
    for (const id of ids) expect(REGISTRY[id], id).toBeDefined();
  });

  it('mounts every view and each one subscribes exactly once', () => {
    const markers: Array<[ViewId, string]> = [
      ['boot', '准备就绪'],
      ['home', '课程单元'],
      // Retired pages: a readable notice instead of an empty HUD over a hidden canvas (#84).
      ['unit', '已停用'],
      ['session', '已停用'],
      ['quiz', '已停用'],
      ['table', '暂无结果'],
      // knowledge 现在是数据驱动页：没有数据时给「尚未就位」而不是旧的写死文案
      ['knowledge', '页面数据尚未就位'],
      ['doc', '本模块暂无页面'],
      ['records', '还没有记录'],
    ];

    // Retired pages are static notices: no subscription by design (they no longer wait for
    // a Unity status they will never get).
    const retired = new Set<ViewId>(['unit', 'session', 'quiz']);

    for (const [id, marker] of markers) {
      const root = new FakeRoot();
      const { ctx, listeners } = makeContext();
      mountView(root as unknown as HTMLElement, id, ctx);
      expect(root.html, id).toContain(marker);
      expect(listeners.size, id).toBe(retired.has(id) ? 0 : 1);
      unmountView();
      expect(listeners.size, id).toBe(0);
    }
  });

  it('tears the previous view down before mounting the next', () => {
    const root = new FakeRoot();
    const { ctx, listeners } = makeContext();

    mountView(root as unknown as HTMLElement, 'boot', ctx);
    expect(listeners.size).toBe(1);

    mountView(root as unknown as HTMLElement, 'home', ctx);
    expect(root.html).toContain('课程单元');
    expect(listeners.size).toBe(1);
  });

  it('renders the failure code line when the session carries a reason', () => {
    const root = new FakeRoot();
    const { ctx } = makeContext({
      status: 'failed',
      reason: 'missing',
      message: '数据尚未就位：Config/manifest.json 取不到',
      dataProgress: 0,
      unityProgress: 0,
    });
    // `boot` is the page that renders every session status (unit/session/quiz are retired).
    mountView(root as unknown as HTMLElement, 'boot', ctx);
    expect(root.html).toContain('E_DATA_MISSING');
    expect(root.html).toContain('manifest.json');
  });
});
