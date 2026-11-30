# 事实摘录：web 桥与资产

读者：AI / 人
类型：原文摘录索引（静态快照，不含分析结论）
权威：本目录只放**逐字摘录 + 出处**，不写判断；分析结论在 `../03-参考项目-web通讯与资产.md`
状态：2026-11-30 快照；以摘录时的源文件字节为准，重新核对请回原工程
依赖：`../README.md`（报告索引）、`README.md`（摘录规范）

---

### E-BRIDGE-01 只有三条跨端通道（表）

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 9-17

```text
## 1 只有三条通道

Unity WebGL 跑在自己的作用域里，页面全局拿不到内部对象，所以跨端只有这三条路，没有第四条。

| # | 方向 | 机制 | 绑定时机 | 写错的后果 |
|---|---|---|---|---|
| 1 | C# → JS | `Assets/Plugins/*.jslib` + `[DllImport("__Internal")]` | 编译期静态绑定 | **链接失败**，构建即报错 |
| 2 | JS → C# | `unityInstance.SendMessage(GameObject名, 方法名, 值)` | 运行期按名查找 | **静默失败**，只打日志 |
| 3 | jslib 内部 | `.jslib` 与构建同作用域 | — | 同 1 |
```

用途：`../03` §1.1「三条通道机制」与 §6.1「三通道边界可直接复用」的原文依据。

### E-BRIDGE-02 通道 1 jslib 骨架与 UTF8ToString

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 19-33

```text
## 2 通道 1：C# → JS（上行）

- `.jslib` 必须放在 `Assets/Plugins/` 下，骨架固定：
  ```js
  mergeInto(LibraryManager.library, {
    BridgeEmit: function (ptr) {
      window.Bridge.onUnityEvent(UTF8ToString(ptr));
    }
  });
  ```
- **string 参数在 JS 侧是指针**，必须 `UTF8ToString(ptr)`（2021.2 起取代 `Pointer_stringify`）。
- **实际实现**：`Assets/Plugins/BridgeEmit.jslib`。页面侧契约名是 `window.__museumBridge`（见 `web/src/unity/bridge.ts`），同时兼容 `window.Bridge.onUnityEvent`；两者都没挂时只 `console.warn` 丢弃，**不抛**（跨端异常在 SendMessage 侧看不到，且会打断 Unity 主循环）。
- **不能直接返回字符串**：要 `lengthBytesUTF8` + `_malloc` + `stringToUTF8` 写进调用方给的缓冲区，再返回指针。`int / float` 可直接返回。
- 声明必须整段包在 `#if UNITY_WEBGL && !UNITY_EDITOR` 里，并给编辑器一个**空实现**；否则在编辑器里跑会因找不到 `__Internal` 报错。
- 消息体建议**单参数 JSON 字符串**（一次调用传完整个事件），避免每字段一次跨语言调用。
```

用途：`../03` §1.1 通道 1 落地细节与 §6.1「`.jslib` 骨架 / `UTF8ToString` / 编辑器空实现」的原文依据。

### E-BRIDGE-03 通道 2 按名查找静默失败、link.xml、createTuanjieInstance

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 35-41

```text
## 3 通道 2：JS → C#（下行）

- `SendMessage` 的 `objectName` 是**场景中挂着该脚本的 GameObject 名**（不是类名、不是命名空间路径），因此桥对象的 GameObject 名是**契约**，改名即断链。
- 目标方法必须 `public`；`value` 只能是 `string` / `number` / 省略三者之一。
- **不要每帧调用**：它是字符串查表。连续量（位置、朝向）要么按帧节流（如 ≥0.2° 或 ≥50 ms 才发），要么在 Unity 侧本地插值。
- IL2CPP 会裁剪未被引用的方法名 → 用 `link.xml` 保留桥脚本所在程序集 / 类型。本工程落点 `Assets/link.xml`，保留 `Museum.Bridge.BridgeBehaviour`（SendMessage 按名查 `OnBridgeMessage`）与 `Museum.Bridge.BridgeOutbound`（`DllImport` 上行）。
- 页面侧拿实例是异步的：团结引擎的工厂函数叫 **`createTuanjieInstance`**（stock Unity 才叫 `createUnityInstance`），返回 **Promise**，必须 `await` 之后才有 `SendMessage`。加载器按「先探 `createTuanjieInstance`，不存在再退 `createUnityInstance`」写。
```

用途：`../03` §1.1 通道 2「objectName 是场景 GameObject 名 / link.xml / 工厂函数探测」与 §6.2「`createTuanjieInstance` 可复用」的原文依据。

### E-BRIDGE-04 BridgeEmit.jslib 实际实现：宿主名兼容与未挂只告警

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/MechanicalMuseum/Assets/Plugins/BridgeEmit.jslib` / 行 1-31

```js
// BridgeEmit —— C# → JS 上行唯一出口（契约见 docs/design/01-unity-web-bridge.md §2）。
//
// 要点：
// - string 参数在 JS 侧是**指针**，必须 UTF8ToString（2021.2 起取代 Pointer_stringify）。
// - 页面可能还没挂桥（加载早期 / 独立预览），这里只告警不抛：跨端异常在 SendMessage 侧看不到，
//   抛出去只会打断 Unity 主循环。
// - 页面侧约定名字：window.__museumBridge（契约名，见 web/src/unity/bridge.ts）；
//   兼容 window.Bridge.onUnityEvent（design/01 §2 骨架里的写法），两个都认。
mergeInto(LibraryManager.library, {
  BridgeEmit: function (ptr) {
    var json = UTF8ToString(ptr);

    if (typeof window === 'undefined') return;

    var host = window.__museumBridge;
    if (host && typeof host.onUnityEvent === 'function') {
      host.onUnityEvent(json);
      return;
    }

    var legacy = window.Bridge;
    if (legacy && typeof legacy.onUnityEvent === 'function') {
      legacy.onUnityEvent(json);
      return;
    }

    if (typeof console !== 'undefined') {
      console.warn('[Bridge] 页面未挂 window.__museumBridge / window.Bridge，丢弃上行：' + json);
    }
  }
});
```

用途：`../03` §1.1「页面回调宿主契约名与兼容转发、未挂只告警不抛」及 §6.2「宿主名可换但须两处一致且保留未挂只告警」的原文依据。

### E-BRIDGE-05 统一信封与刻意不对称的版本字段

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 47-57

```text
## 5 消息表（v1，两端已实现）

两端共用的信封形状：

```json
{ "type": "<消息名>", "payload": { ... } }
```

桥对象名 **`Bridge`**（挂 `BridgeBehaviour`，住在 `1_Content`）；下行入口方法 **`OnBridgeMessage(string json)`**；上行导出函数 **`BridgeEmit`**。代码侧常量在 `Assets/Scripts/Bridge/BridgeProtocol.cs`，页面侧在 `web/src/contracts/index.ts`，三处一一对应。

**版本字段是不对称的（已知且刻意）**：页面下行带 `"v":1`；C# 的 `Emit` 只发 `{type,payload}`（`JsonUtility` 也不认多余字段，所以下行多一个 `v` 无害）。页面解析因此**允许 `v` 缺失，但给了就必须等于 1**。要收敛这一处，需在 `BridgeBehaviour.Emit` 补 `"v":1` 后再把页面解析改成必需。
```

用途：`../03` §1.2「信封格式 / v 不对称 / 严格解析」与 §5.1「版本号与可选字段」的原文依据。

### E-BRIDGE-06 消息表原文（21 条，含幂等期望值与降级口径）

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 59-81

```text
| 方向 | `type` | 载荷 | 触发时机 | 丢了会怎样 |
|---|---|---|---|---|
| C# → web | `boot.ready` | 无 | `1_Content` + `2_Room0` 均就绪 | 遮罩不解除（P0 阻断），**必要条件** |
| C# → web | `room.loadinfo` | `{ scene, totalBytes, downloadBytes, bundles:[{ name, bytes }] }`（字节为整数，`bundles` 按体积降序） | 每次进厅 / 换厅在 AA 包体量探明后发一次 | 页面只显示百分比与阶段，没有「包多大 / 还要下什么」 |
| C# → web | `room.progress` | `{ scene, progress, downloadedBytes, totalBytes, bytesPerSecond, stage }`（`progress` 0–1；`stage` = `download` \| `unpack` \| `loaded`；字节不可知时给 0） | 换厅与首厅 AA 加载期间（≥1% 或 ≥250 ms 一档） | 进度条与阶段文案不动，换厅仍能完成 |
| C# → web | `room.entered` | `{ scene }` | 换厅加载结束 | 页面等不到完成，遮罩不解除 |
| C# → web | `exhibit.focused` | `{ exhibitId }` | 进入展品位态 | 展品卡不弹 |
| C# → web | `exhibit.blurred` | `{ exhibitId }` | 离开展品位态 | 展品卡不关 |
| C# → web | `exhibit.hovered` | `{ exhibitId }` | 鼠标射线进入展品（未点击） | 悬停名称提示不出现（room5） |
| C# → web | `exhibit.unhovered` | `{ exhibitId }` | 鼠标离开展品 / 场景卸载 | 提示停在上一件展品 |
| C# → web | `control.hovered` | `{ control }`（`prev` \| `next`） | 鼠标射线进入换件按钮（未点击） | 上一件 / 下一件按钮没有悬停提示（room5） |
| C# → web | `control.unhovered` | `{ control }`（`prev` \| `next`） | 鼠标离开按钮 / 按钮组收起 / 场景卸载 | 提示停在上一颗按钮上 |
| C# → web | `room.request` | `{ scene, source }`（`source` = `menu` \| `transport` \| `door`） | 3D 内点菜单 / 踩传送门 / 走进序厅的门 | 页面收不到换厅申请，换厅不发起（WebGL） |
| C# → web | `board.focused` | `{ boardId }` | 点击展厅展板 | 图文板不弹 |
| C# → web | `board.blurred` | `{ boardId }` | 再点一次收起 / 场景卸载 | 图文板不关 |
| C# → web | `loading.start` | `{ reason }`（`scene`） | 换厅链 `SceneLoadingEvent` 首次到达 | 加载期间没有遮罩，用户以为卡死 |
| C# → web | `loading.end` | `{ reason }`（`done`） | 换厅链 `SceneLoadedEvent` 到达（`BootReadyEvent` 兜底） | 遮罩不消失 |
| C# → web | `hud.minimap.changed` | `{ visible }`（布尔） | `GlobalCameraMgr` 应用小地图可见性后 | 顶栏按钮不会纠正为实际状态（可再点一次） |
| web → C# | `room.switch` | `{ scene }` | 用户点导航（或应答 `room.request`） | 点导航无反应 |
| web → C# | `exhibit.focus` | `{ exhibitId }` | 从导航直选展品 | 无法定位到展品位 |
| web → C# | `hud.minimap` | `{ visible }`（布尔） | 用户点顶栏「小地图」，或 `boot.ready` 后补发期望值 | 小地图切不动（Unity 保持自己的状态），页面按钮停在期望值 |
| web → C# | `hud.minimap.inset` | `{ right, top }`（0–1 比例，视口宽 / 高 = 1） | 页面量到舞台安全区变化（aside 折叠动画、窗口缩放、媒体查询换布局），或 `boot.ready` 后补发 | 小地图压在右侧信息栏底下 / 离边缘过远（按 prefab 摆位不动） |
| web → C# | `player.lock` | `{ locked }`（布尔，true = 玩家不可移动 / 转向） | 页面弹确认框时发 true、框关闭时发 false（Esc / 取消 / 蒙层点击 / 确认都算关闭），`boot.ready` 后补发 true | 弹框期间玩家仍能走动与转视角（走到门口触发换厅时会「边走边确认」） |
```

用途：`../03` §1.3「消息表」的原文依据；也是 §6.2「消息名与载荷属业务词汇、必须改」的原文来源。

### E-BRIDGE-07 频率契约：源端节流，禁止 Update 发连续量

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 154-156

```text
**频率上限**：`room.progress` 由源端节流 —— 进度前进 ≥1%（`GlobalSceneMgr.ProgressPublishStep`）**或**距上一条 ≥250 ms 且有新的字节数时才发，桥不做二次节流；其余消息都是状态跳变，天然低频。**禁止**在 `Update` 里发连续量。

**与框架事件的映射**（C# 侧实现口径）：下行 `room.switch` → `SceneSwitchRequestEvent(scene, LoadingTarget.SceneSwitch)`；上行 `room.progress` 取自 `SceneLoadingEvent`，`Target` 为 `SceneSwitch` **或** `StartupContentScene`（首厅）时上报，`1_Content` 等外壳场景与内容包加载不上报；`room.entered` 由「本次换厅目标场景加载完成」判定（`SceneLoadedEvent` 只带场景名，桥记住在途目标）。
```

用途：`../03` §1.3「频率契约」与 §5.1「频率作为契约的一部分」的原文依据。

### E-BRIDGE-08 设计要求：禁止靠字符串前缀猜消息、改名三处同批

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 158

```text
**设计要求**：每条消息都要能回答「谁产生、谁消费、丢了会怎样」；上行事件靠 `type` 分发，禁止靠字符串前缀猜。改名 = 本节 + `BridgeProtocol.cs` + 页面代码三处同批改。
```

用途：`../03` §1.4「消息改名必须三处同批」与 §5.2「如何避免字符串前缀猜消息」的原文依据。

### E-BRIDGE-09 Museum 契约纪律红线：两端同批，只改一端视为未完成

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/AGENT.md` / 行 40-44

```text
## 3 开发红线

1. **需求优先**：需求里「明确不做」的部分不碰（旧后台管理、旧前台 HTML、Unity 侧界面）。
2. **契约先于实现**：桥消息、资源键、场景名、目录名都是契约 —— 先写进 `docs/design/`，**两端同批**改；只改一端视为未完成。
3. **代码与文档一一对应**：`Assets/Scripts/**` 与 `Assets/Editor/**` 下每个 `X.cs` 必须有同目录同名 `X.md`（`# Contract: X` + `Role/Fields/Methods/Notes`，每个成员最多一行注释）；增删改名时成对处理，不留孤儿 `.md`、不留裸 `.cs`。
4. **目录 README**：每个代码目录一份 `README.md`（脚本清单 + 一句职责 + 设计缘由）；新增路径同批补。
```

用途：`../03` §1.4「契约同步纪律」的原文依据（第 2 条即任务指定的 AGENT.md:43）。

### E-BRIDGE-10 常量集中注释：散在代码里会一端改另一端静默失败

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/MechanicalMuseum/Assets/Scripts/Bridge/BridgeProtocol.cs` / 行 1-15

```csharp
namespace Museum.Bridge
{
    // WHY: 消息名与字段名是跨端契约（docs/design/01-unity-web-bridge.md §5），
    //      常量集中在此，改名必须两端同批；散在代码里就会出现「一端改了另一端静默失败」。
    /// <summary>桥协议常量：桥对象名、上行事件 type、下行指令 type、载荷字段名。</summary>
    public static class BridgeProtocol
    {
        /// <summary>桥对象的 GameObject 名 —— SendMessage 的 objectName，改名即断链。</summary>
        public const string GameObjectName = "Bridge";

        /// <summary>下行入口方法名（页面侧 SendMessage 的 methodName）。</summary>
        public const string ReceiveMethod = "OnBridgeMessage";

        /// <summary>上行导出函数名（.jslib 里 mergeInto 的函数，C# 侧 DllImport 同名）。</summary>
        public const string EmitFunction = "BridgeEmit";
```

用途：`../03` §1.4「C# 侧常量集中在一个静态类」及 §6.2「Bridge 对象名与方法名是场景契约、改名须三处同批」的原文依据。

### E-BRIDGE-11 页面侧信封注释与方向分组：避免靠字符串前缀猜

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/web/src/contracts/index.ts` / 行 68-82、119-143

```ts
/** 桥信封版本号：形状变更必须升版本，两端按此拒绝不认识的报文。 */
export const BRIDGE_VERSION = 1 as const;

