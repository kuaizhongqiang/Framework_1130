// Loading overlay: two real progress sources (data count, first render) and the failure
// panel, all assembled from ui/pages/loading.json.
import { bindNav } from '../ui/dom';
import { renderDataPage, pageTitle } from './page';
import type { ViewContext, ViewModule } from './view';

export const loadingView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const failed = ctx.ui.status === 'failed' || ctx.state.status === 'failed';
      root.innerHTML = `
        <section class="fw-loading" aria-live="polite">
          <h1 class="fw-title">${failed ? '加载失败' : pageTitle(ctx, 'loading', '正在加载')}</h1>
          ${renderDataPage(ctx, 'loading')}
        </section>
      `;
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offUi = ctx.subscribeUi(draw);
    const offNav = bindNav(root, ctx);
    return () => {
      offState();
      offUi();
      offNav();
    };
  },
};
