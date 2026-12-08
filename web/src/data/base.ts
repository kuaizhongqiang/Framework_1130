// Single owner of the data path literal (gate rule: no other file may spell it).
// Page and Unity read the SAME directory: <site>/unity/framework/StreamingAssets.
// In dev, vite.config.ts maps that prefix onto Assets/StreamingAssets (zero copies).
export const UNITY_KEY = 'framework';
export const UNITY_DIR = `unity/${UNITY_KEY}`;
export const UNITY_STREAMING_ROOT = `${UNITY_DIR}/StreamingAssets`;
export const CONFIG_DIR = `${UNITY_STREAMING_ROOT}/Config`;

/** Join a site-relative path onto a base URL (relative publish root, never a hardcoded '/'). */
export function resolveUrl(base: string, relativePath: string): string {
  return new URL(relativePath.replace(/^\/+/, ''), base).href;
}

/** Append ?v=<dataVersion> to a data URL; no-op when the version is unknown. */
export function withVersion(url: string, version: string | null | undefined): string {
  if (!version) return url;
  const parsed = new URL(url);
  parsed.searchParams.set('v', version);
  return parsed.href;
}

/** Site root derived from the current document (sub-path deployments keep working). */
export function siteBase(): string {
  return new URL('.', document.baseURI).href;
}

/** URL of a file under Config/, versioned by the manifest dataVersion. */
export function configUrl(relativePath: string, version?: string): string {
  return withVersion(resolveUrl(siteBase(), `${CONFIG_DIR}/${relativePath}`), version);
}
