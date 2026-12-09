// Manifest-first, parallel fetch (design/data-source.md §9.1). No "best effort":
// a required file that is missing, unreadable or malformed becomes a readable DataError.
import { DataError, parseManifest, type Manifest } from './manifest';

export interface FetchResponse {
  ok: boolean;
  status: number;
  json(): Promise<unknown>;
}

export type FetchLike = (url: string) => Promise<FetchResponse>;

export interface LoadedData {
  manifest: Manifest;
  files: Record<string, unknown>;
}

export type FileUrlBuilder = (path: string, dataVersion: string) => string;

async function readJson(fetchImpl: FetchLike, url: string, isManifest: boolean): Promise<unknown> {
  let response: FetchResponse;
  try {
    response = await fetchImpl(url);
  } catch (error) {
    throw new DataError(
      'http',
      `${isManifest ? '数据清单' : '数据文件'}请求失败：${url}（${String(error)}）`,
      url,
    );
  }

  if (response.status === 404) {
    throw new DataError(
      'missing',
      isManifest
        ? `数据尚未就位：${url} 取不到（404，G2 阶段产出）`
        : `数据文件缺失：${url}（404）`,
      url,
    );
  }
  if (!response.ok) {
    throw new DataError('http', `数据请求失败：${url} 返回 HTTP ${response.status}`, url);
  }

  try {
    return await response.json();
  } catch {
    throw new DataError('shape', `数据不是合法 JSON：${url}`, url);
  }
}

/** One progress tick: how many files are back out of how many (plan §5.0.2 `data` 段). */
export interface LoadProgress {
  loaded: number;
  total: number;
  path: string;
}

/** `ui/app.json` carries the loading policy, so it is fetched before the rest (issue #77). */
export const APP_CONFIG_PATH = 'ui/app.json';

export interface LoadHooks {
  /** Completed-file ticks; the only source of data progress. */
  onFile?: (progress: LoadProgress) => void;
  /** Called as soon as `ui/app.json` is available, before the bulk of the files. */
  onConfig?: (config: unknown) => void;
}

export async function loadData(
  fetchImpl: FetchLike,
  manifestUrl: string,
  fileUrl: FileUrlBuilder,
  hooks: LoadHooks = {},
): Promise<LoadedData> {
  const manifest = parseManifest(await readJson(fetchImpl, manifestUrl, true), manifestUrl);

  const total = manifest.files.length;
  let loaded = 0;
  const files: Record<string, unknown> = {};
  const tick = (path: string): void => {
    loaded += 1;
    hooks.onFile?.({ loaded, total, path });
  };

  hooks.onFile?.({ loaded, total, path: '' });

  const appEntry = manifest.files.find((file) => file.path === APP_CONFIG_PATH);
  if (appEntry !== undefined) {
    files[APP_CONFIG_PATH] = await readJson(fetchImpl, fileUrl(appEntry.path, manifest.dataVersion), false);
    hooks.onConfig?.(files[APP_CONFIG_PATH]);
    tick(APP_CONFIG_PATH);
  }

  await Promise.all(
    manifest.files
      .filter((file) => file.path !== APP_CONFIG_PATH)
      .map(async (file) => {
        files[file.path] = await readJson(fetchImpl, fileUrl(file.path, manifest.dataVersion), false);
        tick(file.path);
      }),
  );

  return { manifest, files };
}
