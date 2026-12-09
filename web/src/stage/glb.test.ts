// GLB parser tests (issue #78). `tools/model/glb.mjs` is the single implementation used by
// the build gate; exercising it here keeps it from rotting as dead code.
import { describe, expect, it } from 'vitest';
// @ts-expect-error -- plain ESM under tools/, no type declarations
import { materialNames, parseGlb } from '../../../tools/model/glb.mjs';

const MAGIC = 0x46546c67;
const JSON_CHUNK = 0x4e4f534a;

/** Build a minimal valid GLB: header + JSON chunk + empty BIN chunk. */
function buildGlb(json: Record<string, unknown>): Buffer {
  const body = Buffer.from(JSON.stringify(json), 'utf8');
  const padded = Buffer.concat([body, Buffer.alloc((4 - (body.length % 4)) % 4, 0x20)]);
  const header = Buffer.alloc(12);
  header.writeUInt32LE(MAGIC, 0);
  header.writeUInt32LE(2, 4);
  header.writeUInt32LE(12 + 8 + padded.length, 8);
  const chunk = Buffer.alloc(8);
  chunk.writeUInt32LE(padded.length, 0);
  chunk.writeUInt32LE(JSON_CHUNK, 4);
  return Buffer.concat([header, chunk, padded]);
}

describe('parseGlb', () => {
  it('reads the JSON chunk and returns material names in order', () => {
    const buffer = buildGlb({ asset: { version: '2.0' }, materials: [{ name: 'ZZLS_XSZ_FZ' }, { name: 'Body' }] });
    const parsed = parseGlb(buffer);
    expect(parsed.version).toBe(2);
    expect(parsed.bytes).toBe(buffer.length);
    expect(materialNames(parsed.json)).toEqual(['ZZLS_XSZ_FZ', 'Body']);
  });

  it('rejects a truncated buffer', () => {
    const buffer = buildGlb({ asset: { version: '2.0' } }).subarray(0, 16);
    expect(() => parseGlb(buffer)).toThrow();
  });

  it('rejects a wrong magic', () => {
    const buffer = buildGlb({ asset: { version: '2.0' } });
    buffer.writeUInt32LE(0x12345678, 0);
    expect(() => parseGlb(buffer)).toThrow(/magic/);
  });
});
