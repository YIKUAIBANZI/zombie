using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace TownProto
{
    /// <summary>
    /// 键鼠读取的薄封装。项目设置里无论选新 Input System、旧 Input Manager 还是 Both 都能编译运行：
    /// 开了新输入系统就走新 API，否则走旧 Input 类。键位集中在这里，改键只改这一个文件。
    /// </summary>
    public static class ProtoInput
    {
#if ENABLE_INPUT_SYSTEM
        static Keyboard K => Keyboard.current;
        static Mouse M => Mouse.current;

        public static Vector2 Move
        {
            get
            {
                if (K == null) return Vector2.zero;
                float x = (K.dKey.isPressed ? 1f : 0f) - (K.aKey.isPressed ? 1f : 0f);
                float y = (K.wKey.isPressed ? 1f : 0f) - (K.sKey.isPressed ? 1f : 0f);
                return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            }
        }

        /// <summary>鼠标位移，单位约为像素。</summary>
        public static Vector2 Look => M == null ? Vector2.zero : M.delta.ReadValue();
        public static float Scroll => M == null ? 0f : M.scroll.ReadValue().y;

        public static bool Run => K != null && K.leftShiftKey.isPressed;
        public static bool JumpDown => K != null && K.spaceKey.wasPressedThisFrame;
        public static bool InteractDown => K != null && K.eKey.wasPressedThisFrame;
        public static bool EscapeDown => K != null && K.escapeKey.wasPressedThisFrame;
        public static bool HelpDown => K != null && (K.hKey.wasPressedThisFrame || K.f1Key.wasPressedThisFrame);

        public static bool UseDown => M != null && M.leftButton.wasPressedThisFrame;
        public static bool UseHeld => M != null && M.leftButton.isPressed;
        public static bool UseUp => M != null && M.leftButton.wasReleasedThisFrame;

        public static bool AltDown => M != null && M.rightButton.wasPressedThisFrame;
        public static bool AltHeld => M != null && M.rightButton.isPressed;
        public static bool AltUp => M != null && M.rightButton.wasReleasedThisFrame;
#else
        public static Vector2 Move
        {
            get
            {
                float x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
                float y = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
                return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
            }
        }

        // 旧输入的 Mouse X/Y 默认乘了 0.1，这里乘回 10，和新输入系统的像素位移大致对齐。
        public static Vector2 Look => new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
        public static float Scroll => Input.mouseScrollDelta.y;

        public static bool Run => Input.GetKey(KeyCode.LeftShift);
        public static bool JumpDown => Input.GetKeyDown(KeyCode.Space);
        public static bool InteractDown => Input.GetKeyDown(KeyCode.E);
        public static bool EscapeDown => Input.GetKeyDown(KeyCode.Escape);
        public static bool HelpDown => Input.GetKeyDown(KeyCode.H) || Input.GetKeyDown(KeyCode.F1);

        public static bool UseDown => Input.GetMouseButtonDown(0);
        public static bool UseHeld => Input.GetMouseButton(0);
        public static bool UseUp => Input.GetMouseButtonUp(0);

        public static bool AltDown => Input.GetMouseButtonDown(1);
        public static bool AltHeld => Input.GetMouseButton(1);
        public static bool AltUp => Input.GetMouseButtonUp(1);
#endif
    }
}
