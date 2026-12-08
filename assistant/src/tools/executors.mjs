// Server-side tool implementations. Only `exec: server` tools appear here; anything
// missing returns a clear `exception` instead of pretending to succeed.
import { CLI_COMMAND_WHITELIST } from '../schema/assistant.gen.mjs';

const LOG_ENTRY_LIMIT = 200;

export function createServerExecutors({ cli, knowledge }) {
  const fail = (code, message) => ({ outcome: 'error', code: code ?? 'exception', message: message ?? '' });

  return {
    async 'cli.health'() {
      const health = await cli.health();
      if (health.ok !== true) return fail(health.code ?? 'not_ready', health.message ?? 'cli health failed');
      const endpoint = cli.describe();
      return {
        outcome: 'ok',
        code: 'ok',
        value: {
          ok: true,
          port: endpoint?.port ?? null,
          pid: health.pid ?? null,
          buildId: health.buildId ?? null,
          protocol: health.protocol ?? null,
        },
      };
    },

    async 'cli.state'() {
      const state = await cli.state();
      if (state.ok !== true) return fail(state.code ?? 'not_ready', state.message ?? 'cli state failed');
      return { outcome: 'ok', code: 'ok', value: state.value };
    },

    async 'cli.log'({ args }) {
      const result = await cli.command(
        'log.query',
        { since: Number.isInteger(args.since) ? args.since : 0, level: typeof args.level === 'string' ? args.level : 'all' },
        { timeoutMs: 8000 },
      );
      if (!result.ok) return fail(result.code, result.message);
      const entries = Array.isArray(result.data?.entries) ? result.data.entries : [];
      return {
        outcome: 'ok',
        code: 'ok',
        value: { entries: entries.slice(-LOG_ENTRY_LIMIT), truncated: entries.length > LOG_ENTRY_LIMIT },
      };
    },

    async 'cli.command'({ args }) {
      const type = args.type;
      if (!CLI_COMMAND_WHITELIST.includes(type)) {
        return fail('assistant.tool_not_permitted', `command type is not whitelisted: ${String(type)}`);
      }
      const payload = args.payload && typeof args.payload === 'object' ? args.payload : {};
      const result = await cli.command(type, payload, { timeoutMs: 15000 });
      if (!result.ok) return fail(result.code, result.message);
      return {
        outcome: 'ok',
        code: result.code ?? 'ok',
        value: { ok: true, code: result.code ?? 'ok', message: result.message ?? '', data: result.data ?? null },
      };
    },

    async 'kb.list'({ args }) {
      try {
        return { outcome: 'ok', code: 'ok', value: knowledge.list({ root: args.root, prefix: args.prefix }) };
      } catch (error) {
        return fail(error?.code ?? 'exception', error?.message ?? 'kb.list failed');
      }
    },

    async 'kb.search'({ args }) {
      try {
        return { outcome: 'ok', code: 'ok', value: knowledge.search({ query: args.query, root: args.root }) };
      } catch (error) {
        return fail(error?.code ?? 'exception', error?.message ?? 'kb.search failed');
      }
    },

    async 'kb.read'({ args }) {
      try {
        return {
          outcome: 'ok',
          code: 'ok',
          value: knowledge.read({ path: args.path, offset: args.offset, limit: args.limit }),
        };
      } catch (error) {
        return fail(error?.code ?? 'exception', error?.message ?? 'kb.read failed');
      }
    },
  };
}

/** True for tools that write runtime state through one channel (bridge or CLI). */
export const RUNTIME_WRITERS = new Set(['step.next', 'step.jump', 'process.jump', 'task.start', 'cli.command']);
