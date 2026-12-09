# 数据来源与 web 数据一致性契约

读者：AI / 人
类型：契约文档（数据来源泛化与 web 数据一致性）
权威：本文定义 G2「数据来源泛化以及 web 数据一致性」的字段、接口语义、配置与流程形态；「做什么、做到什么算完成」以 `../raw-requirement.md` 为准，纪律以 `../../../../AGENTS.md` 为准。本文不复述字段级数据 schema（真源为 `data-schema.md`，见 §8）
状态：2026-11-30 建立；按重写版 `../raw-requirement.md` 及 `../Review/01-raw-requirement-deviation.md`（D-02~D-05）编写；未拍板项标注「默认值（Q-xx，待裁决）」，不写成既定事实
依赖：`../raw-requirement.md`（需求真源）、`../Review/01-raw-requirement-deviation.md`（偏差登记）、`README.md`（写作约定）、`../Research/02-参考项目-任务与数据.md`、`../Research/03-参考项目-web通讯与资产.md`（调研依据）、`../../../../AGENTS.md`（纪律）

## 1 权威声明与范围

- 本文是 G2 主题的契约事实源：覆盖范围 `IData` / `IDataSource` 语义、来源链与回退、禁同步 IO 与写入通路、单一真源与分发、manifest 与版本戳、字段口径、web 加载器、运行期哈希对账、缺席降级与启动策略（G2-01~G2-05、G2-07~G2-13）。
- 不在本文范围：G2-06 资源三链（`Default` / `AB` / `AA`）见 `assets.md`；字段级 schema、clip / task / steps 字段与校验错误格式见 `data-schema.md`；id / 文案 key / `stepId` 命名见 `key-naming.md`；桥消息表与信封见 `bridge.md`。
- 用词级别：「必须 / 不得」为硬约束（对应需求条目与 C-01~C-09）；「默认」为未拍板口径（Q-xx，待裁决）；「建议」为调研推论，不具契约力。
- 对齐写作约定（`README.md` §2）：一份契约一个真源，别处引用不复述；字段 camelCase；无 emoji（箭头 `→` 作排版符号）；不手写 `.meta`（由 Unity refresh 生成）。

## 2 `IData` 四方法语义（G2-01）

### 2.1 现签名（保留，不破坏）

来源：`Assets/Framework/Interfaces/IData.cs:6-12`。四方法签名原样保留：

```csharp
public interface IData
{
    T AssemblyData<T>(string data);
    T GetData<T>();
    bool SaveData<T>(T data);
    bool ValidateData<T>(T data);
}
```

### 2.2 逐方法语义

| 方法 | 契约语义 | 失败行为 | 关联条目 |
|---|---|---|---|
| `AssemblyData<T>(string data)` | JSON 文本 → 校验 → 强类型模型；装配产物不含 UnityEngine 场景对象；同一输入多次装配等价；一次解析多次读取，读取任务不得触发重复反序列化 | 失败返回错误列表、不返回半成品（见 §2.3 D-04） | G1-07、G2-01 |
| `GetData<T>()` | 取 `DataManager` 已解析的缓存模型；只读，不触发反序列化 | 取不到时返回 `default(T)`，调用方按缺席降级处理（见 §9.3 / G2-12） | G2-01 |
| `SaveData<T>(T data)` | 持久化写入；平台落点与编码见 §5 | 失败返回 `false` + `Log.Warning` / `Log.Error`，不静默（G2-05） | G2-01、G2-05 |
| `ValidateData<T>(T data)` | 按声明校验模型，返回是否通过；带路径与级别的报告经新增类型 / 重载提供（见 §2.3） | 返回 `false` 表示校验不通过；细粒度错误见 `ValidationReport` | G2-01 |

### 2.3 D-04 未裁决：签名承载不了错误列表

