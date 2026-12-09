# 步骤内容与编辑模型（预制体结构 + 内容表）

读者：AI / 人
类型：契约事实源（结构、组件字段、装配规则、内容表、编辑流程、相机两模式）
权威：本文件定义「步骤结构放哪、引用怎么绑、内容放哪、怎么编辑」；运行期语义在 `steps.md`，字段级数据契约在 `data-schema.md`
状态：2026-12-07 建立（M3 落地后回写；替代 `data-schema.md` §4.4 的 `steps[]` 形态）
依赖：`steps.md`（状态机）、`data-schema.md`（内容表字段）、`bridge.md`（外发消息）、`../DECISION.md`

---

## 1 一句话分工

| 放预制体（Inspector，Unity 引用） | 放内容表 JSON（可批量改、web 可读） |
|---|---|
| 进程/步骤的层级与顺序 | 步骤标题、正文、提示文案（key → 文本） |
| 显隐槽的对象引用、动画槽的 Animator/状态、机位引用 | 题目内容（题干、选项、答案） |
| 延迟时间（`waitSeconds`）、条件目标（Collider / InteractiveBase） | — |
| 数据 id（`titleKey` / `panelId` / `contentId` / `imageId` / `questionId` / `iconId`） | 这些 id 对应的**内容** |

一句话：**prefab 存「是什么、指哪、多久」，JSON 存「显示什么字、出什么题」**。

---

## 2 落点（无 demo 专用程序集）

| 内容 | 路径 | 程序集 |
|---|---|---|
| 进程/步骤组件 | `Commen/Steps/Components/` | `Framework.Commen` |
| 装配器 + 条件 provider | `Commen/Steps/Binding/` | `Framework.Commen` |
| 动作槽实现 | `Commen/Steps/Actions/` | `Framework.Commen` |
| 定义类型 | `Commen/Steps/Definitions/` | `Framework.Commen` |
| Editor 工具 | `Assets/Editor/StepSystem/` | `Framework.Editor` |
| 生成的资产（prefab / anim / controller / spec） | `Assets/Framework/Steps/` | — |
| 内容表 | `Assets/StreamingAssets/Config/content/<clipId>.json` | — |

`Framework.Commen` 因此新增 `Unity.Cinemachine` 引用（机位动作槽需要）；`Models` / `Components` 仍不依赖 `Commen`。

---

## 3 预制体结构约定

```
Clip_<clipId>.prefab
 ├─ Model/            器物（基础几何体或模型）
 ├─ CameraShots/      虚拟相机（可嵌套 prefab）
 └─ ProcessUnits/     Process_XX（StepProcessUnit）
      └─ Step_YY      （StepUnit）

```

| 规则 | 说明 |
|---|---|
| 采集只看直接子物体 | `ProcessUnits` 的直接子物体取 `StepProcessUnit`；进程的直接子物体取 `StepUnit` |
| 顺序 = `childIndex` | 拖动层级即改流程；中间插入空物体不会让后续步骤错位（按 childIndex 排序，不是按命中序号） |
| 未挂组件的子物体忽略 | 但仍占位排序 |
| 含未激活节点 | `SetActive(false)` 的步骤也要登记，否则跳转找不到 |
| 展示 id 不可编辑 | 运行时/编辑期由 `StepBinder.BuildDisplayId(clipId, p, s)` 派生：`<clipId>.pNN.sMM` |

---

## 4 组件字段

### 4.1 `StepProcessUnit`

| 字段 | 说明 |
|---|---|
| `processId` | 点号分层小写 key（如 `p01`），本 clip 内唯一 |
| `titleKey` | 进程标题文案 key（可空） |

### 4.2 `StepUnit`

| 组 | 字段 | 说明 |
|---|---|---|
| 条件 | `kind` / `titleKey` / `waitSeconds` | `kind` 是条件类型（开集）；`waitSeconds` 仅 `observe` |
| 显隐 | `showOnEnter` / `hideOnEnter` / `showOnExit` / `hideOnExit` | `GameObject[]`，元素数不限 |
| 动画 | `playOnEnter` / `playOnExit` | `StepAnimClip[]`（Animator + 状态名） |
| 相机 | `cameraShot` / `waitCameraFinish` | 该步激活的机位 |
| 数据 id | `panelId` / `contentId` / `imageId` / `questionId` / `iconId` | 只存 id，内容在内容表 |
| 条件目标 | `clickTarget` / `dragSource` / `dragTarget`（三者均为 `InteractiveBase`）/ `areaTrigger`(`Collider`) / `areaPlayer`(`CharacterController`) | 按 `kind` 取用；拾取统一由 `InteractiveManager.PickInteractive()` 提供，条件不自己射线 |

