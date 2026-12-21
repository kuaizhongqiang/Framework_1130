# StreamingAssets —— 随包分发的大件（只放发布产物，不入库）

读者：AI / 人
类型：目录说明（落点与忽略规则）
权威：本文件只说明「这里放什么、由谁写、为什么不入库」；CLI 形态真源在 `../Framework/Docs/design/cli.md` §4
状态：2026-12-07 建立（补齐 CLI 独立包分发）
依赖：`../../ignore.conf`、`../../.gitignore`、`Assets/Framework/Cli/CliServiceLauncher.cs`

## 放什么

| 子目录 | 内容 | 写入者 |
|---|---|---|
| `cli/` | `framework-cli.exe` + `version.json`（sha256） | `cd cli && npm run release --to-streaming` |

## 规矩

1. `cli/` 下的二进制**不入库**：`.gitignore` 与 `ignore.conf` 都排除了 `Assets/StreamingAssets/cli`，`check-cli.mjs` 也会在它被跟踪时报红。
2. 不手拷、不提 PR 带 exe：唯一写入路径是发布脚本，产物带 `version.json` 供核对 sha256。
3. Editor 下不需要这里的 EXE（编辑器不拉起服务端，开发者自己起 `cli server --port auto`）；它只服务 Windows standalone 包。
4. 本文件与被 Unity 生成的 `StreamingAssets.meta` 是刻意保留的：保证目录在干净克隆里存在、落点可被发现，同时不跟踪任何二进制。
