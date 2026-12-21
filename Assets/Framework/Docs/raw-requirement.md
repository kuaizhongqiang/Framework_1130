# 原始需求

读者：AI / 人
类型：需求真源（目标、范围、验收、阶段）
权威：本文件定义「做什么、做到什么算完成」；纪律以 `AGENTS.md` 为准；字段、键名、消息表等契约落地时写进设计文档（目录待定，建议 `Assets/Framework/Docs/design/`），本文件不替代契约
状态：2026-11-30 重写。「实现目标」由概述扩展为可执行条目；各目标的标题与一句话定义保持原文；标 [待确认] 的为未决口径，已给出默认值以便先行开发，负责人拍板后去掉标记
依赖：`Research/README.md`（调研索引）、`Research/05-综合分析与改进建议.md`（当前 gap 与改进建议）、仓库根 `AGENTS.md`

## 阅读约定

- 编号：目标条目 `G1-xx` / `G2-xx` / `G3-xx`，公共约束 `C-xx`，待决项 `Q-xx`，总验收 `AC-xx`。
- 每条需求都带「验收」：必须能用命令、脚本、日志或编辑器内的具体操作判定；「代码已写好」不算完成。
- 统一完成口径：编译 0 error、Console 0 error，且本条验收逐项通过；契约类改动同批回写设计文档与门禁。
- 「[待确认]」表示产品口径、范围或外部依赖尚未拍板（见「待决项」）。未拍板前按文中默认值开发，不自行把默认值当成既定事实扩散。
- 「不做」与「待决」之外的内容均属本期范围。

## 参考项目

历代框架与参考项目的路径与原标注保持不变；右侧两列是调研后的取舍（依据见 `Research/01`~`03`）。

| 工程路径 | 原标注 | 主要服务 | 取 | 不取 |
|---|---|---|---|---|
| `F:\Project\MCV_Module_0715` | 第一代 | 公共 | 单例 + 管理器 + 日志门面的骨架起点 | 非泛型事件总线（0802 已替换） |
| `F:\Project\MCV_Module_0802` | 第二代 | G1 / G3 | 泛型 `EventBus<T>`；`StepSystem_Manual` 的步骤机制 | 包化形态 |
| `F:\Project\MCV_Module_0928` | 第三代 | G1 / G2 | Controller 去 Mono；`JsonReaderWriter` 同步 / 异步双通道；数据门禁思路 | 构建钩子用 SO 全量覆盖 JSON 的做法 |
| `F:\Project\MCV_Module_1102` | 第四代 | G1 / G3 | 稳定字符串 id + 目录 + 注册表的开集；信封 + 两段式确认 + manifest 范式；框架 / 业务归属判据 J1~J3 | 其桥是编辑器 / EXE 通道，不是 WebGL 桥，传输层不取 |
| `F:\Project\Tuanjie_Structure` | 第0代 | 公共 | Service + MVC 概念来源 | — |
| `F:\Project\HumanAnatomyVirtualTraining_2026_v1` | 人体展示功能参考 | G2 | JSON 层级数据；场景物体名即数据键；WebGL 落盘降级；启动等待链；设计方法论 13 条 | 男女双份 JSON 与 `_L/_R` 重映射 |
| `F:\Project\Low-voltageElectricalSimulationSoftware` | 模型展示参考 | G2 | `PackageType`（Default / AA / AB）分链 + 统一缓存键；Provider 扩展点；按单元装卸与卸载三步顺序 | `{器件}_{任务}_{资源}` 键规则与 `clip_*` 粒度 |
| `F:\Project\MechanicalDesignManufacturingAutomationVirtualMuseum` | 漫游展览类 + web/unity 参考 | G2 / G3 | 桥三通道；信封 + 方向表 + 严格解析；单一真源 + sha256 对账；纯 http 下的 fetch 绕行 | 21 条业务消息名；`Bridge` / `OnBridgeMessage` / `__museumBridge` 命名；GLB 白膜（除非需要 Three.js 检视） |
| `F:\Project\VRFInstallationCommissioningTrainingSimulation\trunk` | unity展览 + 步骤逻辑 | G1 | 三阶段步骤机；协作式打断；枚举开集纪律 | 「一个 TaskType 一个常驻 Controller」的强绑定 |
| `F:\Project\RehabilitationProject_TK_2027` | 人物工作参考 | G1 / G2 / G3 | schema v2 与「一个关注点一个文件」；key 命名；数据门禁四件套；命令信封与 `ICommandHandler` 注册表 | web-only UI；仅 4 种条件；HDRP 材质；人物 composite clip 链路（本期不做） |

## 实现目标

### 总览

| 目标 | 完成定义（一句话） | 依赖 |
|---|---|---|
| G1 数据化任务参数组装 | 新增一个「数据级任务」只改 JSON；新增一个「定制任务」只加 1 个 handler 类 + 1 处注册 + 1 条目录项；两者都不改框架程序集 | 公共约束；G2 的本地数据来源 |
| G2 数据来源泛化以及web数据一致性 | 业务代码只经统一接口取数据，切换来源只改配置；web 与 Unity 读同一份文件，字段口径由同一份契约约束，一致性可被机器判定 | 公共约束 |
| G3 web - unity 通讯的拓展性 | 新增一条消息只需「契约加一项 → 两端各加一个 handler 并登记」，不新增 native 方法、不改信封 / 分发 / 节流 / 计数；只改一端会被门禁发现 | G1 的任务事件；G2 的 manifest |

推进顺序：公共约束 → 基础设施与工具 → UI 界面设计（四种任务形态 + 可观测面） → web 壳的开发（浏览器 web + Windows EXE Electron 双形态，Q-13） → G1 与 G2 的本地部分 → web unity 集成调试 → G3 通讯拓展 → 样例与总验收。G3 的端到端验证需要 WebGL 出包，见 Q-02；九阶段与 GitHub milestone 一一对应，见 `README.md` §4。

### 公共约束（三个目标共同遵守）

