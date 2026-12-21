# CLI 控制通道（服务端 / 客户端 / 契约）

读者：AI / 人
类型：契约文档（CLI 通道唯一人类可读真源）
权威：本文定义 CLI 的形态、端点、信封用法、命令表、错误码与快照字段；机器可读词表统一在 `../../../contracts/bridge.json`（本次加 `channel` 字段区分 web / cli），两者由门禁比对
状态：2026-12-07 建立（负责人拍板 Q-CLI-01~07，见 `../DECISION.md` `D-20261207-02`）；P0 契约稿，代码按 §12 分期落地
依赖：`../DECISION.md`（D-20261207-02）、`bridge.md`（信封 / kind / permission）、`../../../contracts/bridge.json`（唯一词表）、`../overview.md` §5（本期范围例外）、`../structure.md`（目录与 asmdef）

## 1 范围与定位

- 覆盖：本地 CLI 控制通道——观测 Unity 运行态、下发命令、按事件断言；供 Agent / CI / 人三方共用；平台仅 **Editor（Play）** 与 **Windows standalone**。
- 不做：WebGL（Q-CLI-05 已裁决不支持）、远程网络（仅 `127.0.0.1`）、编辑器资产操作（走 MCP）、业务 UI、i18n。
- 三通道分工（互不替代）：

| 通道 | 面向 | 承载 | 不承载 |
|---|---|---|---|
| MCP | AI ↔ 编辑器 | 资产 / 脚本 / 场景 / 菜单 | 运行时命令、可重复验收 |
| web 桥（G3） | 页面 ↔ Unity | 业务消息、状态页 | 无页面环境（Editor / CI） |
| **CLI** | Agent / CI / 人 ↔ **运行态** | 命令 + 观测 + 场景脚本 | 业务 UI、远程访问、编辑器资产操作 |

- 价值：把「人工点一遍」变成「可重复执行的断言」，作为 G1 / G2 / G3 验收的机器载体（C-08 运行时延伸）。

## 2 形态与拓扑

```
外部 CLI / 脚本 / Agent ──HTTP──► cli 服务端（Node，127.0.0.1）
                                     ▲  ┌─ 命令队列（FIFO，seq 全序）
                                     │  ├─ 结果环 / 事件环（有界 + overflow 标记）
                                     │  └─ state 快照（按 instanceId 分键）
                                     │
                         轮询 / 上报 │
                                     ▼
                          Unity（Framework.Cli，客户端）
```

- **服务端是权威**：持有队列、结果、事件、实例表；外部与 Unity 都只跟它说话。
- **Unity 是客户端**：0.5s 拉命令、变更即上报状态 + 5s 心跳；不监听端口（Editor / standalone 均如此）。
- 服务端由外部 `cli server --port auto` 启动（Editor Play **不拉起**，见 §4）；standalone 随包 EXE 由 `CliServiceLauncher` 拉起。

## 3 端点（HTTP / NDJSON）

| 方法 | 路径 | 用途 | 鉴权 |
|---|---|---|---|
| GET | `/health` | 就绪检查，回 `{ok, pid, buildId, protocol}` | 免 |
| POST | `/v1/instance` | Unity 注册实例 `{instanceId, kind, unityVersion, buildId, pid, projectPath}` | 需 |
| GET | `/v1/instances` | 实例表 | 需 |
| POST | `/v1/state` | Unity 上报快照 | 需 |
| GET | `/v1/state?instance=` | 读最近快照（缺省取唯一在线实例） | 需 |
| POST | `/v1/command` | 外部入队命令，回 `{id, seq}` | 需 |
| GET | `/v1/commands?since=N&instance=` | Unity 拉命令（NDJSON） | 需 |
| POST | `/v1/result` | Unity 回传结果 | 需 |
| GET | `/v1/results?since=N` | 读结果（NDJSON） | 需 |
| POST | `/v1/event` | Unity 上报事件 | 需 |
| GET | `/v1/events?since=N` | 读事件（NDJSON） | 需 |
| GET | `/v1/stat` | `{uptimeMs, queued, dispatched, results, events, dropped, malformed, overflow, clients}` | 需 |

- **NDJSON**：`Content-Type: application/x-ndjson`；每行一条完整 JSON；半截响应只消费到最后一个 `\n` 为止。
- **游标**：响应头 `X-Cursor: N`；读侧 `since` **无状态**（服务端不推进全局游标），每个客户端/实例自带游标。
- **鉴权**：头 `X-Cli-Token`；服务启动生成随机 token，写 `port.json`（见 §4）。仅监听 `127.0.0.1`；校验 `Host` 与 `Origin`（`null` 或本机）防浏览器越权。
- 环上限默认 2000 条；`since` 早于环首时回 `X-Overflow: 1`，客户端据此判「事件可漏」。

