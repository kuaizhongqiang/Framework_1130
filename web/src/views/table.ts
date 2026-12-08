// Result table (mockup page-table: panel.k-tp2 > k-mh + k-tw > k-sts + table.k-tb + k-tf).
// Empty state hides the grid on purpose: an empty table reads as broken.
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, skeletons, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

const COLUMNS = ['步骤', '项目', '结果', '用时', '判定'];

export const tableView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      const loading = state.status === 'boot' || state.status === 'loading';
      const grid = hasData(state)
        ? `<section class="k-emp2"><span class="tag tag--plain">空</span><p>暂无结果</p></section>`
        : loading
          ? `<table class="k-tb"><thead><tr>${COLUMNS.map((name) => `<th>${name}</th>`).join('')}</tr></thead>
             <tbody>${Array.from({ length: 3 }, () => `<tr>${COLUMNS.map(() => `<td>${skeletons(1)}</td>`).join('')}</tr>`).join('')}</tbody></table>`
          : statePanel(state, '结果表尚未就位');

      root.innerHTML = `
        ${pageHeader('结果表格', '步骤执行结果', ['table'])}
        <section class="panel k-tp2">
          <header class="k-mh">
            <strong>结果</strong>
            <div class="k-sts"><span class="k-kv">—</span><span class="k-kv2">行</span></div>
          </header>
          <div class="k-tw">${grid}</div>
          <footer class="k-tf">
            <button type="button" class="btn btn--ghost btn--sm">导出 CSV</button>
            <button type="button" class="btn btn--ghost btn--sm">打印</button>
            <button type="button" class="btn btn--primary btn--sm" data-nav="session">进入下一片段</button>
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
