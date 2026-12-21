# DECISION —— 工程级固定口径

读者：AI / 人
类型：决策登记（工程级固定口径）
权威：工程级固定口径的登记点；层级低于 `raw-requirement.md` 与 `AGENTS.md`。逐条产品 / 技术决策以 GitHub issue（label `decision`，编号 `D-YYYYMMDD-NN`）为准
状态：2026-11-30 建立；本工程尚未建立 issue / decision 台账（`AGENTS.md` §6），下列为已明确指令的就地登记，落地后逐条同步 issue
依赖：`../../AGENTS.md`（纪律）、`README.md`（台账走 GitHub 的口径）、`Review/01-raw-requirement-deviation.md`（待裁决项）

> 只登记**工程级固定口径**。需求待决项（`raw-requirement.md` 的 Q-01~Q-13）与审查建议（`Review/01` 的 D-01~D-13）**均不是已拍板事项**，不进本文件；负责人拍板后按 `README.md` §4 写入 GitHub issue，属纪律的再回写 `AGENTS.md`。本文件编号 `D-YYYYMMDD-NN` 与 `Review/01` 的 `D-NN` 偏差编号是两套体系，勿混用。

## D-20261130-01 唯一手册 = AGENTS.md，其余入口只做指针

- 口径：本工程唯一 agent 手册是仓库根 `AGENTS.md`（纪律 + 架构速览 + 索引 + 命令速查 + 深坑）；`CODEBUDDY.md`、`CLAUDE.md` 只允许写一行指针指回它，不承载独立内容；`Assets/Framework/Docs/` 是需求与设计事实源，`.agents/` 只写「何时用、怎么判、怎么修」，不写纪律。
- 出处：`AGENTS.md` §1、§2、§5；`CODEBUDDY.md`（本工程入口指针）；用户已明确指令（2026-11-30）。
- 影响：读序固定为 `AGENTS.md` → 对应的一份文档 → 代码；冲突裁决「代码 > `AGENTS.md` > 其它文档」；新增事实只写一处并在文档地图加指针，不在手册里复述事实。

## D-20261130-02 需求真源 = raw-requirement.md，且本次发生重写（只读标注待裁决）

- 口径：`Assets/Framework/Docs/raw-requirement.md` 是需求真源；2026-11-30 该文件被重写（状态行自述「重写」，实现目标由概述扩展为可执行条目，各目标标题与一句话定义保持原文）。重写带来的「只读标注 vs 重写事实」冲突已登记为 `Review/01` D-01，**待负责人裁决**，本文件不裁决。
- 出处：`overview.md` §1/§2、`AGENTS.md` §2（`raw-requirement.md` 标「只读」）；`raw-requirement.md` 五行头与状态行；`Review/01` §1 D-01。
- 影响：按 `AGENTS.md`，后续 agent 默认不擅自改需求真源；重写是否追认为授权例外、标注是否改为「现行版本，变更须负责人授权」，由 D-01 裁决结果决定；裁决前不把重写后的新增条目当成已拍板口径。

## D-20261130-03 台账走 GitHub，不建本地 TODO / ROADMAP / RECORD

- 口径：对标工程的 `TODO.md` / `ROADMAP.md` / `RECORD.md` 在本工程不建本地 md，分别用 GitHub issue（open）、milestone、PR merge + tag + commit log 替代；待拍板项用 issue + label `status/待拍板`；已拍板口径用 issue + label `decision`（closed），编号 `D-YYYYMMDD-NN`。
- 出处：`README.md` §4（台账类用 GitHub 替代的口径）；`AGENTS.md` §2 文档地图末行、§8 未闭合项。
- 影响：本文件只登记工程级固定口径，不代替 issue 台账；映射是约定，本工程 issue / milestone 尚未建立（`AGENTS.md` §6），落地前按未决处理，先问负责人，不因「有映射」就自行建 issue 冒充已拍板（`README.md` §4 末尾）。

## D-20261130-04 记忆桶绑定 Framework_1130

