// Stage provider contract (plan §5.1.6). One page owns one provider; the shell owns the
// host element and the Unity canvas.
export interface StageAsset {
  /** White-model GLB, site-relative (`models/<slug>.glb`). */
  glb: string;
  /** Sidecar JSON, site-relative (`models/<slug>.json`). */
  sidecar: string;
}

export interface StageLoadResult {
  ok: boolean;
  /** Materials actually textured from the sidecar (0 means names did not match). */
  applied?: number;
  /** Human-readable note for the page (degraded white model, missing texture, ...). */
  message?: string;
}

export interface StageHandle {
  load(asset: StageAsset): Promise<StageLoadResult>;
  setView(view: 'fit' | 'wire' | 'reset'): void;
  dispose(): void;
}

export interface StageOptions {
  /** Equirectangular IBL path, site-relative; skipped when absent. */
  environmentUrl?: string;
  /** Called once after the first frame so the page can time `model:first-frame`. */
  onFirstFrame?: () => void;
}
