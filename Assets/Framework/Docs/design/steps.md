# 步骤机契约（G1-12 最小步骤模型）

读者：AI / 人
类型：契约事实源（步骤机状态机、条件开集、打断、跳转、事件、校验归属）
权威：本文件是步骤**运行期语义**的唯一真源；步骤字段形态在 `data-schema.md` §4.4，`stepId` 命名与校验规则在 `key-naming.md` §1/§4，两者不在本文件复述
状态：2026-12-07 建立（依据需求 G1-12 / S1-4、Q-08 默认「步骤系统进本期」、审核后定案的 P2/P3/P6/P7）
依赖：`../raw-requirement.md`（需求真源）、`data-schema.md`（字段）、`key-naming.md`（命名与正则）、`../architecture.md`（程序集分层）、`../Research/02-参考项目-任务与数据.md` §2（参考实现）

## 1 条件开集与载荷

| 条件 id | 常量 | 等待什么 | 载荷 |
|---|---|---|---|
| `observe` | `StepConditionIds.Observe` | 固定时长（`param.waitSeconds`，秒；用注入时钟的 `DeltaTime` 累加） | **必填**：`param.waitSeconds > 0`；缺失或 `<= 0` 为 Fatal |
| `operate` | `StepConditionIds.Operate` | 外部推进请求（桥 `step.next` / 调试热键 / 宿主调用）；不读 `param` | 无 |
| `quiz` | `StepConditionIds.Quiz` | 判定结果回传（同 `operate` 的推进通道，语义上是「答题判定完成」）；不读 `param` | 无 |

开集规则（C-05）：
- 合法性的唯一判据是**注册表里能创建出实例**（`StepConditionRegistry.Create(kind) != null`）。`StepConditionIds` 只登记框架内置三个，**不构成白名单**；宿主与测试可以注册自定义 id。
- 未注册 id：**Fatal**，`Log.Error` 一次并停链；不得当作「立即完成」降级（参考实现 0802/VRF/Rehab 都静默降级成 `ConditionDefault`，本工程反着做）。
- 重复注册同一 id：拒绝后者，计数 +1；不抛异常、不覆盖前者。

`param` 的字段由条件自行解释；本期只定义 `waitSeconds`。其它 kind 若在 `param` 里写字段而 C# 模型没有对应成员，`JsonUtility` 会**静默丢弃**（不报错），属已知限制。

## 2 状态机与实例生命周期

```
Idle ──Load 成功 + 进首步──► Prepare ──► Waiting ──► Complete ──┐
  │                                   │        │                │
  │Load 失败                           │推进    │跳转             │末步
  ▼                                   ▼        ▼                ▼
Failed ◄────────────────────────── Complete  跳转消费        Idle + AllStepsCompleted
```

| 阶段 | 进入条件 | 退出条件 | 副作用 |
|---|---|---|---|
| `Prepare` | `Load` 成功；`RunAll` 进入某步 | 条件 `Prepare()` 迭代器结束 | 发 `StepEntered`（**在 Waiting 之前**） |
| `Waiting` | `Prepare` 结束 | 条件 predicate 成立，或收到推进请求，或收到跳转请求 | 无 |
| `Complete` | `Waiting` 因 predicate / 推进请求退出 | 条件 `Complete()` 迭代器结束 | 发 `StepCompleted` |
| `Failed` | `Load` 校验失败；运行期条件 `ReportError` | —（停链） | 发 `StepFailed`，只发一次 |

实例生命周期：
- `Load` 时**一次性创建全部 `steps` 的条件实例**（按 `kind` 从注册表取），任一失败即整链 `Failed`（不进 `Prepare`）。不允许「走到第 N 步才发现未知 kind」的半途崩。
- `JumpTo` 复用同一批实例，不用重建；跳转前对全部实例 `Reset()`。
- 空 `steps[]`（0 步）为 **Fatal**（`data-schema.md` §4.4 已把 `steps` 定为必填，空数组视为无意义数据）。
- 进入每一步之前调 `StepConditionContext.BeginStep()`：清 `IsJumpRequested`、把 `Prepare` 期收到的推进 pending 转为生效，避免上一步请求泄漏到下一步。

## 3 打断与短接

唯一通道（不许第二套）：
- `IStepConditionContext.IsCompletionRequested`：推进 / 短接信号。
- `IStepConditionContext.IsJumpRequested`：跳转信号。
- 条件基类 `WaitUntilOrForceComplete(Func<bool> predicate)` 内部同时检查 predicate 与这两个标志；**所有 Waiting 阻塞点必须走这个原语**，条件自己写 `while` 就「打不断」。

