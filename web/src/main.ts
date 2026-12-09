// Assembly order matters (CSS last wins, shell before views). Plan §4.2.
import '@ds/tokens.css';
import './styles/base.css';
import '@ds/components.css';
import './styles/layout.css';
import './styles/views.css';
import './styles/app.css';
import './styles/assistant.css';
import { mountAssistant } from './assistant';
import { decideInitial, layoutOf, needsUnity, shouldApplyEntry, stageVisibleOf } from './app/flow';
import { createShell } from './app/shell';
import { createDataLoader, DataError } from './data';
import { createSessionStore, type SessionState } from './stores/state';
import { createUiStore } from './stores/ui';
import { createCliProxy } from './unity/cliProxy';
import { createUnitySession } from './unity/session';
import { parseUi } from './ui-schema/loader';
import { registerDiagnostics } from './ui/diagnostics';
import { mountView, REGISTRY } from './views';
import type { ViewContext, ViewId } from './views/view';

const root = document.querySelector<HTMLDivElement>('#app');
if (!root) throw new Error('missing #app host');

const shell = createShell(root);
const store = createSessionStore();
const uiStore = createUiStore();
const session = createUnitySession({ canvas: shell.canvas, store });
const cliProxy = createCliProxy(session.bridge);
const dataLoader = createDataLoader();

/** Data files keyed by manifest path; read by the render environment (counters, refs). */
let loadedFiles: Record<string, unknown> = {};

registerDiagnostics(() => ({
  channel: 'jslib(up) + SendMessage(down)',
  hostMounted: session.bridge.hostMounted,
  buildStamp: session.buildStamp,
  stats: session.bridge.stats(),
  ui: uiStore.get().status,
  pages: Object.keys(uiStore.get().model?.pages ?? {}).length,
}));

/** Single navigation entry: layout is owned by the shell, never by a view. */
function go(id: ViewId): void {
  shell.setLayout(layoutOf(id));
  shell.showStage(stageVisibleOf(id));
  mountView(shell.viewRoot, id, ctx);
  // Unity is loaded on demand: only pages that actually need it pay for the runtime.
  if (needsUnity(id)) void session.ensureStarted();
}

const ctx: ViewContext = {
  get state() {
    return store.get();
  },
  get ui() {
    return uiStore.get();
  },
  get data() {
    return loadedFiles;
  },
  get buildStamp() {
    return session.buildStamp;
  },
  get stageHost() {
    return shell.stage;
  },
  showStage: (visible: boolean) => shell.showStage(visible),
  ensureUnity: () => session.ensureStarted(),
  unityStatus: () => store.get().status,
  onBridge: (type, handler) =>
    session.bridge.on(type, (envelope) => handler(envelope.payload as Record<string, unknown>)),
  sendBridge: (type, payload) => session.send(type, payload),
  sendCommand: (type, payload, timeoutMs) => session.sendCommand(type, payload, timeoutMs),
  navigate: (id: ViewId) => go(id),
  subscribe: (listener) => store.subscribe(listener),
  subscribeUi: (listener) => uiStore.subscribe(listener),
};

/** Loading timing (plan §5.0.2). `ui/app.json` may raise the minimum, not the timeout. */
const DEFAULT_TIMEOUT_MS = 20_000;
const DEFAULT_MIN_VISIBLE_MS = 450;

function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, ms);
  });
}

/**
 * Load the data layer and parse the UI model. Data readiness is independent of the Unity
 * session: pages can be fully usable before (or without) a 3D build.
 *
 * `ui/app.json` is fetched first (loader) so `loading.timeoutMs` / `minVisibleMs` are real
 * settings rather than hard-coded constants (issue #77). Progress has exactly two real
 * sources: completed files and the first render.
 */
