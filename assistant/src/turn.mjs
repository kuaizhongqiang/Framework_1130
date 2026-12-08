// Turn orchestration: one user prompt -> (model -> tool -> model)* -> SSE events, with every
// step appended to the session log. Tool calls execute either on the page (`exec: client`,
// result submitted back) or on the server (`exec: server`); the model-visible tool set is a
// fixed union minus configuration-gated tools (design/assistant.md I3 + §5).
import { randomUUID } from 'node:crypto';
import { activeModel } from './config.mjs';
import { contextMessage } from './context.mjs';
import { systemMessage } from './prompt.mjs';
import { cachePolicyVersion, visibleTools } from './request.mjs';
import { TOOLS_BY_NAME } from './schema/assistant.gen.mjs';
import { contextBudget, estimateTokens } from './tokens.mjs';
import { RUNTIME_WRITERS } from './tools/executors.mjs';

const DEFAULT_LIMITS = { turnTimeoutMs: 90000, toolTimeoutMs: 10000, maxSteps: 8, maxTurns: 40 };
const TOOL_OUTCOMES = new Set(['ok', 'denied', 'cancelled', 'error']);

export { visibleTools };

/**
 * Screenshots travel as base64 in the tool result, are used for the current turn only and
 * are never written to the session log (design §8: no disk retention).
 */
function takeImage(value) {
  if (!value || typeof value !== 'object') return { image: null, stored: value };
  const record = { ...value };
  const image = typeof record.imageDataUrl === 'string' ? record.imageDataUrl : null;
  if (image) delete record.imageDataUrl;
  return { image, stored: record };
}

