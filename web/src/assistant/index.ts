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
  sendCommand(type: string, payload: Record<string, unknown>, timeoutMs?: number): Promise<{ ok: boolean; code: string; message: string }>;
}

const VISION_KEY = 'assistant.vision';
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

/** Collect a small, readable control tree for ui.snapshot (no outerHTML). */
function snapshotControls(viewRoot: HTMLElement): Array<{ role: string; name: string }> {
  const nodes: Array<{ role: string; name: string }> = [];
  const elements = viewRoot.querySelectorAll<HTMLElement>('button, a, input, textarea, select, [role]');
  for (const element of elements) {
    if (nodes.length >= 40) break;
    const role = element.getAttribute('role') ?? element.tagName.toLowerCase();
    const label =
      element.getAttribute('aria-label') ??
      (element as HTMLInputElement).placeholder ??
      (element.textContent ?? '').trim().slice(0, 40);
    if (!label) continue;
    nodes.push({ role, name: label });
  }
  return nodes;
}

export function mountAssistant(options: AssistantWiringOptions): AssistantPanel {
  const panel = createAssistantPanel({
    base: options.base,
    getView: () => options.viewRoot.dataset.viewId ?? 'unknown',
    getViews: () => options.views,
    navigate: (view) => options.navigate(view),
    getState: () => options.state() as unknown as Record<string, unknown>,
    bridge: () => options.bridge(),
    snapshot: () => snapshotControls(options.viewRoot),
    sendCommand: async (type, payload): Promise<ToolCommandResult> => {
      const result = await options.sendCommand(type, payload);
      return { ok: result.ok, code: result.code, value: { ok: result.ok, code: result.code, message: result.message } };
    },
    capture: () => captureCanvas(options.canvas),
    visionEnabled: () => readFlag(VISION_KEY, false),
    setVisionEnabled: (value) => writeFlag(VISION_KEY, value),
    voiceEnabled: () => readFlag(VOICE_KEY, false),
    setVoiceEnabled: (value) => writeFlag(VOICE_KEY, value),
  });

  panel.mount();
  return panel;
}
