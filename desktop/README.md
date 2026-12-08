# desktop（Windows 壳）

消费 `../web/dist` 的 Electron 壳：自建零依赖静态服务 → 开窗 → 起 CLI sidecar。
口径：`docs/2026-12-07-web-shell-plan.md` §3.8；`D-20261208-01`。

## 端口

| 用途 | 端口 | 说明 |
|---|---|---|
| 壳内静态服务 | `7731` | **占用即报错**，不静默 +1（否则 X1/X7 判据失真） |
| CLI sidecar | `--port auto`（8766..8799） | 由 `framework-cli.exe` 自选，壳读 `%LOCALAPPDATA%\Framework1130\cli\port.json` |
| web dev | `5183` | 只用于浏览器开发，与壳无关 |

## 命令

```powershell
# 依赖（首次；Electron 二进制走镜像，避免官方源超时）
$env:ELECTRON_MIRROR='https://npmmirror.com/mirrors/electron/'
$env:ELECTRON_BUILDER_BINARIES_MIRROR='https://npmmirror.com/mirrors/electron-builder-binaries/'
npm install

# 单测（静态服务契约：MIME / Range / SPA / 穿越 / 缓存）
npm test

# 脱壳单跑静态服务（浏览器可验打包产物）
npm run serve

# 开发态起壳（读 ../web/dist）
npm start

# 打包（nsis + portable → ../BuildTools/Desktop）
npm run dist
```

## 纪律与坑

- `preload.cjs` **必须 CommonJS**：ESM preload 求值时机不保证，会丢首条 CLI 命令/回执。
- `asar: false`：壳要 `server.mjs` / `preload.cjs` 以真实文件存在，且 Unity 产物体积大。
- 端口不换：`server.mjs` 遇 `EADDRINUSE` 直接失败，先释放占用进程。
- 缓存三层：`index.html` / `build-info.json` / `aa/*.json` / `StreamingAssets/**` 一律 `no-cache`；`assets/**`、`Build/**`、`TemplateData/**` 长缓存。
- 图标：当前未提供 `icon/icon.ico`，electron-builder 用默认 Electron 图标（会打印提示）。放 `icon/`，**不要放 `build/`**（Plastic 任意深度排除 `build`）。
- CLI 通道：`framework-cli.exe` 不存在时只 `[WARN] cli channel disabled`，壳继续可用；exe 由 `npm --prefix cli run release -- --to-streaming` 产出到 `Assets/StreamingAssets/cli/`，打包时再挂 `extraResources`（待做）。

## 实测记录（2026-12-08）

- `npm test` → 11/11 通过。
- 脱壳服务真实 `web/dist`：`.wasm` 200 + `application/wasm`、`Range: bytes=0-99` → 206 + `Content-Range: bytes 0-99/31220477`、非法区间 416、`build-info.json` `no-cache`、SPA 200。
- 开发态起壳（`electron .`）后 `http://127.0.0.1:7731/` 200、`build-info.json` 200 + `no-cache`、`WebGL.wasm` 200 + `application/wasm`；强杀主进程后 7731 释放、无 electron / framework-cli 残留进程。
- 打包：`npm run dist` 成功产出 `BuildTools/Desktop/Framework1130 Setup 0.1.0.exe`（NSIS）与 `Framework1130 0.1.0.exe`（portable）；未签名（无证书）、默认图标。
