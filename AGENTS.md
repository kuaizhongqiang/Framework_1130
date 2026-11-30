# AGENTS.md — Framework_1130 框架工程（纪律、架构与索引）

读者：AI
类型：纪律、架构与索引
权威：本工程**唯一**手册（做什么 / 不许做什么 / 去哪查 / 架构怎么分层）；工程内容事实源在代码与 `Assets/Framework/Docs/`
状态：2026-11-30 建立；由 `MCV_Module_1102`、`RehabilitationProject_TK_2027` 的同族手册与 `.agents/` 技能包收窄转移
依赖：`Assets/Framework/Docs/raw-requirement.md`（需求真源，只读）、`.agents/README.md`（场景技能索引）

本文件写**纪律、架构速览与索引**。工程是什么、模块如何分层看 §2.1，命令速查看 §5；技能怎么跑 —— 查 `.agents/`。

## 0 工程坐标

| 项 | 值 |
|---|---|
| 工作副本 | `F:\Project\Framework_1130`（Unity 工程根 = 仓库根） |
| 引擎 | 团结引擎 `2022.3.62t16`（Tuanjie `1.10.4`） |
| 编辑器 | `D:\Unity\2022.3.62t16\Editor\Tuanjie.exe`（**不是** `Unity.exe`） |
| 渲染管线 | URP `14.2.0-t1`（团结专用版本号） |
| 版本控制 | 双通道：Plastic `Framework_1130@tj_kuaiprojcet@cloud.cn` 的 `/main`（head `cs:3`）管 Unity 工程；GitHub `kuaizhongqiang/Framework_1130` 的 `main`（首提交 `8408f7c`）管文本与许可证。无 svn |
| 需求真源 | `Assets/Framework/Docs/raw-requirement.md`（只读） |
| MCP | `com.coplaydev.unity-mcp` 已写入 `Packages/manifest.json`；桥连上后可用 `mcp__unity__*` |
| 场景格式 | 团结引擎场景扩展名是 `.scene`（不是 Unity 的 `.unity`），见 `Assets/Scenes/SampleScene.scene` |

## 1 唯一手册与文档分工

- 本文件是**唯一**手册（纪律 + 架构 + 索引）。`CLAUDE.md` 只允许写一行指针指回本文件，**不得**承载任何独立内容。
- `Assets/Framework/Docs/` 是需求与设计事实源；`.agents/` 是场景技能与工具笔记，只写「什么时候用、怎么判、怎么修」，不写纪律。
- 读序 ≤ 3 份：`AGENTS.md`（先看 §2.1 架构速览）→ `.agents/README.md` 取对应的一份技能 → 代码。
- 冲突裁决：**代码 > 本文件 > 其它文档**；文档与代码冲突时就地补文档，与代码同批提交。
- **不发明结论**：需求、本文件未覆盖的取舍，先问负责人；不要把猜测写成既定事实，也不要先造接口再倒推需求。

## 2 文档地图

| 要查什么 | 去哪里 |
|---|---|
| 需求与阶段目标（数据化任务参数、数据来源泛化与 web 一致性、web-unity 通讯拓展性） | `Assets/Framework/Docs/raw-requirement.md`（只读） |
| 许可证 | `LICENSE`（MIT） |
| 模块分层、依赖方向、单例/交互/数据模型、常用命令 | 本文件 §2.1 与 §5 |
| 某场景该读哪份技能 | `.agents/README.md` |
| 单个类的职责与成员 | 类头 `/// <summary>` 与成员注释（本工程未强制逐文件 `.md`） |
| 提交历史与变更集内容 | Plastic：`cm log cs:N --xml --encoding=utf-8`；GitHub：`git log` |
| 协作模板、issue / PR 模板、CI 静态门禁 | `.github/README.md` |
| 还没做的事 / 待拍板 | 暂由负责人直接管理；本工程尚未建立 issue 台账，不要在文档里自建 `TODO.md` 之类 |

### 2.1 架构速览

#### 程序集分层

`Assets/Framework/` 下每个子目录一个 asmdef；`Assembly-CSharp` 是默认程序集（本工程暂无脚本）。

