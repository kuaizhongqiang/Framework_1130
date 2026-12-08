// Page-side bridge: hosts window.__frameworkBridge.onUpstream, strictly parses upstream,
// throttles + dedupes downstream, and keeps the five contract counters.
// All parsing decisions live in envelope.ts (pure, unit tested).
import {
  emptyStats,
  isUpstreamType,
  parseUpstream,
  serializeDownstream,
  shouldSend,
  type BridgeStats,
  type Envelope,
  type SendState,
} from './envelope';

export type UpstreamHandler = (envelope: Envelope) => void;
export type DownstreamSender = (json: string) => void;

export interface Bridge {
  attach(sender: DownstreamSender): void;
  on(type: string, handler: UpstreamHandler): () => void;
  send(type: string, payload: Record<string, unknown>, id?: string): void;
  flush(): void;
  dispose(): void;
  stats(): BridgeStats;
  readonly hostMounted: boolean;
}

export interface BridgeOptions {
  /** Injectable for tests; defaults to the real window. */
  host?: Record<string, unknown>;
  now?: () => number;
  onWarning?: (message: string) => void;
}

export function createBridge(options: BridgeOptions = {}): Bridge {
  const now = options.now ?? (() => Date.now());
  const warn = options.onWarning ?? ((message: string) => console.warn('[bridge] ' + message));
  const stats = emptyStats();
  const handlers = new Map<string, Set<UpstreamHandler>>();
  const pending = new Map<string, { json: string; timer: ReturnType<typeof setTimeout> | null }>();
  const sendStates = new Map<string, SendState>();

  let sender: DownstreamSender | null = null;

  const host = options.host ?? (typeof window === 'undefined' ? undefined : (window as unknown as Record<string, unknown>));

  const dispatch = (envelope: Envelope) => {
    const set = handlers.get(envelope.type);
    if (!set || set.size === 0) return;
    for (const handler of [...set]) {
      try {
        handler(envelope);
      } catch (error) {
        warn(`handler failed for ${envelope.type}: ${String(error)}`);
      }
    }
  };

  const onUpstream = (raw: unknown) => {
    if (typeof raw !== 'string') {
      stats.malformed++;
      warn('upstream is not a string');
      return;
    }

    const parsed = parseUpstream(raw);
    if (!parsed.ok) {
      if (parsed.reason === 'unknown') stats.unknown++;
      else stats.malformed++;
      warn(`dropped ${parsed.reason} upstream: ${raw.slice(0, 200)}`);
      return;
    }

    dispatch(parsed.envelope);
  };

  let hostMounted = false;
  if (host) {
    const existing = host.__frameworkBridge as Record<string, unknown> | undefined;
    if (existing && typeof existing.onUpstream === 'function') {
      // Never overwrite someone else's forwarder (mockup / hot reload / older shell).
      hostMounted = true;
    } else {
      host.__frameworkBridge = { onUpstream };
      hostMounted = true;
    }
  }

  const emitNow = (type: string, json: string) => {
    if (!sender) {
      stats.unattached++;
      return;
    }
    try {
      sender(json);
      stats.sent++;
      sendStates.set(type, { lastSentAt: now(), lastPayload: json });
    } catch (error) {
      warn(`downstream send failed for ${type}: ${String(error)}`);
    }
  };

  return {
    get hostMounted() {
      return hostMounted;
    },
    attach(next) {
      sender = next;
      // A late attach is not a retry: queued expectations are flushed only on explicit flush().
      hostMounted = true;
    },
    on(type, handler) {
      if (!isUpstreamType(type)) warn(`subscribing to unknown upstream type: ${type}`);
      let set = handlers.get(type);
      if (!set) {
        set = new Set();
        handlers.set(type, set);
      }
      set.add(handler);
      return () => set.delete(handler);
    },
    send(type, payload, id) {
      const json = serializeDownstream(type, payload, id);
      const decision = shouldSend(sendStates.get(type), json, now());

      if (decision.duplicate) {
        stats.dropped++;
        return;
      }
      if (decision.throttled) {
        const slot = pending.get(type);
        if (slot?.timer) clearTimeout(slot.timer);
        pending.set(type, {
          json,
          timer: setTimeout(() => {
            pending.delete(type);
            emitNow(type, json);
          }, 50),
        });
        return;
      }

      emitNow(type, json);
    },
    flush() {
      for (const [type, slot] of [...pending]) {
        if (slot.timer) clearTimeout(slot.timer);
        pending.delete(type);
        emitNow(type, slot.json);
      }
    },
    dispose() {
      for (const slot of pending.values()) if (slot.timer) clearTimeout(slot.timer);
      pending.clear();
      handlers.clear();
      sender = null;
    },
    stats() {
      return { ...stats };
    },
  };
}
