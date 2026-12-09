// Build the render environment from the loaded data map. Kept out of the views so the
// four pages do not each re-derive counters (and drift).
import type { RenderEnv } from './render';
import type { UiState } from './types';

interface EnvSource {
  ui: UiState;
  status: string;
  buildStamp: string;
  data: Record<string, unknown>;
  failureReason?: string;
  failureMessage?: string;
}

function asObjects(value: unknown): Record<string, unknown>[] {
  return Array.isArray(value)
    ? value.filter((item): item is Record<string, unknown> => typeof item === 'object' && item !== null && !Array.isArray(item))
    : [];
}

export function createRenderEnv(source: EnvSource): RenderEnv | null {
  const model = source.ui.model;
  if (model === null) return null;

  const catalog = asObjects(source.data['catalog.json']);
  const clipsSource = source.data['catalog.json'] as { clips?: unknown } | undefined;

  const clips: Record<string, { totalSteps?: number }> = {};
  const contents: Record<string, { texts?: unknown[]; images?: unknown[]; videos?: unknown[] }> = {};

  for (const [path, value] of Object.entries(source.data)) {
    if (path.startsWith('clips/') && path.endsWith('.json') && typeof value === 'object' && value !== null) {
      const clip = value as { id?: unknown; tasks?: unknown };
      if (typeof clip.id !== 'string') continue;
      const tasks = asObjects(clip.tasks);
      const training = tasks.find((task) => task.taskType === 'training');
      const total = training?.data as { totalSteps?: unknown } | undefined;
      const totalSteps = typeof total?.totalSteps === 'number' ? total.totalSteps : undefined;
      clips[clip.id] = { ...(totalSteps !== undefined ? { totalSteps } : {}) };
    }
    if (path.startsWith('content/') && path.endsWith('.json') && typeof value === 'object' && value !== null) {
      const content = value as { clipId?: unknown; texts?: unknown; images?: unknown; videos?: unknown };
      if (typeof content.clipId !== 'string') continue;
      contents[content.clipId] = {
        ...(Array.isArray(content.texts) ? { texts: content.texts } : {}),
        ...(Array.isArray(content.images) ? { images: content.images } : {}),
        ...(Array.isArray(content.videos) ? { videos: content.videos } : {}),
      };
    }
  }

  const clipCount = Array.isArray(clipsSource?.clips) ? clipsSource.clips.length : catalog.length;

  return {
    model,
    status: source.status,
    buildStamp: source.buildStamp,
    catalogClips: clipCount,
    clips,
    contents,
    progress: source.ui.progress,
    ...(source.failureReason !== undefined ? { failureReason: source.failureReason } : {}),
    ...(source.failureMessage !== undefined ? { failureMessage: source.failureMessage } : {}),
  };
}
