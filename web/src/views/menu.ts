// Task menu. Cards are static in P0 and become data-driven in P1 (ui/pages/menu.json).
// Tasks whose views are not registered yet stay disabled with an explicit label instead of
// leading to the "not implemented" card (plan §2.4 A.2).
import { bindNav } from '../ui/dom';
import { pageHeader } from './parts';
import type { ViewContext, ViewModule } from './view';

interface Entry {
  pageId: 'info' | 'training' | 'knowledge';
  index: string;
  title: string;
  desc: string;
}

/** Flip to true when the view lands (P3 / P4). */
const READY: Record<Entry['pageId'], boolean> = {
  info: false,
  training: false,
  knowledge: true,
};

const ENTRIES: Entry[] = [
  { pageId: 'info', index: '01', title: '模型展示', desc: 'three.js 渲染白模 + 后挂贴图；不加载 Unity' },
  { pageId: 'training', index: '02', title: '步骤演示', desc: 'Unity 出三维底图；web 出步骤轨、内容卡与题库' },
  { pageId: 'knowledge', index: '03', title: '知识阅读', desc: '图文与视频，纯前端读取，无桥通信' },
];

export const menuView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const draw = () => {
      const { status } = ctx.state;
      root.innerHTML = `
        ${pageHeader('任务', '三个任务共用一套数据', [status], 'welcome', '返回封面')}
        <div class="fw-menu">
          <div class="fw-menu__cards">
            ${ENTRIES.map((entry) => {
              const ready = READY[entry.pageId];
              return `
              <button type="button" class="fw-menu__card" data-nav="${entry.pageId}"${ready ? '' : ' disabled aria-disabled="true"'}>
                <em>${entry.index}</em>
                <b>${entry.title}</b>
                <span>${entry.desc}</span>
                ${ready ? '' : '<span class="tag tag--plain">P3 / P4 落地</span>'}
              </button>`;
            }).join('')}
          </div>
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