/**
 * 统一信封：`payload` 由各消息自行约束。
 *
 * **版本字段是不对称的**：页面下行带 `v:1`；Unity 侧 `BridgeBehaviour.Emit` 目前只发
 * `{"type","payload"}`（没有 `v`），所以解析时 `v` 允许缺失，但**给了就必须等于 1**。
 * 这一处不对齐是刻意的：让旧版 C# 也能被新页面接住，而不是靠「版本号缺失即丢包」自废。
 */
export interface BridgeEnvelope<TType extends string = string, TPayload = unknown> {
  readonly v?: typeof BRIDGE_VERSION;
  readonly type: TType;
  readonly payload: TPayload;
}

…
/** 方向分组：运行期判方向、日志分类都用它，避免靠字符串前缀猜。 */
export const BRIDGE_TYPES = {
  upstream: [
    'boot.ready',
    'room.loadinfo',
    'room.progress',
    'room.entered',
    'exhibit.focused',
    'exhibit.blurred',
    'exhibit.hovered',
    'exhibit.unhovered',
    'control.hovered',
    'control.unhovered',
    'room.request',
    'board.focused',
    'board.blurred',
    'loading.start',
    'loading.end',
    'hud.minimap.changed',
  ],
  downstream: ['room.switch', 'exhibit.focus', 'hud.minimap', 'hud.minimap.inset', 'player.lock'],
} as const satisfies {
  readonly upstream: readonly UpstreamBridgeType[];
  readonly downstream: readonly DownstreamBridgeType[];
};
```

用途：`../03` §1.2「严格解析 / v 缺失容忍」与 §5.2「显式方向表而非 `type.startsWith()`」的原文依据。

### E-BRIDGE-12 幂等期望值，不是 toggle

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 79-81、86、135

```text
| web → C# | `hud.minimap` | `{ visible }`（布尔） | 用户点顶栏「小地图」，或 `boot.ready` 后补发期望值 | 小地图切不动（Unity 保持自己的状态），页面按钮停在期望值 |
| web → C# | `hud.minimap.inset` | `{ right, top }`（0–1 比例，视口宽 / 高 = 1） | 页面量到舞台安全区变化（aside 折叠动画、窗口缩放、媒体查询换布局），或 `boot.ready` 后补发 | 小地图压在右侧信息栏底下 / 离边缘过远（按 prefab 摆位不动） |
| web → C# | `player.lock` | `{ locked }`（布尔，true = 玩家不可移动 / 转向） | 页面弹确认框时发 true、框关闭时发 false（Esc / 取消 / 蒙层点击 / 确认都算关闭），`boot.ready` 后补发 true | 弹框期间玩家仍能走动与转视角（走到门口触发换厅时会「边走边确认」） |

