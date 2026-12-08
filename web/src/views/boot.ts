// Boot view (mockup vocabulary: k-bp / k-bts / k-bt[data-s] / k-err). Failure copy always
// names the file or URL; the code line is an acceptance criterion (plan §3.6).
import { failureCode } from '../stores/state';
import { openDiagnostics } from '../ui/diagnostics';
import { bindAction, bindNav } from '../ui/dom';
import { escapeHtml } from './parts';
import type { ViewContext, ViewModule } from './view';

const TITLE: Record<string, string> = {
  boot: '正在加载任务目录与三维资源',
  loading: '正在读取数据清单',
  ready: '准备就绪',
  failed: '启动失败',
};

export const bootView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const { status, reason, message } = ctx.state;
      const code = reason ? failureCode(reason) : '';
      root.innerHTML = `
        <section class="k-bp" data-status="${status}">
          <h1 class="k-h1">${TITLE[status] ?? TITLE.boot}</h1>
          <ol class="k-bts">
            <li class="k-bt" data-s="${status === 'failed' ? 'f' : status === 'ready' ? 'd' : 'r'}">
              <i>1</i><b>数据清单</b><span>manifest.json</span><em>${status === 'failed' ? '失败' : status === 'ready' ? '就绪' : '读取中'}</em><code>${status === 'failed' ? code : ''}</code>
            </li>
            <li class="k-bt" data-s="${status === 'ready' ? 'd' : 'w'}">
              <i>2</i><b>三维产物</b><span>WebGL 资源</span><em>${status === 'ready' ? '就绪' : '等待'}</em><code></code>
            </li>
          </ol>
          ${message ? `<p class="k-err"><span class="tag tag--danger">Fatal</span> ${escapeHtml(message)}</p>` : ''}
          ${code ? `<p><code>${code}</code></p>` : ''}
          <div class="k-btns">
            <button type="button" class="btn btn--primary" data-nav="home">进入</button>
            <button type="button" class="btn btn--ghost" data-nav="boot">重试</button>
            <button type="button" class="btn btn--ghost" data-diag="1">查看诊断</button>
          </div>
        </section>
      `;
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offNav = bindNav(root, ctx);
    const offDiag = bindAction(root, '[data-diag]', () => openDiagnostics());

    return () => {
      offState();
      offNav();
      offDiag();
    };
  },
};