## 4 进程、端口与分发

- 端口默认 `8766`；`--port auto` 扫 `8766..8799`，抢占式绑定失败即顺延。
- `port.json` 由**服务端**写在 `%LOCALAPPDATA%\Framework1130\cli\port.json`（可用 `FRAMEWORK_CLI_STATE_DIR` 覆盖），内容 `{port, token, pid, startedAt, protocol, buildId}`；Unity 与外部 CLI 都从这里读，不读 Assets。
- `--parent-pid`：父进程消失后服务自停。
- 同工程第二个编辑器接入 → 回 `duplicate_editor` 并拒绝服务（遵守 `../AGENTS.md` §3.10 单实例）。

**随包分发（2026-12-07 补齐）**：

| 端 | 服务端从哪来 | 由谁拉起 |
|---|---|---|
| Editor Play | 开发机自己起 `cli server --port auto` | 人 / Agent；**编辑器内不拉起进程** |
| Windows standalone | 随包放 `Assets/StreamingAssets/cli/framework-cli.exe`（`npm run release --to-streaming` 拷入） | `CliServiceLauncher`（`UNITY_STANDALONE_WIN && !UNITY_EDITOR`）：`server --port auto --parent-pid <playerPid>`，随后 `CliAgent` 以 `port=0` 读 `port.json` 补齐端点 |
| WebGL | 不支持（Q-CLI-05） | 不启用 |

- 该 EXE 是**发布产物**：`Assets/StreamingAssets/cli/` 双通道忽略（`ignore.conf` 的 `/Assets/StreamingAssets/cli` + `.gitignore`），只能由发布脚本写入，不手拷、不入库。
- 独立包缺 EXE 时不报错崩溃：`CliServiceLauncher.TryLaunch` 返回 false，`CliBootstrap` 记一条 `[Cli] 控制通道未启用 { reason=... }` 警告后静默跳过（§14）。
- 客户端**不是**预编译 DLL：`Framework.Cli` 是源码 asmdef，随 Player 正常编入，因此工程里没有也不该有 `Assets/Plugins/*CliClient.dll`（与参考工程 `Rehab.CliClient.dll` 的差异，理由见 §1「取舍」与 `AGENTS.md` §3.7 / §3.14）。

## 5 信封与回执

信封沿用 `bridge.md` §4，不另造：

```json
{"v":1,"id":"c9f1:12","type":"step.next","payload":{"stepId":"demo.intro.c1.s01"}}
```

- `id` 形如 `<clientId>:<seq>`，`clientId` 由服务端在首个请求时下发（`GET /health` 回 `clientId`）；**全局唯一**，不靠时间戳拼。
- 回执：CLI 传输层表现为 `POST /v1/result` 的 `{id, ok, code, message, data}`；`data` **只在本传输层**出现，不进信封（web 侧 `command.result` 形状不变）。
- `code` 为**稳定字符串码**（`bridge.json` 的 `command.result` / `error.report` 同步由 `int` 改为 `string`，同批改 `bridge.md` §6 注）。
- 幂等：同 `id` 重复入队 → 回缓存结果，不二次执行（窗口 300s）。

## 6 命令表（v1）

| type | 参数 | kind | 权限 | v1 行为 | channel |
|---|---|---|---|---|---|
| `bridge.hello` | `{protocol, buildId, capabilities[]}` | handshake | read | 能力协商；CLI 侧 `capabilities` 含 `cli.v1` | both |
| `state.query` | `{}` | query | read | 回 `state.snapshot`；未进 Play 回 `not_ready` | both |
| `log.query` | `{since, level}` | query | read | 回 `log.entries`（`Log.cs` 环形 sink 为唯一数据源） | cli |
| `step.next` | `{process?, step?, stepId?}` | command | control | 未接步骤链回 `not_ready`；带定位信息时必须与当前步一致，否则 `step_mismatch` | both |
| `step.jump` | `{process, step}` | command | control | 0 基双下标；越界回 `unknown_process` / `unknown_step`，**不钳制** | both |
| `process.jump` | `{process}` | command | control | 落在该进程第一步；越界回 `unknown_process` | both |
| `task.start` | `{clipId}` | command | control | 未接任务层回 `not_ready` | both |
| `circuit3d.operate` | `{id, opKind}` | command | control | 3D 元件操作：`id` 不存在回 `unknown_element`，`opKind` 非法回 `bad_param`，元件不支持该操作回 `unsupported_operation`，未就绪回 `not_ready`；端子命令 `cli circuit3d operate <elementId> <opKind>` | cli |

