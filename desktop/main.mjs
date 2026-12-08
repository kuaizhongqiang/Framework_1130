// Electron shell: static server -> window -> loadURL -> CLI sidecar (plan §3.8).
// WHY 先起服再开窗：窗口一打开就必须能拿到 wasm，否则 Unity 会以 file:// 失败重试。
// WHY 四条回收：强杀/崩溃/退出/关窗任何一条漏掉都会留下 7731 监听或 CLI 子进程。
import { app, BrowserWindow, ipcMain } from 'electron';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { createAssistantApi } from './assistant-mount.mjs';
import { createCliProxy } from './cli-proxy.mjs';
import { createStaticServer } from './server.mjs';

const HERE = fileURLToPath(new URL('.', import.meta.url));
const PORT = 7731;
const HOST = '127.0.0.1';

let win = null;
let site = null;
let cli = null;
let cleaned = false;

function webRoot() {
  // 打包后 web/dist 被 extraResources 放到 resources/web；开发态直接读仓库里的 dist。
  return app.isPackaged ? join(process.resourcesPath, 'web') : join(HERE, '..', 'web', 'dist');
}

function cliStateDir() {
  const base = process.env.LOCALAPPDATA ?? process.env.HOME ?? HERE;
  return join(base, 'Framework1130', 'cli');
}

async function cleanup() {
  if (cleaned) return;
  cleaned = true;

  try {
    await cli?.stop();
  } catch {
    /* 子进程可能已被系统回收 */
  }
  cli = null;

  try {
    await site?.close();
  } catch {
    /* 端口可能已被释放 */
  }
  site = null;
}

async function createWindow() {
  const assistantApi = await createAssistantApi();
  site = createStaticServer({ root: webRoot(), port: PORT, host: HOST, api: assistantApi });
  const listening = await site.listen();

  win = new BrowserWindow({
    width: 1600,
    height: 900,
    minWidth: 1280,
    minHeight: 720,
    show: false,
    backgroundColor: '#07100d',
    webPreferences: {
      preload: join(HERE, 'preload.cjs'),
      contextIsolation: true,
      nodeIntegration: false,
    },
  });

  win.once('ready-to-show', () => win?.show());
  win.on('closed', () => {
    win = null;
    void cleanup();
  });

  await win.loadURL(listening.url);

  cli = createCliProxy({
    exePath: join(process.resourcesPath ?? HERE, 'cli', 'framework-cli.exe'),
    stateDir: cliStateDir(),
    parentPid: process.pid,
    onCommand: (command) => {
      if (win && !win.isDestroyed()) win.webContents.send('framework-cli:command', command);
    },
  });

  ipcMain.on('framework-cli:post-result', (_event, id, result) => void cli?.postResult(id, result));
  ipcMain.on('framework-cli:post-event', (_event, type, payload) => void cli?.postEvent(type, payload));

  const started = await cli.start();
  if (!started) console.warn('[WARN] cli channel disabled（壳继续可用，只是没有 CLI 控制通道）');
}

const gotLock = app.requestSingleInstanceLock();
if (!gotLock) {
  app.quit();
} else {
  app.on('second-instance', () => {
    if (win) {
      if (win.isMinimized()) win.restore();
      win.focus();
    }
  });

  app.whenReady().then(() => {
    createWindow().catch((error) => {
      console.error('[FAIL] 启动失败：' + (error?.message ?? String(error)));
      process.exitCode = 1;
      app.quit();
    });
  });

  app.on('window-all-closed', () => {
    void cleanup().finally(() => app.quit());
  });
  app.on('before-quit', () => void cleanup());
  app.on('will-quit', () => void cleanup());

  process.on('uncaughtException', (error) => {
    console.error('[FAIL] uncaughtException: ' + error.message);
    void cleanup().finally(() => process.exit(1));
  });
  process.on('unhandledRejection', (reason) => {
    console.error('[FAIL] unhandledRejection: ' + String(reason));
    void cleanup().finally(() => process.exit(1));
  });
  process.on('exit', () => void cleanup());
  for (const signal of ['SIGINT', 'SIGTERM']) {
    process.on(signal, () => void cleanup().finally(() => process.exit(0)));
  }
}
