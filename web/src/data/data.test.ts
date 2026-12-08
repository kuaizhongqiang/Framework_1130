import { describe, expect, it } from 'vitest';
import { resolveUrl, withVersion } from './base';
import { loadData, type FetchLike, type FetchResponse } from './loader';
import { DataError, parseManifest } from './manifest';

const MANIFEST_URL = 'https://host/sub/unity/framework/StreamingAssets/Config/manifest.json';

function response(status: number, body?: unknown): FetchResponse {
  return {
    ok: status >= 200 && status < 300,
    status,
    json: async () => {
      if (body === undefined) throw new Error('no json body');
      return body;
    },
  };
}

function fakeFetch(map: Record<string, FetchResponse>): FetchLike {
  return async (url) => {
    const found = map[url];
    if (!found) throw new Error('unmapped url ' + url);
    return found;
  };
}

const goodManifest = {
  schemaVersion: 1,
  dataVersion: 'dv-1',
  files: [{ path: 'task-types.json', bytes: 2, sha256: 'abc' }],
};

describe('base', () => {
  it('joins a relative path onto the publish root', () => {
    expect(resolveUrl('https://host/sub/', 'unity/framework/x.json')).toBe(
      'https://host/sub/unity/framework/x.json',
    );
  });

  it('appends the data version without dropping existing query params', () => {
    expect(withVersion('https://host/a.json', 'dv-1')).toBe('https://host/a.json?v=dv-1');
    expect(withVersion('https://host/a.json?x=1', 'dv-1')).toBe('https://host/a.json?x=1&v=dv-1');
    expect(withVersion('https://host/a.json', undefined)).toBe('https://host/a.json');
  });
});

describe('parseManifest', () => {
  it('rejects an unexpected schemaVersion and names both values', () => {
    let error: unknown;
    try {
      parseManifest({ ...goodManifest, schemaVersion: 2 }, MANIFEST_URL);
    } catch (caught) {
      error = caught;
    }
    expect(error).toBeInstanceOf(DataError);
    expect((error as DataError).reason).toBe('shape');
    expect((error as DataError).message).toContain('期望 1');
    expect((error as DataError).message).toContain('实际 2');
  });
});

describe('loadData', () => {
  const fileUrl = (path: string, version: string) => `https://host/sub/Config/${path}?v=${version}`;

  it('throws missing when the manifest is 404', async () => {
    const fetchImpl = fakeFetch({ [MANIFEST_URL]: response(404) });
    await expect(loadData(fetchImpl, MANIFEST_URL, fileUrl)).rejects.toMatchObject({
      reason: 'missing',
    });
  });

  it('throws missing and names the file when a listed file is 404', async () => {
    const fetchImpl = fakeFetch({
      [MANIFEST_URL]: response(200, goodManifest),
      'https://host/sub/Config/task-types.json?v=dv-1': response(404),
    });
    let error: DataError | undefined;
    try {
      await loadData(fetchImpl, MANIFEST_URL, fileUrl);
    } catch (caught) {
      error = caught as DataError;
    }
    expect(error?.reason).toBe('missing');
    expect(error?.message).toContain('task-types.json');
  });

  it('throws http on a non-404 failure', async () => {
    const fetchImpl = fakeFetch({ [MANIFEST_URL]: response(500) });
    await expect(loadData(fetchImpl, MANIFEST_URL, fileUrl)).rejects.toMatchObject({
      reason: 'http',
      message: expect.stringContaining('HTTP 500'),
    });
  });

  it('throws shape on malformed JSON', async () => {
    const fetchImpl = fakeFetch({ [MANIFEST_URL]: response(200, undefined) });
    await expect(loadData(fetchImpl, MANIFEST_URL, fileUrl)).rejects.toMatchObject({
      reason: 'shape',
    });
  });

  it('loads the manifest then every listed file', async () => {
    const fetchImpl = fakeFetch({
      [MANIFEST_URL]: response(200, goodManifest),
      'https://host/sub/Config/task-types.json?v=dv-1': response(200, { items: [] }),
    });
    const loaded = await loadData(fetchImpl, MANIFEST_URL, fileUrl);
    expect(loaded.manifest.dataVersion).toBe('dv-1');
    expect(loaded.files['task-types.json']).toEqual({ items: [] });
  });
});