| asmdef | 目录 | 命名空间 | references |
|---|---|---|---|
| `Framework.Utils` | `Utils/` | `Framework.Utils` | 无 |
| `Framework.ServeBase` | `ServeBase/` | `Framework.ServeBase` | `Framework.Utils` |
| `Framework.Commen` | `Commen/` | `Framework.Common` | `Framework.ServeBase` |
| `Framework.Interfaces` | `Interfaces/` | `Framework.Interfaces` | 无 |
| `Framework.Objects` | `Objects/` | `Framework.Objects` | `Framework.Interfaces` |
| `Framework.Models` | `Models/` | `Framework.Models` | 无 |
| `Framework.Components` | `Components/` | —（空） | 无 |
| `Framework.Runtime` | `Assets/Framework/` 根 | —（空） | 无 |

依赖方向：`Utils ← ServeBase ← Commen`，`Interfaces ← Objects`；`Models` 与 `Components` 独立。目录 / asmdef 名 `Commen` 与命名空间 `Framework.Common` 的差异见 §3 第 2 条与 §6.6，不要擅自改名。

#### 单例与管理器

- `ServeBase/SingletonBase.cs`：非泛型基类，只管生命周期（`isInit`、抽象 `DelayInit()`、`Start` 启动协程）。
- `ServeBase/SingletonGlobalMgr.cs`：泛型全局单例。每个 `T` 持有独立静态 `s_Instance`，线程安全；`Instance` 未找到时自动创建 `GameObject` 并 `DontDestroyOnLoad`；重复实例销毁；退出时抑制访问（`OnApplicationQuit` / `OnDestroy`）。
- `Commen/` 下 7 个管理器（`DataManager`、`SceneManager`、`AssetsManager`、`AddressableManager`、`ConnectionManager`、`CameraManager`、`InteractiveManager`）目前都只是 `SingletonGlobalMgr<T>` 的空壳，`DelayInit` 仅 `yield return null`。接入真实逻辑时须在 `DelayInit` 末尾置 `isInit = true`。

#### 交互对象

`Objects/InteractiveBase.cs` 实现 `Interfaces/IObj.cs`：`Awake` 调 `OwnerRegister`，`OnDestroy` 调 `OwnerUnregister`；公开的 `Register/Unregister/SetInteractable/HighlightInit/OnMo*` 全部转发到 `Owner*` 保护虚方法。具体交互对象应覆盖 `Owner*` 而不是重写公开入口，也不要覆盖 `Awake` / `OnDestroy` 丢掉注册。

#### 数据模型

- `Models/ProjectModels.cs`：任务参数骨架 `ProjectData → List<ProjectClip> → List<DataStructure>`，字段 `id / name / taskKey / assetsType / assetsPath`，是「数据化任务参数组装」的起点。
- `Models/StructuresModels.cs`：`PathConfig`（`StreamingAssets/`、`Config/`）与 `SceneStructure`（`Assets/Scenes/`、`01_Setup`、`02_MainContent`）路径常量。场景常量是约定，目前工程内只有 `Assets/Scenes/SampleScene.scene`。
- `Interfaces/IData.cs`：`AssemblyData / GetData / SaveData / ValidateData` 接口，**尚无实现**。

#### 场景与序列化

- 团结引擎场景扩展名是 `.scene`（不是 `.unity`）；`ProjectSettings/EditorBuildSettings.asset` 的 YAML tag 为 `yousandi.cn`。
- 场景、预制体、`.meta`、`EditorBuildSettings.asset` 不要手编 YAML；用 Unity / MCP 修改。

#### 当前实现状态（改动前先确认）

- 可运行代码仅限单例、日志、交互基类与数据模型骨架；7 个管理器与 `IData` 均未实现。
- `AddressableManager` 是占位，**Addressables 包尚未安装**，不要假设 AA 可用。
- 没有 WebGL / AssetBundle 出包流程，也没有 `BuildTools/` 目录。
- 无测试程序集；`com.unity.test-framework` 只是 manifest 声明，没有可用的单测命令。新增测试程序集后用 Unity Test Runner 运行。
- `Utils/Log.cs` 已删除参考工程的 OnGUI 浮层，日志走 Editor Console / 浏览器控制台。

