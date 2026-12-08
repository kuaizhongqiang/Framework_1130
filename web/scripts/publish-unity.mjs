// 把 Unity WebGL 出包产物发布到 web/public/unity/framework，并生成 build-info.json。
// 为什么用 Node 而不是 PowerShell：rm -rf / sha256 / 递归拷贝在 Windows shell 下都不可移植，
// 而 Node 是工程既有运行时，零依赖即可覆盖，脚本可被 CI 与本地以同一份字节执行。
//
// 用法（默认值即下方 DEFAULTS）：
//   node web/scripts/publish-unity.mjs [--src BuildTools/WebGL] [--dst web/public/unity/framework]
//                                      [--key framework] [--data-src Assets/StreamingAssets/Config]
//                                      [--self-test]
// 退出码：0 成功（允许 WARN）；1 任一 FAIL。

import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import os from 'node:os';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';

// 脚本位于 <repo>/web/scripts/，故上跳三层拿到仓库根；所有相对参数都相对它解析，
// 这样从任意 cwd 调用结果一致（CI 与编辑器终端不在同一目录）。
const ROOT = path.dirname(path.dirname(path.dirname(fileURLToPath(import.meta.url))));

const DEFAULTS = {
  src: 'BuildTools/WebGL',
  dst: 'web/public/unity/framework',
  key: 'framework',
  dataSrc: 'Assets/StreamingAssets/Config',
};

const ARG_KEYS = {
  '--src': 'src',
  '--dst': 'dst',
  '--key': 'key',
  '--data-src': 'dataSrc',
};

// base 段要搬的三块；index.html 刻意不在其中（页面壳归 web 自己，Unity 那套模板页不进站点）。
const BASE_COPY_PATHS = ['Build', 'TemplateData', 'StreamingAssets'];
// StreamingAssets/cli 是桌面壳的 EXE 与运行文件，进 web 只白涨几十 MB，还会被静态服务对外提供。
const BASE_EXCLUDE_PATHS = ['StreamingAssets/cli'];

// 分节描述表是唯一的扩展点：新增一段（如真正独立的 AssetBundle）只需往数组加一项 + 写一个 detect 函数，
// 主流程不出现任何 AA/AB 字面量。
const SECTIONS = [
  {
    name: 'base',
    required: true,
    detect: detectBase,
    copyPaths: BASE_COPY_PATHS,
    exclude: BASE_EXCLUDE_PATHS,
  },
  {
    name: 'aa',
    required: false,
    detect: detectAA,
    // 本期的 Addressables 就嵌在 StreamingAssets/aa 里，已随 base 拷过，故不再单独搬。
    copyPaths: [],
    exclude: [],
  },
  {
    name: 'ab',
    required: false,
    detect: detectAB,
    copyPaths: [],
    exclude: [],
  },
];

const ARTIFACT_KINDS = [
  { kind: 'loader', ext: '.loader.js' },
  { kind: 'data', ext: '.data' },
  { kind: 'framework', ext: '.framework.js' },
  { kind: 'wasm', ext: '.wasm' },
];
// Unity 压缩格式会把 .data/.framework.js/.wasm 存成 .br/.gz 变体，判定必须容忍。
const COMPRESSION_SUFFIXES = ['', '.br', '.gz'];

// ---------------------------------------------------------------------------
// 通用小工具
// ---------------------------------------------------------------------------

function toPosix(value) {
  return value.split(path.sep).join('/');
}

function isDir(absPath) {
  try {
    return fs.statSync(absPath).isDirectory();
  } catch {
    return false;
  }
}

function isInside(child, parent) {
  const rel = path.relative(parent, child);
  return rel !== '' && !rel.startsWith('..') && !path.isAbsolute(rel);
}

/** 仓库内路径显示成相对形式，仓库外保持绝对，便于阅读日志。 */
function display(absPath) {
  return isInside(absPath, ROOT) ? toPosix(path.relative(ROOT, absPath)) : toPosix(absPath);
}

function mb(bytes) {
  return (bytes / 1024 / 1024).toFixed(1);
}

function sumBytes(files) {
  let total = 0;
  for (const file of files) total += file.size;
  return total;
}

function sha256File(absPath) {
  const hash = crypto.createHash('sha256');
  hash.update(fs.readFileSync(absPath));
  return hash.digest('hex');
}

/**
 * 压缩格式（Brotli/Gzip）开启时 Unity 只留 .br/.gz，磁盘上没有原始字节。
 * 对账方（web/scripts/verify-webgl.mjs）按解压后字节算哈希，这里必须同样解压，
 * 否则同一份产物在「配了/没配压缩」两种出包设置下会得出不同 buildStamp，页面缓存键随之漂移。
 */
function readStampBytes(absPath) {
  const raw = fs.readFileSync(absPath);
  if (!absPath.endsWith('.br') && !absPath.endsWith('.gz')) return raw;
  try {
    return absPath.endsWith('.br') ? zlib.brotliDecompressSync(raw) : zlib.gunzipSync(raw);
  } catch {
    // 解压失败说明产物本身坏了：退回归档字节，让对账方报不一致，比在这里静默放行安全。
    return raw;
  }
}

