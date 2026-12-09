#!/usr/bin/env node
// FBX -> 白模 GLB pipeline (plan §5.1.3 / D-20261209-01).
//
// One fbx in `Assets/Art/Models/src/` becomes, on the web side only:
//   web/public/models/<slug>.glb      white model
//   web/public/models/<slug>.json     sidecar (material names + bounds + triangles)
//
// Textures are attached later by `textures.py` + the runtime; this script never embeds them.
//
// Usage:
//   node tools/model/build-models.mjs --blender "D:\\blender\\blender.exe" [--only fuzi]
//   node tools/model/build-models.mjs --blender ... --probe     # dump operator properties
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { basename, join, resolve } from 'node:path';
import { materialNames, parseGlb } from './glb.mjs';

const SRC = 'Assets/Art/Models/src';
const OUT = 'web/public/models';
const REPORT_DIR = 'tools/model/.cache';

function parseArgs(argv) {
  const options = { blender: process.env.BLENDER_EXE ?? '', only: '', probe: false };
  for (let index = 0; index < argv.length; index += 1) {
    if (argv[index] === '--blender') options.blender = argv[index + 1];
    else if (argv[index] === '--only') options.only = argv[index + 1];
    else if (argv[index] === '--src') options.src = argv[index + 1];
    else if (argv[index] === '--out') options.out = argv[index + 1];
    else if (argv[index] === '--probe') options.probe = true;
  }
  return options;
}

function runBlender(blender, scriptArgs) {
  const script = resolve('tools/model/blender/fbx_to_glb.py');
  try {
    return execFileSync(blender, ['-b', '--factory-startup', '--python', script, '--', ...scriptArgs], {
      encoding: 'utf8',
      stdio: ['ignore', 'pipe', 'pipe'],
      timeout: 180_000,
    });
  } catch (error) {
    const output = `${error.stdout ?? ''}${error.stderr ?? ''}`;
    throw new Error(`Blender 失败：${output.split(/\r?\n/).slice(-8).join('\n')}`);
  }
}

function sha256(buffer) {
  return createHash('sha256').update(buffer).digest('hex');
}

function main() {
  const options = parseArgs(process.argv.slice(2));
  const blender = options.blender;
  if (blender === '' || !existsSync(blender)) {
    console.error('[FAIL] 需要 --blender <blender.exe>（或环境变量 BLENDER_EXE）');
    process.exit(2);
  }

  if (options.probe) {
    console.log(runBlender(blender, ['--probe']));
    return;
  }

  const src = options.src ?? SRC;
  const out = options.out ?? OUT;
  if (!existsSync(src)) {
    console.error(`[FAIL] 源目录不存在：${src}`);
    process.exit(2);
  }

  const files = readdirSync(src)
    .filter((name) => name.toLowerCase().endsWith('.fbx'))
    .filter((name) => options.only === '' || basename(name, '.fbx') === options.only)
    .sort();
  if (files.length === 0) {
    console.error(`[FAIL] ${src} 下没有 fbx，不得假绿`);
    process.exit(2);
  }

  mkdirSync(out, { recursive: true });
  mkdirSync(REPORT_DIR, { recursive: true });

  let failures = 0;
  for (const file of files) {
    const slug = basename(file, '.fbx');
    const reportPath = join(REPORT_DIR, `${slug}.report.json`);
    try {
      runBlender(blender, ['--in', join(src, file), '--out', join(out, `${slug}.glb`), '--report', reportPath]);
    } catch (error) {
      console.error(`[FAIL] ${slug}: ${error instanceof Error ? error.message : String(error)}`);
      failures += 1;
      continue;
    }

    if (!existsSync(reportPath)) {
      console.error(`[FAIL] ${slug}: 缺 report，无法判定成败`);
      failures += 1;
      continue;
    }
    const report = JSON.parse(readFileSync(reportPath, 'utf8'));
    if (report.ok !== true) {
      console.error(`[FAIL] ${slug}: ${report.error ?? 'Blender 报告 ok=false'}`);
      failures += 1;
      continue;
    }

    const buffer = readFileSync(join(out, `${slug}.glb`));
    const parsed = parseGlb(buffer);
    const names = materialNames(parsed.json);
    // Keep the texture mapping of an existing sidecar: re-exporting a model must not wipe
    // the hand-checked material names / texture paths (that is a separate, manual step).
    const sidecarPath = join(out, `${slug}.json`);
    const previous = existsSync(sidecarPath) ? JSON.parse(readFileSync(sidecarPath, 'utf8')) : null;
    const previousByName = new Map(
      (previous?.materials ?? []).map((material) => [String(material.name), material]),
    );

    const sidecar = {
      version: 1,
      id: `model.${slug}`,
      slug,
      source: { originalName: slug, fbx: `${src}/${file}`, blend: `${slug}.blend` },
      glb: `models/${slug}.glb`,
      materials: names.map((name) => {
        const kept = previousByName.get(name);
        return kept === undefined
          ? {
              name,
              baseColor: null,
              normal: null,
              orm: null,
              emissive: null,
              factors: null,
              alphaMode: 'OPAQUE',
              doubleSided: true,
              dropped: [],
            }
          : kept;
      }),
      bounds: report.bounds,
      triangles: report.triangles,
      scale: 1,
      yawOffsetDeg: 0,
      warnings: report.warnings ?? [],
    };
    writeFileSync(join(out, `${slug}.json`), `${JSON.stringify(sidecar, null, 2)}\n`, 'utf8');
    console.log(
      `[OK] ${slug}: ${(buffer.length / 1024).toFixed(1)} KB, ${report.triangles} 三角面, ${names.length} 材质, sha256 ${sha256(buffer).slice(0, 12)}`,
    );
  }

  if (failures > 0) {
    console.error(`[FAIL] ${failures} / ${files.length} 件失败`);
    process.exit(1);
  }
  console.log(`[OK] 产出 ${files.length} 件白模；下一步：node tools/model/check-glb.mjs`);
}

main();
