# key-naming.md — id / 文案 key / `stepId` / 任务类型 id 命名契约

读者：AI / 人
类型：契约文档（命名唯一真源）
权威：本文件是 id / 文案 key / `stepId` / 任务类型 id 命名的唯一真源；字段级真源见 `data-schema.md`，本文件只管命名，不复述字段定义。
状态：2026-11-30 建立；依据需求 G1-03 / G1-04 / G1-08 / G1-09 / G1-12 与 C-05；待裁决见 §6。
依赖：`../raw-requirement.md`（需求真源）、`README.md`（写作约定）、`../Review/01-raw-requirement-deviation.md`（D-05 / D-07）、`../Research/02-参考项目-任务与数据.md`（E-DATA-04 / E-DATA-05）、`../../../../AGENTS.md`（纪律）

## 1 命名规则表（需求 G1-03）

| 对象 | 规则 | 正则（源文本） | 示例 | 匹配范围 |
|---|---|---|---|---|
| 任务类型 id | 小写 kebab-case：全小写，单词间用单个 `-`，无下划线、无连续/首尾连字符，首字符为小写字母 | `^[a-z][a-z0-9]*(-[a-z0-9]+)*$` | `note`、`static-display`、`stepped` | `task-types.json#/types/*/id`；`clips/<clipId>.json#/tasks/*/taskType` |
| 内容 id / 文案 key | 点号分层；每段匹配 `[a-z][a-z0-9_]*`（以小写字母开头，只允许小写字母、数字、下划线）；禁用大写、中文、空格、连字符 | 段：`^[a-z][a-z0-9_]*$`；整体：`^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$` | `demo.intro.c1`、`demo.intro.c1.d1`、`demo.intro.c1.note.t1`、`task.note.name` | 全部 id 与文案 key 字段：`catalog.json#/*/id`、`clips/<clipId>.json#/id`、`#/datas/*/id`、`#/tasks/*/data/*Key`、`#/steps/*/titleKey`、`task-types.json#/types/*/displayNameKey` / `descKey` |
| `stepId`（**2026-12-07 作废**，见 `DECISION.md` D-20261207-04） | 形如 `<clipId>.s<NN>`；前缀必须是所在 clip 的 `id`；`NN` 严格两位数字（`s1` / `s001` 违规）。现行口径：`stepId` 字段删除，改运行时派生 `displayId = <clipId>.pNN.sMM`，形态与唯一性由 `StepRunner`/`StepBinder` 保证 | 形态：`^([a-z][a-z0-9_]*\.)+s[0-9]{2}$`；前缀一致性：按所在 clip id 动态拼 `^` + 转义后 clipId + `\.s[0-9]{2}$` | `demo.intro.c1.s01` | `clips/<clipId>.json#/steps/*/stepId` |
| 资源键 | 存 id 或相对地址；不用路径、GUID、URL（G1-08） | 禁用前缀：`^(?:[a-zA-Z]:[\\/]\|\\\\\|/\|[a-zA-Z][a-zA-Z0-9+.-]*://)`；禁用 GUID：`^[0-9a-fA-F]{32}$` | `model.demo.valve` | `clips/<clipId>.json#/datas/*/assetsPath` |
| 中文 | 中文不进 id / key，只进 i18n 文案表；文案 key ↔ 中文存 `i18n/<lang>.json`（如 `i18n/zh-CN.json`） | 禁用中文（命中即违规）：`[\u3400-\u4dbf\u4e00-\u9fff]` | 文案 key `demo.intro.c1.s01.title` → `i18n/zh-CN.json` 中对应的中文文本 | 全部 id / key 字段（命中即违规）；中文文本只在 `i18n/<lang>.json` |

补充说明（不新增需求外的规则）：

