# assistant/ — 运行时 AI 助手服务

读者：AI / 维护者
类型：事实（本目录命令与落点）
权威：契约在 `Assets/Framework/Docs/design/assistant.md` 与 `contracts/assistant.json`；本文件只写怎么跑
状态：2026-12-08 P0 骨架（health 可用，其余端点 501）
依赖：`../../contracts/assistant.json`、`Assets/Framework/Docs/design/assistant.md`

## 命令

```powershell
node assistant/scripts/gen.mjs            # 契约 -> 生成物（不改手写代码）
node assistant/scripts/gen.mjs --check    # 只校验生成物是否最新
node .github/scripts/check-assistant.mjs  # 四方门禁（契约 / 生成物 / 注册表 / 路由）
node assistant/dev.mjs --port 8787        # 开发态服务（生产不用这个端口）
node --test                               # P1 起有测试
```

## 目录

| 路径 | 职责 |
|---|---|
| `src/contract.mjs` | 读 `contracts/assistant.json`，统一路径与形状校验 |
| `scripts/gen.mjs` | 单向生成 `src/schema/assistant.gen.mjs` 与 `web/src/assistant/types.gen.ts` |
| `src/config.mjs` | 配置加载（仓库外 `%LOCALAPPDATA%\Framework1130\assistant\config.json`）+ 禁用资产根校验 |
| `src/server.mjs` | 路由表 + `/v1/health`；其余端点 P1 起实现 |
| `src/tools/registry.mjs` | 工具注册表（唯一可调用入口） |
| `dev.mjs` | 开发态 8787 |

## 不入库

`assistant/node_modules/`、`assistant/dist/`、会话与 `config.json`（都在仓库外）、`assistant/knowledge/build/`。
