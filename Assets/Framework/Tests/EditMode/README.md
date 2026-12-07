# Tests/EditMode —— 步骤机契约测试

读者：AI / 人
类型：代码目录说明（怎么跑、覆盖什么）
权威：断言的验收对象是 `Docs/design/steps.md` 与 `raw-requirement.md` G1-12 / S1-4；本文件不重复语义
状态：2026-12-07 建立
依赖：`../../Commen/Steps/`、`../../Models/StepDefinition.cs`、`Docs/design/steps.md`

## 1 怎么跑

- 编辑器内：Window → General → Test Runner → EditMode → Run All。
- MCP：`run_tests`（mode=EditMode）→ `get_test_job` 取结果；失败用例名与断言消息落 `Logs/`。
- 不跑 `dotnet build`（红线 14）。程序集 `Framework.Tests.EditMode` 仅 Editor、需 `UNITY_INCLUDE_TESTS`。

## 2 覆盖范围（对应需求）

| 文件 | 覆盖 |
|---|---|
| `StepConditionRegistryTests.cs` | 条件开集：内置三 kind、未知 kind 返回 null、重复注册被拒（计数） |
| `StepValidatorTests.cs` | `stepId` 形态 / 跨层越级 / 单 clip 与跨 clip 重复、`kind` 未注册、`titleKey` 三类违规、`observe` 缺 `waitSeconds`、空 `steps[]` |
| `StepRunnerTests.cs` | 三阶段事件序、三条件各自被 `RequestNext` 打断、计时帧数、`step_mismatch`、Waiting 中 `JumpTo`、跳回 `s01` 的状态与事件计数、Complete 阶段短接、未知 kind 停链 |
| `StepEventBusTests.cs` | C-04：订阅 → 发布 → 退订 → 再发布不触达 |

## 3 约束

- 手动泵（`Support/StepPump.cs`）递归驱动嵌套迭代器；只认 `yield return null`，其它等待值直接判失败（条件禁止直接等 Unity 时间）。
- 时钟用 `Support/ManualStepClock.cs` 固定增量，测试不依赖真实时间。
- 每个用例 `[TearDown]` 清 4 条步骤事件总线并 `LogAssert.NoUnexpectedReceived()`；预期 Error/Warning 必须先 `LogAssert.Expect`。
- 不在 EditMode 实例化 `StepDirector`：`SingletonGlobalMgr.OnDestroy` 会把静态 `s_AppQuitting` 置真，污染后续用例；`Begin` 的端到端行为归 Play 模式人工验收。