…
- **载荷 `{ locked }`** 是幂等期望值（不是 toggle），无回执：`askConfirm` 发 `true`，`closeConfirm` 发 `false`（取消 / Esc / 蒙层点击 / 确认都走同一个出口）；`boot.ready` 后若仍锁着补发 true。

…
- `hud.minimap` 是**幂等期望值**（`{ visible: true/false }`），不是 toggle：页面每次都把自己权威状态里的可见性发下去，Unity 应用后回执。用显式值而不是「翻转」是为了让重复点击、丢包、实例重连都不会让两端状态越走越远。
```

用途：`../03` §1.5「幂等期望值而非 toggle」与 §6.1 同条的原文依据。

### E-BRIDGE-13 boot.ready 后补发，覆盖 attach 前丢弃

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 138

```text
- **初始同步**：`boot.ready` 后页面补发一次当前期望值。原因是 `SendMessage` 是按名查表、实例未 attach 前的下行不补发（`web/src/unity/bridge.ts` 只计入 `unattached`），而用户完全可能在欢迎海报阶段就点了按钮。
```

用途：`../03` §1.5「启动补发」与 §5.3「初始化窗口丢指令」的原文依据。

### E-BRIDGE-14 600s 看门狗与未知 type 忽略

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/01-unity-web-bridge.md` / 行 88-89

```text
- **自愈**：`GlobalInputMgr.Update` 的看门狗在锁持续 600s 后强制解锁并告警（页面崩溃 / 刷新 / 旧页面）；`OnDestroy` 清静态镜像，避免下次进场景玩家动不了。
- **降级**：旧版 C# 收到会打「未知的下行 type」并忽略 —— 行为退化成本次修改之前（弹框期间仍可走动）；旧版页面不发这条，Unity 保持可自由移动。
```

用途：`../03` §1.5「状态可达性看门狗 / 未知消息降级」与 §5.3「页面崩溃 / 旧页面卡住 Unity」的原文依据。

### E-BRIDGE-15 桥传输统计：把静默失败变成可观测数字

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/web/src/unity/bridge.ts` / 行 51-61

```ts
/** 传输层诊断：把「静默失败」变成可观测的计数。 */
export interface BridgeTransportStats {
  /** 实际调用 `SendMessage` 的次数。 */
  sent: number;
  /** 因节流窗口内值未变而丢弃的次数。 */
  dropped: number;
  /** 尚未 `attach()` 实例就调 `send()` 的次数（这些消息不补发）。 */
  unattached: number;
  /** 上行报文解析失败的次数（含未知 type / 缺字段）。 */
  malformed: number;
}
```

用途：`../03` §1.5「可观测计数」与 §4.2.1 方法论六「可观测性即基础设施」的原文依据。

### E-BRIDGE-16 单一真源与脚本双向分发

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/09-data-contract.md` / 行 9-31

```text
## 1 文件布局与唯一真源

```
data/                     ← 唯一真源（人写、门禁校验、脚本分发）
  halls.json              6 个展厅注册表（room0..room5）
  audio.json              BGM 与音量
  navigation.json         推荐路线 / 馆内导航 / 门与箭头触发点
  ui-strings.json         界面文案（空态、错误、引导语）
  exhibits/room0..5.json  展品元数据（按厅拆，防止单文件过大）
  media/room0..5.json     该厅的图片/视频条目
  media/common.json       跨厅共用（logo、占位图、地图底图）
  models.json             模型资源键注册表（由 `tools/assets/registry.mjs` 生成，schema 见 `design/10` §5）
  manifest.json           **由 `tools/sync-data.mjs` 生成**，不手写
