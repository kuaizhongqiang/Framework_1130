// Provider resolution: config -> concrete model adapter, or the assistant error code that
// explains why no adapter can be built. Never silently falls back to a different provider.
import { activeModel, apiKeyFor } from '../config.mjs';
import { IMPLEMENTED_PROTOCOLS } from '../schema/assistant.gen.mjs';
import { createOpenAiCompatibleModel, ModelError } from './openai.mjs';

/**
 * @param {object} config loaded config
 * @param {object} [options]
 * @param {Function} [options.fetchImpl]
 * @returns {{ model?: object, code?: string, detail?: string }}
 */
export function resolveModel(config, { fetchImpl, env = process.env } = {}) {
  const active = activeModel(config);
  if (!active) return { code: 'assistant.no_provider', detail: 'no active provider/model configured' };

  const protocol = active.provider.protocol;
  if (!IMPLEMENTED_PROTOCOLS.includes(protocol)) {
    return {
      code: 'assistant.protocol_unsupported',
      detail: `protocol "${protocol}" is declared but not implemented (only ${IMPLEMENTED_PROTOCOLS.join(', ')})`,
    };
  }
  if (!active.provider.baseURL) {
    return { code: 'assistant.no_provider', detail: `provider "${active.providerId}" has no baseURL` };
  }

  const apiKeyEnv = active.provider.apiKeyEnv ?? 'ASSISTANT_API_KEY';
  const apiKey = apiKeyFor(config, env);
  if (!apiKey) {
    return { code: 'assistant.no_provider', detail: `missing API key (${apiKeyEnv})` };
  }

  try {
    return {
      model: createOpenAiCompatibleModel({
        id: active.model.id,
        baseURL: active.provider.baseURL,
        apiKey,
        protocol,
        maxOutputTokens: config.limits.maxOutputTokens,
        fetchImpl,
      }),
    };
  } catch (error) {
    if (error instanceof ModelError) return { code: error.code, detail: error.message };
    throw error;
  }
}
