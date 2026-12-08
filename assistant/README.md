# assistant/ — 运行时 AI 助手服务

读者：AI / 维护者
类型：事实（本目录命令与落点）
权威：契约在 `Assets/Framework/Docs/design/assistant.md` 与 `contracts/assistant.json`；本文件只写怎么跑
状态：2026-12-08 P2 完成（真实 OpenAI 兼容适配器；工具执行仍为占位）
依赖：`../../contracts/assistant.json`、`Assets/Framework/Docs/design/assistant.md`

## 命令

```powershell
node assistant/scripts/gen.mjs            # 契约 -> 生成物（不改手写代码）
node assistant/scripts/gen.mjs --check    # 只校验生成物是否最新
node .github/scripts/check-assistant.mjs  # 四方门禁（契约 / 生成物 / 注册表 / 路由）
node assistant/dev.mjs --port 8787        # 开发态服务（生产不用这个端口）
cd assistant; node --test                 # 27 例：SSE / 会话 / 对话 / 取消 / 适配器 / provider 端到端
```

## 已实现端点（P1）

| 端点 | 状态 |
|---|---|
| `GET /v1/health` | 可用（含 tools/sessions/activeTurns/stage） |
| `POST /v1/session` | 可用（回 `sessionId`） |
| `GET /v1/session/:id` | 可用（`?before=&limit=` 分页，`hasMore`） |
| `GET /v1/session/:id/usage` | 可用（in/out/cacheHit/cacheMiss/estimated） |
| `DELETE /v1/session/:id` | 可用 |
| `POST /v1/chat` | 可用（SSE：turn.start / delta / usage / message.done；取消会补 error + cancelled） |
| `POST /v1/chat/cancel` | 可用（回 `{turnId, aborted}`） |
| `POST /v1/chat/tool-result` | 501（P3） |
| `/v1/knowledge/*` | 501（P5） |

## 模型适配（P2）

`src/model/resolve.mjs` 把配置解析成适配器，任何一步失败都返回**具体错误码**，不静默换 provider：

| 情况 | 码 |
|---|---|
| 缺 `activeProvider` / `defaultModel` / `baseURL` / 密钥 | `assistant.no_provider` |
| `protocol` 不在已实现枚举（当前只有 `openai-completions`） | `assistant.protocol_unsupported` |
| 端点 401 / 403 | `assistant.auth_failed` |
| 端点 429 | `assistant.rate_limited`（message 带 `retryAfterMs`） |
| 端点 5xx / 不可达 / SSE 畸形 / 工具参数不可解析 | `assistant.upstream_error` |

`node dev.mjs` 传 `devFake: true`：**只在没有可用 provider 时**用回显假模型，health 的 `modelSource` 如实写 `fake`；配了 provider 就切真适配器（`provider`）。

配置样例（仓库外 `%LOCALAPPDATA%\Framework1130\assistant\config.json`）：

```json
{
  "activeProvider": "company-gw",
  "defaultModel": "deepseek-v4-flash",
  "providers": {
    "company-gw": {
      "protocol": "openai-completions",
      "baseURL": "https://gateway.example/v1",
      "apiKeyEnv": "ASSISTANT_API_KEY",
      "models": [{ "id": "deepseek-v4-flash", "contextWindow": 131072, "maxOutput": 8192, "input": ["text", "image"] }]
    }
  },
  "limits": { "maxSteps": 8, "toolTimeoutMs": 10000, "turnTimeoutMs": 90000, "maxOutputTokens": 2048, "maxTurns": 40 }
}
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
