# Commen/Steps/Conditions —— 条件实现

读者：AI / 人
类型：代码目录说明
权威：条件语义真源是 `../../../Docs/design/steps.md` §1/§3；本文件只讲新增条件怎么加
状态：2026-12-07 建立
依赖：`../StepConditionRegistry.cs`、`../IStepCondition.cs`

## 1 内置条件

| 类 | kind | 等待什么 |
|---|---|---|
| `StepConditionBase` | — | 三阶段模板 + `WaitUntilOrForceComplete`（唯一打断原语） |
| `ObserveCondition` | `observe` | `param.waitSeconds > 0`，用注入时钟累加 |
| `OperateCondition` | `operate` | 外部推进请求（桥 / 热键 / 宿主） |
| `QuizCondition` | `quiz` | 判定结果回传（同一推进通道） |

## 2 新增一个条件（4 处，缺一处就等于没加）

1. 在 `Framework.Common.Constants.StepConditionIds` 加稳定 id（小写；业务 id 不进框架，G1-09）。
2. 继承 `StepConditionBase`，只覆盖 `OnPrepare` / `OnWaiting` / `OnComplete`；等待必须走 `WaitUntilOrForceComplete`。
3. 在 `StepConditionRegistry.CreateDefault()` 加一行注册（或由宿主注册业务条件）。
4. 在 `Docs/design/steps.md` §1 词表加一行（语义、等待对象、载荷），并补一条测试。

## 3 不许做

- 不允许 `switch` 硬编码 `new` 条件（参考 0802/VRF 的缺陷：未实现值静默降级 Default）。
- 不允许条件订阅面板 / UI 事件；条件只认 `IStepConditionContext`。
- 不允许把 `waitSeconds = 0` 当「立即完成」缺省值（由 `StepValidator` 拦成 Fatal）。
