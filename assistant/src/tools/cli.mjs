// CLI control-channel client used by the assistant's `cli.*` server tools.
// Discovery is the same as cli/src/core/portfile.mjs: port.json under the state dir,
// token included; the service is authoritative and Unity is the only consumer of the
// command-pull endpoint (the assistant must never poll it; gate enforces the string).
import { existsSync, readFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';

export const ENV_STATE_DIR = 'FRAMEWORK_CLI_STATE_DIR';
export const ENV_PORT = 'FRAMEWORK_CLI_PORT';
export const ENV_HOST = 'FRAMEWORK_CLI_HOST';
export const ENV_TOKEN = 'FRAMEWORK_CLI_TOKEN';

const HOST = '127.0.0.1';
const POLL_MS = 200;

export function cliStateDir(env = process.env) {
  const override = env[ENV_STATE_DIR];
  if (override) return override;
  if (process.platform === 'win32') {
    const base = env.LOCALAPPDATA || join(homedir(), 'AppData', 'Local');
    return join(base, 'Framework1130', 'cli');
  }
  return join(homedir(), '.framework1130', 'cli');
}

export function readPortFile(env = process.env) {
  const file = join(cliStateDir(env), 'port.json');
  if (!existsSync(file)) return null;
  try {
    const parsed = JSON.parse(readFileSync(file, 'utf8'));
    return parsed && typeof parsed === 'object' ? parsed : null;
  } catch {
    return null;
  }
}

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function parseNdjson(text) {
  const items = [];
  for (const line of String(text).split('\n')) {
    const trimmed = line.trim();
    if (!trimmed) continue;
    try {
      items.push(JSON.parse(trimmed));
    } catch {
      // torn tail: ignore the fragment like cli/src/core/ndjson.mjs does
    }
  }
  return items;
}

/**
 * @param {object} [options]
 * @param {Record<string,string>} [options.env]
 * @param {Function} [options.fetchImpl]
 */
export function createCliClient({ env = process.env, fetchImpl = globalThis.fetch } = {}) {
  const explicitPort = env[ENV_PORT] ? Number(env[ENV_PORT]) : 0;
  const host = env[ENV_HOST] ?? HOST;
  let cached = null;

  /** Resolve port + token from env/port.json; null when no service is discoverable. */
  function resolve() {
    if (cached) return cached;
    const file = readPortFile(env);
    const port = explicitPort || (file && Number.isFinite(file.port) ? file.port : 0);
    const token = env[ENV_TOKEN] ?? (file && typeof file.token === 'string' ? file.token : '');
    if (!port) return null;
    cached = { port, token, base: `http://${host}:${port}` };
    return cached;
  }

  async function request(path, { method = 'GET', body, token = true, timeoutMs = 5000 } = {}) {
    const target = resolve();
    if (!target) return { ok: false, code: 'not_ready', message: 'cli service not discoverable (no port.json)' };
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(new Error('cli request timeout')), timeoutMs);
    timer.unref?.();
    try {
      const response = await fetchImpl(`${target.base}${path}`, {
        method,
        headers: {
          ...(token ? { 'X-Cli-Token': target.token ?? '' } : {}),
          ...(body === undefined ? {} : { 'content-type': 'application/json' }),
        },
        body: body === undefined ? undefined : JSON.stringify(body),
        signal: controller.signal,
      });
      const text = await response.text();
      return { status: response.status, ok: response.ok, text, headers: response.headers };
    } catch (error) {
      return { ok: false, code: 'not_ready', message: `cli unreachable: ${String(error?.message ?? error).slice(0, 120)}` };
    } finally {
      clearTimeout(timer);
    }
  }

  return {
    /** Reset discovery cache (a restarted service gets a new port). */
    reset() {
      cached = null;
    },

    /** Discovered endpoint (port + base URL), or null when no service is running. */
    describe() {
      const target = resolve();
      return target ? { port: target.port, base: target.base } : null;
    },

    async health() {
      const response = await request('/health', { token: false, timeoutMs: 1500 });
      if (response.ok === false && response.code) return response;
      if (!response.ok) return { ok: false, code: 'not_ready', message: `cli health ${response.status}` };
      try {
        return JSON.parse(response.text);
      } catch {
        return { ok: false, code: 'exception', message: 'cli health returned non-JSON' };
      }
    },

    async state() {
      const response = await request('/v1/state', { timeoutMs: 3000 });
      if (response.ok === false && response.code) return response;
      let detail = null;
      try {
        detail = JSON.parse(response.text);
      } catch {
        return { ok: false, code: 'exception', message: 'cli state returned non-JSON' };
      }
      if (!response.ok || detail?.ok !== true) {
        return {
          ok: false,
          code: detail?.code ?? 'not_ready',
          message: detail?.message ?? `cli state ${response.status}`,
        };
      }
      const state = detail.state ?? {};
      return {
        ok: true,
        value: {
          instanceId: detail.instanceId ?? null,
          phase: state.phase ?? 'unknown',
          playing: state.playing === true,
          clipId: state.clipId ?? null,
          taskType: state.taskType ?? null,
          stepId: state.stepId ?? null,
          bridge: state.bridge ?? null,
        },
      };
    },

    async results(since = 0) {
      const response = await request(`/v1/results?since=${encodeURIComponent(since)}`, { timeoutMs: 3000 });
      if (response.ok === false && response.code) return { ok: false, code: response.code, message: response.message };
      const cursor = Number(response.headers?.get?.('x-cursor') ?? 0);
      return {
        ok: true,
        cursor: Number.isFinite(cursor) && cursor > 0 ? cursor : since,
        items: parseNdjson(response.text),
      };
    },

    /** Send one command and wait for its result by id (never touches the command-pull endpoint). */
    async command(type, payload = {}, { timeoutMs = 10000 } = {}) {
      const target = resolve();
      if (!target) return { ok: false, code: 'not_ready', message: 'cli service not discoverable (no port.json)' };
      const health = await this.health();
      if (health.ok !== true) return { ok: false, code: health.code ?? 'not_ready', message: health.message ?? 'cli not ready' };

      const clientId = health.clientId ?? 'assistant';
      const id = `${clientId}:a${Date.now().toString(36)}`;
      const response = await request('/v1/command', {
        method: 'POST',
        body: { v: 1, id, type, payload },
        timeoutMs: 5000,
      });
      if (response.ok === false && response.code) return { ok: false, code: response.code, message: response.message };
      let accepted = null;
      try {
        accepted = JSON.parse(response.text);
      } catch {
        return { ok: false, code: 'exception', message: 'command enqueue returned non-JSON' };
      }
      if (!response.ok || accepted?.ok !== true) {
        return { ok: false, code: accepted?.code ?? 'bad_param', message: accepted?.message ?? `command rejected ${response.status}` };
      }

      const commandId = accepted.id ?? id;
      const deadline = Date.now() + timeoutMs;
      let since = 0;
      while (Date.now() < deadline) {
        const page = await this.results(since);
        if (page.ok === false) return { ok: false, code: page.code ?? 'not_ready', message: page.message };
        for (const item of page.items) {
          if (item?.id === commandId) {
            return {
              ok: item.ok === true,
              code: item.code ?? (item.ok === true ? 'ok' : 'exception'),
              message: item.message ?? '',
              data: item.data,
            };
          }
        }
        since = Math.max(since, page.cursor ?? since);
        await sleep(POLL_MS);
      }
      return { ok: false, code: 'timeout', message: `no command.result for ${commandId} within ${timeoutMs}ms` };
    },
  };
}
