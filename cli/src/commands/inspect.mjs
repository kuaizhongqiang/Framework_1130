// Read-only inspection commands: health / state / instances / stat / logs / events.

import { CliClient } from '../core/client.mjs';
import { EXIT } from '../core/protocol.mjs';
import { printJson, printLines, shortState, timestamp, warn } from '../core/output.mjs';

export async function health(client, options) {
  const detail = await client.health();
  if (options.json) return printJson(detail), EXIT.ok;
  printLines([
    `service ok  ${client.baseUrl}`,
    `pid=${detail.pid} build=${detail.buildId} protocol=${detail.protocol}`,
    `instances=${detail.instances} clientId=${detail.clientId}`,
  ]);
  return EXIT.ok;
}

export async function state(client, options) {
  const detail = await client.state(options.instance);
  if (options.json) return printJson(detail), EXIT.ok;
  printLines([`instance ${detail.instanceId}`, css(shortState(detail.state))]);
  return EXIT.ok;
}

export async function instances(client, options) {
  const list = await client.instances();
  if (options.json) return printJson(list), EXIT.ok;
  if (list.length === 0) {
    printLines(['no instance registered (Unity not in Play?)']);
    return EXIT.ok;
  }
  printLines(
    list.map(
      (item) =>
        `${item.connected ? 'live' : 'stale'} ${item.instanceId} kind=${item.kind} unity=${item.unityVersion || '-'} pid=${item.pid || '-'} beat=${timestamp(item.lastHeartbeatMs)}`,
    ),
  );
  return EXIT.ok;
}

export async function stat(client, options) {
  const detail = await client.stat();
  if (options.json) return printJson(detail), EXIT.ok;
  printLines([
    `uptime=${detail.uptimeMs}ms queued=${detail.queued} dispatched=${detail.dispatched} results=${detail.results} events=${detail.events}`,
    `dropped=${detail.dropped} malformed=${detail.malformed} unknown=${detail.unknown} overflow=${detail.overflow} clients=${detail.clients}`,
  ]);
  return EXIT.ok;
}

export async function logs(client, options) {
  const result = await client.command('log.query', { since: options.since ?? 0, level: options.level ?? 'all' }, {
    timeoutMs: options.timeoutMs,
  });
  if (!result.ok) {
    warn(`${result.code}: ${result.message}`);
    return EXIT.timeout;
  }
  const entries = result.data && Array.isArray(result.data.entries) ? result.data.entries : [];
  if (options.json) return printJson(entries), EXIT.ok;
  printLines(entries.map(formatEntry));
  return EXIT.ok;
}

// Log.Write prefixes the caller tag itself ("[Cli] ..."), so avoid printing it twice.
function formatEntry(entry) {
  const level = String(entry.level ?? 'info').toUpperCase();
  const tag = typeof entry.tag === 'string' ? entry.tag : '';
  let message = String(entry.message ?? '');
  const prefix = tag ? `[${tag}]` : '';
  if (prefix && message.startsWith(prefix)) message = message.slice(prefix.length).replace(/^\s+/, '');
  return [timestamp(entry.utcMs), level, prefix, message].filter((part) => part !== '').join(' ');
}

export async function events(client, options) {
  let cursor = options.since ?? 0;
  let stopping = false;
  if (options.follow) {
    process.on('SIGINT', () => {
      stopping = true;
    });
    process.on('SIGTERM', () => {
      stopping = true;
    });
  }
  while (!stopping) {
    const page = await client.events(cursor);
    cursor = page.cursor;
    if (page.overflow) warn(`events overflow: some events before seq ${cursor} were dropped`);
    for (const event of page.items) {
      if (options.json) printJson(event);
      else printLines([`${event.type} ${JSON.stringify(event.payload ?? {})}`]);
    }
    if (!options.follow) break;
    await new Promise((resolve) => setTimeout(resolve, 500));
  }
  return EXIT.ok;
}

function css(text) {
  return text;
}
