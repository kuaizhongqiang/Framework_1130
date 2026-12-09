// First-run entry. Renders with zero dependencies on data or Unity, so a broken
// manifest still shows something readable instead of a blank page.
import { bindNav } from '../ui/dom';
import type { ViewContext, ViewModule } from './view';

const ABILITIES: Array<[string, string, string]> = [
  ['01', '模型展示', '三维器件用 three.js 直接渲染，不走 Unity 运行时'],
  ['02', '步骤演示', 'Unity 出三维底画布，web 出步骤轨、内容卡与题库'],
  ['03', '知识阅读', '图文与视频都在站点内，无外链、无 CDN'],
];

export const welcomeView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    root.innerHTML = `
      <section class="fw-card" aria-labelledby="welcome-title">
        <span class="k-kick">FRAMEWORK 1130</span>
        <h1 class="k-h1" id="welcome-title">实训框架 <em>Web 壳</em></h1>
        <p class="k-lead">页面只呈现，不判对错；判定在 Unity，数据只有一份。</p>
        <ul class="fw-card__list">
          ${ABILITIES.map(([index, title, desc]) => `<li><b>${index}</b><span><strong>${title}</strong> · ${desc}</span></li>`).join('')}
        </ul>
        <div class="k-btns">
          <button type="button" class="btn btn--primary" data-nav="start">进入</button>
        </div>
      </section>
    `;

    const offNav = bindNav(root, ctx);
    return () => offNav();
  },
};
