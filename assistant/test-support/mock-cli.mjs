// Local CLI control-channel stub for tests (mirrors cli/src/core/service.mjs shapes).
// Never proxies to a real service; no network access beyond loopback.
import { createServer } from 'node:http';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';

/**
 * @param {object} [options]
 * @param {object} [options.state] snapshot returned by GET /v1/state
 * @param {Array} [options.logEntries] entries returned for log.query
 * @param {string} [options.token]
 * @param {(command: object) => object} [options.dataFor] per-command result data
 */
export async function startMockCli({ state = {}, logEntries = [], token = 'cli-test-token', dataFor } = {}) {
  const commands = [];
  const results = [];
  let seq = 0;

  const server = createServer((request, response) => {
    const url = new URL(request.url ?? '/', 'http://127.0.0.1');
    const send = (status, body, headers = {}) => {
      const payload = JSON.stringify(body);
      response.writeHead(status, { 'content-type': 'application/json', ...headers });
      response.end(payload);
    };

    if (request.method === 'GET' && url.pathname === '/health') {
      send(200, { ok: true, pid: process.pid, buildId: 'cli-test', protocol: 1, instances: 1, clientId: 'assistant' });
      return;
    }

    if (request.headers['x-cli-token'] !== token) {
      send(401, { ok: false, code: 'permission_denied', message: 'bad token' });
      return;
    }

    if (request.method === 'GET' && url.pathname === '/v1/state') {
      if (state === null) {
        send(404, { ok: false, code: 'not_ready', message: 'no connected instance' });
        return;
      }
      send(200, { ok: true, instanceId: 'inst-1', state });
      return;
    }

    if (request.method === 'GET' && url.pathname === '/v1/results') {
      const since = Number(url.searchParams.get('since') ?? '0');
      const page = results.filter((item) => item.seq > since);
      const cursor = page.length ? page.at(-1).seq : since;
      response.writeHead(200, { 'content-type': 'application/x-ndjson', 'x-cursor': String(cursor) });
      response.end(page.map((item) => `${JSON.stringify(item)}\n`).join(''));
      return;
    }

    if (request.method === 'POST' && url.pathname === '/v1/command') {
      const parts = [];
      request.on('data', (chunk) => parts.push(chunk));
      request.on('end', () => {
        const body = JSON.parse(Buffer.concat(parts).toString('utf8'));
        commands.push(body);
        seq += 1;
        const data = dataFor ? dataFor(body) : body.type === 'log.query' ? { entries: logEntries } : { ok: true };
        results.push({ seq, id: body.id, ok: true, code: 'ok', message: '', data });
        send(200, { ok: true, id: body.id, seq });
      });
      return;
    }

    send(404, { ok: false, code: 'unknown_command', message: `no route ${request.method} ${url.pathname}` });
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();

  return {
    port,
    token,
    commands,
    results,
    /** Write port.json into an isolated state dir so the assistant can discover it. */
    writePortFile(stateDir) {
      mkdirSync(stateDir, { recursive: true });
      writeFileSync(join(stateDir, 'port.json'), JSON.stringify({ port, token, pid: process.pid, protocol: 1 }), 'utf8');
      return stateDir;
    },
    close: () =>
      new Promise((resolve) => {
        server.closeAllConnections?.();
        server.close(() => resolve());
      }),
  };
}
