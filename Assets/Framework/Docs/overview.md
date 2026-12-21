# 工程概述

读者：AI / 人
类型：事实（工程概述）
权威：工程定位、技术栈与包版本、只读来源、本期不做的唯一维护点；需求口径以 `raw-requirement.md` 为准，纪律以仓库根 `AGENTS.md` 为准
状态：2026-11-30 建立
依赖：`raw-requirement.md`（需求真源）、`README.md`（文档地图）、`Research/05-综合分析与改进建议.md`（当前 gap）、仓库根 `AGENTS.md`（纪律）

## 1 工程定位

Framework_1130 是**第五代框架工作区**，不是业务项目。工作副本 `F:\Project\Framework_1130` 同时是 Unity 工程根与仓库根；纯框架设计、无大资产，双通道同库（Plastic 与 GitHub 都管 `Assets/` `Packages/` `ProjectSettings/` + 文本），无 svn；详见仓库根 `overview.md` §1/§2 与 `AGENTS.md` §4。

本工程的任务是在既有骨架上实现 `raw-requirement.md` 定义的三大目标：

| 目标 | 完成定义（一句话） |
|---|---|
| G1 数据化任务参数组装 | 新增「数据级任务」只改 JSON；新增「定制任务」只加 1 个 handler 类 + 1 处注册 + 1 条目录项；两者都不改框架程序集 |
| G2 数据来源泛化以及 web 数据一致性 | 业务代码只经统一接口取数据，切换来源只改配置；web 与 Unity 读同一份文件，字段口径由同一份契约约束，一致性可被机器判定 |
| G3 web - unity 通讯的拓展性 | 新增一条消息只需「契约加一项 → 两端各加一个 handler 并登记」，不改信封 / 分发 / 节流 / 计数；只改一端会被门禁发现 |

推进顺序（九阶段，见 `raw-requirement.md` §实现阶段）：公共约束 → 基础设施与工具 → UI 界面设计（四种任务形态 + 可观测面） → web 壳的开发（浏览器 web + Windows EXE Electron 双形态，Q-13） → G1 与 G2 的本地部分 → web unity 集成调试 → G3 通讯拓展 → 样例与总验收。

**交付形态未定**：Q-01（Unity 内 UI / web-only UI / 混合的交付形态与 UI 归属）与 Q-02（本期是否出 WebGL 包）均未拍板。开发按 `raw-requirement.md` 给出的默认值先行，不把默认值当成既定事实扩散。

## 2 技术栈

| 项 | 值 | 说明 |
|---|---|---|
| 引擎 | 团结引擎 `2022.3.62t16`（Tuanjie `1.10.4`） | Unity 2022.3 分支国内版，不是 stock Unity |
| 编辑器 | `D:\Unity\2022.3.62t16\Editor\Tuanjie.exe` | 不是 `Unity.exe`；批处理编译仅在编辑器关闭时用 |
| 渲染管线 | URP `14.2.0-t1` | 团结专用版本号 |
| 场景扩展名 | `.scene` | 不是 `.unity`，见 `Assets/Scenes/SampleScene.scene`；`EditorBuildSettings.asset` 的 YAML tag 为 `yousandi.cn` |

包清单（`Packages/manifest.json` 实读）：

| 包 | 版本 | 备注 |
|---|---|---|
| `com.coplaydev.unity-mcp` | git `#main` | 已声明的编辑器 tooling 依赖；桥连上后可用 `mcp__unity__*` |
| `com.unity.render-pipelines.universal` | `14.2.0-t1` | 即上表 URP |
| `com.unity.textmeshpro` | `3.0.9` | TMP |
| `com.unity.timeline` | `1.8.9-t1` | 团结专用版本号 |
| `com.unity.ugui` | `1.0.0` | UGUI |
| `com.unity.test-framework` | `1.1.33` | **残留声明**：无测试程序集，暂无可用单测命令 |
| `com.unity.collab-proxy` | `2.12.4` | — |
| `com.unity.ide.rider` | `3.0.36` | — |
| `com.unity.ide.visualstudio` | `2.0.22` | — |
| `com.unity.ide.vscode` | `1.2.5` | — |
| `com.unity.visualscripting` | `1.9.4` | — |
| `com.unity.modules.*` | `1.0.0` | 引擎内置模块（含 `assetbundle`、`unitywebrequest`、`jsonserialize` 等） |

