import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { loadConfig } from '../src/config.mjs';
import { createFakeModel } from '../src/model/fake.mjs';
import { createAssistantServer } from '../src/server.mjs';
import { startMockCli } from '../test-support/mock-cli.mjs';
import { createSession, postJson, streamFrames } from '../test-support/sse-client.mjs';

const usage = (input, output) => ({ in: input, out: output, cacheHit: 0, cacheMiss: input, estimated: true });

function scriptedModel(steps) {
  const seen = [];
  const model = createFakeModel({
    script: async function* ({ messages, tools }) {
      seen.push({ messages: structuredClone(messages), tools: tools.map((tool) => tool.function.name) });
      const chunks = steps[Math.min(seen.length - 1, steps.length - 1)];
      for (const chunk of chunks) yield chunk;
    },
  });
  model.seen = seen;
  return model;
}

const stepText = (text) => [{ type: 'delta', text }, { type: 'finish', reason: 'stop', usage: usage(5, 2) }];
const toolStep = (callId, name, args) => [
  { type: 'tool_call', callId, name, args },
  { type: 'finish', reason: 'stop', usage: usage(5, 1) },
];

async function withApp({ model, stateDir, cliState = {} }, run) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-cli-'));
  const config = loadConfig({ LOCALAPPDATA: root });
  const env = { ...process.env, FRAMEWORK_CLI_STATE_DIR: stateDir };
  delete env.FRAMEWORK_CLI_PORT;
  const app = createAssistantServer({
    config,
    sessionsDir: join(root, 'sessions'),
    model,
    env,
    port: 0,
    keepaliveMs: 0,
  });
  const { url } = await app.listen();
  try {
    return await run({ url });
  } finally {
    await app.close();
    rmSync(root, { recursive: true, force: true });
  }
}

/** Drive one chat turn, answering tool calls with `answer(frame)` when provided. */
async function chatTurn(url, model, { text = 'go', answer } = {}) {
  const sessionId = await createSession(url);
  const response = await postJson(url, '/v1/chat', { sessionId, text });
  let turnId = null;
  const answered = new Set();
  const frames = await streamFrames(response, async (frame) => {
    if (frame.event === 'turn.start') turnId = frame.data.turnId;
    if (!answer || frame.event !== 'tool.call' || answered.has(frame.data.callId) || !turnId) return;
    answered.add(frame.data.callId);
    const payload = await answer(frame, turnId);
    await postJson(url, '/v1/chat/tool-result', {
      turnId,
      callId: frame.data.callId,
      ...payload,
    });
  });
  void model;
  return { sessionId, frames };
}

const toolResults = (frames) => frames.filter((frame) => frame.event === 'tool.result').map((frame) => frame.data);

test('cli.state is a server tool: no page round-trip, real snapshot mapped to contract output', async () => {
  const cli = await startMockCli({ state: { phase: 'running', playing: true, clipId: 'c1', stepId: 'c1.s01' } });
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([toolStep('c1', 'cli.state', {}), stepText('当前在 c1.s01')]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model);
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'ok');
      assert.equal(result.value.phase, 'running');
      assert.equal(result.value.stepId, 'c1.s01');
      assert.equal(result.value.instanceId, 'inst-1');
      assert.equal(cli.commands.length, 0, 'cli.state must use GET /v1/state, not the command queue');
      const toolMessage = model.seen[1].messages.find((message) => message.role === 'tool');
      assert.match(toolMessage.content, /"phase":"running"/);
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('cli.log sends log.query through the command queue and returns entries', async () => {
  const entries = [{ seq: 1, level: 'info', tag: 'Setup', message: 'ready' }];
  const cli = await startMockCli({ logEntries: entries });
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([toolStep('c1', 'cli.log', { level: 'all' }), stepText('日志 1 条')]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model);
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'ok');
      assert.deepEqual(result.value.entries, entries);
      assert.equal(cli.commands[0].type, 'log.query');
      assert.equal(cli.commands[0].payload.level, 'all');
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('cli.command waits for page approval, then executes with the bridge whitelist', async () => {
  const cli = await startMockCli();
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([
    toolStep('c1', 'cli.command', { type: 'step.jump', payload: { process: 0, step: 1 } }),
    stepText('已跳转'),
  ]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model, { answer: () => ({ outcome: 'ok' }) });
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'ok');
      assert.equal(cli.commands.length, 1);
      assert.equal(cli.commands[0].type, 'step.jump');
      assert.deepEqual(cli.commands[0].payload, { process: 0, step: 1 });
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('denied cli.command never reaches the CLI service', async () => {
  const cli = await startMockCli();
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([
    toolStep('c1', 'cli.command', { type: 'step.next', payload: {} }),
    stepText('好的，不执行'),
  ]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model, {
        answer: () => ({ outcome: 'denied', code: 'permission_denied' }),
      });
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'denied');
      assert.equal(cli.commands.length, 0);
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('cli.command rejects non-whitelisted types even after approval', async () => {
  const cli = await startMockCli();
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([
    toolStep('c1', 'cli.command', { type: 'interact.drop', payload: { x: 0.5, y: 0.5 } }),
    stepText('不允许'),
  ]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model, { answer: () => ({ outcome: 'ok' }) });
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'error');
      assert.equal(result.code, 'assistant.tool_not_permitted');
      assert.equal(cli.commands.length, 0, 'rejected before touching the command queue');
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('no running CLI service answers not_ready instead of hanging', async () => {
  const emptyDir = mkdtempSync(join(tmpdir(), 'assistant-cli-empty-'));
  const model = scriptedModel([toolStep('c1', 'cli.state', {}), stepText('本机没有实例')]);
  try {
    await withApp({ model, stateDir: emptyDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model);
      const result = toolResults(frames)[0];
      assert.equal(result.outcome, 'error');
      assert.equal(result.code, 'not_ready');
      assert.equal(frames.at(-1).data.finishReason, 'stop');
    });
  } finally {
    rmSync(emptyDir, { recursive: true, force: true });
  }
});

test('single writer: a turn cannot drive the bridge and the CLI at once', async () => {
  const cli = await startMockCli();
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([
    toolStep('c1', 'step.jump', { process: 0, step: 1 }),
    toolStep('c2', 'cli.command', { type: 'step.jump', payload: { process: 0, step: 1 } }),
    stepText('只用一条通道'),
  ]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model, { answer: () => ({ outcome: 'ok' }) });
      const results = toolResults(frames);
      assert.equal(results[0].outcome, 'ok');
      assert.equal(results[1].outcome, 'error');
      assert.equal(results[1].code, 'permission_denied');
      assert.equal(cli.commands.length, 0, 'the CLI must not be written after the bridge wrote');
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});

test('single writer also blocks the bridge after the CLI wrote', async () => {
  const cli = await startMockCli();
  const stateDir = cli.writePortFile(mkdtempSync(join(tmpdir(), 'assistant-cli-state-')));
  const model = scriptedModel([
    toolStep('c1', 'cli.command', { type: 'process.jump', payload: { process: 1 } }),
    toolStep('c2', 'process.jump', { process: 1 }),
    stepText('只用一条通道'),
  ]);
  try {
    await withApp({ model, stateDir }, async ({ url }) => {
      const { frames } = await chatTurn(url, model, { answer: () => ({ outcome: 'ok' }) });
      const results = toolResults(frames);
      assert.equal(results[0].outcome, 'ok');
      assert.equal(results[1].code, 'permission_denied');
      assert.equal(cli.commands.length, 1);
    });
  } finally {
    await cli.close();
    rmSync(stateDir, { recursive: true, force: true });
  }
});
