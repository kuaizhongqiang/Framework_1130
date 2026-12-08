// SSE framing. Contract: design/assistant.md §4 — `event: <name>` + `data: <json>` + blank line.
// The parser exists for tests and for the page-side client; it accepts CRLF and ignores comments.

export function encodeSse(event, data = {}) {
  return `event: ${event}\ndata: ${JSON.stringify(data)}\n\n`;
}

/** Parse a full SSE body into [{ event, data }]; unknown/comment lines are skipped. */
export function parseSse(text) {
  const frames = [];
  for (const block of String(text).split(/\r?\n\r?\n/)) {
    if (!block.trim()) continue;
    let event = null;
    const dataLines = [];
    for (const line of block.split(/\r?\n/)) {
      if (!line || line.startsWith(':')) continue;
      const colon = line.indexOf(':');
      if (colon < 0) continue;
      const field = line.slice(0, colon);
      const value = line.slice(colon + 1).replace(/^ /, '');
      if (field === 'event') event = value;
      else if (field === 'data') dataLines.push(value);
    }
    if (event === null) continue;
    let data = {};
    if (dataLines.length) {
      try {
        data = JSON.parse(dataLines.join('\n'));
      } catch {
        data = { raw: dataLines.join('\n') };
      }
    }
    frames.push({ event, data });
  }
  return frames;
}

/** Minimal writer: headers once, `write(event, data)`, optional keepalive, `end()`. */
export function createSseWriter(response, { keepaliveMs = 15000, onClose } = {}) {
  let closed = false;
  let timer = null;

  response.writeHead(200, {
    'Content-Type': 'text/event-stream; charset=utf-8',
    'Cache-Control': 'no-store',
    Connection: 'keep-alive',
    'X-Accel-Buffering': 'no',
  });

  const stopKeepalive = () => {
    if (timer) {
      clearInterval(timer);
      timer = null;
    }
  };

  response.on('close', () => {
    closed = true;
    stopKeepalive();
    onClose?.();
  });

  if (keepaliveMs > 0) {
    timer = setInterval(() => {
      if (closed) return;
      response.write(encodeSse('keepalive', {}));
    }, keepaliveMs);
    timer.unref?.();
  }

  return {
    get closed() {
      return closed;
    },
    write(event, data) {
      if (closed) return false;
      response.write(encodeSse(event, data));
      return true;
    },
    end() {
      if (closed) return;
      closed = true;
      stopKeepalive();
      response.end();
    },
  };
}
