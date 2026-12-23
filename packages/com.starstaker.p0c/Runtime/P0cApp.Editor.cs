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
        // 顶上一排摆满要这么宽（各按钮的宽度加间隔）；窗口比它窄时每个按钮按同一个比例收窄，两种编辑器同一个比例（ARC-R209 位置一致），最右边的“back to menu”不会被挤出去
        const float EdTopNeed = 1290f; float edTopFit = 1f;
        GUILayoutOption EdW(float px) { return GUILayout.Width(px * edTopFit); }
        void EdTopBegin(float w) { edTopFit = Mathf.Min(1f, (w - 12f) / EdTopNeed); GUILayout.BeginArea(new Rect(6, 4, w - 12, EdTopH), boxStyle); GUILayout.BeginHorizontal(); }
        /// <summary>顶上一排收尾：返回菜单，再把提示单独写在这一排下面的一行（窗口再窄也看得到）。</summary>
        void EdTopEnd(float w)
        {
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("back to menu", EdW(100))) { phase = Phase.Menu; }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            if (Time.unscaledTime < edMsgUntil) GUI.Label(new Rect(EdPaletteW + 16f, EdTopH + 12f, w - EdPaletteW - EdPanelW - 32f, 24f), edMsg);
        }
        /// <summary>n 行字的高度（按那一种字的样式量）。</summary>
        static float EdLinesH(GUIStyle st, int n) { string t = "Ag"; for (int k = 1; k < n; k++) t += "\nAg"; return st.CalcHeight(new GUIContent(t), 1000f); }

        void EdSay(string t) { edMsg = t; edMsgUntil = Time.unscaledTime + 5f; }
        static string LevelDir { get { return Path.Combine(Application.persistentDataPath, "levels"); } }

        void EditorOpen()
        {
            if (ed == null) EditorNew();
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
        bool localToLab;                  // 从安保测试房间的操作台来试玩的：退出回那一间（Unity 第三十一次查看：原来回了主菜单）
        /// <summary>退出本机的试玩，回到来的地方。</summary>
        void LocalLeave()
        {
            NetClose(); phase = localBack; status = "";
            if (!localToLab) return;
            localToLab = false; stationRoom = StationRoomKind.Security.ToString(); GoStation();
        }
        /// <summary>在这个进程里开一个房间玩这张关卡（不用服务器）。编辑器的试玩和大厅里的箱庭测试关走的是这同一条路。from：从第几个检查点开始（-1 是起点；LocalMatch）。</summary>
        void StartLocal(LevelBlueprint level, Phase back, int from = -1)
        {
            core = new ClientCore(); terrainSeen = -1; feed.Clear();
            localMatch = new LocalMatch(level, from); localBack = back; localToLab = false; playingLevel = null;
            innerJoinPending = true; CineStop();   // 试玩也先播闯入的镜头（和玩家看到的一样；空格跳过）
            phase = Phase.Connecting; status = "starting the test room"; helloSent = false; rtcPhase = 0;
        }

        /// <summary>试玩的时候每帧看一眼：通关了就把录像收起来（回到编辑器再核对、保存）。</summary>
        void PlaytestWatch()
        {
            if (!localMatch.Cleared || ReferenceEquals(edProofFrom, localMatch)) return;
            edProofFrom = localMatch; var proof = localMatch.Proof();
            if (Clears.Keep(localMatch.Level, proof)) edProof = proof;   // 拼装台的“上传”问 Clears（P0cApp.LevelPlay.cs）
        }
        LocalMatch edProofFrom;
        TwoTap edDeleteAsk;   // 本机关卡列表里点过一次“delete”、等再点一次确认的那个文件
        Vector3 edGrab, edPanFrom; bool edPanning;
        bool edWireMode;

        bool EdCleared { get { return edProof != null && edProblems.Count == 0 && edProof.LevelHash == edHash; } }

    }
}
