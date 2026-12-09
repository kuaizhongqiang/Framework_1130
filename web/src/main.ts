// Assembly order matters (CSS last wins, shell before views). Plan §4.2.
import '@ds/tokens.css';
import './styles/base.css';
import '@ds/components.css';
import './styles/layout.css';
import './styles/views.css';
import './styles/app.css';
import './styles/assistant.css';
import { mountAssistant } from './assistant';
import { decideInitial, layoutOf, needsUnity, stageVisibleOf } from './app/flow';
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

function minVisibleOf(files: Record<string, unknown>): number {
  const app = files['ui/app.json'] as { loading?: { minVisibleMs?: unknown } } | undefined;
  const value = app?.loading?.minVisibleMs;
  return typeof value === 'number' && value >= 0 ? value : DEFAULT_MIN_VISIBLE_MS;
}

/**
 * Load the data layer and parse the UI model. Data readiness is independent of the Unity
 * session: pages can be fully usable before (or without) a 3D build.
 *
 * Progress comes from two real sources only: completed file count and the first render.
 */
async function loadUi(): Promise<void> {
  const startedAt = performance.now();
  uiStore.set({ status: 'loading', progress: 0 });

  const timeout = new Promise<never>((_, reject) => {
    setTimeout(() => reject(new Error('timeout')), DEFAULT_TIMEOUT_MS);
  });

  try {
    const data = await Promise.race([
      dataLoader.load(({ loaded, total }) => {
        const ratio = total === 0 ? 0 : loaded / total;
        // Keep the last 5% for parsing + first render; never claim 100% early.
        uiStore.set({ progress: Math.min(ratio * 0.95, 0.95) });
      }),
      timeout,
    ]);

    loadedFiles = data.files;
    const { model, issues } = parseUi(data.files);
    if (model === null) {
      const first = issues.find((item) => item.level === 'fatal');
      uiStore.set({
        status: 'failed',
        reason: 'shape',
        message: first === undefined ? '数据模型校验失败' : `${first.file}#${first.pointer}: ${first.message}`,
        progress: 1,
      });
      return;
    }

    // Warm cache must not flash the overlay away: hold it for the configured minimum.
    const waited = performance.now() - startedAt;
    const minVisible = minVisibleOf(data.files);
    if (waited < minVisible) await sleep(minVisible - waited);

    uiStore.set({ status: 'ready', model, progress: 1 });
  } catch (error) {
    const timedOut = error instanceof Error && error.message === 'timeout';
    uiStore.set({
      status: 'failed',
      reason: timedOut ? 'timeout' : error instanceof DataError ? error.reason : 'http',
      message: timedOut
        ? `数据加载超时（>${DEFAULT_TIMEOUT_MS} ms）：检查 Config/manifest.json 与 18 个数据文件`
        : error instanceof Error
          ? error.message
          : String(error),
      progress: 1,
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
  assistant: (open = true) => assistant.toggle(open),
};
