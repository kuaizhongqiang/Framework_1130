import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { CliClient } from '../src/core/client.mjs';
import { CliService } from '../src/core/service.mjs';
import { decodeNdjson } from '../src/core/ndjson.mjs';
import { run, replay } from '../src/commands/scenario.mjs';
import { EXIT } from '../src/core/protocol.mjs';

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

/** Fake Unity: answers state.query, answers step.next with not_ready and emits step.enter. */
function startFakeUnity(baseUrl) {
  const state = { running: true, cursor: 0, stepId: 'demo.intro.c1.s01' };
  const loop = async () => {
    while (state.running) {
      try {
        const response = await fetch(`${baseUrl}/v1/commands?since=${state.cursor}&instance=ed1`, {
          headers: { 'X-Cli-Token': TOKEN },
        });
        state.cursor = Number(response.headers.get('x-cursor') ?? state.cursor);
        for (const command of decodeNdjson(await response.text())) {
          if (command.type === 'state.query') {
            await post(baseUrl, '/v1/result', {
              id: command.id,
              ok: true,
              code: 'ok',
              message: '',
              data: { phase: 'running', playing: true, stepId: state.stepId },
            });
          } else if (command.type === 'step.next') {
            await post(baseUrl, '/v1/result', { id: command.id, ok: false, code: 'not_ready', message: 'step machine is not wired yet' });
            await post(baseUrl, '/v1/event', {
              v: 1,
              type: 'step.enter',
              payload: { stepId: state.stepId },
            });
          }
        }
      } catch {
        // shutting down
      }
      await sleep(20);
    }
  };
  loop();
  return state;
}

function writeScript(actions) {
  const dir = mkdtempSync(join(tmpdir(), 'cli-scenario-'));
  const file = join(dir, 'demo.json');
  writeFileSync(file, JSON.stringify({ name: 'demo', actions }, null, 2), 'utf8');
  return { dir, file };
}

test('scenario runs send / assert / wait and exits 0', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl);
  const client = new CliClient({ port, token: TOKEN });
  const options = { json: true, instance: '', timeoutMs: 3000 };
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const { file } = writeScript([
      { send: 'state.query' },
      { assert: { path: 'phase', equals: 'running' } },
      { send: 'step.next', expectCode: 'not_ready' },
      { wait: { event: 'step.enter', timeoutMs: 3000 } },
      { assert: { path: 'stepId', equals: 'demo.intro.c1.s01' } },
    ]);
    const code = await run(client, options, [file]);
    assert.equal(code, EXIT.ok);
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('a failed assertion exits 5 and reports expected vs actual', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl);
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const { file } = writeScript([{ send: 'state.query' }, { assert: { path: 'phase', equals: 'idle' } }]);
    const code = await run(client, { json: true, instance: '', timeoutMs: 3000 }, [file]);
    assert.equal(code, EXIT.assertion);
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('record writes jsonl and replay re-sends the recorded commands', async () => {
  const { service, port, baseUrl } = await startService();
  const agent = startFakeUnity(baseUrl);
  const client = new CliClient({ port, token: TOKEN });
  const { dir, file } = writeScript([{ send: 'state.query' }, { assert: { path: 'phase', equals: 'running' } }]);
  const recordFile = join(dir, 'run.jsonl');
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const code = await run(client, { json: true, instance: '', timeoutMs: 3000, record: recordFile }, [file]);
    assert.equal(code, EXIT.ok);

    const lines = readFileSync(recordFile, 'utf8').split('\n').filter(Boolean).map((line) => JSON.parse(line));
    assert.ok(lines.length >= 1);
    assert.equal(lines[0].kind, 'command');
    assert.equal(lines[0].type, 'state.query');

    const replayCode = await replay(client, { json: true, timeoutMs: 3000 }, [recordFile]);
    assert.equal(replayCode, EXIT.ok);
  } finally {
    agent.running = false;
    await service.stop();
  }
});

test('scenario with a bad file exits 2', async () => {
  const { service, port } = await startService();
  const client = new CliClient({ port, token: TOKEN });
  try {
    const code = await run(client, { json: true, instance: '' }, ['F:/does/not/exist.json']);
    assert.equal(code, EXIT.usage);
  } finally {
    await service.stop();
  }
});

test('assert paths support array indexes and nested circuit3d snapshot fields', async () => {
  const { service, port, baseUrl } = await startService();
  const state = { running: true, cursor: 0 };
  const loop = async () => {
    while (state.running) {
      try {
        const response = await fetch(`${baseUrl}/v1/commands?since=${state.cursor}&instance=ed1`, {
          headers: { 'X-Cli-Token': TOKEN },
        });
        state.cursor = Number(response.headers.get('x-cursor') ?? state.cursor);
        for (const command of decodeNdjson(await response.text())) {
          if (command.type === 'state.query') {
            await post(baseUrl, '/v1/result', {
              id: command.id,
              ok: true,
              code: 'ok',
              message: '',
              data: {
                phase: 'idle',
                playing: true,
                circuit3d: {
                  elements: [
                    { id: 1, stateText: 'Open' },
                    { id: 11, stateText: 'Running' },
                  ],
                  wires: [{ id: 100000 }, { id: 100001 }],
                },
              },
            });
          } else if (command.type === 'circuit3d.operate') {
            await post(baseUrl, '/v1/result', { id: command.id, ok: true, code: 'ok', message: '' });
          }
        }
      } catch {
        // shutting down
      }
      await sleep(20);
    }
  };
  loop();
  const client = new CliClient({ port, token: TOKEN });
  try {
    await post(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    const okScript = writeScript([
      { assert: { path: 'circuit3d.wires.length', equals: 2, source: 'state' } },
      { assert: { path: 'circuit3d.elements[1].stateText', equals: 'Running', source: 'state' } },
      { send: 'circuit3d.operate', payload: { id: 1, opKind: 'SwitchClose' }, expectCode: 'ok', timeoutMs: 3000 },
    ]);
    assert.equal(await run(client, { json: true, instance: '', timeoutMs: 3000 }, [okScript.file]), EXIT.ok);

    const badScript = writeScript([{ assert: { path: 'circuit3d.elements[1].stateText', equals: 'Stopped', source: 'state' } }]);
    assert.equal(await run(client, { json: true, instance: '', timeoutMs: 3000 }, [badScript.file]), EXIT.assertion);
  } finally {
    state.running = false;
    await service.stop();
  }
});