/**
 * buildStamp = sha256(四件原始字节按固定顺序拼接) 的 hex 前 12 位。
 * 顺序固定 loader.js -> data -> framework.js -> wasm，不排序、不加文件名/换行/时间戳：
 * 这个值是页面 ?v= 的缓存键，且要与外部对账实现逐字节对齐，任何装饰都会让两边算出不同的戳。
 */
function stampOfFiles(absPaths) {
  const hash = crypto.createHash('sha256');
  for (const absPath of absPaths) hash.update(readStampBytes(absPath));
  return hash.digest('hex').slice(0, 12);
}

function walkFiles(absDir) {
  const out = [];
  const stack = [''];
  while (stack.length > 0) {
    const rel = stack.pop();
    const dir = rel ? path.join(absDir, rel) : absDir;
    let entries = [];
    try {
      entries = fs.readdirSync(dir, { withFileTypes: true });
    } catch {
      continue;
    }
    for (const entry of entries) {
      const childRel = rel ? path.join(rel, entry.name) : entry.name;
      if (entry.isDirectory()) stack.push(childRel);
      else if (entry.isFile()) out.push({ rel: toPosix(childRel), abs: path.join(absDir, childRel) });
    }
  }
  out.sort((a, b) => (a.rel < b.rel ? -1 : 1));
  return out;
}

function isExcludedRel(relPath, excludedRelSet) {
  for (const excluded of excludedRelSet) {
    if (relPath === excluded || relPath.startsWith(`${excluded}/`)) return true;
  }
  return false;
}

/**
 * 收集若干 src 相对目录下的全部文件（带排除），返回 posix 相对路径。
 * 探测与拷贝共用它，保证「探测到的文件数」就是「实际会被拷的文件数」。
 */
function collectFiles(absRoot, relPaths, excludeRelPaths = []) {
  const excluded = new Set(excludeRelPaths.map(toPosix));
  const files = [];
  for (const rel of relPaths) {
    const startRel = toPosix(rel);
    const startAbs = startRel ? path.join(absRoot, ...startRel.split('/')) : absRoot;
    if (!isDir(startAbs)) continue;
    for (const file of walkFiles(startAbs)) {
      const relInRoot = startRel ? `${startRel}/${file.rel}` : file.rel;
      if (isExcludedRel(relInRoot, excluded)) continue;
      let size = 0;
      try {
        size = fs.statSync(file.abs).size;
      } catch {
        size = 0;
      }
      files.push({ rel: relInRoot, abs: file.abs, size });
    }
  }
  files.sort((a, b) => (a.rel < b.rel ? -1 : 1));
  return files;
}

// ---------------------------------------------------------------------------
// base 四件探测
// ---------------------------------------------------------------------------

function resolveArtifactFile(buildDir, prefix, ext) {
  for (const suffix of COMPRESSION_SUFFIXES) {
    const abs = path.join(buildDir, `${prefix}${ext}${suffix}`);
    if (fs.existsSync(abs) && isDir(abs) === false) return abs;
  }
  return null;
}

/** 前缀只能从 Build/*.wasm 推导：Unity 的 Product Name 与文件名不必一致，文件名才是事实。 */
function listBuildPrefixes(buildDir) {
  let names = [];
  try {
    names = fs.readdirSync(buildDir);
  } catch {
    return [];
  }
  const prefixes = new Set();
  for (const name of names) {
    const match = /^(.+?)\.wasm(?:\.br|\.gz)?$/.exec(name);
    if (match) prefixes.add(match[1]);
  }
  return [...prefixes].sort();
}

function resolveArtifacts(buildDir) {
  const prefixes = listBuildPrefixes(buildDir);
  if (prefixes.length === 0) {
    return { prefix: null, artifacts: [], missing: ['Build/<prefix>.wasm'], stamp: null };
  }
  let best = null;
  for (const prefix of prefixes) {
    const artifacts = [];
    const missing = [];
    for (const kind of ARTIFACT_KINDS) {
      const abs = resolveArtifactFile(buildDir, prefix, kind.ext);
      if (abs) artifacts.push({ kind: kind.kind, name: `${prefix}${kind.ext}`, abs });
      else missing.push(`${prefix}${kind.ext}`);
    }
    const candidate = { prefix, artifacts, missing: missing.map(toPosix) };
    if (best === null || candidate.missing.length < best.missing.length) best = candidate;
    if (candidate.missing.length === 0) break;
  }
  // ARTIFACT_KINDS 的顺序就是戳的拼接顺序（loader -> data -> framework -> wasm），不要重排。
  best.stamp = best.missing.length === 0 ? stampOfFiles(best.artifacts.map((item) => item.abs)) : null;
  return best;
}

// ---------------------------------------------------------------------------
// 分节探测
// ---------------------------------------------------------------------------

