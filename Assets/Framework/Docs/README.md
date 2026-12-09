# docs —— 文档地图与写作约定

读者：AI / 人
类型：索引（新建文档必须在此登记）
权威：文档地图与写作约定的唯一维护点；纪律在仓库根 `AGENTS.md`，需求真源在本目录 `raw-requirement.md`
状态：2026-11-30 建立（对标 `MechanicalDesignManufacturingAutomationVirtualMuseum/docs/` 的文档体系，按本工程实际裁剪）
依赖：`raw-requirement.md`（需求真源）、`../../AGENTS.md`（纪律）、`README.md` 上级索引

## 1 权威层级

`raw-requirement.md`（需求真源） > 仓库根 `AGENTS.md`（纪律） > `DECISION.md`（已拍板口径） > 其余 `docs/` > 代码注释。

冲突时以**代码 > AGENTS.md > 其它文档**裁决，就地改低层并与本次改动同批提交（`AGENTS.md` §1）。

## 2 按问题查询的指引链

`AGENTS.md` §2 只给路由；本节给**完整查询链**：从问题出发，先读哪份、再看哪份、什么时候停。约定 `Docs/` = `Assets/Framework/Docs/`，只读原文不复制。

| 遇到的问题 | 第一站 | 顺着往下查 | 停在哪 / 判定 |
|---|---|---|---|
| 这个工程是干什么的、用什么引擎、本期不做什么 | `overview.md` §1/§2/§5 | 技术栈细节 → 根 `overview.md` §1/§2；本期范围 → `raw-requirement.md` 各目标「范围」 | 读到「不做」清单即可判范围；再细是需求条目 |
| 需求到底要求什么、做到什么算完成 | `raw-requirement.md` G1/G2/G3 + §总验收 | 字段形态 → `design/`；偏差 → `Review/01`；未决 → Q-xx | 需求是只读真源，不在这里找实现细节 |
| 某个需求为什么这样定 / 历代怎么演进 | `Research/05` §2/§3 | 按问题反查 `Research/01`（演进）、`02`（任务数据）、`03`（桥资产）、`04`（坑）；要原文 → `Research/Excerpts/` 对应域 | 结论可回查到文件即停；摘录是静态快照，冲突以源文件为准 |
| 需求文档与纪律/调研冲突、哪些没拍板 | `Review/01` §1 P0 → §2 P1 → §3 P2 | P0 四项先找负责人裁决；裁决后回写 `raw-requirement.md` 与 `AGENTS.md` | 未裁决不自行拍板（`AGENTS.md` §1） |
| 数据文件长什么样、字段叫什么 | `design/data-schema.md` §2/§4 | 命名 → `design/key-naming.md`；校验/负例 → `data-schema.md` §6/§7 | 字段级真源只此一份，别处引用不复述 |
| id / key / stepId 怎么起、什么算违规 | `design/key-naming.md` §1/§3 | 正则 → §4；业务 id 边界 → §2.3 + `raw-requirement` G1-09 | 有正则和负例即可判，不必翻调研 |
| 步骤机怎么跑（进程/步骤 / 三阶段 / 打断 / 跳转 / 事件 / 未注册条件） | `design/steps.md` | 结构与编辑 → `design/step-demo.md`；字段形态 → `design/data-schema.md` §4.4（已指向 step-demo） | 读到状态机表与事件时机表即可停 |
| 数据从哪来、web 怎么保持一致 | `design/data-source.md` §3~§9 | 资源三链 → `design/assets.md`；manifest 字段 → `data-schema.md` §4.1 | Q-02/04/05/07/09/11 未裁决，按默认值开发并标注 |
| 资源怎么加载、AB 怎么卸载 | `design/assets.md` §1~§5 | 扩展点 → §6；坑 → `Research/04` §9.4.3 | AA 未实现，调用显式报错 |
| 要加一条桥消息 / 桥出问题 | `design/bridge.md` §6 消息表 → §9 扩展流程 | 改契约 → `contracts/bridge.json`；严格解析 → §4；降级 → §11；纯 http → §13 | 六处同批（契约源+生成物+两端 handler+登记+文档）；只改一端门禁红 |
| 要加一条 CLI 命令 / CLI 连不上 / 写场景脚本 | `design/cli.md` §6 命令表 → §13 扩展流程 | 端点与鉴权 → §3/§4；错误码 → §9；降级 → §14；机器词表 → `contracts/bridge.json`（`channel` 字段） | 读到命令表与扩展流程即可停；判定看 `cli` 四方门禁（契约 / TS 生成物 / C# 常量 / 注册表） |
| 助手怎么答 / 工具怎么扩 / 端点怎么切 / 资产放哪 | `design/assistant.md` §5 工具表 → §7 知识资产 | SSE 事件与错误码 → §6；上下文与缓存 → §8；用量 → §10；机器词表 → `contracts/assistant.json`（新建） | 读到工具表与权限表即可停；判定看 `assistant` 四方门禁（契约 / 生成物 / 服务端注册表 / web 类型） |
| 目录/仓库/提交怎么走 | `structure.md` §1 → `repo.md` §1/§2/§3 | 命令直接抄 `AGENTS.md` §5；编码坑 → `repo.md` §4 + `Research/04` §1 | 双通道，无 SVN；按显式路径提交 |
| 某个决定以前拍过没有 | `DECISION.md` | 逐条决策 → GitHub issue（label `decision`） | 本文件只记工程级固定口径；Q-xx 不是已拍板 |
| 之前踩过什么坑、怎么防 | `Research/04` §1~§8 → §8 命中优先级 | 要看原文 → `Research/Excerpts/04` E-PIT-NN | 只收「已记录」的坑；未回查项如实标 |
| 还没做的 / 待拍板 / 进度 | GitHub issue / milestone | 验收口径仍看 `raw-requirement.md` §总验收 | 本工程不建本地 `TODO.md` / `ROADMAP.md` / `RECORD.md`（见 §3） |
| 某个技能怎么跑（门禁、出包、MCP 操作） | `.agents/README.md` | 按场景取一份技能，不逐个通读 | `AGENTS.md` §5 有命令速查 |

