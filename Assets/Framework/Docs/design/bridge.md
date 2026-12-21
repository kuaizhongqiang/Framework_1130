# 桥契约（三通道 / 信封 / 消息表 / 降级）

读者：AI / 人
类型：契约文档（G3 唯一人类可读真源）
权威：本文定义桥消息的形状与语义；机器可读真源为 `../../../contracts/bridge.json`，两者由门禁比对（需求 G3-04 / Q-09）；冲突先裁决，不自行改一端
状态：2026-11-30 建立（依据重写版 `../raw-requirement.md` G3-01~G3-13）
依赖：`../raw-requirement.md`（需求真源）、`../Review/01-raw-requirement-deviation.md`（偏差登记 D-08/D-09）、`../../../../AGENTS.md`（纪律）、`../Research/03-参考项目-web通讯与资产.md`（Museum 范式）

## 1 范围与权威

- 覆盖 G3-01~G3-13：三通道、信封、严格解析、契约源、handler 注册表、语义范式、握手补发、降级、可观测、命令分级、与 G1/G2 联动、web 骨架、出包发布。
- 不做：业务消息（`room.*` 一类）、Unity 内业务 UI、第四代编辑器 / EXE 运维桥、Agent / MCP 服务（需求 G3 范围）。
- [注意] D-03 双主未裁决：本文为人类可读真源，`contracts/bridge.json` 为机器可读真源；门禁必须逐条比对 type / 方向 / kind / 载荷字段，任一不符即红。

## 2 传输三通道（G3-01）

| # | 方向 | 机制 | 绑定时机 | 写错后果 |
|---|---|---|---|---|
| 1 | C# → JS | `Assets/Plugins/*.jslib` + `[DllImport("__Internal")]`，声明包在 `#if UNITY_WEBGL && !UNITY_EDITOR`，编辑器给空实现 | 编译期静态绑定 | 链接失败，构建即报错 |
| 2 | JS → C# | `SendMessage(桥对象名, 入口方法名, json字符串)`，入口方法唯一 | 运行期按名查找 | **静默失败**，须靠启动自检与统计暴露 |
| 3 | jslib 内部转发 | `.jslib` 内直接访问 `Module` / `SendMessage` / 堆 | 仅在通道 1 不可用时兜底 | 逻辑分散难调试，默认不用 |

- 通道 1 的 string 参数在 JS 侧是指针，必须 `UTF8ToString`；返回字符串需 `lengthBytesUTF8` + `_malloc` + `stringToUTF8` 写调用方缓冲区（参考 `../Research/03` §1.1 / E-BRIDGE-02）。
- 通道 2 的 `objectName` 是场景中挂脚本的 GameObject 名（不是类名）；目标方法必须 `public`，值只能 string / number / 省略；IL2CPP 裁剪需 `Assets/link.xml` 保留桥程序集（E-BRIDGE-03）。
- 页面宿主缺失时只 `console.warn` 丢弃，不抛，不打断 Unity 主循环（G3-01；E-BRIDGE-15）。

## 3 桥三名（G3-02）

| 项 | 默认值 | 契约地位 |
|---|---|---|
| GameObject 名 | `Bridge` | 三处同批：`.jslib` + `Assets/Scripts/.../BridgeProtocol.cs` + 页面契约 |
| 入口方法名 | `OnBridgeMessage` | 同上；唯一入口，不新增 SendMessage 目标方法（G3 完成定义） |
| 页面宿主名 | `window.__frameworkBridge` | 同上；兼容转发不覆盖别人已定义的同名对象 |

[注意] 需求 `Q-10` 标 [待确认]，以上为默认值；改名须同步 `AGENTS.md` 红线（G3-02 要求补）、本文三处与 `contracts/bridge.json`。
[注意] D-06：`AGENTS.md` 尚未有桥红线，G3-13 要求补；本会话不改 `AGENTS.md`，登记为待办。

## 4 信封与严格解析（G3-03）

```json
{ "v": 1, "type": "task.entered", "id": "optional", "payload": { "clipId": "demo.intro.c1", "taskType": "note" } }
```

