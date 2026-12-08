// WebGL 产物发布落位后的独立验证器。
// WHY 不复用发布脚本：发布脚本若把哈希口径写错，复用它的代码只会把同一个错误算两遍。
// 这里只共享 build-info.json 这一份「产物事实」，其余（哈希、静态服务、MIME）全部另写一套。
// 用法：node web/scripts/verify-webgl.mjs [--root web/public/unity/framework] [--repo .] [--port 0] [--self-test]
// 退出码：0 = 无 FAIL（WARN 允许）；1 = 至少一条 FAIL。
// 编码口径：UTF-8 无 BOM、无 emoji、无 ANSI 颜色；标签固定 [OK] / [WARN] / [FAIL]。

import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync, writeFileSync, createReadStream } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { brotliCompressSync, brotliDecompressSync, gunzipSync } from 'node:zlib';

// 脚本在 web/scripts/ 下，上溯两级得到仓库根；不写死盘符，换机器/换盘符仍然可用。
const SCRIPT_DIR = fileURLToPath(new URL('.', import.meta.url));
const REPO_ROOT = resolve(SCRIPT_DIR, '..', '..');
const DEFAULT_ROOT = 'web/public/unity/framework';

// 四件产物的拼接顺序是哈希口径的一部分，必须固定；改顺序等于改协议。
const ARTIFACT_SUFFIXES = ['loader.js', 'data', 'framework.js', 'wasm'];
// 允许预压缩变体（服务端配了 Content-Encoding 时发布脚本可能只留 .br/.gz）。
// 顺序 = 未压缩优先：与发布脚本取件顺序一致，且浏览器实际拿到的也是原件；两种并存时若优先取 .br，
// 就会去比一份「没人会下载的副本」，反而看不出原件与戳的关系。
const VARIANT_SUFFIXES = ['', '.br', '.gz'];

// 站点侧只认这几类 MIME；.data/.bundle 必须是 octet-stream，否则 Unity 侧按文本读会坏字节。
const MIME_BY_EXT = {
  '.wasm': 'application/wasm',
  '.js': 'text/javascript',
  '.mjs': 'text/javascript',
  '.json': 'application/json',
  '.data': 'application/octet-stream',
  '.bundle': 'application/octet-stream',
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
};

const HTTP_TIMEOUT_MS = 5000;

// ---------------------------------------------------------------- 基础设施

function parseArgs(argv) {
  const options = { root: null, repo: null, port: 0, selfTest: false };
  for (let index = 0; index < argv.length; index += 1) {
    const token = argv[index];
    if (token === '--self-test') {
      options.selfTest = true;
      continue;
    }
    const equalAt = token.indexOf('=');
    const key = equalAt >= 0 ? token.slice(0, equalAt) : token;
    // 值既支持 `--root x` 也支持 `--root=x`；缺值返回 null 交给缺省值兜底。
    const takeValue = () => {
      if (equalAt >= 0) return token.slice(equalAt + 1);
      const next = argv[index + 1];
      if (next === undefined || next.startsWith('--')) return null;
      index += 1;
      return next;
    };
    if (key === '--root') options.root = takeValue();
    else if (key === '--repo') options.repo = takeValue();
    else if (key === '--port') {
      const raw = takeValue();
      const value = raw === null ? NaN : Number(raw);
      // 非数字/负数一律退回 0（系统分配），不静默换成一个别人可能在用的固定端口。
      options.port = Number.isFinite(value) && value >= 0 ? value : 0;
    } else if (token.startsWith('--')) {
      console.log('[WARN] 未知参数被忽略：' + token);
    }
  }
  return options;
}

function ok(message) {
  return { level: 'OK', message };
}
function warn(message) {
  return { level: 'WARN', message };
}
function fail(message) {
  return { level: 'FAIL', message };
}

