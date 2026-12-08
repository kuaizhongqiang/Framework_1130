# 运行时 AI 助手（服务端 / 页面 / 契约）

读者：AI / 负责人
类型：契约（运行时 AI 助手唯一人类可读真源）
权威：端点、SSE 事件、工具与权限、知识资产、上下文不变量、用量口径、分期判据都在本文；机器可读词表统一在 `../../../contracts/assistant.json`，两者由 `assistant` 四方门禁比对
状态：2026-12-08 建立（P0 契约稿；代码按 §11 分期，P0 只落文档/契约/门禁/骨架）
依赖：`../DECISION.md` `D-20261208-03`、`cli.md`、`bridge.md`、`../../../contracts/bridge.json`、`../../../contracts/assistant.json`、`../../../../docs/2026-12-08-assistant-plan.md`（评审稿 v5）、DeepSeek《上下文硬盘缓存》

## 1 范围与定位

- **定位**：web 侧运行时功能，与桥（页面 ↔ Unity）、CLI（Agent/CI ↔ 运行态）、MCP（AI ↔ 编辑器）并列但**不新增传输通道**。助手把「已存在的契约」与「编辑者写的资产」翻译成自然语言，并把自然语言翻译成「已存在的动作」。
- **做**：对话（SSE 流式）、工具调用（服务端 + 页面）、知识检索（文件级）、读 UI（控件树/截图）、语音回答（TTS）、用量记账。
- **不做**：Unity 代码改动、桥词表新增、语音识别、向量检索、token 预算与压缩、远程访问与多租户、提示词在线编辑。
- **能力边界**：助手能做的事 = `bridge.json` 已有 command + 本文 §5 工具表；表外一概回答没有。

## 2 部署与端口

| 形态 | 页面 | 助手宿主 | 同源 |
|---|---|---|---|
| 开发 | Vite `5183` | `node assistant/dev.mjs`（`8787`，仅开发） | Vite `server.proxy['/api/assistant']` → 8787 |
| 静态浏览器 | `desktop/server.mjs` `7731` | 同端口挂载 | `/api/assistant/*` |
| Electron 壳 | `7731` | 主进程内创建 | 同上 |
| WebGL 纯页面 | — | 同上 | 同上 |

- **生产零新增端口**：一律同源挂 `7731`；`8787` 只允许出现在开发配置与开发文档。
- **挂载方式（P10）**：服务端导出 `createAssistantHandler()`（纯 `(req,res)`，不监听端口）；`desktop/server.mjs` 的静态服务新增 `api` 钩子，命中 `/api/assistant` 时直接委派（不做 SPA 回退，未挂载时回 503）。打包通过 electron-builder `extraResources` 带上 `assistant/src`，运行时优先读 `resources/assistant/src`，开发态读仓库副本。开发态由 `vite.config.ts` 的 `proxy` 转发到 `127.0.0.1:8787`。
- 鉴权：只接受 `Origin` 为 `127.0.0.1` / `localhost` 的请求；无 token、无远程。
- 配置与会话落仓库外：`%LOCALAPPDATA%\Framework1130\assistant\{config.json, sessions\, usage.json}`。

## 3 端点

服务内实现在 `/v1/*`，对外挂 `/api/assistant/v1/*`。

| 方法 | 路径 | 作用 | 备注 |
|---|---|---|---|
| GET | `/v1/health` | 就绪与摘要 | `{ok, provider, model, knowledge:{roots:[{id,fileCount}],builtAt}, tools:n, cli, vision:{enabled,supported}, voice:{supported}}` |
| POST | `/v1/settings` | 运行期设置 | 目前只有 `{visionEnabled:boolean}`；返回 `{vision, toolsVisible, cachePolicyVersion}`，是截图权限的唯一真源 |
| POST | `/v1/session` | 新建会话 | 回 `{sessionId, createdAt}` |
| GET | `/v1/session/:id` | 读历史 | 分页 `?before=<seq>&limit=<n>` |
| GET | `/v1/session/:id/usage` | 该会话累计用量 | 含 `cacheHit` / `cacheMiss` |
| GET | `/v1/usage` | 跨会话账本 | `{totals, byModel, byDay, quota}`；本机调试与面板用量条 |
| DELETE | `/v1/session/:id` | 删会话 | 只删会话文件；账本是全局累计，不回退 |
| POST | `/v1/chat` | 一轮对话 | `text/event-stream` |
| POST | `/v1/chat/tool-result` | 客户端工具回填 | `{turnId, callId, outcome, code?, value?}`，幂等 |
| POST | `/v1/chat/cancel` | 取消一轮 | `{turnId}` |
| POST | `/v1/knowledge/search` | 检索 | 调试与外部复用 |
| GET | `/v1/knowledge/tree` | 资产树 | 仅本机，相对路径 |

### 3.1 配置、密钥与环境变量

- 配置文件在仓库外：`%LOCALAPPDATA%\Framework1130\assistant\config.json`（`ASSISTANT_CONFIG` 可改）；会话与 `usage.json` 落在同目录。
- 没有 `config.json`（或其中没有 `activeProvider`）时由环境变量生成 provider：`ASSISTANT_PROVIDER` / `ASSISTANT_PROTOCOL` / `ASSISTANT_BASE_URL` / `ASSISTANT_MODEL`；默认 `deepseek` + `https://api.deepseek.com/v1` + `deepseek-flash`。**文件优先，env 只补空**。
- `.env` 由 `assistant/src/env.mjs` 在入口（`dev.mjs` / `desktop/assistant-mount.mjs`）加载，只填未设置的变量（进程环境优先）；`ASSISTANT_ENV_FILE` 可指向别的文件。
- 密钥只以**变量名**（`apiKeyEnv`）出现在配置里；`.env` 不入库（GitHub 白名单排除 + Plastic `ignore.conf` 排除），`.env.example` 入库且只放变量名。
- `/v1/health` 只回 `provider` / `model` / `modelSource` / `modelDetail`（例如「缺哪个变量」），永不回密钥。

