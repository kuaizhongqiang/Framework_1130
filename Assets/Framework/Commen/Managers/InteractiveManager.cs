using System.Collections;
using System.Collections.Generic;
using Framework.Common.Events;
using Framework.Interfaces;
using Framework.Objects;
using Framework.ServeBase;
using Framework.Utils;
using UnityEngine;

namespace Framework.Common.Managers
{
    /// <summary>交互管理器：唯一 3D 拾取点 + 全局交互事件 + 物体自身 Mo* 回调派发 + 鼠标静止状态 + 控制器注册表。</summary>
    /// <remarks>对齐参考实现 `GlobalInteractiveMgr.CoreDetect`（VRF Managers/GlobalInteractiveMgr.cs:110-192）的六件事，
    /// 少任何一件都会出问题：
    /// 1) `isInit` 门禁：相机没就绪不射线，否则 `Camera.main` 为空或拿到错的相机；
    /// 2) 鼠标静止且无按键时不射线（参考 :51-55）：省每帧 Raycast；代价是「物体在静止光标下移动」要等下次输入才更新，教学场景可接受；
    /// 3) 指针被界面挡住时暂停拾取（参考 :57 `ifUiBlockRayCast`）——本工程 UI 全在 web，等价物由桥调 <see cref="SetPointerBlocked"/>；
    /// 4) `InteractiveBase.IsInteractable` 过滤（参考 :117）：为 false 的物体等同没被点到，运行期可切；
    /// 5) 命中只查**命中 Collider 自身**的组件（参考 :116 `GetComponent`，不向上找父级），避免点到装饰子物体也算命中；
    /// 6) 命中/按下/抬起/双击/移动都要派发给物体自身的 `OnMo*`（参考 :124-173 的 `InvokeMo*`），否则物体高亮与业务钩子永不触发。
    /// 与参考的两处有意的差异，都写在对应代码处：`Click` 要求「按下与抬起同一物体」（否则拖拽会误触发目标上的点击步）；
    /// 双击只发事件、demo 不消费。</remarks>
    public class InteractiveManager : SingletonGlobalMgr<InteractiveManager>, IInputControllerRegistry
    {
        private const float IdleSeconds = 0.1f;
        private const float IdlePixels = 0.5f;
        private const float DoubleClickThreshold = 0.2f;
        private const float MaxRayDistance = 300f;

        // WHY 用 List 而不是 Dictionary<string, T>：控制器以「类型名」注册，同场景两台同类控制器会互相覆盖，
        // 被覆盖的那台永远收不到 SetAllActive（静默失效）。List 允许重名，按名取用时取最近注册的一台。
        private readonly List<KeyValuePair<string, IInputControllerSwitch>> _controllers =
            new List<KeyValuePair<string, IInputControllerSwitch>>();

        private Camera _camera;
        private InteractiveBase _current;
        private InteractiveBase _pressed;
        private bool _pointerBlocked;
        private bool _mouseIdle;
        private float _idleTimer;
        private float _lastClickTime = -1f;
        private Vector2 _lastPointer;
        private MouseMoveState _moveState = MouseMoveState.Idle;

        protected InteractiveManager()
        {
        }

        /// <summary>当前悬停的交互物体（供连线目标查询等使用）。</summary>
        public InteractiveBase Current
        {
            get { return _current; }
        }

        /// <summary>指针当前是否被界面挡住（web HUD 覆盖层由桥置位）。</summary>
        public bool PointerBlocked
        {
            get { return _pointerBlocked; }
        }

        /// <summary>装配输入注册表服务（`Components` 侧通过 `RuntimeServices.InputControllers` 使用）。</summary>
        protected override void Awake()
        {
            base.Awake();
            RuntimeServices.InputControllers = this;
        }

        /// <summary>退出时解绑服务。</summary>
        protected override void OnDestroy()
        {
            if (RuntimeServices.InputControllers == this)
                RuntimeServices.InputControllers = null;

            base.OnDestroy();
        }

        /// <summary>延迟初始化：等主相机可用（`CameraManager` 尚未填实，先取 `Camera.main`）。</summary>
        protected override IEnumerator DelayInit()
        {
            while (_camera == null)
            {
                _camera = Camera.main;
                yield return null;
            }

            _lastPointer = InputDevices.PointerPosition;
            isInit = true;
        }

        /// <summary>置指针遮挡状态（web HUD 面板打开 / 指针在 UI 上时由桥或宿主调用）。</summary>
        public void SetPointerBlocked(bool blocked)
        {
            _pointerBlocked = blocked;

            if (blocked)
                ClearHover();
        }

        /// <summary>注册输入控制器（同实例重复注册会被替换，不做覆盖删除）。</summary>
        public void RegisterController(string name, IInputControllerSwitch controller)
        {
            if (string.IsNullOrEmpty(name) || controller == null)
                return;

            for (int i = _controllers.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_controllers[i].Value, controller))
                    _controllers.RemoveAt(i);
            }

