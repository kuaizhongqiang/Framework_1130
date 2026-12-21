# assets.md — 资源来源分派契约

读者：AI / 人
类型：契约文档（G2-06 字段与行为真源；只定义规则，不取代需求与纪律）
权威：本文件定义资源来源分派规则，是 `assetsType` 取值的唯一真源；「做什么、做到什么算完成」在 `../raw-requirement.md`，纪律在 `../../../../AGENTS.md`，本文件不复述两者
状态：2026-11-30 建立（依据重写版 `../raw-requirement.md:189,211,227` 与 `../Review/01` D-07）；**2026-12-21 更新：K9 启用 AA（`com.unity.addressables@1.22.4-t1`），Q-04 已裁决，见 `../DECISION.md` `D-20261221-01`**
依赖：`../raw-requirement.md`（G2-06、C-05、Q-04、S2-1）、`../README.md`（写作约定）、`../Review/01-raw-requirement-deviation.md`（D-07）、`../Research/03` 与 `../Research/04`（取舍依据）、`../../../../AGENTS.md`（纪律）

## 0 范围与前置

- `Default` + `AB` + `AA` 三类均已实现（`AA` 由 2026-12-21 K9 启用，`Default`/`AB` 保留）；不发明这三类之外的来源通道。
- 契约先于实现（C-06）：`assetsType` 取值、`assetsPath` 语义、门面分派、AB 卸载顺序与在途作废先落本文，`AB` 实现须与本文同批或在其后，不得先实现后补文档。
- 当前工程状态（2026-12-21）：`com.unity.addressables@1.22.4-t1` 已安装；`AddressableManager` 不再是占位，`AssetsManager` 的 `Default` / `AB` / `AA` 分支接真实加载（`AA`：Editor/standalone 走 `Addressables.LoadAssetAsync`，WebGL 走 `aa/stage-index.json` + 浏览器 fetch jslib + `AssetBundle.LoadFromMemoryAsync`）；实验目录 `CircuitView3D` 破例引用该门面、不自建 AA 加载器（K9 破例边界见 `../DECISION.md` `D-20261221-01`）。

## 1 `assetsType` 取值与标识形态

### 1.1 三类取值（G2-06）

| 取值 | 加载链路 | 本期状态 |
|---|---|---|
| `Default` | `Resources.Load` / 序列化直引用，不过包管理系统 | 实现，唯一立即可用 |
| `AB` | `StreamingAssets` 的传统 AssetBundle，`UnityWebRequestAssetBundle` 手动管理生命周期 | 实现（最小闭环） |
| `AA` | `Addressables` 地址，支持远程热更 / 依赖管理 / 引用计数；WebGL 经 `aa/stage-index.json` + fetch + `AssetBundle.LoadFromMemoryAsync` 绕开 `UnityWebRequest` | **实现（K9，2026-12-21 启用）**；失败时由调用方按门面回退 `AB`（如 `ElementBundleLoader`） |

### 1.2 标识形态（C-05 + D-07，待裁决）

- 按 D-07 的处置建议（`../Review/01` §2 D-07，**未裁决**）：以字符串常量类 `AssetTypeId`（`Default` / `AB` / `AA`）定义取值并配注册表；`AssetsType` 枚举只作历史兼容，**不新引入枚举**。
- 理由：C-05 要求资源类型标识为稳定字符串（常量类 + 目录 / 注册表）；现有 `DataStructure.assetsType` 已是 string（D-07 核实 `Models/ProjectModels.cs:27`）。
- 开集纪律：取值只追加、不插入、不改序；未知标识显式报错（级别按 C-05 / G1-04 分级），**不静默降级**成 `Default`。
- `AA` 在 `AssetTypeId` 与分派表中是已登记并已实现的来源（K9）；`AssetsManager` 的 `AA` 分支调用 `AddressableManager` 的真实加载，不再回「尚未实现」。未知标识仍显式报错，不静默降级成 `Default`。

## 2 `DataStructure.assetsPath` 语义（G1 术语 + G2-06）

- `DataStructure` 沿用现有资源引用单元（`id` / `assetsType` / `assetsPath`）；`assetsPath` 存「**id 或相对地址**」，不存 URL、不存 GUID。中文不进 id，只进文案表（G1-03）。
- 键即加载 id、运行时不做二次映射：数据里写什么，门面就按什么取；不引入第二套 id↔路径对照表（Low-voltage 范式，见 `../Research/03` §2.3 / E-BRIDGE-21）。
- **AB 名末段小写**：bundle 名的最后一段（文件名段）强制全小写。WebGL / Linux 大小写敏感，驼峰末段必然 404；配置 id 的小驼峰与 bundle 名是两套东西，不要把 id 原样当文件名（`../Research/04` §9.4.2 / E-PIT-26）。
- 悬空引用（资源键写错、bundle 不存在）在启动前校验阶段即失败，不放到运行期 404（G1-08 / G2-12）。

## 3 统一门面 `AssetsManager`（G2-06）

### 3.1 分派契约

需求「来源与资源链路」示意最后一行（`../raw-requirement.md:189`）即本契约的入口形状：

