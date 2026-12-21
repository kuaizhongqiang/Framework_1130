// Scenario runner: turn "click through it once by hand" into a repeatable assertion.
// Script format (JSON):
//   { "name": "demo", "actions": [
//       { "send": "state.query" },
//       { "send": "step.next", "payload": { "stepId": "..." }, "expectCode": "not_ready" },
//       { "wait": { "event": "step.enter", "timeoutMs": 5000 } },
//       { "assert": { "path": "state.phase", "equals": "running" } },
//       { "sleep": 200 }
//   ] }
// Record: --record out.jsonl writes every command/result/event as one JSON line.

import { appendFileSync, readFileSync, writeFileSync } from 'node:fs';
import { EXIT } from '../core/protocol.mjs';
import { printJson, printLines, warn } from '../core/output.mjs';

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function loadScript(file) {
  const text = readFileSync(file, 'utf8');
  const script = JSON.parse(text);
  const actions = script.actions ?? script.steps;
  if (!Array.isArray(actions) || actions.length === 0) throw new Error(`${file}: actions must be a non-empty array`);
  return { name: script.name ?? file, actions };
}

function pick(target, path) {
  let cursor = target;
  for (const key of String(path).split('.')) {
    if (cursor === null || cursor === undefined) return undefined;
    const match = /^([^[\]]+)((?:\[\d+\])*)$/.exec(key);
    if (!match) return undefined;
    cursor = cursor[match[1]];
    const indexes = match[2].match(/\d+/g);
    if (!indexes) continue;
    for (const index of indexes) {
      if (cursor === null || cursor === undefined) return undefined;
      cursor = cursor[Number(index)];
    }
  }
  return cursor;
}

function describe(value) {
  if (value === undefined) return '<missing>';
  try {
    return JSON.stringify(value);
  } catch {
    return String(value);
  }
}

export async function run(client, options, args) {
  const file = args[0];
  if (!file) {
    warn('scenario run requires <file.json>');
    return EXIT.usage;
  }
  let script;
  try {
    script = loadScript(file);
  } catch (error) {
    warn(String(error.message ?? error));
    return EXIT.usage;
  }

  const recorded = options.record ? [] : null;
  let eventCursor = 0;
  const failures = [];
  const runner = new ScenarioRunner(client, options, (line) => {
    if (recorded) recorded.push(line);
  });

  for (let index = 0; index < script.actions.length; index += 1) {
    const action = script.actions[index];
    const label = `#${index + 1} ${Object.keys(action)[0]}`;
    try {
      const outcome = await runner.step(action, () => eventCursor, (value) => {
        eventCursor = value;
      });
      if (!outcome.ok) {
        failures.push(`${label}: ${outcome.reason}`);
        if (!options.json) warn(`${label}: ${outcome.reason}`);
        if (options.stopOnFailure !== false) break;
      } else if (!options.json && outcome.note) {
        printLines([`ok ${label} ${outcome.note}`]);
      }
    } catch (error) {
      failures.push(`${label}: ${String(error.message ?? error)}`);
      if (!options.json) warn(`${label}: ${String(error.message ?? error)}`);
      break;
    }
  }

  if (recorded && options.record) {
    const body = recorded.map((line) => JSON.stringify(line)).join('\n') + (recorded.length > 0 ? '\n' : '');
    writeFileSync(options.record, body, 'utf8');
    if (!options.json) printLines([`recorded ${recorded.length} entries -> ${options.record}`]);
  }

  if (options.json) {
    printJson({ name: script.name, ok: failures.length === 0, failures, actions: script.actions.length });
  } else {
    printLines([failures.length === 0 ? `scenario ${script.name}: OK (${script.actions.length} actions)` : `scenario ${script.name}: FAILED (${failures.length})`]);
  }
  return failures.length === 0 ? EXIT.ok : EXIT.assertion;
}

export async function replay(client, options, args) {
  const file = args[0];
  if (!file) {
    warn('replay requires <file.jsonl>');
    return EXIT.usage;
  }
  const lines = readFileSync(file, 'utf8')
    .split('\n')
    .map((line) => line.trim())
    .filter(Boolean)
    .map((line) => JSON.parse(line));

  let cursor = 0;
  let replayed = 0;
  for (const line of lines) {
    if (line.kind === 'command') {
      const result = await client.command(line.type, line.payload ?? {}, { timeoutMs: options.timeoutMs });
      replayed += 1;
      if (!options.json && !result.ok) printLines([`replay ${line.type}: ${result.code} ${result.message}`]);
    } else if (line.kind === 'event') {
      cursor += 1;
    }
  }
  if (options.json) printJson({ file, replayed });
  else printLines([`replayed ${replayed} command(s) from ${file}`]);
  return EXIT.ok;
}

class ScenarioRunner {
  constructor(client, options, record) {
    this.client = client;
    this.options = options;
    this.record = record;
  }

  async step(action, getCursor, setCursor) {
    if (action.send) return this.#send(action);
    if (action.sleep) {
      await sleep(Number(action.sleep) || 0);
      return { ok: true };
    }
    if (action.wait) return this.#wait(action.wait, getCursor, setCursor);
    if (action.assert) return this.#assert(action.assert);
    return { ok: false, reason: `unknown action keys: ${Object.keys(action).join(',')}` };
  }

  async #send(action) {
    const result = await this.client.command(action.send, action.payload ?? {}, {
      instance: this.options.instance,
      timeoutMs: action.timeoutMs ?? this.options.timeoutMs,
    });
    this.record({ at: Date.now(), kind: 'command', type: action.send, payload: action.payload ?? {}, result });
    if (action.expectCode) {
      if (result.code !== action.expectCode) {
        return { ok: false, reason: `expected code ${action.expectCode}, got ${result.code} (${result.message})` };
      }
      return { ok: true, note: action.send + ' -> ' + result.code };
    }
    if (!result.ok) return { ok: false, reason: `${action.send} failed: ${result.code} ${result.message}` };
    this.lastData = result.data;
    return { ok: true };
  }

  async #wait(spec, getCursor, setCursor) {
    const eventType = typeof spec === 'string' ? spec : spec.event;
    const timeoutMs = typeof spec === 'string' ? 5000 : spec.timeoutMs ?? 5000;
    const deadline = Date.now() + timeoutMs;
    let cursor = getCursor();
    while (Date.now() < deadline) {
      const page = await this.client.events(cursor);
      cursor = page.cursor;
      setCursor(cursor);
      const hit = page.items.find((item) => item.type === eventType);
      if (hit) {
        this.lastData = hit.payload;
        this.record({ at: Date.now(), kind: 'event', type: hit.type, payload: hit.payload });
        return { ok: true, note: eventType };
      }
      if (!page.overflow) await sleep(100);
    }
    return { ok: false, reason: `event ${eventType} not seen within ${timeoutMs}ms` };
  }

  async #assert(spec) {
    const source = spec.source ?? 'state';
    let target = this.lastData;
    if (source === 'state') {
      const result = await this.client.command('state.query', {}, { instance: this.options.instance, timeoutMs: this.options.timeoutMs });
      if (!result.ok) return { ok: false, reason: `state.query failed: ${result.code}` };
      target = result.data;
    }
    const actual = pick(target, spec.path);
    const passed = spec.equals !== undefined ? actual === spec.equals : actual === true;
    if (!passed) {
      return { ok: false, reason: `${spec.path}: expected ${describe(spec.equals ?? true)}, got ${describe(actual)}` };
    }
    return { ok: true };
  }
}
