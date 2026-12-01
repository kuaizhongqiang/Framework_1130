# RETRO —— 调研阶段复盘（2026-11-30）

读者：负责人 / 后续 agent
类型：复盘（调研阶段，按轮次只追加，不改历史轮次）
权威：本工程「调研阶段经验结论」的唯一维护点；事实以 `Research/01`~`05`、`raw-requirement.md`、`Review/01` 为准，本文只做归纳，不新增事实
状态：2026-11-30 第一轮；覆盖调研 → 需求重写 → 偏差审查 → 设计文档收口，工程实现尚未开始
依赖：`Research/README.md`、`Research/05-综合分析与改进建议.md`、`Review/01-raw-requirement-deviation.md`、`design/README.md`

> 本工程处于**骨架态**：单例、日志、交互基类与数据模型可用，7 个管理器与 `IData` 均为占位，三大目标基础设施未落地（`Research/05` §1）。**没有开发期 / 收尾期复盘，本文只覆盖调研阶段**，不编造未来成果。

## 0 摘要（五条）

1. 本阶段用 4 人 team 并行调研 5 代框架 + 5 个参考项目，产出 `Research/01`~`04` 与 5 域事实摘录，主 agent 收口 `Research/05`。
2. 随后重写需求真源、做只读偏差审查（`Review/01`，P0 四项）、完成 `design/` 6 份 md 与 `contracts/bridge.json`，形成「调研 → 需求 → 偏差 → 契约」的文档链。
3. 最有效的四件事：team 分域并行、单一事实源、逐字摘录与结论分离、偏差审查与需求文档分离。
4. 最贵的四件事：子会话未产出（摘录 01）、双主真源未裁决（`Review/01` D-03）、GitHub 白名单漏配（D-02）、只读真源被重写（D-01）。
5. 本阶段**尚未提交**，且 `.meta` 未生成；P0 四项未裁决前，设计文档只能按默认值标注推进。

## 1 实际脉络（2026-11-30）

| 步骤 | 实际发生 | 产物 | 回查依据 |
|---|---|---|---|
| 1 定题 | 主 agent 定义 11 个问题与分工、验收口径 | `Research/00-调研计划.md` | `Research/README.md` 读序 |
| 2 并行调研 | 4 人 team 分域：gen-history 看第 0~4 代框架，ref-task-data 看任务与数据，ref-web-assets 看桥与资产，pitfalls 看已知坑 | `Research/01`~`04` | `Research/README.md` 文件清单 |
| 3 收口 | 主 agent 回读四份报告，交叉分析并逐条答复 11 问 | `Research/05-综合分析与改进建议.md` | `Research/05` §0 / §6 |
| 4 事实摘录 | 第二批 5 个摘录 agent 按域逐字复制原文 + 出处 | `Excerpts/` 索引列 5 域，实际落盘 `02`~`05` 四份 | `Excerpts/README.md` 文件清单 |
| 5 需求重写 | `raw-requirement.md` 扩展为 G1/G2/G3、C-01~C-09、Q-01~Q-13、AC-1~AC-7 与阶段规划（当日由七阶段调整为九阶段，并补 Q-13 双形态交付） | `raw-requirement.md`（状态行「重写」） | 文件头与状态行 |
| 6 偏差审查 | 独立审查只读比对纪律 / 调研 / 自洽 / 忽略链，登记 P0 四项、P1 五项、P2 四项 | `Review/01-raw-requirement-deviation.md` | `Review/01` §1~§3 |
| 7 设计收口 | 第三批 4 个文档 agent 写 4 份契约；bridge 文档与 JSON 由主 agent 亲自写 | `design/` 6 份 md（5 契约 + 1 索引）+ `contracts/bridge.json` | `design/README.md` §1 |

## 2 可复制做法

1. **team 并行 + 分域**：4 个调研 agent 各领一域、报告按域落文件，主 agent 只收口一份综合分析，不重复通读全文（`Research/README.md` 文件清单）。
2. **单一事实源**：纪律在 `AGENTS.md`、需求在 `raw-requirement.md`、契约在 `design/`，同一事实只写一处，别处引用不复述（`README.md` §5.2）。
3. **逐字摘录与结论分离**：`Excerpts/` 冻结原文 + 工程 / 绝对路径 / 行号 + 用途，`Research/01`~`05` 写判断；结论改写不伤证据（`Excerpts/README.md` §1）。
4. **偏差审查分离**：`Review/01` 只读审查、只登记不裁决，被审文档一字未改，处置建议仅作选项（`Review/01` §0、§5）。
5. **按域落文件 + 五行头**：每份文档一个主题、一个维护点，读五行头即知「能否改 / 是否过期」（`README.md` §5）；按问题查询的指引链见 §2。

## 3 反模式（本阶段真实踩到）

1. **子会话未完成**：第二批 exp-history 未产出 `Excerpts/01-框架代际.md`，靠回读文件清单发现 5 域只落 4 份，改由用户换模型补（`Excerpts/README.md` 仍标「待产出」）。
2. **摘录 01 缺件**：引用框架代际原文时无快照可回，只能回 `Research/01`，证据链断一层。
3. **双主真源未裁决**：文件头与 G1-01 说「字段真源是设计文档」，G2-09 与 Q-09 说「契约文件为真源」（`raw-requirement.md` `:5,87,214,355`），登记为 `Review/01` D-03 后未裁决，`design/` 只能按临时口径推进。
4. **GitHub 白名单漏配**：Q-07 默认 `web/` `tools/` `contracts/` 走 GitHub，但根 `.gitignore` 白名单不含三者、`ignore.conf` 未排除，导致这些目录既进不了 GitHub 又污染 Plastic（`Review/01` D-02）。
5. **只读标注被重写**：`AGENTS.md` 三处标 `raw-requirement.md`「只读」而文件实际被重写，后续 agent 行为无依据（`Review/01` D-01）。
6. **接口签名与验收冲突**：G1-07 要求 `AssemblyData` 失败返回错误列表，现有 `T AssemblyData<T>(string)` 签名带不出（`Review/01` D-04）。

## 4 现存风险

| 风险 | 现状 | 依据 |
|---|---|---|
| P0 四项未裁决 | D-01~D-04 全未拍板；D-02/D-03/D-04 阻碍设计落地，D-01 影响纪律一致性 | `Review/01` §1、§5 |
| web / tools / contracts 通道未落地 | 白名单漏配且忽略链未同步，Q-07 默认值无法执行 | `Review/01` D-02 |
| `.meta` 未生成 | `Excerpts/`、`Research/`、`design/`、`Review/` 下 md 无配对 `.meta`；本会话按红线未手写 | `Review/01` D-11、`AGENTS.md` §3.7 |
| 未提交 | 调研与文档只落盘，未走 Plastic / GitHub；按 `AGENTS.md` §4 两端回读未完成 | `Research/README.md` 提交说明 |
| 需求引用尚不存在的目录 | `design/` `web/` `tools/` `contracts/` `BuildTools/` 当前不存在，属需求先行正常态但不可当既有事实 | `Review/01` D-13 |

## 5 本阶段结论

调研链已闭合到「契约文档」层，`Research/05` 对 11 问逐条有答复或「未决」标记（`raw-requirement.md` §调研阶段判据）。但本工程仍是骨架态，**没有开发期 / 收尾期成果可复盘**；下一步不是执行实现，而是先关闭 `Review/01` 的 P0 四项、补齐摘录 01、生成 `.meta` 并完成提交。
