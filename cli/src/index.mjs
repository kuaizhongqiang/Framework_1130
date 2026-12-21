#!/usr/bin/env node
// Command tree entry. Thin: parse, route, translate result to an exit code.
// Contract: Assets/Framework/Docs/design/cli.md

import { CliClient } from './core/client.mjs';
import { DEFAULT_PORT, EXIT, HOST } from './core/protocol.mjs';
import { warn } from './core/output.mjs';
import * as inspect from './commands/inspect.mjs';
import * as control from './commands/control.mjs';
import * as lifecycle from './commands/lifecycle.mjs';
import * as scenario from './commands/scenario.mjs';
import * as circuit3d from './commands/circuit3d.mjs';

const VALUE_FLAGS = new Set(['--host', '--port', '--token', '--instance', '--timeout', '--since', '--level', '--parent-pid', '--record']);
const BOOL_FLAGS = new Set(['--json', '--no-wait', '--follow', '--no-portfile']);

function parse(argv) {
  const options = {
    host: undefined,
    port: 0,
    portAuto: false,
    token: '',
    instance: '',
    timeoutMs: undefined,
    since: 0,
    level: 'all',
    json: false,
    wait: true,
    follow: false,
    portFile: true,
    parentPid: null,
    record: '',
    stopOnFailure: true,
    help: false,
  };
  const rest = [];
  for (let index = 0; index < argv.length; index += 1) {
    const arg = argv[index];
    if (arg === '-h' || arg === '--help') {
      options.help = true;
      continue;
    }
    if (BOOL_FLAGS.has(arg)) {
      if (arg === '--json') options.json = true;
      if (arg === '--no-wait') options.wait = false;
      if (arg === '--follow') options.follow = true;
      if (arg === '--no-portfile') options.portFile = false;
      continue;
    }
    if (VALUE_FLAGS.has(arg)) {
      const value = argv[++index];
      if (value === undefined) throw new Error(`${arg} requires a value`);
      if (arg === '--host') options.host = value;
      if (arg === '--port') {
        if (value === 'auto') {
          options.portAuto = true;
        } else {
          const port = Number(value);
          if (!Number.isFinite(port) || port < 0 || port > 65535) throw new Error(`bad port ${value}`);
          options.port = port;
        }
      }
      if (arg === '--token') options.token = value;
      if (arg === '--instance') options.instance = value;
      if (arg === '--timeout') {
        const ms = Number(value);
        if (!Number.isFinite(ms) || ms <= 0) throw new Error(`bad timeout ${value}`);
        options.timeoutMs = ms;
      }
      if (arg === '--since') options.since = Number(value) || 0;
      if (arg === '--level') options.level = value;
      if (arg === '--parent-pid') options.parentPid = Number(value) || null;
      if (arg === '--record') options.record = value;
      continue;
    }
    if (arg.startsWith('--')) throw new Error(`unknown flag ${arg}`);
    rest.push(arg);
  }
  return { options, rest };
}

async function main(argv) {
  let parsed;
  try {
    parsed = parse(argv);
  } catch (error) {
    warn(error.message);
    return lifecycle.usage();
  }
  const { options, rest } = parsed;
  const command = rest[0] ?? '';
  if (options.help || !command || command === 'help') {
    if (!command && !options.help) return lifecycle.usage();
    if (options.help) return lifecycle.usage();
    lifecycle.usage();
    return EXIT.ok;
  }

  if (command === 'version') return lifecycle.version(options);
  if (command === 'server') return lifecycle.server(null, options);

  const client = new CliClient({
    host: options.host ?? HOST,
    port: options.portAuto ? 0 : options.port,
    token: options.token,
    timeoutMs: options.timeoutMs,
  });

  switch (command) {
    case 'health':
      return inspect.health(client, options);
    case 'state':
      return inspect.state(client, options);
    case 'instances':
    case 'ps':
      return inspect.instances(client, options);
    case 'stat':
      return inspect.stat(client, options);
    case 'logs':
      return inspect.logs(client, options);
    case 'events':
      return inspect.events(client, options);
    case 'send':
      return control.send(client, options, rest.slice(1));
    case 'step':
      return control.step(client, options, rest.slice(1));
    case 'process':
      if ((rest[1] ?? '') !== 'jump') {
        warn('process requires: jump <process>');
        return EXIT.usage;
      }
      return control.processJump(client, options, rest.slice(2));
    case 'task':
      return control.task(client, options, rest.slice(1));
    case 'circuit3d': {
      const action = rest[1] ?? '';
      if (action === 'operate') return circuit3d.operate(client, options, rest.slice(2));
      warn('circuit3d requires: operate <elementId> <opKind>');
      return EXIT.usage;
    }
    case 'scenario': {
      const action = rest[1] ?? 'run';
      if (action === 'run') return scenario.run(client, options, rest.slice(2));
      if (action === 'replay') return scenario.replay(client, options, rest.slice(2));
      warn(`unknown scenario action ${action} (run|replay)`);
      return EXIT.usage;
    }
    case 'replay':
      return scenario.replay(client, options, rest.slice(1));
    case 'doctor':
      return lifecycle.doctor(client, options);
    default:
      warn(`unknown command ${command}`);
      lifecycle.usage();
      return EXIT.usage;
  }
}

main(process.argv.slice(2))
  .then((code) => {
    process.exitCode = code ?? EXIT.ok;
  })
  .catch((error) => {
    const code = error && Number.isFinite(error.exitCode) ? error.exitCode : 1;
    const suffix = error && Array.isArray(error.suggestions) && error.suggestions.length > 0 ? ` (did you mean: ${error.suggestions.join(', ')})` : '';
    warn(`${error && error.code ? error.code + ': ' : ''}${error && error.message ? error.message : String(error)}${suffix}`);
    process.exitCode = code;
  });
