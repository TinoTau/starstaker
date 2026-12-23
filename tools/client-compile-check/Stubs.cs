// 只为在云端检查客户端代码能不能编译：UnityEngine.InputSystem 里用到的那几样的空壳。
using UnityEngine;
namespace UnityEngine.InputSystem
{
    public class ButtonControl { public bool isPressed; public bool wasPressedThisFrame; public bool wasReleasedThisFrame; public float ReadValue() { return 0f; } }
    public class KeyControl : ButtonControl { }
    public class Vector2Control { public Vector2 ReadValue() { return default(Vector2); } public AxisControl x, y; }
    public class AxisControl { public float ReadValue() { return 0f; } }
    public class IntegerControl { public int ReadValue() { return 0; } }
    public class TouchControl { public ButtonControl press; public IntegerControl touchId; public Vector2Control position, delta; }
    public class Touchscreen { public static Touchscreen current; public System.Collections.Generic.List<TouchControl> touches; public TouchControl primaryTouch; }
    public class Pointer { public static Pointer current; public ButtonControl press; public Vector2Control position; }
    public class DpadControl { public ButtonControl up, down, left, right; }
    public class Gamepad { public static Gamepad current; public ButtonControl buttonEast, buttonSouth, buttonWest, buttonNorth, leftStickButton, rightStickButton, startButton, selectButton, leftShoulder, rightShoulder, leftTrigger, rightTrigger; public DpadControl dpad; public Vector2Control leftStick, rightStick; }
    public class Mouse { public static Mouse current; public ButtonControl leftButton, rightButton, middleButton; public Vector2Control position, delta, scroll; }
    public class Keyboard
    {
        public static Keyboard current; public void SetIMEEnabled(bool on) { }
        public KeyControl wKey, aKey, sKey, dKey, qKey, eKey, rKey, fKey, bKey, vKey, iKey, tabKey, spaceKey, leftShiftKey, rightShiftKey, escapeKey, enterKey, deleteKey, leftCtrlKey, leftAltKey, cKey, xKey, zKey, gKey, hKey, tKey, mKey, nKey, pKey, kKey, lKey, oKey, uKey, yKey, jKey;
        public KeyControl digit0Key, digit1Key, digit2Key, digit3Key, digit4Key, digit5Key, digit6Key, digit7Key, digit8Key, digit9Key, f1Key, f2Key, f3Key, f4Key, f5Key, upArrowKey, downArrowKey, leftArrowKey, rightArrowKey, backquoteKey, minusKey, equalsKey, numpadEnterKey, backspaceKey, leftBracketKey, rightBracketKey;
        public ButtonControl anyKey;
    }
}
