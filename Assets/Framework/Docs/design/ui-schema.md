# UI 数据结构契约（ui-schema）

读者：AI / 人
类型：字段级契约真源（UI 数据布局、字段、引用规则与校验级别）
权威：`ui/app.json` 与 `ui/pages/<pageId>.json` 的字段名、类型、必填性、引用规则与校验级别只在本文件定义；web 侧类型与校验器、构建期校验脚本必须同批改（C-06）
状态：2026-12-09 建立（P1）；字段来源为 `2026-12-09-web-ui-redesign-plan.md` §3 的评审稿
依赖：`data-schema.md`（业务数据与内容表）、`step-demo.md` §6（内容表字段）、`../DECISION.md` `D-20261209-01`（three 依赖与模型入库）、`../raw-requirement.md`

---

## 1 一句话分工

| 层 | 回答什么 | 不回答什么 |
|---|---|---|
| `ui/app.json` | 站点壳：进哪页、返回哪页、允许哪些三维 provider、加载分几段 | 任何页面内容 |
| `ui/pages/<pageId>.json` | 这个页面由哪些区块、按什么区域、什么条件装配 | 正文、题面、数值（都在内容表或 sidecar） |
| `content/<clipId>.json` | 正文、图、题、模型/视频登记 | 页面结构 |

一句话：**页面描述"怎么装"，内容描述"装什么"**。页面里不出现中文正文，只出现 `*Key`、id、枚举与数值。

---

## 2 文件布局

```
Assets/StreamingAssets/Config/
├─ manifest.json                数据清单（生成物，不手写）
├─ ui/
│  ├─ app.json                  壳级数据（§3）
│  └─ pages/<pageId>.json       页面数据（§4），文件名 = 内部 id
├─ content/<clipId>.json        内容表（字段真源在 data-schema.md §4.7 与 step-demo.md §6）
├─ clips/<clipId>.json          资源与任务条目（data-schema.md §4.4）
├─ catalog.json                 clip 索引（data-schema.md §4.3）
├─ task-types.json              任务类型目录（data-schema.md §4.2）
└─ i18n/<lang>.json             文案 key → 文本（data-schema.md §4.6）
```

- 所有文件顶层必须有 `schemaVersion`，当前值 `1`；不匹配整份拒绝（`data-schema.md` §3）。
- `ui/pages/<pageId>.json` 的文件名必须等于内部 `id`（对齐 G1-02）。
- `manifest.json` 不得把自己列进 `files[]`，也不列 `*.meta`（生成脚本保证，见 §7）。

---

## 3 `ui/app.json`