扩展点：`StepUnit.SupportsKind` / `CreateCustomCondition` 是虚拟方法，M4/M5 的交互条件可派生组件提供实例。

---

## 5 装配与校验分工

```
StepBinder.Bind(clipId, container) → StepBindingResult { Processes, Units, ProcessUnits, Report }
```

| 层 | 谁校验 | 内容 |
|---|---|---|
| 引用级 | `StepBinder` | 缺 `clickTarget` / `dragSource+Target` / `areaTrigger+Player` / `panelId+contentId` / `questionId` / `iconId`、缺进程、进程空 |
| 结构级 | `StepValidator` | 进程/步骤非空、`processId` 唯一、`kind` 可创建、`titleKey` 形态、`waitSeconds > 0`、重复装载 |
| 悬空文案/题目 | 宿主（M4+，需读内容表） | `titleKey` / `contentId` / `questionId` 在内容表里存在 |

装配结果直接交给 `StepRunner`；条件由 `StepUnitConditionProvider` 创建（组件优先，回落注册表）。

---

## 6 内容表（`StreamingAssets/Config/content/<clipId>.json`）

```json
{
  "schemaVersion": 1,
  "clipId": "crane",
  "texts": [
    { "key": "crane.p01.intro", "title": "阀门检修", "body": "观察设备外观，确认无泄漏。" }
  ],
  "images": [ { "id": "valve_structure", "src": "media/crane/valve_structure.png", "captionKey": "kb.caption.tool" } ],
  "quizzes": [
    { "id": "q1", "stem": "开启阀门前应先做什么？",
      "options": [ { "key": "a", "text": "泄压" }, { "key": "b", "text": "直接拧手轮" } ],
      "answers": ["a"] }
  ],
  "videos": [ { "id": "clip1", "src": "media/crane/clip-01.mp4", "posterImageId": "valve_structure" } ],
  "models": [ { "id": "model.valve", "src": "models/valve.glb", "sidecar": "models/valve.json" } ]
}
```

- **数组而不是字典**：`JsonUtility` 不能反序列化 `Dictionary`；本期不引 Newtonsoft（Q-06 未决）。
- 一条消息只带 id（`panelId` / `contentId` / `questionId`），正文由 web 自己读同一份内容表（参考工程铁律，见 `bridge.md` §6 注）。
- 中文只出现在内容表的 value 里，key 必须合 `key-naming.md` 形态。
- **文件名等于 `clipId`**（`data-schema.md` G1-02 / §4.7）；字段级真源在 §4.7，本节只给 steps 场景的用法。
- `images[].src` / `videos[].src` 是**站点相对路径**（`web/public/` 根），媒体缺失在 web 侧降级，不是 Fatal。
- `models[]` 只登记 id 与两个路径；材质、贴图、包围盒在 sidecar（`web/public/models/<slug>.json`）。

---

## 7 编辑流程

1. 改 `Assets/Framework/Steps/Specs/<clipId>.spec.json`（唯一结构真源）。
2. 菜单 `Tools/Step System/Import <Clip> Spec`（`StepSpecImporter`）→ 重建 `Clip_<clipId>.prefab`（**先删后建，生成物上不要手改**）。
3. 日常微调：`StepUnitEditor`（按 `kind` 动态显隐字段、只读展示派生 id、`校验本步引用`）。
4. 整棵树校验：`StepProcessUnitEditor` 的 `校验整棵树`（引用级 + 结构级一起报）。
5. 触发方式：编辑器菜单或 MCP `execute_menu_item`；不手编场景/预制体 YAML。

---

## 8 相机两模式