- 分层 key 至少含一个 `.`，取自 G1-03「点号分层」及数据布局示例（`demo.intro.c1` 起均为多点分层）；示例 `demo.intro.c1.d1`、`demo.intro.c1.note.t1`、`demo.intro.c1.s01.title` 同时表明 clip 内 id 与文案 key 以 clip id 为前缀。
- 资源类型标识 `assetsType` 的「稳定字符串 vs 枚举」双口径登记于 `../Review/01-raw-requirement-deviation.md` D-07（待裁决）；本文件不定义其取值命名，只约束 `assetsPath` 的键形态。
- 展示字段（如示例中 `"name": "演示片段"`）的字段口径由 `data-schema.md` 定义，不在本文件范围；本文件只禁止中文出现在 id / key 中。

## 2 契约纪律

### 2.1 发布后只追加、不改名

- `stepId` 全局唯一，一旦被 web、桥消息、动画绑定，改名即破坏契约；发布后只追加新 `stepId`，不改名、不删名（G1-12）。
- 任务类型 id 是稳定字符串标识，开集只追加、不插入、不改序（C-05）；废弃的类型保留目录项并置 `active: false`，不复用旧名（目录项字段见 G1-03 示例）。
- 新增同类任务/步骤走新增 id，不通过重命名旧 id 实现；未知 id 不得「先猜一个最接近的」静默放行。

### 2.2 未知 id 显式报错分级（G1-04）

| 情形 | 级别 | 处置 |
|---|---|---|
| 未知任务类型 id（`taskType` 不在任务类型目录） | Fatal | 启动失败；错误信息含文件与 JSON 路径 |
| 重复 id（目录 `types[].id` 重复；或 `stepId` 重复） | Fatal | 启动失败；指出重复值及首次出现位置 |
| `archetype` 不存在 | Fatal | 启动失败；指出未知形态 id |
| 同 `order` 冲突 | Fatal | 启动失败；指出冲突双方 |
| `handlerId` 已声明但未注册 | Degrade | 该任务类型降级为通用展示并告警，不静默当成已实现 |

补充：悬空引用（文案 key、资源键、`stepId` 目标）按 G1-08 在启动前校验阶段即失败，不静默降级，错误信息须含引用方与被引用 id；未注册条件 id 按 G1-12 显式 `Log.Error` 并停链，不当作立即完成。G1-08 未给上述引用单独分级，本文件不另设级别。

### 2.3 业务 id 不进框架程序集（G1-09 / J1~J3）

- 框架程序集（按 C-01 分层的 `Framework.Common` / `Framework.Models` / `Framework.Interfaces` / `Framework.Utils` 等）内不得出现具体业务任务类型 id 字面量与具体业务文案；样例程序集除外。
- 业务类型 id 只出现在 JSON 数据、宿主 handler 注册处与样例程序集；同一常量不得在两处靠人同步。
- 归属判据 J1~J3 由需求 G1-09 引用，本文件不复述其定义；门禁扫描框架程序集无业务类型 id 字面量（样例程序集除外）即视为满足。

## 3 负例表（每类给出「错例 → 期望错误信息」）

错误信息统一含「文件 + JSON 路径」（G1-03 验收）。路径记号中的 `<clipId>` 取实际值，示例为 `demo.intro.c1`。

