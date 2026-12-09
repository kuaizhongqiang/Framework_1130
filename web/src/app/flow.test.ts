import { describe, expect, it } from 'vitest';
import { ALL_VIEWS, decideInitial, ENTRY_VIEW, layoutOf, nextOf, stageVisibleOf } from './flow';

const REGISTERED = [
  'welcome',
  'start',
  'menu',
  'loading',
  'boot',
  'home',
  'unit',
  'session',
  'quiz',
  'table',
  'knowledge',
  'doc',
  'records',
];

describe('decideInitial', () => {
  it('falls back to the entry view with no query', () => {
    expect(decideInitial('', REGISTERED)).toEqual({ view: ENTRY_VIEW });
  });

  it('honours ?view when the id is registered', () => {
    expect(decideInitial('?view=menu', REGISTERED).view).toBe('menu');
  });

  it('keeps a known-but-unregistered id so the "not implemented" card shows', () => {
    expect(decideInitial('?view=info', REGISTERED).view).toBe('info');
  });

  it('ignores an unknown ?view instead of rendering a blank page', () => {
    expect(decideInitial('?view=nope', REGISTERED).view).toBe(ENTRY_VIEW);
  });

  it('accepts page ids as deep links (data-driven links carry page ids)', () => {
    expect(decideInitial('?view=info.models', REGISTERED).view).toBe('info');
    expect(decideInitial('?view=training.crane', REGISTERED).view).toBe('training');
    expect(decideInitial('?view=knowledge.list', REGISTERED).view).toBe('knowledge.list');
    expect(decideInitial('?view=knowledge.article', REGISTERED).view).toBe('knowledge.article');
  });

  it('lands on the status page when ?state= has no ?view=', () => {
    const decision = decideInitial('?state=failed', REGISTERED);
    expect(decision.view).toBe('boot');
    expect(decision.forced).toBe('failed');
  });

  it('keeps ?view= when ?state= is also present', () => {
    const decision = decideInitial('?view=menu&state=ready', REGISTERED);
    expect(decision.view).toBe('menu');
    expect(decision.forced).toBe('ready');
  });

  it('ignores an unknown ?state', () => {
    expect(decideInitial('?state=banana', REGISTERED).forced).toBeUndefined();
  });
});

describe('layoutOf', () => {
  it('uses centred layouts for the poster pages', () => {
    expect(layoutOf('welcome')).toBe('center');
    expect(layoutOf('start')).toBe('center');
    expect(layoutOf('loading')).toBe('center');
  });

  it('keeps task pages on stage and the rest in flow', () => {
    expect(layoutOf('info')).toBe('stage');
    expect(layoutOf('training')).toBe('stage');
    expect(layoutOf('menu')).toBe('doc');
  });

  it('covers every view id', () => {
    for (const id of ALL_VIEWS) expect(layoutOf(id), id).toBeTruthy();
  });
});

describe('stageVisibleOf', () => {
  it('hides the stage behind the first-run pages', () => {
    for (const id of ['welcome', 'start', 'menu', 'loading'] as const) {
      expect(stageVisibleOf(id), id).toBe(false);
    }
  });

  it('keeps the stage only where the layout is `stage` (issue #75)', () => {
    for (const id of ['info', 'training'] as const) {
      expect(stageVisibleOf(id), id).toBe(true);
    }
    // doc / center pages must not leak the Unity canvas behind them
    for (const id of ['knowledge.list', 'knowledge.article', 'menu', 'boot', 'session', 'doc'] as const) {
      expect(stageVisibleOf(id), id).toBe(false);
    }
  });
});

describe('nextOf', () => {
  it('walks the first-run sequence', () => {
    expect(nextOf('welcome')).toBe('start');
    expect(nextOf('start')).toBe('menu');
    expect(nextOf('menu')).toBeNull();
  });
});
