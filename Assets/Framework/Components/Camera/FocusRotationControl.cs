using System.Collections;
using Framework.Components.InputController;
using Framework.Utils;
using Unity.Cinemachine;
using UnityEngine;

namespace Framework.Components.CameraControl
{
    /// <summary>聚焦环绕：右键拖拽围绕目标旋转（带惯性）、滚轮缩放、双击复位；可平滑切换聚焦目标。</summary>
    /// <remarks>移植自参考工程 `FocusRotationControl`（MCV com.mcv.core:Runtime/InputController/FocusRotationController），
    /// 保留核心（驱动源解析 / 轨道 / 惯性 / 缩放 / 复位 / 切目标），去掉业务日志核对与冻结标记。
    /// **基座能力，步骤不引用**（负责人 2026-12-07）：演示步骤只用「规定视角 + FPS」，这个组件供将来自由观察场景用。
    /// 三个使用前提（写错就「切到机位了但环绕没反应」）：
    /// 1) 被驱动的虚拟相机必须是 `CinemachineCamera` 且 **Follow / LookAt 留空**——否则位姿由 Cinemachine 计算，写 transform 无效（组件会告警）；
    /// 2) 与动画机位互斥：同一时刻只有一台 vcam 活跃，正在播动画的机位不能被它驱动（会逐帧互写）；
    /// 3) 相机来源是 `Camera.main`（本工程 MainCamera 常驻），因此组件要挂在场景里、等相机就绪后再启用。</remarks>
    public sealed class FocusRotationControl : InputControllerBase
    {
        [Header("聚焦")]
        [SerializeField, Tooltip("环绕中心；为空时只做缩放，不旋转。")]
        private Transform target;

        [SerializeField, Tooltip("初始环绕半径（首次解析到目标时会被实际距离覆盖）。")]
        private float distance = 4f;

        [SerializeField, Tooltip("松手后的惯性衰减时长（秒，越大滑得越久）。")]
        private float inertiaTime = 0.5f;

        [Header("复位")]
        [SerializeField, Tooltip("双击左键是否复位到初始位姿。")]
        private bool resetOnDoubleClick = true;

        [SerializeField, Tooltip("复位过渡时长（秒）。")]
        private float resetDuration = 0.5f;

        [SerializeField, Tooltip("双击判定间隔（秒）。")]
        private float doubleClickInterval = 0.3f;

        /// <summary>鼠标灵敏度换算：每像素转多少度。</summary>
        private const float DegreesPerPixel = 0.15f;

        private CinemachineCamera _vcam;
        private CinemachineBrain _brain;
        private Transform _drive;
        private Transform _lastDrive;

        private float _yaw;
        private float _pitch;
        private float _yawVelocity;
        private float _pitchVelocity;

        private Vector3 _startPosition;
        private Quaternion _startRotation;

        private Coroutine _resetRoutine;
        private float _lastLeftClickTime = float.NegativeInfinity;
        private int _nextResolveFrame;

        /// <summary>聚焦目标（可运行期替换）。</summary>
        public Transform Target
        {
            get { return target; }
        }

        /// <summary>当前环绕半径。</summary>
        public float Distance
        {
            get { return distance; }
        }

        /// <summary>设置聚焦目标并重推轨道角（立即生效，不做过渡）。</summary>
        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            InitializeOrbit();
        }

        /// <summary>平滑回到初始位姿（基类约定：管理器只喊「回默认」，实现交给子类）。</summary>
        public override void ResetPosSmooth()
        {
            StartReset();
        }

        /// <summary>瞬移：自身与驱动源一起摆到目标位姿，并重推轨道角。</summary>
        public override void Transport(Transform to)
        {
            if (to == null)
                return;

            transform.SetPositionAndRotation(to.position, to.rotation);

            if (_drive != null)
                _drive.SetPositionAndRotation(to.position, to.rotation);

            InitializeOrbit();
        }

        private void Update()
        {
            if (!isActive)
                return;

            ResolveDrive(false);
            HandleResetInput();

            if (_resetRoutine != null)
                return;

            ZoomHandle();
            HandleRotate();
            ApplyOrbit();
        }

        /// <summary>解析本帧驱动源：有 live 虚拟相机就写它，否则写主相机。</summary>
        private void ResolveDrive(bool force)
        {
            Camera camera = mainCamera != null ? mainCamera : Camera.main;
            if (camera == null)
            {
                if (!force && Time.frameCount < _nextResolveFrame)
                    return;

                _nextResolveFrame = Time.frameCount + 30;
                return;
            }

            mainCamera = camera;

            if (_brain == null)
                _brain = camera.GetComponent<CinemachineBrain>();

            ICinemachineCamera active = _brain != null ? _brain.ActiveVirtualCamera : null;
            _vcam = active as CinemachineCamera;

            Transform drive = _vcam != null ? _vcam.transform : camera.transform;
            if (!force && drive == _lastDrive)
                return;

            _drive = drive;
            _lastDrive = drive;

            if (active != null && _vcam == null)
                Log.Warning("[FocusRotationControl] 当前 live 机位不是 CinemachineCamera，位姿仍由 Cinemachine 接管 { name=" + active.Name + " }");

            _startPosition = drive.position;
            _startRotation = drive.rotation;

            if (_vcam != null)
            {
                CaptureDefaultFov(_vcam.Lens.FieldOfView);

                if (_vcam.Follow != null || _vcam.LookAt != null)
                {
                    Log.Warning("[FocusRotationControl] 虚拟相机配了 Follow/LookAt，环绕与复位对它无效 { name=" + _vcam.name + " }");
                }
            }
            else
            {
                CaptureDefaultFov(camera.fieldOfView);
            }

            if (target != null)
                InitializeOrbit();
        }

