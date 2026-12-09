# 数据契约（字段级真源）

读者：AI / 人
类型：字段级契约真源（数据文件布局、字段、校验规则与错误格式）
权威：本文件是需求 G1-01 指定的字段级真源。偏差登记 D-03「设计文档 vs 契约文件双主」尚未裁决：当前按本文件为真源，门禁比对实现（C# 模型、web 类型、校验器三处同批）；最终口径以负责人裁决为准。
状态：2026-11-30 建立（依据重写版 `../raw-requirement.md`）。凡标「示意，待裁决」的字段均为需求示意或参考项目形态，未被本文定义为已裁决契约；按 D-05 纪律，本文不引入无 Q/D 编号的裸 `[待确认]`。
依赖：`../raw-requirement.md`（需求真源：G1-01~G1-09、G1-13、S1-2）、`README.md`（写作约定）、`../Review/01-raw-requirement-deviation.md`（D-03/D-04/D-05）、`../Research/02-参考项目-任务与数据.md` 与 `../Research/Excerpts/02-任务与数据.md`（参考来源）、仓库根 `AGENTS.md`（纪律）

---

## 1 权威声明

1. 需求 G1-01 规定「字段级真源是设计文档（建议 `design/data-schema.md`）」：字段名、类型、必填性、约束、错误格式只在本文件定义；其它文档引用不复述，C# 模型、校验器与 web 侧类型（G2-09）必须与本文件同批改。
2. 偏差登记 D-03 指出同一批字段另有一处真源主张：G2-09 / Q-09 默认「契约文件为真源，生成 TS 类型与 C# 常量，C# 数据模型手写并由门禁比对字段集合」。该冲突**未裁决**。
3. 未裁决期间的执行口径：以本文件为唯一人类可读真源；门禁的职责是「比对实现与本文件一致」，不是另立第二真源。若负责人裁决改为机器可读契约文件为真源，本文件降级为说明性文档，并须同批改造门禁比对方向，不得两处同时声称权威。
4. 需求给的是数据布局示意而非完整字段定义；本文对示意中未定义的字段一律标「示意，待裁决」，不据此发明已被裁决的契约（README §2 写作约定第 5 条）。

## 2 文件布局

按需求「数据布局（示意，字段以 schema 文档为准）」：

```
StreamingAssets/Config/              与 PathConfig.ConfigPath 对应；目录名改动须同批改 PathConfig 与 web 映射 [待确认 Q-07/目录名]
├─ manifest.json                     生成物，不手写（G2-08）
├─ task-types.json                   任务类型目录（开集）
├─ catalog.json                      ProjectData：clip 索引
├─ clips/<clipId>.json               ProjectClip：datas[] / tasks[] / steps[]
├─ content/<clipId>.json             内容表：texts[] / images[] / quizzes[] / videos[] / models[]（§4.7）
├─ quiz/<clipId>.json                题库（有 quiz 形态时）
├─ i18n/<lang>.json                  文案 key → 文本
└─ ui/app.json + ui/pages/<pageId>.json  界面装配（字段真源见 design/ui-schema.md，不在本文定义）
```

| 文件 | 职责 | 消费方 | 标注 |
|---|---|---|---|
| `manifest.json` | 文件清单（路径、字节数、sha256）+ `dataVersion`，加载前先读 | Unity 与 web 双端 | 生成物，不手写（G2-08）；字段见 §4.1 |
| `task-types.json` | 任务类型目录（开集）：id、形态、handler、展示 key、排序、启用 | 装配期 | 未知 / 重复 / 形态不存在 / 同 order 的处置见 §6 |
| `catalog.json` | `ProjectData`：clip 索引（id / name / order / enabled） | 启动只读目录（G2-13） | 字段见 §4.3 |
| `clips/<clipId>.json` | `ProjectClip`：资源引用、任务条目、步骤序列 | 打开某 clip 时按需装载 | 文件名须与内部 `id` 一致（G1-02）；字段见 §4.4 |
| `quiz/<clipId>.json` | 题库，按 clip 分组 | 有 `quiz` 形态时 | 最小形态示意，待裁决；字段见 §4.5 |
| `i18n/<lang>.json` | 文案 key → 文本；中文只在此表 | 展示层 / 宿主 | 最小形态示意，待裁决；字段见 §4.6 |

