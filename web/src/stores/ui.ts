// UI data store. Deliberately separate from the Unity session store: data readiness and
// 3D readiness are different facts, and merging them made every page wait for Unity.
import type { UiState } from '../ui-schema/types';

export type UiUnsubscribe = () => void;

export interface UiStore {
  get(): UiState;
  set(patch: Partial<UiState>): void;
  subscribe(listener: (state: UiState) => void): UiUnsubscribe;
}

export function createInitialUiState(): UiState {
  return { status: 'idle', model: null, progress: 0 };
}

export function createUiStore(initial: UiState = createInitialUiState()): UiStore {
  let current = initial;
  const listeners = new Set<(state: UiState) => void>();

  return {
    get: () => current,
    set(patch) {
      current = { ...current, ...patch };
      for (const listener of [...listeners]) listener(current);
    },
    subscribe(listener) {
      listeners.add(listener);
      return () => {
        listeners.delete(listener);
      };
    },
  };
}
