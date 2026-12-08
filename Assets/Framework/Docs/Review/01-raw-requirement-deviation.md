# 重写版 raw-requirement.md 偏差审查（2026-11-30）

读者：负责人 / 后续 agent
类型：偏差审查（只读审查，不修改被审文档）
权威：只登记「现状与冲突」，不裁决；处置建议均待负责人拍板
状态：2026-11-30 建立；审查对象为当日被其他 agent 重写后的 `../raw-requirement.md`
依赖：`../../AGENTS.md`（纪律）、`../Research/01`~`05`（调研结论）、`../../CODEBUDDY.md`（入口指针）

## 0 审查口径

- **对象**：`../raw-requirement.md` 当前版本（状态行自称「2026-11-30 重写」）。
- **方法**：逐条比对 ① 工程纪律（`AGENTS.md`）、② 调研结论（`Research/01`~`05`）、③ 文档内部自洽、④ 现有代码与忽略链。
- **分级**：P0＝阻断（不裁决会导致交付失败或纪律冲突）；P1＝需澄清（默认值与别处不一致）；P2＝提示（可后置但需登记）。
- **纪律**：被审文档一字未改；本文不替负责人拍板，「处置建议」只是选项。

## 1 P0 阻断级偏差

### D-01 需求真源的「只读」标注与重写事实冲突

- **冲突**：`AGENTS.md:7`、`:20`、`:36` 三处写 `raw-requirement.md`（需求真源，**只读**）；但该文件本次被其他 agent 重写（文件状态行自述）。
- **影响**：后续 agent 依 `AGENTS.md` 会拒绝更新需求真源，而实际版本已变；或反过来认为「只读可破」，导致需求被随意改。
- **证据**：`AGENTS.md:7/20/36`；`../raw-requirement.md:1-7`（五行头 + 「重写」状态）。
- **处置建议**（择一，需负责人定）：① 在 `AGENTS.md` §2 路由表与 `overview.md` 把标注改为「需求真源现行版本，变更须负责人授权」并回写本次重写为授权变更；② 宣布本次重写为一次性授权例外，`AGENTS.md` 不改，但需在本审查记一笔「例外已发生」以防复现。

### D-02 GitHub 白名单不含 Q-07 指定的 web / tools / contracts

- **冲突**：`Q-07`（`../raw-requirement.md:353`）默认 `web/`、`tools/`、`contracts/`「均在 `Assets/` 之外，走 GitHub 通道」；但根 `.gitignore:1-9` 是白名单制（`/*` 后仅 `!` 八个路径），不含这三个目录 → `git add` 加不进去。
- **叠加**：`ignore.conf` 也未排除这三个目录 → 它们会以「私有」状态出现在 Plastic `cm status`，污染通道。
- **影响**：按默认值写的全部 web / 工具 / 契约交付物**既进不了 GitHub，又污染 Plastic**，G2/G3 的门禁与双端同批纪律无法落地。
- **证据**：`.gitignore:1-9`；`ignore.conf:51-60`；`../raw-requirement.md:225-227,328-329,353`。
- **处置建议**：在 `AGENTS.md` §4 之外补一次「通道契约变更」——`/.gitignore` 增 `!/web/` `!/tools/` `!/contracts/`，`ignore.conf` 增对应排除；或改 Q-07 默认值为「只放 `Assets/` 内走 Plastic」。属负责人拍板项（改忽略链是纪律）。
- **状态（2026-12-07）**：`contracts/` 与 `cli/` 已按 `D-20261207-02`（Q-CLI-04）放行——`.gitignore` 增 `!/contracts/` `!/cli/`，`ignore.conf` 增 `/cli`（`contracts/` 实测已在 Plastic 纳管，故不排除，保持双通道）；`cli/node_modules/` `cli/dist/` `Assets/StreamingAssets/cli/` 双通道忽略。**剩余未决**：`web/` 与 `tools/` 仍待 Q-07 拍板。

### D-03 schema 字段真源出现「双主」

- **冲突**：文件头（`:5`）与 G1-01（`:87`）说「字段级真源是设计文档（建议 `design/data-schema.md`）」；但 G2-09（`:214`）与 Q-09（`:355`）说「契约文件为真源，生成 TS 类型与 C# 常量，C# 数据模型手写并由门禁比对字段集合」。
- **影响**：同一批字段有两处「真源」，改一处另一处靠人同步 → 正是文档自己要消灭的漂移。
- **证据**：`../raw-requirement.md:5,87,214,355`；调研 `Research/02:26`（Rehab 的三处同批口径）。
- **处置建议**：明确单一真源——推荐「机器可读契约文件为真源，设计文档只做人类可读说明且由门禁比对一致性」，并据此改 G1-01 措辞（本次不改，留负责人）。

