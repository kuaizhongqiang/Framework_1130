# 参考项目调研：Unity↔web 桥 / 数据来源泛化 / 资产与 WebGL

读者：AI（Framework_1130 设计决策者）
类型：调研报告（只读参考，**不是本工程契约**）
权威：本文只归纳参考工程的事实与坑；本工程落地取舍仍以 `AGENTS.md` 与 `Assets/Framework/Docs/raw-requirement.md` 为准
状态：2026-11-30 完成；覆盖 3 个参考工程，结论均当场回查，无未回查的记忆线索
依赖：`AGENTS.md` §2.1（本工程现状：AA 未安装、管理器为占位、无 WebGL 出包流程）

---

## 0 调研范围与取证方式

| 工程 | 只读范围 | 用途 |
|---|---|---|
| MechanicalDesignManufacturingAutomationVirtualMuseum（下称 Museum） | `AGENT.md`、`docs/design/01-unity-web-bridge.md`、`docs/design/02-content-and-assets.md`、`docs/design/09-data-contract.md`、`docs/design/10-asset-pipeline.md`、`docs/architecture.md`、`web/src/unity/{bridge,loader,session}.ts`、`web/src/contracts/index.ts`、`web/src/data/index.ts`、`MechanicalMuseum/Assets/Plugins/*.jslib`、`Assets/Scripts/Bridge/BridgeProtocol.cs`、`BridgeBehaviour.md`、`Assets/Scripts/Net/*` | 桥三通道、消息表、数据契约、纯 http AA 坑 |
| Low-voltageElectricalSimulationSoftware（下称 Low-voltage） | `AGENT.md`、`Docs/README.md`、`Docs/design_ai/{Data,Content,BundlePipeline,Assets,Architecture}.md`、`Assets/Scripts/Models/Addressable/AddressableData.cs`、`Assets/Scripts/Managers/{GlobalAddressableMgr,GlobalAssetsMgr}.md`、`Assets/Scripts/Managers/InstManagers/InstShowManager.md` | 数据源三链分工、按 clip 装卸、展示池化、分层/事件/降级约定 |
| HumanAnatomyVirtualTraining_2026_v1（下称 HumanAnatomy） | 根 `Unity代码风格框架-设计方法论.md`、`MCP-STARTUP.md`；`Assets/StreamingAssets/*.json`、`Assets/Script/{Setup,Manager/GlobalDataMgr,Data/HumanBodyData,Data/Utility/GetDataUtility,BodyControl/BodyControl,InteractiveObj/BodyObj}.cs` | JSON 驱动人体展示、状态/材质切换、WebGL 落盘降级；展示/交互方法论 |

**取证纪律**：全部为只读文件读取，未改任何参考工程、未调用 Unity MCP、未手写 `.meta`；文中每条事实给出绝对路径与行号。标「建议/推断」的段落是基于事实面向 Framework_1130 的设计推论，不是参考工程的原文。

**补充线索回查说明（2026-11-30 第二轮）**：team-lead 提示 HumanAnatomy 根 `MCP-STARTUP.md` 属「展示/交互方法论第一手材料」，回查后确认**该判断不成立**：该文件是另一个 backend 项目（`projects/backend_Test/`，V1–V7 版本体系、vitest/tsx 命令）的 agentmemory MCP 启动指南（`MCP-STARTUP.md:1-61`），与人体展示/交互无关，且含 emoji（与该工程其它纪律不符）。故**不据此下任何设计结论**，仅在证据索引中如实登记；《Unity代码风格框架-设计方法论.md》则确为第一手方法论，已并入 §4.2.1。

---

## 1 Unity↔web 三条通道机制

### 1.1 三条通道（参考：Museum `docs/design/01-unity-web-bridge.md:9-17`）

| # | 方向 | 机制 | 绑定时机 | 写错的后果 |
|---|---|---|---|---|
| 1 | C# → JS（上行） | `Assets/Plugins/*.jslib` + `[DllImport("__Internal")]` | 编译期静态绑定 | **链接失败，构建即报错** |
| 2 | JS → C#（下行） | `unityInstance.SendMessage(GameObject名, 方法名, 值)` | 运行期按名查找 | **静默失败，只打日志** |
| 3 | jslib 内部转发 | `.jslib` 与构建同作用域，可直接用 `Module` / `SendMessage` / `HEAP8` / `ccall` | 同 1 | 同 1；逻辑分散难调试，**只在通道 1 不可用时使用** |

落地细节：

- **通道 1** 骨架固定为 `mergeInto(LibraryManager.library, { BridgeEmit: function(ptr){ ... UTF8ToString(ptr) ... } })`；string 参数在 JS 侧是指针，必须 `UTF8ToString`（2021.2 起取代 `Pointer_stringify`）。页面回调宿主契约名 `window.__museumBridge`，兼容 `window.Bridge.onUnityEvent`；两者都没有时**只 `console.warn` 丢弃、不抛**（跨端异常在 SendMessage 侧看不见，且会打断 Unity 主循环）。声明必须整段包在 `#if UNITY_WEBGL && !UNITY_EDITOR` 并给编辑器空实现。要返回字符串需 `lengthBytesUTF8` + `_malloc` + `stringToUTF8` 写调用方缓冲区再返回指针；int/float 可直接返回。（`docs/design/01` §2:19-33；`MechanicalMuseum/Assets/Plugins/BridgeEmit.jslib:9-31`）
- **通道 2** 的 `objectName` 是**场景里挂脚本的 GameObject 名**（不是类名/命名空间），目标方法必须 `public`，`value` 只能是 `string`/`number`/省略。禁止每帧调用（字符串查表），连续量按帧节流（≥0.2° 或 ≥50ms）或 Unity 侧插值；IL2CPP 会裁剪未引用方法名，需用 `link.xml` 保留桥程序集/类型。页面拿实例是异步的：团结引擎工厂函数叫 `createTuanjieInstance`（stock Unity 才叫 `createUnityInstance`），返回 Promise，必须 `await` 之后才有 `SendMessage`；加载器按「先探团结、再退 stock」写。（`docs/design/01` §3:35-41；`web/src/unity/loader.ts:216-225, 344-409`）
- **页面侧实现**：`createBridge()` 自己挂 `window.__museumBridge`，且只在 `window.Bridge` 缺失/非函数时补兼容转发，绝不覆盖别人已定义的同名转发；上行解析失败只计 `stats.malformed` 并告警，单个订阅者抛错不能拖垮其它订阅者，更不能抛回 Unity 调用栈；下行按 type 维护「最新期望状态」，≥50ms 节流 + 同值去重，`unattached` 的实例在未 attach 前的下行**不补发**。（`web/src/unity/bridge.ts:31-41, 143-188, 190-231, 268-286`）

### 1.2 信封格式（Museum `docs/design/01` §5:47-57；`web/src/contracts/index.ts:68-82, 277-335`）

```json
{ "type": "<消息名>", "payload": { ... } }
```

- 下行由页面序列化成 `{ "v":1, "type":..., "payload":... }`；**版本字段刻意不对称**：C# 的 `Emit` 只发 `{type,payload}`（JsonUtility 也不认多余字段），所以页面解析**允许 `v` 缺失，但给了就必须等于 1**——这样旧版 C# 能被新页面接住，而不是「缺版本号即丢包」自废。要收敛需两端同批改 `BridgeBehaviour.Emit` 与页面解析器。
- 严格解析：形状/v/type/载荷必需字段任一不符即返回 `null` 并计数丢弃，禁止「尽量解析」带 `undefined` 继续跑；未知 type 必须丢弃并留痕。

