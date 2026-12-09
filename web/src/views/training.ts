// Step demo page: Unity owns the 3D stage, the web owns the rail / panel / quiz / subtitle.
// Handshake (plan §5.2): mount → task.start{clipId} → task.entered → chain.started ⇒ ready.
// Without Unity the page stays honest: rail shows "等待 Unity", no invented progress.
import { failureCodeOf } from '../stores/state';
import { bindAction, bindNav } from '../ui/dom';
import type { TrainingSnapshot } from '../ui-schema/render';
import { renderDataPage } from './page';
import { createTrainingState, reduce, type TrainingEvent } from './training-state';
import type { ViewContext, ViewModule } from './view';

interface ContentText {
  key: string;
  title: string;
  body: string;
}

interface QuizDef {
  id: string;
  stem: string;
  options: { key: string; text: string }[];
  answers: string[];
}

interface ContentImage {
  id: string;
  src: string;
  captionKey?: string;
}

interface ClipContent {
  texts: ContentText[];
  quizById: Map<string, QuizDef>;
  textByKey: Map<string, ContentText>;
  imageById: Map<string, ContentImage>;
}

function readContent(data: Record<string, unknown>, clipId: string): ClipContent {
  const raw = data[`content/${clipId}.json`] as
    | { texts?: unknown; quizzes?: unknown; images?: unknown }
    | undefined;

  const texts: ContentText[] = Array.isArray(raw?.texts)
    ? raw.texts.filter(
        (item): item is ContentText =>
          typeof item === 'object' &&
          item !== null &&
          typeof (item as ContentText).key === 'string' &&
          typeof (item as ContentText).title === 'string' &&
          typeof (item as ContentText).body === 'string',
      )
    : [];

  const quizzes: QuizDef[] = Array.isArray(raw?.quizzes)
    ? raw.quizzes.filter(
        (item): item is QuizDef =>
          typeof item === 'object' && item !== null && typeof (item as QuizDef).id === 'string',
      )
    : [];

  const images: ContentImage[] = Array.isArray(raw?.images)
    ? raw.images.filter(
        (item): item is ContentImage =>
          typeof item === 'object' && item !== null && typeof (item as ContentImage).id === 'string' && typeof (item as ContentImage).src === 'string',
      )
    : [];

  return {
    texts,
    quizById: new Map(quizzes.map((quiz) => [quiz.id, quiz])),
    textByKey: new Map(texts.map((text) => [text.key, text])),
    imageById: new Map(images.map((image) => [image.id, image])),
  };
}

/** Clip metadata: enables the rail total before chain.started arrives (snapshot seed). */
function readClipMeta(data: Record<string, unknown>, clipId: string): { processCount: number; totalSteps: number } {
  const raw = data[`clips/${clipId}.json`] as { tasks?: unknown } | undefined;
  const tasks = Array.isArray(raw?.tasks) ? raw.tasks : [];
  for (const task of tasks) {
    if (typeof task !== 'object' || task === null) continue;
    const payload = (task as { data?: unknown }).data;
    if (typeof payload !== 'object' || payload === null) continue;
    const value = payload as { processCount?: unknown; totalSteps?: unknown };
    if (typeof value.totalSteps === 'number') {
      return {
        processCount: typeof value.processCount === 'number' ? value.processCount : 1,
        totalSteps: value.totalSteps,
      };
    }
  }
  return { processCount: 1, totalSteps: 0 };
}

function sleep(ms: number): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, ms);
  });
}

function waitReady(ctx: ViewContext, timeoutMs: number): Promise<boolean> {
  if (ctx.unityStatus() === 'ready') return Promise.resolve(true);
  if (ctx.unityStatus() === 'failed') return Promise.resolve(false);
  return new Promise((resolve) => {
    const timer = setTimeout(() => {
      off();
      resolve(false);
    }, timeoutMs);
    const off = ctx.subscribe((next) => {
      if (next.status === 'ready') {
        clearTimeout(timer);
        off();
        resolve(true);
      } else if (next.status === 'failed') {
        clearTimeout(timer);
        off();
        resolve(false);
      }
    });
  });
}

