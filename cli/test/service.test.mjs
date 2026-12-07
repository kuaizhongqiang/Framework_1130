import assert from 'node:assert/strict';
import test from 'node:test';
import { CliService } from '../src/core/service.mjs';
import { decodeNdjson } from '../src/core/ndjson.mjs';

const TOKEN = 'test-token';

async function startService(overrides = {}) {
  const service = new CliService({
    port: 0,
    portAuto: true,
    token: TOKEN,
    persistPortFile: false,
    quiet: true,
    ...overrides,
  });
  await service.start();
  const { baseUrl } = service.address();
  return { service, baseUrl };
}

function headers(extra = {}) {
  return { 'X-Cli-Token': TOKEN, ...extra };
}

async function postJson(baseUrl, path, body, extraHeaders) {
  const response = await fetch(baseUrl + path, {
    method: 'POST',
    headers: headers({ 'Content-Type': 'application/json', ...extraHeaders }),
    body: JSON.stringify(body),
  });
  return { status: response.status, body: await response.json() };
}

async function getJson(baseUrl, path, extraHeaders) {
  const response = await fetch(baseUrl + path, { headers: headers(extraHeaders) });
  return { status: response.status, body: await response.json() };
}

async function getPage(baseUrl, path) {
  const response = await fetch(baseUrl + path, { headers: headers() });
  return {
    status: response.status,
    cursor: Number(response.headers.get('x-cursor') ?? '0'),
    overflow: response.headers.get('x-overflow') === '1',
    items: decodeNdjson(await response.text()),
  };
}

test('health is unauthenticated and issues a clientId', async () => {
  const { service, baseUrl } = await startService();
  try {
    const response = await fetch(baseUrl + '/health');
    assert.equal(response.status, 200);
    const detail = await response.json();
    assert.equal(detail.ok, true);
    assert.equal(detail.protocol, 1);
    assert.match(detail.clientId, /[0-9a-f-]{36}/);

    const again = await fetch(baseUrl + '/health');
    const second = await again.json();
    assert.notEqual(second.clientId, detail.clientId);
  } finally {
    await service.stop();
  }
});

test('non-health endpoints require the token', async () => {
  const { service, baseUrl } = await startService();
  try {
    const response = await fetch(baseUrl + '/v1/stat');
    assert.equal(response.status, 401);
    const detail = await response.json();
    assert.equal(detail.code, 'permission_denied');

    const ok = await getJson(baseUrl, '/v1/stat');
    assert.equal(ok.status, 200);
  } finally {
    await service.stop();
  }
});

test('unknown command is rejected with suggestions, not queued', async () => {
  const { service, baseUrl } = await startService();
  try {
    const { status, body } = await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:1', type: 'step.unknown', payload: {} });
    assert.equal(status, 400);
    assert.equal(body.code, 'unknown_command');
    assert.ok(body.suggestions.includes('step.next'));
    assert.equal(service.stats.queued, 0);
  } finally {
    await service.stop();
  }
});

test('bad envelope values are rejected', async () => {
  const { service, baseUrl } = await startService();
  try {
    const wrongVersion = await postJson(baseUrl, '/v1/command', { v: 2, id: 'c1:1', type: 'state.query', payload: {} });
    assert.equal(wrongVersion.status, 400);
    assert.equal(wrongVersion.body.code, 'bad_param');

    const noType = await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:2', payload: {} });
    assert.equal(noType.status, 400);
    assert.equal(noType.body.code, 'missing_param');

    const arrayPayload = await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:3', type: 'state.query', payload: [] });
    assert.equal(arrayPayload.status, 400);
    assert.equal(arrayPayload.body.code, 'bad_param');

    const before = service.stats.malformed;
    const malformed = await fetch(baseUrl + '/v1/command', {
      method: 'POST',
      headers: headers({ 'Content-Type': 'application/json' }),
      body: '{"v":1,"type"',
    });
    assert.equal(malformed.status, 400);
    assert.equal(service.stats.malformed, before + 1);
  } finally {
    await service.stop();
  }
});

test('duplicate id is idempotent within the window', async () => {
  const { service, baseUrl } = await startService();
  try {
    const first = await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:9', type: 'state.query', payload: {} });
    const second = await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:9', type: 'state.query', payload: {} });
    assert.equal(first.status, 200);
    assert.equal(second.body.duplicated, true);
    assert.equal(second.body.seq, first.body.seq);
    assert.equal(service.stats.queued, 1);
  } finally {
    await service.stop();
  }
});