| # | 违规类别 | 错例 | 期望错误信息 |
|---|---|---|---|
| 1 | 大写字母 | `clips/demo.intro.c1.json#/id` = `Demo.Intro.c1` | `clips/demo.intro.c1.json#/id: 内容 id 'Demo.Intro.c1' 含大写字母；每段须匹配 [a-z][a-z0-9_]*` |
| 2 | 空格 / 空白 | `clips/demo.intro.c1.json#/id` = `demo.intro.c 1` | `clips/demo.intro.c1.json#/id: 内容 id 'demo.intro.c 1' 含空白字符；id / key 不得含空格` |
| 3 | 连字符出现在内容 id | `clips/demo.intro.c1.json#/id` = `demo-intro-c1` | `clips/demo.intro.c1.json#/id: 内容 id 'demo-intro-c1' 含连字符 '-'；内容 id 用点号分层，连字符仅用于任务类型 id` |
| 4 | 数字开头 | `clips/demo.intro.c1.json#/id` = `1demo.intro.c1` | `clips/demo.intro.c1.json#/id: 内容 id '1demo.intro.c1' 首段以数字开头；每段须以 [a-z] 开头` |
| 5 | `stepId` 格式错（`NN` 非两位） | `clips/demo.intro.c1.json#/steps/0/stepId` = `demo.intro.c1.s1` | `clips/demo.intro.c1.json#/steps/0/stepId: stepId 'demo.intro.c1.s1' 不符合 <clipId>.s<NN>（NN 两位数字）` |
| 6 | 中文进 id / key | `clips/demo.intro.c1.json#/tasks/0/data/textKey` = `demo.intro.介绍.t1` | `clips/demo.intro.c1.json#/tasks/0/data/textKey: 文案 key 'demo.intro.介绍.t1' 含中文字符；中文只能进 i18n/<lang>.json` |
| 7 | 重名 | `clips/demo.intro.c1.json#/steps/1/stepId` = `demo.intro.c1.s01`（`#/steps/0/stepId` 已同值） | `clips/demo.intro.c1.json#/steps/1/stepId: stepId 'demo.intro.c1.s01' 重复（首次见 #/steps/0/stepId）` |
| 8 | 跨层越级（前缀与所在 clip 不符） | `clips/demo.intro.c1.json#/steps/0/stepId` = `demo.intro.s01` | `clips/demo.intro.c1.json#/steps/0/stepId: stepId 'demo.intro.s01' 前缀 'demo.intro' 与所在 clip id 'demo.intro.c1' 不符（跨层越级）` |
| 9 | 任务类型 id 用下划线（两级口径混用） | `task-types.json#/types/0/id` = `static_display` | `task-types.json#/types/0/id: 任务类型 id 'static_display' 含下划线；须用小写 kebab-case（如 static-display）` |
| 10 | 资源键用路径 / URL / GUID | `clips/demo.intro.c1.json#/datas/0/assetsPath` = `Assets/Models/valve.prefab` | `clips/demo.intro.c1.json#/datas/0/assetsPath: 资源键 'Assets/Models/valve.prefab' 使用路径；只能是 id 或相对地址，不得为绝对路径 / URL / GUID` |

同簇补充：任务类型目录重复 id 报 `task-types.json#/types/1/id: 任务类型 id 'note' 重复（首次见 #/types/0/id）`；悬空文案 key 按 G1-08 报 `...#/tasks/0/data/textKey: 悬空文案 key 'demo.intro.c1.note.t1'，引用方 clip=demo.intro.c1，i18n/<lang>.json 中无此 key`。

## 4 校验正则汇总（门禁实现者直接抄）

正则按 JS 正则字面量的源文本给出；写进 JSON / C# 字符串时反斜杠需再转义一层。表格单元格中的 `\|` 仅为 Markdown 表格转义，复制到代码里是 `|`。「命中即违规」的正则用于反向拦截，其余为「不匹配即违规」。

