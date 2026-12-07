using System.Collections;
using Framework.Interfaces;
using Framework.Utils;
using Unity.Cinemachine;
using UnityEngine;

// WHY 命名空间叫 InputController 而不是 Input：`namespace ...Input` 会和 `UnityEngine.Input` / `UnityEngine.InputSystem.Input`
// 撞名，内部任何 `Input.xxx` 都会被解析成命名空间（CS0234）。
namespace Framework.Components.InputController
{
    /// <summary>输入控制器基类：自注册、统一 IsActive 语义、滚轮 FOV 缩放（惯性 + 自动恢复）、默认瞬移实现。</summary>
    /// <remarks>移植自参考工程 `InputControllerBase`（MCV com.mcv.core:Runtime/InputController/InputControllerBase.cs），
    /// 按本工程收敛：
    /// 1) 注册表从 `GlobalInputMgr` 换成 `RuntimeServices.InputControllers`（由 `InteractiveManager` 装配）；
    /// 2) 输入从 Input System 换成本工程的 legacy Input（工程未装 `com.unity.inputsystem`）；
    /// 3) Cinemachine 从 2.x 换 3.x：`CinemachineVirtualCamera` → `CinemachineCamera`，`m_Lens` → `Lens`（字段，可直接改）。
    /// FOV 缩放是基座能力（不绑步骤）：任何输入控制器都可用滚轮缩放当前 live 虚拟相机。
    /// WHY 默认 `IsActive=false`：场景里控制器常驻但默认不响应，进入 `fps` 步骤时才由 `CameraManager.SetMode` 打开。</remarks>
    public abstract class InputControllerBase : MonoBehaviour, IInputControllerSwitch
    {
        [SerializeField, Tooltip("是否响应输入；默认关闭，由步骤切换相机模式时打开。")]
        protected bool isActive = false;

        [SerializeField, Tooltip("鼠标灵敏度。")]
        protected float mouseSensitive = 1f;

        [Header("俯仰限制")]
        [SerializeField, Tooltip("向上看的最大角度（度）。")]
        protected float topClamp = 89f;

        [SerializeField, Tooltip("向下看的最小角度（度）。")]
        protected float bottomClamp = -89f;

        [Header("滚轮缩放")]
        [SerializeField, Tooltip("默认视野角（首次取到虚拟相机时会被实际值覆盖）。")]
        protected float defaultFov = 42f;

        [SerializeField, Tooltip("最小视野角。")]
        protected float zoomMin = 20f;

        [SerializeField, Tooltip("最大视野角。")]
        protected float zoomMax = 120f;

        [SerializeField, Tooltip("滚轮灵敏度（度 / 滚轮单位）。")]
        protected float zoomSpeed = 5f;

        /// <summary>主相机（懒解析，`Camera.main` 就绪前为 null）。</summary>
        protected Camera mainCamera;

        /// <summary>缩放协程句柄。</summary>
        protected Coroutine zoomHandleCoroutine;

        /// <summary>是否已缓存默认 FOV。</summary>
        protected bool hasDefaultFov;

        /// <summary>是否响应输入。</summary>
        public bool IsActive
        {
            get { return isActive; }
            set { isActive = value; }
        }

        /// <summary>鼠标灵敏度。</summary>
        public float MouseSensitive
        {
            get { return mouseSensitive; }
        }

        /// <summary>子类在移动时置 true，触发 FOV 自动恢复默认。</summary>
        protected bool IsMoving { get; set; }

        /// <summary>把控制器的位姿瞬移到目标（子类按自身实现；默认无操作）。</summary>
        public abstract void Transport(Transform target);

        /// <summary>返回初始位姿（子类按需覆写；默认无操作）。</summary>
        public virtual void ResetPosSmooth()
        {
        }

        /// <summary>启动注册协程（仅 Play 模式；EditMode 不跑协程，测试直接调 <see cref="RegisterNow"/>）。</summary>
        protected virtual void Awake()
        {
            if (Application.isPlaying)
                StartCoroutine(RegisterWhenReady());
        }

        /// <summary>注销自身。</summary>
        protected virtual void OnDestroy()
        {
            if (RuntimeServices.InputControllers != null)
                RuntimeServices.InputControllers.UnregisterController(GetType().Name);
        }

        /// <summary>立即注册到注册表（协程与测试共用）。</summary>
        public bool RegisterNow()
        {
            IInputControllerRegistry registry = RuntimeServices.InputControllers;
            if (registry == null)
                return false;

            registry.RegisterController(GetType().Name, this);
            return true;
        }