- 冲突事实（D-04，见 `../Review/01-raw-requirement-deviation.md` §1）：G1-07 要求「失败返回错误列表，不返回半成品」，但 `T AssemblyData<T>(string)` 只能返回 `T`，无法带错误列表；G2-01 亦承认 `bool ValidateData<T>` 承载不了错误信息。
- 本文口径（**待裁决**）：四方法原签名一律保留；**新增 `ValidationReport` 类型 / 重载承载错误，具体形态待裁决**。候选形态（仅登记，不选定）：① `ValidateDataDetailed` 返回 `ValidationReport`；② `AssemblyData` 失败抛携带 `ValidationReport` 的专用异常；③ `AssemblyData` 返回 `default(T)` 且错误经报告查询取得。
- 落地约束：无论最终选哪条，错误项必须含「文件 + JSON 路径 + 级别」（G1-06 / G1-07 / S1-2）；`ValidationReport` 的最终字段、错误级别枚举与获取入口在本节裁决后回写，裁决前不得自行扩散到实现。
- 呼应：`ValidationReport` 与 G1 的校验错误格式共用一套口径，字段级真源归 `data-schema.md`，本文只约定「承载方式待裁决」。

## 3 `IDataSource` 接口与实现（G2-02）

### 3.1 接口契约

`IDataSource`（接口名为建议名，实现以需求为准）异步读取文本，统一返回形状：

```csharp
// 形态示意（字段逐字， camelCase）
// 异步读取结果：{ ok, text, error, sourceId, version }
//   ok       : bool     是否成功
//   text     : string   成功时的文本内容；失败时为空
//   error    : string   失败时的可读错误；成功时为空
//   sourceId : string   本次读取的来源标识（对应来源链配置项的 id）
//   version  : string   本次读取命中的版本戳（dataVersion）
```

- 契约约束：同一份 JSON 经不同来源读出，内容 sha256 必须相同（S2-1）；`sourceId` / `version` 用于运行期可查询（G2-03）与 `data.loaded` 上报（G2-11）。

### 3.2 两个必备实现

| 实现 | 读取方式 | 适用 | 说明 |
|---|---|---|---|
| `StreamingAssetsSource` | 本地 `UnityWebRequest` 读 `StreamingAssets` | Editor / PC / WebGL 同一条代码路径 | 不用 `File.*`（G2-04）；WebGL 下路径由引擎解析 |
| `HttpSource` | 基础 URL + 版本戳（URL 带 `?v=<dataVersion>`） | 远端来源 | 基础 URL 单点配置；版本戳防旧缓存（G2-08） |

第三个实现 `BrowserFetchSource` 见 §3.3。

### 3.3 `BrowserFetchSource` 启用条件（Q-05，待裁决）

- 默认值（Q-05，待裁决）：先按普通 `UnityWebRequest` 实现；**仅当纯 http 的 WebGL 部署下 `UnityWebRequest` 被拒时**启用 `BrowserFetchSource`（浏览器 `fetch` 取字节）。
- 判据顺序（不跳步，依据 `../Research/03` §3.1）：① 先排浏览器缓存（数据 / 产物 URL 是否带版本戳、200 而非 from disk cache）；② 再排路径（相对发布根，非站点根绝对地址）；③ 再确认产物真换了（`Get-FileHash` + `Content-Length`）；④ 最后才怀疑引擎。禁止把「上 HTTPS」当默认结论；禁止反复调引擎配置。
- 启用时的职责边界：`BrowserFetchSource` 只取回文本 / 字节并转成 §3.1 的返回形状；不得把业务解析散进传输层。该实现是否进本期取决于 Q-02（是否出 WebGL 包）与首次出包的判据结果，未定前保持预留、不实现。

## 4 来源链与回退（G2-03）

### 4.1 顺序与配置落点

