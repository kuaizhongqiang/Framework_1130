# AGENT-REVIEW —— Agent 协作分析（本次调研与文档补齐）

读者：负责人 / 后续带 AI 做项目的管理者
类型：复盘（Agent 协作，按轮次只追加）
权威：本工程「agent 协作方式与技能抽取」的唯一维护点；纪律以 `AGENTS.md` 为准
状态：2026-11-30 第一轮，基于本次调研 team 三批 agent 与 main 收口的实际分工
依赖：`AGENTS.md`、`Research/README.md`、`Research/Excerpts/README.md`、`design/README.md`、`RETRO.md`

## 0 摘要（五条）

1. 协作按三批推进：4 调研 agent → 5 摘录 agent → 4 文档 agent；main 是 coordinator，bridge 文档与 JSON 由 main 亲自写。
2. 上下文经济学成立靠四件事：分域只读、报告按域落文件、主 agent 不重复读全文、摘录与结论分离。
3. 最贵的失败是**子会话未产出**：exp-history 未写 `Excerpts/01-框架代际.md`，靠回读文件清单才发现缺件。
4. MCP 独占通过「禁用 MCP、只读磁盘文件」规避；`.meta` 通过「不手写、落盘后待 refresh」规避，两者都零冲突但有后续待办。
5. 可沉淀为技能的候选是「调研 team 编排 / 偏差审查 / 事实摘录 / 文档补齐对标」，都只写「怎么判、怎么修」，不复制事实。

## 1 协作拓扑

| 批次 | 角色 | 职责 | 产出 | 边界 |
|---|---|---|---|---|
| 统筹 | main（coordinator） | 定 11 问、分域、回读报告、收口综合结论；亲自写 bridge 文档与 JSON | `Research/00`、`Research/05`、`design/bridge.md`、`contracts/bridge.json` | 不重复读各域全文，只读报告与结论 |
| 第一批 4 人 | gen-history | 第 0~4 代框架演进、问题→机制→证据 | `Research/01-框架演进.md` | 参考工程只读 |
| 第一批 4 人 | ref-task-data | schema / 步骤机 / key 契约 / 照搬坑 | `Research/02-参考项目-任务与数据.md` | 同上 |
| 第一批 4 人 | ref-web-assets | 桥三通道 / 消息表 / 数据三链 / AA 深坑 | `Research/03-参考项目-web通讯与资产.md` | 同上 |
| 第一批 4 人 | pitfalls | 八类坑 + 命中优先级 + 未回查项 | `Research/04-已知坑与未决项.md` | 同上 |
| 第二批 5 人 | exp-history | 框架代际逐字摘录 | `Excerpts/01-框架代际.md`（**未产出**） | 只摘录不判断 |
| 第二批 5 人 | exp-data / exp-bridge / exp-pitfalls / exp-now | 任务数据 / web 桥资产 / 坑与决策 / 本工程现状摘录 | `Excerpts/02`~`05`（已完成） | 同上 |
| 第三批 4 人 | doc-schema / doc-keys / doc-source / doc-assets | 字段契约 / key 命名 / 数据来源 / 资源三链 | `design/data-schema.md`、`key-naming.md`、`data-source.md`、`assets.md`（**四份完成**） | 标「默认值（Q-xx，待裁决）」 |
| 收口 | main | bridge 契约、机器可读 JSON、索引 | `design/bridge.md`、`contracts/bridge.json`、`design/README.md` | 不发明结论 |

如实记录：exp-history 未产出 `Excerpts/01-框架代际.md`，由用户换模型补（截至本文仍未落盘）；doc-* 四份已完成；第一批 4 份调研报告与 main 收口的 `Research/05` 均已完成。

## 2 上下文经济学