## 4 SSE 事件与错误码

### 4.1 事件

| 事件 | 载荷 | 说明 |
|---|---|---|
| `turn.start` | `{turnId, sessionId, model}` | 关联用 |
| `message.delta` | `{text}` | 文本增量 |
| `tool.call` | `{callId, name, args, exec, policy, present?}` | `present` 为 UI 卡片意图 |
| `tool.result` | `{callId, outcome, code, value?, presentation?}` | `outcome` = `ok` / `denied` / `cancelled` / `error` |
| `usage` | `{in, out, cacheHit, cacheMiss, model, estimated?}` | 每次模型请求后 |
| `image.taken` | `{callId, mimeType, bytes, width, height}` | 不回 base64 |
| `message.done` | `{finishReason, usage, sources:[{root,path,line}]}` | `sources` 只含相对路径 |
| `error` | `{code, message}` | 见 §4.2 |
| `keepalive` | `{}` | 默认 15s |

`finishReason`：`stop` / `length` / `tool-error` / `cancelled` / `error`。
帧格式固定 `event: <name>\ndata: <json>\n\n`；客户端只按事件名分派。

### 4.2 错误码

- **跨面无表情**（与 `bridge.json` 同口径）：`ok` / `not_ready` / `timeout` / `permission_denied` / `bad_param` / `unknown_command` / `exception`。
- **助手自有**：`assistant.no_provider` / `auth_failed` / `rate_limited` / `upstream_error` / `protocol_unsupported` / `context_overflow` / `cancelled` / `tool_unknown` / `tool_not_permitted` / `kb_miss` / `kb_denied` / `image_unsupported` / `image_unavailable` / `image_too_large` / `voice_unsupported` / `quota_exceeded`（预留）。
- `message` 一律 ASCII 英文短句；中文映射在页面侧。

## 5 工具与权限

### 5.1 工具表（全集固定，不按页裁剪）

| 工具 | 分类 | exec | policy | permission |
|---|---|---|---|---|
| `kb.list` / `kb.search` / `kb.read` | 知识 | server | auto | read |
| `ui.list_views` | 界面 | client | auto | read |
| `ui.navigate` | 界面 | client | auto | control |
| `ui.snapshot` | 界面 | client | auto | read |
| `ui.screenshot` | 界面 | client | toggle（`vision.enabled`） | control |
| `state.read` | 运行态 | client | auto | read |
| `step.next` / `step.jump` / `process.jump` | 运行态 | client | ask | control |
| `task.start` | 运行态 | client | ask | control |
| `cli.health` / `cli.state` / `cli.log` | CLI | server | auto | read |
| `cli.command` | CLI | server | ask | control |

- **模型可见参数与描述只在契约里**：`tools[].description` 与 `tools[].parameters`（JSON Schema）由 `gen.mjs` 生成到 `MODEL_TOOLS`，本文不复述 schema；新增/改参数走 §12 扩展流程。
- **模型侧名字必须下划线**：provider 校验 `^[A-Za-z0-9_-]+$`（DeepSeek 遇到点号直接 400），所以出站把 `ui.navigate` 写成 `ui_navigate`，入站再映射回契约名；**契约与桥词表仍用点号**，改名只发生在序列化边界（`toWireName` / `fromWireName`）。
- **永不注册**：`interact.drop`、`quiz.submit`、任何 destructive（代玩家操作会破坏教学判定）。
- **为什么全集固定**：工具定义在请求序列化里位于 messages 之前，按页裁剪会让每次换页都从第一个变化的 schema token 起失去缓存（§6）。
- **唯一例外**：`vision.enabled` 为配置级开关，变更时 `cachePolicyVersion` 自增，接受一次性重建。
- `cli.command` 只接受白名单 type：`step.next` / `step.jump` / `process.jump` / `task.start`；其他回 `assistant.tool_not_permitted`。

### 5.2 权限（auto / ask + 三态）

- `auto`：直通，仍写事件（可回放审计）。
- `ask`：页面弹确认，三态 **允许一次 / 本页面实例允许 / 拒绝**；拒绝回 `permission_denied`，模型不得重试同一动作。
- 「本页面实例允许」作用域 = **工具名 + 当前 web 实例**（一个标签页里的面板生命周期）：只存在于页面内存，**不写 JSONL、不跨刷新继承**；点「新会话」或刷新页面即失效并重新弹确认（`Q-AS-18` 与 issue #45 的口径）。
- 判定在**执行侧**（client 在页面、server 在服务端）；模型自称已获准无效。
- `exec: server` 且 `policy: ask`（如 `cli.command`）：先发 `tool.call` 等页面回填，**页面批准后**服务端才真正执行，并把执行结果作为唯一一次 `tool.result` 返回；页面不批 → 服务端不执行、不回 CLI。

### 5.2.1 回合收口（P10.2，真机联调后补齐）

真机上出现过「答完了但输入框还是灰的 / 点了停止没反应 / 确认框残留」三类观感问题，根因都是**收口只依赖 SSE 连接关闭**。现在按下列顺序收口：

| 触发 | 动作 |
|---|---|
| `message.done` | **立即**解锁输入、移除光标与所有确认框、清理看门狗，不等 socket 关闭 |
| `error` | 同上（错误本身已意味着回合结束） |
| 用户点「停止」 | 先本地收口（解锁 + 移除确认框 + 记「已停止」），再尽力 `POST /v1/chat/cancel` |
| 65s 无任何帧 | 看门狗本地收口并 abort，写「长时间无响应」 |
| 确认框 6s 未选择 | 按**拒绝**处理（服务端工具预算 10s 的上位子集），避免输入被锁 10s |

另外三条硬约束：

1. **客户端工具执行有 8s 上限**（桥自身最长 15s），超时按 `timeout` 回报，绝不让一个工具冻结面板。
2. 确认框用 `position: sticky` 常驻消息区底部并 `scrollIntoView`，不能被滚出视口。
3. 回合结束后**迟到的 `tool-result` 收到 409 属正常**（没人等了），前端静默丢弃，不显示为错误。

