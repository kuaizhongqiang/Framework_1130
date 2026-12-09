# ui-mockups 路径总览

读者：AI / 人
类型：索引 + 规划（mockup 的目的、分工、页面矩阵、分阶段路径）
权威：mockup 的路径与退出判据的维护点；令牌以 `tokens.css`、组件以 `components.css` 为准；需求以 `../raw-requirement.md` §UI 界面设计为准
状态：2026-12-01 重做起点；M0~M5 均已交付；M2 逐页重排四批全部完成；web 角色为提案，Q-01 未拍板
依赖：`../raw-requirement.md`、`../Research/06-参考项目页面清单.md`、`../design/bridge.md` §6、`../architecture.md` §1

## 1 这套 mockup 要回答什么

1. Unity 画布与 web 界面在同一屏里各管什么（§2）。
2. 每一类界面面层长什么样、有哪些状态（§3）。
3. 页面读哪份数据、收发哪些桥消息、缺数据时怎么表现（§3 矩阵）。

mockup 只是可评审的静态样张，不是产品 UI，也不代表 Q-01 的归属决策。

## 2 web 的角色（提案，待 Q-01 裁决）

分界一句话：**贴着三维物体的归 Unity；需要读、选、答、记的归 web。**

| web 角色 | 内容 | 对应消息 |
|---|---|---|
| 外壳 | 启动、加载遮罩、错误页、浏览器与 EXE 两种窗口 | `boot.ready` `loading.*` `error.report` |
| 内容 | 目录、单元、知识、图文、结果表格 | 无（读同一份 JSON） |
| 决策 | 开始任务、下一步、暂停、答题提交 | `task.start` `step.next` `app.pause` `command.result` |
| 可观测 | 状态页、EXE 壳、学习记录 | `app` `desktop` `page-records` | M5：已用 `kit.js` 重排；`app` 补齐 7 行降级矩阵并增加消息日志 |
| 持久 | 学习记录与进度，本期只验证写入通路（Q-11） | 规划中 |

web 不做：伪三维标注、DOM 小地图、状态推断、第二份数据副本、拦截三维输入。状态权威在 Unity，web 只显示快照与事实消息（`../architecture.md` §1「产生者不回推」）。

视觉规则随分界走：**web 的面一律是玻璃，Unity 自绘的元素一律硬边、无模糊**。评审时一眼能分出像素归谁。`stage.html` 的“角色透镜”按这条规则逐块标注。

## 3 面层类型与页面矩阵

面层分五类（依据 `../Research/06` §2.1）。现状：第 ① 类已有 9 页，第 ②~⑤ 类缺可评审版式。

| 类 | 面层 | 交付页 | 状态 |
|---|---|---|---|
| 基线 | 角色分工 + 三层结构 | `stage.html` | M1 已交付 |
| ① 整页 | 启动、主菜单、单元、题库、表格、知识、图文、记录 | `page-boot` `page-home` `page-unit` `page-quiz` `page-table` `page-knowledge` `page-doc` `page-records` | M2：舞台占位、评审抽屉、四态链接已补；版式沿用旧稿 |
| 状态 | 四态与降级矩阵（8 类页面 × 4 列） | `page-states` | M2 已交付 |
| ②③ 浮窗与浮条 | 列表、详情、步骤进程、工具、提示、收起胶囊、顶栏、视图控制 | `page-safe` `page-bars` `page-session` `page-float` `page-hud` | M3 已交付；`page-session` `page-float` `page-hud` 已用 `kit.js` 重排 |
| ④⑤ 弹窗与轻反馈 | 二次确认、分页说明、一页一题、首启画质、成绩、Toast、悬停胶囊、操作记录、Tooltip | `page-modal`（弹窗与轻反馈同页，8 类样张） | M4 已交付，含场景介绍大卡与考评结果 |
| ⑥ 助手浮层 | 空态、流式、工具四态、三态确认、截图预览、用量、错误、朗读、知识引用、收起 | `page-assistant` | P8 样张已交付；实现随 P9（HTTP/SSE 见 `design/assistant.md`） |
| ⑦ 本轮任务页 | 封面、启动、加载遮罩、任务菜单、模型展示、步骤演示、知识阅读 | `page-welcome` `page-start` `page-loading` `page-menu` `page-info` `page-training` `page-knowledge-read` | P2 样张：对应 `ui/pages/*.json` 的数据装配；未落地区块按占位卡呈现 |
| 可观测 | 状态页、EXE 壳 | `app` `desktop` | M5 |

每页必须带四张表（放页脚的评审抽屉，不压在产品画面上）：读哪份数据、收发哪些消息、四态（正常 / 加载 / 空 / 失败）、缺素材降级。

## 4 路径规划与退出判据