- 字段：`v`（int，两端对称，**给了必须等于 1**）、`type`（string，白名单）、`id`（可选，带 `id` 的命令必须有 `command.result`）、`payload`（object）。
- [注意] D-09：需求选「`v` 两端对称 + 不符即丢」；参考 Museum 是「上行允许缺 `v`，给了必须 = 1」的刻意不对称（`../Research/03` §1.2 / E-BRIDGE-05）。这是更严的设计选择，理由待负责人补；实现时按需求默认值从严，降级影响记入 `contracts/bridge.json` 条目。
- `JsonUtility` 分不出「缺字段」与「默认值 false」：对布尔等关键字段做原文存在性检查（E-BRIDGE-07）。
- 八类畸形消息必须整条丢弃并计数，不做「尽量解析」：非 JSON / 缺 `type` / `v` 不符 / 缺必填字段 / 字段类型错 / 未知 `type` / 载荷非对象 / 空字符串。

## 5 消息语义范式（G3-06）

每条消息在契约中必须标 kind，缺省不得生成：

| kind | 含义 | 典型例子 |
|---|---|---|
| 握手 | 两端能力协商 | `bridge.hello` |
| 事实 | 已发生状态，可滞后 | `boot.ready` / `task.entered` |
| 幂等期望值 | 发期望值非 toggle，重复/丢包/重连不漂移 | `app.pause` |
| 申请 | 请求对方决策，不是事实 | `task.request` |
| 命令 | 带 `id`，必须回执 | `task.start` / `step.next` |
| 回执 | 带 `id`，无 `id` 不发 | `command.result` |
| 查询 | 请求快照 | `state.query` |

- 下行按 `type` 保留「最新期望状态」，≥50ms 节流 + 同值去重；上行连续量禁止在 `Update` 每帧发（频率上限写进契约条目）。
- 方向由显式表判定，不靠字符串前缀猜（G3-04；E-BRIDGE-08）。
- [注意] D-08：`bridge.hello` 在需求种子表标「双向」；本文按「`type + dir` 二元组做契约键」处理，方向表里登记两条（详见 `contracts/bridge.json`），handler 注册也按方向分。若负责人改「拆成 `.hello.ack`」则三处同批。

## 6 种子消息表（框架通用语义，名称 [待确认 Q-10]）

业务消息由业务 / 样例按 §9 扩展流程新增，不写进本表。

CLI 通道复用同一词表：`contracts/bridge.json` 每条消息带 `channel`（`web` / `cli` / `both`），CLI 专属消息为 `log.query` / `log.entries`；`command.result` / `error.report` 的 `code` 是**稳定字符串码**（`DECISION.md` `D-20261207-02`，Q-CLI-03），码表与语义见 `cli.md` §9。