- 口径：本工程的 agent 记忆（知识库条目）绑定 `F:\Project\Framework_1130` 工程坐标；跨工程线索只作检索线索，不作为本工程事实。
- 出处：用户已明确指令（2026-11-30）。
- 影响：引用记忆中的约定前按 `AGENTS.md` §3.16 回查本工程代码、资产与文档并给证据；记忆与当前事实源冲突时按 `AGENTS.md` §1 裁决，不把记忆当既定结论扩散。

## D-20261130-05 双通道同库：Unity 工程文件也提交 GitHub

- 口径：本工程是纯框架设计项目、无大资产；Plastic 与 GitHub **都管同一批工程文件**（`Assets/` `Packages/` `ProjectSettings/` + 文本 + 许可证）。取消「GitHub 只管文本」与「纯 Unity 改动留空提交」的旧口径；生成目录与 VCS 元数据（`.git/` `.plastic/` `Library/` `Temp/` 等）仍不进任何通道。
- 出处：用户已明确指令（2026-11-30）；根 `.gitignore` 白名单当日更新（含 `!/Assets/` `!/Packages/` `!/ProjectSettings/` `!/CODEBUDDY.md` `!/ignore.conf`）；`overview.md` §1/§2/§4、`repo.md` §1~§3 同批回写。
- 影响：偏差 `Review/01` D-10（`CODEBUDDY.md` 不在白名单）消解；D-02 剩余部分（`web/` `tools/` `contracts/` 未放行）仍待 Q-07 裁决。提交时两侧提真实文件（含成对 `.meta`），`git add -An` dry-run 实测 136 项；GitHub 说明仍带 `cs:N` 成对追溯。

## D-20261130-06 提交顺序改为先 GitHub 再 Plastic

- 口径：双通道提交顺序由「先 Plastic → 后 GitHub」改为 **「先 GitHub PR 合并 → 再 Plastic 显式路径提交 → 两边回读」**。
- 出处：用户已明确指令（2026-11-30）；本轮实测：先 Plastic（`cs:4`）后 GitHub（PR #5 merge）时，`core.autocrlf=true` 在 merge 阶段把工作区改成 LF，Plastic 随即看到 174 个「已更改」，不得不补 `cs:5` 做行尾同步；`AGENTS.md` §4、`repo.md` §3、`skills/01-repo-channels.md` 同批回写。
- 影响：Plastic 在 GitHub 合并后签入同一份 LF 字节，不再产生二次 CH；GitHub 先提交时 `cs:N` 用占位，Plastic 提交后在 PR 备注回填实际号，保证成对追溯。历史 `cs:4`/`cs:5` 与本轮 PR #5 是先旧顺序后补同步的既成事实，不回改。

## D-20261207-01 步骤机口径（G1-12）

- 口径：
  1. **只保留一套 step**：旧 `Components/Steps/*`（`StepManager` / `StepHandler` / `ProcessingHandler`）、`Models/StepModels.cs`、`Interfaces/IStep.cs` 与 `Commen/Constants/StepConstant.cs` 的 `StepConstant` 类（旧条件 id 与数据根键）移除；`StepUIConstant` 保留（面板 id 常量，与步骤条件无关）。
  2. `steps[].param` 为条件私有载荷，本期只定义 `observe.waitSeconds`；`observe` 必须显式 `> 0`，缺失或非正即 Fatal；`operate` / `quiz` 不读 `param`。
  3. 推进标志贯穿 Prepare / Waiting / Complete；`Waiting → Complete` 时清除本次推进标志，Complete 只响应该阶段自己的请求（Complete 可短接）。
  4. `StepDirector` 是**场景级静态单例**（`SingletonBase` + 静态 `Instance`）：不自动创建、不 `DontDestroyOnLoad`、随场景销毁、不参与 7 个全局管理器的启动等待链。
  5. 条件开集以 `StepConditionRegistry.Create(kind) != null` 为唯一判据；未注册即 Fatal + 停链，不降级为「立即完成」。
