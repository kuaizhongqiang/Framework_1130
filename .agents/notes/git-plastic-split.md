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
| GitHub | `AGENTS.md` `CLAUDE.md` `.agents/` `.github/` |

## 2 git 白名单（根 `.gitignore`）

```text
/*
!/.gitignore
!/.gitattributes
!/AGENTS.md
!/CLAUDE.md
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
/.agents
/.github
```

判据：`cm status --private` 不出现上述路径；`cm status --all --xml` 的 `PR` 只应剩待纳管的 Assets 项（当前为 0）。

## 4 双根事实

- 项目根同时是 Plastic 工作区根与 git 仓库根；两个元数据目录互不纳管。
- 修改 `ignore.conf` / `.gitignore` 后立即重跑 `cm status --all` 与 `git status --short` 复核。
- 可见性以 `gh repo view kuaizhongqiang/Framework_1130 --json visibility` 为准，不以对话记忆为准。