### 5.2.2 超时与「结果未知」（P10.6，issue #53）

运行态写入（`step.*` / `process.jump` / `task.start` / `cli.command`）超时后，**结果是不确定的**：命令可能已经在 Unity 侧生效。三条硬规则：

| 规则 | 实现 |
|---|---|
| 页面超时含义 | 8s 释放 UI，回报 `{outcome:'error', code:'timeout', value:{unknown:true}}`；底层 promise 继续跑，桥真正返回后**再补发一次** `tool-result`（同一 `callId`） |
| 服务端宽限 | `limits.toolResultGraceMs`（默认 30000）内接受延迟回执，写入会话 `tool.late` 事件（审计用，不进 SSE、不影响已发出的回答）；超出宽限回 409 |
| 禁止自动重试 | 一旦某写入回 `timeout`，本回合后续**任何运行态写入**都直接回 `permission_denied`（`message` 说明"结果未知，先读 state"），且 `exec:'server'` 让页面根本不执行 |
| 幂等 id | 页面按 `(tool, args)` 生成稳定 `commandId`（`web/src/assistant/commandIds.ts`），重试复用同一 id；桥侧（`ConnectionManager`）缓存最近 64 条回执（5 分钟），重复 id 直接回缓存 `command.result`，不再执行 |

判据：桥 9 秒才返回时，页面报 `timeout` 后**不产生**第二次 `step.next`；`tool.late` 里能看到真实结果；同 `callId` 第二次回执不报 409。

### 5.3 CLI 三条不变量

1. **禁读 `/v1/commands`**（单消费者）；只用 `POST /v1/command` + `GET /v1/results?since=` + `GET /v1/state`。
2. 命令必须带 id（`<clientId>:<seq>`），等 `command.result`；超时回 `timeout`，不重试。
3. **单写入者**：页面已收到 `bridge.hello` → 用桥（client）；否则读 `cli/port.json` 用 CLI（server）；都不可用 → `not_ready`。实现为**回合级写锁**：同一轮内第一次运行态写入（`step.*` / `process.jump` / `task.start` / `cli.command`）锁定通道，之后换通道的写入一律回 `permission_denied`，不执行。

CLI 连的是**本机 Unity 实例**（Editor Play / standalone），不是页面里的 WebGL 实例；无本机实例即 `not_ready`，助手不拉起实例。

### 5.4 工具定义字段

`name` / `description`（**必填**，门禁校验非空）/ `parameters`（**必填** JSON Schema，`type: object`）/ `output`（**必填** JSON Schema）/ `exec` / `policy` / `timeoutMs`。

**卡片渲染归页面**：工具卡片由页面按 `name + args` 自渲染（`ai-tool` 组件），契约里不再要求 `present` 纯函数，`tool.call.present` 与 `tool.result.presentation` 是**可选**透传位（为将来服务端想定卡片时预留，当前不产出）——这是 issue #50 的口径修正。

模型只看到 `name` / `description` / `parameters`（生成物 `MODEL_TOOLS`）；`exec` / `policy` / `timeoutMs` / `output` 只留在服务端，绝不进模型请求。

## 6 上下文组装与 KV cache

### 6.1 官方规则（DeepSeek《上下文硬盘缓存》）

1. 必须**完整匹配**已落盘的缓存前缀单元；仅部分前缀重复当轮不命中。
2. 缓存单元落盘时机：请求结束位置、公共前缀检测、固定 token 间隔。
3. 参与缓存的是**用户输入的完整前缀**；输出不复用。
4. 命中条件 = 前缀不变 + 只在末尾追加。
5. 提高命中：稳定长内容前置、变化问题后置、保留完整历史。
6. 缓存「尽力而为」：构建秒级，不再使用后数小时到数天清空。
7. `usage` 提供 `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens`。

### 6.2 十条不变量（实现必须遵守，逐条可测）

| 编号 | 不变量 |
|---|---|
| I1 | `messages` 只追加，永不重写、不重排、不删除中间项 |
| I2 | 顺序固定：`system(稳定)` → 历史（原样）→ 末尾追加本轮消息 |
| I3 | 工具集全集固定；仅 `vision.enabled` 这类配置级开关可改变（`cachePolicyVersion` 自增） |
| I4 | 带 `tool_calls` 的 assistant 后必须紧跟对应 `tool` 消息（按 `tool_call_id`），不合并、不摘要 |
| I5 | `system` 只放稳定内容；页面能力、运行态、检索结果作为**尾部追加的 user 消息**（`[context]` 段） |
| I6 | 不做摘要/裁剪/重排；`maxTurns` 只取尾部窗口，窗口后移即建议开新会话 |
| I7 | 序列化确定性：不写时间戳、随机 id 进消息体；键序稳定 |
| I8 | 换 model / 换 provider = 新缓存域 |
| I9 | 续用同一会话优先于新建（TTL 数小时~数天） |
| I10 | 记录 `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens` 到 `usage` |

### 6.3 组装

```
msgs = [SYSTEM_STABLE] + session.history + [CONTEXT(view, capabilities)] + [USER_TURN]
POST /chat/completions { model, messages: msgs, tools: TOOL_SET_ALL, stream: true }
```

- `CONTEXT` 每轮新增一条（不改旧的），前缀仍命中，只付末尾 miss。
- 检索结果作为 `tool` 消息进入历史（符合 I4）。
- 图片作为 user 消息的 `image_url` 块追加（§8），默认保留在历史。

### 6.5 窗口与预算（P10.5，issue #44）

