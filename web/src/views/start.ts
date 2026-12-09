// Start hero: the four-layer poster from ui-mockups/start-hero.html (image / wash / scrim /
// poster). The poster body comes from ui/pages/start.json; the hero image is a site asset
// until the content table carries images (P3).
import { resolveUrl, siteBase } from '../data/base';
import { bindAction, bindNav } from '../ui/dom';
import { escapeHtml } from './parts';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

const FALLBACK_HERO = 'media/start-hero.webp';

/** `hero.imageId` points into a content table; the fallback keeps the page usable alone. */
function heroPath(ctx: ViewContext): string {
  const imageId = ctx.ui.model?.pages.start?.hero?.imageId;
  if (imageId === undefined) return FALLBACK_HERO;
  for (const [path, value] of Object.entries(ctx.data)) {
    if (!path.startsWith('content/') || typeof value !== 'object' || value === null) continue;
    const images = (value as { images?: unknown }).images;
    if (!Array.isArray(images)) continue;
    for (const image of images) {
      if (typeof image !== 'object' || image === null) continue;
      const entry = image as { id?: unknown; src?: unknown };
      if (entry.id === imageId && typeof entry.src === 'string') return entry.src;
    }
  }
  return FALLBACK_HERO;
}

export const startView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const heroUrl = resolveUrl(siteBase(), heroPath(ctx));

    // Build the four layers once: progress ticks update the poster only, so the hero image
    // is never re-requested (a per-tick innerHTML rebuild would flash it on every file).
    root.innerHTML = `
      <div class="fw-start" data-status="loading">
        <div class="fw-hero">
          <img class="fw-hero__img" src="${escapeHtml(heroUrl)}" alt="" />
          <div class="fw-hero__wash"></div>
          <div class="fw-hero__scrim"></div>
        </div>
        <section class="fw-poster" aria-label="启动"></section>
      </div>
    `;

    const shellNode = root.querySelector<HTMLElement>('.fw-start');
    const poster = root.querySelector<HTMLElement>('.fw-poster');

    const draw = () => {
      const status = ctx.ui.status === 'failed' ? 'failed' : ctx.ui.status === 'ready' ? 'ready' : 'loading';
      if (shellNode !== null) shellNode.dataset.status = status;
      if (poster !== null) poster.innerHTML = renderDataPage(ctx, 'start');
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offUi = ctx.subscribeUi(draw);
    const offNav = bindNav(root, ctx);
    // Task preview expands in place; it must not navigate (plan §4.4).
    const offPreview = bindAction(root, '[data-preview]', (element) => {
      const item = element.closest('li');
      const detail = item?.querySelector('.fw-poster__detail');
      if (!(detail instanceof HTMLElement)) return;
      const open = element.getAttribute('aria-expanded') !== 'true';
      element.setAttribute('aria-expanded', open ? 'true' : 'false');
      detail.hidden = !open;
    });
    return () => {
      offState();
      offUi();
      offNav();
      offPreview();
    };
  },
};
