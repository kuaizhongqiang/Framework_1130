# 步骤机契约（进程 → 步骤 → 动作槽 + 条件）

读者：AI / 人
类型：契约事实源（状态机、进程层、寻址、条件开集、打断、跳转、事件、校验归属）
权威：本文件是步骤**运行期语义**的唯一真源；结构与编辑模型见 `step-demo.md`，字段形态见 `data-schema.md`
状态：2026-12-07 v2（进程层补回 + 索引寻址 + 动作槽；替代同日 v1 的「只有 steps[]」形态）
依赖：`../raw-requirement.md`（需求真源：G1-12）、`data-schema.md`、`key-naming.md`、`../DECISION.md`、`../architecture.md`

---

## 1 条件开集与动作槽

### 1.1 条件（Waiting 只等条件，恰好 1 个）

| 条件 id | 常量 | 等待什么 | 载荷 |
|---|---|---|---|
| `observe` | `StepConditionIds.Observe` | 固定时长（`WaitSeconds`，**必须 > 0**；用注入时钟累加） | 步骤字段 `WaitSeconds` |
| `operate` | `Operate` | 外部推进请求（桥 `step.next` / 热键 / 宿主调用） | 无 |
| `quiz` | `Quiz` | 作答正确（`QuizUiCondition`：发 `quiz.show` + 等 `AnswerQuiz`；空格/CLI 可短接） | `questionId` |
| `click` | `Click` | 3D 目标被点中（`ClickCondition`，订阅 `GlobalInteractionEventData`） | 组件引用 `clickTarget` |
| `drag.world` | `DragWorld` | 在源物体按下、落到目标物体上抬起（`DragWorldCondition`，比较 `Up` 事件的 `Target`） | 两个 `InteractiveBase`：`dragSource` + `dragTarget` |
| `drag.ui` | `DragUi` | web 报归一化落点后由 Unity raycast 命中（**M7 实现，当前未提供**） | `dragTarget` + `iconId` |
| `area` | `Area` | 胶囊体中心进入区域包围盒（`AreaCondition`，逐帧判 `bounds.Contains`） | `areaTrigger` + `areaPlayer` |
| `hud` | `Hud` | 界面卡确认（`HudCondition`：发 `hud.panel.show` + 等 `ConfirmPanel`） | `panelId` / `contentId` / `imageId` |

**硬规则**：所有条件的 `Waiting` 必须走 `StepConditionBase.WaitUntilOrForceComplete`，因此**任何一个 Waiting 步都能被一次推进请求或一次跳转立即短接**（M2 用例 `StepProcessTests.Waiting_OneRequestAdvancesExactlyOneStep` 锁死）。

开集规则（C-05）：
- 合法性唯一判据 = `IStepConditionProvider.Supports(kind)`；默认 provider 走 `StepConditionRegistry.Contains(kind)`。
- 宿主可用 `StepDirector.RegisterCondition(kind, factory)` 注册自定义 kind（**每次 Begin 重建注册表**，覆盖同名，避免重复注册被拒导致静默失效）。
- 未注册 → **Fatal**，`Log.Error` 一次并停链；不降级为「立即完成」。
- 预制体装配走 `IStepConditionProvider`：组件创建实例并注入引用；合法性仍先过 `Supports`。

### 1.1.1 交互驱动与消息中枢（M4）

- **交互条件不自己读输入**：`InteractiveManager` 每帧射线拾取并发布 `GlobalInteractionEventData`（Down/Up/Click/Enter/Exit/Move），条件只订阅总线。好处：条件可在 EditMode 用「发一条事件」驱动，不需要 Play 与真实鼠标。
- **3D 拾取只有一处实现**：`InteractiveManager.PickInteractive()`（主相机 + `Physics.Raycast` + 命中物自身 `GetComponent<InteractiveBase>` + `IsInteractable` 过滤）。条件、桥、后续 UI 拖拽落点判定一律调它，**禁止再写第二份射线**——两份射线的层遮罩/距离/父级查找口径一旦不同，点击与拖拽会互相打架。
- **拾取的六道前置**（对齐参考实现 `GlobalInteractiveMgr.CoreDetect`，少一道就出坑）：
  1. `isInit` 门禁：相机未就绪不射线；
  2. 鼠标静止且无按键时**不射线**（省每帧 Raycast；代价：物体在静止光标下移动要等下次输入才更新）；
  3. 指针被界面挡住时暂停拾取并清悬停态——本工程 UI 全在 web，等价物是 `SetPointerBlocked(bool)`，由桥（M7）或宿主在面板打开时置位；
  4. `InteractiveBase.IsInteractable` 为 false 等同「没被点到」（运行期可切，步骤可据此禁用目标）；
  5. 只查**命中 Collider 自身**的组件，不向父级查找（避免点到装饰子物体也算命中）——交互组件必须与 Collider 同物体；
  6. 命中/按下/抬起/双击/移动都要派发给物体自身的 `OnMo*`，否则物体高亮与业务钩子永不触发。