| 字段 | 类型 | 必填 | 约束 |
|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1` |
| `id` | string | 是 | 固定 `"framework.ui.app"` |
| `titleKey` | string | 是 | 文案 key，必须能在 `i18n/<lang>.json` 解析 |
| `titleEn` | string | 否 | 纯 ASCII 展示名（封面英文行），不是 key |
| `locale.default` | string | 是 | 如 `"zh-CN"` |
| `locale.fallback` | string | 是 | 如 `"zh-CN"` |
| `theme.default` | string | 是 | `"dark"` / `"light"`，与 `index.html` 的 `data-theme` 取值一致 |
| `theme.allowToggle` | bool | 是 | 是否显示主题开关 |
| `nav` | array | 是 | 元素 `{id, labelKey, pageId, iconId?}`；`pageId` 悬空为 Fatal |
| `flow.entry` | string | 是 | 根路径入口页 id，当前 `"welcome"` |
| `flow.entrySecond` | string | 是 | `welcome` 的下一步，当前 `"start"` |
| `flow.home` | string | 是 | 「返回」目标，当前 `"menu"` |
| `flow.afterLoading` | string | 是 | 遮罩结束后的落点，当前 `"menu"` |
| `loading.steps` | array | 是 | 默认 `["data","ui"]`；`"stage"` 只在 `preload` 非空时允许 |
| `loading.preload` | array | 否 | 允许 `"three-chunk"` / `"env"`；**不含模型**（模型归页面） |
| `loading.minVisibleMs` | int | 是 | 遮罩最短可见时长（默认 `450`） |
| `loading.timeoutMs` | int | 是 | 整段加载超时（默认 `20000`） |
| `stage.providers` | array | 是 | 允许值 `"three"` / `"unity"` / `"none"` |
| `stage.environmentUrl` | string | 否 | IBL 环境图相对路径（相对站点根），如 `"env/studio-white-umbrella.hdr"` |
| `features.assistant` | bool | 是 | 是否挂助手浮层 |
| `features.bridge` | bool | 是 | 是否允许桥通信 |

---

## 4 `ui/pages/<pageId>.json`

| 字段 | 类型 | 必填 | 约束 |
|---|---|---|---|
| `schemaVersion` | int | 是 | `= 1` |
| `id` | string | 是 | 点号分层小写，每段 `[a-z][a-z0-9_]*`；**必须等于文件名** |
| `kind` | string | 是 | `"welcome"` / `"start"` / `"loading"` / `"menu"` / `"info"` / `"training"` / `"knowledge"`；未知 kind → 占位页（Degrade） |
| `layout` | string | 是 | `"stage"`（底图 + 区域栅格）/ `"doc"`（滚动文档）/ `"center"`（单卡居中） |
| `titleKey` | string | 是 | 文案 key |
| `subtitleKey` | string | 否 | 文案 key |
| `stage` | object | 否 | `{provider, assetId?, clipId?}`；`provider` 不在 `app.stage.providers` 内为 Fatal |
| `hero` | object | 否 | `{imageId, blurStates?: {loading, ready, enter}}`；仅 `kind="start"` 使用 |
| `blocks` | array | 是 | 非空；元素见 §5 |

`blocks[]` 元素：

| 字段 | 类型 | 必填 | 约束 |
|---|---|---|---|
| `id` | string | 是 | 页内唯一 |
| `type` | string | 是 | §5 开集之一；未知 → 占位卡（Degrade） |
| `region` | string | 否 | `top` / `left` / `right` / `center` / `bottom` / `dock`；`layout` 非 `stage` 时忽略 |
| `props` | object | 是 | 组件私有；只允许 `*Key` / id / 枚举 / 数值 / `valueFrom` / `contentRef` |
| `when` | object | 否 | `{status?, minWidth?, providerIn?}`；语义是**交集**，不提供表达式。三个键运行期全部生效（P7 起）：`status` 比对页面状态，`minWidth` 比对视口宽度，`providerIn` 比对页面 `stage.provider` |

---

## 5 `blocks[].type` 开集

第一版只收下面这些；其余组件（`model-tree` / `step-rail` / `quiz-panel` 等）随 P3 / P4 追加时要先改本节。

| type | props 契约 | 说明 |
|---|---|---|
| `page-header` | `titleKey`, `subtitleKey?`, `chips?: string[]`, `back?: "home"|"menu"|"welcome"`, `backLabelKey?` | 顶栏；`back` 决定返回目标 |
| `brand-card` | `titleKey`, `taglineKey`, `items?: [{index,titleKey,descKey}]` | 封面单卡 |
| `hero-title` | `kickerKey`, `titleKey`, `emKey?`, `leadKey?` | start 页标题组 |
| `kv-list` | `rows: [{labelKey, valueKey?, valueFrom?}]` | `labelKey` / `valueKey` 都是文案 key；数值与构建戳用 `valueFrom`，**不得**写进 i18n |
| `action-row` | `actions: [{id, labelKey, nav?, enabledWhen?: {status?: string[]}}]` | 按钮组 |
| `task-preview` | `items: [{index, titleKey, pageId}]` | start 页任务预告：点击**展开**该页 `descKey`（`aria-expanded`），**不导航** |
| `progress-steps` | `steps?: string[]` | 进度条组；每段一条真实进度（`data` = 已完成文件数，`ui` = 首屏），并显示总耗时 |
| `error-panel` | `codeFrom?: "session.reason" \| "unity.reason" \| "model.reason"` | 失败面板；前缀随来源（`E_DATA_*` / `E_UNITY_*` / `E_MODEL_*`），必须带文件与错误码 |
| `card-grid` | `items: [{pageId, titleKey, descKey, contentRef?: {clipId, imageId}, enabled?: bool}]` | 菜单卡片：`k-cd` 结构（96px `k-cv` 封面 + 文案）；`contentRef` 命中 `images[]` 时封面用图，否则序号占位；`enabled: false` 置灰不可点 |
| `stat-grid` | `rows: [{labelKey, valueFrom}]` | 统计块；数值来自数据，不来自 i18n |

以下 type 已登记但**渲染尚未落地**（P3 / P4 / P5）。落地前 `render.ts` 统一输出占位卡（Degrade），不白屏、不报 Fatal：

| type | props 契约 | 落地批次 |
|---|---|---|
| `model-tree` | `assetIds: string[]`；容器 `k-sd`，项 `k-us` + `data-node`；选中项由页面传 `activeAssetId`，渲染 `aria-current="true"` | P3 |
| `model-toolbar` | `actions: string[]`（枚举 `fit` / `wire` / `reset`） | P3 |
| `step-rail` | `clipId` | P4 |
| `step-panel` | 无私有 props（`hud.panel.show` 驱动）；`imageId` 由消息携带，缺图渲染 `k-dfig` 占位 + 图注（issue #85） | P4 |
| `subtitle` | 无私有 props；优先显示 `texts[]` 中与 `displayId` 同名 key 的标题，缺省回退 `displayId` | P4 |
| `quiz-panel` | 无私有 props（`quiz.show` 驱动） | P4 |
| `subtitle` | 无私有 props（`step.enter` 驱动） | P4 |
| `tree` | `{clipId, itemKeys?: string[]}`；`itemKeys` 指向该内容表 `texts[].key`，省略则列出全部 | P5 |
| `article` | `{clipId, textKeys: string[]}`；`textKeys` 指向**内容表** `texts[].key`，不是 i18n key；正文可带 `texts[].blocks[]`（`note` / `list` / `table` 三种行内块） | P5 |
| `media-figure` | `{clipId, imageId, captionKey?}`；`imageId` 指向 `images[].id` | P5 |
| `gallery` | `{clipId, imageIds: string[]}`；`imageIds` 指向 `images[].id` | P5 |
| `video` | `{clipId, videoId, posterImageId?}`；`videoId` 指向 `videos[].id`（`posterImageId` 指向 `images[].id`）；**自绘控件**（播放/进度/静音/全屏），不用原生 `controls`；失败保留 poster + 徽标 | P5 |

> P5 的五个 type 都从**内容表**取正文与媒体（`content/<clipId>.json` 的 `texts[]` / `images[]` / `videos[]`），`clipId` 必须与该内容表的 `clipId` 字段相等。媒体文件缺失（404）不是 Fatal：渲染占位并给文案，见 §7 降级行。

`valueFrom` 是**受限枚举**（不开放表达式）：`"build.stamp"` / `"app.titleEn"` / `"catalog.clips"` / `"clip.<clipId>.totalSteps"` / `"content.<clipId>.texts"` / `"sidecar.<assetId>.triangles"` / `"sidecar.<assetId>.bounds"` / `"sidecar.<assetId>.materials"`。不在枚举内为 Fatal。

`sidecar.active.*` 是保留字：跟随页面当前选中的资产（`activeAssetId`），批处理多件模型时用它，而不是把某个 assetId 写死在页面里。

---

## 6 引用规则

1. **文案用 key**：所有 `*Key` 字段必须是 `i18n/<lang>.json` 中存在的 key；悬空为 Fatal（对齐 G1-08）。
2. **数值不进 i18n**：三角面数、步骤数、版本戳一律走 `valueFrom`，由页面从数据/ sidecar 取。
3. **图片用 `contentRef`**：`{clipId, imageId}` 指向 `content/<clipId>.json` 的 `images[].id`；悬空为 Fatal。
4. **页面不跨文件复制正文**：正文只在内容表；页面只存 key 与 id。
5. **`nav` / `pageId` 必须命中 `ui/pages/` 的文件名集合**；未落地页可先用 `enabledKey` 置灰，但 id 必须存在于页面集合。
6. **未知 `type` / `kind` 降级不白屏**：渲染占位卡 + `[WARN]` 日志，不静默丢弃（对齐 G1-04 开集口径）。

---

## 7 校验规则

错误格式沿用 `data-schema.md` §6：`<文件>#<JSON 指针>`，级别 `Fatal` / `Degrade`。