| 模式 | 用途 | 做法 |
|---|---|---|
| A 动画镜头 | 步骤里的规定视角（不可操控） | `CinemachineCamera` **不挂任何 Position/Rotation Control**（被动相机）+ 自身 Animator 播 clip；Brain 用 `Cut, 0` |
| B FPS | `fps` 步骤段 | 第二台 `CinemachineCamera` Follow/LookAt 指向胶囊体 CameraTarget；脚本只写 target，不写 vcam 与 MainCamera |

切换：`SetActive` 开关机位（同一时刻只一台活跃）+ Brain `DefaultBlend = Cut`。**不使用 Blend 过渡**。
「动画驱动被动相机」已实测（2026-12-07，`Camera.main` 与 vcam 姿态逐帧一致）。

### 8.1 代码落点

| 能力 | 落点 | 说明 |
|---|---|---|
| 相机本体 / 机位登记与互斥 / Cut 兜底 / 模式 | `Commen/Managers/CameraManager.cs` | 实现 `ICameraModeService`；`SetActiveShot` 只留一台活跃；`EnsureCutBlend` 幂等 |
| 输入控制器基类 | `Components/Input/InputControllerBase.cs` | 实现 `IInputControllerSwitch`；自注册、`IsActive` 语义、`Transport` 抽象、**滚轮 FOV 缩放**（惯性 0.15s + 移动时自动恢复默认） |
| 聚焦环绕（基座） | `Components/Camera/FocusRotationControl.cs` | 右键拖拽环绕（带惯性）、滚轮缩放、双击复位、`SetTarget` 切目标；**步骤不引用** |
| 轨道数学 | `Components/Camera/OrbitMath.cs` | `TryFromPosition` / `Position` / `LookRotation` 三者互逆，纯函数可测 |
| 第一人称控制器 | `Components/Input/FpsInputController.cs` | legacy Input；只写 `cameraTarget.localRotation` 与自身 Transform，**不写 vcam / MainCamera** |
| 输入注册表 | `Commen/Managers/InteractiveManager.cs`（`IInputControllerRegistry`） | 允许同名共存（两台同类控制器不会互相覆盖），`SetAllActive` 全部生效 |
| 模式动作槽 | `Commen/Steps/Actions/StepCameraModeAction.cs` | 走 `RuntimeServices.CameraMode`；回滚固定 Animated |
| 服务定位 | `Interfaces/RuntimeServices.cs` | `InputControllers` / `CameraMode` 两个静态槽，管理器 `Awake` 装配、`OnDestroy` 解绑 |

命名空间注意：控制器在 `Framework.Components.InputController` 而不是 `...Input`——`namespace ...Input` 会让内部 `Input.GetAxis` 被解析成命名空间（CS0234）。

**基座能力（步骤不使用，2026-12-07 负责人明确）**：`FOV 缩放` 与 `聚焦环绕` 作为可复用的相机基座组件保留，但演示步骤一律不引用——步骤只用「规定视角（动画驱动）」与「FPS」两种模式。
两者与动画机位的使用前提是互斥的，写错就「切到机位了但环绕没反应」：

| 前提 | 说明 |
|---|---|
| 被驱动的机位必须无 Follow / LookAt | 否则位姿由 Cinemachine 计算，脚本写 transform 无效（`FocusRotationControl` 会告警） |
| 与动画机位互斥 | 同一时刻只有一台 vcam 活跃；正在播动画的机位不能被环绕脚本逐帧改写 |
| FOV 缩放只改 live 机位的 `Lens` | CM3 的 `Lens` 是字段，直接改成员即可；真实相机由 Brain 跟随，不用单独写 |

### 8.2 调试热键（`Commen/Steps/StepDebugHotkeys.cs`）

| 键 | 动作 |
|---|---|
| `Space` / `N` | 推进当前步（等待型条件立即短接） |
| `B` | 上一步（`at_start` 时被拒并告警） |
| `J` / `K` | 下一 / 上一进程的第一步 |
| `Shift+1..9` | 跳到**当前进程**第 n 步（超出该进程步数则忽略，避免刷警告） |

整体包在 `UNITY_EDITOR || DEVELOPMENT_BUILD` 内，发布包不编译。

### 8.3 演示覆盖层（已移除，`D-20261208-02`）

