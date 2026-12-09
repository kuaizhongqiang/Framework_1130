// Start hero: the four-layer poster from ui-mockups/start-hero.html (image / wash / scrim /
// poster). The poster body comes from ui/pages/start.json; the hero image is a site asset
// until the content table carries images (P3).
import { resolveUrl, siteBase } from '../data/base';
import { bindNav } from '../ui/dom';
import { escapeHtml } from './parts';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

const HERO_PATH = 'media/start-hero.webp';

export const startView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const heroUrl = resolveUrl(siteBase(), HERO_PATH);

    const draw = () => {
      const status = ctx.ui.status === 'failed' ? 'failed' : ctx.ui.status === 'ready' ? 'ready' : 'loading';
      root.innerHTML = `
        <div class="fw-start" data-status="${status}">
          <div class="fw-hero">
            <img class="fw-hero__img" src="${escapeHtml(heroUrl)}" alt="" />
            <div class="fw-hero__wash"></div>
            <div class="fw-hero__scrim"></div>
          </div>
          <section class="fw-poster" aria-label="启动">
            ${renderDataPage(ctx, 'start')}
          </section>
        </div>
      `;
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offUi = ctx.subscribeUi(draw);
    const offNav = bindNav(root, ctx);
    return () => {
      offState();
      offUi();
      offNav();
    };
  },
};
