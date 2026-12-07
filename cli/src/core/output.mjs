// Output contract: --json / --format json, otherwise short human text.
// stdout carries data only; diagnostics go to stderr.

export function printJson(value) {
  process.stdout.write(JSON.stringify(value, null, 2) + '\n');
}

export function printLines(lines) {
  const text = lines.filter((line) => line !== undefined && line !== null).join('\n');
  if (text) process.stdout.write(text + '\n');
}

export function warn(message) {
  process.stderr.write('[cli] ' + message + '\n');
}

export function timestamp(ms) {
  if (!Number.isFinite(ms)) return '-';
  return new Date(ms).toISOString().replace('T', ' ').replace('Z', 'Z');
}

export function shortState(state) {
  if (!state || typeof state !== 'object') return 'not_ready';
  const parts = [];
  parts.push('phase=' + (state.phase ?? 'not_ready'));
  if (state.playing !== undefined) parts.push('playing=' + state.playing);
  if (state.clipId) parts.push('clip=' + state.clipId);
  if (state.taskType) parts.push('task=' + state.taskType);
  if (state.stepId) parts.push('step=' + state.stepId);
  return parts.join(' ');
}