`StepDebugOverlay.cs` 已删除。原因：该类整体包在 `UNITY_EDITOR || DEVELOPMENT_BUILD`，发布包不编译；但场景仍序列化着该组件，WebGL 发布包加载时会报 `A scripted object ... has a different serialization layout (Read 32 bytes but expected 44 bytes)` 并跳过组件（浏览器控制台必现）。

替代能力已足够：调试热键 `StepDebugHotkeys`（见下）+ CLI（`step.next` / `step.jump` / `state.query`）覆盖「当前步 / 推进 / 跳转」，不再需要 Unity 内 IMGUI 面板。

以下为移除前的历史描述，仅作追溯（不再对应任何代码）：

`02_MainContent/ContentRoot` 上曾挂 `StepDebugOverlay`（IMGUI），Play 时左上角显示：

`02_MainContent/ContentRoot` 上挂 `StepDebugOverlay`（IMGUI），Play 时左上角显示：

| 区块 | 内容 |
|---|---|
| 标题 | `步骤演示 · crane [运行中/已完成/已失败]` |
| 位置 | `进度 4 / 15`、`进程 2 / 3 · 进程内步骤 1 / 5`、`crane.p02.s01` |
| **本步要做** | 按 `kind` 生成人话指令（见下表） |
| 界面内容 | 该步有 `contentId` / `questionId` 时，从内容表取标题、正文、题干与选项（**不显示答案**） |
| 当前状态 | 「正在等待本步条件满足」/「全部步骤已完成」/「步骤链已失败，看 Console」 |
| 操作说明 | 空格/N · B · J/K · Shift+1..9 · 鼠标左键 · F1 |
| 进度条 | 底部细条，按全链扁平下标 |

`kind` → 指令：

| kind | 指令 |
|---|---|
| `observe` | 自动进行 N 秒，按空格可快进 |
| `operate` | 无交互要求，按空格继续 |
| `hud` | 阅读界面卡（`panelId`），按空格确认 |
| `click` | 左键点「目标物体名」 |
| `drag.world` | 按住「源」拖到「目标」再松手 |
| `drag.ui` | 把图标「iconId」拖到场景目标（无 web 界面时按空格跳过） |
| `area` | WASD 走进「区域名」 |
| `quiz` | 回答题目（questionId），答对才继续 |

实现取舍：

- **IMGUI 而不是 uGUI/TMP**：工程为避开 TMP Essentials 的上百资产导入已弃用 TMP；本面板是**开发者覆盖层**，不是产品 UI。产品 UI 仍按 `D-20261207-06` 全在 web，Unity 只出 3D 底画布。
- **系统字体**：`Font.CreateDynamicFontFromOSFont` 取「微软雅黑 / 黑体 / Noto Sans CJK / Arial」——IMGUI 默认 Arial 不含中文字形会显示方块；WebGL 无系统字体，那里退回默认。
- **`F1` 切换**、`visible` 可在 Inspector 预置关闭。
- 只读 `StepDirector` + `StepClipHost.Binding` + 内容表，不改任何状态；找不到导演时显示「步骤链未启动」。

**挂载位置**：`02_MainContent/ContentRoot` 上挂 `StepDebugHotkeys`（`enable` 默认 true）。
两个必须知道的前提，否则「按了没反应」：

1. **Game 视图要有焦点**：`Input.GetKeyDown` 只读当前焦点窗口；在 Hierarchy / Project 里按键收不到。进 Play 后先点一下 Game 视图。
2. **推进是下一帧生效**：`Next()` 只是置 `StepConditionContext` 的 completion 标志，由条件协程在下一帧消费，所以同帧读 `CurrentDisplayId` 不会变。

被拒（`not_running` / `at_start` / `failed` / `unknown_step`）时会打 `[StepHotkeys] … 被拒 { code=… }`，不再静默。

---

## 9 与 web 的关系（本期边界）

- 所有 2D 界面在 web（`raw-requirement.md` UI 阶段口径：canvas 是唯一底图，web UI 是透明 HUD 覆盖层），Unity 不出 uGUI 面板。
- 本期（step demo）**不做 web**：Unity 只把消息发出去（`step.enter` / `hud.panel.show` / `quiz.show` …），对端收不收不管；无 web 时由空格/CLI `step.next` 短接所有等待。
- 答题判定在 Unity（`quiz.submit` → `quiz.result`），拖拽由 web 报归一化落点、Unity 做 raycast。

