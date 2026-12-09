// three.js stage: white-model GLB + sidecar textures. Parameters mirror the reference
// implementation (plan F-17 / F-18 / F-20) so the two projects look the same.
import {
  ACESFilmicToneMapping,
  Box3,
  DirectionalLight,
  Group,
  HemisphereLight,
  Mesh,
  PerspectiveCamera,
  PMREMGenerator,
  Scene,
  Sphere,
  SRGBColorSpace,
  Vector3,
  WebGLRenderer,
  type Material,
  type Object3D,
  type Texture,
} from 'three';
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js';
import { GLTFLoader } from 'three/examples/jsm/loaders/GLTFLoader.js';
import { RGBELoader } from 'three/examples/jsm/loaders/RGBELoader.js';
import { applySidecar, clearTextureCache, type ModelSidecar } from './sidecar';
import type { StageAsset, StageHandle, StageLoadResult, StageOptions } from './types';

const FRAME_DISTANCE_FACTOR = 2.4;
const ENVIRONMENT_INTENSITY = 1.4;
const CAMERA_DIR = new Vector3(0.55, 0.42, 0.75).normalize();

const TEXTURE_SLOTS = [
  'map',
  'normalMap',
  'aoMap',
  'roughnessMap',
  'metalnessMap',
  'emissiveMap',
] as const;

/** Free GPU resources of a subtree. Textures are collected first so shared ones die once. */
function disposeObject(root: Object3D): void {
  const textures = new Set<Texture>();
  root.traverse((node) => {
    if (!(node instanceof Mesh)) return;
    node.geometry.dispose();
    const materials: Material[] = Array.isArray(node.material) ? node.material : [node.material];
    for (const material of materials) {
      for (const slot of TEXTURE_SLOTS) {
        const texture = (material as unknown as Record<string, Texture | null>)[slot];
        if (texture instanceof Object) textures.add(texture);
      }
      material.dispose();
    }
  });
  for (const texture of textures) texture.dispose();
}

