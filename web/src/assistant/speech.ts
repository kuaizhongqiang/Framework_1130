// Voice answer (TTS only, never STT). design/assistant.md §9.
// Speaks the final answer, never deltas or tool cards; strips markdown and references first.

const MAX_CHARS = 400;

/** Strip code fences, inline code, links, URLs, citation lines and markdown noise. */
export function cleanForSpeech(text: string, max = MAX_CHARS): string {
  let out = String(text ?? '');

  out = out.replace(/```[\s\S]*?```/g, ' ');
  out = out.replace(/`[^`]*`/g, ' ');
  out = out.replace(/!\[[^\]]*\]\([^)]*\)/g, ' ');
  out = out.replace(/\[([^\]]*)\]\([^)]*\)/g, '$1');
  out = out.replace(/\bhttps?:\/\/\S+/gi, ' ');
  out = out.replace(/^\s*(?:knowledge|kb)\/[^\s:]+:\d+\s*$/gim, ' ');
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
  voices(): SpeechSynthesisVoice[];
  speak(text: string): void;
  cancel(): void;
  setRate(rate: number): void;
}

/** Browser-only wrapper; in tests (node) `supported()` is false and calls are no-ops. */
export function createSpeaker(options: { lang?: string; rate?: number; synthesis?: SpeechSynthesis | null } = {}): Speaker {
  const synthesis = options.synthesis ?? (typeof window === 'undefined' ? null : window.speechSynthesis ?? null);
  const lang = options.lang ?? 'zh-CN';
  let rate = options.rate ?? 1;

  return {
    supported() {
      return Boolean(synthesis && typeof SpeechSynthesisUtterance !== 'undefined');
    },
    voices() {
      if (!synthesis) return [];
      const all = synthesis.getVoices();
      const preferred = all.filter((voice) => voice.lang.toLowerCase().startsWith(lang.slice(0, 2).toLowerCase()));
      return preferred.length ? preferred : all;
    },
    setRate(next) {
      rate = Number.isFinite(next) ? Math.min(1.5, Math.max(0.8, next)) : 1;
    },
    speak(text) {
      if (!synthesis || typeof SpeechSynthesisUtterance === 'undefined') return;
      const spoken = cleanForSpeech(text);
      if (!spoken) return;
      synthesis.cancel();
      const utterance = new SpeechSynthesisUtterance(spoken);
      utterance.lang = lang;
      utterance.rate = rate;
      const [voice] = this.voices();
      if (voice) utterance.voice = voice;
      synthesis.speak(utterance);
    },
    cancel() {
      synthesis?.cancel();
    },
  };
}