**Addressables 已安装并启用（K9，2026-12-21）**：`com.unity.addressables@1.22.4-t1`（团结特供版）已在 `Packages/manifest.json`；`AssetsManager` / `AddressableManager` 的 `AA` 分支接真实加载（Editor / standalone 走 `Addressables.LoadAssetAsync`，WebGL 走 `aa/stage-index.json` + 浏览器 fetch + `AssetBundle.LoadFromMemoryAsync`）。实验目录 `CircuitView3D` 破例引用该门面，CLI 桥接仍走反射（`DECISION.md` `D-20261221-01`）。

## 3 当前状态（骨架态）

依据 `Research/05-综合分析与改进建议.md` §1（含 `Assets/Framework/` 全部 15 个 `.cs` 的逐文件证据）与 `architecture.md` §2：

- 可运行代码仅限**单例、日志、交互基类与数据模型骨架**：`SingletonBase`（`isInit` / `DelayInit`）、`SingletonGlobalMgr<T>`（线程安全、自动创建、`DontDestroyOnLoad`、退出抑制）、`Log`（唯一日志出口）、`InteractiveBase`（`Owner*` 转发 + 注册）。
- **7 个管理器**：`DataManager`、`SceneManager`、`ConnectionManager`、`CameraManager`、`InteractiveManager` 仍为骨架；`AssetsManager` / `AddressableManager` 已接真实加载（`Default` / `AB` / `AA`，K9，2026-12-21）。
- **`Interfaces/IData.cs` 无实现**：`AssemblyData` / `GetData` / `SaveData` / `ValidateData` 四方法仅有签名。
- **EventBus 已落盘（2026-12-01 更新）**：`Commen/Events/EventBus.cs`（泛型 + 快照优化）与 `CoreEvent.cs`，命名空间 `Framework.Common.Events`；调研期（2026-11-30）报告记的「无 EventBus」是当时快照。
- **无 Controller**；步骤机（G1-12）与 EditMode 测试程序集已于 2026-12-07 落盘（见 `design/steps.md`、`architecture.md` §4）。7 个管理器已从 `Commen/` 根移入 `Commen/Managers/`（同一程序集，命名空间不变），`DelayInit` 已置 `isInit`。
- **场景结构已建立**（2026-12-07）：`01_Setup`（启动）+ `02_MainContent`（内容），两段式启动链；旧 `SampleScene` 已移除，见 `architecture.md` §3.1。
- **3D 电路 WebGL 出包 / 发布链已落地（2026-12-21）**：`CircuitMin3D/Build WebGL` → `docs/circuit-min-3d/webgl/`，`web/scripts/publish-unity.mjs --key circuit3d` → `web/public/unity/circuit3d/`，`verify-webgl.mjs` 校验四件哈希 / MIME / Range / 数据对账；AA 已安装并启用（K9，见 `DECISION.md` `D-20261221-01`）。数据层仍只提供容器与来源门面骨架。

结论：三大目标的基础设施尚未落地，与第五代之前的四代相比未携带 EventBus、Controller、步骤机、开集注册与测试体系。

## 4 只读来源资料（只读，不原地改）

以下 10 个工程仅作调研来源，路径与原标注保持不变；右列为调研后的取舍要点，依据见 `Research/01`~`03` 与 `raw-requirement.md` 参考项目表。按写作约定只记目录名，不写本机绝对路径。

**历代框架 5 个**

| 目录名 | 代际 | 主要服务 | 取 / 不取要点 |
|---|---|---|---|
| `Tuanjie_Structure` | 第0代 | 公共 | 取 Service + MVC 概念来源 |
| `MCV_Module_0715` | 第一代 | 公共 | 取单例 + 管理器 + 日志门面骨架起点；不取非泛型事件总线 |
| `MCV_Module_0802` | 第二代 | G1 / G3 | 取泛型 `EventBus<T>`、`StepSystem_Manual` 步骤机制；不取包化形态 |
| `MCV_Module_0928` | 第三代 | G1 / G2 | 取 Controller 去 Mono、`JsonReaderWriter` 同步 / 异步双通道、数据门禁思路；不取构建钩子用 SO 全量覆盖 JSON |
| `MCV_Module_1102` | 第四代 | G1 / G3 | 取稳定字符串 id + 目录 + 注册表开集、信封 + 两段式确认 + manifest 范式、J1~J3 归属判据；不取其编辑器 / EXE 运维桥传输层 |

**参考项目 5 个**