export function createThreeStage(host: HTMLElement, options: StageOptions = {}): StageHandle {
  const renderer = new WebGLRenderer({ antialias: true, alpha: true, powerPreference: 'high-performance' });
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2));
  renderer.outputColorSpace = SRGBColorSpace;
  renderer.toneMapping = ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1;
  renderer.setClearAlpha(0);
  renderer.domElement.style.width = '100%';
  renderer.domElement.style.height = '100%';
  renderer.domElement.style.display = 'block';
  host.append(renderer.domElement);

  const scene = new Scene();
  scene.background = null; // 底色交给 CSS 令牌
  const camera = new PerspectiveCamera(38, 1, 0.01, 100);
  const pivot = new Group();
  scene.add(pivot);

  // 补光：半球 + 一主一补；不开 shadowMap（AO 在 ORM 的 R 通道）
  scene.add(new HemisphereLight(0x9fb4c8, 0x101216, 0.5));
  const key = new DirectionalLight(0xffffff, 2.2);
  key.position.set(1.6, 2.4, 1.8);
  scene.add(key);
  const fill = new DirectionalLight(0xdfe7ff, 0.6);
  fill.position.set(-2, 1.2, -1.4);
  scene.add(fill);

  const controls = new OrbitControls(camera, renderer.domElement);
  controls.enableDamping = true;
  controls.dampingFactor = 0.08;
  const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true;
  controls.autoRotate = !reducedMotion;
  controls.autoRotateSpeed = 0.6;
  controls.addEventListener('change', () => {
    dirty = true;
  });

  let dirty = true;
  let frameId = 0;
  let disposed = false;
  let loadToken = 0;
  let envTexture: Texture | null = null;
  let pmrem: PMREMGenerator | null = null;
  let firstFrame = true;

  const baseUrl = new URL('.', document.baseURI).href;
  const loader = new GLTFLoader();

  function resize(): void {
    const width = host.clientWidth || 1;
    const height = host.clientHeight || 1;
    renderer.setSize(width, height, false);
    camera.aspect = width / height;
    camera.updateProjectionMatrix();
    dirty = true;
  }

  function frame(object: Object3D): void {
    const box = new Box3().setFromObject(object);
    const sphere = box.getBoundingSphere(new Sphere());
    object.position.sub(sphere.center); // 包围球心归原点
    const radius = Math.max(sphere.radius, 0.001);
    const vFov = (camera.fov * Math.PI) / 180;
    const hFov = 2 * Math.atan(Math.tan(vFov / 2) * camera.aspect);
    // Reference divides by 2 as well: omitting it doubles the distance and halves the model.
    const distance = Math.max(radius / Math.tan(vFov / 2), radius / Math.tan(hFov / 2)) * (FRAME_DISTANCE_FACTOR / 2);

    camera.position.copy(CAMERA_DIR).multiplyScalar(distance);
    camera.near = distance / 1000;
    camera.far = distance * 10;
    camera.updateProjectionMatrix();
    controls.target.set(0, 0, 0);
    controls.minDistance = radius * 0.35;
    controls.maxDistance = distance * 4;
    controls.update();
    dirty = true;
  }

  function tick(): void {
    if (disposed) return;
    frameId = window.requestAnimationFrame(tick);
    controls.update();
    if (!dirty && !controls.autoRotate) return;
    dirty = false;
    renderer.render(scene, camera);
    if (firstFrame) {
      firstFrame = false;
      options.onFirstFrame?.();
    }
  }

  async function loadEnvironment(): Promise<void> {
    if (options.environmentUrl === undefined) return;
    const url = new URL(options.environmentUrl, baseUrl).href;
    try {
      const equirect = await new RGBELoader().loadAsync(url);
      pmrem = new PMREMGenerator(renderer);
      const target = pmrem.fromEquirectangular(equirect);
      envTexture = target.texture;
      scene.environment = envTexture;
      scene.environmentIntensity = ENVIRONMENT_INTENSITY;
      equirect.dispose();
      dirty = true;
    } catch (error) {
      console.warn(`[stage] 环境图加载失败，退回纯灯光：${String(error)}`);
    }
  }

  const onContextLost = (event: Event): void => {
    event.preventDefault();
    console.warn('[stage] webglcontextlost');
  };
  const onContextRestored = (): void => {
    dirty = true;
  };
  renderer.domElement.addEventListener('webglcontextlost', onContextLost);
  renderer.domElement.addEventListener('webglcontextrestored', onContextRestored);

  const observer = new ResizeObserver(() => resize());
  observer.observe(host);
  resize();
  void loadEnvironment();
  tick();

  return {
    async load(asset: StageAsset): Promise<StageLoadResult> {
      const token = ++loadToken;
      const glbUrl = new URL(asset.glb, baseUrl).href;
      const sidecarUrl = new URL(asset.sidecar, baseUrl).href;

      let sidecar: ModelSidecar | null = null;
      let message: string | undefined;
      try {
        const response = await fetch(sidecarUrl);
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        sidecar = (await response.json()) as ModelSidecar;
      } catch (error) {
        message = `后挂贴图未应用（${error instanceof Error ? error.message : String(error)}）`;
      }

      let gltf;
      try {
        gltf = await loader.loadAsync(glbUrl);
      } catch (error) {
        return { ok: false, message: `模型加载失败：${error instanceof Error ? error.message : String(error)}` };
      }
      if (token !== loadToken || disposed) {
        disposeObject(gltf.scene);
        return { ok: false, message: '已取消' };
      }

      let applied = 0;
      if (sidecar !== null) {
        const result = await applySidecar(gltf.scene, sidecar, baseUrl);
        applied = result.applied;
        if (applied === 0) message = '材质名未匹配（显示白模）';
      }
      if (token !== loadToken || disposed) {
        disposeObject(gltf.scene);
        return { ok: false, message: '已取消' };
      }

      for (const child of [...pivot.children]) {
        pivot.remove(child);
        disposeObject(child);
      }
      pivot.add(gltf.scene);
      frame(gltf.scene);
      return { ok: true, applied, ...(message !== undefined ? { message } : {}) };
    },

    setView(view: 'fit' | 'wire' | 'reset'): void {
      const model = pivot.children[0];
      if (model === undefined) return;
      if (view === 'wire') {
        model.traverse((node) => {
          if (!(node instanceof Mesh)) return;
          const materials: Material[] = Array.isArray(node.material) ? node.material : [node.material];
          for (const material of materials) {
            const meshMaterial = material as unknown as { wireframe?: boolean };
            meshMaterial.wireframe = meshMaterial.wireframe !== true;
          }
        });
        dirty = true;
        return;
      }
      frame(model);
    },

    dispose(): void {
      disposed = true;
      window.cancelAnimationFrame(frameId);
      observer.disconnect();
      renderer.domElement.removeEventListener('webglcontextlost', onContextLost);
      renderer.domElement.removeEventListener('webglcontextrestored', onContextRestored);
      controls.dispose();
      for (const child of [...pivot.children]) {
        pivot.remove(child);
        disposeObject(child);
      }
      scene.environment = null;
      envTexture?.dispose();
      envTexture = null;
      pmrem?.dispose();
      pmrem = null;
      scene.clear();
      clearTextureCache();
      renderer.dispose();
      renderer.forceContextLoss();
      renderer.domElement.remove();
    },
  };
}