布局校验（G1-02）：校验器对「多余文件 / 缺失文件 / 文件名与内部 id 不一致」逐一报错，级别 Fatal。`<lang>` 与 `<clipId>` 的取值集合由 `catalog.json` / `task-types.json` 的引用面反推；悬空文件引用按 §5 处置。

## 3 schemaVersion 规则

1. **每个数据文件顶层都必须有 `schemaVersion`，类型为 int**（`manifest.json`、`task-types.json`、`catalog.json`、`clips/<clipId>.json`、`quiz/<clipId>.json`、`i18n/<lang>.json` 无一例外）。
2. **当前值 = 1**。这是需求示意给出的值（`../raw-requirement.md` 的数据布局示例各处均为 `1`）。变更该值属破坏性契约改动，须本文件、C# 模型、校验器与 web 类型同批修改（C-06 / G1-01）。
3. **不匹配整份拒绝**：`schemaVersion` 缺失、非 int、或值不等于当前支持值时，整份数据文件被拒绝，不进入运行；错误信息须指出文件名与期望值（G1-01 验收）。错误位置写作 `<文件>#/schemaVersion`，级别 Fatal。
4. 与 Q-09 的呼应：Q-09 默认「契约文件为真源 + 门禁比对字段集合」。在 D-03 裁决前，`schemaVersion` 的权威值以本文件第 2 条为准；门禁比对的是实现是否等于本文件，而不是相反。参考项目 Rehab 使用 `2`（见 §9 E-DATA-02），本项目取 `1`，不可照抄其数值。
5. 运行期哈希对账（G2-11）上报的 `data.loaded` 含 `schemaVersion`；两端值不一致按 G2-08 FAIL，不在本文件重复定义上报信封。

## 4 字段表

以下各表的列固定为「名称 / 类型 / 必填 / 约束 / 示例」。类型中的 `object` 指嵌套 JSON 对象，`string|null` 指可为 null 的字符串。

