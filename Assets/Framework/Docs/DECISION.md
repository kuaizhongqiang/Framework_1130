# DECISION —— 工程级固定口径

读者：AI / 人
类型：决策登记（工程级固定口径）
权威：工程级固定口径的登记点；层级低于 `raw-requirement.md` 与 `AGENTS.md`。逐条产品 / 技术决策以 GitHub issue（label `decision`，编号 `D-YYYYMMDD-NN`）为准
状态：2026-11-30 建立；本工程尚未建立 issue / decision 台账（`AGENTS.md` §6），下列为已明确指令的就地登记，落地后逐条同步 issue
依赖：`../../AGENTS.md`（纪律）、`README.md`（台账走 GitHub 的口径）、`Review/01-raw-requirement-deviation.md`（待裁决项）

> 只登记**工程级固定口径**。需求待决项（`raw-requirement.md` 的 Q-01~Q-13）与审查建议（`Review/01` 的 D-01~D-13）**均不是已拍板事项**，不进本文件；负责人拍板后按 `README.md` §4 写入 GitHub issue，属纪律的再回写 `AGENTS.md`。本文件编号 `D-YYYYMMDD-NN` 与 `Review/01` 的 `D-NN` 偏差编号是两套体系，勿混用。

## D-20261130-01 唯一手册 = AGENTS.md，其余入口只做指针

- 口径：本工程唯一 agent 手册是仓库根 `AGENTS.md`（纪律 + 架构速览 + 索引 + 命令速查 + 深坑）；`CODEBUDDY.md`、`CLAUDE.md` 只允许写一行指针指回它，不承载独立内容；`Assets/Framework/Docs/` 是需求与设计事实源，`.agents/` 只写「何时用、怎么判、怎么修」，不写纪律。
- 出处：`AGENTS.md` §1、§2、§5；`CODEBUDDY.md`（本工程入口指针）；用户已明确指令（2026-11-30）。
- 影响：读序固定为 `AGENTS.md` → 对应的一份文档 → 代码；冲突裁决「代码 > `AGENTS.md` > 其它文档」；新增事实只写一处并在文档地图加指针，不在手册里复述事实。

## D-20261130-02 需求真源 = raw-requirement.md，且本次发生重写（只读标注待裁决）

- 口径：`Assets/Framework/Docs/raw-requirement.md` 是需求真源；2026-11-30 该文件被重写（状态行自述「重写」，实现目标由概述扩展为可执行条目，各目标标题与一句话定义保持原文）。重写带来的「只读标注 vs 重写事实」冲突已登记为 `Review/01` D-01，**待负责人裁决**，本文件不裁决。
- 出处：`overview.md` §1/§2、`AGENTS.md` §2（`raw-requirement.md` 标「只读」）；`raw-requirement.md` 五行头与状态行；`Review/01` §1 D-01。
- 影响：按 `AGENTS.md`，后续 agent 默认不擅自改需求真源；重写是否追认为授权例外、标注是否改为「现行版本，变更须负责人授权」，由 D-01 裁决结果决定；裁决前不把重写后的新增条目当成已拍板口径。

## D-20261130-03 台账走 GitHub，不建本地 TODO / ROADMAP / RECORD

- 口径：对标工程的 `TODO.md` / `ROADMAP.md` / `RECORD.md` 在本工程不建本地 md，分别用 GitHub issue（open）、milestone、PR merge + tag + commit log 替代；待拍板项用 issue + label `status/待拍板`；已拍板口径用 issue + label `decision`（closed），编号 `D-YYYYMMDD-NN`。
- 出处：`README.md` §4（台账类用 GitHub 替代的口径）；`AGENTS.md` §2 文档地图末行、§8 未闭合项。
- 影响：本文件只登记工程级固定口径，不代替 issue 台账；映射是约定，本工程 issue / milestone 尚未建立（`AGENTS.md` §6），落地前按未决处理，先问负责人，不因「有映射」就自行建 issue 冒充已拍板（`README.md` §4 末尾）。

## D-20261130-04 记忆桶绑定 Framework_1130