- 出处：负责人 2026-12-07 明确指令（「P2 只保留一套 step，可以移除」「P3/P6 你可自行决定」「P7 可以」「StepDirector 不能是全局单例」）；语义真源 `Assets/Framework/Docs/design/steps.md`。
- 影响：`architecture.md` §2/§3/§4/§8、`structure.md` §1/§2/§3/§6、`pitfalls.md` §8、`Review/01` D-14/D-15 同批回写；需求原文不改。

## D-20261207-02 本期纳入 CLI 控制通道（Q-CLI-01~07 拍板）

- 口径（逐条对应计划稿 §11 的待裁决项）：
  1. **Q-CLI-01 进本期**：CLI 控制通道纳入本期范围，定位为验收基础设施（Agent / CI / 人共用）；`overview.md` §5 的「第四代编辑器 / EXE 运维桥」与「Agent / MCP 服务」不覆盖它，§5 加例外说明。
  2. **Q-CLI-02 产物不入库**：`cli/dist/**`、`Assets/StreamingAssets/cli/**`、`port.json` 双通道均不纳管；只在发布时拷贝到安装位置。
  3. **Q-CLI-03 回执 `code` 用 string**：`command.result` / `error.report` 的 `code` 由 int 改为稳定字符串码，码表进 `contracts/bridge.json` 的 `errorCodes`。
  4. **Q-CLI-04 通道放行**：`contracts/` 纳入 `.gitignore` 白名单并**保持 Plastic 双通道**（2026-12-07 实测 `contracts/bridge.json` 已在 Plastic 纳管，原先「孤儿」的记载已过时）；`cli/` 纳入 GitHub 白名单、由 `ignore.conf` 的 `/cli` 排除在 Plastic 之外（文本/工具通道例外，与 `.agents` `.github` 同口径）；`Review/01` D-02 中 `contracts/` 与 `cli/` 的部分就此消解，`web/` `tools/` 仍随 Q-07 未决。
  5. **Q-CLI-05 平台**：仅 Editor（Play）与 Windows standalone；**明确不支持 WebGL**，不预留页面代投链路。
  6. **Q-CLI-06 注册表落点**：命令注册表与 `IBridgeHandler` 同处（`Commen`），`Framework.Cli` 只做传输与适配，避免 G3 落地时二次搬家。
  7. **Q-CLI-07 权限**：本期不启用 `destructive`，仅保留 `permission` 字段与契约位。
- 出处：负责人 2026-12-07 明确答复（「Q-CLI-01 可改 overview 我们本期搞定 cli / 02 不入库 / 03 可 string / 04 可以 / 05 明确 webgl 不支持 支持 editor 和 windows exe / 06 07 按你想法」）；契约稿 `design/cli.md`；计划与评审记录在仓库根临时区 `docs/2026-12-07-cli-plan.md`。
- 影响：`overview.md` §5、`README.md` §2/§3、`design/README.md` §1/§4、`design/bridge.md` §6/§7、`design/cli.md`、`structure.md` §1/§2/§3/§5、`architecture.md` §2/§8、`AGENTS.md` §3.18/§5、`contracts/bridge.json`、`.gitignore`、`ignore.conf` 同批回写；`Review/01` D-02 标注部分消解。

## D-20261207-03 场景结构口径（两段式启动）

- 口径：
  1. 只保留两个场景：`Assets/Scenes/01_Setup.scene`（BuildSettings 0，启动）与 `Assets/Scenes/02_MainContent.scene`（index 1，常驻内容）；旧 `SampleScene.scene` 移除。
  2. `01_Setup` 根对象固定为 `Setup`（`Framework.Common.Setup`）+ `Manager`（7 个管理器 + `MainCamera` + `Directional Light` 作为子物体）；`02_MainContent` 只放 `ContentRoot` 与场景级组件（`StepDirector` 挂其下）。
  3. 启动链：Single 启动 → 等 7 个管理器 `Exists && IsInit` → Additive 加载内容场景 → 卸载启动场景；切换内容场景只能先 Additive 加载新的再卸载旧的。
  4. 相机 / 灯光 / EventSystem 只归启动场景的 `Manager`，内容场景不得重复放。
  5. 7 个管理器 `DelayInit` 末尾置 `isInit = true`（C-02）。
