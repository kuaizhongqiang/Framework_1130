// Unity session orchestration: load -> attach bridge -> ready ONLY on boot.ready.
// Commands carry ids and resolve through command.result; expectations are re-sent after ready
// because anything sent before attach is lost by contract.
import { BRIDGE_NAMES } from '../../contracts/index';
import type { SessionStore } from '../stores/state';
import { createBridge, type Bridge } from './bridge';
import { disposeUnity, loadUnity, UnityLoadError, type UnityInstance } from './loader';

export interface CommandResult {
  id: string;
  ok: boolean;
  code: string;
  message: string;
}

export interface UnitySession {
  readonly bridge: Bridge;
  readonly buildStamp: string;
  start(): Promise<void>;
  dispose(): void;
  send(type: string, payload: Record<string, unknown>, id?: string): void;
  sendCommand(
    type: string,
    payload: Record<string, unknown>,
    timeoutMs?: number,
    commandId?: string,
  ): Promise<CommandResult>;
}

export interface SessionOptions {
  canvas: HTMLCanvasElement;
  store: SessionStore;
  key?: string;
  timeoutMs?: number;
  commandTimeoutMs?: number;
}

const COMMAND_TIMEOUT_MS = 15_000;

export function createUnitySession(options: SessionOptions): UnitySession {
  const { canvas, store } = options;
  const bridge = createBridge();
  const pending = new Map<string, { resolve: (result: CommandResult) => void; timer: ReturnType<typeof setTimeout> }>();

  let instance: UnityInstance | null = null;
  let buildStamp = '';
  let seq = 0;
  const clientId = `web-${Math.random().toString(36).slice(2, 8)}`;

  const resolveCommand = (result: CommandResult) => {
    const slot = pending.get(result.id);
    if (!slot) return;
    clearTimeout(slot.timer);
    pending.delete(result.id);
    slot.resolve(result);
  };

  bridge.on('command.result', (envelope) => {
    const payload = envelope.payload as { id?: unknown; ok?: unknown; code?: unknown; message?: unknown };
    if (typeof payload.id !== 'string') return;
    resolveCommand({
      id: payload.id,
      ok: payload.ok === true,
      code: typeof payload.code === 'string' ? payload.code : '',
      message: typeof payload.message === 'string' ? payload.message : '',
    });
  });

  bridge.on('boot.ready', () => {
    store.set({ status: 'ready', unityProgress: 1, message: undefined, reason: undefined });
    // Expectations sent before attach are lost by design: re-apply the page-authoritative ones.
    bridge.send('state.query', {});
    bridge.send('app.pause', { paused: false });
  });

  const dispose = () => {
    for (const slot of pending.values()) clearTimeout(slot.timer);
    pending.clear();
    bridge.dispose();
    disposeUnity(instance, canvas);
    instance = null;
  };

  return {
    bridge,
    get buildStamp() {
      return buildStamp;
    },
    async start() {
      store.set({ status: 'loading', unityProgress: 0, reason: undefined, message: undefined });
      try {
        const loaded = await loadUnity({
          canvas,
          key: options.key,
          timeoutMs: options.timeoutMs,
          onProgress: (progress) => store.set({ unityProgress: progress }),
        });

        instance = loaded.instance;
        buildStamp = loaded.buildStamp;
        bridge.attach((json) => {
          if (!instance) return;
          instance.SendMessage(BRIDGE_NAMES.gameObject, BRIDGE_NAMES.entryMethod, json);
        });
      } catch (error) {
        const kind = error instanceof UnityLoadError ? error.kind : 'error';
        const reason = kind === 'absent' ? 'missing' : kind === 'timeout' ? 'timeout' : 'http';
        store.set({
          status: 'failed',
          reason,
          message: error instanceof Error ? error.message : String(error),
        });
      }
    },
    dispose,
    send(type, payload, id) {
      bridge.send(type, payload, id);
    },
    sendCommand(type, payload, timeoutMs = options.commandTimeoutMs ?? COMMAND_TIMEOUT_MS, commandId) {
      seq += 1;
      // A caller-supplied id makes retries idempotent; otherwise keep the per-page counter.
      const id = commandId ?? `${clientId}:${seq}`;
      const inFlight = pending.get(id);
      if (inFlight) {
        // Same action already on the wire: share the answer instead of sending it twice.
        return new Promise<CommandResult>((resolve) => {
          const existing = pending.get(id)!;
          const previous = existing.resolve;
          existing.resolve = (result) => {
            previous(result);
            resolve(result);
          };
        });
      }
      return new Promise<CommandResult>((resolve) => {
        const timer = setTimeout(() => {
          pending.delete(id);
          resolve({ id, ok: false, code: 'timeout', message: `命令超时：${type}` });
        }, timeoutMs);
        pending.set(id, { resolve, timer });
        bridge.send(type, payload, id);
      });
    },
  };
}
