# assistant/ — 运行时 AI 助手服务

读者：AI / 维护者
类型：事实（本目录命令与落点）
权威：契约在 `Assets/Framework/Docs/design/assistant.md` 与 `contracts/assistant.json`；本文件只写怎么跑
状态：2026-12-08 P4 完成（CLI 通道接入：state/log/command；知识工具仍为占位）
依赖：`../../contracts/assistant.json`、`Assets/Framework/Docs/design/assistant.md`

## 命令

```powershell
node assistant/scripts/gen.mjs            # 契约 -> 生成物（不改手写代码）
node assistant/scripts/gen.mjs --check    # 只校验生成物是否最新
node .github/scripts/check-assistant.mjs  # 四方门禁（契约 / 生成物 / 注册表 / 路由）
node assistant/dev.mjs --port 8787        # 开发态服务（生产不用这个端口）
cd assistant; node --test                 # 40 例：SSE / 会话 / 对话 / 取消 / 适配器 / provider / 工具往返 / CLI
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
| `POST /v1/chat/tool-result` | 可用（`{turnId, callId, outcome, code?, value?}`；重复/过期回 409） |
| `/v1/knowledge/*` | 501（P5） |

## 工具往返（P3）

- 模型可见工具 = 契约里的 16 个，减去 `vision.enabled` 关闭时的 `ui.screenshot`（health 的 `toolsVisible` 会显示 15/16）。
- `exec: client`：服务端发 `tool.call` 后**挂起**该回合，等页面 `POST /v1/chat/tool-result`；超时预算取「工具声明 `timeoutMs`」与「`limits.toolTimeoutMs` 上限」的较小值，超时回 `timeout` 并让模型继续解释。
- `exec: server`：P3 阶段一律回 `exception`（`server tool not implemented yet`），P4/P5 接 CLI 与知识后替换。
- 工具链按 OpenAI 形状原样回放：`assistant(tool_calls)` 紧跟 `tool` 消息（`tool_call_id` 对应），不合并、不摘要——这是 KV cache 前缀稳定的前提。
- `ask` 的「允许一次 / 本会话允许 / 拒绝」由页面判定，服务端只收 `outcome`（`ok` / `denied` / `cancelled` / `error`）。服务端工具若为 `ask`（如 `cli.command`），也是**页面先批准、服务端再执行**。

## CLI 工具（P4）

- 发现：`%LOCALAPPDATA%\Framework1130\cli\port.json`（`FRAMEWORK_CLI_STATE_DIR` 可覆盖），带 `X-Cli-Token`。
- `cli.health` / `cli.state`：`GET /health`、`GET /v1/state`（不经命令队列）。
- `cli.log` / `cli.command`：`POST /v1/command` 后按 id 轮询 `GET /v1/results?since=`，**从不读命令队列的拉取端点**（门禁扫描固化）。
- `cli.command` 只允许 `step.next` / `step.jump` / `process.jump` / `task.start`；其他 type 在执行前回 `assistant.tool_not_permitted`。
- 无 `port.json` 或 `/health` 不通 → `not_ready`；「CLI 连的是本机 Unity 实例」的口径写进工具描述。
- 回合级写锁：同一轮里第一次运行态写入（桥的 `step.*` / `process.jump` / `task.start` 或 `cli.command`）锁定通道，换通道写 → `permission_denied`，不执行。
- health 的 `cli` 字段按 5s 缓存探测（`ok` / `down` / `unknown`），不会每次请求都打 CLI。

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