```

分发目标（**生成物，不手改**）：

| 目标 | 消费者 |
|---|---|
| `web/public/data/**` | web（vite 静态资源） |
| `MechanicalMuseum/Assets/StreamingAssets/Data/**` | Unity（`Application.streamingAssetsPath`） |

`node tools/sync-data.mjs` 从 `data/` 拷两份并写 `manifest.json`；`--check` 只比对不写，供门禁用。
```

用途：`../03` §2.2「web 与 Unity 如何共用同一份数据」与 §6.1「单一真源 + 脚本双向分发」的原文依据。

### E-BRIDGE-17 不变量门禁：逐文件 sha256 相同、无 URL 直连

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/09-data-contract.md` / 行 224-234

```text
## 6 不变量（门禁 `tools/check-data.mjs` 逐条实现）

1. 每个文件合法 JSON 且 `version === 1`。
2. **ID 唯一**：展品 / 媒体 / 模型 / 音频键全局唯一。
3. **引用完整**：`media[]`、`models.*`、`halls[].minimap.media`、`audio`、`navigation` 的 `hall`/展品 id 全部可解析。
4. **归属一致**：`exhibits/<hall>.json` 的 `hall` 与文件名一致；展品 id 前缀含该 hall。
5. **能力基线**：§5 的判据逐条通过（board ≥1、models.lod0、minimap、audio…）。
6. **计数一致**：`manifest.counts` 与实际相符；`manifest.files` 与实际文件清单一致。
7. **分发同步**：`web/public/data/**` 与 `Assets/StreamingAssets/Data/**` 与 `data/**` 逐文件 sha256 相同。
8. **无 URL 直连**：数据里不出现 `http://` / `https://`（`source` 字段除外，且 `source` 必须是相对路径或占位说明）。
9. **产物对账**：`data/` 声明的每一条资源，在 `web/public/` 下都有真实产物且形状正确 —— 图文/音频「存在且文件头与后缀一致」、视频「`index.m3u8` + `poster.webp` + 切片齐全」、模型「注册表 ↔ `exhibits[].models.lod0` 双向命中、GLB 无贴图、材质名与 sidecar 一一对应、sidecar 贴图落地」。实现：`tools/check-assets.mjs`；素材确实未提供的条目登记在 `tools/asset-waivers.json`（豁免过期会反向报 WARN）。`lod1` 等非 `lod0` 的 LOD 未产出只报 WARN（§6.5 只要求 `lod0`）。
```

用途：`../03` §2.2「门禁 sha256 对账」与 §6.1「单一真源 + sha256 门禁」的原文依据。

### E-BRIDGE-18 PackageType 枚举：类型即加载链路

出处：Low-voltageElectricalSimulationSoftware / `f:/Project/Low-voltageElectricalSimulationSoftware/Assets/Scripts/Models/Addressable/AddressableData.cs` / 行 1-17

```csharp
using System;

namespace MCV_Module.Models.Addressable
{
    // WHY: 类型即加载链路（Default→Resources.Load、AA→Addressables、AB→StreamingAssets 的 UnityWebRequest）；GlobalAddressableMgr 按它路由，改枚举值会改变资源走哪条链路。
    /// <summary>包类型枚举：标识资源的加载策略（Default / AA / AB）。</summary>
    [Serializable]
    public enum PackageType
    {
        /// <summary>本地直引用（Resources / Serialized Reference），不经过包管理系统</summary>
        Default,
        /// <summary>Addressable Assets 系统，支持远程热更、依赖管理、引用计数</summary>
        AA,
        /// <summary>传统 AssetBundle，从 StreamingAssets 加载，手动管理生命周期</summary>
        AB,
    }
}
```

用途：`../03` §2.1「PackageType 三链，类型决定路径」与 §6.1「三链 + 统一缓存键可复用」的原文依据。

### E-BRIDGE-19 统一门面：缓存键统一为 config.id，三链共用一份缓存

出处：Low-voltageElectricalSimulationSoftware / `f:/Project/Low-voltageElectricalSimulationSoftware/Assets/Scripts/Managers/GlobalAddressableMgr.md` / 行 9-14、29、43-53

```text
m_BundleCache:Dictionary<string, AssetBundle>  bundle file name -> loaded bundle (key is the bundle name, not the config id)
m_AssetCache:Dictionary<string, Object>  config id -> loaded asset; one shared cache for all three PackageTypes
m_InstanceMap:Dictionary<GameObject, string>  live instance -> config id; the reason DestroyInstances / UnloadBundle(...,true) can clean up
m_SceneHandles:Dictionary<string, AsyncOperationHandle<SceneInstance>>  sceneName -> handle, written on runtime AA load only
m_SceneMap:Dictionary<string, SceneAAEntry>  scene address -> entry
m_SceneNameToAddress:Dictionary<string, string>  scene name -> address, for O(1) IsSceneAA / GetSceneAddress

…
LoadAssetRoutine<T>(config, onLoaded)  cache hit of the same type -> immediate callback; else dispatch AA -> LoadFromAA, AB -> LoadFromAB, Default -> LoadFromDefault

…
Notes:
- PackageType selects the whole path: AA -> Addressables address, AB -> AssetBundle over UnityWebRequest keyed by bundleName, Default -> Resources path; the cache key is always config.id, so all three share one entry per package.
- Instantiation must go through m_InstanceMap, otherwise UnloadBundle(..., true) / DestroyInstances cannot destroy the instances and they survive with freed meshes (pink).
- The asset cache must be invalidated before the bundle is unloaded: LoadAssetRoutine does not test liveness on a cache hit, so a stale entry hands out a destroyed object (MissingReferenceException / blank images).
- Instantiation deliberately uses Object.Instantiate instead of Addressables.InstantiateAsync: lifetime is owned per package, the pool must be able to Destroy and reuse freely, and all three PackageTypes must behave identically.
- Global packages with an empty clipId can only be released by bundle name; an empty bundleName returns 0 without unloading, or the empty string would match unintended configs.
- Editor and runtime scene paths differ: Editor loads through EditorSceneManager (no handle, unload via SceneManager); the runtime handle must be kept or the AA scene package can never be released.
- BuildConfigMap falls back to Resources/Config/PackageDB_Master so a new package config needs no change to Manager.prefab; BuildSceneMap follows the same convention with SceneAAConfig.
- DelayInit must set isInit after building both maps, otherwise Setup's start chain waits the full 15s and times out.
- GetBundleUrl lowercases only the last path segment to match Unity's build output on case-sensitive platforms (Linux / Android / WebGL); assetPath and bundleName must not be edited for case.
- LoadFromAB caches the bundle by bundleName but the asset by config.id: names for the bundle layer, ids everywhere else.
```

用途：`../03` §2.1「统一门面 GlobalAddressableMgr / 缓存键统一为 config.id」的原文依据。

### E-BRIDGE-20 Provider 扩展点：新增一类内容只加一个 Provider 并登记

出处：Low-voltageElectricalSimulationSoftware / `f:/Project/Low-voltageElectricalSimulationSoftware/Docs/design_ai/BundlePipeline.md` / 行 107-112

```text
- **Provider 登记范围**：`Providers` 列表当前 4 条 —— 1 个图集（`InfoSpriteProvider`）+ 3 个模型。三种「一个 `TaskData` → 一个预制体」的模型（info / structure / inspection）形态一致，共用 `ModelPrefabProvider`（构造时给「来源名、素材目录、任务段、取值委托」），**不新增类**；再加同类模型只需在列表里多 `new` 一行。
- **空资源 clip**：`ProjectData.json` 共 9 个 clip，第 9 个 `clip_quiz` 四步全 `null`、无任何资源 —— **跳过不建包**，这也正是 P1 验收数字「恰好 8 包」的出处。
- **子菜单（保留旧工具的分步能力）**：主菜单串全部，另留三个幂等入口便于定位 —— `MCV Build/内容 AB/对账（dry-run，不写盘）`、`MCV Build/内容 AB/仅构建`、`MCV Build/内容 AB/仅刷新包清单`。
- **旧产物清理必须做**：`PackageDatabaseSO.AutoCollect()` 是**全工程按类型全量重收**，只要 `Assets/Resources/Config/InfoPackages/` 下那 48 个旧配置还在，它们就会被重新写回 `PackageDB_Master`，与新 id 并存 —— 运行时会同时存在两套可解析的 id，旧 id 指向即将删除的 `StreamingAssets/Info/*`，漏改的 JSON 键就变成「配置在、包不在」的隐性问题而不是干脆的报错。P1 必须删：48 个旧配置 + 8 个旧 bundle，再重建清单。生成配置时会**逐个删除 `ContentPackages/` 下不属于本次产出的配置**（并打 Log），从根上保证「配置目录内容 == 本次产出」。
- **唯一源定论**：本管线唯一源是 `ProjectData.json`；工程内**不创建** `ProjectDataSO`，故 `DataSOExporter` 的「构建前自动导出」不会把它回滚。若将来启用 SO 导出链，id 迁移必须同时落到 SO。
- **扩展方式（本项目唯一允许的扩展点）**：新增一类内容 = 加一个 Provider 实现并登记进列表，其余（id 规则、配置生成、清单同步、构建、对账、清理）全部复用。Provider 只负责「回答：这个 clip 有哪些资源、id 叫什么、工程路径在哪」，不碰配置与构建。
```

用途：`../03` §4.1「Provider 可扩展点」、§5.1「扩展方式类比」与 §6.1「Provider 式扩展点」的原文依据。

### E-BRIDGE-21 资源键就是包配置 id，运行时不做二次映射

出处：Low-voltageElectricalSimulationSoftware / `f:/Project/Low-voltageElectricalSimulationSoftware/Docs/design_ai/Content.md` / 行 77-90

```text
## 5 资源键命名约定

统一规则 **`{器件}_{任务}_{资源}`**：任务段用 `TaskType` 小写，资源段为 `model` / 两位序号。

| 键 | 约定 | 示例 |
|---|---|---|
| `prefabKey`（简介） | `{器件}_info_model` | `contactor_info_model` |
| `imageKey`（简介） | `{器件}_info_image` | `contactor_info_image` |
| `prefabKey`（结构） | `{器件}_structure_model` | `contactor_structure_model` |
| `prefabKey`（测量） | `{器件}_inspection_model` | `contactor_inspection_model` |
| `videoName`（原理） | 实际文件名 `0N{器件拼音缩写}_yl`（甲方需求 Sheet 8；**不入包**，裸露在 `StreamingAssets/Video/`） | `01jcq_yl` |
| `images`（简介图集） | `{器件}_info_{NN}`（NN 从 01 起） | `contactor_info_01` |

- 键就是**包配置 id**（运行时按它加载，不做二次映射），需与实际资源名对齐；资源清单见 `design_ai/Assets.md`，包配置 id 与 bundle 命名见 `design_ai/BundlePipeline.md`。
```

用途：`../03` §2.3「Low-voltage 资源键规则」与 §6.2「键规则绑定业务、必须改但保留'键即加载 id'」的原文依据。

### E-BRIDGE-22 纯 http AA 深坑：症状与「不是判据」的三行

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/AGENT.md` / 行 54-72

```text
13. **纯 http + Unity AA：先查缓存、再查路径、最后才怀疑引擎**：见到 `Insecure connection not allowed` / `包: 0` / 3D 进不去，一律按 **§3.1** 的四步判据走。**不许**直接把「上 HTTPS」当结论（部署环境只有 http），也**不许**再去改 `insecureHttpOption` 试图解决（实测无效，见 §3.1）。

## 3.1 已知深坑：纯 http 部署下的 Unity Addressables（AA）加载

**这是本项目最贵的一个坑，2026-11-18 线上踩了整整半天。先读完再动手。**

### 症状（出现任意一条就按本节走）

- 3D 区进不去 / 换厅黑屏 / 一直「未包含」；
- 控制台 `Non-secure network connections disabled in Player Settings` +
  `InvalidOperationException: Insecure connection not allowed`；
- **同一台机器 Chrome 正常、Edge 报错**，或**同一浏览器 InPrivate 正常、普通窗口报错**。

下面三行**不是判据**（2026-11-19 复核更正）：`[GlobalAssetsMgr] 已就绪（运行时包字典 0 条）`、
`[AddrMgr] 字典构建完成，包: 0`、`[WARN] 没有找到音频：…` 在本工程**恒真** —— `Managers.prefab` 的
`m_PackageDatabases` 是空数组、`Resources/Config/PackageDB_Master.asset` 与 `Resources/Audio/` 都不存在，
所以 AA 通与不通都打印同样的值（`GlobalAddressableMgr.cs:53` 的「包」是本地 PackageDatabaseSO 配置条数，
不是下载成功的 AA 包数；音频走的是 `Resources.Load`，与 AA 无关）。
同一行日志里有效的是 **`AA 场景: N`** 那半句（`SceneAAConfig` 有 6 条）。
```

用途：`../03` §3.1「症状与不是判据」的原文依据。

### E-BRIDGE-23 判据顺序：insecureHttpOption 无效，引擎侧未接通

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/AGENT.md` / 行 74-93

```text
### 判据（**按顺序，不许跳步**）

1. **先排除浏览器缓存**（最常见，占一半以上）
   用无痕/InPrivate 打开同一 URL：
   - 无痕正常、普通窗口报错 → **旧 wasm 缓存**，不是部署问题。四件 URL 必须带 `?v=<buildStamp>`：
     标记由 `tools/unity/publish.mjs` 写进 `unity/museum/build-info.json`，`web/src/unity/loader.ts` 拼到 URL 上。
     验证：F12 → Network → `WebGL.wasm` 的 URL 里应该有 `?v=2026…-xxxxxxxx`，且状态 200（不是 `from disk cache`）。
   - 这条已实现，**任何人不要再靠「让用户清缓存」收尾**。
2. **再排除路径**：四件 URL 必须是 `<站点前缀>/unity/<key>/Build/…`，
   **不能**是站点根 `/unity/…`（整包挂在子路径时，写死绝对路径会让请求打到反代根、全 404）。
   规则见 `docs/design/01` §6 与 `docs/design/12` §5。
3. **再确认产物真的换了**：
   `Get-FileHash` 对比线上 `unity/museum/Build/WebGL.wasm` 与 `MechanicalMuseum/Release/WebGL/Build/WebGL.wasm`；
   线上 `Content-Length` 必须等于本地文件大小（`curl -sI` 一眼看出）。
4. **最后才怀疑引擎**（已定性，别再试）：`PlayerSettings.insecureHttpOption`（Player Settings →
   Other Settings → Configuration → *Allow downloads over HTTP*）在**团结引擎 2022.3.62t16 上改不动行为**：
   - 设为 `AlwaysAllowed`（枚举 2）、编辑器探针读出来也是 2；
   - 删掉 `Library/Bee/artifacts/WebGL_CodeGen` 强制全量重编译后，`WebGL.wasm` 仍与旧包**逐字节相同**；
   - 运行时仍抛 `Insecure connection not allowed`。
   → 结论：**这是引擎侧未接通该设置**（官方 Unity 上有效、团结这个版本不生效），在配置层面无解。
```

用途：`../03` §3.1「判据顺序」与 §6.2「不要把上 HTTPS 当默认解法、别调 insecureHttpOption」的原文依据。

### E-BRIDGE-24 既定绕行：fetch + LoadFromMemoryAsync、catalog 占位符

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/AGENT.md` / 行 95-110

```text
### 结论与既定路线（写死，别反复讨论）

- 纯 http 下，**任何** `UnityWebRequest` 对 `http://` 的下载都会被拒 → AA 的 `.bundle` 一定拿不到；
- 既定方案：**绕开 UnityWebRequest** —— 浏览器 `fetch` 取字节 + `AssetBundle.LoadFromMemoryAsync` 装载，
  实现见 `MechanicalMuseum/Assets/Plugins/MuseumBundleFetch.jslib` 与
  `MechanicalMuseum/Assets/Scripts/Net/MuseumBundleFetch.md`（契约）；诊断探针 `?probe=bundle`（`BundleFetchProbe.md`）；
- **禁止**把「上 HTTPS」作为唯一解法或默认建议：部署环境只有 http；
- 也**禁止**再花时间调 `insecureHttpOption`、`webGLDataCaching`、浏览器「增强安全模式」这类开关来解决 AA 下载。

### 附带坑（同批踩到，一并记住）

- `catalog.json` 里的 bundle id 带占位符 `{UnityEngine.AddressableAssets.Addressables.RuntimePath}`，
  运行期才会被替换；直接拿去 `fetch` 会 **404**。取值必须经 `MuseumBundleFetch.ExpandAddressableId()`。
- `webGLDataCaching: 1` 在非安全上下文（http + 非 localhost）下会打印
  `[TuanjieCache] … Cache API is not supported`，属**无害**回退（改走网络），不要当故障追。
- `config.uca.cloud.tuanjie.cn` 的 CORS 报错是团结引擎启动时取云端配置，被对方 CORS 挡，**与部署无关**。
```

用途：`../03` §3.2「fetch / LoadFromMemoryAsync 绕行」与 §2.3「catalog 占位符」的原文依据。

### E-BRIDGE-25 WebGL 构建口径：压缩 Disabled、buildStamp 四件、AA 自动构建临时关闭

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/02-content-and-assets.md` / 行 40-52

```text
## 4 WebGL 构建口径

- 目标平台 **WebGL**；不要随手切平台（`ProjectVersion.txt` 与 URP 设置都按此配）。
- **构建前把压缩格式设为 Disabled**：开着压缩会产出需要服务器正确回 `Content-Encoding` 的文件，本地 `python -m http.server` 直接服务不了。
  - 现状（2026-11-07 起）：`PlayerSettings.webGLCompressionFormat = Disabled`（实测 `webGLCompressionFormat: 2`），产物不再压成 `*.br` / `*.gz`，`tools/unity/publish.mjs --check` 会拦压缩残余（口径见 D-20261107-02）。
- **产物文件名前缀取自输出目录名**，不是 `productName`。构建后把真实路径写进产物的构建信息文件，网页侧优先读它，不要硬编码。
- 构建产物**不进 git**（体积大）；走 `unity/builds/<key>/` 一类暂存目录，且目录名**不得**叫 `Build`/`build`（Plastic 会静默排除，见 `structure.md` §4）。
- 产物与**构建目标平台绑定**：发布 WebGL 前确认当前那份产物是 WebGL 构建的。
- 手动构建前自查：数据缓存（升级产物后 `.data` 必须换 URL，否则浏览器命中旧包）、中文字形（TextMeshPro 缺字形会显示方块）。
- **`buildStamp` 的口径是四件一起算**：`tools/unity/publish.mjs` 的标记 = `<四件最新 mtime yyyyMMddHHmm>-<wasm+data+framework.js+loader.js 合并 sha256 前 8>`。
  只算 wasm 不够：2026-11-20 全量出包后 wasm / framework.js / loader.js 与上版逐字节相同、只有 `.data` 变了（12,051,364 → 12,052,015），
  标记不变就等于没发版（见上一条「`.data` 必须换 URL」）。
- **AA 自动构建只在本次构建期间临时关闭**：`MuseumBuildPipeline.BuildWebGL` 已显式构建 AA 内容（第③步），Player 构建钩子若再自动构建一次，同会话会读上一次的 BuildLayout 报告并报 `Cannot read BuildLayout header`，还白做一遍内容构建。故流水线在 `BuildPlayer` 期间把 `BuildAddressablesWithPlayerBuild` 置为 `DoNotBuildWithPlayer`，`finally` 恢复原值（常规 `File > Build Settings` 行为不变）。
```

用途：`../03` §3.2「WebGL 构建口径配套」与 §6.2「buildStamp 四件口径」的原文依据。

### E-BRIDGE-26 方法论一：显式生命周期管理（DelayInit）

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md` / 行 9-54

```text
## 方法论一：显式生命周期管理

### 核心主张

一个对象从创建到销毁的路径必须是可追溯的、可中断的、可观测的。**不要依赖框架隐式执行顺序，而是显式声明依赖关系和初始化阶段。**

### 为什么重要

Unity 的 `Awake` → `OnEnable` → `Start` 执行顺序在同一帧内是不可控的（取决于 Script Execution Order 和加载顺序）。当项目达到 30+ 个 Manager 时，隐式依赖链会变成"谁先执行谁就 work"的脆弱状态。

### 具体模式示例

**模式：延迟初始化协程**

```csharp
// 核心思想：每个对象显式声明它所依赖的资源，并等待它们就绪
IEnumerator DelayInit()
{
    // 显式等待——不是靠运气
    while (GlobalDataMgr.Instance == null || !GlobalDataMgr.Instance.IsInit)
        yield return null;

    IsInit = true;
}
```

**模式：Init 状态暴露**

```csharp
// 任何全局对象都暴露 IsInit 状态，让依赖者可以显式等待
public class GlobalDataMgr : Singleton<GlobalDataMgr>
{
    public bool IsInit { get; protected set; }  // 让依赖方可以轮询
}
```

**对比：隐式依赖（不推荐）**

```csharp
// 不推荐：假设 GlobalDataMgr 已经存在
void Start()
{
    // 如果 GlobalDataMgr 还没初始化完，这里会静默失败
    var data = GlobalDataMgr.Instance.GetData();
}
```
```

用途：`../03` §4.2.1 方法论 #1「显式生命周期 DelayInit」的原文依据。

### E-BRIDGE-27 方法论三：全局状态收敛入口 + 退订

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md` / 行 95-151

```text
## 方法论三：全局状态必须有收敛入口

### 核心主张

**所有可变的全局状态必须通过单点访问。** 不允许存在两个对象各自缓存同一份全局状态副本。

### 为什么重要

"这个变量改了但 UI 没刷新"是 Unity 项目中最常见的 bug 之一。根本原因往往是：A 持有 GlobalState 的引用，B 也持有，C 直接访问了原始数据源。当数据变化时，通知链条断开了。

### 具体模式示例

**模式：观察者/事件驱动**

```csharp
// 推荐：状态变化时主动通知
public class GlobalDataMgr : Singleton<GlobalDataMgr>
{
    public event Action<string> OnDataChanged;

    public void UpdateData(string key, object value)
    {
        data[key] = value;
        OnDataChanged?.Invoke(key);  // 所有监听者收到通知
    }
}

// 各模块注册自己关心的变化
public class BodyObj : MonoBehaviour
{
    void OnEnable()
    {
        GlobalDataMgr.Instance.OnDataChanged += HandleDataChange;
    }

    void OnDisable()
    {
        // 防止内存泄漏——取消注册
        if (GlobalDataMgr.Instance != null)
            GlobalDataMgr.Instance.OnDataChanged -= HandleDataChange;
    }
}
```

**反模式：状态复制**

```csharp
// 不推荐：自己缓存一份副本
void OnEnable()
{
    // 复制了一份数据，之后不再同步
    cachedName = GlobalDataMgr.Instance.GetData().name;
}
// 当 GlobalDataMgr.GetData().name 变化时，cachedName 不会更新
```
```

用途：`../03` §4.2.1 方法论 #3「全局状态收敛 + 退订」及 §5.2「状态权威在唯一端」的原文依据。

### E-BRIDGE-28 方法论五：协程持有引用、可取消

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md` / 行 209-255

```text
## 方法论五：协程的"开始→可取消→完成"生命周期

### 核心主张

**任何启动的异步操作都应当持有其引用，使得该操作可以被外部取消。** 不管理协程引用的协程调用，等同于"开火后忘记"——你无法知道它是否还在运行，也无法在对象销毁时阻止它继续执行。

### 为什么重要

Unity 协程的一个常见陷阱是：当 `MonoBehaviour` 被 `Destroy` 时，正在运行的协程会自动停止。但如果协程持有对其他对象的引用（尤其是通过闭包捕获的），那么该对象将无法被 GC 回收，造成内存泄漏。

### 具体模式示例

**推荐：管理协程引用**

```csharp
Coroutine rotateCoroutine;

public void StartRotation()
{
    if (rotateCoroutine != null)
        StopCoroutine(rotateCoroutine);

    rotateCoroutine = StartCoroutine(RotateLoop());
}

IEnumerator RotateLoop()
{
    while (someCondition)
    {
        // ...
        yield return null;
    }
    rotateCoroutine = null;  // 标记完成
}
```

**不推荐：无引用的协程**

```csharp
void OnMouseDown()
{
    StartCoroutine(SomeAnimation());
    // 无法停止，无法知道是否还在运行
}
```
```

用途：`../03` §4.2.1 方法论 #5「协程持有引用」的原文依据。

### E-BRIDGE-29 方法论九：状态机优于布尔组合

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md` / 行 370-416

```text
## 方法论九：状态机比布尔标记更鲁棒

### 核心主张

**当对象的可能状态超过两个时，使用枚举状态机代替多个 `bool` 字段的组合。** 每个 `bool` 增加一个维度，组合数呈指数增长，最终会达到无法推理的状态空间。

### 为什么重要

四个 `bool` 字段意味着 16 种状态，其中一些状态可能在代码的某个路径下是有效的，但你无法确定。状态机强制你枚举所有合法的状态转换，消除了"不可能但也没人禁止"的状态。

### 具体模式示例

```csharp
// 推荐：显式状态机
public enum ObjStatus
{
    Idle,
    Highlighted,
    Selected,
    Transitioning
}

ObjStatus currentStatus;

public void SetStatus(ObjStatus targetStatus)
{
    // 显式检查转换规则
    if (currentStatus == ObjStatus.Transitioning)
        return;  // 转换中不接受新指令

    currentStatus = targetStatus;
}

// 不推荐：bool 组合
bool isHovered;
bool isSelected;
bool isAnimating;

void Update()
{
    // 需要推理 8 种组合，容易遗漏
    if (isHovered && !isSelected && !isAnimating) { /* ... */ }
    if (isHovered && isSelected && !isAnimating)  { /* ... */ }
}
```
```

