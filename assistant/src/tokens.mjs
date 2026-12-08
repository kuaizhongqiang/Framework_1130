// Context sizing (issue #44). A provider's `usage.in` is per request, so a turn preflight
// has to estimate locally. The estimate is deliberately conservative: CJK characters bill
// close to 1.5 tokens each for DeepSeek-style tokenizers, ASCII about 1/4 token.
const CJK = /[\u3400-\u9fff\uf900-\ufaff\u3040-\u30ff\uac00-\ud7af]/u;

export function estimateTextTokens(text) {
  const value = String(text ?? '');
  let cjk = 0;
  let other = 0;
  for (const char of value) {
    if (CJK.test(char)) cjk += 1;
    else other += 1;
  }
  return Math.ceil(cjk * 1.5 + other / 4);
}

/** Tokens for a chat message list, including tool_calls arguments and image blocks. */
export function estimateTokens(messages) {
  let total = 0;
  for (const message of messages ?? []) {
    total += 4; // role/structural overhead
    const content = message?.content;
    if (typeof content === 'string') total += estimateTextTokens(content);
    else if (Array.isArray(content)) {
      for (const block of content) {
        if (block?.type === 'text') total += estimateTextTokens(block.text);
        // An image block is billed by tiles, not characters; charge a flat 512.
        else if (block?.type === 'image_url') total += 512;
      }
    }
    if (Array.isArray(message?.tool_calls)) {
      for (const call of message.tool_calls) {
        total += estimateTextTokens(call?.function?.name ?? '');
        total += estimateTextTokens(call?.function?.arguments ?? '');
      }
    }
    if (typeof message?.reasoning_content === 'string') total += estimateTextTokens(message.reasoning_content);
  }
  return total;
}

/** Headroom left for the answer: contextWindow minus reserved output tokens. */
export function contextBudget(model) {
  const window = Number(model?.contextWindow) > 0 ? Number(model.contextWindow) : 131072;
  const reserve = Number(model?.maxOutput) > 0 ? Number(model.maxOutput) : 8192;
  return Math.max(1024, window - reserve);
}
