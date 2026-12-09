# 目录结构

读者：AI
类型：事实
权威：目录职责、生成物边界与命名规则的唯一维护点
状态：2026-11-30 按实测目录建立（Unity 工程根 = 仓库根，双通道同根）
依赖：`AGENTS.md`（§0 坐标、§2.1 分层、§3 红线、§4 判据、§6 深坑）、`README.md`（文档地图与写作约定）

## 1 现状目录树

```
<仓库根> = <Unity 工程根> = F:\Project\Framework_1130   ← 双通道同根
├─ .git/                      GitHub 元数据，不入库（Plastic ignore.conf 已排除）
├─ .gitignore                 GitHub 白名单：工程源文件 + 文本（2026-11-30 起含 Assets/Packages/ProjectSettings）
├─ AGENTS.md                  唯一 agent 手册（纪律 / 架构速览 / 索引）
├─ CLAUDE.md                  一行指针 → AGENTS.md（不承载内容）
├─ CODEBUDDY.md               一行指针 → AGENTS.md（不承载内容）
├─ LICENSE                    MIT 许可证
├─ ignore.conf                Plastic 忽略基线（.git 在此排除；2026-11-30 起本文件也进 GitHub）
├─ Assets/                    Unity 工程资产，Plastic 管辖（见 §2、§3）
│  ├─ Framework/              框架代码 + 文档树（9 个 asmdef 目录，见 §2；含 Tests/EditMode）
│  ├─ Scenes/                 01_Setup.scene / 02_MainContent.scene（团结 .scene 格式，见 architecture.md §3.1）
│  ├─ Settings/               URP 等设置 .asset
│  ├─ StreamingAssets/         随包分发落点：仅 README 入库；`cli/` 是发布产物，双通道忽略
│  └─ UniversalRenderPipelineGlobalSettings.asset
├─ Packages/                  manifest.json + packages-lock.json（后者由引擎生成）
├─ ProjectSettings/           工程设置（ProjectVersion.txt / EditorBuildSettings.asset 等）
├─ contracts/                 消息机器可读契约源 bridge.json + assistant.json（Assets 外，双通道：GitHub + Plastic）
├─ cli/                       CLI 控制通道源码（Node/ESM，仅 GitHub 文本通道；node_modules/ dist/ 不入库）
├─ assistant/                 运行时 AI 助手服务（Node/ESM，仅 GitHub 文本通道；node_modules/ dist/ 与生成会话不入库）
├─ knowledge/                 助手知识资产（编辑者维护的纯文本；双通道；内容由编辑者提交，框架只管路径）
├─ .agents/                   场景技能 skills/ + notes/（GitHub 文本通道）
├─ .github/                   PR/issue 模板 + workflows + scripts（GitHub 文本通道）
└─ 生成目录（不入库、不手改、不评审）：Library/ Temp/ Logs/ UserSettings/ obj/ + *.csproj / *.sln
```

- 文档树不在仓库根，而在 `Assets/Framework/Docs/`（见 §3）；放在 `Assets/` 外的工程目录有四个：`contracts/`（契约源，双通道）、`cli/`（CLI 工具链源码，仅 GitHub）、`assistant/`（助手服务源码，仅 GitHub）、`knowledge/`（编辑者维护的知识资产，双通道）。
- 双通道同库（2026-11-30 口径）：Plastic 与 GitHub 都管 `Assets/` `Packages/` `ProjectSettings/` + 文本 + 许可证；本工程无大资产，Unity 工程文件也走 GitHub PR。两端根目录相同，生成目录与 `.git/` `.plastic/` 各归各的 VCS，细节见 `AGENTS.md` §4 与 `repo.md`（纪律在 `AGENTS.md`，事实在 `repo.md`）。

## 2 Assets/Framework 分层