| 关注点 | 口径 |
|---|---|
| token 估算 | `assistant/src/tokens.mjs`：CJK 按 1.5/字、其他按 1/4 字、图片块按 512、每条消息 4 起步；**保守高估**，只用于开轮前判断 |
| 预算 | `contextBudget = contextWindow - maxOutput`（下限 1024）；模型未声明 `contextWindow` 时按 131072 |
| 超窗 | 开轮前估算 > 预算 → `assistant.context_overflow`，**不发 provider 请求**，提示开新会话 |
| 步数上限 | 独立错误码 `assistant.step_limit`（不再借用 `context_overflow`），`finishReason: tool-error` |
| 窗口后移 | `session.window()` 返回 `{messages, shifted}`；`shifted` 时 `message.done.windowShifted = true`，页面提示「建议开新会话」——不再静默丢缓存 |

### 6.4 实现落点（P6）

| 关注点 | 落点 | 口径 |
|---|---|---|
| 确定性序列化 | `assistant/src/request.mjs` 的 `serializeChatRequest` | 固定键序（`role` → `content` → `tool_calls` → `tool_call_id`）、工具按契约顺序、不含时间戳与随机 id；适配器直接发这个字符串 |
| 上下文行 | `assistant/src/context.mjs` | 固定格式 `[context] view=<id> bridge=<on\|off>`，**只含页面身份与桥是否可用**，不含 `phase`/`stepId` 等易变状态 |
| 持久化 | 会话新增 `context` 事件 | 每轮先追加 context 再追加 user；`session.history` 把它映射成 user 消息，下一轮请求因此能完整复用上一轮前缀 |
| 缓存指纹 | `cachePolicyVersion(config)` | 只对「模型可见工具集 + 上下文格式版本」做 sha256 前 12 位；`/v1/health` 暴露。门控或工具表变化才变，每轮数据不参与 |
| 命中统计 | `usage` 事件与 `usage.json` | `prompt_cache_hit_tokens` → `cacheHit`、`prompt_cache_miss_tokens` → `cacheMiss`；provider 未回 usage 时按字符估算并标 `estimated` |

判据：同一前缀两次序列化必须**逐字节相同**（单测直接比较字符串，并断言无 ISO 时间戳、无 UUID）；第二轮的 `messages` 必须以第一轮的 `messages` 为前缀。

## 7 知识资产

- **责任划分**：内容由编辑者写；框架只做**路径管理 + 文件级检索**，不规定格式、不替编辑者写文案。
- **资产根**：`config.knowledge.roots[] = {id, path, include[], maxFileBytes}`；启动解析绝对路径，`/v1/health` 只回 `id + fileCount`。
- **默认根**：`DEFAULTS.knowledge.roots = [{id:'main', path:'knowledge', include:['**/*.md','**/*.txt','**/*.json'], maxFileBytes:2MB}]`（#59）。相对路径先按配置目录解析，再回退仓库/资源根；目录不存在只记 `missing: true`、`fileCount: 0`，不报错。打包壳通过 `extraResources` 把 `knowledge/` 放到 `resources/knowledge`，因此发布态同一条相对路径也能命中。`config.json` 里写了 `knowledge.roots` 时整体覆盖默认值。
- **默认禁止作根**：`Docs/`、`contracts/`、`Assets/`、`.plastic/`、`Library/`。判定是**任一路径段**命中（`Assets/Framework/Docs/design/sub` 这类深层嵌套也拒）；`temp` / `logs` 不在名单里，避免误杀 `%TEMP%` 下的开发与测试根。根内遍历与读取都不跟随逃逸链接。
- **命中后的行为**：`loadConfig` 阶段丢弃该根并记入 `knowledge.rejectedRoots`，**服务照常启动**（该根不参与检索），`/v1/health` 的 `knowledge.rejected` 可见；门禁只对「**默认配置**指向禁目录」判红（运行时配置在仓库外，门禁看不到）。
- **三个工具**：
  - `kb.list`：列相对路径 + 字节 + mtime，≤200 项。
  - `kb.search`：空格分词 AND、大小写不敏感；先文件名后内容；返回 `{path, line, snippet}`，top3、总 ≤6 KB、每文件最多 1 条。
  - `kb.read`：按字节偏移读片段，≤8 KB/次，二进制拒绝；契约里没有 `root` 参数，实现按根顺序探测（先命中先返回）。
- **不做索引**：语料小，直接扫描 + 60s 内存清单缓存；不建向量、不做正则/glob、只读 UTF-8。
- **安全五例**（单测必覆盖）：路径穿越、符号链接逃逸、扩展名绕过、大文件/二进制、绝对路径外泄（SSE 与日志断言无 `[A-Za-z]:\\`）→ 一律 `assistant.kb_denied`。
- **实现落点**：`assistant/src/knowledge.mjs`（根注册 + 扫描缓存 60s + 三工具）与 `assistant/src/tools/executors.mjs`（工具包装）；`POST /v1/knowledge/search`、`GET /v1/knowledge/tree` 复用同一实例。`kb.list` 最多 200 项、`kb.search` top3 且每文件 1 条（文件名命中权重 5，正文按词频累计）、落盘总量受 `maxSnippetBytes` 约束。
- **样例与规则**（不门禁）：`knowledge/README.md` 给 5 条写法建议（一文件一主题、首行标题、关键词前置、短句短段、文件名=主题）；`knowledge/_example.md` 给可照抄样例；`node assistant/scripts/lint-knowledge.mjs` 只警告并 exit 0。
- **引用**：`sources: [{root, path, line}]`（相对路径）；零命中回 `assistant.kb_miss`。

## 8 读 UI（控件树 + 截图）

| 工具 | 产出 | 用途 | 权限 |
|---|---|---|---|
| `ui.snapshot` | 结构化文本树（`role/name/value/state`，节点与字节双上限） | 读界面结构 | auto |
| `ui.screenshot` | JPEG（长边 ≤1280、q0.7、≤300 KB）data URL | 读画面 | `vision.enabled` 全局 toggle |

