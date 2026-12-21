// Process lifecycle commands: server / doctor.

import { CliClient } from '../core/client.mjs';
import { readPortFile } from '../core/portfile.mjs';
import { BUILD_ID, DEFAULT_PORT, EXIT, PROTOCOL_VERSION } from '../core/protocol.mjs';
import { printJson, printLines, warn } from '../core/output.mjs';

export async function server(client, options) {
  const { CliService } = await import('../core/service.mjs');
  const service = new CliService({
    host: options.host,
    port: options.portAuto ? 0 : options.port || DEFAULT_PORT,
    portAuto: options.portAuto,
    token: options.token || undefined,
    parentPid: options.parentPid,
    persistPortFile: options.portFile,
    quiet: options.json,
  });
  const address = await service.start();
  if (!options.json) process.stderr.write(`[cli] service ${address.baseUrl}\n`);
  else printJson({ ok: true, service: address.baseUrl, pid: process.pid });
  await new Promise((resolve) => {
    process.once('SIGINT', resolve);
    process.once('SIGTERM', resolve);
  });
  await service.stop();
  return EXIT.ok;
}

export async function doctor(client, options) {
  const findings = [];
  const file = readPortFile();
  if (!file) {
    findings.push(['FAIL', 'port.json', 'no port.json; service not started or state dir differs']);
  } else {
    findings.push(['OK', 'port.json', `port=${file.port} pid=${file.pid} protocol=${file.protocol}`]);
  }

  let health = null;
  try {
    health = await client.health();
    findings.push(['OK', 'service', `${client.baseUrl} pid=${health.pid} build=${health.buildId}`]);
  } catch (error) {
    findings.push(['FAIL', 'service', String(error && error.message ? error.message : error)]);
  }

  if (health) {
    if (health.protocol !== PROTOCOL_VERSION) {
      findings.push(['FAIL', 'protocol', `service=${health.protocol} client=${PROTOCOL_VERSION} (regenerate or restart)`]);
    } else {
      findings.push(['OK', 'protocol', String(health.protocol)]);
    }
    if (health.buildId !== BUILD_ID) {
      findings.push(['WARN', 'build', `service=${health.buildId} client=${BUILD_ID}`]);
    }
  }

  let list = [];
  try {
    list = await client.instances();
  } catch {
    list = [];
  }
  if (list.length === 0) findings.push(['WARN', 'instance', 'no Unity instance registered (open the editor and enter Play)']);
  for (const item of list) {
    findings.push([item.connected ? 'OK' : 'WARN', 'instance', `${item.instanceId} kind=${item.kind} unity=${item.unityVersion || '-'}`]);
  }

  if (options.json) {
    printJson(findings.map(([level, topic, detail]) => ({ level, topic, detail })));
  } else {
    printLines(findings.map(([level, topic, detail]) => `${level.padEnd(5)} ${topic.padEnd(10)} ${detail}`));
  }

  const failed = findings.filter(([level]) => level === 'FAIL').length;
  if (failed === 0) return EXIT.ok;
  if (!health) return EXIT.unreachable;
  return EXIT.contract;
}

export function version(options) {
  if (options.json) {
    printJson({ buildId: BUILD_ID, protocol: PROTOCOL_VERSION });
    return EXIT.ok;
  }
  printLines([`${BUILD_ID} protocol=${PROTOCOL_VERSION}`]);
  return EXIT.ok;
}

export function usage() {
  process.stderr.write(
    [
      'framework-cli - local control channel for the framework runtime',
      '',
      'Usage:',
      '  cli server [--port 8766|auto] [--parent-pid N] [--token T] [--no-portfile]',
      '  cli health',
      '  cli state [--instance ID]',
      '  cli instances | ps',
      '  cli stat',
      '  cli send <type> [json] [--no-wait]',
      '  cli step next [stepId] | step jump <stepId>',
      '  cli task start <clipId>',
      '  cli circuit3d operate <elementId> <opKind>',
      '  cli logs [--since N] [--level all|info|warn|error]',
      '  cli events [--since N] [--follow]',
      '  cli scenario run <file.json> [--record out.jsonl]',
      '  cli scenario replay <file.jsonl>   (alias: cli replay)',
      '  cli doctor | version',
      '',
      'Global flags:',
      '  --host H  --port P  --token T  --instance ID  --timeout MS  --json',
      '',
      'Env: FRAMEWORK_CLI_HOST / FRAMEWORK_CLI_PORT / FRAMEWORK_CLI_TOKEN / FRAMEWORK_CLI_STATE_DIR',
      'Exit: 0 ok, 1 unexpected, 2 usage, 3 timeout/pending, 4 unreachable, 5 assertion, 6 denied, 7 protocol mismatch',
      'Contract: Assets/Framework/Docs/design/cli.md',
    ].join('\n') + '\n',
  );
  return EXIT.usage;
}

export function warnUsage(message) {
  warn(message);
}
