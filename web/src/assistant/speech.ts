// Voice output: DeepSeek TTS through the assistant service (design §9).
// The browser never holds the API key; it POSTs text and plays the returned audio/wav blob.
// No Web Speech API: the voice must be the same one the product is billed for.
import { ASSISTANT_BASE, AssistantError } from './client';

const MAX_CHARS = 400;

/** Strip code fences, inline code, links, URLs, citation lines and markdown noise. */
export function cleanForSpeech(text: string, max = MAX_CHARS): string {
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
  const head = boundary > max * 0.5 ? clipped.slice(0, boundary + 1) : clipped;
  return `${head}……`.replace(/……+$/, '……');
}

export interface Speaker {
  supported(): boolean;
  speak(text: string): Promise<void>;
  cancel(): void;
}

export function createSpeaker(options: { base?: string } = {}): Speaker {
  const base = options.base ?? ASSISTANT_BASE;
  let audio: HTMLAudioElement | null = null;
  let objectUrl: string | null = null;
  let seq = 0;

  const stopPlayback = () => {
    audio?.pause();
    audio = null;
    if (objectUrl) {
      URL.revokeObjectURL(objectUrl);
      objectUrl = null;
    }
  };

  return {
    supported() {
      return typeof Audio !== 'undefined' && typeof fetch === 'function';
    },

    async speak(text) {
      const spoken = cleanForSpeech(text);
      if (!spoken) return;

      stopPlayback();
      const mine = (seq += 1);

      const response = await fetch(`${base}/v1/voice/speak`, {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify({ text: spoken }),
      });
      if (mine !== seq) return;
      if (!response.ok) {
        let code = 'assistant.voice_unsupported';
        let message = `TTS failed (${response.status})`;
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
        throw new AssistantError(code, message, response.status);
      }

      const blob = await response.blob();
      if (mine !== seq) return;
      if (!blob.size) throw new AssistantError('assistant.upstream_error', 'TTS returned empty audio', 200);

      objectUrl = URL.createObjectURL(blob);
      audio = new Audio(objectUrl);
      // Autoplay can be blocked; the click that enabled voice counts as the gesture.
      await audio.play().catch(() => undefined);
    },

    cancel() {
      seq += 1;
      stopPlayback();
    },
  };
}