### D-04 `IData.AssemblyData<T>` 返回 T，却要求「失败返回错误列表」

- **冲突**：G1-07（`:93`）写「失败返回错误列表，不返回半成品」；现有接口签名 `T AssemblyData<T>(string data)`（`Assets/Framework/Interfaces/IData.cs:8`）只能返回 T，无法带错误列表。G2-01（`:206`）自己承认 `bool ValidateData` 承载不了错误信息，提出新增 `ValidationReport`。
- **影响**：按 G1-07 实现会签名冲突；按现有签名实现则验收「错误信息含文件与 JSON 路径」做不到。
- **证据**：`Assets/Framework/Interfaces/IData.cs:6-12`；`../raw-requirement.md:93,206`。
- **处置建议**：统一为「保留四方法原签名；新增 `ValidateDataDetailed` 返回 `ValidationReport`；`AssemblyData` 失败抛带 `ValidationReport` 的专用异常或返回 default + 报告查询」，并在 G1-07 写清采用哪条。

## 2 P1 需澄清偏差

### D-05 `[待确认]` 标记多于 Q 编号条目，违反「待决项唯一清单」

- **现象**：`[待确认]` 出现在 `:104`（Config 目录名）、`:153`（tools 落点）、`:213`（耗时预算）、`:225-227`（web/工具/契约落点）、`:330`（BuildTools）等处；但「待决项」表只有 Q-01~Q-12（`:345-358`），上述多处没有对应 Q 编号。
- **冲突**：阅读约定第 11 行（`:11`）声明「待决项 Q-xx」是统一编号；文档自身未做到。
- **处置建议**：给每个 `[待确认]` 补 Q 编号（或并入现有 Q-07/Q-02），保证「待决唯一清单」成立。

### D-06 BuildTools 的引用位置错误

- **现象**：G3-13（`:298`）写 `BuildTools/`「（`AGENTS.md` §2.1 提及的约定目录名）」。
- **核实**：`AGENTS.md` 蒸馏后 §2 是路由、不再有 §2.1；原 §2.1 内容已迁 `architecture.md`。与原 §2.1 同期的判断仍成立：手册未提 `BuildTools`，实际相关的是纪律 `AGENTS.md` §3.9（目录名不得用 `Build*`，会被 Plastic 静默排除）与事实 `pitfalls.md` §5（「也没有 `BuildTools/` 目录」）。
- **处置建议**：引用改为 `AGENTS.md` §3.9 / `pitfalls.md` §5。

### D-07 资源类型标识：稳定字符串 vs 枚举双口径

- **冲突**：C-05（`:54`）说「资源类型的标识一律是稳定字符串；若用枚举（如 `AssetsType`）只追加」；G2-06（`:211`）说「`AA` 仅预留枚举位」。
- **核实**：现有 `DataStructure.assetsType` 是 string（`Assets/Framework/Models/ProjectModels.cs:27`）。
- **处置建议**：统一为「字符串常量类 `AssetTypeId`（Default/AB/AA）+ 注册表」，枚举只作历史兼容，不新引入。

### D-08 `bridge.hello` 标「双向」与「方向显式表」的实现歧义

- **现象**：种子消息表（`:267`）把 `bridge.hello` 标「双向」，但 G3-04（`:289`）要求方向由显式表判定、不靠前缀猜。
- **影响**：同一 `type` 若允许双向，则方向表的一条 type 需带两个方向，handler 注册也要分方向——文档未定义这一形状。
- **处置建议**：拆成 `bridge.hello`（Unity→web）与 `bridge.hello.ack`（web→Unity），或明确方向表允许 `type + dir` 二元组做键。

### D-09 `v` 从「容忍缺失」改为「两端对称且严格」未记差异

- **现象**：`:255` 写「`v` 两端对称」，G3-03（`:288`）把「`v` 不符」列为丢弃条件；调研中 Museum 是「上行允许缺 `v`，给了必须=1」的刻意不对称（`Research/03:47`）。
- **性质**：这是设计选择变更（从严），不是错误；但文档未说明为何偏离已验证的降级范式。
- **处置建议**：在 `design/bridge.md` 记录「本项目选严格对称 v，理由：...；与 Museum 不对称范式的差异及兼容影响」。