function detectBase(srcDir) {
  if (!isDir(srcDir)) {
    return { enabled: false, path: null, files: 0, bytes: 0, stamp: null, prefix: null, missing: [display(srcDir)] };
  }
  const resolved = resolveArtifacts(path.join(srcDir, 'Build'));
  const payload = collectFiles(srcDir, BASE_COPY_PATHS, BASE_EXCLUDE_PATHS);
  return {
    enabled: resolved.missing.length === 0,
    path: 'Build',
    files: payload.length,
    bytes: sumBytes(payload),
    stamp: resolved.stamp,
    prefix: resolved.prefix,
    missing: resolved.missing,
    // 保留四件的落位（含 .br/.gz 变体名），压缩托管提示与排障都要用到。
    artifacts: resolved.artifacts,
  };
}

/** aa = Addressables：本期的 settings.json / catalog.json / *.bundle 都躺在 StreamingAssets/aa 下。 */
function detectAA(srcDir) {
  const aaDir = path.join(srcDir, 'StreamingAssets', 'aa');
  if (!isDir(aaDir)) {
    return { enabled: false, path: null, files: 0, bytes: 0, stamp: null, missing: ['StreamingAssets/aa'] };
  }
  const files = collectFiles(aaDir, ['']);
  const names = new Set(files.map((file) => file.rel));
  const hasSettings = names.has('settings.json');
  const hasCatalog = names.has('catalog.json');
  // 只看 settings/catalog：只有 *.bundle 没有 catalog 的目录加载不了，判 enabled 只会让对账方 FAIL。
  // 对账方（verify-webgl.mjs）的判据是「aa enabled 则 settings.json 与 catalog.json 必须同时存在」，
  // 这里让「不完整」直接落成 disabled + WARN，两边口径一致。
  const enabled = hasSettings && hasCatalog;
  const missing = [];
  if (!hasSettings) missing.push('settings.json');
  if (!hasCatalog) missing.push('catalog.json');
  return {
    enabled,
    path: 'StreamingAssets/aa',
    files: files.length,
    bytes: sumBytes(files),
    stamp: enabled ? stampOfFiles(files.map((file) => file.abs)) : null,
    missing: enabled ? [] : missing,
  };
}

/**
 * ab = 独立 AssetBundle 段，本期不存在，故恒为 disabled。
 * 等 AB 段真出现时，把下面改成探测它的根目录（用 collectFiles 统计），并在 SECTIONS.ab.copyPaths 填路径。
 */
function detectAB() {
  return { enabled: false, path: null, files: 0, bytes: 0, stamp: null, missing: [], note: '本期无独立 AssetBundle 段' };
}

// ---------------------------------------------------------------------------
// 数据代际闸门
// ---------------------------------------------------------------------------

/**
 * 数据对账的比对集合：整棵树的所有普通文件，排除 `*.meta`。
 * 为什么只排 .meta：数据源在 Assets/StreamingAssets 下由 Unity 纳管、每个文件都带 .meta，
 * 而出包产物永远不带 .meta —— 纳入比对会让发布永久 FAIL，且它与「数据是否一致」无关。
 * 其余类型（.bin/.csv/图片…）必须参与：页面将来读的不一定只有 json。
 */
function collectComparableFiles(dir) {
  const map = new Map();
  if (!isDir(dir)) return map;
  for (const file of walkFiles(dir)) {
    if (/\.meta$/i.test(file.rel)) continue;
    map.set(file.rel, file);
  }
  return map;
}

function readManifestVersion(absPath) {
  if (!absPath) return null;
  try {
    const value = JSON.parse(fs.readFileSync(absPath, 'utf8'));
    return typeof value.dataVersion === 'string' && value.dataVersion.length > 0 ? value.dataVersion : null;
  } catch {
    return null;
  }
}

/**
 * 页面与 Unity 读同一份数据，发布不拷数据，所以产物里那份副本必须与数据源逐字节一致。
 * 一旦不一致就说明「改完数据没重新出包」，页面会拿到新数据、Unity 拿旧数据，两边对不上。
 */