### 4.1 `manifest.json`

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`；不匹配整份拒绝（§3） | `1` |
| `dataVersion` | string | 是 | 由文件清单哈希得出；具体算法示意，待裁决（G2-08 只约定「由文件清单哈希得出」） | `"c3f2a1..."` |
| `files` | array | 是 | 文件清单；每个元素为 object | 见下 |
| `files[].path` | string | 是 | 相对 `Config/` 的路径；须对应实际存在的文件 | `"task-types.json"` |
| `files[].bytes` | int | 是 | 文件字节数，非负 | `812` |
| `files[].sha256` | string | 是 | 文件 sha256；用于 G2-11 对账 | `"..."`（示意值） |

本文件为生成物；手写或篡改 manifest 与数据文件不一致，按 G2-08 / G2-11 处理（门禁 FAIL 或运行期对账不一致），不在本文定义生成脚本实现。

### 4.2 `task-types.json`

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `types` | array | 是 | 任务类型目录（开集）；元素为 object | 见下 |
| `types[].id` | string | 是 | 稳定字符串，小写 kebab-case（G1-03）；未知 / 重复为 Fatal（G1-04） | `"note"` |
| `types[].archetype` | string | 是 | 框架内置形态之一：`static` / `browse` / `stepped` / `quiz`（Q-03 默认清单，待裁决）；不存在为 Fatal | `"static"` |
| `types[].handlerId` | string\|null | 是 | 定制 handler 的稳定 id；`null` 表示无 handler；已声明但未注册为 Degrade（G1-04） | `null` |
| `types[].displayNameKey` | string | 是 | 文案 key（G1-03）；悬空为 Fatal（G1-08） | `"task.note.name"` |
| `types[].descKey` | string | 是 | 文案 key（G1-03）；悬空为 Fatal（G1-08） | `"task.note.desc"` |
| `types[].order` | int | 是 | 排序值；同 `order` 冲突为 Fatal（G1-04） | `10` |
| `types[].active` | bool | 是 | 是否启用；`false` 的任务类型按 G2-12 降级处理 | `true` |

`archetype` 与 `handlerId` 可并存：有 handler 时按 handler 声明的载荷形状校验（G1-06）；无 handler 的通用任务至少校验 `data` 「是对象」。框架程序集内不得出现具体业务类型 id 字面量（G1-09）。

### 4.3 `catalog.json`（`ProjectData`）

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `clips` | array | 是 | ProjectData 的 clip 索引；元素为 object | 见下 |
| `clips[].id` | string | 是 | 内容 id，点号分层，每段匹配 `[a-z][a-z0-9_]*`（G1-03）；重复 / 悬空为 Fatal | `"demo.intro.c1"` |
| `clips[].name` | string | 是 | 片段名称。需求示意值含中文；与 G1-03「中文不进 id，只进文案表」的关系示意，待裁决 | `"演示片段"` |
| `clips[].order` | int | 是 | 索引排序值 | `1` |
| `clips[].enabled` | bool | 是 | 是否启用；`false` 的 clip 按 G2-12 降级处理 | `true` |

`clips[].id` 是 `clips/<clipId>.json` 文件名与 `quiz/<clipId>.json` 文件名的来源；文件名与内部 `id` 不一致为 Fatal（G1-02）。

### 4.4 `clips/<clipId>.json`（`ProjectClip`）

> **[2026-12-07 变更] 步骤结构已移出 JSON。** 本节 `Step` 表与 `steps[]` 字段**被 `design/step-demo.md` 取代**：
> 进程/步骤的层级、顺序、动作槽引用与条件目标都在内容预制体（`StepProcessUnit` / `StepUnit`）上，
> 运行期由 `StepBinder` 装配成 `StepProcessDefinition[]`；`stepId` 字段作废，改运行时派生 `displayId`（`<clipId>.pNN.sMM`）。
> 文案与题库改由内容表 `Config/content/<clipId>.json` 承载（见 `step-demo.md` §6）。
> 本节下表保留作历史对照，**不再作为实现依据**。


| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `id` | string | 是 | 内容 id，点号分层（G1-03）；须等于文件名中的 `<clipId>`（G1-02） | `"demo.intro.c1"` |
| `name` | string | 是 | 片段名称；同 §4.3 的「示意，待裁决」说明 | `"演示片段"` |
| `datas` | array | 是 | 资源引用单元（`DataStructure`）数组 | 见下 |
| `tasks` | array | 是 | 任务条目（`TaskEntry`）数组 | 见下 |
| `steps` | array | 是 | 步骤（`Step`）数组（Q-08 默认进本期） | 见下 |

`DataStructure`（`datas[]` 元素）：

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `id` | string | 是 | 内容 id，点号分层（G1-03）；重复为 Fatal | `"demo.intro.c1.d1"` |
| `assetsType` | string | 是 | 资源类型 id，稳定字符串（`Default` / `AB` / `AA`，Q-04 默认待裁决）；未实现类型显式报错（G2-06） | `"Default"` |
| `assetsPath` | string | 是 | 存「id 或相对地址」，**不存 URL、GUID**（G1-08）；悬空为 Fatal | `"model.demo.valve"` |

`TaskEntry`（`tasks[]` 元素）：

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `taskType` | string | 是 | 稳定字符串 id，指向 `task-types.json` 的 `types[].id`；未知为 Fatal（G1-04/G1-08） | `"note"` |
| `data` | object | 是 | **嵌套 JSON 对象，不是字符串里的 JSON**（G1-05）；按形态 / handler 声明的载荷形状校验（G1-06），无 handler 时至少校验「是对象」 | `{ "textKey": "demo.intro.c1.note.t1" }` |

`Step`（`steps[]` 元素）：

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `stepId` | string | 是 | `<clipId>.s<NN>`，全局唯一，发布后只追加不改名（G1-03/G1-12）；重复或形态错为 Fatal | `"demo.intro.c1.s01"` |
| `kind` | string | 是 | 条件类型 id；初版 `observe` / `operate` / `quiz`（Q-08 默认，待裁决）；未注册显式报错并停链，不当作立即完成（G1-12） | `"observe"` |
| `titleKey` | string | 是 | 文案 key（G1-03）；悬空为 Fatal（G1-08） | `"demo.intro.c1.s01.title"` |
| `param` | object | 否 | 条件私有载荷，可为空。内部字段由 `kind` 自行声明，本期只定义 `observe` 的 `waitSeconds`（必须 `> 0`，缺失或 `<= 0` 为 Fatal）；本期不校验其它 kind 的载荷字段，未知字段会被 `JsonUtility` 静默丢弃；若放文案 key 同受 R3/R6/R7/R11 约束（示意，待裁决） | `{ "waitSeconds": 3 }` |

步骤执行语义（Prepare → Waiting → Complete、协作式打断、`Next`/`Skip`/`Complete` 等价、跳转、事件时机、未注册条件的处置）属运行期行为，真源是 `steps.md`，本文只固定字段形态。

`steps` 为必填且**不得为空数组**（0 步 = Fatal，见 `steps.md` §2）。

### 4.5 `quiz/<clipId>.json`（最小形态，示意，待裁决）

需求仅给出「题库（有 quiz 形态时）」一句，未给字段。下列骨架对齐参考项目 Rehab 的 `quiz/<unitId>.json` 形态（见 §9 E-DATA-03），**全部字段标「示意，待裁决」**，不构成已裁决契约；裁决前校验器只强制 `schemaVersion` 与 clip 引用完整性。

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `clipId` | string | 是 | 指向 `clips/<clipId>.json` 的 `id`；悬空为 Fatal（G1-08） | `"demo.intro.c1"` |
| `sets` | array | 是（示意，待裁决） | 题集数组 | 见下 |
| `sets[].id` | string | 是（示意，待裁决） | 题集 id，点号分层 | `"demo.intro.c1.q1"` |
| `sets[].items` | array | 是（示意，待裁决） | 题目数组 | 见下 |
| `sets[].items[].options` | array | 是（示意，待裁决） | 选项 `[{key, text}]`，判定统一为 option key 集合比较 | `[{ "key": "a", "text": "..." }]` |
| `sets[].answers` | array | 是（示意，待裁决） | 答案为 option key 集合 | `["a"]` |

### 4.6 `i18n/<lang>.json`（最小形态，示意，待裁决）

需求仅给出「文案 key → 文本」一句。下表为最小骨架，除 `schemaVersion` 外均标「示意，待裁决」。

| 名称 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `<文案 key>` | string | 是（示意，待裁决） | key 点号分层，每段匹配 `[a-z][a-z0-9_]*`（G1-03）；中文只出现在 value，不进 key | `"task.note.name": "笔记"` |

`<lang>` 的取值集合（如 `zh-CN`）示意，待裁决；文案 key 的完整命名规则由 `key-naming.md` 定义，本文不复述。

### 4.7 `content/<clipId>.json`（内容表：展示文案、媒体与模型）

文件名须等于 `clipId`（G1-02）。**中文只出现在本表与 `i18n`**，页面 JSON 只引用 key / id。

| 字段 | 类型 | 必填 | 约束 | 示例 |
|---|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1`（§3） | `1` |
| `clipId` | string | 是 | 等于文件名与 `catalog.json` 中登记的 clip id | `"demo.knowledge"` |
| `texts[]` | array | 是 | `{key, title, body, blocks?}`；`key` 点号分层（G1-03）；`blocks` 可选，元素 `{kind:"note"\|"list"\|"table", text?/items?/rows?}` | `{"key":"kb.intro","title":"…","body":"…"}` |
| `images[]` | array | 是 | `{id, src, captionKey?}`；`src` 是**站点相对路径**（禁 URL / 盘符）；`captionKey` 指向 `i18n` | `{"id":"kb.img1","src":"media/kb/lv-01.webp"}` |
| `quizzes[]` | array | 是 | `{id, stem, options[{key,text}], answers[]}`；`answers[].key` 必须在 `options` 内 | 见 `content/crane.json` |
| `videos[]` | array | 否 | `{id, src, posterImageId?}`；`src` 站点相对路径；`posterImageId` 指向本表 `images[].id`；**文件缺失不是 Fatal**（降级为 poster + 文案） | `{"id":"kb.vid1","src":"media/kb/clip-01.mp4"}` |
| `models[]` | array | 否 | `{id, src, sidecar}`；`src` / `sidecar` 站点相对路径，**必须存在于 `web/public/` 下**（`check-config` 校验）；材质、贴图、包围盒**不在本表重复**，真源是 sidecar | `{"id":"model.fuzi","src":"models/fuzi.glb","sidecar":"models/fuzi.json"}` |