### 1.3 消息表（Museum v1.9，两端已实现，`docs/design/01` §5:59-81）

桥对象名 **`Bridge`**（挂 `BridgeBehaviour`，住在常驻 `1_Content`）；下行唯一入口 **`OnBridgeMessage(string json)`**；上行导出函数 **`BridgeEmit`**；三处常量对应 `Assets/Scripts/Bridge/BridgeProtocol.cs`、`web/src/contracts/index.ts`、`docs/design/01` §5（`BridgeProtocol.cs:6-15, 23-92`；`contracts/index.ts:90-143`）。

| 方向 | `type` | 载荷 | 触发时机 | 丢了会怎样 |
|---|---|---|---|---|
| C#→web | `boot.ready` | 无 | `1_Content` + `2_Room0` 均就绪 | 遮罩不解除，P0 阻断，**必要条件** |
| C#→web | `room.loadinfo` | `{scene,totalBytes,downloadBytes,bundles:[{name,bytes}]}`（整数，按体积降序） | 每次进厅/换厅探明包体量后一次 | 无「包多大/还要下什么」 |
| C#→web | `room.progress` | `{scene,progress,downloadedBytes,totalBytes,bytesPerSecond,stage}`（`download` / `unpack` / `loaded`） | AA 加载期间（≥1% 或 ≥250ms 一档） | 进度条/阶段不动 |
| C#→web | `room.entered` | `{scene}` | 换厅加载结束 | 遮罩不解除 |
| C#→web | `exhibit.focused` / `exhibit.blurred` | `{exhibitId}` | 进入/离开展品位态 | 展品卡不弹/不关 |
| C#→web | `exhibit.hovered` / `exhibit.unhovered` | `{exhibitId}` | 射线进入/离开展品（未点击） | 悬停提示不出现/停在上一件 |
| C#→web | `control.hovered` / `control.unhovered` | `{control}`（`prev` / `next`） | 射线进入/离开换件按钮 | 按钮无悬停提示 |
| C#→web | `room.request` | `{scene,source}`（`menu` / `transport` / `door`） | 3D 内点菜单/踩传送门/走序厅门 | 换厅不发起 |
| C#→web | `board.focused` / `board.blurred` | `{boardId}` | 点击展板/收起 | 图文板不弹/不关 |
| C#→web | `loading.start` / `loading.end` | `{reason}` | 换厅链 `SceneLoadingEvent`/`SceneLoadedEvent` | 无遮罩/遮罩不消失 |
| C#→web | `hud.minimap.changed` | `{visible}` | 小地图可见性已生效后（回执） | 页面按钮与事实不符 |
| web→C# | `room.switch` | `{scene}` | 点导航或应答 `room.request` | 点导航无反应 |
| web→C# | `exhibit.focus` | `{exhibitId}` | 从导航直选展品 | 无法定位展品位 |
| web→C# | `hud.minimap` | `{visible}`（幂等期望值，非 toggle） | 点顶栏小地图 | 小地图切不动 |
| web→C# | `hud.minimap.inset` | `{right,top}`（0–1 比例，视口宽/高=1） | 舞台安全区变化/启动补发 | 小地图被侧栏压住 |
| web→C# | `player.lock` | `{locked}`（幂等期望值） | 弹确认框开/合 | 弹框期间玩家仍可走动 |

设计惯例（原文要点）：每条消息都要能回答「谁产生、谁消费、丢了会怎样」；频率上限由源端控制（换厅 1% 一档约 100 条/次），桥不做二次节流；**禁止在 `Update` 里发连续量**；上行靠 `type` 分发，**禁止靠字符串前缀猜消息**（`docs/design/01:154-158`）。

### 1.4 两端契约同步纪律：改一处 = 未完成

- 红线原文：「桥消息、资源键、场景名、目录名都是契约——先写进 `docs/design/`，**两端同批**改；只改一端视为未完成」（Museum `AGENT.md:43`；同义见 `docs/architecture.md:53-58`）。
- 消息改名必须**三处同批**：设计文档 §5 + `BridgeProtocol.cs` + 页面代码（`web/src/contracts/index.ts` 与消费方）（`docs/design/01:158`；`contracts/index.ts:85-89`）。
- C# 侧常量集中在一个静态类，注释明写「散在代码里就会出现一端改了另一端静默失败」（`BridgeProtocol.cs:1-4`）。
- 每个 vN 新增/替换消息都在设计文档留完整段落（谁驱动、载荷为何这样设计、Unity 侧落点、降级行为），例如 v1.9 `player.lock`、v1.8 `hud.minimap.inset` 取代 `hud.aside`（`docs/design/01:83-99, 91-122`）。
- **建议（面向 Framework_1130）**：把「消息表 + 键名契约」做成单一事实源文件（可生成 TS union 与 C# 常量），并用静态门禁比对两端字段集合；参考 Museum 的 `tools/check-contracts.mjs` 字段集合比对口径（`docs/design/09-data-contract.md:245`）。

### 1.5 可扩展性与降级的现成范式

| 范式 | 参考实现 | 价值 |
|---|---|---|
| 幂等期望值而非 toggle | `hud.minimap` / `player.lock` / `hud.minimap.inset` 都发期望值、无回执或带独立回执（`docs/design/01:79-81, 135, 86`） | 重复点击、丢包、实例重连不会让两端状态越走越远 |
| 决策权归唯一权威端 | 3D 内点菜单只发「申请」`room.request`，页面校验场景后回 `room.switch`；确认对话框不进桥（`docs/design/01:131, 147-151`） | 加确认策略只改页面一处，Unity 不动 |
| 启动补发 | `boot.ready` 后页面补发 `hud.minimap` / `hud.minimap.inset` / `player.lock`，覆盖「attach 前点的开关被桥丢弃」（`web/src/unity/session.ts:337-352`） | 消除初始化窗口的静默丢消息 |
| 状态可达性看门狗 | `GlobalInputMgr.Update` 在锁持续 600s 后强制解锁并告警；`OnDestroy` 清静态镜像（`docs/design/01:88`） | 页面崩溃/刷新/旧页面不会把玩家永久锁死 |
| 未知消息降级 | 旧版 C# 收到新下行打「未知的下行 type」并忽略，行为退化到改动前；旧版页面不发则 Unity 保持原状（`docs/design/01:89, 98, 107, 114`） | 新旧版本可混跑，不需要原子升级 |
| 可观测计数 | `BridgeTransportStats {sent, dropped, unattached, malformed}` 把「静默失败」变成可排查数字（`web/src/unity/bridge.ts:51-61`） | 区分「没发」与「发了没到」 |
| 方向显式分组 | `BRIDGE_TYPES.upstream/downstream` 运行期判方向，**避免靠字符串前缀猜**（`web/src/contracts/index.ts:119-143`） | 新增消息只需登记一次，方向判定不靠命名约定 |
| 可选扩展字段容忍 | `room.progress` 的字节/阶段字段为可选；缺任意一项时 `loadBytes` 置 `null` 而不是写 0；解析器「没给就过，给了必须合法」（`contracts/index.ts:204-216, 399-413`；`session.ts:216-228`） | 老版 C# 不发也能收，「不可知」与「0 字节」不混淆 |

---

## 2 数据来源泛化：本地 JSON / AA / AB / built-in 的分工

### 2.1 低电压工程的「三链 + 运行时 JSON」分工（最接近 Framework_1130 的骨架）