```
AssetsManager ── 按 DataStructure.assetsType 分派 ──► Default | AB | AA（缓存键统一为资源 id）
```

- 业务代码只经 `AssetsManager` 取资源，不出现路径拼接、`File.*`、`UnityWebRequest` 细节（G2 完成定义）。
- 分派表以 `AssetTypeId` 常量为键，三种来源各对应一个 Provider / 分支；新增一类资源走 §6，不改门面。
- **缓存键统一为资源 id**：三种来源共用一份 per-id 资源缓存，不因来源不同而分成三份；`AB` 另有一层 `bundleName → AssetBundle` 缓存（bundle 层按名字，其余一律按 id）。
- 未知类型与未知 id 都**显式报约定级别错误**，不静默返回空、不伪装成功（G2-06 + C-05）；`AA` 已实现（K9），不再是「尚未实现」占位。
- `AddressableManager` 是 `AA` 分支的实现：Editor / standalone 调 `Addressables.LoadAssetAsync`（`Assets/Framework/Commen/Managers/AddressableManager.cs`）；WebGL 调 `aa/stage-index.json` + `Assets/Plugins/Circuit3DFetch.jslib` + `AssetBundle.LoadFromMemoryAsync`（`ExpandAddressableId()` 展开 `{UnityEngine.AddressableAssets.Addressables.RuntimePath}`、`ToSitePath()` 转站点相对路径；禁调 `insecureHttpOption`）。由 `AssetsManager` 门面统一调用，二者不是两条独立入口；卸载按 handle 释放并清 per-id 缓存。

### 3.2 门面职责边界

- `AssetsManager` 负责：校验 `(assetsType, id)` → 分派 Provider → token 管理 → per-id 缓存读写 → 卸载编排（§5）。
- Provider 负责：把 `id` 解析成该来源的加载键并取件（§6）；不负责缓存与生命周期。

## 4 加载来源与缓存对应表

| 来源 | 加载键（由 `assetsPath` / id 解析） | 缓存粒度 | 卸载责任 | 本期状态 |
|---|---|---|---|---|
| `Default` | `id` → `Resources.Load` / 序列化直引路径 | per-id 资源缓存；无 bundle 层 | 只清 per-id 缓存与实例 / 对象池，无 bundle 可卸 | 实现 |
| `AB` | `bundleName:assetPath`（assetPath 末段小写） | 资源按 `id` 缓存 + bundle 按 `bundleName` 缓存 | 严格三步：池 → 缓存 → bundle；同批次先作废在途 token | 实现（最小闭环） |
| `AA` | Addressables `address`；WebGL 由 `aa/stage-index.json` 映射到单 bundle | per-id 资源缓存 + Addressables handle 表 | 释放 handle、清 per-id 缓存；`AB` 回退由调用方门面编排 | 实现（K9） |

- WebGL 加载顺序：`AssetsManager` 门面 `AA` 分支 → `AddressableManager` 读 `aa/stage-index.json`（catalog 占位符展开）→ 浏览器 `fetch` 取 bundle 字节 → `AssetBundle.LoadFromMemoryAsync` → `LoadAssetAsync` 取 prefab；任一步失败返回错误由调用方回退 `AB`（`ElementBundleLoader` 仅经门面，不自建 Addressables 调用）。

## 5 AB 生命周期契约（G2-06；先写本文再实现）

### 5.1 卸载三步顺序（不可换序、不可漏步）

严格顺序：**① 池 → ② 缓存 → ③ bundle**。

1. **① 销毁对象池**：先释放该 clip / 包各配置 id 的对象池与展示实例池。池持有从 bundle 载入的 Prefab 引用；若先 `UnloadBundle(bundle, true)`，预制体资产被销毁而 `CreatePool` 对已存在的 key 不会用新预制体重建，再 Spawn 必抛 `MissingReferenceException`。
2. **② 失效资源缓存**：从 per-id 缓存逐个 `Remove(id)`。资源缓存命中时不判断「是否已销毁」，残留的 destroyed Sprite 会被直接返回，表现为空白图 / 再取即炸。
3. **③ 卸 bundle**：最后 `UnloadBundle(bundle, true)`（兜底销毁仍属该包的实例）。没有 clipId 的全局包不能按 clip 卸载，须走 `UnloadByBundleName`，且同样先清缓存再卸 bundle。

漏任一步的典型症状是「第一次正常、第二次进同一资源必炸」；此顺序是 AB 实现的前置契约（G2-06 明确要求写进设计文档后再实现 AB）。

### 5.2 在途加载作废（token）

- 每次加载分配一个 token；卸载 / 换 clip 时先让旧 token 失效，再执行 §5.1 三步。
- 异步回调先比对 token：不一致则**丢弃结果**（不写缓存、不建实例、不回调业务），避免已卸载后回来的结果污染新状态。
- 加载与卸载不得共用同一个「正在处理」标志互相提前结束；各自持有状态，失败路径也必须收口（发结束 / 就绪回调），不把业务卡在等待态。

### 5.3 流程示意（文字步骤，实现前先过此清单）