| # | 校验项 | 级别 | 位置示例 |
|---|---|---|---|
| 1 | `schemaVersion` 缺失 / 非 int / ≠ 1 | Fatal | `ui/app.json#/schemaVersion` |
| 2 | `id` 与文件名不一致 | Fatal | `ui/pages/info.models.json#/id` |
| 3 | `layout` / `kind` 不在枚举 | Fatal | `ui/pages/x.json#/layout` |
| 4 | `blocks` 缺失或为空 | Fatal | `ui/pages/x.json#/blocks` |
| 5 | `blocks[].type` 未知 | Degrade | `ui/pages/x.json#/blocks/2/type` |
| 6 | `stage.provider` 不在 `app.stage.providers` | Fatal | `ui/pages/x.json#/stage/provider` |
| 7 | `nav[].pageId` / `card-grid.items[].pageId` 悬空 | Fatal | `ui/app.json#/nav/0/pageId` |
| 8 | `valueFrom` 不在受限枚举 | Fatal | `ui/pages/x.json#/blocks/1/props/rows/0/valueFrom` |
| 9 | 文案 key 悬空 | Fatal | `ui/pages/x.json#/blocks/0/props/titleKey` |
| 10 | `contentRef` 悬空（clipId 或 imageId 不存在） | Fatal | `ui/pages/menu.json#/blocks/1/props/items/0/contentRef` |
| 11 | `manifest.files` 与 `Config/` 的 json 集合不等 | Fatal（构建期） | `manifest.json#/files` |
| 12 | `manifest.files[].sha256` 与实际文件不符 | Fatal（构建期） | `manifest.json#/files/<i>/sha256` |

