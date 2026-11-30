# 技能 03 — 用 MCP 改 Unity（单实例）

读者：要在编辑器里动手的 agent
类型：技能（排队纪律 + 常用调用 + 判据）
权威：纪律在 `../../AGENTS.md` §3 第 10/11 条与 §5；本文件是执行细节
状态：2026-11-30 建立（平台为团结 `2022.3.62t16`，MCP 为 `com.coplaydev.unity-mcp`）
依赖：MCP for Unity、MCP 资源 `mcpforunity://instances`

## 1 什么时候用

改场景/预制体/资产、加包、切平台、查编译错误。**纯读操作也要排队**（MCP 是独占资源）。

## 2 排队纪律

- 同一时刻只有一个 agent 动 MCP；先 `mcpforunity://instances` 确认在连的是本工程实例。
- 同一工程只开一个编辑器（`Library` 会锁；开第二个会互相破坏）。
- 长任务（切平台、IL2CPP 出包）用异步 job：发起后**轮询 status**，不要并发再发别的写调用。
- **禁止终止 `Tuanjie.exe` 进程**；MCP 不可用就停下来告诉负责人。

## 3 常用调用

| 目的 | 调用 | 说明 |
|---|---|---|
| 让脚本进编辑器 | `refresh_unity`（`mode=force`, `compile=request`, `wait_for_ready=true`） | 会经历域重载，可能「disconnect/retry」，属正常 |
| 查编译错误 | `read_console`（`types=["error","warning"]`） | 改脚本后**必查**；只看 `error` 会漏 warning 里的坑 |
| 跑一段编辑器代码 | `execute_code`（方法体，`return` 取值） | 一次性读写配置最省事；CodeDom 只支持 C# 6，别用新语法 |
| 跑菜单 | `execute_menu_item` | 菜单里若有 `DisplayDialog` 会阻塞主线程，自动化前先确认 |
| 改场景 / 对象 | `manage_scene` / `manage_gameobject` | 优先于手编 YAML |
| 装包 | `manage_packages`（`action=add_package`） | 异步 job；装完查 `manifest.json` 与 `packages-lock.json` |

## 4 判据

- 改完脚本：`read_console` 无 `error`，且目标类型能被 `execute_code` 引用到（编译真的过了，不是缓存）。
- 改完 ProjectSettings：用 `execute_code` **回读**该字段，别信「设置成功」的回显。
- 修改场景/预制体后：在编辑器里确认目标对象与引用存在，再提交；GUID 不手改。
- 当前工程尚未配置 WebGL 出包流程，不要照搬参考工程的 `BuildTools/` 产物判据。

## 5 不许做

- 编辑器开着时跑命令行 `dotnet build` / `Tuanjie.exe -batchmode`（会刷新 obj，导致 Live Coding 判「无改动」）
- 用 `execute_code` 改 `Library/`、`Temp/`、`.meta`
- 并发发多个写调用（MCP 单实例，队列会乱）
- 在自动化里点会弹 `EditorUtility.DisplayDialog` 的菜单（会卡住主线程）
