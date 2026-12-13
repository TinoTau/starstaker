// 载具编辑器的界面（V1c）。ARC-R226：同一个编辑器入口——编辑器顶上第一个按钮在“关卡”和“载具”之间切换，两种模式的界面摆法一样（R209）。
// 模型与规矩全在 StarStaker.Sim.VehicleEditor（测试覆盖的是那里）；这里只把鼠标、键盘翻译成它的操作。
// ARC-R228 三轴可转、粘表面；R248 零件固定尺寸；R249 存在蓝图里，保存就上传到服务器；试开是进联网的载具试验场（R230），那辆车停在出生点西南边。
// 操作：左边目录点一件，再点已有零件的一个面就粘上去（点地面就放在地上）；左键点零件选中；R / T / F 转偏航 / 俯仰 / 滚转（Shift 反着转，Alt 细调 5 度）；
//       Delete / X 删；Z / C 转视角，滚轮远近。界面的样子全是占位。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool edVehicle;                       // 编辑器正在搭载具或堡垒（ved.Fortress 分；否则是关卡）
        VehicleEditor ved = new VehicleEditor();
        VehicleEditor vedOther = new VehicleEditor(true);   // 另一个模式（载具 / 堡垒）正在搭的那一份：切过去再切回来还在
        FortSpec vedFort;                     // 堡垒模式的验证（ARC-R302），边搭边显示
        int[] vedUnitOf; BuildingUnit[] vedUnits;   // 堡垒模式：每块零件属于第几栋、每一栋是什么（改了零件就重算一次；定型不了时为 null）
        List<string[]> vedLevels; string vedLevelsMsg = "";   // 服务器上的玩家关卡（编号、side 或 box、mine 或 -、名字……），给建筑挂关卡时列出来
        static MatchRuleSet fortRules;        // 验证堡垒用的规则集（PvE 的，与服务器收上传时同一个）
        static MatchRuleSet FortRules { get { if (fortRules == null) fortRules = MatchRuleSet.Create("pve-zone"); return fortRules; } }
        bool VedValid { get { return ved.Fortress ? vedFort != null && vedFort.Valid : vedSpec != null && vedSpec.Valid; } }
        string VedKind { get { return ved.Fortress ? "forts" : "vehicles"; } }   // 服务器上的路径、本机的文件夹
        int vedSel = -1, vedHolding = -1;
        float vedYaw = 35f, vedPitch = 30f, vedDist = 14f;
        VehicleSpec vedSpec;
        string vedSavedId;                    // 这一份存上服务器的编号；改过之后为 null（要再存一次）
        bool vedBusy;                         // 正在和服务器说话
        bool vedOpenList; readonly List<string[]> vedList = new List<string[]>(); string vedListMsg = "";
        bool vedHasGhost; BlueprintPart vedGhost; int vedGhostTarget = -1; Vec3 vedGhostNormal, vedGhostHit;
        float vedGhostYaw, vedGhostPitch, vedGhostRoll;   // 拿在手上的那一件的角度（拿着的时候也能按 R、T、F 先转好）
        bool driveBack;                       // 从编辑器去试开的：离开试验场回编辑器
        bool vedMechOn; float vedMechF;       // 编辑器里的机构开关（ARC-R270）：开着时零件走到全开的位置看看；这时不能改零件
        Vector3 vedFocus = new Vector3(0f, 0.5f, 0f);

        /// <summary>镜头对准车的中间（新建、打开的时候）。</summary>
        void VedRefocus()
        {
            vedFocus = new Vector3(0f, 0.5f, 0f);
            if (ved.Parts.Count == 0) return;
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var p in ved.Parts) { var c = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z); lo = Vector3.Min(lo, c); hi = Vector3.Max(hi, c); }
            vedFocus = (lo + hi) * 0.5f;
        }

        string VehicleDir { get { return Path.Combine(Application.persistentDataPath, VedKind); } }

        void VehicleChanged()
        {
            vedSpec = ved.Spec(core != null && core.Rules != null ? core.Rules.Vehicles : new VehicleRules());
            vedFort = ved.Fortress ? ved.FortSpec(FortRules) : null;   // 玩家上传的关卡只有服务器认得：这里不查关卡，存的时候服务器查（编辑器里只列出种类对得上的关卡）
            vedUnitOf = null; vedUnits = null;
            if (ved.Fortress && ved.Parts.Count > 0)
                try { var baked = Bake.Run(ved.ToBlueprint(), new Vec3(0f, 0f, 0f)); vedUnitOf = baked.UnitOfSolid; vedUnits = baked.Units; }
                catch (ArgumentException) { }
            vedSavedId = null;
        }

        void VehicleEditorUpdate()
        {
            if (vedSpec == null) VehicleChanged();
            var kb = Keyboard.current;
            if (kb != null && GUIUtility.keyboardControl == 0)
            {
                float dt = Time.unscaledDeltaTime;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) vedYaw += 60f * dt;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) vedYaw -= 60f * dt;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) vedPitch = Mathf.Min(85f, vedPitch + 40f * dt);
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) vedPitch = Mathf.Max(5f, vedPitch - 40f * dt);
            }
            // 镜头绕着一个固定的点转（搭的时候不跟着零件挪：挪了的话，点第二下时鼠标底下已经换了东西）；新建、打开时对准车的中间（VedRefocus）
            var rot = Quaternion.Euler(vedPitch, vedYaw, 0f);
            cam.transform.position = vedFocus - rot * Vector3.forward * vedDist;
            cam.transform.rotation = rot;
            cam.fieldOfView = 50f;
            // 机构的开关：按各自的速度走过去（与开车时变形同一个速度）
            float sec = vedSpec != null && vedSpec.TransformSec > 0f ? vedSpec.TransformSec : 1f;
            vedMechF = Mathf.MoveTowards(vedMechF, vedMechOn ? 1f : 0f, Time.unscaledDeltaTime / sec);
            float plot = ved.Fortress ? FortRules.Pve.Fort.HalfSize : 0f;
            if (vedMechF > 0f && !ved.Fortress) view.DrawVehicleEditor(new List<BlueprintPart>(ved.Preview(vedMechF).Parts), vedSel, false, vedGhost);
            else view.DrawVehicleEditor(ved.Parts, vedSel, vedHasGhost, vedGhost, plot);
        }

        /// <summary>鼠标指着哪：零件的哪个面（target ≥ 0），否则地面上的哪一点。</summary>
        bool VedAim(Vector2 screen, out int target, out Vec3 hit, out Vec3 normal)
        {
            target = -1; hit = new Vec3(0f, 0f, 0f); normal = new Vec3(0f, 1f, 0f);
            var ray = cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0f));
            target = ved.Ray(new Vec3(ray.origin.x, ray.origin.y, ray.origin.z), new Vec3(ray.direction.x, ray.direction.y, ray.direction.z), out hit, out normal);
            if (target >= 0) return true;
            if (ray.direction.y >= -1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            var g = ray.origin + ray.direction * t;
            hit = new Vec3(g.x, 0f, g.z);
            return true;
        }

        void VehicleEditorEvents(float w, float h, float scale)
        {
            var e = Event.current;
            if (e == null) return;
            var m = e.mousePosition;
            bool overUi = m.x < EdPaletteW + 8f || m.x > w - EdPanelW - 8f || m.y < EdTopH + 8f || m.y > h - EdBarH - 8f;
            int target = -1; Vec3 hit = new Vec3(0f, 0f, 0f), normal = new Vec3(0f, 1f, 0f);
            if (vedMechOn || vedMechF > 0f) { vedHasGhost = false; return; }   // 机构开着（预览全开的样子）：不能改零件，先关上
            bool has = !overUi && VedAim(new Vector2(m.x * scale, Screen.height - m.y * scale), out target, out hit, out normal);
            // 拿在手上的那一件会落在哪
            vedHasGhost = false;
            // 载具：第一件放在地上；之后的都要粘在已有零件的面上（ARC-R228“粘表面”），点到地面不放，免得多出散件。
            // 堡垒：外墙段、功能设施每一件都可以放在地上；攻击组件、门和机关要粘在建筑上（VehicleEditor.GroundPiece）
            if (has && target < 0 && !(vedHolding >= 0 ? ved.GroundPiece(vedHolding) : ved.Parts.Count == 0)) has = false;
            if (has && vedHolding >= 0)
            {
                vedGhost = target >= 0 ? ved.Attached(vedHolding, target, normal, hit, vedGhostYaw, vedGhostPitch, vedGhostRoll) : ved.OnGround(vedHolding, hit.X, hit.Z, vedGhostYaw, vedGhostPitch, vedGhostRoll);
                vedHasGhost = true; vedGhostTarget = target; vedGhostNormal = normal; vedGhostHit = hit;
            }
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (overUi || !has) break;
                    GUIUtility.keyboardControl = 0;
                    if (e.button == 0 && vedHolding >= 0)
                    {
                        vedSel = target >= 0 ? ved.Attach(vedHolding, target, normal, hit, vedGhostYaw, vedGhostPitch, vedGhostRoll) : ved.PlaceOnGround(vedHolding, hit.X, hit.Z, vedGhostYaw, vedGhostPitch, vedGhostRoll);
                        if (!e.shift) vedHolding = -1;   // 按着 Shift 放：手上还拿着同一件，接着放
                        VehicleChanged();
                    }
                    else if (e.button == 0) vedSel = target;
                    e.Use();
                    break;
                case EventType.ScrollWheel:
                    if (!overUi) { vedDist = Mathf.Clamp(vedDist + e.delta.y * (ved.Fortress ? 3f : 0.8f), 4f, VedMaxDist); e.Use(); }
                    break;
                case EventType.KeyDown:
                    if (GUIUtility.keyboardControl != 0) break;
                    if (e.keyCode == KeyCode.Escape) { vedHolding = -1; }
                    else if (e.keyCode == KeyCode.R || e.keyCode == KeyCode.T || e.keyCode == KeyCode.F) { VedTurn(e.keyCode == KeyCode.R ? 0 : e.keyCode == KeyCode.T ? 1 : 2, e.alt, e.shift); e.Use(); }
                    else if (vedSel >= 0 && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.X)) { VedDelete(); e.Use(); }
                    else if (e.keyCode == KeyCode.Z || e.keyCode == KeyCode.C) { vedYaw += e.keyCode == KeyCode.Z ? -45f : 45f; e.Use(); }
                    break;
            }
        }

        float VedMaxDist { get { return ved.Fortress ? 140f : 60f; } }   // 堡垒的地块大（48 米见方）：镜头可以拉得更远

        /// <summary>转：拿着东西时转手上那一件（放下去之前先转好）；否则转选中的那一件。键盘和面板上的按钮走这同一段。</summary>
        void VedTurn(int axis, bool fine, bool back)
        {
            float step = (fine ? VehicleEditor.FineStep : VehicleEditor.RotateStep) * (back ? -1f : 1f);
            if (vedHolding >= 0)
            {
                if (axis == 0) vedGhostYaw += step; else if (axis == 1) vedGhostPitch += step; else vedGhostRoll += step;
                return;
            }
            if (vedSel < 0 || vedSel >= ved.Parts.Count) return;
            ved.Rotate(vedSel, axis, fine, back); VehicleChanged();
        }

        void VedDelete() { if (vedSel >= 0 && vedSel < ved.Parts.Count) { ved.Remove(vedSel); vedSel = -1; VehicleChanged(); } }

        void VehicleEditorGui(float w, float h)
        {
            if (vedSpec == null) VehicleChanged();
            // 顶上一条：和关卡编辑器同样的位置、同样的宽度（ARC-R209）；载具用不上的灰着
            GUILayout.BeginArea(new Rect(6, 4, w - 12, EdTopH), boxStyle);
            GUILayout.BeginHorizontal();
            EdModeToggle();
            string name = GUILayout.TextField(ved.Name, 40, GUILayout.Width(180));
            if (name != ved.Name) { ved.Name = name; VehicleChanged(); }
            if (GUILayout.Button("new", GUILayout.Width(70))) { ved = new VehicleEditor(ved.Fortress); vedSel = -1; VehicleChanged(); VedRefocus(); }
            GUI.enabled = false; GUILayout.Button("", GUILayout.Width(60)); GUI.enabled = true;
            if (GUILayout.Button("open...", GUILayout.Width(64))) { vedOpenList = !vedOpenList; if (vedOpenList) StartCoroutine(VedFetchList()); }
            GUI.enabled = false; GUILayout.Button("", GUILayout.Width(EdWireW)); GUI.enabled = true;
            GUI.enabled = VedValid && !vedBusy;
            if (GUILayout.Button(ved.Fortress ? "TRY IN PVE" : "TEST DRIVE", GUILayout.Width(96))) VedTestDrive();
            if (GUILayout.Button(vedSavedId != null ? "SAVED" : "SAVE (uploads)", GUILayout.Width(110))) VedSave(null);
            GUI.enabled = false; GUILayout.Button("", GUILayout.Width(EdUploadW)); GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (Time.unscaledTime < edMsgUntil) GUILayout.Label(edMsg);
            if (GUILayout.Button("back to menu", GUILayout.Width(100))) { phase = Phase.Menu; }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            // 左边：零件目录（固定尺寸，ARC-R248）
            GUILayout.BeginArea(new Rect(6, EdTopH + 10, EdPaletteW, h - EdTopH - 16), boxStyle);
            edPalScroll = GUILayout.BeginScrollView(edPalScroll);
            GUILayout.Label(ved.Fortress ? "fortress parts (fixed sizes, placeholder catalogue)" : "vehicle parts (fixed sizes, placeholder catalogue)", small);
            var pieces = ved.Pieces;
            for (int k = 0; k < pieces.Length; k++)
            {
                bool on = vedHolding == k;
                if (GUILayout.Toggle(on, pieces[k].Name, GUI.skin.button) != on) { vedHolding = on ? -1 : k; vedGhostYaw = vedGhostPitch = vedGhostRoll = 0f; }
            }
            GUILayout.Label(ved.Fortress
                ? "walls and facilities go on the ground or on other parts; doors, weapons, hinges, sliders and swings must stick on a wall or a facility (a door stands on the ground: put it against the end of a wall, in the gap you left). Doors open for your players and robots; they shut when an enemy comes near (a cloaked enemy does not count), but your robots and vehicles still open them to go out and fight. Everything stays inside the yellow square (the fortress plot); its centre is the fortress centre. Walls that touch are one building; each facility is its own building. Shift+click keeps the part in hand."
                : "the first part goes on the ground; after that, click a part's face to stick the new part on it. Shift+click keeps the part in hand. The yellow arrow is the front.", small);
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // 右边：选中的那件、性能、问题
            GUILayout.BeginArea(new Rect(w - EdPanelW - 6, EdTopH + 10, EdPanelW, h - EdTopH - 16), boxStyle);
            if (vedOpenList) VedOpenList();
            else
            {
                bool sel = vedSel >= 0 && vedSel < ved.Parts.Count;
                var p = sel ? ved.Parts[vedSel] : default(BlueprintPart);
                string title = vedHolding >= 0 ? "in hand: " + ved.Pieces[vedHolding].Name : sel ? PartTitle(p) : "nothing selected";
                GUILayout.Label(title, big, GUILayout.Height(EdLinesH(big, EdTitleLines)));
                float yaw = vedHolding >= 0 ? vedGhostYaw : p.Yaw, pitch = vedHolding >= 0 ? vedGhostPitch : p.Pitch, roll = vedHolding >= 0 ? vedGhostRoll : p.Roll;
                GUILayout.Label(sel || vedHolding >= 0 ? "yaw " + yaw.ToString("0") + "  pitch " + pitch.ToString("0") + "  roll " + roll.ToString("0") : "", small, GUILayout.Height(EdLinesH(small, EdSizeLines)));
                // 对选中那件的操作：总在同一排、同样的位置（ARC-R209）
                GUI.enabled = sel || vedHolding >= 0;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("yaw [R]")) VedTurn(0, false, false);
                if (GUILayout.Button("pitch [T]")) VedTurn(1, false, false);
                if (GUILayout.Button("roll [F]")) VedTurn(2, false, false);
                GUILayout.EndHorizontal();
                GUI.enabled = sel;
                if (GUILayout.Button("delete [X]")) VedDelete();
                // 机构：开着时转多少、伸多少（ARC-R270）。不是机构的灰着，位置不变（ARC-R209）
                bool mech = sel && VehicleRig.IsJoint(p.Vehicle);
                GUI.enabled = mech && !vedMechOn;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("travel -")) { ved.ChangeTravel(vedSel, -1); VehicleChanged(); }
                GUILayout.Label(mech ? (p.Vehicle == VehicleKind.Hinge ? p.Travel.ToString("0") + " deg" : p.Vehicle == VehicleKind.Swing ? "+/-" + p.Travel.ToString("0") + " deg" : p.Travel.ToString("0.00") + " m") : "", small, GUILayout.Width(60));
                if (GUILayout.Button("travel +")) { ved.ChangeTravel(vedSel, 1); VehicleChanged(); }
                GUILayout.EndHorizontal();
                GUI.enabled = true;
                if (ved.Fortress) InnerLevelPanel(sel);
                GUILayout.Space(8);
                if (ved.Fortress) FortSpecPanel();
                else
                {
                    // 性能（V1a 的验证与算出来的数，边搭边显示）
                    var s = vedSpec;
                    GUILayout.Label("parts " + ved.Parts.Count + "   mass " + s.Mass.ToString("0.0") + " t", small);
                    if (s.Valid)
                    {
                        GUILayout.Label("moves on " + s.Move.ToString().ToLowerInvariant() + "   speed " + s.Speed.ToString("0.0") + " m/s   load " + (s.Load * 100f).ToString("0") + "%", small);
                        GUILayout.Label(s.Hover ? "hovers " + s.HoverHeight.ToString("0.0") + " m up; slopes and water don't matter" : "climbs slope " + s.MaxSlope.ToString("0.00") + "   steps " + s.StepHeight.ToString("0.00") + " m   no water", small);
                        GUILayout.Label(s.Size.ToString().ToLowerInvariant() + " (" + s.Length.ToString("0.0") + " m long, " + s.Height.ToString("0.0") + " m high)   shield " + s.MaxShield.ToString("0") + "   power " + s.Power.ToString("0") + " while driven", small);   // 耗电（ARC-R274）
                    }
                    if (s.Valid && s.FormB != null)
                    {
                        var b = s.FormB;
                        GUILayout.Label("transformed (" + s.TransformSec.ToString("0.0") + " s): moves on " + b.Move.ToString().ToLowerInvariant() + ", " + b.Speed.ToString("0.0") + " m/s" + (b.Hover ? ", hovers " + b.HoverHeight.ToString("0.0") + " m" : ", slope " + b.MaxSlope.ToString("0.00") + ", steps " + b.StepHeight.ToString("0.00") + " m"), small);
                    }
                    if (!s.Valid)
                    {
                        GUILayout.Label("problems:", small);
                        foreach (var why in s.Problems) GUILayout.Label("- " + why, small);
                    }
                }
            }
            GUILayout.EndArea();

            // 下边一排：和关卡编辑器同样的位置（ARC-R209）
            GUILayout.BeginArea(new Rect(EdPaletteW + 12f, h - EdBarH - 4f, w - EdPaletteW - EdPanelW - 24f, EdBarH), boxStyle);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<< view [Z]", GUILayout.Height(28))) vedYaw -= 45f;
            if (GUILayout.Button("view >> [C]", GUILayout.Height(28))) vedYaw += 45f;
            if (GUILayout.Button("zoom +", GUILayout.Height(28))) vedDist = Mathf.Clamp(vedDist - (ved.Fortress ? 10f : 3f), 4f, VedMaxDist);
            if (GUILayout.Button("zoom -", GUILayout.Height(28))) vedDist = Mathf.Clamp(vedDist + (ved.Fortress ? 10f : 3f), 4f, VedMaxDist);
            if (GUILayout.Button("look lower [S]", GUILayout.Height(28))) vedPitch = Mathf.Max(5f, vedPitch - 10f);
            GUILayout.Label("", GUILayout.Width(44));
            if (GUILayout.Button("look higher [W]", GUILayout.Height(28))) vedPitch = Mathf.Min(85f, vedPitch + 10f);
            GUI.enabled = !ved.Fortress && vedSpec != null && vedSpec.FormB != null;   // 堡垒的门和机关对局里收着不动（ARC-R296），对局外怎么动还没定：编辑器里不开
            vedMechOn = GUILayout.Toggle(vedMechOn, vedMechOn ? "mechanisms ON" : "mechanisms off", GUI.skin.button, GUILayout.Height(28), GUILayout.Width(130));   // 编辑器里的机构开关（ARC-R270）
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            VehicleEditorEvents(w, h, Mathf.Max(1f, Screen.height / 720f));   // 与关卡编辑器同一个比例（界面按 720 行高放大画）
        }

        /// <summary>编辑器顶上第一个按钮：关卡 / 载具 / 堡垒（ARC-R226 同一个入口；R299 堡垒模式）。三种模式都画在同一个位置。</summary>
        void EdModeToggle()
        {
            int was = !edVehicle ? 0 : ved.Fortress ? 2 : 1;
            int now = GUILayout.Toolbar(was, new[] { "level", "vehicle", "fortress" }, GUILayout.Width(190));
            if (now == was) return;
            edVehicle = now != 0; edHolding = -1; vedHolding = -1;
            if (now != 0 && ved.Fortress != (now == 2)) { var keep = ved; ved = vedOther; vedOther = keep; vedSel = -1; vedOpenList = false; vedMechOn = false; vedDist = ved.Fortress ? 70f : 14f; VehicleChanged(); VedRefocus(); }
        }

        static int FortTryCase { get { int k = Array.IndexOf(PveTestCases.Names, "free vehicles, no monsters"); if (k < 0) throw new InvalidOperationException("the PvE test case 'free vehicles, no monsters' is gone"); return k; } }   // 试堡垒用大厅里的哪一种测试情况

        /// <summary>选中那一件的名字：载具零件、攻击组件、机构按种类；外墙段、功能设施按类别。</summary>
        static string PartTitle(BlueprintPart p)
        {
            if (p.Class == PartClass.Wall) return "wall piece";
            if (p.Class == PartClass.Door) return "door";
            if (p.Class == PartClass.Facility) return p.Kind == FacilityKind.Energy ? "energy facility" : p.Kind == FacilityKind.Workshop ? "robot workshop" : "facility";
            return p.Vehicle.ToString().ToLowerInvariant();
        }

        /// <summary>
        /// 堡垒模式：选中的那一块所在的那一栋挂哪张内部关卡、怎么闯进去（ARC-R203、R211）。外墙只列横版、功能设施只列箱庭（ARC-R14）。
        /// 选中攻击组件、机构时指的是它粘着的那一栋。没选中、定型不了时灰着，位置不变（ARC-R209）。
        /// </summary>
        void InnerLevelPanel(bool sel)
        {
            GUILayout.Space(6);
            bool ok = sel && vedUnitOf != null && vedSel < vedUnitOf.Length;
            var unit = ok ? vedUnits[vedUnitOf[vedSel]] : null;
            int k = ok ? ved.InnerOf(vedSel) : -1;
            var cur = k >= 0 ? ved.Inner[k] : default(BuildingLevel);
            bool side = unit != null && unit.Class == PartClass.Wall;
            GUILayout.Label(unit == null ? "inner world: select a building" : "inner world of this " + (side ? "wall (side-scroller)" : "facility (box level)") + ": " + (k >= 0 ? cur.Level : "none"), small);
            GUI.enabled = k >= 0;
            int was = k >= 0 ? (int)cur.Entry : 0;
            int now = GUILayout.Toolbar(was, new[] { "hidden door", "wall panel", "blast" });
            if (k >= 0 && now != was) { ved.SetInner(vedSel, (InnerEntry)now, cur.Level); VehicleChanged(); }
            GUI.enabled = unit != null;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("none", GUILayout.Width(50))) { ved.SetInner(vedSel, InnerEntry.HiddenDoor, null); VehicleChanged(); }
            if (builtInSide == null) { builtInSide = new bool[SolidLevels.BuiltInLevels.Length]; for (int i = 0; i < builtInSide.Length; i++) builtInSide[i] = SolidLevels.Blueprint(SolidLevels.BuiltInLevels[i]).Side; }
            for (int i = 0; i < SolidLevels.BuiltInLevels.Length; i++)
            {
                string name = SolidLevels.BuiltInLevels[i];
                if (unit == null || builtInSide[i] != side) continue;
                if (GUILayout.Toggle(k >= 0 && cur.Level == name, name, GUI.skin.button) && !(k >= 0 && cur.Level == name)) { ved.SetInner(vedSel, k >= 0 ? cur.Entry : InnerEntry.HiddenDoor, name); VehicleChanged(); }
            }
            GUILayout.EndHorizontal();
            if (GUILayout.Button("uploaded levels...")) StartCoroutine(VedFetchLevels());
            if (vedLevelsMsg.Length > 0) GUILayout.Label(vedLevelsMsg, small);
            if (vedLevels != null && unit != null)
                foreach (var row in vedLevels)
                {
                    if ((row[1] == "side") != side) continue;   // 种类对不上的不列
                    bool on = k >= 0 && cur.Level == row[0];
                    if (GUILayout.Toggle(on, row[3] + "  (" + row[0].Substring(0, 6) + (row[2] == "mine" ? ", yours" : "") + ")", GUI.skin.button) && !on) { ved.SetInner(vedSel, k >= 0 ? cur.Entry : InnerEntry.HiddenDoor, row[0]); VehicleChanged(); }
                }
            GUI.enabled = true;
        }

        static bool[] builtInSide;   // 内置关卡各是不是横版（造一份关卡要时间：只算一次）

        /// <summary>服务器上的玩家关卡（与大厅里那张表同一个来源）：给建筑挂关卡时选。</summary>
        System.Collections.IEnumerator VedFetchLevels()
        {
            string http = HttpBase();
            if (http == null) { vedLevelsMsg = "the server address must end in /ws"; yield break; }
            vedLevelsMsg = "loading...";
            using (var req = UnityWebRequest.Get(http + "/levels?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { vedLevelsMsg = "list failed: " + req.error + " " + req.downloadHandler.text; yield break; }
                vedLevels = new List<string[]>();
                foreach (var line in req.downloadHandler.text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= 4) vedLevels.Add(f); }
                vedLevelsMsg = vedLevels.Count == 0 ? "no uploaded levels yet" : "";
            }
        }

        /// <summary>堡垒模式右边的数：几栋建筑、发电与耗电、还有什么问题（ARC-R302）。</summary>
        void FortSpecPanel()
        {
            var f = vedFort;
            if (f == null) return;
            GUILayout.Label("parts " + ved.Parts.Count + "   buildings " + f.Buildings + " (" + f.Walls + " walls, " + f.Facilities + " facilities)", small);
            GUILayout.Label("energy facilities " + f.Energy + "   workshops " + f.Workshops + "   doors " + f.Doors + "   with an inner world " + f.WithLevels, small);
            GUILayout.Label("power: makes " + f.Supply.ToString("0") + ", needs " + f.Demand.ToString("0") + " (driven vehicles take what is left)", small);
            if (!f.Valid)
            {
                GUILayout.Label("problems:", small);
                foreach (var why in f.Problems) GUILayout.Label("- " + why, small);
            }
        }

        /// <summary>保存就上传（ARC-R249）：本机也留一份蓝图文本（离线时还能打开），再传给服务器；服务器验证过收下，回编号。then 在上传成功之后调（试开用）。</summary>
        void VedSave(Action<string> then)
        {
            if (!VedValid) { EdSay("not saved: " + string.Join("; ", (ved.Fortress ? vedFort.Problems : vedSpec.Problems).ToArray())); return; }
            var bp = ved.ToBlueprint();
            string text = bp.ToText();
            Directory.CreateDirectory(VehicleDir);
            File.WriteAllText(Path.Combine(VehicleDir, bp.Name + (ved.Fortress ? ".fort.txt" : ".vehicle.txt")), text);
            StartCoroutine(VedUpload(text, then));
        }

        System.Collections.IEnumerator VedUpload(string text, Action<string> then)
        {
            string http = HttpBase();
            if (http == null) { EdSay("saved here only: the server address must end in /ws"); yield break; }
            vedBusy = true; EdSay("saving...");
            using (var req = new UnityWebRequest(http + "/" + VedKind + "?" + IdentityQuery(), "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(text));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "text/plain; charset=utf-8");
                yield return req.SendWebRequest();
                vedBusy = false;
                string said = req.downloadHandler.text;
                if (req.result != UnityWebRequest.Result.Success) { EdSay("saved here, not uploaded: " + (said.Length > 0 ? said : req.error) + (req.responseCode == 0 ? " (is the server running with --rooms?)" : "")); yield break; }
                vedSavedId = said.StartsWith("ok ", StringComparison.Ordinal) ? said.Substring(3).Trim() : null;
                EdSay("saved and uploaded (" + vedSavedId + ")");
                if (then != null && vedSavedId != null) then(vedSavedId);
            }
        }

        /// <summary>试开（ARC-R229、R230）：先存（上传），本机登记同一份（规则集的名字带着它），再进联网的载具试验场；离开试验场回到编辑器。</summary>
        void VedTestDrive()
        {
            if (ved.Fortress)
            {
                // 堡垒（ARC-R303）：存上去、本机登记同一份，进一局没有怪、造载具不花素材的 PvE（就是大厅里那一种测试情况），离开对局回编辑器
                VedSave(id =>
                {
                    string reg = Forts.Register(ved.ToBlueprint(), FortRules);
                    if (reg != Forts.RegisteredPrefix + id) { EdSay("the server's copy differs from this one (" + id + ")"); return; }
                    driveBack = true;
                    string q = "?mode=pve&fort=" + id + "&bots=0";
                    foreach (string s in PveTestCases.Sets[FortTryCase].Split(' ')) if (s.Length > 0) q += "&set=" + System.Uri.EscapeDataString(s);
                    ConnectTo(q, false);
                });
                return;
            }
            VedSave(id =>
            {
                string reg = Vehicles.Register(ved.ToBlueprint(), new VehicleRules());
                if (reg != Vehicles.RegisteredPrefix + id) { EdSay("the server's copy differs from this one (" + id + ")"); return; }
                driveBack = true;
                ConnectTo("?mode=vehicleyard&vehicle=" + id + "&bots=0", false);
            });
        }

        System.Collections.IEnumerator VedFetchList()
        {
            vedList.Clear(); vedListMsg = "loading...";
            string http = HttpBase();
            if (http == null) { vedListMsg = "the server address must end in /ws"; yield break; }
            using (var req = UnityWebRequest.Get(http + "/" + VedKind + "?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { vedListMsg = "list failed: " + req.error + " " + req.downloadHandler.text; yield break; }
                foreach (var line in req.downloadHandler.text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= 2) vedList.Add(f); }
                vedListMsg = vedList.Count == 0 ? (ved.Fortress ? "you have not saved a fortress yet" : "you have not saved a vehicle yet") : "";
            }
        }

        void VedOpenList()
        {
            GUILayout.Label(ved.Fortress ? "your fortresses (on the server)" : "your vehicles (on the server)", big);
            if (vedListMsg.Length > 0) GUILayout.Label(vedListMsg, small);
            edOpenScroll = GUILayout.BeginScrollView(edOpenScroll);
            foreach (var f in vedList)
                if (GUILayout.Button(f[1] + "  (" + f[0].Substring(0, 6) + ")")) StartCoroutine(VedOpen(f[0]));
            GUILayout.EndScrollView();
            if (GUILayout.Button("close")) vedOpenList = false;
        }

        System.Collections.IEnumerator VedOpen(string id)
        {
            string http = HttpBase();
            if (http == null) yield break;
            using (var req = UnityWebRequest.Get(http + "/" + VedKind + "/" + id))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { vedListMsg = "could not get it: " + req.error; yield break; }
                ved = VehicleEditor.FromBlueprint(Blueprint.Parse(req.downloadHandler.text)); vedSel = -1; vedOpenList = false;
                VehicleChanged(); vedSavedId = id; VedRefocus();
            }
        }

        // ---- 对局里造载具（ARC-R250 至 R258）：右上角“build a vehicle [N]”打开面板（B 已经是放信标），列出自己存过的载具和价钱，点 build 就在自家车间门口组装 ----
        bool vehPanel; string vehMsg = "";
        readonly List<string[]> vehList = new List<string[]>();
        readonly Dictionary<string, Blueprint> vehBp = new Dictionary<string, Blueprint>();
        readonly Dictionary<int, double> assembleAt = new Dictionary<int, double>();   // 实体 → 组装开始的时刻（毫秒）
        readonly Dictionary<int, float> assembleSec = new Dictionary<int, float>();
        Vector2 vehScroll;

        void VehPanelToggle() { vehPanel = !vehPanel; if (vehPanel) StartCoroutine(VehFetch()); }

        System.Collections.IEnumerator VehFetch()
        {
            vehList.Clear(); vehMsg = "loading your vehicles...";
            string http = HttpBase();
            if (http == null) { vehMsg = "the server address must end in /ws"; yield break; }
            using (var req = UnityWebRequest.Get(http + "/vehicles?" + IdentityQuery()))
            {
                yield return req.SendWebRequest();
                if (req.result != UnityWebRequest.Result.Success) { vehMsg = "list failed: " + req.error; yield break; }
                foreach (var line in req.downloadHandler.text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= 2) vehList.Add(f); }
            }
            vehMsg = vehList.Count == 0 ? "you have not saved a vehicle yet: build one in the editor (vehicle mode) first" : "";
            foreach (var f in vehList)
            {
                if (vehBp.ContainsKey(f[0])) continue;
                using (var req = UnityWebRequest.Get(http + "/vehicles/" + f[0]))
                {
                    yield return req.SendWebRequest();
                    if (req.result == UnityWebRequest.Result.Success) vehBp[f[0]] = Blueprint.Parse(req.downloadHandler.text);
                }
            }
        }

        void VehiclePanel(float w, float h)
        {
            var ev = Event.current;
            if (ev != null && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.N && GUIUtility.keyboardControl == 0 && Simulation.VehicleSlotCount(core.Rules) > 0) { VehPanelToggle(); ev.Use(); }
            if (!vehPanel) return;
            var r = new Rect(w * 0.5f - 230f, 90f, 460f, Mathf.Min(420f, h - 180f));
            GUILayout.BeginArea(r, boxStyle);
            GUILayout.Label("build a vehicle (it is assembled at your workshop door, " + core.Rules.Vehicles.BuildSec.ToString("0") + " s)", big);
            if (vehMsg.Length > 0) GUILayout.Label(vehMsg, small);
            vehScroll = GUILayout.BeginScrollView(vehScroll);
            foreach (var f in vehList)
            {
                Blueprint bp;
                GUILayout.BeginHorizontal();
                GUILayout.Label(f[1], GUILayout.Width(150));
                if (vehBp.TryGetValue(f[0], out bp))
                {
                    var cost = core.Rules.VehicleCost(bp);
                    var sb = new StringBuilder();
                    for (int m = 0; m < cost.Length; m++) if (cost[m] > 0) sb.Append(cost[m]).Append(' ').Append(core.Rules.Materials[m]).Append("  ");
                    GUILayout.Label((sb.Length == 0 ? "free" : sb.ToString()) + " | power " + VehiclePower(bp).ToString("0"), small, GUILayout.Width(200));   // 开着时耗堡垒的电（ARC-R274）
                    if (GUILayout.Button("build", GUILayout.Width(70))) { int n = core.WriteBuildVehicle(gearBuf, f[0]); NetSend(gearBuf, n); }
                }
                else GUILayout.Label("loading...", small);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("close [N]")) vehPanel = false;
            GUILayout.EndArea();
        }

        void VehicleBuiltEvent(ClientEvent e)
        {
            assembleAt[e.A] = clockMs; assembleSec[e.A] = e.C / (float)core.Rules.TickHz;
            if (core.Entity >= 0 && Vector2.Distance(new Vector2(core.Predicted.Pos.X, core.Predicted.Pos.Z), new Vector2(e.X, e.Z)) < 400f) Feed("a vehicle is being assembled at the workshop door");
        }

        void VehicleRefusedEvent(ClientEvent e)
        {
            if (e.A != core.Entity) return;
            var why = (VehicleRefusal)e.B;
            Feed(why == VehicleRefusal.NoMaterials ? "not enough materials for that vehicle" : why == VehicleRefusal.NoRoom ? "too many vehicles in this match" : why == VehicleRefusal.NotAVehicle ? "that vehicle is not on the server" : "you cannot build vehicles here (only at your own fortress)");
        }

        /// <summary>这辆组装到几成了（0 到 1）；不是在组装的（或者没看到开始）是 1。</summary>
        float AssemblyDone(int id)
        {
            double at; float sec;
            if (!assembleAt.TryGetValue(id, out at) || !assembleSec.TryGetValue(id, out sec) || sec <= 0f) return 1f;
            float t = (float)((clockMs - at) / 1000.0 / sec);
            if (t >= 1f) { assembleAt.Remove(id); assembleSec.Remove(id); return 1f; }
            return Mathf.Max(0f, t);
        }

        // ---- 变形的画面（ARC-R270）：零件按机构此刻走到哪儿摆（VehicleRig.Pose，与模拟定型同一个），不是另做的变身动画 ----
        bool transformTap;
        readonly Dictionary<Blueprint, VehicleRig> rigs = new Dictionary<Blueprint, VehicleRig>();
        struct Morph { public double At; public float Sec; public int To; }
        readonly Dictionary<int, Morph> morphs = new Dictionary<int, Morph>();   // 实体 → 正在变的那一次

        void VehicleTransformEvent(ClientEvent e) { morphs[e.A] = new Morph { At = clockMs, Sec = e.C / (float)core.Rules.TickHz, To = e.B }; }

        // ---- 攻击组件的画面（ARC-R268、R269；占位画法）：激光炮开火画一道光，铁笼从天上落到落点、落下后停一会儿（套住是金色，落空是灰色） ----
        struct ArmShot { public int Owner, Part, Target; public double At; }
        readonly List<ArmShot> armShots = new List<ArmShot>();
        struct CageThrow { public int Owner; public Vector3 At; public double Start, End; public float Sec; public int Stage; }
        readonly List<CageThrow> cages = new List<CageThrow>();
        const float ArmBeamMs = 150f, CageStayMs = 800f;

        readonly Dictionary<Blueprint, float> vehPower = new Dictionary<Blueprint, float>();
        /// <summary>
        /// 开着的车的火箭与风扇（占位画法；ARC-R289：自己的、别人的都画）：火箭冲刺时每支火箭朝冲的反方向喷火、火箭跳往上冲时朝下喷火（火箭能转向，ARC-R282）；
        /// 有电时风扇往前吹出几道风（ARC-R267）。pos、facing 是车在画面上的位置、车头；dashDir 是冲的方向（自己的取预测的，别人的取画面上的移动方向）。
        /// </summary>
        void DrawVehicleFx(Blueprint bp, Vector3 pos, float facing, bool dash, Vector3 dashDir, bool rocketUp, bool noPower)
        {
            if (bp == null || noPower) return;
            float c = Mathf.Cos(facing), s = Mathf.Sin(facing);
            for (int k = 0; k < bp.Parts.Length; k++)
            {
                var p = bp.Parts[k];
                if (p.Vehicle != VehicleKind.Rocket && p.Vehicle != VehicleKind.Fan) continue;
                var q = p.Pos;
                var at = pos + new Vector3(q.X * c - q.Z * s, q.Y, q.X * s + q.Z * c);
                if (p.Vehicle == VehicleKind.Rocket)
                {
                    Vector3 back = dash && dashDir.sqrMagnitude > 0.01f ? -dashDir.normalized : rocketUp ? Vector3.down : Vector3.zero;
                    if (back != Vector3.zero) view.DrawBeam(at, at + back * 1.6f, new Color(1f, 0.55f, 0.1f), 0.22f);
                    continue;
                }
                var a = VehicleSpec.Facing(p);
                var dir = new Vector3(a.X * c - a.Z * s, a.Y, a.X * s + a.Z * c);
                float reach = core.Rules.Vehicles.FanReach;
                for (int n = 0; n < 3; n++)
                {
                    float t = Mathf.Repeat((float)(clockMs / 1000.0) * 2f + n / 3f, 1f);
                    var side = new Vector3(-dir.z, 0f, dir.x) * ((n - 1) * 0.35f);
                    view.DrawBeam(at + side + dir * (t * reach), at + side + dir * Mathf.Min(reach, t * reach + 0.8f), new Color(0.85f, 0.95f, 1f, 0.6f * (1f - t)), 0.04f);
                }
            }
        }

        // ---- 贴地在干活的移动组件动起来（ARC-R232“至少从外部能看到这个贴地组件在动”，ARC-R289）：按车在画面上走过的路程转轮子、迈腿、走履带 ----
        struct Rolling { public Vector3 Last; public float Travel; public Vector3 Dir; }
        readonly Dictionary<int, Rolling> rolling = new Dictionary<int, Rolling>();
        readonly Dictionary<int, bool[]> working = new Dictionary<int, bool[]>();

        /// <summary>这辆车（实体 id）在画面上一共走了多远（米），顺便记下最近往哪走（别人的火箭冲刺朝哪喷火用）。一帧挪了好几米的算瞬移，不算路程。</summary>
        float Roll(int id, Vector3 pos, out Vector3 dir)
        {
            Rolling r;
            if (!rolling.TryGetValue(id, out r)) r = new Rolling { Last = pos };
            var d = pos - r.Last; d.y = 0f;
            float m = d.magnitude;
            if (m < 4f) { r.Travel += m; if (m > 0.01f) r.Dir = d / m; }
            r.Last = pos; rolling[id] = r;
            dir = r.Dir;
            return r.Travel;
        }

        /// <summary>这种单位（形态）的车哪几件零件是在干活的移动组件（VehicleSpec.Contact，与模拟定型同一个；按单位记下来）。</summary>
        bool[] Working(int unit)
        {
            bool[] w;
            if (working.TryGetValue(unit, out w)) return w;
            var def = core.Rules.Units[Mathf.Clamp(unit, 0, core.Rules.Units.Length - 1)];
            if (def.Vehicle == null) return null;
            var spec = VehicleSpec.Of(def.Vehicle, core.Rules.Vehicles);
            w = def.Form == 1 && spec.FormB != null ? spec.FormB.Contact : spec.Contact;
            working[unit] = w;
            return w;
        }

        /// <summary>画一辆有人开着的车：零件按机构此刻的位置、移动组件动起来、火箭风扇的样子（自己的、别人的同一段，ARC-R289）。</summary>
        void DrawDriven(int id, int unit, Vector3 pos, float facing, int faction, float shield01, bool dash, Vector3 dashDir, bool rocketUp, bool noPower)
        {
            var bp = PosedVehicle(id, unit, !noPower);
            Vector3 moved;
            float travel = Roll(id, pos, out moved);
            view.DrawVehicle(pos, facing, bp, faction, shield01, Working(unit), travel, (float)(clockMs * 0.001));
            DrawVehicleFx(bp, pos, facing, dash, dash && dashDir.sqrMagnitude < 0.01f ? moved : dashDir, rocketUp, noPower);
        }

        /// <summary>这辆车开着时耗多少电（ARC-R274；算一次记下来）。</summary>
        float VehiclePower(Blueprint bp) { float w; if (!vehPower.TryGetValue(bp, out w)) { w = VehicleSpec.Of(bp, core.Rules.Vehicles).Power; vehPower[bp] = w; } return w; }

        /// <summary>
        /// 开着车时护盾条下面的格子（ARC-R291，用户 2026-12-13 23:32：“车里的技能格换成载具自己的，变形，闪避，近战攻击，远程攻击”）：
        /// 变形（T，点格子也行）：收起、展开、正在变；闪避：火箭跳（没变形的地面车，空格）、火箭冲刺（变形以后，Shift）、空中冲刺（浮空车，Shift），冷却秒数；
        /// 近战：几片锯齿，变形以后乘几倍；远程：几件火炮、激光炮、铁笼（按住攻击键轮流开火），变形以后标题换成打首领乘几倍（格子窄，写在标题里）。没有的写“-”。
        /// </summary>
        void VehicleSlots(float sx, float sy, float sw, float gap)
        {
            var rules = core.Rules; var def = rules.Units[core.Unit]; int hz = rules.TickHz;
            var bp = def.Vehicle;
            int saws = 0, guns = 0;
            foreach (var p in bp.Parts) { if (p.Vehicle == VehicleKind.Saw) saws++; if (p.Vehicle == VehicleKind.Cannon || p.Vehicle == VehicleKind.Laser || p.Vehicle == VehicleKind.Cage) guns++; }
            Color off = new Color(0.85f, 0.85f, 0.85f);
            // 变形
            bool canMorph = def.OtherForm >= 0;
            Morph m; bool morphing = morphs.TryGetValue(core.Entity, out m) && (clockMs - m.At) / 1000.0 < m.Sec;
            var tr = new Rect(sx, sy, sw, sw);
            Slot(tr, T("transform", "变形"), !canMorph ? "-" : morphing ? "..." : def.Form == 1 ? T("open", "展开") : T("closed", "收起"), canMorph ? "T" : "", canMorph && !core.Predicted.NoPower ? Color.white : off);
            if (canMorph && GUI.Button(tr, GUIContent.none, GUIStyle.none)) transformTap = true;   // 点这一格也是变形（原来驾驶室里的按钮）
            sx += sw + gap;
            // 闪避（火箭）
            bool hover = def.OwnMobility && def.Mobility.Hover, jump = !hover && def.Form == 0;
            int cd = core.Predicted.DodgeCd;
            string dodgeTitle = hover ? T("air dash", "空中冲刺") : jump ? T("rocket jump", "火箭跳") : T("rocket dash", "火箭冲刺");
            Slot(new Rect(sx, sy, sw, sw), def.RocketCount == 0 ? T("dodge", "闪避") : dodgeTitle, def.RocketCount == 0 ? "-" : cd > 0 ? (cd / (float)hz).ToString("F1") : T("ready", "就绪"), def.RocketCount == 0 ? "" : jump ? "Space" : "Shift", def.RocketCount > 0 && cd == 0 && !core.Predicted.NoPower ? Color.white : off);
            sx += sw + gap;
            // 近战（锯齿）
            float mul = (def.Form == 1 ? rules.Vehicles.SawTransformedMul : 1f) * rules.Vehicles.SawSizeMul[(int)def.VehicleSize];
            Slot(new Rect(sx, sy, sw, sw), T("melee", "近战"), saws == 0 ? "-" : saws + " x" + mul.ToString("0.#"), "", saws > 0 && !core.Predicted.NoPower ? (def.Form == 1 ? new Color(1f, 0.85f, 0.7f) : Color.white) : off);
            sx += sw + gap;
            // 远程（火炮、激光炮、铁笼）
            Slot(new Rect(sx, sy, sw, sw), def.Form == 1 && guns > 0 ? T("chief x", "首领x") + rules.Vehicles.RangedBossMul.ToString("0.#") : T("ranged", "远程"), guns == 0 ? "-" : guns.ToString(), guns > 0 ? "LMB" : "", guns > 0 && !core.Predicted.NoPower ? (def.Form == 1 ? new Color(1f, 0.85f, 0.7f) : Color.white) : off);   // 变形以后打首领加强（ARC-R293）
        }

        void VehicleFireEvent(ClientEvent e) { armShots.Add(new ArmShot { Owner = e.A, Part = e.B, Target = (int)e.C, At = clockMs }); }

        void VehicleCageEvent(ClientEvent e)
        {
            if (e.C == 0) { cages.Add(new CageThrow { Owner = e.A, At = new Vector3(e.X, GroundY(e.X, e.Z), e.Z), Start = clockMs, Sec = core.Rules.Vehicles.CageWindupSec }); return; }
            for (int i = cages.Count - 1; i >= 0; i--)
                if (cages[i].Owner == e.A && cages[i].Stage == 0) { var c = cages[i]; c.Stage = (int)e.C; c.End = clockMs; cages[i] = c; break; }
            if (e.A == core.Entity) Feed(e.C == 1 ? "the cage caught an energy animal" : "the cage missed");
        }

        /// <summary>实体 id（单位 unit）的车上第 part 件零件此刻在哪（画面坐标；车头朝 facing）。没有这件返回假。</summary>
        bool ArmWorld(int id, int part, out Vector3 at)
        {
            at = Vector3.zero;
            Vector3 p; float facing; int unit;
            if (id == core.Entity && core.Alive) { p = SelfRenderPos(); facing = core.Predicted.Facing; unit = core.Unit; }
            else { RemoteEntity e; if (!core.GetRemote(id, clockMs, out e) || !e.Alive) return false; p = new Vector3(e.Pos.X, e.Y, e.Pos.Z); facing = e.Facing; unit = e.Unit; }
            var bp = PosedVehicle(id, unit, true);
            if (bp == null || part < 0 || part >= bp.Parts.Length) return false;
            var q = bp.Parts[part].Pos;
            float c = Mathf.Cos(facing), s = Mathf.Sin(facing);
            at = p + new Vector3(q.X * c - q.Z * s, q.Y, q.X * s + q.Z * c);
            return true;
        }

        void DrawArmFx()
        {
            float bc = core.Rules.SightHeight;
            for (int i = armShots.Count - 1; i >= 0; i--)
            {
                var a = armShots[i];
                float t = (float)(clockMs - a.At) / ArmBeamMs;
                if (t >= 1f) { armShots.RemoveAt(i); continue; }
                Vector3 from, to; RemoteEntity te;
                int unit = a.Owner == core.Entity ? core.Unit : -1;
                RemoteEntity oe; if (unit < 0 && core.GetRemote(a.Owner, clockMs, out oe)) unit = oe.Unit;
                var fort = core.Terrain != null ? core.Terrain.Fort : null;
                if (unit == MatchRuleSet.UnitFortBuilding && fort != null && fort.Parts != null)
                {
                    // 堡垒墙上的攻击组件开的火（ARC-R298）：第 part 块是堡垒蓝图里的那一块，光从它的顶上出去（与模拟里一样）
                    if (a.Part < 0 || a.Part >= fort.Parts.Length || fort.Parts[a.Part].Vehicle != VehicleKind.Laser || !Bake.IsAttachment(fort.Parts[a.Part])) { armShots.RemoveAt(i); continue; }
                    var sd = fort.Solids.Items[a.Part];
                    from = new Vector3(sd.Centre.X, sd.Max.Y + 0.1f, sd.Centre.Z);
                }
                else
                {
                    if (!ArmWorld(a.Owner, a.Part, out from)) continue;
                    var bp = unit >= 0 ? core.Rules.Units[Mathf.Clamp(unit, 0, core.Rules.Units.Length - 1)].Vehicle : null;
                    if (bp == null || a.Part >= bp.Parts.Length || bp.Parts[a.Part].Vehicle != VehicleKind.Laser) { armShots.RemoveAt(i); continue; }   // 火炮另有弹道
                }
                if (a.Target == core.Entity && core.Alive) to = SelfRenderPos() + Vector3.up * bc;
                else if (core.GetRemote(a.Target, clockMs, out te) && te.Alive) to = new Vector3(te.Pos.X, te.Y + bc, te.Pos.Z);
                else continue;
                view.DrawBeam(from, to, Color.Lerp(new Color(1f, 0.3f, 0.75f), Color.white, 1f - t), 0.08f * (1f - t) + 0.02f);
            }
            float rad = core.Rules.Vehicles.CageCatchRadius * 0.75f;
            for (int i = cages.Count - 1; i >= 0; i--)
            {
                var c = cages[i];
                float drop;
                Color col = new Color(0.55f, 0.45f, 0.3f);
                if (c.Stage == 0) drop = 6f * (1f - Mathf.Clamp01((float)(clockMs - c.Start) / 1000f / Mathf.Max(0.05f, c.Sec)));
                else
                {
                    if (clockMs - c.End > CageStayMs) { cages.RemoveAt(i); continue; }
                    drop = 0f; col = c.Stage == 1 ? new Color(1f, 0.85f, 0.3f) : new Color(0.45f, 0.45f, 0.45f);
                }
                var b = c.At + Vector3.up * drop;
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    var foot = b + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    float nx = (k + 1) * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    var next = b + new Vector3(Mathf.Cos(nx) * rad, 0f, Mathf.Sin(nx) * rad);
                    view.DrawBeam(foot, foot + Vector3.up * 1.6f, col, 0.07f);
                    view.DrawBeam(foot + Vector3.up * 1.6f, next + Vector3.up * 1.6f, col, 0.07f);
                }
            }
        }

        /// <summary>这个实体开着（或停着）的那辆车此刻的零件位置：形态 0 或 1；正在变的按变到几成摆。driven：有人开着，来回摆的机构在摆（ARC-R260；自己断了电不摆）。</summary>
        Blueprint PosedVehicle(int id, int unit, bool driven)
        {
            var def = core.Rules.Units[Mathf.Clamp(unit, 0, core.Rules.Units.Length - 1)];
            var bp = def.Vehicle;
            if (bp == null) return null;
            VehicleRig rig;
            if (!rigs.TryGetValue(bp, out rig)) { rig = new VehicleRig(bp); rigs[bp] = rig; }
            if (!rig.HasJoints) return bp;
            float f = def.Form;
            Morph m;
            if (morphs.TryGetValue(id, out m))
            {
                float t = m.Sec > 0f ? (float)((clockMs - m.At) / 1000.0 / m.Sec) : 1f;
                int to = Mathf.Clamp(m.To, 0, core.Rules.Units.Length - 1);
                float target = core.Rules.Units[to].Form;
                if (t >= 1f && unit == to) morphs.Remove(id);
                else f = Mathf.Lerp(1f - target, target, Mathf.Clamp01(t));
            }
            float swing = driven && rig.HasSwing && !(id == core.Entity && core.Predicted.NoPower) ? VehicleRig.SwingAt(core.RenderTick(clockMs), core.Rules.TickHz, core.Rules.Vehicles.SwingPeriodSec) : 0f;
            return rig.Pose(f, swing);
        }
    }
}