`PackageType` 枚举即加载链路，**类型决定路径**（`Low-voltage/Assets/Scripts/Models/Addressable/AddressableData.cs:5-16`）：

| PackageType | 加载链路 | 配置类 / 加载键 | 适用 |
|---|---|---|---|
| `Default` | `Resources.Load` / 序列化直引用，不过包管理系统 | `DefaultPackageConfigSO.GetLoadKey() => id` | 本地直引、内置资源 |
| `AA` | `Addressables` 地址，支持远程热更/依赖管理/引用计数 | `AAPackageConfigSO.GetLoadKey() => address` | 需要热更与依赖的资产 |
| `AB` | `StreamingAssets` 的传统 AssetBundle，`UnityWebRequestAssetBundle` 手动管理生命周期 | `ABPackageConfigSO.GetLoadKey() => bundleName:assetPath` | 按业务粒度分包、按需装卸 |

统一门面 `GlobalAddressableMgr`：`LoadAssetRoutine<T>` 按 `config.PackageType` 分派三条链；**缓存键统一为 `config.id`，三种类型共用一份 per-id 缓存**；bundle 层才按 bundleName 缓存（`GlobalAddressableMgr.md:9-14, 29, 39-41, 43-53`；`GlobalAddressableMgr.cs:325-341`）。这正对应 Framework_1130 `AssetsManager` / `AddressableManager` 两个占位管理器未来要承担的分工；注意本工程目前 **AA 包尚未安装**（`AGENTS.md:6.5, 88`），Default 链是唯一立即可用的。

内容数据的第四类来源：`Assets/StreamingAssets/Data/*.json` 是运行期唯一源，`GlobalDataMgr.DelayInit` 用 `JsonReaderWriter.ReadAsync`（`UnityWebRequest`，WebGL 兼容）读入运行时缓存；运行期只读（写盘仅编辑器导出与成绩落盘两个例外）（`Docs/design_ai/Data.md:9-23, 27-41, 168-175`）。

### 2.2 web 与 Unity 如何共用同一份数据（Museum 范式）

```
data/                      唯一真源（人写、门禁校验）
  ├─ halls.json / audio.json / navigation.json / ui-strings.json
  ├─ exhibits/room0..5.json、media/room0..5.json、media/common.json
  ├─ models.json（tools/assets/registry.mjs 生成）
  └─ manifest.json（tools/sync-data.mjs 生成，不手写）
        │ node tools/sync-data.mjs（--check 只比对）
        ├─→ web/public/data/**                       web 用 fetch 加载
        └─→ MechanicalMuseum/Assets/StreamingAssets/Data/**   Unity 用 UnityWebRequest 读
```
（`docs/design/09-data-contract.md:9-31`）

- web 侧 `loadCatalog()`：先读 `manifest.json` 决定有哪几个厅，再并发取其余文件，所有跨文件引用解析成对象；任何 404 / 解析失败 / 悬空引用都抛可读错误，**不「尽量加载」**（`web/src/data/index.ts:194-285`）。
- 产物 URL 只在 `assetUrl()/mediaUrl()/audioUrl()` 一处拼，且 `url` 相对**发布根**而非 `data/`，否则拼成 `./data/media/...` 404（`web/src/data/index.ts:32-41, 163-192`）。
- Unity 侧用 `JsonUtility` 可解析的形状（避免 Newtonsoft 冲突），字段名两端**逐字一致**（camelCase），门禁 `tools/check-contracts.mjs` 做字段集合比对；场景几何（minimap/位姿/锚点）由 Unity 消费，内容（name/era/boards/media/view）由 web 消费，两者不各画一遍（`docs/design/09-data-contract.md:236-245`）。
- 不变量（门禁 `tools/check-data.mjs` 逐条实现）：`version===1`、ID 全局唯一、引用完整、归属一致、能力基线、计数一致、**两端分发逐文件 sha256 相同**、无 URL 直连（`http(s)://` 只许出现在 `source`）、产物对账（`docs/design/09-data-contract.md:224-234`）。

### 2.3 键名契约

| 工程 | 键空间 | 规则 / 例子 |
|---|---|---|
| Museum 数据 | 点号分段、全小写 ASCII、`-` 连接；`room0..room5`、`exhibit.<hall>.<slug>`、`media.<kind>.<hall>.<slug>[.<nn>]`（`kind=img|vid|map|voice`）、`model.<hall>.<slug>.<lod0|lod1>`、`bgm.<hall>`、`ui.<domain>.<key>` | `docs/design/09-data-contract.md:33-46` |
| Museum 展板贴图 | **一个键空间**：AA 键 = data 的 media 键逐字一致，如 `media.img.room2.<短 id>.01`；一厅一组、`PackTogether` | `docs/design/02-content-and-assets.md:60-75, 148-168` |
| Museum 展品模型 | Unity 侧 AA 地址 = 展品 id 同一空间（`exhibit.room4.<短 id>`、`exhibit.room5.<预制体名小写>`），一展品一包 `PackSeparately` | `docs/design/02-content-and-assets.md:103-145` |
| Low-voltage 资源 | `{器件}_{任务}_{资源}`（器件小驼峰、任务小写、资源 `model` 或两位序号）；**键就是包配置 id，运行时不做二次映射** | `Docs/design_ai/Content.md:77-90`；`Docs/design_ai/BundlePipeline.md:41-69` |
| Low-voltage bundle 名 | `Content/clip_{器件小写}`，**末段强制小写**（WebGL/Linux 大小写敏感，驼峰必然 404） | `Docs/design_ai/BundlePipeline.md:53-69` |

**建议（面向 Framework_1130）**：`Models/ProjectModels.cs` 的 `assetsType` 可直接映射为 `Default|AA|AB`，`assetsPath` 存「id/地址」而非 URL——即参考 Low-voltage「键就是加载 id、不二次映射」与 Museum「无 URL 直连」两条，避免把绝对地址写进数据。

---

## 3 纯 http 下 AA 深坑与既定绕行方案

### 3.1 症状与判据顺序（必须按顺序，不许跳步）

参考 Museum `AGENT.md:54-110`（§3.1，2026-11-18 线上踩半天的最贵坑）：

**症状**：3D 区进不去/换厅黑屏；`Non-secure network connections disabled` + `InvalidOperationException: Insecure connection not allowed`；同一台机器 Chrome 正常 Edge 报错、InPrivate 正常普通窗口报错。

**不是判据（恒真，别误判）**：`[GlobalAssetsMgr] 已就绪（运行时包字典 0 条）`、`[AddrMgr] 字典构建完成，包: 0`、`[WARN] 没有找到音频` —— 因为 `m_PackageDatabases` 是空数组、`PackageDB_Master.asset` 与 `Resources/Audio/` 都不存在；有效的是同一行里的 **`AA 场景: N`**（`SceneAAConfig` 有 6 条）。

**判据顺序**：