- **与参考的两处有意差异**：① `Click` 要求「按下与抬起落在同一物体」（参考无此闸，但它没有 3D 拖拽条件；我们有，不区分就会让「拖到目标松手」误触发目标上的点击步）；② 双击只发事件，demo 不消费。
- **界面消息走 `StepMessageHub`**：条件发 `StepMessageEvent`（只带 id），界面确认走 `StepMessageHub.ConfirmPanel` / `AnswerQuiz`。M7 只需把这两个方向接到桥，条件代码零改动。
- **订阅生命周期**：订阅放 `Prepare`、退订放 `Complete` 与 `Reset`；被跳过的步只走 `Forward`，不会留下悬挂订阅。
- `drag.ui` 与 `fps`（相机模式）分别在 M7 / M5 落地；当前对这两个 kind 的装配会因「provider 不支持」判 Fatal。

### 1.2 动作槽（`IStepAction`）

| 时机 | 方法 | 说明 |
|---|---|---|
| 进入该步（Prepare） | `Prepare()` | 显隐 OnEnter / 动画起播 / 机位激活 / 模式切换 |
| 离开该步（Complete） | `Complete()` | 显隐 OnExit / 动画收尾 |
| 前缀快进 | `ApplyFinalState()` | **摆到「该步 Complete 之后」的场景态** = `Prepare` 的 Enter 槽 **+** `Complete` 的 Exit 槽都生效（漏 Enter 槽会让「进入该步隐藏罩子」在跳转后失效） |
| 回滚 | `RestoreInitial()` | 回到初始快照；跳转前对全部动作槽**逆序**调用 |

- 四个方法**全部同步**（禁止在动作槽里等动画）：跳转成本必须与距离线性且可预测。
- 三者互不调用：`Forward()` 只碰条件内部状态，`ApplyFinalState()` 只碰场景对象。
- 需要等待表现的（等动画播完）属条件职责，用 `observe` 或条件内部 predicate。

四类槽（预制体字段见 `step-demo.md` §4.2，实现见 `Commen/Steps/Actions/`）：

| 槽 | Prepare | Complete | ApplyFinalState | RestoreInitial |
|---|---|---|---|---|
| 显隐 `VisibilityAction` | Enter 槽显隐 | Exit 槽显隐 | = Complete（Exit 槽） | 回初始 `activeSelf` |
| 动画 `AnimationAction` | Enter 动画从 0 播 | Exit 动画从 0 播 | 两槽都摆到末帧 | 回初始状态与归一化时间 |
| 机位 `CameraShotAction` | 只激活本步机位 | 保持 | 本步机位活跃 | 回初始启用态 |
| 模式 `StepCameraModeAction` | 切 Animated/Fps | 保持 | 目标模式 | 回 Animated（规定视角是默认态） |

- 装配顺序固定为「显隐 → 动画 → 机位 → 模式」：模式切换会开关输入控制器，必须排在机位之后，否则控制器在旧机位上先响应一帧。
- 模式槽通过 `RuntimeServices.CameraMode`（由 `CameraManager` 装配）调用，不直接抓单例：EditMode 才能注入假实现。

---

## 2 结构与寻址

```
clip（预制体实例）→ processes[]（进程）→ steps[]（步骤）
```

| 项 | 规则 |
|---|---|
| 采集顺序 | 直接子物体遍历，按 `childIndex` 升序；未挂组件的子物体忽略但仍参与排序（插空物体不错位）；含未激活节点 |
| 进程 id | 非空、点号分层小写 key（`p01` 或 `demo.p01`），本 clip 内唯一 |
| 步骤寻址 | **`(processIndex, stepIndex)` 双下标**；对外另给全链扁平下标 `CurrentIndex` |
| 展示 id | 运行时派生 `displayId = "<clipId>.pNN.sMM"`（1 基两位）；只用于日志/事件/桥，**不是数据字段** |
| 排序即 id | 插入/拖动步骤会改变其后所有 displayId；脚本断言请用 `(p,s)` |

状态机（每步）：