- 出处：负责人 2026-12-07 指令（「把 unity 场景结构搞好，现有的 SampleScene 可以移除，具体场景怎么创建你可以去参考项目中调研」）；参考 0802 `0_Setup`/`1_Content`、VRF `0_Setup`/`1_Content`、Rehab `0_Boot`/`1_MainContent` 的两段式形态。
- 影响：`architecture.md` §3.1、`structure.md` §1/§4、`overview.md` §3、`pitfalls.md` §9 同批回写；`Models/StructuresModels.cs` 的 `SceneStructure.SetupName` / `ContentName` 与场景名一致，未改常量。

## D-20261207-04 步骤结构与编辑口径（预制体 + 内容表 + 索引寻址）

- 口径：
  1. **结构在预制体**：进程/步骤的层级、顺序、动作槽引用（显隐对象 / Animator / 机位）与条件目标（Collider / InteractiveBase）都由 `StepProcessUnit` / `StepUnit` 组件承载；运行期由 `StepBinder` 装配成 `StepProcessDefinition[]`。
  2. **内容在 JSON**：文案（标题/正文/提示）与题库在 `StreamingAssets/Config/content/<clipId>.json`；预制体只存 id（`titleKey` / `contentId` / `questionId` / `imageId` / `panelId` / `iconId`）。
  3. **寻址用双下标**：`(processIndex, stepIndex)` + 全链扁平下标；`stepId` 字段删除，显示 id `displayId = "<clipId>.pNN.sMM"` 由运行时派生，只用于日志/事件/桥。
  4. **编辑走生成器**：`Assets/Framework/Steps/Specs/<clipId>.spec.json` 是结构真源，`StepSpecImporter` 生成预制体（先删后建）；日常微调用 `StepUnitEditor`，整树校验用 `StepProcessUnitEditor`。
  5. **两级校验分工**：`StepBinder` 报引用级（缺目标/缺 id），`StepValidator` 报结构级（进程/步骤非空、processId 唯一、kind 可创建、waitSeconds > 0）。
- 出处：负责人 2026-12-07 拍板（「物体引用/资产引用/延迟时间/数据 id 放预制体，具体数据放 json」「应有 StepUnitEditor」「一切要建立在完整正确的步骤系统上」）；契约 `design/step-demo.md`、`design/steps.md` v2。
- 影响：`steps.md`（改 v2）、`step-demo.md`（新建）、`data-schema.md` §4.4（指向 step-demo，`steps[]` 形态作废）、`key-naming.md`（`stepId` 形态条款待同批作废）、`structure.md`（新增目录）、`architecture.md`（`Commen` 增 `Unity.Cinemachine` 引用）。

## D-20261207-05 包锁文件由 Unity 生成，随批提交（§3.8 例外）

- 口径：`Packages/packages-lock.json` 由 Unity 解析包时生成；**禁止手改内容**，但包安装/升级导致的变更必须随同批提交（否则工作区永远脏、且还原后解析结果不可复现）。
- 出处：`AGENTS.md` §3.8 禁改生成文件；2026-12-07 安装 `com.unity.cinemachine` 3.1.8 时实际触发重写。
- 影响：`AGENTS.md` §3.8 的适用边界（「禁手改」而非「禁提交」）在 `repo.md` 与 `.agents/skills/01-repo-channels.md` 中说明；本工程不加忽略规则。

## D-20261207-06 UI 全在 web，Unity 不出 2D 界面

- 口径：所有 2D 界面（HUD / 图文卡 / 答题 / 拖拽图标）都在 web；Unity canvas 是唯一底画布，web UI 是透明 HUD 覆盖层（`pointer-events` 白名单）。步骤 demo 期内**不做 web 页面**，Unity 只把桥消息发出去（对端收不收不管），无 web 时用空格 / CLI `step.next` 短接等待；答题判定仍在 Unity。
- 出处：`raw-requirement.md`「UI 界面设计」阶段口径（`stage.html`）；负责人 2026-12-07 指令（「项目要求的 ui 全部是 web ui」「先把 web bridge 做好，保证消息发得出去」「用 cli 把样例跑全」）。
- 影响：`overview.md` §1（Q-01 落定为 web-only UI）、`design/step-demo.md` §9、`design/bridge.md` §6（新增 `hud.panel.show` / `quiz.*` / `interact.drop` 等消息，web 侧本期不实现）。

