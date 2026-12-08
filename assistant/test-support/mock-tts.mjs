// Local stand-in for DeepSeek TTS (POST /v1/tools/tts). No network beyond loopback.
import { createServer } from 'node:http';

/** Minimal RIFF/WAVE header so the browser would accept it as audio. */
export const WAV_BYTES = Buffer.concat([
  Buffer.from('RIFF', 'ascii'),
  Buffer.from([0x24, 0x00, 0x00, 0x00]),
  Buffer.from('WAVEfmt ', 'ascii'),
  Buffer.from([0x10, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x40, 0x1f, 0x00, 0x00, 0x80, 0x3e, 0x00, 0x00, 0x02, 0x00, 0x10, 0x00]),
  Buffer.from('data', 'ascii'),
  Buffer.from([0x00, 0x00, 0x00, 0x00]),
]);

/**
 * @param {object} [options]
 * @param {number} [options.status] upstream status (200 = success)
 * @param {Buffer} [options.body] audio bytes for success
 */
export async function startMockTts({ status = 200, body = WAV_BYTES } = {}) {
  const requests = [];
  const server = createServer((request, response) => {
    const chunks = [];
    request.on('data', (chunk) => chunks.push(chunk));
    request.on('end', () => {
      const raw = Buffer.concat(chunks).toString('utf8');
      let parsed = null;
      try {
        parsed = JSON.parse(raw);
      } catch {
        parsed = raw;
      }
      requests.push({ method: request.method, url: request.url, headers: request.headers, body: parsed });

      if (status !== 200) {
        response.writeHead(status, { 'content-type': 'application/json' });
        response.end(JSON.stringify({ error: { message: 'mock tts failure' } }));
        return;
      }
      response.writeHead(200, { 'content-type': 'audio/wav' });
      response.end(body);
    });
  });

  await new Promise((resolve) => server.listen(0, '127.0.0.1', resolve));
  const { port } = server.address();

  return {
    url: `http://127.0.0.1:${port}`,
    port,
    requests,
    close: () =>
      new Promise((resolve) => {
        server.closeAllConnections?.();
        server.close(() => resolve());
      }),
  };
}
