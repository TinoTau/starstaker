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
        /// <summary>右边面板上面几行文字占的行数（ARC-R208，占位）：名字最长的一件（终点区）要三行；大小那一行留两行。</summary>
        const int EdTitleLines = 3, EdSizeLines = 2;
        /// <summary>顶上一排两个会换字的按钮的固定宽度（ARC-R209，占位）。</summary>
        const float EdWireW = 200f, EdUploadW = 150f;
        /// <summary>n 行字的高度（按那一种字的样式量）。</summary>
        static float EdLinesH(GUIStyle st, int n) { string t = "Ag"; for (int k = 1; k < n; k++) t += "\nAg"; return st.CalcHeight(new GUIContent(t), 1000f); }

        void EdSay(string t) { edMsg = t; edMsgUntil = Time.unscaledTime + 5f; }
        static string LevelDir { get { return Path.Combine(Application.persistentDataPath, "levels"); } }

        void EditorOpen()
        {
            if (ed == null) { ed = new LevelEditor(); EditorChanged(); }
            phase = Phase.Editor; status = "";
        }

        ulong edHash;   // 此刻这一份的指纹（有问题的时候是 0）：通关录像对的是不是这一份，看它
        void EditorChanged() { edProblems = ed.Problems(); edHash = edProblems.Count == 0 ? ed.ToBlueprint().Hash() : 0UL; }

        // 3D 视角（箱庭，ARC-R125、R132）：镜头绕着一个点转；东西摆在“工作高度”那一层水平面上。横版关卡只有侧视，工作面就是那一个竖直平面。
        float edLayerY = 2f, edFocusZ = 12f, edYaw, edPitch = 50f;
        const float EdLayerStep = 0.5f, EdYawStep = 45f;   // 占位：工作高度一次升降多少、镜头一次转多少

        /// <summary>屏幕上的一点（像素，左下为原点）指着工作面上的哪一点：横版是 z = PlaneZ 的竖直平面，箱庭是 y = 工作高度的水平面。</summary>
        bool EdWorld(Vector2 screen, out Vector3 p, out Ray ray)
        {
            p = default(Vector3); ray = default(Ray);
            if (cam == null) return false;
            ray = cam.ScreenPointToRay(new Vector3(screen.x, screen.y, 0));
            float dir = ed.Side ? ray.direction.z : ray.direction.y;
            if (Mathf.Abs(dir) < 1e-4f) return false;
            float t = ed.Side ? (ed.PlaneZ - ray.origin.z) / dir : (edLayerY - ray.origin.y) / dir;
            if (t <= 0f) t = float.MaxValue;
            // 星球、壳房间（ARC-R165）：鼠标的射线先碰到球就指着球面——星球指外面朝着镜头的那一面，壳指里面朝着镜头的那一面（内壁）
            var curved = ed.CurvedTable();
            if (curved != null)
            {
                var rooms = ed.RoomList();
                for (int k = 0; k < rooms.Length; k++)
                {
                    var shape = curved.Shape(k + 1);
                    if (!shape.Sphere) continue;
                    Vector3 c = new Vector3(rooms[k].Pos.X, rooms[k].Pos.Y, rooms[k].Pos.Z), o = ray.origin - c;
                    float bq = Vector3.Dot(o, ray.direction), cq = o.sqrMagnitude - shape.Radius * shape.Radius, disc = bq * bq - cq;
                    if (disc < 0f) continue;
                    float root = Mathf.Sqrt(disc), hit = shape.Outer ? -bq - root : -bq + root;
                    if (hit > 0f && hit < t) t = hit;
                }
            }
            if (t == float.MaxValue) return false;
            p = ray.origin + ray.direction * t;
            return true;
        }

        /// <summary>鼠标指着哪件东西。横版：侧视平面上那一点最上面的一件；箱庭：鼠标的射线最先碰到的一件。end：指着的是它的另一头。</summary>
        EditItem EdPick(Vector3 at, Ray ray, out bool end)
        {
            if (!ed.Side) return ed.AtRay(new Vec3(ray.origin.x, ray.origin.y, ray.origin.z), new Vec3(ray.direction.x, ray.direction.y, ray.direction.z), out end);
            var it = ed.At(at.x, at.y);
            end = EdHitEnd(it, new Vector2(at.x, at.y));
            return it;
        }

        Vector3 edAt;   // 鼠标此刻指着工作面上的哪一点（界面事件里更新）

        /// <summary>这一点在不在星球、壳房间里（那里的东西贴着球面摆，ARC-R165）。</summary>
        bool EdOnSphere(Vector3 at)
        {
            var t = ed.CurvedTable();
            return t != null && !t.LevelSpace(t.RoomOfPoint(new Vec3(at.x, at.y, at.z)));
        }

        /// <summary>每帧：移镜头、画示意图。鼠标和按键的操作都在 EditorEvents 里（走界面事件：与目录、按钮是同一条输入的路，被面板吃掉的点击到不了场地）。</summary>
        void EditorUpdate()
        {
            if (edVehicle) { if (cam != null) VehicleEditorUpdate(); return; }   // 同一个编辑器的载具模式（ARC-R226）
            var kb = Keyboard.current;
            if (kb == null || cam == null) return;
            bool typing = GUIUtility.keyboardControl != 0;
            float dt = Time.unscaledDeltaTime, pan = edDist * 0.8f * dt;
            float right = 0f, fwd = 0f;
            if (!typing)
            {
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) right -= pan;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) right += pan;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) fwd += pan;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) fwd -= pan;
            }
            if (ed.Side)
            {
                edCam.x += right; edCam.y += fwd;
                cam.transform.position = new Vector3(edCam.x, edCam.y, ed.PlaneZ - edDist);
                cam.transform.rotation = Quaternion.identity;
            }
            else
            {
                // 箱庭：WASD 在水平面里挪（跟着镜头的朝向）；镜头斜着往下看，绕着工作高度上的那个点
                var yaw = Quaternion.Euler(0f, edYaw, 0f);
                Vector3 move = yaw * new Vector3(right, 0f, fwd);
                edCam.x += move.x; edFocusZ += move.z;
                var rot = Quaternion.Euler(edPitch, edYaw, 0f);
                cam.transform.position = new Vector3(edCam.x, edLayerY, edFocusZ) - rot * Vector3.forward * edDist;
                cam.transform.rotation = rot;
            }
            cam.fieldOfView = 50f;
            view.DrawEditor(ed, edSelected, edWiring, edAt, edLayerY);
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
            bool overUi = m.x < EdPaletteW + 8f || m.x > w - EdPanelW - 8f || m.y < EdTopH + 8f || m.y > h - EdBarH - 8f;
            Vector3 at; Ray ray; bool has = EdWorld(new Vector2(m.x * scale, Screen.height - m.y * scale), out at, out ray);
            if (has) edAt = at;
            bool end;
            switch (e.type)
            {
                case EventType.MouseDown:
                    if (overUi || !has) break;
                    GUIUtility.keyboardControl = 0;                 // 点场地：名字那一栏不再收键盘
                    if (e.button == 0 && edHolding >= 0)
                    {
                        // 横版：鼠标指的地方是它的中心。箱庭：它的底放在工作高度上
                        var it = ed.Place(edHolding, at.x, ed.Side || EdOnSphere(at) ? at.y : edLayerY + LevelEditor.Catalogue[edHolding].HalfY, at.z);   // 指着球面：就放在那一点（编辑器再贴着球面摆）
                        edSelected = it.Id; edHolding = -1; EditorChanged();
                    }
                    else if (e.button == 1 || (e.button == 0 && edWireMode)) { var it = EdPick(at, ray, out end); edWiring = it != null ? it.Id : -1; edHolding = -1; }   // 连线：右键拖，或者连线模式下左键拖（ARC-R80）
                    else if (e.button == 0)
                    {
                        var it = EdPick(at, ray, out end);
                        edSelected = it != null ? it.Id : -1; edDragging = edSelected;
                        edPanning = it == null; edPanFrom = at;       // 按在空地上拖：挪视野（一根手指也能挪，ARC-R141）
                        edDragEnd = end;                              // 平台、障碍：按在另一头上拖的是另一头
                        if (it != null) edGrab = edDragEnd ? new Vector3(at.x - it.PosB.X, at.y - it.PosB.Y, at.z - it.PosB.Z) : new Vector3(at.x - it.Pos.X, at.y - it.CentreY, at.z - it.Pos.Z);   // 抓在哪儿就拖哪儿
                    }
                    e.Use();
                    break;
                case EventType.MouseDrag:
                    if (edPanning && has)
                    {
                        // 让按下去时指着的那一点一直留在指头底下
                        edCam.x += edPanFrom.x - at.x;
                        if (ed.Side) edCam.y += edPanFrom.y - at.y; else edFocusZ += edPanFrom.z - at.z;
                        e.Use();
                    }
                    else if (edDragging >= 0 && has)
                    {
                        // 箱庭里拖动只在水平面里走，高度不变（升降用 Q、E）
                        var held = ed.Find(edDragging);
                        bool sphere = EdOnSphere(at);   // 在球面上拖：跟着鼠标指着的那一点走（编辑器贴着球面摆），不保持高度
                        if (edDragEnd) ed.MoveEnd(edDragging, at.x - edGrab.x, ed.Side || sphere ? at.y - edGrab.y : held.PosB.Y, at.z - edGrab.z);
                        else ed.Move(edDragging, at.x - edGrab.x, ed.Side || sphere ? at.y - edGrab.y : held.CentreY, at.z - edGrab.z);
                        EditorChanged(); e.Use();
                    }
                    break;
                case EventType.MouseUp:
                    edDragging = -1; edPanning = false;
                    if (edWiring >= 0)
                    {
                        var to = has && !overUi ? EdPick(at, ray, out end) : null;
                        if (to != null && to.Id != edWiring) { string why = ed.Connect(edWiring, to.Id); if (why != null) EdSay(why); else { edSelected = to.Id; EditorChanged(); } }
                        edWiring = -1;
                    }
                    break;
                case EventType.ScrollWheel:
                    if (!overUi) { EdZoom(e.delta.y * 0.8f); e.Use(); }
                    break;
                case EventType.KeyDown:
                    if (GUIUtility.keyboardControl != 0) break;      // 正在打名字
                    if (e.keyCode == KeyCode.Escape) { edHolding = -1; edWiring = -1; }
                    else if (edSelected >= 0 && e.keyCode == KeyCode.R) { ed.Rotate(edSelected, e.shift); EditorChanged(); e.Use(); }
                    else if (edSelected >= 0 && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.X)) { ed.Remove(edSelected); edSelected = -1; EditorChanged(); e.Use(); }
                    else if (!ed.Side && (e.keyCode == KeyCode.Q || e.keyCode == KeyCode.E)) { EdLayer(e.keyCode == KeyCode.E ? 1 : -1, e.shift); e.Use(); }
                    else if (!ed.Side && (e.keyCode == KeyCode.Z || e.keyCode == KeyCode.C)) { EdTurnView(e.keyCode == KeyCode.Z ? -1 : 1); e.Use(); }
                    else if (!ed.Side && edSelected >= 0 && e.keyCode == KeyCode.T) { EdTurnPiece(); e.Use(); }
                    break;
            }
        }

        // 这几样操作，键盘和画面上的按钮（给触屏用，ARC-R141）走的是同一段

        /// <summary>箱庭：工作高度升降一档；选中了东西的话它跟着升降（both：有两头的东西另一头也跟着）。</summary>
        void EdLayer(int dir, bool both)
        {
            float step = dir * EdLayerStep;
            edLayerY = Mathf.Max(0f, edLayerY + step);
            var sel = ed.Find(edSelected);
            if (sel != null) { ed.Raise(sel.Id, step, both); EditorChanged(); }   // 星球、壳房间里沿那里的“上”升降（LevelEditor.Raise）
        }
        /// <summary>箱庭：镜头水平转一档。</summary>
        void EdTurnView(int dir) { edYaw += dir * EdYawStep; }
        /// <summary>箱庭：选中的那件水平转四分之一圈。</summary>
        void EdTurnPiece() { if (edSelected >= 0) { ed.Turn90(edSelected); EditorChanged(); } }
        void EdZoom(float by) { edDist = Mathf.Clamp(edDist + by, 8f, 70f); }

        /// <summary>这个房间是第几个（按摆放的先后，从 0 起）。</summary>
        int EdRoomIndex(EditItem room) { int n = 0; foreach (var o in ed.Items) { if (o == room) return n; if (o.Kind == EditKind.Room) n++; } return -1; }

        const float EdBarH = 40f;
        /// <summary>
        /// 场地下边的一排按钮：转视角、远近、工作高度。按钮上写着对应的键（ARC-R141：“把转视角的快捷键显示在编辑界面里，要考虑到移动端的操作”）。
        /// 横版和箱庭是同一排、同样的位置（ARC-R209）：横版里用不上的（转视角、工作高度）灰着留在原处。对选中那件的操作（转、转 90 度、删除）在右边面板。
        /// </summary>
        void EditorViewBar(float w, float h)
        {
            GUILayout.BeginArea(new Rect(EdPaletteW + 12f, h - EdBarH - 4f, w - EdPaletteW - EdPanelW - 24f, EdBarH), boxStyle);
            GUILayout.BeginHorizontal();
            bool box = !ed.Side;
            GUI.enabled = box;
            if (GUILayout.Button("<< view [Z]", GUILayout.Height(28))) EdTurnView(-1);
            if (GUILayout.Button("view >> [C]", GUILayout.Height(28))) EdTurnView(1);
            GUI.enabled = true;
            if (GUILayout.Button("zoom +", GUILayout.Height(28))) EdZoom(-4f);
            if (GUILayout.Button("zoom -", GUILayout.Height(28))) EdZoom(4f);
            GUI.enabled = box;
            if (GUILayout.Button("lower [Q]", GUILayout.Height(28))) EdLayer(-1, false);
            GUILayout.Label(box ? edLayerY.ToString("0.0") + " m" : "", GUILayout.Width(44));
            if (GUILayout.Button("raise [E]", GUILayout.Height(28))) EdLayer(1, false);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void EditorTestPlay()
        {
            EditorChanged();
            if (edProblems.Count > 0) { EdSay("fix the problems first"); return; }
            StartLocal(ed.ToBlueprint(), Phase.Editor);
        }

        Phase localBack = Phase.Editor;   // 本机房间退出之后回到哪里：从编辑器试玩的回编辑器，从大厅直接开的回大厅
        /// <summary>在这个进程里开一个房间玩这张关卡（不用服务器）。编辑器的试玩和大厅里的箱庭测试关走的是这同一条路。</summary>
        void StartLocal(LevelBlueprint level, Phase back)
        {
            core = new ClientCore(); terrainSeen = -1; feed.Clear();
            localMatch = new LocalMatch(level); localBack = back; playingLevel = null;
            innerJoinPending = true; CineStop();   // 试玩也先播闯入的镜头（和玩家看到的一样；空格跳过）
            phase = Phase.Connecting; status = "starting the test room"; helloSent = false; rtcPhase = 0;
        }

        /// <summary>试玩的时候每帧看一眼：通关了就把录像收起来（回到编辑器再核对、保存）。</summary>
        void PlaytestWatch()
        {
            if (localMatch.Cleared && (edProof == null || edProof.LevelHash != localMatch.Level.Hash() || !ReferenceEquals(edProofFrom, localMatch))) { edProof = localMatch.Proof(); edProofFrom = localMatch; }
        }
        LocalMatch edProofFrom;
        string edDeleteAsk;   // 本机关卡列表里点过一次“delete”、等再点一次确认的那个文件
        Vector3 edGrab, edPanFrom; bool edPanning;
        bool edWireMode;

        bool EdCleared { get { return edProof != null && edProblems.Count == 0 && edProof.LevelHash == edHash; } }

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

        /// <summary>传上服务器（ARC-R186）：和保存同一个核对（TrySave），两段文字拼成一份发过去，服务器再核对一遍。</summary>
        void EditorUpload()
        {
            string level, proofText, why;
            if (!ed.TrySave(edProof, out level, out proofText, out why)) { EdSay("not uploaded: " + why); return; }
            EdSay("uploading...");
            StartCoroutine(UploadLevel(LevelUpload.Pack(level, proofText), EdSay));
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

        /// <summary>新建一份：横版，或者箱庭（不锁平面）。</summary>
        void EditorNew(bool side)
        {
            ed = new LevelEditor { Side = side }; edSelected = -1; edProof = null; EditorChanged();
            if (side) edCam = new Vector2(12f, 6f); else { edCam = new Vector2(12f, 0f); edFocusZ = 12f; edLayerY = 2f; edYaw = 0f; edDist = 45f; }
        }

        /// <summary>联动的标签（ARC-R130）：触发器上一个带底色的编号；读它的每一件上是它读的那些编号（同样的颜色）。</summary>
        void EditorLinkLabels(float w, float h)
        {
            var numbers = ed.LinkNumbers();
            float scale = Screen.width / w;
            // 房间的名字：按摆放的先后叫 room 1、room 2……写在它的一个上角
            int roomNo = 0;
            foreach (var it in ed.Items)
            {
                if (it.Kind != EditKind.Room) continue;
                roomNo++;
                Vector3 rp = cam.WorldToScreenPoint(new Vector3(it.Pos.X - it.HalfX, it.CentreY + it.HalfY, it.Pos.Z));
                if (rp.z > 0f) GUI.Label(new Rect(rp.x / scale + 4f, h - rp.y / scale, 120f, 20f), LevelEditor.RoomName(roomNo - 1));
            }
            // 选中的那件连到别的房间的联动：写出对面在哪个房间（ARC-R130）
            var sel = ed.Find(edSelected);
            if (sel != null)
            {
                int tra, trb;
                if (ed.TeleportAcross(sel, out tra, out trb))
                {
                    // 两头在不同房间的传送装置（ARC-R185）：两头各写对面在哪个房间，与跨房间联动同一种写法
                    Vector3 pa = cam.WorldToScreenPoint(new Vector3(sel.Pos.X, sel.Pos.Y, sel.Pos.Z)), pb = cam.WorldToScreenPoint(new Vector3(sel.PosB.X, sel.PosB.Y, sel.PosB.Z));
                    if (pa.z > 0f) GUI.Label(new Rect(pa.x / scale + 16f, h - pa.y / scale - 26f, 240f, 20f), "-> to " + LevelEditor.RoomName(trb) + (sel.Return ? " (both ways)" : ""));
                    if (pb.z > 0f) GUI.Label(new Rect(pb.x / scale + 16f, h - pb.y / scale - 26f, 240f, 20f), (sel.Return ? "<-> " : "<- ") + "from " + LevelEditor.RoomName(tra));
                }
                var cross = ed.CrossRoomLinks(sel.Id); var linkNames = ed.LinkNames();
                Vector3 cp = cam.WorldToScreenPoint(new Vector3(sel.Pos.X, sel.CentreY, sel.Pos.Z));
                for (int k = 0; k < cross.Count && cp.z > 0f; k++)
                {
                    // 写在数字标签旁边：编号、方向、对面那一件的名字（ARC-R143、R147：room-房间_第几个连接件）
                    int no; string tag = numbers.TryGetValue(cross[k].From ? cross[k].Other : sel.Id, out no) ? no + ": " : "";
                    // 两头写的是同一个名字——那个开关的（ARC-R151）：开关这头 to，受控机关那头 from
                    string name; if (!linkNames.TryGetValue(cross[k].From ? cross[k].Other : sel.Id, out name)) name = "?";
                    GUI.Label(new Rect(cp.x / scale + 16f, h - cp.y / scale - 44f - k * 18f, 240f, 20f), tag + (cross[k].From ? "from " : "to ") + name);
                }
            }
            if (numbers.Count == 0) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.black;
            foreach (var it in ed.Items)
            {
                Vector3 sp = cam.WorldToScreenPoint(new Vector3(it.Pos.X, it.CentreY, it.Pos.Z));
                if (sp.z <= 0f) continue;
                float x = sp.x / scale, y = h - sp.y / scale, slot = 0f;
                int own;
                if (numbers.TryGetValue(it.Id, out own)) { EdLinkTag(x, y - 20f, own, true, style); slot = 1f; }
                for (int k = 0; k < it.Inputs.Count; k++)
                {
                    int n;
                    if (numbers.TryGetValue(it.Inputs[k], out n)) EdLinkTag(x + (k - (it.Inputs.Count - 1) * 0.5f) * 20f, y + (slot > 0f ? 2f : -20f), n, false, style);
                }
            }
        }

        /// <summary>一个标签：触发器自己的是大一点的实心方块，读它的那一头是小一点的、带一圈深色边。</summary>
        void EdLinkTag(float x, float y, int number, bool source, GUIStyle style)
        {
            float s = source ? 20f : 16f;
            var r = new Rect(x - s * 0.5f, y, s, s);
            var old = GUI.color;
            if (!source) { GUI.color = new Color(0.1f, 0.1f, 0.12f); GUI.DrawTexture(new Rect(r.x - 2f, r.y - 2f, s + 4f, s + 4f), Texture2D.whiteTexture); }
            GUI.color = ArenaView.LinkColor(number); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(r, number.ToString(), style);
        }

        void EditorGui(float w, float h)
        {
            if (edVehicle) { VehicleEditorGui(w, h); return; }   // 同一个编辑器的载具模式（ARC-R226）
            EditorLinkLabels(w, h);
            float guiScale = Mathf.Max(1f, Screen.height / 720f);
            // 顶上一条：名字、新建、打开、试玩、保存、返回
            GUILayout.BeginArea(new Rect(6, 4, w - 12, EdTopH), boxStyle);
            GUILayout.BeginHorizontal();
            EdModeToggle();   // 关卡 / 载具（ARC-R226 同一个入口）
            string name = GUILayout.TextField(ed.Name, 40, GUILayout.Width(180));
            if (name != ed.Name) { ed.Name = name; EditorChanged(); }
            if (GUILayout.Button("new side", GUILayout.Width(70))) EditorNew(true);
            if (GUILayout.Button("new 3D", GUILayout.Width(60))) EditorNew(false);
            if (GUILayout.Button("open...", GUILayout.Width(64))) edOpenList = !edOpenList;
            // 顶上一排每个按钮的宽度固定（ARC-R209）：字变了（连线开关、存过没有、通关没有）后面的按钮也不挪
            edWireMode = GUILayout.Toggle(edWireMode, edWireMode ? "WIRING: drag trigger -> target" : "wire (drag trigger -> target)", GUI.skin.button, GUILayout.Width(EdWireW));
            GUI.enabled = edProblems.Count == 0;
            if (GUILayout.Button("TEST PLAY", GUILayout.Width(96))) EditorTestPlay();
            GUI.enabled = true;
            if (GUILayout.Button(EdCleared ? "SAVE (cleared)" : "SAVE draft", GUILayout.Width(110))) EditorSave();   // ARC-R187：草稿什么时候都能存
            GUI.enabled = EdCleared;
            if (GUILayout.Button(EdCleared ? "UPLOAD" : "upload (clear it first)", GUILayout.Width(EdUploadW))) EditorUpload();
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
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.People > 0) { it.People--; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.People < 4) { it.People++; ch = true; }
                    GUILayout.EndHorizontal();
                    GUI.enabled = true;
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
                if (it.Kind == EditKind.Platform || it.Kind == EditKind.Timer || (it.Kind == EditKind.Plate && it.Sec > 0f && !it.Latch))   // 射击装置、横杆是固定的预制件（ARC-R177、R180），不在这里改秒数
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label((it.Kind == EditKind.Timer || it.Kind == EditKind.Plate ? "stays on " : "there and back ") + it.Sec.ToString("0.0") + " s");
                    if (GUILayout.Button("-", GUILayout.Width(26)) && it.Sec > 1f) { it.Sec -= 0.5f; ch = true; }
                    if (GUILayout.Button("+", GUILayout.Width(26)) && it.Sec < 60f) { it.Sec += 0.5f; ch = true; }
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

        void EditorOpenList()
        {
            edOpenScroll = GUILayout.BeginScrollView(edOpenScroll);
            GUILayout.Label("built-in", small);
            if (GUILayout.Button("side test")) EditorLoad(Levels.SideTest());
            if (GUILayout.Button("puzzle test")) EditorLoad(Levels.PuzzleTest());
            if (GUILayout.Button("box test (3D)")) EditorLoad(Levels.BoxTest());
            if (GUILayout.Button("rooms test (3D, two rooms)")) EditorLoad(Levels.RoomsTest());
            if (GUILayout.Button("curved rooms test (3D, planet + shell)")) EditorLoad(Levels.CurvedRoomsTest());
            if (GUILayout.Button("curved blocks test (blocks on the planet and shell)")) EditorLoad(Levels.CurvedBlocksTest());
            if (GUILayout.Button("curved mechanisms test (doors, platform, crate, shooter, beam, water on a planet)")) EditorLoad(Levels.CurvedMechsTest());
            if (GUILayout.Button("planets test (teleporters between two planets and a shell)")) EditorLoad(Levels.PlanetsTest());
            if (GUILayout.Button("showcase (every mechanism)")) EditorLoad(Levels.Showcase());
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
                    if (GUILayout.Button(edDeleteAsk == f ? "sure?" : "delete", GUILayout.Width(60)))
                    {
                        if (edDeleteAsk == f) { File.Delete(f); if (File.Exists(proofFile)) File.Delete(proofFile); edDeleteAsk = null; EdSay("deleted " + Path.GetFileName(f)); }
                        else edDeleteAsk = f;
                    }
                    GUILayout.EndHorizontal();
                }
            GUILayout.EndScrollView();
        }
    }
}
