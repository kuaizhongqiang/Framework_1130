// Mount the runtime assistant into the same-origin static server (7731).
// WHY in-process: design §2 fixes one port; a second service would add a port and a lifetime.
// Packaged builds ship `assistant/src` via extraResources; dev reads the repo checkout.
import { existsSync } from 'node:fs';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { join } from 'node:path';

const DEV_ENTRY = new URL('../assistant/src/server.mjs', import.meta.url);

function packagedEntry() {
  const resources = process.resourcesPath;
  return resources ? join(resources, 'assistant', 'src', 'server.mjs') : null;
}

/**
 * @param {object} [options] forwarded to createAssistantHandler (config, sessionsDir, ...)
 * @returns {Promise<((req: import('node:http').IncomingMessage, res: import('node:http').ServerResponse) => void) | null>}
 */
export async function createAssistantApi(options = {}) {
  const candidates = [];
  const packaged = packagedEntry();
  if (packaged && existsSync(packaged)) candidates.push(pathToFileURL(packaged));
  candidates.push(DEV_ENTRY);

  for (const entry of candidates) {
    if (!existsSync(fileURLToPath(entry))) continue;
    try {
      // `.env` next to the resolved assistant entry (repo root in dev, resources when packaged).
      const envModule = await import(new URL('./env.mjs', entry).href);
      envModule.loadEnvFile();
    } catch {
      /* env file is optional: process env still applies */
    }
    try {
      const module = await import(entry.href);
      return module.createAssistantHandler(options);
    } catch (error) {
      console.warn(`[WARN] assistant handler failed to load: ${error?.message ?? error}`);
    }
  }
  console.warn('[WARN] assistant handler not found; /api/assistant answers 503');
  return null;
}
