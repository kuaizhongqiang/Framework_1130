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
  // task pages (P3 / P4; registered when their views land)
  | 'info'
  | 'training'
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
