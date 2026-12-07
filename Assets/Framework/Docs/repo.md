# 仓库：双通道

读者：AI
类型：事实 + 操作细则
权威：双通道职责、忽略链与提交 SOP 的唯一维护点；纪律以仓库根 `AGENTS.md` 为准，台账替代口径见 `README.md` §4，按问题查询链见 §2
状态：2026-11-30 建立；按实读 `.gitignore` / `ignore.conf` / `cm log` / `git log` 编写
依赖：`../../../AGENTS.md`（纪律与命令速查）、`README.md`（文档地图与写作约定）、`Review/01-raw-requirement-deviation.md`（D-02 / D-10）

## 1 双通道职责

本工程是**双通道同库**工作区，两端根目录相同（工作副本 = Unity 工程根 `F:\Project\Framework_1130`）。**没有 SVN 通道**。本工程是纯框架设计项目、无大资产，两侧**都管整套工程文件**（`Assets/` `Packages/` `ProjectSettings/` + 文本 + 许可证）；不要把对标工程的「三通道」或旧口径「GitHub 只管文本」套到本工程（2026-11-30 负责人明确）。

| 通道 | 位置 | 职责 | 边界 |
|---|---|---|---|
| **Plastic** | `Framework_1130@tj_kuaiprojcet@cloud.cn` 的 `/main`（分支）；本地工作副本即仓库根 | 管整套框架工程文件：`Assets/`、`Packages/`、`ProjectSettings/`、`ignore.conf` + 文本 | `.git` 已在 `ignore.conf` 排除；场景（`.scene`）、预制体、`.meta`、`EditorBuildSettings.asset` 走 Unity / MCP，不手编 YAML（红线 7/8） |
| **GitHub** | `kuaizhongqiang/Framework_1130` 的 `main` | 管**同一批工程文件**：`Assets/`、`Packages/`、`ProjectSettings/` + `AGENTS.md`、`CLAUDE.md`、`CODEBUDDY.md`、`LICENSE`、`.agents/`、`.github/` | 根 `.gitignore` 白名单已含上述路径（2026-11-30 更新），生成目录仍忽略；按显式路径 `git add`，禁 `-A` / `.` |

- 通道分工的落地细节见 `../../.agents/skills/01-repo-channels.md` 与 `../../.agents/notes/git-plastic-split.md`（`AGENTS.md` §4）。
- Plastic 当前 head **以 `cm status --header` / `cm log` 为准**；本次实读为 `cs:3`（见 §6）。不要把某个 changeset 号写死成永久断言。
- 公开状态以 `gh repo view kuaizhongqiang/Framework_1130 --json visibility` 为准，推送前确认可见性与内容敏感度（`AGENTS.md` §4）。

## 2 忽略链

忽略规则**各通道各管一份**，两处文件都已实读，不要凭记忆或照抄对标工程。

### 2.1 GitHub 侧根 `.gitignore`（白名单式）

实读全文（2026-11-30 更新后）：`/*` 先忽略全部，随后 12 条 `!` 白名单路径：

```
!/.gitignore
!/.gitattributes
!/AGENTS.md
!/CLAUDE.md
!/CODEBUDDY.md
!/.agents/
!/.github/
!/LICENSE
!/ignore.conf
!/Assets/
!/Packages/
!/ProjectSettings/
```

- `Assets/`、`Packages/`、`ProjectSettings/` 已放行（2026-11-30 负责人明确「纯框架设计项目、无大资产，Unity 工程也提交 GitHub」），所以 `.cs` / `.asmdef` / `.scene` / `.asset` 与配对 `.meta` 都进 GitHub PR；`git add -An Assets Packages ProjectSettings` dry-run 实测 136 项，含 `.meta`，无生成物。
- `CODEBUDDY.md`、`ignore.conf` 已放行：偏差 **D-10** 消解；`CODEBUDDY.md` 为唯一手册的指针入口，纳入 GitHub 通道。
- `contracts/` 与 `cli/` 已放行（2026-12-07，`D-20261207-02` / Q-CLI-04）：`contracts/` 进 GitHub 白名单，且**实测已被 Plastic 纳管**（`cm status` 把 `contracts/bridge.json` 报「已更改」），即双通道同口径；`cli/` 进 GitHub 白名单，并由 `ignore.conf` 的 `/cli` 排除出 Plastic（文本/工具通道例外）。`cli/node_modules/` `cli/dist/` `Assets/StreamingAssets/cli/` 双通道忽略（产物不入库，Q-CLI-02）。白名单仍**不含** `web/` 与 `tools/`：Q-07 的剩余部分待拍板，不要自行建目录冒充已定。
- `.plastic/` 与 `.git/` 各归各的 VCS，互不在对方通道提交；生成目录（`Library/` `Temp/` `Logs/` `obj/` `UserSettings/` `*.csproj` `*.sln`）仍不进任何通道。
- 判据：`git status --short` 只出现白名单路径；`git ls-files` 含 `Assets/` `Packages/` `ProjectSettings/` 源文件与配对 `.meta`，不含 `Library/` `Temp/` `*.csproj` `*.sln` `.plastic/`。

