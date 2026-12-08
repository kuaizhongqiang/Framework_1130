# AGENTS.md — Framework_1130 手册（纪律与路由）

读者：AI
类型：纪律与路由（**不承载工程事实**）
权威：本工程**唯一**手册（做什么 / 不许做什么 / 去哪查）；工程事实源在代码与 `Assets/Framework/Docs/`
状态：2026-11-30 蒸馏；原 §0 坐标 / §2.1 架构 / §6 深坑 / §7 验收已迁入 `Assets/Framework/Docs/`，本文件只留指针
依赖：`Assets/Framework/Docs/README.md`（文档地图与指引链）、`.agents/README.md`（场景技能索引）

本文件只写**纪律、路由、命令**。工程是什么 → `Docs/overview.md`；架构怎么分层 → `Docs/architecture.md`；字段/键名/消息 → `Docs/design/`；坑 → `Docs/pitfalls.md`；验收 → `Docs/acceptance.md`。`Docs/` 一律指 `Assets/Framework/Docs/`；仓库根 `docs/` 是**两仓库都不纳管的临时区**，不要往里放事实源。UI 静态样张在仓库根 `ui-mockups/`（`Assets/` 外，非 Unity 资产，两仓库都跟踪）。

## 1 唯一手册与文档分工

- 本文件是**唯一**手册（纪律 + 路由 + 命令）。`CLAUDE.md` / `CODEBUDDY.md` 只允许写一行指针指回本文件，不得承载独立内容。
- `Assets/Framework/Docs/` 是需求与设计事实源；`.agents/` 是场景技能与工具笔记，只写「什么时候用、怎么判、怎么修」，不写纪律。
- 读序 ≤ 3 份：本文件 → `Docs/README.md` §2 按问题取对应一份 → 代码 / 契约。技能走 `.agents/README.md`。
- 冲突裁决：**代码 > 本文件 > 其它文档**；文档与代码冲突时就地补文档，与代码同批提交。
- **不发明结论**：需求、本文件未覆盖的取舍，先问负责人；不要把猜测写成既定事实，也不要先造接口再倒推需求。

## 2 路由（按问题找文档）

本文件只做路由，不复述内容。详细指引链见 `Docs/README.md` §2；文档地图见 §3。

| 遇到问题 | 从这里开始 |
|---|---|
| 需求 / 目标 / 阶段 / 验收 / 待决 | `Docs/raw-requirement.md`（只读） |
| 工程定位 / 技术栈 / 本期不做 / 坐标 | `Docs/overview.md` |
| 目录结构 / 命名规则 | `Docs/structure.md` |
| 双通道仓库 / 忽略链 / 提交 SOP | `Docs/repo.md` |
| 架构分层 / 跨端拓扑 / 当前 gap | `Docs/architecture.md` |
| 字段 / 键名 / 数据源 / 资源 / 桥契约 | `Docs/design/README.md` 按域取一份 |
| 桥消息机器契约 | `contracts/bridge.json`（与 `Docs/design/bridge.md` 门禁比对） |
| CLI 控制通道 / 加一条 CLI 命令 / 场景脚本 | `Docs/design/cli.md`（词表仍登记在 `contracts/bridge.json`） |
| 为什么这样定 / 历史演进 / 以往坑 | `Docs/Research/README.md` → `01`~`05`，原文在 `Research/Excerpts/` |
| 需求偏差与未裁决项 | `Docs/Review/01-raw-requirement-deviation.md` |
| 已拍板口径 / 复盘 / Agent 协作 | `Docs/DECISION.md`、`RETRO.md`、`AGENT-REVIEW.md`、`SUMMARY.md` |
| 本工程已知坑 / 跨项目坑 | `Docs/pitfalls.md` / `Docs/Research/04-已知坑与未决项.md` |
| 做到什么算完成 | `Docs/acceptance.md` + `raw-requirement.md` §总验收 |
| 还没做 / 待拍板 / 进度 | GitHub issue / milestone（本工程不建 `TODO.md` / `ROADMAP.md` / `RECORD.md`） |
| 某场景该读哪份技能 | `.agents/README.md`（按场景取一份，不通读） |
| 单个类的职责与成员 | 类头 `/// <summary>` 与成员注释 |
| 协作模板 / issue / PR 模板 / CI 门禁 | `.github/README.md` |
| 提交历史与变更集 | Plastic `cm log cs:N --xml --encoding=utf-8`；GitHub `git log` |