## 3 开发红线

1. **需求优先，只做被要求的事**：不顺手重构无关文件；生成目录（`Library/` `Temp/` `Logs/` `obj/`）不进改动与评审范围。
2. **命名空间 = 目录语义**：`Framework.Utils` / `Framework.ServeBase` / `Framework.Common` / `Framework.Interfaces` / `Framework.Models` / `Framework.Objects`。注意目录名是历史拼写 `Commen`、asmdef 是 `Framework.Commen`，而命名空间是 `Framework.Common` —— 不要擅自改目录名或 asmdef 名，改动会同时破坏 `.meta`、csproj 与已有引用。
3. **程序集依赖走 asmdef**：新增跨模块引用必须改 `references`，不得靠 `Assembly-CSharp` 兜底；依赖方向 `Utils ← ServeBase ← Commen`、`Interfaces ← Objects`；`Models` / `Components` 不反向依赖 `Commen`。
4. **单例生命周期**：管理器统一继承 `SingletonGlobalMgr<T>`；实现 `DelayInit` 时末尾必须 `isInit = true;`（当前 `Commen/` 下的管理器是占位实现，尚未设置，属待补项）；不要绕开 `Instance` 自己 `new` 或 `FindObjectOfType`。
5. **交互对象**：继承 `InteractiveBase`，只覆盖 `Owner*` 保护虚方法；不要重写 `Awake` / `OnDestroy` 而丢掉 `OwnerRegister` / `OwnerUnregister`，也不要新增与 `IObj` 同义的公开入口。
6. **日志统一走 `Framework.Utils.Log`**：业务代码禁 `Debug.Log*`；`Log.cs` 是唯一允许直接调 `Debug.*` 的文件。Verbose 可关，Warning/Error 不可静音。
7. **禁止手写 `.meta`**：GUID 由 Unity 生成；需要新增或修复 `.meta` 时用 MCP `refresh_unity` / 资产工具触发导入，或停下来交给负责人。只允许只读比对 `.meta`。
8. **禁改生成与工程文件**：`Library/` `Temp/` `Logs/` `UserSettings/` `obj/` `*.csproj` `*.sln` `.plastic/` `Packages/packages-lock.json`（由 Unity 生成，随 `manifest.json` 提交而非手编）。场景与预制体优先用 Unity/MCP 改，不手编 YAML。
9. **目录名不得用 `Build` / `build` / `Builds` / `builds`**：`ignore.conf` 无前导斜杠、任意深度匹配，会被 Plastic **静默排除**。
10. **单实例**：同一工程同一时刻只开一个编辑器（`Library` 会锁）。**禁止终止 `Tuanjie.exe` 进程**（`Stop-Process -Force` / `taskkill` / 任务管理器一律不许）；要重新编译/导入走 MCP，MCP 不可用就停下来告诉负责人。
11. **MCP 是独占资源**：同一时刻只允许一个 agent 用；纯读操作也排队，禁并发；长任务发起后轮询，不叠加写调用。
12. **中文与编码**：本机 ACP=936，控制台中文回显不可信，一律以文件字节为准；`.ps1` 注释与输出只用 ASCII；提交说明一律 UTF-8 无 BOM 文件，禁 `-m "中文"`。
13. **提交按显式路径**：禁 `cm add .` / `cm co .`；改已纳管文件前先 `cm co <文件>`；新增文件逐项 `cm add`；提交后用 `cm log cs:N --xml --encoding=utf-8` 回读。
14. **不跑 `dotnet build`**：Unity 编译校验走编辑器或批处理 `Tuanjie.exe -batchmode`，且批处理只在编辑器已关闭时用。
15. **无 emoji**：代码、日志、文档、提交说明不出现 emoji；日志用 ASCII 标签 `[OK]` `[WARN]` `[FAIL]`；正文箭头 `→` 属排版符号可用。
16. **先自查再问人**：能从代码、资产、GUID、MCP 读到的，一律自己查证并给证据；只有产品口径、范围取舍、优先级、外部依赖四类可以问负责人，提问须写明已查范围。
17. **GitHub 只走 PR + merge**：禁止直接 `git push origin main`，也禁止在网页直接提交 `main`；所有 GitHub 改动先 `git switch -c <type>/<slug>` → 提交 → 推送分支 → `gh pr create` → CI 通过 → `gh pr merge`（rebase 或 squash）→ 本地切回 `main` 并 `git pull --ff-only`。管理员不得绕过；确需绕过时先由负责人修改本纪律。