| 阶段 | 内容 | 退出判据 |
|---|---|---|
| M0 材质基座 | 玻璃材质重做（令牌 + 组件两处） | 全站玻璃只剩一圈 1px 方向性高光；填充 ≤ 50% 不透明，模糊肉眼可见 |
| M1 角色基线 | `stage.html`：同屏标注 web 与 Unity 的归属 | 每块界面都能在表格里查到渲染方、状态权威、数据、消息 |
| M2 整页细化 | 舞台占位、四态矩阵、评审抽屉；逐页版式重排四批（见 §4.1）全部完成 | 门禁 R-FOOT 无提示、R-EMOJI 无命中；每页版式按 web 角色规则重排，四态页内可切换 |
| M3 浮窗与浮条 | 收展规则四条、合屏安全区、多浮窗极限态（`page-safe` 已含实时遮挡检查，自适应规则为提案）；浮条与视图控制见 `page-bars`；旧三页版式重排未做 | 1920×1080 与 1280×720 下无遮挡；收起恢复原状态 |
| M4 弹窗与轻反馈 | 弹窗一屏一个、锁舞台输入；Toast 四态（`page-modal` 已含判定注释；Esc 与叠放规则中后两句为提案） | 阻塞与非阻塞判定与 `Research/06` §1.12 一致 |
| M5 可观测与门禁 | `tools/check-ui.mjs`：9 条规则、负例自检、缺输入必红；状态页与 EXE 壳已重排 | `--self-test` 9/9 检出；全量扫描 `[OK] gate: passed` |

### 4.1 M2 逐页重排批次

| 批次 | 页面 | 重排要点 | 状态 |
|---|---|---|---|
| 1 | `page-session` `page-float` `page-hud` | 1920×1080 设计基准；面板、浮条按 `page-safe` `page-bars` 的锚点落位；四态页内可切换；角色透镜；`page-hud` 可把五层拆开看 | 已交付；浮窗统一收展：步骤进程 / 设备列表 / 详情 / 工具 / 提示均可收起为 240×60 胶囊 |
| 2 | `page-boot` `page-home` `page-unit` | web 为主角：启动页是 Unity 就绪前的唯一界面；主菜单与单元页中 Unity 画布退到右侧预览；四态含空与失败 | 已交付 |
| 3 | `page-quiz` `page-table` `page-knowledge` `page-doc` | 纯 web 内容页：文字层级、长文案、English 态、四态、键盘顺序图 | 已交付 |
| 4 | `page-records` `app` `desktop` | web 的“持久”与“可观测”：本地记录、状态页（7 行降级矩阵、对账、消息日志）、EXE 窗口内的页面 | 已交付 |

第 1 批的共享部分：`kit.js` 负责渲染，样式在 `components.css` 的 `k-*` 段；三页只剩配置，改一处三页同步。`page-safe` `page-bars` `page-modal` 里仍有各自内联的同类样式，后续应并入 `k-*`。

## 5 玻璃材质口径

旧版问题：实线边框、顶部内高光、底部内暗边、上亮下黑的渐变环四层叠加，且填充 74% 不透明，边缘像相框、模糊看不出来。

现口径（`tokens.css` 的 `--glass-*`）：

- 填充 46% 不透明，`backdrop-filter` 取 22px 模糊、150% 饱和、1.12 亮度。
- 边缘只有一圈 1px：光从左上来，左上最亮，沿边衰减，右下留一点反弹光（`--glass-rim`）。
- 投影三层：接触、中距、环境；不带彩色光晕。
- 颗粒层 `--glass-grain` 压住渐变色带，data URI，无外链。
- 背景若没有明暗变化，玻璃就只是灰块；所以舞台占位必须带灯光层次。

## 6 门禁用法

    node Docs/ui-mockups/tools/check-ui.mjs              # 全量扫描，通过输出 [OK] gate: passed
    node Docs/ui-mockups/tools/check-ui.mjs --self-test  # 负例自检

| 规则 | 级别 | 检什么 |
|---|---|---|
| R-EXT | 阻断 | 外链、CDN、远程字体 |
| R-EMOJI | 阻断 | emoji（先解码 HTML 实体再扫，实体写法也躲不过） |
| R-PATH | 阻断 | 本机绝对路径、file 协议 |
| R-TOKEN | 阻断 | `var(--x)` 引用了没有定义的变量（拼错令牌会静默失效） |
| R-BAL | 阻断 | html 标签开闭数不一致 |
| R-REF | 阻断 | 悬空本地引用（链到不存在的页面或文件） |
| R-GLASS | 阻断 | 玻璃填充不透明度 > .55，或组件没用 `--glass-rim` |
| R-JS | 阻断 | `.js` 与页内内联脚本的语法错误 |
| R-FOOT | 提示 | 整页缺“桥消息”页脚标注（已废弃的三页除外） |

退出码：0 通过，1 有阻断项或自检失败，2 缺输入。扫到 0 个文件按红处理，不会假绿。

## 7 未决与风险

| 项 | 说明 |
|---|---|
| Q-01 | web 角色为提案，未裁决前不写入 `raw-requirement.md` |
| 组件名 | `raw-requirement.md` §UI 仍列 v1 组件名，与 `components.css` 不一致，需负责人同批回写 |
| 令牌重复 | `tokens.css` 的深色值在 `:root` 与 `.on-stage` 写了两份，应改为单份 |
| 旧文件 | `stage-valve.svg` 已无页面引用，可在负责人确认后删除 |
| 验证 | 玻璃观感已由负责人确认；`page-safe` `page-bars` `page-modal` 及评审抽屉尚未做浏览器回归 |
| 门禁接入 | 本门禁独立运行；是否并入项目单一入口 `.github/scripts/check.mjs` 待负责人决定 |
| 废弃页 | `page-browse` `page-static` `page-stepped` 为已废弃占位，可在确认后删除 |
