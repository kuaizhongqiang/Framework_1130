// OpenAI-compatible chat/completions adapter (streaming). Zero dependencies: fetch + SSE.
// Maps provider failures to the assistant error codes (design/assistant.md §4.2) and merges
// fragmented `tool_calls` deltas into one call per index. Tool execution is P3.
import { fromWireName, serializeChatRequest } from '../request.mjs';

const CHAT_PATH = '/chat/completions';

export const MODEL_ERROR_CODES = {
  AUTH: 'assistant.auth_failed',
  RATE: 'assistant.rate_limited',
  UPSTREAM: 'assistant.upstream_error',
  PROTOCOL: 'assistant.protocol_unsupported',
};

export class ModelError extends Error {
  constructor(code, message, extra = {}) {
    super(message);
    this.name = 'ModelError';
    this.code = code;
    Object.assign(this, extra);
  }
}

function retryAfterMs(headers) {
  const raw = headers?.get?.('retry-after');
  if (!raw) return undefined;
  const seconds = Number(raw);
  if (Number.isFinite(seconds) && seconds >= 0) return Math.round(seconds * 1000);
  const when = Date.parse(raw);
  return Number.isFinite(when) ? Math.max(0, when - Date.now()) : undefined;
}

function mapHttpError(status, body, headers) {
  if (status === 401 || status === 403) {
    return new ModelError(MODEL_ERROR_CODES.AUTH, `provider rejected credentials (${status})`);
  }
  if (status === 429) {
    return new ModelError(MODEL_ERROR_CODES.RATE, 'provider rate limited (429)', {
      retryAfterMs: retryAfterMs(headers),
    });
  }
  return new ModelError(MODEL_ERROR_CODES.UPSTREAM, `provider error ${status}: ${String(body ?? '').slice(0, 160)}`);
}

function mapUsage(usage, fallback) {
  if (!usage) return fallback;
  return {
    in: usage.prompt_tokens ?? fallback.in,
    out: usage.completion_tokens ?? fallback.out,
    cacheHit: usage.prompt_cache_hit_tokens ?? 0,
    cacheMiss: usage.prompt_cache_miss_tokens ?? usage.prompt_tokens ?? fallback.cacheMiss,
    estimated: usage.prompt_tokens === undefined,
  };
}

/** Rough char/4 estimate used only when the provider omits usage. */
export function estimateInputTokens(messages) {
  const chars = messages.reduce((sum, message) => {
    const content = message?.content;
    if (typeof content === 'string') return sum + content.length;
    if (Array.isArray(content)) {
      return (
        sum +
        content.reduce((acc, block) => acc + String(block?.text ?? '').length + (block?.image_url ? 1000 : 0), 0)
      );
    }
    return sum + String(content ?? '').length;
  }, 0);
  return Math.ceil(chars / 4);
}

/**
 * @param {object} options
 * @param {string} options.id model id (sent as `model`)
 * @param {string} options.baseURL provider base URL, e.g. https://gateway.example/v1
 * @param {string} options.apiKey
 * @param {Function} [options.fetchImpl] injected fetch (tests)
 * @param {number} [options.maxOutputTokens]
 */
