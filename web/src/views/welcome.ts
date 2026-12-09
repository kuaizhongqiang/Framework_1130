// First-run entry. Content comes from ui/pages/welcome.json; with no data yet the shared
// renderer shows a readable placeholder instead of a blank page.
import { bindNav } from '../ui/dom';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

export const welcomeView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      root.innerHTML = renderDataPage(ctx, 'welcome');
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
