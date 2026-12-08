// Assembly order matters (CSS last wins, shell before views). Plan §3.2.
import '@ds/tokens.css';
import '@ds/components.css';
import '@ds/_shell.css';
import './styles/app.css';
import './styles/assistant.css';
import { mountAssistant } from './assistant';
import { createShell } from './app/shell';
import { createSessionStore, type SessionState } from './stores/state';
import { createCliProxy } from './unity/cliProxy';
import { createUnitySession } from './unity/session';
import { registerDiagnostics } from './ui/diagnostics';
import { mountView, REGISTRY } from './views';
import type { ViewContext, ViewId } from './views/view';

const root = document.querySelector<HTMLDivElement>('#app');
if (!root) throw new Error('missing #app host');

const shell = createShell(root);
const store = createSessionStore();
const session = createUnitySession({ canvas: shell.canvas, store });
const cliProxy = createCliProxy(session.bridge);
const params = new URLSearchParams(window.location.search);

registerDiagnostics(() => ({
  channel: 'jslib(up) + SendMessage(down)',
  hostMounted: session.bridge.hostMounted,
  buildStamp: session.buildStamp,
  stats: session.bridge.stats(),
}));

const ctx: ViewContext = {
  get state() {
    return store.get();
  },
  navigate: (id: ViewId) => mountView(shell.viewRoot, id, ctx),
  subscribe: (listener) => store.subscribe(listener),
};

// Review hook: ?state=failed renders the failure screen without a Unity build.
const forcedState = params.get('state');
const allowedStatus: SessionState['status'][] = ['boot', 'loading', 'ready', 'failed'];
if (forcedState && (allowedStatus as string[]).includes(forcedState)) {
  const status = forcedState as SessionState['status'];
  store.set(
    status === 'failed'
      ? { status, reason: 'missing', message: '数据尚未就位：Config/manifest.json 取不到（G2 阶段产出）' }
      : { status },
  );
} else {
  void session.start();
}

void cliProxy.attach();

const requested = params.get('view') as ViewId | null;
const initial: ViewId = requested && requested in REGISTRY ? requested : 'boot';
mountView(shell.viewRoot, initial, ctx);

const assistant = mountAssistant({
  canvas: shell.canvas,
  viewRoot: shell.viewRoot,
  views: Object.keys(REGISTRY),
  navigate: (view) => {
    if (view in REGISTRY) mountView(shell.viewRoot, view as ViewId, ctx);
  },
  state: () => store.get(),
  bridge: () => session.bridge.hostMounted,
  sendCommand: (type, payload, timeoutMs) => session.sendCommand(type, payload, timeoutMs),
});

window.addEventListener('pagehide', () => session.bridge.flush());

// Diagnostics for acceptance (browser console / CLI): current view + bridge counters.
// `command` is the acceptance hook for X3 (browser end-to-end): it goes through the same
// sendCommand path the UI uses, so a green result here means the bridge really closed the loop.
// `snapshot` keeps the last state.snapshot so Unity-side counters can be read without a UI.
let lastSnapshot: unknown = null;
session.bridge.on('state.snapshot', (envelope) => {
  lastSnapshot = envelope.payload;
});

(window as unknown as Record<string, unknown>).__frameworkViews = {
  current: () => shell.viewRoot.dataset.viewId ?? '',
  navigate: (id: ViewId) => mountView(shell.viewRoot, id, ctx),
  diagnostics: () => ({ buildStamp: session.buildStamp, stats: session.bridge.stats() }),
  command: (type: string, payload: Record<string, unknown> = {}) => session.sendCommand(type, payload),
  query: () => session.send('state.query', {}),
  snapshot: () => lastSnapshot,
  assistant: (open = true) => assistant.toggle(open),
};