1. **先排浏览器缓存**（占一半以上）：InPrivate 正常/普通窗口报错 = 旧 wasm 缓存。四件 URL 必须带 `?v=<buildStamp>`，标记由 `tools/unity/publish.mjs` 写进 `build-info.json`，`web/src/unity/loader.ts` 拼到 URL；F12 看 `WebGL.wasm` 的 URL 含 `?v=...` 且 200（不是 `from disk cache`）。不许靠「让用户清缓存」收尾。
2. **再排路径**：四件 URL 必须是 `<站点前缀>/unity/<key>/Build/…`，不能是站点根 `/unity/…`（挂子路径时绝对路径打到反代根全 404）。`loader.ts` 的 `resolveSiteBase()` 从构建产物自身位置反推站点根（`web/src/unity/loader.ts:131-161, 198-214`）。
3. **再确认产物真换了**：`Get-FileHash` 线上 `WebGL.wasm` vs 本地；`curl -sI` 看 `Content-Length` 等于本地大小。注意 `buildStamp` 按**四件一起算**（曾出现 wasm/framework/loader 逐字节相同、只有 `.data` 变化的情况）。
4. **最后才怀疑引擎，且已定性别再试**：团结引擎 2022.3.62t16 的 `PlayerSettings.insecureHttpOption` 改不动行为（设 `AlwaysAllowed` 读回也是 2、全量重编译后 wasm 逐字节相同、运行时仍抛异常）——引擎侧未接通该设置，配置层无解。禁止把「上 HTTPS」当默认结论（部署只有 http），也禁止再调 `insecureHttpOption` / `webGLDataCaching` / 浏览器「增强安全模式」。

### 3.2 既定绕行：浏览器 `fetch` + `AssetBundle.LoadFromMemoryAsync`

- 通道 1（jslib）负责取字节：`MuseumFetch_Begin(idPtr,urlPtr,goPtr,methodPtr)` 在 JS 侧 `fetch(url,{cache:'no-cache'})` → `arrayBuffer()` → `Module._malloc` → `HEAPU8.set` → `SendMessage(go, method, id+'|'+ptr+'|'+size+'|ok')`；失败回 `id|0|0|<err>`；`MuseumFetch_Free(ptr)` 由 C# 拷完字节后释放。只回传 `ptr+size`，避免 base64 33% 膨胀（`MechanicalMuseum/Assets/Plugins/MuseumBundleFetch.jslib:1-46`；`Assets/Scripts/Net/MuseumBundleFetch.md:9-38`）。
- C# 侧职责边界：本通道**只取字节**；变成可用 AssetBundle 由上层做（诊断探针给出 `LoadFromMemoryAsync` 用法：`Assets/Scripts/Net/BundleFetchProbe.md:9-32`）。
- 三个必守细节：① 必须给站点内相对路径（绝对 http URL 会被挡），`ToSitePath()` 把 `http://host/prefix/x` 转 `/prefix/x`；② `catalog.json` 里的 bundle id 带 `{UnityEngine.AddressableAssets.Addressables.RuntimePath}` 占位符，直接 fetch 会 404，必须经 `ExpandAddressableId()` 展开（`AGENT.md:104-107`）；③ 堆指针 32 位，`Marshal.Copy` 不需要 unsafe；若构建裁剪掉 `_malloc/_free` 会显式报 `malloc failed`，不要静默降级。
- 附带无害现象：`webGLDataCaching:1` 在 http+非 localhost 下打印 `Cache API is not supported` 属回退；`config.uca.cloud.tuanjie.cn` 的 CORS 报错是云端配置，与部署无关（`AGENT.md:108-110`）。
- WebGL 构建口径配套：压缩设 `Disabled`（否则 `*.br/*.gz` 需服务端回 `Content-Encoding`）；AA 自动构建在 `BuildPlayer` 期间临时关闭，避免同会话两次构建触发 `Cannot read BuildLayout header`（`docs/design/02-content-and-assets.md:40-52`）。

**建议（面向 Framework_1130）**：本工程 `AGENTS.md:88` 明确 AA 未安装、无 WebGL 出包流程。若本期要上 WebGL+AA，先把这条判据顺序与 fetch 通道作为设计前置写进契约，不要等到线上再踩；如果本期只做 PC，则 `Default`（Resources/直引）+ 本地 JSON 是最小可闭环组合。

---

## 4 模型展示：可复用的展示、交互、数据加载做法

### 4.1 Low-voltage：数据驱动 + 按 clip 装卸 + 池化展示

| 做法 | 具体文件与证据 | 可借鉴点 |
|---|---|---|
| 一 `ProjectClip` 一包，配置 id = JSON 字段里写的值 | `Docs/design_ai/BundlePipeline.md:22-26`（三条铁律）、`41-69`（命名） | 资源键不引入第二套映射；把「数据源类型 + 加载键」写进配置 SO |
| Provider 可扩展点 | `IContentProvider` + `ContentResourceEntry`（`Docs/design_ai/BundlePipeline.md:114-145`）；`InfoSpriteProvider` + 通用 `ModelPrefabProvider`（同文档 `:107, 119`） | 新增一类资源 = 实现一个 Provider 并登记，不动 id 规则/构建/对账 |
| 按业务单元装卸（进内容态载、离则卸；换 clip 先卸后载） | `Docs/design_ai/BundlePipeline.md:147-172`；门面 `Assets/Scripts/Managers/GlobalAssetsMgr.md:16-40, 42-58` | `token` 作废在途结果；`ClipReadyEvent` 供异步加载后的补装配 |
| 卸载三步顺序：池 → 缓存 → bundle | `Docs/design_ai/BundlePipeline.md:174-186`；`GlobalAssetsMgr.md:55` | 漏任一步会导致二次进入同一器件 `MissingReferenceException`；直接对应 Framework_1130 的池化/缓存/管理器分层 |
| 展示专用池化管理器 | `Assets/Scripts/Managers/InstManagers/InstShowManager.md:1-23`（`Show/Hide/SetShowRootActive`，`AllowEmptyPackageKeys=true` 按需加载） | 展示实例不参与步骤交互；宿主默认失活省渲染相机，首次激活才初始化 |
| 全局包同批构建 / 按 bundleName 卸载 | `Docs/design_ai/BundlePipeline.md:228-232`（`CameraBg/camerabg`、`RoomOne/roomone`、`UI/ui`、`Fonts/font`；`BuildWith` 声明依赖） | 避免 Unity 复制依赖导致体积翻倍；全局包无 clipId，只能按 bundleName 卸 |
| 图像 LRU + 通用异步取件 | `GlobalAssetsMgr.md:5-10, 19-20, 37-39`（`MaxCachedImages=32`、命中刷新 LRU、淘汰销毁 Sprite+Texture） | 图片/图集类展示的轻量缓存 |
| 房间图标按 id 取、不按下标配对 | `Docs/design_ai/BundlePipeline.md:232`（`RoomOneDynamicMgr` 消费） | 加载会跳过失败项，返回列表可能短于入参 |
| 素材缺失不阻断流程：`taskActive:false` 停用该步 | `Docs/design_ai/Assets.md:80-88`（断路器测量无素材、主令电器无动画等缺口清单） | 「内容缺席即空缺」；占位预制体子节点名 `__PLACEHOLDER__`，真素材同名替换、流水线零改动（同文档 `:9-17, 39`） |
| 相机背景图走全局包、运行期写材质 | `Docs/design_ai/Assets.md:43`：`CameraBg/camerabg` 两张图同一包，`CameraBg.LoadBgTextures()` 写入 `_Texture_1`/`_Texture_2`，`_CutTex` 淡入切换 | 展示资源与业务 clip 解耦的固定套路 |
| AB 两条铁律：bundle 名小写 + 包配置 `sourceAsset` 留空 | `Docs/design_ai/Assets.md:45-48`；`BundlePipeline.md:61-69` | 前者防 WebGL/Linux 404，后者防贴图/预制体被打进 `resources.assets` 造成 AB 白打 |
| 结构分解动画用 Legacy `Animation` 精确控帧 | `Docs/design_ai/Assets.md:67-71`；`Architecture.md:110`：`normalizedTime=0/1` + `Play/Sample/Stop`，手动逐段 / 完成后自动整段循环 | 展示动画需要可打断的精确控制，不用 Animator |
| 视频直读不入包 | `Docs/design_ai/Assets.md:77`：`TaskPrincipleController` → `TaskPrinciplePanel.LoadVideo`，`StreamingAssets/Video/{videoName}.mp4`，缺文件打 Error 跳过 | 与 Low-voltage §2「视频不入包」一致 |
| UI 三元组 + 绑定规则 + 订阅「先退后订」 | `Docs/design_ai/Architecture.md:55-74`：`CanvasBase` 常驻注册、`PanelBase` 由 `UIPrefabUtil.Get(类名)` 同步取件、`ControllerBase<TView>` 常驻并在 `OnViewBound` 订阅；优先 `[RequireController]`，否则名字约定 | 面板每次重建都重跑 `Start→Bind→OnViewBound`，不退订会重复触发 |
| 枚举只能往后追加 | `Docs/design_ai/Architecture.md:101`：`ConditionType` 已序列化进 prefab，插中间会让既有步骤类型错位 | 通讯消息枚举/数据源类型枚举同理：追加而非插入 |
| 分层 + 事件总线解耦 | `Docs/design_ai/Architecture.md:9-21, 113-123`：8 层职责；`EventBus<T>` 强引用，订阅方 `OnDestroy` 必须退订；交互链 `GlobalInteractiveMgr` 射线 → `InteractiveBase` 的 `MoEnter/MoExit/MoClick…` | 与本工程 `IObj` + `InteractiveBase` 骨架直接对应（`AGENTS.md:70-72`） |

