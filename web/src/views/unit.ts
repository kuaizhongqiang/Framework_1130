// Unit/browse form (mockup page-unit: k-sd list + k-lp clip list + k-dpn detail).
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

export const unitView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      root.innerHTML = `
        ${pageHeader('单元', '按单元进入片段', ['browse'])}
        <div class="k-sd">
          <section class="k-us" data-s="run">
            <header>单元列表</header>
            ${hasData(state) ? '<p class="k-emp">units = []</p>' : statePanel(state, '单元清单尚未就位')}
          </section>
          <section class="k-lp">
            <header>片段</header>
            ${hasData(state) ? '<p class="k-emp2">本单元暂无项目</p>' : statePanel(state, '片段清单尚未就位')}
          </section>
          <aside class="k-dpn">
            <header>详情</header>
            <p class="k-emp">选择左侧片段后显示</p>
            <button type="button" class="btn btn--primary btn--sm" data-nav="session">开始</button>
          </aside>
        </div>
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
