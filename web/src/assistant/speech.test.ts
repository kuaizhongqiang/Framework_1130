import { describe, expect, it } from 'vitest';
import { cleanForSpeech } from './speech';

describe('cleanForSpeech', () => {
  it('drops code fences, inline code, links and urls', () => {
    const text = [
      '这是**结论**：先看 [文档](https://example.com/a)。',
      '```js',
      'const a = 1;',
      '```',
      '参考 https://example.com/b 与 `step.jump`。',
    ].join('\n');
    const spoken = cleanForSpeech(text);
    expect(spoken).not.toContain('```');
    expect(spoken).not.toContain('https://');
    expect(spoken).not.toContain('step.jump');
    expect(spoken).toContain('这是结论');
    expect(spoken).toContain('文档');
  });

  it('drops citation lines carrying asset paths, and mid-sentence ones too', () => {
    const spoken = cleanForSpeech('结论第一行。\nknowledge/如何开始实验.md:7\n第二行。');
    expect(spoken).not.toContain('knowledge/');
    expect(spoken).toContain('结论第一行。');
    expect(spoken).toContain('第二行。');

    const inline = cleanForSpeech('先看按钮，依据是 knowledge/如何开始实验.md:22 这一段。');
    expect(inline).not.toContain('knowledge/');
    expect(inline).toContain('先看按钮');
  });

  it('clips long answers at a sentence boundary and never exceeds the budget by much', () => {
    const long = `${'第一句。'.repeat(120)}收尾`;
    const spoken = cleanForSpeech(long);
    expect(spoken.length).toBeLessThanOrEqual(420);
    expect(spoken.endsWith('……')).toBe(true);
  });

  it('returns empty for empty input', () => {
    expect(cleanForSpeech('   \n  ')).toBe('');
  });
});