| 编号 | 规则 | 正则（源文本） | 匹配范围 | 判定 |
|---|---|---|---|---|
| R1 | 任务类型 id | `^[a-z][a-z0-9]*(-[a-z0-9]+)*$` | `task-types.json#/types/*/id`、`clips/*.json#/tasks/*/taskType` | 不匹配即违规 |
| R2 | 内容 id / 文案 key 单段 | `^[a-z][a-z0-9_]*$` | 按 `.` 拆分后的每一段 | 不匹配即违规 |
| R3 | 内容 id / 文案 key 整体 | `^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$` | 全部 id / 文案 key 字段 | 不匹配即违规 |
| R4（**已作废**） | `stepId` 形态 | `^([a-z][a-z0-9_]*\.)+s[0-9]{2}$` | ~~`steps[].stepId`~~（字段已删除） | 不再校验 |
| R5（**已作废**） | `stepId` 前缀一致性 | `^<escapedClipId>\.s[0-9]{2}$` | ~~`steps[].stepId`~~ | 不再校验 |
| R6 | 中文字符（禁用） | `[\u3400-\u4dbf\u4e00-\u9fff]` | 全部 id / key 字段 | 命中即违规 |
| R7 | 空白字符（禁用） | `\s` | 全部 id / key 字段 | 命中即违规 |
| R8 | 资源键禁用前缀（绝对路径 / UNC / URL） | `^(?:[a-zA-Z]:[\\/]\|\\\\\|/\|[a-zA-Z][a-zA-Z0-9+.-]*://)` | `datas[].assetsPath` | 命中即违规 |
| R9 | 资源键禁用 GUID | `^[0-9a-fA-F]{32}$` | `datas[].assetsPath` | 命中即违规 |
| R10 | 全局唯一性 | 无需正则：解析后按值建集合比对 | `types[].id`（目录内）、`steps[].stepId`（clip 内及全局）、各 clip 的 `id` | 重复即违规（Fatal） |
| R11 | i18n 对照完整性 | 无需正则：文案 key 必须在 `i18n/<lang>.json` 中存在对应中文条目 | 全部文案 key 字段 | 悬空即启动前校验失败（G1-08） |

门禁须按 G1-13 在构建期脚本、运行期 `Validate`、EditMode 契约测试三处对同一批样例 / 负例给出一致结论；负例自检覆盖了全部正则与唯一性规则，错误信息含文件与 JSON 路径。

## 5 参考来源

| 本文件规则 | 来源 | 出处 |
|---|---|---|
| 英文小写缩写 + `.` 层级、每段仅 `a-z/0-9/_` 且以 `a-z` 开头、禁大写/中文/空格/连字符、同父级唯一 | 需求 G1-03 | `../raw-requirement.md` G1-03（命名规则与数据布局示意） |
| 同上（Rehab 范式） | `../Research/02-参考项目-任务与数据.md` §1.3 / §4.1 → `E-DATA-04`（源 `11-key-naming.md` 第 9-32 行） | `../Research/Excerpts/02-任务与数据.md` 第 65-95 行 |
| 中文不进 key、存 i18n；i18n key ↔ 中文映射 | `E-DATA-05`（源 `11-key-naming.md` 第 62-85 行） | `../Research/Excerpts/02-任务与数据.md` 第 101-134 行 |
| `stepId` = `<project_key>.s<NN>`、全局唯一、改名破契约 | `../Research/02-参考项目-任务与数据.md` §1.2 / §2.2 → `E-DATA-04` | `../Research/Excerpts/02-任务与数据.md` 第 85 行 |
| 资源键用 id / 键不用路径 / GUID；悬空引用启动前失败 | 需求 G1-08；调研 K10 | `../raw-requirement.md` G1-08；`../Research/02-参考项目-任务与数据.md` §5 K10 |
| 发布后只追加、未知 id 分级、业务 id 不进框架 | 需求 G1-12 / C-05 / G1-04 / G1-09 | `../raw-requirement.md` 对应条目 |
| `[待确认]` 补号与资源类型标识双口径登记 | 偏差 D-05 / D-07 | `../Review/01-raw-requirement-deviation.md` |

## 6 待裁决

| 项 | 需求口径 | 本文件落地 | 状态 |
|---|---|---|---|
| task-types id 与内容 id 是否统一用点号分层 | G1-03 只给两级口径：任务类型 id「小写 kebab-case」，内容 id / 文案 key「点号分层」 | 按 G1-03 分别实现：任务类型 id 用 kebab-case（R1），内容 id / 文案 key 用点号分层（R2/R3）；不自行统一成一种 | **未决，按需求 G1-03 分别实现**，待负责人裁决 |

需求未给本项 Q 编号；按偏差审查 D-05 的「待决唯一清单」纪律，此处登记但不自造 Q 编号，待负责人补号或裁决后回写需求与本文件。
