// View registry. `mountView` is the only entry that swaps views: it always tears the
// previous view down first, so listeners and subscriptions cannot leak across switches.
import { bootView } from './boot';
import { docView } from './doc';
import { homeView } from './home';
import { infoView } from './info';
import { knowledgeArticleView, knowledgeListView, knowledgeView } from './knowledge';
import { loadingView } from './loading';
import { menuView } from './menu';
import { quizView } from './quiz';
import { recordsView } from './records';
import { sessionView } from './session';
import { startView } from './start';
import { tableView } from './table';
import { trainingView } from './training';
import { unitView } from './unit';
import { welcomeView } from './welcome';
import { bindNav } from '../ui/dom';
import type { ViewContext, ViewId, ViewModule } from './view';

export const REGISTRY: Partial<Record<ViewId, ViewModule>> = {
  // P0 flow
  welcome: welcomeView,
  start: startView,
  menu: menuView,
  loading: loadingView,
  // P3 / P4 / P5 task pages
  info: infoView,
  training: trainingView,
  'knowledge.list': knowledgeListView,
  'knowledge.article': knowledgeArticleView,
  // legacy pages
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
    mount(root, ctx) {
      root.innerHTML = `
        <section class="k-emp2" data-view="${id}">
          <span class="tag tag--warn">未实现</span>
          <p>该视图未注册：${id}（检查 REGISTRY 与 UI 数据里的 pageId）</p>
          <div class="k-btns">
            <button type="button" class="btn btn--ghost btn--sm" data-nav="menu">返回任务</button>
          </div>
        </section>
      `;
      const offNav = bindNav(root, ctx);
      return () => offNav();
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
