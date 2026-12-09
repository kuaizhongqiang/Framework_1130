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

export async function loadData(
  fetchImpl: FetchLike,
  manifestUrl: string,
  fileUrl: FileUrlBuilder,
  onFile?: (progress: LoadProgress) => void,
): Promise<LoadedData> {
  const manifest = parseManifest(await readJson(fetchImpl, manifestUrl, true), manifestUrl);

  const total = manifest.files.length;
  let loaded = 0;
  if (onFile !== undefined) onFile({ loaded, total, path: '' });

  const entries = await Promise.all(
    manifest.files.map(async (file) => {
      const url = fileUrl(file.path, manifest.dataVersion);
      const value = await readJson(fetchImpl, url, false);
      loaded += 1;
      // Only real completions are reported: no timer-driven fake percentage.
      if (onFile !== undefined) onFile({ loaded, total, path: file.path });
      return [file.path, value] as const;
    }),
  );

  return { manifest, files: Object.fromEntries(entries) };
}
