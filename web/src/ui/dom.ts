// Tiny DOM helpers shared by views. Delegation is deliberate: views re-render their
// innerHTML on every state change, so per-element listeners would silently die.
import { viewOfPage } from '../app/flow';
import type { ViewContext } from '../views/view';

/**
 * Bind `[data-nav]` clicks through one delegated listener; returns the cleanup.
 * The attribute may carry a page id (`knowledge.list`) or a view id (`menu`); both resolve
 * through viewOfPage so data-driven pages can point at real page ids.
 */
export function bindNav(root: HTMLElement, ctx: ViewContext): () => void {
  return bindAction(root, '[data-nav]', (element) => {
    const target = element.dataset.nav;
    if (target) ctx.navigate(viewOfPage(target));
  });
}

/** Delegated click handler for any selector; safe to call on a non-DOM root (tests). */
export function bindAction(
  root: HTMLElement,
  selector: string,
  handler: (element: HTMLElement) => void,
  options: { capture?: boolean } = {},
): () => void {
  if (typeof root.addEventListener !== 'function') return () => undefined;
  const capture = options.capture === true;

  const listener = (event: Event) => {
    const target = event.target;
    if (!(target instanceof Element)) return;
    const element = target.closest(selector);
    if (element instanceof HTMLElement && root.contains(element)) handler(element);
  };

  root.addEventListener('click', listener, capture);
  return () => root.removeEventListener('click', listener, capture);
}
