// Model display page: three.js renders a white-model GLB, textures come from the sidecar.
// No Unity runtime is loaded here (plan §5.1.9); the page owns its stage host and disposes it.
import { bindAction, bindNav } from '../ui/dom';
import type { AssetStats } from '../ui-schema/render';
import type { StageHandle } from '../stage/types';
import { renderDataPage } from './page';
import type { ViewContext, ViewModule } from './view';

interface ModelEntry {
  src: string;
  sidecar: string;
}

/** Resolve `models[]` from the content table into an id -> paths map. */
function modelEntries(data: Record<string, unknown>): Record<string, ModelEntry> {
  // File name must equal the clipId (data-schema G1-02): content/demo.info.json.
  const content = data['content/demo.info.json'] as { models?: unknown } | undefined;
  const list = Array.isArray(content?.models) ? content.models : [];
  const map: Record<string, ModelEntry> = {};
  for (const item of list) {
    if (typeof item !== 'object' || item === null) continue;
    const entry = item as { id?: unknown; src?: unknown; sidecar?: unknown };
    if (typeof entry.id !== 'string' || typeof entry.src !== 'string' || typeof entry.sidecar !== 'string') continue;
    map[entry.id] = { src: entry.src, sidecar: entry.sidecar };
  }
  return map;
}

/** Read the sidecar once for the right-hand counters (three only needs materials). */
async function readStats(sidecarUrl: string): Promise<AssetStats | null> {
  try {
    const response = await fetch(sidecarUrl);
    if (!response.ok) return null;
    const sidecar = (await response.json()) as {
      triangles?: number;
      materials?: unknown[];
      bounds?: { min?: number[]; max?: number[] };
    };
    const min = sidecar.bounds?.min ?? [];
    const max = sidecar.bounds?.max ?? [];
    const extent =
      min.length === 3 && max.length === 3
        ? Math.max(...[0, 1, 2].map((axis) => (max[axis] ?? 0) - (min[axis] ?? 0)))
        : undefined;
    return {
      ...(typeof sidecar.triangles === 'number' ? { triangles: sidecar.triangles } : {}),
      ...(Array.isArray(sidecar.materials) ? { materials: sidecar.materials.length } : {}),
      ...(extent !== undefined ? { bounds: extent } : {}),
    };
  } catch {
    return null;
  }
}

export const infoView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const page = ctx.ui.model?.pages['info.models'];
    const requestedId = page?.stage?.assetId ?? '';

    const host = document.createElement('div');
    host.className = 'fw-three-host';
    ctx.stageHost.append(host);
    ctx.showStage(true);

    let stage: StageHandle | null = null;
    let activeId = '';
    const stats: Record<string, AssetStats> = {};
    let notice: string | undefined;
    let pendingLoad: string | null = null;

    /**
     * Content entries are derived on every render, never cached at mount: a cold deep link
     * (?view=info) mounts before the 18 data files land (issue #73).
     */
    const entriesNow = () => modelEntries(ctx.data);

    const pickId = (): string => {
      if (activeId.length > 0) return activeId;
      const entries = entriesNow();
      return requestedId.length > 0 && entries[requestedId] !== undefined ? requestedId : (Object.keys(entries)[0] ?? '');
    };

    /** Poster for the degradation panel (plan §2.4 A.3: poster + 文案 + 重试). */
    const posterNow = (): { src: string; caption: string } | null => {
      const content = ctx.data['content/demo.info.json'] as { images?: unknown } | undefined;
      const images = Array.isArray(content?.images) ? content.images : [];
      for (const item of images) {
        if (typeof item !== 'object' || item === null) continue;
        const image = item as { id?: unknown; src?: unknown; captionKey?: unknown };
        if (image.id === 'info.poster' && typeof image.src === 'string') {
          return { src: image.src, caption: typeof image.captionKey === 'string' ? image.captionKey : 'poster' };
        }
      }
      return null;
    };

    const noticeHtml = (): string => {
      if (notice === undefined) return '';
      const poster = posterNow();
      return `<section class="fw-notice" data-notice>
        <span class="tag tag--warn">降级</span>
        <p>${notice}</p>
        ${
          poster === null
            ? ''
            : `<figure class="k-dfig fw-notice__poster">
                <img data-media-guard src="${poster.src}" alt="${poster.caption}" />
                <div class="k-ph" data-media-fallback hidden>图片缺省</div>
                <figcaption>${poster.caption}</figcaption>
              </figure>`
        }
        <div class="k-btns"><button type="button" class="btn btn--ghost btn--sm" data-stage-retry>重试加载</button></div>
      </section>`;
    };

    const draw = () => {
      const active = pickId();
      root.innerHTML = `${renderDataPage(ctx, 'info.models', {
        assets: active.length > 0 && stats[active] !== undefined ? { active: stats[active] } : {},
        activeAssetId: active,
      })}${noticeHtml()}`;
    };

    const load = async (assetId: string): Promise<void> => {
      const entries = entriesNow();
      const entry = entries[assetId];
      if (entry === undefined || stage === null) {
        if (stage !== null && entry === undefined) notice = `内容表未登记模型：${assetId}`;
        draw();
        return;
      }
      activeId = assetId;
      notice = undefined;
      draw();
      const result = await stage.load({ glb: entry.src, sidecar: entry.sidecar });
      const sidecarUrl = new URL(entry.sidecar, new URL('.', document.baseURI).href).href;
      const loaded = await readStats(sidecarUrl);
      if (loaded !== null) stats[assetId] = loaded;
      notice = result.ok ? result.message : `${result.message ?? '模型加载失败'}（可点重试）`;
      draw();
    };

    /** Load whenever data arrives late: idempotent, so repeated ticks cost nothing. */
    const sync = () => {
      draw();
      if (stage === null) return;
      const id = pickId();
      if (id.length === 0 || pendingLoad === id) return;
      pendingLoad = id;
      void load(id).finally(() => {
        pendingLoad = null;
      });
    };

    draw();

    // three is a lazy chunk: `welcome → start → menu` must not pay for ~600KB of WebGL code.
    const init = async (): Promise<void> => {
      try {
        const module = await import('../stage/threeStage');
        stage = module.createThreeStage(host, {
          ...(ctx.ui.model?.app.stage.environmentUrl !== undefined
            ? { environmentUrl: ctx.ui.model.app.stage.environmentUrl }
            : {}),
          onFirstFrame: () => {
            performance.mark('model:first-frame');
          },
        });
      } catch (error) {
        notice = `WebGL 不可用：${error instanceof Error ? error.message : String(error)}`;
        draw();
        return;
      }
      sync();
    };
    void init();

    const offNav = bindNav(root, ctx);
    const offAsset = bindAction(root, '[data-stage-asset]', (element) => {
      const id = element.dataset.stageAsset;
      if (id !== undefined && id !== activeId) {
        activeId = id;
        sync();
      }
    });
    const offAction = bindAction(root, '[data-stage-action]', (element) => {
      const action = element.dataset.stageAction;
      if (action === 'fit' || action === 'wire' || action === 'reset') stage?.setView(action);
    });
    const offRetry = bindAction(root, '[data-stage-retry]', () => {
      if (activeId.length > 0) void load(activeId);
    });
    const offState = ctx.subscribe(sync);
    const offUi = ctx.subscribeUi(sync);

    return () => {
      offNav();
      offAsset();
      offAction();
      offRetry();
      offState();
      offUi();
      stage?.dispose();
      host.remove();
    };
  },
};
