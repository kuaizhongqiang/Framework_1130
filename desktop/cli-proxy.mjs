// CLI sidecar proxy (plan §3.8). The page is a pipe only: commands stay owned by
// Unity's CliDispatcher, we just move bytes between the CLI HTTP API and the renderer.
import { spawn } from 'node:child_process';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';

const POLL_INTERVAL_MS = 500;
const START_TIMEOUT_MS = 10_000;

function readPortFile(stateDir) {
  const file = join(stateDir, 'port.json');
  if (!existsSync(file)) return null;
  try {
    const parsed = JSON.parse(readFileSync(file, 'utf8'));
    if (!parsed || typeof parsed.port !== 'number') return null;
    return { port: parsed.port, token: typeof parsed.token === 'string' ? parsed.token : '' };
  } catch {
    return null;
  }
}

function delay(ms) {
  return new Promise((resolveDelay) => setTimeout(resolveDelay, ms));
}

export function createCliProxy({
  exePath,
  stateDir,
  parentPid = process.pid,
  onCommand = () => {},
  warn = (message) => console.warn('[cli] ' + message),
} = {}) {
  let child = null;
  let timer = null;
  let stopped = false;
  let cursor = 0;
  let endpoint = null;
  let warned = false;

  const warnOnce = (message) => {
    if (warned) return;
    warned = true;
    warn(message);
  };

  const headers = () => (endpoint?.token ? { 'X-Cli-Token': endpoint.token } : {});

  async function waitForEndpoint() {
    const deadline = Date.now() + START_TIMEOUT_MS;
    while (Date.now() < deadline) {
      const found = readPortFile(stateDir);
      if (found) return found;
      await delay(150);
    }
    return null;
  }

  async function tick() {
    if (stopped || !endpoint) return;
    try {
      const response = await fetch(`http://127.0.0.1:${endpoint.port}/v1/commands?since=${cursor}`, {
        headers: headers(),
      });
      if (!response.ok) return;
      const text = await response.text();
      for (const line of text.split('\n')) {
        const trimmed = line.trim();
        if (!trimmed) continue;
        let command;
        try {
          command = JSON.parse(trimmed);
        } catch {
          continue;
        }
        if (typeof command.seq === 'number') cursor = Math.max(cursor, command.seq + 1);
        onCommand({ id: command.id, type: command.type, payload: command.payload ?? {} });
      }
    } catch {
      // CLI 短暂不可达不刷屏：下一拍再试，代理不能因为对端抖动就崩壳。
    }
  }

  return {
    get enabled() {
      return Boolean(endpoint);
    },
    get endpoint() {
      return endpoint;
    },
    async start() {
      if (!exePath || !existsSync(exePath)) {
        warnOnce(`cli exe 不存在（${exePath ?? 'n/a'}），CLI 通道禁用`);
        return false;
      }

      child = spawn(exePath, ['server', '--port', 'auto', '--parent-pid', String(parentPid)], {
        env: { ...process.env, FRAMEWORK_CLI_STATE_DIR: stateDir },
        stdio: 'ignore',
        windowsHide: true,
      });
      child.on('error', (error) => warnOnce('cli 启动失败：' + error.message));

      endpoint = await waitForEndpoint();
      if (!endpoint) {
        warnOnce('cli 未在超时内写出 port.json，CLI 通道禁用');
        return false;
      }

      // 复用前必须探活：只有 200 才算可用，不能只看文件存在。
      try {
        const health = await fetch(`http://127.0.0.1:${endpoint.port}/health`, { headers: headers() });
        if (!health.ok) {
          warnOnce(`cli /health 返回 ${health.status}，CLI 通道禁用`);
          endpoint = null;
          return false;
        }
      } catch (error) {
        warnOnce('cli /health 不可达：' + String(error));
        endpoint = null;
        return false;
      }

      timer = setInterval(() => void tick(), POLL_INTERVAL_MS);
      void tick();
      return true;
    },
    async postResult(id, result) {
      if (!endpoint || typeof id !== 'string') return;
      try {
        await fetch(`http://127.0.0.1:${endpoint.port}/v1/result`, {
          method: 'POST',
          headers: { ...headers(), 'Content-Type': 'application/json' },
          body: JSON.stringify({
            id,
            ok: result?.ok === true,
            code: result?.code,
            message: result?.message,
            data: result?.data,
          }),
        });
      } catch {
        // 结果回投失败不重试：命令已执行，重投可能造成重复副作用。
      }
    },
    async postEvent(type, payload) {
      if (!endpoint) return;
      try {
        await fetch(`http://127.0.0.1:${endpoint.port}/v1/event`, {
          method: 'POST',
          headers: { ...headers(), 'Content-Type': 'application/json' },
          body: JSON.stringify({ type, payload }),
        });
      } catch {
        // 事件是观测数据，丢了不影响正确性。
      }
    },
    async stop() {
      if (stopped) return;
      stopped = true;
      if (timer) clearInterval(timer);
      timer = null;
      if (child && !child.killed) {
        child.kill();
        child = null;
      }
      endpoint = null;
    },
  };
}