---

## 10 演示内容（`crane`，3 进程 15 步）

### 10.1 资产与真源

| 对象 | 路径 | 说明 |
|---|---|---|
| 结构真源 | `Assets/Framework/Steps/Specs/crane.spec.json` | 改这里后 `Tools/Step System/Import Crane Spec` 重建 |
| 内容预制体 | `Assets/Framework/Steps/Clip_crane.prefab` | 生成物，**不要手改** |
| 规定视角机位 | `Vcam_Animated.prefab` / `Vcam_Valve.prefab` | 被动 `CinemachineCamera` + 各自 Animator |
| FPS 胶囊 | `FpsRig.prefab` | CharacterController + `FpsInputController` + `CameraTarget`（其下挂 `Vcam_Fps`） |
| 动画 | `Shots/Shot_Overview.anim` / `Shot_Valve.anim` / `ValveOpen.anim` | 前两个驱动机位，第三个驱动阀门 |
| 内容表 | `Assets/StreamingAssets/Config/content/crane.json` | 文案 + 题库（图片本期为空） |

基础资产由 `Tools/Step System/Build Demo Assets` 生成（幂等）。

### 10.2 步骤表

| # | displayId | kind | 动作槽 / 条件要点 |
|---|---|---|---|
| 1 | p01.s01 | observe(1s) | 机位 Overview + 模式 Animated |
| 2 | p01.s02 | hud | `panelId=intro`、`contentId=crane.p01.intro` |
| 3 | p01.s03 | observe(2s) | 进入隐藏 `Cover` |
| 4 | p02.s01 | operate | 显示 `Valve/Gauge/Handle/Slot` |
| 5 | p02.s02 | observe(1s) | 机位 Valve |
| 6 | p02.s03 | click | 目标 `Valve` |
| 7 | p02.s04 | operate | 动画 `Valve:Open` |
| 8 | p02.s05 | hud | `panelId=structure`、`imageId=valve_structure` |
| 9 | p03.s01 | drag.ui | `iconId=wrench` |
| 10 | p03.s02 | drag.world | `Handle → Slot` |
| 11 | p03.s03 | operate | 模式 Fps |
| 12 | p03.s04 | area | `Area_Work` / `Player` |
| 13 | p03.s05 | operate | 模式 Animated + 机位 Overview |
| 14 | p03.s06 | quiz | `questionId=q1` |
| 15 | p03.s07 | operate | 结束显示 `Cover`、隐藏其余 |

### 10.3 场景挂载

`02_MainContent` → `ContentRoot` 上挂 `StepClipHost`：`clipId=crane`、`container=<ContentRoot>/Clip_crane/ProcessUnits`。
`StepDirector` 在场景里已存在（场景级单例）；`StepClipHost.Start` 等导演就绪后 `Bind` → `Begin`。

**层级坑**：`StepBinder` 只认「直接子物体是 `StepProcessUnit`」，`container` 配成 clip 根（多一层 `ProcessUnits`）会报「未找到 StepProcessUnit」。
`StepClipHost` 现在有回退：`container` 为空时自动找名为 `ProcessUnits` 的子物体。

### 10.4 一次实跑记录（2026-12-07）

- Play 后 `state.phase=running`，`clipId=crane`，`steps=15`，第 1 步 1 秒后自动完成并发出 `hud.panel.show`。
- 用 CLI `step next` 连续推进 15 次：`stepId` 依次走过 `p01.s01 → p03.s07`，末步后 `phase=completed`，`stepId=null`。
- Console **0 error**；修掉一条警告：`Animator is not playing an AnimatorController`（`AnimationAction` 捕获到 `fullPathHash==0` 时回滚调 `Play(0,...)`，已改为跳过无初始状态的目标）。

## 11 已知限制

1. 索引即寻址：插入/拖动步骤会改变其后所有 displayId，脚本断言请用 `(p,s)`。
2. 生成器「先删后建」：在生成物上手改会被下一次导入覆盖。
3. 内容表悬空引用校验尚未接入（需 M4 的内容表加载器）。
4. 动画槽只用 Animator 状态，不支持 Timeline / Legacy Animation。
