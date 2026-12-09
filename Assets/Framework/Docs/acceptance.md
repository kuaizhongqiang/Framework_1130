# 验收口径

读者：AI / 人
类型：事实（完成判定标准）
权威：本文件是「做到什么算完成」的通用口径；需求条目的逐条验收在 `raw-requirement.md`（G1/G2/G3、AC-1~AC-7）
状态：2026-11-30 从 `AGENTS.md` §7 迁入；原文件蒸馏后只留指针
依赖：`../../AGENTS.md`（纪律）、`raw-requirement.md`（需求验收）、`README.md`（文档地图）

## 1 通用判据

| 项 | 最低判据 |
|---|---|
| 编译 | 批处理日志无 `: error CS` 且 exit code 0；或 MCP `read_console` 无 `error` |
| 提交 | Plastic：`cm status --all --xml` 无 `Type=PR`，`cm log` 回读可见本次文件与配对 `.meta`；GitHub：分支 + PR 合并，`git log -1 --format=%B` 读回正确，`main` 无直接推送 |
| 文档 | 新增/改动类有类头与成员 `/// <summary>`；新增代码目录有 `README.md`；纪律变更同批回写 `AGENTS.md` |
| 静态门禁 | `node .github/scripts/check.mjs` 输出 `[OK] gate: passed` 且 exit code 0 |
| 范围 | 改动只含被要求的文件；生成目录、工程生成文件不在提交内 |
| 证据 | 口头「完成」不算；给出命令输出、日志路径、变更集号或截图 |

## 2 与需求验收的关系

- 本文件是**通用判据**（任何改动都要满足）；`raw-requirement.md` 的 AC-1~AC-7 与 S1/S2/S3 场景是**需求级验收**（三大目标逐条）。
- 一次交付的验收 = 本文件全部满足 **且** 对应需求条目/场景通过；缺一不算完成。
- 需求未覆盖的取舍按未决处理（`AGENTS.md` §6），不由本文件放宽。

## 3 运行时 AI 助手（A-AS）

前置：把 `.env.example` 复制成 `.env` 并填 `ASSISTANT_API_KEY`（`.env` 不入库）。然后二选一：`node assistant/dev.mjs --port 8787`（开发，Vite 代理 `/api/assistant`），或 `cd desktop; npm run serve`（同源 7731，托管 `web/dist` 且挂 `/api/assistant`）。`/v1/health` 必须能说清 `provider` / `model` / `modelSource` / `modelDetail`。

| 编号 | 场景 | 判据 |
|---|---|---|
| A-AS-1 | 问「我们这是什么项目」 | 答案来自知识资产；无资产时明说没有，不编造 |
| A-AS-2 | 问「这页能干嘛」 | 只描述 `[context]` 里那一页与工具表里存在的动作 |
| A-AS-3 | 「跳到知识点页面」 | 出现 `ui.navigate` 卡片并成功换页 |
| A-AS-4 | 「跳到第 2 进程第 3 步」 | 先弹三态确认；允许后出现 `step.jump` 成功卡片；越界回 `unknown_step` |
| A-AS-5 | 「现在跑到哪一步」 | agent 主动调 `state.read` 或 `cli.state`，答案与实况一致 |
| A-AS-6 | 「资料里搜一下 XX」 | `kb.search` 命中带行号；越界/穿越回 `kb_denied` |
| A-AS-7 | 「画面上现在是什么」 | 面板开关调用 `POST /v1/settings` 改写服务端 `vision.enabled`：关时 `health.toolsVisible=15` 且工具不出现、调用回 `tool_not_permitted`；开时 `toolsVisible=16`，`image.taken` 回报尺寸/体积并用画面作答 |
| A-AS-8 | 开语音后提问 | 只朗读最终回答（DeepSeek TTS `stella`，`/v1/voice/speak` 回 200 `audio/wav`）；发新消息或点停止即中断；`voice.enabled=false` 时端点回 403 且面板开关置灰 |
| A-AS-9 | 同会话连续 5 轮 | 只看 `message.done` 即可判定：第 2 轮起 `usage.cacheHit > 0`，`cachePolicyVersion` 与 `/v1/health` 一致且各轮不变；`windowShifted:true` 的轮次不计入缓存判据 |
| A-AS-10 | 中途「停止」/ 端点 401 / 429 / 工具超时 | 流中断且给出稳定 code；响应与日志里没有密钥、没有本机绝对路径；工具超时回报 `value.unknown`，桥 9 秒后返回时补发 `tool.late`，期间再调任何运行态工具都被 `permission_denied`（不会出现第二次 `step.next`） |

取证：面板内可见的 code + `/v1/usage` 数字 + `assistant`/`web`/`desktop` 三处测试输出；口头结论不算。

## A-WEB 组：web 壳全链路（2026-12-09）

| # | 判据 | 证据状态 |
|---|---|---|
| A-WEB-1 | `/` 起 `welcome → start → menu → 任务页 → 返回` 不刷新、不白屏 | 已验：DOM 冒烟（`flow-smoke`）+ dev 逐页 200 |
| A-WEB-2 | 深链 `?view=` 支持视图 id 与页面 id；冷启动直达 `info.models` / `training.crane` 能自行拿到数据 | 已验：`flow.test` 深链断言 + 渲染层实时派生（issue #73 回归测试） |
| A-WEB-3 | 两段真实进度（已完成文件数 / 首屏）与总耗时；`loading.timeoutMs` / `minVisibleMs` 由 `ui/app.json` 控制 | 已验：`ui/app.json` 先取 + 计时器重排；UI 有 `data-step` 两条 |
| A-WEB-4 | 媒体缺失降级：图 404 → 占位，视频失败 → poster + 徽标 | 已验：knowledge 冒烟 |
| A-WEB-5 | 1920×1080 与 1280×720 五个 region 矩形两两不相交（截图 + 矩形表入 PR） | **已验**（headless Chrome + Playwright，`?view=info.models`）：1920 下 `top(0,0,1920,112) left(0,128,240,816) right(1444,128,364,816) dock(0,960,1920,120)`；1280 下 `left` 220 / `right` 280；两档 overlap 均为 0。截图 `docs/acceptance/info-{1920x1080,1280x720}.png` |
| A-WEB-6 | info 首帧 ≤ 3000ms（本机 dev、清缓存、5 次中位数，贴 `performance.measure` 原始输出） | **已验**（同一无头环境，`model:first-frame` 5 次）：1920 **490.4 / 157.3 / 163.3 / 145.9 / 157.9 → 中位 157.9 ms**；1280 **146.1 / 147.0 / 198.7 / 160.0 / 151.0 → 中位 151.0 ms**。口径注：headless + SwiftShader 软件渲染，真实 GPU 只会更快；首轮 490ms 是冷编译 |
| A-WEB-7 | training 用 CLI `step next` ×15 走通 | **已验**（`?view=training`，Unity WebGL 产物在位，命令经 `__frameworkViews.command('step.next')` 走同一条桥）：轨 15 格、连推 15 次后全部 `done`；`hud.panel.show` 的图与图注出现（`.k-dfig`）；`crane.p03.s06` 弹出题卡并可提交；字幕 1→15 有标题（第 2 步…第 15 步）。截图 `docs/acceptance/training.png` |