test('commands are consumed once per instance cursor', async () => {
  const { service, baseUrl } = await startService();
  try {
    await postJson(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P', unityVersion: '2022.3' });
    await postJson(baseUrl, '/v1/command', { v: 1, id: 'c1:1', type: 'state.query', payload: {} });

    const first = await getPage(baseUrl, '/v1/commands?since=0&instance=ed1');
    assert.equal(first.status, 200);
    assert.equal(first.items.length, 1);
    assert.equal(first.items[0].type, 'state.query');
    assert.equal(first.cursor, 1);

    const second = await getPage(baseUrl, '/v1/commands?since=0&instance=ed1');
    assert.equal(second.items.length, 0, 'the same instance must not receive the command twice');
  } finally {
    await service.stop();
  }
});

test('state round-trip emits a change event only when the snapshot changes', async () => {
  const { service, baseUrl } = await startService();
  try {
    await postJson(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    await postJson(baseUrl, '/v1/state', { instanceId: 'ed1', state: { phase: 'idle', playing: false } });
    await postJson(baseUrl, '/v1/state', { instanceId: 'ed1', state: { phase: 'idle', playing: false } });
    await postJson(baseUrl, '/v1/state', { instanceId: 'ed1', state: { phase: 'running', stepId: 'demo.intro.c1.s01' } });

    const events = await getPage(baseUrl, '/v1/events?since=0');
    const snapshots = events.items.filter((item) => item.type === 'state.snapshot');
    assert.equal(snapshots.length, 2);
    assert.equal(snapshots[1].payload.phase, 'running');

    const state = await getJson(baseUrl, '/v1/state?instance=ed1');
    assert.equal(state.status, 200);
    assert.equal(state.body.state.stepId, 'demo.intro.c1.s01');
  } finally {
    await service.stop();
  }
});

test('a second editor for the same project is rejected', async () => {
  const { service, baseUrl } = await startService();
  try {
    const first = await postJson(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    assert.equal(first.status, 200);
    const second = await postJson(baseUrl, '/v1/instance', { instanceId: 'ed2', kind: 'editor', projectPath: 'F:/P' });
    assert.equal(second.status, 409);
    assert.equal(second.body.code, 'duplicate_editor');

    const standalone = await postJson(baseUrl, '/v1/instance', { instanceId: 'st1', kind: 'standalone', projectPath: 'F:/P' });
    assert.equal(standalone.status, 200);
  } finally {
    await service.stop();
  }
});

test('results page carries a cursor and independent readers do not consume', async () => {
  const { service, baseUrl } = await startService();
  try {
    await postJson(baseUrl, '/v1/result', { id: 'c1:1', ok: true, code: 'ok', message: '' });
    await postJson(baseUrl, '/v1/result', { id: 'c1:2', ok: false, code: 'not_ready', message: 'x' });

    const pageA = await getPage(baseUrl, '/v1/results?since=0');
    const pageB = await getPage(baseUrl, '/v1/results?since=0');
    assert.equal(pageA.items.length, 2);
    assert.equal(pageB.items.length, 2, 'results are not consumed by a reader');
    assert.equal(pageA.cursor, 2);

    const after = await getPage(baseUrl, '/v1/results?since=2');
    assert.equal(after.items.length, 0);
  } finally {
    await service.stop();
  }
});

test('a stale instance is not answered as if it were alive', async () => {
  const { service, baseUrl } = await startService();
  try {
    await postJson(baseUrl, '/v1/instance', { instanceId: 'ed1', kind: 'editor', projectPath: 'F:/P' });
    await postJson(baseUrl, '/v1/state', { instanceId: 'ed1', state: { phase: 'running', playing: true } });

    const live = await getJson(baseUrl, '/v1/state?instance=ed1');
    assert.equal(live.status, 200);
    assert.equal(live.body.state.playing, true);

    // Simulate Play stopping: no heartbeat for longer than the stale window.
    service.instances.get('ed1').lastHeartbeatMs = Date.now() - 120000;
    const stale = await getJson(baseUrl, '/v1/state?instance=ed1');
    assert.equal(stale.status, 404);
    assert.equal(stale.body.code, 'not_ready');
    assert.match(stale.body.message, /heartbeat is 1\d\ds old/);
  } finally {
    await service.stop();
  }
});

test('response with a bad origin is refused', async () => {
  const { service, baseUrl } = await startService();
  try {
    const response = await fetch(baseUrl + '/v1/stat', {
      headers: headers({ Origin: 'http://evil.example' }),
    });
    assert.equal(response.status, 403);
  } finally {
    await service.stop();
  }
});
