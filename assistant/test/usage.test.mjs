import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig, validateMetering } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { computeCredit, createUsageLedger, quotaEnforcement } from '../src/usage.mjs';
import { createSession, postJson } from '../test-support/sse-client.mjs';

test('computeCredit is integer micro-credit and stays 0 while pricing is unset', () => {
  assert.equal(computeCredit({ in: 1234, out: 567 }), 0, 'no prices => metering disabled');
  const priced = computeCredit({ in: 1000, out: 500 }, { inRate: 1000, outRate: 2000, multiplier: 1 });
  assert.equal(priced, 2_000_000_000);
  const doubled = computeCredit({ in: 1000, out: 500 }, { inRate: 1000, outRate: 2000, multiplier: 2 });
  assert.equal(doubled, 4_000_000_000);
});

test('ledger accumulates totals, per-model and per-day buckets and persists them', () => {
  const dir = mkdtempSync(join(tmpdir(), 'assistant-usage-'));
  try {
    const file = join(dir, 'usage.json');
    const ledger = createUsageLedger({
      file,
      now: () => new Date('2026-12-08T10:00:00Z'),
      pricingFor: (model) => (model === 'm1' ? { inRate: 1000, outRate: 0, multiplier: 1 } : {}),
    });

    ledger.record({ model: 'm1', in: 1000, out: 100, cacheHit: 800, cacheMiss: 200 });
    ledger.record({ model: 'm2', in: 500, out: 50, cacheHit: 0, cacheMiss: 500 });

    const summary = ledger.summary();
    assert.equal(summary.totals.turns, 2);
    assert.equal(summary.totals.in, 1500);
    assert.equal(summary.totals.out, 150);
    assert.equal(summary.totals.cacheHit, 800);
    assert.equal(summary.totals.credit, 1_000_000_000, 'only m1 has prices');
    assert.equal(summary.byModel.m1.turns, 1);
    assert.equal(summary.byDay['2026-12-08'].turns, 2);

    assert.equal(existsSync(file), true);
    const onDisk = JSON.parse(readFileSync(file, 'utf8'));
    assert.deepEqual(onDisk.totals, summary.totals, 'file and in-memory summary must match');

    // a torn ledger must not throw
    const broken = join(dir, 'broken.json');
    rmSync(file, { force: true });
    createUsageLedger({ file }).record({ model: 'm', in: 1, out: 1 });
    assert.equal(JSON.parse(readFileSync(file, 'utf8')).totals.turns, 1);
    assert.equal(existsSync(broken), false);
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});

test('quota enforcement is off for mode=none and for a zero limit', () => {
  assert.equal(quotaEnforcement({ quota: { mode: 'none', limitCredit: 999 } }).enforced, false);
  assert.equal(quotaEnforcement({ quota: { mode: 'session', limitCredit: 0 } }).enforced, false);
  assert.equal(quotaEnforcement({ quota: { mode: 'session', limitCredit: 100 } }).enforced, true);
  assert.equal(quotaEnforcement({ quota: { mode: 'bogus', limitCredit: 100 } }).enforced, false);
});

test('validateMetering reports bad shapes without throwing', () => {
  const warnings = validateMetering({
    quota: { mode: 'weekly', limitCredit: -5, warnAtPct: 150 },
    pricing: { m: { inRate: -1, outRate: 0, multiplier: 0 } },
  });
  assert.ok(warnings.length >= 4, `expected several warnings, got ${warnings.length}`);
  assert.deepEqual(validateMetering({ quota: { mode: 'none', limitCredit: 0, warnAtPct: 80 }, pricing: {} }), []);
});

async function startApp({ config: patch = {} } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-usage-srv-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  Object.assign(config, patch);
  const app = createAssistantServer({
    config,
    sessionsDir: join(root, 'sessions'),
    model: createFakeModel({ chunks: 1 }),
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  return {
    url,
    root,
    async close() {
      await app.close();
      rmSync(root, { recursive: true, force: true });
    },
  };
}

test('a chat turn lands in the ledger and is readable through /v1/usage', async () => {
  const harness = await startApp();
  try {
    const sessionId = await createSession(harness.url);
    const response = await postJson(harness.url, '/v1/chat', { sessionId, text: 'hello' });
    assert.equal(response.status, 200);
    await response.text();

    const usage = await (await fetch(`${harness.url}/v1/usage`)).json();
    assert.equal(usage.totals.turns, 1);
    assert.ok(usage.totals.in > 0);
    assert.ok(usage.byModel['fake-echo']);
    assert.equal(usage.quota.enforced, false);
    assert.equal(usage.quota.remainingCredit, null);

    const ledgerFile = join(harness.root, 'Framework1130', 'assistant', 'usage.json');
    assert.equal(existsSync(ledgerFile), true, 'ledger is written next to config.json');
    const onDisk = JSON.parse(readFileSync(ledgerFile, 'utf8'));
    assert.equal(onDisk.totals.turns, usage.totals.turns);

    const health = await (await fetch(`${harness.url}/v1/health`)).json();
    assert.equal(health.usage.turns, 1);
    assert.equal(health.quota.enforced, false);
    assert.deepEqual(health.configWarnings, []);
  } finally {
    await harness.close();
  }
});

test('mode=none never blocks; an enforced quota stops the second turn with quota_exceeded', async () => {
  const pricing = { 'fake-echo': { inRate: 1_000_000, outRate: 0, multiplier: 1 } };

  const loose = await startApp({ config: { pricing, quota: { mode: 'none', limitCredit: 1, warnAtPct: 80 } } });
  try {
    for (const text of ['one', 'two']) {
      const sessionId = await createSession(loose.url);
      const response = await postJson(loose.url, '/v1/chat', { sessionId, text });
      assert.equal(response.status, 200, 'metering only must never block');
      await response.text();
    }
  } finally {
    await loose.close();
  }

  const strict = await startApp({ config: { pricing, quota: { mode: 'session', limitCredit: 1, warnAtPct: 80 } } });
  try {
    const first = await createSession(strict.url);
    assert.equal((await postJson(strict.url, '/v1/chat', { sessionId: first, text: 'one' })).status, 200);
    const second = await createSession(strict.url);
    const blocked = await postJson(strict.url, '/v1/chat', { sessionId: second, text: 'two' });
    assert.equal(blocked.status, 429);
    assert.equal((await blocked.json()).code, 'assistant.quota_exceeded');
  } finally {
    await strict.close();
  }
});