定义：**打断 = 让当前阶段的剩余等待立即返回，不从中段跳出**。已进入的代码路径（`OnPrepare` / `OnWaiting` 的清理、`OnComplete` 的收尾）仍要执行完；不存在「迭代器中间被掐断」的情况。

阶段差异：
- `Waiting`：predicate 成立、推进请求、跳转请求三者任一即可退出。
- `Complete`：本工程 Complete 无动画、无阻塞等待，因此**没有可短接的等待点**；模板仍按可短接编写（未来加收尾等待时不必改契约），并用测试锁死「Complete 阶段收到推进请求不丢失、不重复推进」。
- `Prepare`：不是阻塞点。此期间收到的推进请求只记为 pending，进入 `Waiting` 后立即生效（避免半初始化状态被跳过）。

`Reset()`：清条件自身状态，不做事件退订（数据级条件不订阅任何东西）。

## 4 推进与结果码

`Next` / `Skip` / `Complete` 三个入口**语义等价**（G1-12 原话），实现上都是 `RequestNext`。

| 结果码 | 常量 | 触发 |
|---|---|---|
| `ok` | — | 请求已受理 |
| `step_mismatch` | `StepAdvanceCodes.StepMismatch` | 调用方给了 `expectedStepId` 且与当前步不符（防错步，对齐桥 `step.next`） |
| `unknown_step` | `StepAdvanceCodes.UnknownStep` | `JumpTo` 的目标 `stepId` 不在本链 |
| `not_running` | `StepAdvanceCodes.NotRunning` | `Lifecycle` 为 `Idle` 或 `Failed` |

返回值形态：`StepAdvanceResult { bool Ok; string Code; string Message; }`。返回 `false` 时同时 `Log.Warning`（不进 Error，避免一次用户误操作变成故障告警）。

`expectedStepId` 缺省值（null / 空）只供测试与调试热键使用；桥入口**必须**带 `stepId`。

## 5 跳转与前缀快进

- `JumpTo(stepId)` 只置 `IsJumpRequested`，不直接改索引。**正在 `Waiting` 的条件会因该标志立即退出**——这是跳转能生效的前提（若只在 `RunAll` 外层检查，嵌套迭代器会一直等到条件自然结束）。
- `RunStep` 检测到 `IsJumpRequested` 时直接结束当前步，**不发 `StepCompleted`**（用户主动跳走，不是「完成」）。
- `RunAll` 在本步结束后消费跳转：`ResetAll()`（全部条件 `Reset` + 清标志）→ 目标之前的每一步 `Forward()` → 从目标索引继续。
- `Forward()`（前缀快进）只**重建「已完成」状态**，不发 `StepEntered` / `StepCompleted`。本期无条件持有场景对象，默认实现 = `Reset()` + 零让帧。
- 跳转代价与距离成正比（全量归位 + 前缀快进），与 0802/VRF/Rehab 一致。
- 指引末步跑完时发 `AllStepsCompleted`，**只发一次**（修 Rehab `JumpTo` 不收尾的缺陷）。

## 6 事件与日志

| 事件 | 载荷 | 时机 | 丢了会怎样 |
|---|---|---|---|
| `StepEnteredEvent` | `ClipId` / `StepId` / `Index` / `Total` | `Prepare` 结束、进入 `Waiting` 之前 | 页面轨滞后一步 |
| `StepCompletedEvent` | 同上 | `Complete` 结束之后 | 页面轨不推进 |
| `StepFailedEvent` | 同上 + `Message` | `Load` 失败或运行期 `ReportError` | 页面停在遮罩里 |
| `AllStepsCompletedEvent` | `ClipId` / `Total` | 末步 `Complete` 之后（含跳转到末步后正常跑完） | 页面不知道流程结束 |

- 4 条事件**必须是 `class`**（`EventBus<T> where T : class` 约束），载荷只用值类型与字符串，**不许带对象引用**（参考实现的事件载荷带 `StepHandler`，全工程 0 订阅）。
- 前缀快进不发事件；跳转不产生 `StepCompleted`。

日志分工（C-03 的 `[类名] 描述 { key=value }`）：

| 产生方 | 记录什么 | 样例 |
|---|---|---|
| `StepRunner` | 状态事实 | `[StepRunner] 步骤进入 { clipId=demo.intro.c1, stepId=demo.intro.c1.s01, index=0, total=3 }` |
| `StepRunner` | 失败 | `[StepRunner] 步骤链失败 { clipId=..., stepId=..., reason=... }` |
| `StepDirector` | 编排事实 | `[StepDirector] 步骤链启动 { clipId=..., steps=3 }` |

