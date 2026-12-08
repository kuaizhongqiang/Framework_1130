// View registry. `mountView` is the only entry that swaps views: it always tears the
// previous view down first, so listeners and subscriptions cannot leak across switches.
import { bootView } from './boot';
import { docView } from './doc';
import { homeView } from './home';
import { knowledgeView } from './knowledge';
import { quizView } from './quiz';
import { recordsView } from './records';
import { sessionView } from './session';
import { tableView } from './table';
import { unitView } from './unit';
import type { ViewContext, ViewId, ViewModule } from './view';

export const REGISTRY: Partial<Record<ViewId, ViewModule>> = {
  boot: bootView,
  home: homeView,
  unit: unitView,
  session: sessionView,
  quiz: quizView,
  table: tableView,
  knowledge: knowledgeView,
  doc: docView,
  records: recordsView,
};

/** Safety net: a view id that is not registered renders a readable notice, never a blank page. */
function missingView(id: ViewId): ViewModule {
  return {
    mount(root) {
      root.innerHTML = `<section class="k-emp2" data-view="${id}">视图尚未实现：${id}</section>`;
      return () => {
        /* nothing to release */
      };
    },
  };
}

let teardown: (() => void) | null = null;

export function currentViewId(root: HTMLElement): string {
  return root.dataset.viewId ?? '';
}

/** Mount `id` into `root`, tearing down whatever was mounted before. */
export function mountView(root: HTMLElement, id: ViewId, ctx: ViewContext): void {
  if (teardown) {
    teardown();
    teardown = null;
  }

  const module = REGISTRY[id] ?? missingView(id);
  root.dataset.viewId = id;
  teardown = module.mount(root, ctx);
}

/** Detach the active view (used on pagehide / tests). */
export function unmountView(): void {
  if (!teardown) return;
  teardown();
  teardown = null;
}
