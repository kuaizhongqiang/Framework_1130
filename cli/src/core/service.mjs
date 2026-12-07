// Local CLI service: command queue, result/event rings, instance table.
// Unity polls this process; external CLIs enqueue commands and read state here.
// Contract: Assets/Framework/Docs/design/cli.md.

import { randomBytes, randomUUID } from 'node:crypto';
import { createServer } from 'node:http';
import { encodeNdjson } from './ndjson.mjs';
import { clearPortFile, writePortFile } from './portfile.mjs';
import { Ring } from './ring.mjs';
import {
  BUILD_ID,
  DEDUPE_WINDOW_MS,
  DEFAULT_PORT,
  EXIT,
  HOST,
  MAX_BODY_BYTES,
  PORT_SCAN_END,
  PROTOCOL_VERSION,
  RING_LIMIT,
} from './protocol.mjs';
import { COMMANDS } from '../schema/cli.gen.mjs';

const HEARTBEAT_STALE_MS = 60000;

function listen(server, port, host) {
  return new Promise((resolve, reject) => {
    const onError = (error) => {
      server.removeListener('listening', onListening);
      reject(error);
    };
    const onListening = () => {
      server.removeListener('error', onError);
      resolve();
    };
    server.once('error', onError);
    server.once('listening', onListening);
    server.listen(port, host);
  });
}

function close(server) {
  return new Promise((resolve) => {
    if (!server || !server.listening) return resolve();
    server.close(() => resolve());
  });
}

function suggest(type) {
  const types = Object.keys(COMMANDS);
  const head = String(type).split('.')[0];
  return types.filter((candidate) => candidate.split('.')[0] === head).slice(0, 3);
}

export class CliService {
  constructor(options = {}) {
    this.host = options.host ?? HOST;
    this.port = options.port ?? DEFAULT_PORT;
    this.portAuto = Boolean(options.portAuto) || this.port === 0;
    this.token = options.token ?? randomBytes(16).toString('hex');
    this.parentPid = options.parentPid ?? null;
    this.persistPortFile = options.persistPortFile !== false;
    this.quiet = Boolean(options.quiet);
    this.ringLimit = options.ringLimit ?? RING_LIMIT;

    this.instances = new Map();
    this.clients = new Set();
    this.commands = [];
    this.commandSeq = 0;
    this.localIdSeq = 0;
    this.results = new Ring(this.ringLimit);
    this.events = new Ring(this.ringLimit);
    this.dedupe = new Map();
    this.stats = { queued: 0, dispatched: 0, results: 0, events: 0, dropped: 0, malformed: 0, unknown: 0 };
    this.startedAt = Date.now();
    this.server = null;
    this.watchdog = null;
  }

  get baseUrl() {
    return `http://${this.host}:${this.port}`;
  }

  address() {
    const address = this.server?.address();
    const port = address && typeof address === 'object' ? address.port : this.port;
    return { host: this.host, port, baseUrl: `http://${this.host}:${port}` };
  }