## 4 提交与版本控制纪律

本工程是**双通道工作区**：Plastic 管 Unity 工程（`Assets/` `Packages/` `ProjectSettings/` `ignore.conf`），GitHub 管文本与许可证（`AGENTS.md` `CLAUDE.md` `LICENSE` `.agents/` `.github/`）。两端根目录相同，`.git` 与 GitHub 文本路径已在 Plastic `ignore.conf` 排除；`Assets/` 等 Unity 路径已在根 `.gitignore` 白名单外。

- 顺序：**先 Plastic（有 Unity 改动）→ 再 GitHub（分支 + PR + 合并）→ 两边回读**。纯文本改动也只走 PR；纯 Unity 改动也要在 GitHub 分支上留一次空提交（`git commit --allow-empty -F <说明>`）并走 PR 同步版本。
- Plastic：`cm co <已纳管文件>`（改之前）→ `cm add <显式路径>`（新文件）→ `cm checkin --all --commentsfile=<UTF-8 无 BOM 文件> <显式路径...>` → `cm log cs:N --xml --encoding=utf-8` 回读。
- GitHub：`git switch -c <type>/<slug>` → `git status --short` → `git add <显式路径>` → `git commit -F <说明>` → `git push -u origin <branch>` → `gh pr create --base main --head <branch>` → CI 通过 → `gh pr merge --rebase --delete-branch` → `git switch main && git pull --ff-only` → `git log -1 --format=%B` 回读。**禁止直接 push `main`。**
- 提交说明：写清本次内容；GitHub 说明必须带 `cs:N`（纯 Unity 改动时带空提交的 `cs:N`）；PR 标题与提交标题一致；中文只走 UTF-8 无 BOM 文件，禁 `-m "中文"`。
- 判据：Plastic `cm status --all --xml` 无 `Type=PR`，回读 `DstCmPath` 与 `.meta` 配对；Git `git status --short` 只出现白名单路径，`git ls-files` 不含 `Assets/` `Library/` `Temp/` `*.csproj` `*.sln` `.plastic/`；PR 已合并且 `main` 历史无直接推送。
- **禁** `git add -A` / `git add .` / `git commit -a` / `cm add .` / `cm co .`；禁直接 push `main`、force push、删除非本次合并的远端分支、改写已推送历史；禁 `cm undo`（未备份且未证明等价）。
- 服务端保护：`main` 已启用分支保护（必需 PR、必需 `static-gate`、禁 force push / 删除、管理员同样受限）；仓库已开启合并后自动删除源分支。
- 公开状态以 `gh repo view kuaizhongqiang/Framework_1130 --json visibility` 为准；推送前确认仓库可见性与内容敏感度。
- 通道分工的落地细节见 `.agents/skills/01-repo-channels.md` 与 `.agents/notes/git-plastic-split.md`。

## 5 命令速查

```powershell
# 打开工程（同一工程不要开第二个实例）
& "D:\Unity\2022.3.62t16\Editor\Tuanjie.exe" -projectPath "F:\Project\Framework_1130"

# 批处理编译校验（仅编辑器已关闭时；判据：日志无 ": error CS" 且 exit code 0）
& "D:\Unity\2022.3.62t16\Editor\Tuanjie.exe" -batchmode -nographics -quit `
  -projectPath "F:\Project\Framework_1130" -logFile "F:\Project\Framework_1130\Logs\batch.log"

# Plastic 状态与提交
cm status --header
cm status --all --xml
cm co <显式路径>
cm add <显式路径>
cm checkin --commentsfile=<UTF-8 说明文件>
cm log cs:N --xml --encoding=utf-8