`Assets/Framework/` 下每个子目录一个 asmdef；`Assembly-CSharp` 是默认程序集（本工程暂无脚本）。依赖方向：`Utils ← ServeBase ← Commen`，`Interfaces ← Objects`；`Models` 与 `Components` 独立（完整 asmdef 表与职责见 `architecture.md` §2）。

| 目录 | asmdef | 命名空间 | 一句职责 |
|---|---|---|---|
| `Utils/` | `Framework.Utils` | `Framework.Utils` | 基础设施；`Log.cs` 是统一日志出口，唯一允许直接调 `Debug.*` 的文件。 |
| `ServeBase/` | `Framework.ServeBase` | `Framework.ServeBase` | 单例基座：`SingletonBase`（生命周期）与泛型全局单例 `SingletonGlobalMgr<T>`。 |
| `Commen/`（`Managers/` + `Events/` + `Steps/` + `Constants/`） | `Framework.Commen` | `Framework.Common`（`Events/` 内为 `Framework.Common.Events`，`Steps/` 内为 `Framework.Common.Steps`） | 7 个管理器空壳（2026-12-01 从根移入 `Managers/`）：`DataManager` / `SceneManager` / `AssetsManager` / `AddressableManager` / `ConnectionManager` / `CameraManager` / `InteractiveManager`，`DelayInit` 待补；`Events/` 下 `EventBus.cs` + `CoreEvent.cs` + `StepEvents.cs`；`Steps/` 为步骤机（2026-12-07 落地，见 `design/steps.md`）；`Managers/StepDirector.cs` 是**场景级静态单例**（不是全局管理器）。 |
| `Interfaces/` | `Framework.Interfaces` | `Framework.Interfaces` | 接口契约：`IObj`（交互对象）、`IData`（无实现）；无依赖（步骤条件接口按 P1 落在 `Commen/Steps/`，见 `Review/01` D-14）。 |
| `Models/` | `Framework.Models` | `Framework.Models` | 数据模型：`ProjectModels`（任务参数骨架）、`StructuresModels`（路径常量）、`StepDefinition` / `StepParam`（步骤数据）；独立。 |
| `Objects/` | `Framework.Objects` | `Framework.Objects` | 交互对象：`InteractiveBase` 实现 `Interfaces/IObj`；依赖 `Interfaces`。 |
| `Components/` | `Framework.Components` | —（空） | 组件占位，目前仅 asmdef（2026-12-07 旧 `Steps/` 空壳已按 P2 移除）。 |
| `Cli/` | `Framework.Cli` | `Framework.Cli` | CLI 控制通道的 Unity 客户端：轮询 / 上报 / 传输适配（`ICliTransport`），命令注册表在 `Commen`（`D-20261207-02`，Q-CLI-06）；2026-12-07 起建立。 |
| `Assets/Editor/` | `Framework.Editor` | `Framework.EditorTools` | 编辑器工具：`CSProjectPostprocessor`（既有）与 `StepSystem/`（`StepUnitEditor` / `StepSpecImporter`，`D-20261207-04`）。 |
| `Assets/Framework/Steps/` | —（资产，不是程序集） | — | 步骤演示资产：`Clip_<clipId>.prefab`、`Vcam_Animated.prefab`、`Shots/*.anim`、`Shots/*.controller`、`Specs/<clipId>.spec.json`（结构真源）。 |
| `Assets/StreamingAssets/Config/content/` | —（数据） | — | 内容表 `<clipId>.json`（文案 + 题库），字段见 `design/step-demo.md` §6。 |
| `Assets/Plugins/WebGL/` | —（资产） | — | `BridgeEmit.jslib`：桥上行出口，把信封字符串交给页面 `window.__frameworkBridge`（`design/bridge.md` §2）。 |
| `Assets/Resources/` | —（资产） | — | `MainCamera.prefab`（含 `CinemachineBrain`，`DefaultBlend=Cut`）与 `Manager.prefab`（7 个全局管理器 + `EventSystem` 用 `InputSystemUIInputModule`）。 |
| `Tests/EditMode/` | `Framework.Tests.EditMode` | `Framework.Tests` | EditMode 契约测试（仅 Editor，`UNITY_INCLUDE_TESTS`）；引用 `Commen` / `Models` / `Utils` + TestRunner。 |
| `Assets/Framework/` 根 | `Framework.Runtime` | —（空） | 运行时默认程序集，目前仅 `Framework.Runtime.asmdef`；放根目录的新脚本会落进此程序集。 |