- 预留命名空间（只回 `unknown_command` + did-you-mean，不实现）：`asset.*` `scene.*` `camera.*` `input.*` `build.*` `scenario.*` `replay.*`。
- 同义 type 不并存：无 `bridge.stat`（并进 `state.snapshot.bridge`）、无 `cli.hello`（并进 `bridge.hello`）。
- **[2026-12-07 修正]** 原「无 `step.jump`，`step.next` 带 `stepId` 即跳转」自相矛盾：步骤机规定 `step.next` 的 `stepId` 必须等于当前步，用它跳转必被 `step_mismatch` 拒。现已新增 `step.jump` / `process.jump`，CLI 侧命令为 `step jump <process> <step>`（也接受 `p02.s03`）与 `process jump <process>`。

## 7 事件（上行）

| type | kind | 载荷 | 触发 |
|---|---|---|---|
| `boot.ready` | fact | 无 | 启动链完成 |
| `data.loaded` | fact | `{schemaVersion, dataVersion, source, files[]}` | 数据装载完成 |
| `state.snapshot` | fact | §8 | 变更即发 |
| `step.enter` / `step.complete` | fact | `{stepId}` | 步骤机事件映射 |
| `task.entered` / `task.completed` | fact | `{clipId, taskType}` | 任务层事件映射 |
| `log.entry` | fact | `{seq, level, tag, message, utcMs}` | 日志 sink 追加 |
| `command.result` | result | `{id, ok, code, message}` | 带 id 的命令执行完 |
| `error.report` | fact | `{code, message, severity}` | Fatal / Degrade |
| `loading.start` / `loading.end` | fact | `{reason}` | 装载开始 / 结束（失败路径也必须发 end） |
| `circuit3d.element.added` / `circuit3d.element.removed` | fact | `{id, typeKey}` / `{id}` | 3D 拓扑增删（`Circuit3DEventBus` 0.5s drain） |
| `circuit3d.wire.added` / `circuit3d.wire.removed` | fact | `{id, from:{id,pin}, to:{id,pin}}` / `{id}` | 3D 连线增删 |
| `circuit3d.element.operated` | fact | `{id, opKind}` | 3D 元件操作生效 |
| `circuit3d.diagnosis.changed` | fact | `{added[], removed[]}` | 3D 诊断前后 diff（按 code + 关联身份去重，仅变化时发） |

## 8 快照字段（`state.snapshot.payload` / `GET /v1/state`）

| 字段 | 类型 | 说明 |
|---|---|---|
| `instanceId` | string | 实例标识；`GET /v1/state` 外层附带，信封内不含 |
| `phase` | string | `boot` / `idle` / `running` / `not_ready` |
| `playing` | bool | Editor 是否处于 Play（standalone 恒 true） |
| `clipId` / `taskType` / `stepId` | string? | 当前任务与步骤；未运行为 `null`，不用空串冒充 |
| `bridge` | BridgeTransportStats | `{sent, dropped, unattached, malformed, unknown}` |
| `circuit3d` | Circuit3dSnapshot? | 3D 电路单一投影（HUD 与 CLI 共用 `Circuit3DSnapshotBuilder`）：`{time, elements[{id, typeKey, stateText, terminals[{pin, connected}]}], wires[{id, label, from:{id,pin}, to:{id,pin}}], readings{netVoltages[{net, magnitude, phaseDeg}], motorLineCurrents[{motorId, phase, magnitude}], diagnoses[{code, layer, level, relatedElements, relatedPins, relatedLines, relatedNets, messageKey, params}]}}`；无 3D 控制器 / 未就绪为 `null`；字段类型见 `contracts/bridge.json` 的 `Circuit3dSnapshot`。`state.query` 与 `state.snapshot` 共用同一序列化 |

只增不改：追加字段不升 `v`；消费方忽略未知字段。

## 9 错误码（稳定字符串码，进 `contracts/bridge.json` 的枚举）

`ok` / `unknown_command` / `missing_param` / `bad_param` / `not_ready` / `unknown_element` / `unsupported_operation` / `duplicate_editor` / `step_mismatch` / `unknown_step` / `permission_denied` / `pending` / `timeout` / `overflow` / `exception`。