| type | 方向 | kind | 载荷 | 丢失后果 |
|---|---|---|---|---|
| `bridge.hello` | 双向（见 D-08） | 握手 | `{protocol, buildId, capabilities[]}` | 按最小能力集 v1 运行 |
| `boot.ready` | Unity → web | 事实 | 无 | 遮罩不解除，必要条件 |
| `data.loaded` | Unity → web | 事实 | `{schemaVersion, dataVersion, source, files[{path, sha256}]}` | 无法运行期证明一致（G2-11） |
| `state.query` | web → Unity | 查询 | 无 | 无快照 |
| `state.snapshot` | Unity → web | 事实 | `{phase, clipId?, taskType?, stepId?, bridge: stats, circuit3d?: snapshot}` | 页面状态滞后，含桥统计与 3D 投影 |
| `task.request` | Unity → web | 申请 | `{clipId, source}` | 3D 内点选无反应；决策权在页面 |
| `task.start` | web → Unity | 命令（带 `id`） | `{clipId}` | 任务不启动；以 `command.result` 回执 |
| `task.entered` / `task.completed` | Unity → web | 事实 | `{clipId, taskType}` | 页面状态滞后；由 EventBus 事件映射导出 |
| `step.enter` / `step.complete` | Unity → web | 事实 | `{stepId, displayId, processIndex, stepIndex, index, total}` | 同上；`stepId` 与 `displayId` 同值（只增不改） |
| `step.next` | web → Unity | 命令（带 `id`） | `{process?, step?, stepId?}` | 带定位信息时必须与当前步一致，否则拒绝并回原因；**跨步跳转改用 `step.jump`** |
| `step.jump` | web / CLI → Unity | 命令（带 `id`） | `{process, step}`（0 基） | 越界拒绝（`unknown_process` / `unknown_step`），不钳制 |
| `process.jump` | web / CLI → Unity | 命令（带 `id`） | `{process}`（0 基） | 同上；落在该进程第一步 |
| `chain.started` | Unity → web | 事实 | `{clipId, processCount, totalSteps}` | 页面没有进度轨 |
| `chain.completed` | Unity → web | 事实 | `{clipId, totalSteps}` | 页面看不到结束态 |
| `process.enter` | Unity → web | 事实 | `{processIndex, processId, titleKey?}` | 进程轨滞后 |
| `hud.panel.show` | Unity → web | 事实 | `{displayId, panelId, contentId, imageId?}` | 卡片不弹；正文由页面按 `contentId` 自取，**永不过桥** |
| `hud.panel.confirm` | web → Unity | 命令（带 `id`） | `{panelId}` | 步骤不推进（可被空格 / CLI 短接） |
| `hud.drag.start` | Unity → web | 事实 | `{displayId, iconId}` | 页面不显示拖拽图标 |
| `interact.drop` | web → Unity | 命令（带 `id`） | `{x, y}`（0..1 归一化） | 拖拽步不推进；Unity 做射线并回 `interact.drop.result` |
| `interact.drop.result` | Unity → web | 事实 | `{ok, targetId?, reason?}` | 页面把图标钉在拖拽态 |
| `quiz.show` | Unity → web | 事实 | `{displayId, questionId}` | 题目不弹；题干 / 选项在内容表 |
| `quiz.submit` | web → Unity | 命令（带 `id`） | `{questionId, selected[]}` | 作答丢失；**判定在 Unity** |
| `quiz.result` | Unity → web | 事实 | `{questionId, correct, answers[]}` | 页面无对错反馈 |
| `app.pause` | web → Unity | 幂等期望值 | `{paused}` | 重复/丢包/重连不漂移 |
| `command.result` | Unity → web | 回执 | `{id, ok, code, message}` | 无 `id` 的命令不回执，避免孤儿消息 |
| `loading.start` / `loading.end` | Unity → web | 事实 | `{reason}` | 失败路径也必须发 `end`，不卡遮罩 |
| `error.report` | Unity → web | 事实 | `{code, message, severity}` | Fatal / Degrade 事件出口 |
| `circuit3d.operate` | cli → Unity | 命令（带 `id`） | `{id, opKind}` | 3D 元件操作不生效；`command.result` 回 `ok` / `bad_param` / `unknown_element` / `unsupported_operation` / `not_ready` |
| `circuit3d.element.added` / `circuit3d.element.removed` | Unity → cli | 事实 | `{id, typeKey}` / `{id}` | 3D 拓扑变化不可观测 |
| `circuit3d.wire.added` / `circuit3d.wire.removed` | Unity → cli | 事实 | `{id, from:{id,pin}, to:{id,pin}}` / `{id}` | 3D 连线变化不可观测 |
| `circuit3d.element.operated` | Unity → cli | 事实 | `{id, opKind}` | 3D 操作生效不可观测 |
| `circuit3d.diagnosis.changed` | Unity → cli | 事实 | `{added[], removed[]}` | 3D 诊断变化不可观测（按 code + 关联身份去重，仅变化时发） |