| 编号 | 约束 | 验收 |
|---|---|---|
| C-01 | 分层与依赖：新代码落入既有 asmdef，依赖方向 `Utils ← ServeBase ← Commen`、`Interfaces ← Objects`，`Models` / `Components` 不反向依赖 `Commen`；跨模块引用改 `references`，不靠 `Assembly-CSharp`；不改 `Commen` 目录名、asmdef 名与 `Framework.Common` 命名空间 | 编译 0 error；评审可见 `references` 变更清单 |
| C-02 | 单例生命周期：管理器继承 `SingletonGlobalMgr<T>`，`DelayInit` 末尾置 `isInit = true`；提供启动等待链，按依赖顺序等待各管理器 `IsInit`，逐项带超时，超时或失败用 `Log.Error` 报出管理器名 | 启动日志按序出现各管理器就绪；人为让某管理器不置 `isInit` → 出现超时 Error，而不是静默卡住 |
| C-03 | 日志：统一走 `Framework.Utils.Log`，业务代码不出现 `Debug.*`；日志体采用 `[类名] 描述 { key=value }` 便于 grep | 门禁扫描 `Debug.Log*` 只命中 `Log.cs` |
| C-04 | 事件：进程内状态流转用泛型 `EventBus<T>`（一类型一总线），订阅 / 退订成对（`OnDestroy` 兜底）；不做参数透传与拉取查询 | EditMode 测试：订阅 → 发布 → 退订 → 再发布不触达；订阅 / 退订成对列入评审清单 |
| C-05 | 开集：任务类型、条件类型、桥消息 type、资源类型的标识一律是稳定字符串（常量类 + 目录 / 注册表）；若用枚举（如 `AssetsType`）只追加、不插入、不改序；未知标识显式报错，不静默降级 | 未知 id 用例得到约定级别的日志与处置（分级见 G1-04） |
| C-06 | 契约先于实现、两端同批：schema、键名、`stepId`、消息表、桥三名（对象名 / 入口方法名 / 页面宿主名）先写进设计文档，Unity 与 web 同批修改；只改一端视为未完成 | G2-09、G3-04 的契约门禁通过 |
| C-07 | WebGL 可行性：运行时代码不做同步 IO、不依赖本地进程；编辑器专用代码用 `#if UNITY_EDITOR` 隔离；`Resources/` 只放必须常驻的极少配置，不当作绕开资源通道的出口 | 门禁文本扫描通过；WebGL 样例包可运行 |
| C-08 | 静态门禁与测试：提供**单一入口命令**跑全部静态门禁（数据校验、契约比对、禁用模式扫描、出包戳校验），非零退出码表示失败；每项门禁带负例自检，缺输入或缺产物必须红，不得假绿；新建 EditMode 测试程序集承载契约测试（用 Unity Test Runner 运行，不跑 `dotnet build`） | 删除一个必需产物 → 门禁红；负例集全红、正例集全绿 |
| C-09 | 仓库与编码：`AGENTS.md` §3 全部红线适用于本文所有交付物，其中影响最大的是：不手写 `.meta`；目录名不得为 `Build` / `build` / `Builds` / `builds`；提交按显式路径；UTF-8、无 emoji；GitHub 只走 PR | 提交后按 `AGENTS.md` 回读字节与 `.meta` 配对 |

### 目标一：数据化任务参数组装

> 原文：训练 / 实训任务用数据（JSON 配置）描述并组装为可运行的任务参数，内容与代码分离。

**完成定义**：给定一组 JSON 数据，框架无需改 C#、无需重新编译，就能完成「加载 → 校验 → 装配 → 运行」。新增数据级任务只改 JSON；新增定制任务只加 1 个 handler 类、1 处注册、1 条目录项。

**术语**

| 术语 | 含义 |
|---|---|
| `ProjectData` → `ProjectClip` | 沿用现有两级结构；clip 是一个可进入的教学 / 实训片段 |
| `DataStructure` | 沿用现有的资源引用单元（`id` / `assetsType` / `assetsPath`），`assetsPath` 存「id 或地址」，不存 URL、GUID |
| 任务（Task） | clip 内的一个可进入环节，由 `taskType`（稳定字符串 id）+ `data`（载荷）组成；现有 `taskKey` 裸字符串演进为 `taskType` |
| 任务类型目录 | `task-types.json`，开集；每项声明 id、形态、可选 handler、展示 key、排序、是否启用 |
| 形态（archetype） | 框架内置的几种通用任务执行形态，数据级任务只能从中选一种；初版清单见 Q-03 |
| handler | 定制任务的行为扩展点，显式注册，不反射扫描 |
| 任务参数（TaskParams） | 装配产物：纯 C# 对象，含解析后的载荷、已解析的资源引用、步骤序列、文案 key，不持有场景对象 |

**范围**

- 做：任务数据 schema 与版本、任务类型目录（开集）、加载 → 校验 → 装配 → 运行流水线、最小步骤模型（Q-08）、文案 key 化、三层校验、样例数据与负例数据。
- 不做：具体业务内容与题库迁移；人物动画链路（Timeline → Animator）；业务 UI 面板与视觉（受 Q-01 约束）；可视化配置编辑器（本期以手写 JSON + 校验为准）；第四代的编辑器 / EXE 运维桥。

**需求条目**

| 编号 | 需求 | 验收 |
|---|---|---|
| G1-01 | schema 真源与版本：字段级真源是设计文档（建议 `design/data-schema.md`）；每个数据文件顶层带 `schemaVersion`（int），不匹配则**整份拒绝**；C# 模型、校验器（以及 web 侧类型，见 G2-09）三处同批改 | 把任一数据文件的 `schemaVersion` 改错 → 启动日志 `[ERROR]` 指出文件名与期望值，且不进入运行 |
| G1-02 | 一个关注点一个文件：类型目录、clip 索引、clip 内容、题库、文案各自独立文件（布局见下） | 校验器对「多余文件 / 缺失文件 / 文件名与内部 id 不一致」逐一报错 |
| G1-03 | id 与键命名：任务类型 id 用小写 kebab-case；内容 id 与文案 key 用点号分层，每段匹配 `[a-z][a-z0-9_]*`；`stepId` 形如 `<clipId>.s<NN>`；中文不进 id，只进文案表 | 命名违规的负例全部被校验器检出，错误信息含文件与 JSON 路径 |
| G1-04 | 任务类型目录（开集）与启动期分级处置：未知 / 重复 id、`archetype` 不存在、同 `order` 冲突 → **Fatal**（启动失败）；`handlerId` 已声明但未注册 → **Degrade**（该类型降级为通用展示并告警） | 4 个负例各得到约定级别的日志与处置 |
| G1-05 | 任务条目形态：clip 以 `tasks:[{taskType, data}]` 承载任务，不再为每种任务类型新增 C# 字段或 `switch` 分支；`data` 在文件里是嵌套 JSON 对象，不是字符串里的 JSON | 新增一种数据级任务类型后，`git diff` 中没有 `.cs` 文件 |
| G1-06 | 载荷校验：每个形态 / handler 声明自己的载荷形状（必填字段、类型、引用关系）；加载期按声明校验并报告 JSON 路径（如 `clips/<id>.json#/tasks/0/data/items/2/id`）；无 handler 的通用任务至少校验「是对象」 | 缺必填字段、类型错误两类负例报出完整路径 |
| G1-07 | 装配：实现 `IData.AssemblyData<T>(string)`——JSON 文本 → 校验 → 强类型模型，失败返回错误列表，不返回半成品；装配产物不含 UnityEngine 场景对象；同一输入多次装配结果等价；一次解析多次读取，读取任务**不得触发重复反序列化** | EditMode 测试：同一 JSON 装配两次结果 `Equals`；对同一任务连续读取 100 次，反序列化计数为 1 |
| G1-08 | 引用完整性：资源引用用 id / 键，不用路径、GUID、URL；文案用 key；悬空引用（题集、资源键、文案 key、`stepId` 目标）在启动前校验阶段即失败 | 悬空引用负例报错并指出引用方与被引用 id |
| G1-09 | 框架 / 业务边界（J1~J3）：框架程序集内不出现具体业务任务类型 id 与具体业务文案，业务类型 id 只出现在数据与宿主 handler 注册处；同一常量不得在两处靠人同步 | 门禁扫描框架程序集无业务类型 id 字面量（样例程序集除外） |
| G1-10 | handler 扩展点：最小契约 `ITaskHandler`（`Id`、`OnEnter(ctx)`、`OnExit(ctx)`）+ 显式注册表；内置形态也实现同一接口，不是特例；重复注册同一 id 报错 | 新增示例 handler：改动仅 1 个类 + 1 处注册 + 1 条目录项，框架程序集零改动 |
| G1-11 | 内置形态：按 Q-03 的默认清单实现，新增「同形态」任务零 C#；可运行的含义是被形态默认执行器或 handler 驱动，并发出 `TaskEnteredEvent` / `TaskCompletedEvent`（经 `EventBus<T>`），可见于日志与桥（G3-11）；展示层不在本目标内 | 样例中每种形态各有 1 个任务，走完整流程并在日志中看到两个事件 |
| G1-12 | 最小步骤模型（Q-08）：`steps[]` 含 `stepId`、`kind`、文案 key；三阶段 Prepare → Waiting → Complete；所有 Waiting 阻塞点支持协作式打断；`Next` / `Skip` / `Complete` 语义等价；条件走注册表（初版 `observe` / `operate` / `quiz`），**未注册条件显式报错并停链，不当作立即完成**；`stepId` 全局唯一，发布后只追加、不改名 | 用例：跳回 `s01` 再走，状态正确；未知条件 id → Error + 停链；`stepId` 重复 → 校验失败 |
| G1-13 | 三层校验一致：构建期校验脚本（带 `--self-test`，每类问题必须能被检出）、运行期启动 `Validate`、EditMode 契约测试读取同一批样例数据做同样断言 | 负例集合上三处结论一致（全部检出，级别一致） |

