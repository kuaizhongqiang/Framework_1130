# 架构大图

读者：AI / 人
类型：设计事实（目标架构 + 当前实现状态）
权威：架构分层与跨模块不变量的维护点；程序集/目录的纪律以 `architecture.md` §2、`AGENTS.md` §3 为准，字段/键名/消息以 `design/` 为准
状态：2026-11-30 建立；当前工程为**骨架态**，本文的「目标」部分来自重写版需求，尚未落地
依赖：`../../AGENTS.md`（纪律与现状）、`raw-requirement.md`（G1/G2/G3、C-01~C-09）、`design/`（契约细则）、`Research/05`（gap）

## 1 拓扑：三层 + 两个端点

```
web（页面 / 状态页，[待确认 Q-07 目录]，本期无业务 UI）
   │  桥消息（信封 + type 分发，design/bridge.md）
   ▼
Unity 运行时（团结 WebGL，目标）
   ├─ 数据层：DataManager + IDataSource → 加载 / 校验 / 装配 → TaskParams
   ├─ 资源层：AssetsManager → Default | AB | AA（AA 已启用，K9）
   ├─ 任务层：任务类型目录 + ITaskHandler 注册表 + 步骤机（Prepare→Waiting→Complete）
   ├─ 事件层：EventBus<T>（进程内状态流转，一类型一总线）
   └─ 桥层：ConnectionManager + BridgeEmit.jslib + handler 注册表 + 事件→桥白名单
```

- **状态权威**：本期以日志与 web 状态页作为可观测面（Q-01 默认「本期不做业务 UI」）；web 与 Unity 的字段口径由 `design/data-schema.md` 与 `design/data-source.md` 约束，一致性由 manifest + sha256 对账判定（G2-07/G2-08/G2-11）。
- **产生者不回推**：跨端消息按 kind（事实/期望值/申请/命令/回执/查询）区分，回执只由 `command.result` 承担，避免两端回声（`design/bridge.md` §5）。
- [注意] 拓扑是**目标**；当前工程数据层、桥层仍为占位（`Research/05` §1）；资源层 `AssetsManager`/`AddressableManager` 已接 `Default`/`AB`/`AA` 真实加载（2026-12-21 K9，`DECISION.md` `D-20261221-01`）。

## 2 程序集分层与依赖方向

九个 asmdef（`architecture.md` §2 为准，本文只补职责，不复述纪律）：

| 程序集 | 目录 | 命名空间 | references | 当前职责 |
|---|---|---|---|---|
| `Framework.Utils` | `Utils/` | `Framework.Utils` | 无 | `Log` 唯一日志出口 |
| `Framework.ServeBase` | `ServeBase/` | `Framework.ServeBase` | Utils | `SingletonBase`（生命周期）+ `SingletonGlobalMgr<T>`（实例管理） |
| `Framework.Commen` | `Commen/`（`Managers/` + `Events/` + `Steps/` + `Constants/` + `Cli/` + `Bridge/`） | `Framework.Common`（`Events/` 内为 `Framework.Common.Events`，`Steps/` 内为 `Framework.Common.Steps`） | ServeBase、Objects、Utils、Models、Interfaces、CircuitNet、Unity.Cinemachine、Unity.InputSystem、Unity.Addressables、Unity.ResourceManager | 7 个管理器（`AssetsManager`/`AddressableManager` 已接 `Default`/`AB`/`AA` 真实加载，K9 2026-12-21；其余为骨架）：Data / Scene / Assets / Addressable / Connection / Camera / Interactive；`Events/` 下 `EventBus<T>` + `CoreEvent` + `StepEvents`；`Steps/` 为步骤机（2026-12-07 落地）；`Managers/StepDirector.cs` 是**场景级静态单例**，不计入这 7 个；`Cli/` 为命令注册表与处理器接口（Q-CLI-06） |
| `Framework.Interfaces` | `Interfaces/` | `Framework.Interfaces` | 无 | `IData` / `IObj`（无实现） |
| `Framework.Models` | `Models/` | `Framework.Models` | 无 | `ProjectData → ProjectClip → DataStructure`、`PathConfig` / `SceneStructure` |
| `Framework.Objects` | `Objects/` | `Framework.Objects` | Interfaces | `InteractiveBase`（`Owner*` 转发 + 注册） |
| `Framework.Cli` | `Cli/` | `Framework.Cli` | Utils、ServeBase、Commen、Models | CLI 控制通道的 Unity 客户端：`CliAgent`（轮询 / 上报 / 退避 / 单飞）、`ICliTransport`（HttpPoll 基线，Fake 供测试）、`CliBootstrap`（参数 / 环境变量 / 菜单，惰性）。命令注册表不在此（落 `Commen`，Q-CLI-06）；2026-12-07 起建立（`D-20261207-02`） |
| `Framework.Runtime` | 根 | — | 无 | 空（新脚本落此程序集，放之前先确认） |
| `Framework.Components` | `Components/` | — | 无 | 空 |

