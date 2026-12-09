// View contract (plan §3.2). A view owns only its own subtree; the shell owns the
// host, the canvas layer and the view root. Adding a view means touching three
// places: ViewId, the registry in views/index.ts, and web/README.md.
import type { SessionState } from '../stores/state';
import type { UiState } from '../ui-schema/types';

export type ViewId =
  // P0 flow pages
  | 'welcome'
  | 'start'
  | 'menu'
  | 'loading'
  // task pages (P3 / P4 / P5)
  | 'info'
  | 'training'
  | 'knowledge.list'
  | 'knowledge.article'
  // legacy pages kept until the flow replaces them
  | 'boot'
  | 'home'
  | 'unit'
  | 'session'
  | 'quiz'
  | 'table'
  | 'knowledge'
  | 'doc'
  | 'records';

/** Everything a view may touch. No view imports another view or the shell internals. */
export interface ViewContext {
  /** Current session snapshot (re-read after every subscribe callback). */
  readonly state: SessionState;
  /** UI data snapshot: status, parsed model and load progress (design/ui-schema.md). */
  readonly ui: UiState;
  /** Raw data files keyed by manifest path; used to resolve counters and content refs. */
  readonly data: Record<string, unknown>;
  /** Build stamp shown on the start poster. */
  readonly buildStamp: string;
  /** App-level stage host (the permanent 3D layer); a page may append its own child. */
  readonly stageHost: HTMLElement;
  /** Toggle stage visibility without removing the Unity canvas (plan §4.6). */
  showStage(visible: boolean): void;
  /** Start the Unity runtime if it is not running yet (idempotent; plan §5.1.9). */
  ensureUnity(): Promise<void>;
  /** Current Unity readiness, as reported by the session store. */
  unityStatus(): SessionState['status'];
  /** Subscribe to one upstream bridge message. */
  onBridge(type: string, handler: (payload: Record<string, unknown>) => void): () => void;
  /** Fire-and-forget downstream message (throttled/deduped by the bridge). */
  sendBridge(type: string, payload: Record<string, unknown>): void;
  /** Downstream command resolved by `command.result`; never throws. */
  sendCommand(
    type: string,
    payload: Record<string, unknown>,
    timeoutMs?: number,
  ): Promise<{ ok: boolean; code: string; message: string }>;
  /** Switch the mounted view. */
  navigate(id: ViewId): void;
  /** Re-render on state changes; returns the unsubscribe function. */
  subscribe(listener: (state: SessionState) => void): () => void;
  /** Re-render on UI-data changes; returns the unsubscribe function. */
  subscribeUi(listener: (state: UiState) => void): () => void;
}

export interface ViewModule {
  /** Render into the given root; the returned function must undo listeners/subscriptions. */
  mount(root: HTMLElement, ctx: ViewContext): () => void;
}