```
Prepare ──► Waiting ──► Complete ──┐
   │            │            │      │
   │推进/跳转    │推进/跳转    │      │ 末步
   ▼            ▼            ▼      ▼
 Complete    跳转消费      Complete  Idle + AllCompleted
```

| 阶段 | 进入 | 退出 | 副作用 |
|---|---|---|---|
| `Prepare` | 进入某步 | 动作槽 `Prepare()` + 条件 `Prepare()` 结束 | 发 `ProcessEntered`（进程变化时）、`StepEntered`（在 Waiting 之前） |
| `Waiting` | Prepare 结束 | 条件 predicate / 推进请求 / 跳转请求 | 无 |
| `Complete` | Waiting 因 predicate 或推进退出 | 动作槽 `Complete()` + 条件 `Complete()` 结束 | 发 `StepCompleted` |
| `Failed` | 校验失败 / 条件 `ReportError` / 动作槽抛异常 | —（停链） | 发 `StepFailed`，只发一次 |

- `Load` 一次性校验 + 创建全部条件实例；任一失败整链 `Failed`（不进 Prepare），并清空已建实例。
- `JumpTo` 复用同一批实例，跳转前 `ResetAll()`。
- 空进程 / 空步骤为 **Fatal**（§6）。
- 进入每一步前 `StepConditionContext.BeginStep()`：清推进标志**与**跳转标志（跳转请求已由 runner 用 pending 字段捕获）。

---

## 3 打断与短接

唯一通道：`IStepConditionContext.IsCompletionRequested` / `IsJumpRequested`；条件基类 `WaitUntilOrForceComplete` 同时检查两者。**所有 Waiting 阻塞点必须走这个原语**。

- 定义：**打断 = 让当前阶段的剩余等待立即返回，不从中段跳出**；已进入的路径照常执行完。
- `Waiting`：predicate / 推进 / 跳转三者任一即可退出。
- `Complete`：本期 Complete 无等待，但模板仍按可短接编写；`Waiting→Complete` 时清单次推进标志，Complete 只响应该阶段自己的请求。
- `Prepare`：不是阻塞点；此期间的推进请求记为 pending，进 Waiting 后立即生效。
- `Reset()`：清条件自身状态，不退订事件。
- **一跳一转**：一次推进请求只让一步 `Completed` 恰 +1（不得推两步）。

---

## 4 推进、跳转与结果码

### 4.1 入口

| API | 语义 |
|---|---|
| `RequestNext()` / `Next` / `Skip` / `Complete` | 语义等价：让当前 Waiting 退出 |
| `RequestNext(expectedDisplayId)` | 带防错步校验：与当前 displayId 不等则 `step_mismatch` |
| `RequestNext(p, s)` | 同上，但用双下标比对 |
| `JumpTo(p, s)` / `JumpTo(displayId)` | 跨进程跳；越界**拒绝**（不钳制） |
| `JumpToProcess(p)` | 跳到该进程第一步 |
| `NextProcess()` / `PrevProcess()` | 下一 / 上一进程的**第一步** |
| `PrevStep()` | 同进程上一步；进程首步 → 上一进程末步；第 0 进程第 0 步 → `at_start` |

### 4.2 结果码（`StepAdvanceCodes`）

| 码 | 触发 |
|---|---|
| `ok` | 已受理 |
| `step_mismatch` | 期望步与当前步不符 |
| `unknown_step` | 步骤下标越界 / displayId 不存在 |
| `unknown_process` | 进程下标越界 / `NextProcess` 越过末进程 |
| `at_start` | 已在链首（无上一步 / 无上一进程） |
| `chain_failed` | 链 `Failed` 或已被 `Abort`（与「没启动」区分，便于 CLI 判故障） |
| `not_running` | 未启动 / 已结束 |

拒绝一律 `Log.Warning`（不进 Error），且**不改变状态、不发事件**。

---

## 5 跳转与前缀快进

**核心：状态是「重放」出来的，不是「存」出来的。** 全链不保存运行期快照，撤销副作用的唯一手段是
「归零 → 按前缀重放到终态」。这与四个参考工程一致（VRF 全仓无状态记录器；StepSystem 的 `InitialStateRecorder` 被整段注释掉）。

三段式（顺序不可换）：

1. **归零**：`ResetAll()`（条件 `Reset` + 清标志）→ 全部动作槽 `RestoreInitial()`（**逆序**）。
2. **前缀重放**：严格前缀 `(p<tp) || (p==tp && s<ts)` 升序 `Forward()` + `ApplyFinalState()`，同步、不播、不发事件。
3. **目标执行**：从目标步起走完整的 `Prepare → Waiting → Complete`。