用途：`../03` §4.2.1 方法论 #9「状态机优于 bool 组合」的原文依据。

### E-BRIDGE-30 方法论十三：1 个 Mono + N 个纯 C# 类 + 字典注册

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Unity代码风格框架-设计方法论.md` / 行 729-743、749-785、788-832、911-929

```text
## 方法论十三：Mono 父级集中转发 + 子级纯 C# 类

### 核心主张

**一个场景中，同一组逻辑归属的对象，只保留一个 MonoBehaviour 作为"Unity 世界的入口"，子对象全部使用普通 C# 类，通过字典注册由父级统一管理。** 父 Mono 负责接收 Unity 生命周期事件（Awake、Start、Update）并转发给子对象；子对象只做纯逻辑和数据管理，不关心 MonoBehaviour 的开销和生命周期约束。

### 为什么重要

Unity 中每个 `MonoBehaviour` 实例都附着在一个 `GameObject` 上，附带 `Transform` 组件和完整的生命周期调度。当子对象数量达到数十甚至上百时（如人体器官列表、UI 按钮组、场景中的可交互物体），每个都挂载独立 Mono 会导致：

1. **内存开销浪费** — Transform、GameObject 的元数据比业务数据本身更占空间
2. **生命周期碎片化** — N 个 Mono 各自 Awake/Start/Update，无法集中控制执行顺序
3. **场景层级膨胀** — Hierarchy 面板被大量同名 GameObject 填满，调试困难