**数据布局（示意，字段以 schema 文档为准）**

```
StreamingAssets/Config/              与 PathConfig.ConfigPath 对应；目录名改动须同批改 PathConfig 与 web 映射 [待确认]
├─ manifest.json                     生成物，不手写（G2-08）
├─ task-types.json                   任务类型目录（开集）
├─ catalog.json                      ProjectData：clip 索引（id / name / order / enabled）
├─ clips/<clipId>.json               ProjectClip：tasks[] / datas[] / steps[]
├─ quiz/<clipId>.json                题库（有 quiz 形态时）
└─ i18n/<lang>.json                  文案 key → 文本
```

`task-types.json`（示意）：

```json
{
  "schemaVersion": 1,
  "types": [
    { "id": "note", "archetype": "static", "handlerId": null,
      "displayNameKey": "task.note.name", "descKey": "task.note.desc",
      "order": 10, "active": true }
  ]
}
```

`clips/demo.intro.c1.json`（示意）：

```json
{
  "schemaVersion": 1,
  "id": "demo.intro.c1",
  "name": "演示片段",
  "datas": [
    { "id": "demo.intro.c1.d1", "assetsType": "Default", "assetsPath": "model.demo.valve" }
  ],
  "tasks": [
    { "taskType": "note", "data": { "textKey": "demo.intro.c1.note.t1" } }
  ],
  "steps": [
    { "stepId": "demo.intro.c1.s01", "kind": "observe", "titleKey": "demo.intro.c1.s01.title" }
  ]
}
```

**交付物**

| 类别 | 内容 | 建议落点 |
|---|---|---|
| 模型 | `ProjectData` / `ProjectClip` / `TaskEntry` / `DataStructure` 演进；`TaskTypeDefinition`；步骤与载荷声明模型 | `Framework.Models` |
| 接口 | `ITaskHandler`、`TaskContext`；`IData` 的实现所需的扩展（见 G2-01） | `Framework.Interfaces` |
| 实现 | `DataManager`（加载 / 校验 / 装配 / 查询）、任务类型目录、handler 注册表、步骤管理器、内置形态执行器 | `Framework.Common`（程序集拆分另议，须符合 C-01） |
| 数据 | 样例数据 `samples/valid/`、负例数据 `samples/invalid/`（每类问题至少一个） | 样例工程（阶段 7） |
| 工具 | 数据校验脚本（含 `--self-test`） | `tools/data/` [待确认 Q-07] |
| 测试 | EditMode 契约测试 | 新建测试程序集 |
| 文档 | `design/data-schema.md`（字段级真源）、`design/key-naming.md` | `Assets/Framework/Docs/design/` |

**验收场景**

- S1-1 零代码新增：复制样例中的 `note` 任务，仅改 JSON 新增一个同形态任务 → 重新运行 → 日志出现装配成功与 `TaskEnteredEvent`；`git diff` 不含 `.cs`。
- S1-2 负例：以下 8 类坏数据——`schemaVersion` 错、未知 `taskType`、重复 id、同 `order`、悬空引用、字段缺失或类型错、`stepId` 重复或形态错、键命名违规——构建期脚本、运行期 `Validate`、EditMode 测试三处均检出，且错误信息含「文件 + JSON 路径」。
- S1-3 定制任务：新增示例 handler → 改动清单只有 1 个类、1 处注册、1 条目录项。
- S1-4 步骤：样例 clip 走完 3 步；中途跳回 `s01` 再走，状态不错乱；把某步条件 id 改成未注册值 → `Log.Error` + 停链。

### 目标二：数据来源泛化以及web数据一致性

> 原文：统一数据获取接口，屏蔽本地（StreamingAssets / Config / 资源包）与 web 来源差异；web 与 Unity 共用同一份数据，字段口径一致。

**完成定义**：业务代码只经 `IData` 与 `AssetsManager` 取数据和资源，代码里看不到路径拼接、`File.*`、`UnityWebRequest` 细节；切换来源只改配置；web 页面与 Unity 读取的是同一个文件集（同一 URL 空间、零镜像），两端字段由同一份契约约束，一致性可由门禁和运行期哈希对账判定。

**范围**

- 做：数据来源抽象与来源链、资源来源门面（`Default` + `AB` + `AA`；`AA` 已由 2026-12-21 K9 启用，见 Q-04）、单一真源与分发、manifest 与版本戳、字段契约比对、web 数据加载器与最小状态页、运行期哈希对账。
- 不做：真实业务资源的打包与迁移；CDN 与服务端；web 端内容编辑器（原「`AA` 的完整实现（未拍板前）」已由 2026-12-21 K9 覆盖并移出不做项）。

**来源与资源链路（示意）**

```
业务代码 / handler
      │  只认 IData / AssetsManager（不见路径、URL、File）
      ▼
  DataManager ── 解析 + 校验 + 缓存 ──► 校验报告
      │  按「来源链」顺序取文本
      ▼
  IDataSource（可替换实现，接口名为建议）
   ├─ StreamingAssetsSource   本地：UnityWebRequest 读 StreamingAssets（Editor / PC / WebGL 同一条代码路径）
   ├─ HttpSource              远端：基础 URL + 版本戳
   └─ BrowserFetchSource      仅当纯 http 的 WebGL 部署下 UnityWebRequest 被拒时启用（Q-05）

  AssetsManager ── 按 DataStructure.assetsType 分派 ──► Default | AB | AA（缓存键统一为资源 id）
```