export const trainingView: ViewModule = {
  mount(root: HTMLElement, ctx: ViewContext) {
    const page = ctx.ui.model?.pages['training.crane'];
    const clipId = page?.stage?.clipId ?? 'crane';
    // Data is derived per render, not cached at mount: a cold deep link (?view=training)
    // mounts before the data files land (issue #73).
    const metaNow = () => readClipMeta(ctx.data, clipId);

    let state = createTrainingState();

    const snapshot = (): TrainingSnapshot => {
      const content = readContent(ctx.data, clipId);
      const panel = state.panel;
      const text = panel === null ? undefined : content.textByKey.get(panel.contentId);
      // `step.enter` only carries `displayId`, whose format is `<clipId>.pNN.sMM` (step-demo §4.2),
      // so the step's own text is looked up by displayId (issue #85 — these keys had no consumer).
      const stepText = content.textByKey.get(state.currentDisplayId);
      const panelImage = panel?.imageId === undefined ? undefined : content.imageById.get(panel.imageId);
      const quiz = state.quiz;
      const quizDef = quiz === null ? undefined : content.quizById.get(quiz.questionId);
      const disconnected = ctx.unityStatus() === 'failed';

      return {
        ready: state.ready,
        totalSteps: state.totalSteps,
        currentIndex: state.currentIndex,
        currentDisplayId: state.currentDisplayId,
        marks: state.marks.slice(1),
        ...(stepText === undefined ? {} : { currentTitle: stepText.title, currentBody: stepText.body }),
        ...(state.completed ? { completed: true } : { completed: false }),
        ...(panel !== null
          ? {
              panel: {
                panelId: panel.panelId,
                title: text?.title ?? stepText?.title ?? panel.contentId,
                body: text?.body ?? stepText?.body ?? '（内容表未登记该 contentId）',
                ...(panel.imageId === undefined ? {} : { imageId: panel.imageId }),
                ...(panelImage === undefined ? {} : { image: { src: panelImage.src, caption: panelImage.id } }),
              },
            }
          : {}),
        ...(quiz !== null
          ? {
              quiz: {
                questionId: quiz.questionId,
                stem: quizDef?.stem ?? quiz.questionId,
                options: quizDef?.options ?? [],
                selected: quiz.selected,
                answers: quiz.answers,
                ...(quiz.result !== undefined ? { result: quiz.result } : {}),
              },
            }
          : {}),
        ...(state.notice !== undefined
          ? { notice: state.notice }
          : disconnected
            ? { notice: 'Unity 未就绪：轨道只显示序号，可用 CLI 推进' }
            : {}),
      };
    };

    const draw = () => {
      root.innerHTML = renderDataPage(ctx, 'training.crane', { training: snapshot() });
    };

    const commit = (event: TrainingEvent) => {
      state = reduce(state, event);
      draw();
    };

    /** Map a 1-based global index to the (process, step) pair `step.jump` expects. */
    const jumpPayload = (index: number): { process: number; step: number } | null => {
      const meta = metaNow();
      const total = state.totalSteps || meta.totalSteps;
      const processCount = state.processCount || meta.processCount;
      if (index < 1 || total < 1 || processCount < 1) return null;
      const perProcess = Math.max(1, Math.ceil(total / processCount));
      const process = Math.min(processCount - 1, Math.floor((index - 1) / perProcess));
      return { process, step: (index - 1) % perProcess };
    };

    const str = (payload: Record<string, unknown>, key: string): string =>
      typeof payload[key] === 'string' ? (payload[key] as string) : '';
    const num = (payload: Record<string, unknown>, key: string): number =>
      typeof payload[key] === 'number' ? (payload[key] as number) : 0;

    const offs: Array<() => void> = [
      ctx.onBridge('chain.started', (payload) =>
        commit({ type: 'chain.started', processCount: num(payload, 'processCount'), totalSteps: num(payload, 'totalSteps') }),
      ),
      ctx.onBridge('chain.completed', (payload) =>
        commit({ type: 'chain.completed', totalSteps: num(payload, 'totalSteps') || undefined }),
      ),
      ctx.onBridge('process.enter', (payload) =>
        commit({ type: 'process.enter', processIndex: num(payload, 'processIndex') }),
      ),
      ctx.onBridge('step.enter', (payload) =>
        commit({
          type: 'step.enter',
          index: num(payload, 'index'),
          total: num(payload, 'total'),
          processIndex: num(payload, 'processIndex'),
          displayId: str(payload, 'displayId'),
        }),
      ),
      ctx.onBridge('step.complete', (payload) => commit({ type: 'step.complete', index: num(payload, 'index') })),
      ctx.onBridge('hud.panel.show', (payload) =>
        commit({
          type: 'panel.show',
          panelId: str(payload, 'panelId'),
          contentId: str(payload, 'contentId'),
          ...(typeof payload.imageId === 'string' ? { imageId: payload.imageId } : {}),
        }),
      ),
      ctx.onBridge('quiz.show', (payload) => commit({ type: 'quiz.show', questionId: str(payload, 'questionId') })),
      ctx.onBridge('quiz.result', (payload) =>
        commit({
          type: 'quiz.result',
          correct: payload.correct === true,
          answers: Array.isArray(payload.answers)
            ? payload.answers.filter((key): key is string => typeof key === 'string')
            : [],
        }),
      ),
      ctx.onBridge('state.snapshot', (payload) => {
        const taskType = str(payload, 'taskType');
        const snapshotClip = str(payload, 'clipId');
        if (taskType !== 'training' && snapshotClip !== clipId) return;
        const meta = metaNow();
        commit({
          type: 'snapshot',
          ...(typeof payload.stepId === 'string' ? { stepId: payload.stepId } : {}),
          totalSteps: meta.totalSteps,
          processCount: meta.processCount,
        });
      }),
    ];

    const offNav = bindNav(root, ctx);

    const offStep = bindAction(root, '[data-step-jump]', (element) => {
      const index = Number(element.dataset.stepJump);
      const payload = jumpPayload(index);
      if (payload === null) return;
      void ctx.sendCommand('step.jump', payload).then((result) => {
        if (!result.ok) commit({ type: 'notice', message: `跳转失败：${result.code || result.message}` });
      });
    });

    const offPanel = bindAction(root, '[data-panel-confirm]', (element) => {
      const panelId = element.dataset.panelConfirm;
      if (panelId === undefined) return;
      ctx.sendBridge('hud.panel.confirm', { panelId });
      commit({ type: 'panel.confirm' });
    });

    const offQuiz = bindAction(root, '[data-quiz-key]', (element) => {
      const key = element.dataset.quizKey;
      if (key !== undefined) commit({ type: 'quiz.select', key });
    });

    const offSubmit = bindAction(root, '[data-quiz-submit]', () => {
      const quiz = state.quiz;
      if (quiz === null || quiz.selected.length === 0) return;
      void ctx.sendCommand('quiz.submit', { questionId: quiz.questionId, selected: quiz.selected }).then((result) => {
        if (!result.ok) commit({ type: 'notice', message: `提交失败：${result.code || result.message}` });
      });
    });

    const offState = ctx.subscribe(draw);
    // Late data arrival (cold deep link) must repaint panel/quiz text too.
    const offUi = ctx.subscribeUi(draw);
    draw();

    const handshake = async (): Promise<void> => {
      await ctx.ensureUnity();
      const ready = await waitReady(ctx, 8000);
      if (!ready) {
        const code = failureCodeOf('unity', ctx.state.reason ?? 'missing');
        commit({ type: 'notice', message: `Unity 未就绪（${code}）：轨道只显示序号，可用 CLI 推进` });
        return;
      }
      // `boot.ready` only means the runtime is attached; the step runner may still be wiring
      // its scene, so a first `not_ready` is retried before we tell the user anything.
      const first = await ctx.sendCommand('task.start', { clipId });
      if (first.ok || state.ready) return;

      for (let attempt = 0; attempt < 8; attempt += 1) {
        await sleep(500);
        if (state.ready) return;
        const retry = await ctx.sendCommand('task.start', { clipId });
        if (retry.ok || state.ready) return;
      }
      commit({ type: 'notice', message: `起任务失败：${first.code || first.message}` });
    };
    void handshake();

    return () => {
      offNav();
      offStep();
      offPanel();
      offQuiz();
      offSubmit();
      offState();
      offUi();
      for (const off of offs) off();
    };
  },
};
