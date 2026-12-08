// Stepped form (mockup page-session): three k-bar rows + collapsible k-f panels + caption.
// The stage layer behind stays transparent — the canvas must remain visible.
import { bindNav } from '../ui/dom';
import { pageHeader } from './parts';
import type { ViewContext, ViewModule } from './view';

export const sessionView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const status = ctx.state.status;
      root.innerHTML = `
        ${pageHeader('会话', '器件展示', ['stepped'])}
        <div class="k-bar">
          <span class="k-rd">步骤</span>
          <span class="tag tag--warn">等待 Unity 就绪（${status}）</span>
          <button type="button" class="btn btn--ghost btn--sm" data-nav="home">退出</button>
        </div>
        <div class="k-bar k-bar0">
          <button type="button" class="btn btn--ghost btn--sm">环绕</button>
          <button type="button" class="btn btn--ghost btn--sm">漫游</button>
        </div>
        <section class="k-f k-w">
          <header class="k-st" data-s="run">进程 / 详情</header>
          <p class="k-tp">步骤内容由 hud.panel.show 驱动，正文永不过桥。</p>
        </section>
        <div class="k-sub">字幕：等待 step.enter</div>
      `;
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offNav = bindNav(root, ctx);
    return () => {
      offState();
      offNav();
    };
  },
};
