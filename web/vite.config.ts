// Browser shell build config. Contract: docs/2026-12-07-web-shell-plan.md §3.1
// Data lives in exactly one place: Assets/StreamingAssets (Unity side). In dev we
// map the same URL prefix the packaged site uses, so page code never changes.
import { createReadStream, existsSync, statSync } from 'node:fs';
import { extname, normalize, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { Plugin } from 'vite';
import { defineConfig } from 'vite';

const WEB_ROOT = fileURLToPath(new URL('.', import.meta.url));
const REPO_ROOT = resolve(WEB_ROOT, '..');
const ASSETS_ROOT = resolve(REPO_ROOT, 'Assets', 'StreamingAssets');
const UNITY_KEY = 'framework';
const DATA_PREFIX = `/unity/${UNITY_KEY}/StreamingAssets/`;

/**
 * Dev-only mirror of the packaged URL: /unity/framework/StreamingAssets/** -> Assets/StreamingAssets/**.
 * Same relative URL in dev and after packaging, so there is no second data copy.
 */
function streamingAssetsPlugin(): Plugin {
  return {
    name: 'framework-streaming-assets',
    apply: 'serve',
    configureServer(server) {
      server.middlewares.use((request, response, next) => {
        const url = request.url ?? '';
        if (!url.startsWith(DATA_PREFIX)) return next();

        const rawTail = url.slice(DATA_PREFIX.length).split('?')[0];
        if (rawTail.split(/[\\/]/).includes('..')) {
          response.statusCode = 403;
          response.end('forbidden');
          return;
        }

        const relativePath = normalize(decodeURIComponent(rawTail)).replace(/^([\\/])+/, '');
        const filePath = resolve(ASSETS_ROOT, relativePath);
        if (filePath !== ASSETS_ROOT && !filePath.startsWith(ASSETS_ROOT + sep)) {
          response.statusCode = 403;
          response.end('forbidden');
          return;
        }
        if (!existsSync(filePath) || !statSync(filePath).isFile()) {
          response.statusCode = 404;
          response.end('not found: ' + relativePath);
          return;
        }

        if (extname(filePath).toLowerCase() === '.json') {
          response.setHeader('Content-Type', 'application/json; charset=utf-8');
        }
        response.setHeader('Cache-Control', 'no-cache');
        createReadStream(filePath).pipe(response);
      });
    },
  };
}

export default defineConfig({
  base: './',
  plugins: [streamingAssetsPlugin()],
  resolve: {
    alias: {
      '@': resolve(WEB_ROOT, 'src'),
      '@ds': resolve(REPO_ROOT, 'ui-mockups'),
    },
  },
  server: {
    host: '127.0.0.1',
    port: 5183,
    strictPort: true,
    fs: { allow: [REPO_ROOT] },
    watch: { ignored: ['**/public/unity/**', '**/dist/**'] },
    // Dev only: the assistant runs separately on 8787. Production mounts it same-origin on 7731.
    proxy: {
      '/api/assistant': { target: 'http://127.0.0.1:8787', changeOrigin: false },
    },
  },
  build: {
    outDir: 'dist',
    emptyOutDir: true,
  },
});