## D-20261207-07 输入系统切到 Input System Package

- 口径：
  1. `Packages/manifest.json` 装 `com.unity.inputsystem`，版本 **≥ 1.8.2**（Cinemachine 3.1.8 内部用到 `InputAction.activeValueType`，该属性 1.8.0 才有；1.7.x 会让 Cinemachine 直接编不过）。
  2. `ProjectSettings` 的 Active Input Handling 设为 **Both**（`activeInputHandler: 2`）——业务代码已全部改走新 API，保留旧后端只为兼容仍依赖它的第三方包。
  3. 业务侧**禁止**直接用 `UnityEngine.Input`；统一走 `Framework/Utils/InputDevices.cs`（`Mouse.current` / `Keyboard.current` + 设备判空）。
  4. 鼠标量纲变了：`Mouse.current.delta` 是**本帧像素位移**，不是旧 `GetAxis("Mouse X")` 的 -1..1 归一轴，灵敏度按「度/像素」重标（`FpsInputController` 0.12、`FocusRotationControl` 0.15）。
- 出处：负责人 2026-12-07 指令（「我们用新的输入系统 不用旧的」）；Cinemachine 编译错误 `CS1061 activeValueType` 实测触发。
- 影响：`Utils/InputDevices.cs`（新增）、`Commen/Managers/InteractiveManager.cs`、`Commen/Steps/StepDebugHotkeys.cs`、`Components/Input/InputControllerBase.cs`、`Components/Input/FpsInputController.cs`、`Components/Camera/FocusRotationControl.cs`、`Resources/Manager.prefab`（`StandaloneInputModule` → `InputSystemUIInputModule`）、`pitfalls.md` §10 三条。

## D-20261207-08 演示覆盖层是开发者工具，不算产品 UI

- 口径：`Commen/Steps/StepDebugOverlay.cs` 用 **IMGUI** 在 Play 时显示「当前步 / 本步要求玩家做什么 / 内容表正文 / 键位 / 进度」，整体包在 `UNITY_EDITOR || DEVELOPMENT_BUILD` 内，**发布包不编译**。它不改变 `D-20261207-06`：产品 UI 仍全在 web，Unity 只出 3D 底画布。
- 为什么要单独立一条：`D-06` 写的是「Unity 不出 2D 界面」，而这是 Unity 里的 2D 覆盖层，容易被误读成违反契约；它本质是**验收工具**（没有它，验收时得靠 Console 猜"这一步该点什么"）。
- 技术取舍：不用 uGUI/TMP（TMP Essentials 会导入上百资产，工程已弃用）；中文靠 `Font.CreateDynamicFontFromOSFont`（默认 Arial 不含中文字形），WebGL 下退回默认字体。
- 出处：负责人 2026-12-07 指令（「给这个demo做一个gui 把如何操作和本步应如何操作写进去」）。
- 影响：`design/step-demo.md` §8.3、`02_MainContent/ContentRoot` 上多挂一个 `StepDebugOverlay`。

## D-20261208-01 web/desktop 双通道、端口与数据单源

- 口径：
  1. `web/`（Vite+TS 浏览器壳）与 `desktop/`（Electron 壳）源码**双通道**（GitHub + Plastic）；依赖与产物（`node_modules/` `dist/` `public/unity/` `release/` `BuildTools/`）两边都忽略。Plastic 侧逐条锚定排除，**不得**整目录排除 `/web` `/desktop`（排除式规则不支持取反）。
  2. 端口固定：dev `5183`、壳内静态 `7731`、CLI `8766`（`--port auto` 扫 8766..8799）；占用即报错，不静默换端口。
  3. 数据单源：页面与 Unity 都读站点内 `unity/framework/StreamingAssets/`；dev 由 Vite 中间件映射到 `Assets/StreamingAssets`；发布不拷贝数据，改数据必须重新出包（发布脚本逐文件 sha256 校验）。
  4. 形态 A 零运行时依赖（Vite 5 + TS 5.6 + 原生 DOM），vitest 只测纯函数；形态 B Electron 33 + electron-builder 25，`asar:false`，产物落 `BuildTools/Desktop`。
  5. 本期把桥的传输与语义层并入；`D-20261207-06` 的「本期不做 web 页面」在本期解除（该条其余口径不变）；`data.loaded` 运行期对账仍留 G2。