```
加载：
  ① 收到 (assetsType, id) → 校验类型与 id → 分配 token
  ② 分派 Provider 解析加载键 → 异步取件
  ③ 回调先比对 token：失效 → 丢弃结果，不写缓存/不建实例/不回调
  ④ token 有效 → 写 per-id 缓存（AB 另写 bundleName→bundle）→ 回调业务并发就绪事件

卸载：
  ① 作废 token（在途结果全部失效）
  ② 销毁对象池（池 →）
  ③ 失效 per-id 资源缓存（→ 缓存 →）
  ④ UnloadBundle(bundle, true)（→ bundle）
     全局包无 clipId：走 UnloadByBundleName，仍先 ③ 后 ④
```

## 6 Provider 扩展点（来源：`../Research/03` §6）

- 新增一类资源 = **一个 Provider 实现 + 在登记列表加一行**；id 规则、分派、缓存、构建、对账、清理全部复用，不改流水线（Low-voltage 唯一允许的扩展点，见 `../Research/03` §6.1 / E-BRIDGE-20）。
- Provider 只回答三件事：这个 clip 有哪些资源、id 叫什么、工程路径在哪；不碰配置生成与构建。
- 同形态的多种资源共用一个通用 Provider，靠参数区分来源 / 目录 / 任务段，不为每种资源新建一个类；再加同类只在列表多登记一行。
- 扩展演练的验收口径：新增一类资源的改动清单只有「1 个 Provider 类 + 1 处登记 + 必要的样例数据 / 契约条目」，门面与流水线零改动。

## 7 验收映射（G2-06）

| 判据 | 需求出处 | 对应 S 场景 / 口径 |
|---|---|---|
| 样例中 1 个 `Default` 资源与 1 个 `AB` 资源经 `AssetsManager` **同一接口**取到 | G2-06 验收句 | 与 S2-1「仅改配置切换来源、业务代码零改动」同构：资源侧同样由统一门面入口，调用方不感知来源 |
| `AA` 经门面加载成功（Editor / WebGL）；未知 id / 未登记类型 → 明确 Error | G2-06 验收句（2026-12-21 K9 覆盖）；C-05 未知标识显式报错 | 对齐 S2-4 的「只改一端 / 漂移必须 FAIL」精神：失败分支不得静默返回空或伪装成功 |
| AB 卸载三步顺序与在途作废可在实现中被复核 | G2-06「写进设计文档后再实现」 | 本文 §5 即前置契约；实现后的负例是「二次进入同一资源」不得 `MissingReferenceException` |

- 需求未为 G2-06 单列专用 S 编号场景；上表 S2-1 / S2-4 仅作同构参照，**不新增 S 编号**（避免发明需求）。本条验收以 G2-06 验收句为准。

## 8 参考来源栏

| 条目 | 位置 | 被本文用于 |
|---|---|---|
| E-BRIDGE-18 `PackageType` 枚举：类型即加载链路 | `../Research/03` §2.1；逐字原文 `../Research/Excerpts/03-web桥与资产.md` E-BRIDGE-18 | §1 三类取值与「类型决定链路」 |
| E-BRIDGE-19 统一门面：缓存键统一为 `config.id`，三链共用一份缓存 | `../Research/03` §2.1；逐字原文 `../Research/Excerpts/03-web桥与资产.md` E-BRIDGE-19 | §3 / §4 按 id 统一缓存、bundle 层按 bundleName |
| E-BRIDGE-20 Provider 扩展点：新增一类内容只加一个 Provider 并登记 | `../Research/03` §6.1；逐字原文 `../Research/Excerpts/03-web桥与资产.md` E-BRIDGE-20 | §6 Provider 扩展点 |
| AB 卸载「池 → 缓存 → bundle」三步坑（漏一步第二次进必炸） | `../Research/04` §9.4.3；逐字原文 `../Research/Excerpts/04-坑与决策.md` E-PIT-23；归纳见 `../Research/03` §4.1 | §5.1 / §5.3 顺序、原因与流程示意 |
| bundle 名末段小写（WebGL / Linux 大小写敏感） | `../Research/04` §9.4.2；逐字原文 `../Research/Excerpts/04-坑与决策.md` E-PIT-26；`../Research/03` §2.3 | §2 `assetsPath` 命名约束 |

## 9 待裁决（先按默认值开发，不写成既定事实）

| 编号 | 待决 | 默认值（本文口径） | 影响 |
|---|---|---|---|
| Q-04 | 是否安装 Addressables；资源包范围 | **已裁决（2026-12-21 K9）**：安装 `com.unity.addressables@1.22.4-t1` 并启用 `AA`（实验目录破例引用门面）；`Default`/`AB` 保留 | G2-06；§1 状态、§4 `AA` 行、§7 第二行（`../DECISION.md` `D-20261221-01`） |
| D-07 | 资源类型标识：稳定字符串 vs 枚举（`../Review/01` §2） | 字符串常量类 `AssetTypeId`（Default / AB / AA）+ 注册表；`AssetsType` 枚举仅历史兼容，不新引入 | C-05；§1.2 标识形态；裁决后回写需求与设计文档 |
