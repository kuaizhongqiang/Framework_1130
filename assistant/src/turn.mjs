// Turn orchestration: one user prompt -> SSE events -> append-only session log.
// P1 handles text only. Tool calls are recognised but rejected with tool_unknown
// until P3 wires the registry and the client round-trip (design/assistant.md §5).
import { randomUUID } from 'node:crypto';

const DEFAULT_LIMITS = { turnTimeoutMs: 90000, maxTurns: 40 };

export function createTurnRunner({ sessions, model, limits = DEFAULT_LIMITS }) {
  const active = new Map();

  function abortTurn(turnId) {
    const controller = active.get(turnId);
    if (!controller) return false;
    controller.abort(new Error('cancelled by client'));
    return true;
  }

  async function runTurn({ sessionId, text, view, writer, onTurnStart }) {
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
    const controller = new AbortController();
    active.set(turnId, controller);
    onTurnStart?.(turnId);
    const timeout = setTimeout(() => controller.abort(new Error('turn timeout')), limits.turnTimeoutMs);
    timeout.unref?.();

    sessions.append(sessionId, {
      type: 'user',
      text,
      ...(view ? { view: typeof view === 'string' ? view : view?.id } : {}),
    });

    writer.write('turn.start', { turnId, sessionId, model: model.id });

    let output = '';
    let finishReason = 'stop';
    let usage = null;

    try {
      const messages = sessions.history(sessionId);
      for await (const chunk of model.stream({ messages, system: null, tools: [], signal: controller.signal })) {
        if (controller.signal.aborted) break;

        if (chunk.type === 'delta') {
          output += chunk.text;
          writer.write('message.delta', { text: chunk.text });
          continue;
        }

        if (chunk.type === 'tool_call') {
          writer.write('tool.call', {
            callId: chunk.callId ?? `c-${randomUUID().slice(0, 8)}`,
            name: chunk.name,
            args: chunk.args ?? {},
            exec: 'server',
            policy: 'auto',
          });
          writer.write('tool.result', {
            callId: chunk.callId ?? 'unknown',
            outcome: 'error',
            code: 'assistant.tool_unknown',
          });
          finishReason = 'tool-error';
          break;
        }

        if (chunk.type === 'finish') {
          finishReason = chunk.reason ?? 'stop';
          usage = chunk.usage ?? null;
          break;
        }
      }

      if (controller.signal.aborted) {
        finishReason = 'cancelled';
        writer.write('error', { code: 'assistant.cancelled', message: 'turn cancelled' });
      }
    } catch (error) {
      const cancelled = controller.signal.aborted;
      const declared = typeof error?.code === 'string' && error.code.startsWith('assistant.') ? error.code : null;
      const code = cancelled ? 'assistant.cancelled' : declared ?? 'assistant.upstream_error';
      const retry = error?.retryAfterMs ? ` (retryAfterMs=${error.retryAfterMs})` : '';
      finishReason = cancelled ? 'cancelled' : 'error';
      writer.write('error', { code, message: `${String(error?.message ?? error).slice(0, 180)}${retry}` });
    } finally {
      clearTimeout(timeout);
      active.delete(turnId);
    }

    if (output.length > 0) {
      sessions.append(sessionId, { type: 'assistant', text: output, turnId, finishReason });
    }

    if (usage) {
      sessions.append(sessionId, { type: 'usage', turnId, model: model.id, ...usage });
      writer.write('usage', { ...usage, model: model.id });
    }

    writer.write('message.done', {
      finishReason,
      usage: usage ? { in: usage.in, out: usage.out } : { in: 0, out: 0 },
      sources: [],
    });
    writer.end();
    return { turnId, finishReason, text: output };
  }

  return { runTurn, abortTurn, activeTurns: () => active.size };
}
