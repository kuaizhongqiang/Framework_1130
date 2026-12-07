# .agents — agent 技能与工具笔记

读者：AI（人也可看）
类型：索引
权威：只在「场景 → 读哪份」这一层；纪律在 `../AGENTS.md`，本目录不复述
状态：2026-11-30 建立；由 `MCV_Module_1102` / `RehabilitationProject_TK_2027` 的 `.agents` 收窄转移
依赖：`../AGENTS.md`

## 1 这个目录是什么

`AGENTS.md` 是唯一纪律手册（纪律 + 文档地图）。本目录放**手册之外的执行件**：按场景收窄的操作说明与可核对的事实笔记，避免每个会话从头推一遍规则。

| 目录 | 装什么 | 判据 |
|---|---|---|
| `skills/` | 场景技能：什么时候用、怎么做、怎么判、报错怎么修、不许做什么 | 有明确的「场景 → 步骤 → 判据」 |
| `notes/` | 短、准、可核对的事实备忘 | 一行一条，带命令或路径作证据；不确定标「未实测」 |

技能只写执行细节；字段表、模块契约、需求事实一律指 `../AGENTS.md` 或代码，不复制。

## 2 技能索引（场景 → 读这份）

| 你要做的事 | 读这份 |
|---|---|
| 提交任何改动、双仓库顺序（GitHub 只走 PR）、回读复核 | `skills/01-repo-channels.md` |
| 写 `.ps1` / 写中文提交说明 / 控制台中文乱码 | `skills/02-encoding-safety.md` |
| 在编辑器里改资产、刷脚本、读编译错误 | `skills/03-unity-mcp.md` |
| `cm status` 说不清、私有项清不掉、改忽略规则 | `skills/04-plastic-workspace.md` |
| 用 CLI 驱动 Unity 运行态、跑场景验收、CLI 连不上 | `skills/05-cli.md` |

**读序 ≤ 3 份**：`AGENTS.md` → 上表对应的一份 → 代码。不要为本目录通读全部技能。

## 3 笔记索引

| 我要… | 读哪个 |
|---|---|
| 写 `.ps1`、跑 PowerShell 一行命令、判断编码 | `notes/powershell-encoding.md` |
| 解析 `cm` 输出、核对提交内容、看「私有/已排除」 | `notes/plastic-cli.md` |
| 确认 GitHub / Plastic 各管什么、白名单与排除规则 | `notes/git-plastic-split.md` |

## 4 边界与写法

- 本目录**不放**业务数据、生成物、Unity 资产。
- 技能文件不超过 60 行：超过说明该拆场景，或内容该进 `../AGENTS.md`。
- 新增技能必须同时在上表加一行（否则等于不存在）。
- 笔记只写可核对的事实，带命令 / 路径；推测与未验证内容标「未实测」。
- 与 `../AGENTS.md` 冲突 → 以 `AGENTS.md` 为准，立即修正本目录并同批提交。
- 本目录归 **GitHub 文本通道**；Plastic `ignore.conf` 已排除 `/.agents` `/.github` `/AGENTS.md` `/CLAUDE.md`，不要把它们加回 Plastic。
