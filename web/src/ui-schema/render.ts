// Render `blocks[]` into HTML. Pure: no DOM, no side effects, so views stay thin and the
// output is testable. Unknown or not-yet-implemented types degrade to a placeholder card.
import { translate } from './loader';
import type { BlockModel, PageModel, UiModel } from './types';

export interface AssetStats {
  readonly triangles?: number;
  readonly materials?: number;
  /** Longest bounding-box extent, in metres (sidecar bounds). */
  readonly bounds?: number;
}

/** Plain view data for the training regions (derived from bridge events by the page). */
export interface TrainingSnapshot {
  ready: boolean;
  totalSteps: number;
  currentIndex: number;
  currentDisplayId: string;
  /** 'todo' | 'run' | 'done' | 'fail', one entry per step (index 1..total). */
  marks: string[];
  /** Current step text, resolved from the content table by the page (keyed by displayId). */
  currentTitle?: string;
  currentBody?: string;
  panel?: {
    panelId: string;
    title: string;
    body: string;
    /** `hud.panel.show.imageId`, kept so the panel can show a figure or a placeholder. */
    imageId?: string;
    image?: { src: string; caption: string };
  } | null;
  quiz?: {
    questionId: string;
    stem: string;
    options: { key: string; text: string }[];
    selected: string[];
    answers?: string[];
    result?: 'ok' | 'bad';
  } | null;
  completed: boolean;
  notice?: string;
}

export interface RenderEnv {
  model: UiModel;
  /** Session status, used by `when.status` and the error panel. */
  status: string;
  buildStamp: string;
  /** Counters resolved from the data files (see resolveValueFrom). */
  catalogClips: number;
  clips: Record<string, { totalSteps?: number }>;
  contents: Record<string, { texts?: unknown[]; images?: unknown[]; videos?: unknown[] }>;
  failureReason?: string;
  failureMessage?: string;
  /** UI data progress 0..1, shown by progress-steps. */
  progress: number;
  /** Real counters for the overlay labels (never invented). */
  filesLoaded?: number;
  filesTotal?: number;
  elapsedMs?: number;
  /** Sidecar-derived stats per asset id; filled by the page that loaded the model. */
  assets?: Record<string, AssetStats>;
  /** Training state from the bridge; filled by the training page. */
  training?: TrainingSnapshot;
  /** Currently selected asset id (info page), used by `model-tree` aria-current + stats. */
  activeAssetId?: string;
  /** Stage provider for `when.providerIn`. */
  provider?: string;
  /** Viewport width for `when.minWidth`. */
  viewportWidth?: number;
}

function escapeHtml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

function str(props: Record<string, unknown>, key: string): string | null {
  const value = props[key];
  return typeof value === 'string' && value.length > 0 ? value : null;
}

function list(props: Record<string, unknown>, key: string): Record<string, unknown>[] {
  const value = props[key];
  return Array.isArray(value) ? value.filter((item): item is Record<string, unknown> => typeof item === 'object' && item !== null && !Array.isArray(item)) : [];
}

/** Shape of one row in any content table (`content/<clipId>.json`). */
interface InlineBlock {
  kind: 'note' | 'list' | 'table';
  text?: string;
  items?: string[];
  rows?: string[][];
}

interface TextEntry {
  key: string;
  title: string;
  body: string;
  /** Optional inline blocks rendered under the paragraph (note / list / table). */
  blocks?: InlineBlock[];
}

interface ImageEntry {
  id: string;
  src: string;
  captionKey?: string;
}

interface VideoEntry {
  id: string;
  src: string;
  posterImageId?: string;
}

interface ContentTables {
  texts: TextEntry[];
  images: ImageEntry[];
  videos: VideoEntry[];
}

function asTexts(value: unknown): TextEntry[] {
  return Array.isArray(value)
    ? value.filter(
        (item): item is TextEntry =>
          typeof item === 'object' &&
          item !== null &&
          typeof (item as TextEntry).key === 'string' &&
          typeof (item as TextEntry).title === 'string' &&
          typeof (item as TextEntry).body === 'string',
      )
    : [];
}

function asImages(value: unknown): ImageEntry[] {
  return Array.isArray(value)
    ? value.filter(
        (item): item is ImageEntry =>
          typeof item === 'object' && item !== null && typeof (item as ImageEntry).id === 'string' && typeof (item as ImageEntry).src === 'string',
      )
    : [];
}

