# 笔记：PowerShell 5.1 编码与语法坑

读者：AI
类型：note
权威：本机 PowerShell 行为备忘（可核对）
状态：2026-11-30 转移并复核
依赖：`../skills/02-encoding-safety.md`

本机 `pwsh` 实为 **Windows PowerShell 5.1**，代码页 **ACP=936（GBK）**。以下每条都踩过。

## 1 `.ps1` 脚本

- **无 BOM 的 UTF-8 脚本会被按 ANSI 解码**。脚本里只要有中文注释或中文字符串，就会出现引号配对失败 / 语法错误。
- 因此脚本**一律只用 ASCII**（英文注释、英文输出）。中文说明写在 `.md` 里。
- 若要写中文脚本，必须存成 **UTF-8 with BOM**，且每次编辑后重新确认 BOM 还在。
- 判据：`[System.IO.File]::ReadAllBytes($p)[0..2] -join ','` 应为 `239,187,191`。

## 2 控制台回显不可信

- ACP=936 下，正确的中文可能显示成乱码，乱码也可能显示成问号 —— **两个方向都错**。
- 校验提交说明必须**回读原始字节**：`cm log cs:N --xml=<f> --encoding=utf-8` 写出文件后按 UTF-8 读。
- 不要靠中文输出匹配判断成功，优先用退出码与结构化输出。

## 3 `-f` 格式串

- `-f` 里的 JSON / 花括号会被当占位符（`{0}`、`{1}`）。含花括号的字符串用拼接，不要用 `-f`。

## 4 内联 `python -c` / `curl`

- 嵌套引号在 PowerShell 下几乎必失败 → 写成 `.py` / `.ps1` 文件再跑。
- `curl` 是 `Invoke-WebRequest` 的别名 → 要用真 curl 写 `curl.exe`。
- 发中文 HTTP body 用 `Invoke-RestMethod` 会编码损坏 → 改用 Python `requests`。

## 5 路径与命令

- `cd /d` 是 cmd 语法，PowerShell 会报 `Set-Location 找不到位置形式参数`。用 `Set-Location` 或 `Push-Location`。
- `git` 一律加 `--no-pager`（若将来接 git），否则分页器卡住会话。
- `cm status` **没有** `--format`；要结构化输出用 `--xml`（配 `--encoding=utf-8`）。

## 6 读文件

- `Get-Content` 不带 `-Encoding` 会按 ANSI 解码；直接改文件会写坏 GBK/UTF-8 内容。
- 读 → 改 → 写时：`[System.IO.File]::ReadAllText($p, [Text.Encoding]::UTF8)` / `WriteAllText`，或显式 `-Encoding utf8`。
- 不要用 shell 拼字符串做 JSON 往返（会引入乱码与键序变化）。

## 7 退出码

- `$LASTEXITCODE` 只在直接调用外部命令后有效；经过管道或 `Out-String` 后要立刻取值。
- 脚本里判断失败优先用退出码，不要靠中文输出匹配（回显不可信）。