export function createTurnRunner({
  sessions,
  model,
  config,
  executors = {},
  limits = DEFAULT_LIMITS,
  supportsImage = false,
  onUsage: usageSink,
}) {
  const active = new Map();
  // Late receipts whose turn already ended, `turnId:callId` -> { name, timer } (#53).
  const orphanLate = new Map();

  async function runServerTool(call, args) {
    const execute = executors[call.name];
    if (typeof execute !== 'function') {
      return { outcome: 'error', code: 'exception', message: `no server implementation for ${call.name}` };
    }
    try {
      const result = await execute({ args, callId: call.callId });
      return {
        outcome: result?.outcome ?? 'ok',
        code: result?.code ?? 'ok',
        ...(result?.value === undefined ? {} : { value: result.value }),
        ...(result?.message ? { message: result.message } : {}),
      };
    } catch (error) {
      return {
        outcome: 'error',
        code: typeof error?.code === 'string' ? error.code : 'exception',
        message: String(error?.message ?? error).slice(0, 180),
      };
    }
  }

  function abortTurn(turnId) {
    const turn = active.get(turnId);
    if (!turn) return false;
    turn.controller.abort(new Error('cancelled by client'));
    return true;
  }

  /** Called by the HTTP layer when the page submits a client tool result. */
  function submitToolResult(turnId, callId, payload) {
    const turn = active.get(turnId);
    if (!turn) {
      // The turn already ended; a receipt inside the grace window is still auditable.
      const lateOnly = orphanLate.get(`${turnId}:${callId}`);
      if (!lateOnly) return { accepted: false, late: false };
      clearTimeout(lateOnly.timer);
      orphanLate.delete(`${turnId}:${callId}`);
      sessions.append(lateOnly.sessionId, {
        type: 'tool.late',
        callId,
        name: lateOnly.name,
        turnId,
        ...normalizeOutcome(payload),
      });
      return { accepted: true, late: true };
    }
    const waiter = turn.pending.get(callId);
    if (waiter) {
      waiter.resolve(normalizeOutcome(payload));
      return { accepted: true, late: false };
    }

    // Late answer inside the grace window: the turn already moved on, but the audit trail
    // must record what really happened (issue #53).
    const late = turn.late.get(callId) ?? orphanLate.get(`${turnId}:${callId}`);
    if (!late) return { accepted: false, late: false };
    clearTimeout(late.timer);
    turn.late.delete(callId);
    orphanLate.delete(`${turnId}:${callId}`);
    sessions.append(turn.sessionId, {
      type: 'tool.late',
      callId,
      name: late.name,
      turnId,
      ...normalizeOutcome(payload),
    });
    return { accepted: true, late: true };
  }

  function normalizeOutcome(payload) {
    const outcome = TOOL_OUTCOMES.has(payload?.outcome) ? payload.outcome : 'error';
    return {
      outcome,
      code: typeof payload?.code === 'string' ? payload.code : outcome === 'ok' ? 'ok' : 'exception',
      ...(payload?.value === undefined ? {} : { value: payload.value }),
    };
  }

  function waitForToolResult(turn, callId, timeoutMs, { name = null, graceMs = 0 } = {}) {
    return new Promise((resolve) => {
      const settle = (value) => {
        clearTimeout(timer);
        turn.pending.delete(callId);
        if (value.code === 'timeout' && name && graceMs > 0) {
          // Keep the door open: a slow bridge may still answer after the UI gave up.
          const lateTimer = setTimeout(() => {
            turn.late.delete(callId);
            orphanLate.delete(`${turn.turnId}:${callId}`);
          }, graceMs);
          lateTimer.unref?.();
          turn.late.set(callId, { name, timer: lateTimer, sessionId: turn.sessionId });
        }
        resolve(value);
      };
      const timer = setTimeout(() => settle({ outcome: 'error', code: 'timeout' }), Math.max(1, timeoutMs));
      timer.unref?.();
      turn.pending.set(callId, { resolve: settle });
      turn.controller.signal.addEventListener(
        'abort',
        () => settle({ outcome: 'error', code: 'assistant.cancelled' }),
        { once: true },
      );
    });
  }

  async function runTurn({ sessionId, text, view, bridge = false, writer, onTurnStart }) {
    if (!sessions.exists(sessionId)) {
      writer.write('error', { code: 'bad_param', message: 'unknown sessionId' });
      writer.end();
      return { finishReason: 'error' };
    }
    if (typeof text !== 'string' || !text.trim()) {
      writer.write('error', { code: 'bad_param', message: 'empty text' });
      writer.end();
      return { finishReason: 'error' };
    }

    const turnId = `t-${randomUUID().slice(0, 8)}`;
    const turn = {
      controller: new AbortController(),
      pending: new Map(),
      // Answers that arrive after the tool budget elapsed but inside `toolResultGraceMs`.
      late: new Map(),
      // Runtime writers that timed out with an unknown result (blocks further writes).
      unknown: new Set(),
      sessionId,
      turnId,
      writer: undefined,
      images: [],
    };
    active.set(turnId, turn);
    onTurnStart?.(turnId);

    const timeout = setTimeout(() => turn.controller.abort(new Error('turn timeout')), limits.turnTimeoutMs);
    timeout.unref?.();

    // Persist the context line first: the next request must be able to replay this turn as
    // an exact prefix (I2/I5). Appending (never editing) keeps the earlier prefix intact.
    sessions.append(sessionId, { type: 'context', text: contextMessage({ view, bridge }) });
    sessions.append(sessionId, {
      type: 'user',
      text,
      ...(view ? { view: typeof view === 'string' ? view : view?.id } : {}),
    });

    writer.write('turn.start', { turnId, sessionId, model: model.id });

    const tools = visibleTools(config);
    const signal = turn.controller.signal;
    let output = '';
    let lastHadTool = false;
    let windowShifted = false;
    let finishReason = 'stop';
    const usageEvents = [];
    const sources = [];
    const seenSources = new Set();
    let steps = 0;

    try {
      while (!signal.aborted) {
        steps += 1;
        if (steps > limits.maxSteps) {
          // Step budget is not a context window: use its own code (issue #44).
          finishReason = 'tool-error';
          writer.write('error', { code: 'assistant.step_limit', message: `max steps (${limits.maxSteps}) exceeded` });
          break;
        }

        // In-memory images for this turn only; they never enter the append-only log.
        const images = turn.images.map((url) => ({
          role: 'user',
          content: [
            { type: 'text', text: '[screenshot] 用户刚授权的画面截图' },
            { type: 'image_url', image_url: { url } },
          ],
        }));
        // Stable prefix: system prompt first, then the append-only history, then this turn's images.
        const window = sessions.window(sessionId);
        if (window.shifted) windowShifted = true;
        const messages = [systemMessage(), ...window.messages, ...images];

        // Preflight: refuse to send a request the provider will reject with a raw 400.
        const tokenBudget = contextBudget(activeModel(config)?.model ?? null);
        const estimated = estimateTokens(messages);
        if (estimated > tokenBudget) {
          finishReason = 'error';
          writer.write('error', {
            code: 'assistant.context_overflow',
            message: `context ~${estimated} tokens exceeds budget ${tokenBudget}; start a new session`,
          });
          break;
        }

        let call = null;
        let stepText = '';
        let stepReasoning = '';

        for await (const chunk of model.stream({ messages, tools, system: null, signal })) {
          if (signal.aborted) break;
          if (chunk.type === 'delta') {
            // `stepText` is this step only; `output` is overwritten per step so the final
            // assistant event cannot repeat text already stored with tool_calls (issue #40).
            stepText += chunk.text;
            writer.write('message.delta', { text: chunk.text });
            continue;
          }
          if (chunk.type === 'reasoning') {
            // Never streamed to the page; replayed to the provider with the tool_calls message.
            stepReasoning += chunk.text;
            continue;
          }
          if (chunk.type === 'tool_call') {
            call = chunk;
            continue;
          }
          if (chunk.type === 'finish') {
            if (chunk.usage) {
              // One usage event per model request (multi-step turns issue several).
              usageEvents.push(chunk.usage);
              sessions.append(sessionId, { type: 'usage', turnId, model: model.id, ...chunk.usage });
              writer.write('usage', { ...chunk.usage, model: model.id });
              usageSink?.({ ...chunk.usage, model: model.id });
            }
            if (chunk.reason) finishReason = chunk.reason;
          }
        }

        output = stepText;
        lastHadTool = Boolean(call);
        if (signal.aborted || !call) break;

        const callId = call.callId ?? `c-${randomUUID().slice(0, 8)}`;
        const args = call.args ?? {};
        const meta = TOOLS_BY_NAME[call.name];
        sessions.append(sessionId, {
          type: 'assistant',
          text: stepText,
          toolCalls: [{ callId, name: call.name, args }],
          ...(stepReasoning ? { reasoning: stepReasoning } : {}),
          turnId,
        });

        if (!meta) {
          writer.write('tool.call', { callId, name: call.name, args, exec: 'server', policy: 'auto' });
          writer.write('tool.result', { callId, outcome: 'error', code: 'assistant.tool_unknown' });
          sessions.append(sessionId, { type: 'tool', callId, name: call.name, outcome: 'error', code: 'assistant.tool_unknown' });
          finishReason = 'tool-error';
          break;
        }

        const gatedOff = meta.gatedBy === 'vision.enabled' && !config?.vision?.enabled;
        // A model that cannot read images must not trigger a capture at all (issue #46):
        // the page must never execute the tool, so declare the call `server` and deny it here.
        const imageUnsupported = call.name === 'ui.screenshot' && !supportsImage;
        // A previous timeout whose result is unknown may already have mutated the runtime;
        // refuse further writes until the model reads state (issue #53).
        const unknownWriteBlocked = RUNTIME_WRITERS.has(call.name) && turn.unknown.size > 0;
        const earlyDenied = gatedOff
          ? 'assistant.tool_not_permitted'
          : imageUnsupported
            ? 'assistant.image_unsupported'
            : unknownWriteBlocked
              ? 'permission_denied'
              : null;

        writer.write('tool.call', {
          callId,
          name: call.name,
          args,
          exec: earlyDenied ? 'server' : meta.exec,
          policy: earlyDenied ? 'auto' : meta.policy,
        });

        if (earlyDenied) {
          const denied = {
            outcome: 'error',
            code: earlyDenied,
            ...(unknownWriteBlocked
              ? { message: `previous ${[...turn.unknown].join(',')} timed out with an unknown result; read state before writing again` }
              : {}),
          };
          writer.write('tool.result', { callId, ...denied });
          sessions.append(sessionId, { type: 'tool', callId, name: call.name, ...denied });
          continue;
        }

        // Single writer per turn: the bridge and the CLI must never drive the same runtime twice.
        const channel = meta.exec === 'client' ? 'client' : 'cli';
        if (RUNTIME_WRITERS.has(call.name) && turn.writer !== undefined && turn.writer !== channel) {
          const blocked = {
            outcome: 'error',
            code: 'permission_denied',
            message: `runtime writer already used "${turn.writer}" in this turn`,
          };
          writer.write('tool.result', { callId, outcome: blocked.outcome, code: blocked.code });
          sessions.append(sessionId, { type: 'tool', callId, name: call.name, ...blocked });
          continue;
        }
        if (RUNTIME_WRITERS.has(call.name)) turn.writer = channel;

        // `limits.toolTimeoutMs` is a ceiling: a tool may ask for less, never for more.
        const budget = Math.min(meta.timeoutMs ?? limits.toolTimeoutMs, limits.toolTimeoutMs);

        const graceMs = Number(limits.toolResultGraceMs) > 0 ? Number(limits.toolResultGraceMs) : 0;
        const waitOptions = { name: call.name, graceMs: RUNTIME_WRITERS.has(call.name) ? graceMs : 0 };

        let result;
        if (meta.exec === 'client') {
          result = await waitForToolResult(turn, callId, budget, waitOptions);
        } else if (meta.policy === 'ask') {
          // Server tools with policy "ask" still need a human: the page approves, we execute.
          const approval = await waitForToolResult(turn, callId, budget, waitOptions);
          result = approval.outcome === 'ok' ? await runServerTool(call, args) : approval;
        } else {
          result = await runServerTool(call, args);
        }

        if (RUNTIME_WRITERS.has(call.name) && result.code === 'timeout') {
          // Result unknown: the command may have landed, so block further runtime writes.
          turn.unknown.add(call.name);
        }

        const { image, stored } = takeImage(result.value);
        if (image) {
          if (supportsImage) turn.images.push(image);
          // Metadata only: the base64 never reaches the page or the log (issue #41).
          writer.write('image.taken', {
            callId,
            mimeType: typeof stored?.mimeType === 'string' ? stored.mimeType : 'image/jpeg',
            bytes: stored?.bytes ?? 0,
            width: stored?.width ?? 0,
            height: stored?.height ?? 0,
          });
        }
        if (result.outcome === 'ok' && stored && typeof stored === 'object') {
          const hits = Array.isArray(stored.hits) ? stored.hits : [];
          for (const hit of hits) {
            if (!hit || typeof hit.path !== 'string') continue;
            const line = Number.isFinite(hit.line) ? hit.line : 0;
            const key = `${hit.root ?? ''}:${hit.path}:${line}`;
            if (seenSources.has(key)) continue;
            seenSources.add(key);
            sources.push({ root: hit.root ?? '', path: hit.path, line });
            if (sources.length >= 10) break;
          }
        }
        writer.write('tool.result', { callId, ...result, ...(stored === undefined ? {} : { value: stored }) });
        sessions.append(sessionId, {
          type: 'tool',
          callId,
          name: call.name,
          outcome: result.outcome,
          code: result.code,
          ...(stored === undefined ? {} : { value: stored }),
        });
      }

      if (signal.aborted) {
        finishReason = 'cancelled';
        writer.write('error', { code: 'assistant.cancelled', message: 'turn cancelled' });
      }
    } catch (error) {
      const cancelled = signal.aborted;
      const declared = typeof error?.code === 'string' && error.code.startsWith('assistant.') ? error.code : null;
      const code = cancelled ? 'assistant.cancelled' : declared ?? 'assistant.upstream_error';
      const retry = error?.retryAfterMs ? ` (retryAfterMs=${error.retryAfterMs})` : '';
      finishReason = cancelled ? 'cancelled' : 'error';
      writer.write('error', { code, message: `${String(error?.message ?? error).slice(0, 180)}${retry}` });
    } finally {
      clearTimeout(timeout);
      active.delete(turnId);
      // The turn is over, but late receipts inside the grace window are still useful.
      for (const [callId, info] of turn.late) orphanLate.set(`${turnId}:${callId}`, info);
      turn.late.clear();
    }

    // Only the last step's text, and only when that step produced no tool call: tool steps
    // already stored their text with tool_calls (issue #40).
    if (output.length > 0 && !lastHadTool) {
      sessions.append(sessionId, { type: 'assistant', text: output, turnId, finishReason });
    }
    // One shape for both `usage` events and the turn total (issue #60): four counters plus
    // `estimated` (true when any contributing request had to estimate).
    const totals = usageEvents.reduce(
      (sum, entry) => ({
        in: sum.in + (entry.in ?? 0),
        out: sum.out + (entry.out ?? 0),
        cacheHit: sum.cacheHit + (entry.cacheHit ?? 0),
        cacheMiss: sum.cacheMiss + (entry.cacheMiss ?? 0),
        estimated: sum.estimated || entry.estimated === true,
      }),
      { in: 0, out: 0, cacheHit: 0, cacheMiss: 0, estimated: false },
    );

    writer.write('message.done', {
      finishReason,
      usage: totals,
      sources,
      cachePolicyVersion: cachePolicyVersion(config),
      ...(windowShifted ? { windowShifted: true } : {}),
    });
    writer.end();
    return { turnId, finishReason, text: output };
  }

  return { runTurn, abortTurn, submitToolResult, activeTurns: () => active.size };
}