而使用"1 个 Mono + N 个普通类 + 字典注册"的模式，父 Mono 是唯一与 Unity 引擎交互的桥梁，子对象在纯 C# 世界中运行，只在需要时才通过父 Mono 的引用访问 Unity API。

### 具体模式示例

**模式：父 Mono 持有字典，管理子对象的增删改查**

```csharp
// 父级——唯一的 MonoBehaviour，负责 Unity 生命周期和字典管理
public class ControlListPanel : UIPanelBase
{
    [SerializeField] Transform systemToggleParent;
    Dictionary<BodySystemData, SystemToggleUtility> systemToggleDict
        = new Dictionary<BodySystemData, SystemToggleUtility>();

    // 父 Mono 负责接收 Unity 事件
    protected override void Awake()
    {
        base.Awake();
        StartCoroutine(DelayInit());
    }

    IEnumerator DelayInit()
    {
        // ... 等待 GlobalDataMgr 初始化 ...

        // 父 Mono 遍历数据，创建子类实例并注册到字典
        for (int i = 0; i < data.bodySystemDataList.Count; i++)
        {
            BodySystemData systemData = data.bodySystemDataList[i];
            SystemToggleUtility utility =
                new SystemToggleUtility(systemToggleParent, systemData, this);
            RegisterBodySystem(systemData, utility);
            yield return null;
        }
    }

    // 父 Mono 提供公开的查询接口
    public SystemToggleUtility GetSystemToggleByData(BodySystemData data)
    {
        systemToggleDict.TryGetValue(data, out var utility);
        return utility;
    }
}
```

**模式：子类为普通 C# 类，通过构造函数注入依赖**

```csharp
// 子级——纯 C# 类，不继承 MonoBehaviour
public class SystemToggleUtility
{
    // 持有的 UI 组件引用（通过 Instantiate 获得）
    Toggle toggle;
    Toggle systemObjActiveToggle;
    Dictionary<BodyObjData, BodySelectBtnUtility> bodySelectBtnDict
        = new Dictionary<BodyObjData, BodySelectBtnUtility>();

    // 持有一个父 Mono 的引用，用于执行协程
    ControlListPanel panel;

    // 构造函数即初始化入口
    public SystemToggleUtility(Transform parent, BodySystemData data,
                               ControlListPanel panel)
    {
        this.panel = panel;
        Init(parent, data);
    }

    void Init(Transform parent, BodySystemData data)
    {
        // 通过 Resources.Load + Instantiate 创建自己的 GameObject
        GameObject prefab = Resources.Load<GameObject>("UI/SystemToggle");
        GameObject toggleObj = GameObject.Instantiate(prefab, parent);

        toggle = toggleObj.GetComponent<Toggle>();
        systemObjActiveToggle =
            toggleObj.transform.Find("SystemObjActiveToggle")
                      .GetComponent<Toggle>();

        // 绑定事件
        toggle.onValueChanged.AddListener(OnToggleValueChanged);
    }

    void OnToggleValueChanged(bool isOn)
    {
        // 协程通过父 Mono 执行
        panel.StartCoroutine(ToggleAnimation(isOn));
    }
}
```

…
**不推荐：每个子项都挂载独立的 MonoBehaviour**

