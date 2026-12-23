// 关卡编辑器：保存、试玩、上传、界面、打开列表（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：EditorSave、EditorUpload、SafeName、EditorLoad、EditorNew、EditorGui、EditorOpenList
using System;
using System.Collections.Generic;
using System.IO;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>存在本机（ARC-R187）：什么时候都能存。通关过这一份的，录像一起存（以后打开就能直接上传）；没通关的是草稿，旧的录像删掉（它对的是旧版本）。</summary>
        void EditorSave()
        {
            string proofText, why;
            string level = ed.SaveDraft(edProof, out proofText, out why);
            if (level == null) { EdSay("not saved: " + why); return; }
            string file = SafeName(ed.Name);
            Directory.CreateDirectory(LevelDir);
            File.WriteAllText(Path.Combine(LevelDir, file + ".level.txt"), level);
            string proofFile = Path.Combine(LevelDir, file + ".proof.txt");
            if (proofText != null) File.WriteAllText(proofFile, proofText); else if (File.Exists(proofFile)) File.Delete(proofFile);
            EdSay((proofText != null ? "saved (cleared: can be uploaded) " : "saved as a draft (clear it to upload) ") + file + " to " + LevelDir);
        }

        /// <summary>传上服务器（ARC-R186）：录像核对过（LevelUpload.Of），两段文字拼成一份发过去，服务器再核对一遍。</summary>
        void EditorUpload()
        {
            string why, body = LevelUpload.Of(ed.ToBlueprint(), edProof, out why);
            if (body == null) { EdSay("not uploaded: " + why); return; }
            EdSay("uploading...");
            StartCoroutine(UploadLevel(body, said => EdSay("uploaded: anyone can now pick it at the level console in the security test room (" + said + ")"), no => EdSay("not uploaded: " + no)));
        }

        static string SafeName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length == 0 ? "level" : sb.ToString();
        }

        void EditorLoad(LevelBlueprint bp)
        {
            ed = LevelEditor.FromBlueprint(bp); edSelected = -1; edProof = null; edOpenList = false; EditorChanged();
            edCam = new Vector2(bp.Start.X + 6f, bp.Start.Y + 4f);
            if (!bp.Side) { edCam = new Vector2(bp.Start.X, 0f); edFocusZ = bp.Start.Z; edLayerY = bp.Start.Y; edYaw = 0f; edDist = 45f; }
        }

        /// <summary>新建一份：一间星球形的房间（STN-R145.4：横版、平的箱庭在安保测试房间的拼装台上拼，这里只留着做星球和壳）。</summary>
        void EditorNew()
        {
            ed = new LevelEditor { Side = false }; edSelected = -1; edProof = null;
            ed.NextFloor(ed.Place(System.Array.FindIndex(LevelEditor.Catalogue, c => c.Kind == EditKind.Room), 24f, 16f, 24f).Id); EditorChanged();
            edCam = new Vector2(24f, 0f); edFocusZ = 24f; edLayerY = 16f; edYaw = 0f; edDist = 45f;
        }

        void EditorGui(float w, float h)
        {
            if (edVehicle) { VehicleEditorGui(w, h); return; }   // 同一个编辑器的载具模式（ARC-R226）
            LinkLabels(ed, edSelected, Matrix4x4.identity, w, h, true);
            float guiScale = GuiScale;
            // 顶上一条：名字、新建、打开、试玩、保存、返回
            EdTopBegin(w);
            EdModeToggle();   // 关卡 / 载具（ARC-R226 同一个入口）
            string name = GUILayout.TextField(ed.Name, 40, EdW(180));
            if (name != ed.Name) { ed.Name = name; EditorChanged(); }
            if (GUILayout.Button("new planet / shell", EdW(134))) EditorNew();
            if (GUILayout.Button("open...", EdW(64))) edOpenList = !edOpenList;
            // 顶上一排每个按钮的宽度固定（ARC-R209）：字变了（连线开关、存过没有、通关没有）后面的按钮也不挪
            edWireMode = GUILayout.Toggle(edWireMode, edWireMode ? "WIRING: drag trigger -> target" : "wire (drag trigger -> target)", GUI.skin.button, EdW(EdWireW));
            GUI.enabled = edProblems.Count == 0;
            if (GUILayout.Button("TEST PLAY", EdW(96))) EditorTestPlay();
            GUI.enabled = true;
            if (GUILayout.Button(EdCleared ? "SAVE (cleared)" : "SAVE draft", EdW(110))) EditorSave();   // ARC-R187：草稿什么时候都能存
            GUI.enabled = EdCleared;
            if (GUILayout.Button(EdCleared ? "UPLOAD" : "upload (clear it first)", EdW(EdUploadW))) EditorUpload();
            GUI.enabled = true;
            EdTopEnd(w);

            // 左边：目录
            GUILayout.BeginArea(new Rect(6, EdTopH + 10, EdPaletteW, h - EdTopH - 16), boxStyle);
            edPalScroll = GUILayout.BeginScrollView(edPalScroll);
            GUILayout.Label("pieces (placeholder catalogue)", small);
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++)
            {
                bool on = edHolding == k;
                if (GUILayout.Toggle(on, LevelEditor.Catalogue[k].Name, GUI.skin.button) != on) edHolding = on ? -1 : k;
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            // 右边：选中的那件、问题清单
            GUILayout.BeginArea(new Rect(w - EdPanelW - 6, EdTopH + 10, EdPanelW, h - EdTopH - 16), boxStyle);
            var it = ed.Find(edSelected);
            if (edOpenList) EditorOpenList();
            else if (it != null)
            {
                // 上面几行文字占固定的高度（ARC-R208）：名字、大小这些字变长变短、换行多少，下面的按钮都不挪位置
                GUILayout.Label((it.Piece >= 0 ? LevelEditor.Catalogue[it.Piece].Name : it.Kind + " (custom size)"), big, GUILayout.Height(EdLinesH(big, EdTitleLines)));
                GUILayout.Label("at " + it.Pos.X.ToString("0.00") + ", " + it.Pos.Y.ToString("0.00") + (ed.Side ? "" : ", " + it.Pos.Z.ToString("0.00")), small, GUILayout.Height(EdLinesH(small, 1)));
                // 对选中那件的操作：每一件、横版和箱庭都在这同一排、同样的位置（ARC-R209）；这件用不上的灰着
                GUILayout.BeginHorizontal();
                GUI.enabled = LevelEditor.Turns(it.Kind) && !(!ed.Side && it.Kind == EditKind.Wind);
                if (GUILayout.Button("turn [R]")) { ed.Rotate(it.Id); EditorChanged(); }
                GUI.enabled = !ed.Side;
                if (GUILayout.Button("90° [T]")) EdTurnPiece();
                GUI.enabled = true;
                bool deleted = GUILayout.Button("delete [X]");
                GUILayout.EndHorizontal();

                bool ch = false;
                if (it.Kind == EditKind.Block || it.Kind == EditKind.Emitter || it.Kind == EditKind.Mirror || it.Kind == EditKind.Shooter || it.Kind == EditKind.Wind) GUILayout.Label("angle " + it.Roll + (it.Kind == EditKind.Mirror ? "   when on " + it.RollOn : "") + "   (R, Shift+R)", small);
                if (LevelEditor.IsArea(it.Kind))
                {
                    // 房间、终点区：大小可以自己放大、缩小（ARC-R145、R206）
                    string named = it.Kind == EditKind.Room ? LevelEditor.RoomName(ed.RoomOf(it) < 0 ? EdRoomIndex(it) : -1) : "guards inside keep the stop button covered";
                    GUILayout.Label(named + "   " + (it.HalfX * 2f).ToString("0") + " x " + (it.HalfY * 2f).ToString("0") + (ed.Side ? "" : " x " + (it.HalfZ * 2f).ToString("0")) + " m", small, GUILayout.Height(EdLinesH(small, EdSizeLines)));
                    if (it.Kind == EditKind.Room && !ed.Side && GUILayout.Button("floor: " + RoomFloors.Names[(int)it.Floor] + "  (click to change)")) { ed.NextFloor(it.Id); ch = true; }
                    // 换地板时这块说明的位置一直留着（ARC-R208）：平地时空着，下面的按钮不跟着上下跳
                    if (it.Kind == EditKind.Room && !ed.Side) GUILayout.Label(it.Floor != RoomFloor.Flat ? "planet / shell: walkable; things snap onto the sphere\nand move along it. Not yet: tilted or hidden blocks,\nturning platforms" : "", small, GUILayout.Height(EdLinesH(small, 3)));
                    string[] axes = ed.Side ? new[] { "width", "height" } : new[] { "width", "height", "depth" };
                    for (int a = 0; a < axes.Length; a++)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label(axes[a], small, GUILayout.Width(50));
                        if (GUILayout.Button("-")) { ed.ResizeRoom(it.Id, a, -1); ch = true; }
                        if (GUILayout.Button("+")) { ed.ResizeRoom(it.Id, a, 1); ch = true; }
                        GUILayout.EndHorizontal();
                    }
                }
                if (!ed.Side && (it.Kind == EditKind.Emitter || it.Kind == EditKind.Mirror))
                {
                    // 箱庭：水平朝向，任意角度（ARC-R138）
                    GUILayout.Label("facing " + it.Yaw.ToString("0") + (it.Kind == EditKind.Mirror ? "   when on " + it.YawOn.ToString("0") : ""), small);
                    float y = GUILayout.HorizontalSlider(it.Yaw, -180f, 180f); if (y != it.Yaw) { ed.SetYaw(it.Id, y); ch = true; }
                    if (it.Kind == EditKind.Mirror) { float y2 = GUILayout.HorizontalSlider(it.YawOn, -180f, 180f); if (y2 != it.YawOn) { ed.SetYaw(it.Id, y2, true); ch = true; } }
                }
                if (it.Kind == EditKind.Plate) { bool v = GUILayout.Toggle(it.Latch, "stays on once pressed"); ch |= v != it.Latch; it.Latch = v; }
                // 这几行跟着连线多少出现（ARC-R209）：连上了就一起出现，“全部都要”只连一根时灰着
                if (it.Kind == EditKind.Platform) { GUI.enabled = it.Inputs.Count > 0; bool v = GUILayout.Toggle(it.Return, "comes back when released"); ch |= v != it.Return; it.Return = v; GUI.enabled = true; }
                if (it.Inputs.Count > 0) { GUI.enabled = it.Inputs.Count > 1; bool v = GUILayout.Toggle(it.All, "needs ALL its inputs"); ch |= v != it.All; it.All = v; GUI.enabled = true; }
                if (it.Inputs.Count > 0) { bool v = GUILayout.Toggle(it.Invert, "inverted"); ch |= v != it.Invert; it.Invert = v; }
                if (it.Kind == EditKind.Plate)
                {
                    // 压力板：这一行一直在（ARC-R209），用不上的时候（踩一下就一直开、定时的）灰着
                    GUI.enabled = !it.Latch && it.Sec <= 0f || it.People > 0;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(it.People <= 0 ? "anyone (crates too)" : "needs " + it.People + " player(s)");
                    ch |= EdSteps(it, LevelSetting.People);
                    GUILayout.EndHorizontal();
                    GUI.enabled = true;
                }
                if (it.Kind == EditKind.Door && it.Latch) GUILayout.Label("breaks open when an explosion reaches it", small);
                if (it.Kind == EditKind.Swing)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("rope " + it.Power.ToString("0.0") + " m");
                    ch |= EdSteps(it, LevelSetting.Power);
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.LowGravity)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("gravity x" + it.Power.ToString("0.0"));
                    ch |= EdSteps(it, LevelSetting.Power);
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.Bounce || it.Kind == EditKind.Wind || it.Kind == EditKind.Rail)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((it.Kind == EditKind.Bounce ? "bounces to " : it.Kind == EditKind.Rail ? "slides at " : "blows at ") + it.Power.ToString("0.0") + (it.Kind == EditKind.Bounce ? " m" : " m/s"));
                    ch |= EdSteps(it, LevelSetting.Power);
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.Teleporter) { bool v = GUILayout.Toggle(it.Return, "works both ways"); ch |= v != it.Return; it.Return = v; }
                if (it.Kind == EditKind.Timer && it.Inputs.Count == 0)   // 没连线的定时器自己循环
                    foreach (var part in new[] { LevelSetting.OnSec, LevelSetting.OffSec })
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label((part == LevelSetting.OnSec ? "on " + it.OnSec.ToString("0.0") : "off " + it.OffSec.ToString("0.0")) + " s");
                        ch |= EdSteps(it, part);
                        GUILayout.EndHorizontal();
                    }
                else if (it.Kind == EditKind.Platform || it.Kind == EditKind.Timer || (it.Kind == EditKind.Plate && it.Sec > 0f && !it.Latch))   // 射击装置、横杆是固定的预制件（ARC-R177、R180），不在这里改秒数
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((it.Kind == EditKind.Timer || it.Kind == EditKind.Plate ? "stays on " : "there and back ") + it.Sec.ToString("0.0") + " s");
                    ch |= EdSteps(it, LevelSetting.Sec);
                    GUILayout.EndHorizontal();
                }
                if (it.Inputs.Count > 0) GUILayout.Label("reads (click to cut the link):", small);
                for (int k = it.Inputs.Count - 1; k >= 0; k--)
                {
                    var src = ed.Find(it.Inputs[k]);
                    if (GUILayout.Button("x  " + (src != null ? (src.Piece >= 0 ? LevelEditor.Catalogue[src.Piece].Name : src.Kind.ToString()) : "?"))) { ed.Disconnect(it.Inputs[k], it.Id); ch = true; }
                }
                if (deleted) { ed.Remove(it.Id); edSelected = -1; ch = false; EditorChanged(); }
                if (ch) { if (it.Water) ed.SyncWater(it.Id); EditorChanged(); }   // 连在一起的水：改了秒数、回位方式，整片都照它（ARC-R178）
            }
            else GUILayout.Label("left: pick a piece, click to place; drag to move.\nright-drag from a trigger to what it controls to link.\nR turns, X deletes, WASD moves the view.\n3D: drag empty ground to move the view; the buttons below turn and zoom it.", small);   // 横版和箱庭同一段说明（ARC-R209）
            GUILayout.FlexibleSpace();
            if (edProblems.Count > 0)
            {
                GUILayout.Label("to fix before test play:", small);
                for (int k = 0; k < edProblems.Count && k < 8; k++) GUILayout.Label("- " + edProblems[k], small);
            }
            else GUILayout.Label(EdCleared ? "cleared by you: can be uploaded" : "ready to test play. You can save a draft any time; clear it yourself, then you can upload it.", small);
            GUILayout.EndArea();
            EditorViewBar(w, h);
            EditorEvents(w, h, guiScale);
        }

        /// <summary>“-”“+”两个小按钮：改多少、改到哪为止在 LevelEditor.Adjust（和拼装台同一处）。</summary>
        bool EdSteps(EditItem it, LevelSetting set)
        {
            int n = (GUILayout.Button("+", GUILayout.Width(26)) ? 1 : 0) - (GUILayout.Button("-", GUILayout.Width(26)) ? 1 : 0);
            if (n != 0) ed.Adjust(it.Id, set, n);
            return n != 0;
        }

        void EditorOpenList()
        {
            edOpenScroll = GUILayout.BeginScrollView(edOpenScroll);
            GUILayout.Label("built-in", small);
            GUILayout.Label("side and flat box levels: inner-world security test room", small);   // STN-R145
            if (GUILayout.Button("curved rooms test (3D, planet + shell)")) EditorLoad(Levels.CurvedRoomsTest());
            if (GUILayout.Button("curved blocks test (blocks on the planet and shell)")) EditorLoad(Levels.CurvedBlocksTest());
            if (GUILayout.Button("curved mechanisms test (doors, platform, crate, shooter, beam, water on a planet)")) EditorLoad(Levels.CurvedMechsTest());
            if (GUILayout.Button("planets test (teleporters between two planets and a shell)")) EditorLoad(Levels.PlanetsTest());
            GUILayout.Label("saved on this device", small);
            if (Directory.Exists(LevelDir))
                foreach (string f in Directory.GetFiles(LevelDir, "*.level.txt"))
                {
                    string proofFile = f.Substring(0, f.Length - ".level.txt".Length) + ".proof.txt";
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button(Path.GetFileName(f).Replace(".level.txt", "")))
                    {
                        try
                        {
                            EditorLoad(LevelBlueprint.Parse(File.ReadAllText(f)));
                            // 存的时候通关过：录像带回来，不用再通关一遍就能上传（对不对得上由 EdCleared 和上传时的核对说）
                            if (File.Exists(proofFile)) edProof = LevelProof.Parse(File.ReadAllText(proofFile));
                        }
                        catch (FormatException e) { EdSay("cannot open: " + e.Message); }
                    }
                    // 删本机存的关卡（ARC-R194；读不进来的旧关卡也从这里清，ARC-R184）：点两次才删
                    if (GUILayout.Button(edDeleteAsk.Armed(f) ? "sure?" : "delete", GUILayout.Width(60)) && edDeleteAsk.Tap(f)) { File.Delete(f); if (File.Exists(proofFile)) File.Delete(proofFile); EdSay("deleted " + Path.GetFileName(f)); }
                    GUILayout.EndHorizontal();
                }
            GUILayout.EndScrollView();
        }
    }
}
