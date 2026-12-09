// 后挂贴图：GLB 是白模，贴图按材质名登记在 sidecar 里，运行期挂回 three 的材质槽。
// 口径照抄参考工程（plan F-15 / §5.1.5）：
//   - 只按材质名匹配，改名即断链（降级白模 + 告警）；
//   - baseColor sRGB，normal / orm 线性；
//   - orm 一张挂三槽（aoMap←R / roughnessMap←G / metalnessMap←B），channel=0，有图则 roughness=metalness=1。
import {
  Mesh,
  MeshStandardMaterial,
  SRGBColorSpace,
  TextureLoader,
  type Object3D,
  type Texture,
} from 'three';

export interface SidecarMaterial {
  readonly name: string;
  readonly baseColor?: string | null;
  readonly normal?: string | null;
  readonly orm?: string | null;
  readonly emissive?: string | null;
  readonly factors?: {
    readonly baseColorFactor?: readonly number[];
    readonly metallicFactor?: number;
    readonly roughnessFactor?: number;
  };
  readonly alphaMode?: string;
  readonly doubleSided?: boolean;
}

export interface ModelSidecar {
  readonly version?: number;
  readonly materials?: readonly SidecarMaterial[];
}

type ColorSpace = 'srgb' | 'linear';

const textureCache = new Map<string, Promise<Texture | null>>();

function textureOf(url: string, colorSpace: ColorSpace): Promise<Texture | null> {
  const cacheKey = `${colorSpace}:${url}`;
  const cached = textureCache.get(cacheKey);
  if (cached !== undefined) return cached;

  const loader = new TextureLoader();
  const pending = new Promise<Texture | null>((resolve) => {
    loader.load(
      url,
      (texture) => {
        texture.flipY = false; // glTF UV 约定
        if (colorSpace === 'srgb') texture.colorSpace = SRGBColorSpace;
        // 图片 onload 之后仍可能只是「已下载」；显式 decode 一次，避免首帧先出占位色。
        const image = texture.image as { decode?: () => Promise<void> } | null;
        if (image !== null && typeof image.decode === 'function') {
          image.decode().then(
            () => resolve(texture),
            () => resolve(texture),
          );
          return;
        }
        resolve(texture);
      },
      undefined,
      () => {
        console.warn(`[sidecar] 贴图加载失败，保留白模：${url}`);
        textureCache.delete(cacheKey); // 允许下次重试
        resolve(null);
      },
    );
  });
  textureCache.set(cacheKey, pending);
  return pending;
}

function materialList(mesh: Mesh): MeshStandardMaterial[] {
  const value = mesh.material;
  const list = Array.isArray(value) ? value : [value];
  return list.filter((item): item is MeshStandardMaterial => item instanceof MeshStandardMaterial);
}

/** 系数与表面属性（纯函数部分，可单测；不碰网络）。 */
export function applyFactors(material: MeshStandardMaterial, entry: SidecarMaterial): void {
  const factors = entry.factors;
  if (factors?.baseColorFactor !== undefined && factors.baseColorFactor.length >= 3) {
    const [r, g, b, a] = factors.baseColorFactor;
    material.color.setRGB(r ?? 1, g ?? 1, b ?? 1);
    material.opacity = a ?? 1;
  }
  if (typeof factors?.metallicFactor === 'number') material.metalness = factors.metallicFactor;
  if (typeof factors?.roughnessFactor === 'number') material.roughness = factors.roughnessFactor;
  if (entry.doubleSided === true) material.side = 2; // DoubleSide
  material.transparent = entry.alphaMode === 'BLEND';
  material.needsUpdate = true;
}

/** ORM 三槽挂法（纯函数部分，可单测）。 */
export function applyOrm(material: MeshStandardMaterial, texture: Texture): void {
  material.aoMap = texture;
  material.roughnessMap = texture;
  material.metalnessMap = texture;
  texture.channel = 0; // three 的 aoMap 默认找 uv1，不归零会静默全黑
  material.aoMapIntensity = 1;
  material.roughness = 1; // 有图以图为准，再乘 factor 会二次压暗
  material.metalness = 1;
  material.needsUpdate = true;
}

/**
 * 把 sidecar 的贴图与系数挂到已加载的模型上。
 * @returns 实际挂上的材质数（0 = 材质名没匹配上，调用方应提示「材质名未匹配」）
 */
export async function applySidecar(
  root: Object3D,
  sidecar: ModelSidecar,
  baseUrl: string,
): Promise<{ applied: number; textures: number }> {
  const materials = sidecar.materials ?? [];
  if (materials.length === 0) return { applied: 0, textures: 0 };

  const byName = new Map(materials.map((item) => [item.name, item]));
  const pending: Promise<void>[] = [];
  let applied = 0;
  let textures = 0;

  root.traverse((node) => {
    if (!(node instanceof Mesh)) return;
    for (const material of materialList(node)) {
      const entry = byName.get(material.name);
      if (entry === undefined) continue;
      applied += 1;
      applyFactors(material, entry);

      if (typeof entry.baseColor === 'string') {
        const url = new URL(entry.baseColor, baseUrl).href;
        pending.push(
          textureOf(url, 'srgb').then((texture) => {
            if (texture === null) return;
            material.map = texture;
            material.needsUpdate = true;
            textures += 1;
          }),
        );
      }
      if (typeof entry.normal === 'string') {
        const url = new URL(entry.normal, baseUrl).href;
        pending.push(
          textureOf(url, 'linear').then((texture) => {
            if (texture === null) return;
            material.normalMap = texture;
            material.needsUpdate = true;
            textures += 1;
          }),
        );
      }
      if (typeof entry.orm === 'string') {
        const url = new URL(entry.orm, baseUrl).href;
        pending.push(
          textureOf(url, 'linear').then((texture) => {
            if (texture === null) return;
            applyOrm(material, texture);
            textures += 1;
          }),
        );
      }
      if (typeof entry.emissive === 'string') {
        const url = new URL(entry.emissive, baseUrl).href;
        pending.push(
          textureOf(url, 'srgb').then((texture) => {
            if (texture === null) return;
            material.emissiveMap = texture;
            material.emissive.setRGB(1, 1, 1);
            material.needsUpdate = true;
            textures += 1;
          }),
        );
      }
    }
  });

  await Promise.all(pending);
  return { applied, textures };
}

/** 释放贴图缓存（切页时由 stage 调用；缓存本身按 URL 复用）。 */
export function clearTextureCache(): void {
  textureCache.clear();
}