function asVideos(value: unknown): VideoEntry[] {
  return Array.isArray(value)
    ? value.filter(
        (item): item is VideoEntry =>
          typeof item === 'object' && item !== null && typeof (item as VideoEntry).id === 'string' && typeof (item as VideoEntry).src === 'string',
      )
    : [];
}

function tablesOf(env: RenderEnv, clipId: string): ContentTables {
  const raw = env.contents[clipId];
  return { texts: asTexts(raw?.texts), images: asImages(raw?.images), videos: asVideos(raw?.videos) };
}

function asStringList(value: unknown): string[] {
  return Array.isArray(value) ? value.filter((item): item is string => typeof item === 'string') : [];
}

function isObjectLike(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** Find one image by id inside a content table (null-safe for missing tables). */
function imageOf(env: RenderEnv, clipId: string | null, imageId: string | null): ImageEntry | undefined {
  if (clipId === null || imageId === null) return undefined;
  return tablesOf(env, clipId).images.find((item) => item.id === imageId);
}

/** Stable DOM id for a content text key (目录 → 正文锚点). */
function anchorId(key: string): string {
  return `kb-${key.replace(/[^a-zA-Z0-9]+/g, '-')}`;
}

/** `data-media-guard` + a hidden placeholder: the page swaps them on a load error. */
function guardedImage(image: ImageEntry, alt: string): string {
  return `<figure class="k-dfig">
    <img data-media-guard src="${escapeHtml(image.src)}" alt="${escapeHtml(alt)}" loading="lazy" />
    <div class="k-ph" data-media-fallback hidden>图片缺省</div>
    <figcaption>${escapeHtml(alt)}</figcaption>
  </figure>`;
}

/** Resolve the restricted `valueFrom` enum; anything unknown renders as a dash. */
export function resolveValueFrom(valueFrom: string, env: RenderEnv): string {
  if (valueFrom === 'build.stamp') return env.buildStamp || '—';
  if (valueFrom === 'app.titleEn') return env.model.app.titleEn ?? '—';
  if (valueFrom === 'catalog.clips') return String(env.catalogClips);
  const clip = /^clip\.([a-z][a-z0-9_.]*)\.totalSteps$/.exec(valueFrom);
  if (clip !== null) {
    const total = env.clips[clip[1]]?.totalSteps;
    return typeof total === 'number' ? String(total) : '—';
  }
  const content = /^content\.([a-z][a-z0-9_.]*)\.texts$/.exec(valueFrom);
  if (content !== null) {
    const texts = env.contents[content[1]]?.texts;
    return Array.isArray(texts) ? String(texts.length) : '—';
  }
  const sidecar = /^sidecar\.([a-z][a-z0-9_.]*)\.(triangles|materials|bounds)$/.exec(valueFrom);
  if (sidecar !== null) {
    // `sidecar.active.*` follows the selection instead of pinning one asset (issue #74).
    const stats = env.assets?.[sidecar[1]];
    const value = stats?.[sidecar[2] as keyof AssetStats];
    if (typeof value !== 'number') return '—';
    return sidecar[2] === 'bounds' ? `${value.toFixed(2)} m` : String(value);
  }
  return '—';
}

function chip(text: string, kind = 'plain'): string {
  return `<span class="tag tag--${kind}">${escapeHtml(text)}</span>`;
}

const TYPE_LABEL: Record<string, string> = {
  'model-tree': '模型列表',
  'model-toolbar': '模型工具条',
  'step-rail': '步骤轨',
  'step-panel': '步骤内容卡',
  'quiz-panel': '题卡',
  subtitle: '字幕',
  tree: '知识目录',
  article: '正文',
  'media-figure': '图文',
  gallery: '图集',
  video: '视频',
};

function placeholder(block: BlockModel): string {
  const label = TYPE_LABEL[block.type] ?? block.type;
  const pending = TYPE_LABEL[block.type] !== undefined;
  return `<section class="k-emp2" data-block="${escapeHtml(block.id)}">
    <span class="tag tag--warn">${pending ? '待落地' : '未知区块'}</span>
    <p>${escapeHtml(label)}（${pending ? 'P3 / P4 / P5' : 'type 未登记'}）</p>
  </section>`;
}

function renderBlock(block: BlockModel, env: RenderEnv): string {
  const t = (key: string | null | undefined): string => translate(env.model, key ?? undefined);

  switch (block.type) {
    case 'page-header': {
      const back = str(block.props, 'back') ?? 'menu';
      const backLabel = t(str(block.props, 'backLabelKey')) || '返回';
      const subtitle = str(block.props, 'subtitleKey');
      return `<header class="k-hdr" data-block="${escapeHtml(block.id)}">
        <button type="button" class="btn btn--ghost btn--sm" data-nav="${escapeHtml(back)}">${escapeHtml(backLabel)}</button>
        <div><strong>${escapeHtml(t(str(block.props, 'titleKey')))}</strong>${
          subtitle !== null ? `<span class="k-kv2">${escapeHtml(t(subtitle))}</span>` : ''
        }</div>
        <div>${chip(env.status)}</div>
      </header>`;
    }

    case 'brand-card': {
      const items = list(block.props, 'items');
      return `<section class="fw-card" data-block="${escapeHtml(block.id)}">
        <span class="k-kick">${escapeHtml(t(str(block.props, 'kickerKey')))}</span>
        <h1 class="k-h1">${escapeHtml(t(str(block.props, 'titleKey')))}</h1>
        <p class="k-lead">${escapeHtml(t(str(block.props, 'taglineKey')))}</p>
        <ul class="fw-card__list">
          ${items
            .map(
              (item) => `<li><b>${escapeHtml(String(item.index ?? ''))}</b><span><strong>${escapeHtml(
                t(str(item, 'titleKey')),
              )}</strong> · ${escapeHtml(t(str(item, 'descKey')))}</span></li>`,
            )
            .join('')}
        </ul>
      </section>`;
    }

    case 'hero-title': {
      const em = str(block.props, 'emKey');
      return `<div class="fw-poster__main" data-block="${escapeHtml(block.id)}">
        <span class="k-kick">${escapeHtml(t(str(block.props, 'kickerKey')))}</span>
        <h1 class="k-h1">${escapeHtml(t(str(block.props, 'titleKey')))}${em !== null ? `<em>${escapeHtml(t(em))}</em>` : ''}</h1>
        ${str(block.props, 'leadKey') !== null ? `<p class="k-lead">${escapeHtml(t(str(block.props, 'leadKey')))}</p>` : ''}
      </div>`;
    }

    case 'kv-list': {
      const rows = list(block.props, 'rows');
      return `<dl class="k-kv2" data-block="${escapeHtml(block.id)}">${rows
        .map((row) => {
          const label = escapeHtml(t(str(row, 'labelKey')));
          const valueKey = str(row, 'valueKey');
          const valueFrom = str(row, 'valueFrom');
          const value = valueFrom !== null ? resolveValueFrom(valueFrom, env) : t(valueKey);
          return `<dt>${label}</dt><dd>${escapeHtml(value)}</dd>`;
        })
        .join('')}</dl>`;
    }

    case 'action-row': {
      const actions = list(block.props, 'actions');
      return `<div class="k-btns" data-block="${escapeHtml(block.id)}">${actions
        .map((action) => {
          const enabledWhen = action.enabledWhen;
          const statuses =
            typeof enabledWhen === 'object' && enabledWhen !== null && Array.isArray((enabledWhen as { status?: unknown }).status)
              ? ((enabledWhen as { status: unknown[] }).status.filter((item): item is string => typeof item === 'string'))
              : [];
          const disabled = statuses.length > 0 && !statuses.includes(env.status);
          const nav = str(action, 'nav');
          const isPrimary = action.id === 'enter' || action.id === 'start';
          return `<button type="button" class="btn btn--${isPrimary ? 'primary' : 'ghost'}${disabled ? '' : ''}"
            ${nav !== null ? `data-nav="${escapeHtml(nav)}"` : ''}${disabled ? ' disabled' : ''}>${escapeHtml(
            t(str(action, 'labelKey')),
          )}</button>`;
        })
        .join('')}</div>`;
    }

    case 'task-preview': {
      // Clickable preview that does NOT navigate (plan §4.4): it expands the card's desc.
      const items = list(block.props, 'items');
      const menuBlock = env.model.pages.menu?.blocks.find((entry) => entry.type === 'card-grid');
      const menuCards = list(menuBlock?.props ?? {}, 'items');
      return `<ul class="fw-poster__tasks" data-block="${escapeHtml(block.id)}">${items
        .map((item) => {
          const pageId = str(item, 'pageId');
          const card = menuCards.find((entry) => entry.pageId === pageId);
          const desc = card === undefined ? '' : t(str(card, 'descKey'));
          return `<li>
            <button type="button" class="fw-poster__task" data-preview="${escapeHtml(pageId ?? '')}" aria-expanded="false">
              <b>${escapeHtml(String(item.index ?? ''))}</b><span>${escapeHtml(t(str(item, 'titleKey')))}</span>
            </button>
            <em class="fw-poster__detail" hidden>${escapeHtml(desc)}</em>
          </li>`;
        })
        .join('')}</ul>`;
    }

    case 'progress-steps': {
      // Two real segments (issue #77): `data` = completed files, `ui` = first render.
      const steps = Array.isArray(block.props.steps)
        ? block.props.steps.filter((step): step is string => typeof step === 'string')
        : ['data', 'ui'];
      const dataRatio = Math.max(0, Math.min(1, env.progress));
      const settled = env.status === 'ready' || env.status === 'failed';

      const rows = steps
        .map((step) => {
          const ratio = step === 'data' ? dataRatio : settled ? 1 : 0;
          const pct = Math.round(ratio * 100);
          const label =
            step === 'data'
              ? `${env.filesLoaded ?? 0} / ${env.filesTotal ?? 0} 文件`
              : env.status === 'ready'
                ? '已渲染'
                : '等待解析';
          return `<div class="fw-step" data-step="${escapeHtml(step)}">
            <span class="fw-step__name">${escapeHtml(step)}</span>
            <div class="fw-progress" role="progressbar" aria-valuemin="0" aria-valuemax="100" aria-valuenow="${pct}">
              <i class="fw-progress__bar" style="--progress:${pct}%"></i>
            </div>
            <span class="num">${escapeHtml(label)}</span>
          </div>`;
        })
        .join('');

      const elapsed =
        env.elapsedMs === undefined ? '' : `<span class="num">总耗时 ${Math.round(env.elapsedMs)} ms</span>`;

      return `<div class="fw-poster__foot" data-block="${escapeHtml(block.id)}">
        <div class="fw-steps">${rows}</div>
        <div class="fw-poster__status">
          <span>${escapeHtml(steps.join(' / '))}</span>
          ${elapsed}
        </div>
      </div>`;
    }

    case 'error-panel': {
      if (env.status !== 'failed') return '';
      // `codeFrom` selects the reason source; the namespace follows that source, so the panel
      // shows E_UNITY_* for Unity failures instead of borrowing the data prefix (issue #72).
      const source = str(block.props, 'codeFrom') ?? 'session.reason';
      const scope = source.startsWith('unity.')
        ? 'unity'
        : source.startsWith('model.') || source.startsWith('asset.')
          ? 'model'
          : 'data';
      const code =
        env.failureReason === undefined ? '' : `E_${scope.toUpperCase()}_${env.failureReason.toUpperCase()}`;
      return `<section class="k-emp2 k-emp2--d" data-block="${escapeHtml(block.id)}">
        <span class="tag tag--danger">Fatal</span>
        <p>${escapeHtml(env.failureMessage ?? '数据未能加载')}</p>
        ${code === '' ? '' : `<code>${escapeHtml(code)}</code>`}
      </section>`;
    }

    case 'card-grid': {
      // `k-cd` keeps the 96px cover column that mockup F-5 complained about (issue #79).
      const items = list(block.props, 'items');
      return `<div class="k-cds" data-block="${escapeHtml(block.id)}">${items
        .map((item, index) => {
          const enabled = item.enabled !== false;
          const pageId = str(item, 'pageId');
          const ref = isObjectLike(item.contentRef) ? (item.contentRef as Record<string, unknown>) : null;
          const image = ref === null ? undefined : imageOf(env, str(ref, 'clipId'), str(ref, 'imageId'));
          const cover =
            image === undefined
              ? `<span class="k-cv k-cv--t">${String(index + 1).padStart(2, '0')}</span>`
              : `<img class="k-cv" data-media-guard src="${escapeHtml(image.src)}" alt="" />`;
          return `<button type="button" class="k-cd"${
            pageId !== null && enabled ? ` data-nav="${escapeHtml(pageId)}"` : ''
          }${enabled ? '' : ' disabled aria-disabled="true"'}>
            ${cover}
            <div class="k-ci">
              <strong>${escapeHtml(t(str(item, 'titleKey')))}</strong>
              <span>${escapeHtml(t(str(item, 'descKey')))}</span>
              ${enabled ? '' : '<span class="tag tag--plain">待落地</span>'}
            </div>
          </button>`;
        })
        .join('')}</div>`;
    }

    case 'stat-grid': {
      const rows = list(block.props, 'rows');
      return `<div class="k-stats" data-block="${escapeHtml(block.id)}">${rows
        .map((row) => {
          const valueFrom = str(row, 'valueFrom');
          const value = valueFrom !== null ? resolveValueFrom(valueFrom, env) : '—';
          return `<div class="k-stat"><b>${escapeHtml(value)}</b><small>${escapeHtml(t(str(row, 'labelKey')))}</small></div>`;
        })
        .join('')}</div>`;
    }

    case 'model-tree': {
      // `k-sd` panel + `data-node` + `aria-current`, per plan §4.4 (issue #79).
      const ids = asStringList(block.props.assetIds);
      const active = env.activeAssetId ?? str(block.props, 'activeId') ?? ids[0] ?? '';
      // Title comes from props (issue #86): the renderer must not hardcode one page's copy.
      const titleKey = str(block.props, 'titleKey');
      return `<section class="k-panel k-sd k-us-list" data-block="${escapeHtml(block.id)}">
        <div class="k-ph2">${escapeHtml(titleKey === null ? t('page.info.tree') : t(titleKey))}</div>
        ${ids
          .map(
            (id, index) => `<button type="button" class="k-us" data-node="${escapeHtml(id)}" data-stage-asset="${escapeHtml(
              id,
            )}"${id === active ? ' aria-current="true" data-s="on"' : ''}>
              <span>${String(index + 1).padStart(2, '0')}</span><b>${escapeHtml(id.replace(/^model\./, ''))}</b><em>GLB</em>
            </button>`,
          )
          .join('')}
      </section>`;
    }

    case 'model-toolbar': {
      const actions = Array.isArray(block.props.actions)
        ? block.props.actions.filter((action): action is string => typeof action === 'string')
        : ['fit', 'wire', 'reset'];
      return `<div class="k-panel k-bar" data-block="${escapeHtml(block.id)}" style="gap:var(--sp-8);padding:0 var(--sp-16)">${actions
        .map(
          (action) =>
            `<button type="button" class="btn btn--ghost btn--sm" data-stage-action="${escapeHtml(action)}">${escapeHtml(
              t(`action.stage.${action}`) === `[action.stage.${action}]` ? action : t(`action.stage.${action}`),
            )}</button>`,
        )
        .join('')}</div>`;
    }

    case 'step-rail': {
      const training = env.training;
      if (training === undefined) {
        return `<div class="k-rail" data-block="${escapeHtml(block.id)}"><div class="k-ph2">等待 Unity</div></div>`;
      }
      const total = Math.max(training.totalSteps, 0);
      const cells: string[] = [];
      for (let index = 1; index <= total; index += 1) {
        // `marks` is 0-based over steps 1..total, so index-1 is the mark of step `index`.
        const mark = training.marks[index - 1] ?? 'todo';
        const isCurrent = index === training.currentIndex;
        cells.push(
          `<button type="button" class="k-rail__item" data-step-jump="${index}" data-s="${escapeHtml(mark)}">
            <b>${String(index).padStart(2, '0')}</b>
            <span>${isCurrent ? escapeHtml(training.currentDisplayId) : '—'}</span>
            <span class="tag tag--plain">${escapeHtml(mark)}</span>
          </button>`,
        );
      }
      return `<div class="k-rail" data-block="${escapeHtml(block.id)}">
        <div class="k-ph2">${training.ready ? `步骤 ${training.currentIndex || '—'} / ${total}` : '等待 Unity'}</div>
        ${training.notice !== undefined ? `<p class="k-kv2">${escapeHtml(training.notice)}</p>` : ''}
        ${cells.join('')}
      </div>`;
    }

    case 'step-panel': {
      // Content card is not a quiz: `k-sd` panel with its own padding class (issue #79).
      const panel = env.training?.panel ?? null;
      if (panel === null) {
        return `<section class="k-panel k-sd k-pad" data-block="${escapeHtml(block.id)}">
          <span class="k-kick">STEP</span>
          <b>${escapeHtml(env.training?.currentTitle ?? '等待内容卡')}</b>
          <p>${escapeHtml(env.training?.currentBody ?? env.training?.currentDisplayId ?? '尚未收到 step.enter')}</p>
        </section>`;
      }
      // `hud.panel.show` may carry an imageId; a missing image degrades to a placeholder
      // with the id as caption instead of silently dropping the field (issue #85).
      const media =
        panel.image !== undefined
          ? `<figure class="k-dfig">
              <img data-media-guard src="${escapeHtml(panel.image.src)}" alt="${escapeHtml(panel.image.caption)}" />
              <div class="k-ph" data-media-fallback hidden>${escapeHtml(t('kb.media.missing'))}</div>
              <figcaption>${escapeHtml(panel.image.caption)}</figcaption>
            </figure>`
          : panel.imageId !== undefined
            ? `<figure class="k-dfig">
                <div class="k-ph">${escapeHtml(t('kb.media.missing'))}</div>
                <figcaption>${escapeHtml(panel.imageId)}</figcaption>
              </figure>`
            : '';
      return `<section class="k-panel k-sd k-pad" data-block="${escapeHtml(block.id)}">
        <span class="k-kick">PANEL</span>
        <b>${escapeHtml(panel.title)}</b>
        <p>${escapeHtml(panel.body)}</p>
        ${media}
        <div class="k-btns"><button type="button" class="btn btn--primary btn--sm" data-panel-confirm="${escapeHtml(
          panel.panelId,
        )}">确认</button></div>
      </section>`;
    }

    case 'quiz-panel': {
      const quiz = env.training?.quiz ?? null;
      if (quiz === null) return '';
      const result = quiz.result;
      return `<section class="k-panel k-qm" data-block="${escapeHtml(block.id)}" style="padding:var(--sp-24)">
        <span class="k-kick">QUIZ</span>
        <b>${escapeHtml(quiz.stem)}</b>
        ${quiz.options
          .map((option) => {
            const selected = quiz.selected.includes(option.key);
            const answers = new Set(quiz.answers ?? []);
            const verdict =
              result === undefined ? '' : answers.has(option.key) ? 'ok' : selected ? 'bad' : '';
            const mark = verdict === 'ok' ? 'done' : selected ? 'run' : 'todo';
            return `<button type="button" class="k-rail__item" data-quiz-key="${escapeHtml(option.key)}" data-s="${mark}"${
              verdict !== '' ? ` data-verdict="${verdict}"` : ''
            }>
              <b>${escapeHtml(option.key)}</b><span>${escapeHtml(option.text)}</span>
            </button>`;
          })
          .join('')}
        ${result === undefined ? `<span class="k-kv2">已选 ${quiz.selected.length} 项</span>` : `<span class="tag tag--${result === 'ok' ? 'ok' : 'danger'}">${result === 'ok' ? '正确' : '再试一次'}</span>`}
        ${
          result === undefined
            ? `<div class="k-btns"><button type="button" class="btn btn--primary btn--sm" data-quiz-submit="${escapeHtml(
                quiz.questionId,
              )}"${quiz.selected.length === 0 ? ' disabled' : ''}>提交</button></div>`
            : ''
        }
      </section>`;
    }

    case 'subtitle': {
      const training = env.training;
      const line = training?.currentTitle ?? training?.currentDisplayId ?? '尚未收到 step.enter';
      return `<div class="k-panel k-sub k-pad-x" data-block="${escapeHtml(block.id)}">
        <span>${escapeHtml(line)}</span>
        ${training?.currentTitle === undefined ? '' : `<em class="k-kv2">${escapeHtml(training.currentDisplayId)}</em>`}
      </div>`;
    }

    case 'tree': {
      const clipId = str(block.props, 'clipId');
      const tables = clipId === null ? null : tablesOf(env, clipId);
      const only = asStringList(block.props.itemKeys);
      const texts = tables === null ? [] : only.length === 0 ? tables.texts : tables.texts.filter((item) => only.includes(item.key));
      if (texts.length === 0) {
        return `<nav class="k-toc" data-block="${escapeHtml(block.id)}">
          <div class="k-ph2">${escapeHtml(t('kb.toc.title'))}</div>
          <p class="k-emp">${escapeHtml(t('kb.toc.empty'))}</p>
        </nav>`;
      }
      return `<nav class="k-toc" data-block="${escapeHtml(block.id)}">
        <div class="k-ph2">${escapeHtml(t('kb.toc.title'))}</div>
        ${texts
          .map(
            (text, index) => `<button type="button" class="k-us" data-nav="knowledge.article" data-anchor="${escapeHtml(
              anchorId(text.key),
            )}" data-s="${index === 0 ? 'on' : ''}">
              <span>${String(index + 1).padStart(2, '0')}</span><b>${escapeHtml(text.title)}</b><em>${escapeHtml(
                t('kb.read'),
              )}</em>
            </button>`,
          )
          .join('')}
      </nav>`;
    }

    case 'article': {
      const clipId = str(block.props, 'clipId');
      const tables = clipId === null ? null : tablesOf(env, clipId);
      const keys = asStringList(block.props.textKeys);
      const wanted: string[] = keys.length === 0 ? (tables?.texts ?? []).map((item) => item.key) : keys;
      const sections = wanted
        .map((key, index) => {
          const text = tables?.texts.find((item) => item.key === key);
          if (text === undefined) {
            return `<section class="k-art__sec" data-missing="${escapeHtml(key)}"><p class="k-emp">${escapeHtml(
              t('kb.article.missing'),
            )}<code>${escapeHtml(key)}</code></p></section>`;
          }
          // Inline blocks: note / list / table (plan §5.3, issue #79).
          const inline = (text.blocks ?? [])
            .map((entry) => {
              if (entry.kind === 'note') return `<p class="k-art__note">${escapeHtml(entry.text ?? '')}</p>`;
              if (entry.kind === 'list') {
                return `<ul class="k-art__list">${(entry.items ?? [])
                  .map((item) => `<li>${escapeHtml(item)}</li>`)
                  .join('')}</ul>`;
              }
              if (entry.kind === 'table') {
                return `<table class="k-art__table"><tbody>${(entry.rows ?? [])
                  .map((row) => `<tr>${row.map((cell) => `<td>${escapeHtml(cell)}</td>`).join('')}</tr>`)
                  .join('')}</tbody></table>`;
              }
              return '';
            })
            .join('');
          return `<section class="k-art__sec" id="${escapeHtml(anchorId(key))}">
            <h3>${index + 1}. ${escapeHtml(text.title)}</h3>
            <p>${escapeHtml(text.body)}</p>
            ${inline}
          </section>`;
        })
        .join('');
      return `<article class="k-art" data-block="${escapeHtml(block.id)}">${
        sections || `<p class="k-emp">${escapeHtml(t('kb.article.empty'))}</p>`
      }</article>`;
    }

    case 'media-figure': {
      const clipId = str(block.props, 'clipId');
      const imageId = str(block.props, 'imageId');
      const captionKey = str(block.props, 'captionKey');
      const image =
        clipId === null || imageId === null ? undefined : tablesOf(env, clipId).images.find((item) => item.id === imageId);
      const caption = t(captionKey) || t(image?.captionKey) || imageId || '';
      if (image === undefined) {
        return `<figure class="k-dfig" data-block="${escapeHtml(block.id)}">
          <div class="k-ph">${escapeHtml(t('kb.media.missing'))}</div>
          <figcaption>${escapeHtml(caption)}</figcaption>
        </figure>`;
      }
      return `<div data-block="${escapeHtml(block.id)}">${guardedImage(image, caption)}</div>`;
    }

    case 'gallery': {
      const clipId = str(block.props, 'clipId');
      const ids = asStringList(block.props.imageIds);
      const tables = clipId === null ? null : tablesOf(env, clipId);
      const images = (tables?.images ?? []).filter((item) => ids.length === 0 || ids.includes(item.id));
      if (images.length === 0) {
        return `<section class="k-panel k-sd k-pad" data-block="${escapeHtml(block.id)}">
          <div class="k-ph2">${escapeHtml(t('kb.media.title'))}</div>
          <p class="k-emp">${escapeHtml(t('kb.media.missing'))}</p>
        </section>`;
      }
      return `<section class="k-panel k-sd k-pad" data-block="${escapeHtml(block.id)}">
        <div class="k-ph2">${escapeHtml(t('kb.media.title'))}</div>
        <div class="k-gal">
          ${images
            .map(
              (image) => `<figure>
                <img data-media-guard src="${escapeHtml(image.src)}" alt="${escapeHtml(
                  t(image.captionKey) || image.id,
                )}" loading="lazy" />
                <div class="k-ph" data-media-fallback hidden>${escapeHtml(t('kb.media.missing'))}</div>
                <figcaption>${escapeHtml(t(image.captionKey) || image.id)}</figcaption>
              </figure>`,
            )
            .join('')}
        </div>
      </section>`;
    }

    case 'video': {
      const clipId = str(block.props, 'clipId');
      const videoId = str(block.props, 'videoId');
      const posterId = str(block.props, 'posterImageId');
      const tables = clipId === null ? null : tablesOf(env, clipId);
      const video = (tables?.videos ?? []).find((item) => item.id === videoId);
      if (video === undefined) {
        return `<section class="k-panel k-sd" data-block="${escapeHtml(block.id)}" style="padding:var(--sp-20)">
          <div class="k-ph2">${escapeHtml(t('kb.video.title'))}</div>
          <p class="k-emp">${escapeHtml(t('kb.video.missing'))}</p>
        </section>`;
      }
      const poster = (tables?.images ?? []).find((item) => item.id === (posterId ?? video.posterImageId));
      const mime = video.src.endsWith('.webm') ? 'video/webm' : 'video/mp4';
      // Self-drawn controls (plan §5.3): play / seek / mute / fullscreen, no native chrome.
      return `<section class="k-panel k-sd k-pad" data-block="${escapeHtml(block.id)}">
        <div class="k-ph2">${escapeHtml(t('kb.video.title'))}</div>
        <figure class="k-vid" data-video-guard>
          <video data-media-guard preload="metadata" playsinline${
            poster === undefined ? '' : ` poster="${escapeHtml(poster.src)}"`
          }><source src="${escapeHtml(video.src)}" type="${mime}" /></video>
          <div class="k-ph k-ph--m" data-media-fallback hidden>${escapeHtml(t('kb.video.missing'))}</div>
          <div class="k-vctr">
            <button type="button" class="btn btn--ghost btn--sm" data-video-play aria-label="${escapeHtml(
              t('kb.video.play'),
            )}">${escapeHtml(t('kb.video.play'))}</button>
            <input class="k-vctr__seek" type="range" min="0" max="1000" value="0" step="1" data-video-seek aria-label="${escapeHtml(
              t('kb.video.seek'),
            )}" />
            <span class="num" data-video-time>0:00</span>
            <button type="button" class="btn btn--ghost btn--sm" data-video-mute aria-label="${escapeHtml(
              t('kb.video.mute'),
            )}">${escapeHtml(t('kb.video.mute'))}</button>
            <button type="button" class="btn btn--ghost btn--sm" data-video-full aria-label="${escapeHtml(
              t('kb.video.full'),
            )}">${escapeHtml(t('kb.video.full'))}</button>
            <span class="tag tag--warn" data-media-note hidden>${escapeHtml(t('kb.video.unavailable'))}</span>
          </div>
          <figcaption class="k-kv2">${escapeHtml(t('kb.video.caption'))}</figcaption>
        </figure>
      </section>`;
    }

    default:
      return placeholder(block);
  }
}

/**
 * True when the block's `when` clause matches the environment. All three keys are honoured
 * (issue #72): `status`, `minWidth` and `providerIn`.
 */
export function blockVisible(block: BlockModel, env: RenderEnv): boolean {
  const when = block.when;
  if (when === undefined) return true;
  if (Array.isArray(when.status) && !when.status.includes(env.status)) return false;
  if (typeof when.minWidth === 'number') {
    const width = env.viewportWidth ?? (typeof window === 'undefined' ? 1920 : window.innerWidth);
    if (width < when.minWidth) return false;
  }
  if (Array.isArray(when.providerIn)) {
    const provider = env.provider ?? 'none';
    if (!when.providerIn.includes(provider)) return false;
  }
  return true;
}

/** Render a page's blocks in declaration order, wrapped per region when the layout is stage. */
export function renderBlocks(page: PageModel, env: RenderEnv): string {
  const rendered = page.blocks.filter((block) => blockVisible(block, env));

  if (page.layout !== 'stage') {
    return rendered.map((block) => renderBlock(block, env)).join('');
  }

  const byRegion = new Map<string, string[]>();
  for (const block of rendered) {
    const region = block.region ?? 'center';
    const bucket = byRegion.get(region) ?? [];
    bucket.push(renderBlock(block, env));
    byRegion.set(region, bucket);
  }

  return [...byRegion.entries()]
    .map(([region, html]) => `<div class="fw-region" data-region="${escapeHtml(region)}">${html.join('')}</div>`)
    .join('');
}