## 3 开发红线

1. **需求优先，只做被要求的事**：不顺手重构无关文件；生成目录（`Library/` `Temp/` `Logs/` `obj/`）不进改动与评审范围。
2. **命名空间 = 目录语义**：目录 `Commen` / asmdef `Framework.Commen` / 命名空间 `Framework.Common` 是既有契约，不要改名（会破坏 `.meta`、csproj 与引用）。其余按 `Framework.Utils` / `ServeBase` / `Common` / `Interfaces` / `Models` / `Objects`。
3. **程序集依赖走 asmdef**：跨模块引用改 `references`，不靠 `Assembly-CSharp` 兜底；依赖方向 `Utils ← ServeBase ← Commen`、`Interfaces ← Objects`；`Models` / `Components` 不反向依赖 `Commen`。
4. **单例生命周期**：管理器继承 `SingletonGlobalMgr<T>`；`DelayInit` 末尾必须 `isInit = true;`（当前占位未设，属待补）；不要绕开 `Instance` 自己 `new` 或 `FindObjectOfType`。
5. **交互对象**：继承 `InteractiveBase`，只覆盖 `Owner*` 保护虚方法；不要重写 `Awake` / `OnDestroy` 丢掉注册，也不要新增与 `IObj` 同义的公开入口。
6. **日志统一走 `Framework.Utils.Log`**：业务代码禁 `Debug.Log*`；`Log.cs` 是唯一允许直接调 `Debug.*` 的文件。Verbose 可关，Warning/Error 不可静音。
7. **禁止手写 `.meta`**：GUID 由 Unity 生成；需要新增或修复 `.meta` 时用 MCP `refresh_unity` / 资产工具触发导入，或停下来交给负责人。只允许只读比对。
8. **禁改生成与工程文件**：`Library/` `Temp/` `Logs/` `UserSettings/` `obj/` `*.csproj` `*.sln` `.plastic/` `Packages/packages-lock.json`。场景与预制体优先用 Unity/MCP 改，不手编 YAML。
9. **目录名不得用 `Build` / `build` / `Builds` / `builds`**：`ignore.conf` 无前导斜杠、任意深度匹配，会被 Plastic 静默排除。
10. **单实例**：同一工程同一时刻只开一个编辑器（`Library` 会锁）。**禁止终止 `Tuanjie.exe` 进程**；要重新编译/导入走 MCP，MCP 不可用就停下来告诉负责人。
11. **MCP 是独占资源**：同一时刻只允许一个 agent 用；纯读操作也排队，禁并发。
12. **中文与编码**：本机 ACP=936，控制台中文回显不可信，一律以文件字节为准；`.ps1` 注释与输出只用 ASCII；提交说明一律 UTF-8 无 BOM 文件，禁 `-m "中文"`。**读文件须显式编码**：PowerShell 一律 `[IO.File]::ReadAllLines` / `Get-Content -Encoding UTF8` / `Select-String -Encoding UTF8`（或直接用 `node` / `rg` 读字节）；默认编码会让行数被低估、中文检索假 0 命中，且退出码与日志都正常，无法自查。**行数不作单独证据**：`split('\n')` 与 `wc -l` 差 1，报行数须同时给口径，或直接给字节数 + sha256。
13. **提交按显式路径**：禁 `cm add .` / `cm co .` / `git add -A` / `git add .`；改已纳管文件前先 `cm co <文件>`；提交后用 `cm log cs:N --xml --encoding=utf-8` 回读。
14. **不跑 `dotnet build`**：Unity 编译校验走编辑器或批处理 `Tuanjie.exe -batchmode`，且批处理只在编辑器已关闭时用。
15. **无 emoji**：代码、日志、文档、提交说明不出现 emoji；日志用 ASCII 标签 `[OK]` `[WARN]` `[FAIL]`；正文箭头 `→` 属排版符号可用。
16. **先自查再问人**：能从代码、资产、GUID、MCP 读到的，一律自己查证并给证据；只有产品口径、范围取舍、优先级、外部依赖四类可以问负责人，提问须写明已查范围。
17. **GitHub 只走 PR + merge**：禁止直接 `git push origin main`，也禁止在网页直接提交 `main`；所有 GitHub 改动先分支 → 提交 → 推送 → `gh pr create` → CI → `gh pr merge` → 本地切回 `main` 并 `git pull --ff-only`。管理员不得绕过。
18. **CLI 产物不入库**：`cli/node_modules/` `cli/dist/` `Assets/StreamingAssets/cli/` `port.json` 两边都忽略；`cli/` 归 **GitHub 文本通道**（Plastic `ignore.conf` 的 `/cli` 排除），`contracts/` 双通道（口径 `Docs/DECISION.md` `D-20261207-02`）。CLI 命令先改 `contracts/bridge.json` 与 `Docs/design/cli.md`，再跑 `cli` 门禁；只改一端视为未完成。 `web/` `desktop/` 通道与端口见第 19 条。
19. **web/desktop 双通道与端口**：`web/`（Vite+TS 浏览器壳）与 `desktop/`（Electron 壳）源码**两边都纳管**（GitHub + Plastic），但 `node_modules/` `dist/` `public/unity/` `release/` `BuildTools/` 两边都排除；Plastic 侧**禁止**把 `/web` `/desktop` 写成整目录排除（排除式规则不支持取反，会静默丢源码）。端口：dev `5183`、壳内静态 `7731`、CLI `8766`（`--port auto` 扫 8766..8799），占用即报错不静默换端口。数据只有一位面：页面与 Unity 都读站点内 `unity/framework/StreamingAssets/`，发布不拷贝数据，改数据必须重新出包。口径 `Docs/DECISION.md` `D-20261208-01`。

