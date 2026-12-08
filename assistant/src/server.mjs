// Assistant HTTP service. Zero runtime dependencies: node:http only.
// P1 scope: sessions (create/read/usage/delete) + /v1/chat over SSE with a deterministic
// fake model; tool round-trip and the real provider adapter land in P2/P3.
// The route table is declared here (not derived) so the gate can catch drift against
// contracts/assistant.json.
import { createServer } from 'node:http';
import { dirname, join } from 'node:path';
import { activeModel, loadConfig, validateMetering } from './config.mjs';
import { createFakeModel } from './model/fake.mjs';
import { resolveModel } from './model/resolve.mjs';
import { ASSISTANT_ERROR_CODES, SSE_EVENTS, TOOL_NAMES } from './schema/assistant.gen.mjs';
import { createSessionStore, isSessionId } from './session.mjs';
import { createSseWriter } from './sse.mjs';
import { createKnowledge } from './knowledge.mjs';
import { cachePolicyVersion as cacheFingerprint } from './request.mjs';
import { createCliClient } from './tools/cli.mjs';
import { createServerExecutors } from './tools/executors.mjs';
import { createTurnRunner, visibleTools } from './turn.mjs';
import { createUsageLedger, quotaEnforcement } from './usage.mjs';
import { createVoiceService } from './voice.mjs';
import { TOOL_NAMES as REGISTERED_TOOL_NAMES } from './tools/registry.mjs';

export const ROUTES = [
  { id: 'health', method: 'GET', path: '/v1/health' },
  { id: 'settings.update', method: 'POST', path: '/v1/settings' },
  { id: 'session.create', method: 'POST', path: '/v1/session' },
  { id: 'session.read', method: 'GET', path: '/v1/session/:id' },
  { id: 'session.usage', method: 'GET', path: '/v1/session/:id/usage' },
  { id: 'usage.summary', method: 'GET', path: '/v1/usage' },
  { id: 'session.delete', method: 'DELETE', path: '/v1/session/:id' },
  { id: 'chat', method: 'POST', path: '/v1/chat' },
  { id: 'chat.toolResult', method: 'POST', path: '/v1/chat/tool-result' },
  { id: 'chat.cancel', method: 'POST', path: '/v1/chat/cancel' },
  { id: 'knowledge.search', method: 'POST', path: '/v1/knowledge/search' },
  { id: 'knowledge.tree', method: 'GET', path: '/v1/knowledge/tree' },
  { id: 'voice.speak', method: 'POST', path: '/v1/voice/speak' },
];

const ALLOWED_ORIGINS = new Set(['127.0.0.1', 'localhost', '::1']);
const MAX_BODY_BYTES = 1024 * 1024;

/** `127.0.0.1:8787`, `[::1]:8787`, `localhost:7731` -> normalised host name. */
function hostNameOf(hostHeader) {
  if (!hostHeader) return null;
  const raw = String(hostHeader).trim();
  if (!raw) return null;
  if (raw.startsWith('[')) {
    const end = raw.indexOf(']');
    return end > 0 ? raw.slice(1, end).toLowerCase() : null;
  }
  const colon = raw.lastIndexOf(':');
  return (colon > 0 ? raw.slice(0, colon) : raw).toLowerCase();
}

/**
 * Browser requests must come from a loopback Origin; requests without an Origin are local
 * processes (curl, tests, the desktop shell) and are allowed — that choice is now explicit
 * and `Host` must still be loopback, which blocks DNS-rebinding style access (issue #52).
 */
