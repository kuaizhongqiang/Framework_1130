using Framework.Common.Managers;
using Framework.Interfaces;
using Framework.Utils;

namespace Framework.Common.Steps.Actions
{
    /// <summary>相机模式动作槽：进入该步切模式（规定视角 / FPS），回滚时回到规定视角。</summary>
    /// <remarks>WHY 走 `RuntimeServices.CameraMode` 而不是直接 `CameraManager.Instance`：
    /// 动作槽在 `Commen` 内本可直接引用，但用接口后 EditMode 测试能注入假实现
    /// （真单例一旦创建又销毁会把 `s_AppQuitting` 置位，测试里不能碰）。
    /// WHY 不回滚到「进入前的模式」而固定 Animated：步骤链的默认态就是规定视角，
    /// 跳转后停在 FPS 会让后续动画机位失效（相机被输入控制器接管）。</remarks>
    public sealed class StepCameraModeAction : IStepAction
    {
        private readonly StepCameraMode _mode;

        /// <summary>构造：指定该步要进入的模式。</summary>
        public StepCameraModeAction(StepCameraMode mode)
        {
            _mode = mode;
        }

        /// <summary>进入该步：切模式。</summary>
        public void Prepare()
        {
            Apply(_mode);
        }

        /// <summary>离开该步：模式保持（下一步自己会切）。</summary>
        public void Complete()
        {
        }

        /// <summary>该步结束后的态：目标模式生效。</summary>
        public void ApplyFinalState()
        {
            Apply(_mode);
        }

        /// <summary>回到默认模式（规定视角）。</summary>
        /// <remarks>回滚发生在场景销毁/换链，此时 `CameraManager` 可能已先销毁（服务槽被清空）——
        /// 那种情况下静默跳过即可，不算异常（否则退出播放必刷一条无意义警告）。</remarks>
        public void RestoreInitial()
        {
            ICameraModeService service = Resolve();
            if (service == null)
                return;

            service.SetMode(StepCameraMode.Animated);
        }

        private static void Apply(StepCameraMode mode)
        {
            ICameraModeService service = Resolve();
            if (service == null)
            {
                Log.Warning("[StepCameraModeAction] 相机模式服务未就绪，切换被跳过 { mode=" + mode + " }");
                return;
            }

            service.SetMode(mode);
        }

        /// <summary>优先用注入的服务（EditMode 测试走这条），回落同程序集的 CameraManager。</summary>
        private static ICameraModeService Resolve()
        {
            ICameraModeService service = RuntimeServices.CameraMode;
            return service ?? (ICameraModeService)CameraManager.SafeInstance;
        }
    }
}
