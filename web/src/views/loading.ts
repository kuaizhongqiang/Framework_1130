// Loading overlay page. Plan §5.0.2: only the two progress sources we actually have
// (data count and first render) are shown; the 3D load belongs to the page that owns it,
// so no `stage` row here and no invented percentages.
import { failureCode } from '../stores/state';
import { bindNav } from '../ui/dom';
import { escapeHtml } from './parts';
import type { ViewContext, ViewModule } from './view';

export const loadingView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const { status, reason, message, dataProgress } = ctx.state;
      const failed = status === 'failed';
      const ready = status === 'ready';
      const pct = Math.round(Math.max(0, Math.min(1, dataProgress)) * 100);
      const rows: Array<[string, string, number | null]> = [
        ['data', failed ? 'manifest 读取失败' : ready ? '已加载' : '读取中', ready ? 1 : pct],
        ['ui', ready ? '已渲染' : '等待数据', ready ? 1 : null],
      ];

      root.innerHTML = `
        <section class="fw-loading" aria-live="polite">
          <h1 class="fw-title">${failed ? '加载失败' : '正在加载'}</h1>
          ${rows
            .map(([key, note, value]) => {
              const known = typeof value === 'number' && !failed;
              return `
              <div class="fw-loading__row">
                <b>${key}</b>
                <div class="fw-progress" role="progressbar" aria-valuemin="0" aria-valuemax="100"
                     ${known ? `aria-valuenow="${value}"` : 'data-indeterminate="true"'}>
                  <i class="fw-progress__bar"${known ? ` style="--progress:${value}%"` : ' data-el="indeterminate"'}></i>
                </div>
                <code>${escapeHtml(known ? `${value}% · ${note}` : note)}</code>
              </div>`;
            })
            .join('')}
          ${
            failed
              ? `<section class="k-emp2 k-emp2--d">
                   <span class="tag tag--danger">Fatal</span>
                   <p>${escapeHtml(message ?? '数据未能加载')}</p>
                   ${reason ? `<code>${failureCode(reason)}</code>` : ''}
                 </section>`
              : ''
          }
          <div class="k-btns">
            <button type="button" class="btn btn--primary" data-nav="menu">返回任务</button>
            <button type="button" class="btn btn--ghost btn--sm" data-nav="start">回到封面</button>
          </div>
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