function checkDataGate(dataSrcDir, shippedConfigDir) {
  const skipped = (reason) => ({ status: 'skipped', reason, diffs: [], srcCount: 0, dataVersion: null, manifestMissing: false });
  // 数据侧没有源可对：信息不足，只 WARN（数据还没开始写时不该阻断出包）。
  if (!isDir(dataSrcDir)) return skipped(`--data-src 不存在，跳过数据对账：${display(dataSrcDir)}`);
  const srcFiles = collectComparableFiles(dataSrcDir);
  if (srcFiles.size === 0) {
    return skipped(`--data-src 里没有可比对的普通文件（已排除 *.meta），跳过数据对账：${display(dataSrcDir)}`);
  }
  // 但「数据源有文件、产物里连 Config 目录都没有」不是信息不足而是硬故障：
  // 发布后页面在 unity/framework/StreamingAssets/Config 下会 404，一个数据文件都读不到。
  if (!isDir(shippedConfigDir)) {
    return {
      status: 'fail',
      reason: '',
      diffs: ['产物里没有 StreamingAssets/Config（发布后页面读不到任何数据）'],
      srcCount: srcFiles.size,
      dataVersion: null,
      manifestMissing: false,
    };
  }

  const shippedFiles = collectComparableFiles(shippedConfigDir);
  const diffs = [];

  for (const [rel, file] of srcFiles) {
    const shipped = shippedFiles.get(rel);
    if (!shipped) {
      diffs.push(`${rel}（产物缺失）`);
      continue;
    }
    if (sha256File(file.abs) !== sha256File(shipped.abs)) diffs.push(`${rel}（sha256 不一致）`);
  }
  // 产物里带着数据源没有的文件，说明出包时用的是旧数据，同样属于代际漂移。
  // manifest.json 例外：G2 才产出，缺或多都只 WARN，不阻断发布。
  for (const rel of shippedFiles.keys()) {
    if (srcFiles.has(rel)) continue;
    if (rel === 'manifest.json') continue;
    diffs.push(`${rel}（产物中多余）`);
  }

  const dataVersion =
    readManifestVersion(shippedFiles.get('manifest.json')?.abs) ?? readManifestVersion(srcFiles.get('manifest.json')?.abs);

  return {
    status: diffs.length > 0 ? 'fail' : 'ok',
    reason: '',
    diffs,
    srcCount: srcFiles.size,
    dataVersion,
    manifestMissing: !shippedFiles.has('manifest.json'),
  };
}

// ---------------------------------------------------------------------------
// 版本号
// ---------------------------------------------------------------------------

function readBundleVersion() {
  const file = path.join(ROOT, 'ProjectSettings', 'ProjectSettings.asset');
  try {
    const text = fs.readFileSync(file, 'utf8');
    // 只认行首缩进 + bundleVersion:，避免误吃 visionOSBundleVersion / expectedBundleIdentifier。
    const match = /^\s*bundleVersion:[ \t]*(\S+)[ \t]*$/m.exec(text);
    if (match && match[1]) return match[1];
  } catch {
    // 不是 Unity 工程也允许跑发布（自测就发生在临时目录），版本退回 0.0.0。
  }
  return '0.0.0';
}

// ---------------------------------------------------------------------------
// 主流程
// ---------------------------------------------------------------------------

/**
 * 核心发布逻辑，纯函数式：只返回结果，不打印、不退出。
 * 这样 --self-test 可以用临时目录反复调用同一份代码，且绝不碰真实的 web/public。
 */