- 出处：负责人 2026-12-08 指令（双通道但不排源码；端口自定；W9 要搞定桥；三项收窄取消）与 `docs/2026-12-07-web-shell-plan.md` v2.3。
- 影响：`AGENTS.md` 第 19 条、`.gitignore`、`ignore.conf`、`Docs/design/web.md`（新建）、`Docs/design/data-source.md` §6、`Docs/structure.md` 目录树。

## D-20261208-02 移除 StepDebugOverlay（D-20261207-08 作废）

- 口径：删除 `Assets/Framework/Commen/Steps/StepDebugOverlay.cs`，`02_MainContent/ContentRoot` 不再挂该组件；`StepDebugHotkeys` 保留（它只做键位转发，不参与序列化布局）。
- 原因：该类整体包在 `UNITY_EDITOR || DEVELOPMENT_BUILD`，发布包不编译；场景却序列化着该组件，WebGL 发布包加载时必报 `A scripted object ... has a different serialization layout (Read 32 bytes but expected 44 bytes)` 并跳过组件。要么发布也编译它（违背 D-08），要么彻底移除；负责人 2026-12-08 选后者。
- 出处：负责人 2026-12-08 指令（「算了 我们移除掉 StepDebug」）；浏览器实测：移除后产物 `buildStamp=1dc6e7dba935`，启动链之后控制台 0 条 `[ERROR]`。
- 影响：`design/step-demo.md` §8.3 标为已移除；`StepDirector.Awake` 不再挂载任何覆盖层。

## D-20261208-03 本期纳入 web 运行时 AI 助手

- 口径：
  1. 助手是 **web 侧运行时功能**：`assistant/`（Node 零依赖 ESM 服务）+ 页面浮层面板；Unity 代码零改动、桥词表零新增，动 Unity 只用 `contracts/bridge.json` 已有 command。
  2. 模型接入只实现 OpenAI 兼容 `chat/completions`；`protocol` 枚举保留 `openai-completions` / `openai-responses` / `anthropic-messages`，后两者可写、启动不炸，运行回 `assistant.protocol_unsupported`。
  3. 工具混合执行：`exec: server`（知识、CLI）/ `exec: client`（页面导航、桥命令、读 UI）；权限 `policy: auto | ask`，`ask` 三态（允许一次 / 本会话允许 / 拒绝），判定在执行侧。
  4. CLI 对助手开放读写，但只走 `POST /v1/command` + `GET /v1/state` / `/v1/results` / `/v1/events`，**禁读 `/v1/commands`**（单消费者）；`cli.command` 只允许白名单 type（`step.next` / `step.jump` / `process.jump` / `task.start`）；同一轮单写入者（有桥用桥，无桥用 CLI）。
  5. 知识资产由编辑者维护，框架只做路径管理（`knowledge.roots[]`）+ 文件级检索（`kb.list` / `kb.search` / `kb.read`）；`Docs/`、`contracts/`、`Assets/`、`Library/` 默认不得作为资产根；模型只见相对路径与行号。
  6. 上下文严格 append-only；工具集全集固定（不按页裁剪）；`vision.enabled` 是唯一允许改变工具表的配置级开关，变更时 `cachePolicyVersion` 自增。
  7. 截图由面板独立 toggle 控制：关闭时 `ui.screenshot` 不进 `tools`、不进能力清单、调用回 `tool_not_permitted`；截图不落盘，日志不含 base64。
  8. 语音只做 TTS（浏览器 `speechSynthesis`），不做语音识别。
  9. 用量只记账（含 `prompt_cache_hit_tokens` / `prompt_cache_miss_tokens`），额度接口预留，当前按无限流量不拦截。
  10. 开发文档不进模型：`Docs/` 属开发期资料，助手对外口径来自编辑者资产。