### 2.2 Plastic 侧 `ignore.conf`（排除式）

实读要点（完整文件以仓库根 `ignore.conf` 为准）：

- **目录名禁用 `Build` / `build` / `Builds` / `builds`**：文件开头 4 行即无前导斜杠的 `Build` / `build` / `Builds` / `builds`，任意深度匹配，会被 Plastic **静默排除**（红线 9）。
- 另有 `MemoryCaptures` / `memorycaptures`、`**/Assets/AssetStoreTools`、`/Assets/Plugins/PlasticSCM*`、生成物与工程文件（`*.csproj`、`*.sln`、`*.user`、`*.pdb`、`ExportedObj`、`*.apk` / `*.aab` / `*.app` / `*.unitypackage` 等）、`*.private` 及其 `.meta` / 数字后缀正则、`AddressableAssetsData` 的 `.bin*`、`StreamingAssets/aa*`、`Thumbs.db` / `Desktop.ini` / `.DS_Store*` 等。
- 文件末尾注释段「GitHub 文本通道（GitHub 管理，Plastic 不纳管）」显式排除：`/.git`、`/.gitignore`、`/.gitattributes`、`/.plan`、`/AGENTS.md`、`/CLAUDE.md`、`/LICENSE`、`/.agents`、`/.github`、`/cli`（`/cli` 2026-12-07 起，`D-20261207-02`；`contracts/` 不在此列，它双通道）。该段沿用旧注释标题（当时 GitHub 只管文本），但 2026-11-30 起 GitHub 也管 `Assets/` `Packages/` `ProjectSettings/`，这几类**不在**排除段里——即两侧都管同一批工程文件；`CODEBUDDY.md` 与 `ignore.conf` 未被 Plastic 排除，故也进 Plastic（D-10 已消解）。

### 2.3 Plastic 三态与机器级忽略（深坑）

- Plastic 文件有**私有 / 已添加 / 已更改**三种状态，含义不同：`cm add` 报「已排除」说明被忽略规则挡掉、文件**没有进库**，不是成功（`pitfalls.md` §2）。
- 忽略有两处：工作区 `ignore.conf` 与机器级 `%LOCALAPPDATA%\plastic4\ignore.conf`；后者不在仓库内，换机器可能行为不同。
- 判据只看 `cm status --all --xml` 与 `cm log ... --xml`，不看控制台中文回显（ACP=936）。

## 3 提交 SOP

**顺序固定：先 GitHub（分支 + PR + 合并）→ 再 Plastic（显式路径）→ 两边回读。** 两侧都提交同一批工程文件，**不再有空提交**。2026-11-30 由「先 Plastic 后 GitHub」改为本顺序：实测 `core.autocrlf=true` 在 `gh pr merge --rebase` 时把工作区文件 checkout 成 LF，若 Plastic 先提交（CRLF），随后 GitHub 合并会改出 174 个「已更改」，必须补一个行尾同步 changeset（`cs:5`）；改成 GitHub 先提交后，Plastic 签入的就是同一份 LF 字节，无二次 CH（`AGENTS.md` §4）。

1. **GitHub（同库，先）**：`git switch -c <type>/<slug>` → `git status --short` → `git add <显式路径>`（含 `.cs` / `.asmdef` / `.scene` / `.asset` 与配对 `.meta`）→ `git commit -F <说明>` → `git push -u origin <branch>` → `gh pr create --base main --head <branch>` → CI（必需 `static-gate`）通过 → `gh pr merge --rebase --delete-branch` → `git switch main` → `git pull --ff-only` → `git log -1 --format=%B` 回读。
2. **Plastic（工程改动，次）**：PR 合并后工作区已是最终字节；改已纳管文件前先 `cm co <显式路径>` → 新增文件逐项 `cm add <显式路径>` → `cm checkin --commentsfile=<UTF-8 说明文件> <显式路径...>` → `cm log cs:N --xml --encoding=utf-8` 回读。禁 `cm add .` / `cm co .`。
3. **禁止**：直接 `git push origin main`、网页直接提交 `main`、force push、删除非本次合并的远端分支、改写已推送历史；`git add -A` / `git add .` / `git commit -a`、`cm undo`。`main` 已启用分支保护（必需 PR、必需 `static-gate`、禁 force push / 删除，管理员同样受限），仓库已开启合并后自动删除源分支（红线 17、`AGENTS.md` §4）。
4. **GitHub 提交说明必须带 `cs:N`**（与 Plastic 成对追溯）；PR 标题与提交标题一致。编号互相追溯为「Plastic changeset ↔ GitHub commit / PR」两两对应（无 SVN revision）。因新顺序下 GitHub 先提交、`cs:N` 尚未生成，提交说明先写占位、Plastic 提交后在 PR 备注回填实际 `cs:N`，保证可追溯。
5. 判据：Plastic `cm status --all --xml` 无 `Type=PR`，回读 `DstCmPath` 与 `.meta` 配对；GitHub PR 已合并且 `main` 历史无直接推送；`node .github/scripts/check.mjs` 输出 `[OK] gate: passed`。