| 点 | 口径 | 为什么 |
|---|---|---|
| `JumpTo` 的形态 | 只置 `(p,s)` 请求（后者胜）+ `IsJumpRequested`，由 `RunAll` 在**下一个检查点**消费 | 参考实现用 `StopCoroutine + StartCoroutine` 同步抢占；我们用标志位，好处是当前步能走完 `Complete` 的退订，不硬杀协程（硬杀要靠 Reset 的防御性退订兜底） |
| `RunStep` 检测到跳转 | 直接结束当前步，**不发 `StepCompleted`** | 被跳过的步不该有"完成"语义 |
| 归零粒度 | **全量**（所有步的动作槽都回初始，含目标之后的步） | 否则回跳会残留后面步的显隐/姿态 |
| 快进粒度 | **严格前缀**，按步升序；后写覆盖先写（"最后一步赢"） | 与正序跑完的终态一致 |
| `ApplyFinalState()` 定义 | 该步 `Complete` 之后的状态 = `Prepare` 的 Enter 槽 **+** `Complete` 的 Exit 槽都生效 | 若只应用 Exit 槽，`hideOnEnter`（进入时隐藏罩子）在跳转后永不生效 |
| 事件 | 前缀阶段**静默**；目标步照常发 `StepEntered/Completed`；进程变化发 `ProcessEntered` | 页面轨不能因为快进而刷事件 |
| 失败 | 归零或补前缀任一环节报错即 `Failed` 停链 | 不带着半套场景态进目标步，否则演示"看起来绿但不可解释" |

边界：

- 跳转到当前步 = **重跑**（`observe` 从 0 重新计时，不是续跑）；参考实现同样无短路。
- 越界（p 或 s）= **拒绝**（`unknown_process` / `unknown_step`），**不钳制**。VRF 用 `Mathf.Clamp` 静默钳到边界，是已知坑，不学。
- 连按两下 = **后者覆盖**（单槽 + `_pendingSeq`）；StepSystem 是"先到者胜"，Timeline 与 VRF 是后者覆盖。
- 末步跑完发 `AllCompleted`，**每个 run 一次**；结束后再 `RequestNext` 返回 `not_running`，不补发事件。
- 链结束后仍允许 `JumpTo` / `PrevStep`（宿主重新驱动协程），`AllCompleted` 按 run 计数不重复。

### 5.1 动画槽的重放语义（最容易踩）

| 时机 | 对 Animator 做什么 | 为什么 |
|---|---|---|
| `Prepare` / `Complete` | `speed=1` → `Play(hash, 0, 0)` → `Update(0)` | 正常播放 |
| `ApplyFinalState` | **先** `speed=0` **再** `Play(hash, 0, 1)` → `Update(0)`，**保持 0** | 只摆末帧不冻结的话，带 `Has Exit Time` 的过渡会在下一帧把状态切走，物体从 B 又跑掉。顺序反过来时，那一帧里过渡可能已经触发，`Update(0)` 求值到的是下一个状态的首帧 |
| `RestoreInitial` | **优先重放配置的 `initialStateName` 的第 0 帧并冻结**（`speed=0`），没有配置才用装配快照，两者都没有则只冻结 | ① 装配发生在 Play 早期，Animator 可能还没播任何状态，快照会整个缺失；② **回滚若设 `speed=1`，它会自己把动画播完**（实测跳回动画步之前，阀门反而转开了 90°） |

`AnimatorStateInfo.normalizedTime` 不可用于判进度（VRF `StructureRoomDynamicMgr.cs:41-43` 实测：刚 Play 的下一帧读到的是上一个状态的累计值，非循环状态不给 1 封顶）。我们只用它做定位，不做判定。

---

## 6 事件与日志

| 事件 | 载荷 | 时机 |
|---|---|---|
| `StepChainStartedEvent` | `ClipId` / `ProcessCount` / `TotalSteps` | 每个 run 开始一次 |
| `ProcessEnteredEvent` | `ClipId` / `ProcessIndex` / `ProcessId` / `TitleKey` | 进入某进程（首个步骤执行前），每进程一次 |
| `ProcessCompletedEvent` | `ClipId` / `ProcessIndex` / `ProcessId` | 离开某进程（末步完成后），每进程一次 |
| `StepEnteredEvent` | `ClipId` / `StepId`(=displayId) / `DisplayId` / `Index` / `Total` / `ProcessIndex` / `StepIndex` | Prepare 结束、Waiting 之前 |
| `StepCompletedEvent` | 同上 | Complete 结束之后 |
| `StepFailedEvent` | 同上 + `Message` | 失败停链，只发一次 |
| `AllStepsCompletedEvent` | `ClipId` / `Total` | 每个 run 末步完成之后一次 |