- `pending` 与 `timeout` 分开：`pending` = 已入队未执行（可继续等、可同 id 重试）；`timeout` = 等待超时。
- `message` 一律 ASCII 英文短句；不引入 i18n。
- handler 不得自由发挥码值；未列出的错误先用 `exception` 并在扩展流程里补码。

## 10 权限

- 三级：`read` / `control` / `destructive`（沿用 `bridge.json` 的 `permission`）。
- v1 无 `destructive` 命令；两段式确认（`dryRun` + `confirmToken`）只写进契约、不实现（Q-CLI-07 裁决）。

## 11 场景脚本

- `cli scenario run <file.json>`：脚本 = `{name, actions[]}`，动作四种：
  - `{ "send": "<type>", "payload": {...}, "expectCode": "<code>", "timeoutMs": N }`（带 `expectCode` 时按码断言，不要求 ok）；
  - `{ "wait": { "event": "<type>", "timeoutMs": N } }`（等事件，命中后其 payload 成为下一个 `assert` 的默认取值对象）；
  - `{ "assert": { "path": "stepId", "equals": <value>, "source": "state|last" } }`（默认先跑一次 `state.query` 再按点号路径取值）；
  - `{ "sleep": ms }`。
- `--record <file.jsonl>`：把命令与事件按序落盘（每行一条）；`cli replay <file.jsonl>` 按原序重发命令。
- 断言失败给「期望 / 实际」，退出码 5；默认首个失败即停（`--stop-on-failure` 语义固定为真）。
- 样例：`cli/scenarios/editor-smoke.json`（只依赖 `state` / `log` / `not_ready`，不依赖 G1/G2 接线）；`cli/scenarios/editor-3d-smoke.json`（3D 场景 Editor Play：12 元件 / 47 线、QS + SB2 双操作、`sleep 6000` 后断言 `circuit3d.elements[11].stateText == "Running"`；路径支持 `elements[11]` 下标）。
- CLI 服务端在 Editor Play 场景由外部先起 `cli server --port auto`（§4），脚本内不带 `bridge.hello`。

## 12 分期与状态（判据 = 命令 + 期望输出 + exit code）

| 期 | 内容 | 判据 | 状态（2026-12-07） |
|---|---|---|---|
| P0 | 本文 + `DECISION.md` + 六处登记 + 通道放行 | 文档同批；无代码改动 | 完成 |
| P1 | `cli/` 服务端 + 命令树 + 单测 | `node --test` 全绿（未知命令 / 缺参 / 坏参 / 溢出 / 半截行 / 重复 id）；无 Unity 时 `state` 退出 4 | 完成：33 项全绿（含场景脚本） |
| P2 | `Framework.Cli` + 注册表 + `Log` 环形 sink + EditMode 测试 | EditMode 全绿；Play 内 `state` 退出 0 | 完成：40 项全绿（22 步骤机 + 18 CLI）；Play 内实机连接待人工确认 |
| P3 | 场景脚本 + 录制回放 | 样例脚本端到端；录后回放一致 | 完成（`cli/scenarios/editor-smoke.json`） |
| P4 | `release:exe` + 四方门禁 + 技能件 | 门禁红 / 绿各一例；产物不入库 | 完成：`esbuild` 打单文件后 SEA 注入，产出 `framework-cli.exe`（88.7 MB）+ `version.json`（sha256）；已做跨进程实测（EXE 当服务端、node 客户端、Unity 实机 Play、场景脚本） |

实现口径补充：`cli/` 采用**零依赖 ESM JavaScript**（`src/**/*.mjs`），不引入运行时依赖；理由是本仓库门禁脚本同样是零依赖 `.mjs`，CI（Node 20）无需 `npm ci` 即可跑测试。发布链路需要一次性 `npm install --no-save esbuild postject`（esbuild 打单文件、postject 注入 SEA blob），两者都不进 `package.json` 依赖，故仓库无 lockfile；产物只落 `cli/dist/`，双通道忽略。

## 13 扩展流程（新增一条命令）

1. `contracts/bridge.json` 加一项：`type / dir / kind / payload / frequencyLimit / producer / consumer / onLost / sinceVersion / permission / channel`（命令另加 `requiresId` / `resultType`）。
2. `cd cli && npm run gen` 生成 `cli/src/schema/cli.gen.mjs` 与 `Assets/Framework/Cli/CliGen.cs`（生成物不手改）。
3. Unity 端：加 1 个 `ICliCommandHandler` + 1 处注册（注册表在 `Commen`，与 `IBridgeHandler` 同处）。
4. CLI 端：加 1 个子命令（`cli/src/commands/*.mjs`）。
5. 同批更新本文 §6 / §7 表与 `bridge.json`。
6. 跑门禁 `node .github/scripts/check-cli.mjs`（契约 / TS 生成物 / C# 常量 / handler 四方比对）+ `cd cli && node --test`。

