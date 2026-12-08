// The one per-turn runtime context line. Kept tiny and deterministic: no timestamps,
// no state values (design/assistant.md §6 I5 + decision "state is fetched by the agent").
export const CONTEXT_PREFIX = '[context]';

export function contextMessage({ view, bridge } = {}) {
  const page = typeof view === 'string' && view ? view : typeof view?.id === 'string' ? view.id : 'unknown';
  return `${CONTEXT_PREFIX} view=${page} bridge=${bridge === true ? 'on' : 'off'}`;
}
