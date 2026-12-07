import assert from 'node:assert/strict';
import test from 'node:test';
import { CliClient } from '../src/core/client.mjs';
import { CliService } from '../src/core/service.mjs';
import { decodeNdjson } from '../src/core/ndjson.mjs';

const TOKEN = 'test-token';
const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function startService() {
  const service = new CliService({ port: 0, portAuto: true, token: TOKEN, persistPortFile: false, quiet: true });
  await service.start();
  const { port, baseUrl } = service.address();
  return { service, port, baseUrl };
}

async function post(baseUrl, path, body) {
  const response = await fetch(baseUrl + path, {
    method: 'POST',
    headers: { 'X-Cli-Token': TOKEN, 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  });
  return { status: response.status, body: await response.json() };
}

/** Minimal fake Unity: poll commands, answer each with a result. */
function startFakeUnity(baseUrl, { answer = () => ({ ok: true, code: 'ok', message: '' }) } = {}) {
  const state = { running: true, cursor: 0, handled: [] };
  const loop = async () => {
    while (state.running) {
      try {
        const response = await fetch(`${baseUrl}/v1/commands?since=${state.cursor}&instance=ed1`, {
          headers: { 'X-Cli-Token': TOKEN },
        });
        state.cursor = Number(response.headers.get('x-cursor') ?? state.cursor);
        for (const command of decodeNdjson(await response.text())) {
          state.handled.push(command.type);
          await post(baseUrl, '/v1/result', {
            id: command.id,
            ...answer(command),
            data: answer(command).data,
          });
        }
      } catch {
        // service shutting down
      }
      await sleep(25);
    }
  };
  loop();
  return state;
}

test('command resolves with the result posted by the fake unity agent', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl, { answer: () => ({ ok: true, code: 'ok', message: '', data: { phase: 'idle' } }) });
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const result = await client.command('state.query', {}, { timeoutMs: 3000 });
    assert.equal(result.ok, true);
    assert.deepEqual(result.data, { phase: 'idle' });
    assert.equal(agent.handled.length, 1);
    assert.equal(agent.handled[0], 'state.query');
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('two concurrent commands are dispatched by id, not by order', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl, {
    answer: (command) => ({
      ok: true,
      code: 'ok',
      message: '',
      data: { echo: command.payload.value ?? null, id: command.id },
    }),
  });
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const [first, second] = await Promise.all([
      client.command('state.query', { value: 'a' }, { timeoutMs: 3000 }),
      client.command('state.query', { value: 'b' }, { timeoutMs: 3000 }),
    ]);
    assert.equal(first.data.echo, 'a');
    assert.equal(second.data.echo, 'b');
    assert.equal(first.data.id, first.id);
    assert.equal(second.data.id, second.id);
    assert.notEqual(first.id, second.id);
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('no agent means the command stays pending instead of failing', async () => {
  const { service, port } = await startService();
  const client = new CliClient({ port, token: TOKEN });
  try {
    const result = await client.command('state.query', {}, { timeoutMs: 300 });
    assert.equal(result.ok, false);
    assert.equal(result.code, 'pending');
  } finally {
    await service.stop();
  }
});

test('no-wait returns the id immediately and the result can be fetched later', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl, { answer: () => ({ ok: true, code: 'ok', message: '', data: { late: true } }) });
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const queued = await client.command('state.query', {}, { wait: false });
    assert.equal(queued.pending, true);
    assert.ok(queued.id.includes(':'));

    const deadline = Date.now() + 3000;
    let found = null;
    while (Date.now() < deadline && !found) {
      const page = await client.results(0);
      found = page.items.find((item) => item.id === queued.id) ?? null;
      if (!found) await sleep(25);
    }
    assert.ok(found, 'result should be readable from the results ring');
    assert.deepEqual(found.data, { late: true });
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('unknown command raises with a stable code and exitCode', async () => {
  const { service, port } = await startService();
  const client = new CliClient({ port, token: TOKEN });
  try {
    await assert.rejects(
      () => client.command('nope.such', {}, { timeoutMs: 500 }),
      (error) => {
        assert.equal(error.code, 'unknown_command');
        assert.equal(error.exitCode, 2);
        assert.ok(Array.isArray(error.suggestions));
        return true;
      },
    );
  } finally {
    await service.stop();
  }
});

test('state and instances read through the client', async () => {
  const { service, port, baseUrl } = await startService();
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', {
      instanceId: 'ed1',
      kind: 'editor',
      projectPath: 'F:/P',
      unityVersion: '2022.3.62t16',
      pid: 4242,
    });
    await post(baseUrl, '/v1/state', { instanceId: 'ed1', state: { phase: 'running', stepId: 'demo.intro.c1.s01' } });

    const detail = await client.state();
    assert.equal(detail.instanceId, 'ed1');
    assert.equal(detail.state.phase, 'running');

    const list = await client.instances();
    assert.equal(list.length, 1);
    assert.equal(list[0].unityVersion, '2022.3.62t16');
    assert.equal(list[0].connected, true);
  } finally {
    await service.stop();
  }
});