function publish(options) {
  const lines = [];
  const failures = [];
  const warnings = [];
  const emit = (tag, message) => {
    lines.push(`[${tag}] ${message}`);
    if (tag === 'FAIL') failures.push(message);
    if (tag === 'WARN') warnings.push(message);
  };

  const srcDir = path.resolve(ROOT, options.src);
  const dstDir = path.resolve(ROOT, options.dst);
  const dataSrcDir = path.resolve(ROOT, options.dataSrc);

  const done = (extra) => ({ ok: failures.length === 0, lines, failures, warnings, ...extra });

  // --dst 会被整体删除，先挡住几个「删了会心疼」的位置。
  if (dstDir === path.resolve(ROOT) || isInside(ROOT, dstDir)) {
    emit('FAIL', `拒绝发布：--dst 指向仓库根或其父目录（${display(dstDir)}）`);
    return done({});
  }
  if (isInside(dstDir, srcDir) || isInside(srcDir, dstDir)) {
    emit('FAIL', `拒绝发布：--src 与 --dst 互相包含（${display(srcDir)} / ${display(dstDir)}）`);
    return done({});
  }
  if (!isDir(srcDir)) {
    emit('FAIL', `源目录不存在：${display(srcDir)}（先出包，或改 --src）`);
    return done({});
  }

  // 1) 分节探测。必需分节不完整就直接退出，不白清一次 dst。
  const detected = new Map();
  for (const section of SECTIONS) {
    const info = section.detect(srcDir);
    detected.set(section.name, info);
    if (section.required && !info.enabled) {
      emit('FAIL', `必需分节 ${section.name} 不完整，缺：${info.missing.join(' / ')}`);
    } else if (!info.enabled && info.missing.length > 0) {
      // 可选分节半成品（如 aa 只有 bundle 没有 catalog）按未启用处理，只 WARN，不阻断发布。
      emit('WARN', `分节 ${section.name} 不完整（缺 ${info.missing.join(' / ')}），按未启用处理`);
    }
  }
  const base = detected.get('base');
  if (!base.enabled) {
    emit('FAIL', 'base 四件不齐（loader/data/framework/wasm），未发布，--dst 未改动');
    return done({});
  }
  emit('OK', `产物前缀=${base.prefix}（由 Build/*.wasm 推导）`);

  // 压缩产物发布本身没问题，但托管端必须做内容协商（nginx 的 brotli_static/gzip_static）；
  // 若托管端只是按扩展名发文件，`/Build/x.data` 会 404，页面加载失败极易被误判成缓存或路径问题。
  const compressedArtifacts = (base.artifacts ?? [])
    .filter((item) => item.abs.endsWith('.br') || item.abs.endsWith('.gz'))
    .map((item) => path.basename(item.abs));
  if (compressedArtifacts.length > 0) {
    emit(
      'WARN',
      `Build 含压缩产物（${compressedArtifacts.join(', ')}）：托管端需开 brotli_static/gzip_static 并按扩展名映射，纯 Node 静态服务会 404`,
    );
  }

  // 2) 清空 dst 再重建：残留的旧文件会被静态服务继续对外提供，比缺文件更难查。
  fs.rmSync(dstDir, { recursive: true, force: true });
  fs.mkdirSync(dstDir, { recursive: true });
  emit('PUBLISH', `清空 ${display(dstDir)}`);

  // 3) 按分节拷贝，排除项在 copyPaths 内生效。
  const copied = new Map();
  for (const section of SECTIONS) {
    const info = detected.get(section.name);
    if (!info.enabled || section.copyPaths.length === 0) {
      copied.set(section.name, null);
      continue;
    }
    for (const excludedRel of section.exclude) {
      const excludedAbs = path.join(srcDir, ...toPosix(excludedRel).split('/'));
      if (fs.existsSync(excludedAbs)) {
        emit('WARN', `已排除 ${excludedRel}（桌面壳产物，进 web 只白涨体积并被静态服务对外提供）`);
      }
    }
    const files = collectFiles(srcDir, section.copyPaths, section.exclude);
    for (const file of files) {
      const target = path.join(dstDir, ...file.rel.split('/'));
      fs.mkdirSync(path.dirname(target), { recursive: true });
      fs.copyFileSync(file.abs, target);
    }
    const bytes = sumBytes(files);
    copied.set(section.name, { files: files.length, bytes });
    emit('PUBLISH', `${section.name}: ${section.copyPaths.join(' + ')} 共 ${files.length} 文件 / ${mb(bytes)} MB`);
  }

  // 4) 数据代际闸门。
  const gate = checkDataGate(dataSrcDir, path.join(dstDir, 'StreamingAssets', 'Config'));
  if (gate.status === 'fail') {
    emit('FAIL', `数据代际不一致（${gate.diffs.length} 项）：${gate.diffs.join('; ')}`);
    emit('FAIL', '改完数据要重新出包（发布只搬运 Unity 自带的那份数据副本）');
  } else if (gate.status === 'skipped') {
    emit('WARN', gate.reason);
  } else {
    const versionNote = gate.dataVersion ? `，dataVersion=${gate.dataVersion}` : '';
    emit('OK', `数据对账通过：${gate.srcCount} 个文件与产物逐字节一致（已排除 *.meta）${versionNote}`);
  }
  if (gate.status === 'ok' && gate.manifestMissing) {
    // 只在「数据已经对账通过」时才提这条：gate 已经 FAIL 时它只是噪音。
    emit('WARN', 'StreamingAssets/Config/manifest.json 未产出（G2 才有），dataVersion 记 null');
  }
  for (const section of SECTIONS) {
    const info = detected.get(section.name);
    if (info.enabled && info.missing.length > 0) {
      emit('WARN', `分节 ${section.name} 已启用但缺 ${info.missing.join(' / ')}`);
    }
  }

  // 5) build-info.json：页面 loader 只信任 name/buildPath/buildStamp，其余字段供 AA/AB 消费者使用。
  // 逐字段白名单重建，绝不 spread detect 结果：detect 里带 abs 绝对路径，漏进去等于把本机盘符发布到站点。
  const sections = {};
  for (const section of SECTIONS) {
    const info = detected.get(section.name);
    const copy = copied.get(section.name);
    const files = copy ? copy.files : info.files;
    const bytes = copy ? copy.bytes : info.bytes;
    let stamp = info.stamp;
    if (section.name === 'base') stamp = base.stamp;
    sections[section.name] = {
      enabled: info.enabled,
      // path 是对账方定位该段文件的唯一依据（base 用不到，但统一给出更省事）。
      path: info.enabled ? info.path : null,
      files,
      bytes,
      stamp: info.enabled ? stamp : null,
    };
  }

  const buildInfo = {
    schemaVersion: 1,
    key: options.key,
    publishedAt: new Date().toISOString(),
    name: base.prefix,
    buildPath: 'Build',
    buildStamp: base.stamp,
    version: readBundleVersion(),
    dataVersion: gate.dataVersion ?? null,
    dataFiles: gate.srcCount,
    sections,
  };
  const infoPath = path.join(dstDir, 'build-info.json');
  fs.writeFileSync(infoPath, `${JSON.stringify(buildInfo, null, 2)}\n`, 'utf8');
  emit('PUBLISH', `写入 ${display(infoPath)}`);

  // 6) 汇总。
  const all = collectFiles(dstDir, ['']);
  const totalBytes = sumBytes(all);
  const sectionLine = SECTIONS.map((section) => `${section.name}=${sections[section.name].enabled ? 'on' : 'off'}`).join(' ');
  emit('OK', `产物前缀=${buildInfo.name} 版本=${buildInfo.version} buildStamp=${buildInfo.buildStamp}`);
  emit('OK', `分节 ${sectionLine}`);
  emit('OK', `${display(dstDir)} 共 ${all.length} 文件 / ${mb(totalBytes)} MB`);

  return done({ buildInfo, sections, gate });
}

