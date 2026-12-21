# 已知深坑（本工程）

读者：AI / 人
类型：事实索引（本工程自身已记录的坑与规避口径）
权威：本文件是「本工程已知坑」的维护点；跨项目坑在 `Research/04-已知坑与未决项.md`，纪律红线在仓库根 `AGENTS.md` §3
状态：2026-11-30 从 `AGENTS.md` §6 迁入；原文件蒸馏后只留指针
依赖：`../../AGENTS.md`（纪律）、`Research/04`（跨项目坑清单）、`repo.md`（仓库坑细则）

## 1 编码（ACP=936）

控制台中文乱码不代表文件坏；写 `.ps1`、提交说明、读日志一律按 `.agents/skills/02-encoding-safety.md`。提交后回读原始字节，不信回显。细则见 `repo.md` §4。

## 2 Plastic 三态与忽略链

`私有` / `已添加` / `已更改` 三种状态含义不同；`cm add` 报「已排除」说明被忽略规则挡掉、文件没有进库。忽略有两处：工作区 `ignore.conf` 与 `%LOCALAPPDATA%\plastic4\ignore.conf`；GitHub 侧是根 `.gitignore` 白名单（现含 `Assets/` `Packages/` `ProjectSettings/`）。判据只看 `cm status --all --xml` 与 `cm log ... --xml`。细节见 `.agents/skills/04-plastic-workspace.md`、`.agents/notes/plastic-cli.md` 与 `repo.md` §2。

## 3 编辑器与批处理

编辑器开着时 DLL 被锁，批处理会失败或复用旧程序集；此时不要杀进程，改用 MCP 或请负责人关闭编辑器。`Tuanjie.exe` 是团结引擎，不是 `Unity.exe`。

## 4 场景与 YAML

场景是 `.scene`（团结格式），`EditorBuildSettings.asset` 的 YAML tag 为 `yousandi.cn`；不要手编场景、预制体、`.meta` 或 `EditorBuildSettings.asset`。改场景走 Unity/MCP。

## 5 模块现状与占位

`Framework.Runtime` / `Framework.Components` 目前只有 asmdef，放在 `Assets/Framework/` 根下的新脚本会落进 `Framework.Runtime`，先确认再放。2026-12-21 起 `com.unity.addressables@1.22.4-t1` 已安装（K9），`AssetsManager` / `AddressableManager` 已接 `Default` / `AB` / `AA` 真实加载（AA WebGL 走 `aa/stage-index.json` + 浏览器 fetch jslib + `AssetBundle.LoadFromMemoryAsync`）；实验程序集 `CircuitView3D` 破例引用门面但不得自建 AA 加载器，CLI 桥接仍走反射（`DECISION.md` `D-20261221-01`）。`DataManager` 等其余管理器的 `DelayInit` 仍为空实现，接入真实逻辑时才补生命周期。完整 gap 见 `Research/05` §1。

## 6 目录与命名空间不一致

`Commen`（目录 / asmdef）与 `Common`（命名空间）不一致是既有契约；新增脚本按命名空间 `Framework.Common` 写，不要改目录名来「修正」。

## 7 双通道行尾冲突（先 Plastic 后 GitHub 的坑）

实测（2026-11-30）：`core.autocrlf=true` 下若**先 Plastic 提交再 GitHub PR merge**，merge 会把工作区文件 checkout 成 LF，Plastic 随即看到 174 个「已更改」（CRLF→LF），不得不补一个行尾同步 changeset（`cs:5`），且该 changeset 无对应 GitHub commit，破坏成对追溯。

规避口径：**先 GitHub PR 合并 → 再 Plastic 提交**（`AGENTS.md` §4 / `repo.md` §3 / `DECISION.md` D-20261130-06）。Plastic 签入的就是 merge 后的 LF 字节，无二次 CH。GitHub 先提交时 `cs:N` 写占位，Plastic 后在 PR 备注回填。

## 8 步骤机：四个已证伪的现成做法

参考工程的步骤系统（0802 / VRF / Rehab 同一血脉）有四处做法被实测证明是缺陷，本工程一律反着做（实现见 `design/steps.md`，代码见 `Commen/Steps/`）：

| 现成做法 | 参考项目证据 | 本工程口径 |
|---|---|---|
| 未注册条件静默降级为 `ConditionDefault`（立即完成） | 0802 `Steps/StepHandler.cs:146-159`（`default: new ConditionDefault()`）；Rehab `Steps/StepConditionFactory.cs:12-49`（未登记 kind 静默 Default，告警分支是死代码） | `StepValidator` 判 Fatal，`Log.Error` 一次 + 停链，不当作立即完成 |
| `Complete` 阶段不可打断 | VRF `StepManager.cs:185`（Complete 阶段 `NextStep` 静默早退）；`ConditionBase.cs:74` 裸 `WaitUntil` | 推进标志贯穿 Prepare/Waiting/Complete；Waiting→Complete 时清单次标志，Complete 只响应该阶段自己的请求 |
| `JumpTo` 不收尾 | Rehab `Managers/Steps/StepManager.cs:397`（`JumpTo` 只置 `Idle`，不发 `AllStepsCompleted`） | 末步跑完必发 `AllStepsCompleted` 一次（含跳转后） |
| 事件载荷带对象引用、时机错 | VRF/0802 步骤事件全工程 0 订阅（载荷带 `StepHandler`）；Rehab `StepWaitingEvent` 在 Waiting **返回之后**才发 | 载荷只有 `stepId` + 下标 + 字符串；`StepEntered` 在 Prepare 之后、`Waiting` 之前发 |