## 3 P2 提示级

### D-10 新增的 CODEBUDDY.md 不在 git 白名单与 AGENTS.md 指令中

- 本会话按用户指令创建了根 `CODEBUDDY.md`（仅指针）。但 `.gitignore:1-9` 白名单不含它，`AGENTS.md` §1 只规定 `CLAUDE.md` 的指针写法。
- 后果：该文件无法提交到 GitHub，且纪律未覆盖其地位。建议负责人确认是否把 `CODEBUDDY.md` 加入白名单并在 `AGENTS.md` §1 与 `CLAUDE.md` 并列。

### D-11 Research/ 与 Excerpts/ 下无 `.meta`

- `Assets/Framework/Docs/Research/`（12 md）与 `Excerpts/`（5 md）均无配对 `.meta`，与 `AGENTS.md` §3.7/§4 的 `.meta` 配对要求不符。本会话未手写（按红线），需 Unity/MCP `refresh_unity` 生成后再提交。

### D-12 「设计方法论 13 条」的证据等级需标注

- 参考项目表（`:28`）把 HumanAnatomy「设计方法论 13 条」列为「取」；调研 `Research/04:476` 明确它是**设计原则/反模式清单，非事故记录**，证据等级不同于实测坑。引用时应标等级，不当作事故先例。

### D-13 需求正文引用了尚不存在的目录与文件

- 正文多处引用 `design/`、`web/`、`tools/`、`contracts/`、`BuildTools/`（`:87,153,225-227,328-332`），当前均不存在（核实：Docs 下只有 `Research/`、`raw-requirement.md`）。这是「需求先行、实现后置」的正常状态，但需在实现阶段逐项建立，不可当作既有事实。

### D-14 步骤条件接口未落在需求建议的 `Framework.Interfaces`

- **冲突**：G1 交付物表（`:150`）建议「接口 → `Framework.Interfaces`」；步骤机实现把 `IStepCondition` / `IStepClock` / `IStepConditionContext` 放在 `Framework.Common.Steps`，`Framework.Interfaces` 保持零依赖。
- **理由**：三个接口的唯一消费者（`StepRunner`）与全部内置实现都在 `Commen`；若放 `Interfaces`，需新增 `Framework.Interfaces → Framework.Models` 依赖边（因为 `Init` 参数是 `StepDefinition`），收益为零。
- **证据**：`Assets/Framework/Interfaces/Framework.Interfaces.asmdef`（`references: []`）、`Assets/Framework/Commen/Framework.Commen.asmdef`、`design/steps.md` §8。
- **处置建议**：接受该偏离并保留 `Interfaces` 零依赖；若负责人要求严格按需求落 `Interfaces`，需同批给 `Interfaces` 加 `Models` 引用并更新 `architecture.md` §2。

### D-15 步骤导演的生命周期归属在需求中未定义

- **现象**：需求 C-02 只规定 7 个全局管理器（`SingletonGlobalMgr<T>` + `DontDestroyOnLoad` + 启动等待链）；步骤机宿主 `StepDirector` 需要协程驱动，但不属于这 7 个，需求未定义其形态。
- **口径**（负责人 2026-12-07 指令）：`StepDirector` 继承 `SingletonBase`，只声明静态 `Instance`，**不自动创建、不 `DontDestroyOnLoad`、随场景销毁清空**；不计入 7 个管理器，不进启动等待链。
- **证据**：`Assets/Framework/Commen/Managers/StepDirector.cs`（`SingletonBase` + 静态 `Instance` + `Awake`/`OnDestroy`）、`design/steps.md` §8。
- **处置建议**：`architecture.md` §2 表外补一行说明；7 个管理器的计数保持不变；需求原文不改。

### D-16 运行时 AI 助手不在需求真源，属新增口径

- **现象**：`raw-requirement.md` 三个目标（G1 数据化任务 / G2 数据来源与一致性 / G3 桥扩展性）未包含 AI 助手；`overview.md` §5「本期不做」还明确列了「Agent / MCP 服务」。而负责人 2026-12-08 要求本期做 web 运行时助手。
- **口径**（`DECISION.md` `D-20261208-03`）：助手属 web 侧运行时功能，Unity 零改动、桥词表零新增；不引 dsh 运行时 / AI SDK；助手对外口径来自编辑者资产（`knowledge/`），不用 `Docs/`；用量只记账不拦截。
- **证据**：`overview.md` §5 两条例外段；`Docs/README.md` §2/§3；`design/assistant.md`；`contracts/assistant.json`。
- **处置建议**：需求原文不改（只读），以 DECISION 条目为权威；`overview.md` §5 已登记为例外，不属「Agent / MCP 服务」那一行。

