// Start hero: the four-layer poster from ui-mockups/start-hero.html (image / wash /
// scrim / poster) rebuilt with layout tokens instead of inline coordinates.
// The skeleton is built once; progress ticks only touch attributes (plan §5.0.2 rule 1:
// no fake animation, no full re-render on every store change).
import { resolveUrl, siteBase } from '../data/base';
import { failureCode } from '../stores/state';
import { bindNav } from '../ui/dom';
import { escapeHtml } from './parts';
import type { ViewContext, ViewModule } from './view';

const TASKS: Array<[string, string, string]> = [
  ['01', '模型展示', 'three.js 渲染白模 + 后挂贴图'],
  ['02', '步骤演示', 'Unity 出三维底图，web 出步骤与题库'],
  ['03', '知识阅读', '图文与视频，纯前端读取'],
];

const STATUS_TEXT: Record<string, string> = {
  boot: '正在准备数据',
  loading: '正在读取数据',
  ready: '资源已就绪',
  failed: '数据未就位',
};

export const startView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const heroUrl = resolveUrl(siteBase(), 'media/start-hero.webp');

    root.innerHTML = `
      <div class="fw-start" data-status="boot">
        <div class="fw-hero">
          <img class="fw-hero__img" src="${escapeHtml(heroUrl)}" alt="" />
          <div class="fw-hero__wash"></div>
          <div class="fw-hero__scrim"></div>
        </div>
        <section class="fw-poster" aria-label="启动">
          <div class="fw-poster__meta">
            <span>FRAMEWORK 1130 · WEB SHELL</span>
            <span data-el="phase">boot</span>
          </div>
          <div class="fw-poster__main">
            <span class="k-kick">START</span>
            <h1 class="k-h1">实训框架<em>模型 · 步骤 · 知识</em></h1>
            <p class="k-lead">三个任务共用一套数据与一套组件；三维只在需要它的页面上加载。</p>
          </div>
          <div class="fw-poster__foot">
            <ul class="fw-poster__tasks">
              ${TASKS.map(([index, name, desc]) => `<li><b>${index}</b><span>${escapeHtml(name)}<br /><small class="k-kv2">${escapeHtml(desc)}</small></span></li>`).join('')}
            </ul>
            <div class="fw-progress" data-el="track" role="progressbar" aria-valuemin="0" aria-valuemax="100">
              <i class="fw-progress__bar" data-el="bar"></i>
            </div>
            <div class="fw-poster__status">
              <span data-el="status">${STATUS_TEXT.boot}</span>
              <span class="num" data-el="pct">0%</span>
            </div>
            <section class="k-emp2 k-emp2--d" data-el="error" hidden></section>
            <div class="k-btns">
              <button type="button" class="btn btn--primary" data-nav="menu" data-el="enter" disabled>开始</button>
              <button type="button" class="btn btn--ghost" data-nav="loading">查看加载详情</button>
            </div>
          </div>
        </section>
      </div>
    `;

    const shell = root.querySelector<HTMLElement>('.fw-start');
    const phase = root.querySelector<HTMLElement>('[data-el="phase"]');
    const track = root.querySelector<HTMLElement>('[data-el="track"]');
    const bar = root.querySelector<HTMLElement>('[data-el="bar"]');
    const statusText = root.querySelector<HTMLElement>('[data-el="status"]');
    const pctText = root.querySelector<HTMLElement>('[data-el="pct"]');
    const error = root.querySelector<HTMLElement>('[data-el="error"]');
    const enter = root.querySelector<HTMLButtonElement>('[data-el="enter"]');
    if (!shell || !phase || !track || !bar || !statusText || !pctText || !error || !enter) {
      throw new Error('start markup failed');
    }

    const update = () => {
      const { status, reason, message, dataProgress } = ctx.state;
      const failed = status === 'failed';
      const ready = status === 'ready';
      const pct = Math.max(0, Math.min(1, dataProgress)) * 100;

      shell.dataset.status = status;
      phase.textContent = status;
      bar.style.setProperty('--progress', `${pct}%`);
      track.setAttribute('aria-valuenow', String(Math.round(pct)));
      track.setAttribute('data-indeterminate', failed || ready ? 'false' : 'true');
      statusText.textContent = STATUS_TEXT[status] ?? STATUS_TEXT.boot;
      pctText.textContent = failed ? '—' : `${Math.round(pct)}%`;
      enter.disabled = !ready;

      error.hidden = !failed;
      if (failed) {
        const code = reason ? failureCode(reason) : '';
        error.innerHTML = `
          <span class="tag tag--danger">Fatal</span>
          <p>${escapeHtml(message ?? '数据未能加载')}</p>
          ${code ? `<code>${code}</code>` : ''}
          <div class="k-btns"><button type="button" class="btn btn--ghost btn--sm" data-nav="start">重试</button></div>
        `;
      } else {
        error.innerHTML = '';
      }
    };

    update();
    const offState = ctx.subscribe(update);
    const offNav = bindNav(root, ctx);
    return () => {
      offState();
      offNav();
    };
  },
};