`manifest.json`（生成物，示意）：

```json
{
  "schemaVersion": 1,
  "dataVersion": "<由文件清单哈希得出>",
  "files": [ { "path": "task-types.json", "bytes": 812, "sha256": "..." } ]
}
```

**需求条目**

| 编号 | 需求 | 验收 |
|---|---|---|
| G2-01 | `IData` 落地：保留现有四方法签名，语义明确——`AssemblyData` 文本 → 模型、`GetData` 取缓存模型、`SaveData` 持久化、`ValidateData` 校验；因 `bool ValidateData` 承载不了错误信息，以**新增类型 / 重载**提供带路径与级别的 `ValidationReport`，不破坏既有签名 | EditMode 测试覆盖四方法；校验失败时能取到错误列表 |
| G2-02 | 来源抽象：`IDataSource` 异步读取文本，返回 `{ok, text, error, sourceId, version}`；至少实现 `StreamingAssetsSource` 与 `HttpSource` | 同一份 JSON 经两种来源读出，sha256 相同 |
| G2-03 | 来源链与回退（配置驱动）：来源顺序写在独立配置文件（放 `StreamingAssets/` 根，不放会被分发清理的数据目录）；远端失败回退本地内置同版本数据并告警；当前来源、版本、回退次数可查询 | 断开 HTTP → 自动回退，日志含 `[WARN]` 回退记录；版本不一致 → 拒绝并 `[ERROR]` |
| G2-04 | 禁同步 IO：运行时读取不得用 `File.ReadAll*` / `Directory.*` 读 StreamingAssets 内容，一律异步；编辑器专用工具须 `#if UNITY_EDITOR` | 门禁扫描通过；WebGL 样例包中数据加载成功 |
| G2-05 | 写入通路：`SaveData` 按平台定义落点（PC / Editor 与 WebGL 分别说明），失败返回 `false` 并 `Log.Warning` / `Log.Error`，不静默；写出统一 UTF-8 无 BOM，读取容忍 BOM。本期写什么数据（进度、成绩等）见 Q-11 | 含中文数据写读往返，逐字节一致；人为制造写失败 → 返回 `false` 且有日志 |
| G2-06 | 资源来源门面：`AssetsManager` 按 `assetsType` 分派 `Default` / `AB` / `AA`；缓存键统一为资源 id；`assetsPath` 存 id / 相对地址；未知类型 / id 显式报错；AB 名末段小写；卸载顺序（池 → 缓存 → bundle）与在途加载作废（token）写进设计文档后再实现 AB。**[2026-12-21 K9 更新]** `AA` 已实现（经门面：Editor/standalone 走 `Addressables.LoadAssetAsync`，WebGL 走 `aa/stage-index.json` + fetch jslib + `AssetBundle.LoadFromMemoryAsync`），不再回「尚未实现」 | 样例中 1 个 `Default` 资源与 1 个 `AB` 资源经同一接口取到；`AA` 经门面加载成功（K9）；未知 id / 未登记类型 → 明确 Error |
| G2-07 | 单一真源、零镜像：数据只在一处存在（默认 `StreamingAssets/Config/`）；web 开发期经同一 URL 前缀映射到该目录，发布时拷贝同名目录到站点根；WebGL 产物里的 `StreamingAssets` 副本是构建产物，不是第二真源；仓库中不得出现手工维护的第二份副本 | 门禁：`web/` 下无手工维护的数据副本；发布产物与源目录逐文件 sha256 对账通过 |
| G2-08 | manifest 与版本戳：生成 `manifest.json`（文件清单、大小、sha256、`schemaVersion`、`dataVersion`），不手写；两端加载前先读 manifest；出包 / 发布前必须写入版本戳，数据 URL 带 `?v=<dataVersion>`，避免旧缓存 | 改一个数据文件而不更新戳 → 发布门禁 FAIL；两侧 `schemaVersion` 不一致 → FAIL |
| G2-09 | 字段口径一致：字段真源与两端实现的形态见 Q-09（默认：契约文件为真源，生成 TS 类型，C# 模型手写并由门禁比对字段集合）；字段名两端逐字一致（camelCase） | 在 C# 模型里把一个字段改名而不同步 → 契约门禁 FAIL |
| G2-10 | web 数据加载器：先读 manifest，再并发取其余文件；任一 404、解析失败、悬空引用都抛**可读错误**，不「尽量加载」；产物 URL 只在一处拼接，相对发布根 | 删掉被引用的一个文件 → 页面显示含文件名的可读错误，不白屏、不假绿 |
| G2-11 | 运行期哈希对账：Unity 加载完成后经桥上报 `data.loaded`（`schemaVersion` / `dataVersion` / 来源 / 各文件 sha256）；web 用自己 fetch 的结果比对并显示「一致 / 不一致」及差异文件 | 正常 → 一致；篡改发布产物中一个文件 → 页面报不一致并指出文件 |
| G2-12 | 缺席与降级：**必需**数据缺失 → Fatal（启动失败，指出文件名）；**可选**数据或素材缺失 → 降级（任务置 inactive 或显示「暂未开放」），不刷 404、不空白 | 两类缺失各一个用例，处置符合约定 |
| G2-13 | 启动策略：启动只读 manifest 与目录（catalog），任务数据按需装载；记录各阶段耗时，预算值在设计文档设定 [待确认] | 启动日志含各阶段耗时；打开某 clip 时才出现其数据文件的加载日志 |

**交付物**

| 类别 | 内容 | 建议落点 |
|---|---|---|
| 接口与实现 | `IDataSource` 及其实现；`DataManager` 的来源链；`AssetsManager`（`Default` / `AB` / `AA`）；`AddressableManager` 为 `AA` 分支实现（K9：Editor/standalone 走 Addressables，WebGL 走 stage-index + fetch jslib + `AssetBundle.LoadFromMemoryAsync`；由门面统一调用） | `Framework.Interfaces` / `Framework.Common` |
| 工具 | manifest 生成与对账脚本；发布脚本（拷贝数据目录、写版本戳、校验两侧一致）；契约比对脚本 | `tools/` [待确认 Q-07] |
| web | 数据加载器、类型（生成物）、最小状态页（展示任务目录、任务详情、哈希对账结果） | `web/` [待确认 Q-07] |
| 文档 | `design/data-source.md`（来源链、版本戳、回退规则、写入落点）、`design/assets.md`（三链、缓存键、卸载顺序） | `Assets/Framework/Docs/design/` |

**验收场景**

- S2-1 来源切换：同一份数据，仅改来源配置，先走本地再走 HTTP，业务代码零改动，读出内容 sha256 相同。
- S2-2 回退：运行中断开 HTTP → 回退本地并告警；恢复后下次启动重新走远端。
- S2-3 两端一致：web 状态页展示的任务字段值与 Unity 的 `data.loaded` 对账结果为「一致」。
- S2-4 漂移检测：故意只改 C# 模型的一个字段名，或只改发布产物的一个文件 → 契约门禁 / 对账 FAIL。

### 目标三：web - unity 通讯的拓展性

