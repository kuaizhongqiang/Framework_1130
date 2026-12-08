// Manifest shape per design/data-source.md §7.1. Validation failures carry a reason
// plus the file/URL so the page can show something readable instead of a blank screen.
export type FailureReason = 'missing' | 'http' | 'shape' | 'dangling';

export class DataError extends Error {
  readonly reason: FailureReason;
  readonly file?: string;

  constructor(reason: FailureReason, message: string, file?: string) {
    super(message);
    this.name = 'DataError';
    this.reason = reason;
    this.file = file;
  }
}

export interface ManifestFile {
  path: string;
  bytes: number;
  sha256: string;
}

export interface Manifest {
  schemaVersion: number;
  dataVersion: string;
  files: ManifestFile[];
}

/** The only schema version this build understands (design/data-source.md §7). */
export const EXPECTED_SCHEMA_VERSION = 1;

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

export function parseManifest(value: unknown, url: string): Manifest {
  if (!isObject(value)) {
    throw new DataError('shape', `数据清单不是对象：${url}`, url);
  }

  const schemaVersion = value.schemaVersion;
  if (schemaVersion !== EXPECTED_SCHEMA_VERSION) {
    throw new DataError(
      'shape',
      `数据清单 schemaVersion 不符：${url} 期望 ${EXPECTED_SCHEMA_VERSION}，实际 ${String(schemaVersion)}`,
      url,
    );
  }

  const dataVersion = value.dataVersion;
  if (typeof dataVersion !== 'string' || dataVersion.length === 0) {
    throw new DataError('shape', `数据清单缺 dataVersion：${url}`, url);
  }

  const files = value.files;
  if (!Array.isArray(files) || files.length === 0) {
    throw new DataError('shape', `数据清单 files 为空或不是数组：${url}`, url);
  }

  const parsed: ManifestFile[] = files.map((entry, index) => {
    if (!isObject(entry)) {
      throw new DataError('shape', `数据清单 files[${index}] 不是对象：${url}`, url);
    }
    const path = entry.path;
    if (typeof path !== 'string' || path.length === 0) {
      throw new DataError('shape', `数据清单 files[${index}] 缺 path：${url}`, url);
    }
    const bytes = entry.bytes;
    if (typeof bytes !== 'number' || !Number.isFinite(bytes) || bytes < 0) {
      throw new DataError('shape', `数据清单 ${path} 的 bytes 非法：${url}`, path);
    }
    const sha256 = entry.sha256;
    if (typeof sha256 !== 'string' || sha256.length === 0) {
      throw new DataError('shape', `数据清单 ${path} 缺 sha256：${url}`, path);
    }
    return { path, bytes, sha256 };
  });

  return { schemaVersion, dataVersion, files: parsed };
}
