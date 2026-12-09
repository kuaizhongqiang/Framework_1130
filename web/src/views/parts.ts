// Shared view furniture: header, three-state panel, skeletons. Vocabulary comes from
// ui-mockups (k-* / panel / btn / tag / sk) so pages look like the reviewed mockups.
import { failureCode, type SessionState } from '../stores/state';

export function escapeHtml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

export function pageHeader(
  title: string,
  sub = '',
  chips: string[] = [],
  back: 'home' | 'menu' | 'welcome' = 'home',
  backLabel = '返回主菜单',
): string {
  return `
    <header class="k-hdr">
      <button type="button" class="btn btn--ghost btn--sm" data-nav="${back}">${escapeHtml(backLabel)}</button>
      <div><strong>${escapeHtml(title)}</strong>${sub ? `<span class="k-kv2">${escapeHtml(sub)}</span>` : ''}</div>
      <div>${chips.map((chip) => `<span class="tag tag--plain">${escapeHtml(chip)}</span>`).join('')}</div>
    </header>
  `;
}

/** Skeleton rows used while the data layer is still loading (no invented numbers). */
export function skeletons(count: number, width = 70, height = 14): string {
  return Array.from({ length: count }, () => `<i class="sk" style="--w:${width};--h:${height}"></i>`).join('');
}

/** Loading / empty / failure rendering shared by all content pages. */
export function statePanel(state: SessionState, emptyText: string, loadingRows = 3): string | null {
  if (state.status === 'failed') {
    const code = state.reason ? failureCode(state.reason) : '';
    return `
      <section class="k-emp2 k-emp2--d">
        <span class="tag tag--danger">数据失败</span>
        <p>${escapeHtml(state.message ?? '数据未能加载')}</p>
        ${code ? `<code>${code}</code>` : ''}
        <button type="button" class="btn btn--ghost btn--sm" data-nav="boot">重试</button>
      </section>
    `;
  }
  if (state.status === 'loading' || state.status === 'boot') {
    return `<section class="k-emp2">${skeletons(loadingRows)}</section>`;
  }
  return `<section class="k-emp2"><span class="tag tag--plain">空</span><p>${escapeHtml(emptyText)}</p></section>`;
}

/** True when a page has real data to render. Data layer lands in G2; until then pages are honest. */
export function hasData(state: SessionState): boolean {
  return state.status === 'ready';
}