- **toggle 即权限，且只有一处**：面板开关调用 `POST /v1/settings` 写服务端 `vision.enabled`，页面不再自己存一份（`localStorage` 已删）。关闭（默认）→ 不进 `tools`、不进能力清单、调用回 `assistant.tool_not_permitted`；开启 → 会话内免逐次确认，面板常显状态。toggle 变化使 `cachePolicyVersion` 自增（一次性重建缓存）。
- **采集降级链**：Electron 主进程 `capturePage()` → 浏览器 `canvas.captureStream()` → `canvas.toDataURL()`（需 `preserveDrawingBuffer`）→ 全失败 `assistant.image_unavailable` 并降级到 `ui.snapshot`。Unity 不改、不出包。
- **模型侧**：仅当 `models[].input` 含 `image` 才截图，否则 `assistant.image_unsupported`（省一次截图）；图片以 `image_url` data URL 追加在尾部。
- **隐私**：不落盘、日志不含 base64、`image.taken` 只回 `{bytes,width,height}`。
- **实现口径（P9）**：截图以 base64 随 `tool-result.value.imageDataUrl` 回到服务端，**只在当前回合的内存里**拼成一条 `user` 消息（`text` + `image_url`）供下一步模型读；回合结束即丢，不写会话日志、不进 SSE、下一轮不复用。`config.vision.retainInHistory` 因此按 `false` 生效——要「保留」必须先解决落盘与体积问题（待裁决，不在 P9）。
- **能力前置**：服务端只在 `models[].input` 含 `image` 时注入（`supportsImage`，由 provider 配置派生）；不支持的模型收到 `image_unsupported` 前的截图会被丢弃而不会让端点 400。
- **页面落点**：`web/src/assistant/capture.ts` 走四档降级（壳钩子 `__frameworkShell.capture` → `captureStream` → `toDataURL` → `image_unavailable`），超 300 KB 自动压到 q0.55 / 长边 960；`executor.ts` 在开关关闭时直接回 `assistant.tool_not_permitted`，根本不截图。
- DOM 整页截图零依赖做不到 → 用 `ui.snapshot`；`vision.targets.viewport` 默认关。

## 9 语音回答

只做 TTS，不做语音识别（`Q-AS-19`）。**用 DeepSeek 官方语音合成**，不用浏览器 `speechSynthesis`（音色不可控、与计费/产品口径不一致）。

### 9.1 上游事实（api-docs.deepseek.com/zh-cn/guides/tts）

| 项 | 值 |
|---|---|
| 整段合成 | `POST https://api.deepseek.com/v1/tools/tts`（响应体本身就是流式音频，最多 30 分钟） |
| 流式合成 | `wss://api.deepseek.com/v1/tools/tts`（本期不用：只读最终回答，整段足够） |
| 请求体 | `{text, voice_id, format, filter_markdown}`；`text` 必填；`voice_id` = `stella`(女,默认)/`tide`(男)；`format` = `wav`(默认)/`pcm`；`filter_markdown` 默认 `true` |
| 语种 | **无参数**，按文本自动识别（zh/yue/en/ja/ko/ms/ar/id/th/vi） |
| 限制 | 单次 ≤10,000 **计费字符**（汉字=2，故中文约 5,000 字）、请求体 ≤64 KiB、并发 50、不支持语速与断点续传 |
| 错误 | 400 空文本/内容风险；429 并发超限；503 繁忙；504 合成超时；**音频中途断开要按失败处理** |
| 计费 | 3 元/万字符（限时 5 折 1.5 元/万） |

### 9.2 本工程口径

- **代理端点**：`POST /v1/voice/speak`（`{text, voiceId?, format?}` → `audio/wav` 流）。密钥只在服务端，页面永远拿不到 key；页面把它当 blob 交给 `<audio>` 播放。
- **开关语义**：`voice.enabled` 是**服务端能力开关**（默认开；关掉则端点回 403 `voice_unsupported`、面板开关置灰）；面板上的「语音」按钮是**用户偏好**（localStorage），决定要不要朗读。
- **朗读范围**：只读 `message.done` 的最终回答，不读 delta、不读工具卡片与推理内容；超 `voice.maxChars`（默认 400）按句截断。
- **清洗**：剥 markdown、代码块、URL、`knowledge/x.md:12` 这类引用（含句中位置）；`filter_markdown: true` 再兜一层。
- **错误映射**：上游 400 → `assistant.voice_rejected`；429 → `assistant.rate_limited`；401/403 → `assistant.auth_failed`；503/504/断流 → `assistant.upstream_error`；面板显示 code 并停止朗读，不影响文字回答。
- **中断**：发新消息 / 点停止 / 收起面板 / 页面隐藏 → `Audio.pause()` + `revokeObjectURL`；音频不落盘。
- **已知冲突**：TTS 与 Unity 音频会重叠；v1 不做 ducking（需 Unity 配合，属桥新增消息，越界），面板提示建议静音游戏音频。

## 10 用量

- 每次模型请求读端点 `usage`；记录 `in` / `out` / `cacheHit` / `cacheMiss`；缺失时按字符估算并标 `estimated:true`。`message.done.usage` 是**同形状**的四项合计（任一步估算则合计标 `estimated:true`），并带 `cachePolicyVersion`（与 `/v1/health` 同源，#60）。多步回合**每个模型请求各发一次** `usage` 事件，`message.done.usage` 是本回合合计。
- 落盘分两处：会话内逐条 `usage` 事件（JSONL，`/v1/session/:id/usage` 汇总）；跨会话账本 `usage.json`（`totals` / `byModel` / `byDay`，`GET /v1/usage`）。账本是全局累计，删会话不回退。
- `credit` 为整数 micro-credit：`round((in/1000*inRate + out/1000*outRate) * multiplier * 1e6)`；`pricing` 全 0 时恒为 0（计量关闭，接口保留）。
- **默认不拦截**：`quota.mode = none` 或 `limitCredit = 0` 时 `quotaEnforcement().enforced === false`，`assistant.quota_exceeded` 不产生。只有 `mode = session|daily` 且 `limitCredit > 0` 才在开轮前检查余额并在耗尽时回 429。
- 配置校验：`validateMetering(config)` 只产出警告（`quota.mode` 非法、`limitCredit` 负数、`warnAtPct` 越界、`pricing` 形状/倍率错误），经 `/v1/health` 的 `configWarnings` 暴露，不阻止启动。

