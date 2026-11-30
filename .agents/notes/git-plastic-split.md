# 笔记：GitHub / Plastic 通道分工与白名单

读者：AI
类型：note
权威：当前工作区实测（2026-11-30，首次双通道 `cs:2` / `8408f7c`）
状态：双通道已启用
依赖：`../skills/01-repo-channels.md`、`../../.gitignore`、`../../ignore.conf`

## 1 分工

| 通道 | 内容 |
|---|---|
| Plastic | `Assets/` `Packages/` `ProjectSettings/` `ignore.conf` |
| GitHub | `AGENTS.md` `CLAUDE.md` `LICENSE` `.agents/` `.github/` |

## 2 git 白名单（根 `.gitignore`）

```text
/*
!/.gitignore
!/.gitattributes
!/AGENTS.md
!/CLAUDE.md
!/LICENSE
!/.agents/
!/.github/
```

判据：`git status --short` 不出现 `Assets/` `Packages/` `ProjectSettings/` `Library/` `Temp/` `*.csproj` `*.sln`。

## 3 Plastic 排除（`ignore.conf` 末尾）

```text
/.git
/.gitignore
/.gitattributes
/.plan
/AGENTS.md
/CLAUDE.md
/LICENSE
/.agents
/.github
```

判据：`cm status --private` 不出现上述路径；`cm status --all --xml` 的 `PR` 只应剩待纳管的 Assets 项（当前为 0）。

## 4 双根事实

- 项目根同时是 Plastic 工作区根与 git 仓库根；两个元数据目录互不纳管。
- 修改 `ignore.conf` / `.gitignore` 后立即重跑 `cm status --all` 与 `git status --short` 复核。
- 可见性以 `gh repo view kuaizhongqiang/Framework_1130 --json visibility` 为准，不以对话记忆为准。

## 5 GitHub PR 口径

- 禁止直接 push `main`；一律「分支 → 提交 → push 分支 → PR → CI 通过 → 合并」。
- 合并后删除源分支，本地 `main` 用 `git pull --ff-only` 同步。
- 纯 Unity 改动也用分支空提交走 PR，不用直推 `main` 同步版本。
- `main` 已启用分支保护：必需 PR + `static-gate`；仓库已开启合并后自动删除源分支。