**读序纪律**：一次任务 ≤ 3 份文档（`AGENTS.md` → 本节对应一份 → 代码/契约）；不要为一个问题通读 `Docs/`。冲突裁决 **代码 > `AGENTS.md` > 其它文档**（`AGENTS.md` §1）。

## 3 文档地图

| 要查什么 | 去哪里 |
|---|---|
| 需求与阶段目标（G1/G2/G3、C-xx、Q-xx、AC-xx、九阶段） | `raw-requirement.md`（只读真源） |
| 重写版需求的偏差（P0/P1/P2） | `Review/01-raw-requirement-deviation.md` |
| 工程定位、技术栈、引擎与包版本、只读来源、本期不做 | `overview.md` |
| 目录结构、生成物、命名规则 | `structure.md` |
| 双通道仓库（Plastic / GitHub）、忽略链、提交 SOP | `repo.md` |
| 架构大图：程序集分层、启动、事件、步骤、桥、资产 | `architecture.md` |
| 本工程已知坑与规避口径 | `pitfalls.md`（跨项目坑在 `Research/04`） |
| 做到什么算完成（通用判据） | `acceptance.md`（需求级验收在 `raw-requirement.md` §总验收） |
| 字段级数据契约 | `design/data-schema.md` |
| id / 文案 key / `stepId` / 任务类型 id 命名 | `design/key-naming.md` |
| 步骤机三阶段 / 打断 / 跳转 / 事件 / 条件开集 | `design/steps.md` |
| 数据来源、web 一致性、版本戳、哈希对账 | `design/data-source.md` |
| 资源三链（Default / AB / AA）、缓存键、卸载顺序 | `design/assets.md` |
| 桥三通道、信封、消息表、降级矩阵、扩展流程 | `design/bridge.md` |
| 消息机器可读契约源（桥 + CLI 共用语表） | `../../contracts/bridge.json`（`Assets/` 外，GitHub 文本通道） |
| CLI 控制通道：定位 / 端点 / 命令表 / 错误码 / 场景脚本 | `design/cli.md` |
| 运行时 AI 助手：端点 / SSE 事件 / 工具与权限 / 知识资产 / 上下文与缓存 / 用量 | `design/assistant.md` |
| 助手机器可读契约源（端点 + 事件 + 工具 + 错误码） | `contracts/assistant.json`（`Assets/` 外，GitHub 文本通道） |
| UI 数据结构契约（壳级 `app.json` / 页面级 `pages` / `blocks[]` 开集 / 校验规则） | `design/ui-schema.md` |
| 网页宿主工程说明（运行 / 新增页面要动的三处 / 深链 / 舞台所有权 / 数据门禁） | `../../web/README.md`（`Assets/` 外，GitHub 文本通道） |
| 设计文档索引与写作约定 | `design/README.md` |
| 历代框架与参考项目调研结论（1~5） | `Research/README.md` → `Research/01`~`05` |
| 调研逐字原文摘录（静态快照） | `Research/Excerpts/README.md` |
| 负责人已拍板口径 | `DECISION.md` |
| 项目复盘（调研阶段） | `RETRO.md` |
| Agent 协作分析（本次 team 调研 / 文档编写） | `AGENT-REVIEW.md` |
| 阶段性总结（非收尾版） | `SUMMARY.md` |
| UI 样式规范与交互原型（静态 mockup） | 仓库根 `../../../ui-mockups/index.html`（样式总览）、`stage.html`（三维舞台 + HUD）、`desktop.html`（Desktop EXE 壳）、`app.html`（框架调试状态页）；**按参考工程真实页面重做**的 9 页：`page-boot` / `page-home` / `page-unit` / `page-session` / `page-quiz` / `page-table` / `page-knowledge` / `page-doc` / `page-records`；旧推演页 `page-static` / `page-browse` / `page-stepped` 已标 DEPRECATED。页面依据 `Research/06-参考项目页面清单.md`；令牌/组件/评审外壳在 `tokens.css` / `components.css` / `_shell.css` |
| UI 路径、web 角色提案、页面矩阵与分阶段规划 | `../../../ui-mockups/README.md`（M0~M5；角色分工样张见 `../../../ui-mockups/stage.html`） |
| 还没做 / 待拍板 | **GitHub issue**（本工程不建 `TODO.md`） |
| 分期与里程碑、验收口径 | **GitHub milestone** + `raw-requirement.md` §实现阶段 / §总验收（本工程不建 `ROADMAP.md`） |
| 做完了什么 + 证据 | **GitHub PR merge + tag + commit log**（本工程不建 `RECORD.md`） |

