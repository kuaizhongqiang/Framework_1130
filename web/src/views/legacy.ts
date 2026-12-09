// Retired legacy pages (`session` / `unit` / `quiz`).
//
// They were HUD-over-canvas pages: their layout was `doc` but their views expected the Unity
// canvas to stay visible behind them. Keeping them on `needsUnity` meant downloading ~31 MB of
// wasm to render an empty page (issue #84), so they are retired instead of silently broken.
import { bindNav } from '../ui/dom';
import type { ViewContext, ViewModule } from './view';

const LABELS: Record<string, string> = {
  session: '会话表单',
  unit: '单元浏览',
  quiz: '题库',
};

export function legacyView(id: string): ViewModule {
  return {
    mount(root: HTMLElement, ctx: ViewContext) {
      root.innerHTML = `
        <section class="k-emp2" data-retired="${id}">
          <span class="tag tag--warn">已停用</span>
          <p>${LABELS[id] ?? id} 是旧版页面，已由任务页取代；本页不再加载 Unity 运行时。</p>
          <div class="k-btns">
            <button type="button" class="btn btn--primary btn--sm" data-nav="training.crane">去步骤演示</button>
            <button type="button" class="btn btn--ghost btn--sm" data-nav="menu">返回任务</button>
          </div>
        </section>
      `;
      return bindNav(root, ctx);
    },
  };
}
