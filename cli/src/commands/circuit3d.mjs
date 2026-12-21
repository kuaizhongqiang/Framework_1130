// 3D circuit controls: operate / snapshot helpers.
// place/wire/remove stay on the generic `cli send <type> <json>` path (design/cli.md §13).

import { EXIT, exitCodeForErrorCode } from '../core/protocol.mjs';
import { printJson, printLines, warn } from '../core/output.mjs';

export const OP_KINDS = ['SwitchClose', 'SwitchOpen', 'ButtonPress', 'ButtonRelease', 'FrReset'];

export async function operate(client, options, args) {
  const rawId = args[0];
  const opKind = args[1];
  if (rawId === undefined || !/^\d+$/.test(rawId) || opKind === undefined || opKind === '') {
    warn(`circuit3d operate requires <elementId> <opKind> (${OP_KINDS.join('|')})`);
    return EXIT.usage;
  }
  if (!OP_KINDS.includes(opKind)) {
    warn(`unknown opKind ${opKind} (expected one of ${OP_KINDS.join('|')})`);
    return EXIT.usage;
  }
  const payload = { id: Number(rawId), opKind };
  const result = await client.command('circuit3d.operate', payload, {
    instance: options.instance,
    wait: options.wait,
    timeoutMs: options.timeoutMs,
  });
  if (options.json) printJson(result);
  else if (result.ok) printLines([`circuit3d.operate ${payload.id} ${payload.opKind} -> ok`]);
  else warn(`${result.code}: ${result.message}`);
  if (result.ok) return EXIT.ok;
  return exitCodeForErrorCode(result.code);
}
