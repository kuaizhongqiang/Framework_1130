using UnityEngine;
using UnityEngine.InputSystem;

namespace Framework.Utils
{
    /// <summary>新输入系统（Input System Package）的统一读取口：设备判空 + 量纲统一。</summary>
    /// <remarks>WHY 集中一层：`ProjectSettings` 的 Active Input Handling 切到「Input System Package (New)」后，
    /// 旧的 `UnityEngine.Input` 每次调用都会抛异常（不是返回 0），散落各处的直接调用会在运行期炸。
    /// 集中后只有这里依赖 `Mouse.current` / `Keyboard.current`，缺设备时统一退化为「无输入」而不是 NRE。
    /// 量纲说明：`Mouse.current.delta` 是**本帧像素位移**（不是旧 `GetAxis("Mouse X")` 的 -1..1 归一轴），
    /// 所以灵敏度要按「度/像素」重新标定（见各控制器的 `DegreesPerPixel`）。
    /// </remarks>
    public static class InputDevices
    {
        /// <summary>是否有鼠标设备。</summary>
        public static bool MouseAvailable
        {
            get { return Mouse.current != null; }
        }

        /// <summary>是否有键盘设备。</summary>
        public static bool KeyboardAvailable
        {
            get { return Keyboard.current != null; }
        }

        /// <summary>指针屏幕坐标（像素，左下原点）。</summary>
        public static Vector2 PointerPosition
        {
            get
            {
                Mouse mouse = Mouse.current;
                return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            }
        }

        /// <summary>本帧指针位移（像素）。</summary>
        public static Vector2 PointerDelta
        {
            get
            {
                Mouse mouse = Mouse.current;
                return mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            }
        }

        /// <summary>滚轮增量（向上为正）。</summary>
        public static float ScrollY
        {
            get
            {
                Mouse mouse = Mouse.current;
                return mouse != null ? mouse.scroll.ReadValue().y : 0f;
            }
        }

        /// <summary>左键本帧按下。</summary>
        public static bool LeftPressed
        {
            get { return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame; }
        }

        /// <summary>左键本帧抬起。</summary>
        public static bool LeftReleased
        {
            get { return Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame; }
        }

        /// <summary>左键持续按住。</summary>
        public static bool LeftHeld
        {
            get { return Mouse.current != null && Mouse.current.leftButton.isPressed; }
        }

        /// <summary>右键本帧按下。</summary>
        public static bool RightPressed
        {
            get { return Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame; }
        }

        /// <summary>右键持续按住。</summary>
        public static bool RightHeld
        {
            get { return Mouse.current != null && Mouse.current.rightButton.isPressed; }
        }

        /// <summary>某键本帧按下。</summary>
        public static bool KeyPressed(Key key)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].wasPressedThisFrame;
        }

        /// <summary>某键持续按住。</summary>
        public static bool KeyHeld(Key key)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].isPressed;
        }
    }
}
