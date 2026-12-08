// Stable command ids (issue #53): a retried `step.next` must carry the *same* id, otherwise
// the bridge cannot tell "retry after timeout" from "a second, real step". The id is a pure
// function of (tool, args), so even a reload produces the same id for the same action.

function stableStringify(value: unknown): string {
  if (value === null || typeof value !== 'object') return JSON.stringify(value) ?? 'null';
  if (Array.isArray(value)) return `[${value.map(stableStringify).join(',')}]`;
  const entries = Object.entries(value as Record<string, unknown>).sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
  return `{${entries.map(([key, item]) => `${JSON.stringify(key)}:${stableStringify(item)}`).join(',')}}`;
}

/** Deterministic FNV-1a style hash; no crypto dependency, stable across reloads. */
export function commandIdFor(type: string, args: unknown): string {
  const text = `${type}|${stableStringify(args)}`;
  let hash = 0x811c9dc5;
  for (let index = 0; index < text.length; index += 1) {
    hash ^= text.charCodeAt(index);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  return `a-${hash.toString(36)}`;
}