```csharp
// 不推荐——每个系统都独立挂载 Mono
// 场景中会出现 12 个 SystemToggleMonos，每个都有自己的生命周期
public class SystemToggleMono : MonoBehaviour
{
    void Awake() { /* ... */ }
    void Start() { /* ... */ }
}

// 更不推荐——通过 Find 或 GetComponent 互相查找
void Start()
{
    // 不推荐：运行时搜索其他 Mono
    var other = FindObjectsOfType<SystemToggleMono>();
    // 性能差、耦合隐式
}
```
```

用途：`../03` §4.2.1 方法论 #13 与 §4.2.1 末段「一个 Mono 桥入口 + 一组纯 C# handler 按 type 字典注册」推断的原文依据。

### E-BRIDGE-31 Setup 依次等待管理器 IsInit（各 5s 超时）

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Assets/Script/Setup.cs` / 行 9-55

```csharp
    void Start()
    {
        StartCoroutine(DelayInit());
    }

    IEnumerator DelayInit()
    {
        float time = 0f;
        float maxTime = 5f;

        // 等待 GlobalDataMgr 初始化
        while (time < maxTime && (GlobalDataMgr.Instance == null || !GlobalDataMgr.Instance.IsInit))
        {
            time += Time.deltaTime;
            yield return null;
        }
        Debug.Log("GlobalDataMgr 初始化成功");

        time = 0f;

        // 等待 GlobalInteractiveMgr 初始化
        while (time < maxTime && (GlobalInteractiveMgr.Instance == null || !GlobalInteractiveMgr.Instance.IsInit))
        {
            time += Time.deltaTime;
            yield return null;
        }
        Debug.Log("GlobalInteractiveMgr 初始化成功");

        time = 0f;

        // 等待 GlobalCameraMgr 初始化
        while (time < maxTime && (GlobalCameraMgr.Instance == null || !GlobalCameraMgr.Instance.IsInit))
        {
            time += Time.deltaTime;
            yield return null;
        }
        Debug.Log("GlobalCameraMgr 初始化成功");

        // if (!GlobalCameraMgr.Instance.IsInit || !GlobalInteractiveMgr.Instance.IsInit || !GlobalDataMgr.Instance.IsInit)
        // {
        //     Debug.LogError("初始化失败");
        //     yield break;
        // }
        

        SceneManager.LoadScene("1_Start");
    }
```

用途：`../03` §4.2「启动等待链」与 §4.2.1 方法论 #1 的实测代码佐证。

### E-BRIDGE-32 §6.2「必须改」依据：消息名/载荷是业务词汇（代码侧 21 条 type）

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/MechanicalMuseum/Assets/Scripts/Bridge/BridgeProtocol.cs` / 行 23-92

```csharp
        /// <summary>C# → web 的上行事件 type。</summary>
        public static class Up
        {
            /// <summary>启动完成：1_Content 与首个展厅均就绪，页面据此解除 welcome 遮罩。</summary>
            public const string BootReady = "boot.ready";

            /// <summary>换厅进度（0–1，源端按 1% / 250ms 节流；含首厅启动链的展厅加载）。</summary>
            public const string RoomProgress = "room.progress";

            /// <summary>本次进厅要下载的 AA 包体量与清单（每次加载前发一次；字节不可知时全 0）。</summary>
            public const string RoomLoadInfo = "room.loadinfo";

            /// <summary>换厅完成。</summary>
            public const string RoomEntered = "room.entered";

            /// <summary>进入展品位态。</summary>
            public const string ExhibitFocused = "exhibit.focused";

            /// <summary>离开展品位态。</summary>
            public const string ExhibitBlurred = "exhibit.blurred";

            /// <summary>鼠标悬停到展品上（未点击），载荷 { exhibitId }；只服务 room5 悬停名称提示。</summary>
            public const string ExhibitHovered = "exhibit.hovered";

            /// <summary>鼠标离开展品，载荷 { exhibitId }。</summary>
            public const string ExhibitUnhovered = "exhibit.unhovered";

            /// <summary>鼠标悬停在换件按钮上（room5 上一件 / 下一件），载荷 { control }。</summary>
            public const string ControlHovered = "control.hovered";

            /// <summary>鼠标离开换件按钮，载荷 { control }。</summary>
            public const string ControlUnhovered = "control.unhovered";

            /// <summary>Unity 侧发起的换厅请求（菜单点击 / 传送门触发），载荷 { scene, source }。</summary>
            public const string RoomRequest = "room.request";

            /// <summary>展板进入焦点，载荷 { boardId }。</summary>
            public const string BoardFocused = "board.focused";

            /// <summary>展板离开焦点，载荷 { boardId }。</summary>
            public const string BoardBlurred = "board.blurred";

            /// <summary>加载开始：Unity 开始加载场景/内容，页面据此显示遮罩。载荷 { reason }。</summary>
            public const string LoadingStart = "loading.start";

            /// <summary>加载结束：场景加载完成或启动链完成，页面据此收起遮罩。载荷 { reason }。</summary>
            public const string LoadingEnd = "loading.end";

            /// <summary>小地图可见性已生效（回执），载荷 { visible }（布尔）。</summary>
            public const string MiniMapChanged = "hud.minimap.changed";
        }

        /// <summary>web → C# 的下行指令 type。</summary>
        public static class Down
        {
            /// <summary>切换展厅，载荷 { scene }。</summary>
            public const string RoomSwitch = "room.switch";

            /// <summary>直接展示某展品，载荷 { exhibitId }。</summary>
            public const string ExhibitFocus = "exhibit.focus";

            /// <summary>请求显示 / 隐藏小地图，载荷 { visible }（幂等期望值，不是 toggle）。</summary>
            public const string MiniMap = "hud.minimap";

            /// <summary>小地图安全区：页面量出来的右 / 上内缩比例，载荷 { right, top }；小地图据此摆放。</summary>
            public const string MiniMapInset = "hud.minimap.inset";

            /// <summary>玩家操作锁：页面弹确认框期间锁住移动 / 转向，载荷 { locked }（幂等期望值）。</summary>
            public const string PlayerLock = "player.lock";
        }
```

用途：`../03` §6.2 第 1 条「Museum 的具体消息名与载荷属业务词汇、必须改」的代码侧原文依据（与 E-BRIDGE-06 文档侧互为对照）。

### E-BRIDGE-33 §6.2「必须改」依据：Bridge 对象名与 OnBridgeMessage 方法名是场景契约

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/MechanicalMuseum/Assets/Scripts/Bridge/BridgeProtocol.cs` 行 8-15；同工程 `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/web/src/unity/bridge.ts` 行 34-41

```csharp
        /// <summary>桥对象的 GameObject 名 —— SendMessage 的 objectName，改名即断链。</summary>
        public const string GameObjectName = "Bridge";

        /// <summary>下行入口方法名（页面侧 SendMessage 的 methodName）。</summary>
        public const string ReceiveMethod = "OnBridgeMessage";

        /// <summary>上行导出函数名（.jslib 里 mergeInto 的函数，C# 侧 DllImport 同名）。</summary>
        public const string EmitFunction = "BridgeEmit";
```

```ts
/** 桥对象名：场景里挂桥脚本的 GameObject 名 —— 契约值 `Bridge`。 */
export const BRIDGE_GAMEOBJECT_NAME = 'Bridge';

/** 下行入口方法名。 */
export const BRIDGE_RECEIVE_METHOD = 'OnBridgeMessage';

/** 页面侧回调宿主（`.jslib` 调 `window.__museumBridge.onUnityEvent(json)`）。 */
export const BRIDGE_WINDOW_KEY = '__museumBridge' as const;
```

用途：`../03` §6.2 第 2、3 条「`Bridge`/`OnBridgeMessage` 与 `window.__museumBridge` 是工程专有场景契约、改名须多处同批」的原文依据。

### E-BRIDGE-34 §6.2「必须改」依据：男女双份数据与 Female_ 前缀兼容

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Assets/Script/Manager/GlobalDataMgr.cs` / 行 14-22、283-300

```csharp
    /// <summary>
    /// 包含男女数据的包装类
    /// </summary>
    [Serializable]
    public class HumanBodyAllData
    {
        public HumanBodyData maleData;
        public HumanBodyData femaleData;
    }
```

```csharp
            BodyObjData data = null;

            if (MaleNow)
                data = maleData.bodySystemDataList.Find(x => x.bodySystemType == type)?.bodyObjDataList.Find(x => x.id == id);
            else
            {
                // femaleData 的 id 可能有 "Female_" 前缀，需要兼容处理
                var bodySystemData = femaleData.bodySystemDataList.Find(x => x.bodySystemType == type);
                if (bodySystemData != null)
                {
                    data = bodySystemData.bodyObjDataList.Find(x => x.id == id);
                    // 如果找不到，尝试添加 "Female_" 前缀
                    if (data == null)
                        data = bodySystemData.bodyObjDataList.Find(x => x.id == "Female_" + id);
                }
            }

            return data;
