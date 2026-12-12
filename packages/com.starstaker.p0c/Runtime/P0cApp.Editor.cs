// 关卡编辑器的界面（统一架构 A4 第六步）。模型与规矩全在 StarStaker.Sim.LevelEditor（测试覆盖的是那里）；这里只把鼠标、键盘翻译成它的操作。
// 用户裁定（2026-12-12 09:35）：ARC-R78 横版关卡用横版侧视来摆；ARC-R79 方块体是固定尺寸的预制件；ARC-R80 连线是从触发的机关拖一条线到被控制的机关。
// 试玩是本机开的房间（LocalMatch，ARC-09）：走的就是联网对局的那套客户端代码，只是消息不过网络。通关了，录像核对通过，才能保存（ARC-R71）。
// 操作：左边目录点一件、再点场地放下；左键拖动挪（靠近边会吸齐）；右键从触发的机关拖到被控制的机关连线（或者按下顶上的 wire，用左键拖）；R 转（Shift+R 转镜子通了之后的角度）；
//       Delete / X 删；WASD 或方向键移镜头，滚轮远近。界面的样子全是占位（黏土风的正式界面、手机触屏都没有做）。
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
        // ---- 网络的出入口：联网走 NetSocket，本机试玩走 LocalMatch（同一套客户端代码） ----
        LocalMatch localMatch;
        void NetSend(byte[] data, int len) { if (localMatch != null) localMatch.FromClient(data, len, clockMs); else sock.Send(data, len); }
        int NetReceive(byte[] buf) { return localMatch != null ? localMatch.ToClient(buf) : sock.Receive(buf); }
        NetSocket.State NetStatus { get { return localMatch != null ? NetSocket.State.Open : sock.Status; } }
        void NetClose() { if (localMatch != null) localMatch = null; else sock.Close(); }

        // ---- 编辑器的状态 ----
        LevelEditor ed;
        int edSelected = -1, edHolding = -1, edWiring = -1, edDragging = -1; bool edDragEnd;
        Vector2 edCam = new Vector2(12f, 6f); float edDist = 26f;
        Vector2 edPalScroll, edOpenScroll; bool edOpenList;
        string edMsg = ""; float edMsgUntil;
        LevelProof edProof;                 // 最近一次试玩通关的录像（对的是哪一份由它自己的指纹说明）
        List<string> edProblems = new List<string>();
        const float EdPaletteW = 190f, EdPanelW = 230f, EdTopH = 34f;

        void EdSay(string t) { edMsg = t; edMsgUntil = Time.unscaledTime + 5f; }
        static string LevelDir { get { return Path.Combine(Application.persistentDataPath, "levels"); } }

        void EditorOpen()
        {
            if (ed == null) { ed = new LevelEditor(); EditorChanged(); }
            phase = Phase.Editor; status = "";
        }

        ulong edHash;   // 此刻这一份的指纹（有问题的时候是 0）：通关录像对的是不是这一份，看它
        void EditorChanged() { edProblems = ed.Problems(); edHash = edProblems.Count == 0 ? ed.ToBlueprint().Hash() : 0UL; }

        /// <summary>屏幕上的一点（像素，左下为原点）指着侧视平面上的哪一点。</summary>
        bool EdWorld(Vector2 screen, out Vector2 p)
        {
            p = default(Vector2);
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0));
            if (Mathf.Abs(ray.direction.z) < 1e-4f) return false;
            float t = (ed.PlaneZ - ray.origin.z) / ray.direction.z;
            if (t <= 0f) return false;
            var hit = ray.origin + ray.direction * t;
            p = new Vector2(hit.x, hit.y);
            return true;
        }

        Vector2 edAt;   // 鼠标此刻指着平面上的哪一点（界面事件里更新）

        /// <summary>每帧：移镜头、画示意图。鼠标和按键的操作都在 EditorEvents 里（走界面事件：与目录、按钮是同一条输入的路，被面板吃掉的点击到不了场地）。</summary>
        void EditorUpdate()
        {
            var kb = Keyboard.current;
            if (kb == null || cam == null) return;
            bool typing = GUIUtility.keyboardControl != 0;
            float dt = Time.unscaledDeltaTime, pan = edDist * 0.8f * dt;
            if (!typing)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) edCam.x -= pan;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) edCam.x += pan;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) edCam.y += pan;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) edCam.y -= pan;
            }
            cam.transform.position = new Vector3(edCam.x, edCam.y, ed.PlaneZ - edDist);
            cam.transform.rotation = Quaternion.identity;
            view.DrawEditor(ed, edSelected, edWiring, new Vector3(edAt.x, edAt.y, 0f));
        }

        static bool EdHitEnd(EditItem it, Vector2 at)
        {
            if (it == null || !LevelEditor.TwoEnded(it.Kind)) return false;
            float rx = Mathf.Max(it.HalfX, 0.3f), ry = Mathf.Max(it.HalfY, 0.3f);
            bool onEnd = Mathf.Abs(at.x - it.PosB.X) <= rx && Mathf.Abs(at.y - it.PosB.Y - (it.Bottom ? it.HalfY : 0f)) <= ry;
            bool onBody = Mathf.Abs(at.x - it.Pos.X) <= rx && Mathf.Abs(at.y - it.CentreY) <= ry;
            return onEnd && !onBody;
        }

        /// <summary>场地上的鼠标、按键（在面板画完之后调：面板上的控件已经把自己的事件用掉了）。gui 到屏幕像素的比例是 scale。</summary>
        void EditorEvents(float w, float h, float scale)
        {
            var e = Event.current;
            if (e == null) return;
            var m = e.mousePosition;
            bool overUi = m.x < EdPaletteW + 8f || m.x > w - EdPanelW - 8f || m.y < EdTopH + 8f;
            Vector2 at; bool has = EdWorld(new Vector2(m.x * scale, Screen.height - m.y * scale), out at);
            if (has) edAt = at;
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (overUi || !has) break;
                    GUIUtility.keyboardControl = 0;                 // 点场地：名字那一栏不再收键盘
                    if (e.button == 0 && edHolding >= 0) { var it = ed.Place(edHolding, at.x, at.y); edSelected = it.Id; edHolding = -1; EditorChanged(); }
                    else if (e.button == 1 || (e.button == 0 && edWireMode)) { var it = ed.At(at.x, at.y); edWiring = it != null ? it.Id : -1; edHolding = -1; }   // 连线：右键拖，或者连线模式下左键拖（ARC-R80）
                    else if (e.button == 0)
                    {
                        var it = ed.At(at.x, at.y);
                        edSelected = it != null ? it.Id : -1; edDragging = edSelected;
                        edDragEnd = EdHitEnd(it, at);                 // 平台、障碍：按在另一头上拖的是另一头
                        if (it != null) edGrab = edDragEnd ? new Vector2(at.x - it.PosB.X, at.y - it.PosB.Y) : new Vector2(at.x - it.Pos.X, at.y - it.CentreY);   // 抓在哪儿就拖哪儿
                    }
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (edDragging >= 0 && has)
                    {
                        if (edDragEnd) ed.MoveEnd(edDragging, at.x - edGrab.x, at.y - edGrab.y); else ed.Move(edDragging, at.x - edGrab.x, at.y - edGrab.y);
                        EditorChanged(); e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    edDragging = -1;
                    if (edWiring >= 0)
                    {
                        var to = has && !overUi ? ed.At(at.x, at.y) : null;
                        if (to != null && to.Id != edWiring) { string why = ed.Connect(edWiring, to.Id); if (why != null) EdSay(why); else { edSelected = to.Id; EditorChanged(); } }
                        edWiring = -1;
                    }
                    break;
                case EventType.ScrollWheel:
                    if (!overUi) { edDist = Mathf.Clamp(edDist + e.delta.y * 0.8f, 8f, 70f); e.Use(); }
                    break;
                case EventType.KeyDown:
                    if (GUIUtility.keyboardControl != 0) break;      // 正在打名字
                    if (e.keyCode == KeyCode.Escape) { edHolding = -1; edWiring = -1; }
                    else if (edSelected >= 0 && e.keyCode == KeyCode.R) { ed.Rotate(edSelected, e.shift); EditorChanged(); e.Use(); }
                    else if (edSelected >= 0 && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.X)) { ed.Remove(edSelected); edSelected = -1; EditorChanged(); e.Use(); }
                    break;
            }
        }

        void EditorTestPlay()
        {
            EditorChanged();
            if (edProblems.Count > 0) { EdSay("fix the problems first"); return; }
            core = new ClientCore(); terrainSeen = -1; feed.Clear();
            localMatch = new LocalMatch(ed.ToBlueprint());
            phase = Phase.Connecting; status = "starting the test room"; helloSent = false; rtcPhase = 0;
        }

        /// <summary>试玩的时候每帧看一眼：通关了就把录像收起来（回到编辑器再核对、保存）。</summary>
        void PlaytestWatch()
        {
            if (localMatch.Cleared && (edProof == null || edProof.LevelHash != localMatch.Level.Hash() || !ReferenceEquals(edProofFrom, localMatch))) { edProof = localMatch.Proof(); edProofFrom = localMatch; }
        }
        LocalMatch edProofFrom;
        Vector2 edGrab;
        bool edWireMode;

        bool EdCleared { get { return edProof != null && edProblems.Count == 0 && edProof.LevelHash == edHash; } }

        void EditorSave()
        {
            string level, proofText, why;
            if (!ed.TrySave(edProof, out level, out proofText, out why)) { EdSay("not saved: " + why); return; }
            string file = SafeName(ed.Name);
            Directory.CreateDirectory(LevelDir);
            File.WriteAllText(Path.Combine(LevelDir, file + ".level.txt"), level);
            File.WriteAllText(Path.Combine(LevelDir, file + ".proof.txt"), proofText);
            EdSay("saved " + file + " to " + LevelDir);
        }

        static string SafeName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length == 0 ? "level" : sb.ToString();
        }

        void EditorLoad(LevelBlueprint bp) { ed = LevelEditor.FromBlueprint(bp); edSelected = -1; edProof = null; edOpenList = false; EditorChanged(); edCam = new Vector2(bp.Start.X + 6f, bp.Start.Y + 4f); }

        void EditorGui(float w, float h)
        {
            float guiScale = Mathf.Max(1f, Screen.height / 720f);
            // 顶上一条：名字、新建、打开、试玩、保存、返回
            GUILayout.BeginArea(new Rect(6, 4, w - 12, EdTopH), boxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label("level", GUILayout.Width(34));
            string name = GUILayout.TextField(ed.Name, 40, GUILayout.Width(180));
            if (name != ed.Name) { ed.Name = name; EditorChanged(); }
            if (GUILayout.Button("new", GUILayout.Width(50))) { ed = new LevelEditor(); edSelected = -1; edProof = null; EditorChanged(); }
            if (GUILayout.Button("open...", GUILayout.Width(64))) edOpenList = !edOpenList;
            edWireMode = GUILayout.Toggle(edWireMode, edWireMode ? "WIRING: drag trigger -> target" : "wire", GUI.skin.button, GUILayout.Width(edWireMode ? 200 : 50));
            GUI.enabled = edProblems.Count == 0;
            if (GUILayout.Button("TEST PLAY", GUILayout.Width(96))) EditorTestPlay();
            GUI.enabled = EdCleared;
            if (GUILayout.Button(EdCleared ? "SAVE (cleared)" : "save (clear it first)", GUILayout.Width(150))) EditorSave();
            GUI.enabled = true;
            GUILayout.FlexibleSpace();
            if (Time.unscaledTime < edMsgUntil) GUILayout.Label(edMsg);
            if (GUILayout.Button("back to menu", GUILayout.Width(100))) { phase = Phase.Menu; }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();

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
                GUILayout.Label((it.Piece >= 0 ? LevelEditor.Catalogue[it.Piece].Name : it.Kind + " (custom size)"), big);
                GUILayout.Label("at " + it.Pos.X.ToString("0.00") + ", " + it.Pos.Y.ToString("0.00"), small);
                bool ch = false;
                if (it.Kind == EditKind.Block || it.Kind == EditKind.Emitter || it.Kind == EditKind.Mirror || it.Kind == EditKind.Shooter || it.Kind == EditKind.Wind) GUILayout.Label("angle " + it.Roll + (it.Kind == EditKind.Mirror ? "   when on " + it.RollOn : "") + "   (R, Shift+R)", small);
                if (it.Kind == EditKind.Plate) { bool v = GUILayout.Toggle(it.Latch, "stays on once pressed"); ch |= v != it.Latch; it.Latch = v; }
                if (it.Kind == EditKind.Platform && it.Inputs.Count > 0) { bool v = GUILayout.Toggle(it.Return, "comes back when released"); ch |= v != it.Return; it.Return = v; }
                if (it.Inputs.Count > 1) { bool v = GUILayout.Toggle(it.All, "needs ALL its inputs"); ch |= v != it.All; it.All = v; }
                if (it.Inputs.Count > 0) { bool v = GUILayout.Toggle(it.Invert, "inverted"); ch |= v != it.Invert; it.Invert = v; }
                if (it.Kind == EditKind.Plate && !it.Latch && it.Sec <= 0f || it.Kind == EditKind.Plate && it.People > 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(it.People <= 0 ? "anyone (crates too)" : "needs " + it.People + " player(s)");
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.People > 0) { it.People--; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.People < 4) { it.People++; ch = true; }
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.Door && it.Latch) GUILayout.Label("breaks open when an explosion reaches it", small);
                if (it.Kind == EditKind.Swing)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("rope " + it.Power.ToString("0.0") + " m");
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.Power > 1.5f) { it.Power -= 0.5f; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.Power < 12f) { it.Power += 0.5f; ch = true; }
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.LowGravity)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label("gravity x" + it.Power.ToString("0.0"));
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.Power > 0.15f) { it.Power -= 0.1f; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.Power < 2.95f) { it.Power += 0.1f; ch = true; }
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.Bounce || it.Kind == EditKind.Wind || it.Kind == EditKind.Rail)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((it.Kind == EditKind.Bounce ? "bounces to " : it.Kind == EditKind.Rail ? "slides at " : "blows at ") + it.Power.ToString("0.0") + (it.Kind == EditKind.Bounce ? " m" : " m/s"));
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.Power > 1f) { it.Power -= 0.5f; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.Power < 30f) { it.Power += 0.5f; ch = true; }
                    GUILayout.EndHorizontal();
                }
                if (it.Kind == EditKind.Teleporter) { bool v = GUILayout.Toggle(it.Return, "works both ways"); ch |= v != it.Return; it.Return = v; }
                if (it.Kind == EditKind.Platform || it.Kind == EditKind.Hazard || it.Kind == EditKind.Timer || it.Kind == EditKind.Shooter || (it.Kind == EditKind.Plate && it.Sec > 0f && !it.Latch))
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((it.Kind == EditKind.Timer || it.Kind == EditKind.Plate ? "stays on " : it.Kind == EditKind.Shooter ? "fires every " : "there and back ") + it.Sec.ToString("0.0") + " s");
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.Sec > 1f) { it.Sec -= 0.5f; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.Sec < 60f) { it.Sec += 0.5f; ch = true; }
                    GUILayout.EndHorizontal();
                }
                if (it.Inputs.Count > 0) GUILayout.Label("reads (click to cut the wire):", small);
                for (int k = it.Inputs.Count - 1; k >= 0; k--)
                {
                    var src = ed.Find(it.Inputs[k]);
                    if (GUILayout.Button("x  " + (src != null ? (src.Piece >= 0 ? LevelEditor.Catalogue[src.Piece].Name : src.Kind.ToString()) : "?"))) { ed.Disconnect(it.Inputs[k], it.Id); ch = true; }
                }
                if (GUILayout.Button("delete (X)")) { ed.Remove(it.Id); edSelected = -1; ch = true; }
                if (ch) EditorChanged();
            }
            else GUILayout.Label("left: pick a piece, click to place; drag to move.\nright-drag from a trigger to what it controls to wire.\nR turns, X deletes, WASD / wheel moves the view.", small);
            GUILayout.FlexibleSpace();
            if (edProblems.Count > 0)
            {
                GUILayout.Label("to fix before test play:", small);
                for (int k = 0; k < edProblems.Count && k < 8; k++) GUILayout.Label("- " + edProblems[k], small);
            }
            else GUILayout.Label(EdCleared ? "cleared by you: can be saved" : "ready to test play. Clear it yourself, then you can save it.", small);
            GUILayout.EndArea();
            EditorEvents(w, h, guiScale);
        }

        void EditorOpenList()
        {
            edOpenScroll = GUILayout.BeginScrollView(edOpenScroll);
            GUILayout.Label("built-in", small);
            if (GUILayout.Button("side test")) EditorLoad(Levels.SideTest());
            if (GUILayout.Button("puzzle test")) EditorLoad(Levels.PuzzleTest());
            GUILayout.Label("saved on this device", small);
            if (Directory.Exists(LevelDir))
                foreach (string f in Directory.GetFiles(LevelDir, "*.level.txt"))
                    if (GUILayout.Button(Path.GetFileName(f).Replace(".level.txt", "")))
                    {
                        try { EditorLoad(LevelBlueprint.Parse(File.ReadAllText(f))); }
                        catch (FormatException e) { EdSay("cannot open: " + e.Message); }
                    }
            GUILayout.EndScrollView();
        }
    }
}