- 全部为 `class`（`EventBus<T> where T : class`），载荷只用值类型与字符串，**不带对象引用**。
- 旧 ctor（只有扁平信息）保留，旧消费者继续读 `StepId`（= displayId）；新消费者读 `ProcessIndex` / `StepIndex` / `DisplayId`。
- 事件只在 `runId` 匹配时发布（`Begin` 重入时旧协程漏发的信号被丢弃）。

日志分工（C-03 `[类名] 描述 { key=value }`）：

| 产生方 | 记录 |
|---|---|
| `StepRunner` | 进程进入/完成、步骤进入/完成、链结束 |
| `StepRunner.Fail` | 失败（一次故障只报一次 Error） |
| `StepRunner` | 请求被拒（Warning） |
| `StepDirector` | 链启动 / 启动失败 |

---

## 7 校验与报错归属

`StepValidator.Validate(session, file, clipId, processes, canCreate)`：

| 规则 | 级别 |
|---|---|
| 进程列表非空、每个进程步骤非空 | Fatal |
| `ProcessId` 非空、合法 key、本 clip 内唯一 | Fatal |
| `kind` 非空且 `canCreate(kind)` | Fatal |
| `TitleKey` 非空且合 key 形态（无中文、无空白） | Fatal |
| `observe` 的 `WaitSeconds > 0` | Fatal |
| 同一会话重复装载同一 displayId | Fatal（`Load` 前 `Reset` 会话，故同一 clip 可重复 Begin） |
| 文案 key 悬空 | 宿主职责（`StepBinder` / 编辑器），本类不查 |

报错归属：`StepRunner.Load` 是唯一 Error 产生方（校验失败 / 条件创建失败）；`StepDirector.Begin` 失败只返回 `false`，不重复打日志；推进被拒是 Warning。

---

## 8 边界

- **只保留一套 step 契约**（P2）：旧的 `Components/Steps/*`、`Interfaces/IStep`、`Models/StepDefinition|StepParam`（2026-12-07 v2 起改由 `Commen/Steps/Definitions/` 承载）、`StepConstant` 旧条件 id 全部不存在第二套。
- 步骤机**不直接碰场景对象**：显隐/动画/相机/UI 一律经 `IStepAction`（动作槽）与条件实现；状态机本身只认 `(p,s)`、条件实例与动作槽接口。
- **数据绑定不进框架程序集**：`StepDefinition` / `StepProcessDefinition` 由 `StepBinder` 从预制体生成（M3）；框架不引用预制体类型。
- 不接桥（M7）、不接数据装配（G1-07）：`StepRunner` 只接受已装配好的 `IReadOnlyList<StepProcessDefinition>`。
- 程序集落点：纯逻辑与接口在 `Framework.Common.Steps`；宿主 `StepDirector` 在 `Framework.Common.Managers`；模型在 `Commen/Steps/Definitions`（`Framework.Models` 保持零依赖）。
- **`StepDirector` 是场景级静态单例**：不自动创建、不 `DontDestroyOnLoad`、随场景销毁；不参与 7 个管理器的等待链。

---

## 9 已定项与后续

| 项 | 结论 | 依据 |
|---|---|---|
| 进程层 | 补回（`StepProcessDefinition` + 双下标 + 5 个跳转 API） | 负责人 2026-12-07 拍板 |
| `stepId` 字段 | 删除；改运行时派生 `displayId` | 同上（索引寻址） |
| 动作槽 | 四类槽 + `IStepAction` 四方法 | 参考实现「一步 = 动作组 + 1 条件」 |
| 结果码 | 新增 `unknown_process` / `at_start` / `chain_failed` | M2 边界矩阵 |

后续接入点：
- 桥（M7）：`step.next` / `step.jump` / `process.jump` 下行 → 对应 API；`StepEntered/Completed`、`ProcessEntered/Completed` → 上行。
- 预制体装配（M3）：`StepBinder` 遍历层级 → `StepProcessDefinition[]`；条件由组件创建（`IStepConditionProvider`）。
- CLI 快照（M7）：`stepId` 键保留 = displayId，新增 `processIndex` / `stepIndex` / `displayId` / `processDisplayId`。
