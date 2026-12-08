// Contract loader: contracts/assistant.json is the single machine-readable source.
// Every consumer (gen, gate, server, tools) reads through this module so the path
// and the parse rules cannot drift.
import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Repository root (assistant/src -> repo root). */
export const ROOT = fileURLToPath(new URL('../..', import.meta.url));

export const CONTRACT_PATH = join(ROOT, 'contracts', 'assistant.json');

/** Load and validate the minimal shape the rest of the service relies on. */
export function loadContract(path = CONTRACT_PATH) {
  const contract = JSON.parse(readFileSync(path, 'utf8'));
  for (const key of ['endpoints', 'sseEvents', 'tools', 'assistantErrorCodes', 'configKeys']) {
    if (!Array.isArray(contract[key])) {
      throw new Error(`assistant contract is missing array "${key}"`);
    }
  }
  return contract;
}

export const toolNames = (contract) => contract.tools.map((tool) => tool.name);
export const endpointIds = (contract) => contract.endpoints.map((endpoint) => endpoint.id);
export const sseEventNames = (contract) => contract.sseEvents.map((event) => event.name);
