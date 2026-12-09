// Pure state machine for the training page. The bridge emits facts; this module only
// derives view state from them, so the step rail / panel / quiz are unit-testable without
// a DOM or Unity. Plan §5.2: steps arrive one at a time (no step list is sent up front),
// so the rail is built from `chain.started.totalSteps` plus `step.enter.index`.
export type StepMark = 'todo' | 'run' | 'done' | 'fail';

export interface TrainingState {
  /** `chain.started` arrived: the rail can be drawn. */
  ready: boolean;
  processCount: number;
  totalSteps: number;
  /** 1-based global step index; 0 means "unknown / not started". */
  currentIndex: number;
  currentProcess: number;
  currentDisplayId: string;
  marks: StepMark[];
  panel: { panelId: string; contentId: string; imageId?: string } | null;
  quiz: { questionId: string; selected: string[]; result?: 'ok' | 'bad'; answers: string[] } | null;
  completed: boolean;
  /** Degradation note shown in the rail header (snapshot restore, missing Unity, ...). */
  notice?: string;
}

export type TrainingEvent =
  | { type: 'chain.started'; processCount: number; totalSteps: number }
  | { type: 'chain.completed'; totalSteps?: number }
  | { type: 'process.enter'; processIndex: number }
  | { type: 'step.enter'; index: number; total: number; processIndex: number; displayId: string }
  | { type: 'step.complete'; index: number }
  | { type: 'panel.show'; panelId: string; contentId: string; imageId?: string }
  | { type: 'panel.confirm' }
  | { type: 'quiz.show'; questionId: string }
  | { type: 'quiz.select'; key: string }
  | { type: 'quiz.result'; correct: boolean; answers: string[] }
  | { type: 'snapshot'; stepId?: string; totalSteps?: number; processCount?: number }
  | { type: 'notice'; message: string };

export function createTrainingState(): TrainingState {
  return {
    ready: false,
    processCount: 0,
    totalSteps: 0,
    currentIndex: 0,
    currentProcess: 0,
    currentDisplayId: '',
    marks: [],
    panel: null,
    quiz: null,
    completed: false,
  };
}

function resize(marks: StepMark[], total: number): StepMark[] {
  const next = marks.slice(0, total + 1);
  while (next.length <= total) next.push('todo');
  next[0] = 'todo';
  return next;
}

/** Mark every step before `index` as done and `index` as running. */
function markUpTo(marks: StepMark[], index: number, total: number): StepMark[] {
  const next = resize(marks, total);
  for (let step = 1; step <= total; step += 1) {
    if (step < index) next[step] = next[step] === 'fail' ? 'fail' : 'done';
    else if (step === index) next[step] = 'run';
    else if (next[step] === 'run') next[step] = 'todo';
  }
  return next;
}

export function reduce(state: TrainingState, event: TrainingEvent): TrainingState {
  switch (event.type) {
    case 'chain.started': {
      const total = Math.max(0, event.totalSteps);
      return {
        ...state,
        ready: true,
        processCount: Math.max(0, event.processCount),
        totalSteps: total,
        marks: resize(markUpTo(state.marks, state.currentIndex, total), total),
        // A late-but-successful start must clear the earlier "not_ready" notice.
        notice: undefined,
      };
    }

    case 'chain.completed': {
      const total = event.totalSteps ?? state.totalSteps;
      const marks = resize(state.marks, total).map(() => 'done' as StepMark);
      marks[0] = 'todo';
      return { ...state, completed: true, totalSteps: total, marks, currentIndex: total };
    }

    case 'process.enter':
      return { ...state, currentProcess: Math.max(0, event.processIndex) };

    case 'step.enter': {
      const total = Math.max(state.totalSteps, event.total);
      return {
        ...state,
        ready: true,
        totalSteps: total,
        currentIndex: event.index,
        currentProcess: Math.max(0, event.processIndex),
        currentDisplayId: event.displayId,
        marks: markUpTo(state.marks, event.index, total),
      };
    }

    case 'step.complete': {
      if (event.index <= 0 || event.index > state.totalSteps) return state;
      const marks = resize(state.marks, state.totalSteps);
      marks[event.index] = 'done';
      return { ...state, marks };
    }

    case 'panel.show':
      return {
        ...state,
        panel: {
          panelId: event.panelId,
          contentId: event.contentId,
          ...(event.imageId !== undefined ? { imageId: event.imageId } : {}),
        },
      };

    case 'panel.confirm':
      return { ...state, panel: null };

    case 'quiz.show':
      return {
        ...state,
        panel: null,
        quiz: { questionId: event.questionId, selected: [], answers: [] },
      };

    case 'quiz.select': {
      if (state.quiz === null) return state;
      const selected = state.quiz.selected.includes(event.key)
        ? state.quiz.selected.filter((key) => key !== event.key)
        : [...state.quiz.selected, event.key];
      return { ...state, quiz: { ...state.quiz, selected } };
    }

    case 'quiz.result': {
      if (state.quiz === null) return state;
      return {
        ...state,
        quiz: { ...state.quiz, result: event.correct ? 'ok' : 'bad', answers: event.answers },
      };
    }

    case 'snapshot': {
      // Contract only carries `stepId`;前序 done 态没有来源。绝不推断，只恢复当前步并提示。
      const total = event.totalSteps ?? state.totalSteps;
      const processCount = event.processCount ?? state.processCount;
      const notice = '断线期间进度未知（仅恢复当前步）';
      return {
        ...state,
        totalSteps: total,
        processCount,
        ...(event.stepId !== undefined ? { currentDisplayId: event.stepId } : {}),
        // Reset every mark: the snapshot carries no per-step history, and inferring
        // "done" from the current index is exactly what the contract forbids.
        marks: resize([], total),
        notice,
      };
    }

    case 'notice':
      return { ...state, notice: event.message };

    default:
      return state;
  }
}
