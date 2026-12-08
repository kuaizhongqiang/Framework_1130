// Preload MUST stay CommonJS: ESM preload evaluates after the page may have started,
// which loses the first CLI command / result (see plan §3.8). Only two narrow surfaces.
const { contextBridge, ipcRenderer } = require('electron');

const CHANNELS = {
  command: 'framework-cli:command',
  result: 'framework-cli:post-result',
  event: 'framework-cli:post-event',
};

contextBridge.exposeInMainWorld('__frameworkShell', {
  isDesktop: true,
  appVersion: process.env.FRAMEWORK_APP_VERSION ?? '0.1.0',
  platform: process.platform,
});

contextBridge.exposeInMainWorld('__frameworkCli', {
  onCommand(callback) {
    const handler = (_event, command) => callback(command);
    ipcRenderer.on(CHANNELS.command, handler);
    return () => ipcRenderer.off(CHANNELS.command, handler);
  },
  postResult(id, result) {
    ipcRenderer.send(CHANNELS.result, id, result);
  },
  postEvent(type, payload) {
    ipcRenderer.send(CHANNELS.event, type, payload);
  },
});