### 4.2 HumanAnatomy：StreamingAssets JSON 驱动的人体展示与状态切换

| 做法 | 具体文件与证据 | 可借鉴点 |
|---|---|---|
| 单一 JSON 真源 + `UnityWebRequest` 异步读 | `Assets/Script/Manager/GlobalDataMgr.cs:73-105, 109-160`：`Application.streamingAssetsPath` + `HumanBodyData.json` → `JsonUtility.FromJson<HumanBodyAllData>`，按性别取 `maleData/femaleData` | WebGL 下不能用同步 IO；`UnityWebRequest.Get` 是必需形态 |
| 数据结构 | `Assets/Script/Data/HumanBodyData.cs:8-47`：`sexual`、`List<BodySystemData>`、`List<BodyObjData>{id,name,engName,morphology,posDesc,function}`；`BodyObjData.Equals/GetHashCode` 按 id | 层级数据（系统→器官）用 id 做键；数据结构本身可平铺给 `JsonUtility` |
| 场景对象按 id 自动绑定数据 | `Assets/Script/InteractiveObj/BodyObj.cs:39-67`：`DelayInit` 等 `GlobalDataMgr.IsInit`，`GetBodyObjDataById(RemapDataName(), type)`；`:132-162` 去 `_L/_R` 后缀 | **场景物体名即数据键**，布展即配数据；与 Museum「`_objId` = AA address」同构 |
| 状态→材质/可见性 | `BodyObj.cs:71-119`：`SetStatus` 触发 `OnStatusChanged`，`ObjStatus.Show/Trarnsition/Hide` 切正常/透明/隐藏，点击开详情面板并出提示 | 展示态用状态机 + 事件通知 UI，不直接改 UI |
| 注册表 + 性别切换 | `Assets/Script/BodyControl/BodyControl.cs:21-44, 46-100, 175-220`；`GlobalDataMgr.cs:331-437`：淡出→切状态与模型→淡入三阶段进度，切换时清字典并重注册所有 `BodyObj/SystemObj` | 切换驱动的加载/注册用「期望数量 + 超时等待」收口，避免竞态 |
| 反向生成数据（场景→JSON） | `Assets/Script/Data/Utility/GetDataUtility.cs:20-34, 41-75, 108-127`：遍历层级收集数据、按物体名去后缀去重、`SetHumanBodyData` 写回 | 缺内容时可先从已布展场景反推数据骨架（Museum 旧库导不出时也用了同思路，见 `docs/design/09-data-contract.md:253-262`） |
| WebGL 落盘降级 | `GlobalDataMgr.cs:165-204`：`#if UNITY_WEBGL && !UNITY_EDITOR` 写 `Application.persistentDataPath`，PC/Editor 写 `StreamingAssets` | 数据回写在 WebGL 必须换路径，否则静默失败 |
| 启动等待链 | `Assets/Script/Setup.cs:14-55`：依次等 `GlobalDataMgr`/`GlobalInteractiveMgr`/`GlobalCameraMgr` 的 `IsInit`（各 5s 超时）再切场景 | 与 Framework_1130 `SingletonGlobalMgr.DelayInit` 的 `isInit` 约定直接对应（`AGENTS.md:66-68`） |

### 4.2.1 方法论层：HumanAnatomy 根文档的 13 条原则（第一手材料）

文件 `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md`（下称《方法论》）。原文自述「方法论本身不绑定到任何具体实现」，每条附模式佐证（`:1-7`）；附录速查表在 `:933-950`。与展示/交互及本工程骨架最直接相关的条目：