命令原文见 `AGENTS.md` §5 命令速查；通道细节见 §1 所列两个 `.agents/` 文件。

## 4 中文与编码

- 本机 **ACP=936**，控制台中文回显不可信：正确中文会显示成乱码，乱码也可能显示成问号。一律以**文件字节**为准，提交后回读原始字节复核（红线 12、`pitfalls.md` §1）。
- 提交说明一律写进 **UTF-8 无 BOM 文件**再用 `-F` / `--commentsfile` 传入；**禁 `-m "中文"`**（Plastic 也不要命令行 `-c` 直接传中文）。
- `.ps1` 的注释与输出**只用 ASCII**：PowerShell 5.1 把无 BOM 的 UTF-8 按 ANSI 解码，脚本含中文注释会导致引号配对失败/语法错误。
- 无 emoji：代码、日志、文档、提交说明都不出现；日志用 ASCII 标签 `[OK]` `[WARN]` `[FAIL]`；正文箭头 `→` 属排版符号可用（红线 15）。

## 5 GitHub 台账替代

对标工程的 `TODO.md` / `ROADMAP.md` / `RECORD.md` 在本工程**不建本地 md**，映射为 GitHub 原生能力（`README.md` §4）：

| 本地台账（不建） | GitHub 替代 | 写法 |
|---|---|---|
| `TODO.md` | issue（open） | 一条一事，挂对应 milestone；做完即 close 并附证据 |
| 待拍板项 | issue + label `status/待拍板` | 结论写入 issue 后 close；属纪律的同步回写 `AGENTS.md` |
| `ROADMAP.md` | milestone | 需求九阶段 = 九个 milestone（新增 UI 界面设计、web 壳的开发；原 web 部分改 web unity 集成调试）；验收口径仍在 `raw-requirement.md` §总验收 |
| `RECORD.md` | PR merge + tag + commit log | 一次逻辑变更一次 PR；说明写 `cs:N`（纯 Unity 变更用 `--allow-empty` 同步版本） |
| 已拍板口径 | issue + label `decision`（closed） | 编号 `D-YYYYMMDD-NN`；`DECISION.md` 只登记工程级固定口径，逐条以 GitHub issue 为准 |

**本工程尚未建立 issue / milestone 台账**（`AGENTS.md` §6）：上述映射只是**约定**，落地前一律按未决处理，先问负责人；不要因为「有映射」就自行建 issue 冒充已拍板。`Review/01-raw-requirement-deviation.md` 的 D-02 **剩余部分**（`web/` `tools/` 未放行）仍待裁决——`contracts/` `cli/` 已于 2026-12-07 按 `D-20261207-02` 放行；D-10（`CODEBUDDY.md` 不在白名单）已随 2026-11-30 口径变更消解。

## 6 当前状态（实读留痕）

以下为本次实读结果；HEAD 会随新提交前进，**以 `git log` / `cm log` 为准，不要把某个固定 hash 或 changeset 号当成永久 HEAD 断言**。

- **GitHub**：`git -C f:/Project/Framework_1130 --no-pager log -5 --format='%h %s'` 最近 5 条为：
  - `f89ee93 docs(repo): 登记 main 分支保护与自动删分支`
  - `2c3eecd docs(repo): LICENSE 归 GitHub 通道并同步 cs:3`
  - `a31927d chore(repo): 添加 MIT 许可证`
  - `0a89bb1 docs(agents): GitHub 只允许 PR + merge`
  - `dcdd2c3 docs(agents): 落地双仓库提交流程`
- `git -C f:/Project/Framework_1130 status --short` 本次输出为空（工作区干净，无未提交改动）。
- **Plastic**：`cm status --header` 实读为 `/main@Framework_1130@tj_kuaiprojcet@cloud.cn (cs:3 - head)`；`cm log --xml --encoding=utf-8` 实读最新变更集 `ChangesetId=3`，说明为 `chore(repo): LICENSE 归 GitHub 文本通道`（与 GitHub `2c3eecd` 对应）。后续以 `cm log` 为准。
- 与版本控制无关的现状（骨架态、占位管理器、未装 Addressables、无测试程序集等）见 `overview.md` 与 `architecture.md` §2 / `pitfalls.md` §5，本文不复述。
