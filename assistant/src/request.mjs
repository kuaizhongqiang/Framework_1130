// Deterministic request serialization (design/assistant.md §6, invariants I1/I2/I7).
// Two requests with the same prefix must produce byte-identical JSON: fixed key order,
// no timestamps, no random ids, no environment-dependent values.
import { createHash } from 'node:crypto';
import { PROMPT_VERSION } from './prompt.mjs';
import { MODEL_TOOLS, TOOL_NAMES, TOOLS_BY_NAME } from './schema/assistant.gen.mjs';

/**
 * Providers validate function names against `^[A-Za-z0-9_-]+$` (DeepSeek rejects dots with
 * 400); our canonical names are dotted to match bridge commands. Translate at the wire edge.
 */
export function toWireName(name) {
  return String(name ?? '').replace(/[^A-Za-z0-9_-]/g, '_');
}

const WIRE_TO_CANONICAL = new Map(TOOL_NAMES.map((name) => [toWireName(name), name]));

/** Reverse the wire name; unknown names pass through so the turn reports tool_unknown. */
export function fromWireName(name) {
  const raw = String(name ?? '');
  return WIRE_TO_CANONICAL.get(raw) ?? raw;
}

/** Model-visible tool set: fixed union minus configuration-gated tools (never per page). */
export function visibleTools(config) {
  return MODEL_TOOLS.filter((tool) => {
    const meta = TOOLS_BY_NAME[tool.function.name];
    if (!meta?.gatedBy) return true;
    if (meta.gatedBy === 'vision.enabled') return Boolean(config?.vision?.enabled);
    return false;
  });
}

/** Rebuild a content block with a fixed key order (images included). */
function canonicalBlock(block) {
  if (typeof block === 'string') return block;
  if (!block || typeof block !== 'object') return null;
  if (block.type === 'text') return { type: 'text', text: String(block.text ?? '') };
  if (block.type === 'image_url') {
    return {
      type: 'image_url',
      image_url: { url: String(block.image_url?.url ?? ''), detail: block.image_url?.detail ?? 'auto' },
    };
  }
  return { ...block };
}

/** Rebuild a message with a fixed key order. */
export function canonicalMessage(message) {
  const out = { role: String(message?.role ?? 'user') };
  if (Array.isArray(message?.content)) {
    out.content = message.content.map(canonicalBlock).filter(Boolean);
  } else {
    out.content = message?.content === undefined ? null : message.content;
  }
  // DeepSeek thinking mode requires the previous reasoning to be echoed back with tool_calls.
  if (typeof message?.reasoning_content === 'string' && message.reasoning_content) {
    out.reasoning_content = message.reasoning_content;
  }
  if (Array.isArray(message?.tool_calls)) {
    out.tool_calls = message.tool_calls.map((call) => ({
      id: String(call?.id ?? ''),
      type: 'function',
      function: {
        name: String(call?.function?.name ?? ''),
        arguments: String(call?.function?.arguments ?? '{}'),
      },
    }));
  }
  if (typeof message?.tool_call_id === 'string') out.tool_call_id = message.tool_call_id;
  return out;
}

/** Canonical tool list (only model-visible fields, stable order = contract order). */
export function canonicalTools(tools) {
  return tools.map((tool) => ({
    type: 'function',
    function: {
      name: toWireName(tool?.function?.name),
      description: String(tool?.function?.description ?? ''),
      parameters: tool?.function?.parameters ?? { type: 'object', properties: {} },
    },
  }));
}

/**
 * Serialize one chat/completions request body. Returns the exact string the adapter sends,
 * so tests can assert byte equality without re-implementing ordering.
 */
export function serializeChatRequest({ model, messages, tools = [], maxOutputTokens }) {
  const body = {
    model: String(model),
    messages: messages.map(canonicalMessage),
    stream: true,
  };
  if (maxOutputTokens) body.max_tokens = maxOutputTokens;
  if (Array.isArray(tools) && tools.length > 0) body.tools = canonicalTools(tools);
  return JSON.stringify(body);
}

/**
 * Cache policy fingerprint: changes exactly when the request prefix could change
 * (model-visible tool set + context format version), never on per-turn data.
 */
export function cachePolicyVersion(config, promptVersion = PROMPT_VERSION) {
  const tools = canonicalTools(visibleTools(config));
  const fingerprint = JSON.stringify({ v: 1, contextFormat: 1, promptVersion, tools });
  return createHash('sha256').update(fingerprint).digest('hex').slice(0, 12);
}