| # | 原则（原文行号） | 与展示/交互的对应关系 |
|---|---|---|
| 1 | 显式生命周期管理 `:9-54`：`DelayInit` 主动等 `IsInit`，不靠 `Awake/Start` 执行顺序碰运气（30+ Manager 时会脆弱） | 与 `Setup.cs:14-55`、`BodyObj.cs:39-67` 的实测代码一致；本工程 `SingletonGlobalMgr` 的 `DelayInit` 已具备此形态，只需在末尾置 `isInit`（`AGENTS.md:66-68`） |
| 2 | 单一职责边界 `:58-92`：`Manager/`（全局状态）/ `Interactive/`（交互反馈）/ `UI/`（表现）三层，每层只依赖下层，UI 不直接改 Manager 数据 | 对应本工程 `ServeBase`/`Objects`/`Components` 分层与依赖方向（`AGENTS.md:45-62`） |
| 3 | 全局状态收敛入口 `:95-151`：单点访问 + `OnDataChanged` 事件通知；反模式是各模块缓存副本（`cachedName` 不再同步） | 与 web 侧「状态权威在 web、产生者不回推」（Museum `docs/architecture.md:22-28`）同构；跨端桥消息就是这套通知机制的延伸 |
| 4 | 控制反转优于服务定位 `:153-206`：优先 `[SerializeField]` 注入 / 自身 `GetComponent`，只有跨模块全局资源才用 `GlobalXXX.Instance` | 本工程 `InteractiveBase` 已用 `[OwnerRegister]` 转发而非全局查找（`AGENTS.md:70-72`） |
| 5 | 协程「开始→可取消→完成」`:209-255`：持有 `Coroutine` 引用才能 `StopCoroutine`，「开火后忘记」不可取消 | 与 Low-voltage 的 `token` 作废在途加载、`Run/Halt` 挂管理器（`AGENT.md:41`）同一诉求 |
| 6 | 可观测性即基础设施 `:257-279`：结构化日志 `[ClassName] 描述 { key=value }`，日志是运行时唯一书面记录，要能被 grep | 对应本工程 `Framework.Utils.Log` 唯一日志出口（`AGENTS.md:100`）；跨端桥的 `BridgeTransportStats` 也是可观测性实例 |
| 7 | 纯数据与行为分离 `:281-325`：数据类只装字段，计算/校验/转换放独立服务，否则序列化边界被打破 | 对应本工程 `Models/ProjectModels.cs` 骨架与 `IData` 接口（`AGENTS.md:74-78`） |
| 8 | 每层只解决一个抽象层级 `:327-368` | 桥的编解码 / 节流 / 业务派发应分层，不与策略代码混写 |
| 9 | 状态机优于布尔组合 `:370-416`：3+ 状态用枚举，并显式检查转换规则（如 `Transitioning` 期间拒绝新指令） | 与 `BodyObj` 的 `ObjStatus.Show/Trarnsition/Hide` + `SetStatus` 实测一致（`BodyObj.cs:71-119`）；跨端会话也用了 `boot/loading/ready/failed` 四态机（Museum `session.ts:35-36, 230-239`） |
| 10 | 前置条件检查优先 `:418-454`：先校验空值/范围/状态，再执行 | 与桥侧 `HasField(json, field)` 缺字段丢弃、`loadBytes` 缺字段置 null 同口径（`BridgeBehaviour.md:28-31`；`session.ts:216-228`） |
| 11 | 接口契约优先于抽象继承 `:456-572`：`IInteractive` 声明能力、`InteractiveBase` 实现共享基础设施；反例是基类塞满子类用不到的字段 | 与本工程 `Interfaces/IObj.cs` + `Objects/InteractiveBase.cs` 的既有设计**完全一致**，可视为该设计的书面方法论依据（`AGENTS.md:70-72`） |
| 12 | 层级容器模式 `:574-727`：Canvas→Panel→子组件，每层只管下一层不越级；场景物体同理（Controller→BodyObj→Renderer） | 展示面板/展位树的职责边界依据；避免「Panel 直接操作兄弟 Panel」 |
| 13 | Mono 父级集中转发 + 子级纯 C# 类 `:729-931`：1 个 Mono + N 个普通类 + 字典注册；子对象通过构造函数注入父 Mono 引用执行协程 | 原文佐证代码即 `ControlListPanel` / `SystemToggleUtility` / `BodySelectBtnUtility`（`:749-886`），正是 HumanAnatomy 的展示控件树；适合本工程交互对象数量增长时避免 Mono 碎片化 |

**建议（面向 Framework_1130，推断）**：《方法论》§9/§11/§12/§13 与现有 `IObj`/`InteractiveBase`/`SingletonGlobalMgr` 骨架同向，可作为「通讯拓展性」中**接收端 handler 表**的组织原则：一个 Mono 桥入口（对应 §13 的父 Mono）+ 一组纯 C# handler 按 type 字典注册（对应 §13 的子级纯 C# 类），事件订阅"先退后订"（Low-voltage `Architecture.md:74`）。

### 4.3 Museum：GLB 白膜 + sidecar + 注册表（web 侧模型展示）

- 一件展品 = 三维模型 + 图文 + 展品位；图文在 web、模型检视走 Three.js、展品位在 Unity（Museum `docs/design/02-content-and-assets.md:9-19`）。
- GLB 硬性白膜：不允许贴图（`images/textures/samplers` 都为空），材质只留 factor/alphaMode/name；贴图后挂便于换皮/按需加载/CDN 缓存（Museum `docs/design/10-asset-pipeline.md:87-97`）。
- sidecar 记录材质槽→贴图、包围盒、朝向、缩放；`data/models.json` 注册表由生成器产出；`check-glb.mjs` 逐条校验（无贴图、三角面预算、材质名一一对应、包围盒误差 <1%、文件 <8MB、贴图落地）（同文档 `:126-174`）。
- 美术重做后一条命令重算 web 侧并写出 Unity 导入清单 `unity-sync.json`，Unity 侧只读清单不猜路径（同文档 `:196-241`）。

**给 Framework_1130 的综合建议（推断）**：Low-voltage 的「配置 id = 加载键 + PackageType 分链 + 池化展示」最适合做 `AssetsManager`/`AddressableManager` 的骨架；HumanAnatomy 的「JSON 层级数据 + 场景物体名即键 + 状态→材质」适合做交互对象的展示态；Museum 的「白膜 GLB + sidecar + 生成式注册表」适合做 web 侧模型统一口径。**但本工程目前 AA 未安装、无 WebGL 出包流程**（`AGENTS.md:85-90`），这些属于目标态设计，不能当作现状。

---

## 5 对「web-unity 通讯拓展性」的启示

### 5.1 可扩展消息表怎么设计

1. **单一契约源 + 静态类型**：`BridgePayloadMap` 把每个 `type` 映射到精确载荷形状，发与收都拿准确类型（`web/src/contracts/index.ts:185-266`）；方向用 `BRIDGE_TYPES.upstream/downstream` 显式登记（`:119-143`）；C# 侧对应一个常量类分 `Up`/`Down`/`Field` 三层（`BridgeProtocol.cs:23-156`）。新增一条消息 = 加枚举项 + 载荷形状 + 两端 handler，不需要新通道。
2. **一个下行入口**：`SendMessage` 只认 `OnBridgeMessage`，方法越多越容易与页面漂移（`BridgeBehaviour.md:40`）；上行只认 `BridgeEmit`。扩展在「信封里的 type」而非「新增 native 方法」。
3. **版本号与可选字段**：信封带 `v`（允许缺失但给了必须匹配）+ 可选扩展字段容忍（`contracts/index.ts:68-82, 399-413`），使新旧版本灰度共存；破坏性变更才升版本（`docs/design/09-data-contract.md:35`）。
4. **扩展方式类比 Low-voltage Provider**：Low-voltage 明确「新增一类内容 = 一个 `IContentProvider` 实现 + 登记列表，其余复用」（`Docs/design_ai/BundlePipeline.md:112`）。桥侧可对应「新增一类消息 = 一个 handler + 登记表项，编解码/节流/计数/降级复用」。
5. **频率作为契约的一部分**：把节流阈值、成对性、是否可每帧写进消息表（如 `room.progress` 的 1%/250ms、`exhibit.hovered` 只在进出各一条），防止后续实现者随手在 `Update` 发连续量（`docs/design/01:101-114, 154`）。

### 5.2 如何避免字符串前缀猜消息

- 用**显式方向表**而不是 `type.startsWith('hud.')` 之类判断方向（`contracts/index.ts:119-143`，注释原文「运行期判方向、日志分类都用它，避免靠字符串前缀猜」）。
- 用**判型后的 `switch`/Map 分发**：`isBridgeType` + `payloadMatches(type,payload)` 先严格校验，再按 `type` 查 handler 表（`contracts/index.ts:277-325, 337-397`；`bridge.ts:143-175`）。未知 type 进 `malformed` 计数，不做「尽量解析」。
- 点号命名空间（`room.*` / `exhibit.*` / `hud.*`）只是**可读性约定**，不是分发依据；同名前缀的两条消息（`hud.minimap` 下行 vs `hud.minimap.changed` 上行回执）靠方向表区分。
- 载荷字段也用常量/类型约束，不靠字段存在性魔术：`JsonUtility` 分不出「缺字段」与「默认值 false」，所以 C# 侧对布尔下行做原文存在性检查 `HasField(json, field)`，缺字段就告警丢弃（`BridgeBehaviour.md:28-31`）。

### 5.3 如何降级