- `Commen`（目录名 / asmdef 名）与 `Common`（命名空间）是既有历史拼写差异，**不得改名**：改动会同时破坏 `.meta`、csproj 与已有引用（纪律 `AGENTS.md` §3.2，事实 `pitfalls.md` §6）。
- 程序集依赖走 asmdef `references`，不得靠 `Assembly-CSharp` 兜底；`Models` / `Components` 不反向依赖 `Commen`（AGENTS.md §3.3）。

## 3 文档树约定

文档树位于 `Assets/Framework/Docs/`（Unity 资产，随 Plastic 提交，`.meta` 需配对）：

```
Assets/Framework/Docs/
├─ README.md                  文档地图与写作约定；新增文档先在此 §2 登记
├─ raw-requirement.md         需求真源，只读
├─ design/                    契约事实源（先写契约再落代码）
│  ├─ README.md               设计文档索引与写作约定
│  ├─ data-schema.md          字段级数据契约
│  ├─ key-naming.md           id / 文案 key / stepId / 任务类型 id 命名
│  ├─ data-source.md          数据来源 / 版本戳 / 哈希对账 / 缺失降级
│  ├─ assets.md               资源三链 / 缓存键 / 卸载顺序
│  ├─ bridge.md               桥三通道 / 信封 / 消息表 / 降级矩阵
│  ├─ cli.md                  CLI 控制通道：端点 / NDJSON / 命令表 / 错误码 / 场景脚本
│  └─ steps.md                步骤机：三阶段 / 打断 / 跳转 / 事件 / 条件开集
│     （机器可读契约源在仓库根 contracts/bridge.json，Assets 外）
├─ Research/                  调研结论：00-调研计划 + 01~05 报告 + README
│  └─ Excerpts/               逐字原文摘录（静态快照，按域分文件 + README）
└─ Review/                    审查与偏差登记：01-raw-requirement-deviation.md
```

- `design/` 现有七份 md：六份契约（`data-schema` / `key-naming` / `data-source` / `assets` / `bridge` / `steps`）+ 一份索引 `README.md`；机器可读契约 `contracts/bridge.json` 单独放 `Assets/` 外。
- 台账类**不建本地 md**，按 `README.md` §4 走 GitHub：`TODO.md` → issue（open）、待拍板 → issue + label `status/待拍板`、`ROADMAP.md` → milestone、`RECORD.md` → PR merge + tag + commit log、已拍板口径 → issue + label `decision`（closed）。
- 本工程尚未建立 GitHub issue / milestone 台账（`AGENTS.md` §6）；上述映射是约定，落地前按未决处理，不自行建 issue 冒充已拍板。
- 写作通用五行头、单一事实源、不发明结论、`.meta` 不手写等约定见 `README.md` §5；按问题查询的指引链见 §2。

## 4 命名规则