> 原文：web 与 Unity（WebGL）桥接通讯：信封 + 消息 type 分发，消息可扩展、两端同批维护。

**完成定义**：新增一条消息只需「在契约源文件加一项（type、方向、载荷形状、语义）→ 两端各加一个 handler 并登记」，不新增 native（`.jslib`）方法，不新增 `SendMessage` 目标方法，不改信封 / 分发 / 节流 / 计数代码；只改一端会被静态门禁发现；新旧版本混跑时，未知消息被忽略而不崩溃。

**范围**

- 做：三通道传输、信封与严格解析、契约源与代码生成、handler 注册表分发、语义范式（期望值 / 事实 / 申请 / 回执）、启动握手与补发、降级矩阵、可观测、事件到桥的映射、web 桥骨架与加载器、WebGL 出包与发布流程、端到端冒烟。
- 不做：业务消息（`room.*` 一类）；Unity 内的业务 UI；第四代的编辑器 / EXE 运维桥；Agent / MCP 服务。

**传输与信封**

| 通道 | 方向 | 机制 | 写错的后果 |
|---|---|---|---|
| 1 | C# → JS | `Assets/Plugins/*.jslib` + `[DllImport("__Internal")]`，声明包在 `#if UNITY_WEBGL && !UNITY_EDITOR` 内并给编辑器空实现 | 编译期链接失败，构建即报错 |
| 2 | JS → C# | `SendMessage(桥对象名, 入口方法名, json字符串)`，入口方法唯一 | 运行期按名查找，**静默失败**，须靠启动自检与计数暴露 |
| 3 | jslib 内部转发 | 仅在通道 1 不可用时兜底 | 逻辑分散难调试，默认不用 |

信封（示意；`v` 两端对称，`id` 可选，带 `id` 的命令必须收到 `command.result`）：

```json
{ "v": 1, "type": "task.entered", "id": "optional", "payload": { "clipId": "demo.intro.c1", "taskType": "note" } }
```

桥三名的默认值（三处同批：`.jslib` + C# 桥 + 页面；见 Q-10）：GameObject `Bridge`、入口方法 `OnBridgeMessage`、页面宿主 `window.__frameworkBridge`。

**种子消息表**（只含框架通用语义，名称 [待确认]；业务消息由业务 / 样例按扩展流程新增）

| type | 方向 | kind | 载荷 | 说明 / 丢了会怎样 |
|---|---|---|---|---|
| `bridge.hello` | 双向 | 握手 | `{protocol, buildId, capabilities[]}` | 两端连上后各发一次；丢了则按最小能力集（v1）运行 |
| `boot.ready` | Unity → web | 事实 | 无 | 启动等待链完成且 manifest 已加载后发出；丢了遮罩不解除，**必要条件** |
| `data.loaded` | Unity → web | 事实 | `{schemaVersion, dataVersion, source, files[{path, sha256}]}` | 供 G2-11 对账；丢了无法在运行期证明一致 |
| `state.query` | web → Unity | 查询 | 无 | Unity 回 `state.snapshot` |
| `state.snapshot` | Unity → web | 事实 | `{phase, clipId?, taskType?, stepId?, bridge: stats}` | 页面状态来源；含桥统计 |
| `task.request` | Unity → web | 申请 | `{clipId, source}` | 3D 内点选发起，**不是事实**；决策权在页面，页面校验后回 `task.start` |
| `task.start` | web → Unity | 命令（带 `id`） | `{clipId}` | 丢了任务不启动；Unity 以 `command.result` 回执 |
| `task.entered` / `task.completed` | Unity → web | 事实 | `{clipId, taskType}` | 由 EventBus 事件映射导出；丢了页面状态滞后 |
| `step.enter` / `step.complete` | Unity → web | 事实 | `{stepId}` | 同上 |
| `step.next` | web → Unity | 命令（带 `id`） | `{stepId}` | `stepId` 与当前步不符则拒绝（防错步），回执给出原因 |
| `app.pause` | web → Unity | 幂等期望值 | `{paused}` | 发期望值而非 toggle，重复 / 丢包 / 重连都不会让两端越走越偏 |
| `command.result` | Unity → web | 回执 | `{id, ok, code, message}` | 无 `id` 的命令不回执，避免孤儿消息 |
| `loading.start` / `loading.end` | Unity → web | 事实 | `{reason}` | 失败路径也必须发 `end`，不把用户卡在遮罩里 |
| `error.report` | Unity → web | 事实 | `{code, message, severity}` | Fatal / Degrade 事件的出口 |

**需求条目**