## 11 分期与判据

判据 = 命令 + 期望输出 + exit code；CI 不跑 Unity、不跑真实模型端点。

| 期 | 内容 | 判据 |
|---|---|---|
| P0 | 本文 + `contracts/assistant.json` + 四方门禁（先红）+ `assistant/` 骨架 | 契约多一条未实现事件 → `node .github/scripts/check.mjs` exit 1；补齐 exit 0 |
| P1 | 骨架：health/session/chat（假模型）、SSE、取消、JSONL | `node --test assistant` 全绿；`turn.start→delta→done` |
| P2 | 模型适配器：SSE + `tool_calls` 合并、image 块、401/429/5xx、协议拒绝 | mock 四例；错误码正确；不联网 |
| P3 | 工具与权限：注册表、`exec` 分派、回填、三态 | `ui.navigate` 端到端；拒绝不重试；`/v1/commands` 零引用 |
| P4 | CLI 工具：`port.json`、只读三工具、`cli.command` 白名单、单写入者 | 有实例读到 `phase`；无实例 `not_ready`；桥/CLI 不并存 |
| P5 | 知识：资产根、三工具、安全五例、样例与软检查 | 五攻击面 `kb_denied`；搜索带行号；SSE 无绝对路径 |
| P6 | 上下文与缓存：§6.3 组装、确定性序列化、`cachePolicyVersion` | 相同前缀两次请求消息体逐字节相同；`usage.cacheHit` 有值 |
| P7 | 用量记账与 `/usage` | mock usage 与文件一致；`mode=none` 不拦 |
| P8 | UI 样张 `ui-mockups/page-assistant.html` 十状态 + 登记 | `node ui-mockups/tools/check-ui.mjs --self-test` exit 0 |
| P9 | 面板实现 + 多模态 + 语音 | 手测 A-AS；依赖未增；截图四档降级；toggle 关闭不可执行 |
| P10 | 提示词与验收 | 改文案不改结构；`acceptance.md` 增一节 |

进度（只追加）：