function isObject(value) {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function readJson(path) {
  try {
    // 手工去掉 BOM：Windows 侧写出的 JSON 常带 BOM，JSON.parse 会直接报 Unexpected token。
    const text = readFileSync(path, 'utf8').replace(/^\uFEFF/, '');
    return { ok: true, value: JSON.parse(text) };
  } catch (error) {
    return { ok: false, error: error instanceof Error ? error.message : String(error) };
  }
}

function sha256File(path) {
  return createHash('sha256').update(readFileSync(path)).digest('hex');
}

function isJsonFile(name) {
  return name.toLowerCase().endsWith('.json');
}

/** 递归列出目录下所有文件，返回以 '/' 分隔的相对路径；目录不存在返回空数组（不存在本身由调用方判定）。 */
function walkFiles(dir, base = dir, collected = []) {
  let entries;
  try {
    entries = readdirSync(dir, { withFileTypes: true });
  } catch {
    return collected;
  }
  for (const entry of entries) {
    const absolute = join(dir, entry.name);
    if (entry.isDirectory()) walkFiles(absolute, base, collected);
    else if (entry.isFile()) collected.push(relative(base, absolute).split(sep).join('/'));
  }
  return collected;
}

/** URL 编码逐段处理：文件名里可能有空格或中文，整体 encodeURIComponent 会把 '/' 也编码掉。 */
function encodePath(relativePath) {
  return relativePath.split('/').map((segment) => encodeURIComponent(segment)).join('/');
}

/** 截断长清单：报错信息要能看清是哪几个文件，但不能把终端刷满。 */
function briefList(list, limit = 10) {
  if (list.length <= limit) return list.join(', ');
  return list.slice(0, limit).join(', ') + ' 等 ' + list.length + ' 个';
}

// ---------------------------------------------------------------- 静态服务

function contentTypeOf(pathname) {
  return MIME_BY_EXT[extname(pathname).toLowerCase()] || 'application/octet-stream';
}

/** 只有 build-info.json 与 StreamingAssets 下的 json 强制 no-cache：前者是版本事实，后者是数据事实，缓存住就永远是旧版本。 */
function cacheControlOf(pathname) {
  if (pathname === '/build-info.json') return 'no-cache';
  if (pathname.startsWith('/StreamingAssets/') && pathname.toLowerCase().endsWith('.json')) return 'no-cache';
  return null;
}

/** 解析单区间 Range；返回 null 表示不处理（按 200 全量回），invalid 表示为不可满足区间（416）。 */
function parseRange(header, size) {
  const match = /^bytes=(\d*)-(\d*)$/.exec(String(header || '').trim());
  if (!match) return null;
  const [, rawStart, rawEnd] = match;
  if (rawStart === '' && rawEnd === '') return null;
  if (rawStart === '') {
    const length = Number(rawEnd);
    if (!Number.isFinite(length) || length <= 0) return null;
    return { start: Math.max(0, size - length), end: size - 1 };
  }
  const start = Number(rawStart);
  let end = rawEnd === '' ? size - 1 : Number(rawEnd);
  if (!Number.isFinite(start) || !Number.isFinite(end)) return null;
  if (start > end || start >= size) return { invalid: true };
  end = Math.min(end, size - 1);
  return { start, end };
}

/** 只读静态服务：不列目录、不跟随越界路径，行为对齐生产静态托管（nginx 默认）。 */
function createStaticHandler(root) {
  const rootWithSep = root.endsWith(sep) ? root : root + sep;
  return (request, response) => {
    if (request.method !== 'GET' && request.method !== 'HEAD') {
      response.writeHead(405, { Allow: 'GET, HEAD' });
      response.end();
      return;
    }
    const notFound = () => {
      response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
      response.end('not found');
    };
    let pathname;
    try {
      pathname = decodeURIComponent(new URL(request.url, 'http://127.0.0.1').pathname);
    } catch {
      response.writeHead(400);
      response.end();
      return;
    }
    if (pathname.includes('\0')) {
      response.writeHead(400);
      response.end();
      return;
    }
    // 越界判定必须在 resolve 之后做：`..` 只有归一化后才知道跑没跑出根目录。
    const absolute = resolve(root, '.' + pathname);
    if (absolute !== root && !absolute.startsWith(rootWithSep)) {
      response.writeHead(403);
      response.end();
      return;
    }
    let stat;
    try {
      stat = statSync(absolute);
    } catch {
      notFound();
      return;
    }
    if (!stat.isFile()) {
      notFound();
      return;
    }
    const headers = {
      'Content-Type': contentTypeOf(pathname),
      'Content-Length': String(stat.size),
      'Accept-Ranges': 'bytes',
    };
    const cacheControl = cacheControlOf(pathname);
    if (cacheControl) headers['Cache-Control'] = cacheControl;
    const range = request.headers.range ? parseRange(request.headers.range, stat.size) : null;
    if (range && range.invalid) {
      response.writeHead(416, { 'Content-Range': 'bytes */' + stat.size });
      response.end();
      return;
    }
    if (range) {
      headers['Content-Range'] = 'bytes ' + range.start + '-' + range.end + '/' + stat.size;
      headers['Content-Length'] = String(range.end - range.start + 1);
      response.writeHead(206, headers);
      if (request.method === 'HEAD') {
        response.end();
        return;
      }
      createReadStream(absolute, { start: range.start, end: range.end }).pipe(response);
      return;
    }
    response.writeHead(200, headers);
    if (request.method === 'HEAD') {
      response.end();
      return;
    }
    createReadStream(absolute).pipe(response);
  };
}

async function startStaticServer(root, port) {
  const server = createServer(createStaticHandler(root));
  await new Promise((resolvePromise, reject) => {
    server.once('error', reject);
    server.listen(port, '127.0.0.1', resolvePromise);
  });
  return {
    port: server.address().port,
    // 关闭顺序很重要：先砍掉所有已有连接（含 fetch 留下的 keep-alive socket），再等 close 回调。
    // 反过来的话 close 回调会一直等空闲连接超时；而在这期间调 process.exit() 会让 Windows 的
    // libuv 在 async handle 关闭途中触发 `!(handle->flags & UV_HANDLE_CLOSING)` 断言（0xC0000409）。
    close: () =>
      new Promise((resolvePromise) => {
        server.closeAllConnections?.();
        server.close(() => resolvePromise());
      }),
  };
}

// ---------------------------------------------------------------- http 探针

// 每次请求都显式 `Connection: close`：undici 默认把 socket 留在连接池里复用，
// 那些空闲 socket 既让 server.close 等不到回调，也会在进程退出时被强杀成 libuv 断言。
const NO_KEEPALIVE = { Connection: 'close' };

/** 只要响应头：立刻取消 body，避免把几十 MB 的 wasm 完整下载下来只为了看 status。 */
async function probeHeaders(url, headers) {
  const response = await fetch(url, {
    headers: { ...NO_KEEPALIVE, ...headers },
    signal: AbortSignal.timeout(HTTP_TIMEOUT_MS),
  });
  await response.body?.cancel();
  return response;
}

async function probeBody(url, headers) {
  const response = await fetch(url, {
    headers: { ...NO_KEEPALIVE, ...headers },
    signal: AbortSignal.timeout(HTTP_TIMEOUT_MS),
  });
  const body = Buffer.from(await response.arrayBuffer());
  return { response, body };
}

// ---------------------------------------------------------------- 各检查项

function checkBuildInfo(ctx) {
  const path = join(ctx.root, 'build-info.json');
  if (!existsSync(path)) return [fail('build-info.json 不存在：' + path)];
  const parsed = readJson(path);
  if (!parsed.ok) return [fail('build-info.json 不是合法 JSON：' + parsed.error)];
  if (!isObject(parsed.value)) return [fail('build-info.json 顶层不是对象')];

  const info = parsed.value;
  const problems = [];
  if (info.schemaVersion !== 1) problems.push('schemaVersion 不是 1（实际 ' + JSON.stringify(info.schemaVersion) + '）');
  for (const field of ['name', 'buildPath', 'buildStamp']) {
    if (typeof info[field] !== 'string' || info[field].length === 0) problems.push('顶层字段 ' + field + ' 缺失或为空');
  }
  if (!isObject(info.sections) || !isObject(info.sections.base) || info.sections.base.enabled !== true) {
    problems.push('sections.base.enabled 不是 true');
  }
  if (problems.length > 0) return [fail('build-info.json 形状不符：' + problems.join('；'))];

  ctx.info = info;
  return [ok('build-info.json 合规：name=' + info.name + ' buildPath=' + info.buildPath + ' buildStamp=' + info.buildStamp)];
}

function resolveArtifact(ctx, suffix) {
  for (const variant of VARIANT_SUFFIXES) {
    const relativePath = ctx.info.buildPath + '/' + ctx.info.name + '.' + suffix + variant;
    const absolute = join(ctx.root, ...relativePath.split('/'));
    try {
      if (statSync(absolute).isFile()) return { relativePath, absolute, variant };
    } catch {
      // 变体不存在是正常路径，继续试下一个
    }
  }
  return null;
}

function checkArtifacts(ctx) {
  if (!ctx.info) return [fail('四件存在性跳过：build-info 不可用，无法得知 name/buildPath')];
  const missing = [];
  const found = [];
  ctx.files = {};
  for (const suffix of ARTIFACT_SUFFIXES) {
    const entry = resolveArtifact(ctx, suffix);
    if (!entry) {
      missing.push(ctx.info.buildPath + '/' + ctx.info.name + '.' + suffix);
      continue;
    }
    ctx.files[suffix] = entry;
    found.push(entry.relativePath);
  }
  if (missing.length > 0) return [fail('四件缺失：' + briefList(missing))];
  const compressed = ARTIFACT_SUFFIXES.some((suffix) => ctx.files[suffix].variant !== '');
  if (compressed) return [warn('四件齐全，但使用了压缩变体：' + briefList(found) + '（哈希按解压后计算）')];
  return [ok('四件齐全：' + briefList(found))];
}

/** 换算成「发布脚本眼里的字节」：只留 .br/.gz 时先解压，否则口径不同会把版本漂移误报成哈希不符。 */
function artifactBytes(entry) {
  const raw = readFileSync(entry.absolute);
  if (entry.variant === '.br') return brotliDecompressSync(raw);
  if (entry.variant === '.gz') return gunzipSync(raw);
  return raw;
}

function checkHash(ctx) {
  if (!ctx.files) return [fail('哈希对账跳过：四件不可用')];
  const digest = createHash('sha256');
  // 顺序固定为 loader.js -> data -> framework.js -> wasm，与发布脚本约定一致但代码各自独立。
  for (const suffix of ARTIFACT_SUFFIXES) digest.update(artifactBytes(ctx.files[suffix]));
  const expected = digest.digest('hex').slice(0, 12);
  const actual = String(ctx.info.buildStamp).toLowerCase();
  if (actual !== expected) {
    return [
      fail(
        '哈希对账不符：build-info.buildStamp=' + actual + '，四件重算=' + expected +
          '（说明产物被手改、或只更新了部分文件而没有重新出包）',
      ),
    ];
  }
  return [ok('哈希对账一致：四件 sha256 前 12 位 = ' + expected)];
}

async function checkServerContract(ctx) {
  const results = [];
  const origin = 'http://127.0.0.1:' + ctx.port;
  const files = ctx.rootFiles;
  const mimeProbes = [
    { ext: '.wasm', expected: 'application/wasm' },
    { ext: '.js', expected: 'text/javascript' },
    { ext: '.json', expected: 'application/json' },
    { ext: '.data', expected: 'application/octet-stream' },
    { ext: '.bundle', expected: 'application/octet-stream' },
  ];
  const wrong = [];
  const absent = [];
  for (const probe of mimeProbes) {
    const relativePath = files.find((file) => file.toLowerCase().endsWith(probe.ext));
    if (!relativePath) {
      absent.push(probe.ext);
      continue;
    }
    const response = await probeHeaders(origin + '/' + encodePath(relativePath));
    const actual = response.headers.get('content-type') || '';
    if (response.status !== 200 || !actual.startsWith(probe.expected)) {
      wrong.push(probe.ext + ' -> ' + response.status + ' ' + (actual || '(无 content-type)'));
    }
  }
  if (wrong.length > 0) results.push(fail('MIME 不符：' + wrong.join('；')));
  else if (absent.length === mimeProbes.length) results.push(warn('MIME 未验：root 内找不到任何一种待检扩展名，无法取样'));
  else results.push(ok('MIME 正确' + (absent.length > 0 ? '（root 内无 ' + absent.join(' ') + '，跳过）' : '')));
  // .bundle 缺席是正常态（未启用 AA 内容构建），不能算失败。
  if (absent.includes('.bundle')) results.push(warn('产物内没有 .bundle：未启用 AA 内容构建时属正常，跳过该 MIME 断言'));

  const wasmEntry = ctx.files && ctx.files.wasm;
  if (!wasmEntry) {
    results.push(fail('Range 检查跳过：没有可用的 .wasm'));
  } else {
    const url = origin + '/' + encodePath(wasmEntry.relativePath);
    const { response, body } = await probeBody(url, { Range: 'bytes=0-99' });
    const contentRange = response.headers.get('content-range') || '';
    // 期望值按实际文件大小算：小于 100 字节的探针，正确实现应当夹到 EOF 而不是回 100 字节。
    const probeSize = statSync(wasmEntry.absolute).size;
    const expectedEnd = Math.min(99, probeSize - 1);
    const expectedRange = 'bytes 0-' + expectedEnd + '/' + probeSize;
    const satisfied = response.status === 206 && body.length === expectedEnd + 1 && contentRange === expectedRange;
    if (satisfied) results.push(ok('Range bytes=0-99 -> 206，Content-Range=' + contentRange + '，回 ' + body.length + ' 字节'));
    else {
      results.push(
        fail(
          'Range 不满足：status=' + response.status + '，content-range=' + (contentRange || '(无)') +
            '（期望 ' + expectedRange + '），body=' + body.length + ' 字节（期望 ' + (expectedEnd + 1) + '）',
        ),
      );
    }
  }

  const cacheTargets = ['/build-info.json'];
  const streamingJson = files.find((file) => file.startsWith('StreamingAssets/') && isJsonFile(file));
  if (streamingJson) cacheTargets.push('/' + encodePath(streamingJson));
  else results.push(warn('root 内没有 StreamingAssets 下的 json，no-cache 只验到 build-info.json'));
  const wrongCache = [];
  for (const target of cacheTargets) {
    const response = await probeHeaders(origin + target);
    const cacheControl = response.headers.get('cache-control') || '';
    if (response.status !== 200 || !cacheControl.includes('no-cache')) {
      wrongCache.push(target + ' -> ' + response.status + ' ' + (cacheControl || '(无 cache-control)'));
    }
  }
  if (wrongCache.length > 0) results.push(fail('no-cache 缺失：' + wrongCache.join('；')));
  else results.push(ok('Cache-Control: no-cache 覆盖 ' + cacheTargets.length + ' 个探针：' + briefList(cacheTargets)));

  return results;
}

async function checkHttp(ctx) {
  if (!ctx.info || !ctx.files) return [fail('http 实测跳过：build-info 或四件不可用')];
  const results = [];
  const origin = 'http://127.0.0.1:' + ctx.port;
  const stamp = encodeURIComponent(ctx.info.buildStamp);
  const wasmUrl = origin + '/' + encodePath(ctx.info.buildPath + '/' + ctx.info.name + '.wasm') + '?v=' + stamp;

  const response = await probeHeaders(wasmUrl);
  const contentType = response.headers.get('content-type') || '';
  if (response.status === 200 && contentType.includes('application/wasm')) {
    results.push(ok('GET wasm?v=' + ctx.info.buildStamp + ' -> 200 ' + contentType));
  } else {
    results.push(fail('GET wasm 失败：status=' + response.status + '，content-type=' + (contentType || '(无)')));
  }

  const ranged = await probeBody(wasmUrl, { Range: 'bytes=0-99' });
  if (ranged.response.status === 206) results.push(ok('GET wasm 带 Range -> 206（' + ranged.body.length + ' 字节）'));
  else results.push(fail('GET wasm 带 Range 未回 206：status=' + ranged.response.status));

  const infoResponse = await probeHeaders(origin + '/build-info.json');
  const cacheControl = infoResponse.headers.get('cache-control') || '';
  if (infoResponse.status === 200 && cacheControl.includes('no-cache')) results.push(ok('GET build-info.json -> 200 no-cache'));
  else results.push(fail('GET build-info.json -> ' + infoResponse.status + ' ' + (cacheControl || '(无 cache-control)')));

  // index.html 由宿主页面提供，产物目录里出现就说明有人手拷过，会把「产物缺失」伪装成「页面正常」。
  if (existsSync(join(ctx.root, 'index.html'))) {
    results.push(warn('root 下存在 index.html：发布脚本刻意不拷，疑似有人手拷，请确认不是旧文件残留'));
  } else {
    results.push(ok('root 下无 index.html（符合发布口径）'));
  }
  return results;
}

function checkExclusions(ctx) {
  const cliDir = join(ctx.root, 'StreamingAssets', 'cli');
  if (existsSync(cliDir)) {
    // 桌面壳 exe 动辄几十 MB 且带签名问题，绝不允许混进 web 产物。
    return [fail('排除项违规：' + cliDir + ' 存在（桌面壳产物不允许进 web）')];
  }
  return [ok('排除项通过：无 StreamingAssets/cli/')];
}

/**
 * 整棵树对账，但必须剔除 `.meta`：Unity 资产侧每个文件都有 .meta（GUID 与导入设置），
 * 出包产物里不会有 —— 纳入比对就是永久 FAIL，而且会掩盖真正的数据漂移。
 * 其余普通文件（json/bin/字体/图等）一律参与，只比 json 会漏掉二进制数据被换掉的情况。
 */
function isComparedDataFile(relativePath) {
  return !relativePath.toLowerCase().endsWith('.meta');
}

function checkDataParity(ctx) {
  const results = [];
  const sourceConfig = join(ctx.repo, 'Assets', 'StreamingAssets', 'Config');
  const publishedConfig = join(ctx.root, 'StreamingAssets', 'Config');
  if (!existsSync(sourceConfig)) {
    return [warn('数据对账跳过：源目录不存在 ' + sourceConfig)];
  }
  if (!existsSync(join(sourceConfig, 'manifest.json'))) {
    results.push(warn('Assets/StreamingAssets/Config/manifest.json 缺失（G2 才产出，本期允许）'));
  }
  if (!existsSync(publishedConfig)) {
    results.push(fail('发布侧 Config 不存在：' + publishedConfig + '（数据只在站点内一份，漏拷等于页面无数据）'));
    return results;
  }
  const sourceFiles = walkFiles(sourceConfig).filter(isComparedDataFile);
  const publishedFiles = walkFiles(publishedConfig).filter(isComparedDataFile);
  if (sourceFiles.length === 0) results.push(warn('源 Config 下没有可比对的文件，数据对账无内容可验'));

  const publishedSet = new Set(publishedFiles);
  const sourceSet = new Set(sourceFiles);
  const mismatched = [];
  const missing = [];
  for (const file of sourceFiles) {
    if (!publishedSet.has(file)) {
      missing.push(file);
      continue;
    }
    const a = sha256File(join(sourceConfig, ...file.split('/')));
    const b = sha256File(join(publishedConfig, ...file.split('/')));
    if (a !== b) mismatched.push(file);
  }
  // 发布侧多出的文件是 FAIL 而不是 WARN：产物里存着源端没有的数据，页面就会读到一个
  // 「数据源里已不存在」的版本。同时这也与发布脚本的闸门一致 —— 两道门对同一份产物
  // 给出不同结论，比任何单条判据都危险。manifest.json 例外：G2 才产出，缺或多都不算漂移。
  const extra = publishedFiles.filter((file) => !sourceSet.has(file) && file !== 'manifest.json');

  if (mismatched.length > 0) results.push(fail('数据内容不一致（改数据必须重新出包）：' + briefList(mismatched)));
  if (missing.length > 0) results.push(fail('发布侧缺少数据文件：' + briefList(missing)));
  if (extra.length > 0) results.push(fail('发布侧存在源端没有的文件（页面会读到源端已不存在的数据）：' + briefList(extra)));
  if (mismatched.length === 0 && missing.length === 0 && extra.length === 0) {
    results.push(ok('数据对账一致：' + sourceFiles.length + ' 个文件（已排除 *.meta）逐文件 sha256 相等'));
  }
  return results;
}

function checkSections(ctx) {
  const results = [];
  if (!ctx.info) return [fail('分节一致性跳过：build-info 不可用')];
  if (!isObject(ctx.info.sections)) return [fail('build-info.sections 缺失或不是对象')];

  const sections = ctx.info.sections;
  const enabledKeys = Object.keys(sections).filter((key) => isObject(sections[key]) && sections[key].enabled === true);
  if (enabledKeys.length === 0) results.push(warn('sections 中没有任何 enabled:true 的分节'));

  const problems = [];
  const summary = [];
  for (const key of enabledKeys) {
    const section = sections[key];
    // base 的 path 缺省时回退到 buildPath：两处指向同一目录，属于同一事实的两种写法。
    const rawPath = typeof section.path === 'string' && section.path.length > 0
      ? section.path
      : key === 'base'
        ? ctx.info.buildPath
        : '';
    if (!rawPath) {
      problems.push('分节 ' + key + ' 启用但缺少 path，无法按前缀核对');
      continue;
    }
    const prefix = rawPath.replace(/^\/+/, '').replace(/\/+$/, '');
    const hits = ctx.rootFiles.filter((file) => file === prefix || file.startsWith(prefix + '/'));
    if (hits.length === 0) problems.push('分节 ' + key + '（path=' + rawPath + '）下找不到任何文件');
    else summary.push(key + '(' + rawPath + ') ' + hits.length + ' 个文件');

    if (key === 'aa') {
      // AA 的两份元数据缺任一，运行期就是「内容全 404」而不是「少了个包」，必须硬失败。
      for (const required of ['StreamingAssets/aa/settings.json', 'StreamingAssets/aa/catalog.json']) {
        if (!existsSync(join(ctx.root, ...required.split('/')))) problems.push('aa 启用但缺少 ' + required);
      }
    }
  }
  if (problems.length > 0) results.push(fail('分节一致性不符：' + briefList(problems, 6)));
  else results.push(ok('分节一致性通过：' + (summary.length > 0 ? summary.join('；') : '无启用分节')));
  return results;
}

const CHECKS = [
  { name: 'build-info', run: checkBuildInfo },
  { name: '四件存在性', run: checkArtifacts },
  { name: '哈希对账', run: checkHash },
  { name: '静态服务契约', run: checkServerContract, needsServer: true },
  { name: 'http 实测', run: checkHttp, needsServer: true },
  { name: '排除项', run: checkExclusions },
  { name: '数据对账', run: checkDataParity },
  { name: '分节一致性', run: checkSections },
];

// ---------------------------------------------------------------- 主流程

async function runSuite(options) {
  const root = resolve(options.root);
  const repo = resolve(options.repo);
  const ctx = { root, repo, info: null, files: null, port: 0, rootFiles: walkFiles(root) };

  console.log('[verify] root=' + root);
  console.log('[verify] repo=' + repo);

  const results = [];
  let server = null;
  try {
    for (const check of CHECKS) {
      if (check.needsServer && !server) {
        try {
          server = await startStaticServer(root, options.port ?? 0);
          ctx.port = server.port;
        } catch (error) {
          results.push(fail('静态服务起不来：' + (error instanceof Error ? error.message : String(error))));
        }
      }
      if (check.needsServer && !server) {
        results.push(fail(check.name + ' 跳过：静态服务未就绪'));
        continue;
      }
      let produced;
      try {
        produced = await check.run(ctx);
      } catch (error) {
        // 检查项内部异常一律记 FAIL 并继续，否则一条异常会吞掉后面的结论。
        produced = [fail(check.name + ' 执行异常：' + (error instanceof Error ? error.message : String(error)))];
      }
      for (const item of produced) results.push({ ...item, check: check.name });
    }

    // 端口与两条关键 URL 必须在关服务之前打印，供给人工复核。
    if (server) {
      console.log('[verify] 监听端口 ' + server.port + '（仅本机回环，验证结束即关闭）');
      if (ctx.info) {
        console.log('[verify] 复核 wasm：http://127.0.0.1:' + server.port + '/' + encodePath(ctx.info.buildPath + '/' + ctx.info.name + '.wasm') + '?v=' + encodeURIComponent(ctx.info.buildStamp));
      }
      console.log('[verify] 复核 info：http://127.0.0.1:' + server.port + '/build-info.json');
    }
  } finally {
    if (server) await server.close();
  }

  return { results, ctx };
}

function printAndCount(results) {
  let pass = 0;
  let warnCount = 0;
  let failCount = 0;
  for (const item of results) {
    console.log('[' + item.level + '] ' + (item.check ? item.check + '：' : '') + item.message);
    if (item.level === 'OK') pass += 1;
    else if (item.level === 'WARN') warnCount += 1;
    else failCount += 1;
  }
  console.log('[verify] PASS ' + pass + ' / WARN ' + warnCount + ' / FAIL ' + failCount);
  return { pass, warnCount, failCount };
}

// ---------------------------------------------------------------- 自测

function writeFixtureFile(path, bytes) {
  mkdirSync(join(path, '..'), { recursive: true });
  writeFileSync(path, bytes);
}

/** 造一套「发布正确」的假产物；stamp 用与发布脚本无关的本地实现算，检验的是哈希口径而非代码复用。 */
function buildFixture(root, repo, options) {
  const name = 'Framework';
  const buildPath = 'Build';
  const buildDir = join(root, buildPath);
  const contents = {
    'loader.js': Buffer.from('/* loader fixture */\n', 'utf8'),
    data: Buffer.from('data-fixture-bytes', 'utf8'),
    'framework.js': Buffer.from('/* framework fixture */\n', 'utf8'),
    wasm: Buffer.alloc(1024, 7),
  };
  for (const suffix of ARTIFACT_SUFFIXES) {
    // brOnly 模拟「开了压缩且只留 .br」的出包布局：loader.js 引擎不压缩，其余三件只剩 .br。
    if (options && options.brOnly && suffix !== 'loader.js') {
      writeFixtureFile(join(buildDir, name + '.' + suffix + '.br'), brotliCompressSync(contents[suffix]));
    } else {
      writeFixtureFile(join(buildDir, name + '.' + suffix), contents[suffix]);
    }
  }
  // 戳仍按「压缩前四件」算：这样这条用例考验的是验证器能不能解压后对齐口径，而不是放松判据。
  const digest = createHash('sha256');
  for (const suffix of ARTIFACT_SUFFIXES) digest.update(contents[suffix]);
  const buildStamp = digest.digest('hex').slice(0, 12);

  const buildInfo = {
    schemaVersion: 1,
    name,
    buildPath,
    buildStamp,
    sections: {
      base: { enabled: true, path: buildPath },
      aa: { enabled: false, path: 'StreamingAssets/aa' },
    },
  };
  if (options && options.tamper) {
    // 手改一字节：stamp 不动，用来验证「哈希对账」真的能抓住产物漂移。
    const wasmPath = join(buildDir, name + '.wasm');
    const mutated = Buffer.from(contents.wasm);
    mutated[0] = 8;
    writeFileSync(wasmPath, mutated);
  }
  writeFixtureFile(join(root, 'build-info.json'), Buffer.from(JSON.stringify(buildInfo, null, 2) + '\n', 'utf8'));

  // 数据只放一份在站点内：source 与 published 必须逐字节一致。
  const configBytes = JSON.stringify({ schemaVersion: 1, clips: [{ id: 'demo' }] }, null, 2) + '\n';
  writeFixtureFile(join(repo, 'Assets', 'StreamingAssets', 'Config', 'content', 'crane.json'), Buffer.from(configBytes, 'utf8'));
  writeFixtureFile(join(repo, 'Assets', 'StreamingAssets', 'Config', 'manifest.json'), Buffer.from('{"schemaVersion":1}\n', 'utf8'));
  writeFixtureFile(join(root, 'StreamingAssets', 'Config', 'content', 'crane.json'), Buffer.from(configBytes, 'utf8'));
  writeFixtureFile(join(root, 'StreamingAssets', 'Config', 'manifest.json'), Buffer.from('{"schemaVersion":1}\n', 'utf8'));

  if (options && options.excluded) {
    writeFixtureFile(join(root, 'StreamingAssets', 'cli', 'f.bin'), Buffer.from('exe', 'utf8'));
  }
  return { buildStamp };
}

async function runSelfTest() {
  const base = join(tmpdir(), 'verify-webgl-selftest-' + process.pid + '-' + Date.now());
  const repo = join(base, 'fake-repo');
  const goodRoot = join(base, 'good-root');
  const badRoot = join(base, 'bad-root');
  const brRoot = join(base, 'br-root');
  // 第四条用例用独立 repo：数据漂移会污染共用 repo，导致其它用例连带 FAIL。
  const repoStrict = join(base, 'fake-repo-strict');
  const strictRoot = join(base, 'strict-root');
  let failures = 0;

  try {
    buildFixture(goodRoot, repo, {});
    buildFixture(badRoot, repo, { tamper: true, excluded: true });
    buildFixture(brRoot, repo, { brOnly: true });
    buildFixture(strictRoot, repoStrict, {});
    // 源端多一个二进制与一个 .meta，产物里都没有：
    // a.bin 必须被判缺失（整树比对），a.json.meta 必须被忽略（Unity 独有，产物不会带）。
    writeFixtureFile(join(repoStrict, 'Assets', 'StreamingAssets', 'Config', 'content', 'a.bin'), Buffer.from([0, 1, 2, 3]));
    writeFixtureFile(
      join(repoStrict, 'Assets', 'StreamingAssets', 'Config', 'content', 'a.json.meta'),
      Buffer.from('fileFormatVersion: 2\nguid: 1\n', 'utf8'),
    );
    // 反方向：产物里多一个源端没有的文件，必须 FAIL（旧残留会让页面读到已删数据）。
    writeFixtureFile(join(strictRoot, 'StreamingAssets', 'Config', 'content', 'stale.bin'), Buffer.from([9, 9]));

    console.log('[self-test] 用例 1/4：正确产物（期望 0 FAIL）');
    const good = await runSuite({ root: goodRoot, repo, port: 0 });
    const goodCounts = printAndCount(good.results);
    if (goodCounts.failCount !== 0) {
      failures += 1;
      console.log('[FAIL] self-test：正确产物出现 ' + goodCounts.failCount + ' 条 FAIL');
    } else {
      console.log('[OK] self-test：正确产物 0 FAIL');
    }

    console.log('[self-test] 用例 2/4：篡改产物（改 wasm 一字节 + 塞 StreamingAssets/cli/f.bin，期望 >= 2 FAIL）');
    const bad = await runSuite({ root: badRoot, repo, port: 0 });
    const badCounts = printAndCount(bad.results);
    const hashFailed = bad.results.some((item) => item.check === '哈希对账' && item.level === 'FAIL');
    const exclusionFailed = bad.results.some((item) => item.check === '排除项' && item.level === 'FAIL');
    if (badCounts.failCount < 2) {
      failures += 1;
      console.log('[FAIL] self-test：篡改产物只出 ' + badCounts.failCount + ' 条 FAIL，判定力不足');
    } else if (!hashFailed || !exclusionFailed) {
      failures += 1;
      console.log('[FAIL] self-test：篡改产物未同时触发哈希对账与排除项（hash=' + hashFailed + ' exclude=' + exclusionFailed + '）');
    } else {
      console.log('[OK] self-test：篡改产物触发 ' + badCounts.failCount + ' 条 FAIL，含哈希对账与排除项');
    }

    console.log('[self-test] 用例 3/4：仅 .br 布局（哈希应能解压对齐；纯 http 直取 .wasm 必然 404）');
    const br = await runSuite({ root: brRoot, repo, port: 0 });
    const brCounts = printAndCount(br.results);
    const brHashOk = br.results.some((item) => item.check === '哈希对账' && item.level === 'OK');
    const brWasmMissing = br.results.some(
      (item) => item.check === 'http 实测' && item.level === 'FAIL' && item.message.includes('wasm'),
    );
    if (!brHashOk) {
      failures += 1;
      console.log('[FAIL] self-test：仅 .br 布局下哈希没能按解压后字节对齐');
    } else if (!brWasmMissing) {
      // 若这一步不 FAIL，说明我的服务偷偷把 .br 当成 .wasm 发了，那是在伪造托管行为，必须报警。
      failures += 1;
      console.log('[FAIL] self-test：仅 .br 布局下未报出 .wasm 直取失败，静态服务可能伪造了内容协商');
    } else {
      console.log('[OK] self-test：仅 .br 布局哈希对齐，且如预期报出 ' + brCounts.failCount + ' 条 FAIL（依赖托管端 br_static 内容协商）');
    }

    console.log('[self-test] 用例 4/4：整树对账（源端多 a.bin 与 a.json.meta，产物多 stale.bin）');
    const strict = await runSuite({ root: strictRoot, repo: repoStrict, port: 0 });
    const strictCounts = printAndCount(strict.results);
    const dataFails = strict.results.filter((item) => item.check === '数据对账' && item.level === 'FAIL');
    const namesBin = dataFails.some((item) => item.message.includes('a.bin'));
    const namesStale = dataFails.some((item) => item.message.includes('stale.bin'));
    // .meta 参与比对就会出现永久 FAIL，这里必须一条都不提；否则说明剔除没生效。
    const mentionsMeta = strict.results.some((item) => item.level !== 'OK' && item.message.includes('.meta'));
    if (dataFails.length !== 2 || !namesBin || !namesStale) {
      failures += 1;
      console.log(
        '[FAIL] self-test：整树对账未按预期报 a.bin + stale.bin（dataFails=' + dataFails.length +
          ' namesBin=' + namesBin + ' namesStale=' + namesStale + '）',
      );
    } else if (mentionsMeta) {
      failures += 1;
      console.log('[FAIL] self-test：*.meta 参与了比对（应被剔除）');
    } else if (strictCounts.failCount !== 2) {
      failures += 1;
      console.log('[FAIL] self-test：整树对账用例出现 ' + strictCounts.failCount + ' 条 FAIL，期望恰好 2 条');
    } else {
      console.log('[OK] self-test：a.bin 判缺失、stale.bin 判多出、*.meta 未参与，恰好 2 条 FAIL');
    }

    // 自测只能碰 os.tmpdir()，绝不允许把真实 web/public 写脏：默认 root 在自测分支里根本不会被求值。
    console.log('[self-test] 结论：' + (failures === 0 ? '通过' : failures + ' 条断言失败'));
  } finally {
    rmSync(base, { recursive: true, force: true });
  }
  return failures === 0 ? 0 : 1;
}

// ---------------------------------------------------------------- 入口

const options = parseArgs(process.argv.slice(2));

// 退出码一律走 process.exitCode，绝不显式 process.exit()。
// WHY：退出时 server 的 socket 关闭与 undici 的 async handle 可能仍在收尾，硬退会让 Windows libuv
// 触发 `Assertion failed: !(handle->flags & UV_HANDLE_CLOSING)`（0xC0000409），CI 直接判失败。
// 交给事件循环自然排空，退出码就是这里设的值；有 FAIL 时仍是 1。
if (options.selfTest) {
  process.exitCode = await runSelfTest();
} else {
  const repoPath = options.repo ? resolve(options.repo) : REPO_ROOT;
  const rootPath = options.root ? resolve(repoPath, options.root) : resolve(repoPath, DEFAULT_ROOT);
  const { results } = await runSuite({ root: rootPath, repo: repoPath, port: options.port });
  const counts = printAndCount(results);
  process.exitCode = counts.failCount > 0 ? 1 : 0;
}
