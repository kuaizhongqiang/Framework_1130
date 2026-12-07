# Commen/Steps —— 步骤机（G1-12）

读者：AI / 人
类型：代码目录说明
权威：本目录职责边界；语义真源是 `../../Docs/design/steps.md`，字段真源是 `data-schema.md` §4.4
状态：2026-12-07 建立（P2：旧 `Components/Steps/*` 已移除，只保留这一套 step）
依赖：`../../Docs/design/steps.md`、`key-naming.md`、`Framework.Models.StepDefinition`

## 1 职责

纯 C# 步骤机：状态机、条件开集、校验、推进与跳转。**不碰场景对象**（不做显隐 / 动画 / 相机 / prefab 镜像），不接桥、不接 UI、不做数据装配（`DataManager` 落地后由它把 `steps[]` 交给 `StepDirector.Begin`）。

| 文件 | 职责 |
|---|---|
| `IStepCondition.cs` | 条件契约 + `IStepClock` + `IStepConditionContext` |
| `StepConditionContext.cs` | 上下文唯一可变实现（推进/跳转标志、失败列表） |
| `UnityStepClock.cs` | 运行期时钟（`Time.deltaTime`） |
| `StepLifecycle.cs` | `StepLifecycle` / `StepSignal` / `StepSignalData` |
| `StepConditionRegistry.cs` | kind → 工厂，开集；未知 kind 返回 null（不在此报错） |
| `Conditions/` | 条件基类与内置三条件（`observe` / `operate` / `quiz`） |
| `StepValidator.cs` | `stepId` / `kind` / `titleKey` / `param` 校验 + 跨 clip 唯一会话 |
| `StepRunner.cs` | 状态机与唯一协程（逐步推进、跳转消费、事件回调） |

宿主 `StepDirector` 在 `../Managers/StepDirector.cs`（`SingletonGlobalMgr`，协程 + `EventBus` 转发）。

## 2 不许做

- 不在条件里直接 `WaitForSeconds`：所有等待走 `StepConditionBase.WaitUntilOrForceComplete`，否则 `Next` / 跳转打不断。
- 不在本目录出现具体业务 kind 字面量（G1-09）：内置三个是框架通用语义，业务 kind 由宿主注册。
- 不新增第二套步骤执行器（参考项目 `InstControlledManager` 的教训）。
- 事件载荷不带对象引用（`StepSignalData` 只有 id、下标、字符串）。