- **场景扩展名 `.scene`**：团结引擎场景是 `.scene`，不是 Unity 的 `.unity`；当前为 `Assets/Scenes/01_Setup.scene`（启动）与 `02_MainContent.scene`（内容），两场景都必须进 `EditorBuildSettings`。场景 / 预制体 / `.meta` / `EditorBuildSettings.asset` 不手编 YAML，用 Unity / MCP 改（坐标 `overview.md` §2，纪律 `AGENTS.md` §3.8，坑 `pitfalls.md` §4、§9）。
- **目录名不得用 `Build` / `build` / `Builds` / `builds`**：`ignore.conf` 无前导斜杠、任意深度匹配，这类目录会被 Plastic **静默排除**（`cm add` 只报「已排除」，`cm status` 也不显示）。出包目录另用不会命中该规则的名字（AGENTS.md §3.9）。
- **组件 / 契约命名沿用既有约定**：命名空间 = 目录语义（`Framework.Utils` / `Framework.ServeBase` / `Framework.Common` / `Framework.Interfaces` / `Framework.Models` / `Framework.Objects`）；交互对象继承 `InteractiveBase` 只覆盖 `Owner*` 保护虚方法，不新增与 `IObj` 同义的公开入口；契约沿用 `design/` 既有键名与消息表，不另造新词（AGENTS.md §3.2、§3.5）。
- **新概念先写 `design/` 再落代码**：字段、键名、消息表先落契约文档，Unity / web 同批改；只改一端视为未完成（design/README.md §2 约定 4）。
- **`.meta` 不手写**：GUID 由 Unity 生成；新增或修复 `.meta` 用 MCP `refresh_unity` / 资产工具触发导入，或交负责人，只允许只读比对（AGENTS.md §3.7）。

## 5 生成物与不入库清单

- 目录：`Library/` `Temp/` `Logs/` `UserSettings/` `obj/`，不进改动、评审与提交范围。
- CLI：`cli/node_modules/`、`cli/dist/`、`Assets/StreamingAssets/cli/`（`npm run release --to-streaming` 拷入的 EXE + `version.json`，独立包由 `CliServiceLauncher` 拉起）与 `port.json`（落 `%LOCALAPPDATA%\Framework1130\cli\`）一律不入库，双通道均忽略（`ignore.conf` 的 `/Assets/StreamingAssets/cli` + `.gitignore`；`D-20261207-02`，Q-CLI-02）。`cli/src/schema/cli.gen.mjs` 与 `Assets/Framework/Cli/CliGen.cs` 虽由脚本生成，但**需要入库**（生成物缺失时门禁红）。
- 文件：`*.csproj` `*.sln` `*.suo` `*.user` `.plastic/`、`Packages/packages-lock.json`（由 Unity 生成，随 `manifest.json` 提交而非手编）。
- 判据（`acceptance.md` §1，纪律 `AGENTS.md` §4）：Plastic `cm status --all --xml` 无 `Type=PR`，回读 `DstCmPath` 与 `.meta` 配对；Git `git status --short` 只出现白名单路径，`git ls-files` **含** `Assets/` `Packages/` `ProjectSettings/` 源文件与配对 `.meta`，**不含** `Library/` `Temp/` `*.csproj` `*.sln` `.plastic/`。
- 场景与预制体优先用 Unity / MCP 改，不手编 YAML；`.vs/`、`.codely-cli/` 等 IDE 生成目录保留、不要删。

## 6 当前缺失（如实）

- `web/`（宿主工程，Vite + TS）与 `tools/`（`data/` 数据脚本、`model/` 模型流水线）已存在，说明见 `web/README.md`；`web/public/{unity,models,env,media}` 的分工见 `DECISION.md` `D-20261209-01`。`BuildTools/`（出包目录）仍不存在。
- `Assets/Framework/Docs/` 树内 `.md` 的 `.meta` 已于 2026-12-07 由 MCP `refresh_unity` 批量补齐（含 `design/cli.md.meta`）；`Research/Excerpts/` 下的摘录 `.md` 仍未生成，新增 `.md` 一律由 Unity / MCP 触发生成，提交前确认配对。
- 其余未闭合项（Addressables 未安装、7 个管理器与 `IData` 未实现、无 issue 台账）见 `architecture.md` §8、`pitfalls.md` §5 与 `AGENTS.md` §6，均按未决处理。测试程序集已建（`Framework.Tests.EditMode`）。
