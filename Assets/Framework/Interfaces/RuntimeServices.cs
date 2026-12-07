namespace Framework.Interfaces
{
    /// <summary>相机模式：不可操控的规定视角（动画驱动） / 第一人称可控。</summary>
    /// <remarks>只两种（D-20261207-06 与负责人拍板）；聚焦环绕、FOV 缩放、模糊转场本期不做。</remarks>
    public enum StepCameraMode
    {
        /// <summary>不切换（该步不动相机）。</summary>
        None,

        /// <summary>规定视角：被动虚拟相机 + Animator 播 clip。</summary>
        Animated,

        /// <summary>第一人称：FPS 控制器接管，机位跟随 CameraTarget。</summary>
        Fps,
    }

    /// <summary>输入控制器可启停的最小契约。</summary>
    /// <remarks>WHY 在 Interfaces 而不是 Commen：控制器实现落在 `Framework.Components`，
    /// 而 Components 不能引用 Commen（分层约束），接口下沉到这里两边都能用。</remarks>
    public interface IInputControllerSwitch
    {
        /// <summary>控制器是否响应输入。</summary>
        bool IsActive { get; set; }
    }

    /// <summary>输入控制器注册表：注册 / 注销 / 统一开关。</summary>
    public interface IInputControllerRegistry
    {
        /// <summary>注册（同名覆盖）。</summary>
        void RegisterController(string name, IInputControllerSwitch controller);

        /// <summary>注销。</summary>
        void UnregisterController(string name);

        /// <summary>统一开关（切相机模式时用）。</summary>
        void SetAllActive(bool active);
    }

    /// <summary>相机模式服务：切模式、读当前模式。</summary>
    public interface ICameraModeService
    {
        /// <summary>当前模式。</summary>
        StepCameraMode Mode { get; }

        /// <summary>切模式；实现方负责开关机位与输入控制器。</summary>
        void SetMode(StepCameraMode mode);
    }

    /// <summary>运行期服务定位：由管理器在 Awake 装配，供 `Components` 侧使用（避免反向程序集依赖）。</summary>
    /// <remarks>WHY 用静态门面而不是直接 `CameraManager.Instance`：`Components` 引用不到 `Commen`；
    /// 静态引用也让 EditMode 测试能注入假实现（真单例销毁会置 `s_AppQuitting`，测试里不能创建）。</remarks>
    public static class RuntimeServices
    {
        /// <summary>输入控制器注册表（由 `InteractiveManager` 装配）。</summary>
        public static IInputControllerRegistry InputControllers { get; set; }

        /// <summary>相机模式服务（由 `CameraManager` 装配）。</summary>
        public static ICameraModeService CameraMode { get; set; }
    }
}
