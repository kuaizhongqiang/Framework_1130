using System.Collections;
using System.Collections.Generic;
using Framework.Interfaces;
using Framework.ServeBase;
using Framework.Utils;
using Unity.Cinemachine;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>相机管理器：主相机缓存、机位登记与互斥切换、Blend 兜底、相机模式（规定视角 / FPS）。</summary>
    /// <remarks>职责边界对齐参考工程：`GlobalCameraMgr` 只管相机本体（创建 / Brain / Blend / 背景 / culling），
    /// **不持有业务机位、不改 Priority**；机位开关由业务侧（本工程为 `CameraShotAction`）调 <see cref="SetActiveShot"/>。
    /// 硬约束（负责人 2026-12-07）：相机移动只由动画驱动虚拟相机，任何脚本都不写 `MainCamera` 的 Transform，
    /// 机位切换一律 `SetActive` + Brain `Cut(0s)`，不使用 Blend 过渡。
    /// 模式切换只做两件事：开关输入控制器、记录模式；机位由调用方切。</remarks>
    public class CameraManager : SingletonGlobalMgr<CameraManager>, ICameraModeService
    {
        private readonly Dictionary<CinemachineCamera, bool> _shots = new Dictionary<CinemachineCamera, bool>();

        private Camera _camera;
        private StepCameraMode _mode = StepCameraMode.Animated;

        protected CameraManager()
        {
        }

        /// <summary>主相机（未就绪为 null）。</summary>
        public Camera Camera
        {
            get { return _camera; }
        }

        /// <summary>当前相机模式。</summary>
        public StepCameraMode Mode
        {
            get { return _mode; }
        }

        /// <summary>登记一台机位并记下它的初始启用状态（回滚用），同时把它停用。</summary>
        public void RegisterShot(CinemachineCamera shot)
        {
            if (shot == null || _shots.ContainsKey(shot))
                return;

            _shots.Add(shot, shot.gameObject.activeSelf);
        }

        /// <summary>注销机位。</summary>
        public void UnregisterShot(CinemachineCamera shot)
        {
            if (shot != null)
                _shots.Remove(shot);
        }

        /// <summary>只保留一台活跃机位（Brain 用 Cut，无需优先级）。</summary>
        public void SetActiveShot(CinemachineCamera shot)
        {
            if (shot == null)
                return;

            foreach (KeyValuePair<CinemachineCamera, bool> pair in _shots)
            {
                if (pair.Key != null && pair.Key != shot)
                    pair.Key.gameObject.SetActive(false);
            }

            shot.gameObject.SetActive(true);
        }

        /// <summary>把全部机位恢复到登记时的启用状态。</summary>
        public void RestoreShots()
        {
            foreach (KeyValuePair<CinemachineCamera, bool> pair in _shots)
            {
                if (pair.Key != null)
                    pair.Key.gameObject.SetActive(pair.Value);
            }
        }

        /// <summary>切相机模式：FPS 时打开输入控制器，其余模式关闭。</summary>
        public void SetMode(StepCameraMode mode)
        {
            if (mode == StepCameraMode.None || _mode == mode)
                return;

            _mode = mode;

            if (RuntimeServices.InputControllers != null)
                RuntimeServices.InputControllers.SetAllActive(mode == StepCameraMode.Fps);

            Log.Info("[CameraManager] 相机模式切换 { mode=" + mode + " }");
        }

        /// <summary>装配服务、兜底 Blend 设置与延迟初始化。</summary>
        protected override void Awake()
        {
            base.Awake();
            RuntimeServices.CameraMode = this;
        }

        /// <summary>等主相机出现后缓存并确保 Brain 为硬切。</summary>
        protected override IEnumerator DelayInit()
        {
            while (_camera == null)
            {
                _camera = Camera.main;
                yield return null;
            }

            EnsureCutBlend();
            isInit = true;
        }

        /// <summary>退出时解绑服务。</summary>
        protected override void OnDestroy()
        {
            if (RuntimeServices.CameraMode == this)
                RuntimeServices.CameraMode = null;

            base.OnDestroy();
        }

        private void EnsureCutBlend()
        {
            var brain = _camera.GetComponent<CinemachineBrain>();
            if (brain == null)
            {
                Log.Error("[CameraManager] 主相机缺少 CinemachineBrain，机位切换不会生效 { camera=" + _camera.name + " }");
                return;
            }

            // 幂等：已经是 Cut 就不重设，避免运行期覆盖美术手调。
            if (brain.DefaultBlend.Style == CinemachineBlendDefinition.Styles.Cut && brain.DefaultBlend.BlendTime <= 0f)
                return;

            brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.Cut, 0f);
            Log.Info("[CameraManager] 默认混合已设为 Cut(0) { camera=" + _camera.name + " }");
        }
    }
}
