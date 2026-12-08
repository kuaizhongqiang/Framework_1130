# assistant/ — 运行时 AI 助手服务

读者：AI / 维护者
类型：事实（本目录命令与落点）
权威：契约在 `Assets/Framework/Docs/design/assistant.md` 与 `contracts/assistant.json`；本文件只写怎么跑
状态：2026-12-08 P10 完成（提示词 + 同源挂载 + 面板 + 用量；验收场景见 `Docs/acceptance.md` §3）
依赖：`../../contracts/assistant.json`、`Assets/Framework/Docs/design/assistant.md`

## 命令

```powershell
node assistant/scripts/gen.mjs            # 契约 -> 生成物（不改手写代码）
node assistant/scripts/gen.mjs --check    # 只校验生成物是否最新
node .github/scripts/check-assistant.mjs  # 四方门禁（契约 / 生成物 / 注册表 / 路由）
node assistant/dev.mjs --port 8787        # 开发态服务（生产不用这个端口）
cd assistant; node --test                 # 99 例：SSE / 会话 / 对话 / 取消 / 适配器 / provider / 工具 / CLI / 知识 / 上下文缓存 / 用量 / 语音 / 评审回归 / 设置与预算 / 超时宽限 / 默认根与合计
node assistant/scripts/lint-knowledge.mjs # 资产软检查（只警告，永远 exit 0）
```

## 已实现端点

| 端点 | 状态 |
|---|---|
| `GET /v1/health` | 可用（含 tools/toolsVisible/vision/voice/knowledge.builtAt/stage） |
| `POST /v1/settings` | 可用（`{visionEnabled}`；截图权限的唯一真源，返回 `{vision, toolsVisible, cachePolicyVersion}`） |
| `POST /v1/session` | 可用（回 `sessionId`） |
| `GET /v1/session/:id` | 可用（`?before=&limit=` 分页，`hasMore`） |
| `DELETE /v1/session/:id` | 可用 |
| `POST /v1/chat` | 可用（SSE：turn.start / delta / usage / message.done；取消会补 error + cancelled） |
| `POST /v1/chat/cancel` | 可用（回 `{turnId, aborted}`） |
| `POST /v1/chat/tool-result` | 可用（`{turnId, callId, outcome, code?, value?}`；重复/过期回 409） |
| `GET /v1/session/:id/usage` | 可用（该会话 `in/out/cacheHit/cacheMiss/estimated`） |
| `GET /v1/usage` | 可用（跨会话账本 `totals/byModel/byDay` + `quota`） |
| `POST /v1/knowledge/search` | 可用（`{query, root?}`，返回 `hits` / `truncated`） |
| `GET /v1/knowledge/tree` | 可用（根摘要；带 `?root=` 时附文件清单） |
| `POST /v1/voice/speak` | 可用（TTS 代理：文本 → `audio/wav` 流；密钥只在服务端） |

## 语音（DeepSeek TTS，P10.3）

只做 TTS，不做语音识别。用 DeepSeek 官方语音合成，不用浏览器 `speechSynthesis`。

- 上游：`POST https://api.deepseek.com/v1/tools/tts`，`{text, voice_id: stella|tide, format: wav|pcm, filter_markdown}`；响应体是流式音频。
- 本服务代理：`POST /v1/voice/speak` → `audio/wav`；**密钥只在服务端**，页面拿 blob 交给 `<audio>`。
- 开关语义：`voice.enabled` 是服务端能力开关（默认 `true`；关掉则端点 403、面板置灰）；面板「语音」按钮是用户偏好。
- 限制与计费：单次 ≤10,000 计费字符（汉字=2，故中文约 5,000 字）、请求体 ≤64 KiB、不支持语速；3 元/万字符（限时 5 折）。本工程默认每次最多朗读 400 字（`voice.maxChars`），约 800 计费字符。
- 错误映射：400 → `assistant.voice_rejected`（内容风险/空文本）；429 → `assistant.rate_limited`；401/403 → `assistant.auth_failed`；503/504/断流 → `assistant.upstream_error`。
- 实测（真实 key）：1.1s 返回 284 KB RIFF/WAVE；面板开语音后回答触发 `/v1/voice/speak` 200，无错误行。

## 提示词（P10）

- 在 `src/prompt.mjs`：一段固定的 system 消息（8 条硬规则：只承诺存在的能力、资料查不到就说没有、运行态现查、被拒停手、如实转错误码、引用相对路径、截图只在开关打开时、默认中文先结论后依据）。
- 位置固定为请求的**第一条** message；`PROMPT_VERSION` 参与 `cachePolicyVersion`，改提示词等于缓存重建一次。
- 改文案只动这一段，不要往 per-turn 文本里塞规则（否则前缀每轮都变）。

## 真机联调记录（DeepSeek `deepseek-flash`）

真实端点暴露过两个只有线上才会出现的问题，已修并留测试：

1. **函数名不能带点**：DeepSeek 校验 `^[A-Za-z0-9_-]+$`，`ui.navigate` 直接 400。出站统一 `toWireName`（`ui_navigate`），入站 `fromWireName` 映射回契约名；契约与桥词表不变。
2. **thinking 模式必须回传 `reasoning_content`**：带 `tool_calls` 的 assistant 消息若丢了推理内容，第二次请求 400。现在适配器收集、回合落 `reasoning`、`session.history` 回放；**SSE 里不出现推理文本**。

联调证据：两轮问答 `cacheHit` 1536/1723（前缀缓存生效）；`ui.snapshot` 客户端往返、`kb.list → kb.search → kb.read` 服务端链路在真实模型下跑通，回答引用 `_example.md:22` 这类相对路径+行号。

