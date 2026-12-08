// Client tool execution: the page owns navigation, snapshots, screenshots and the bridge.
// Server never sees these; it only receives the outcome via /v1/chat/tool-result.
import { commandIdFor } from './commandIds';

export interface Shot {
  dataUrl: string;
  mimeType: string;
  bytes: number;
  width: number;
  height: number;
}

export interface ToolCommandResult {
  ok: boolean;
  code: string;
  value?: unknown;
}

export interface ClientToolHost {
  /** Mounted view id. */
  view(): string;
  views(): string[];
  navigate(view: string): void;
  /** Runtime snapshot for state.read (already redacted by the store shape). */
  state(): Record<string, unknown>;
  /** Readable control tree for ui.snapshot; `detail` decides role/name vs +value/state. */
  snapshot(view: string, detail: 'summary' | 'full'): { nodes: Array<Record<string, string>>; truncated: boolean };
  sendCommand(type: string, payload: Record<string, unknown>, commandId?: string): Promise<ToolCommandResult>;
  capture(): Promise<Shot>;
  visionEnabled(): boolean;
}

export type ToolOutcome = 'ok' | 'denied' | 'cancelled' | 'error';

export interface ToolResult {
  outcome: ToolOutcome;
  code: string;
  value?: unknown;
}

const ok = (value: unknown): ToolResult => ({ outcome: 'ok', code: 'ok', value });
const fail = (code: string, message: string): ToolResult => ({ outcome: 'error', code, value: { message } });

const COMMAND_TOOLS = new Set(['step.next', 'step.jump', 'process.jump', 'task.start']);

export async function executeClientTool(
  name: string,
  args: Record<string, unknown>,
  host: ClientToolHost,
): Promise<ToolResult> {
  try {
    switch (name) {
      case 'ui.list_views':
        return ok({ current: host.view(), views: host.views() });

      case 'ui.navigate': {
        const view = typeof args.view === 'string' ? args.view : '';
        if (!host.views().includes(view)) return fail('bad_param', `unknown view: ${view}`);
        host.navigate(view);
        return ok({ ok: true, view });
      }

      case 'state.read':
        return ok(host.state());

      case 'ui.snapshot': {
        const view = host.view();
        const detail = args.detail === 'full' ? 'full' : 'summary';
        const snapshot = host.snapshot(view, detail);
        return ok({ view, nodes: snapshot.nodes, truncated: snapshot.truncated });
      }

      case 'ui.screenshot': {
        // The toggle is the permission (design §8): disabled means the tool must not run.
        if (!host.visionEnabled()) return fail('assistant.tool_not_permitted', 'vision toggle is off');
        const shot = await host.capture();
        // imageDataUrl is consumed by the service for the current turn only; it is never persisted.
        return ok({
          ok: true,
          mimeType: shot.mimeType,
          bytes: shot.bytes,
          width: shot.width,
          height: shot.height,
          imageDataUrl: shot.dataUrl,
        });
      }

      default:
        break;
    }

    if (COMMAND_TOOLS.has(name)) {
      // Same (tool, args) => same id: a retry after a timeout is de-duplicated by the bridge.
      const result = await host.sendCommand(name, args, commandIdFor(name, args));
      if (!result.ok) return { outcome: 'error', code: result.code || 'exception' };
      return ok(result.value ?? { ok: true, code: result.code });
    }

    return fail('assistant.tool_unknown', `unknown client tool: ${name}`);
  } catch (error) {
    const code = error instanceof Error && 'code' in error && typeof error.code === 'string'
      ? error.code
      : 'exception';
    return fail(code, error instanceof Error ? error.message : String(error));
  }
}
