// Knowledge = pure front-end reading (mockup page-knowledge: k-sd toc + k-art article).
// No bridge traffic: the page reads the same JSON the build ships.
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

export const knowledgeView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      root.innerHTML = `
        ${pageHeader('知识库', '低压电器 / 节点条目', ['纯前端 · 不经过桥'])}
        <div class="k-sd">
          <nav class="k-toc">
            <header>目录</header>
            <p class="k-emp">条目未收录</p>
          </nav>
          <article class="k-art">
            ${hasData(state) ? '<p class="k-emp">knowledge/index.json 尚未生成</p>' : statePanel(state, '知识条目尚未就位')}
          </article>
          <aside class="k-rel">
            <header>本篇信息</header>
            <p class="k-kv2">—</p>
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