| 场景 | 参考做法 |
|---|---|
| 旧 C# 收到新消息 | 打「未知的下行 type」并忽略，退化到改动前行为（`docs/design/01:89, 98, 107, 114`） |
| 新页面收旧 C# | 允许 `v` 缺失；可选扩展字段缺失就整块置 `null` 不显示，不写 0（`contracts/index.ts:74-76`；`session.ts:216-228`） |
| 页面无实例 / 未 attach | `unattached` 计数 + `boot.ready` 后补发幂等期望值（`bridge.ts:196-200`；`session.ts:337-352`） |
| 编辑器/桌面端没有页面 | `#if UNITY_WEBGL && !UNITY_EDITOR` 分支里直接发框架事件，保证 Play 模式仍能换厅（`docs/design/01:147-151`） |
| 页面崩溃 / 旧页面卡住 Unity | 看门狗超时强制解锁 + `OnDestroy` 清静态镜像（`docs/design/01:88`） |
| 长耗时 IO 与 UI 装配时序 | `ClipReadyEvent` 在遮罩关闭前发布，消费方据此补装配；失败也发结束事件，不把用户卡在遮罩里（`Docs/design_ai/BundlePipeline.md:163-169`） |
| 数据/资源缺席 | 显示「暂未开放」「资料整理中」而不是空白/假装有；不打 404（`docs/design/09-data-contract.md:67, 101`；`docs/design/02-content-and-assets.md:54-58`） |
| 宿主服务未注入 | Low-voltage `Setup` 先 `RegisterHostAdapters()`（高亮/视频），未注册则静默降级；交互高亮经 `IHighlightService`，未注入宿主服务时静默降级（`Docs/design_ai/Architecture.md:27, 121`） | 桥/展示层同理：页面未挂回调、高亮服务缺失都不应抛异常打断主循环 |
| 初始化窗口丢指令 | Low-voltage `SceneLoadingEvent` 首帧延后一发，避免遮罩建在正在淡出的旧 Canvas 上（`Docs/design_ai/BundlePipeline.md:170`）；UI 订阅「先退后订」（`Architecture.md:74`） | 与 Museum 的 `boot.ready` 补发同一类时序治理 |

---

## 6 可复用 vs 必须改

### 6.1 可直接复用（设计思路 / 契约形态，非代码照搬）

| 项 | 来源 | 复用理由 |
|---|---|---|
| 三通道边界、`.jslib` 骨架、`UTF8ToString`、编辑器空实现 | Museum `docs/design/01` §2-4、`BridgeEmit.jslib` | Unity WebGL 跨端只有这三条路，与项目无关 |
| 信封 `{type,payload}` + 方向分组 + 严格解析 + 可选字段容忍 | Museum `contracts/index.ts` | 与语言无关的新增消息范式 |
| 幂等期望值 / 回执 / 启动补发 / 未知 type 忽略 / 看门狗 | Museum `docs/design/01` §5 各版本段落 | 降级语义清晰，新旧可混跑 |
| `PackageType` 三链 + 统一缓存键 + 按 id 取件 | Low-voltage `AddressableData.cs`、`GlobalAddressableMgr.md` | 直接映射本工程 `AssetsType`/`assetsPath` 与双管理器 |
| Provider 式扩展点 + 对账（Error 阻塞 / Warning 只列） | Low-voltage `Docs/design_ai/BundlePipeline.md:107-112, 103-104` | 新增数据源类型不改流水线 |
| 按业务单元装卸 + token 作废在途 + 就绪事件补装配 + 卸载三步顺序 | Low-voltage `Docs/design_ai/BundlePipeline.md:147-186` | 避免二次进入必炸的典型坑 |
| 分层数据 JSON + 物体名即键 + 状态→材质 + 启动 IsInit 等待链 | HumanAnatomy `GlobalDataMgr.cs`、`BodyObj.cs`、`BodyControl.cs`、`Setup.cs` | 与本工程 `InteractiveBase` / `SingletonGlobalMgr` 骨架同构 |
| 13 条设计方法论（显式生命周期 / 状态机 / 接口契约 / 层级容器 / 1 Mono + N 纯 C# 类） | HumanAnatomy `Unity代码风格框架-设计方法论.md:9-931`（速查 `:933-950`） | 是本工程现有 `IObj`/`InteractiveBase`/`SingletonGlobalMgr` 设计的书面依据，可直接作为 handler 表与交互对象树的组织原则 |
| 宿主适配器未注入静默降级 + 事件订阅先退后订 + 枚举只追加 | Low-voltage `Docs/design_ai/Architecture.md:27, 74, 101, 121` | 避免「服务没接上就崩」「面板重建重复订阅」「枚举插队导致既有 prefab 错位」 |
| 单一真源 + 脚本双向分发 + 门禁 sha256 对账 | Museum `docs/design/09-data-contract.md:9-31, 224-234` | 解决「web 与 Unity 数据一致性」的核心机制 |
| 纯 http AA 判据顺序 + fetch/LoadFromMemory 绕行 | Museum `AGENT.md:54-110`、`MuseumBundleFetch.jslib` | 部署环境只有 http时的唯一已验证路径 |

### 6.2 必须改 / 不能照搬

| 项 | 原因 |
|---|---|
| Museum 的具体消息名与载荷（`room.*`/`exhibit.*`/`board.*` 等 21 条） | 属业务词汇，Framework_1130 是任务参数/器件展示场景；只复用「表结构 + 纪律」，名字按本工程需求重定 |
| `Bridge` 对象名与 `OnBridgeMessage` 方法名 | 是场景契约，可改名但必须三处同批；本工程应定自己的名字并写进契约 |
| `window.__museumBridge` / `window.Bridge` 宿主名 | 工程专有；可换名，但 jslib 与页面两处必须一致，且保留「未挂只告警不抛」 |
| 团结引擎专有工厂 `createTuanjieInstance` / `buildStamp` 四件口径 | 本引擎确为团结 `2022.3.62t16`（`AGENTS.md:16-17`），此点**可复用**；但若换 stock Unity 需保留「先团结后 stock」的探测顺序 |
| Low-voltage 的 `{器件}_{任务}_{资源}` 键与 `clip_*` 粒度 | 绑定低压电器四步业务；本工程应替换成自己的任务/资产键规则，但保留「键即加载 id、不二次映射」与「末段小写」 |
| HumanAnatomy 的男女双份 JSON + `_L/_R` 后缀去歧义 | 人体展示专有；本工程若无非对称双侧模型，不需要这套重映射 |
| Museum 的 GLB 白膜 + HDRP→glTF ORM 通道映射 | 只在 web 侧 Three.js 模型检视需要；本工程若无 Three.js 检视可只保留「sidecar + 注册表 + 对账」思路 |
| AA / AB / WebGL 出包全部流程 | 本工程 **AA 包未安装、无 WebGL 出包流程、管理器为占位**（`AGENTS.md:85-90`）；照搬会造出无法编译/无法验证的接口 |
| 把「上 HTTPS」当默认解法、调 `insecureHttpOption` | Museum 已实测无效且部署只有 http（`AGENT.md:95-102`）；本工程若遇同类问题按 §3 判据顺序走 |

---

## 7 证据索引

### 7.1 MechanicalDesignManufacturingAutomationVirtualMuseum