- 否决项：不引 `deepseek-harness-sdk` 运行时、不引 dsh `api/gateway`、不引 AI SDK / Agents SDK、不用向量检索。
- 出处：负责人 2026-12-08 三轮答复（八问 + 六问 + 四问）；计划稿 `docs/2026-12-08-assistant-plan.md` v5。
- 影响：`overview.md` §5 例外、`Docs/README.md` §2/§3、`design/README.md` §1、`design/assistant.md`（新建）、`contracts/assistant.json`（新建）、`Review/01` D-16、`structure.md` §1；端口口径不变（同源挂 7731，`AGENTS.md` §3.19 不改）。

## D-20261208-04 语音回答改用 DeepSeek 官方 TTS（服务端代理）

- 口径：`D-20261208-03` 第 8 条「只做 TTS、不做 STT」不变；本次改变的是实现载体——从浏览器 `speechSynthesis`（零外发）改为**服务端代理 DeepSeek 官方 TTS**（`POST /v1/tools/tts`，`stella|tide`，`wav`，`filter_markdown` 默认开）。
- 外发内容：仅最终回答经清洗后的前 400 字（`voice.maxChars`）；不发 delta、不发工具卡片、不发推理内容、不发页面截图。
- 密钥：只在服务端，按 `providers.*.apiKeyEnv` 读取；页面只拿 `audio/wav` blob，不落盘。
- 失败：400 → `assistant.voice_rejected`、429 → `rate_limited`、401/403 → `auth_failed`、503/504/断流 → `upstream_error`；失败只影响朗读，不影响文字回答；**不降级回 `speechSynthesis`**（避免两套音源口径）。
- 顺带修正：`voice.enabled` 语义定为**服务端能力开关**（默认开），面板「语音」按钮只是用户偏好。
- 否决项修订：`D-20261208-03` 与计划 v5 中「不采纳云 TTS」一条作废，其余否决项不变。
- 出处：负责人 2026-12-08「Web Speech API 不要这样 用 deepseek tts」；GitHub PR #55 / `7982c24`，Plastic `cs:42`。
- 影响：`design/assistant.md` §3（`POST /v1/voice/speak`）/§9（重写）/§11；`acceptance.md` A-AS-8；`contracts/assistant.json`（`voice.speak`、`voice.format`、`voice.maxChars`、`assistant.voice_rejected`、`defaults.voiceEnabled=true`）；`Docs/Review/01` D-17。

## D-20261209-01 three 为运行时依赖；glb 一律白模；模型两侧分工

- 口径 1（运行时依赖）：three.js 打包进 `web/dist`（不发 CDN、不引外链），`D-20261208-01` §4「形态 A 零运行时依赖」改写为「零框架依赖，允许构建期打包的 three」；three 以**懒加载块**交付（仅 info 页 import，主包不付这份代价）。
- 口径 2（白模红线）：GLB 导出 `export_image_format="NONE"`，导入 `use_image_search=False`；构建期 `tools/model/check-glb.mjs` 机械校验 `images` / `textures` / `samplers` 与任何 `*Texture` 必须为空，且材质名与 sidecar 双向一致。
- 口径 3（两侧分工）：`Assets/Art/Models/src/<slug>.fbx` 是 Unity 侧源（Unity 自己导入）；`web/public/models/<slug>.glb` + sidecar + `Textures/` 与 `web/public/env/` 只服务浏览器。两侧**不是同一份字节**，因此**不做 sha256 对账**（`check-sync.mjs` 已删除）。
- 口径 4（忽略规则）：`ignore.conf` 的 `/web/public` 整目录排除改为按产物子目录锚定（`/web/public/unity`、`/web/public/.vite`），`models` / `media` / `env` 才能入库；目录名不得用 `build` / `Builds`（任意深度排除），中间物用 `work/`。
- 口径 5（延后项）：Unity 侧 `DataManager.Validate` 与 EditMode 断言不在本轮落地，延后到 Unity 消费 `content.models[]` / `videos[]` 的批次；本轮只落地构建期脚本与 web 运行期校验两层，不得声称四层一致。
- 出处：负责人 2026-12-09 两轮答复（Q-UI-01 / 05 / 08）与「fbx 放 Assets、glb 放 web」的指正；GitHub PR #63~#70，Plastic `cs:48`~`cs:60`。
- 影响：`design/ui-schema.md`（新建）、`design/data-schema.md` §2/§4.7/§6/§7/§8、`design/step-demo.md` §6、`architecture.md` §1/§6、`acceptance.md`、`design/data-source.md` §6、`overview.md` §5、`structure.md` §6、`web/README.md`（新建）。