| 编号 | 需求 | 验收 |
|---|---|---|
| G3-01 | 三通道落地：`BridgeEmit.jslib` + `OnBridgeMessage` 入口 + 非 WebGL 的空实现 / 回环实现；页面回调宿主缺失时只 `console.warn` 丢弃，不抛 | WebGL 构建无链接错误；Editor 内 Play 无异常；页面控制台可见 `bridge.hello` |
| G3-02 | 桥三名与 IL2CPP：三名写进设计文档与 `AGENTS.md` 红线，改名须三处同批；`Assets/link.xml` 保留桥程序集 / 类型；启动自检确认桥对象存在 | 出包后冒烟中 `unattached == 0`、`malformed == 0`；桥对象缺失时自检打 Error |
| G3-03 | 信封与严格解析：形状、`v`、`type`、必填字段任一不符 → **整条丢弃并计数**，不做「尽量解析」；对 `JsonUtility` 分不出「缺字段」与「默认值」的问题，对布尔等关键字段做原文存在性检查 | 8 种畸形消息（非 JSON、缺 `type`、`v` 不符、缺必填字段、字段类型错、未知 `type`、载荷不是对象、空字符串）全部被丢弃，计数正确，后续消息不受影响 |
| G3-04 | 单一契约源 + 方向表：契约源文件（建议 `contracts/bridge.json`）逐条登记 `type`、方向、kind、载荷形状、频率上限、产生方 / 消费方 / 丢了会怎样、起始版本；从它生成 C# 常量与载荷骨架、TS 联合类型与映射；方向由显式表判定，**不靠字符串前缀猜** | 契约里新增一条 → 生成物出现；只改一端 → 契约门禁 FAIL |
| G3-05 | handler 注册表式分发：`IBridgeHandler`（`Type`、`Handle(payload)`）+ 显式注册表，两端各一；重复注册同一 `type` → Fatal；未知 `type` → 丢弃 + 计数 + 留痕 | **扩展演练**：新增一条 `demo.echo` 消息，改动文件仅限「契约源、生成物、每端 1 个 handler、每端 1 处登记、设计文档段落」，不触碰传输 / 分发 / 节流 / 计数代码 |
| G3-06 | 语义范式写进契约并强制：每条消息必须标 kind（事实 / 期望值 / 申请 / 命令 / 回执 / 查询）、频率上限、丢了会怎样；下行按 `type` 保留「最新期望状态」，≥50ms 节流并同值去重；上行连续量禁止在 `Update` 里每帧发 | 契约校验器拒绝缺这三项的条目；用例：1 秒内连发 100 条同值 `app.pause`，Unity 侧实际处理 1 次（同值去重）；连发不同值，按 ≥50ms 节流，最终状态等于最后一个期望值 |
| G3-07 | 启动握手与补发：Unity 启动链完成后发 `boot.ready`；web 在其后补发所有当前期望值；attach 前的下行丢弃并计入 `unattached` | 用例：attach 前设置 `app.pause`，`boot.ready` 后两端状态一致 |
| G3-08 | 降级矩阵（见下表）每一行有对应用例 | 逐行用例通过 |
| G3-09 | 可观测：两端都有 `BridgeTransportStats {sent, dropped, unattached, malformed, unknown}`，可经 `state.snapshot` 查询；桥日志用 `Log` 且结构化（`[Bridge] type=... dir=... { ... }`） | 制造 1 条畸形消息 → `malformed` +1；日志可 grep 出该条 |
| G3-10 | 命令权限分级（可后置，Q-12）：每条下行命令声明 `read` / `control` / `destructive`；`destructive` 默认拒绝，开启时走两段式（先 `dryRun` 返回摘要与 `confirmToken`，再带 token 执行）并落审计 | 未开启时调用 `destructive` 命令 → `command.result` 返回拒绝码；开启后无 token 执行 → 拒绝 |
| G3-11 | 与 G1 / G2 联动：`task.*` / `step.*` 由「EventBus 事件 → 桥消息」白名单映射表导出，业务代码不直接调用 `BridgeEmit` 或桥发送入口；`data.loaded` 由 `DataManager` 完成时触发 | 门禁：桥程序集之外无 `BridgeEmit` 调用；任务走完后 web 收到对应事件序列 |
| G3-12 | web 桥骨架：`loader`（团结引擎工厂 `createTuanjieInstance` 先探、再退 `createUnityInstance`；四件产物 URL 带同一 `buildStamp`；站点前缀由产物位置反推）、`bridge`（传输 + 分发 + 节流 + 统计）、`contracts`（生成物）、`session`（`boot` / `loading` / `ready` / `failed` 四态机，`boot.ready` 后补发）、最小状态页 | 本地起 dev server 打开页面 → 看到 Unity 当前状态与 `data.loaded` 对账结果 |
| G3-13 | WebGL 出包与发布流程（G3 的**前置**）：`BuildTools/` 提供出包入口（压缩设为 `Disabled`，除非服务端配置 `Content-Encoding`）；发布脚本写 `buildStamp`（四件产物一起算）、校验两侧 `schemaVersion`；纯 http 下 AA / `UnityWebRequest` 问题的判据顺序写进设计文档（先排浏览器缓存，再排路径，再确认产物真换了，最后才怀疑引擎）；桥 / 契约红线补进 `AGENTS.md` | 一条命令产出可部署包；改数据不更新戳 → 发布 FAIL；文档与红线条目存在 |

**降级矩阵**

| 场景 | 期望行为 |
|---|---|
| 新 web + 旧 Unity | 旧 Unity 对未知下行 `type` 打 Warning 并忽略，行为退化到改动前 |
| 旧 web + 新 Unity | 新 Unity 不依赖未收到的消息；缺失的可选字段按「未知」（`null`）处理，不当作 0 |
| 无页面（Editor / PC）或页面未挂回调 | 发送端走空实现 / 回环，只告警一次，不抛，不打断主循环 |
| attach 前的下行 | 丢弃并计入 `unattached`；`boot.ready` 后 web 补发期望值 |
| 页面崩溃或刷新 | 由页面驱动的锁 / 暂停带看门狗，超时自动恢复并告警（超时值在设计文档设定） |
| 未知 `type` 或畸形消息 | 整条丢弃，`unknown` / `malformed` 计数 +1，不抛 |
| 桥对象缺失（`SendMessage` 静默失败） | 启动自检打 Error；冒烟用统计暴露 |

**新增一条消息的标准流程**

1. 在契约源文件新增一项（type、方向、kind、载荷形状、频率上限、产生方 / 消费方 / 丢了会怎样、起始版本）。
2. 运行生成命令，得到 C# 常量与载荷骨架、TS 类型。
3. 发送端：Unity 经「事件 → 桥」映射表，web 经桥统一发送入口；不直接调用 jslib。
4. 接收端：每端新增 1 个 handler，并在注册处登记 1 行。
5. 同批更新设计文档消息表（谁驱动、载荷为何这样设计、落点、降级行为）。
6. 跑门禁（契约比对、编译、冒烟）。

禁止：新增 native 方法、新增 `SendMessage` 目标方法、修改信封 / 分发 / 节流 / 计数代码。

**交付物**

| 类别 | 内容 | 建议落点 |
|---|---|---|
| Unity 桥 | 传输、信封解析、分发与 handler 注册表、统计、事件映射表；`ConnectionManager` 承载并置 `isInit`；`BridgeEmit.jslib`；`link.xml` | `Framework.Common`、`Assets/Plugins/` |
| web 桥 | `loader` / `bridge` / `contracts` / `session` / 状态页 | `web/` [待确认 Q-07] |
| 契约 | 契约源文件 + 生成脚本 + 比对脚本 | `contracts/`、`tools/` [待确认 Q-07] |
| 出包 | 出包入口、发布脚本 | `BuildTools/`（`architecture.md` §2 提及的约定目录名）[待确认] |
| 测试 | 契约测试（会话录制 → Editor 内回放）；WebGL 端到端冒烟脚本（无头浏览器一次性起收） | 测试程序集、`tools/` |
| 文档 | `design/bridge.md`（三通道、信封、消息表、降级矩阵、频率约定、纯 http 判据）；`AGENTS.md` 红线补充 | `Assets/Framework/Docs/design/` |

**验收场景**

- S3-1 扩展演练：按「标准流程」新增 `demo.echo`，记录改动文件清单，满足 G3-05。
- S3-2 端到端冒烟：无头浏览器加载 WebGL 样例包 → 收到 `bridge.hello` 与 `boot.ready` → 发 `state.query` 收到 `state.snapshot` → `data.loaded` 对账一致 → 发 `task.start` 收到 `command.result` 与 `task.entered`；退出码非零即失败。
- S3-3 漂移检测：只改 C# 或只改页面的一条消息名 → 契约门禁 FAIL。
- S3-4 降级矩阵：七行逐行通过。

### 待决项

默认值使各目标可先行开发；拍板后回写本文件（属纪律的回写 `AGENTS.md`）。没有记录的事项一律按未决处理，先问负责人。

