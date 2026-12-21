// 3D circuit WebGL probe page glue (K6/T9).
// Loads the published `circuit3d` Unity build through the shared loader (build-info.json +
// four artifacts with ?v=<buildStamp>). Unity's jslib (Assets/Plugins/Circuit3DProbe.jslib)
// exposes window.__circuit3dProbe with snapshot() / operate(id, opKind) / step(seconds) and
// bundleProbe (AA/AB load probe status used by ?probe=bundle).
import { CIRCUIT3D_KEY } from '../data/base';
import { loadUnity, UnityLoadError, type LoadedUnity } from './loader';

export interface Circuit3dProbeHandle {
  ready: boolean;
  bundleProbe: string | null;
  snapshotJson(): string | null;
  snapshot(): unknown;
  operate(id: number, opKind: string): void;
  step(seconds: number): void;
}

export interface Circuit3dProbePage {
  loaded: boolean;
  error: string | null;
  buildStamp: string;
  probe: () => Circuit3dProbeHandle | null;
  waitForProbe: (timeoutMs?: number) => Promise<Circuit3dProbeHandle>;
  bundle: () => string | null;
  waitForBundle: (timeoutMs?: number) => Promise<string>;
}

declare global {
  interface Window {
    __circuit3dProbe?: Circuit3dProbeHandle;
    __circuit3dPage?: Circuit3dProbePage;
  }
}

const sleep = (ms: number) => new Promise<void>((resolve) => setTimeout(resolve, ms));

export function getCircuit3dProbe(): Circuit3dProbeHandle | null {
  return window.__circuit3dProbe ?? null;
}

/** Resolve once Unity's jslib probe has published a snapshot (`ready === true`). */
export async function waitForCircuit3dProbe(timeoutMs = 120_000, pollMs = 100): Promise<Circuit3dProbeHandle> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const probe = getCircuit3dProbe();
    if (probe && probe.ready === true) return probe;
    await sleep(pollMs);
  }
  throw new Error(`__circuit3dProbe not ready within ${timeoutMs}ms`);
}

/** Resolve once the AA/AB bundle probe reported a status (`ok:AA`, `ok:AB` or `fail:...`). */
export async function waitForCircuit3dBundle(timeoutMs = 60_000, pollMs = 100): Promise<string> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const status = getCircuit3dProbe()?.bundleProbe;
    if (typeof status === 'string' && status.length > 0) return status;
    await sleep(pollMs);
  }
  throw new Error(`circuit3d bundle probe did not report within ${timeoutMs}ms`);
}

/** Load the circuit3d build and expose the page-level handle used by acceptance checks. */
export async function startCircuit3dProbe(canvas: HTMLCanvasElement, timeoutMs = 180_000): Promise<LoadedUnity> {
  const page: Circuit3dProbePage = {
    loaded: false,
    error: null,
    buildStamp: '',
    probe: getCircuit3dProbe,
    waitForProbe: (waitMs?: number) => waitForCircuit3dProbe(waitMs),
    bundle: () => getCircuit3dProbe()?.bundleProbe ?? null,
    waitForBundle: (waitMs?: number) => waitForCircuit3dBundle(waitMs),
  };
  window.__circuit3dPage = page;
  try {
    const loaded = await loadUnity({ canvas, key: CIRCUIT3D_KEY, timeoutMs });
    page.loaded = true;
    page.buildStamp = loaded.buildStamp;
    return loaded;
  } catch (error) {
    page.error = error instanceof UnityLoadError ? `${error.kind}: ${error.message}` : String(error);
    throw error;
  }
}