// ---------------------------------------------------------------------------
// 自测
// ---------------------------------------------------------------------------

function writeFixture(src, data) {
  const put = (rel, content) => {
    const abs = path.join(src, ...rel.split('/'));
    fs.mkdirSync(path.dirname(abs), { recursive: true });
    fs.writeFileSync(abs, content, 'utf8');
  };
  put('index.html', '<!doctype html><title>unity template</title>\n');
  put('Build/framework.loader.js', 'var createUnityInstance = function () {};\n');
  put('Build/framework.data', 'data-bytes\n');
  put('Build/framework.framework.js', 'framework-bytes\n');
  put('Build/framework.wasm', 'wasm-bytes\n');
  put('TemplateData/style.css', 'body { margin: 0; }\n');
  put('StreamingAssets/Config/a.json', '{"k":1}\n');
  put('StreamingAssets/aa/settings.json', '{"keys":[]}\n');
  put('StreamingAssets/aa/catalog.json', '{"m":{}}\n');
  put('StreamingAssets/aa/sample.bundle', 'bundle-bytes\n');
  put('StreamingAssets/cli/f.bin', 'exe-bytes\n');

  fs.mkdirSync(data, { recursive: true });
  fs.writeFileSync(path.join(data, 'a.json'), '{"k":1}\n', 'utf8');
}

function readJsonFile(absPath) {
  return JSON.parse(fs.readFileSync(absPath, 'utf8'));
}

