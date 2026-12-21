// Generated from contracts/bridge.json by cli/scripts/gen.mjs. Do not edit.

export const PROTOCOL = 1;
export const SCHEMA_VERSION = 1;
export const CHANNEL = 'cli';

/** Messages the CLI sends down into Unity. */
export const COMMANDS = {
  'bridge.hello': {"kind":"handshake","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'state.query': {"kind":"query","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'task.start': {"kind":"command","permission":"control","requiresId":true,"resultType":"command.result","channel":"both"},
  'step.next': {"kind":"command","permission":"control","requiresId":true,"resultType":"command.result","channel":"both"},
  'app.pause': {"kind":"expected","permission":"control","requiresId":false,"resultType":"","channel":"both"},
  'log.query': {"kind":"query","permission":"read","requiresId":true,"resultType":"command.result","channel":"cli"},
  'step.jump': {"kind":"command","permission":"control","requiresId":true,"resultType":"command.result","channel":"both"},
  'process.jump': {"kind":"command","permission":"control","requiresId":true,"resultType":"command.result","channel":"both"},
  'circuit3d.operate': {"kind":"command","permission":"control","requiresId":true,"resultType":"command.result","channel":"cli"},
};

/** Messages Unity sends up to the CLI. */
export const EVENTS = {
  'bridge.hello': {"kind":"handshake","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'boot.ready': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'data.loaded': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'state.snapshot': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'task.entered': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'task.completed': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'step.enter': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'step.complete': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'command.result': {"kind":"result","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'loading.start': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'loading.end': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'error.report': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'log.entries': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'chain.started': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'chain.completed': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'process.enter': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'hud.panel.show': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'hud.drag.start': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'interact.drop.result': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'quiz.show': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'quiz.result': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"both"},
  'circuit3d.element.added': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'circuit3d.element.removed': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'circuit3d.wire.added': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'circuit3d.wire.removed': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'circuit3d.element.operated': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
  'circuit3d.diagnosis.changed': {"kind":"fact","permission":"read","requiresId":false,"resultType":"","channel":"cli"},
};

export const ERROR_CODES = [
  'ok',
  'unknown_command',
  'missing_param',
  'bad_param',
  'not_ready',
  'unknown_element',
  'unsupported_operation',
  'duplicate_editor',
  'step_mismatch',
  'unknown_step',
  'unknown_process',
  'at_start',
  'chain_failed',
  'permission_denied',
  'pending',
  'timeout',
  'overflow',
  'exception',
];

export const CHANNELS = ['web', 'cli', 'both'];