## 环境变量（.env）

```powershell
Copy-Item .env.example .env      # 然后只填 ASSISTANT_API_KEY
node assistant/dev.mjs           # 看 [OK] provider=... model=... 就知道有没有读到
```

- `.env` **不入库**（GitHub 白名单排除、Plastic `ignore.conf` 排除）；`.env.example` 入库，只放变量名。
- 没有 `config.json` 时，由 env 生成 provider：`ASSISTANT_PROVIDER` / `ASSISTANT_PROTOCOL` / `ASSISTANT_BASE_URL` / `ASSISTANT_MODEL`；默认 `deepseek` + `https://api.deepseek.com/v1` + `deepseek-flash`（若控制台没这个模型名，改成 `deepseek-chat`）。
- 密钥只以**变量名**（`apiKeyEnv`）进配置，密钥值本身不写进 config、日志或 SSE；`/v1/health` 的 `modelDetail` 只会说「缺哪个变量」。
- `loadEnvFile()` 只填**未设置**的变量：进程环境（CI / 壳启动器）优先；`ASSISTANT_ENV_FILE` 可指定别的文件。

## 挂载（P10）

| 形态 | 怎么做 |
|---|---|
| 开发 | `node assistant/dev.mjs --port 8787`；Vite `proxy` 已把 `/api/assistant` 转过来 |
| 打包壳 | `desktop/server.mjs` 的 `api` 钩子委派 `/api/assistant`；handler 来自 `resources/assistant/src`（`extraResources`） |
| 未挂载 | 该前缀回 503，绝不回退成 `index.html` |

`createAssistantHandler()` 是纯 `(req,res)`，不自建端口；`createAssistantServer()` 只是给它套一个 `node:http` 监听（开发与测试用）。

## 用量与额度（P7）

- 两处落盘：会话内逐条 `usage` 事件（JSONL，`/v1/session/:id/usage` 汇总）；跨会话 `usage.json`（`totals` / `byModel` / `byDay`，`/v1/usage`）。账本全局累计，删会话不回退。
- `usage` 事件**每个模型请求一条**（多步回合会有多条），`message.done.usage` 是本回合合计。
- `credit` 为整数 micro-credit：`round((in/1000*inRate + out/1000*outRate) * multiplier * 1e6)`；`pricing` 全 0 → 0（计量关闭、接口保留）。
- `quota.mode = none`（默认）或 `limitCredit = 0` → **永不拦截**；只有 `session|daily` 且 `limitCredit > 0` 才在开轮前检查并在耗尽时回 429 `assistant.quota_exceeded`。
- 配置写错不阻止启动：`validateMetering` 的警告出现在 `/v1/health` 的 `configWarnings`。

## 上下文与缓存（P6）

- 请求体由 `src/request.mjs` 的 `serializeChatRequest` 生成：固定键序、工具按契约顺序、**不含时间戳与随机 id**。判据是同一前缀两次序列化**逐字节相同**。
- 每轮先追加 `context` 事件（`[context] view=<id> bridge=<on|off>`，只含页面身份与桥可用性），再追加 `user`；`session.history` 把它回放成 user 消息，因此上一轮请求是新请求的完整前缀。
- 运行态（`phase`/`stepId`/实例）**不注入**，仍由 agent 调 `state.read` / `cli.state`。
- `/v1/health` 的 `cachePolicyVersion` 是「模型可见工具集 + 上下文格式」的 sha256 前 12 位；门控或工具表变化才变。
- `usage` 事件与 `usage.json` 记录 `cacheHit` / `cacheMiss`（来自 `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens`），provider 缺 usage 时按字符估算并标 `estimated`。

## 知识资产（P5）

- 根来自 `config.knowledge.roots[]`：相对路径先按配置文件目录解析，再回退仓库根；`id` 可多根。
- 禁目录只查**末尾两段**（`docs` / `contracts` / `assets` / `.plastic` / `library` / `temp` / `logs`），避免把临时目录误判；根内遍历与读取都不跟随逃逸链接。
- 三个工具：`kb.list`（≤200 项）、`kb.search`（空格分词 AND、文件名命中权重 5、top3、每文件 1 条、总片段 ≤`maxSnippetBytes`）、`kb.read`（无 `root` 参数，按根顺序探测；≤`maxReadBytes`）。
- 只读、只 UTF-8、只 `include` 里的扩展名；越界/大文件/二进制/非 UTF-8 一律 `assistant.kb_denied`，路径不存在 `assistant.kb_miss`。
- 返回与事件里只有相对路径；绝对路径不出现在任何响应里（单测断言）。
- 编辑者侧：`knowledge/README.md`（写法建议）+ `knowledge/_example.md`（样例）+ 软检查脚本。

## 工具往返（P3）

- 模型可见工具 = 契约里的 16 个，减去 `vision.enabled` 关闭时的 `ui.screenshot`（health 的 `toolsVisible` 会显示 15/16）。
- `exec: client`：服务端发 `tool.call` 后**挂起**该回合，等页面 `POST /v1/chat/tool-result`；超时预算取「工具声明 `timeoutMs`」与「`limits.toolTimeoutMs` 上限」的较小值，超时回 `timeout` 并让模型继续解释。
- `exec: server`：`cli.*` 走 CLI 通道、`kb.*` 走知识模块；两处都不可用时的失败码见各自小节（`not_ready` / `kb_miss`），不再有占位 `exception`。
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