# GitHub 文本通道（只走 PR，禁止直接 push main）
git switch -c <type>/<slug>
git status --short
git add <显式路径>
git commit -F <UTF-8 说明文件>
git push -u origin <branch>
gh pr create --base main --head <branch> --title <标题> --body-file <PR 说明文件>
gh pr checks --watch
gh pr merge --rebase --delete-branch
git switch main
git pull --ff-only
git log -1 --format=%B

# 静态门禁（不依赖 Unity；CI 同款）
node .github/scripts/check.mjs
```

- MCP 连上后：`refresh_unity`（重导入与编译）、`read_console`（改脚本后必查）、`execute_code`（一次性编辑器 API）、`execute_menu_item`（跑菜单）、`manage_scene` / `manage_gameobject`（场景与对象）。
- 不要凭空跑 `dotnet build` 或 `Unity.exe -batchmode`；Unity 构建与导入走编辑器 GUI 或 MCP。

## 6 已知深坑

### 6.1 编码（ACP=936）
控制台中文乱码不代表文件坏；写 `.ps1`、提交说明、读日志一律按 `skills/02-encoding-safety.md`。提交后回读原始字节，不信回显。

### 6.2 Plastic 三态与忽略链
`私有` / `已添加` / `已更改` 三种状态含义不同；`cm add` 报「已排除」说明被忽略规则挡掉，文件没有进库。忽略有两处：工作区 `ignore.conf` 与 `%LOCALAPPDATA%\plastic4\ignore.conf`。判据只看 `cm status --all --xml` 与 `cm log ... --xml`。细节见 `skills/04-plastic-workspace.md`、`notes/plastic-cli.md`。

### 6.3 编辑器与批处理
编辑器开着时 DLL 被锁，批处理会失败或复用旧程序集；此时不要杀进程，改用 MCP 或请负责人关闭编辑器。`Tuanjie.exe` 是团结引擎，不是 `Unity.exe`。

### 6.4 场景与 YAML
场景是 `.scene`（团结格式），`EditorBuildSettings.asset` 的 YAML tag 是 `yousandi.cn`；不要手编场景、预制体、`.meta` 或 `EditorBuildSettings.asset`。改场景走 Unity/MCP。

### 6.5 模块现状与占位
`Framework.Runtime` / `Framework.Components` 目前只有 asmdef，放在 `Assets/Framework/` 根下的新脚本会落进 `Framework.Runtime`，先确认再放。`AddressableManager` 是占位，`Packages/manifest.json` **尚未安装** Addressables 包，不要假设 AA 可用。`DataManager` 等管理器的 `DelayInit` 为空实现，接入真实逻辑时才补生命周期。

### 6.6 目录与命名空间不一致
`Commen`（目录 / asmdef）与 `Common`（命名空间）不一致是既有契约；新增脚本按命名空间 `Framework.Common` 写，不要改目录名来「修正」。

## 7 验收口径

| 项 | 最低判据 |
|---|---|
| 编译 | 批处理日志无 `: error CS` 且 exit code 0；或 MCP `read_console` 无 `error` |
| 提交 | Plastic：`cm status --all --xml` 无 `Type=PR`，`cm log` 回读可见本次文件与配对 `.meta`；GitHub：分支 + PR 合并，`git log -1 --format=%B` 读回正确，`main` 无直接推送 |
| 文档 | 新增/改动类有类头与成员 `/// <summary>`；新增代码目录有 `README.md`；本文件纪律变更同批回写 |
| 静态门禁 | `node .github/scripts/check.mjs` 输出 `[OK] gate: passed` 且 exit code 0 |
| 范围 | 改动只含被要求的文件；生成目录、工程生成文件不在提交内 |
| 证据 | 口头「完成」不算；给出命令输出、日志路径、变更集号或截图 |

## 8 未闭合项

本工程尚未建立 issue / decision 台账。**没有记录的事项一律按未决处理，先问负责人**；负责人拍板后，属纪律的回写本文件，属需求的回写 `Assets/Framework/Docs/`。
