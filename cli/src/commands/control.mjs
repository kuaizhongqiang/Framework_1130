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
    const stepId = args[1];
    if (!stepId) {
      warn('step jump requires <stepId>');
      return EXIT.usage;
    }
    return report(
      await client.command('step.next', { stepId }, { instance: options.instance, wait: options.wait, timeoutMs: options.timeoutMs }),
      options,
    );
  }
  warn(`unknown step action ${action} (next|jump)`);
  return EXIT.usage;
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