| 编号 | 待决 | 默认值 | 影响 |
|---|---|---|---|
| Q-01 | 交付形态与 UI 归属：Unity 内出界面 / web-only UI / 混合 | 本期不做业务 UI；以日志与 web 状态页作为可观测面；桥协议设计成不依赖 UI 归属 | 条件类型开集、面板方案、`task.request` 一类消息是否需要 |
| Q-02 | 本期是否出 WebGL 包 | 出（最小样例包），否则 G3 无法端到端验证 | G3-12、G3-13、S3-2 |
| Q-03 | 任务模型：「类型 → 代码类」还是「数据 → 通用解释器」；内置形态清单 | 混合：框架内置少量通用形态 + 可选 handler；初版形态为 `static`（静态展示）、`browse`（列表选择展示）、`stepped`（步骤驱动）、`quiz`（题库判定） | G1-10、G1-11 |
| Q-04 | 是否安装 Addressables；资源包范围 | **已裁决（2026-12-21 K9）**：安装 `com.unity.addressables@1.22.4-t1` 并启用 `AA`（经 `AssetsManager`/`AddressableManager` 门面；实验目录 `CircuitView3D` 破例引用门面，CLI 桥接仍反射）；`Default`/`AB` 保留。见 `DECISION.md` `D-20261221-01` | G2-06 |
| Q-05 | 部署环境是纯 http 还是 https | 先按普通 `UnityWebRequest` 实现；首次 WebGL 出包即按判据顺序验证，若被拒则启用 `BrowserFetchSource` | G2-02、G3-13 |
| Q-06 | JSON 库：Newtonsoft 或 `JsonUtility` | 先核对 `Packages/manifest.json` 现状再定；载荷以原始 JSON 交给 handler 解析 | G1-07、G3-03 |
| Q-07 | web 技术栈与目录；版本控制通道 | TypeScript + Vite，放 `web/`；脚本放 `tools/`（Node）；契约放 `contracts/`，均在 `Assets/` 之外，走 GitHub 通道；Plastic 是否忽略这些目录待确认 | G2 / G3 全部 web 与工具交付物 |
| Q-08 | 步骤系统是否进本期 | 进，最小版本（G1-12） | G1-12、`step.*` 消息 |
| Q-09 | 契约真源形态：契约文件生成 TS 与 C#，还是手写 + 字段集比对 | 契约文件为真源，生成 TS 类型与 C# 常量，C# 数据模型手写并由门禁比对字段集合 | G2-09、G3-04 |
| Q-10 | 桥三名与消息命名 | 见「传输与信封」默认值 | 三处同批 |
| Q-11 | 运行期写入数据范围（进度 / 成绩 / 存档）与 WebGL 落点 | 本期只验证写入通路，不定义业务数据 | G2-05 |
| Q-12 | 命令权限分级（G3-10）是否进本期 | 可后置，但契约里先预留 `permission` 字段 | G3-10 |
| Q-13 | 交付形态：浏览器 web / Windows EXE Electron 壳 | **两套都做**：形态 A 浏览器 web（`web/` Vite + TS），形态 B Electron 壳（`desktop/`），消费同一份 `web/dist`；本期只做 Windows | web 壳的开发阶段；desktop 端口 / 子进程回收 / preload CommonJS 等契约 |

### 总验收

| 编号 | 验收 |
|---|---|
| AC-1 | S1-1 与 S1-3：新增数据级任务零 `.cs` 改动；新增定制任务改动清单符合约定 |
| AC-2 | S1-2：负例集在构建期脚本、运行期 `Validate`、EditMode 三处结论一致，且全部检出 |
| AC-3 | S2-1 与 S2-2：来源切换与回退；业务代码零改动 |
| AC-4 | S2-3 与 S3-2：web 与 Unity 的 `data.loaded` 对账为「一致」，并在端到端冒烟中通过 |
| AC-5 | S3-1：扩展演练的改动文件清单满足 G3-05 |
| AC-6 | S2-4 与 S3-3：故意只改一端 → 契约门禁 / 对账 FAIL |
| AC-7 | S3-4：降级矩阵七行通过；C-08 的单一入口门禁在正例集全绿、负例集全红 |

## 实现阶段

九阶段；2026-11-30 负责人调整：在「基础设施 + 工具开发」后插入「UI 界面设计」与「web 壳的开发」，原「web部分简单实现」改为「web unity 集成调试」并把数据一致性验证移到该阶段。每阶段列产出与退出条件，对应 GitHub milestone（见 `README.md` §4）。

### 初始化阶段

- 搭工程骨架（单例 / 管理器 / 数据模型 / 交互基类）与双通道仓库对齐。
- 产出与退出：骨架编译 0 error；仓库通道按 `overview.md` §1/§2 对齐。现状：骨架态，见 `Research/05` §1。

### 调研阶段

- 梳理历代框架与参考项目的可复用能力与取舍。
- 产出与退出：`Research/README.md` 与 `01`~`05` 全部存在、结论可回查到文件；`05` 对 11 个问题逐条有答复或「未决」标记。现状：已完成（2026-11-30）。

### 基础设施 + 工具开发

- 落地日志、单例生命周期、数据接口、静态门禁等基础设施与工具。
- 产出：C-02 ~ C-04 与 C-08（启动等待链、`EventBus<T>`、门禁单一入口、EditMode 测试程序集）；`IData` 与 `DataManager` 的最小实现；WebGL 出包流程（G3-13）；契约文档初稿（`data-schema` / `key-naming` / `bridge`）；`AGENTS.md` 补桥 / 契约红线。
- 退出：门禁单一入口在正例集全绿、负例集全红；7 个管理器均按序就绪。

### UI 界面设计

- 按 G1 四种任务形态（Q-03）与 web 可观测面做视觉设计与组件规范，产出可评审的静态 mockup；本期不做业务 UI（Q-01 默认），但**四种形态的界面骨架都要有**，不能只做游览 / 展示类。
- 产出（统一在仓库根 `ui-mockups/`，在 `Assets/` 外，静态样张不是 Unity 资产）：
  - 三层基座：`tokens.css`（唯一令牌真源）、`components.css`（唯一组件真源）、`_shell.css`（评审外壳，产品不得 import）。
  - `index.html`：样式总览（令牌 / 组件样张）。
  - **`stage.html`：三维舞台 + HUD 版式**（本工程核心形态）——Unity canvas 是全局唯一 `fixed` 底画布（z0），web UI 是透明 HUD 覆盖层（容器 `pointer-events:none`、子块 `auto`）；画顶栏 / 步骤轨 / 操作提示 / 字幕 / 状态卡 / 加载遮罩 / Float / Modal 八个态，舞台占位只画取景框与说明、不画伪 UI。画布不锁 16:9。
  - **`desktop.html`：Desktop EXE 壳形态（Q-13）**——原生标题栏（最小化/最大化/关闭）+ 无地址栏/标签/应用菜单栏；1600×900 / 最小 1280×720 / 首帧底色；页内 boot 装载与 READY 两态（非原生 splash）；启动 6 格分镜；浏览器 web 与 EXE 壳差异对照；NSIS + portable 安装口径。
  - `app.html`：web 状态页原型（任务目录 / 详情 / 哈希对账 / 桥统计 / 降级矩阵）。
  - **按参考工程真实页面清单重做的九页**（事实依据 `../Research/06-参考项目页面清单.md`，每页页脚标注来源行号 / 数据 / 桥消息）：`page-boot.html`（装载中 / 就绪 / 失败 / 产物缺失 / 超时）、`page-home.html`（三维舞台位 + 学习概览 + 课程地图 + 侧栏）、`page-unit.html`（单元切换 + 项目清单 + 结果表格 / 知识入口 + 须知）、`page-session.html`（三维会话 HUD / 步骤轨 / 提示 / 字幕 / 四态 / 插问 Modal / AI Float）、`page-quiz.html`（答题中 / 成绩单 / 提交确认；判定由 Unity 回传）、`page-table.html`（结果表格 8 列 + 回填 + 空态 + 打印口径）、`page-knowledge.html`（知识阅读）、`page-doc.html`（图文模块）、`page-records.html`（学习记录，Q-11 只验证通路）。
  - 旧推演页 `page-static` / `page-browse` / `page-stepped` 已标 DEPRECATED（按任务形态推演、非参考项目真实页面），保留作历史可追溯，不作为交付页面。
  - 组件扩展（沿用令牌体系）：`stage-layer` / `stage-placeholder` / `hud-root` / `topbar-hud` / `hud-rail` / `hud-hint` / `hud-subtitle` / `hud-state` / `hud-loading` / `float-layer` / `modal-layer` / `desktop-frame`；`option` / `answer-grid` / `data-table` / `state-card` / `ring` / `loading-mask` / `panel-toggle`。浮窗不阻塞舞台、Modal 阻塞且一屏一个（并锁 Unity 输入）。