- 来源顺序写在**独立配置文件**，放 `StreamingAssets/` 根，**不放会被分发清理的数据目录**（即不放 `Config/`，该目录随发布拷贝 / 清理）；避免「切来源改代码」与「配置被分发流程抹掉」。
- 配置文件名默认 `data-sources.json`（落点约定，待与发布脚本同批确认）；业务代码只经 `IData` / `AssetsManager` 取数，不见配置解析细节。
- 回退规则：**远端失败回退本地内置同版本数据并告警**。回退目标必须是**同版本**（`dataVersion` 一致）；版本不一致 → 拒绝并 `[ERROR]`，不得用旧版本冒充。
- 告警级别：回退发生写 `[WARN]`（含来源 id、版本、失败原因），可 grep；版本不一致写 `[ERROR]` 并拒绝。

### 4.2 当前状态可查询

`DataManager` 暴露只读查询，至少含：当前生效 `sourceId`、当前 `dataVersion`、本次会话回退次数。供 `state.snapshot`（`bridge.md`）与 `data.loaded`（§9.2）消费；回退次数每次远端失败回落本地 +1，重连恢复在下次启动重新走远端（S2-2）。

### 4.3 配置 JSON 示意

```json
{
  "schemaVersion": 1,
  "sources": [
    { "id": "remote-primary", "type": "HttpSource", "baseUrl": "<发布根>/Config/", "order": 10, "enabled": true },
    { "id": "local-fallback", "type": "StreamingAssetsSource", "path": "Config/", "order": 20, "enabled": true }
  ],
  "fallback": { "onRemoteFailure": true, "requireSameVersion": true, "warnLevel": "WARN" }
}
```

- 字段逐字（camelCase）：`schemaVersion` / `sources[{id, type, baseUrl | path, order, enabled}]` / `fallback{onRemoteFailure, requireSameVersion, warnLevel}`。
- `order` 小者优先，按序尝试；`enabled=false` 跳过；`type` 取 §3.2 / §3.3 的实现名（`BrowserFetchSource` 未启用前不得出现在启用项）。
- 本示意只定义**来源链配置**形状，与数据文件 schema（`data-schema.md`）及 manifest（§7）互不混用。

## 5 禁同步 IO（G2-04）与写入通路（G2-05）

### 5.1 禁同步 IO

- 运行时读取不得用 `File.ReadAll*` / `Directory.*` 读 `StreamingAssets` 内容，一律异步（`UnityWebRequest`）；`StreamingAssetsSource` 是唯一本地读路径（§3.2）。
- 编辑器专用工具（manifest 生成 / 发布脚本 / 数据导出）必须 `#if UNITY_EDITOR` 隔离，不进入 WebGL 运行时程序集。
- `Resources/` 只放必须常驻的极少配置，不当作绕开资源通道的出口（C-07）。
- 验收：门禁文本扫描通过（禁模式只命中白名单）；WebGL 样例包数据加载成功。

### 5.2 `SaveData` 写入落点（按平台）

| 平台 | 落点 | 依据 |
|---|---|---|
| PC / Editor | 应用可写目录（如 `Application.persistentDataPath` 或编辑器约定输出目录），**不写回 `StreamingAssets/Config/` 真源目录** | 真源只读（G2-07）；避免写入污染单一真源 |
| WebGL | `Application.persistentDataPath`（IndexedDB 映射），不得写 `StreamingAssets` | 参考工程 WebGL 落盘降级做法（`../Research/03` §4.2 HumanAnatomy 回写降级） |

- 本期写什么数据（进度 / 成绩 / 存档）见 Q-11：**本期只验证写入通路，不定义业务数据**（默认值，待裁决）。验证用最小往返样例，不引入业务字段。

### 5.3 编码与失败行为

- 写出统一 **UTF-8 无 BOM**；读取容忍 BOM（去掉前导 BOM 后再解析）。
- 失败返回 `false` 并 `Log.Warning` / `Log.Error`，不静默（G2-05）；日志走 `Framework.Utils.Log`，业务代码不出现 `Debug.*`（C-03）。
- 验收：含中文数据写读往返逐字节一致；人为制造写失败 → 返回 `false` 且有日志。

## 6 单一真源、零镜像（G2-07）

