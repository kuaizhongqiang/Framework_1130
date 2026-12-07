// Runtime constants for the CLI control channel.
// Vocabulary (command / event types, error codes) is generated from
// contracts/bridge.json into src/schema/cli.gen.mjs -- never hand-edited here.

export const PROTOCOL_VERSION = 1;
export const BUILD_ID = 'cli-0.1.0';

export const HOST = '127.0.0.1';
export const DEFAULT_PORT = 8766;
export const PORT_SCAN_END = 8799;

export const RING_LIMIT = 2000;
export const DEDUPE_WINDOW_MS = 300000;
export const MAX_BODY_BYTES = 4 * 1024 * 1024;

export const POLL_INTERVAL_MS = 500;
export const RESULT_POLL_MS = 200;
export const HEARTBEAT_MS = 5000;
export const COMMAND_TIMEOUT_MS = 15000;

export const ENV_STATE_DIR = 'FRAMEWORK_CLI_STATE_DIR';
export const ENV_TOKEN = 'FRAMEWORK_CLI_TOKEN';
export const ENV_PORT = 'FRAMEWORK_CLI_PORT';
export const ENV_HOST = 'FRAMEWORK_CLI_HOST';

/** Exit codes are part of the CLI contract (design/cli.md §8). */
export const EXIT = {
  ok: 0,
  usage: 2,
  timeout: 3,
  unreachable: 4,
  assertion: 5,
  denied: 6,
  contract: 7,
};

export class CliError extends Error {
  constructor(code, message, exitCode = EXIT.ok) {
    super(message);
    this.name = 'CliError';
    this.code = code;
    this.exitCode = exitCode;
  }
}

export function exitCodeForErrorCode(code) {
  switch (code) {
    case 'timeout':
      return EXIT.timeout;
    case 'pending':
      return EXIT.timeout;
    case 'permission_denied':
      return EXIT.denied;
    case 'unknown_command':
    case 'missing_param':
    case 'bad_param':
      return EXIT.usage;
    case 'not_ready':
    case 'duplicate_editor':
      return EXIT.unreachable;
    case 'step_mismatch':
    case 'unknown_step':
      return EXIT.assertion;
    default:
      return 1;
  }
}
