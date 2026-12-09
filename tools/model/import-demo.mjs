#!/usr/bin/env node
// Import the three demo models + IBL from the read-only reference project.
//
// Two sides, two formats (plan §3.7):
//   Assets/Art/Models/src/<slug>.fbx      Unity 侧：FBX 源（Unity 自己导入）
//   web/public/models/<slug>.glb          网页侧：白模 GLB（three 直接加载）
//   web/public/models/<slug>.json         sidecar（只服务 web：材质名 / 贴图 / 包围盒）
//   web/public/models/Textures/<slug>_*.png
//   web/public/env/<hdr>                  IBL（只服务 web）
//
// The two sides are NOT copies of each other: Assets holds the editable source, web holds
// the shipped白模 + 贴图. That is why there is no sha256 reconciliation between them.
//
// Usage:
//   node tools/model/import-demo.mjs --from <reference-project>
//   (or set DEMO_SRC; the script never hardcodes a drive letter)
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';

const SLUGS = ['fuzi', 'liandao', 'shizhinongju'];
const HDR = 'studio-white-umbrella.hdr';
const ROLES = ['baseColor', 'normal', 'orm', 'emissive'];

const SRC_FBX = 'Assets/Art/Models/src';
const WEB_MODELS = 'web/public/models';
const WEB_ENV = 'web/public/env';

function parseArgs(argv) {
  const at = argv.indexOf('--from');
  const from = at !== -1 ? argv[at + 1] : process.env.DEMO_SRC;
  if (!from) {
    console.error('[FAIL] 需要 --from <参考工程根>（或环境变量 DEMO_SRC）');
    process.exit(2);
  }
  return resolve(from);
}

function rewriteSidecar(raw, slug) {
  const sidecar = JSON.parse(JSON.stringify(raw));
  sidecar.id = `model.${slug}`;
  delete sidecar.hall;
  sidecar.glb = `models/${slug}.glb`;
  sidecar.source = {
    originalName: sidecar.source?.originalName ?? slug,
    fbx: `${SRC_FBX}/${slug}.fbx`,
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
  const from = parseArgs(process.argv.slice(2));
  const srcModels = join(from, 'web/public/models/room1');
  const srcWork = join(from, 'assets-work/room1');
  const srcEnv = join(from, 'web/public/env');

  if (!existsSync(srcModels)) {
    console.error(`[FAIL] 源目录不存在：${srcModels}`);
    process.exit(2);
  }

  mkdirSync(SRC_FBX, { recursive: true });
  mkdirSync(WEB_MODELS, { recursive: true });
  mkdirSync(WEB_ENV, { recursive: true });

  let webBytes = 0;
  let webFiles = 0;
  let fbxFiles = 0;

  for (const slug of SLUGS) {
    const glbSource = join(srcModels, `${slug}.glb`);
    const jsonSource = join(srcModels, `${slug}.json`);
    if (!existsSync(glbSource) || !existsSync(jsonSource)) {
      console.error(`[FAIL] 缺少源文件：${slug}.glb / ${slug}.json`);
      process.exit(1);
    }

    // Assets 侧：FBX 源（Unity 自己导入），缺失只告警不阻断——网页侧仍可交付
    const fbxSource = join(srcWork, slug, `${slug}.fbx`);
    if (existsSync(fbxSource)) {
      copyFileSync(fbxSource, join(SRC_FBX, `${slug}.fbx`));
      fbxFiles += 1;
    } else {
      console.warn(`[WARN] 缺少 FBX 源，Unity 侧暂无：${fbxSource}`);
    }

    // 网页侧：白模 GLB
    copyFileSync(glbSource, join(WEB_MODELS, `${slug}.glb`));

    // 网页侧：sidecar（路径压平到 models/）
    const sidecar = rewriteSidecar(JSON.parse(readFileSync(jsonSource, 'utf8')), slug);
    const sidecarText = `${JSON.stringify(sidecar, null, 2)}\n`;
    writeFileSync(join(WEB_MODELS, `${slug}.json`), sidecarText, 'utf8');

    // 网页侧：贴图
    mkdirSync(join(WEB_MODELS, 'Textures'), { recursive: true });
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
        copyFileSync(textureSource, join(WEB_MODELS, 'Textures', name));
        webBytes += readFileSync(textureSource).length;
        webFiles += 1;
      }
    }
  }

  const hdrSource = join(srcEnv, HDR);
  if (!existsSync(hdrSource)) {
    console.error(`[FAIL] 缺少环境图：${hdrSource}`);
    process.exit(1);
  }
  copyFileSync(hdrSource, join(WEB_ENV, HDR));

  console.log(
    `[OK] Assets 侧 FBX ${fbxFiles} 件；web 侧 ${webFiles} 张贴图 + GLB/sidecar + 1 张环境图（${(
      webBytes / 1024
    ).toFixed(0)} KB）`,
  );
  console.log('[HINT] 贴图归一化：python tools/model/textures.py --dir web/public/models/Textures --max 512');
}

main();
