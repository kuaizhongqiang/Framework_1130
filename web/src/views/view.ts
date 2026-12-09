// View contract (plan §3.2). A view owns only its own subtree; the shell owns the
// host, the canvas layer and the view root. Adding a view means touching three
// places: ViewId, the registry in views/index.ts, and web/README.md.
import type { SessionState } from '../stores/state';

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
  /** Switch the mounted view. */
  navigate(id: ViewId): void;
  /** Re-render on state changes; returns the unsubscribe function. */
  subscribe(listener: (state: SessionState) => void): () => void;
}

export interface ViewModule {
  /** Render into the given root; the returned function must undo listeners/subscriptions. */
  mount(root: HTMLElement, ctx: ViewContext): () => void;
}
