// HTTP client for the CLI service. Used by the command tree and by scripts.
// Results are dispatched by id from a single long-poll loop, so concurrent
// commands and multiple clients never steal each other's results.

import { decodeNdjson } from './ndjson.mjs';
import { readPortFile } from './portfile.mjs';
import {
  CliError,
  COMMAND_TIMEOUT_MS,
  ENV_HOST,
  ENV_PORT,
  ENV_TOKEN,
  EXIT,
  HOST,
  RESULT_POLL_MS,
  exitCodeForErrorCode,
} from './protocol.mjs';

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function readDetail(response) {
  const text = await response.text();
  if (!text) return null;
  try {
    return JSON.parse(text);
  } catch {
    return { ok: response.ok, message: text };
  }
}

export class CliClient {
  constructor(options = {}) {
    this.host = options.host ?? process.env[ENV_HOST] ?? HOST;
    const envPort = process.env[ENV_PORT] ? Number(process.env[ENV_PORT]) : 0;
    this.port = Number(options.port ?? envPort ?? 0) || 0;
    this.explicitPort = options.port !== undefined && Number(options.port) > 0;
    this.token = options.token ?? process.env[ENV_TOKEN] ?? '';
    this.timeoutMs = options.timeoutMs ?? COMMAND_TIMEOUT_MS;
    this.clientId = '';
    this.seq = 0;
    this.resultCursor = 0;
    this.waiters = new Map();
    this.polling = false;
    this.portFromFile = false;
  }

  get baseUrl() {
    return `http://${this.host}:${this.port}`;
  }

  resolvePort(force = false) {
    if (this.portFromFile && !force) return this.port;
    if (this.explicitPort) return this.port;
    if (process.env[ENV_PORT]) return this.port;
    const file = readPortFile();
    if (!file || !Number.isFinite(file.port)) return 0;
    this.port = file.port;
    if (!this.token && typeof file.token === 'string') this.token = file.token;
    this.portFromFile = true;
    return this.port;
  }

  async request(method, path, body) {
    if (!this.port) {
      this.resolvePort();
      if (!this.port) {
        throw new CliError('unreachable', `cli service is not running (no port.json under the state dir)`, EXIT.unreachable);
      }
    }
    const headers = { 'X-Cli-Token': this.token, 'X-Cli-Client': this.clientId || '' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    let response;
    try {
      response = await fetch(`${this.baseUrl}${path}`, {
        method,
        headers,
        body: body === undefined ? undefined : JSON.stringify(body),
      });
    } catch (error) {
      throw new CliError(
        'unreachable',
        `cli service unreachable at ${this.baseUrl}: ${error && error.message ? error.message : error}`,
        EXIT.unreachable,
      );
    }
    return response;
  }

  async health() {
    const response = await this.request('GET', '/health');
    const detail = await readDetail(response);
    if (!response.ok || !detail || detail.ok !== true) {
      throw new CliError('unreachable', `cli service health failed: ${detail && detail.message ? detail.message : response.status}`, EXIT.unreachable);
    }
    if (detail.clientId) this.clientId = detail.clientId;
    return detail;
  }

  async ensure() {
    if (!this.clientId) await this.health();
    return this;
  }

  async register(instance) {
    await this.ensure();
    const response = await this.request('POST', '/v1/instance', instance);
    const detail = await readDetail(response);
    if (!response.ok || !detail || detail.ok !== true) {
      const code = detail && detail.code ? detail.code : 'exception';
      throw Object.assign(new Error(detail && detail.message ? detail.message : 'register failed'), { code });
    }
    return detail;
  }

  async instances() {
    await this.ensure();
    const response = await this.request('GET', '/v1/instances');
    const detail = await readDetail(response);
    return detail && Array.isArray(detail.instances) ? detail.instances : [];
  }

  async state(instance) {
    await this.ensure();
    const query = instance ? `?instance=${encodeURIComponent(instance)}` : '';
    const response = await this.request('GET', `/v1/state${query}`);
    const detail = await readDetail(response);
    if (!response.ok || !detail || detail.ok !== true) {
      const error = new Error(detail && detail.message ? detail.message : `state failed: ${response.status}`);
      error.code = detail && detail.code ? detail.code : 'exception';
      error.exitCode = error.code === 'not_ready' ? EXIT.unreachable : exitCodeForErrorCode(error.code);
      throw error;
    }
    return detail;
  }

  async stat() {
    await this.ensure();
    const response = await this.request('GET', '/v1/stat');
    return readDetail(response);
  }

  async events(since = 0) {
    await this.ensure();
    const response = await this.request('GET', `/v1/events?since=${since}`);
    return this.#page(response);
  }

  async results(since = 0) {
    await this.ensure();
    const response = await this.request('GET', `/v1/results?since=${since}`);
    return this.#page(response);
  }

  async #page(response) {
    const text = await response.text();
    const cursor = Number(response.headers.get('x-cursor') ?? '0');
    return {
      cursor: Number.isFinite(cursor) ? cursor : 0,
      overflow: response.headers.get('x-overflow') === '1',
      items: decodeNdjson(text),
    };
  }

  /**
   * Send one command.
   * - wait: false  -> return {id, pending:true} as soon as the queue accepted it
   * - otherwise    -> resolve with the result, or {ok:false, code:'pending'} on timeout
   */
  async command(type, payload = {}, options = {}) {
    await this.ensure();
    const id = `${this.clientId}:${++this.seq}`;
    const body = { v: 1, id, type, payload };
    if (options.instance) body.instance = options.instance;
    const response = await this.request('POST', '/v1/command', body);
    const detail = await readDetail(response);
    if (!response.ok || !detail || detail.ok !== true) {
      const code = detail && detail.code ? detail.code : 'bad_param';
      const error = new Error(detail && detail.message ? detail.message : `command rejected: ${response.status}`);
      error.code = code;
      error.exitCode = exitCodeForErrorCode(code);
      error.suggestions = Array.isArray(detail && detail.suggestions) ? detail.suggestions : [];
      throw error;
    }
    const commandId = detail.id ?? id;
    if (options.wait === false) return { id: commandId, seq: detail.seq, pending: true };
    return this.#waitForResult(commandId, options.timeoutMs ?? this.timeoutMs);
  }

  #waitForResult(id, timeoutMs) {
    return new Promise((resolve) => {
      const timer = setTimeout(() => {
        this.waiters.delete(id);
        resolve({ ok: false, code: 'pending', message: `no result for ${id} within ${timeoutMs}ms`, id });
      }, timeoutMs);
      this.waiters.set(id, { resolve, timer });
      this.#ensurePolling();
    });
  }

  #ensurePolling() {
    if (this.polling) return;
    this.polling = true;
    const loop = async () => {
      try {
        while (this.waiters.size > 0) {
          const page = await this.results(this.resultCursor);
          this.resultCursor = page.cursor;
          for (const item of page.items) {
            if (!item || typeof item.id !== 'string') continue;
            const waiter = this.waiters.get(item.id);
            if (!waiter) continue;
            this.waiters.delete(item.id);
            clearTimeout(waiter.timer);
            waiter.resolve(item);
          }
          await sleep(RESULT_POLL_MS);
        }
      } catch {
        // transient failure: keep looping while waiters remain
        if (this.waiters.size > 0) await sleep(RESULT_POLL_MS);
        if (this.waiters.size > 0) return loop();
      } finally {
        if (this.waiters.size === 0) this.polling = false;
      }
    };
    loop();
  }
}