## 7 校验与报错归属

校验规则引用 `key-naming.md`（R4 形态 / R5 前缀一致性 / R10 全局唯一）与 `data-schema.md` §4.4，本文件不复制正则。

- `stepId` 全局唯一：用 `StepValidationSession` 记录 `stepId → 首次出现位置`，**跨 clip 也查**；重复时报错须指出重复值与首次出现位置（`key-naming.md` §3 负例 7 的消息格式）。
- `kind`：非空且 `registry.Create(kind) != null`。
- `titleKey`：非空且合 R3 / R6 / R7 形态。**i18n 悬空（R11）本期不查**——G1-08 的全量引用校验随 `DataManager` 落地，届时在此补一行。
- `observe` 的 `param.waitSeconds`：缺失或 `<= 0` 为 Fatal。
- 空 `steps[]`：Fatal。

报错归属（**一次故障只报一次 Error**）：
- `StepRunner.Load` 是唯一 Error 产生方（校验失败、条件创建失败、`kind` 未注册）。
- `StepDirector.Begin` 失败时只发 `StepFailedEvent` 并返回 `false`，不重复打日志。
- 推进被拒（`step_mismatch` 等）是 `Warning`，不是 Error。

错误信息格式沿用 `data-schema.md` §6：`<文件>#<JSON 指针路径>`，步骤相关写 `clips/<clipId>.json#/steps/<i>/stepId` 等。

## 8 边界

- **只保留一套 step 契约**（P2，2026-12-07 拍板）：旧 `Components/Steps/*`（`StepManager` / `StepHandler` / `ProcessingHandler`）、`Interfaces/IStep`、`Models/StepData` / `ConditionData` / `AnimatorStructure`、`Commen/Constants/StepConstant` 的旧条件 id 已移除，不存在「场景组件通道」与「数据通道」两套。`StepUIConstant`（面板 id 常量）保留，但与步骤条件无关。
- 步骤机**不碰场景对象**：不做显隐、动画、音视频、相机、prefab 镜像；这些属后续任务层/展示层，接入时通过条件实现扩展，不改本契约的状态机。
- 不接桥（G3）、不接 UI（Q-01）、不接数据装配（G1-07）：`StepRunner` 只接受已装配好的 `IReadOnlyList<StepDefinition>`；桥与装配只通过 `StepDirector.RequestNext` / `Begin` 两个入口对接。
- 程序集落点：纯逻辑与接口在 `Framework.Common.Steps`，宿主 `StepDirector` 在 `Framework.Common.Managers`，数据模型在 `Framework.Models`。`Framework.Interfaces` 保持零依赖（偏离 `raw-requirement.md` 交付物建议「接口 → `Framework.Interfaces`」，已登记 `../Review/01` D-14）。
- **`StepDirector` 是场景级静态单例，不是全局管理器**：继承 `SingletonBase`（`MonoBehaviour` + `isInit` / `DelayInit`），静态 `Instance` 指向宿主场景里放置的那个实例；**不自动创建、不 `DontDestroyOnLoad`、随场景销毁清空**。因此它不参与 C-02 的 7 个全局管理器等待链，也不出现在 `SingletonGlobalMgr<T>` 的常驻集合里。宿主未放置时 `Instance` 为 null，调用方须判空；`Begin` 内部 `EnsureRegistry()` 兜底初始化，不依赖 `Start` 已跑。

## 9 已定项与后续

| 项 | 结论 | 依据 |
|---|---|---|
| 旧资产 | 移除，只保留一套 step | 负责人 2026-12-07 指令（P2） |
| `observe` 载荷 | 必须显式 `waitSeconds > 0` | 本文件 §1（P3，AI 定） |
| Complete 可短接 | 允许 | 本文件 §3（P6，AI 定） |
| 构建期校验脚本 | 本期不做第三入口，等 Q-07 | 本文件 §7（P7，负责人批准） |

后续接入点（不在本期）：
- 桥：`step.next` / `step.jump` 下行 → `StepDirector.RequestNext` / `JumpTo`；`StepEnteredEvent` / `StepCompletedEvent` → 上行 `step.enter` / `step.complete`（G3-11 映射表）。
- 装配：`DataManager` 校验整份 `clips/<id>.json` 后把 `steps[]` 交给 `StepDirector.Begin`；`StepValidationSession` 由 `DataManager` 持有（跨 clip 唯一）。
- `task-types.json` 的 `stepped` archetype：由任务层调用 `Begin`，不新增步骤语义。