        /// <summary>夹住俯仰角（±360 归一到可比较区间再钳制）。</summary>
        protected static float ClampAngle(float angle, float min, float max)
        {
            if (angle < -360f)
                angle += 360f;

            if (angle > 360f)
                angle -= 360f;

            return Mathf.Clamp(angle, min, max);
        }

        /// <summary>滚轮缩放：移动时先恢复默认 FOV，否则按滚动量钳制并惯性过渡。</summary>
        /// <remarks>WHY 缩放与恢复共用 `zoomHandleCoroutine` 并互相 Stop：拆成两个句柄会并发改同一台 vcam 的 Lens。</remarks>
        protected virtual void ZoomHandle()
        {
            if (IsMoving)
            {
                TryRestoreDefaultFov();
                return;
            }

            float scroll = InputDevices.ScrollY;
            if (Mathf.Abs(scroll) < 0.01f)
                return;

            CinemachineCamera vcam = GetActiveVirtualCamera();
            if (vcam == null)
                return;

            float target = Mathf.Clamp(vcam.Lens.FieldOfView - scroll * zoomSpeed, zoomMin, zoomMax);

            StopZoomCoroutine();
            zoomHandleCoroutine = StartCoroutine(ZoomRoutine(target, false));
        }

        /// <summary>取当前 live 虚拟相机（CM3）；同时按需缓存默认 FOV。</summary>
        protected CinemachineCamera GetActiveVirtualCamera()
        {
            Camera camera = mainCamera != null ? mainCamera : Camera.main;
            if (camera == null)
                return null;

            var brain = camera.GetComponent<CinemachineBrain>();
            if (brain == null)
                return null;

            var vcam = brain.ActiveVirtualCamera as CinemachineCamera;
            if (vcam != null && !hasDefaultFov)
            {
                defaultFov = vcam.Lens.FieldOfView;
                hasDefaultFov = true;
            }

            return vcam;
        }

        /// <summary>记录默认 FOV（子类在解析到驱动源后调用）。</summary>
        protected void CaptureDefaultFov(float fov)
        {
            defaultFov = fov;
            hasDefaultFov = true;
        }

        private void TryRestoreDefaultFov()
        {
            if (!hasDefaultFov)
                return;

            CinemachineCamera vcam = GetActiveVirtualCamera();
            if (vcam == null || Mathf.Abs(vcam.Lens.FieldOfView - defaultFov) < 0.01f)
                return;

            StopZoomCoroutine();
            zoomHandleCoroutine = StartCoroutine(ZoomRoutine(defaultFov, true));
        }

        private IEnumerator ZoomRoutine(float targetFov, bool restoring)
        {
            CinemachineCamera vcam = GetActiveVirtualCamera();
            if (vcam == null)
            {
                zoomHandleCoroutine = null;
                yield break;
            }

            float start = vcam.Lens.FieldOfView;
            const float duration = 0.15f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                vcam = GetActiveVirtualCamera();
                if (vcam == null)
                    break;

                vcam.Lens.FieldOfView = Mathf.Lerp(start, targetFov, elapsed / duration);
                yield return null;
            }

            vcam = GetActiveVirtualCamera();
            if (vcam != null)
                vcam.Lens.FieldOfView = targetFov;

            if (restoring)
                Log.Info("[InputController] FOV 已恢复默认 { fov=" + targetFov.ToString("F1") + " }");

            zoomHandleCoroutine = null;
        }

        private void StopZoomCoroutine()
        {
            if (zoomHandleCoroutine == null)
                return;

            StopCoroutine(zoomHandleCoroutine);
            zoomHandleCoroutine = null;
        }

        private IEnumerator RegisterWhenReady()
        {
            // 主相机与注册表都可能在另一管理器的延迟初始化里出现，带超时避免无限等（参考工程是 while 死等）。
            float remaining = 5f;
            while (remaining > 0f)
            {
                if (mainCamera == null)
                    mainCamera = Camera.main;

                if (RuntimeServices.InputControllers != null)
                    break;

                remaining -= Time.unscaledDeltaTime;
                yield return null;
            }

            if (mainCamera == null)
                mainCamera = Camera.main;

            if (!RegisterNow())
                Log.Warning("[InputControllerBase] 输入注册表未就绪，控制器未注册 { name=" + GetType().Name + " }");
        }
    }
}
