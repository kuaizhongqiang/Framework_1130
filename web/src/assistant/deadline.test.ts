import { describe, expect, it } from 'vitest';
import { withDeadline } from './deadline';

const delay = <T>(ms: number, value: T) => new Promise<T>((resolve) => setTimeout(() => resolve(value), ms));

describe('withDeadline', () => {
  it('returns the task value when it finishes in time', async () => {
    await expect(withDeadline(delay(5, 'done'), 200, 'fallback')).resolves.toBe('done');
  });

  it('falls back instead of hanging when the task is too slow', async () => {
    const started = Date.now();
    await expect(withDeadline(delay(200, 'late'), 20, 'timeout')).resolves.toBe('timeout');
    expect(Date.now() - started).toBeLessThan(150);
  });

  it('falls back when the task rejects (a frozen bridge must not throw into the panel)', async () => {
    await expect(withDeadline(Promise.reject(new Error('boom')), 50, 'timeout')).resolves.toBe('timeout');
  });
});
