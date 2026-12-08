// Assistant HTTP/SSE client (zero dependencies). Contract: design/assistant.md §3/§4.
// Only the page talks to this module; no model key ever reaches the browser.

import type { AssistantEventName } from './types.gen';

export const ASSISTANT_BASE = '/api/assistant';

export interface AssistantFrame {
  event: AssistantEventName;
  data: Record<string, unknown>;
}

export class AssistantError extends Error {
  constructor(
    readonly code: string,
    message: string,
    readonly status = 0,
  ) {
    super(message);
    this.name = 'AssistantError';
  }
}

/** Parse one buffer into complete SSE frames plus the unterminated remainder. */
export function parseSseChunk(buffer: string): { frames: AssistantFrame[]; rest: string } {
  const parts = buffer.split(/\r?\n\r?\n/);
  const rest = parts.pop() ?? '';
  const frames: AssistantFrame[] = [];

  for (const block of parts) {
    let event: string | null = null;
    const dataLines: string[] = [];
    for (const line of block.split(/\r?\n/)) {
      if (!line || line.startsWith(':')) continue;
      const colon = line.indexOf(':');
      if (colon < 0) continue;
      const field = line.slice(0, colon);
      const value = line.slice(colon + 1).replace(/^ /, '');
      if (field === 'event') event = value;
      else if (field === 'data') dataLines.push(value);
    }
    if (!event) continue;
    let data: Record<string, unknown> = {};
    if (dataLines.length) {
      try {
        const parsed: unknown = JSON.parse(dataLines.join('\n'));
        if (parsed && typeof parsed === 'object') data = parsed as Record<string, unknown>;
      } catch {
        data = { raw: dataLines.join('\n') };
      }
    }
    frames.push({ event: event as AssistantEventName, data });
  }

  return { frames, rest };
}

async function toError(response: Response): Promise<AssistantError> {
  let code = 'assistant.upstream_error';
  let message = `HTTP ${response.status}`;
  try {
    const body: unknown = await response.json();
    if (body && typeof body === 'object') {
      const record = body as Record<string, unknown>;
      if (typeof record.code === 'string') code = record.code;
      if (typeof record.message === 'string') message = record.message;
    }
  } catch {
    /* keep the default */
  }
  return new AssistantError(code, message, response.status);
}

async function requestJson<T>(path: string, init?: RequestInit, base = ASSISTANT_BASE): Promise<T> {
  const response = await fetch(`${base}${path}`, init);
  if (!response.ok) throw await toError(response);
  return (await response.json()) as T;
}

export interface AssistantHealth {
  ok: boolean;
  provider: string | null;
  model: string | null;
  modelSource: string | null;
  tools: number;
  toolsVisible: number;
  cli: string;
  vision: { enabled: boolean; supported: boolean };
  voice: { enabled: boolean; supported: boolean };
  usage?: { in: number; out: number; turns: number; credit: number };
  quota?: { enforced: boolean; mode: string; remainingCredit: number | null };
}

export interface SettingsResult {
  vision: { enabled: boolean; supported: boolean };
  toolsVisible: number;
  cachePolicyVersion: string;
}

/** The vision toggle lives on the server; this is the only writer (issue #39). */
export function updateVision(enabled: boolean, base = ASSISTANT_BASE): Promise<SettingsResult> {
  return requestJson<SettingsResult>(
    '/v1/settings',
    { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ visionEnabled: enabled }) },
    base,
  );
}

export interface AssistantUsage {
  totals: { in: number; out: number; cacheHit: number; cacheMiss: number; turns: number; credit: number };
  quota: { enforced: boolean; mode: string; remainingCredit: number | null };
}

export function fetchHealth(base = ASSISTANT_BASE): Promise<AssistantHealth> {
  return requestJson<AssistantHealth>('/v1/health', undefined, base);
}

export function createSession(base = ASSISTANT_BASE): Promise<{ sessionId: string }> {
  return requestJson<{ sessionId: string }>('/v1/session', { method: 'POST' }, base);
}

export function fetchUsage(base = ASSISTANT_BASE): Promise<AssistantUsage> {
  return requestJson<AssistantUsage>('/v1/usage', undefined, base);
}

export function cancelTurn(turnId: string, base = ASSISTANT_BASE): Promise<{ aborted: boolean }> {
  return requestJson<{ aborted: boolean }>(
    '/v1/chat/cancel',
    { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ turnId }) },
    base,
  );
}

export interface ToolReply {
  turnId: string;
  callId: string;
  outcome: 'ok' | 'denied' | 'cancelled' | 'error';
  code?: string;
  value?: unknown;
}

export function postToolResult(reply: ToolReply, base = ASSISTANT_BASE): Promise<{ accepted: boolean }> {
  return requestJson<{ accepted: boolean }>(
    '/v1/chat/tool-result',
    { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(reply) },
    base,
  );
}

export interface StreamInput {
  sessionId: string;
  text: string;
  view?: string;
  bridge?: boolean;
  base?: string;
  signal?: AbortSignal;
  onFrame: (frame: AssistantFrame) => void;
}

/** POST /v1/chat and pump frames until the body ends or the signal aborts. */
export async function streamChat(input: StreamInput): Promise<void> {
  const response = await fetch(`${input.base ?? ASSISTANT_BASE}/v1/chat`, {
    method: 'POST',
    headers: { 'content-type': 'application/json', accept: 'text/event-stream' },
    body: JSON.stringify({ sessionId: input.sessionId, text: input.text, view: input.view, bridge: input.bridge }),
    signal: input.signal,
  });
  if (!response.ok) throw await toError(response);
  if (!response.body) throw new AssistantError('assistant.upstream_error', 'missing stream body');

  const reader = response.body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';

  for (;;) {
    const { value, done } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    const parsed = parseSseChunk(buffer);
    buffer = parsed.rest;
    for (const frame of parsed.frames) input.onFrame(frame);
  }
  if (buffer.trim()) {
    for (const frame of parseSseChunk(`${buffer}\n\n`).frames) input.onFrame(frame);
  }
}
