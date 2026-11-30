# 技能 01 — 双仓库提交流程（Plastic + GitHub）

读者：要做提交的 agent
类型：技能（SOP 执行版）
权威：纪律在 `../../AGENTS.md` §4；仓库事实在 `../../Assets/Framework/Docs/repo.md`；本文件只写顺序、命令与判据
状态：2026-11-30 双通道 + GitHub PR-only（首次 `cs:2` / `8408f7c`）
依赖：`cm`、`git`、`ignore.conf`、`.gitignore`、`../../AGENTS.md` §4

适用：任何改动。2026-11-30 起双通道同库：同一批工程文件（Unity 资产 / 包 / 工程设置 + 文本）**先 GitHub PR 合并、再 Plastic 提交**，两侧都提交；`.git/` 与 `.plastic/` 各归各的 VCS，生成目录两边都不进。先 GitHub 的原因：`core.autocrlf=true` 在 merge 时把工作区规范成 LF，Plastic 随后签入同一份 LF 字节，避免 Plastic 先提交后再被 Git 改出「已更改」（详见 `repo.md` §3）。

## 1 通道分工（不许混）

| 通道 | 管什么 | 编号 |
|---|---|---|
| Plastic | `Assets/` `Packages/` `ProjectSettings/` `ignore.conf` | `cs:N` |
| GitHub | `AGENTS.md` `CLAUDE.md` `LICENSE` `.agents/` `.github/` | `sha`（经 PR 合并） |

顺序：GitHub 分支 + PR + 合并 → Plastic（显式路径）→ 两边回读。先 GitHub 是因 `core.autocrlf=true` 在 merge 时把工作区规范成 LF，Plastic 随后签入同一份 LF，避免二次 CH。两侧都提交同一批工程文件（双通道同库），不再有空提交。`.git` `.gitignore` `.gitattributes` `.plan` 已在 `ignore.conf` 排除。两边说明写内容与 `cs:N`（GitHub 先提交时写占位，Plastic 提交后在 PR 备注回填实际号）；中文只走 UTF-8 无 BOM 文件，禁 `-m "中文"`。

## 2 GitHub（同库，先；只走 PR）

```powershell
git switch -c <type>/<slug>
git status --short
git add <显式路径>                         # 禁 -A / git add .
git commit -F .plan/msg-git.txt            # 说明带 cs:N 占位，Plastic 提交后回填
git push -u origin <branch>
gh pr create --base main --head <branch> --title <标题> --body-file .plan/pr.md
gh pr checks --watch
gh pr merge --rebase --delete-branch
git switch main && git pull --ff-only
git log -1 --format=%B
```

判据：`git status --short` 仅白名单路径；`git ls-files` 含 `Assets/` `Packages/` `ProjectSettings/` 源文件与配对 `.meta`，不含 `Library/` `Temp/` `*.csproj` `*.sln` `.plastic/`；PR 已合并且 `main` 无直接推送；`git log -1 --format=%B` 读回正确。

## 3 Plastic（同库，次；PR 合并后提交）

```powershell
cm co <已纳管文件>                         # 改之前
cm add <显式路径>                          # 新增文件 / 目录
cm checkin --all --commentsfile=.plan/msg-plastic.txt <显式路径...>
cm log cs:N --xml=.plan/log-csN.xml --encoding=utf-8
```

判据：`cm status --all --xml` 无 `Type=PR`；`DstCmPath` 条目数 = 新增文件 + 新增目录；`.meta` 配对；新增目录的 `<目录>.meta` 在父路径下，提交清单手动带上。提交后在 PR 备注回填实际 `cs:N`。

## 4 不许做

- `git add -A` / `git add .` / `git commit -a` / `cm add .` / `cm co .`
- 直接 `git push origin main`、网页直接改 `main`、`gh pr merge --admin`；force push、删除非本次合并的远端分支、改写已推送历史
- `cm undo`（未备份且未证明等价）、`cm merge --forced` / `--override`
- 把 Unity 资产与 `Library/` `Temp/` `Logs/` `obj/` `*.csproj` `*.sln` `.plastic/` 提交到 git；只提一个通道不算完成

## 5 已知坑

- Plastic 外部改动未 `cm co` 不会进 checkin；提交后必须 `cm log` 回读。
- Windows git 可能提示 LF→CRLF；`.gitattributes` 已设 `eol=lf`，不要手改换行。
- 门禁判据只在 `.github/scripts/check.mjs`；PR 合并前等 `gh pr checks --watch` 通过，失败先修分支，不要 `--admin`。
- ACP=936；中文以字节为准，见 `02-encoding-safety.md`；`main` 已启用分支保护（必需 PR + `static-gate`，合并后自动删源分支）。
