#!/usr/bin/env node
// Import the three demo models + IBL from the read-only reference project.
//
// What it does (plan §5.0.4):
//   1. copy <slug>.glb + sidecar + Textures/*.png into Assets/Art/Models/baked/
//   2. rewrite the sidecar: id -> model.<slug>, drop `hall`, flatten every path to models/
//   3. dispatch the same bytes to web/public/models/ (the web-side copy)
//   4. copy the IBL into Assets/Art/Models/env/ and web/public/env/
//   5. write baked/manifest.json (path + bytes + sha256) for check-sync
//
// Usage:
//   node tools/model/import-demo.mjs --from <reference-project>
//   (or set DEMO_SRC; the script never hardcodes a drive letter)
import { createHash } from 'node:crypto';
import { copyFileSync, existsSync, mkdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';

const SLUGS = ['fuzi', 'liandao', 'shizhinongju'];
const HDR = 'studio-white-umbrella.hdr';
const ROLES = ['baseColor', 'normal', 'orm', 'emissive'];

const BAKED = 'Assets/Art/Models/baked';
const WEB_ROOT = 'web/public';
const WEB_MODELS = join(WEB_ROOT, 'models');
const ART_ENV = 'Assets/Art/Models/env';
const WEB_ENV = join(WEB_ROOT, 'env');

function sha256(buffer) {
  return createHash('sha256').update(buffer).digest('hex');
}

function parseArgs(argv) {
  if (argv.includes('--manifest-only')) return { manifestOnly: true, from: '' };
  const at = argv.indexOf('--from');
  const from = at !== -1 ? argv[at + 1] : process.env.DEMO_SRC;
  if (!from) {
    console.error('[FAIL] 需要 --from <参考工程根>（或环境变量 DEMO_SRC）');
    process.exit(2);
  }
  return { manifestOnly: false, from: resolve(from) };
}

/**
 * Recompute bytes/sha256 for the existing artifacts without copying anything.
 * Needed after `textures.py` rewrites the PNGs in place on both sides.
 */
function refreshManifest() {
  const manifestPath = join(BAKED, 'manifest.json');
  if (!existsSync(manifestPath)) {
    console.error(`[FAIL] 缺少 ${manifestPath}，先跑一次完整导入`);
    process.exit(2);
  }
  const manifest = JSON.parse(readFileSync(manifestPath, 'utf8'));
  for (const file of manifest.files ?? []) {
    const buffer = readFileSync(join(BAKED, file.baked));
    file.bytes = buffer.length;
    file.sha256 = sha256(buffer);
  }
  for (const entry of manifest.env ?? []) {
    const buffer = readFileSync(join('Assets/Art/Models', entry.path));
    entry.bytes = buffer.length;
    entry.sha256 = sha256(buffer);
  }
  writeFileSync(manifestPath, `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');
  console.log(`[OK] 清单已按现有产物重算：${(manifest.files ?? []).length} 个产物`);
}

function ensureDir(dir) {
  mkdirSync(dir, { recursive: true });
}

/**
 * Copy one file to both sides.
 * `relBaked` is relative to Assets/Art/Models/baked; `relWeb` is relative to web/public
 * (so a model reads `models/<slug>.glb` in the manifest, exactly as sidecar paths do).
 */
function copyArtifact(sourcePath, relBaked, relWeb, files) {
  const buffer = readFileSync(sourcePath);
  ensureDir(join(BAKED, relBaked, '..'));
  ensureDir(join(WEB_ROOT, relWeb, '..'));
  copyFileSync(sourcePath, join(BAKED, relBaked));
  copyFileSync(sourcePath, join(WEB_ROOT, relWeb));
  files.push({ path: relWeb, baked: relBaked, bytes: buffer.length, sha256: sha256(buffer) });
}

function rewriteSidecar(raw, slug) {
  const sidecar = JSON.parse(JSON.stringify(raw));
  sidecar.id = `model.${slug}`;
  delete sidecar.hall;
  sidecar.glb = `models/${slug}.glb`;
  sidecar.source = {
    originalName: sidecar.source?.originalName ?? slug,
    fbx: `Assets/Art/Models/src/${slug}.fbx`,
    blend: `${slug}.blend`,
  };
  for (const material of sidecar.materials ?? []) {
    for (const role of ROLES) {
      const value = material[role];
      if (typeof value === 'string' && value.length > 0) {
        material[role] = `models/Textures/${basename(value)}`;
      }
    }
  }
  return sidecar;
}

function main() {
  const options = parseArgs(process.argv.slice(2));
  if (options.manifestOnly) {
    refreshManifest();
    return;
  }
  const from = options.from;
  const srcModels = join(from, 'web/public/models/room1');
  const srcEnv = join(from, 'web/public/env');

  if (!existsSync(srcModels)) {
    console.error(`[FAIL] 源目录不存在：${srcModels}`);
    process.exit(2);
  }

  ensureDir(BAKED);
  ensureDir(WEB_MODELS);
  ensureDir(ART_ENV);
  ensureDir(WEB_ENV);

  const files = [];

  for (const slug of SLUGS) {
    const glbSource = join(srcModels, `${slug}.glb`);
    const jsonSource = join(srcModels, `${slug}.json`);
    if (!existsSync(glbSource) || !existsSync(jsonSource)) {
      console.error(`[FAIL] 缺少源文件：${slug}.glb / ${slug}.json`);
      process.exit(1);
    }

    const sidecar = rewriteSidecar(JSON.parse(readFileSync(jsonSource, 'utf8')), slug);

    copyArtifact(glbSource, `${slug}.glb`, `models/${slug}.glb`, files);

    const sidecarText = `${JSON.stringify(sidecar, null, 2)}\n`;
    ensureDir(BAKED);
    ensureDir(WEB_MODELS);
    writeFileSync(join(BAKED, `${slug}.json`), sidecarText, 'utf8');
    writeFileSync(join(WEB_MODELS, `${slug}.json`), sidecarText, 'utf8');
    files.push({
      path: `models/${slug}.json`,
      baked: `${slug}.json`,
      bytes: Buffer.byteLength(sidecarText),
      sha256: sha256(Buffer.from(sidecarText, 'utf8')),
    });

    for (const material of sidecar.materials ?? []) {
      for (const role of ROLES) {
        const value = material[role];
        if (typeof value !== 'string' || value.length === 0) continue;
        const name = basename(value);
        const textureSource = join(srcModels, 'Textures', name);
        if (!existsSync(textureSource)) {
          console.error(`[FAIL] sidecar 引用了不存在的贴图：${name}`);
          process.exit(1);
        }
        copyArtifact(textureSource, `Textures/${name}`, `models/Textures/${name}`, files);
      }
    }
  }

  const hdrSource = join(srcEnv, HDR);
  if (!existsSync(hdrSource)) {
    console.error(`[FAIL] 缺少环境图：${hdrSource}`);
    process.exit(1);
  }
  const hdrBuffer = readFileSync(hdrSource);
  copyFileSync(hdrSource, join(ART_ENV, HDR));
  copyFileSync(hdrSource, join(WEB_ENV, HDR));
  const env = [{ path: `env/${HDR}`, bytes: hdrBuffer.length, sha256: sha256(hdrBuffer) }];

  const manifest = {
    version: 1,
    generatedBy: 'tools/model/import-demo.mjs',
    files,
    env,
  };
  writeFileSync(join(BAKED, 'manifest.json'), `${JSON.stringify(manifest, null, 2)}\n`, 'utf8');

  const total = files.reduce((sum, file) => sum + file.bytes, 0) + hdrBuffer.length;
  console.log(`[OK] 导入 ${SLUGS.length} 件模型 + 1 张环境图：${files.length} 个产物，${(total / 1024).toFixed(0)} KB`);
  for (const file of files) console.log(`  - ${file.path} (${(file.bytes / 1024).toFixed(1)} KB)`);
}

main();
