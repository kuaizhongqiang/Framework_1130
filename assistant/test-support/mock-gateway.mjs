// Local OpenAI-compatible gateway stub for tests. No network access, no real provider.
// Lives outside test/ so `node --test` does not treat this helper as a test file.
import { createServer } from 'node:http';

export function sseHead(response, extra = {}) {
  response.writeHead(200, { 'content-type': 'text/event-stream; charset=utf-8', ...extra });
}

export function send(response, chunk) {
  response.write(`data: ${JSON.stringify(chunk)}\n\n`);
}

export function done(response) {
  response.write('data: [DONE]\n\n');
  response.end();
}

/**
 * @param {(request: object, response: import('node:http').ServerResponse, body: object) => void} respond
 */
export async function startGateway(respond) {
  const requests = [];
  const server = createServer((request, response) => {
    const parts = [];
    request.on('data', (chunk) => parts.push(chunk));
    request.on('end', () => {
      let body = null;
      try {
        body = JSON.parse(Buffer.concat(parts).toString('utf8'));
      } catch {
        body = null;
      }
      requests.push({ method: request.method, url: request.url, headers: request.headers, body });
      respond(request, response, body);
    });
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();

  return {
    url: `http://127.0.0.1:${port}/v1`,
    requests,
    close: () =>
      new Promise((resolve) => {
        server.closeAllConnections?.();
        server.close(() => resolve());
      }),
  };
}