- 数据只在一处存在：默认 `StreamingAssets/Config/`（与 `PathConfig.ConfigPath` 对应；目录名改动须同批改 `PathConfig` 与 web 映射，见 D-05 登记的无编号 `[待确认]`）。
- web 开发期经**同一 URL 前缀映射到该目录**（参考 Rehab 的 `rehab-streaming-assets` 插件做法，`../Research/02` §1.4）；发布时拷贝**同名目录**到站点根。同一 URL 两种环境都成立，因此没有第二份手工维护的副本。
- WebGL 产物里的 `StreamingAssets` 副本是**构建产物，不是第二真源**；改完数据必须重新出包才会一致（`../Research/02` §1.4 警示、E-DATA-09）。
- 仓库中不得出现手工维护的第二份数据副本。
- 门禁：`web/` 下无手工维护的数据副本；发布产物与源目录逐文件 sha256 对账通过（G2-07、E-DATA-06）。
- 字段口径真源见 §8；字段级 schema 真源见 `data-schema.md`，二者不冲突：本文约定「零镜像」针对**数据文件实体**，§8 约定「字段定义」的单一真源。

## 7 manifest 与版本戳（G2-08）

### 7.1 字段与生成方式

`manifest.json`（生成物，不手写），落 `Config/` 根；字段逐字（camelCase）：

```json
{
  "schemaVersion": 1,
  "dataVersion": "<由文件清单哈希得出>",
  "files": [
    { "path": "task-types.json", "bytes": 812, "sha256": "..." }
  ]
}
```

- `schemaVersion`：int，数据 schema 版本（与 `data-schema.md` 一致）；`dataVersion`：由文件清单哈希得出的字符串版本戳；`files[]`：`path`（相对 `Config/`）/ `bytes` / `sha256`。
- 生成方式：由发布脚本 / 生成脚本产出（编辑器期），**不手写**；生成时对每个纳入文件计算 sha256 与字节数。

### 7.2 加载与版本戳

- 两端（Unity 与 web）**加载前先读 manifest**，再决定取哪些文件与校验对账（G2-08、G2-10）。
- 数据 URL 带 `?v=<dataVersion>`，避免旧缓存（G2-08）；版本戳与 WebGL 四件产物的 `buildStamp` 各自独立，勿混用（后者见 `bridge.md` / G3-13）。

### 7.3 发布门禁判据

- 改一个数据文件而不更新 `dataVersion` 戳 → 发布门禁 **FAIL**。
- 两端 `schemaVersion` 不一致 → **FAIL**。
- 产物与源目录逐文件 sha256 不一致 → **FAIL**（与 §6 门禁、§9.2 对账共用同一份清单）。

## 8 字段口径一致（G2-09）

- 字段级真源由 `data-schema.md`（人类可读）+ 机器可读契约文件共同构成；**D-03 双主未裁决**（见 `../Review/01-raw-requirement-deviation.md` §1 D-03），本阶段门禁对二者**双向比对**字段集合，任一侧单独改动都视为未完成。
- 字段名两端逐字一致（camelCase）；C# 模型或 TS 生成物把一个字段改名而不同步 → 契约门禁 **FAIL**（S2-4）。
- 与 D-03 呼应：需求头 / G1-01 说「字段级真源是设计文档」，G2-09 / Q-09 说「契约文件为真源」，二者为「双主」冲突。**待裁决**：裁决前不宣称任何一侧为唯一真源，`data-schema.md` 与契约文件保持字段集合一致；Q-09 的默认形态（契约文件生成 TS、C# 手写并由门禁比对）仅作为生成方式草案，不作为真源归属结论。
- 门禁比对字段集合口径参考 Museum `tools/check-contracts.mjs`（`../Research/03` §1.4、§2.2）。

## 9 web 加载器、哈希对账、缺席降级与启动策略

### 9.1 web 数据加载器（G2-10）

- 先读 manifest，再并发取其余文件；所有跨文件引用解析成对象。
- 任一 404、解析失败、悬空引用都抛**可读错误**（含文件名），不「尽量加载」、不白屏、不假绿。
- 产物 URL 只在**一处**拼接，且相对**发布根**（写相对 `data/`，否则拼成 `./data/data/...` 404）——参考 `../Research/03` §2.2 的 `assetUrl()` 单点约定。
- 验收：删掉被引用的一个文件 → 页面显示含文件名的可读错误。

