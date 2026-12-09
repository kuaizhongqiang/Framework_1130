#!/usr/bin/env node
// Build-time gate for the white-model files that ship to the browser (plan §5.1.1 / §5.1.7).
//
// White-model red lines (any hit => exit 1):
//   1. GLB carries no `images` / `textures` / `samplers`
//   2. no `materials[].*Texture` field is set
//   3. at least one mesh and one material
//   4. every GLB material name exists in the sidecar, and vice versa
//   5. every texture path the sidecar references exists under the models dir
//
// Assets side holds FBX and is not checked here (Unity imports it itself).
//
// Usage:
//   node tools/model/check-glb.mjs [--models web/public/models]
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const GLB_MAGIC = 0x46546c67;
const CHUNK_JSON = 0x4e4f534a;
const ROLES = ['baseColor', 'normal', 'orm', 'emissive'];

function parseArgs(argv) {
  const options = { models: 'web/public/models', root: 'web/public' };
  for (let index = 0; index < argv.length; index += 1) {
    if (argv[index] === '--models') options.models = argv[index + 1];
    else if (argv[index] === '--root') options.root = argv[index + 1];
  }
  return options;
}

/** Minimal GLB reader: header + JSON chunk. Enough for gate checks, no three.js needed. */
export function parseGlb(buffer) {
  if (buffer.length < 20) throw new Error('too short');
  if (buffer.readUInt32LE(0) !== GLB_MAGIC) throw new Error('bad magic');
  const version = buffer.readUInt32LE(4);
  const total = buffer.readUInt32LE(8);
  if (version !== 2) throw new Error(`unsupported version ${version}`);
  if (total !== buffer.length) throw new Error(`length mismatch ${total} != ${buffer.length}`);

  let offset = 12;
  while (offset + 8 <= buffer.length) {
    const length = buffer.readUInt32LE(offset);
    const type = buffer.readUInt32LE(offset + 4);
    const start = offset + 8;
    if (type === CHUNK_JSON) {
      return { version, json: JSON.parse(buffer.subarray(start, start + length).toString('utf8')), bytes: buffer.length };
    }
    offset = start + length;
  }
  throw new Error('no JSON chunk');
}

function textureFields(material) {
  return Object.keys(material).filter((key) => key.endsWith('Texture'));
}

function checkOne(slug, options, problems) {
  const glbPath = join(options.models, `${slug}.glb`);
  const sidecarPath = join(options.models, `${slug}.json`);
  if (!existsSync(glbPath) || !existsSync(sidecarPath)) {
    problems.push(`${slug}: 缺少 glb 或 sidecar`);
    return;
  }

  let parsed;
  try {
    parsed = parseGlb(readFileSync(glbPath));
  } catch (error) {
    problems.push(`${slug}: GLB 解析失败（${String(error)}）`);
    return;
  }

  const json = parsed.json;
  for (const key of ['images', 'textures', 'samplers']) {
    if (Array.isArray(json[key]) && json[key].length > 0) {
      problems.push(`${slug}: §4.no-textures ${key}=${json[key].length}`);
    }
  }

  const materials = Array.isArray(json.materials) ? json.materials : [];
  if (materials.length === 0) problems.push(`${slug}: 没有材质`);
  for (const material of materials) {
    const fields = textureFields(material);
    if (fields.length > 0) {
      problems.push(`${slug}: §4.no-material-textures ${String(material.name)} ${fields.join(',')}`);
    }
  }
  if (!Array.isArray(json.meshes) || json.meshes.length === 0) problems.push(`${slug}: 没有网格`);

  const sidecar = JSON.parse(readFileSync(sidecarPath, 'utf8'));
  const glbNames = new Set(materials.map((material) => String(material.name ?? '')));
  const sidecarNames = new Set((sidecar.materials ?? []).map((material) => String(material.name ?? '')));

  for (const name of sidecarNames) {
    if (!glbNames.has(name)) problems.push(`${slug}: sidecar 材质名在 GLB 中不存在「${name}」`);
  }
  for (const name of glbNames) {
    if (!sidecarNames.has(name)) problems.push(`${slug}: GLB 材质名在 sidecar 中不存在「${name}」`);
  }

  const declared = sidecar.glb;
  if (typeof declared === 'string' && declared !== `models/${slug}.glb`) {
    problems.push(`${slug}: sidecar.glb 应为 models/${slug}.glb，实际 ${declared}`);
  }

  for (const material of sidecar.materials ?? []) {
    for (const role of ROLES) {
      const value = material[role];
      if (typeof value !== 'string' || value.length === 0) continue;
      if (!existsSync(resolve(options.root, value))) problems.push(`${slug}: §6.6.textures-exist 缺贴图 ${value}`);
    }
  }
}

function main() {
  const options = parseArgs(process.argv.slice(2));
  if (!existsSync(options.models)) {
    console.error(`[FAIL] 目录不存在：${options.models}`);
    process.exit(2);
  }
  const slugs = readdirSync(options.models)
    .filter((name) => name.endsWith('.json'))
    .map((name) => name.slice(0, -'.json'.length))
    .sort();

  if (slugs.length === 0) {
    console.error(`[FAIL] ${options.models} 下没有 sidecar，不得假绿`);
    process.exit(2);
  }

  const problems = [];
  for (const slug of slugs) checkOne(slug, options, problems);

  if (problems.length > 0) {
    for (const problem of problems) console.error(`[FAIL] ${problem}`);
    console.error(`[FAIL] ${slugs.length} 件中 ${problems.length} 项不通过`);
    process.exit(1);
  }
  console.log(`[OK] 白模红线：${slugs.length} 件全部通过（无 textures、材质名双向一致、贴图存在）`);
}

if (process.argv[1] && process.argv[1].endsWith('check-glb.mjs')) main();
