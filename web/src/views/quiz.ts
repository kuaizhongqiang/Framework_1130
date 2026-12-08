// Quiz form (mockup page-quiz: k-qr dots + k-qm stem/options + footer keys).
// The page never judges: correctness only arrives as quiz.result from Unity.
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

const DOTS = 10;

export const quizView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      const dots = Array.from({ length: DOTS }, (_, index) => `<i data-s="${index === 2 ? 'on' : 'off'}"></i>`).join('');
      const body = hasData(state)
        ? `
          <section class="k-qm">
            <p class="k-stem">题干由内容表提供（contentId），页面不自带题面。</p>
            <ol class="k-ops">
              ${['A', 'B', 'C', 'D']
                .map((key) => `<li><button type="button" class="k-op" data-k="${key}">${key}. 选项</button></li>`)
                .join('')}
            </ol>
            <span class="tag tag--warn">待 Unity 判定</span>
          </section>`
        : statePanel(state, '题库尚未就位');

      root.innerHTML = `
        ${pageHeader('题库', '接线判定', ['quiz'])}
        <nav class="k-qr"><span class="k-qg">${dots}</span></nav>
        ${body}
        <footer class="k-qr">
          <button type="button" class="btn btn--ghost btn--sm">上一题</button>
          <button type="button" class="btn btn--primary btn--sm">提交并下一题</button>
          <span class="k-kbd">Enter 提交 · 1-4 选项</span>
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