> **info 页的降级海报不用 `models[].posterImageId`**（该字段只存在于 `videos[]`）：页面级约定是本表 `images[]` 里 `id = "info.poster"` 的那一条，`views/info.ts` 直接按这个 id 取图。给某个模型单独配海报没有需求，所以字段不留在契约里（issue #91）。

`check-config.mjs` 对本表的强制项（任一命中即 Fatal，均有 `--self-test` 负例，issue #87）：

| 校验 | 说明 |
|---|---|
| 文件名 = `clipId` | `content/<x>.json` 的 `clipId` 必须等于 `<x>` |
| `models[].src` / `sidecar` 存在 | 按 `web/public/` 解析，取不到即 Fatal |
| `quizzes[].answers ⊆ options[].key` | 答案键必须在选项内 |
| `videos[].posterImageId` 可解析 | 指向本表 `images[].id` |
| `images[].src` / `videos[].src` 缺失 | **Degrade**（页面降级为占位 / poster，不阻断） |

`models[]` 与 sidecar 的分工（P3 起）：

- 内容表只登记「id + 两个路径」，页面 `stage.assetId` / `model-tree.assetIds` 通过 id 引用；
- sidecar（`web/public/models/<slug>.json`）是材质名、贴图、包围盒与三角面数的**唯一真源**，重跑 Blender 只更新 sidecar；
- Assets 侧只放 `Assets/Art/Models/src/<slug>.fbx`（Unity 自己导入），**不放 glb / sidecar / 贴图**（`D-20261209-01`）。

