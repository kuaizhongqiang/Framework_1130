import { describe, expect, it } from 'vitest';
import { executeClientTool, type ClientToolHost } from './executor';

function makeHost(
  overrides: Partial<ClientToolHost> = {},
): ClientToolHost & { navigated: string[]; commands: string[]; commandIds: string[] } {
  const navigated: string[] = [];
  const commands: string[] = [];
  const commandIds: string[] = [];
  const host = {
    navigated,
    commands,
    commandIds,
    view: () => 'home',
    views: () => ['home', 'knowledge'],
    navigate: (view: string) => {
      navigated.push(view);
    },
    state: () => ({ status: 'ready', bridge: true }),
    snapshot: (_view: string, detail: 'summary' | 'full') => ({
      nodes: detail === 'full' ? [{ role: 'button', name: '开始', state: 'disabled' }] : [{ role: 'button', name: '开始' }],
      truncated: false,
    }),
    sendCommand: async (type: string, _payload: Record<string, unknown>, commandId?: string) => {
      commands.push(type);
      if (commandId) commandIds.push(commandId);
      return { ok: true, code: 'ok', value: { ok: true, code: 'ok' } };
    },
    capture: async () => ({ dataUrl: 'data:image/jpeg;base64,AAAA', mimeType: 'image/jpeg', bytes: 3, width: 10, height: 10 }),
    visionEnabled: () => false,
    ...overrides,
  };
  return host;
}

describe('executeClientTool', () => {
  it('navigates through the host and rejects unknown views', async () => {
    const host = makeHost();
    const ok = await executeClientTool('ui.navigate', { view: 'knowledge' }, host);
    expect(ok.outcome).toBe('ok');
    expect(host.navigated).toEqual(['knowledge']);

    const bad = await executeClientTool('ui.navigate', { view: 'nowhere' }, host);
    expect(bad.outcome).toBe('error');
    expect(bad.code).toBe('bad_param');
    expect(host.navigated).toHaveLength(1);
  });

  it('refuses screenshots while the vision toggle is off', async () => {
    const host = makeHost();
    const result = await executeClientTool('ui.screenshot', { target: 'canvas' }, host);
    expect(result.outcome).toBe('error');
    expect(result.code).toBe('assistant.tool_not_permitted');
  });

  it('captures when the toggle is on and returns metadata plus the one-shot image', async () => {
    const host = makeHost({ visionEnabled: () => true });
    const result = await executeClientTool('ui.screenshot', { target: 'canvas' }, host);
    expect(result.outcome).toBe('ok');
    expect(result.value).toEqual({
      ok: true,
      mimeType: 'image/jpeg',
      bytes: 3,
      width: 10,
      height: 10,
      imageDataUrl: 'data:image/jpeg;base64,AAAA',
    });
  });

  it('routes runtime tools through the bridge and maps failures to codes', async () => {
    const host = makeHost();
    const ok = await executeClientTool('step.next', {}, host);
    expect(ok.outcome).toBe('ok');
    expect(host.commands).toEqual(['step.next']);

    const failing = makeHost({ sendCommand: async () => ({ ok: false, code: 'not_ready' }) });
    const failed = await executeClientTool('step.jump', { process: 1, step: 2 }, failing);
    expect(failed.outcome).toBe('error');
    expect(failed.code).toBe('not_ready');
  });

  it('reports unknown tools instead of guessing', async () => {
    const result = await executeClientTool('cli.state', {}, makeHost());
    expect(result.outcome).toBe('error');
    expect(result.code).toBe('assistant.tool_unknown');
  });

  it('sends a stable command id so a retry after timeout is de-duplicated (#53)', async () => {
    const host = makeHost();
    await executeClientTool('step.next', {}, host);
    await executeClientTool('step.next', {}, host);
    await executeClientTool('step.jump', { process: 1, step: 2 }, host);

    expect(host.commandIds).toHaveLength(3);
    expect(host.commandIds[0]).toBe(host.commandIds[1]);
    expect(host.commandIds[0]).not.toBe(host.commandIds[2]);
    expect(host.commandIds[0]).toMatch(/^a-[0-9a-z]+$/);
  });

  it('honours ui.snapshot detail and passes truncated through', async () => {
    const summary = await executeClientTool('ui.snapshot', { detail: 'summary' }, makeHost());
    expect(summary.value).toEqual({ view: 'home', nodes: [{ role: 'button', name: '开始' }], truncated: false });

    const full = await executeClientTool('ui.snapshot', { detail: 'full' }, makeHost());
    expect(full.value).toEqual({
      view: 'home',
      nodes: [{ role: 'button', name: '开始', state: 'disabled' }],
      truncated: false,
    });

    const clipped = makeHost({
      snapshot: () => ({ nodes: [{ role: 'button', name: '只有一项' }], truncated: true }),
    });
    const result = await executeClientTool('ui.snapshot', {}, clipped);
    expect(result.value).toMatchObject({ truncated: true });
  });
});
