# 技能 04 — Plastic 工作区（cm 命令）

读者：在 Unity 侧做提交的 agent
类型：技能（SOP 执行版）
权威：纪律在 `../../AGENTS.md` §4；仓库事实在 `../../Assets/Framework/Docs/repo.md`；本文件只写 Plastic 独有的坑与判据
状态：2026-11-30 从 `RehabilitationProject_TK_2027/.agents/skills/11-plastic-workspace.md` 收窄转移
依赖：`cm` CLI、`../ignore.conf`、`notes/plastic-cli.md`

## 1 什么时候用

Unity 侧要提交；`cm status` 有说不清的残留；`cm add` 之后仍显示「私有」；要改忽略规则。

## 2 三态（先认状态，再谈动作）

| 状态 | 含义 | 只看这一个命令 |
|---|---|---|
| 私有 | 未纳管，**不会**被 checkin | `cm status --private` |
| 已添加 | 已 add，待提交 | `cm status --all` |
| 已更改 | 已版本化且内容变了（Plastic 的「签出」= `cm co`，不是 git checkout） | `cm status --all` |

提交判据：`cm status --all --xml` 里没有 `Type=PR` 的项。

## 3 五个坑（参考工程实测，本工程沿用）

| # | 现象 | 真相 | 正确做法 |
|---|---|---|---|
| 1 | 按空白切 `cm status` 取路径，全取到空串 | 中文表头 + CJK 等宽对齐，列间空格数不固定 | 只解析 `cm status --all --xml`，取 `Changes.Change[Type='PR'].Path` |
| 2 | `cm status` 说已更改，`cm checkin` 说「工作区没有更改」 | 文件被外部工具改过但内容与基线一致（只 mtime 变了）。**这时 `cm undo` 会把磁盘内容回退到基线** | 先复制备份 → 比哈希 → 确认等价才 `cm undo`；有差异就 `cm co` 再 checkin |
| 3 | checkin 跳过了明明变了的外部改动 | 未签出的文件不进提交 | checkin 前对每个「已更改」项先 `cm co` |
| 4 | `cm add <目录>` 报「已正确添加」，子文件仍私有 | 目录 add 不保证递归到叶子 | XML 取出全部 `PR` 路径逐个 add，循环到 0（§4） |
| 5 | 以为编辑器会自动纳管就够了 | Unity 的 Plastic 集成只 add 部分资产 | 只信 `--xml` 的 `PR=0` |

## 4 清私有项（可直接跑）

```powershell
$x = [xml](& cm status --private --xml | Out-String)
foreach ($c in $x.StatusOutput.Changes.Change) {
    if ($c.Type -eq 'PR' -and $c.Path) { & cm add $c.Path | Out-Null }
}
```

## 5 ignore.conf 口径

- 语法：`#` 注释、`/path` 锚定工作区根、`**/` 任意层、`*.ext`、`^...$` 正则；**大小写敏感**，变体要分别列。
- 本工程 `ignore.conf` 已含 `Build` / `build` / `Builds` / `builds`（任意深度、无前导斜杠）与 `*.csproj` / `*.sln` / `Library` 等模板规则。
- `.agents/` `AGENTS.md` `CLAUDE.md` `.github/` 归 **GitHub 文本通道**，已在 `ignore.conf` 排除；不要把它们加回 Plastic。`Assets/Framework/Docs/` 留在 Plastic。
- 改完立即生效（不用重启编辑器），但要重跑 `cm status --all` 复算计数。

## 6 提交与回读

- `cm checkin --commentsfile=<UTF-8 无 BOM 文件>`；中文写进文件没问题，`cm ci -c "中文"` 才踩引号坑。
- 回读：`cm log cs:N --xml --encoding=utf-8` 看说明与 `DstCmPath` 清单；`cm cat <path>#cs:N` 看内容 —— **它是 UTF-16 输出**，不要拿文本比较，交给 Node 算哈希。
- 新增目录时，目录自身的 `.meta` 在**父路径**下，提交清单要手动带上 `<目录>.meta`。

## 7 不许做

- `cm undo`（除非已备份且哈希证明等价）、`cm add .`、`cm co .`
- checkin 完不回读就当完成
- 绕过 `cm co` 直接改盘：外部改动可能不被 checkin 收录
- 把 `Library/` `Temp/` `Logs/` `UserSettings/` `.plastic/` 纳入提交
