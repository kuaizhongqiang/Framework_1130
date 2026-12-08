// node --test desktop/test   (零依赖；不碰真实 web/dist)
import assert from 'node:assert/strict';
import { mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { request } from 'node:http';
import { join } from 'node:path';
import { after, before, describe, it } from 'node:test';
import { cacheControlOf, contentTypeOf, createStaticServer, parseRange } from '../server.mjs';

/** fetch 会先把 `..` 规范化掉，穿越必须用原始 http 请求才测得出来（options 形式不做 URL 规范化）。 */
function rawStatus(url, path) {
  const { hostname, port } = new URL(url);
  return new Promise((resolveStatus, rejectStatus) => {
    const req = request({ hostname, port, path, method: 'GET' }, (response) => {
      response.resume();
      resolveStatus(response.statusCode);
    });
    req.on('error', rejectStatus);
    req.end();
  });
}

let root;
let app;
let base;

before(async () => {
  root = mkdtempSync(join(tmpdir(), 'desktop-server-'));
  mkdirSync(join(root, 'assets'), { recursive: true });
  mkdirSync(join(root, 'unity', 'framework', 'Build'), { recursive: true });
  mkdirSync(join(root, 'unity', 'framework', 'StreamingAssets', 'Config', 'content'), { recursive: true });
  mkdirSync(join(root, 'docs'), { recursive: true });

  writeFileSync(join(root, 'index.html'), '<!doctype html><title>shell</title>', 'utf8');
  writeFileSync(join(root, 'assets', 'app.js'), 'console.log(1);', 'utf8');
  writeFileSync(join(root, 'unity', 'framework', 'Build', 'WebGL.wasm'), Buffer.alloc(4096, 7));
  writeFileSync(join(root, 'unity', 'framework', 'build-info.json'), '{"schemaVersion":1}', 'utf8');
  writeFileSync(join(root, 'unity', 'framework', 'StreamingAssets', 'Config', 'content', 'crane.json'), '{}', 'utf8');
  writeFileSync(join(root, 'docs', 'index.html'), '<!doctype html><title>docs</title>', 'utf8');

  app = createStaticServer({ root, port: 0 });
  const listening = await app.listen();
  base = listening.url;
});

after(async () => {
  await app?.close();
  if (root) rmSync(root, { recursive: true, force: true });
});

describe('pure helpers', () => {
  it('maps wasm/data/bundle MIME', () => {
    assert.equal(contentTypeOf('a/WebGL.wasm'), 'application/wasm');
    assert.equal(contentTypeOf('a/WebGL.data'), 'application/octet-stream');
    assert.equal(contentTypeOf('a/x.bundle'), 'application/octet-stream');
    assert.equal(contentTypeOf('a/index.html'), 'text/html; charset=utf-8');
  });

  it('keeps version files out of caches', () => {
    assert.equal(cacheControlOf('/unity/framework/build-info.json'), 'no-cache');
    assert.equal(cacheControlOf('/unity/framework/StreamingAssets/Config/a.json'), 'no-cache');
    assert.equal(cacheControlOf('/assets/index-abc.js'), 'public, max-age=31536000, immutable');
    assert.equal(cacheControlOf('/misc.txt'), 'public, max-age=300');
  });

  it('parses closed / open / suffix ranges and rejects junk', () => {
    assert.deepEqual(parseRange('bytes=0-99', 4096), { start: 0, end: 99, length: 100 });
    assert.deepEqual(parseRange('bytes=100-', 4096), { start: 100, end: 4095, length: 3996 });
    assert.deepEqual(parseRange('bytes=-16', 4096), { start: 4080, end: 4095, length: 16 });
    assert.deepEqual(parseRange('bytes=99999-', 4096), { invalid: true });
    assert.deepEqual(parseRange('bytes=0-1,5-9', 4096), { invalid: true });
    assert.equal(parseRange(undefined, 4096), null);
  });
});

describe('http contract', () => {
  it('serves wasm with application/wasm', async () => {
    const response = await fetch(base + 'unity/framework/Build/WebGL.wasm');
    assert.equal(response.status, 200);
    assert.equal(response.headers.get('content-type'), 'application/wasm');
    assert.equal(response.headers.get('accept-ranges'), 'bytes');
  });

  it('answers Range with 206 and Content-Range', async () => {
    const response = await fetch(base + 'unity/framework/Build/WebGL.wasm', { headers: { Range: 'bytes=0-99' } });
    assert.equal(response.status, 206);
    assert.equal(response.headers.get('content-range'), 'bytes 0-99/4096');
    assert.equal((await response.arrayBuffer()).byteLength, 100);
  });

  it('answers an unsatisfiable range with 416', async () => {
    const response = await fetch(base + 'unity/framework/Build/WebGL.wasm', { headers: { Range: 'bytes=99999-' } });
    assert.equal(response.status, 416);
    assert.equal(response.headers.get('content-range'), 'bytes */4096');
  });

  it('falls back to index.html only for extensionless paths', async () => {
    const spa = await fetch(base + 'unit/lv-basic');
    assert.equal(spa.status, 200);
    assert.match(await spa.text(), /shell/);

    const missingWasm = await fetch(base + 'unity/framework/Build/Nope.wasm');
    assert.equal(missingWasm.status, 404);
  });

  it('rejects traversal and non-GET', async () => {
    assert.equal(await rawStatus(base, '/../package.json'), 403);
    assert.equal(await rawStatus(base, '/a/../../server.mjs'), 403);

    const post = await fetch(base + 'index.html', { method: 'POST' });
    assert.equal(post.status, 405);
  });

  it('marks build-info no-cache and assets immutable', async () => {
    const info = await fetch(base + 'unity/framework/build-info.json');
    assert.equal(info.headers.get('cache-control'), 'no-cache');

    const asset = await fetch(base + 'assets/app.js');
    assert.equal(asset.headers.get('cache-control'), 'public, max-age=31536000, immutable');
  });

  it('redirects a directory without trailing slash', async () => {
    const response = await fetch(base + 'docs', { redirect: 'manual' });
    assert.equal(response.status, 301);
    assert.equal(response.headers.get('location'), '/docs/');
  });

  it('fails loudly when the port is taken', async () => {
    const second = createStaticServer({ root, port: app.server.address().port });
    await assert.rejects(second.listen(), /已被占用/);
  });
});

describe('assistant mount (/api/assistant)', () => {
  it('delegates POST to the handler instead of answering 405', async () => {
    const api = (request, response) => {
      response.writeHead(200, { 'content-type': 'application/json' });
      response.end(JSON.stringify({ path: request.url, method: request.method }));
    };
    const local = createStaticServer({ root, port: 0, api });
    const { url } = await local.listen();
    try {
      const response = await fetch(`${url}api/assistant/v1/chat`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: '{}',
      });
      assert.equal(response.status, 200);
      assert.deepEqual(await response.json(), { path: '/api/assistant/v1/chat', method: 'POST' });
    } finally {
      await local.close();
    }
  });

  it('answers 503 when no handler is mounted, never falls back to index.html', async () => {
    const local = createStaticServer({ root, port: 0 });
    const { url } = await local.listen();
    try {
      const response = await fetch(`${url}api/assistant/v1/health`);
      assert.equal(response.status, 503);
    } finally {
      await local.close();
    }
  });
});
