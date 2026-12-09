// Pure-function checks for the sidecar attach rules (plan §5.1.5). No DOM, no WebGL:
// three materials are plain objects until they are rendered.
import { MeshStandardMaterial, DoubleSide, SRGBColorSpace, Texture } from 'three';
import { describe, expect, it } from 'vitest';
import { applyFactors, applyOrm } from './sidecar';

function material(): MeshStandardMaterial {
  return new MeshStandardMaterial();
}

describe('applyFactors', () => {
  it('writes base colour, metalness and roughness from the sidecar', () => {
    const target = material();
    applyFactors(target, {
      name: 'M',
      factors: { baseColorFactor: [0.5, 0.25, 0.125, 1], metallicFactor: 0, roughnessFactor: 0.86 },
    });
    expect(target.color.r).toBeCloseTo(0.5, 3);
    expect(target.color.g).toBeCloseTo(0.25, 3);
    expect(target.metalness).toBe(0);
    expect(target.roughness).toBeCloseTo(0.86, 3);
  });

  it('mirrors doubleSided and BLEND', () => {
    const target = material();
    applyFactors(target, { name: 'M', doubleSided: true, alphaMode: 'BLEND' });
    expect(target.side).toBe(DoubleSide);
    expect(target.transparent).toBe(true);
  });

  it('keeps OPAQUE materials non-transparent', () => {
    const target = material();
    applyFactors(target, { name: 'M', alphaMode: 'OPAQUE' });
    expect(target.transparent).toBe(false);
  });
});

describe('applyOrm', () => {
  it('attaches one texture to three slots, channel 0, and lets the map win', () => {
    const target = material();
    const texture = new Texture();
    texture.colorSpace = SRGBColorSpace; // should stay as-is (linear data map)

    applyOrm(target, texture);

    expect(target.aoMap).toBe(texture);
    expect(target.roughnessMap).toBe(texture);
    expect(target.metalnessMap).toBe(texture);
    expect(texture.channel).toBe(0);
    expect(target.aoMapIntensity).toBe(1);
    expect(target.roughness).toBe(1);
    expect(target.metalness).toBe(1);
  });
});
