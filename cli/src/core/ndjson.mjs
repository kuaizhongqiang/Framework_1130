// NDJSON helpers: one JSON value per line, cursor carried in the X-Cursor header.
// A truncated body loses only its last (partial) line, never the whole page.

export function encodeNdjson(values) {
  if (!values || values.length === 0) return '';
  let out = '';
  for (const value of values) out += JSON.stringify(value) + '\n';
  return out;
}

export function decodeNdjson(text) {
  const values = [];
  for (const raw of String(text ?? '').split('\n')) {
    const line = raw.trim();
    if (!line) continue;
    try {
      values.push(JSON.parse(line));
    } catch {
      // partial trailing line: drop it instead of failing the whole page
    }
  }
  return values;
}
