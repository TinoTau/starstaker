// 指挥机器人的界面（只在俯视视角）：框选、单击、双击选机器人，右键下指令（GDD-06-R012、R013；PVE-113）。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    /// <summary>
    /// 指挥机器人（GDD-06-R012、R013；PVE-113：用户 2026-12-10 的操作方式，参考《魔兽争霸3》）。
    /// 只在俯视（MOBA）视角里能指挥，第一、第三人称不行。
    ///   键鼠（TPL-R112“键鼠的左键才是选取当前目标，不要搞得反直觉”）：左键拖出方框选中框里的己方机器人，双击一台选中画面里（四边各多两成）
    ///   同一种主武器的全部；选中以后左键单击（点到自己的单位、点空地）是取消选中（TPL-R114）；右键下指令——点空地是移动（路上照打），点敌人是集火，点己方单位（自己、队友、己方机器人）是跟随；Esc 取消。
    ///   触屏（TPL-R110、R113）：双击一台己方机器人选中屏幕范围里同一种主武器的；选中以后单击敌人是集火，单击空地是移动，单击己方单位（包括自己这个人）是跟随；
    ///   “取消”按钮取消选中。没有双击选中时，点己方单位不产生指令（那只是在走动）。选中以后可以拖动屏幕（移动地图），点远处的空地、目标下指令（TPL-R114）。
    ///   选中的机器人脚下有光圈；选中之后屏幕上出现“巡逻”“维修”两个图标：点了图标再点地面，巡逻是在机器人当前位置与那一点之间来回，维修是走到那一点维修。
    ///   点了图标之后可以拖动地图，把机器人派到视野以外。
    /// 有没有在指挥，看玩家有没有选中己方机器人（PVE-115：用户 2026-12-10“选了己方机器人就进行指挥，没选机器人就是攻击动作”）：
    /// 没选中时鼠标左右键照旧是轻击、重击，左键拖出方框或双击一台己方机器人就是选中；选中之后鼠标归指挥用，点空地取消选中就回到攻击。
    /// 触屏选中之后摇杆不可用、不能走动（用户确认），按“取消”回到摇杆。
    /// </summary>
    public sealed partial class P0cApp
    {
        bool BoxDragging { get { return ptrDown && ptrDragged && cmdAim < 0 && !touchUi; } }   // 正在用鼠标拖选框
        bool cmdMode { get { return picked.Count > 0; } }   // 选中了己方机器人就是在指挥
        readonly List<int> picked = new List<int>();     // 选中的机器人（实体号）
        int cmdAim = -1;                                 // 点了哪个图标、正等着点地面：(int)RobotOrderKind；-1 为没有
        Vector3 camPan;                                  // 拖动地图：镜头离开自己多远（地面坐标）
        bool ptrDown, ptrDragged; Vector2 ptrStart, ptrLast; int ptrTouch = -1;
        float lastTapTime = -10f; Vector2 lastTapPos;
        bool tapPending; float tapPendingAt; Vector2 tapPendingPos;   // 触屏的单击要等一下，确认不是双击的第一下
        string cmdNote = ""; float cmdNoteUntil;

        const float DoubleTapSec = 0.3f;
        const float TapSelectRadius = 12f;               // 触屏双击：选中那一点周围这么远以内的己方机器人（米；占位）

        bool CanCommand { get { return core.Rules != null && core.Entity >= 0 && core.Alive && !CloseView && !core.OwnShape.Shell && !gearOpen; } }
        float DragPx { get { return Screen.height * 0.015f; } }

        // 屏幕坐标（原点左下）
        Rect CmdToggleRect { get { float s = Screen.height * 0.10f; return new Rect(Screen.width - s * 1.3f, Screen.height - s * 3.3f, s, s); } }   // 往上挪了一格：原来的位置下半截压在产区 PvP 的投舱按钮上
        // 放在底部那一排槽位和护盾条的上方（试玩时发现原来压在槽位上）
        Rect PatrolRect { get { float s = Screen.height * 0.11f; return new Rect(Screen.width * 0.5f - s * 1.1f, Screen.height * 0.24f, s, s); } }
        /// <summary>产区 PvP：选中己方机器人以后的第三个图标“运兵舱”——点了它再点地面，把下一个运兵舱投在那里（要在己方的人或机器人旁，TPL-R86）。</summary>
        Rect PodRect { get { float s = Screen.height * 0.11f; return new Rect(Screen.width * 0.5f + s * 1.3f, Screen.height * 0.24f, s, s); } }
        const int PodAim = 100;   // cmdAim 的一个值：正等着点运兵舱的落点（别的值是 RobotOrderKind）
        Rect RepairRect { get { float s = Screen.height * 0.11f; return new Rect(Screen.width * 0.5f + s * 0.1f, Screen.height * 0.24f, s, s); } }

        void CmdSay(string en, string zh) { cmdNote = T(en, zh); cmdNoteUntil = Time.unscaledTime + 2.5f; }

        void LeaveCommandMode() { cmdAim = -1; camPan = Vector3.zero; ptrDown = false; ptrTouch = -1; tapPending = false; picked.Clear(); }

        /// <summary>每帧读指挥的输入。返回真：这一帧鼠标、触摸归指挥用，不当作出手和摇杆。</summary>
        bool ReadCommandInput(Keyboard kb, Mouse mouse, Touchscreen ts)
        {
            if (!CanCommand) { if (cmdMode || ptrDown) LeaveCommandMode(); return false; }
            bool was = cmdMode;
            Prune();
            if (was && !cmdMode) LeaveCommandMode();   // 选中的都不在了：回到攻击

            if (touchUi && ts != null)
            {
                bool seen = false;
                foreach (var t in ts.touches)
                {
                    int id = t.touchId.ReadValue();
                    Vector2 p = t.position.ReadValue();
                    if (cmdMode && t.press.wasPressedThisFrame && CmdToggleRect.Contains(p)) { LeaveCommandMode(); return true; }
                    if (t.press.wasPressedThisFrame && ptrTouch < 0) { ptrTouch = id; PointerDown(p); }
                    if (id != ptrTouch) continue;
                    if (t.press.isPressed) { seen = true; PointerMove(p); }
                }
                if (ptrTouch >= 0 && !seen) { ptrTouch = -1; PointerUp(ptrLast, true); }
                if (cmdMode && tapPending && Time.unscaledTime - tapPendingAt >= DoubleTapSec) { tapPending = false; Context(tapPendingPos); }
                return cmdMode;   // 没选中时手指照旧是摇杆；这里只是旁听有没有双击
            }

            if (mouse == null) return cmdMode;
            Vector2 mp = mouse.position.ReadValue();
            if (cmdMode && kb != null && kb.escapeKey.wasPressedThisFrame) { if (cmdAim >= 0) { cmdAim = -1; camPan = Vector3.zero; } else LeaveCommandMode(); }
            if (mouse.leftButton.wasPressedThisFrame) PointerDown(mp);
            if (mouse.leftButton.isPressed) PointerMove(mp);
            if (mouse.leftButton.wasReleasedThisFrame && ptrDown) PointerUp(mp, false);
            if (cmdMode && mouse.rightButton.wasPressedThisFrame)
            {
                if (cmdAim >= 0) { cmdAim = -1; camPan = Vector3.zero; }   // 右键：取消正在指定的巡逻、维修
                else Context(mp);   // 右键下指令（TPL-R112：键鼠恢复右键和 Esc 的功能）
            }
            // 没选中：左键照旧出手，直到拖出了方框（那就是在框选）
            return cmdMode || (ptrDown && ptrDragged);
        }

        void PointerDown(Vector2 p) { ptrDown = true; ptrDragged = false; ptrStart = ptrLast = p; }

        void PointerMove(Vector2 p)
        {
            if (!ptrDown) return;
            if (!ptrDragged && (p - ptrStart).magnitude > DragPx) ptrDragged = true;
            // 点了巡逻、维修图标之后（触屏则选中之后任何时候）：拖动的是地图
            if (ptrDragged && (cmdAim >= 0 || (touchUi && cmdMode)))
            {
                Vec2 a, b;
                if (GroundPoint(ptrLast, out a) && GroundPoint(p, out b)) { camPan.x += a.X - b.X; camPan.z += a.Z - b.Z; }
            }
            ptrLast = p;
        }

        void PointerUp(Vector2 p, bool touch)
        {
            ptrDown = false;
            if (ptrDragged)
            {
                if (cmdAim < 0 && !touch) BoxSelect(ptrStart, p);
                return;
            }
            // 没有拖动：一次点击
            if (GUIUtility.hotControl != 0) return;   // 这一下按在界面的按钮上（投运兵舱之类）：不当成点地面，免得把选中的机器人派到按钮底下那块地上去
            if (cmdMode && cmdAim < 0 && CmdToggleRect.Contains(p)) { LeaveCommandMode(); return; }   // “取消”按钮：鼠标也能点
            if (picked.Count > 0 && cmdAim < 0 && PatrolRect.Contains(p)) { cmdAim = (int)RobotOrderKind.Patrol; CmdSay("patrol: pick the other end (drag to move the map)", "巡逻：点另一端的位置（可以拖动地图）"); return; }
            if (picked.Count > 0 && cmdAim < 0 && RepairRect.Contains(p)) { cmdAim = (int)RobotOrderKind.Repair; CmdSay("repair: pick where (drag to move the map)", "维修：点维修的位置（可以拖动地图）"); return; }
            if (picked.Count > 0 && cmdAim < 0 && ZonePvpMatch && PodRect.Contains(p)) { cmdAim = PodAim; CmdSay("pod: pick where it lands, next to your own robots or players (drag to move the map)", "运兵舱：点落点，要在己方的人或机器人旁（可以拖动地图）"); return; }
            if (cmdAim >= 0)
            {
                Vec2 at;
                if (GroundPoint(p, out at))
                {
                    if (cmdAim == PodAim) { int n = core.WriteBeacon(sendBuf, at); NetSend(sendBuf, n); }   // 合不合规由服务器判，不行会回一句（PodRefused）
                    else Order((RobotOrderKind)cmdAim, at, -1);
                    cmdAim = -1; camPan = Vector3.zero;
                }
                return;
            }
            bool twice = Time.unscaledTime - lastTapTime <= DoubleTapSec && (p - lastTapPos).magnitude <= Screen.height * 0.05f;
            lastTapTime = twice ? -10f : Time.unscaledTime; lastTapPos = p;
            if (touch)
            {
                // 触屏：双击选中附近的己方机器人；选中之后单击是指令（等一下，确认不是双击的第一下）
                // 双击一台己方机器人：选中屏幕范围里同一种主武器的（TPL-R110、R111“以触屏操作来决定指挥方式”）；手指没点准就按落点附近最近的那台算
                if (twice) { tapPending = false; int rb = EntityAt(p, true); Vec2 at; if (rb < 0 && GroundPoint(p, out at)) { SelectNear(at, TapSelectRadius); rb = picked.Count > 0 ? picked[0] : -1; } if (rb >= 0) SelectSameKind(rb); }
                else if (cmdMode) { tapPending = true; tapPendingAt = Time.unscaledTime; tapPendingPos = p; }
                return;
            }
            int robot = EntityAt(p, true);
            if (twice && robot >= 0) SelectSameKind(robot);
            else if (cmdMode) LeaveCommandMode();   // 键鼠（TPL-R112、R114）：选中以后左键单击——点到自己的单位、点空地——都是取消选中；下指令用右键；要换一批就再拖框、再双击
            // 没选中时的单击是出手，不选机器人（免得打架时误选）
        }

        /// <summary>
        /// 选中以后下指令——键鼠是右键（TPL-R112），触屏是单击（TPL-R110、R113），同一套：敌人是集火，空地是移动（路上照打），
        /// 己方单位（自己这个人、队友、己方机器人）是跟随。没有选中时不会走到这里：触屏上不双击选中，点己方单位什么指令都不下（TPL-R113）。
        /// </summary>
        void Context(Vector2 p)
        {
            if (picked.Count == 0) { CmdSay("no robots selected", "还没有选中机器人"); return; }
            int e = EntityAt(p, false);
            RemoteEntity re;
            // 选中以后点己方单位——自己这个人、己方的机器人（队友在下面）——是跟随，键鼠（右键）、触屏（单击）同一条（TPL-R112、R113）
            int mine = EntityAt(p, true);
            if (e == core.Entity) { Order(RobotOrderKind.Follow, core.Predicted.Pos, core.Entity); return; }
            if (mine >= 0 && core.GetRemote(mine, clockMs, out re)) { Order(RobotOrderKind.Follow, re.Pos, mine); return; }
            if (e >= 0 && core.GetRemote(e, clockMs, out re))
            {
                if (core.Rules.IsHostile(core.Faction, re.Faction)) { Order(RobotOrderKind.Attack, re.Pos, e); return; }
                if (re.Kind == EntityKind.Player && re.Faction == core.Faction) { Order(RobotOrderKind.Follow, re.Pos, e); return; }
            }
            Vec2 at;
            if (GroundPoint(p, out at)) Order(RobotOrderKind.Move, at, -1);
        }

        void Order(RobotOrderKind kind, Vec2 at, int target)
        {
            Prune();
            if (picked.Count == 0) return;
            int n = core.WriteRobotOrder(sendBuf, kind, picked, at, target);
            sock.Send(sendBuf, n);
            switch (kind)
            {
                case RobotOrderKind.Move: CmdSay("move", "移动"); break;
                case RobotOrderKind.Attack: CmdSay("focus fire", "集火"); break;
                case RobotOrderKind.Follow: CmdSay("follow", "跟随"); break;
                case RobotOrderKind.Patrol: CmdSay("patrol", "巡逻"); break;
                default: CmdSay("repair", "维修"); break;
            }
        }

        /// <summary>选中的机器人里已经不在了的（被打掉、离开视野太久）去掉。</summary>
        void Prune()
        {
            for (int k = picked.Count - 1; k >= 0; k--)
            {
                RemoteEntity e;
                if (!core.GetRemote(picked[k], clockMs, out e) || !e.Present || !e.Alive || e.Kind != EntityKind.Robot || e.Faction != core.Faction) picked.RemoveAt(k);
            }
        }

        bool MyRobot(int id, out RemoteEntity e)
        {
            return core.GetRemote(id, clockMs, out e) && e.Present && e.Alive && e.Kind == EntityKind.Robot && e.Faction == core.Faction;
        }

        Vector3 ScreenOf(Vec2 pos, float y) { return cam.WorldToScreenPoint(view.ToWorld(new Vector3(pos.X, y + core.Rules.SightHeight, pos.Z))); }

        void BoxSelect(Vector2 a, Vector2 b)
        {
            var box = Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            picked.Clear();
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (!MyRobot(id, out e)) continue;
                Vector3 s = ScreenOf(e.Pos, e.Y);
                if (s.z > 0f && box.Contains(new Vector2(s.x, s.y))) picked.Add(id);
            }
            if (picked.Count > 0) CmdSay(picked.Count + " robots selected", "选中 " + picked.Count + " 台机器人");
        }

        const float SelectMargin = 0.2f;   // 双击选同一种时，屏幕四边各往外多算两成
        /// <summary>双击一台机器人：选中画面里（四边各往外多两成）与它同一种——也就是同一种主武器——的全部己方机器人（GDD-06-R013、TPL-R110）。</summary>
        void SelectSameKind(int robot)
        {
            RemoteEntity first, e;
            if (!MyRobot(robot, out first)) return;
            picked.Clear();
            for (int id = 0; id < core.EntityCount; id++)
            {
                if (!MyRobot(id, out e) || e.Unit != first.Unit) continue;
                Vector3 s = ScreenOf(e.Pos, e.Y);
                float mx = Screen.width * SelectMargin, my = Screen.height * SelectMargin;   // 比屏幕稍大一圈（TPL-R110“可以稍微再大一些”）
                if (s.z > 0f && s.x >= -mx && s.y >= -my && s.x <= Screen.width + mx && s.y <= Screen.height + my) picked.Add(id);
            }
            CmdSay(picked.Count + " robots selected", "选中 " + picked.Count + " 台机器人");
        }

        void SelectNear(Vec2 at, float radius)
        {
            picked.Clear();
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (MyRobot(id, out e) && Vec2.DistSq(e.Pos, at) <= radius * radius) picked.Add(id);
            }
            if (picked.Count > 0) CmdSay(picked.Count + " robots selected", "选中 " + picked.Count + " 台机器人");

        }

        /// <summary>屏幕上这一点指着哪个实体（按屏幕距离取最近的；没有则 -1）。robotsOnly：只找己方机器人。自己也算。</summary>
        int EntityAt(Vector2 p, bool robotsOnly)
        {
            int best = -1; float bestPx = Screen.height * 0.05f;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e; Vector3 s;
                if (id == core.Entity)
                {
                    if (robotsOnly) continue;
                    s = ScreenOf(core.Predicted.Pos, core.Predicted.Y);
                }
                else
                {
                    if (!core.GetRemote(id, clockMs, out e) || !e.Present || !e.Alive || e.Hidden) continue;
                    if (robotsOnly && (e.Kind != EntityKind.Robot || e.Faction != core.Faction)) continue;
                    s = ScreenOf(e.Pos, e.Y);
                }
                if (s.z <= 0f) continue;
                float px = Vector2.Distance(new Vector2(s.x, s.y), p);
                if (px < bestPx) { bestPx = px; best = id; }
            }
            return best;
        }

        /// <summary>屏幕上这一点指着的地面位置（按自己脚下那一层的高度算）。</summary>
        bool GroundPoint(Vector2 screen, out Vec2 at)
        {
            at = new Vec2(0, 0);
            var ray = cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0));
            Vector3 o = view.ToChart(ray.origin), d = view.ToChart(ray.origin + ray.direction) - o;
            float ground = GroundY(core.Predicted.Pos.X, core.Predicted.Pos.Z);
            if (Mathf.Abs(d.y) < 1e-4f) return false;
            float t = (ground - o.y) / d.y;
            if (t <= 0f) return false;
            float size = core.Rules.ArenaSize;
            at = new Vec2(Mathf.Clamp(o.x + d.x * t, 0f, size), Mathf.Clamp(o.z + d.z * t, 0f, size));
            return true;
        }

        /// <summary>选中的机器人脚下的光圈。</summary>
        void DrawCommandMarkers()
        {
            if (!cmdMode) return;
            for (int k = 0; k < picked.Count; k++)
            {
                RemoteEntity e;
                if (!MyRobot(picked[k], out e)) continue;
                view.DrawMarker(new Vector3(e.Pos.X, GroundY(e.Pos.X, e.Pos.Z), e.Pos.Z), new Color(0.35f, 1f, 0.45f), 2.2f);
            }
        }

        /// <summary>指挥模式的界面：方框、巡逻与维修图标、提示。scale 是界面缩放。</summary>
        void CommandHud(float w, float h, float scale)
        {
            if (!CanCommand) return;
            if (!cmdMode)
            {
                if (!touchUi && !SquadMatch) GUI.Label(new Rect(Mathf.Min(w - 184f, KeysLeft(w) - 172f), h - 322f, 170f, 20f), T("drag / dbl-click: robots", "拖框、双击：选机器人"), ink);   // 小队没有机器人：不提示。让开右边那一列功能键（Unity 查看 r564：被背包键、好友键压住）
                DragBox(scale);
                return;
            }
            GuiBox(CmdToggleRect, T("CANCEL", "取消"), scale);   // 鼠标、触屏都有（尽量用按钮）
            float hintX = Mathf.Max(w * 0.5f - 420f, 264f);   // 不压左上角的对局面板（它到 x = 256；屏幕窄的时候居中的这一行会伸进去，r495 在 Unity 里看到）
            GUI.Label(new Rect(hintX, 84f, 840f, 22f),   // 一行写得下的宽度（原来 440 宽，折成两行，和下面那句“选中 N 台”叠在一起）
                cmdAim >= 0 ? T("pick a spot  (drag: move the map, right click / Esc: cancel)", "点一个位置（拖动：移动地图；右键或 Esc：取消）")
                : touchUi ? T("tap enemy / ground / own unit: focus fire / move / follow   drag: move the map   CANCEL: back", "单击敌人、空地、己方单位：集火、移动、跟随　拖动：移动地图　“取消”：回到摇杆")
                : T("COMMAND  right click ground / enemy / own unit: move / focus fire / follow   left click or Esc: back to combat", "指挥中　右键点空地、敌人、己方单位：移动、集火、跟随　左键单击或 Esc：取消选中，回到攻击"), inkBold);
            if (picked.Count > 0)
            {
                GuiBox(PatrolRect, T("PATROL", "巡逻"), scale);
                GuiBox(RepairRect, T("REPAIR", "维修"), scale);
                if (ZonePvpMatch) GuiBox(PodRect, T("POD", "运兵舱"), scale);
            }
            DragBox(scale);
            if (Time.unscaledTime < cmdNoteUntil) GUI.Label(new Rect(hintX, 110f, 840f, 22f), cmdNote, inkBold);
        }

        /// <summary>鼠标拖出来的选择方框。</summary>
        void DragBox(float scale)
        {
            if (!BoxDragging) return;
            float x0 = Mathf.Min(ptrStart.x, ptrLast.x) / scale, x1 = Mathf.Max(ptrStart.x, ptrLast.x) / scale;
            float y0 = (Screen.height - Mathf.Max(ptrStart.y, ptrLast.y)) / scale, y1 = (Screen.height - Mathf.Min(ptrStart.y, ptrLast.y)) / scale;
            var old = GUI.color; GUI.color = new Color(0.35f, 1f, 0.45f, 0.9f);
            GUI.DrawTexture(new Rect(x0, y0, x1 - x0, 2f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(x0, y1 - 2f, x1 - x0, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x0, y0, 2f, y1 - y0), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(x1 - 2f, y0, 2f, y1 - y0), Texture2D.whiteTexture);
            GUI.color = old;
        }

        void GuiBox(Rect screenRect, string label, float scale)
        {
            GUI.Box(new Rect(screenRect.x / scale, (Screen.height - screenRect.yMax) / scale, screenRect.width / scale, screenRect.height / scale), label);
        }
    }
}