## 4 台账类用 GitHub 替代的口径

对标工程的 `TODO.md` / `ROADMAP.md` / `RECORD.md` 在本工程**不建本地 md**，按下列映射使用 GitHub 原生能力：

| 本地台账（不建） | GitHub 替代 | 写法 |
|---|---|---|
| `TODO.md` | issue（open） | 一条一事，挂对应 milestone；做完即 close 并附证据 |
| 待拍板项 | issue + label `status/待拍板` | 结论写入 issue 后 close；属纪律的同步回写 `AGENTS.md` |
| `ROADMAP.md` | milestone | 需求九阶段 = 九个 milestone（新增 UI 界面设计、web 壳的开发；原 web 部分改 web unity 集成调试）；验收口径仍在 `raw-requirement.md` §总验收 |
| `RECORD.md` | PR merge + tag + commit log | 一次逻辑变更一次 PR；说明写 `cs:N`（纯 Unity 变更用 `--allow-empty` 同步版本） |
| 已拍板口径 | issue + label `decision`（closed） | 编号 `D-YYYYMMDD-NN`；本文 `DECISION.md` 只登记**工程级固定口径**，逐条决策以 GitHub issue 为准 |

[注意] 本工程尚未建立 GitHub issue / milestone 台账（`AGENTS.md` §6）。上述映射是**约定**，落地前按未决处理，先问负责人；不要因「有映射」就自行建 issue 冒充已拍板。

`worklog.md` 不建：本工程无 `tools/worklog.mjs` 工时工具链，不编造生成物。博物馆的 `reports/` 与 `design/01~13` 是其业务专属，本工程不照搬；`ui-mockups/` 只借鉴「令牌—组件—评审外壳」三层结构与舞台/HUD 版式口径，业务页面内容一律用本工程数据（见 §2「UI 样式规范」行与 `raw-requirement.md` UI 界面设计阶段）。

## 5 写作约定

1. **五行头**：每份文档第 3 行起固定 `读者 / 类型 / 权威 / 状态 / 依赖`（需求原文与台账除外）。
2. **单一事实源**：同一事实只写一处，别处引用不复述。判断「该写哪儿」：工程是什么 → `overview.md`；怎么搭的 → `architecture.md` / `design/`；字段键名消息 → `design/`；偏差 → `Review/`；调研依据 → `Research/`。
3. **不发明结论**：需求未覆盖的取舍标「未决」并带 Q 编号或 D 编号，先问负责人（`AGENTS.md` §1）。
4. **不写本机绝对路径**：指代外部资料写「只读来源 + 目录名」；`AGENTS.md` 命令速查例外（要能直接粘贴）。
5. **无 emoji**；箭头 `→` 属排版符号可用（`AGENTS.md` §3.15）。
6. **`.meta` 不手写**：本目录新增 `.md` 由 Unity / MCP `refresh_unity` 触发生成，提交前确认配对。
7. **新增文档**：先在本文件 §3 登记，再写正文；改核心代码路径时同批更新对应文档。

## 6 与 AGENTS.md 的分工

`AGENTS.md` 经 2026-11-30 蒸馏后只保留**纪律、路由、命令速查、未闭合项**（约 100 行），不再承载工程事实。原 §0 坐标 → `overview.md` §2；原 §2.1 架构 → `architecture.md`；原 §6 深坑 → `pitfalls.md`；原 §7 验收 → `acceptance.md`。本目录是**工程内容事实源**（定位、结构、架构细节、契约、调研、坑、验收）。两者不互相复制：本目录不写纪律，`AGENTS.md` 不复述事实。
