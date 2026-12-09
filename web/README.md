# web 宿主工程

Vite + TypeScript。页面只呈现，不判对错：判定在 Unity，数据只有一份。

## 运行

```powershell
cd web
npm install          # 首次
npm run dev          # http://127.0.0.1:5183/
npm run typecheck
npm test
npm run build        # tsc --noEmit && vite build
```

`predev` / `prebuild` 会先跑 `check:config` 与 `gen:manifest --check`：数据文件改了却忘记重跑
`node tools/data/gen-manifest.mjs`，开发期就红，不等 CI。

## 深链

`?view=` 同时接受**视图 id** 与**页面 id**（页面 id 见 `Assets/StreamingAssets/Config/ui/pages/`）：

| 链接 | 落点 |
|---|---|
| `/?view=welcome` | 封面 |
| `/?view=start` | 启动（主视觉 + 数据加载进度） |
| `/?view=menu` | 任务菜单 |
| `/?view=info.models` | 模型展示（等价 `?view=info`） |
| `/?view=training.crane` | 步骤演示（等价 `?view=training`） |
| `/?view=knowledge.list` / `?view=knowledge.article` | 知识目录 / 正文 |
| `/?state=failed` | 验收钩子：直接渲染失败页，不启动 Unity |

优先级：`?state=` > `?view=` > `flow.entry`（`Assets/StreamingAssets/Config/ui/app.json`）。

## 新增一页要动三处

1. `src/views/view.ts` 的 `ViewId` 联合类型；
2. `src/app/flow.ts` 的 `LAYOUTS`（`Record<ViewId, PageLayout>`，漏写会编译报错）；
3. `src/views/index.ts` 的 `REGISTRY`。

页面内容不进代码：写 `Config/ui/pages/<pageId>.json`，文案进 `Config/i18n/zh-CN.json`，
正文与媒体进 `Config/content/<clipId>.json`。字段真源是
`Assets/Framework/Docs/design/ui-schema.md`。

## 目录

```
src/app/       壳（shell）与路由（flow）
src/views/     页面；page.ts 是数据驱动页面的共享入口，training-state.ts 是步骤机纯函数
src/ui-schema/ 契约类型、加载校验（loader）、blocks 渲染（render）、渲染环境（env）
src/stage/     three 视口与 sidecar 后挂贴图（懒加载块，仅 info 页 import）
src/data/      manifest 驱动的全量数据加载
src/unity/     Unity 装载、桥、CLI 代理
src/stores/    会话状态与 UI 数据状态（两者故意分开）
src/styles/    tokens → base → components → layout → views → app
```

## 舞台所有权（不要破坏）

- `#unity-canvas` 归应用级 `.fw-stage` 常驻：切页只切 `visibility`，**永不 remove**；
- `.fw-three-host` 归 info 页：进入时创建，离开时 `dispose()`（含 `forceContextLoss`）并移除；
- `go()` 只对 `flow.needsUnity()` 列出的页面启动 Unity（training / session / quiz / unit）。

## 数据与模型

- 唯一真源：`Assets/StreamingAssets/Config/`；`manifest.json` 由脚本生成，不手改；
- 模型：`Assets/Art/Models/src/*.fbx`（Unity 侧源）→ `web/public/models/*.glb` + sidecar + 贴图（网页侧）；
- 媒体：`web/public/media/`（启动底图、知识页图片）；缺失时页面走占位，不白屏。