function runSelfTest() {
  const problems = [];
  let total = 0;
  const check = (label, condition, detail) => {
    total += 1;
    if (!condition) problems.push(detail ? `${label}（${detail}）` : label);
  };

  let tmp = '';
  try {
    tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'publish-unity-'));
    const src = path.join(tmp, 'BuildTools', 'WebGL');
    const data = path.join(tmp, 'data');
    writeFixture(src, data);

    const dst = path.join(tmp, 'out1');
    const first = publish({ src, dst, key: 'framework', dataSrc: data });
    check('首次发布应成功', first.ok, first.failures.join('; '));
    check('index.html 不应被拷', !fs.existsSync(path.join(dst, 'index.html')));
    check('StreamingAssets/cli 应被排除', !fs.existsSync(path.join(dst, 'StreamingAssets', 'cli')), '产物里仍有 cli');
    check(
      'cli 排除应给 WARN',
      first.warnings.some((warning) => warning.includes('StreamingAssets/cli')),
      first.warnings.join('; '),
    );

    const info = readJsonFile(path.join(dst, 'build-info.json'));
    check('schemaVersion 应为 1', info.schemaVersion === 1, String(info.schemaVersion));
    check('buildStamp 应为 12 位十六进制', /^[0-9a-f]{12}$/.test(String(info.buildStamp)), String(info.buildStamp));
    check('sections.base.stamp 应等于 buildStamp', info.sections?.base?.stamp === info.buildStamp);
    check('aa 分节应 enabled', info.sections?.aa?.enabled === true);
    check('aa 分节应统计到文件', (info.sections?.aa?.files ?? 0) >= 3, String(info.sections?.aa?.files));
    check('ab 分节应 disabled', info.sections?.ab?.enabled === false);
    check('dataFiles 应等于数据源 json 数', info.dataFiles === 1, String(info.dataFiles));
    check('name 应保留（loader 在用）', info.name === 'framework', String(info.name));
    check('buildPath 应保留（loader 在用）', info.buildPath === 'Build', String(info.buildPath));
    check('dataVersion 缺 manifest 时应为 null', info.dataVersion === null, String(info.dataVersion));
    check('aa 分节应给出 path', info.sections?.aa?.path === 'StreamingAssets/aa', String(info.sections?.aa?.path));

    // 独立重算戳：loader -> data -> framework -> wasm 原始字节拼接，锁定与对账方的对账口径。
    const expectedStamp = crypto
      .createHash('sha256')
      .update(fs.readFileSync(path.join(src, 'Build', 'framework.loader.js')))
      .update(fs.readFileSync(path.join(src, 'Build', 'framework.data')))
      .update(fs.readFileSync(path.join(src, 'Build', 'framework.framework.js')))
      .update(fs.readFileSync(path.join(src, 'Build', 'framework.wasm')))
      .digest('hex')
      .slice(0, 12);
    check('buildStamp 应等于四件按固定顺序拼接的哈希', info.buildStamp === expectedStamp, `${info.buildStamp} != ${expectedStamp}`);

    const dst2 = path.join(tmp, 'out2');
    publish({ src, dst: dst2, key: 'framework', dataSrc: data });
    const info2 = readJsonFile(path.join(dst2, 'build-info.json'));
    check('两次发布 buildStamp 应稳定', info.buildStamp === info2.buildStamp, `${info.buildStamp} != ${info2.buildStamp}`);

    // 只留 .br 变体：戳必须仍基于解压后的四件，否则与对账方算出的值对不上。
    const srcBr = path.join(tmp, 'BuildTools', 'WebGL-br');
    fs.cpSync(src, srcBr, { recursive: true });
    const dataAbs = path.join(srcBr, 'Build', 'framework.data');
    const rawData = fs.readFileSync(dataAbs);
    fs.rmSync(dataAbs);
    fs.writeFileSync(`${dataAbs}.br`, zlib.brotliCompressSync(rawData));
    const dst5 = path.join(tmp, 'out5');
    const compressed = publish({ src: srcBr, dst: dst5, key: 'framework', dataSrc: data });
    check('仅 .br 变体也应发布成功', compressed.ok, compressed.failures.join('; '));
    const infoBr = readJsonFile(path.join(dst5, 'build-info.json'));
    check('仅 .br 变体时 buildStamp 应与未压缩一致', infoBr.buildStamp === info.buildStamp, `${infoBr.buildStamp} != ${info.buildStamp}`);
    check(
      '仅 .br 变体应提示托管端需 brotli_static',
      compressed.warnings.some((warning) => warning.includes('brotli_static')),
      compressed.warnings.join('; '),
    );

    // 数据源有 json、产物里却没有 Config：发布后页面在 Config 下全 404，是硬故障而不是信息不足。
    const srcNoConfig = path.join(tmp, 'BuildTools', 'WebGL-noconfig');
    fs.cpSync(src, srcNoConfig, { recursive: true });
    fs.rmSync(path.join(srcNoConfig, 'StreamingAssets', 'Config'), { recursive: true, force: true });
    const dst6 = path.join(tmp, 'out6');
    const noConfig = publish({ src: srcNoConfig, dst: dst6, key: 'framework', dataSrc: data });
    check('产物缺 Config 时应 FAIL（不是 WARN 跳过）', noConfig.ok === false, noConfig.lines.join(' | '));
    check(
      '缺 Config 的 FAIL 应点名 StreamingAssets/Config',
      noConfig.failures.some((failure) => failure.includes('StreamingAssets/Config')),
      noConfig.failures.join('; '),
    );

    // aa 半成品（缺 catalog）必须落成 disabled，否则对账方按 enabled 去要文件会直接 FAIL。
    const srcPartial = path.join(tmp, 'BuildTools', 'WebGL-partial');
    fs.cpSync(src, srcPartial, { recursive: true });
    fs.rmSync(path.join(srcPartial, 'StreamingAssets', 'aa', 'catalog.json'));
    const dst4 = path.join(tmp, 'out4');
    const partial = publish({ src: srcPartial, dst: dst4, key: 'framework', dataSrc: data });
    const infoPartial = readJsonFile(path.join(dst4, 'build-info.json'));
    check('aa 缺 catalog 应 enabled=false', infoPartial.sections?.aa?.enabled === false, String(infoPartial.sections?.aa?.enabled));
    check('aa 半成品应只 WARN 不 FAIL', partial.ok === true, partial.failures.join('; '));

    // 改数据但不重新出包：产物里的副本还是旧的，闸门必须拦下来。
    fs.writeFileSync(path.join(data, 'a.json'), '{"k":2}\n', 'utf8');
    const dst3 = path.join(tmp, 'out3');
    const third = publish({ src, dst: dst3, key: 'framework', dataSrc: data });
    check('数据不一致应 FAIL（退出码 1）', third.ok === false);
    check(
      '差异应点名 a.json',
      third.failures.some((failure) => failure.includes('a.json')),
      third.failures.join('; '),
    );

    // 非 json 数据（.bin）必须参与比对：源里有、产物没有 → FAIL。
    const dataBin = path.join(tmp, 'data-bin');
    fs.mkdirSync(path.join(dataBin, 'content'), { recursive: true });
    fs.writeFileSync(path.join(dataBin, 'a.json'), '{"k":1}\n', 'utf8');
    fs.writeFileSync(path.join(dataBin, 'content', 'a.bin'), 'bin-bytes\n', 'utf8');
    const dst7 = path.join(tmp, 'out7');
    const withBin = publish({ src, dst: dst7, key: 'framework', dataSrc: dataBin });
    check('非 json 数据缺失也应 FAIL', withBin.ok === false, withBin.lines.join(' | '));
    check(
      '差异应点名 content/a.bin',
      withBin.failures.some((failure) => failure.includes('content/a.bin')),
      withBin.failures.join('; '),
    );

    // .meta 必须排除：只在数据源侧存在时不得产生任何 FAIL（产物永远不带 .meta）。
    const dataMeta = path.join(tmp, 'data-meta');
    fs.mkdirSync(path.join(dataMeta, 'content'), { recursive: true });
    fs.writeFileSync(path.join(dataMeta, 'a.json'), '{"k":1}\n', 'utf8');
    fs.writeFileSync(path.join(dataMeta, 'content', 'a.json.meta'), 'guid: 1\n', 'utf8');
    const dst8 = path.join(tmp, 'out8');
    const withMeta = publish({ src, dst: dst8, key: 'framework', dataSrc: dataMeta });
    check('.meta 不应参与比对（不得 FAIL）', withMeta.ok === true, withMeta.failures.join('; '));

    // 产物里多出源端没有的文件 → FAIL；manifest.json 例外（G2 才有），不得被算成「多余」。
    // 这条判据是唯一会误伤正常发布的分支：--data-src 若被指到比产物更窄的目录，兄弟目录会被全判成多余。
    const srcStale = path.join(tmp, 'BuildTools', 'WebGL-stale');
    fs.cpSync(src, srcStale, { recursive: true });
    fs.writeFileSync(path.join(srcStale, 'StreamingAssets', 'Config', 'stale.json'), '{"stale":true}\n', 'utf8');
    // 非 json 的「多余」也必须覆盖：这层口径（多余文件是否仅 json 判 FAIL）正是唯一未拍板项，
    // 将来收窄时改的就是「按后缀分流」那一行；只测 json 的话，分流写错（条件写反/漏大小写）自测照样全绿。
    fs.writeFileSync(path.join(srcStale, 'StreamingAssets', 'Config', 'stale.bin'), 'stale-bin-bytes\n', 'utf8');
    fs.writeFileSync(path.join(srcStale, 'StreamingAssets', 'Config', 'manifest.json'), '{"schemaVersion":1}\n', 'utf8');
    const dst9 = path.join(tmp, 'out9');
    const withStale = publish({ src: srcStale, dst: dst9, key: 'framework', dataSrc: dataMeta });
    check('产物多出源端没有的文件应 FAIL', withStale.ok === false, withStale.lines.join(' | '));
    check(
      '多余文件应点名 stale.json',
      withStale.failures.some((failure) => failure.includes('stale.json')),
      withStale.failures.join('; '),
    );
    check(
      '多余的非 json 文件也应 FAIL（覆盖「是否仅 json」这层未拍板口径）',
      withStale.failures.some((failure) => failure.includes('stale.bin')),
      withStale.failures.join('; '),
    );
    check(
      'manifest.json 不应被算成多余',
      withStale.failures.every((failure) => !failure.includes('manifest.json')),
      withStale.failures.join('; '),
    );
  } catch (error) {
    problems.push(`自测异常：${String(error && error.message ? error.message : error)}`);
  } finally {
    if (tmp) {
      try {
        fs.rmSync(tmp, { recursive: true, force: true });
      } catch {
        // 临时目录清理失败不影响结论
      }
    }
  }

  if (problems.length === 0) {
    console.log(
      `[OK] self-test: ${total} 项断言通过（index.html 未拷 / cli 已排除 / buildStamp 稳定且按固定顺序拼接 / .br 变体同戳 / 数据不一致 FAIL / aa 分节 enabled 且半成品降级）`,
    );
    return true;
  }
  for (const problem of problems) console.log(`[FAIL] self-test: ${problem}`);
  return false;
}