## 5 引用规则

1. **资产用 id / 键，不用路径 / GUID / URL**：`DataStructure.assetsPath` 存 id 或相对地址，禁止 URL、GUID、带盘符的本地路径（G1-08；术语表对 `assetsPath` 的约定）。
2. **文案用 key**：所有面向展示的名称 / 标题 / 描述字段（如 `displayNameKey`、`descKey`、`titleKey`）只存 key；中文只进 `i18n/<lang>.json`。id 与 key 的命名规则见 `key-naming.md`，本文只约束「必须是 key、必须可解析」。
3. **悬空引用启动前失败（G1-08）**：以下四类引用必须在加载 / 校验阶段（进入运行前）解析成功，否则 Fatal：
   - 题集引用：`quiz/<clipId>.json` 的 `clipId` 须命中 `catalog.json` 的 `clips[].id`；
   - 资源键：`DataStructure.assetsPath` 须能按 id / 相对地址解析到实际资产；
   - 文案 key：`displayNameKey` / `descKey` / `titleKey` 及载荷内的文案 key 须在 `i18n/<lang>.json` 中存在；
   - `stepId` 目标：`stepId` 须全局唯一且形态合法；跨文件引用（如桥命令的目标 step）须命中已声明步骤。
4. 错误信息必须**同时指出引用方与被引用 id**（G1-08 验收），格式见 §6。
5. 未知类型 / 未注册条件不得静默降级为「立即完成」：未知 `archetype` 为 Fatal，未注册条件按 G1-12 报错并停链，未注册 `handlerId` 为 Degrade（G1-04）。

## 6 校验规则表

错误级别：`Fatal` = 启动失败 / 整份拒绝，不进入运行；`Degrade` = 告警并降级处理，可继续运行（G1-04、G2-12）。

错误信息格式：`<文件>#<JSON 指针路径>`，必要时附级别前缀与 key=value（按 C-03 `[类名] 描述 { key=value }`）。
示例：`clips/<id>.json#/tasks/0/data/items/2/id`（G1-06 原文举例）。`schemaVersion` 错误须额外指出文件名与期望值（G1-01）。

