#!/usr/bin/env node
// Development entry: listens on 8787 and is reached through Vite proxy /api/assistant.
// Production never uses this port; the service is mounted in-process on 7731.
import { activeModel, loadConfig } from './src/config.mjs';
import { loadEnvFile } from './src/env.mjs';
import { createAssistantServer } from './src/server.mjs';

// Load `.env` before config is read; existing process env always wins.
const injected = loadEnvFile();

const args = process.argv.slice(2);
const valueOf = (flag, fallback) => {
  const index = args.indexOf(flag);
  return index >= 0 && args[index + 1] ? args[index + 1] : fallback;
};

const port = Number(valueOf('--port', process.env.ASSISTANT_DEV_PORT ?? '8787'));
const host = valueOf('--host', '127.0.0.1');
// devFake: without a configured provider the dev server echoes the prompt back, so the
// page can be wired up before credentials exist. Production never sets this flag.
const app = createAssistantServer({ port, host, devFake: true });

app
  .listen()
  .then(({ url }) => {
    const active = activeModel(loadConfig());
    const keys = Object.keys(injected);
    console.log(`[OK] assistant dev listening ${url}`);
    console.log(
      `[OK] env file: ${keys.length ? `${keys.length} key(s) loaded (${keys.join(', ')})` : 'not found, using process env only'}`,
    );
    console.log(
      active
        ? `[OK] provider=${active.providerId} model=${active.model.id} baseURL=${active.provider.baseURL}`
        : '[WARN] no provider configured (set ASSISTANT_API_KEY in .env or add config.json)',
    );
  })
  .catch((error) => {
    console.error(`[FAIL] ${error.message}`);
    process.exitCode = 1;
  });