### 9.2 运行期哈希对账（G2-11）

Unity 加载完成后经桥上报 `data.loaded`，载荷字段逐字（camelCase）：

```json
{
  "schemaVersion": 1,
  "dataVersion": "<dataVersion>",
  "source": "<当前 sourceId>",
  "files": [ { "path": "task-types.json", "sha256": "..." } ]
}
```

- Unity 侧载荷：`{schemaVersion, dataVersion, source, files[{path, sha256}]}`；`source` 取 §4.2 当前 `sourceId`。
- web 侧用自己 fetch 的结果逐文件比对，显示「一致 / 不一致」及差异文件；正常 → 一致，篡改发布产物一个文件 → 报不一致并指出文件（S2-3 / S2-4）。
- `data.loaded` 由 `DataManager` 完成时触发（G3-11），消息本身的表与信封见 `bridge.md`（本文只定载荷形状）。

### 9.3 缺席与降级（G2-12）

| 类别 | 处置 | 验收 |
|---|---|---|
| 必需数据缺失 | Fatal：启动失败，指出文件名 | 用例给出文件名，不静默进入运行 |
| 可选数据 / 素材缺失 | 降级：任务置 inactive 或显示「暂未开放」，不刷 404、不空白 | 用例显示降级文案，无 404 噪声 |

- 判据（必需 / 可选）由 `data-schema.md` 与任务类型目录声明；本文只约定处置级别与可见行为。分级日志走 `Log`（C-03）；Fatal / Degrade 经 `error.report` 出口（G3-11，`bridge.md`）。

### 9.4 启动策略（G2-13）

- 启动**只读 manifest 与目录（catalog）**，任务数据**按需装载**（打开某 clip 时才取其数据文件）；记录各阶段耗时，避免启动预载过多拖住就绪（`../Research/02` §5 K14）。
- 耗时预算值：设计文档设定 [待确认]（D-05 登记的无编号 `[待确认]`，待裁决）；未定前只记录、不写死阈值。
- 验收：启动日志含各阶段耗时；打开某 clip 时才出现其数据文件的加载日志。

## 10 验收映射表（S2-1~S2-4）

| 验收场景 | 对应需求条目 | 本文对应契约 |
|---|---|---|
| S2-1 来源切换：同一份数据仅改来源配置，先本地后 HTTP，业务代码零改动，sha256 相同 | G2-02 | §3.1 接口返回形状、§3.2 两实现、§4.1 配置驱动 |
| S2-2 回退：断开 HTTP → 回退本地并告警；恢复后下次启动重新走远端 | G2-03 | §4.1 回退规则（同版本 + `[WARN]`）、§4.2 回退次数可查询 |
| S2-3 两端一致：web 状态页任务字段值与 Unity `data.loaded` 对账为「一致」 | G2-07、G2-08、G2-09、G2-11 | §6 零镜像、§7 manifest、§8 字段口径、§9.2 对账载荷 |
| S2-4 漂移检测：只改 C# 模型一个字段名，或只改发布产物一个文件 → 门禁 / 对账 FAIL | G2-08、G2-09、G2-11 | §7.3 门禁判据、§8 字段门禁、§9.2 哈希对账 |

补充关联：G2-01 → §2（四方法 + D-04）；G2-04 / G2-05 → §5；G2-10 → §9.1；G2-12 → §9.3；G2-13 → §9.4。

## 11 参考来源栏