            _controllers.Add(new KeyValuePair<string, IInputControllerSwitch>(name, controller));
        }

        /// <summary>注销输入控制器（移除全部同名条目）。</summary>
        public void UnregisterController(string name)
        {
            if (string.IsNullOrEmpty(name))
                return;

            for (int i = _controllers.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_controllers[i].Key, name, System.StringComparison.Ordinal))
                    _controllers.RemoveAt(i);
            }
        }

        /// <summary>按名字取控制器（同名取最近注册的一台）。</summary>
        public T GetController<T>(string name) where T : class
        {
            if (string.IsNullOrEmpty(name))
                return null;

            for (int i = _controllers.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_controllers[i].Key, name, System.StringComparison.Ordinal))
                    return _controllers[i].Value as T;
            }

            return null;
        }

        /// <summary>统一开关全部控制器。</summary>
        public void SetAllActive(bool active)
        {
            for (int i = 0; i < _controllers.Count; i++)
            {
                if (_controllers[i].Value != null)
                    _controllers[i].Value.IsActive = active;
            }
        }

        /// <summary>统一开关某个控制器（同名全部生效）。</summary>
        public void SetActive(string name, bool active)
        {
            if (string.IsNullOrEmpty(name))
                return;

            for (int i = 0; i < _controllers.Count; i++)
            {
                if (string.Equals(_controllers[i].Key, name, System.StringComparison.Ordinal) && _controllers[i].Value != null)
                    _controllers[i].Value.IsActive = active;
            }
        }

        /// <summary>拾取当前指针下的交互对象（条件、桥与 UI 拖拽落点都用这里，禁止再写第二份射线）。</summary>
        public InteractiveBase PickInteractive()
        {
            Camera camera = _camera != null ? _camera : Camera.main;
            if (camera == null)
                return null;

            Ray ray = camera.ScreenPointToRay(InputDevices.PointerPosition);

            RaycastHit hit;
            if (!Physics.Raycast(ray, out hit, MaxRayDistance))
                return null;

            // WHY 只查命中物自身：参考实现同此口径（不向父级找），避免「点到装饰子物体也算命中父级」。
            InteractiveBase interactive = hit.collider.GetComponent<InteractiveBase>();

            return interactive != null && interactive.IsInteractable ? interactive : null;
        }

        private void Update()
        {
            if (!isInit)
                return;

            bool down = InputDevices.LeftPressed;
            bool up = InputDevices.LeftReleased;
            bool right = InputDevices.RightPressed;

            UpdateIdleState();

            // 静止且无按键：不射线（省每帧 Raycast；恢复移动后由下一帧自然补检测）。
            if (_mouseIdle && !down && !up && !right)
                return;

            if (_pointerBlocked)
            {
                ClearHover();
                return;
            }

            CoreDetect(down, up, right);
        }

        /// <summary>单点检测：移入移出 → 按下 → 抬起/点击/双击 → 右键 → 移动（顺序与参考一致）。</summary>
        private void CoreDetect(bool down, bool up, bool right)
        {
            InteractiveBase hit = PickInteractive();
            Vector2 delta = InputDevices.PointerDelta;

            if (hit != _current)
            {
                if (_current != null)
                {
                    _current.OnMoEnter(false);
                    Publish(_current, GlobalInteractionType.Exit, Vector2.zero);
                }

                _current = hit;

                if (_current != null)
                {
                    _current.OnMoEnter(true);
                    Publish(_current, GlobalInteractionType.Enter, Vector2.zero);
                }
            }

            if (hit == null)
            {
                // 空白处左键释放：发 Target=null 的 Click，供「点错 / 取消」类逻辑使用。
                if (up)
                {
                    Publish(null, GlobalInteractionType.Click, delta);
                    _pressed = null;
                }

                return;
            }

            if (down)
            {
                _pressed = hit;
                hit.OnMoDown(true);
                Publish(hit, GlobalInteractionType.Down, delta);
            }

            if (right)
            {
                hit.OnMoClick(true);
                Publish(hit, GlobalInteractionType.ClickRight, delta);
            }

            if (up)
            {
                hit.OnMoDown(false);
                Publish(hit, GlobalInteractionType.Up, delta);

                // WHY 要求按下与抬起在同一物体：从 A 拖到 B 松手时，B 不该被算作「被点击」——
                // 否则拖拽步与目标物体上的点击步会互相误触发（参考实现没有这道闸，因为它没有 3D 拖拽条件）。
                if (_pressed == hit)
                {
                    if (_lastClickTime >= 0f && Time.time - _lastClickTime < DoubleClickThreshold)
                    {
                        hit.OnMoDoubleClick();
                        Publish(hit, GlobalInteractionType.ClickDouble, delta);
                        _lastClickTime = -1f;
                    }
                    else
                    {
                        hit.OnMoClick(false);
                        Publish(hit, GlobalInteractionType.Click, delta);
                        _lastClickTime = Time.time;
                    }
                }
                else
                {
                    Publish(null, GlobalInteractionType.Click, delta);
                }

                _pressed = null;
            }

            if (delta.sqrMagnitude > 0f)
            {
                hit.OnMoMove(delta);
                Publish(hit, GlobalInteractionType.Move, delta);
            }
        }

        private void UpdateIdleState()
        {
            Vector2 pointer = InputDevices.PointerPosition;
            float moved = (pointer - _lastPointer).sqrMagnitude;
            _lastPointer = pointer;

            if (moved > IdlePixels * IdlePixels)
            {
                _idleTimer = 0f;
                _mouseIdle = false;
                SetMoveState(MouseMoveState.Moving);
                return;
            }

            _idleTimer += Time.unscaledDeltaTime;
            if (_idleTimer < IdleSeconds)
                return;

            _mouseIdle = true;
            SetMoveState(MouseMoveState.Idle);
        }

        private void SetMoveState(MouseMoveState state)
        {
            if (_moveState == state)
                return;

            _moveState = state;
            EventBus<MouseMoveStateEventData>.Publish(new MouseMoveStateEventData(state));
        }

        private void ClearHover()
        {
            if (_current == null)
                return;

            _current.OnMoEnter(false);
            Publish(_current, GlobalInteractionType.Exit, Vector2.zero);
            _current = null;
            _pressed = null;
        }

        private static void Publish(InteractiveBase target, GlobalInteractionType type, Vector2 delta)
        {
            GlobalInteractionEventData data = GlobalInteractionEventData.Get(target, type, delta);
            EventBus<GlobalInteractionEventData>.Publish(data);
            data.Release();
        }
    }
}
