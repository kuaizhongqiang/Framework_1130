// Deterministic fake model for P1 (no network). It echoes the last user message in
// chunks so the SSE path, cancellation and usage accounting can be tested offline.
// Model interface (the only contract the turn runner knows):
//   { id, stream({ messages, system, tools, signal }) -> AsyncIterable<chunk> }
// chunk: { type:'delta', text } | { type:'tool_call', callId, name, args } |
//        { type:'finish', reason, usage:{in,out,cacheHit,cacheMiss,estimated} }

const sleep = (ms, signal) =>
  new Promise((resolve, reject) => {
    if (signal?.aborted) {
      reject(signal.reason ?? new Error('aborted'));
      return;
    }
    const timer = setTimeout(() => {
      signal?.removeEventListener?.('abort', onAbort);
      resolve();
    }, ms);
    const onAbort = () => {
      clearTimeout(timer);
      reject(signal.reason ?? new Error('aborted'));
    };
    signal?.addEventListener?.('abort', onAbort, { once: true });
  });

export function createFakeModel({ id = 'fake-echo', chunks = 3, delayMs = 0, script } = {}) {
  return {
    id,
    async *stream({ messages, tools = [], signal }) {
      if (typeof script === 'function') {
        yield* script({ messages, tools, signal, sleep });
        return;
      }

      const lastUser = [...messages].reverse().find((message) => message.role === 'user');
      const text = typeof lastUser?.content === 'string' ? lastUser.content : '';
      const size = Math.max(1, Math.ceil(text.length / Math.max(1, chunks)));
      let output = '';

      for (let index = 0; index < text.length || index === 0; index += size) {
        if (delayMs > 0) await sleep(delayMs, signal);
        const piece = text.slice(index, index + size);
        output += piece;
        yield { type: 'delta', text: piece };
        if (index + size >= text.length) break;
      }

      const inputChars = messages.reduce((sum, message) => sum + String(message.content ?? '').length, 0);
      yield {
        type: 'finish',
        reason: 'stop',
        usage: {
          in: Math.ceil(inputChars / 4),
          out: Math.ceil(output.length / 4),
          cacheHit: 0,
          cacheMiss: Math.ceil(inputChars / 4),
          estimated: true,
        },
      };
    },
  };
}
