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
  const content = data['content/info.json'] as { models?: unknown } | undefined;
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
    const entries = modelEntries(ctx.data);
    const initialId = page?.stage?.assetId ?? Object.keys(entries)[0] ?? '';

    const host = document.createElement('div');
    host.className = 'fw-three-host';
    ctx.stageHost.append(host);
    ctx.showStage(true);

    let stage: StageHandle | null = null;
    let activeId = initialId;
    const stats: Record<string, AssetStats> = {};
    let notice: string | undefined;

    const draw = () => {
      root.innerHTML = `${renderDataPage(ctx, 'info.models', { assets: stats })}${
        notice === undefined
          ? ''
          : `<section class="k-emp2" style="position:absolute;left:96px;bottom:120px;right:96px"><span class="tag tag--warn">降级</span><p>${notice}</p></section>`
      }`;
    };

    const load = async (assetId: string): Promise<void> => {
      const entry = entries[assetId];
      if (entry === undefined || stage === null) {
        if (entry === undefined) notice = `内容表未登记模型：${assetId}`;
        draw();
        return;
      }
      activeId = assetId;
      const result = await stage.load({ glb: entry.src, sidecar: entry.sidecar });
      const sidecarUrl = new URL(entry.sidecar, new URL('.', document.baseURI).href).href;
      const loaded = await readStats(sidecarUrl);
      if (loaded !== null) stats[assetId] = loaded;
      notice = result.ok ? result.message : result.message;
      draw();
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
      await load(initialId);
    };
    void init();

    const offNav = bindNav(root, ctx);
    const offAsset = bindAction(root, '[data-stage-asset]', (element) => {
      const id = element.dataset.stageAsset;
      if (id !== undefined && id !== activeId) void load(id);
    });
    const offAction = bindAction(root, '[data-stage-action]', (element) => {
      const action = element.dataset.stageAction;
      if (action === 'fit' || action === 'wire' || action === 'reset') stage?.setView(action);
    });
    const offState = ctx.subscribe(draw);
    const offUi = ctx.subscribeUi(draw);

    return () => {
      offNav();
      offAsset();
      offAction();
      offState();
      offUi();
      stage?.dispose();
      host.remove();
    };
  },
};
