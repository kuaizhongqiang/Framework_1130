using Framework.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Framework.Components.InputController
{
    /// <summary>第一人称控制器：胶囊体行走 / 跳跃 / 重力 + 只写 CameraTarget 的视角旋转。</summary>
    /// <remarks>移植自参考工程 `FirstPersonController`（MCV com.mcv.core:Runtime/InputController/FirstPersonController），
    /// 按硬约束做了三处收敛：
    /// 1) **不写虚拟相机、不写 MainCamera**：视角只写 `cameraTarget.localRotation` 与自身 `transform.Rotate`，
    ///    由 `CinemachineCamera` 的 Follow/LookAt 去跟（参考实现同此做法，见其 CameraRotation:132-152）；
    /// 2) 输入从 Input System（`PlayerInput`/`StarterAssetsInputs`）换成本工程 legacy Input；
    /// 3) 去掉冲刺输入来源与瞬移障碍检测（demo 不需要），保留速度平滑与重力，避免「一按就飞」的廉价手感。
    /// WHY 必须 `[RequireComponent(CharacterController)]`：区域判定与碰撞都依赖它，缺了就是「人穿透地板」。</remarks>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FpsInputController : InputControllerBase
    {
        [Header("移动")]
        [SerializeField, Tooltip("走路速度（米/秒）。")]
        private float moveSpeed = 4f;

        [SerializeField, Tooltip("冲刺速度（米/秒）。")]
        private float sprintSpeed = 6f;

        [SerializeField, Tooltip("加减速系数（越大越跟手）。")]
        private float speedChangeRate = 10f;

        [SerializeField, Tooltip("鼠标转头速度。")]
        private float rotationSpeed = 1f;

        [Header("跳跃与重力")]
        [SerializeField, Tooltip("跳跃高度（米）。")]
        private float jumpHeight = 1.2f;

        [SerializeField, Tooltip("重力（负值，米/秒²）。")]
        private float gravity = -15f;

        [SerializeField, Tooltip("着地检测球心相对脚底的偏移。")]
        private float groundedOffset = -0.14f;

        [SerializeField, Tooltip("着地检测球半径（应与 CharacterController 半径一致）。")]
        private float groundedRadius = 0.5f;

        [SerializeField, Tooltip("视为地面/障碍的层。")]
        private LayerMask groundLayers = ~0;

        [Header("相机")]
        [SerializeField, Tooltip("虚拟相机跟随的目标（本控制器只写它的 localRotation）。")]
        private Transform cameraTarget;

        /// <summary>鼠标灵敏度换算：每像素转多少度（新输入系统的 delta 是像素，不是归一轴）。</summary>
        private const float DegreesPerPixel = 0.12f;

        private CharacterController _controller;
        private float _pitch;
        private float _verticalVelocity = -2f;
        private float _speed;
        private bool _grounded = true;

        /// <summary>是否着地（调试与区域判定可读）。</summary>
        public bool Grounded
        {
            get { return _grounded; }
        }

        /// <summary>虚拟相机跟随目标。</summary>
        public Transform CameraTarget
        {
            get { return cameraTarget; }
        }

        /// <summary>补抓组件。</summary>
        protected override void Awake()
        {
            base.Awake();
            _controller = GetComponent<CharacterController>();
        }

        private void Update()
        {
            if (!isActive)
                return;

            GroundedCheck();
            JumpAndGravity();
            Move();
        }

        private void LateUpdate()
        {
            if (!isActive)
                return;

            CameraRotation();
        }

        /// <summary>瞬移到目标位姿（先关 CharacterController，避免位置冲突）。</summary>
        public override void Transport(Transform target)
        {
            if (target == null || _controller == null)
                return;

            _controller.enabled = false;
            transform.SetPositionAndRotation(target.position, target.rotation);
            _pitch = target.eulerAngles.x;
            _verticalVelocity = -2f;
            _controller.enabled = true;

            if (cameraTarget != null)
                cameraTarget.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            GroundedCheck();
        }

        private void GroundedCheck()
        {
            Vector3 sphere = new Vector3(transform.position.x, transform.position.y - groundedOffset, transform.position.z);
            _grounded = Physics.CheckSphere(sphere, groundedRadius, groundLayers, QueryTriggerInteraction.Ignore);
        }

        private void CameraRotation()
        {
            // 新输入系统的 delta 是「本帧像素位移」，不是旧 GetAxis 的归一轴，所以要按度/像素换算。
            Vector2 delta = InputDevices.PointerDelta;
            float lookX = delta.x * DegreesPerPixel * mouseSensitive;
            float lookY = delta.y * DegreesPerPixel * mouseSensitive;

            if (lookX == 0f && lookY == 0f)
                return;

            _pitch = ClampAngle(_pitch - lookY * rotationSpeed, bottomClamp, topClamp);

            if (cameraTarget != null)
                cameraTarget.localRotation = Quaternion.Euler(_pitch, 0f, 0f);

            transform.Rotate(Vector3.up * (lookX * rotationSpeed));
        }

        private void Move()
        {
            float horizontal = Axis(Key.D, Key.A);
            float vertical = Axis(Key.W, Key.S);

            Vector3 input = new Vector3(horizontal, 0f, vertical);
            if (input.sqrMagnitude > 1f)
                input.Normalize();

            bool sprinting = InputDevices.KeyHeld(Key.LeftShift);
            float targetSpeed = input.sqrMagnitude > 0f ? (sprinting ? sprintSpeed : moveSpeed) : 0f;

            _speed = Mathf.Lerp(_speed, targetSpeed, Time.deltaTime * speedChangeRate);

            Vector3 direction = transform.right * input.x + transform.forward * input.z;
            _controller.Move(direction * (_speed * Time.deltaTime) + Vector3.up * (_verticalVelocity * Time.deltaTime));
        }

        private static float Axis(Key positive, Key negative)
        {
            float value = 0f;
            if (InputDevices.KeyHeld(positive))
                value += 1f;
            if (InputDevices.KeyHeld(negative))
                value -= 1f;
            return value;
        }

        private void JumpAndGravity()
        {
            if (_grounded)
            {
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f;

                if (InputDevices.KeyPressed(Key.Space))
                    _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }

            if (_verticalVelocity < 53f)
                _verticalVelocity += gravity * Time.deltaTime;
        }
    }
}