另：跳转必须能让正在 `Waiting` 的条件退出（标志进 `WaitUntilOrForceComplete`），否则嵌套迭代器里外层「每帧检查」永远轮不到；`stepId` 唯一性在参考项目三份实现里都没有运行期校验，本工程用 `StepValidationSession` 单点校验（含跨 clip）。

## 9 场景结构（两段式启动链）

参考 0802 / VRF / Rehab 三工程实测，以下四条是新建场景时最容易踩的：

| 坑 | 现象 | 规避 |
|---|---|---|
| 内容场景重复放 Camera / EventSystem | `Manager` 被 `SingletonGlobalMgr` 整体 `DontDestroyOnLoad`，其中已含相机；内容场景再放一份 → 双相机、UI 事件双投 | 相机 / 灯光 / EventSystem 只放 `01_Setup` 的 `Manager`；内容场景只放 `ContentRoot` |
| 场景没进 BuildSettings 又没登记 AA | `LoadSceneAsync` 返回 null，WebGL 白/黑屏且无报错 | `Setup` 对 `operation == null` 显式 `Log.Error`；两个场景都进 `EditorBuildSettings` |
| 卸载启动场景后继续用 `Setup` | `UnloadSceneAsync` 会销毁本组件，挂在本场景上的协程一起中断 | 卸载后直接 `yield break`；后续流程挂到常驻 `Manager` 或 `SceneManager` 管理器上 |
| 用 `LoadScene(Single)` 切内容场景 | 单场景加载会摧毁常驻管理器（相机、EventSystem、7 个管理器全丢） | 切内容场景只能「先 Additive 加载新的、再卸载旧的」 |

另：`Setup` 用 `SingletonGlobalMgr<T>.Exists && Instance.IsInit` 等待，缺挂载时**不会**触发自动创建，而是逐项等满 `initTimeoutSeconds`；这是有意的（配置错误要暴露成 Error，而不是让 `Instance` 偷偷建一个没有序列化配置的实例）。7 个管理器的 `DelayInit` 已在 2026-12-07 置 `isInit = true`。

## 10 更多坑

| 坑 | 症状 | 正确做法 |
|---|---|---|
| 退出期用 `Exists ? Instance : null` 取全局管理器 | 退出播放/退出应用时 NRE，栈落在 `OnDestroy` → 某个 `Uninstall`（案例：`StepDirector.OnDestroy` → `StepBridgeMapper.Uninstall`，`StepBridgeMapper.cs:73`） | `SingletonGlobalMgr` 的 `OnDestroy` 会把静态 `s_AppQuitting` 置 `true`；此后 `Exists`（判 `s_Instance != null`）仍为 `true`，但 `Instance` getter 直接返回 `null`。**退出期一律用 `SafeInstance` 并判空**（它就是为此设计的）。2026-12-07 已修根因：`OnDestroy` 只清 `s_Instance`，不再置 `s_AppQuitting`（否则下次 Play 若不发生域重载，所有 `Instance` 永久为 null） |
| 切到 Input System (New) 后 Cinemachine 编译报 `InputAction.activeValueType` 不存在 | 包内部编译失败，与业务代码无关 | Cinemachine 3.1.8 用到 `activeValueType`，该属性 **Input System 1.8.0** 才引入。`manifest.json` 的 `com.unity.inputsystem` 必须 ≥ 1.8.2；1.7.x 会让 Cinemachine 直接编不过 |
| 切到 Input System (New) 后 `StandaloneInputModule` 运行期抛异常 / 卡住进入 Play | Play 一直停在 `playmode_transition`（`frameCount` 不涨） | `Manager.prefab` 的 `EventSystem` 必须换成 `InputSystemUIInputModule`（已换）。旧模块在新输入后端下每次 `Process()` 都抛 `InvalidOperationException` |
| 新旧输入系统的鼠标轴量纲不同 | 切过去后转头/环绕「一碰就飞」 | 旧 `Input.GetAxis("Mouse X")` 是 -1..1 归一轴；新 `Mouse.current.delta` 是**本帧像素位移**。灵敏度要按「度/像素」重标（见 `FpsInputController` / `FocusRotationControl` 的 `DegreesPerPixel`）；`InteractiveManager` 的静止判定本来就用像素阈值，不受影响 |

跨项目已记录坑（50+ 条，含编码 / 版本控制 / Unity / WebGL-AA / 桥 / 事件数据配置 / 流程八类）见 `Research/04-已知坑与未决项.md`；其中「最可能命中本工程」的排序见该文 §8 与 §9.9，原文摘录见 `Research/Excerpts/04-坑与决策.md` E-PIT-NN。
