// Zero-dependency static server for the packaged shell (plan §3.8).
// WHY 自建而不是 file://：Unity WebGL 需要 http(s) 下的 wasm MIME、Range 与 no-cache，
// file:// 会把 ?v= 当文件名、也不支持 Range。WHY 端口严格不 +1：X1/X7 判据依赖固定端口，
// 静默换端口会让「两套壳行为一致」和「无残留进程」两条验收失真。
import { createReadStream, existsSync, statSync } from 'node:fs';
import { createServer } from 'node:http';
import { extname, join, normalize, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';

const MIME = new Map([
  ['.html', 'text/html; charset=utf-8'],
  ['.js', 'text/javascript; charset=utf-8'],
  ['.mjs', 'text/javascript; charset=utf-8'],
  ['.css', 'text/css; charset=utf-8'],
  ['.json', 'application/json; charset=utf-8'],
  ['.wasm', 'application/wasm'],
  ['.data', 'application/octet-stream'],
  ['.bundle', 'application/octet-stream'],
  ['.unityweb', 'application/octet-stream'],
  ['.png', 'image/png'],
  ['.jpg', 'image/jpeg'],
  ['.jpeg', 'image/jpeg'],
  ['.svg', 'image/svg+xml'],
  ['.ico', 'image/x-icon'],
  ['.woff2', 'font/woff2'],
  ['.map', 'application/json; charset=utf-8'],
]);

/** 版本类文件必须 no-cache：吃到长缓存后页面会按旧 ?v= 去取旧产物（唯一无法靠改名解决的问题）。 */
const NO_CACHE = [
  /(^|\/)index\.html$/,
  /(^|\/)build-info\.json$/,
  /\/aa\/settings\.json$/,
  /\/aa\/catalog\.json$/,
  /\/StreamingAssets\/version\.json$/,
  /\/StreamingAssets\/(Config|knowledge)\//,
];

const IMMUTABLE = [/(^|\/)assets\//, /(^|\/)Build\//, /(^|\/)TemplateData\//];

export function contentTypeOf(path) {
  return MIME.get(extname(path).toLowerCase()) ?? 'application/octet-stream';
}

export function cacheControlOf(path) {
  const normalized = path.split('\\').join('/');
  if (NO_CACHE.some((rule) => rule.test(normalized))) return 'no-cache';
  if (IMMUTABLE.some((rule) => rule.test(normalized))) return 'public, max-age=31536000, immutable';
  return 'public, max-age=300';
}

/** 解析单区间 `bytes=a-b` / `bytes=a-` / `bytes=-n`；非法或多区间返回 null（调用方回 416）。 */
export function parseRange(header, size) {
  if (!header) return null;
  const match = /^bytes=(\d*)-(\d*)$/.exec(header.trim());
  if (!match) return { invalid: true };
  const [, rawStart, rawEnd] = match;
  if (rawStart === '' && rawEnd === '') return { invalid: true };

  let start;
  let end;
  if (rawStart === '') {
    const suffix = Number(rawEnd);
    if (!Number.isFinite(suffix) || suffix <= 0) return { invalid: true };
    start = Math.max(0, size - suffix);
    end = size - 1;
  } else {
    start = Number(rawStart);
    end = rawEnd === '' ? size - 1 : Number(rawEnd);
    if (!Number.isFinite(start) || !Number.isFinite(end) || start > end) return { invalid: true };
    if (start >= size) return { invalid: true };
    end = Math.min(end, size - 1);
  }

  return { start, end, length: end - start + 1 };
}

function sendText(response, status, body) {
  response.writeHead(status, { 'Content-Type': 'text/plain; charset=utf-8', 'Cache-Control': 'no-store' });
  response.end(body);
}

function serveFile(request, response, filePath, size) {
  const headers = {
    'Content-Type': contentTypeOf(filePath),
    'Accept-Ranges': 'bytes',
    'Cache-Control': cacheControlOf(filePath),
  };

  const range = parseRange(request.headers.range, size);
  if (range?.invalid) {
    response.writeHead(416, { ...headers, 'Content-Range': `bytes */${size}` });
    response.end();
    return;
  }

  if (range) {
    response.writeHead(206, {
      ...headers,
      'Content-Range': `bytes ${range.start}-${range.end}/${size}`,
      'Content-Length': String(range.length),
    });
    if (request.method === 'HEAD') {
      response.end();
      return;
    }
    createReadStream(filePath, { start: range.start, end: range.end }).pipe(response);
    return;
  }

  response.writeHead(200, { ...headers, 'Content-Length': String(size) });
  if (request.method === 'HEAD') {
    response.end();
    return;
  }
  createReadStream(filePath).pipe(response);
}

export function createStaticServer({ root, host = '127.0.0.1', port = 7731, api = null } = {}) {
  if (!root) throw new Error('root is required');
  const rootDir = resolve(root);
  if (!existsSync(rootDir) || !statSync(rootDir).isDirectory()) {
    throw new Error(`root is not a directory: ${rootDir}`);
  }

  const server = createServer((request, response) => {
    // Same-origin assistant (design §2): one port, no CORS, its own lifetime is ours.
    if ((request.url ?? '').split('?')[0].startsWith('/api/assistant')) {
      if (api) {
        api(request, response);
        return;
      }
      sendText(response, 503, 'assistant unavailable');
      return;
    }

    if (request.method !== 'GET' && request.method !== 'HEAD') {
      sendText(response, 405, 'method not allowed');
      return;
    }

    let pathname;
    try {
      pathname = decodeURIComponent((request.url ?? '/').split('?')[0]);
    } catch {
      sendText(response, 400, 'bad request');
      return;
    }

    if (pathname.split('/').some((segment) => segment === '..')) {
      sendText(response, 403, 'forbidden');
      return;
    }

    const relativePath = normalize(pathname).replace(/^([\\/])+/, '');
    const filePath = resolve(join(rootDir, relativePath));
    if (filePath !== rootDir && !filePath.startsWith(rootDir + sep)) {
      sendText(response, 403, 'forbidden');
      return;
    }

    const indexPath = join(rootDir, 'index.html');
    const hasExtension = extname(filePath) !== '';

    if (existsSync(filePath) && statSync(filePath).isDirectory()) {
      if (!pathname.endsWith('/')) {
        response.writeHead(301, { Location: pathname + '/' });
        response.end();
        return;
      }
      const dirIndex = join(filePath, 'index.html');
      if (existsSync(dirIndex)) {
        serveFile(request, response, dirIndex, statSync(dirIndex).size);
        return;
      }
      sendText(response, 404, 'not found');
      return;
    }

    if (!existsSync(filePath) || !statSync(filePath).isFile()) {
      // SPA 只回退「无扩展名」的路径；带扩展名却不存在必须 404（否则 wasm 缺失会被当成 html 返回）。
      if (!hasExtension && existsSync(indexPath)) {
        serveFile(request, response, indexPath, statSync(indexPath).size);
        return;
      }
      sendText(response, 404, 'not found: ' + pathname);
      return;
    }

    serveFile(request, response, filePath, statSync(filePath).size);
  });

  return {
    server,
    root: rootDir,
    async listen() {
      await new Promise((resolveListen, rejectListen) => {
        const onError = (error) => {
          server.off('listening', onListening);
          rejectListen(
            error.code === 'EADDRINUSE'
              ? new Error(`端口 ${port} 已被占用（不静默换端口，先释放占用进程）`)
              : error,
          );
        };
        const onListening = () => {
          server.off('error', onError);
          resolveListen();
        };
        server.once('error', onError);
        server.once('listening', onListening);
        server.listen(port, host);
      });

      const address = server.address();
      const actualPort = typeof address === 'object' && address ? address.port : port;
      return { url: `http://${host}:${actualPort}/`, port: actualPort };
    },
    close() {
      return new Promise((resolveClose) => {
        server.closeAllConnections?.();
        server.close(() => resolveClose());
      });
    },
  };
}

// 脱壳单跑：node server.mjs --root web/dist --port 7731
const isMain = process.argv[1] && fileURLToPath(import.meta.url) === resolve(process.argv[1]);
if (isMain) {
  const args = process.argv.slice(2);
  const valueOf = (flag, fallback) => {
    const index = args.indexOf(flag);
    return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
  };

  const root = valueOf('--root', 'web/dist');
  const port = Number(valueOf('--port', '7731'));
  const host = valueOf('--host', '127.0.0.1');
  const { createAssistantApi } = await import('./assistant-mount.mjs');
  const api = await createAssistantApi();
  const app = createStaticServer({ root, port, host, api });

  app
    .listen()
    .then(({ url }) => console.log(`[OK] serving ${app.root} at ${url}`))
    .catch((error) => {
      console.error('[FAIL] ' + error.message);
      process.exitCode = 1;
    });
}
