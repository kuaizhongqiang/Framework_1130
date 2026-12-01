# SUMMARY —— 阶段性总结（非收尾版）

读者：负责人 / 后续 agent
类型：总结（阶段性，非收尾版）
权威：本工程「阶段成果与可抄做法」的归纳点；事实与证据以 `Research/`、`raw-requirement.md`、`Review/01`、`design/` 为准
状态：2026-11-30 阶段性总结；覆盖调研 + 需求重写 + 设计文档阶段，工程尚未实现，**不是项目收尾总结**
依赖：`AGENTS.md`、`RETRO.md`、`AGENT-REVIEW.md`、`DECISION.md`

> 一句话定位：本文是「调研 + 需求重写 + 设计文档」阶段的总结，不是项目收尾总结。工程处于骨架态，7 个管理器与 `IData` 均为占位，三大目标基础设施未落地（`Research/05` §1），本阶段没有任何开发期 / 收尾期成果可记。

## 0 阶段定位

- 已完成：调研 → 需求重写 → 偏差审查 → 设计契约收口。
- 未完成：P0 四项裁决、摘录 01、`.meta` 生成、提交、实现阶段五步。
- 因此本文不列「做完的功能」与「工时 / 人日」，只列文档产物与可抄做法。

## 1 已有成果清单

| 类别 | 成果 | 依据 |
|---|---|---|
| 纪律 | `AGENTS.md`（唯一手册、17 条红线、路由、命令、未闭合项）；`CODEBUDDY.md` 仅指针。验收口径已迁 `acceptance.md` | `AGENTS.md` §1/§2/§3/§4/§5/§6 |
| 调研 | `Research/00`~`05` 共 7 份 md；`Excerpts/` 索引 + `02`~`05` 四份（5 域缺 `01`） | `Research/README.md`、`Excerpts/README.md` |
| 需求 | `raw-requirement.md` 重写版：G1/G2/G3、C-01~C-09、Q-01~Q-13、AC-1~AC-7、九阶段（2026-11-30 调整） | 文件状态行与正文 |
| 偏差 | `Review/01-raw-requirement-deviation.md`：P0 四项、P1 五项、P2 四项 + 正面确认 | `Review/01` §1~§4 |
| 设计 | `design/` 6 份 md（5 契约 + 1 索引）+ `contracts/bridge.json`（18 条消息 / 7 种 kind） | `design/README.md` §1 |
| 本轮文档 | `DECISION.md` / `RETRO.md` / `AGENT-REVIEW.md` / `SUMMARY.md` 四份骨架 | 本目录；`architecture.md` 已存在，`overview.md` / `structure.md` / `repo.md` 见文档地图 |

## 2 坑与最有效解法

| 坑 | 最有效解法（一句） |
|---|---|
| D-01 只读标注与重写冲突 | 保留重写事实并登记偏差，待负责人裁决是否追认授权例外。 |
| D-02 GitHub 白名单漏配 `web/` `tools/` `contracts/` | 先登记通道契约变更，拍板后同批改 `.gitignore` 与 `ignore.conf`。 |
| D-03 字段真源双主 | 择一为机器可读契约文件，设计文档只做人类可读说明并由门禁比对一致性（待裁决）。 |
| D-04 `AssemblyData` 签名带不出错误列表 | 保留四方法原签名，另增带 `ValidationReport` 的详细校验（待裁决）。 |
| exp-history 未产出摘录 01 | 回读文件清单发现缺件，换模型补，不把缺件当完成。 |
| 新增 md 无 `.meta` | 文档先落盘、不手写，待 Unity / MCP `refresh_unity` 触发生成。 |
| 本轮产物已提交 | 按当时口径先 Plastic（`cs:4`/`cs:5`）后 GitHub（PR #5 合并）；现行口径已改为先 GitHub 再 Plastic（`DECISION.md` D-20261130-06）。 |

## 3 八条可抄做法

1. **单手册多指针**：唯一手册 `AGENTS.md` 承载纪律与索引，`CODEBUDDY.md` / `CLAUDE.md` 只写指针，事实只写一处。
2. **调研 team 分域**：4 人并行各领一域、报告按域落文件，主 agent 只收口，不重复读全文。
3. **逐字摘录**：`Excerpts/` 冻结原文 + 出处 + 用途，与 `Research/` 的归纳结论分离。
4. **偏差审查分离**：`Review/` 只读登记、不裁决、不改被审文档。
5. **契约先于实现**：字段 / 键名 / 消息表先落 `design/` 与 `contracts/bridge.json`，Unity 与 web 同批改。
6. **台账走 GitHub**：`TODO` / `ROADMAP` / `RECORD` 不建本地 md，用 issue / milestone / PR 替代。
7. **默认标待裁决**：Q-01~Q-13 与 P0 四项未拍板前写默认值并标「待裁决」，不写成既定事实。
8. **按域落文件**：每份文档一个主题、一个维护点，先在文档地图登记再写正文。

## 4 量化基线（2026-11-30 实测，`Assets/Framework/Docs/`）

| 项 | 数值 | 口径 |
|---|---|---|
| md 文档 | 28 份 / 约 575 KB（589191 字节），另 1 份 `.meta`（`raw-requirement.md.meta`） | `Get-ChildItem -Recurse -File` 实算，含本轮新增 6 份 |
| `Research/` | 7 份 / 216874 字节（约 212 KB） | `00`~`05` + `README.md` |
| `Excerpts/` | 5 份 / 178336 字节（约 174 KB）；`01-框架代际.md` 缺件 | `README.md` + `02`~`05` |
| `design/` | 6 份 / 85149 字节（约 83 KB）；5 契约 + 1 索引 | 文件清单 |
| `Review/` | 1 份 / 10288 字节 | 偏差审查 |
| 本轮新增 | `DECISION.md` / `RETRO.md` / `AGENT-REVIEW.md` / `SUMMARY.md` / `overview.md` / `structure.md` 六份 | 逐文件字节 |
| 体量前三 | `Excerpts/03-web桥与资产.md` 70168、`Research/04-已知坑与未决项.md` 61886、`Research/03-参考项目-web通讯与资产.md` 50108 字节 | 逐文件字节 |
| 需求条目 | G1 13 条 / G2 13 条 / G3 13 条；C-01~C-09；Q-01~Q-13；AC-1~AC-7 | `raw-requirement.md` |
| 偏差条目 | P0 4 / P1 5 / P2 4 | `Review/01` §1~§3 |

不编造工时 / 人日；本阶段无可计的开发提交与验收实测。

## 5 下一步（按依赖顺序，不自行执行）

1. **P0 四项裁决**（`Review/01` D-01~D-04）→ 回写 `raw-requirement.md`，属纪律的同步回写 `AGENTS.md`。
2. **补 `Excerpts/01-框架代际.md`**（exp-history 未产出，由用户换模型补）。
3. **`.meta` 生成**：`Excerpts/` `Research/` `design/` `Review/` 下新增 md 由 Unity / MCP `refresh_unity` 触发生成，不手写。
4. **提交**：本轮已按当时口径完成（Plastic `cs:4`/`cs:5`，GitHub PR #5 merged）；现行 `AGENTS.md` §4 顺序为**先 GitHub → 再 Plastic**（`DECISION.md` D-20261130-06），下次按此执行。
5. **按需求阶段实现**：基础设施 → UI 界面设计 → web 壳的开发 → G1/G2 本地部分 → web unity 集成调试 → G3 → 样例与总验收（`raw-requirement.md` §实现阶段，九阶段）。