三层同批（构建期 `tools/data/check-config.mjs`、web 运行期 `ui-schema/loader.ts`、vitest 单测），结论必须一致（`data-schema.md` §8 的纪律）。

---

## 8 与既有契约的边界

| 关注点 | 真源 | 本文件做什么 |
|---|---|---|
| 业务数据（catalog / clips / content / i18n / manifest） | `data-schema.md` | 只引用，不复述字段 |
| 内容表字段（texts / images / quizzes / models / videos） | `data-schema.md` §4.7、`step-demo.md` §6 | 只规定"页面怎么引用" |
| 桥消息 | `design/bridge.md` + `contracts/bridge.json` | 不涉及 |
| 令牌与组件类名 | `ui-mockups/tokens.css` / `components.css` | 只规定 `blocks[].type` 与组件类名的映射 |

**不做的事**：本文件不定义 CSS、不定义桥消息、不定义业务数据字段；也不做"页面可编程"（`when` 只有交集语义，没有表达式）。

---

## 9 延后项

| 项 | 现状 | 何时处理 |
|---|---|---|
| `model-tree` / `model-toolbar` / `step-rail` / `step-panel` / `quiz-panel` / `subtitle` / `gallery` / `video` / `media-figure` / `article` / `tree` | 全部已落地（P3 / P4 / P5），`when` 三键均生效 | 已关闭 |
| `?view=` 深链 | 视图 id 与页面 id 都接受（`?view=info.models` 等价 `?view=info`） | 已关闭 |
| `app.nav[]` | **运行期零效果**：没有任何视图渲染它，菜单卡片来自 `ui/pages/menu.json` 的 `card-grid`；`loader` / `check-config` 只做 `pageId` 悬空校验 | 需要顶部导航栏时再实现，或从 §3.2 必填表降级为可选 |
| `app.flow.entrySecond` / `home` / `afterLoading` | **声明性字段**：实际跳转由页面 JSON 的 `nav` 决定；`flow.entry` 已生效（首屏落点读数据） | 若要由数据统一控制跳转，需把这些键接入 `page.ts` 的 `data-nav` 解析 |
| `app.loading.preload` | 已生效：`three-chunk` 动态 `import`、`env` 预取环境图；**不预载 glb** | 已关闭（默认 `[]`，按需开启） |
| Unity 侧 `Validate` / EditMode 断言 | 本轮只做构建期 + web 运行期两层 | 延后到 Unity 消费 `models[]` / `videos[]` 的批次（见 `D-20261209-01`） |
| 遗留页 `session` / `unit` / `quiz` | **已停用**：渲染「已停用」说明并指向 training / menu，且不再触发 Unity 下载（`flow.needsUnity` 只剩 training；issue #84） | 若将来恢复，需同时决定 layout 与 canvas 可见性，二者必须一致 |
