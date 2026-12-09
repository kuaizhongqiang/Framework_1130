// Shared renderer for the data-driven flow pages. Any page whose content comes from
// ui/pages/<id>.json goes through here, so the four pages cannot drift apart.
import { translate } from '../ui-schema/loader';
import { renderBlocks, type RenderEnv } from '../ui-schema/render';
import { createRenderEnv } from '../ui-schema/env';
import type { ViewContext } from './view';

/** Blocks HTML for one page, or a readable placeholder while the data is still missing. */
export function renderDataPage(
  ctx: ViewContext,
  pageId: string,
  overrides: Partial<RenderEnv> = {},
): string {
  const page = ctx.ui.model?.pages[pageId];
  if (page === undefined) {
    const failed = ctx.ui.status === 'failed';
    return `<section class="k-emp2${failed ? ' k-emp2--d' : ''}">
      <span class="tag tag--${failed ? 'danger' : 'plain'}">${failed ? '数据失败' : '加载中'}</span>
      <p>页面数据尚未就位：${pageId}</p>
      ${ctx.ui.message !== undefined ? `<code>${ctx.ui.message}</code>` : ''}
    </section>`;
  }

  // Status composition: data failure wins, then a ready data layer lifts the page to
  // `ready` even while Unity is still booting (the pages are data-driven in P1).
  const status =
    ctx.ui.status === 'failed' || ctx.state.status === 'failed'
      ? 'failed'
      : ctx.ui.status === 'ready'
        ? 'ready'
        : ctx.ui.status === 'loading'
          ? 'loading'
          : ctx.state.status;
  const reason = ctx.ui.reason ?? ctx.state.reason;
  const message = ctx.ui.message ?? ctx.state.message;

  const env = createRenderEnv({
    ui: ctx.ui,
    status,
    buildStamp: ctx.buildStamp,
    data: ctx.data,
    ...(reason !== undefined ? { failureReason: reason } : {}),
    ...(message !== undefined ? { failureMessage: message } : {}),
  });
  if (env === null) {
    return `<section class="k-emp2"><span class="tag tag--plain">加载中</span><p>数据模型尚未就绪</p></section>`;
  }
  return renderBlocks(page, {
    ...env,
    provider: page.stage?.provider ?? 'none',
    viewportWidth: typeof window === 'undefined' ? 1920 : window.innerWidth,
    ...(ctx.ui.filesLoaded !== undefined ? { filesLoaded: ctx.ui.filesLoaded } : {}),
    ...(ctx.ui.filesTotal !== undefined ? { filesTotal: ctx.ui.filesTotal } : {}),
    ...(ctx.ui.elapsedMs !== undefined ? { elapsedMs: ctx.ui.elapsedMs } : {}),
    ...overrides,
  });
}

/** Page title from the model, with a visible fallback when the data is missing. */
export function pageTitle(ctx: ViewContext, pageId: string, fallback = pageId): string {
  const page = ctx.ui.model?.pages[pageId];
  return translate(ctx.ui.model, page?.titleKey) || fallback;
}
