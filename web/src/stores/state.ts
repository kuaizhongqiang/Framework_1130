/** Session state contract (plan §3.6): four statuses plus a failure reason. */
export type SessionStatus = 'boot' | 'loading' | 'ready' | 'failed';

export type FailureReason = 'missing' | 'http' | 'shape' | 'dangling' | 'timeout';

export interface SessionState {
  status: SessionStatus;
  reason?: FailureReason;
  message?: string;
  dataProgress: number;
  unityProgress: number;
}

export function createInitialState(): SessionState {
  return { status: 'boot', dataProgress: 0, unityProgress: 0 };
}

/** Failure namespaces: data layer, Unity runtime, 3D model. They must not be mixed. */
export type FailureScope = 'data' | 'unity' | 'model';

export function failureCodeOf(scope: FailureScope, reason: string): string {
  return `E_${scope.toUpperCase()}_${reason.toUpperCase()}`;
}

export function failureCode(reason: FailureReason): string {
  return failureCodeOf('data', reason);
}

export type Unsubscribe = () => void;

export interface SessionStore {
  get(): SessionState;
  set(patch: Partial<SessionState>): void;
  subscribe(listener: (state: SessionState) => void): Unsubscribe;
}

/** Zero-dependency store: views subscribe, nobody mutates the snapshot in place. */
export function createSessionStore(initial: SessionState = createInitialState()): SessionStore {
  let current = initial;
  const listeners = new Set<(state: SessionState) => void>();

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
