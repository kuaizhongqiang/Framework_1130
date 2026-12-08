import { describe, expect, it } from 'vitest';
import { composeCardState } from './cardState';

describe('composeCardState', () => {
  it('returns the plain code when no screenshot metadata exists', () => {
    expect(composeCardState('ok')).toBe('ok');
  });

  it('keeps both the code and the screenshot size, so tool.result cannot erase it (#41)', () => {
    const label = composeCardState('ok', { width: 1280, height: 720, bytes: 184 * 1024 });
    expect(label).toBe('ok · 已截图 1280×720 / 184 KB');
    expect(label).toContain('ok');
  });

  it('works for a failure code too (the metadata is not a success badge)', () => {
    expect(composeCardState('assistant.image_unavailable', { width: 0, height: 0, bytes: 0 })).toBe(
      'assistant.image_unavailable · 已截图 0×0',
    );
  });
});
