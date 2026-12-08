// Voice output: proxy DeepSeek TTS (design §9).
// Facts (api-docs.deepseek.com/zh-cn/guides/tts): POST {base}/v1/tools/tts with
// {text, voice_id: stella|tide, format: wav|pcm, filter_markdown} -> streamed audio;
// limits 10,000 billed chars (a han character bills as 2), body <= 64 KiB, 30 min audio;
// errors 400 (no text / content risk), 429 (50 concurrent), 503 busy, 504 timeout.
// No speech rate, no resume; the language is auto-detected (no parameter).
import { apiKeyFor } from './config.mjs';

export const VOICE_IDS = ['stella', 'tide'];
export const VOICE_FORMATS = ['wav', 'pcm'];
export const VOICE_MAX_CHARS = 400;
const BODY_LIMIT_BYTES = 64 * 1024;

/** Same cleaning as the page: strip code, links, urls, citation lines; clip at a sentence. */
export function cleanForSpeech(text, max = VOICE_MAX_CHARS) {
  let out = String(text ?? '');
  out = out.replace(/```[\s\S]*?```/g, ' ');
  out = out.replace(/`[^`]*`/g, ' ');
  out = out.replace(/!\[[^\]]*\]\([^)]*\)/g, ' ');
  out = out.replace(/\[([^\]]*)\]\([^)]*\)/g, '$1');
  out = out.replace(/\bhttps?:\/\/\S+/gi, ' ');
  // Citations can sit mid-sentence and right after punctuation (`。knowledge/x.md:12`).
  out = out.replace(/(?:knowledge|kb)\/[^\s:()]+:\d+/g, ' ');
  out = out.replace(/^\s*[#>*-]+\s*/gm, '');
  out = out.replace(/[*_~]{1,3}/g, '');
  out = out.replace(/\s+/g, ' ').trim();
  if (out.length <= max) return out;
  const clipped = out.slice(0, max);
  const boundary = Math.max(clipped.lastIndexOf('。'), clipped.lastIndexOf('.'), clipped.lastIndexOf('；'), clipped.lastIndexOf(';'));
  return boundary > max * 0.5 ? clipped.slice(0, boundary + 1) : clipped;
}

/** TTS endpoint derived from the chat base URL (`.../v1` -> `.../v1/tools/tts`). */
export function ttsEndpoint(baseURL) {
  const base = String(baseURL ?? '').replace(/\/+$/, '');
  if (!base) return null;
  return base.endsWith('/v1') ? `${base}/tools/tts` : `${base}/v1/tools/tts`;
}

/** Billed characters: a han character counts twice (DeepSeek billing rule). */
export function billedChars(text) {
  let count = 0;
  for (const char of String(text ?? '')) count += /[\u3400-\u9fff\uf900-\ufaff]/.test(char) ? 2 : 1;
  return count;
}

export function createVoiceService({ config, env = process.env, fetchImpl = globalThis.fetch }) {
  const voice = config?.voice ?? {};
  const provider = config?.providers?.[config?.activeProvider] ?? null;
  const endpoint = ttsEndpoint(provider?.baseURL);
  const apiKey = apiKeyFor(config, env);

  const fail = (status, code, message) => ({ ok: false, status, code, message });
  const statusOf = () => ({
    enabled: voice.enabled === true,
    provider: voice.provider ?? 'deepseek',
    voiceId: VOICE_IDS.includes(voice.voiceId) ? voice.voiceId : VOICE_IDS[0],
    format: VOICE_FORMATS.includes(voice.format) ? voice.format : 'wav',
    supported: voice.enabled === true && Boolean(apiKey) && Boolean(endpoint),
    endpointConfigured: Boolean(endpoint),
    maxChars: voice.maxChars ?? VOICE_MAX_CHARS,
  });

  return {
    status: statusOf,

    /**
     * @returns {{ok:true, status:number, contentType:string, stream:ReadableStream}|{ok:false,status:number,code:string,message:string}}
     */
    async speak({ text, voiceId, format } = {}) {
      if (voice.enabled !== true) {
        return fail(403, 'assistant.voice_unsupported', 'voice output is disabled in config');
      }
      if (!apiKey) return fail(503, 'assistant.no_provider', 'missing API key (ASSISTANT_API_KEY)');
      if (!endpoint) return fail(503, 'assistant.no_provider', 'active provider has no baseURL');

      const clean = cleanForSpeech(text, voice.maxChars ?? VOICE_MAX_CHARS);
      if (!clean) return fail(400, 'bad_param', 'nothing to speak after cleaning');
      if (billedChars(clean) > 10_000) return fail(400, 'bad_param', 'text exceeds 10,000 billed characters');

      const payload = JSON.stringify({
        text: clean,
        voice_id: VOICE_IDS.includes(voiceId) ? voiceId : statusOf().voiceId,
        format: VOICE_FORMATS.includes(format) ? format : statusOf().format,
        filter_markdown: true,
      });
      if (Buffer.byteLength(payload) > BODY_LIMIT_BYTES) {
        return fail(400, 'bad_param', 'tts payload exceeds 64 KiB');
      }

      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 60_000);
      timer.unref?.();
      let response;
      try {
        response = await fetchImpl(endpoint, {
          method: 'POST',
          headers: { authorization: `Bearer ${apiKey}`, 'content-type': 'application/json' },
          body: payload,
          signal: controller.signal,
        });
      } catch (error) {
        clearTimeout(timer);
        return fail(502, 'assistant.upstream_error', `tts unreachable: ${String(error?.message ?? error).slice(0, 120)}`);
      }
      clearTimeout(timer);

      if (!response.ok) {
        let detail = '';
        try {
          detail = (await response.text()).slice(0, 180);
        } catch {
          /* body may be empty */
        }
        if (response.status === 400) {
          return fail(400, 'assistant.voice_rejected', `tts rejected the text: ${detail || 'content risk or empty text'}`);
        }
        if (response.status === 429) {
          return fail(429, 'assistant.rate_limited', 'tts concurrency limit (50) reached');
        }
        if (response.status === 401 || response.status === 403) {
          return fail(502, 'assistant.auth_failed', 'tts endpoint rejected the API key');
        }
        return fail(502, 'assistant.upstream_error', `tts error ${response.status}: ${detail || 'upstream failure'}`);
      }

      const format2 = VOICE_FORMATS.includes(format) ? format : statusOf().format;
      return {
        ok: true,
        status: 200,
        contentType: format2 === 'pcm' ? 'audio/pcm' : 'audio/wav',
        stream: response.body,
      };
    },
  };
}