```

用途：`../03` §6.2 第 6 条「HumanAnatomy 男女双份 JSON + 前缀去歧义是人体展示专有、不必照搬」的原文依据。

### E-BRIDGE-35 §6.2「必须改」依据：_L / _R 后缀去歧义

出处：HumanAnatomyVirtualTraining_2026_v1 / `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Assets/Script/InteractiveObj/BodyObj.cs` 行 132-162；同工程 `f:/Project/HumanAnatomyVirtualTraining_2026_v1/Assets/Script/Data/Utility/GetDataUtility.cs` 行 108-127

```csharp
        string RemapDataName()
        {
            string result = "";
            // 这里因为分了左右 所以有后缀"_L"或"_R"也可能没有
            // 所以第一步是判定是否有后缀,也就是使用"_"进行分割,取最后一段,看是不是L或者R
            // 如果有,直接移除后缀,否则直接返回
            // 举例 XXX_YYY_L XXX_YYY_ZZZ_R XXX_YYY_ZZZ_aaa

            if (string.IsNullOrEmpty(name))
                return result;

            int lastUnderscoreIndex = name.LastIndexOf('_');
            
            // 如果没有下划线,或者下划线在最后一位,直接返回原字符串
            if (lastUnderscoreIndex == -1 || lastUnderscoreIndex == name.Length - 1)
                return name;

            string suffix = name.Substring(lastUnderscoreIndex + 1);
            
            // 检查后缀是否为 "L" 或 "R"
            if (suffix == "L" || suffix == "R")
            {
                result = name.Substring(0, lastUnderscoreIndex);
            }
            else
            {
                result = name;
            }

            return result;
        }
```

```csharp
            // 更新 id 为物体名称，并移除 "_L" 或 "_R" 后缀
            BodyObjData data = bodyObj.Data;
            string objName = systemTransform.GetChild(index).name;
            data.id = RemoveSuffix(objName);
            return data;
        }

        /// <summary>
        /// 移除物体名称的后缀 "_L" 或 "_R"
        /// </summary>
        string RemoveSuffix(string name)
        {
            if (string.IsNullOrEmpty(name))
                return name;

            if (name.EndsWith("_L") || name.EndsWith("_R"))
                return name.Substring(0, name.Length - 2);

            return name;
        }
```

用途：`../03` §6.2 第 6 条「`_L`/`_R` 后缀重映射是人体展示专有」的原文依据。

### E-BRIDGE-36 §6.2「必须改」依据：Museum 资产两条线与「资源键 + 清单、不 URL 直连」

出处：MechanicalDesignManufacturingAutomationVirtualMuseum / `f:/Project/MechanicalDesignManufacturingAutomationVirtualMuseum/docs/design/02-content-and-assets.md` / 行 9-27、29-38

```text
## 1 展品是什么

一件展品 = **三维模型** + **图文（图片 / 视频 / 文字）** + 展厅内的**展品位**（站在哪、看向哪、怎么被点到）。

| 承载 | 职责 |
|---|---|
| web | 图文页（标题、文字、图片、视频、来源说明）、导航与检索 |
| Three.js | 展品模型检视：360° 旋转、放大、材质与环境 |
| Unity | 展厅里的展品位、拾取高亮、镜头对准、进入/离开展品态 |

需求的口径就是这条分工：图文从 Unity 搬到 web，模型展示从 Unity 搬到 Three.js。旧实现（`TextMesh` 展板 + `UnityWebRequest` 拉图 + `WWW` 拉 AB 粗模/精模）只作参考。

## 2 旧数据形态（参考，不复用）

旧工程按馆分表（`ZB_ZZLS` / `ZB_NGQJ` / `ZB_ZZZG` / `ZB_BKSYDZZ`），字段含：`HallID`、`ProjectID`、`ZhanTai`（展台样式）、`ProjectName`、`zhanban`（展板缩略图）、`bigPath`（粗模）、`smallPath`（精模）、`History`（历史时期）、`Name`（展板显示名）、`filed1`（顺序）。

**不要照搬的点**：`bigPath` / `smallPath` / `zhanban` 是**远程 URL 直连**（旧工程里把绝对地址写进 JSON，编辑器与 WebGL 还分了两套分支）。新契约用「**资源键 + 清单**」表达，实际 URL 由构建期与部署位置决定。

新契约待定项（`TODO.md` §1）：键名规则、清单文件格式与落点、图文视频的目录约定、多馆共用字段是否抽公共表。

## 3 资产两条线

| 线 | 输入 | 产出 | 口径 |
|---|---|---|---|
| Three.js | FBX + 贴图 | **GLB**（含 mesh + 材质） | 面向浏览器：体积敏感、材质走 glTF 语义；贴图是否外置待定 |
| Unity | FBX + 贴图 | 预制体 / 内容包 | 面向 WebGL：可走 Addressables 或 AB，包体按展厅切分 |

素材现状（只读来源，见 `overview.md` §3）：制造历史约 59 个 FBX、不可思议 53 个 FBX，贴图为 jpg / png / tga；图文视频在 `2.脚本/<馆>/`（制造中国 80 段 mp4、不可思议 104 个 `.assetbundle`）。

**必须留下的证据**：每批搬运/转换都要有清单（来源、目标、字节数、三角面/材质数、未映射项），否则「看起来对」会在验收时变成扯皮。谁产、产到哪、怎么重跑 —— 待定（`TODO.md` §1）。
```

用途：`../03` §4.3、§6.2 第 7 条「GLB/Three.js 检视通道属 web 侧专有」与 §2.3「无 URL 直连、用资源键 + 清单」的原文依据。注：`../03` §6.2 第 7 条具体「GLB 白膜 + HDRP→glTF ORM 通道映射」原文位于 `docs/design/10-asset-pipeline.md:87-97`，**不在本次只读范围内 → 未取得原文**。

### E-BRIDGE-37 §6.2「必须改」依据：Low-voltage 键与 clip 粒度绑定四步业务

出处：Low-voltageElectricalSimulationSoftware / `f:/Project/Low-voltageElectricalSimulationSoftware/AGENT.md` / 行 45-49

```text
## 内容 AB（一 ProjectClip 一包）
- **规约唯一来源** `Docs/design_ai/BundlePipeline.md`；运行时装卸在 `GlobalAssetsMgr`：进 `SceneState.UI` 载、否则卸，全部就绪后发 `ClipReadyEvent` 供面板补装配。
- 命名：包配置 id = **JSON 里实际写的键值** `{器件}_{任务}_{资源}`（规则在 `ContentNaming.cs`）；bundle = `Content/clip_{器件小写}`，**文件名段必须全小写**（运行时把末段小写化，WebGL / Linux 大小写敏感）。
- 工具：`MCV Build/内容 AB 流水线`（另有 对账 dry-run / 仅构建 / 仅刷新清单）；新增一类内容 = 一个 `IContentProvider` 实现 + 登记进 `ContentBundleTools.Providers`。
- `ABPackageConfigSO`：`clipId` 标归属、`assetKind` 决定加载泛型（**必写**）、`sourceAsset` **必须留空**（否则素材被打进 `resources.assets`，AB 白打）。
- **全局包（无 clip、常驻）**：`CameraBg/camerabg`、`RoomOne/roomone`、`UI/ui`、`Fonts/font` 四个；`clipId` 一律留空 ⇒ `GetConfigsByClip` 收不到它、按 clip 的装卸链路也带不走。工具统一走 `Assets/Editor/Common/GlobalBundleRunner`（**新增全局包 = 一个 `IGlobalBundleProvider` 实现 + 一个菜单项，严禁再抄一份工具**）；产物目录 = bundle 名首段，且**必须独立成段**（否则被 `sweepStale` 与内容包互相清掉）。
```

用途：`../03` §6.2 第 5 条「`{器件}_{任务}_{资源}` 键与 `clip_*` 粒度绑定低压四步业务、必须替换，但保留键即加载 id 与末段小写」的原文依据。

### E-BRIDGE-38 §6.2「必须改」依据：本工程 AA 未安装、无 WebGL 出包流程、管理器为占位

出处：Framework_1130 / `f:/Project/Framework_1130/Assets/Framework/Docs/Research/03-参考项目-web通讯与资产.md` / 行 307（转述 `AGENTS.md:85-90`）

```text
| AA / AB / WebGL 出包全部流程 | 本工程 **AA 包未安装、无 WebGL 出包流程、管理器为占位**（`AGENTS.md:85-90`）；照搬会造出无法编译/无法验证的接口 |
```

用途：`../03` §6.2 第 8 条「AA/AB/WebGL 出包全部流程不可照搬」的原文依据。说明：本条取到的是 `../03` 报告中的原文，`AGENTS.md` 本体不在本次只读范围内 → **未取得原文（源文档）**。

---

## 未取得原文清单

1. E-BRIDGE-36 注：`docs/design/10-asset-pipeline.md:87-97`「GLB 白膜 / HDRP→glTF ORM 通道映射」——不在只读范围。
2. E-BRIDGE-38 注：本工程 `AGENTS.md:85-90` 的 AA 未安装 / 无 WebGL 出包流程 / 管理器占位原文——不在只读范围，仅取得 `../03` 报告中的转述行。