function isLoopbackRequest(request) {
  const host = hostNameOf(request.headers.host);
  if (!host || !ALLOWED_ORIGINS.has(host)) return false;
  const origin = request.headers.origin;
  if (!origin) return true;
  try {
    const originHost = new URL(origin).hostname.replace(/^\[|\]$/g, '').toLowerCase();
    return ALLOWED_ORIGINS.has(originHost);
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

function readJson(request) {
  return new Promise((resolve, reject) => {
    let size = 0;
    const parts = [];
    request.on('data', (chunk) => {
      size += chunk.length;
      if (size > MAX_BODY_BYTES) {
        reject(new Error('body too large'));
        request.destroy();
        return;
      }
      parts.push(chunk);
    });
    request.on('end', () => {
      const text = Buffer.concat(parts).toString('utf8').trim();
      if (!text) {
        resolve({});
        return;
      }
      try {
        resolve(JSON.parse(text));
      } catch {
        reject(new Error('invalid json'));
      }
    });
    request.on('error', reject);
  });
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

/**
 * Create the assistant service.
 * @param {object} options
 * @param {object} [options.config] loaded config (tests may pass one)
 * @param {string} [options.sessionsDir] session storage root (default: next to config.json)
 * @param {object} [options.model] model adapter; overrides provider resolution (tests)
 * @param {boolean} [options.devFake] use the deterministic fake model when no provider is usable
 * @param {string} [options.mount] same-origin prefix
 */
function createAssistantCore({
  config = loadConfig(),
  sessionsDir = join(dirname(config.configPath ?? join(process.cwd(), 'config.json')), 'sessions'),
  model,
  devFake = false,
  fetchImpl,
  cliFetchImpl,
  supportsImage,
  env = process.env,
  mount = '/api/assistant',
  keepaliveMs = 15000,
} = {}) {
  const sessions = createSessionStore({ dir: sessionsDir, maxTurns: config.limits.maxTurns });
  const active = activeModel(config);
  const resolved = model ? { model } : resolveModel(config, { fetchImpl, env });
  const adapter = resolved.model ?? (devFake ? createFakeModel() : null);
  const modelSource = model ? 'injected' : resolved.model ? 'provider' : adapter ? 'fake' : null;
  const cli = createCliClient({ env, fetchImpl: cliFetchImpl });
  const knowledge = createKnowledge({ config, baseDir: dirname(config.configPath ?? process.cwd()) });
  const executors = createServerExecutors({ cli, knowledge });
  const voice = createVoiceService({ config, env, fetchImpl });
  const ledger = createUsageLedger({
    file: join(dirname(config.configPath ?? join(process.cwd(), 'config.json')), 'usage.json'),
    pricingFor: (model) => config.pricing?.[model] ?? {},
  });
  const runner = createTurnRunner({
    sessions,
    model: adapter,
    config,
    executors,
    limits: config.limits,
    supportsImage: supportsImage ?? Boolean(active?.model?.input?.includes('image')),
    onUsage: (entry) => ledger.record(entry),
  });

  // /v1/health must stay cheap: probe the CLI service at most once per 5s.
  let cliProbe = { value: 'unknown', at: 0 };
  async function cliStatus() {
    if (Date.now() - cliProbe.at < 5000) return cliProbe.value;
    try {
      const health = await cli.health();
      cliProbe = { value: health.ok === true ? 'ok' : 'down', at: Date.now() };
    } catch {
      cliProbe = { value: 'down', at: Date.now() };
    }
    return cliProbe.value;
  }

  const healthPayload = () => ({
    ok: true,
    provider: active ? active.providerId : null,
    protocol: active ? active.provider.protocol : null,
    model: adapter?.id ?? null,
    modelSource,
    modelDetail: resolved.model ? null : resolved.detail ?? null,
    knowledge: {
      roots: knowledge.roots(),
      builtAt: knowledge.builtAt(),
      rejected: config.knowledge.rejectedRoots,
    },
    tools: REGISTERED_TOOL_NAMES.length,
    toolsVisible: visibleTools(config).length,
    toolsExpected: TOOL_NAMES.length,
    events: SSE_EVENTS.length,
    errorCodes: ASSISTANT_ERROR_CODES.length,
    sessions: sessions.list().length,
    activeTurns: runner.activeTurns(),
    cli: cliProbe.value,
    vision: { enabled: config.vision.enabled, supported: supportsImage ?? Boolean(active?.model?.input?.includes('image')) },
    voice: voice.status(),
    cachePolicyVersion: cacheFingerprint(config),
    usage: ledger.summary().totals,
    quota: { ...quotaEnforcement(config), remainingCredit: ledger.remaining(config) },
    configWarnings: validateMetering(config),
    stage: 'P10',
  });

  async function handleChat(request, response) {
    let body;
    try {
      body = await readJson(request);
    } catch (error) {
      sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
      return;
    }
    if (!adapter) {
      sendJson(response, 503, {
        code: resolved.code ?? 'assistant.no_provider',
        message: resolved.detail ?? 'no model adapter available',
      });
      return;
    }

    // Metering only by default: ledger.remaining() is null unless quota is enforced.
    if (ledger.remaining(config) === 0) {
      sendJson(response, 429, { code: 'assistant.quota_exceeded', message: 'credit exhausted' });
      return;
    }

    const { sessionId, text, view, bridge } = body ?? {};
    if (!isSessionId(sessionId) || !sessions.exists(sessionId)) {
      sendJson(response, 400, { code: 'bad_param', message: 'unknown sessionId' });
      return;
    }
    if (typeof text !== 'string' || !text.trim()) {
      sendJson(response, 400, { code: 'bad_param', message: 'empty text' });
      return;
    }

    const writer = createSseWriter(response, {
      keepaliveMs,
      onClose: () => {
        // page went away: abort whatever turn is still streaming
        if (writer.turnId) runner.abortTurn(writer.turnId);
      },
    });
    writer.turnId = null;
    await runner.runTurn({
      sessionId,
      text,
      view,
      bridge: bridge === true,
      writer,
      onTurnStart: (turnId) => {
        writer.turnId = turnId;
      },
    });
  }

  const handlers = {
    health: async (_request, response) => {
      await cliStatus();
      sendJson(response, 200, healthPayload());
    },

    'usage.summary': (_request, response) => {
      sendJson(response, 200, {
        ...ledger.summary(),
        quota: { ...quotaEnforcement(config), remainingCredit: ledger.remaining(config) },
      });
    },

    'settings.update': async (request, response) => {
      let body;
      try {
        body = await readJson(request);
      } catch (error) {
        sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
        return;
      }
      if (typeof body?.visionEnabled !== 'boolean') {
        sendJson(response, 400, { code: 'bad_param', message: 'visionEnabled must be a boolean' });
        return;
      }

      // The vision toggle is the only permission for ui.screenshot, so it lives on the
      // server; flipping it changes the model-visible tool set and the cache fingerprint.
      config.vision.enabled = body.visionEnabled;
      sendJson(response, 200, {
        vision: { enabled: config.vision.enabled, supported: supportsImage ?? Boolean(active?.model?.input?.includes('image')) },
        toolsVisible: visibleTools(config).length,
        cachePolicyVersion: cacheFingerprint(config),
      });
    },

    'session.create': (_request, response) => {
      const sessionId = sessions.create();
      sendJson(response, 200, { sessionId, createdAt: new Date().toISOString() });
    },

    'session.read': (_request, response, params, url) => {
      if (!isSessionId(params.id)) {
        sendJson(response, 400, { code: 'bad_param', message: 'bad sessionId' });
        return;
      }
      const before = url.searchParams.get('before');
      const limit = Number(url.searchParams.get('limit') ?? 200);
      const page = sessions.read(params.id, {
        before: before === null ? undefined : Number(before),
        limit: Number.isFinite(limit) && limit > 0 ? limit : 200,
      });
      if (page === null) {
        sendJson(response, 404, { code: 'bad_param', message: 'unknown sessionId' });
        return;
      }
      sendJson(response, 200, { sessionId: params.id, ...page });
    },

    'session.usage': (_request, response, params) => {
      if (!isSessionId(params.id) || !sessions.exists(params.id)) {
        sendJson(response, 404, { code: 'bad_param', message: 'unknown sessionId' });
        return;
      }
      sendJson(response, 200, { sessionId: params.id, usage: sessions.usage(params.id) });
    },

    'session.delete': (_request, response, params) => {
      if (!isSessionId(params.id)) {
        sendJson(response, 400, { code: 'bad_param', message: 'bad sessionId' });
        return;
      }
      const removed = sessions.remove(params.id);
      if (!removed) {
        sendJson(response, 404, { code: 'bad_param', message: 'unknown sessionId' });
        return;
      }
      sendJson(response, 200, { sessionId: params.id, deleted: true });
    },

    chat: handleChat,

    'chat.toolResult': async (request, response) => {
      let body;
      try {
        body = await readJson(request);
      } catch (error) {
        sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
        return;
      }
      const { turnId, callId } = body ?? {};
      if (typeof turnId !== 'string' || typeof callId !== 'string') {
        sendJson(response, 400, { code: 'bad_param', message: 'turnId and callId are required' });
        return;
      }
      const outcome = runner.submitToolResult(turnId, callId, body);
      sendJson(response, outcome.accepted ? 200 : 409, { turnId, callId, ...outcome });
    },

    'knowledge.search': async (request, response) => {
      let body;
      try {
        body = await readJson(request);
      } catch (error) {
        sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
        return;
      }
      try {
        sendJson(response, 200, knowledge.search({ query: body?.query, root: body?.root }));
      } catch (error) {
        const code = error?.code ?? 'exception';
        sendJson(response, code === 'assistant.kb_miss' ? 404 : 400, {
          code,
          message: String(error?.message ?? error).slice(0, 160),
        });
      }
    },

    'knowledge.tree': (_request, response, _params, url) => {
      const root = url.searchParams.get('root') ?? undefined;
      try {
        const payload = { roots: knowledge.roots() };
        if (root) payload.entries = knowledge.list({ root }).entries;
        sendJson(response, 200, payload);
      } catch (error) {
        sendJson(response, 400, { code: error?.code ?? 'exception', message: String(error?.message ?? error).slice(0, 160) });
      }
    },

    'voice.speak': async (request, response) => {
      let body;
      try {
        body = await readJson(request);
      } catch (error) {
        sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
        return;
      }
      const result = await voice.speak({ text: body?.text, voiceId: body?.voiceId, format: body?.format });
      if (!result.ok) {
        sendJson(response, result.status, { code: result.code, message: result.message });
        return;
      }

      response.writeHead(200, {
        'Content-Type': result.contentType,
        'Cache-Control': 'no-store',
        'X-Voice-Provider': 'deepseek',
      });
      const reader = result.stream.getReader();
      response.on('close', () => {
        try {
          void reader.cancel();
        } catch {
          /* stream already gone */
        }
      });
      try {
        for (;;) {
          const { value, done } = await reader.read();
          if (done) break;
          response.write(value);
        }
        response.end();
      } catch {
        // Early termination means a failed synthesis (design §9): drop the partial audio.
        response.destroy();
      }
    },

    'chat.cancel': async (request, response) => {
      let body;
      try {
        body = await readJson(request);
      } catch (error) {
        sendJson(response, 400, { code: 'bad_param', message: String(error.message) });
        return;
      }
      const turnId = body?.turnId;
      const aborted = typeof turnId === 'string' ? runner.abortTurn(turnId) : false;
      sendJson(response, 200, { turnId: turnId ?? null, aborted });
    },
  };

  const handler = async (request, response) => {
    if (!isLoopbackRequest(request)) {
      sendJson(response, 403, { code: 'permission_denied', message: 'host/origin not allowed (loopback only)' });
      return;
    }

    let pathname;
    let url;
    try {
      url = new URL(request.url ?? '/', 'http://127.0.0.1');
      pathname = decodeURIComponent(url.pathname);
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

    const entry = handlers[matched.route.id];
    if (!entry) {
      sendJson(response, 501, { code: 'exception', message: `not implemented: ${matched.route.id}` });
      return;
    }

    Promise.resolve(entry(request, response, matched.params, url)).catch((error) => {
      if (!response.headersSent) {
        sendJson(response, 500, { code: 'exception', message: String(error?.message ?? error).slice(0, 200) });
      } else {
        try {
          response.end();
        } catch {
          // socket already gone
        }
      }
    });
  };

  return { handler, config, sessions, runner };
}

/**
 * Request handler only: lets another same-origin host (the packaged 7731 static server)
 * delegate `/api/assistant/*` without spawning a second service or opening a new port.
 */
export function createAssistantHandler(options = {}) {
  return createAssistantCore(options).handler;
}

/** Standalone HTTP service (dev:8787, tests). */
export function createAssistantServer(options = {}) {
  const { port = 8787, host = '127.0.0.1' } = options;
  const core = createAssistantCore(options);
  const server = createServer(core.handler);

  return {
    server,
    config: core.config,
    sessions: core.sessions,
    runner: core.runner,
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
