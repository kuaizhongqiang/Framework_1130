// Minimal GLB reader (header + JSON chunk). Pure and dependency-free so build-time gates
// and vitest can share it without pulling three.js.
const GLB_MAGIC = 0x46546c67;
const CHUNK_JSON = 0x4e4f534a;

/**
 * @param {Buffer} buffer
 * @returns {{version:number, json:Record<string, unknown>, bytes:number}}
 */
export function parseGlb(buffer) {
  if (buffer.length < 20) throw new Error('too short');
  if (buffer.readUInt32LE(0) !== GLB_MAGIC) throw new Error('bad magic');
  const version = buffer.readUInt32LE(4);
  const total = buffer.readUInt32LE(8);
  if (version !== 2) throw new Error(`unsupported version ${version}`);
  if (total !== buffer.length) throw new Error(`length mismatch ${total} != ${buffer.length}`);

  let offset = 12;
  while (offset + 8 <= buffer.length) {
    const length = buffer.readUInt32LE(offset);
    const type = buffer.readUInt32LE(offset + 4);
    const start = offset + 8;
    if (type === CHUNK_JSON) {
      return { version, json: JSON.parse(buffer.subarray(start, start + length).toString('utf8')), bytes: buffer.length };
    }
    offset = start + length;
  }
  throw new Error('no JSON chunk');
}

/** Material names in declaration order (sidecar 的映射键就是这个顺序无关的名字集合). */
export function materialNames(json) {
  return Array.isArray(json.materials) ? json.materials.map((material) => String(material.name ?? '')) : [];
}
