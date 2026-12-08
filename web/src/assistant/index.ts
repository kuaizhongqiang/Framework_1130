// Assistant wiring: mount the panel and adapt the shell (view root, store, bridge, canvas)
// to the panel's host interface. The shell only calls mountAssistant; everything else is here.

import { captureCanvas } from './capture';
import { createAssistantPanel, type AssistantPanel } from './panel';
import type { ToolCommandResult } from './executor';
import type { SessionState } from '../stores/state';

export interface AssistantWiringOptions {
  base?: string;
  canvas: HTMLCanvasElement;
  viewRoot: HTMLElement;
  views: string[];
  navigate(view: string): void;
  state(): SessionState;
  /** Live bridge-mounted flag, read on every turn (goes into `[context] bridge=`). */
  bridge(): boolean;
  sendCommand(
    type: string,
    payload: Record<string, unknown>,
    timeoutMs?: number,
    commandId?: string,
  ): Promise<{ ok: boolean; code: string; message: string }>;
}

const VOICE_KEY = 'assistant.voice';

function readFlag(key: string, fallback: boolean): boolean {
  try {
    const raw = localStorage.getItem(key);
    return raw === null ? fallback : raw === '1';
  } catch {
    return fallback;
  }
}

function writeFlag(key: string, value: boolean): void {
  try {
    localStorage.setItem(key, value ? '1' : '0');
  } catch {
    /* storage may be unavailable in private mode */
  }
}

/**
 * Collect a compact control tree for ui.snapshot (no outerHTML).
 * `summary` keeps role/name only; `full` adds value/state; both are bounded by node count
 * and serialized bytes so a huge page cannot blow the model budget (issue #50).
 */
function snapshotControls(
  viewRoot: HTMLElement,
  detail: 'summary' | 'full' = 'summary',
): { nodes: Array<Record<string, string>>; truncated: boolean } {
  const nodes: Array<Record<string, string>> = [];
  const maxNodes = detail === 'full' ? 120 : 40;
  const maxBytes = 8192;
  let bytes = 0;
  let truncated = false;

  const elements = viewRoot.querySelectorAll<HTMLElement>('button, a, input, textarea, select, [role]');
  for (const element of elements) {
    if (nodes.length >= maxNodes || bytes >= maxBytes) {
      truncated = true;
      break;
    }
    const role = element.getAttribute('role') ?? element.tagName.toLowerCase();
    const name =
      element.getAttribute('aria-label') ??
      (element as HTMLInputElement).placeholder ??
      (element.textContent ?? '').trim().slice(0, 40);
    if (!name) continue;

    const node: Record<string, string> = { role, name };
    if (detail === 'full') {
      const field = element as HTMLInputElement;
      if (typeof field.value === 'string' && field.value) node.value = field.value.slice(0, 80);
      const state = [element.hasAttribute('disabled') ? 'disabled' : '', element.getAttribute('aria-pressed') === 'true' ? 'pressed' : '']
        .filter(Boolean)
        .join(',');
      if (state) node.state = state;
    }
    bytes += JSON.stringify(node).length;
    nodes.push(node);
  }

  return { nodes, truncated };
}

export function mountAssistant(options: AssistantWiringOptions): AssistantPanel {
  const panel = createAssistantPanel({
    base: options.base,
    getView: () => options.viewRoot.dataset.viewId ?? 'unknown',
    getViews: () => options.views,
    navigate: (view) => options.navigate(view),
    getState: () => options.state() as unknown as Record<string, unknown>,
    bridge: () => options.bridge(),
    snapshot: (_view, detail) => snapshotControls(options.viewRoot, detail),
    sendCommand: async (type, payload, commandId): Promise<ToolCommandResult> => {
      const result = await options.sendCommand(type, payload, undefined, commandId);
      return { ok: result.ok, code: result.code, value: { ok: result.ok, code: result.code, message: result.message } };
    },
    capture: () => captureCanvas(options.canvas),
    voiceEnabled: () => readFlag(VOICE_KEY, false),
    setVoiceEnabled: (value) => writeFlag(VOICE_KEY, value),
  });

  panel.mount();
  return panel;
}