## D-20261221-01 电路 3D 拓展：启用 AA（K9）+ 资产入库（K8）+ CLI 3D 契约

- 口径 1（K9 主线 AA）：`com.unity.addressables@1.22.4-t1` 已在 `Packages/manifest.json`；`Framework.Commen` 的 `AssetsManager` AA 分支与 `AddressableManager` 接真实加载——Editor/standalone 走 `Addressables.LoadAssetAsync`，WebGL 走 `aa/stage-index.json` + `Assets/Plugins/Circuit3DFetch.jslib` + `AssetBundle.LoadFromMemoryAsync`（`ExpandAddressableId()` 展开 RuntimePath 占位符、`ToSitePath()` 站点相对路径，禁调 `insecureHttpOption`）；`Default`/`AB` 分支保留。
- 口径 2（K9 破例边界）：仅限 AA 加载能力——`CircuitView3D.asmdef` 可引用 `Framework.Commen`/`Framework.Models` 并调用 `AssetsManager`/`AddressableManager` 门面，不自建 AA 加载器（`ElementBundleLoader` 只传地址与接收 prefab，失败回退 AB）；CLI 桥接仍按 K3 用反射（`Framework.Cli` 不引用 `CircuitView3D`，也不把 `Framework.Cli` 写进 `CircuitView3D.asmdef`）。
- 口径 3（CLI 3D 契约）：`contracts/bridge.json` 新增 `circuit3d.operate`（downstream，channel=cli）与 6 条 `circuit3d.*` 上行事件（element.added/removed、wire.added/removed、element.operated、diagnosis.changed），`state.snapshot` 增可选 `circuit3d`（`Circuit3dSnapshot` 及子类型登记在 `types`），错误码增 `unknown_element`/`unsupported_operation`；`CliSnapshotRegistry` 改为组合来源（`StepDirectorSnapshotSource` + 反射适配器 `Circuit3dSnapshotAdapter`），`state.query` 与 `state.snapshot` 共用 `CliSnapshotJson.Serialize`；`Assets/link.xml` + `[Preserve]` 保留反射目标；CLI 端子命令 `cli circuit3d operate <elementId> <opKind>`，场景脚本 `cli/scenarios/editor-3d-smoke.json`。
- 口径 4（K8 资产入库）：源 fbx + 派生 prefab + AA/AB/WebGL 产物全部入库，不新增忽略规则（保留既有 `cli/`、`AddressableAssetsData/*.bin`、`BuildTools/` 等忽略）；WebGL 产物目录 `docs/circuit-min-3d/webgl/`（目录名不含 Build 字样），发布副本 `web/public/unity/circuit3d/` 按既有忽略规则不入库；GitHub 单文件 >100MB 拒、>50MB 警告——当前最大 `StreamingAssets/cli/framework-cli.exe` 约 89MB、`webgl.wasm` 约 32MB、`webgl.data` 约 12MB，未触 100MB 线，暂不引入 LFS。
- 出处：`docs/plans/2026-12-21-circuit-3d-implementation.md`（r3.2，2026-12-21 负责人四轮拍板 K1~K9）。
- 影响：`overview.md` §2/§3/§5、`architecture.md` §1/§2/§5/§8/§9、`pitfalls.md` §5、`design/assets.md`、`design/cli.md` §2/§6/§7/§8/§9/§11/§13、`design/bridge.md` §6、`raw-requirement.md`（Q-04 / G2-06）。
