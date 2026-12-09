// Entry routing for the P0 flow: welcome -> start -> menu -> task pages.
// Pure functions only, so the decision table is testable without a DOM.
import type { SessionState } from '../stores/state';
import type { ViewId } from '../views/view';
import type { PageLayout } from './shell';

export const ENTRY_VIEW: ViewId = 'welcome';
export const HOME_VIEW: ViewId = 'menu';

/** Pages whose layout is `stage` are the only ones that own the 3D layer (issue #75). */
const FLOW_PAGES: ReadonlySet<ViewId> = new Set<ViewId>(['welcome', 'start', 'menu', 'loading']);

/**
 * `Record<ViewId, …>` on purpose: adding a ViewId without a layout becomes a type error,
 * so this table cannot silently drift from the view union.
 */
const LAYOUTS: Record<ViewId, PageLayout> = {
  welcome: 'center',
  start: 'center',
  loading: 'center',
  menu: 'doc',
  info: 'stage',
  training: 'stage',
  'knowledge.list': 'doc',
  'knowledge.article': 'doc',
  boot: 'center',
  home: 'doc',
  unit: 'doc',
  session: 'doc',
  quiz: 'doc',
  table: 'doc',
  knowledge: 'doc',
  doc: 'doc',
  records: 'doc',
};

export const ALL_VIEWS = Object.keys(LAYOUTS) as ViewId[];

export function layoutOf(id: ViewId): PageLayout {
  return LAYOUTS[id];
}

/**
 * The stage belongs to pages whose layout is `stage` (info / training / legacy HUD pages).
 * Doc and center layouts must not show it: knowledge used to leak the Unity canvas
 * through, so two `layout: doc` pages had different backgrounds (issue #75).
 */
export function stageVisibleOf(id: ViewId): boolean {
  return layoutOf(id) === 'stage';
}

/** Kept for readability in tests/logs; not used by the visibility rule any more. */
export function isFlowPage(id: ViewId): boolean {
  return FLOW_PAGES.has(id);
}

/**
 * Pages that need the Unity runtime. Everything else (welcome → menu, info, knowledge)
 * must not pay for the ~ tens of MB of WebGL data (plan §5.1.9 / P4).
 *
 * `session` / `quiz` / `unit` are retired: they were HUD-over-canvas pages, and their layouts
 * are `doc`, so the canvas would stay hidden anyway. Loading 31 MB of wasm to show nothing is
 * exactly what issue #84 reported, so they no longer start Unity.
 */
const UNITY_PAGES: ReadonlySet<ViewId> = new Set<ViewId>(['training']);

export function needsUnity(id: ViewId): boolean {
  return UNITY_PAGES.has(id);
}

/**
 * `app.flow.entry` only decides where a *cold* visit starts. If the user already navigated
 * while the 18 data files were still loading, aligning to the data would yank them back
 * (issue #83). Pure so the condition is testable.
 */
export function shouldApplyEntry(params: {
  currentView: string;
  bootView: ViewId;
  entry: ViewId;
  explicitView: boolean;
  forced: boolean;
}): boolean {
  if (params.explicitView || params.forced) return false;
  if (params.entry === params.bootView) return false;
  return params.currentView === params.bootView;
}

export interface InitialDecision {
  view: ViewId;
  /** When set, the page must render this status instead of starting the normal flow. */
  forced?: SessionState['status'];
}

const STATUSES: readonly SessionState['status'][] = ['boot', 'loading', 'ready', 'failed'];
/** The page that knows how to render every session status (title, code line, retry). */
const STATUS_PAGE: ViewId = 'boot';

/**
 * Priority: `?state=` > `?view=` > entry view.
 * - `?state=` without `?view=` lands on the status page so the hook stays observable.
 * - a known ViewId that is not registered yet still renders its "not implemented" card
 *   instead of silently falling back (plan §2.4 A.2).
 */
/**
 * Accept both view ids (`menu`) and page ids (`info.models`, `knowledge.article`) so a deep
 * link can use whichever the caller has at hand. Unknown values yield null (→ entry view).
 */
function resolveRequestedView(requested: string | null): ViewId | null {
  if (requested === null) return null;
  if ((ALL_VIEWS as readonly string[]).includes(requested)) return requested as ViewId;
  const mapped = viewOfPage(requested);
  return (ALL_VIEWS as readonly string[]).includes(mapped) ? mapped : null;
}

export function decideInitial(search: string, registered: readonly string[]): InitialDecision {
  const params = new URLSearchParams(search);
  const state = params.get('state');
  const forced =
    state !== null && (STATUSES as readonly string[]).includes(state)
      ? (state as SessionState['status'])
      : undefined;

  const requested = resolveRequestedView(params.get('view'));
  const view = requested ?? ENTRY_VIEW;

  if (forced === undefined) {
    return { view: registered.includes(view) || requested !== null ? view : ENTRY_VIEW };
  }
  return { view: requested !== null ? view : STATUS_PAGE, forced };
}

/** Next step of the first-run flow. Unknown ids are returned unchanged. */
export function nextOf(id: ViewId): ViewId | null {
  if (id === 'welcome') return 'start';
  if (id === 'start') return 'menu';
  return null;
}

/**
 * Page ids carry the data domain (`knowledge.list`); view ids are the routing unit
 * (`knowledge`). Data-driven navigation goes through this map so a `data-nav` value can be
 * a page id without leaking the distinction into every view.
 */
const PAGE_TO_VIEW: Record<string, ViewId> = {
  'info.models': 'info',
  'training.crane': 'training',
};

export function viewOfPage(pageId: string): ViewId {
  return PAGE_TO_VIEW[pageId] ?? (pageId as ViewId);
}