// ---------------------------------------------------------------------------
// CLI
// ---------------------------------------------------------------------------

function parseArgv(argv) {
  const options = { ...DEFAULTS, selfTest: false };
  const errors = [];
  for (let index = 0; index < argv.length; index += 1) {
    const token = argv[index];
    if (token === '--self-test') {
      options.selfTest = true;
      continue;
    }
    const eq = token.indexOf('=');
    const name = eq >= 0 ? token.slice(0, eq) : token;
    const inlineValue = eq >= 0 ? token.slice(eq + 1) : null;
    const key = ARG_KEYS[name];
    if (!key) {
      errors.push(`未知参数 ${token}`);
      continue;
    }
    let value = inlineValue;
    if (value === null) {
      index += 1;
      value = argv[index];
    }
    if (value === undefined || value === '' || value.startsWith('--')) {
      errors.push(`参数 ${name} 缺值`);
      continue;
    }
    options[key] = value;
  }
  return { options, errors };
}

function main() {
  const { options, errors } = parseArgv(process.argv.slice(2));
  if (errors.length > 0) {
    for (const error of errors) console.log(`[FAIL] ${error}`);
    console.log('[FAIL] 用法：node web/scripts/publish-unity.mjs [--src ...] [--dst ...] [--key ...] [--data-src ...] [--self-test]');
    process.exitCode = 1;
    return;
  }
  if (options.selfTest) {
    process.exitCode = runSelfTest() ? 0 : 1;
    return;
  }
  const result = publish(options);
  for (const line of result.lines) console.log(line);
  process.exitCode = result.ok ? 0 : 1;
}

main();
