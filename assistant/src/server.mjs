// Assistant HTTP service. Zero runtime dependencies: node:http only.
// P0 scope: route table + /v1/health. The remaining endpoints answer 501 until P1.
// The route table is declared here (not derived) so the gate can catch drift
// against contracts/assistant.json.
import { createServer } from 'node:http';
import { activeModel, loadConfig } from './config.mjs';
import { ASSISTANT_ERROR_CODES, SSE_EVENTS, TOOL_NAMES } from './schema/assistant.gen.mjs';
import { TOOL_NAMES as REGISTERED_TOOL_NAMES } from './tools/registry.mjs';

export const ROUTES = [
  { id: 'health', method: 'GET', path: '/v1/health' },
  { id: 'session.create', method: 'POST', path: '/v1/session' },
  { id: 'session.read', method: 'GET', path: '/v1/session/:id' },
  { id: 'session.usage', method: 'GET', path: '/v1/session/:id/usage' },
  { id: 'session.delete', method: 'DELETE', path: '/v1/session/:id' },
  { id: 'chat', method: 'POST', path: '/v1/chat' },
  { id: 'chat.toolResult', method: 'POST', path: '/v1/chat/tool-result' },
  { id: 'chat.cancel', method: 'POST', path: '/v1/chat/cancel' },
  { id: 'knowledge.search', method: 'POST', path: '/v1/knowledge/search' },
  { id: 'knowledge.tree', method: 'GET', path: '/v1/knowledge/tree' },
];

const ALLOWED_ORIGINS = new Set(['127.0.0.1', 'localhost', '::1']);

function isLoopbackOrigin(origin) {
  if (!origin) return true;
  try {
    return ALLOWED_ORIGINS.has(new URL(origin).hostname);
  } catch {
    return false;
  }
}

function sendJson(response, status, body) {
  const payload = JSON.stringify(body);
  response.writeHead(status, {
    'Content-Type': 'application/json; charset=utf-8',
    'Content-Length': Buffer.byteLength(payload),
    'Cache-Control': 'no-store',
  });
  response.end(payload);
}

function matchRoute(method, pathname) {
  const parts = pathname.split('/').filter(Boolean);
  for (const route of ROUTES) {
    if (route.method !== method) continue;
    const routeParts = route.path.split('/').filter(Boolean);
    if (routeParts.length !== parts.length) continue;
    const params = {};
    let matched = true;
    for (let index = 0; index < routeParts.length; index += 1) {
      const expected = routeParts[index];
      if (expected.startsWith(':')) params[expected.slice(1)] = decodeURIComponent(parts[index]);
      else if (expected !== parts[index]) {
        matched = false;
        break;
      }
    }
    if (matched) return { route, params };
  }
  return null;
}

function healthPayload(config) {
  const active = activeModel(config);
  return {
    ok: true,
    provider: active ? active.providerId : null,
    model: active ? active.model.id : null,
    knowledge: {
      roots: config.knowledge.roots.map((root) => ({ id: root.id, fileCount: 0 })),
      builtAt: null,
      rejected: config.knowledge.rejectedRoots,
    },
    tools: REGISTERED_TOOL_NAMES.length,
    toolsExpected: TOOL_NAMES.length,
    events: SSE_EVENTS.length,
    errorCodes: ASSISTANT_ERROR_CODES.length,
    cli: 'unknown',
    vision: { enabled: config.vision.enabled, supported: false },
    voice: { enabled: config.voice.enabled, supported: false },
    cachePolicyVersion: 1,
    stage: 'P0-skeleton',
  };
}

/** Create the assistant service. `mount` trims a same-origin prefix (default /api/assistant). */
export function createAssistantServer({ config = loadConfig(), mount = '/api/assistant', host = '127.0.0.1', port = 8787 } = {}) {
  const server = createServer((request, response) => {
    if (!isLoopbackOrigin(request.headers.origin)) {
      sendJson(response, 403, { code: 'permission_denied', message: 'origin not allowed' });
      return;
    }

    let pathname;
    try {
      pathname = decodeURIComponent((request.url ?? '/').split('?')[0]);
    } catch {
      sendJson(response, 400, { code: 'bad_param', message: 'bad request path' });
      return;
    }

    if (pathname.startsWith(mount)) pathname = pathname.slice(mount.length) || '/';
    if (!pathname.startsWith('/v1/')) {
      sendJson(response, 404, { code: 'unknown_command', message: 'not found' });
      return;
    }

    const matched = matchRoute(request.method ?? 'GET', pathname);
    if (!matched) {
      sendJson(response, 404, { code: 'unknown_command', message: 'no such endpoint' });
      return;
    }

    if (matched.route.id === 'health') {
      sendJson(response, 200, healthPayload(config));
      return;
    }

    sendJson(response, 501, { code: 'exception', message: `not implemented in P0: ${matched.route.id}` });
  });

  return {
    server,
    config,
    async listen() {
      await new Promise((resolve, reject) => {
        const onError = (error) => {
          server.off('listening', onListening);
          reject(error.code === 'EADDRINUSE' ? new Error(`port ${port} already in use`) : error);
        };
        const onListening = () => {
          server.off('error', onError);
          resolve();
        };
        server.once('error', onError);
        server.once('listening', onListening);
        server.listen(port, host);
      });
      const address = server.address();
      const actualPort = typeof address === 'object' && address ? address.port : port;
      return { url: `http://${host}:${actualPort}`, port: actualPort };
    },
    close() {
      return new Promise((resolve) => {
        server.closeAllConnections?.();
        server.close(() => resolve());
      });
    },
  };
}
