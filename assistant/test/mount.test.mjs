import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { createServer } from 'node:http';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantHandler } from '../src/server.mjs';

test('the same handler serves both /v1/* and a same-origin /api/assistant mount', async () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-mount-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  const handler = createAssistantHandler({
    config,
    sessionsDir: join(root, 'sessions'),
    model: createFakeModel({ chunks: 1 }),
    keepaliveMs: 0,
  });

  const server = createServer(handler);
  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();
  const base = `http://127.0.0.1:${port}`;
  try {
    for (const path of ['/v1/health', '/api/assistant/v1/health']) {
      const response = await fetch(`${base}${path}`);
      assert.equal(response.status, 200, path);
      const body = await response.json();
      assert.equal(body.ok, true);
      assert.equal(body.tools, 16);
    }

    const missing = await fetch(`${base}/api/assistant/v1/unknown`);
    assert.equal(missing.status, 404);
    assert.equal((await missing.json()).code, 'unknown_command');
  } finally {
    await new Promise((resolve) => {
      server.closeAllConnections?.();
      server.close(() => resolve());
    });
    rmSync(root, { recursive: true, force: true });
  }
});
