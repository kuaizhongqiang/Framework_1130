// Desktop-shell only: forward CLI commands into Unity and post results/events back.
// In a plain browser window.__frameworkCli is absent and this file does nothing.
// Authority note: commands stay owned by Unity's CliDispatcher; the page is a pipe only.
import type { Bridge } from './bridge';

export interface CliCommand {
  id?: string;
  type: string;
  payload: Record<string, unknown>;
}

export interface CliResult {
  ok: boolean;
  code?: string;
  message?: string;
  data?: unknown;
}

export interface DesktopCliHost {
  onCommand(callback: (command: CliCommand) => void): () => void;
  postResult(id: string, result: CliResult): void;
  postEvent(type: string, payload: Record<string, unknown>): void;
}

/** Events worth mirroring to the CLI ring; page-only UI facts are deliberately excluded. */
const FORWARDED_EVENTS = [
  'boot.ready',
  'state.snapshot',
  'step.enter',
  'step.complete',
  'task.entered',
  'task.completed',
  'error.report',
] as const;

export interface CliProxy {
  attach(): () => void;
  readonly enabled: boolean;
}

function defaultHost(): DesktopCliHost | undefined {
  if (typeof window === 'undefined') return undefined;
  return (window as unknown as Record<string, unknown>).__frameworkCli as DesktopCliHost | undefined;
}

export function createCliProxy(bridge: Bridge, host = defaultHost()): CliProxy {
  const enabled = Boolean(host);
  const cleanups: Array<() => void> = [];

  return {
    enabled,
    attach() {
      if (!host) return () => undefined;

      cleanups.push(
        host.onCommand((command) => {
          if (!command || typeof command.type !== 'string') return;
          bridge.send(command.type, command.payload ?? {}, command.id);
        }),
      );

      cleanups.push(
        bridge.on('command.result', (envelope) => {
          const payload = envelope.payload as { id?: unknown; ok?: unknown; code?: unknown; message?: unknown };
          if (typeof payload.id !== 'string') return;
          host.postResult(payload.id, {
            ok: payload.ok === true,
            code: typeof payload.code === 'string' ? payload.code : undefined,
            message: typeof payload.message === 'string' ? payload.message : undefined,
          });
        }),
      );

      for (const type of FORWARDED_EVENTS) {
        cleanups.push(bridge.on(type, (envelope) => host.postEvent(type, envelope.payload)));
      }

      return () => {
        for (const cleanup of cleanups.splice(0)) cleanup();
      };
    },
  };
}
