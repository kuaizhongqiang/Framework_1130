// Pure bridge vocabulary helpers. No window/document here so vitest can run them in node.
// Shape truth lives in the generated contract (web/contracts/index.ts), never re-declared here.
import {
  DOWNSTREAM_TYPES,
  PAYLOAD_FIELDS,
  UPSTREAM_TYPES,
  type BridgeType,
} from '../../contracts/index';

export interface BridgeStats {
  sent: number;
  dropped: number;
  unattached: number;
  malformed: number;
  unknown: number;
}

export interface Envelope {
  v: number;
  type: string;
  id?: string;
  payload: Record<string, unknown>;
}

export type ParseFailure = 'malformed' | 'unknown';

export type ParseResult = { ok: true; envelope: Envelope } | { ok: false; reason: ParseFailure };

export function emptyStats(): BridgeStats {
  return { sent: 0, dropped: 0, unattached: 0, malformed: 0, unknown: 0 };
}

function isPlainObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

const UPSTREAM = new Set<string>(UPSTREAM_TYPES);
const DOWNSTREAM = new Set<string>(DOWNSTREAM_TYPES);

export function isUpstreamType(type: string): type is BridgeType {
  return UPSTREAM.has(type);
}

export function isDownstreamType(type: string): type is BridgeType {
  return DOWNSTREAM.has(type);
}

/** Required fields of a message, keyed by `${dir}:${type}` in the contract. */
export function requiredFields(dir: 'upstream' | 'downstream', type: string): readonly string[] {
  return PAYLOAD_FIELDS[`${dir}:${type}`]?.required ?? [];
}

export function hasRequiredFields(dir: 'upstream' | 'downstream', type: string, payload: Record<string, unknown>): boolean {
  return requiredFields(dir, type).every((field) => field in payload);
}

/** Strict upstream parse: v must be 1, type must be known, payload must be an object with required fields. */
export function parseUpstream(raw: string): ParseResult {
  let value: unknown;
  try {
    value = JSON.parse(raw);
  } catch {
    return { ok: false, reason: 'malformed' };
  }

  if (!isPlainObject(value)) return { ok: false, reason: 'malformed' };
  if (value.v !== 1) return { ok: false, reason: 'malformed' };

  const type = value.type;
  if (typeof type !== 'string' || type.length === 0) return { ok: false, reason: 'malformed' };
  if (!isPlainObject(value.payload)) return { ok: false, reason: 'malformed' };

  if (!UPSTREAM.has(type)) return { ok: false, reason: 'unknown' };
  if (!hasRequiredFields('upstream', type, value.payload)) return { ok: false, reason: 'malformed' };

  const id = typeof value.id === 'string' && value.id.length > 0 ? value.id : undefined;
  return { ok: true, envelope: { v: 1, type, id, payload: value.payload } };
}

export function serializeDownstream(type: string, payload: Record<string, unknown>, id?: string): string {
  const envelope: Record<string, unknown> = { v: 1, type, payload };
  if (id) envelope.id = id;
  return JSON.stringify(envelope);
}

/** Downside throttle: at most one send per type per window, and never the same payload twice. */
export const MIN_FRAME_INTERVAL_MS = 50;

export interface SendState {
  lastSentAt: number;
  lastPayload: string;
}

export function shouldSend(
  state: SendState | undefined,
  payloadJson: string,
  now: number,
): { send: boolean; duplicate: boolean; throttled: boolean } {
  if (state && state.lastPayload === payloadJson) {
    return { send: false, duplicate: true, throttled: false };
  }
  if (state && now - state.lastSentAt < MIN_FRAME_INTERVAL_MS) {
    return { send: false, duplicate: false, throttled: true };
  }
  return { send: true, duplicate: false, throttled: false };
}
