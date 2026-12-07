# 06 CLI 控制通道（Agent / CI / 人 驱动 Unity 运行态）

读者：AI（人也可看）
类型：技能（何时用、怎么跑、判据、排错）
权威：用法以本文为准；端点和命令语义的真源是 `Assets/Framework/Docs/design/cli.md`
状态：2026-12-07 建立（P0~P2 落地，P3 场景脚本可用）
依赖：`../../AGENTS.md`、`../../Assets/Framework/Docs/design/cli.md`、`../../contracts/bridge.json`

## 什么时候用

- 要确认「Unity 现在什么状态」而不想截图：`state` / `instances`。
- 要跑一段可重复的验收（开任务 → 逐步 → 断言事件）：`scenario run`。
- 要排「Unity 里发生了什么」：`logs`（读 `Log` 环形缓冲，不是抓 Console 面板）。
- 不要去点 Unity 编辑器菜单、不要走 MCP：MCP 管资产，CLI 管运行态。

## 三步跑起来

```powershell
cd F:\Project\Framework_1130\cli
node src/index.mjs server --port auto        # 1) 起服务（写 port.json 到 %LOCALAPPDATA%\Framework1130\cli）
node src/index.mjs doctor                    # 2) 自检：port.json / service / protocol / instance
node src/index.mjs state --json              # 3) 读快照
```

Unity 侧：Editor 进 Play，或 standalone 带 `-cliPort <port>`；也可只设 `FRAMEWORK_CLI_PORT`。
Unity 只**连接**已有服务，不自动拉起 EXE（拉起是宿主集成，见 design/cli.md §4）。

## 常用命令

```powershell
node src/index.mjs health
node src/index.mjs instances
node src/index.mjs send state.query
node src/index.mjs step next                      # 或 step jump <stepId>
node src/index.mjs task start <clipId>
node src/index.mjs logs --since 0 --level warn
node src/index.mjs scenario run scenarios\editor-smoke.json --record out.jsonl
node src/index.mjs replay out.jsonl
```

退出码：0 成功 / 1 未分类 / 2 用法 / 3 超时或 pending / 4 连不上或未就绪 / 5 断言失败 / 6 鉴权失败 / 7 协议不符。

## 单 EXE 发布与随包分发

```powershell
cd F:\Project\Framework_1130\cli
npm run build                              # 只做契约产物生成，没有编译步骤
npm install --no-save esbuild postject      # 一次性；不进 package.json，无 lockfile
npm run release -- --to-streaming           # 出 EXE，并按落点拷到 Assets/StreamingAssets/cli/
```

- 产物 `cli/dist/framework-cli.exe` 约 88 MB，未签名：SmartScreen / 杀软首次运行会拦，先核对 `version.json` 的 sha256。
- `--to-streaming` 是**唯一**往 `Assets/StreamingAssets/cli/` 写文件的路径；该目录双通道忽略，手拷会被门禁报红。
- 谁拉起服务端：Editor 由人/Agent 起（编辑器内不拉起进程）；Windows standalone 由 `CliServiceLauncher` 随包拉起（`server --port auto --parent-pid <playerPid>`）。
- 工程里**没有** `Assets/Plugins/*CliClient.dll`：客户端是源码 asmdef `Framework.Cli`，随 Player 正常编入。

## 判据

- `state` 在 Unity 未进 Play 时返回 `not_ready` 并退出 4：这是**正确**行为，不是故障。
- `step.next` / `task.start` 当前回 `not_ready`：G1 步骤机与任务层尚未接 CLI，属已知 gap。
- 改了命令词表后必须 `npm run gen` 再 `node ../.github/scripts/check-cli.mjs`；四方（契约 / TS / C# / handler）不一致即红。

## 排错

| 现象 | 处理 |
|---|---|
| `unreachable` / 退出 4 | 服务没起；先 `server --port auto`，或看 `%LOCALAPPDATA%\Framework1130\cli\port.json` |
| `permission_denied` | token 不一致；重读 port.json，或 `--token` 覆盖 |
| `duplicate_editor` | 同一工程开了第二个编辑器；关掉一个（纪律 §3.10） |
| `pending` / 退出 3 | 命令已入队但 Unity 没回；看 `instances` 是否 live、`logs` 有没有报错 |
| `unknown_command` | 拼写不对；返回里带 did-you-mean 候选 |
| `send` 报 `payload is not valid json` | PowerShell 传内联 JSON 容易丢引号；改成不带 payload 调用，或把命令写进场景脚本文件 |
| 门禁 `drifted` | 改了 `contracts/bridge.json` 没跑 `npm run gen` |

## 不许做

- 把 `cli/dist`、`cli/node_modules`、`Assets/StreamingAssets/cli`、`port.json` 提交入库（红线 §3.18）。
- 手工改 `cli/src/schema/cli.gen.mjs` 与 `Assets/Framework/Cli/CliGen.cs`（生成物）。
- 在传输层写业务分支；新命令一律走 §13 扩展流程。
