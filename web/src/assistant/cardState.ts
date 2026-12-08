// Tool-card label composition (issue #41): `image.taken` and `tool.result` arrive as two
// separate SSE frames and may be ordered either way, so the label is always rebuilt from
// the settled code plus the captured metadata instead of being written twice.
export interface ImageMeta {
  width: number;
  height: number;
  bytes: number;
}

export function composeCardState(code: string, meta?: ImageMeta): string {
  if (!meta) return code;
  const kb = meta.bytes > 0 ? ` / ${Math.round(meta.bytes / 1024)} KB` : '';
  return `${code} · 已截图 ${meta.width}×${meta.height}${kb}`;
}
