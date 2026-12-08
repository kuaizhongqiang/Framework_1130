// Tiny DOM helpers shared by views. Delegation is deliberate: views re-render their
// innerHTML on every state change, so per-element listeners would silently die.
import type { ViewContext, ViewId } from '../views/view';

/** Bind `[data-nav="<viewId>"]` clicks through one delegated listener; returns the cleanup. */
export function bindNav(root: HTMLElement, ctx: ViewContext): () => void {
  return bindAction(root, '[data-nav]', (element) => {
    const target = element.dataset.nav as ViewId | undefined;
    if (target) ctx.navigate(target);
  });
}

/** Delegated click handler for any selector; safe to call on a non-DOM root (tests). */
export function bindAction(
  root: HTMLElement,
  selector: string,
  handler: (element: HTMLElement) => void,
): () => void {
  if (typeof root.addEventListener !== 'function') return () => undefined;

  const listener = (event: Event) => {
    const target = event.target;
    if (!(target instanceof Element)) return;
    const element = target.closest(selector);
    if (element instanceof HTMLElement && root.contains(element)) handler(element);
  };

  root.addEventListener('click', listener);
  return () => root.removeEventListener('click', listener);
}
