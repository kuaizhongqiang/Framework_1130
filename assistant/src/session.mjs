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

  return {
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

    /** Chat messages for the model, in order: append-only, no rewriting (I1). */
    history(sessionId) {
      const events = readAll(sessionId) ?? [];
      const messages = [];
      for (const event of events) {
        if (event.type === 'user') messages.push({ role: 'user', content: event.text });
        else if (event.type === 'assistant' && typeof event.text === 'string' && event.text.length > 0) {
          messages.push({ role: 'assistant', content: event.text });
        }
      }
      return messages.slice(-Math.max(1, maxTurns) * 2);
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
}