## 4 提交纪律

本工程是纯框架设计项目、无大资产，双通道同库：Plastic 与 GitHub 都管同一批工程文件（`Assets/` `Packages/` `ProjectSettings/` + 文本），`.git/` 与 `.plastic/` 各归各的 VCS，生成目录两边都不进。**顺序：先 GitHub（分支 + PR + merge）→ 再 Plastic（显式路径）→ 两边回读**，不再用空提交；GitHub 说明必须带 `cs:N` 成对追溯。先 GitHub 的原因：`core.autocrlf=true` 在 merge 时把工作区规范成 LF，Plastic 随后签入同一份 LF 字节，避免 Plastic 先提交后再被 Git 改出一批「已更改」。完整 SOP、忽略链与编码细则见 `Docs/repo.md`；判据见 `Docs/acceptance.md`。

## 5 命令速查

```powershell
# 打开工程（同一工程不要开第二个实例）
& "D:\Unity\2022.3.62t16\Editor\Tuanjie.exe" -projectPath "F:\Project\Framework_1130"

# 批处理编译校验（仅编辑器已关闭时；判据：日志无 ": error CS" 且 exit code 0）
& "D:\Unity\2022.3.62t16\Editor\Tuanjie.exe" -batchmode -nographics -quit `
  -projectPath "F:\Project\Framework_1130" -logFile "F:\Project\Framework_1130\Logs\batch.log"

# Plastic（显式路径）
cm status --header
cm status --all --xml
cm co <显式路径>
cm add <显式路径>
cm checkin --commentsfile=<UTF-8 说明文件>
cm log cs:N --xml --encoding=utf-8

# GitHub（只走 PR，禁止直接 push main）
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

# 静态门禁（含 ui-mockups 门禁；判据维护点 .github/scripts/check.mjs + ui-mockups/tools/check-ui.mjs）
node .github/scripts/check.mjs
node ui-mockups/tools/check-ui.mjs --self-test

# CLI（口径见 Docs/design/cli.md；产物不入库）
cd cli; npm ci
npm run gen                        # contracts/bridge.json -> TS 与 C# 常量（生成物入库）
npm test                           # node --test
node dist/index.js health          # 服务未起则退出 4
node dist/index.js state --json
node dist/index.js send step.next '{"stepId":"demo.intro.c1.s01"}'
node scripts/release-exe.mjs       # 发布态单 EXE；只写 cli/dist，不写 Assets
```

MCP 连上后：`refresh_unity` / `read_console`（改脚本后必查）/ `execute_code` / `execute_menu_item` / `manage_scene`。不要凭空跑 `dotnet build` 或 `Unity.exe -batchmode`。

## 6 未闭合项

本工程尚未建立 issue / decision 台账。**没有记录的事项一律按未决处理，先问负责人**；负责人拍板后，属纪律的回写本文件，属需求的回写 `Assets/Framework/Docs/`。
