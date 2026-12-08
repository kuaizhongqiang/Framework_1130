// Home = static task form (mockup page-home: k-col0 hero + k-cds cards + k-stats).
// Numbers are intentionally "—" until the data layer lands (never fabricate stats).
import { bindNav } from '../ui/dom';
import { hasData, pageHeader, statePanel } from './parts';
import type { ViewContext, ViewModule } from './view';

interface Card {
  id: 'unit' | 'quiz' | 'table' | 'knowledge' | 'doc' | 'records';
  title: string;
  desc: string;
}

const CARDS: Card[] = [
  { id: 'unit', title: '课程单元', desc: '按单元进入片段与步骤' },
  { id: 'quiz', title: '题库', desc: '逐题作答，判定在 Unity' },
  { id: 'table', title: '结果表格', desc: '结果与导出' },
  { id: 'knowledge', title: '知识库', desc: '节点关联条目，纯前端读取' },
  { id: 'doc', title: '图文资料', desc: '分页图文与图注' },
  { id: 'records', title: '学习记录', desc: '本地记录，只验写入通路' },
];

export const homeView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const state = ctx.state;
      const cards = hasData(state)
        ? CARDS.map(
            (card) => `
              <button type="button" class="k-cd" data-nav="${card.id}">
                <strong>${card.title}</strong><span>${card.desc}</span>
              </button>`,
          ).join('')
        : '';

      root.innerHTML = `
        ${pageHeader('Framework_1130', '实训框架', ['web 壳'])}
        <section class="k-col0">
          <p class="k-kick">继续你的实训</p>
          <h1 class="k-h1">从数据开始，界面只呈现</h1>
          <p class="k-lead">页面不判对错、不推断状态；判定在 Unity，页面只显示快照与事实消息。</p>
        </section>
        <section class="k-stats">
          <div class="k-stat"><span class="k-kv">—</span><span class="k-kv2">单元</span></div>
          <div class="k-stat"><span class="k-kv">—</span><span class="k-kv2">片段</span></div>
          <div class="k-stat"><span class="k-kv">—</span><span class="k-kv2">记录</span></div>
        </section>
        ${hasData(state) ? `<section class="k-cds">${cards}</section>` : statePanel(state, '任务目录尚未就位（G2 阶段产出）')}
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

export { CARDS as HOME_CARDS };
