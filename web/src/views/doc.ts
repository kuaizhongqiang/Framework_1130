// Paged document (mockup page-doc: k-dfig figure + k-art body + k-pager).
// Missing images keep the caption (degrade), never a broken layout.
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

export const docView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      root.innerHTML = `
        ${pageHeader('图文资料', '第 1 页', ['doc'])}
        <figure class="k-dfig">
          <div class="k-figw"><div class="k-ph k-ph--f">图片缺失，保留图注</div></div>
          <figcaption class="k-capt">图注由内容表提供</figcaption>
        </figure>
        <article class="k-art">
          ${hasData(state) ? '<p class="k-emp">本模块暂无页面</p>' : statePanel(state, '图文模块文件尚未就位')}
        </article>
        <footer class="k-pager">
          <span class="k-dots"><i class="on"></i><i></i><i></i><i></i></span>
          <button type="button" class="btn btn--ghost btn--sm">下一页</button>
          <button type="button" class="btn btn--ghost btn--sm" data-nav="knowledge">返回目录</button>
        </footer>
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
