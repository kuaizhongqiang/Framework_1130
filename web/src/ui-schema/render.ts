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
  /** Current step text, resolved from the content table by the page. */
  currentTitle?: string;
  panel?: { panelId: string; title: string; body: string } | null;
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
  contents: Record<string, { texts?: unknown[]; images?: unknown[] }>;
  failureReason?: string;
  failureMessage?: string;
  /** UI data progress 0..1, shown by progress-steps. */
  progress: number;
  /** Sidecar-derived stats per asset id; filled by the page that loaded the model. */
  assets?: Record<string, AssetStats>;
  /** Training state from the bridge; filled by the training page. */
  training?: TrainingSnapshot;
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
  const t = (key: string | null): string => translate(env.model, key ?? undefined);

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
      const items = list(block.props, 'items');
      return `<ul class="fw-poster__tasks" data-block="${escapeHtml(block.id)}">${items
        .map((item) => `<li><b>${escapeHtml(String(item.index ?? ''))}</b><span>${escapeHtml(t(str(item, 'titleKey')))}</span></li>`)
        .join('')}</ul>`;
    }

    case 'progress-steps': {
      const steps = Array.isArray(block.props.steps)
        ? block.props.steps.filter((step): step is string => typeof step === 'string')
        : ['data', 'ui'];
      const pct = Math.round(Math.max(0, Math.min(1, env.progress)) * 100);
      const known = env.status !== 'failed';
      return `<div class="fw-poster__foot" data-block="${escapeHtml(block.id)}">
        <div class="fw-progress" role="progressbar" aria-valuemin="0" aria-valuemax="100"${
          known ? ` aria-valuenow="${pct}"` : ' data-indeterminate="true"'
        }>
          <i class="fw-progress__bar"${known ? ` style="--progress:${pct}%"` : ''}></i>
        </div>
        <div class="fw-poster__status">
          <span>${escapeHtml(steps.join(' / '))}</span>
          <span class="num">${known ? `${pct}%` : '—'}</span>
        </div>
      </div>`;
    }

    case 'error-panel': {
      if (env.status !== 'failed') return '';
      return `<section class="k-emp2 k-emp2--d" data-block="${escapeHtml(block.id)}">
        <span class="tag tag--danger">Fatal</span>
        <p>${escapeHtml(env.failureMessage ?? '数据未能加载')}</p>
        ${env.failureReason !== undefined ? `<code>${escapeHtml(env.failureReason)}</code>` : ''}
      </section>`;
    }

    case 'card-grid': {
      const items = list(block.props, 'items');
      return `<div class="fw-menu__cards" data-block="${escapeHtml(block.id)}">${items
        .map((item) => {
          const enabled = item.enabled !== false;
          const pageId = str(item, 'pageId');
          return `<button type="button" class="fw-menu__card"${
            pageId !== null && enabled ? ` data-nav="${escapeHtml(pageId)}"` : ''
          }${enabled ? '' : ' disabled aria-disabled="true"'}>
            <b>${escapeHtml(t(str(item, 'titleKey')))}</b>
            <span>${escapeHtml(t(str(item, 'descKey')))}</span>
            ${enabled ? '' : '<span class="tag tag--plain">待落地</span>'}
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
      const ids = Array.isArray(block.props.assetIds)
        ? block.props.assetIds.filter((id): id is string => typeof id === 'string')
        : [];
      const active = typeof block.props.activeId === 'string' ? block.props.activeId : ids[0];
      return `<div class="k-rail" data-block="${escapeHtml(block.id)}">${ids
        .map((id, index) => {
          const short = id.replace(/^model\./, '');
          const state = id === active ? 'run' : 'todo';
          return `<button type="button" class="k-rail__item" data-stage-asset="${escapeHtml(id)}" data-s="${state}">
            <b>${String(index + 1).padStart(2, '0')}</b><span>${escapeHtml(short)}</span><span class="tag tag--plain">GLB</span>
          </button>`;
        })
        .join('')}</div>`;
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
      const panel = env.training?.panel ?? null;
      if (panel === null) {
        return `<section class="k-panel k-qm" data-block="${escapeHtml(block.id)}" style="padding:var(--sp-24)">
          <span class="k-kick">STEP</span>
          <b>${escapeHtml(env.training?.currentTitle ?? '等待内容卡')}</b>
          <p>${escapeHtml(env.training?.currentDisplayId || '尚未收到 step.enter')}</p>
        </section>`;
      }
      return `<section class="k-panel k-qm" data-block="${escapeHtml(block.id)}" style="padding:var(--sp-24)">
        <span class="k-kick">PANEL</span>
        <b>${escapeHtml(panel.title)}</b>
        <p>${escapeHtml(panel.body)}</p>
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
      return `<div class="k-panel k-sub" data-block="${escapeHtml(block.id)}" style="padding:0 var(--sp-24)">
        <span>${escapeHtml(training?.currentDisplayId || '尚未收到 step.enter')}</span>
      </div>`;
    }

    default:
      return placeholder(block);
  }
}

/** True when the block's `when` clause matches the current environment. */
export function blockVisible(block: BlockModel, env: RenderEnv): boolean {
  const when = block.when;
  if (when === undefined) return true;
  if (Array.isArray(when.status) && !when.status.includes(env.status)) return false;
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