不变量（`AGENTS.md` §3.3）：
- 依赖方向 `Utils ← ServeBase ← Commen`、`Interfaces ← Objects`；`Models` / `Components` 不反向依赖 `Commen`。2026-12-07 起 `Commen → Models`（步骤数据模型），`Models` 仍零依赖，不成环。
- `StepDirector` 不是全局管理器：继承 `SingletonBase`，静态 `Instance` 只在宿主场景内有效，不自动创建、不 `DontDestroyOnLoad`、随场景销毁；因此不参与 §3 的启动等待链（`Review/01` D-15）。
- 跨模块引用改 `references`，不靠 `Assembly-CSharp` 兜底。
- 目录 `Commen`、asmdef `Framework.Commen`、命名空间 `Framework.Common` 三者不一致是历史契约，不改。

## 3 启动与生命周期（C-02）

当前实现（`ServeBase/SingletonBase.cs:8-26`、`SingletonGlobalMgr.cs:10-92`）：
- `SingletonBase`：`isInit` 标记 + 抽象 `DelayInit()`，`Start` 中 `StartCoroutine(DelayInit())`，子类一般不重写。
- `SingletonGlobalMgr<T>`：每 T 独立静态实例、线程安全、`Instance` 未找到时自动建 GameObject 并 `DontDestroyOnLoad`、重复实例销毁、退出抑制访问。
- `InteractiveBase`：`Awake` 调 `OwnerRegister`，`OnDestroy` 调 `OwnerUnregister`；公开 `OnMo*` 转发到 `Owner*`（子类覆盖 Owner*，不覆盖 Awake/OnDestroy）。

目标（需求 C-02）：7 个管理器 `DelayInit` 末尾置 `isInit = true`；提供**启动等待链**，按依赖顺序等各管理器 `IsInit`，逐项带超时，超时/失败用 `Log.Error` 报管理器名（不是静默卡住）。当前 7 个管理器 `DelayInit` 仅 `yield return null`，等待链未建。

`StepDirector`（步骤导演）不在这 7 个之内、也不进等待链：它是场景级静态单例（`SingletonBase` + 静态 `Instance`），由宿主场景放置，未放置时 `Instance` 为 null。

### 3.1 场景结构（2026-12-07 建立）

两个场景，均进 BuildSettings（旧 `SampleScene` 已移除）：

| 场景 | BuildSettings | 根对象 | 职责 |
|---|---|---|---|
| `Assets/Scenes/01_Setup.scene` | index 0 | `Setup`（`Framework.Common.Setup`）、`Manager`（7 个管理器 + `MainCamera` + `Directional Light`） | 启动：等 7 个管理器就绪 → Additive 加载内容场景 → 卸载自己 |
| `Assets/Scenes/02_MainContent.scene` | index 1 | `ContentRoot`（`StepDirector` 挂其下） | 常驻内容场景：业务内容与场景级组件；**不放 Camera / EventSystem** |

不变量：
- 场景名与 `Models/StructuresModels.cs` 的 `SceneStructure.SetupName` / `ContentName` 一致；改名须同批改常量。
- 相机、灯光（以及将来的 EventSystem）归启动场景的 `Manager`：`SingletonGlobalMgr` 对 `Manager` 做 `DontDestroyOnLoad`，跨场景常驻；内容场景重复放会出现两份相机。
- 启动链是「Single 启动 → Additive 内容 → 卸载启动」。切换内容场景只能「先 Additive 加载新的、再卸载旧的」，禁止 `LoadScene(Single)` 覆盖常驻管理器。
- 卸载启动场景会销毁 `Setup` 组件：卸载之后不得再依赖它（协程挂在被卸载场景上会被一起中断），所以 `UnloadSceneAsync` 之后直接 `yield break`。
- 内容场景可以是零根空场景（参考 Rehab 的 `2_Roaming_1` 先例）；本期放 `ContentRoot` 便于后续挂业务内容。
- 实测（2026-12-07）：Play 后 7 个管理器逐个 `[Setup] 管理器就绪`、`内容场景就绪`、`卸载启动场景`，`get_loaded_scenes` 只剩 `02_MainContent` 且为活动场景。

## 4 事件与任务（G1 / C-04 / C-05）