| 需求编号 | 校验项 | 级别 | 错误信息（文件 + JSON 路径） |
|---|---|---|---|
| G1-01 | `schemaVersion` 存在、为 int、`= 1`；不符整份拒绝 | Fatal | `<file>#/schemaVersion`，含文件名与期望值 `1` |
| G1-02 | 多余文件 / 缺失文件 / 文件名与内部 `id` 不一致 | Fatal | `<file>#/id` 或目录项（无 JSON 路径时写文件名） |
| G1-03 | 任务类型 id 小写 kebab-case；内容 id / 文案 key 点号分层且每段 `[a-z][a-z0-9_]*`；`stepId` 形态 `<clipId>.s<NN>` | Fatal | `<file>#/<path>`，路径指向违规字段 |
| G1-04 | 未知 / 重复 `types[].id`；`archetype` 不存在；同 `order` 冲突 | Fatal | `task-types.json#/types/<i>/id` 等 |
| G1-04 | `handlerId` 已声明但未注册 | Degrade | `task-types.json#/types/<i>/handlerId` |
| G1-05 | `tasks[]` 以 `{taskType, data}` 承载；`data` 为嵌套对象而非字符串里的 JSON | Fatal | `<file>#/tasks/<i>/data` |
| G1-06 | 载荷必填字段、类型、引用关系；无 handler 时至少校验「是对象」（签名见 D-04） | Fatal | `<file>#/tasks/<i>/data/...`，例如 `#/tasks/0/data/items/2/id` |
| G1-07 | 装配失败返回错误列表、不返回半成品；同输入等价；一次解析多次读取不重复反序列化 | Fatal（装配失败） | 错误列表项带 `<file>#<path>` |
| G1-08 | 悬空引用（题集 / 资源键 / 文案 key / `stepId` 目标），须点名引用方与被引用 id | Fatal | `<file>#/<path>`，消息含引用方与被引用 id |
| G1-09 | 框架程序集无业务任务类型 id 字面量（样例程序集除外） | Fatal（门禁） | 源码文件 + 行号（静态扫描，非 JSON 路径） |
| G1-13 | 负例集在构建期脚本、运行期 `Validate`、EditMode 三处结论一致（全检出、级别一致） | Fatal（门禁不通过） | 按负例类别给出三处结论对照，见 §8 |
| G1-12 | 步骤条件：`kind` 未注册 / `observe` 缺 `param.waitSeconds` 或 `<= 0` / `steps[]` 为空数组 | Fatal | `<file>#/steps/<i>/kind`、`<file>#/steps/<i>/param` 或 `steps` 数组项 |
| G1-08 | `titleKey` 悬空 | Fatal（需求口径） | `<file>#/steps/<i>/titleKey`；**本期暂不校验**：i18n 全量引用校验随 `DataManager` 落地（`steps.md` §7） |
| G1-02 | `content/<x>.json` 文件名与内部 `clipId` 不一致 | Fatal | `content/<x>.json#/clipId` |
| G1-08 | 内容表内部引用悬空：`videos[].posterImageId` / `models[].sidecar` 指向的 id 不存在 | Fatal | `<file>#/<path>`，消息含引用方与被引用 id |
| G1-08 | 内容表媒体文件缺失（`images[].src` / `videos[].src` 取不到） | Degrade | web 侧渲染占位 / poster + 文案，**不阻断**（P5）；构建期只校验路径形态，不探文件 |

`Degrade` 场景不得静默：须按 G1-04 / G2-12 产生可见告警（日志 `[WARN]` 或任务置 inactive / 显示「暂未开放」），不刷 404、不空白。

## 7 负例集清单（对齐 S1-2 八类）

每类给最小构造法与期望错误；三处检出要求见 §8。路径中的 `<id>` / `<i>` 为占位符。

