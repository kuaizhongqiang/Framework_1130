// Append-only session store: one JSON object per line, `seq` strictly increasing.
// Invariant I1 of design/assistant.md §6: nothing is ever rewritten or reordered.
// Files live outside the repository (sessions/ next to config.json).
import { appendFileSync, existsSync, mkdirSync, readFileSync, readdirSync, rmSync, statSync } from 'node:fs';
import { randomUUID } from 'node:crypto';
import { join } from 'node:path';

const SESSION_ID = /^s-[a-z0-9]{6,}-[0-9a-f]{8}$/;

export const isSessionId = (value) => typeof value === 'string' && SESSION_ID.test(value);

export function newSessionId(now = Date.now()) {
  return `s-${now.toString(36)}-${randomUUID().slice(0, 8)}`;
}

export function createSessionStore({ dir, maxTurns = 40 }) {
  const root = dir;

  function ensure() {
    mkdirSync(root, { recursive: true });
  }

  function fileOf(sessionId) {
    return join(root, `${sessionId}.jsonl`);
  }

  /** Read every event; malformed lines are skipped (never throw on a torn tail). */
  function readAll(sessionId) {
    const file = fileOf(sessionId);
    if (!existsSync(file)) return null;
    const text = readFileSync(file, 'utf8');
    const events = [];
    for (const line of text.split('\n')) {
      const trimmed = line.trim();
      if (!trimmed) continue;
      try {
        events.push(JSON.parse(trimmed));
      } catch {
        // torn tail from an interrupted write: drop the fragment, keep the rest
      }
    }
    return events;
  }

  function lastSeq(events) {
    return events.reduce((max, event) => (Number.isInteger(event.seq) && event.seq > max ? event.seq : max), 0);
  }

  const api = {
    dir: root,

    create() {
      ensure();
      const sessionId = newSessionId();
      appendFileSync(fileOf(sessionId), `${JSON.stringify({ seq: 1, type: 'session', createdAt: new Date().toISOString() })}\n`, 'utf8');
      return sessionId;
    },

    exists(sessionId) {
      return existsSync(fileOf(sessionId));
    },

    append(sessionId, event) {
      ensure();
      const events = readAll(sessionId) ?? [];
      const seq = lastSeq(events) + 1;
      const record = { seq, ...event };
      appendFileSync(fileOf(sessionId), `${JSON.stringify(record)}\n`, 'utf8');
      return record;
    },

    /** Read events newest-last, optionally paged backwards from `before`. */
    read(sessionId, { before, limit = 200 } = {}) {
      const events = readAll(sessionId);
      if (events === null) return null;
      const bounded = events.filter((event) => (before === undefined ? true : event.seq < before));
      const page = bounded.slice(Math.max(0, bounded.length - limit));
      return { events: page, hasMore: bounded.length > page.length };
    },

    /**
     * Chat messages for the model, in order: append-only, no rewriting (I1).
     * Tool chains keep the OpenAI shape: assistant(tool_calls) immediately followed by
     * one tool message per call, keyed by tool_call_id (I4).
     */
    history(sessionId) {
      return windowOf(sessionId).messages;
    },

    /**
     * Same as history(), plus whether the tail window dropped earlier turns. A shifted
     * window changes the request prefix, so the caller must tell the page (issue #44).
     */
    window(sessionId) {
      return windowOf(sessionId);
    },

    _messages(sessionId) {
      const events = readAll(sessionId) ?? [];
      const messages = [];
      for (const event of events) {
        if (event.type === 'user') {
          messages.push({ role: 'user', content: event.text });
          continue;
        }
        if (event.type === 'context') {
          // Persisted once per turn so the next request replays it as an exact prefix (I2/I5).
          messages.push({ role: 'user', content: event.text });
          continue;
        }
        if (event.type === 'assistant') {
          const calls = Array.isArray(event.toolCalls) ? event.toolCalls : [];
          const text = typeof event.text === 'string' ? event.text : '';
          if (calls.length === 0) {
            if (text.length > 0) messages.push({ role: 'assistant', content: text });
            continue;
          }
          messages.push({
            role: 'assistant',
            content: text.length > 0 ? text : null,
            // Thinking-mode models need their previous reasoning echoed with tool_calls.
            ...(typeof event.reasoning === 'string' && event.reasoning ? { reasoning_content: event.reasoning } : {}),
            tool_calls: calls.map((call) => ({
              id: call.callId,
              type: 'function',
              function: { name: call.name, arguments: JSON.stringify(call.args ?? {}) },
            })),
          });
          continue;
        }
        if (event.type === 'tool') {
          messages.push({
            role: 'tool',
            tool_call_id: event.callId,
            content: JSON.stringify({ outcome: event.outcome, code: event.code, value: event.value ?? null }),
          });
        }
      }

      return messages;
    },

    usage(sessionId) {
      const events = readAll(sessionId) ?? [];
      const total = { in: 0, out: 0, cacheHit: 0, cacheMiss: 0, estimated: false };
      for (const event of events) {
        if (event.type !== 'usage') continue;
        total.in += event.in ?? 0;
        total.out += event.out ?? 0;
        total.cacheHit += event.cacheHit ?? 0;
        total.cacheMiss += event.cacheMiss ?? 0;
        if (event.estimated) total.estimated = true;
      }
      return total;
    },

    remove(sessionId) {
      const file = fileOf(sessionId);
      if (!existsSync(file)) return false;
      rmSync(file);
      return true;
    },

    list() {
      if (!existsSync(root)) return [];
      return readdirSync(root)
        .filter((name) => name.endsWith('.jsonl'))
        .map((name) => {
          const file = join(root, name);
          return { sessionId: name.slice(0, -6), bytes: statSync(file).size, mtimeMs: statSync(file).mtimeMs };
        });
    },
  };

  /**
   * Tail window plus a shift flag. A shifted window changes the prefix, so the turn must
   * surface it (issue #44) instead of silently losing the KV cache.
   */
  function windowOf(sessionId) {
    const messages = api._messages(sessionId);
    const limit = Math.max(1, maxTurns) * 2;
    const sliced = messages.slice(-limit);
    // Never start the window with a tool result or an orphan assistant turn.
    while (sliced.length > 0 && sliced[0].role !== 'user') sliced.shift();
    return { messages: sliced, shifted: sliced.length < messages.length };
  }

  return api;
}