- **事件总线**：泛型 `EventBus<T> where T:class`（一类型一总线），订阅/退订成对（`OnDestroy` 兜底），不做参数透传与拉取查询。现状更新（2026-12-01）：**已落盘** `Commen/Events/EventBus.cs`（静态泛型 + `Subscribe` / `Unsubscribe` / `Publish` + 快照数组复用优化）与 `CoreEvent.cs`，命名空间 `Framework.Common.Events`；调研期报告（Research/）记录的「无 EventBus」是当时快照，以本文件为准。仍需确认退订兜底与 `moduleId` 分层是否按需求 G3-11 接入。
- **任务模型**：`ProjectClip.tasks[] = [{taskType, data}]`，`taskType` 是稳定字符串 id（由 `taskKey` 演进），开集目录 `task-types.json`（`design/data-schema.md`）；数据级任务零 C# 改动，定制任务加 1 个 handler + 1 处注册 + 1 条目录项（G1 完成定义）。
- **handler 扩展点**：`ITaskHandler { Id, OnEnter(ctx), OnExit(ctx) }` + 显式注册表；内置形态也实现同一接口（G1-10）；未知 id 分级 Fatal/Degrade（G1-04）。
- **步骤机**（G1-12，2026-12-07 落地）：三阶段 Prepare → Waiting → Complete；阻塞点支持协作式打断；`Next` / `Skip` / `Complete` 等价，`JumpTo` 可回跳；条件走 `StepConditionRegistry` 开集（内置 `observe` / `operate` / `quiz`），未注册即 Fatal + 停链，不当「立即完成」；`stepId = <clipId>.s<NN>` 全局唯一（含跨 clip），发布后只追加不改名。语义真源是 `design/steps.md`，代码在 `Commen/Steps/` 与 `Managers/StepDirector.cs`（场景级单例，见 §2）。旧 `IStep` / `StepData` / `ConditionData` / `StepConstant` 条件 id 已于同日按 P2 移除，不存在第二套步骤通道。

## 5 数据来源与资源（G2 / C-07）

- `IData` 四方法（现签名保留，`design/data-source.md` §2）：`AssemblyData` / `GetData` / `SaveData` / `ValidateData`；错误信息由新增 `ValidationReport` 承载（形态待裁决 D-04）。
- 来源链：`IDataSource` 异步读文本，至少 `StreamingAssetsSource` 与 `HttpSource`；远端失败回退本地同版本并告警；纯 http WebGL 被拒时启用 `BrowserFetchSource`（Q-05）。业务代码不见路径 / `File.*` / `UnityWebRequest`（G2-04）。
- 资源门面：`AssetsManager` 按 `assetsType` 分派 `Default` / `AB` / `AA`；`AA` 已由 K9（2026-12-21）接真：Editor/standalone 走 `Addressables.LoadAssetAsync`，WebGL 走 `aa/stage-index.json` + 浏览器 fetch jslib（`Assets/Plugins/Circuit3DFetch.jslib`）+ `AssetBundle.LoadFromMemoryAsync`，均经 `AddressableManager`/`AssetsManager` 门面；缓存键统一为资源 id（`design/assets.md`）。实验程序集 `CircuitView3D` 破例引用该门面（K9 边界：仅 AA 加载能力；CLI 桥接仍反射，见 `DECISION.md` `D-20261221-01`）。
- 单一真源：数据只在 `StreamingAssets/Config/`；web 同 URL 空间零镜像；WebGL 产物内副本是构建产物；manifest + sha256 对账（G2-07/G2-08/G2-11）。
- WebGL 约束（C-07）：运行时禁同步 IO；编辑器代码 `#if UNITY_EDITOR` 隔离；`Resources/` 只放必须常驻的极少配置，不当绕道出口。

## 6 桥与跨端（G3）

- 三通道：C#→JS 走 `.jslib` + `[DllImport("__Internal")]`（编译期绑定）；JS→C# 走 `SendMessage`（运行期按名查找，静默失败）；jslib 内部兜底。
- 信封 `{v, type, id?, payload}`，严格解析（整条丢弃 + 计数）；方向由显式表判定，不靠前缀猜（G3-04）。
- handler 注册表式分发（两端各一），新增消息只改契约 + 两端 handler + 登记，不新增 native 方法（G3-05）。
- 事件→桥白名单映射：`TaskEnteredEvent` / `TaskCompletedEvent` 等由 `EventBus<T>` 事件导出，业务代码不直接调 `BridgeEmit`（G3-11）。
- `ConnectionManager` 承载桥并置 `isInit`（需求 G3 交付物）；`Assets/link.xml` 保留桥程序集防 IL2CPP 裁剪（G3-02）。
- 细则与消息表见 `design/bridge.md` 与 `../../../contracts/bridge.json`。

