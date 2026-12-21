// Unity WebGL loader. Absent product is a normal state (absent), never a red screen:
// build-info 404 -> absent, slow init -> timeout, factory missing -> error.
import { UNITY_DIR, resolveUrl, siteBase, unityDirOf, unityStreamingRootOf } from '../data/base';
import { BUILD_INFO_FILE, parseBuildInfo, type BuildInfo } from './buildInfo';

export type UnityLoadFailure = 'absent' | 'timeout' | 'error';

export class UnityLoadError extends Error {
  readonly kind: UnityLoadFailure;

  constructor(kind: UnityLoadFailure, message: string) {
    super(message);
    this.name = 'UnityLoadError';
    this.kind = kind;
  }
}

export interface UnityInstance {
  SendMessage(objectName: string, methodName: string, value?: string): void;
  Quit?: () => void;
}

export interface LoadOptions {
  canvas: HTMLCanvasElement;
  key?: string;
  timeoutMs?: number;
  onProgress?: (progress: number) => void;
}

export interface LoadedUnity {
  instance: UnityInstance;
  buildStamp: string;
  info: BuildInfo;
}

type Factory = (canvas: HTMLCanvasElement, config: Record<string, unknown>, onProgress?: (p: number) => void) => Promise<UnityInstance>;

const DEFAULT_KEY = 'framework';
const DEFAULT_TIMEOUT_MS = 120_000;

function withTimeout<T>(task: Promise<T>, ms: number, url: string): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = setTimeout(() => reject(new UnityLoadError('timeout', `等待超时：${url} 超过 ${ms}ms 未完成`)), ms);
    task.then(
      (value) => {
        clearTimeout(timer);
        resolve(value);
      },
      (error) => {
        clearTimeout(timer);
        reject(error);
      },
    );
  });
}

async function readBuildInfo(base: string, fallbackName: string, unityDir: string = UNITY_DIR): Promise<BuildInfo> {
  const url = resolveUrl(base, `${unityDir}/${BUILD_INFO_FILE}`);
  let response: Response;
  try {
    response = await fetch(url, { cache: 'no-cache', headers: { Accept: 'application/json' } });
  } catch (error) {
    throw new UnityLoadError('absent', `Unity 产物未就位：${url} 取不到（${String(error)}）`);
  }

  if (response.status === 404) {
    throw new UnityLoadError('absent', `Unity 产物未就位：${url} 404（先出包再 publish）`);
  }
  if (!response.ok) {
    throw new UnityLoadError('error', `build-info 读取失败：${url} HTTP ${response.status}`);
  }

  // Dev servers answer unknown paths with index.html (200 + HTML): treat that as absent,
  // not as a hard error — it simply means "no Unity product published yet".
  let value: unknown;
  try {
    value = JSON.parse(await response.text());
  } catch {
    throw new UnityLoadError('absent', `Unity 产物未就位：${url} 不是 JSON（拿到的是 dev 回退页）`);
  }

  const info = parseBuildInfo(value, fallbackName);
  if (!info) throw new UnityLoadError('error', `build-info 形状不符：${url}`);
  return info;
}

function injectLoader(url: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const script = document.createElement('script');
    script.src = url;
    script.onload = () => resolve();
    script.onerror = () => reject(new UnityLoadError('absent', `loader.js 取不到：${url}`));
    document.head.appendChild(script);
  });
}

export async function loadUnity(options: LoadOptions): Promise<LoadedUnity> {
  const key = options.key ?? DEFAULT_KEY;
  const timeoutMs = options.timeoutMs ?? DEFAULT_TIMEOUT_MS;
  const base = siteBase();
  const unityDir = unityDirOf(key);
  const info = await readBuildInfo(base, key, unityDir);

  const dir = `${unityDir}/${info.buildPath}`;
  const stamp = info.buildStamp ? `?v=${encodeURIComponent(info.buildStamp)}` : '';
  const loaderUrl = resolveUrl(base, `${dir}/${info.name}.loader.js`) + stamp;

  const scope = window as unknown as Record<string, unknown>;
  const existing = scope.createTuanjieInstance ?? scope.createUnityInstance;
  if (typeof existing !== 'function') {
    await injectLoader(loaderUrl);
  }

  const factory = (scope.createTuanjieInstance ?? scope.createUnityInstance) as Factory | undefined;
  if (!factory) {
    throw new UnityLoadError('error', `loader 已加载但没有工厂函数：${loaderUrl}`);
  }

  const config = {
    dataUrl: resolveUrl(base, `${dir}/${info.name}.data`) + stamp,
    frameworkUrl: resolveUrl(base, `${dir}/${info.name}.framework.js`) + stamp,
    codeUrl: resolveUrl(base, `${dir}/${info.name}.wasm`) + stamp,
    streamingAssetsUrl: resolveUrl(base, unityStreamingRootOf(key)),
    companyName: 'Framework_1130',
    productName: 'Framework_1130',
    productVersion: info.buildStamp || '0.0.0',
  };

  const instance = await withTimeout(
    factory(options.canvas, config, options.onProgress),
    timeoutMs,
    loaderUrl,
  ).catch((error) => {
    if (error instanceof UnityLoadError) throw error;
    throw new UnityLoadError('error', `Unity 初始化失败：${String(error)}`);
  });

  return { instance, buildStamp: info.buildStamp, info };
}

/**
 * Stop the Unity instance. The canvas element is owned by the shell and must stay in the
 * document (plan §4.6): removing it would leave `shell.canvas` detached and Unity could
 * never attach again. Element removal happens only on app teardown, outside this function.
 */
export function disposeUnity(instance: UnityInstance | null, _canvas?: HTMLCanvasElement): void {
  try {
    instance?.Quit?.();
  } catch {
    /* Quit on a dead instance is not actionable */
  }
}