- 口径：本工程的 agent 记忆（知识库条目）绑定 `F:\Project\Framework_1130` 工程坐标；跨工程线索只作检索线索，不作为本工程事实。
- 出处：用户已明确指令（2026-11-30）。
- 影响：引用记忆中的约定前按 `AGENTS.md` §3.16 回查本工程代码、资产与文档并给证据；记忆与当前事实源冲突时按 `AGENTS.md` §1 裁决，不把记忆当既定结论扩散。

## D-20261130-05 双通道同库：Unity 工程文件也提交 GitHub

- 口径：本工程是纯框架设计项目、无大资产；Plastic 与 GitHub **都管同一批工程文件**（`Assets/` `Packages/` `ProjectSettings/` + 文本 + 许可证）。取消「GitHub 只管文本」与「纯 Unity 改动留空提交」的旧口径；生成目录与 VCS 元数据（`.git/` `.plastic/` `Library/` `Temp/` 等）仍不进任何通道。
- 出处：用户已明确指令（2026-11-30）；根 `.gitignore` 白名单当日更新（含 `!/Assets/` `!/Packages/` `!/ProjectSettings/` `!/CODEBUDDY.md` `!/ignore.conf`）；`overview.md` §1/§2/§4、`repo.md` §1~§3 同批回写。
- 影响：偏差 `Review/01` D-10（`CODEBUDDY.md` 不在白名单）消解；D-02 剩余部分（`web/` `tools/` `contracts/` 未放行）仍待 Q-07 裁决。提交时两侧提真实文件（含成对 `.meta`），`git add -An` dry-run 实测 136 项；GitHub 说明仍带 `cs:N` 成对追溯。

## D-20261130-06 提交顺序改为先 GitHub 再 Plastic

- 口径：双通道提交顺序由「先 Plastic → 后 GitHub」改为 **「先 GitHub PR 合并 → 再 Plastic 显式路径提交 → 两边回读」**。
- 出处：用户已明确指令（2026-11-30）；本轮实测：先 Plastic（`cs:4`）后 GitHub（PR #5 merge）时，`core.autocrlf=true` 在 merge 阶段把工作区改成 LF，Plastic 随即看到 174 个「已更改」，不得不补 `cs:5` 做行尾同步；`AGENTS.md` §4、`repo.md` §3、`skills/01-repo-channels.md` 同批回写。
- 影响：Plastic 在 GitHub 合并后签入同一份 LF 字节，不再产生二次 CH；GitHub 先提交时 `cs:N` 用占位，Plastic 提交后在 PR 备注回填实际号，保证成对追溯。历史 `cs:4`/`cs:5` 与本轮 PR #5 是先旧顺序后补同步的既成事实，不回改。

## D-20261207-01 步骤机口径（G1-12）

- 口径：
  1. **只保留一套 step**：旧 `Components/Steps/*`（`StepManager` / `StepHandler` / `ProcessingHandler`）、`Models/StepModels.cs`、`Interfaces/IStep.cs` 与 `Commen/Constants/StepConstant.cs` 的 `StepConstant` 类（旧条件 id 与数据根键）移除；`StepUIConstant` 保留（面板 id 常量，与步骤条件无关）。
  2. `steps[].param` 为条件私有载荷，本期只定义 `observe.waitSeconds`；`observe` 必须显式 `> 0`，缺失或非正即 Fatal；`operate` / `quiz` 不读 `param`。
  3. 推进标志贯穿 Prepare / Waiting / Complete；`Waiting → Complete` 时清除本次推进标志，Complete 只响应该阶段自己的请求（Complete 可短接）。
  4. `StepDirector` 是**场景级静态单例**（`SingletonBase` + 静态 `Instance`）：不自动创建、不 `DontDestroyOnLoad`、随场景销毁、不参与 7 个全局管理器的启动等待链。
  5. 条件开集以 `StepConditionRegistry.Create(kind) != null` 为唯一判据；未注册即 Fatal + 停链，不降级为「立即完成」。
- 出处：负责人 2026-12-07 明确指令（「P2 只保留一套 step，可以移除」「P3/P6 你可自行决定」「P7 可以」「StepDirector 不能是全局单例」）；语义真源 `Assets/Framework/Docs/design/steps.md`。
- 影响：`architecture.md` §2/§3/§4/§8、`structure.md` §1/§2/§3/§6、`pitfalls.md` §8、`Review/01` D-14/D-15 同批回写；需求原文不改。