> 2026-12-07 新增的 14 条（`chain.*` / `process.enter` / `hud.*` / `interact.*` / `quiz.*` / `step.jump` / `process.jump`）由步骤系统落地引入：
> 上行由 `Commen/Bridge/StepBridgeMapper.cs` 从 EventBus 映射，下行注册在同一处；`hud.panel.confirm` / `quiz.submit` / `interact.drop` 的 `channel` 是 `web`（页面专属），
> `step.jump` / `process.jump` 是 `both`（CLI 也有 handler）。本期无 web 页面，上行只落 `Logs/bridge-<date>.jsonl` 并发一条结构化日志。
>
> 2026-12-21 新增的 7 条 3D 电路消息（`circuit3d.operate` + 6 条 `circuit3d.*` 事件）`channel` 为 `cli`（CLI 不支持 WebGL，Q-CLI-05）；载荷类型 `Circuit3dSnapshot` 及其子类型登记在 `contracts/bridge.json` 的 `types`，由 `gen.mjs` 生成到 `web/contracts/index.ts` 与 `CliGen.cs`。`Circuit3dSnapshot` 由 `CircuitView3D.Circuit3DSnapshotBuilder` 单一投影并同步进 `state.snapshot.circuit3d?`（`cli.md` §8）。

## 7 契约源与代码生成（G3-04）

- 机器可读真源：`../../../contracts/bridge.json`。每条登记：`type`、`dir`、`kind`、`channel`（`web` / `cli` / `both`）、`payload` 形状（字段名/类型/必填）、`frequencyLimit`、`producer` / `consumer` / `onLost`、`sinceVersion`、`permission`（G3-10 预留）；命令另加 `requiresId` / `resultType`。错误码枚举在顶层 `errorCodes`（字符串码，`D-20261207-02`）。
- 生成物：C# 常量 + 载荷骨架（放 `Framework.Common`）、TS 联合类型与方向表（放 `web/contracts/`）。
- 门禁：契约条目 ↔ 生成物 ↔ 两端 handler 注册三方比对；只改一端 FAIL（需求 AC-6 / S3-3）。
- 目录落点 `[待确认 Q-07]`：`contracts/` 与 `web/` 在 `Assets/` 之外；当前 `.gitignore` 白名单不含它们（偏差 D-02），落地前须补白名单与 Plastic 忽略链。

## 8 handler 注册表分发（G3-05）

- C# 侧 `IBridgeHandler { Type, Handle(payload) }` + 显式注册表；web 侧同构。
- 重复注册同一 `type + dir` → Fatal；未知 `type` → 丢弃 + 计数 + 留痕。
- 无 handler 的通用任务：G1-04 定为 Degrade（降级为通用展示并告警）；桥未知消息不静默当作成功。

## 9 新增一条消息的标准流程（G3-05 扩展演练）

1. 契约源 `contracts/bridge.json` 增一项（含 §7 全部字段）。
2. 运行生成命令，得 C# 常量 / 载荷骨架、TS 类型（生成物不手改）。
3. 发送端：Unity 经「事件 → 桥」映射表，web 经桥统一发送入口；不直接调 jslib。
4. 接收端：每端加 1 个 handler + 注册处 1 行。
5. 同批更新本文 §6 消息表（谁驱动、载荷为何、落点、降级）。
6. 跑门禁（契约比对、编译、冒烟）。

禁止：新增 native 方法、新增 `SendMessage` 目标方法、改信封 / 分发 / 节流 / 计数代码（需求 G3 完成定义）。

## 10 启动握手、补发与可观测（G3-07 / G3-09）

- Unity 启动链完成且 manifest 已加载 → 发 `boot.ready`；web 在其后补发所有当前期望值；attach 前下行丢弃并计入 `unattached`。
- 两端统计：`BridgeTransportStats { sent, dropped, unattached, malformed, unknown }`，经 `state.snapshot.bridge` 查询；日志用 `Log` 且结构化 `[Bridge] type=... dir=... { ... }`。
- [注意] 本工程 G1-11 要求 `TaskEnteredEvent` / `TaskCompletedEvent` 可见于桥（G3-11）：事件 → 桥由白名单映射表导出，业务代码不直接调 `BridgeEmit`。

## 11 降级矩阵（G3-08，每行须有用例）

