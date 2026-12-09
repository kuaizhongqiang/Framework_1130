import { describe, expect, it } from 'vitest';
import { createTrainingState, reduce, type TrainingState } from './training-state';

function apply(...events: Parameters<typeof reduce>[1][]): TrainingState {
  return events.reduce<TrainingState>((state, event) => reduce(state, event), createTrainingState());
}

describe('training step machine', () => {
  it('builds the rail from chain.started alone', () => {
    const state = apply({ type: 'chain.started', processCount: 3, totalSteps: 15 });
    expect(state.ready).toBe(true);
    expect(state.totalSteps).toBe(15);
    expect(state.marks).toHaveLength(16);
    expect(state.marks.slice(1).every((mark) => mark === 'todo')).toBe(true);
  });

  it('marks previous steps done and the current one running', () => {
    const state = apply(
      { type: 'chain.started', processCount: 3, totalSteps: 15 },
      { type: 'step.enter', index: 3, total: 15, processIndex: 1, displayId: 'crane.p1.s3' },
    );
    expect(state.currentIndex).toBe(3);
    expect(state.currentDisplayId).toBe('crane.p1.s3');
    expect(state.marks[1]).toBe('done');
    expect(state.marks[2]).toBe('done');
    expect(state.marks[3]).toBe('run');
    expect(state.marks[4]).toBe('todo');
  });

  it('keeps completed steps done when jumping forward', () => {
    const state = apply(
      { type: 'chain.started', processCount: 3, totalSteps: 5 },
      { type: 'step.enter', index: 2, total: 5, processIndex: 0, displayId: 's2' },
      { type: 'step.enter', index: 4, total: 5, processIndex: 0, displayId: 's4' },
    );
    expect(state.marks[2]).toBe('done');
    expect(state.marks[3]).toBe('done');
    expect(state.marks[4]).toBe('run');
    expect(state.marks[5]).toBe('todo');
  });

  it('marks everything done on chain.completed', () => {
    const state = apply(
      { type: 'chain.started', processCount: 3, totalSteps: 4 },
      { type: 'step.enter', index: 2, total: 4, processIndex: 0, displayId: 's2' },
      { type: 'chain.completed', totalSteps: 4 },
    );
    expect(state.completed).toBe(true);
    expect(state.marks.slice(1).every((mark) => mark === 'done')).toBe(true);
  });

  it('accepts step.enter without chain.started (total comes with the event)', () => {
    const state = apply({ type: 'step.enter', index: 1, total: 7, processIndex: 0, displayId: 's1' });
    expect(state.ready).toBe(true);
    expect(state.totalSteps).toBe(7);
  });
});

describe('panel and quiz lifecycle', () => {
  it('shows a panel then clears it on confirm', () => {
    const shown = apply({ type: 'panel.show', panelId: 'p1', contentId: 'crane.p01.intro' });
    expect(shown.panel?.panelId).toBe('p1');
    expect(reduce(shown, { type: 'panel.confirm' }).panel).toBeNull();
  });

  it('toggles quiz selection and records the result', () => {
    const shown = apply({ type: 'quiz.show', questionId: 'q1' });
    expect(shown.quiz?.selected).toEqual([]);

    const selected = reduce(shown, { type: 'quiz.select', key: 'a' });
    expect(selected.quiz?.selected).toEqual(['a']);

    const unselected = reduce(selected, { type: 'quiz.select', key: 'a' });
    expect(unselected.quiz?.selected).toEqual([]);

    const result = reduce(selected, { type: 'quiz.result', correct: true, answers: ['a'] });
    expect(result.quiz?.result).toBe('ok');
    expect(result.quiz?.answers).toEqual(['a']);
  });

  it('closes a panel when a quiz arrives', () => {
    const state = apply(
      { type: 'panel.show', panelId: 'p1', contentId: 'x' },
      { type: 'quiz.show', questionId: 'q1' },
    );
    expect(state.panel).toBeNull();
    expect(state.quiz?.questionId).toBe('q1');
  });
});

describe('snapshot degradation', () => {
  it('restores only the current step and says so', () => {
    const state = apply(
      { type: 'chain.started', processCount: 3, totalSteps: 15 },
      { type: 'step.enter', index: 6, total: 15, processIndex: 1, displayId: 's6' },
      { type: 'snapshot', stepId: 's9' },
    );
    expect(state.notice).toContain('断线期间进度未知');
    expect(state.currentDisplayId).toBe('s9');
    // No inferred done states: everything is back to todo.
    expect(state.marks.slice(1).every((mark) => mark === 'todo')).toBe(true);
    expect(state.totalSteps).toBe(15);
  });

  it('keeps a seeded total when the snapshot carries it', () => {
    const state = apply({ type: 'snapshot', stepId: 's3', totalSteps: 12, processCount: 2 });
    expect(state.totalSteps).toBe(12);
    expect(state.processCount).toBe(2);
    expect(state.ready).toBe(false); // no chain.started: rail stays gated
  });
});