| 做法 | 怎么省 context | 证据 |
|---|---|---|
| 分域只读 | 每个 agent 只带自己域的参考工程，不加载全库 | `Research/README.md` 文件清单按域分文件 |
| 报告按域落文件 | 01~04 各写各的文件，不汇总到单一长文 | `Research/README.md` §文件清单 |
| 主 agent 不重复读全文 | main 回读报告收口 `Research/05`，而非重读参考工程 | `Research/05` §0 证据口径 |
| 摘录与结论分离 | `Excerpts/` 冻结原文 + 出处，`Research/` 写判断；结论改写不动证据 | `Excerpts/README.md` §1 |
| 五行头 + 指针入口 | 读五行即知能否改 / 是否过期；`CODEBUDDY.md` 只做指针 | `README.md` §5.1、§5.2（指引链见 §2） |

失效处：摘录 01 缺件使「按域取证据」在框架代际域落空，逼迫回读 `Research/01` 的结论而非原文（`Excerpts/README.md` 文件清单）。

## 3 陷阱 → 防御 → 自动化对照

| # | 陷阱 | 本次实例 | 防御 | 自动化状态 |
|---|---|---|---|---|
| 1 | 子会话未完成 | exp-history 未产出 `Excerpts/01-框架代际.md` | 回读 `Excerpts/` 文件清单发现「索引列 5 域、实际 4 份」→ 换模型补 | 无：缺件靠人工回读发现 |
| 2 | MCP 独占 | 多 agent 同时需要读 Unity 工程 | 禁用 MCP、只读磁盘文件 | 零冲突；纪律见 `AGENTS.md` §3.11（同一时刻一个 agent） |
| 3 | `.meta` 不手写 | 新增数十份 md 无配对 `.meta` | 文档先落盘、不手写，留待 Unity / MCP `refresh_unity` 生成 | 待办登记：`Review/01` D-11 |
| 4 | 双主真源 | 「设计文档 vs 契约文件」两处字段真源 | 偏差审查分离登记、不裁决；`design/README.md` 按临时口径写并标待裁决 | 无：靠 `Review/01` D-03 人工比对发现 |
| 5 | GitHub 白名单漏配 | Q-07 的 `web/` `tools/` `contracts/` 不在根 `.gitignore` 白名单 | 对照需求落点与忽略链，登记通道契约变更待负责人拍板 | 无：靠 `Review/01` D-02 人工比对发现 |
| 6 | 只读真源被重写 | `raw-requirement.md` 标「只读」却被重写 | 保留重写事实 + 偏差登记，不擅自改标注 | 无：`Review/01` D-01 |
| 7 | P0 未裁决阻塞 | D-02/D-03/D-04 挡住设计落地 | 先写不依赖裁决的部分（bridge JSON、索引），其余标「待裁决」 | 无：靠人工分流 |

本表 7 条中零自动化 5 条、零冲突 1 条、待办 1 条；共同点是「跨文档一致性」与「agent 交付完整性」，靠脚本判定比靠纪律更稳。

## 4 技能抽取清单

1. **调研 team 编排**：把「N 个域、每域一份报告、主 agent 只收口」的分工模板化，附分域清单、验收口径与缺件回读步骤。
2. **偏差审查**：只读审查被审文档，按 P0/P1/P2 分级登记冲突与证据，给处置选项但不裁决，被审文档一字不改。
3. **事实摘录**：逐字复制原文 + 工程 / 绝对路径 / 行号 + 用途一句话，与归纳结论分目录存放，摘录不到标「未取得原文」。
4. **文档补齐对标**：按五行头 + 文档地图 + 单一事实源补齐指定文档，先读参考体例再写，不发明结论、不手写 `.meta`。
5. **通道白名单核对**：对照需求里的目录落点与 `.gitignore` / `ignore.conf`，发现漏配即登记待拍板，不自行改忽略链。

## 5 未闭合

- `Excerpts/01-框架代际.md` 待用户换模型补；补齐后 `Research/01` 的证据链才可回原文。
- P0 四项裁决后，文档 agent 的「待裁决」标注需同批去除或改写。
- 新增 md 的 `.meta` 待 Unity / MCP 触发生成，本轮未手写。
- 本轮产物已提交（Plastic `cs:4`/`cs:5`、GitHub PR #5 merged）；当时按先 Plastic 后 GitHub 的旧顺序，实测触发行尾二次变更，现行口径已改为先 GitHub 再 Plastic（`DECISION.md` D-20261130-06、`pitfalls.md` §7）。