async function loadUi(): Promise<void> {
  const startedAt = performance.now();
  uiStore.set({ status: 'loading', phase: 'manifest', progress: 0, filesLoaded: 0, filesTotal: 0 });

  let timeoutMs = DEFAULT_TIMEOUT_MS;
  let minVisible = DEFAULT_MIN_VISIBLE_MS;

  let rejectOnTimeout: ((error: Error) => void) | null = null;
  const timedOut = new Promise<never>((_, reject) => {
    rejectOnTimeout = reject;
  });
  let timer = window.setTimeout(() => rejectOnTimeout?.(new Error('timeout')), timeoutMs);
  const retime = (): void => {
    window.clearTimeout(timer);
    timer = window.setTimeout(() => rejectOnTimeout?.(new Error('timeout')), timeoutMs);
  };

  try {
    const data = await Promise.race([
      dataLoader.load({
        onFile: ({ loaded, total }) => {
          const ratio = total === 0 ? 0 : loaded / total;
          // Keep the last 5% for parsing + first render; never claim 100% early.
          uiStore.set({
            phase: 'files',
            filesLoaded: loaded,
            filesTotal: total,
            progress: Math.min(ratio * 0.95, 0.95),
          });
        },
        onConfig: (config) => {
          const loading = (config as { loading?: { minVisibleMs?: unknown; timeoutMs?: unknown } }).loading;
          if (typeof loading?.timeoutMs === 'number' && loading.timeoutMs > 0) {
            timeoutMs = loading.timeoutMs;
            retime();
          }
          if (typeof loading?.minVisibleMs === 'number' && loading.minVisibleMs >= 0) {
            minVisible = loading.minVisibleMs;
          }
        },
      }),
      timedOut,
    ]);
    window.clearTimeout(timer);

    loadedFiles = data.files;
    uiStore.set({ phase: 'render' });

    const { model, issues } = parseUi(data.files);
    if (model === null) {
      const first = issues.find((item) => item.level === 'fatal');
      uiStore.set({
        status: 'failed',
        reason: 'shape',
        message: first === undefined ? '数据模型校验失败' : `${first.file}#${first.pointer}: ${first.message}`,
        progress: 1,
        phase: 'done',
        elapsedMs: performance.now() - startedAt,
      });
      return;
    }

    // Warm cache must not flash the overlay away: hold it for the configured minimum.
    const waited = performance.now() - startedAt;
    if (waited < minVisible) await sleep(minVisible - waited);

    uiStore.set({
      status: 'ready',
      phase: 'done',
      model,
      progress: 1,
      elapsedMs: performance.now() - startedAt,
    });

    // Optional prefetch (`app.loading.preload`): code chunk and IBL only, never a model.
    const preload = model.app.loading.preload ?? [];
    if (preload.includes('three-chunk')) void import('./stage/threeStage');
    if (preload.includes('env') && model.app.stage.environmentUrl !== undefined) {
      void fetch(new URL(model.app.stage.environmentUrl, new URL('.', document.baseURI)).href).catch(() => undefined);
    }

    // `app.flow.entry` is data, but it only decides where a *cold* visit starts: if the user
    // already navigated while the files were loading, leave them where they are (issue #83).
    const entry = model.app.flow.entry as ViewId;
    const explicitView = new URLSearchParams(window.location.search).get('view') !== null;
    if (
      entry in REGISTRY &&
      shouldApplyEntry({
        currentView: shell.viewRoot.dataset.viewId ?? '',
        bootView,
        entry,
        explicitView,
        forced: initial.forced !== undefined,
      })
    ) {
      go(entry);
    }
  } catch (error) {
    window.clearTimeout(timer);
    const isTimeout = error instanceof Error && error.message === 'timeout';
    uiStore.set({
      status: 'failed',
      reason: isTimeout ? 'timeout' : error instanceof DataError ? error.reason : 'http',
      message: isTimeout
        ? `数据加载超时（>${Math.round(timeoutMs)} ms）：检查 Config/manifest.json 与数据文件`
        : error instanceof Error
          ? error.message
          : String(error),
      progress: 1,
      phase: 'done',
      elapsedMs: performance.now() - startedAt,
    });
  }
}

// Priority: ?state= (acceptance hook) > ?view= > entry view. Plan §5.0.1.
const initial = decideInitial(window.location.search, Object.keys(REGISTRY));
if (initial.forced === 'failed') {
  store.set({
    status: 'failed',
    reason: 'missing',
    message: '数据尚未就位：Config/manifest.json 取不到（验收钩子）',
  });
} else {
  if (initial.forced !== undefined) store.set({ status: initial.forced as SessionState['status'] });
  // No eager `session.start()`: `go()` starts Unity only for pages that declare it.
  void loadUi();
}

void cliProxy.attach();

/** The view mounted at boot: `flow.entry` may only redirect while the user is still here. */
const bootView: ViewId = initial.view;
go(initial.view);

const assistant = mountAssistant({
  canvas: shell.canvas,
  viewRoot: shell.viewRoot,
  views: Object.keys(REGISTRY),
  navigate: (view) => {
    if (view in REGISTRY) go(view as ViewId);
  },
  state: () => store.get(),
  bridge: () => session.bridge.hostMounted,
  sendCommand: (type, payload, timeoutMs) => session.sendCommand(type, payload, timeoutMs),
});

window.addEventListener('pagehide', () => session.bridge.flush());

// Diagnostics for acceptance (browser console / CLI): current view + bridge counters.
let lastSnapshot: unknown = null;
session.bridge.on('state.snapshot', (envelope) => {
  lastSnapshot = envelope.payload;
});

(window as unknown as Record<string, unknown>).__frameworkViews = {
  current: () => shell.viewRoot.dataset.viewId ?? '',
  layout: () => shell.viewRoot.dataset.layout ?? '',
  navigate: (id: ViewId) => go(id),
  diagnostics: () => ({ buildStamp: session.buildStamp, stats: session.bridge.stats() }),
  ui: () => ({ status: uiStore.get().status, pages: Object.keys(uiStore.get().model?.pages ?? {}) }),
  command: (type: string, payload: Record<string, unknown> = {}) => session.sendCommand(type, payload),
  query: () => session.send('state.query', {}),
  snapshot: () => lastSnapshot,
  /** Region rectangles for acceptance A-WEB-5 (paste into the PR, no screenshots needed). */
  regions: () =>
    [...shell.viewRoot.querySelectorAll<HTMLElement>('.fw-region')].map((element) => {
      const rect = element.getBoundingClientRect();
      return {
        region: element.dataset.region ?? '',
        x: Math.round(rect.x),
        y: Math.round(rect.y),
        width: Math.round(rect.width),
        height: Math.round(rect.height),
      };
    }),
  assistant: (open = true) => assistant.toggle(open),
};