| 场景 | 期望行为 |
|---|---|
| 新 web + 旧 Unity | 旧 Unity 对未知下行 `type` 打 Warning 并忽略，退化到改动前 |
| 旧 web + 新 Unity | 新 Unity 不依赖未收到的消息；缺失可选字段按 `null`，不当作 0 |
| 无页面（Editor / PC）或未挂回调 | 走空实现 / 回环，只告警一次，不抛 |
| attach 前下行 | 丢弃并计 `unattached`；`boot.ready` 后 web 补发期望值 |
| 页面崩溃或刷新 | 页面驱动的锁 / 暂停带看门狗，超时自动恢复并告警（超时值在设计文档设定 `[待确认]`） |
| 未知 `type` / 畸形 | 整条丢弃，`unknown` / `malformed` +1，不抛 |
| 桥对象缺失（`SendMessage` 静默失败） | 启动自检打 Error；冒烟用统计暴露 |

## 12 命令权限分级（G3-10，Q-12 可后置）

- 每条下行命令声明 `read` / `control` / `destructive`；契约先预留 `permission` 字段。
- `destructive` 默认拒绝；开启走两段式（先 `dryRun` 返摘要 + `confirmToken`，再带 token 执行）并落审计。
- 未开启时调用 → `command.result` 返拒绝码；开启后无 token 执行 → 拒绝。

## 13 WebGL 出包与发布（G3-13，G3 前置）

- `BuildTools/` 出包入口（[注意] D-06：引用应为纪律 `AGENTS.md` §3.9 / 事实 `pitfalls.md` §5，非架构目录）；压缩设 `Disabled`，除非服务端配 `Content-Encoding`。
- 发布脚本写 `buildStamp`（四件产物一起算）、校验两侧 `schemaVersion`；纯 http 下 AA / `UnityWebRequest` 判据顺序：先排浏览器缓存 → 再排路径 → 再确认产物真换 → 最后才怀疑引擎。
- 桥 / 契约红线补进 `AGENTS.md`（本会话不改，登记待办）。
- Q-02 默认本期出最小 WebGL 样例包；否则 S3-2 无法端到端验证。

## 14 验收映射

| 需求 | 本文位置 |
|---|---|
| G3-01 / G3-02 | §2 / §3 |
| G3-03 | §4（八类畸形消息） |
| G3-04 | §7 + `contracts/bridge.json` |
| G3-05 / S3-1 | §8 / §9 |
| G3-06 | §5 |
| G3-07 | §10 |
| G3-08 / S3-4 | §11 |
| G3-09 | §10 |
| G3-10 | §12 |
| G3-11 | §10 |
| G3-12 | §3 / §7 / §10（loader / bridge / contracts / session / 状态页由 web 实现） |
| G3-13 | §13 |
| S3-2 端到端冒烟 | `bridge.hello` + `boot.ready` → `state.query`/`state.snapshot` → `data.loaded` 一致 → `task.start`/`command.result`/`task.entered` |

## 15 参考来源

- 需求：`../raw-requirement.md` G3 全节、种子消息表、降级矩阵、新增消息流程、S3-1~S3-4。
- 调研：`../Research/03-参考项目-web通讯与资产.md` §1/§5；`../Research/Excerpts/03-web桥与资产.md` E-BRIDGE-01~38（逐字原文）。
- 偏差：`../Review/01-raw-requirement-deviation.md` D-03 / D-06 / D-08 / D-09 / D-10。

## 16 待裁决项

| 编号 | 事项 | 本文默认值 |
|---|---|---|
| Q-10 | 桥三名与消息命名 | `Bridge` / `OnBridgeMessage` / `window.__frameworkBridge` |
| D-08 | `bridge.hello` 双向的形状 | `type + dir` 二元组做契约键 |
| D-09 | `v` 对称严格 vs Museum 不对称容忍 | 对称严格（给了必须 = 1） |
| D-03 | 真源双主 | 本文人类可读、JSON 机器可读，门禁比对 |
| Q-12 | 命令权限分级是否进本期 | 可后置，契约预留 `permission` |
| Q-07 | 目录落点 / 通道 | `web/` `contracts/` 在 `Assets/` 外，待补白名单（D-02） |