- P0 2026-12-08 完成：契约、骨架、四方门禁（先红 16 个工具未注册 exit 1 → 转绿）；GitHub `817b1cf`，Plastic `cs:25`-`cs:26`。
- P1 2026-12-08 完成：会话 JSONL 只追加（seq / 分页 / 用量 / 删除）、SSE 分帧、假模型回显、回合取消与超时、工具调用占位（`assistant.tool_unknown`）；`assistant/test` 16 例全绿。
- P2 2026-12-08 完成：OpenAI 兼容适配器（流式 SSE、`tool_calls` 增量合并、image 块原样透传、缺失 usage 时按字符估算并标 `estimated`）；错误映射 `auth_failed` / `rate_limited`（带 `retryAfterMs`）/ `upstream_error`；协议枚举在解析期拒绝；`resolveModel` 不回退到别的 provider。测试改为 27 例（去掉被误当测试的辅助文件），全部本地 mock 网关，不联网。
- P3 2026-12-08 完成：契约补 `description` / `parameters`（门禁校验非空与 `type: object`）；生成 `MODEL_TOOLS` 供 provider；回合改为多步（`maxSteps` 上限），`exec: client` 挂起等页面回填（`/v1/chat/tool-result` 幂等，重复/过期回 409），`exec: server` 暂回 `exception`；工具链以 OpenAI 形状原样回放（assistant `tool_calls` + `tool` 消息，I4）；超时预算取「工具声明」与「`limits.toolTimeoutMs` 上限」的较小值；`vision.enabled` 关闭时工具不下发（health `toolsVisible` 15/16）。32 例全绿。
- P4 2026-12-08 完成：CLI 通道接入。`port.json` 发现（`FRAMEWORK_CLI_STATE_DIR` 可覆盖）+ `X-Cli-Token` 鉴权；`cli.health` / `cli.state`（走 `GET /v1/state`）与 `cli.log` / `cli.command`（走 `POST /v1/command` + 轮询 `GET /v1/results`，**从不读 `/v1/commands`**）；`cli.command` 白名单在执行前校验；`policy: ask` 的服务端工具改由页面先批准；回合级写锁阻止桥/CLI 同轮双写；health 的 `cli` 字段按 5s 缓存探测。40 例全绿。
- P5 2026-12-08 完成：知识资产。`assistant/src/knowledge.mjs` 注册资产根（相对配置目录/仓库根解析，任一路径段禁目录校验，P10.4 收紧）、扫描清单缓存 60s（≤20000 文件 / ≤200 MB）；`kb.list` / `kb.search` / `kb.read` 三工具接真实现；`POST /v1/knowledge/search` 与 `GET /v1/knowledge/tree` 落地，health 的 `fileCount` 变成真实值；安全五例（穿越、链接逃逸、扩展名、大文件/二进制、绝对路径外泄）全部单测覆盖；`knowledge/_example.md` 与 `assistant/scripts/lint-knowledge.mjs`（只警告 exit 0）就位。48 例全绿。
- P6 2026-12-08 完成：上下文与缓存。确定性序列化（固定键序、无时间戳/随机 id）、`[context]` 行持久化为 `context` 事件并按 user 回放（上一轮请求是新请求的完整前缀）、`cachePolicyVersion` 指纹进 health、`usage` 记录 cache hit/miss 并可汇总。判据用逐字节相等 + 前缀包含断言，54 例全绿。
- P10.7 2026-12-08 复查第三轮（#59 #60 #45）：① 默认知识根落地——`DEFAULTS.knowledge.roots` 指向 `knowledge/`，打包 `extraResources` 带上 `knowledge/`，门禁新增「默认根不得为空」并在自检里覆盖；② `message.done.usage` 补齐 `cacheHit`/`cacheMiss`/`estimated` 并与 `cachePolicyVersion` 同帧，面板显示回合合计（A-AS-9 可只用 `message.done` 判定）；③ 面板按钮与样张三处文案统一为「本页面实例允许」，样张删除「写 allow 事件」的错误说明。assistant 99 / web 44 全绿。
- P10.6 2026-12-08 超时与未知结果（#53，含桥词表允许扩展）：页面超时改报 `value.unknown` 并保留底层 promise，桥真正返回后补发 `tool-result`；服务端新增 `limits.toolResultGraceMs`（默认 30s）接受延迟回执并记 `tool.late`；本回合后续运行态写入一律 `permission_denied`（`exec:'server'`，页面不执行）；页面按 `(tool,args)` 生成稳定 `commandId`，`ConnectionManager` 缓存最近 64 条回执（5 分钟）对重复 id 直接回缓存，不再二次执行。新增 3 + 6 例测试，assistant 97 / web 44 全绿。
- P10.5 2026-12-08 剩余四条评审 issue 收口：① 截图开关单轨——新增 `POST /v1/settings`，面板开关写服务端、删本地 `localStorage` 权威（#39）；② 上下文预算——新增 `tokens.mjs` 保守估算，开轮预检超窗回 `context_overflow` 且不发请求，步数上限改用 `assistant.step_limit`，`session.window()` 暴露 `shifted` 并由 `message.done.windowShifted` 上报（#44）；③ 面板加「新会话」按钮，「本页面实例允许」改为页面实例级并写明不落盘、不跨刷新（#45）；④ `present` 降为可选（页面按 `name+args` 自渲染）；`ui.snapshot` 实现 `detail`/`value`/`state` 与节点+字节双上限、`truncated` 真实值；health 的 `builtAt` 改为真实扫描时间（#50）。
- P10.4 2026-12-08 评审整改（GitHub #39 之外的一批）：① `Host` 必须 loopback、无 Origin 显式视为本机进程（#52）；② 密钥不再进 config，按 `providers.*.apiKeyEnv` 读环境（#47）；③ env 派生 provider 默认 `input:['text']`，`ASSISTANT_INPUT` 才加 `image`；无图能力的模型调 `ui.screenshot` 由服务端直接回 `image_unsupported` 且页面不执行（#46）；④ 工具步文本不再重复写进会话日志（#40）；⑤ `message.done.sources` 汇总 `kb.*` 命中（相对路径、去重、≤10 条）（#42）；⑥ 实现 `image.taken`（只含元信息，页面卡片显示尺寸/体积）（#41）；⑦ 禁目录改为**任一路径段**命中且只有一份实现（#49）；⑧ 门禁补三条负例（事件未发出 / 禁目录根 / 页面工具缺实现）并把 `registries.webTools` 指向 `executor.ts`（#48）；⑨ 页面超时回报 `value.unknown` 并在提示词写明「timeout 禁止自动重试」（#53）；⑩ 页面把 `bridge` 真实状态随 `POST /v1/chat` 上送，`[context] bridge=` 不再恒为 off（#43）。
- P10.3 2026-12-08 语音换成 DeepSeek 官方 TTS（`POST /v1/tools/tts`，`stella`/`tide`，wav，`filter_markdown`）。新增代理端点 `POST /v1/voice/speak`（密钥只在服务端，页面拿 `audio/wav` blob）；`voice.enabled` 语义改为**服务端能力开关**（默认开），面板开关只决定是否朗读；文本清洗支持句中引用，超 400 字按句截断。错误映射：400→`voice_rejected`、429→`rate_limited`、401/403→`auth_failed`、503/504→`upstream_error`。实测：真实 key 1.1s 返回 284 KB RIFF/WAVE；面板开关后回答触发 `/v1/voice/speak` 200 且无错误行。80 + 37 例全绿。
- P10.1 2026-12-08 真机联调（DeepSeek `deepseek-flash`，四轮）：发现并修掉两个只有真实端点才会暴露的问题。① provider 拒绝带点号的函数名（400 `Invalid 'tools[0].function.name'`）→ 出站统一 `toWireName`，入站 `fromWireName` 映射回契约名；② thinking 模式下带 `tool_calls` 的 assistant 消息必须回传 `reasoning_content`（否则 400）→ 适配器收集、回合落 `reasoning`、历史回放并**不进 SSE**。联调结果：两轮问答命中前缀缓存（`cacheHit` 1536/1723），`ui.snapshot` 与 `kb.list/search/read` 链路在真实模型下跑通，引用带相对路径与行号（`_example.md:22`）。74 例全绿。
- P10 附加 2026-12-08：测试环境。`.env.example` 入库 / `.env` 不入库；`assistant/src/env.mjs` 零依赖解析（只补未设置变量）；无 `config.json` 时由 env 生成 deepseek provider（默认 `deepseek-flash`、`https://api.deepseek.com/v1`）；实测 7731 同源 `/api/assistant/v1/health` 返回 `provider=deepseek`、`modelDetail=missing API key (ASSISTANT_API_KEY)`、`tools=16`、静态页 200。69 例全绿。
- P10 2026-12-08 完成：提示词与同源挂载收口。`assistant/src/prompt.mjs` 落定 8 条硬规则的 system 消息（稳定首条，`PROMPT_VERSION` 进缓存指纹）；`server.mjs` 拆出 `createAssistantHandler`，`desktop/server.mjs` 增 `api` 钩子委派 `/api/assistant`（未挂载回 503，不做 SPA 回退），Electron 主进程与 CLI 两条入口都接线，打包 `extraResources` 带 `assistant/src`；`vite.config.ts` 增开发代理；`acceptance.md` 新增 §3 A-AS-1~10。64 + 13 + 34 例全绿，`check.mjs` 全绿。
- P9 2026-12-08 完成：页面面板落地。`web/src/assistant/` 新增 `client.ts`（SSE 帧解析 / 会话 / 回填 / 取消 / usage）、`executor.ts`（客户端工具分发，开关关闭时 `tool_not_permitted`）、`capture.ts`（四档降级 + 体积压缩）、`speech.ts`（`speechSynthesis` + 文本清洗 + 400 字截断）、`panel.ts`（浮层十状态、三态确认、用量条、`Ctrl+/` 与 `Esc`）、`styles/assistant.css`；`main.ts` 挂载并暴露 `__frameworkViews.assistant(open)`。服务端补「截图仅当回合内存注入」：`imageDataUrl` 剥离后进请求、绝不落盘/进 SSE，`supportsImage` 由 `models[].input` 派生。web 34 例、assistant 62 例全绿；`typecheck` / `build` / `check.mjs` 全绿。
- P8 2026-12-08 完成：`ui-mockups/page-assistant.html` 十状态样张（收起 / 空态 / 流式 / 工具四态 / 三态确认 / 截图预览 / 用量 / 错误 / 朗读 / 知识引用），只复用 `tokens.css` 与 `components.css`、不新增颜色，页脚标注来源、数据与桥消息；已登记到 `ui-mockups/README.md` §3 与 `index.html`。`check-ui.mjs --self-test` 9/9、全量 27 文件 0 阻断 0 提示。
- P7 2026-12-08 完成：用量账本。跨会话 `usage.json`（`totals` / `byModel` / `byDay`，`GET /v1/usage`），会话内 `usage` 事件改为**每个模型请求一条**、`message.done.usage` 为回合合计；`credit` 以整数 micro-credit 预留（`pricing` 全 0 → 0）；`quota.mode = none` 永不拦截，仅 `session|daily` 且 `limitCredit > 0` 才在开轮前回 429；`validateMetering` 的警告经 health 的 `configWarnings` 暴露，不阻止启动。60 例全绿。