## 4 未发现偏差的核对项（正面确认）

| 核对项 | 结论 |
|---|---|
| 三个目标标题与一句话定义 | 与重写前逐字一致（`:62,166,238` 的「原文」引用正确） |
| 七个阶段标题与一句话 | 与重写前一致（`:376-414`） |
| 依赖方向 `Utils ← ServeBase ← Commen`、`Interfaces ← Objects` | 与 `architecture.md` §2（原 `AGENTS.md` §2.1）及现有 asmdef 一致 |
| 单例 `DelayInit` 置 `isInit` | 与 `AGENTS.md` §3.4 / `ServeBase/SingletonBase.cs:11` 一致 |
| 日志走 `Framework.Utils.Log`、禁 `Debug.*` | 与 `AGENTS.md` §3.6 一致 |
| `Resources/` 不当绕道、WebGL 禁同步 IO | 与调研 `Research/03` §2 / `Research/04` §6 一致 |
| GitHub 只走 PR | 与 `AGENTS.md` §3.17 一致 |
| 原文「一个关注点一个文件」+ `schemaVersion` 强校验 + 零镜像 | 与 `Research/02` §1 的 Rehab 范式一致 |
| 桥三通道、信封、严格解析、方向表、降级 | 与 `Research/03` §1/§5 的 Museum 范式一致 |
| 不发明结论、待决先问 | 与 `AGENTS.md` §1 一致 |

## 5 审查收口

- 被审文档**未修改**；本文只登记偏差。
- P0 四项需负责人先裁决，否则 D-02/D-03/D-04 会直接阻碍设计文档落地；D-01 影响纪律一致性。
- P1 五项建议在写 `design/` 时同步澄清（设计文档里可标注「按 Q-xx 默认值，待裁决」）。
- 裁决后应回写 `raw-requirement.md`（由负责人或授权 agent）并在 `AGENTS.md` 同步纪律项。

## 6 状态变更记录（只追加，不改上文）

| 日期 | 偏差 | 变更 | 依据 |
|---|---|---|---|
| 2026-11-30 | D-10 | **已消解**：`CODEBUDDY.md` 已加入 `.gitignore` 白名单，纳入 GitHub 与 Plastic；双通道都管同一批工程文件 | 负责人明确「纯框架设计项目、无大资产，Unity 工程文件也提交 GitHub」；`DECISION.md` D-20261130-05 |
| 2026-11-30 | D-02（部分） | `Assets/` `Packages/` `ProjectSettings/` 已放行 GitHub；剩余 `web/` `tools/` `contracts/` 仍待 Q-07 落点拍板 | 同上；`.gitignore` 实读含 `!/Assets/` `!/Packages/` `!/ProjectSettings/` |
| 2026-11-30 | D-01 / D-03 / D-04 | 状态不变，仍待裁决 | 本次变更只涉及仓库通道，不触碰需求真源只读标注、schema 真源双主、`IData` 签名冲突 |
| 2026-12-07 | D-14 / D-15 | **新增**：步骤条件接口不落 `Interfaces`；`StepDirector` 为场景级静态单例（`SingletonBase`），不计入 7 个全局管理器、不进启动等待链 | 步骤系统落地（G1-12，负责人 2026-12-07 批准 P1/P2 口径与「步骤导演不得是全局单例」） |
| 2026-12-07 | D-02（部分） | `contracts/` `cli/` 已放行到 GitHub 文本通道、Plastic 排除；剩余 `web/` `tools/` 待 Q-07 | `DECISION.md` `D-20261207-02`（Q-CLI-04）；`.gitignore` 与 `ignore.conf` 实读 |
| 2026-12-08 | D-16 | **新增**：运行时 AI 助手纳入本期（web 侧、Unity 零改动、桥词表零新增） | `DECISION.md` `D-20261208-03`；`overview.md` §5 例外段 |
| 2026-12-08 | D-17 | **口径变更**：语音回答从「本地 `speechSynthesis`」改为「服务端代理 DeepSeek TTS」；外发仅最终回答前 400 字 | `DECISION.md` `D-20261208-04`；`design/assistant.md` §9；PR #55 |
