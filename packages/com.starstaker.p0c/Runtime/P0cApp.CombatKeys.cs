// 客户端：四个战斗功能键——闪避、重击、副武器、血瓶（STN-R115）。成员：CombatKeyName、CombatKeyAt、CombatKeyClick、CombatRowTop、ReadCombatKeys、DrawCombatKeys
// 一张表管到底：键盘键、屏幕上的四个按钮（鼠标和触屏是同一组、同一位置、写着同样的键名）、底部格子上写的键名都从这里来。
// 键盘键围着 WASD：闪避 Q、重击 E、副武器 F、血瓶 R。飞行的升降原来在 Q、E 上，挪到空格（升）、左 Shift（降）（P0cApp.Input.cs）。
using UnityEngine;
using UnityEngine.InputSystem;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const int CkDodge = 0, CkHeavy = 1, CkSecondary = 2, CkFlask = 3, CombatKeyCount = 4;
        static readonly string[] CombatKeyNames = { "Q", "E", "F", "R" };   // 和下面 CombatKeyControl 一一对应

        static bool CombatKeyControl(Keyboard kb, int k)
        {
            switch (k)
            {
                case CkDodge: return kb.qKey.isPressed;
                case CkHeavy: return kb.eKey.isPressed;
                case CkSecondary: return kb.fKey.isPressed;
                default: return kb.rKey.isPressed;
            }
        }

        /// <summary>写在格子、按钮上的键名。</summary>
        static string CombatKeyName(int k) { return CombatKeyNames[k]; }

        string CombatKeyTitle(int k)
        {
            switch (k)
            {
                case CkDodge: return T("DODGE", "闪避");
                case CkHeavy: return T("HEAVY", "重击");
                case CkSecondary: return T("2ND", "副武器");
                default: return T("FLASK", "血瓶");
            }
        }

        // 四个键排成一行贴在右下角（Unity 第十七次查看：原来触屏那四个位置压住了护盾条、底部的格子和小地图）：
        // 从右往左是闪避、重击、副武器、血瓶（闪避离右手拇指最近）；整行放在底部正中那条护盾条、格子的右边，键的大小按那一段空当来（界面单位 44 到 64）。
        // 小地图、按键提示框摆在这一行上面（P0cApp.Hud.cs，CombatRowTop）。
        const float CombatGap = 6f;
        static float CombatKeySize(float w) { float barRight = w * 0.5f + 308f; return Mathf.Clamp((w - 12f - barRight - 3f * CombatGap) / 4f, 44f, 64f); }
        /// <summary>这一行的上沿（界面坐标）。</summary>
        static float CombatRowTop(float w, float h) { return h - 12f - CombatKeySize(w); }

        /// <summary>按钮的位置（屏幕坐标，原点左下；鼠标、触屏的点和画都按它）。没画的键不占位：后面的往右靠（Unity 第二十一次查看：没带副武器时空着一格）。</summary>
        Rect CombatKeyRect(int k)
        {
            float sc = GuiScale, w = Screen.width / sc, h = Screen.height / sc, s = CombatKeySize(w);
            int at = 0; for (int j = 0; j < k; j++) if (CombatKeyShown(j)) at++;
            var g = new Rect(w - 12f - (at + 1) * s - at * CombatGap, h - 12f - s, s, s);   // 界面坐标
            return new Rect(g.x * sc, Screen.height - g.yMax * sc, g.width * sc, g.height * sc);
        }

        /// <summary>这个按钮现在画不画、点不点得到（鼠标和触屏同一条）：闪避哪里都有；重击不在空间站里；副武器要身上带着一种；血瓶要开了局内成长。</summary>
        bool CombatKeyShown(int k)
        {
            if (core.Entity < 0 || core.Rules == null || gearOpen || StationUiOpen) return false;
            if (k == CkDodge) return true;
            if (InStation) return false;
            if (k == CkHeavy) return true;
            if (!core.Rules.Growth.Enabled) return false;
            return k == CkFlask || (core.Growth.Seen && core.Growth.Own && core.Growth.SecKind >= 0);
        }

        int CombatKeyAt(Vector2 p) { for (int k = 0; k < CombatKeyCount; k++) if (CombatKeyShown(k) && CombatKeyRect(k).Contains(p)) return k; return -1; }

        readonly int[] ckTouch = { -1, -1, -1, -1 };          // 按着这个键的那根手指
        readonly bool[] ckTouchSeen = new bool[CombatKeyCount];
        readonly bool[] ckHeld = new bool[CombatKeyCount];     // 上一帧按着没有（闪避只认按下那一下）
        int ckMouse = -1;                                      // 鼠标左键按在哪个键上（按住期间不变）
        bool ckMouseFresh;                                     // 刚接到按下：下一次读输入至少算按着一次（按下又马上松开的一下点击也算）

        /// <summary>鼠标点屏幕上的战斗键（ScreenKeyClick 里按界面的按下事件接：每帧问“这一帧按下没有”会漏，Unity 查看 r533）。接到了返回真。</summary>
        bool CombatKeyClick(Vector2 screen) { int k = CombatKeyAt(screen); if (k < 0) return false; ckMouse = k; ckMouseFresh = true; guiPressAt = Time.unscaledTime; tapShot = false; return true; }   // 这一下归按钮：松开前后都不开枪（Unity 第十九次查看：点闪避键开了一枪）

        /// <summary>每帧一次（ReadInput 开头）：松开左键就放掉。</summary>
        void TrackCombatMouse(Mouse mouse)
        {
            if (touchUi || mouse == null) { ckMouse = -1; ckMouseFresh = false; return; }
            if (ckMouseFresh) ckMouseFresh = false;
            else if (!mouse.leftButton.isPressed) ckMouse = -1;
        }

        /// <summary>触屏：这根手指刚按下，落在某个键上就归这个键（ReadTouch 里调）。</summary>
        bool CombatTouchBegan(int id, Vector2 p) { int k = CombatKeyAt(p); if (k < 0) return false; ckTouch[k] = id; return true; }
        /// <summary>触屏：这根手指是不是按着某个键。</summary>
        bool CombatTouchHeld(int id) { for (int k = 0; k < CombatKeyCount; k++) if (ckTouch[k] == id) { ckTouchSeen[k] = true; return true; } return false; }
        /// <summary>触屏读完一帧：松开了的手指放掉；没读触屏（指挥模式、不是触屏）就全放掉。</summary>
        void CombatTouchEnd(bool read) { for (int k = 0; k < CombatKeyCount; k++) { if (!read || !ckTouchSeen[k]) ckTouch[k] = -1; ckTouchSeen[k] = false; } }

        /// <summary>每帧一次（键盘、触屏都读完以后）：键盘、鼠标按住屏幕键、触屏按住屏幕键，合成“按着没有”，交给模拟。
        /// 闪避是按下那一下；重击、副武器、血瓶按住就一直按着。正在往输入框里打字时字母不算。</summary>
        void ReadCombatKeys(Keyboard kb, bool commanding, bool choosing)
        {
            bool typing = GUIUtility.keyboardControl != 0;
            for (int k = 0; k < CombatKeyCount; k++)
            {
                bool held = (kb != null && !typing && CombatKeyControl(kb, k)) || ckMouse == k || ckTouch[k] >= 0;
                bool down = held && !ckHeld[k];
                ckHeld[k] = held;
                if (!held || core.Entity < 0 || core.Rules == null) continue;
                switch (k)
                {
                    case CkDodge: if (down) dodgeLatch = true; break;
                    case CkHeavy:
                        bool arc = core.Rules.Weapons[core.Rules.UnitDefAt(core.Unit).Weapon].ArcGravity > 0f;   // 榴弹炮没有重击
                        if (!arc && !HandsBusy(commanding, choosing)) inButtons |= InputCmd.Heavy;
                        break;
                    case CkSecondary: if (core.Rules.Growth.Enabled) inButtons |= InputCmd.Secondary; break;   // 朝瞄准方向
                    default:
                        if (!core.Rules.Growth.Enabled) break;
                        inButtons |= InputCmd.Flask;   // 血瓶（EQP-33）
                        if (down && core.Shield >= core.OwnMaxShield) Notice(T("shield is full", "护盾值已满"), 2.5f);   // 满护盾不喝（EQP-51，PlayerMotor.GateFlask）：说一声（STN-R122.4）；画面正中写 2.5 秒（STN-R123.2：消息栏里只看到约 1 秒）
                        break;
                }
            }
        }

        /// <summary>
        /// 重击的前摇：在角色身边画一条很快走满的读条（STN-R122.6“重击的前摇给个快速读条就好，之后美术上给出动画”）。和蓄力条同一处、同一个样子；
        /// 蓄力武器的蓄力本身就是前摇，那时画的是蓄力条，这里不画。
        /// </summary>
        void HeavyWindupBar(float cx, float cy)
        {
            var c = core; if (c.Entity < 0 || !c.Alive || !c.Predicted.WindHeavy || c.Predicted.WindLeft <= 0) return;
            var hw = c.Rules.Weapons[c.Rules.UnitDefAt(c.Unit).Weapon];
            if (hw.ChargeMaxSec > 0f || hw.HeavyWindupSec <= 0f) return;
            float total = Mathf.Max(1f, Mathf.Ceil(hw.HeavyWindupSec * c.Rules.TickHz)), f01 = Mathf.Clamp01(1f - c.Predicted.WindLeft / total);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(cx - 61f, cy + 43f, 122f, 10f), Texture2D.whiteTexture);
            GUI.color = ClayAmber; GUI.DrawTexture(new Rect(cx - 60f, cy + 44f, 120f * f01, 8f), Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>
        /// 键上跟着名字写的状态（STN-R120.2：底部格子里的闪避、副武器、血瓶并到这里）：闪避冷却几秒、副武器剩几次或几秒后回一次、血瓶剩几次；重击不写。
        /// ready 是 false 时键画灰一些。
        /// </summary>
        string CombatKeyState(int k, out bool ready)
        {
            ready = true; int hz = core.Rules.TickHz; var g = core.Growth;
            switch (k)
            {
                case CkDodge: { int cd = core.Predicted.DodgeCd; ready = cd <= 0; return ready ? "" : (cd / (float)hz).ToString("F1"); }
                case CkSecondary:
                    if (g.SecKind < 0) return "";
                    ready = g.Charges > 0;
                    if (!ready && g.ReadyTicks > 0) return Mathf.CeilToInt(g.ReadyTicks / (float)hz) + "s";
                    return g.Charges + "/" + core.Rules.Equip.Capacity(core.Rules.Growth.Capacity((SecondaryKind)g.SecKind), g.Attrs != null ? g.Attrs[Attr.ChargeCount] : 0);
                case CkFlask: ready = core.Predicted.FlaskCharges > 0 && core.Predicted.FlaskLeft <= 0; return core.Predicted.FlaskCharges + "/" + core.Rules.Growth.Flask.Charges;
                default: return "";
            }
        }

        /// <summary>画四个键（鼠标、触屏同一组），和别的功能键同一个样子（KeyButton）：上一行是用途，下一行是键盘键（触屏不写；重击写“按住”）。</summary>
        void DrawCombatKeys(float w, float h)
        {
            ClayStyles();
            for (int k = 0; k < CombatKeyCount; k++)
            {
                if (!CombatKeyShown(k)) continue;
                string key = touchUi ? "" : CombatKeyNames[k];
                if (k == CkHeavy && CombatKeySize(w) >= 56f) key = T("hold ", "按住 ") + key;   // 键小了（画面窄）只写键名（Unity 第二十二次查看：“按住 E”超出了键）
                bool ready; string state = CombatKeyState(k, out ready);
                var old = GUI.color; if (!ready) GUI.color = ClayOff;   // 冷却中、用光了：灰一些
                if (ckHeld[k]) GUI.color = ClayAmber;   // 按着（键盘、鼠标、触屏）：涂黄，看得出这一下按上了（STN-R120.4：按住 E 看不出有没有重击）
                KeyButton(CombatKeyRect(k), GuiScale, CombatKeyTitle(k), state.Length > 0 ? (state + " " + key).Trim() : key);   // 状态和键写在第二行：键窄时名字不折行、不压上边框（Unity 第二十四次查看）
                GUI.color = old;
            }
        }
    }
}