        private void InitializeOrbit()
        {
            if (target == null || _drive == null)
                return;

            float yaw;
            float pitch;
            float radius;

            if (!OrbitMath.TryFromPosition(_drive.position, target.position, out yaw, out pitch, out radius))
            {
                Log.Error("[FocusRotationControl] 相机与聚焦目标重合，无法推导环绕角 { target=" + target.name + " }");
                return;
            }

            _yaw = yaw;
            _pitch = Mathf.Clamp(pitch, bottomClamp, topClamp);
            distance = radius;
        }

        private void ApplyOrbit()
        {
            if (target == null || _drive == null)
                return;

            Vector3 position = OrbitMath.Position(target.position, _yaw, _pitch, distance);
            _drive.SetPositionAndRotation(position, OrbitMath.LookRotation(position, target.position));
        }

        private void HandleRotate()
        {
            if (target == null)
                return;

            // 新输入系统的 delta 是像素位移，按「度/像素」换算（旧 GetAxis 是归一轴，不能直接套用）。
            Vector2 pointerDelta = InputDevices.PointerDelta;
            float deltaX = pointerDelta.x * mouseSensitive * DegreesPerPixel;
            float deltaY = pointerDelta.y * mouseSensitive * DegreesPerPixel;

            if (InputDevices.RightHeld)
            {
                // WHY 不乘 deltaTime：legacy Input 的鼠标轴本身已是「本帧位移」，再乘一次会让跟手度随帧率漂移。
                _yaw += deltaX;
                _pitch = Mathf.Clamp(_pitch - deltaY, bottomClamp, topClamp);

                _yawVelocity = deltaX;
                _pitchVelocity = -deltaY;
                IsMoving = Mathf.Abs(deltaX) > 0.01f || Mathf.Abs(deltaY) > 0.01f;
                return;
            }

            float damping = 1f / Mathf.Max(inertiaTime, 0.01f);
            _yawVelocity = Mathf.Lerp(_yawVelocity, 0f, damping * Time.deltaTime);
            _pitchVelocity = Mathf.Lerp(_pitchVelocity, 0f, damping * Time.deltaTime);

            if (Mathf.Abs(_yawVelocity) <= 0.01f && Mathf.Abs(_pitchVelocity) <= 0.01f)
            {
                IsMoving = false;
                return;
            }

            _yaw += _yawVelocity;
            _pitch = Mathf.Clamp(_pitch + _pitchVelocity, bottomClamp, topClamp);
            IsMoving = true;
        }

        private void HandleResetInput()
        {
            if (!resetOnDoubleClick || !InputDevices.LeftPressed)
                return;

            float now = Time.unscaledTime;

            if (now - _lastLeftClickTime < doubleClickInterval)
            {
                _lastLeftClickTime = float.NegativeInfinity;
                StartReset();
                return;
            }

            _lastLeftClickTime = now;
        }

        private void StartReset()
        {
            if (_resetRoutine != null || target == null || _drive == null)
                return;

            _resetRoutine = StartCoroutine(ResetRoutine());
        }

        private IEnumerator ResetRoutine()
        {
            float fromYaw = _yaw;
            float fromPitch = _pitch;
            float fromDistance = distance;

            float toYaw;
            float toPitch;
            float toDistance;

            if (!OrbitMath.TryFromPosition(_startPosition, target.position, out toYaw, out toPitch, out toDistance))
            {
                _resetRoutine = null;
                yield break;
            }

            toPitch = Mathf.Clamp(toPitch, bottomClamp, topClamp);

            float elapsed = 0f;

            while (elapsed < resetDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(resetDuration, 0.01f));

                // WHY 只插值轨道参数、朝向统一由 ApplyOrbit 对准目标：位置与旋转分别插值会让目标绕出视野。
                _yaw = Mathf.LerpAngle(fromYaw, toYaw, t);
                _pitch = Mathf.Lerp(fromPitch, toPitch, t);
                distance = Mathf.Lerp(fromDistance, toDistance, t);

                ApplyOrbit();
                yield return null;
            }

            _yawVelocity = 0f;
            _pitchVelocity = 0f;
            IsMoving = false;
            _resetRoutine = null;
        }
    }
}
