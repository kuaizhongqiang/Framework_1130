# 技能 01 — 双仓库提交流程（Plastic + GitHub）

读者：要做提交的 agent
类型：技能（SOP 执行版）
权威：纪律在 `../AGENTS.md` §4；本文件只写顺序、命令与判据
状态：2026-11-30 改为双通道（首次 Plastic `cs:2` / GitHub `8408f7c`）
依赖：`cm`、`git`、`ignore.conf`、`.gitignore`、`../AGENTS.md` §4

## 1 什么时候用

任何一次改动。先判通道：Unity 资产 / 包 / 工程设置 → Plastic；手册 / 技能 / 模板 → GitHub。

## 2 通道分工（不许混）

| 通道 | 管什么 | 编号 |
|---|---|---|
| Plastic | `Assets/` `Packages/` `ProjectSettings/` `ignore.conf` | `cs:N` |
| GitHub | `AGENTS.md` `CLAUDE.md` `.agents/` `.github/` | `sha` |

根 `.gitignore` 是白名单：`/*` 全忽略，只放行上述文本路径。`.git` `.gitignore` `.gitattributes` `.plan` 与上述文本路径已在 Plastic `ignore.conf` 排除。

## 3 顺序

Plastic（有 Unity 改动）→ GitHub（有文本改动）→ 两边回读。纯文本改动只提 GitHub；纯 Unity 改动也要有一次 GitHub 提交留痕（`git commit --allow-empty -F <说明>`），否则版本不同步。

## 4 Plastic（Unity 侧）

```powershell
cm co <已纳管文件>                         # 改之前
cm add <显式路径>                          # 新增文件 / 目录
cm checkin --all --commentsfile=.plan/msg-plastic.txt "Assets" "Packages" "ProjectSettings" "ignore.conf"
cm log cs:N --xml=.plan/log-csN.xml --encoding=utf-8
```

判据：`cm status --all --xml` 无 `Type=PR`；回读 `DstCmPath` 条目数 = 新增文件 + 新增目录；`.meta` 与 `.cs` / 资产配对；新增目录的 `<目录>.meta` 在父路径下，提交清单要手动带上。

## 5 GitHub（文本侧）

```powershell
git status --short
git add <显式路径>                         # 禁 -A / git add .
git commit -F .plan/msg-git.txt
git push origin main
git log -1 --format=%B
```

判据：`git status --short` 只出现白名单路径；`git ls-files` 不含 `Assets/` `Library/` `Temp/` `*.csproj` `*.sln` `.plastic/`；`git log -1 --format=%B` 读回中文正确。

## 6 提交说明

两边都写本次内容与通道影响；GitHub 说明必须带 `cs:N`（纯 Unity 改动带空提交的 `cs:N`）；无关联 issue 写「首次建档 / 无」。中文只走 UTF-8 无 BOM 文件，禁 `-m "中文"`。

## 7 不许做

- `git add -A` / `git add .` / `git commit -a` / `cm add .` / `cm co .`
- `git push --force`、删远端分支、改写已推送历史
- `cm undo`（未备份且未证明等价）、`cm merge --forced` / `--override`
- 把 Unity 资产、`Library/` `Temp/` `Logs/` `obj/` `*.csproj` `*.sln` `.plastic/` 提交到 git
- 只提一个通道就宣称完成（纯 Unity 改动也要 GitHub 空提交留痕）
- 仓库公开状态下推送含敏感路径的内容；可见性以 `gh repo view --json visibility` 为准

## 8 已知坑

- Plastic 外部改动未 `cm co` 不会进 checkin；提交后必须 `cm log` 回读。
- Windows git 可能提示 LF→CRLF；`.gitattributes` 已设 `eol=lf`，不要手改换行。
- 门禁判据只在 `.github/scripts/check.mjs`，workflow 只调用一次，不要抄检查命令进 YAML。
- 本机 ACP=936；提交说明与控制台中文以字节为准，见 `02-encoding-safety.md`。
