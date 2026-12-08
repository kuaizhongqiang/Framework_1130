import { describe, expect, it } from 'vitest';
import { commandIdFor } from './commandIds';

describe('commandIdFor', () => {
  it('is stable for the same action, including object key order', () => {
    expect(commandIdFor('step.next', { a: 1, b: 2 })).toBe(commandIdFor('step.next', { b: 2, a: 1 }));
    expect(commandIdFor('step.next', { process: 1, step: 2 })).toBe(commandIdFor('step.next', { step: 2, process: 1 }));
  });

  it('differs for different actions, so two real steps are not deduped', () => {
    expect(commandIdFor('step.next', {})).not.toBe(commandIdFor('step.jump', {}));
    expect(commandIdFor('step.jump', { process: 1, step: 2 })).not.toBe(commandIdFor('step.jump', { process: 1, step: 3 }));
  });

  it('is a short, url-safe token', () => {
    expect(commandIdFor('pxjump', { clipId: 'c-1' })).toMatch(/^a-[0-9a-z]+$/);
  });
});
