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

/**
 * Load the data layer and parse the UI model. Data readiness is independent of the Unity
 * session: pages can be fully usable before (or without) a 3D build.
 */
async function loadUi(): Promise<void> {
  uiStore.set({ status: 'loading', progress: 0.05 });
  try {
    const data = await dataLoader.load();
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
    uiStore.set({ status: 'ready', model, progress: 1 });
  } catch (error) {
    const reason = error instanceof DataError ? error.reason : 'http';
    uiStore.set({
      status: 'failed',
      reason,
      message: error instanceof Error ? error.message : String(error),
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