| 目录名 | 参考定位 | 主要服务 | 取 / 不取要点 |
|---|---|---|---|
| `HumanAnatomyVirtualTraining_2026_v1` | 人体展示功能参考 | G2 | 取 JSON 层级数据、场景物体名即数据键、WebGL 落盘降级、启动等待链、方法论 13 条；不取男女双份 JSON 与 `_L/_R` 重映射 |
| `Low-voltageElectricalSimulationSoftware` | 模型展示参考 | G2 | 取 `PackageType`（Default / AA / AB）分链 + 统一缓存键、Provider 扩展点、按单元装卸与卸载三步顺序；不取 `{器件}_{任务}_{资源}` 键规则与 `clip_*` 粒度 |
| `MechanicalDesignManufacturingAutomationVirtualMuseum` | 漫游展览类 + web/unity 参考 | G2 / G3 | 取桥三通道、信封 + 方向表 + 严格解析、单一真源 + sha256 对账、纯 http 下 fetch 绕行；不取 21 条业务消息名、`Bridge` / `OnBridgeMessage` / `__museumBridge` 命名、GLB 白膜 |
| `VRFInstallationCommissioningTrainingSimulation` | unity 展览 + 步骤逻辑 | G1 | 取三阶段步骤机、协作式打断、枚举开集纪律；不取「一个 TaskType 一个常驻 Controller」强绑定 |
| `RehabilitationProject_TK_2027` | 人物工作参考 | G1 / G2 / G3 | 取 schema v2 与「一个关注点一个文件」、key 命名、数据门禁四件套、命令信封与 `ICommandHandler` 注册表；不取 web-only UI、仅 4 种条件、HDRP 材质、人物 composite clip 链路（本期不做） |

## 5 本期不做

汇总自 `raw-requirement.md` 三个目标各自的「范围 - 不做」：

| 不做项 | 来源 |
|---|---|
| 具体业务内容与题库迁移 | G1 |
| 人物动画链路（Timeline → Animator） | G1 |
| 业务 UI 面板与视觉（Q-01 未拍板；本期以日志与 web 状态页为可观测面） | G1 / G3 |
| 可视化配置编辑器（本期以手写 JSON + 校验为准） | G1 |
| 第四代编辑器 / EXE 运维桥（编辑器内资产与运维能力；CLI 只做运行态命令，不在此列） | G1 / G3 |
| 真实业务资源的打包与迁移 | G2 |
| CDN 与服务端 | G2 |
| web 端内容编辑器 | G2 |
| Agent / MCP 服务（编辑器侧能力；CLI 是运行态确定性通道，不等于 MCP 服务） | G3 |
| 业务消息（`room.*` 一类） | G3 |

说明：`com.coplaydev.unity-mcp` 只是已声明的编辑器 tooling 依赖，不等于本期交付 Agent / MCP 服务。原「不做项：AA 完整实现（Q-04）」已由 2026-12-21 K9 拍板覆盖：Addressables 已安装并接入 `AssetsManager`/`AddressableManager` 门面（`DECISION.md` `D-20261221-01`）。

例外（2026-12-07 拍板，`DECISION.md` `D-20261207-02`）：本期**纳入** CLI 控制通道（`design/cli.md`），仅 Editor（Play）与 Windows standalone，明确不支持 WebGL。它不属于上表「第四代编辑器 / EXE 运维桥」与「Agent / MCP 服务」两项。

例外（2026-12-08 拍板，`DECISION.md` `D-20261208-03`）：本期**纳入** web 运行时 AI 助手（`design/assistant.md` + `contracts/assistant.json` + `assistant/`）。它属 web 侧运行时功能，Unity 零改动、桥词表零新增；不引 dsh 运行时、不引 AI SDK、不用向量检索，助手对外的项目口径来自编辑者资产而不是 `Docs/`。它同样不属于上表「Agent / MCP 服务」。

## 6 读序

先读 `README.md` §2（按问题查询的指引链）与 §3（文档地图），再按需要下钻：需求与阶段目标 → `raw-requirement.md`（只读真源）；架构与分层 → `architecture.md`；字段与消息契约 → `design/`；调研依据 → `Research/README.md` → `Research/01`~`05`；纪律与红线 → 仓库根 `AGENTS.md`。本目录新增文档须先在 `README.md` §3 登记。

## §5 例外（2026-12-09）

「本期不做大资产」加一条例外：模型**源**（`Assets/Art/Models/src/*.fbx`，单件约 30 KB）与网页侧白模（`web/public/models/*.glb` + sidecar + 贴图，合计约 2 MB）入库；大资产（Unity 构建产物、视频片段）仍不入库，视频缺失走降级。
