# 技能 01 — 仓库通道与提交

读者：要做提交的 agent
类型：技能（SOP 执行版）
权威：纪律在 `../AGENTS.md` §4；本文件只写「按什么顺序、怎么验」
状态：2026-11-30 建立（当前 Plastic 单通道）
依赖：`cm` CLI、`ignore.conf`、`../AGENTS.md` §4

## 1 什么时候用

任何一次**逻辑变更**（改代码、改配置、改文档）。本工程当前只有 Plastic 一个通道，本机没有 git / svn 工作副本。

## 2 通道与顺序

| 通道 | 管什么 | 编号 | 现状 |
|---|---|---|---|
| Plastic | 整个工程：`Assets/` `Packages/` `ProjectSettings/` `ignore.conf` `AGENTS.md` `CLAUDE.md` `.agents/` | `cs:N` | 唯一通道（`/main`） |

顺序（不许跳）：

```text
cm co <已纳管文件>（改之前）
  → cm add <显式路径>（新增文件/目录）
  → cm checkin --commentsfile=<UTF-8 无 BOM 文件>
  → cm log cs:N --xml --encoding=utf-8（回读）
```

## 3 判据

- `cm status --all --xml` 中无 `Type=PR`（没有漏纳管的私有项）。
- 提交说明必须写清本次内容；中文只走 UTF-8 文件，不用 `-m`。
- 回读 `cm log cs:N --xml`：`DstCmPath` 条目数 = 新增文件数 + 新增目录数；`.meta` 命中数与 `.cs` / 资产配对。
- `cm status` 干净**且** `cm log` 能搜到对应文件，才算提交成功；「已排除」不等于「已添加」。

## 4 未来接多通道

GitHub 远程仓库 `kuaizhongqiang/Framework_1130`（private）已建立，但本机尚未 `git init`。启用文本通道前：先更新 `../AGENTS.md` §4 与本文件，明确白名单（Unity 资产留 Plastic；`AGENTS.md` `CLAUDE.md` `.agents/` `.github/` 与文档走 GitHub），并把 `.git` `.gitignore` `.gitattributes` 加入 Plastic `ignore.conf`。不要先提交再补规则，也不要三处文件树强求逐字一致。

## 5 不许做

- `cm add .` / `cm co .` / `cm undo`（未备份且未证明等价）
- 用 `-m "中文"` / `-c "中文"` 直传提交说明
- 把 `Library/` `Temp/` `Logs/` `UserSettings/` `obj/` `*.csproj` `*.sln` `.plastic/` 纳入提交
- 只提 Plastic 就宣称完成：回读步骤不可省