export function createOpenAiCompatibleModel({
  id,
  baseURL,
  apiKey,
  protocol = 'openai-completions',
  maxOutputTokens,
  fetchImpl = globalThis.fetch,
  extraHeaders = {},
}) {
  if (protocol !== 'openai-completions') {
    throw new ModelError(MODEL_ERROR_CODES.PROTOCOL, `unsupported protocol: ${protocol}`);
  }
  const endpoint = `${String(baseURL).replace(/\/+$/, '')}${CHAT_PATH}`;

  return {
    id,
    endpoint,
    protocol,

    async *stream({ messages = [], tools = [], signal }) {
      // Deterministic serialization: fixed key order, no volatile fields (design §6 I7).
      const payload = serializeChatRequest({ model: id, messages, tools, maxOutputTokens });

      let response;
      try {
        response = await fetchImpl(endpoint, {
          method: 'POST',
          headers: {
            'content-type': 'application/json',
            accept: 'text/event-stream',
            authorization: `Bearer ${apiKey}`,
            ...extraHeaders,
          },
          body: payload,
          signal,
        });
      } catch (error) {
        if (signal?.aborted) throw error;
        throw new ModelError(
          MODEL_ERROR_CODES.UPSTREAM,
          `provider unreachable: ${String(error?.message ?? error).slice(0, 160)}`,
        );
      }

      if (!response.ok) {
        const text = await response.text().catch(() => '');
        throw mapHttpError(response.status, text, response.headers);
      }
      if (!response.body) throw new ModelError(MODEL_ERROR_CODES.UPSTREAM, 'provider returned no body');

      const reader = response.body.getReader();
      const decoder = new TextDecoder();
      const pending = new Map();
      const deltas = [];
      let buffer = '';
      let usage = null;
      let finishReason = 'stop';
      let outputChars = 0;
      let reasoningText = '';
      let finished = false;

      const parseLine = (line) => {
        const trimmed = line.trim();
        if (!trimmed.startsWith('data:')) return;
        const payload = trimmed.slice(5).trim();
        if (!payload) return;
        if (payload === '[DONE]') {
          finished = true;
          return;
        }

        let chunk;
        try {
          chunk = JSON.parse(payload);
        } catch {
          throw new ModelError(MODEL_ERROR_CODES.UPSTREAM, 'provider sent malformed SSE data');
        }
        if (chunk.usage) usage = chunk.usage;

        const choice = chunk.choices?.[0];
        if (!choice) return;

        const text = choice.delta?.content;
        if (typeof text === 'string' && text.length > 0) {
          outputChars += text.length;
          deltas.push(text);
        }
        // Thinking-mode models stream `reasoning_content`; it must come back on the next
        // request when this assistant message carries tool_calls (DeepSeek rejects otherwise).
        const reasoning = choice.delta?.reasoning_content;
        if (typeof reasoning === 'string' && reasoning.length > 0) reasoningText += reasoning;
        for (const call of choice.delta?.tool_calls ?? []) {
          const index = call.index ?? 0;
          const current = pending.get(index) ?? { id: '', name: '', arguments: '' };
          if (call.id) current.id = call.id;
          if (call.function?.name) current.name = call.function.name;
          if (call.function?.arguments) current.arguments += call.function.arguments;
          pending.set(index, current);
        }
        if (choice.finish_reason) finishReason = choice.finish_reason;
      };

      const drain = () => {
        const out = deltas.splice(0, deltas.length);
        return out;
      };

      while (!finished) {
        const { value, done } = await reader.read();
        if (done) break;
        buffer += decoder.decode(value, { stream: true });
        let index;
        while ((index = buffer.indexOf('\n')) >= 0) {
          const line = buffer.slice(0, index);
          buffer = buffer.slice(index + 1);
          parseLine(line);
          for (const text of drain()) yield { type: 'delta', text };
          if (finished) break;
        }
      }
      if (!finished && buffer.trim()) {
        parseLine(buffer);
        for (const text of drain()) yield { type: 'delta', text };
      }
      for (const text of drain()) yield { type: 'delta', text };

      if (reasoningText) yield { type: 'reasoning', text: reasoningText };

      for (const call of pending.values()) {
        if (!call.name) continue;
        let args;
        try {
          args = call.arguments ? JSON.parse(call.arguments) : {};
        } catch {
          throw new ModelError(
            MODEL_ERROR_CODES.UPSTREAM,
            `provider sent unparsable tool arguments for ${call.name}`,
          );
        }
        // Wire names are sanitized (`ui_navigate`); canonical names stay dotted internally.
        yield { type: 'tool_call', callId: call.id || undefined, name: fromWireName(call.name), args };
      }

      const fallback = {
        in: estimateInputTokens(messages),
        out: Math.ceil(outputChars / 4),
        cacheHit: 0,
        cacheMiss: estimateInputTokens(messages),
        estimated: true,
      };
      yield { type: 'finish', reason: finishReason === 'length' ? 'length' : 'stop', usage: mapUsage(usage, fallback) };
    },
  };
}