  async start() {
    const candidates = this.portAuto ? this.#candidates() : [this.port];
    let lastError = null;
    for (const candidate of candidates) {
      const server = createServer((req, res) => {
        this.#handle(req, res).catch((error) => {
          this.#sendJson(res, 500, { ok: false, code: 'exception', message: String(error && error.message ? error.message : error) });
        });
      });
      try {
        await listen(server, candidate, this.host);
        this.server = server;
        const address = server.address();
        if (address && typeof address === 'object') this.port = address.port;
        lastError = null;
        break;
      } catch (error) {
        lastError = error;
        await close(server);
        if (!this.portAuto) throw error;
      }
    }
    if (!this.server) throw lastError ?? new Error('no port available');
    if (this.persistPortFile) {
      writePortFile({
        port: this.port,
        token: this.token,
        pid: process.pid,
        startedAt: new Date(this.startedAt).toISOString(),
        protocol: PROTOCOL_VERSION,
        buildId: BUILD_ID,
        pidFile: true,
      });
    }
    if (this.parentPid) this.#startWatchdog();
    if (!this.quiet) console.error(`[cli] listening ${this.baseUrl} pid=${process.pid}`);
    return this.address();
  }

  async stop() {
    if (this.watchdog) {
      clearInterval(this.watchdog);
      this.watchdog = null;
    }
    await close(this.server);
    this.server = null;
    if (this.persistPortFile) clearPortFile();
  }

  // ---------------------------------------------------------------- transport

  #candidates() {
    const start = this.port;
    if (start === 0) return [0];
    const ports = [];
    for (let port = start; port <= PORT_SCAN_END; port += 1) ports.push(port);
    if (!ports.includes(0)) ports.push(0);
    return ports;
  }

  #startWatchdog() {
    this.watchdog = setInterval(() => {
      try {
        process.kill(this.parentPid, 0);
      } catch {
        if (!this.quiet) console.error('[cli] parent process gone, stopping');
        this.stop().then(() => process.exit(0));
      }
    }, 2000);
    this.watchdog.unref?.();
  }

  #authorized(req, url) {
    if (url.pathname === '/health') return true;
    const token = req.headers['x-cli-token'];
    return typeof token === 'string' && token.length > 0 && token === this.token;
  }

  #originAllowed(req) {
    const host = String(req.headers.host ?? '');
    if (!/^(127\.0\.0\.1|localhost|\[::1\])(:\d+)?$/.test(host)) return false;
    const origin = req.headers.origin;
    if (!origin || origin === 'null') return true;
    return /^http:\/\/(127\.0\.0\.1|localhost|\[::1\])(:\d+)?$/.test(origin);
  }

  #issueClientId(req) {
    const provided = req.headers['x-cli-client'];
    if (typeof provided === 'string' && provided.length > 0) {
      this.clients.add(provided);
      return provided;
    }
    const id = randomUUID();
    this.clients.add(id);
    return id;
  }

  async #handle(req, res) {
    const url = new URL(req.url ?? '/', this.baseUrl);
    if (!this.#originAllowed(req)) {
      this.#sendJson(res, 403, { ok: false, code: 'permission_denied', message: 'origin not allowed' });
      return;
    }
    if (!this.#authorized(req, url)) {
      this.stats.dropped += 1;
      this.#sendJson(res, 401, { ok: false, code: 'permission_denied', message: 'missing or bad X-Cli-Token' });
      return;
    }

    const route = `${req.method} ${url.pathname}`;
    switch (route) {
      case 'GET /health':
        this.#sendJson(res, 200, {
          ok: true,
          pid: process.pid,
          buildId: BUILD_ID,
          protocol: PROTOCOL_VERSION,
          clientId: this.#issueClientId(req),
          instances: this.instances.size,
        });
        return;
      case 'POST /v1/instance':
        await this.#handleInstance(req, res);
        return;
      case 'GET /v1/instances':
        this.#sendJson(res, 200, { ok: true, instances: this.#instanceList() });
        return;
      case 'POST /v1/state':
        await this.#handleState(req, res, url);
        return;
      case 'GET /v1/state':
        this.#handleStateQuery(res, url);
        return;
      case 'POST /v1/command':
        await this.#handleCommand(req, res);
        return;
      case 'GET /v1/commands':
        this.#handleCommandPull(res, url);
        return;
      case 'POST /v1/result':
        await this.#handleResult(req, res);
        return;
      case 'GET /v1/results':
        this.#handlePage(res, this.results, url);
        return;
      case 'POST /v1/event':
        await this.#handleEvent(req, res);
        return;
      case 'GET /v1/events':
        this.#handlePage(res, this.events, url);
        return;
      case 'GET /v1/stat':
        this.#sendJson(res, 200, this.#stat());
        return;
      default:
        this.#sendJson(res, 404, { ok: false, code: 'unknown_command', message: `no route ${route}` });
    }
  }

  #sendJson(res, status, payload) {
    const body = JSON.stringify(payload);
    res.writeHead(status, { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' });
    res.end(body);
  }

  #sendPage(res, page) {
    const body = encodeNdjson(page.items);
    res.writeHead(200, {
      'Content-Type': 'application/x-ndjson; charset=utf-8',
      'Cache-Control': 'no-store',
      'X-Cursor': String(page.cursor),
      'X-Overflow': page.overflow ? '1' : '0',
    });
    res.end(body);
  }

  #readBody(req) {
    return new Promise((resolve, reject) => {
      const chunks = [];
      let size = 0;
      req.on('data', (chunk) => {
        size += chunk.length;
        if (size > MAX_BODY_BYTES) {
          reject(new Error('body too large'));
          req.destroy();
          return;
        }
        chunks.push(chunk);
      });
      req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
      req.on('error', reject);
    });
  }

  async #readJson(req) {
    const text = await this.#readBody(req);
    if (!text.trim()) return { ok: true, value: {} };
    try {
      return { ok: true, value: JSON.parse(text) };
    } catch {
      this.stats.malformed += 1;
      return { ok: false };
    }
  }

  // ------------------------------------------------------------------ instance

  async #handleInstance(req, res) {
    const parsed = await this.#readJson(req);
    if (!parsed.ok) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'body is not json' });
      return;
    }
    const body = parsed.value ?? {};
    const instanceId = typeof body.instanceId === 'string' ? body.instanceId : '';
    if (!instanceId) {
      this.#sendJson(res, 400, { ok: false, code: 'missing_param', message: 'instanceId is required' });
      return;
    }
    const kind = typeof body.kind === 'string' ? body.kind : 'editor';
    if (!['editor', 'standalone', 'ci', 'desktop-shell'].includes(kind)) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: `unknown instance kind ${kind}` });
      return;
    }
    const projectPath = typeof body.projectPath === 'string' ? body.projectPath : '';
    if (kind === 'editor') {
      for (const other of this.instances.values()) {
        if (other.instanceId === instanceId) continue;
        if (other.kind !== 'editor') continue;
        if (other.projectPath !== projectPath) continue;
        if (Date.now() - other.lastHeartbeatMs > HEARTBEAT_STALE_MS) continue;
        this.#sendJson(res, 409, {
          ok: false,
          code: 'duplicate_editor',
          message: `editor already connected for ${projectPath}: ${other.instanceId}`,
        });
        return;
      }
    }
    const instance = this.instances.get(instanceId) ?? {
      instanceId,
      commandCursor: 0,
      lastHeartbeatMs: Date.now(),
      state: null,
      stateHash: '',
    };
    instance.kind = kind;
    instance.unityVersion = typeof body.unityVersion === 'string' ? body.unityVersion : '';
    instance.buildId = typeof body.buildId === 'string' ? body.buildId : '';
    instance.pid = Number.isFinite(body.pid) ? body.pid : 0;
    instance.projectPath = projectPath;
    instance.lastHeartbeatMs = Date.now();
    instance.connectedAt = instance.connectedAt ?? Date.now();
    this.instances.set(instanceId, instance);
    this.#sendJson(res, 200, { ok: true, instanceId, protocol: PROTOCOL_VERSION });
  }

  #instanceList() {
    const now = Date.now();
    for (const [id, instance] of this.instances) {
      if (now - instance.lastHeartbeatMs > HEARTBEAT_STALE_MS * 10) this.instances.delete(id);
    }
    return [...this.instances.values()].map((instance) => ({
      instanceId: instance.instanceId,
      kind: instance.kind,
      unityVersion: instance.unityVersion,
      buildId: instance.buildId,
      pid: instance.pid,
      projectPath: instance.projectPath,
      lastHeartbeatMs: instance.lastHeartbeatMs,
      stale: now - instance.lastHeartbeatMs > HEARTBEAT_STALE_MS,
      connected: now - instance.lastHeartbeatMs <= HEARTBEAT_STALE_MS,
    }));
  }

  #resolveInstance(url, body) {
    const explicit = url.searchParams.get('instance') || (body && typeof body.instanceId === 'string' ? body.instanceId : '');
    if (explicit) return this.instances.get(explicit) ?? null;
    const live = [...this.instances.values()].filter((item) => Date.now() - item.lastHeartbeatMs <= HEARTBEAT_STALE_MS);
    if (live.length === 1) return live[0];
    return null;
  }

  // --------------------------------------------------------------------- state

  async #handleState(req, res, url) {
    const parsed = await this.#readJson(req);
    if (!parsed.ok) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'body is not json' });
      return;
    }
    const body = parsed.value ?? {};
    const instanceId = typeof body.instanceId === 'string' ? body.instanceId : url.searchParams.get('instance') ?? '';
    if (!instanceId) {
      this.#sendJson(res, 400, { ok: false, code: 'missing_param', message: 'instanceId is required' });
      return;
    }
    const instance = this.instances.get(instanceId) ?? { instanceId, kind: 'unknown', commandCursor: 0, stateHash: '' };
    const state = body.state && typeof body.state === 'object' ? body.state : {};
    instance.state = state;
    instance.lastHeartbeatMs = Date.now();
    this.instances.set(instanceId, instance);
    const hash = JSON.stringify(state);
    if (hash !== instance.stateHash) {
      instance.stateHash = hash;
      this.events.push({ v: 1, type: 'state.snapshot', payload: state });
      this.stats.events += 1;
    }
    this.#sendJson(res, 200, { ok: true });
  }

  #handleStateQuery(res, url) {
    const instance = this.#resolveInstance(url, null);
    if (!instance) {
      this.#sendJson(res, 404, { ok: false, code: 'not_ready', message: 'no connected instance' });
      return;
    }
    const ageMs = Date.now() - instance.lastHeartbeatMs;
    if (ageMs > HEARTBEAT_STALE_MS) {
      // A stale snapshot must not answer as if the runtime were alive: after Play stops the last
      // state still says playing=true, which would be a lie.
      this.#sendJson(res, 404, {
        ok: false,
        code: 'not_ready',
        message: `instance ${instance.instanceId} heartbeat is ${Math.round(ageMs / 1000)}s old`,
      });
      return;
    }
    this.#sendJson(res, 200, { ok: true, instanceId: instance.instanceId, state: instance.state ?? { phase: 'not_ready' } });
  }

  // ------------------------------------------------------------------- command

  async #handleCommand(req, res) {
    const clientId = this.#issueClientId(req);
    const parsed = await this.#readJson(req);
    if (!parsed.ok) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'body is not json' });
      return;
    }
    const message = parsed.value ?? {};
    if (message.v !== PROTOCOL_VERSION) {
      this.stats.malformed += 1;
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'v must be 1' });
      return;
    }
    if (typeof message.type !== 'string' || !message.type) {
      this.#sendJson(res, 400, { ok: false, code: 'missing_param', message: 'type is required' });
      return;
    }
    const known = COMMANDS[message.type];
    if (!known) {
      this.stats.unknown += 1;
      this.#sendJson(res, 400, {
        ok: false,
        code: 'unknown_command',
        message: `unknown command ${message.type}`,
        suggestions: suggest(message.type),
      });
      return;
    }
    const payload = message.payload;
    if (payload !== undefined && (payload === null || typeof payload !== 'object' || Array.isArray(payload))) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'payload must be an object' });
      return;
    }
    const id = typeof message.id === 'string' && message.id ? message.id : `${clientId}:s${++this.localIdSeq}`;
    this.#evictDedupe();
    const cached = this.dedupe.get(id);
    if (cached) {
      this.#sendJson(res, 200, { ok: true, id, seq: cached.seq, duplicated: true });
      return;
    }
    const seq = ++this.commandSeq;
    this.commands.push({
      seq,
      id,
      type: message.type,
      instance: typeof message.instance === 'string' ? message.instance : '',
      message: { v: PROTOCOL_VERSION, id, type: message.type, payload: payload ?? {} },
      consumedBy: new Set(),
    });
    this.dedupe.set(id, { seq, at: Date.now() });
    this.stats.queued += 1;
    this.#sendJson(res, 200, { ok: true, id, seq });
  }

  #evictDedupe() {
    const now = Date.now();
    for (const [id, entry] of this.dedupe) {
      if (now - entry.at > DEDUPE_WINDOW_MS) this.dedupe.delete(id);
    }
  }

  #handleCommandPull(res, url) {
    const since = Number(url.searchParams.get('since') ?? '0');
    const instanceId = url.searchParams.get('instance') ?? '';
    const instance = instanceId ? this.instances.get(instanceId) : this.#resolveInstance(url, null);
    const target = instance ? instance.instanceId : instanceId;
    const items = [];
    for (const entry of this.commands) {
      if (entry.seq <= since) continue;
      if (entry.instance && target && entry.instance !== target) continue;
      if (entry.consumedBy.has(target)) continue;
      entry.consumedBy.add(target);
      items.push(entry.message);
      this.stats.dispatched += 1;
    }
    if (instance && items.length > 0) instance.lastHeartbeatMs = Date.now();
    const cursor = this.commands.length > 0 ? this.commands[this.commands.length - 1].seq : since;
    this.#sendPage(res, { items, cursor, overflow: false });
    this.#pruneCommands();
  }

  #pruneCommands() {
    const keep = Math.max(this.ringLimit, 1000);
    if (this.commands.length > keep * 2) this.commands.splice(0, this.commands.length - keep);
  }

  async #handleResult(req, res) {
    const parsed = await this.#readJson(req);
    if (!parsed.ok) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'body is not json' });
      return;
    }
    const result = parsed.value ?? {};
    if (typeof result.id !== 'string' || !result.id) {
      this.stats.malformed += 1;
      this.#sendJson(res, 400, { ok: false, code: 'missing_param', message: 'id is required' });
      return;
    }
    this.results.push(result);
    this.stats.results += 1;
    const cached = this.dedupe.get(result.id);
    if (cached) cached.result = result;
    this.#sendJson(res, 200, { ok: true });
  }

  async #handleEvent(req, res) {
    const parsed = await this.#readJson(req);
    if (!parsed.ok) {
      this.#sendJson(res, 400, { ok: false, code: 'bad_param', message: 'body is not json' });
      return;
    }
    const event = parsed.value ?? {};
    if (typeof event.type !== 'string' || !event.type) {
      this.stats.malformed += 1;
      this.#sendJson(res, 400, { ok: false, code: 'missing_param', message: 'type is required' });
      return;
    }
    this.events.push(event);
    this.stats.events += 1;
    this.#sendJson(res, 200, { ok: true });
  }

  #handlePage(res, ring, url) {
    const since = Number(url.searchParams.get('since') ?? '0');
    this.#sendPage(res, ring.since(since));
  }

  // ---------------------------------------------------------------------- stat

  #stat() {
    const instances = this.#instanceList();
    return {
      ok: true,
      uptimeMs: Date.now() - this.startedAt,
      protocol: PROTOCOL_VERSION,
      buildId: BUILD_ID,
      pid: process.pid,
      queued: this.stats.queued,
      dispatched: this.stats.dispatched,
      results: this.stats.results,
      events: this.stats.events,
      dropped: this.stats.dropped,
      malformed: this.stats.malformed,
      unknown: this.stats.unknown,
      overflow: this.results.dropped + this.events.dropped,
      clients: this.clients.size,
      instances,
      resultsRing: this.results.size(),
      eventsRing: this.events.size(),
    };
  }
}

export const __testing = { EXIT };