- `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/AGENT.md`：§1 纪律与索引 `:12-18`；§3 红线 `:40-54`（含 #2 契约两端同批、#13 纯 http AA）；§3.1 深坑 `:56-110`；§5 命令 `:121-153`。
- `.../docs/architecture.md`：§1 拓扑与状态权威 `:9-28`；§4 分层不变量 `:53-58`。
- `.../docs/design/01-unity-web-bridge.md`：§1 三通道 `:9-17`；§2 C#→JS `:19-33`；§3 JS→C# `:35-41`；§4 jslib 内部 `:43-45`；§5 信封/消息表 `:47-81`、v9 `:83-89`、v8 `:91-99`、v4 `:124-131`、频率与设计要求 `:154-158`；§6 加载器 `:167-177`。
- `.../docs/design/02-content-and-assets.md`：§1 展品定义 `:9-19`；§2 旧数据形态 `:21-27`；§3 资产两条线 `:29-38`；§4 WebGL 构建 `:40-52`；§5 展板/模型键 `:60-168`。
- `.../docs/design/09-data-contract.md`：§1 文件布局与唯一真源 `:9-31`；§2 ID/坐标/时间约定 `:33-46`；§3 schema `:48-164`；§4 旧结构映射 `:166-193`；§6 不变量 `:224-234`；§7 两端消费与字段名一致 `:236-245`；§9 旧库取证 `:253-262`。
- `.../docs/design/10-asset-pipeline.md`：§1 目录 `:9-33`；§3 HDRP→glTF 映射 `:64-85`；§4 白膜 `:87-97`；§5 sidecar `:126-161`；§6 校验 `:163-174`；§9 重做同步 `:196-241`。
- `.../web/src/unity/bridge.ts`：常量 `:31-41`；接口/统计 `:43-92`；选项 `:94-116`；上行 dispatch 与 window 宿主 `:143-188`；下行节流 `:190-231`；`send`/`flush` `:244-286`。
- `.../web/src/unity/loader.ts`：错误分类 `:19-40`；`build-info` `:70-90`；站点根 `:131-161`；四件 URL 与 buildStamp `:198-214`；工厂探测 `:216-225`；`createUnity` `:344-430`。
- `.../web/src/unity/session.ts`：快照字段 `:35-108`；`payloadMatches` 相关 `:209-228`；上行订阅与补发 `:335-503`；下行代理 `:595-639`。
- `.../web/src/contracts/index.ts`：信封版本不对称 `:68-82`；类型与方向分组 `:90-143`；`BridgePayloadMap` `:185-266`；严格解析 `:277-325`；序列化 `:332-335`；载荷校验 `:337-423`。
- `.../web/src/data/index.ts`：base `:32-41`；`assetUrl/mediaUrl/audioUrl` `:163-192`；`loadCatalog` `:194-285`。
- `.../MechanicalMuseum/Assets/Plugins/BridgeEmit.jslib:1-31`。
- `.../MechanicalMuseum/Assets/Plugins/MuseumBundleFetch.jslib:1-46`。
- `.../MechanicalMuseum/Assets/Scripts/Bridge/BridgeProtocol.cs:1-179`；`Bridge/BridgeBehaviour.md:9-54`。
- `.../MechanicalMuseum/Assets/Scripts/Net/MuseumBundleFetch.md:9-38`；`Net/BundleFetchProbe.md:9-32`。

### 7.2 Low-voltageElectricalSimulationSoftware

- `f:/Project/Low-voltageElectricalSimulationSoftware/AGENT.md`：§架构骨架 `:33-43`；§内容 AB `:45-53`；§开发约定/提交 `:55-67`。
- `.../Docs/README.md`：§按任务找文档 `:52-70`；§维护约定（单一事实源）`:72-92`。
- `.../Docs/design_ai/Data.md`：§数据流向 `:9-23`；§文件位置 `:27-41`；§写 JSON 铁律 `:159-166`；§导出读取 `:168-175`。
- `.../Docs/design_ai/Content.md`：§四步数据 `:26-45`；§资源键命名 `:77-90`。
- `.../Docs/design_ai/Assets.md`：§现状与占位件 `:9-17, 39`；§每器件资源与 CameraBg 全局包 `:24-43`；§AB 两条铁律 `:45-48`；§命名规则 `:50-65`；§动画配置 `:67-71`；§音视频 `:73-79`；§缺口清单 `:80-88`。
- `.../Docs/design_ai/Architecture.md`：§分层总览 `:9-21`；§启动链（宿主适配器静默降级）`:22-33`；§全局管理器 `:35-53`；§UI 三元组与绑定/先退后订 `:55-74`；§步骤引擎与枚举只追加 `:76-111`；§事件与交互（含高亮服务静默降级）`:113-123`；§场景/漫游 `:125-129`；§AI 链路 `:131-144`。
- `.../Docs/design_ai/BundlePipeline.md`：§三条铁律 `:22-26`；§命名与产物 `:41-69`；§编辑器流水线 `:87-145`；§运行时装卸 `:147-206`；§全局包 `:228-232`；§占位件 `:233`。
- `.../Assets/Scripts/Models/Addressable/AddressableData.cs:5-16`；`PackageConfigSO.cs:24-28`；`DefaultPackageConfigSO.cs:11-15`；`ABPackageConfigSO.cs:40-44`；`AAPackageConfigSO.cs:26-29`。
- `.../Assets/Scripts/Managers/GlobalAddressableMgr.md:3-53`；`.../Managers/GlobalAssetsMgr.md:1-59`；`.../Managers/InstManagers/InstShowManager.md:1-23`。

### 7.3 HumanAnatomyVirtualTraining_2026_v1

- `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md`：§目的与阅读方式 `:1-7`；方法论一 `:9-54`；二 `:58-92`；三 `:95-151`；四 `:153-206`；五 `:209-255`；六 `:257-279`；七 `:281-325`；八 `:327-368`；九 `:370-416`；十 `:418-454`；十一 `:456-572`；十二 `:574-727`；十三 `:729-931`；附录速查 `:933-950`。
- `f:/Project/HumanAnatomyVirtualTraining_2026_v1/MCP-STARTUP.md:1-61`：**已回查但与展示/交互无关**（另一 backend 项目的 agentmemory MCP 启动说明：`projects/backend_Test/`、`memory_save/recall/smart_search/sessions`、V1–V7 版本体系、vitest/tsx 命令），不据此下设计结论；内含 emoji，不符合本工程「无 emoji」红线（`AGENTS.md:109`）。
- `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Assets/StreamingAssets/ConfigData.json`、`HumanBodyData.json`、`HumanBodyData_Female.json`（JSON 真源，目录清单见 `Assets/StreamingAssets/`）。
- `.../Assets/Script/Manager/GlobalDataMgr.cs`：初始化 `:73-105`；人体数据读取 `:109-160`；回写 WebGL 降级 `:165-204`；配置读取 `:209-255`；查询 `:263-301`；性别切换 `:331-437`。
- `.../Assets/Script/Data/HumanBodyData.cs:8-47`。
- `.../Assets/Script/Data/Utility/GetDataUtility.cs:20-34, 41-75, 108-127`。
- `.../Assets/Script/BodyControl/BodyControl.cs:21-44, 46-100, 175-220`。
- `.../Assets/Script/InteractiveObj/BodyObj.cs:39-67, 71-119, 132-162`。
- `.../Assets/Script/Setup.cs:14-55`。

### 7.4 本工程现状对照

- `f:/Project/Framework_1130/AGENTS.md`：§0 工程坐标 `:11-23`；§2.1 架构速览 `:45-90`（管理器占位、AA 未安装、无出包流程）；§3 红线 `:93-111`；§6.5 `:179-180`。
