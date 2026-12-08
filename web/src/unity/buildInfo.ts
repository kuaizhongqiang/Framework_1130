// build-info.json contract lives in web/scripts/publish-unity.mjs. Only these four fields
// are trusted; everything else is ignored on purpose (no invented fields).
export const BUILD_INFO_FILE = 'build-info.json';

export interface BuildInfo {
  name: string;
  buildPath: string;
  buildStamp: string;
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

/** Returns null when the file is absent/unreadable; never throws (absent is a normal state). */
export function parseBuildInfo(value: unknown, fallbackName: string): BuildInfo | null {
  if (!isObject(value)) return null;

  const name = typeof value.name === 'string' && value.name.length > 0 ? value.name : fallbackName;
  const buildPath = typeof value.buildPath === 'string' && value.buildPath.length > 0 ? value.buildPath : 'Build';
  const buildStamp = typeof value.buildStamp === 'string' ? value.buildStamp : '';

  return { name, buildPath, buildStamp };
}