| # | 类别 | 最小构造法 | 期望错误（级别 / 位置） |
|---|---|---|---|
| 1 | `schemaVersion` 错 | 把任一数据文件顶层 `schemaVersion` 改为 `2` | Fatal；`<file>#/schemaVersion`，含文件名与期望值 `1`；不进入运行 |
| 2 | 未知 `taskType` | 在 `clips/<id>.json` 的 `tasks[0].taskType` 写 `task-types.json` 中不存在的 id | Fatal；`clips/<id>.json#/tasks/0/taskType`，点名未知 id |
| 3 | 重复 id | 在 `task-types.json` 的 `types[]` 中放两条相同 `id`；或在 `catalog.json.clips[]` 中放两条相同 `id` | Fatal；`task-types.json#/types/<i>/id` 或 `catalog.json#/clips/<i>/id` |
| 4 | 同 `order` | 在 `task-types.json` 中令两条 `types[].order` 相等 | Fatal；`task-types.json#/types/<i>/order` |
| 5 | 悬空引用 | 令 `datas[0].assetsPath` 指向不存在的资源键；或 `titleKey` 不在 `i18n`；或 `quiz/<id>.json.clipId` 不在 `catalog` | Fatal；对应 `#/<path>`，消息含引用方与被引用 id |
| 6 | 字段缺失或类型错 | 删掉 `tasks[0].data` 的必填字段，或把某字段类型写错（如 `order` 写成字符串） | Fatal；`clips/<id>.json#/tasks/0/data/...` 等完整路径 |
| 7 | `stepId` 重复或形态错 | 令两条 `steps[].stepId` 同值；或写成 `demo.intro.c1.step1`（不符合 `.s<NN>`） | Fatal；`clips/<id>.json#/steps/<i>/stepId` |
| 8 | 键命名违规 | 把 `types[].id` 写成大写 / 下划线风格；或把内容 id / 文案 key 的某段写成数字开头 / 含中文 | Fatal；`<file>#/<path>`，路径指向违规字段 |
| 9 | 内容表引用悬空 | 把 `content/<id>.json` 的 `videos[0].posterImageId` 改成不存在的 image id；或 `content/<x>.json` 的 `clipId` 与文件名不一致 | Fatal；`content/<id>.json#/videos/0/posterImageId` 或 `#/clipId` |

以上八类为 S1-2 的必检下限；G1-04 的 `handlerId` 未注册（Degrade）另设一个负例，验证告警与降级而非启动失败。

## 8 三层校验一致性（G1-13）

三处必须对**同一批样例数据**做**同样断言**，结论一致（全部检出、级别一致）：

| 层 | 入口 | 断言来源 | 通过条件 |
|---|---|---|---|
| 构建期校验脚本 | 单一入口命令的 `--self-test`（C-08） | 本文件 §6 校验规则表、§7 负例集 | §7 八类负例全部检出；正例集全绿、负例集全红；缺输入或缺产物必须红，不得假绿 |
| 运行期 `Validate` | `DataManager` 启动期 `Validate`，产出带路径与级别的 `ValidationReport`（G2-01；签名见 D-04） | 同 §6 / §7 | 每条报告含 `<文件>#<JSON 路径>`；Fatal 阻断启动，Degrade 告警降级 |
| EditMode 契约测试 | 新建测试程序集，读取同一批样例数据（C-08） | 同 §6 / §7 | 三处结论逐条对照一致；同一 JSON 装配两次结果 `Equals`（G1-07） |

> **本轮落地范围（web UI 阶段，2026-12-09）**：只落地两层——构建期 `tools/data/check-config.mjs` 与 web 运行期 `ui-schema/loader`。Unity 侧 `DataManager.Validate` 与 EditMode 断言**延后到 Unity 消费 `models[]` / `videos[]` 的批次**（`D-20261209-01` 已登记）；在此之前不得声称「四层一致」已成立。

一致性纪律：
1. 新增或修改一条校验规则，必须同批改「本文件 §6 表 → 构建期脚本断言 → 运行期 `Validate` 断言 → EditMode 测试断言」四处，任一处缺失视为未完成（C-06 / C-08）。
2. 三处共用同一套负例数据（`samples/invalid/`，每类至少一个），不各自另造数据；否则「结论一致」不可判定。
3. 构建期脚本 `--self-test` 每类问题必须能被检出；脚本正常模式校验不过则非零退出（对齐 E-DATA-07）。
4. 单一入口门禁汇总数据校验、契约比对、禁用模式扫描、出包戳校验，非零退出码表示失败（C-08）。

## 9 参考来源栏

分析结论见 `../Research/02-参考项目-任务与数据.md`；逐字原文见 `../Research/Excerpts/02-任务与数据.md`（域代号 `E-DATA`）。本项目只借用范式，不照抄其数值或词表。