| 契约点 | 调研依据（摘录在 `../Research/Excerpts/`） |
|---|---|
| 单一真源零镜像、manifest 生成物、`schemaVersion` 强校验、两端逐文件 sha256 对账 | `../Research/02-参考项目-任务与数据.md` §1.4；E-DATA-06（`build-data.mjs` 的 `SCHEMA_VERSION=2` 与零镜像注释）、E-DATA-07（self-test 与校验不过 exit 1）、E-DATA-08（Unity `GlobalDataMgr.Validate` 只报不抛）、E-DATA-09（改完数据要重新出包才会一致）；逐字摘录见 `../Research/Excerpts/02-任务与数据.md` |
| 单一真源 + 脚本双向分发 + 门禁 sha256 对账（Museum 范式）、web loader 可读错误与 URL 单点拼接、字段集合比对、纯 http 判据顺序 | `../Research/03-参考项目-web通讯与资产.md` §2.2（单一真源 `data/` 与 `manifest.json`、两端分发逐文件 sha256 相同、web `loadCatalog()` 可读错误、URL 相对发布根、字段逐字 camelCase、门禁字段集合比对）；§3.1（纯 http 判据顺序）；§1.4（改一处即未完成）；§6.1（单一真源 + 双向分发 + sha256 对账） |

## 12 待裁决表

| 编号 | 待决 | 本文采用的默认值（待裁决） | 影响的本文段落 |
|---|---|---|---|
| Q-02 | 本期是否出 WebGL 包 | 出（最小样例包）；否则 G3 无法端到端验证 | §3.3（`BrowserFetchSource` 是否实现） |
| Q-04 | 是否安装 Addressables；资源包范围 | 本期不装 AA，`Default` + `AB`，`AA` 仅预留并显式报「尚未实现」（资源链细节见 `assets.md`） | §3.2（来源与资源链分工） |
| Q-05 | 部署环境纯 http 还是 https | 先按普通 `UnityWebRequest`；首次 WebGL 出包按判据验证，被拒才启用 `BrowserFetchSource` | §3.3 |
| Q-07 | web 技术栈与目录；版本控制通道 | TypeScript + Vite 放 `web/`；脚本 `tools/`，契约 `contracts/`，均在 `Assets/` 外走 GitHub；Plastic 是否忽略待确认 | §4.1、§6、§7、§9.1（工具 / web 落点）；叠加 D-02 |
| Q-09 | 契约真源形态 | 契约文件为真源，生成 TS 类型与 C# 常量，C# 数据模型手写并由门禁比对字段集合 | §8；叠加 D-03 |
| Q-11 | 运行期写入数据范围与 WebGL 落点 | 本期只验证写入通路，不定义业务数据 | §5.2 |
| D-02 | GitHub 白名单不含 `web/` / `tools/` / `contracts/` | 本文按 Q-07 默认路径书写；**通道契约变更待负责人拍板**（补 `.gitignore` 白名单 + `ignore.conf` 排除，或改 Q-07 默认值走 `Assets/` 内） | §4.1、§6、§7、§9.1 的交付物落点 |
| D-03 | schema 字段真源「双主」（设计文档 vs 契约文件） | 按 Q-09 默认：契约文件为真源、设计文档做人类可读说明且由门禁比对；G1-01 措辞改动留负责人 | §8、§1 |
| D-04 | `IData` 签名无法返回错误列表 | 四方法原签名保留；**新增 `ValidationReport` 类型 / 重载承载错误，具体形态待裁决** | §2.2、§2.3 |

- 上表各项在负责人拍板后回写 `../raw-requirement.md` 并在 `AGENTS.md` 同步纪律；裁决前按默认值开发，不自行把默认值当既定事实扩散（`../raw-requirement.md`「待决项」约定）。


## 6 启动加载策略（2026-12-09 增补）

- web 侧**全量加载**：读 `Config/manifest.json` 后并行拉取 `files[]`（本轮 18 个文件，约 30 KB），`ui/app.json` 先取以便读取 `loading.*` 策略。
- 取舍登记：与 G2-13「启动只读目录、按需装载」存在张力；本轮数据量小、页面多依赖文案，先全量。clip 数量增长后改为「按 clip 懒加载 + 目录常驻」。
- 门禁：`gen-manifest --check` 挂 `predev` / `prebuild`，漏重跑即红。
