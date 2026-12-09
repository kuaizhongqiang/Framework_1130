// Task menu. Cards come from ui/pages/menu.json; `enabled: false` renders a disabled card
// instead of a dead link (P3 / P4 flip them on when the views land).
import { bindNav } from '../ui/dom';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

export const menuView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      root.innerHTML = `${renderDataPage(ctx, 'menu')}`;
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