示例（2026-12-21，3D 电路桥接）：`circuit3d.operate` 按本节落地——契约加 `circuit3d.operate` + 6 条上行事件 + `state.snapshot.circuit3d?`；`CliGen.cs`/`cli.gen.mjs`/`web/contracts/index.ts` 由 `gen.mjs` 生成；Unity 侧 `Circuit3dOperateHandler` 经反射调用 `CircuitView3D.Circuit3DController.Operate`（`Framework.Cli` 不引用 `CircuitView3D`，K3）；CLI 端子命令 `cli circuit3d operate <elementId> <opKind>`。3D `place/wire/remove` 本期不新增端子命令，后续如需自动发送走通用 `cli send <type> <json>` 路径。

禁止：新增第二套信封、在传输层写业务分支、在 `Framework.Cli` 里另开注册表（G3 落地时会二次搬家）。

## 14 降级

| 场景 | 期望行为 |
|---|---|
| 服务未起 | CLI 退出 4（`unreachable`），提示 `cli server --port auto` |
| Unity 未连接 / 未进 Play | 命令回 `not_ready`（不排队等），`state` 退出 4 |
| 心跳超过 60s（Play 已退出、或编辑器正在导入资产而暂停主循环） | `state.query` 回 `not_ready`，不返回过期快照（否则会谎报 `playing=true`） |
| standalone 缺 `StreamingAssets/cli/framework-cli.exe` | 不启用控制通道，记一条 `[Cli] 控制通道未启用` 警告后跳过；不影响游戏主流程 |
| 多个客户端读命令 | 命令是**单消费者**：`GET /v1/commands` 会把返回项标记为已投递给该实例，别用 curl 探测，否则会抢走 Unity 该拿的命令 |
| 同工程第二个编辑器 | `duplicate_editor` 拒绝，不改写现有实例快照 |
| 客户端游标落后于环首 | `X-Overflow: 1`，事件可漏、结果不可漏 |
| 半截 NDJSON 行 | 丢弃残片且不推进游标 |
| 命令执行抛异常 | 回 `exception` + message，服务端不退出 |
| token 不匹配 | 401，CLI 退出 6 |

退出码（对外契约，`cli/src/core/protocol.mjs` 的 `EXIT`）：0 成功 / 1 未分类失败 / 2 用法或未知命令 / 3 超时或 `pending` / 4 连不上或未就绪 / 5 断言失败 / 6 鉴权失败 / 7 协议不符。

## 15 验收映射

| 需求 / 口径 | 本文位置 |
|---|---|
| Q-CLI-01 CLI 进本期（overview §5 例外） | §1 |
| Q-CLI-02 产物不入库 | §4 + `../structure.md` §5 + `AGENTS.md` §3.18 |
| Q-CLI-03 回执 `code` 为 string | §5 / §9 |
| Q-CLI-04 `cli/` `contracts/` 通道放行（`contracts/` 双通道；`cli/` 仅 GitHub） | `../structure.md` §1 + `repo.md` §2 |
| Q-CLI-05 仅 Editor + Windows standalone | §1 |
| Q-CLI-06 注册表落 `Commen` | §13 |
| Q-CLI-07 不启用 destructive | §10 |
| C-08 门禁即验收（运行时延伸） | §11 / §12 |

## 16 待裁决

无。Q-CLI-01~07 已于 2026-12-07 由负责人拍板，结论见 `../DECISION.md` `D-20261207-02`；后续新歧义登记到本节并分配 `Q-CLI-08` 起编号。

## 17 参考来源

- 参考实现：`RehabilitationProject_TK_2027/cli`（Node 22 / TS / esbuild + SEA）、`docs/design/cli.md`、`docs/design/13-command-protocol.md`、`csharp/Rehab.CliClient`、`Assets/Scripts/Cli/*`。
- 取舍记录：仓库根 `docs/2026-12-07-cli-plan.md` §0（v1→v2 变更日志，含两路 subagent 评审意见）。
- 本工程契约：`bridge.md` §4 / §5 / §8 / §12、`../../../contracts/bridge.json`。
