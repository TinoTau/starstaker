// 休闲街的操作（STN-R61，2026-12-20：“休闲街的小游戏也需要考虑触屏和手柄的操作，尽量改，哪怕改成两三个需要按的功能键都可以，快捷键方面最多使用方向键来完成游戏，减少学习成本”）：
//   方向：键盘方向键（WASD 一样）、手柄左摇杆或十字键、屏幕左下的四个方向键（按住在街上走，点一下是一步操作）；
//   功能键只有三个，都在屏幕右下：确定（空格或回车、手柄 ○）、返回（Esc、手柄 ×）、视角（手柄 △；只在街上）。
//   每个小游戏只用方向和“确定”；离开场所用“返回”。原来的 E、Q、V、H、S、X、G、1 到 6 都拿掉了。
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp
    {
        struct Pad { public bool Left, Right, Up, Down, Ok, Back, View; public Vector2 Move; }
        Pad pad;                                   // 这一帧的操作：Update 开头读一次，各个小游戏都看它
        int tapDir = -1; bool tapOk, tapBack, tapView; Vector2 holdMove;   // 屏幕上的键（OnGUI 里点到的）：下一帧算进去
        Vector2 lastStick;

        Pad ReadPad()
        {
            var kb = HostTyping != null && HostTyping() ? null : Keyboard.current;   // 在聊天框里打字：键盘不归这里
            var gp = Gamepad.current; var p = new Pad();
            Vector2 stick = gp != null ? gp.leftStick.ReadValue() : Vector2.zero;
            const float Edge = 0.6f;   // 摇杆推过这么多算“按了一下方向”
            bool sl = stick.x < -Edge && lastStick.x >= -Edge, sr = stick.x > Edge && lastStick.x <= Edge, su = stick.y > Edge && lastStick.y <= Edge, sd = stick.y < -Edge && lastStick.y >= -Edge;
            lastStick = stick;
            p.Left = (kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame)) || (gp != null && gp.dpad.left.wasPressedThisFrame) || sl || tapDir == 0;
            p.Right = (kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame)) || (gp != null && gp.dpad.right.wasPressedThisFrame) || sr || tapDir == 1;
            p.Up = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame)) || (gp != null && gp.dpad.up.wasPressedThisFrame) || su || tapDir == 2;
            p.Down = (kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame)) || (gp != null && gp.dpad.down.wasPressedThisFrame) || sd || tapDir == 3;
            p.Ok = (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) || (gp != null && gp.buttonEast.wasPressedThisFrame) || tapOk;
            p.Back = (kb != null && kb.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonSouth.wasPressedThisFrame) || tapBack;
            p.View = (gp != null && gp.buttonNorth.wasPressedThisFrame) || tapView;
            // 走路：按住的方向
            Vector2 m = stick.sqrMagnitude > 0.04f ? stick : holdMove;
            if (kb != null)
            {
                m.x += (kb.rightArrowKey.isPressed || kb.dKey.isPressed ? 1f : 0f) - (kb.leftArrowKey.isPressed || kb.aKey.isPressed ? 1f : 0f);
                m.y += (kb.upArrowKey.isPressed || kb.wKey.isPressed ? 1f : 0f) - (kb.downArrowKey.isPressed || kb.sKey.isPressed ? 1f : 0f);
            }
            if (gp != null) m += new Vector2((gp.dpad.right.isPressed ? 1f : 0f) - (gp.dpad.left.isPressed ? 1f : 0f), (gp.dpad.up.isPressed ? 1f : 0f) - (gp.dpad.down.isPressed ? 1f : 0f));
            p.Move = Vector2.ClampMagnitude(m, 1f);
            tapDir = -1; tapOk = tapBack = tapView = false; holdMove = Vector2.zero;
            return p;
        }

        /// <summary>
        /// 屏幕上的键（触屏点、鼠标点）：左下四个方向，右下“确定”“返回”，在街上多一个“视角”。下面一行写键盘和手柄的键。
        /// 方向键用 RepeatButton：按住就一直算按着（街上走路），刚按下的那一下也算一下方向（小游戏）。
        /// </summary>
        void PadGui(float w, float h)
        {
            if (entering >= 0) return;
            const float S = 56f, G = 6f;
            float x0 = 14f, y0 = h - (S * 3f + G * 2f) - 70f;   // 左下，让开“回空间站”那个键
            string[] arrows = { "←", "→", "↑", "↓" };
            Rect[] at = { new Rect(x0, y0 + S + G, S, S), new Rect(x0 + 2f * (S + G), y0 + S + G, S, S), new Rect(x0 + S + G, y0, S, S), new Rect(x0 + S + G, y0 + 2f * (S + G), S, S) };
            Vector2[] dirs = { Vector2.left, Vector2.right, Vector2.up, Vector2.down };
            for (int k = 0; k < 4; k++)
            {
                bool held = GUI.RepeatButton(at[k], arrows[k]);
                if (Event.current.type != EventType.Repaint) continue;   // 一帧只按画的那一次算
                if (held) { holdMove += dirs[k]; if (!padHeld[k]) tapDir = k; }   // 刚按下的那一帧也算按了一下这个方向
                padHeld[k] = held;
            }
            float bx = w - 150f, by = h - 70f;
            if (GUI.Button(new Rect(bx, by - 120f, 130f, 52f), "确定\n空格 / ○")) tapOk = true;
            if (GUI.Button(new Rect(bx, by - 60f, 130f, 52f), "返回\nEsc / ×")) tapBack = true;
            if (inside < 0 && GUI.Button(new Rect(bx - 140f, by - 60f, 130f, 52f), "视角\n△")) tapView = true;
        }
        readonly bool[] padHeld = new bool[4];
        // 小游戏里用方向挑的那一格：黑市鉴宝（6 处加最后一格“真品”）、电影院（框住的座位）
        const int MarketChoices = 7;
        int marketSel, cineSel;
    }
}
