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
        string vedDeleteAsk;                  // 列表里点了 delete、等再点一次确认的那一份（ARC-R338）
        bool vedOpenList; readonly List<string[]> vedList = new List<string[]>(); string vedListMsg = "";
        bool vedHasGhost; BlueprintPart vedGhost; int vedGhostTarget = -1; Vec3 vedGhostNormal, vedGhostHit;
        float vedGhostYaw, vedGhostPitch, vedGhostRoll;   // 拿在手上的那一件的角度（拿着的时候也能按 R、T、F 先转好）
        bool driveBack;                       // 从编辑器去试开的：离开试验场回编辑器
        bool vedFortMech; float vedFortMoveSec;   // 堡垒模式：有没有机关、机关走一趟要几秒（最慢的那个）；零件变了重算（VehicleChanged）
        int vedPressPart = -1; float vedPressY; bool vedHeightByWall;   // 直接按住浮空组里的一件纵向拖（ARC-R437“粘上了浮空组件的外墙可以被纵向拖动”，r322）：按在哪一件上、按下时鼠标的高度、这一次的拖动是不是这样开始的
        const float WallDragStartPx = 10f;   // 按住以后纵向挪过这么多才算拖（免得点选时手一抖就改了高度）
        bool vedHeightDrag, vedHeightHeld; float vedHeightFromY, vedHeightFrom;   // 堡垒模式：纵向拖动定浮空高度（ARC-R436、R437）——开着这个按钮时，按住往上、往下拖，选中的那一组跟着升降
        const float HeightDragPx = 16f;   // 纵向拖动：拖这么多（界面的单位）升降一档
        bool vedLiftOn; float vedLiftF;       // 堡垒模式：看浮空组升起来的样子（对局里开局就浮着，ARC-R399）；开着时不能改零件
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
            vedFortMech = false; vedFortMoveSec = 0f;
            if (ved.Fortress && ved.Parts.Count > 0) { var rig = new VehicleRig(new Blueprint { Name = "f", Version = 1, Parts = ved.Parts.ToArray() }, true); vedFortMech = rig.HasJoints; vedFortMoveSec = rig.TransformSec(FortRules.Vehicles); }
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
            if (furnOn && (furnPart < 0 || furnPart >= ved.Parts.Count || !ved.CanFurnish(furnPart))) FurnishToggle(false, -1);   // 换了一份蓝图、那座设施没了：退出来
            if (furnOn) { FurnishDraw(plot); return; }   // 给设施屋里摆家具（ARC-R446，P0cApp.Furniture.cs）
            // 升起来的样子：浮空组按升回去的速度升到各自定的高度（ARC-R436、R403）。纵向拖动定高度时也是看着这个样子拖
            bool canLift = ved.Fortress && vedFort != null && vedFort.LiftGroup != null && vedFort.FloatGroups > 0;
            if (!canLift) vedLiftOn = false;
            if (!canLift || vedSel < 0 || vedSel >= vedFort.LiftGroup.Length || vedFort.LiftGroup[vedSel] < 0) { vedHeightDrag = false; vedHeightHeld = false; }
            vedLiftF = canLift ? Mathf.MoveTowards(vedLiftF, vedLiftOn || vedHeightDrag ? 1f : 0f, Time.unscaledDeltaTime * FortRules.Pve.Fort.FloatRiseSpeed / FortRules.Pve.Fort.FloatHeight) : 0f;
            if (vedLiftF > 0f) { view.DrawVehicleEditor(ved.Lifted(vedFort.LiftGroup, vedFort.LiftHeight, vedLiftF), vedSel, false, vedGhost, plot); return; }
            if (ved.Fortress && vedMechOn)
            {
                // 堡垒的机关开着：照闲逛时那样自己来回动（ARC-R389；与 FortMechanisms.Pose 同一个节拍）
                var fr = FortRules; float move = Mathf.Max(0.001f, vedFortMoveSec);
                float f = FortMechanisms.Phase(Time.unscaledTimeAsDouble, move, fr.Pve.Fort.MechHoldSec);
                float swing = VehicleRig.SwingAt(Time.unscaledTimeAsDouble * fr.TickHz, fr.TickHz, fr.Vehicles.SwingPeriodSec);
                view.DrawVehicleEditor(new List<BlueprintPart>(ved.Preview(f, swing).Parts), vedSel, false, vedGhost, plot);
            }
            else if (vedMechF > 0f && !ved.Fortress) view.DrawVehicleEditor(new List<BlueprintPart>(ved.Preview(vedMechF).Parts), vedSel, false, vedGhost);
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
            if (furnOn) { vedHasGhost = false; FurnishEvents(e, m, overUi, scale); return; }
            if (vedHeightDrag)
            {
                // 纵向拖动定浮空高度（ARC-R437：鼠标或者触屏拖动）：按住往上拖变高、往下拖变低，每 HeightDragPx 一档（1 米）；松开就定下了
                vedHasGhost = false;
                if (e.type == EventType.MouseDown && e.button == 0 && !overUi) { vedHeightHeld = true; vedHeightFromY = m.y; vedHeightFrom = vedFort.LiftHeight[vedFort.LiftGroup[vedSel]]; e.Use(); }
                else if (e.type == EventType.MouseDrag && vedHeightHeld)
                {
                    float want = vedHeightFrom + (vedHeightFromY - m.y) / HeightDragPx * FortRules.Pve.Fort.FloatHeightStep;
                    float now = vedFort.LiftHeight[vedFort.LiftGroup[vedSel]];
                    if (ved.SetFloatHeight(vedFort.LiftGroup, vedSel, want, FortRules.Pve.Fort) != now) VehicleChanged();
                    e.Use();
                }
                else if (e.type == EventType.MouseUp) { vedHeightHeld = false; if (vedHeightByWall) { vedHeightByWall = false; vedHeightDrag = false; } }   // 直接拖外墙开始的：松手就回到平常的搭建
                return;
            }
            if (vedMechOn || vedMechF > 0f || vedLiftOn || vedLiftF > 0f) { vedHasGhost = false; return; }   // 机构开着（预览全开的样子）：不能改零件，先关上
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
                    else if (e.button == 0)
                    {
                        vedSel = target;
                        // 按在浮空组里的一件上：记下来，接着纵向拖就是定这一组的浮空高度
                        bool floats = ved.Fortress && target >= 0 && vedFort != null && vedFort.LiftGroup != null && target < vedFort.LiftGroup.Length && vedFort.LiftGroup[target] >= 0;
                        vedPressPart = floats ? target : -1; vedPressY = m.y;
                    }
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (vedPressPart < 0 || vedPressPart != vedSel || Mathf.Abs(m.y - vedPressY) < WallDragStartPx) break;
                    vedHeightDrag = true; vedHeightByWall = true; vedHeightHeld = true; vedHeightFromY = vedPressY; vedHeightFrom = vedFort.LiftHeight[vedFort.LiftGroup[vedSel]];
                    vedPressPart = -1;
                    e.Use();
                    break;
                case EventType.MouseUp:
                    vedPressPart = -1;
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
            EdTopBegin(w);
            EdModeToggle();
            string name = GUILayout.TextField(ved.Name, 40, EdW(180));
            if (name != ved.Name) { ved.Name = name; VehicleChanged(); }
            if (GUILayout.Button("new", EdW(70))) { ved = new VehicleEditor(ved.Fortress); vedSel = -1; VehicleChanged(); VedRefocus(); }
            GUI.enabled = false; GUILayout.Button("", EdW(60)); GUI.enabled = true;
            if (GUILayout.Button("open...", EdW(64))) { vedOpenList = !vedOpenList; vedDeleteAsk = null; if (vedOpenList) StartCoroutine(VedFetchList()); }
            GUI.enabled = false; GUILayout.Button("", EdW(EdWireW)); GUI.enabled = true;
            GUI.enabled = VedValid && !vedBusy;
            if (GUILayout.Button(ved.Fortress ? "TRY IN PVE" : "TEST DRIVE", EdW(96))) VedTestDrive();
            GUI.enabled = !vedBusy;   // 不合规的也能存（TPL-R53），只是不能分享
            if (GUILayout.Button(vedSavedId != null ? "SAVED" : VedValid ? "SAVE (uploads)" : "SAVE (not shared)", EdW(110))) VedSave(null);
            GUI.enabled = false; GUILayout.Button("", EdW(EdUploadW)); GUI.enabled = true;
            EdTopEnd(w);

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
                string title = vedHolding >= 0 ? "in hand: " + ved.Pieces[vedHolding].Name : sel ? (ved.Fortress && Bake.IsFloat(p) ? "float component" : PartTitle(p)) : "nothing selected";   // 堡垒上的浮空器叫浮空组件（ARC-R405）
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
                GUI.enabled = sel && !vedMechOn && !vedLiftOn && !vedHeightDrag && !furnOn;   // 机构开着、看升起来的样子、摆家具的时候不能删零件（那时点画面也不改零件）
                if (GUILayout.Button("delete [X]")) VedDelete();
                // 机构：开着时转多少、伸多少（ARC-R270）。不是机构的灰着，位置不变（ARC-R209）
                bool mech = sel && VehicleRig.IsJoint(p.Vehicle);
                GUI.enabled = mech && !vedMechOn;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("travel -")) { ved.ChangeTravel(vedSel, -1); VehicleChanged(); }
                GUILayout.Label(mech ? (p.Vehicle == VehicleKind.Hinge ? p.Travel.ToString("0") + " deg" : p.Vehicle == VehicleKind.Swing ? "+/-" + p.Travel.ToString("0") + " deg" : p.Travel.ToString("0.00") + " m") : "", small, GUILayout.Width(60));
                if (GUILayout.Button("travel +")) { ved.ChangeTravel(vedSel, 1); VehicleChanged(); }
                GUILayout.EndHorizontal();
                // 浮空高度（ARC-R436、R437）：选中的这一件在浮空组里时，按下这个按钮，再在画面上按住纵向拖动，这一组跟着升降
                if (ved.Fortress)
                {
                    int lg = sel && vedSel >= 0 && vedFort != null && vedFort.LiftGroup != null && vedSel < vedFort.LiftGroup.Length ? vedFort.LiftGroup[vedSel] : -1;   // 这一趟里刚按了删除：选中的已经没了（r321：原来这里越界报错）
                    GUI.enabled = lg >= 0 && !vedMechOn;
                    vedHeightDrag = GUILayout.Toggle(vedHeightDrag && lg >= 0, lg >= 0 ? "float height " + vedFort.LiftHeight[lg].ToString("0") + " m  " + (vedHeightDrag ? "(drag up / down)" : "(press to drag)") : "float height", GUI.skin.button);
                }
                GUI.enabled = true;
                if (ved.Fortress) FurnishButton(sel && vedSel >= 0);   // 给设施屋里摆家具（ARC-R446）
                if (ved.Fortress) InnerLevelPanel(sel && vedSel >= 0);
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
            // 载具：有变形用的机构才开得了。堡垒：有机关就开得了——对局里收着不动（ARC-R296），开着看的是闲逛时自己来回动的样子（ARC-R389）
            GUI.enabled = (ved.Fortress ? vedFortMech : vedSpec != null && vedSpec.FormB != null) && !vedLiftOn;
            if (!GUI.enabled) vedMechOn = false;
            vedMechOn = GUILayout.Toggle(vedMechOn, vedMechOn ? "mechanisms ON" : "mechanisms off", GUI.skin.button, GUILayout.Height(28), GUILayout.Width(130));   // 编辑器里的机构开关（ARC-R270）
            GUI.enabled = ved.Fortress && vedFort != null && vedFort.LiftGroup != null && vedFort.FloatGroups > 0 && !vedMechOn;
            if (ved.Fortress) vedLiftOn = GUILayout.Toggle(vedLiftOn && GUI.enabled, vedLiftOn ? "lifted ON" : "lifted off", GUI.skin.button, GUILayout.Height(28), GUILayout.Width(100));   // 看浮空组升起来的样子（ARC-R399）
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            if (furnOn) FurnishGui(w, h);
            VehicleEditorEvents(w, h, Mathf.Max(1f, Screen.height / 720f));   // 与关卡编辑器同一个比例（界面按 720 行高放大画）
        }

        /// <summary>编辑器顶上第一个按钮：关卡 / 载具 / 堡垒（ARC-R226 同一个入口；R299 堡垒模式）。三种模式都画在同一个位置。</summary>
        void EdModeToggle()
        {
            int was = !edVehicle ? 0 : ved.Fortress ? 2 : 1;
            int now = GUILayout.Toolbar(was, new[] { "level", "vehicle", "fortress" }, EdW(190));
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
            if (p.Class == PartClass.Facility) return Facilities.Of(p.Kind).Name;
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
            int k = ok ? ved.InnerOf(vedSel, vedUnitOf) : -1;   // vedUnitOf 是改动时定型一次的结果：不每帧再定型
            var cur = k >= 0 ? ved.Inner[k] : default(BuildingLevel);
            bool side = unit != null && unit.Class == PartClass.Wall;
            // 指挥室不是内部世界、敌人进不去（ARC-R354）：不能挂关卡，下面的选项灰着（位置不变，ARC-R209）
            bool command = unit != null && unit.Kind == FacilityKind.Command;
            if (command) unit = null;
            GUILayout.Label(command ? "command room: no inner world (enemies cannot enter or infiltrate it)" : unit == null ? "inner world: select a building" : "inner world of this " + (side ? "wall (side-scroller)" : "facility (box level)") + ": " + (k >= 0 ? cur.Level : "none"), small);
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
            vedLevelsMsg = "loading...";
            return Http("GET", "/levels?" + IdentityQuery(),
                text => { vedLevels = Rows(text, 4); vedLevelsMsg = vedLevels.Count == 0 ? "no uploaded levels yet" : ""; },
                why => vedLevelsMsg = "list failed: " + why);
        }

        /// <summary>堡垒模式右边的数：几栋建筑、发电与耗电、还有什么问题（ARC-R302）。</summary>
        void FortSpecPanel()
        {
            var f = vedFort;
            if (f == null) return;
            GUILayout.Label("parts " + ved.Parts.Count + "   buildings " + f.Buildings + " (" + f.Walls + " walls, " + f.Facilities + " facilities)", small);
            GUILayout.Label("energy facilities " + f.Energy + "   robot workshops " + f.Workshops + "   vehicle workshops " + f.VehicleWorkshops + "   command rooms " + f.Commands + "   doors " + f.Doors + "   with an inner world " + f.WithLevels, small);
            if (f.Floats > 0) GUILayout.Label("float components " + f.Floats + "   floating: " + f.FloatingParts + " parts in " + f.FloatGroups + (f.FloatGroups == 1 ? " group" : " groups") + " (they hang " + string.Join(" / ", System.Array.ConvertAll(f.LiftHeight, v => v.ToString("0"))) + " m up in a match)", small);   // 空中堡垒（ARC-R398、R436：每组浮多高是玩家定的）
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
            if (!VedValid && then != null) { EdSay("not valid: " + string.Join("; ", (ved.Fortress ? vedFort.Problems : vedSpec.Problems).ToArray())); return; }   // 不合规的照样存、只是不能分享（TPL-R53）；试开要合规
            var bp = ved.ToBlueprint();
            string text = bp.ToText();
            Directory.CreateDirectory(VehicleDir);
            File.WriteAllText(Path.Combine(VehicleDir, bp.Name + (ved.Fortress ? ".fort.txt" : ".vehicle.txt")), text);
            StartCoroutine(VedUpload(text, then));
        }

        System.Collections.IEnumerator VedUpload(string text, Action<string> then)
        {
            vedBusy = true; EdSay("saving...");
            return Http("POST", "/" + VedKind + "?" + IdentityQuery(),
                said =>
                {
                    vedBusy = false;
                    string first = said.Split('\n')[0];   // 第一行“ok 编号”；不合规的第二行“incomplete: 缺什么”（存了，只有自己用得了）
                    vedSavedId = first.StartsWith("ok ", StringComparison.Ordinal) ? first.Substring(3).Trim() : null;
                    EdSay(said.Contains("\nincomplete") ? T("saved, but not valid: only you can use it (not shared) (", "存了，但不合规：只有你自己能用，不能分享（") + vedSavedId + ")" : "saved and uploaded (" + vedSavedId + ")");
                    if (then != null && vedSavedId != null) then(vedSavedId);
                },
                why => { vedBusy = false; EdSay("saved here, not uploaded: " + why); },
                text);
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
            return Http("GET", "/" + VedKind + "?" + IdentityQuery(),
                text => { vedList.AddRange(Rows(text, 2)); vedListMsg = vedList.Count == 0 ? (ved.Fortress ? "you have not saved a fortress yet" : "you have not saved a vehicle yet") : ""; },
                why => vedListMsg = "list failed: " + why);
        }

    }
}
