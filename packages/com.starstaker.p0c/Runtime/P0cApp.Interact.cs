// 交互键（TPL-R136“G统一为交互键，触屏里有需要按G的地方都给一个功能键的图标就好，具体图标内容根据实际功能来定，先给个简单图案，后期统一美术风格以后再换”）。
// 键盘的 G 和触屏上的功能键是同一下（InteractPressed）：空间站的功能物件、产区的停车场、产区里停着的运输船和港口、自己产区的指挥室里开 PvE、
// 指挥室的储物箱和传送门、占领时往船里投素材，都认它。功能键只在跟前有东西可用的时候出现，上面写的是这一下会做什么（先用英文短词占位）。
// TPL-R171（2026-12-20）：互动键出现在跟前那件东西（NPC）上，三种操作方式都看得到——触屏用手点；手柄按圆圈（○，东边那个键）；键鼠用鼠标点或者按 G。
//   背包键贴在屏幕右侧常驻：触屏用手点；手柄按 + 那个小键（Start）；键鼠用 C 键或者鼠标点。打开的就是装备界面（GearUi.cs，在储物箱旁同时开仓库页）。
//   战斗用的键（闪避、副武器、血瓶）不动。
// TPL-R172（2026-12-20）：在互动距离内，互动键挂在那件东西中间靠下一些，明显但不太大、不完全盖住它；离开互动距离就挂在它头顶（只看得见、不能按）。
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool interactTap;   // 触屏的功能键按了一下：下一次读输入时当作按了一下 G

        /// <summary>这一帧算不算按了交互键：键盘的 G，或者触屏的功能键。每帧读输入时问一次（问过就清掉触屏的那一下）。</summary>
        bool InteractPressed(Keyboard kb)
        {
            bool g = (kb != null && kb.gKey.wasPressedThisFrame) || (Pad != null && Pad.buttonEast.wasPressedThisFrame) || interactTap;
            interactTap = false;
            return g;
        }
        static bool EscPressed(Keyboard kb) { return kb != null && kb.escapeKey.wasPressedThisFrame; }

        /// <summary>触屏功能键上写什么；跟前没有能用的东西是空的（不画、不接）。次序和 ReadInput 里接交互键的次序一样。</summary>
        string InteractIcon
        {
            get
            {
                if (phase != Phase.Playing || core.Rules == null || core.Entity < 0) return "";
                if (InStation) return Assembling ? "" : StationIcon;   // 拼着的时候台子上的互动键压在零件库上：不画（屏幕上有“不拼了”，手柄 ○ 照样是交互键）
                if (Assembling) return "";   // 拼着的时候：屏幕上有“不拼了”
                if (parkingOpen || AtParking) return "CARS";
                if (CameByShip && (zoneShipOpen || AtZoneShip || AtZonePort)) return "SHIP";
                if (CameByShip && (zonePveOpen || zonePvpOpen || zoneDeskHere || CanStartPveHere)) return "CMD";   // 指挥室菜单：开 PvE、管理这个产区
                if (InCommandRoom) return CommandHint() != null ? "USE" : "";   // 储物箱：投素材；传送门：传送
                if (AtClaimShip) return "PUT";
                return "";
            }
        }
        static Gamepad Pad { get { return Gamepad.current; } }

        /// <summary>这一帧算不算按了背包键：键盘的 C、手柄的 +（触屏和鼠标点屏幕上的背包键另算，ScreenKeys、ReadTouch）。开产区 PvE 的面板里 C 是选人数，那时不算。</summary>
        bool BagPressed(Keyboard kb)
        {
            if (!BagKeyShown) return false;
            return (kb != null && kb.cKey.wasPressedThisFrame && !zonePveOpen) || (Pad != null && Pad.startButton.wasPressedThisFrame);
        }
        /// <summary>窗口窄，开着的大面板（背包加仓库 980 宽、拍卖行这些）伸到右边那一列功能键下面：键先收起来，关面板用面板上的“关上”（Unity 第三十一次查看：键压住了仓库最右一列）。</summary>
        bool SideKeysAway { get { return LevelBuilding /* 拼关卡时画面就是关卡，键盖着的零件点不到（Unity 第三十二次查看） */ || (gearOpen || StationPanelOpen) && Screen.width * 0.5f + 490f * GuiScale > GearRect.x; } }
        /// <summary>有没有背包可开（键盘、手柄的键也看它）；屏幕上的键画不画是 BagKeyDrawn。</summary>
        bool BagKeyDrawn { get { return BagKeyShown && !SideKeysAway; } }
        bool BagKeyShown { get { return phase == Phase.Playing && core.Rules != null && core.Rules.Growth.Enabled && core.Entity >= 0; } }
        /// <summary>账号键（设密码、账号名、改昵称、退出）：屏幕右侧常驻，在背包键下面（TPL-R171“一般就在屏幕右侧常驻”）。</summary>
        bool AccountKeyShown { get { return phase == Phase.Playing && me != null && !SideKeysAway; } }
        Rect AccountRect { get { Rect bag = GearRect; return new Rect(bag.x, bag.yMax + bag.height * 0.25f, bag.width, bag.height); } }   // 屏幕坐标原点在左下：往上是加

        const float HintReach = StationProps.Reach * 3f;   // 离功能物件多近就看得见它的互动键（挂在头顶、不能按）：Claude 先定 3 倍互动距离

        /// <summary>
        /// 互动键的位置（屏幕坐标，原点左下；TPL-R172）：在互动距离内挂在那件东西中间靠下一点；不在互动距离内（只看得见）挂在它头顶。
        /// 大小：明显但不盖住那件东西——不超过它在屏幕上高度的一半。那件东西在镜头后面时贴在背包键上方。
        /// </summary>
        Rect KeyRectAt(bool inReach, string icon)
        {
            // 最小放得下两行字（用途、键）：俯视时物件在屏幕上很小，缩得比字还小就看不清了（Unity 查看 r532）。宽度跟着字数
            float ui = GuiScale, most = Screen.height * (touchUi ? 0.09f : 0.06f), least = 44f * ui;
            float s = Mathf.Max(least, most);
            Vector3 low, head, foot;
            if (cam == null || view == null || !KeySpot(inReach, out low, out head, out foot)) return BehindRect(s, icon);
            Vector3 a = cam.WorldToScreenPoint(inReach ? low : head), top = cam.WorldToScreenPoint(head), bottom = cam.WorldToScreenPoint(foot);
            if (a.z <= 0f) return BehindRect(s, icon);
            if (top.z > 0f && bottom.z > 0f) s = Mathf.Clamp(Mathf.Abs(top.y - bottom.y) * 0.5f, least, s);   // 不盖住那件东西，但不小于两行字
            float wide = Mathf.Max(s, KeyTextWidth(icon) * ui);
            float y = inReach ? a.y - s * 0.5f : a.y;   // 跟前：中心在中间靠下那一点；头顶：底边贴着头顶
            return OffScreenKeys(new Rect(Mathf.Clamp(a.x - wide * 0.5f, 0f, Screen.width - wide), Mathf.Clamp(y, 0f, Screen.height - s), wide, s));
        }
        /// <summary>
        /// 挂在东西上的互动键不压屏幕上常驻的键（STN-R120.4；Unity 第二十一次查看：空间站里“ZONE G”压住了右下的“闪避 Q”）：
        /// 碰到右下那一行战斗键就抬到那一行上面，碰到右边那一列（账号、背包、好友）就挪到它左边。
        /// </summary>
        Rect OffScreenKeys(Rect r)
        {
            for (int k = 0; k < CombatKeyCount; k++)
                if (CombatKeyShown(k) && CombatKeyRect(k).Overlaps(r)) { r.y = CombatKeyRect(k).yMax + 6f * GuiScale; break; }
            if ((BagKeyDrawn && GearRect.Overlaps(r)) || (AccountKeyShown && AccountRect.Overlaps(r)) || (FriendsKeyShown && FriendsRect.Overlaps(r))) r.x = GearRect.x - r.width - 6f * GuiScale;
            return r;
        }
        Rect BehindRect(float s, string icon) { Rect bag = GearRect; float wide = Mathf.Max(s, KeyTextWidth(icon) * GuiScale); return new Rect(Screen.width - wide - s * 0.3f, bag.yMax + s * 0.3f, wide, s); }
        static float KeyTextWidth(string text) { return 11f * text.Length + 14f; }   // 界面单位：一个字母约 11（占位的英文短词；换图标以后去掉）
        /// <summary>互动距离内那个互动键的位置（触屏在 ReadTouch 里用它接）。</summary>
        Rect InteractRect { get { return KeyRectAt(true, InteractIcon); } }

        /// <summary>
        /// 互动键这一下画不画、接不接：跟前有东西可用，而且没开着面板（开着面板时键压在面板的按钮上，Unity 查看 r532；关面板用面板自己的关、Esc 或 G）。抬着没粘地的建筑时也不画：键压在“粘到地上”那一排上（Unity 第三十次查看），先放下再上船。
        /// </summary>
        bool InteractKeyShown { get { return InteractIcon.Length > 0 && !AnyPanelOpen && !LooseCarrying && !Trading; } }
        bool AnyPanelOpen { get { return StationPanelOpen || gearOpen || accountPanel || friendsPanel || stationLeaveOpen || parkingOpen || zoneShipOpen || zonePveOpen || zonePvpOpen || zoneDeskHere || mapOpen; } }

        /// <summary>
        /// 鼠标点屏幕上的功能键（键鼠模式；触屏在 ReadTouch 里接）：OnGUI 一开头、别的界面还没画的时候按鼠标按下的那个事件判断。
        /// 画在最后的界面按钮在背包键下半截接不到（Unity 查看 r532：前面画的别的控件先吃了这一下）；改成每帧问一次“这一帧按下没有”又常常漏掉
        /// （Unity 查看 r533：二十下只接到四下）——事件一下只来一次，不会漏。接到了就把事件用掉：不再给别的界面，也不算开枪（NoteGuiPress）。
        /// </summary>
        void ScreenKeyClick(Event e)
        {
            if (touchUi || e.type != EventType.MouseDown || e.button != 0) return;
            Vector2 p = new Vector2(e.mousePosition.x, Screen.height - e.mousePosition.y); bool hit = true;   // 还没设 GUI.matrix：事件里是屏幕像素、原点左上
            int hint = InteractKeyShown ? -1 : HintProp();
            if (InteractKeyShown && InteractRect.Contains(p)) interactTap = true;
            else if (hint >= 0 && KeyRectAt(false, HintIcon(hint)).Contains(p)) { }   // 淡键：不能按，也不开枪
            else if (BagKeyDrawn && GearRect.Contains(p)) gearOpen = !gearOpen;
            else if (AccountKeyShown && AccountRect.Contains(p)) accountPanel = !accountPanel;
            else if (FriendsKeyShown && FriendsRect.Contains(p)) { friendsPanel = !friendsPanel; frRefreshAt = 0f; }
            else if (CombatKeyClick(p)) { }   // 闪避、重击、副武器、血瓶（P0cApp.CombatKeys.cs）：按住期间算按着，不开枪
            else hit = false;
            if (hit) e.Use();
        }

        /// <summary>
        /// 互动键挂的那件东西：脚下、中间靠下（三成五高）、头顶三点（世界坐标）。次序和 InteractIcon 一样。inReach 是 false 时只看空间站里看得见的那一件（HintProp）。
        /// 空间站的功能物件、停车场的车位、自己的运输船、指挥室的储物箱照它们的位置和高度；港口、传送门、开 PvE、占领时的船先挂在自己身上（Claude 先定，以后接）。
        /// </summary>
        bool KeySpot(bool inReach, out Vector3 low, out Vector3 head, out Vector3 foot)
        {
            var me = core.Predicted; Vec2 p = me.Pos; float bottom = 0f, top = 1.8f;
            int prop = inReach ? (InStation ? StationNear : -1) : HintProp();
            if (!inReach && prop < 0) { low = head = foot = Vector3.zero; return false; }
            if (prop >= 0) { var it = StationProps.All[prop]; p = it.Centre; bottom = it.Lift; top = it.Lift + it.Height; }
            else if (!InStation && (parkingOpen || AtParking) && parkSpotOk) { p = parkSpot.Centre; top = 1.2f; }
            else if (!InStation && CameByShip && AtZoneShip) { p = MyShip.Pos; top = 4f; }
            else if (!InStation && InCommandRoom && Vec2.DistSq(me.Pos, core.Terrain.CommandBox(CommandHere)) <= core.Rules.Pve.Fort.Command.BoxReach * core.Rules.Pve.Fort.Command.BoxReach) { p = core.Terrain.CommandBox(CommandHere); top = 1f; }
            foot = view.ToWorld(me.Room, new Vector3(p.X, me.Y + bottom, p.Z));
            low = view.ToWorld(me.Room, new Vector3(p.X, me.Y + bottom + (top - bottom) * 0.35f, p.Z));
            head = view.ToWorld(me.Room, new Vector3(p.X, me.Y + top + 0.3f, p.Z));
            return true;
        }

        /// <summary>空间站里不在互动距离内、但看得见互动键的那一件功能物件（HintReach 内最近的、此刻用得了的）；没有是 -1。</summary>
        int HintProp()
        {
            if (phase != Phase.Playing || !InStation || core.Entity < 0 || StationNear >= 0 || AnyPanelOpen || Assembling) return -1;   // 拼着的时候不画（Unity 查看 r569：绕着台子走到够不着的地方，台子上冒出一个不能按的“BUILD”，压在零件上）
            int i = StationProps.UsableNear(core.Predicted.Pos, HintReach); StationThing thing;
            return i >= 0 && StationThings().TryGetValue(StationProps.All[i].Use, out thing) && (thing.Usable == null || thing.Usable()) ? i : -1;
        }
        string HintIcon(int prop) { StationThing thing; return StationThings().TryGetValue(StationProps.All[prop].Use, out thing) ? thing.Icon : ""; }

        /// <summary>
        /// 屏幕上常驻的两个功能键（TPL-R171）：互动键（跟前有东西可用才有；只看得见时挂在头顶、淡一些、不能按）、背包键（贴在屏幕右侧）。三种操作方式都画；
        /// 鼠标点在这里接，触屏的那一下在 ReadTouch 里接（这里不再接一遍）。下面一行写键盘或手柄的键（触屏不写）。
        /// </summary>
        void ScreenKeys()
        {
            float scale = GuiScale;
            ClayStyles();
            string icon = InteractIcon, key = Pad != null ? "○" : touchUi ? "" : "G";
            if (InteractKeyShown) KeyButton(InteractRect, scale, icon, key);
            else { int hint = HintProp(); if (hint >= 0) { var old = GUI.color; GUI.color = new Color(1f, 1f, 1f, 0.55f); KeyButton(KeyRectAt(false, HintIcon(hint)), scale, HintIcon(hint), ""); GUI.color = old; } }   // 只看得见、还够不着：淡一些
            if (BagKeyDrawn) KeyButton(GearRect, scale, T("BAG", "背包"), Pad != null ? "+" : touchUi ? "" : "C");
            if (AccountKeyShown) KeyButton(AccountRect, scale, T("ACCOUNT", "账号"), "");
            if (FriendsKeyShown) KeyButton(FriendsRect, scale, T("FRIENDS", "好友"), friendsNow.incoming.Length > 0 ? "+" + friendsNow.incoming.Length : "");   // 有人发来请求：下面一行写几个
        }

        /// <summary>
        /// 屏幕下方中间的提示条（“G：进入运输船”这种）放在哪（界面坐标）：平常在下方中间；和跟前的互动键叠在一起时挪到互动键上面
        /// （Unity 查看 r545：产区里“SHIP G”的键压住了提示条的几个字）。
        /// </summary>
        Rect TipRect(float width, float h)
        {
            float scale = GuiScale, w = Screen.width / scale;
            var r = new Rect(w * 0.5f - width * 0.5f, h - 190f, width, 30f);
            if (!InteractKeyShown) return r;
            Rect k = InteractRect; k = new Rect(k.x / scale, (Screen.height - k.yMax) / scale, k.width / scale, k.height / scale);   // 屏幕坐标（原点左下）换成界面坐标
            if (r.Overlaps(k)) r.y = Mathf.Max(60f, k.y - r.height - 6f);
            return r;
        }

        /// <summary>画一个功能键：screen 是屏幕坐标（原点左下）。点它在 ScreenKeyClick（鼠标）、ReadTouch（触屏）里接，这里只画。</summary>
        void KeyButton(Rect screen, float scale, string top, string key)
        {
            var r = new Rect(screen.x / scale, (Screen.height - screen.yMax) / scale, screen.width / scale, screen.height / scale);
            Panel(r, GUI.color);   // 底色跟着调用处的 GUI.color（淡键、冷却中变灰、按着涂黄；Unity 第二十三次查看：原来写死白色，变灰、变黄都没画出来）
            float y = r.y + Mathf.Max(3f, (r.height - (key.Length > 0 ? 38f : 18f)) * 0.5f);   // 两行字在键里居中，不压上边框（Unity 第二十三次查看）
            GUI.Label(new Rect(r.x, y, r.width, 20f), top, inkCentre);
            if (key.Length > 0) GUI.Label(new Rect(r.x, y + 19f, r.width, 20f), key, inkCentre);
        }
    }
}