- 参考来源：`MechanicalDesignManufacturingAutomationVirtualMuseum/docs/ui-mockups/`（令牌—组件—评审外壳三层结构）、`RehabilitationProject_TK_2027/web/src/views/{session,quiz,table}.ts` 与其 `docs/ui-mockups/`（步骤 / 题库 / 表格形态及状态表达）、`Low-voltageElectricalSimulationSoftware/Docs/design_ai/UI.md` 与 `TaskInfoPanel.cs`（静态展示的图集 / 文案 / 模型根）、博物馆 `model-preview.html`（模型检视）。只取界面形态与状态表达，不取其业务内容。
- 四种任务形态（Q-03 `static` / `browse` / `stepped` / `quiz`）的样张**由真实页面承载**，不另造形态页：`static` 对应 `page-home` 的三维舞台位 + `page-unit` 的内容页入口，`browse` 对应 `page-home` 课程地图 + `page-unit` 项目清单，`stepped` 对应 `page-session` 会话 HUD，`quiz` 对应 `page-quiz`。旧推演页 `page-static` / `page-browse` / `page-stepped` 已标 DEPRECATED，不作为交付页面。
- 本阶段产出是**可评审的静态版式样张**，不是产品 UI 实现，也不代表 Q-01 的 UI 归属决策；业务内容一律用本工程 demo clip 占位，不从参考工程照搬。
- 退出：全部交付页面可本地打开、深浅主题切换正常、无外链 / 无 CDN / 无 emoji、静态门禁通过；九页逐一对应 `Research/06` 的真实页面且页脚标注来源 / 数据 / 桥消息；`stage.html` 明确体现「canvas 底层 + HUD 覆盖 + 浮窗/Modal 边界」，`desktop.html` 明确体现「原生窗口 + 页内 boot + 浏览器元素差异」；令牌与组件的修改只在一处发生（单一事实源）。

### web 壳的开发

- 搭两套交付形态的壳，**不是单一 web 壳**：形态 A 浏览器 web（Q-07 默认 TypeScript + Vite，目录 `web/` 在 `Assets/` 外走 GitHub）；形态 B Windows EXE Electron 壳（Q-13 默认，目录 `desktop/` 同样在 `Assets/` 外）。两者消费同一份 `web/dist` 与同一套组件 / 令牌，不含 Unity 桥逻辑（桥在「web unity 集成调试」阶段接入）。
- 产出（形态 A）：Vite + TS 工程与构建命令（`dev` / `build`）；manifest 读取与并行数据加载器（G2-10，404 / 解析失败 / 悬空引用抛可读错误）；URL 单点拼接（相对发布根）；字段类型生成物（Q-09）；`session` 四态机（boot / loading / ready / failed）的页面状态骨架；按 `ui-mockups` 落地四种形态的版式与组件。
- 产出（形态 B）：`desktop/main.mjs`（起内置静态服务 → 开窗口 → 起 CLI 代理；退出 / 崩溃 / 强杀四条回收路径）、`desktop/server.mjs`（站点根 + SPA 回退 + MIME `.wasm`/`.data`/`.bundle` + Range 206 + 三层缓存头 + 穿越防护）、`desktop/preload.cjs`（**必须 CommonJS**，ESM 会在页面求值前未就绪导致桥永久降级）、`desktop/package.json`（electron-builder：`asar:false`、产物 `BuildTools/Desktop`、NSIS + portable 双目标、图标用 `.ico`）。同源硬约束：web 站点与 Unity 产物必须同端口同路径，否则 WebGL 的 fetch 与 StreamingAssets 相对路径全错；端口分工写进契约（壳内静态服务 / CLI 代理 / 编辑器 CLI / dev server 各占不同端口）。
- 退出：两套壳都能加载同一份 `web/dist`；`npm run build` 与 `npm run dist` 均通过；删一个被引用文件 → 页面显示含文件名的可读错误、不白屏；仓库中无手工维护的第二份数据副本（G2-07）；强杀壳主进程后无子进程 / 端口残留（`Get-CimInstance` + `Get-NetTCPConnection` 复核 0 行）。桥统计与 `data.loaded` 对账的端到端行为留到「web unity 集成调试」阶段。

### 数据组装 + 任务参数化

- 实现「数据化任务参数组装」与数据来源统一。
- 产出：G1-01 ~ G1-13；G2-01 ~ G2-06、G2-12、G2-13；样例数据与负例数据。
- 退出：AC-1、AC-2、AC-3。

### web unity 集成调试

- 把 web 壳、本地数据源与 Unity WebGL 桥接起来，打通两端一致性验证。
- 产出：G2-07 ~ G2-11（单一真源分发、manifest 版本戳、字段口径、web 加载器完成态、运行期哈希对账、缺席降级）；G3-12 的 `loader` 与 `contracts` 落地、状态页接 `data.loaded` 并显示一致 / 不一致；发布脚本与 manifest 对账；WebGL 样例包在纯 http 下的判据顺序实测（见 `design/bridge.md` §13）。
- 退出：web 状态页读到同一份数据并通过 sha256 对账；`data.loaded` 的 Unity 侧上报到位（S2-3、S3-2 的对账部分）；篡改发布产物一个文件 → 页面报不一致并指出文件（AC-4、AC-6 对账部分）。

### 通讯拓展性开发

- 实现 web-unity 通讯桥与消息扩展。
- 产出：G3-01 ~ G3-11、G3-12 的 `bridge` / `session` 完成态、G3-13 的发布校验；降级矩阵七行用例；扩展演练（`demo.echo`）。
- 退出：AC-4、AC-5、AC-6（桥相关部分）、AC-7（降级矩阵）。

### 验证与样例制作

- 出样例工程，验证三条目标链路。
- 产出：样例工程覆盖三条链路（数据组装链、来源与一致性链、桥扩展链），含正例与负例数据；验收记录（AC-1 ~ AC-7 逐项结果）。
- 退出：AC-1 ~ AC-7 全部通过，未通过项登记为未决并说明原因。