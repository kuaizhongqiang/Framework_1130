// Control commands: send / step / task. All go through the same envelope.

import { EXIT, exitCodeForErrorCode } from '../core/protocol.mjs';
import { printJson, printLines, warn } from '../core/output.mjs';

function report(result, options) {
  if (options.json) {
    printJson(result);
  } else if (result.ok) {
    printLines([result.data === undefined ? 'ok' : JSON.stringify(result.data)]);
  } else {
    warn(`${result.code}: ${result.message}`);
  }
  if (result.ok) return EXIT.ok;
  // A rejected command must never look successful to a shell or CI runner.
  return exitCodeForErrorCode(result.code);
}

export async function send(client, options, args) {
  const type = args[0];
  if (!type) {
    warn('send requires <type> [json]');
    return EXIT.usage;
  }
  let payload = {};
  if (args[1]) {
    try {
      payload = JSON.parse(args[1]);
    } catch {
      warn('payload is not valid json');
      return EXIT.usage;
    }
  }
  const result = await client.command(type, payload, {
    instance: options.instance,
    wait: options.wait,
    timeoutMs: options.timeoutMs,
  });
  return report(result, options);
}

export async function step(client, options, args) {
  const action = args[0] ?? 'next';
  if (action === 'next') {
    const stepId = args[1];
    const payload = stepId ? { stepId } : {};
    return report(
      await client.command('step.next', payload, { instance: options.instance, wait: options.wait, timeoutMs: options.timeoutMs }),
      options,
    );
  }
  if (action === 'jump') {
    // step jump 曾是「发 step.next + stepId」的坏实现：步骤机要求 stepId 必须等于当前步，
    // 结果一跳就被 step_mismatch 拒。现在走契约里的 step.jump，payload 是 0 基双下标。
    const coordinates = parseCoordinates(args.slice(1));
    if (!coordinates) {
      warn('step jump requires <process> <step> (0-based) or pNN.sMM (e.g. p02.s03)');
      return EXIT.usage;
    }
    return report(
      await client.command('step.jump', coordinates, {
        instance: options.instance,
        wait: options.wait,
        timeoutMs: options.timeoutMs,
      }),
      options,
    );
  }
  warn(`unknown step action ${action} (next|jump)`);
  return EXIT.usage;
}

export async function processJump(client, options, args) {
  const raw = args[0];
  const processIndex = parseProcessIndex(raw);
  if (processIndex === null) {
    warn('process jump requires <process> (0-based) or pNN (e.g. p02)');
    return EXIT.usage;
  }
  return report(
    await client.command('process.jump', { process: processIndex }, {
      instance: options.instance,
      wait: options.wait,
      timeoutMs: options.timeoutMs,
    }),
    options,
  );
}

function parseCoordinates(args) {
  const [first, second] = args;
  if (first !== undefined && second !== undefined && /^\d+$/.test(first) && /^\d+$/.test(second)) {
    return { process: Number(first), step: Number(second) };
  }
  const compact = /^p(\d+)\.s(\d+)$/i.exec(first ?? '');
  if (compact) return { process: Number(compact[1]) - 1, step: Number(compact[2]) - 1 };
  return null;
}

function parseProcessIndex(raw) {
  if (raw === undefined) return null;
  if (/^\d+$/.test(raw)) return Number(raw);
  const compact = /^p(\d+)$/i.exec(raw);
  return compact ? Number(compact[1]) - 1 : null;
}

export async function task(client, options, args) {
  const action = args[0];
  if (action !== 'start') {
    warn('task requires: start <clipId>');
    return EXIT.usage;
  }
  const clipId = args[1];
  if (!clipId) {
    warn('task start requires <clipId>');
    return EXIT.usage;
  }
  return report(
    await client.command('task.start', { clipId }, { instance: options.instance, wait: options.wait, timeoutMs: options.timeoutMs }),
    options,
  );
}
