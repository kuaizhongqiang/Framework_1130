# 笔记：Plastic CLI 输出形态与解析坑

读者：AI
类型：note
权威：`cm` 命令行为备忘（可核对）
状态：2026-11-30 转移并复核（本工程工作区 `/main`，建立时 head `cs:1`）
依赖：`../skills/04-plastic-workspace.md`、`./powershell-encoding.md`

## 1 输出是中文

| 显示 | 含义 |
|---|---|
| `私有` | **未纳管**（不是报错） |
| `已添加` | 已 `cm add`，待提交 |
| `已更改` | 已修改，未提交 |
| `LD`（machinereadable） | 本地已删除 |

看到大量 `私有` 先查 `ignore.conf`，不要急着 `cm add`。

## 2 没有 `--format`

- `cm status` 不支持 `--format`，照抄 svn 习惯会报 `line 1:19 no viable alternative at input`。
- 要程序化处理：`cm status --all --machinereadable` 或 `cm status --all --xml --encoding=utf-8`。
- `cm find branch` **支持** `--format`，例如 `--format="{name} cs:{changeset}"`。
- 查询里不能写 `where repository='...'`（语法不支持），在工作区内直接 `cm find branch` 即隐含当前仓库。

## 3 日志

- `cm log` **没有** `--last`；用 `cm log cs:N` 或 `cm log --from=cs:A cs:B`。
- 结构化：`cm log cs:N --xml=<输出文件> --encoding=utf-8`，注释在 `<Comment>` 元素里；空注释时可能没有该元素，要容错。
- 若说明是空注释，XML 里可能拿不到 `<Comment>` —— 视为空串而不是失败。

## 4 分支

- 当前分支：读 `.plastic/plastic.selector` 第 3 行 `br "/xxx"`。
- `cm branch create br:/bare` **省略 `--changeset=cs:N` 会建出空分支**（无父、无内容）。这是最常犯的错。
- `cm switch br:/xxx` 后必须重启 Unity（本工程尚未建分支形态，先不要照搬）。

## 4.1 批量提交混入「删除项」时必须加 `--all`

- 实测：同一批 `cm ci <文件...>` 里只要含**本地已删除**的项，就报 `The item '/Assets/.../X.cs' is not changed in current workspace` —— 删掉的项不在「已更改」集合里，cm 因此判定「没变化」而整批拒绝；`--applychanged` 不解决（它只覆盖「检测到已更改 / 已签出」的项）。
- 正确姿势：`cm ci --all --commentsfile=<UTF-8 文件> "<目录或文件路径>" ...`。
- 路径分隔符：正斜杠与反斜杠在本机都能解析，报错与斜杠无关。
- [WARN] 试错时**不要**改用单文件 `cm ci <文件>`：不带 `--commentsfile` 会**真的建出一个无注释变更集**（Plastic 没有 amend，事后补不了注释）。

## 5 状态量级

- `cm status --all` 会把未挡住的大目录全列。
- 行数异常先查忽略链：目录名是否撞 `Build` / `build` / `Builds` / `builds`（**任意深度、无前导斜杠**，会被静默排除）。

## 5.1 忽略有两处，第二处会让三个命令互相矛盾

- 工作区根 `ignore.conf`（进库）＋ **`%LOCALAPPDATA%\plastic4\ignore.conf`（整机，不进库）**。
- 被机器级规则挡掉的项表现为：

  | 命令 | 表现 |
  |---|---|
  | `cm add -R <目录>` | 逐个打印「**已排除**」 |
  | `cm status` / `cm status --all` | **完全不显示**（看起来工作区是干净的） |
  | `cm ls -R <目录>` | 仍显示「**私有**」 |

  三个结论互相打架。**「已排除」≠「已添加」**，只有 `cm status` 为空 + `cm ls` 带变更集标记，才算真进库。

## 5.2 回读提交内容

- 验证是否真进库：`cm log cs:N --xml=<文件> --encoding=utf-8`。
- 条目结构：`<Item>` → 路径在 **`<DstCmPath>`**（**不是** `<Path>`，按 `<Path>` 检索会 0 命中）。
- 数 `<DstCmPath>` = 该变更集的文件数；数 `\.meta</DstCmPath>` = 其中的 `.meta` 数，可用来核对 `.cs` ↔ `.meta` 是否配对。

## 6 其它

- `cm undo <路径>` **不可恢复**，且不区分「我改的」和「别人改的」。
- `cm merge --forced` / `--override` 禁止使用。
- CLI 路径：`C:\Program Files\PlasticSCM5\client\cm.exe`。