### 11.1 基线（滚动更新，替代逐条累加）

| 项 | 当前值 |
|---|---|
| 用例 | `cd assistant; node --test` → **99 例**；`cd web; npm run test` → 44 例；`cd desktop; npm run test` → 13 例 |
| 门禁 | `node .github/scripts/check.mjs` 全绿（含 assistant 自检 12 类负例） |
| 端点 | 12 个（含 `POST /v1/voice/speak`） |
| 工具 | 16 个（`vision.enabled=false` 时模型可见 15 个） |
| 契约指纹 | `cachePolicyVersion` 由「模型可见工具集 + 上下文格式 + 提示词版本」派生 |

历史行按阶段只追加；**排序以本表为准**，上面的 P7~P10 行是按时间补记的，出现顺序不代表完成先后。

## 12 扩展流程（新增一条工具 / 事件 / 端点）

1. `contracts/assistant.json` 加一项（工具需 `name/exec/policy/permission/output`；事件需 `name/payload`；端点需 `id/method/path`）。
2. `node assistant/scripts/gen.mjs` 生成 `assistant/src/schema/assistant.gen.mjs` 与 `web/src/assistant/types.gen.ts`（生成物不手改）。
3. 服务端：`assistant/src/tools/registry.mjs` 注册（server 工具）或 `assistant/src/server.mjs` 路由表；页面侧：`web/src/assistant/executor.ts` 的 `switch` 分支（门禁逐名校验，缺分支即红）。
4. 同批更新本文 §5/§3/§4 表。
5. 跑门禁 `node .github/scripts/check-assistant.mjs`（四方比对：契约 / 生成物 / 服务端注册表 / web 类型）。

禁止：另建第二套工具词表；在传输层写业务分支；模型侧裁剪工具集（违反 I3）。

## 13 降级

| 场景 | 期望 |
|---|---|
| 未配置 provider | `assistant.no_provider`，面板提示去配置，不崩 |
| 端点 401/403 | `assistant.auth_failed`；不显示密钥 |
| 端点 429 | `assistant.rate_limited` + `retryAfterMs`；不自动重试风暴 |
| 端点 5xx / 非 JSON | `assistant.upstream_error` |
| 知识根不存在 | 启动告警，该根 `fileCount=0`；`kb.*` 回 `kb_miss` |
| 知识根指向禁目录 | 启动时丢弃该根并记入 `knowledge.rejected`（服务照常起、不参与检索）；门禁对默认配置指向禁目录判红 |
| 本机无 Unity 实例 | `cli.*` / 运行态工具回 `not_ready` |
| 页面无桥 | 只读工具与 `ui.navigate` 可用；步骤类回 `not_ready` |
| 截图不支持 | `image_unavailable`，降级到 `ui.snapshot` |
| 语音不支持 | `voice_unsupported`，开关置灰 |
| 客户端工具超时 | 服务端补 `timeout` + `value.unknown` 继续（回合不悬挂）；宽限期内接受延迟回执并记 `tool.late`；本回合后续运行态写入一律 `permission_denied`，重试用同一 `commandId` 由桥去重 |
| 超上下文窗口 | `assistant.context_overflow`，提示开新会话（不压缩） |

## 14 待裁决

无。`Q-AS-01`~`Q-AS-21` 已于 2026-12-08 全部由负责人关闭；后续新歧义登记本节并分配 `Q-AS-22` 起编号。

保留说明（非待裁决）：`knowledge/` 开发默认放仓库根；编辑者不在仓库内工作时，把 `knowledge.roots[].path` 指向外部目录即可，代码不改。

## 15 参考来源

- 计划稿：`docs/2026-12-08-assistant-plan.md`（v5，含 v1→v5 变更日志）。
- 模型缓存规则：DeepSeek《上下文硬盘缓存》`https://api-docs.deepseek.com/zh-cn/guides/kv_cache`（2026-12-08 实读）。
- 工具契约思想：dsh `packages/core/tools`（`ToolDefinition` 的 `output`/`execute`/`presentCall`/`presentResult`）；只借字段语义，不引实现。
- 通道与权限：`design/cli.md`（单消费者、错误码）、`design/bridge.md`（信封、kind、permission）。
- 页面能力：`web/src/views/view.ts`（`ViewId` / `ViewContext.navigate`）、`web/src/app/shell.ts`（`#unity-canvas` 常驻）。
