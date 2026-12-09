// Knowledge = pure front-end reading. No bridge traffic: both pages are assembled from
// `ui/pages/knowledge.*.json` + `content/demo.knowledge.json` (plan §5.3).
// Media failures are not errors: a 404 image/video swaps to a placeholder in place.
import { bindAction, bindNav } from '../ui/dom';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

/** Anchor requested by the directory; consumed by the article page on mount. */
let pendingAnchor: string | null = null;

/** Swap broken images/videos for their placeholder; called after every render. */
function guardMedia(root: HTMLElement): void {
  for (const image of root.querySelectorAll<HTMLImageElement>('img[data-media-guard]')) {
    const fallback = image.parentElement?.querySelector('[data-media-fallback]');
    const fail = (): void => {
      image.hidden = true;
      if (fallback instanceof HTMLElement) fallback.hidden = false;
    };
    // A cached 404 is already "complete" before any listener could fire.
    if (image.complete === true && image.naturalWidth === 0) fail();
    else image.addEventListener('error', fail, { once: true });
  }

  for (const video of root.querySelectorAll<HTMLVideoElement>('video[data-media-guard]')) {
    const scope = video.closest('[data-video-guard]') ?? video.parentElement;
    const fallback = scope?.querySelector('[data-media-fallback]');
    const note = scope?.querySelector('[data-media-note]');
    const fail = (): void => {
      video.hidden = true;
      if (fallback instanceof HTMLElement) fallback.hidden = false;
      if (note instanceof HTMLElement) note.hidden = false;
    };
    video.addEventListener('error', fail, { once: true });
    video.querySelector('source')?.addEventListener('error', fail, { once: true });
  }
}

/** Scroll to the anchor the directory asked for, then mark it. */
function applyAnchor(root: HTMLElement): void {
  if (pendingAnchor === null) return;
  const target = root.querySelector<HTMLElement>(`#${pendingAnchor}`);
  pendingAnchor = null;
  if (target === null) return;
  target.dataset.focus = 'on';
  target.scrollIntoView?.({ block: 'start' });
}

function mountKnowledge(pageId: string): ViewModule['mount'] {
  return (root: HTMLElement, ctx: ViewContext) => {
    const draw = (): void => {
      root.innerHTML = renderDataPage(ctx, pageId);
      guardMedia(root);
      applyAnchor(root);
    };

    draw();
    const offState = ctx.subscribe(draw);
    const offUi = ctx.subscribeUi(draw);
    // Capture phase: the anchor must be recorded before bindNav tears this view down.
    const offAnchor = bindAction(
      root,
      '[data-anchor]',
      (element) => {
        const anchor = element.dataset.anchor;
        if (anchor !== undefined) pendingAnchor = anchor;
      },
      { capture: true },
    );
    const offNav = bindNav(root, ctx);

    return () => {
      offState();
      offUi();
      offAnchor();
      offNav();
    };
  };
}

export const knowledgeListView: ViewModule = { mount: mountKnowledge('knowledge.list') };
export const knowledgeArticleView: ViewModule = { mount: mountKnowledge('knowledge.article') };

/** Legacy `?view=knowledge` keeps working and renders the real directory. */
export const knowledgeView: ViewModule = knowledgeListView;