## 7 分层不变量（跨目标）

1. **框架不碰业务**：框架程序集内不出现具体业务任务类型 id 与业务文案（G1-09，归属判据 J1~J3）；业务 id 只在数据与宿主 handler 注册处。
2. **契约先于实现**：字段 / 键名 / `stepId` / 消息表 / 桥三名先写 `design/`，两端同批；只改一端视为未完成（C-06）。
3. **开集优先**：任务类型 / 条件 / 消息 type / 资源类型用稳定字符串 + 目录 / 注册表；若用枚举只追加、不插入、不改序；未知标识显式报错（C-05）。
4. **可观测即基础设施**：日志走 `Framework.Utils.Log`（`[类名] 描述 { key=value }`，C-03）；桥统计 `{sent,dropped,unattached,malformed,unknown}` 经 `state.snapshot` 查询（G3-09）。
5. **门禁即验收**：单一入口命令跑全部静态门禁（数据校验 / 契约比对 / 禁用模式扫描 / 出包戳校验），负例自检，缺输入或缺产物必须红（C-08）。

## 8 当前 gap 与目标落点

| 能力 | 当前 | 目标落点 | 需求条目 |
|---|---|---|---|
| 事件总线 | `Commen/Events/EventBus.cs` 已落盘（泛型 + 快照优化） | 接 `CoreEvent` 分层与退订兜底，白名单映射桥消息 | C-04 / G3-11 |
| 启动等待链 | 无 | 管理器 `isInit` + 等待链 | C-02 |
| 数据加载/校验/装配 | `IData` 接口无实现 | `DataManager` + `IDataSource` | G1-07 / G2-01~03 |
| 任务开集 | 无 | `task-types.json` + handler 注册表 | G1-04/10 |
| 步骤机 | `Commen/Steps/` 已落地：三阶段 + 开集条件 + 单点校验 + EditMode 测试 22 项；桥 / UI / 动画未接 | 后接 G3 的 `step.*` 桥映射与任务层 `stepped` 形态 | G1-12 |
| 资源分派 | `AssetsManager`/`AddressableManager` 已接 `Default`/`AB`/`AA`（AA WebGL 走 stage-index + fetch）；`CircuitView3D` 破例引用门面 | 已覆盖 G2-06（缺口关闭，K9） | G2-06 + `D-20261221-01` |
| 桥 | `ConnectionManager` 空壳 | 三通道 + 注册表 | G3-01~13 |
| 测试 | `Framework.Tests.EditMode` 已建（步骤机 22 项） | 补 CLI FakeTransport 契约测试 | C-08 |
| CLI 控制通道 | 无 | `Framework.Cli`（传输）+ `Commen`（命令注册表）+ `cli/`（Node 服务端） | `DECISION.md` `D-20261207-02`（新增口径，不属 G1/G2/G3） |

gap 的完整证据见 `Research/05` §1。

## 9 参考来源与未决

- 程序集与单例现状：`architecture.md` §2、代码 `Assets/Framework/**/*.cs`。
- 历代演进与剥离边界：`Research/01` §1/§5（J1~J3）。
- 参考范式：`Research/02`（数据 / 步骤）、`Research/03`（桥 / 数据来源）。
- 步骤机契约：`design/steps.md`（三阶段 / 打断 / 跳转 / 事件 / 条件开集），代码 `Commen/Steps/`。
- 未决：Q-01（UI 归属）、Q-02（是否出 WebGL 包）、Q-07（web/tools/contracts 目录与通道）、D-03（真源双主）、D-04（`ValidationReport` 形态）。全部标「待裁决」，不自行拍板。Q-04（是否装 AA）已于 2026-12-21 由 `D-20261221-01`（K9）裁决：安装 `com.unity.addressables@1.22.4-t1` 并启用 AA 门面。

## 附录 A 网页的 stage provider（2026-12-09 增补）

- 页面数据里的 `stage.provider` 决定三维来源：`three`（info）、`unity`（training 与遗留 HUD 页）、`none`（welcome / start / menu / loading / knowledge）。
- Unity 运行时**按需启动**：`flow.needsUnity()` 列出的页面才触发 `session.ensureStarted()`；菜单与信息页不加载 Unity 产物。
- `#unity-canvas` 归应用级 `.fw-stage` 常驻（切页只切 `visibility`），three 宿主 `.fw-three-host` 归 info 页（离开即 dispose 并移除）。
- 字段真源见 `design/ui-schema.md`；决策见 `DECISION.md` `D-20261209-01`。
