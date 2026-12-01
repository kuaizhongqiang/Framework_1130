using System;
using System.Collections.Generic;
using Framework.Objects;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Events
{
    // ── 相机事件 ──────────────────────────────────────────
    #region 相机相关
    /// <summary>相机背景切换事件数据</summary>
    public class CameraBgChangeEventData
    {
        public bool IsSkybox;

        public CameraBgChangeEventData(bool isSkybox)
        {
            IsSkybox = isSkybox;
        }
    }

    /// <summary>相机混合切换事件数据</summary>
    public class CameraBlendChangeEventData
    {
        public bool IsCut;
        public float BlendTime;

        public CameraBlendChangeEventData(bool isCut, float blendTime = 1f)
        {
            IsCut = isCut;
            BlendTime = blendTime;
        }
    }
    #endregion

    #region 场景相关
    // ── 场景加载 ──────────────────────────────────────────

    /// <summary>场景加载进行中（同一条事件被复用来推进度，故 Progress 可写）。</summary>
    public class SceneLoadingEvent
    {
        public string SceneName { get; }
        /// <summary>本次加载的目的地：上行的文案与遮罩口径据此分档。</summary>
        public LoadingTarget Target { get; }
        /// <summary>本次加载针对的内容片段 id；本项目暂不用内容片段，恒为空。</summary>
        public string ClipId { get; }
        public float Progress { get; set; }

        // WHY 字节与阶段挂在同一条事件上：页面的进度条、体积、速率、阶段必须来自同一次采样，
        //     分开发两条消息会在网络抖动时出现「进度 80% 但速度还是上一秒的」这类自相矛盾的画面。
        /// <summary>已下载字节数（0 = 不可知：编辑器 / 桌面本地包）。</summary>
        public long DownloadedBytes { get; set; }

        /// <summary>本次加载涉及的 AA 包总体积（字节，0 = 不可知）。</summary>
        public long TotalBytes { get; set; }

        /// <summary>1 秒滑动窗口内的下载速率（B/s，0 = 不可测）。</summary>
        public float BytesPerSecond { get; set; }

        /// <summary>加载阶段：download / unpack / loaded（空串 = 尚未判定）。</summary>
        public string Stage { get; set; }

        public SceneLoadingEvent(string sceneName, LoadingTarget target = LoadingTarget.None, string clipId = null)
        {
            SceneName = sceneName;
            Target = target;
            ClipId = clipId;
            Progress = 0f;
            Stage = string.Empty;
        }
    }

    /// <summary>一个 AA 包的名字与体积（页面据此渲染「包队列」）。</summary>
    public class SceneBundleInfo
    {
        public string Name { get; }
        public long Bytes { get; }

        public SceneBundleInfo(string name, long bytes)
        {
            Name = name;
            Bytes = bytes;
        }
    }

    /// <summary>一次进厅的 AA 包体量（加载前发一次；字节不可知时全 0，页面按「量不可知」处理）。</summary>
    public class SceneLoadInfoEvent
    {
        public string SceneName { get; }
        /// <summary>本次涉及的全部 bundle 体积之和（字节）。</summary>
        public long TotalBytes { get; }
        /// <summary>扣掉已缓存后的实际待下载量（字节）。</summary>
        public long DownloadBytes { get; }
        /// <summary>本次要取的包清单（场景包 + 依赖包），按体积降序。</summary>
        public List<SceneBundleInfo> Bundles { get; }

        public SceneLoadInfoEvent(string sceneName, long totalBytes, long downloadBytes, List<SceneBundleInfo> bundles)
        {
            SceneName = sceneName;
            TotalBytes = totalBytes;
            DownloadBytes = downloadBytes;
            Bundles = bundles ?? new List<SceneBundleInfo>();
        }
    }

    /// <summary>单个场景加载完成。</summary>
    public class SceneLoadedEvent
    {
        public string SceneName { get; }
        public SceneLoadedEvent(string sceneName) { SceneName = sceneName; }
    }

    /// <summary>场景状态变化事件数据（驱动 Canvas 切换 / 重建；本项目无 UGUI，仅用于换厅时卸载旧厅）。</summary>
    public class SceneStateChangeEventData
    {
        public SceneState State;

        public SceneStateChangeEventData(SceneState state)
        {
            State = state;
            Log.Info("SceneStateChangeEventData: " + state);
        }
    }

    /// <summary>场景切换请求事件数据（事件驱动加载 AA 场景：先加载新 → 再卸载旧）。</summary>
    public class SceneSwitchRequestEvent
    {
        public string SceneName { get; }
        /// <summary>切换目的（原样透传给 GlobalSceneMgr 发的 SceneLoadingEvent）。</summary>
        public LoadingTarget Target { get; }
        /// <summary>要进入的内容片段 id（原样透传）；本项目暂不用。</summary>
        public string ClipId { get; }

        public SceneSwitchRequestEvent(string sceneName, LoadingTarget target = LoadingTarget.None, string clipId = null)
        {
            SceneName = sceneName;
            Target = target;
            ClipId = clipId;
        }
    }
    #endregion

    #region 全局交互    

    /// <summary>全局交互事件数据（GlobalInteractiveMgr 统一发布；经对象池复用，降低每帧分配）。</summary>
    public class GlobalInteractionEventData
    {
        /// <summary>事件目标；Exit 为原悬停物体；空白点击（无目标）为 null</summary>
        public InteractiveBase Target;

        /// <summary>交互类型</summary>
        public GlobalInteractionType Type;

        /// <summary>Move 事件的鼠标位移增量</summary>
        public Vector2 Delta;

        private static readonly Stack<GlobalInteractionEventData> s_Pool = new Stack<GlobalInteractionEventData>(32);

        /// <summary>从池中取一个事件实例并填充（池空时新建）。</summary>
        public static GlobalInteractionEventData Get(InteractiveBase target, GlobalInteractionType type, Vector2 delta = default)
        {
            var e = s_Pool.Count > 0 ? s_Pool.Pop() : new GlobalInteractionEventData();
            e.Target = target;
            e.Type = type;
            e.Delta = delta;
            return e;
        }

        /// <summary>清空字段并归还池中（Publish 返回后调用）。</summary>
        public void Release()
        {
            Target = null;
            Delta = default;
            s_Pool.Push(this);
        }

        private GlobalInteractionEventData() { }
    }

    /// <summary>鼠标移动状态变化事件数据（GlobalInputMgr 判定状态翻转时发布，只在变化时发一次）。</summary>
    public class MouseMoveStateEventData
    {
        /// <summary>新状态</summary>
        public MouseMoveState State;

        /// <summary>是否静止（等价 State == MouseMoveState.Idle）</summary>
        public bool IsIdle => State == MouseMoveState.Idle;

        public MouseMoveStateEventData(MouseMoveState state)
        {
            State = state;
        }
    }
    
    #endregion

    // ── 退出 ──────────────────────────────────────────────

    /// <summary>应用退出请求事件（业务系统确认「退出」后发布，由 GlobalSceneMgr 订阅并执行最终退出）。</summary>
    public class AppQuitEvent
    {
    }
    #region 相关枚举
    /// <summary>全局交互类型</summary>
    [Serializable]
    public enum GlobalInteractionType
    {
        Enter, Exit, Down, Up, Click, ClickRight, ClickDouble, Move
    }

    /// <summary>场景状态枚举：Setup / Start / Login / Menu / 漫游（Inspector 显示中文名）。</summary>
    [Serializable]
    public enum SceneState
    {
        [InspectorName("初始化")]
        Setup,
        [InspectorName("开始")]
        Start,
        [InspectorName("登录")]
        Login,
        [InspectorName("菜单")]
        Menu,
        [InspectorName("UI")]
        UI,
        [InspectorName("漫游")]
        Roaming,
    }

    /// <summary>加载遮挡层的目的地（<c>SceneLoadingEvent.Target</c> / <c>SceneSwitchRequestEvent.Target</c>）：决定 <c>LoadingPanel</c> 标题与正文取哪一组文案；<see cref="None"/> = 未声明，走通用文案（绝不显示空白）。</summary>
    [Serializable]
    public enum LoadingTarget
    {
        [InspectorName("未声明（通用文案）")]
        None = 0,
        [InspectorName("启动：基础场景")]
        StartupBaseScene = 1,
        [InspectorName("启动：内容场景")]
        StartupContentScene = 2,
        [InspectorName("进内容页：切场景")]
        SceneSwitch = 3,
        [InspectorName("内容页：资源包")]
        ContentBundle = 4,
    }

    /// <summary>鼠标移动状态枚举（由 GlobalInputMgr 判定翻转，见 MouseMoveStateEventData）。</summary>
    [Serializable]
    public enum MouseMoveState
    {
        [InspectorName("移动中")]
        Moving,
        [InspectorName("已静止")]
        Idle,
    }
    #endregion
}