// Release-only packaging: bundle the ESM entry into one file, then wrap it in a
// Node SEA single executable.
// Development and CI never run this; the ~100MB executable must never land in the
// repository (DECISION D-20261207-02, cli/dist is ignored by both channels).
// Usage: cd cli && node scripts/release-exe.mjs [--out <dir>]
// Needs a one-off `npm install --no-save esbuild postject` (no runtime dependencies).

import { execFileSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createHash } from 'node:crypto';

const CLI_ROOT = fileURLToPath(new URL('..', import.meta.url));
const pkg = JSON.parse(readFileSync(join(CLI_ROOT, 'package.json'), 'utf8'));

function arg(name, fallback) {
  const index = process.argv.indexOf(name);
  return index >= 0 && process.argv[index + 1] ? process.argv[index + 1] : fallback;
}

const outDir = resolve(arg('--out', join(CLI_ROOT, 'dist')));
const exeName = 'framework-cli.exe';
const bundle = join(outDir, 'app.cjs');
const blob = join(outDir, 'framework-cli.blob');
const exe = join(outDir, exeName);
const seaConfig = join(outDir, 'sea-config.json');

if (Number(process.versions.node.split('.')[0]) < 20) {
  console.error('[release] Node 20+ is required for SEA');
  process.exit(1);
}

const missing = [];
for (const dep of ['esbuild', 'postject']) {
  const present = existsSync(join(CLI_ROOT, 'node_modules', dep)) || existsSync(join(CLI_ROOT, 'node_modules', dep, 'package.json'));
  if (!present) missing.push(dep);
}
if (missing.length > 0) {
  console.error('[release] missing packaging tools: ' + missing.join(', '));
  console.error('[release] run once: cd cli && npm install --no-save esbuild postject');
  process.exit(2);
}

mkdirSync(outDir, { recursive: true });

console.log('[release] bundle src/index.mjs -> app.cjs');
const { build } = await import('esbuild');
await build({
  entryPoints: [join(CLI_ROOT, 'src', 'index.mjs')],
  bundle: true,
  platform: 'node',
  format: 'cjs',
  target: 'node20',
  outfile: bundle,
  logLevel: 'warning',
});

console.log('[release] sea blob');
writeFileSync(
  seaConfig,
  JSON.stringify({ main: bundle, output: blob, disableExperimentalSEAWarning: true }, null, 2) + '\n',
  'utf8',
);
execFileSync(process.execPath, ['--experimental-sea-config', seaConfig], { cwd: CLI_ROOT, stdio: 'inherit' });

console.log('[release] copy node runtime');
copyFileSync(process.execPath, exe);

console.log('[release] inject blob');
execFileSync(
  process.execPath,
  [
    join(CLI_ROOT, 'node_modules', 'postject', 'dist', 'cli.js'),
    exe,
    'NODE_SEA_BLOB',
    blob,
    '--sentinel-fuse',
    'NODE_SEA_FUSE_fce680ab2cc467b6e072b8b5df1996b2',
  ],
  { cwd: CLI_ROOT, stdio: 'inherit' },
);

const hash = createHash('sha256').update(readFileSync(exe)).digest('hex');
writeFileSync(
  join(outDir, 'version.json'),
  JSON.stringify(
    {
      name: pkg.name,
      version: pkg.version,
      entry: exeName,
      sha256: hash,
      builtAt: new Date().toISOString(),
      protocol: 1,
      node: process.version,
      note: 'Unsigned. Windows SmartScreen and some antivirus products may warn on first run; verify sha256 before allowing it.',
    },
    null,
    2,
  ) + '\n',
  'utf8',
);

console.log('[release] -> ' + exe);
console.log('[release] sha256 ' + hash);

// --to-streaming: drop the player-side copy where CliServiceLauncher expects it.
// Both channels ignore Assets/StreamingAssets/cli, so this never enters history.
if (process.argv.includes('--to-streaming')) {
  const target = resolve(CLI_ROOT, '..', 'Assets', 'StreamingAssets', 'cli');
  mkdirSync(target, { recursive: true });
  copyFileSync(exe, join(target, exeName));
  copyFileSync(join(outDir, 'version.json'), join(target, 'version.json'));
  console.log('[release] -> ' + join(target, exeName));
  console.log('[release] streaming copy is untracked by git and Plastic; verify sha256 before shipping');
} else {
  console.log('[release] tip: add --to-streaming to also place the exe under Assets/StreamingAssets/cli for standalone builds');
}
