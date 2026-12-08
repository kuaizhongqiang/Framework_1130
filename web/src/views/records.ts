// Records (mockup page-records: k-ovw overview + k-lp list + k-tf). Q-11: only the write
// path is verified this stage — localStorage, no business fields defined.
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

const HEAT = Array.from({ length: 42 }, (_, index) => `<i data-a="${index % 5 === 0 ? '0.35' : '0.08'}"></i>`).join('');

export const recordsView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      root.innerHTML = `
        ${pageHeader('学习记录', '保留 90 天', ['本地'])}
        <section class="panel k-ovw">
          <header>本月概览</header>
          <div class="k-rr">
            <div><span class="k-kv">—</span><span class="k-kv2">条记录</span></div>
            <div><span class="k-kv">—</span><span class="k-kv2">累计用时</span></div>
            <div class="k-heat"><span class="k-nm">最近 6 周</span>${HEAT}</div>
          </div>
        </section>
        <section class="k-lp">
          <header>最近记录</header>
          ${hasData(state) ? '<p class="k-emp2">还没有记录</p>' : statePanel(state, '记录尚未写入')}
          <footer class="k-tf">
            <button type="button" class="btn btn--ghost btn--sm">导出</button>
            <button type="button" class="btn btn--danger btn--sm">清空记录</button>
          </footer>
        </section>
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
