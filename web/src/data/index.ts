// Facade the session layer talks to. One place builds the URLs, one place knows the base.
import { configUrl } from './base';
import { loadData, type FetchLike, type LoadedData } from './loader';

export const MANIFEST_PATH = 'manifest.json';

export interface DataLoader {
  load(): Promise<LoadedData>;
}

export function createDataLoader(fetchImpl?: FetchLike): DataLoader {
  const doFetch: FetchLike = fetchImpl ?? ((url) => fetch(url));
  return {
    load: () => loadData(doFetch, configUrl(MANIFEST_PATH), (path, version) => configUrl(path, version)),
  };
}

export { DataError } from './manifest';
export type { FailureReason, Manifest, ManifestFile } from './manifest';
export type { LoadedData } from './loader';