| 主题 | 分析来源 | 摘录编号 | 借用 / 差异 |
|---|---|---|---|
| schema 是字段级真源、两份实现三处同批改 | `../Research/02` §1.1、§4.1 | E-DATA-01 | 借用；对应本文 §1 与 §8 一致性纪律 |
| `schemaVersion` 强校验、不匹配整份拒绝 | `../Research/02` §1.2、§5 K4 | E-DATA-02 | 借用机制；Rehab 值为 `2`，本项目取 `1`（§3） |
| `stepId` 契约形态、两套词表故意不同名 | `../Research/02` §1.2、§2.2、§6 第 4 条 | E-DATA-03、E-DATA-24 | 借用 `<id>.s<NN>` 形态；词表分离原则在本项目体现为 `archetype` / `kind` 各有词表，不混用 |
| key 命名目标、层级格式、i18n 中文分离 | `../Research/02` §1.3、§4.1 | E-DATA-04、E-DATA-05 | 规则归 `key-naming.md`；本文只约束「用 key、可解析」 |
| 零镜像、单份真源、WebGL 产物副本非第二真源 | `../Research/02` §1.4、§6 第 1/2 条 | E-DATA-06、E-DATA-09 | 归 `data-source.md`；本文只固定文件布局 |
| 构建期 `--self-test` + 校验不过 exit 1 | `../Research/02` §1.4、§5 K8 | E-DATA-07 | 借用；对应本文 §8 构建期层 |
| 运行期 `Validate` 只报不抛 + EditMode 契约测试 | `../Research/02` §1.4、§5 K8 | E-DATA-08 | 借用；对应本文 §8 运行期 / EditMode 层 |
| JSON 引用资产用键名不用路径 / GUID | `../Research/02` §5 K10 | — | 借用；对应本文 §5 第 1 条 |
| 启动时预载过多拖住 `loading.end` | `../Research/02` §5 K14 | — | 归 `data-source.md`（G2-13）：启动只读目录 + 按需装载 |

## 10 待裁决项

按 D-05 纪律，全部挂 Q/D 编号；本文不新增裸 `[待确认]`。

| 编号 | 待决 | 本文当前处理 | 影响 |
|---|---|---|---|
| Q-06 | JSON 库：Newtonsoft 或 `JsonUtility` | 本文不预设库，只约定 `tasks[].data` 是**嵌套 JSON 对象**；载荷以原始 JSON 交给 handler 解析。落地前先核对 `Packages/manifest.json` 现状再定 | G1-07 装配、G3-03 严格解析；D-04 的 `ValidationReport` 载体依赖所选库 |
| Q-07 | web 技术栈与目录；工具 / 契约落点；`StreamingAssets/Config/` 目录名 | 按需求示意写 `StreamingAssets/Config/`；目录名改动须同批改 `PathConfig` 与 web 映射。web/tools/contracts 默认在 `web/`、`tools/`、`contracts/`（Assets 外，Q-07，待裁决） | 本文 §2 全部路径；另见 D-02（GitHub 白名单不含上述三目录，须负责人拍板通道） |
| Q-09 | 契约真源形态：契约文件生成 TS / C#，还是手写 + 字段集比对 | 默认「契约文件为真源 + 门禁比对字段集合」，与 G1-01 / 本文 §1 的「设计文档为真源」冲突即 D-03；未裁决。当前按本文为真源、门禁比对实现（§1 第 3 条） | §1 权威声明、§3 第 4 条、G2-09；裁决后须改门禁比对方向 |
| D-04 | `IData.AssemblyData<T>` 返回 T，却要求「失败返回错误列表」 | 现有签名 `T AssemblyData<T>(string data)` 无法带错误列表（G1-07）。本文 §6 / §8 按「返回带路径与级别的错误列表」语义描述，不预设签名；偏差登记建议「保留四方法原签名 + 新增 `ValidateDataDetailed` 返回 `ValidationReport`」，待负责人裁决 | G1-07、G2-01、§6 第 G1-06/G1-07 行、§8 运行期层 |

裁决后回写 `../raw-requirement.md` 与 `AGENTS.md`（由负责人或授权 agent），并同批更新本文件对应章节；本文件不自行裁决。
