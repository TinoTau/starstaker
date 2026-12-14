// 画面：关卡编辑器里的东西（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ZoneOutline、GroundBox、LevelToWorld、EditLine、LinkColor、EditWire、EditRot、EditBent、DrawEditor
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        // ------------------------------------------------------------------ 关卡编辑器（ARC-R78：横版侧视）
        // 编辑的时候画的是示意：每件东西一个色块，线是连线。样子全是占位（美术没有定）；试玩的时候画的才是对局里的样子。
        static readonly Color[] EditColors =
        {
            new Color(0.55f, 0.6f, 0.68f),  // Block
            new Color(0.4f, 0.45f, 0.6f),   // Door
            new Color(0.5f, 0.6f, 0.5f),    // Platform
            new Color(0.2f, 0.85f, 0.95f),  // Plate
            new Color(0.95f, 0.45f, 0.85f), // Switch
            new Color(0.95f, 0.85f, 0.3f),  // Key
            new Color(0.95f, 0.2f, 0.15f),  // Hazard
            new Color(0.4f, 0.9f, 0.5f),    // Sensor
            new Color(0.9f, 0.6f, 0.3f),    // Relay
            new Color(0.9f, 0.6f, 0.6f),    // Timer
            new Color(0.3f, 0.5f, 0.85f),   // Crate
            new Color(0.5f, 0.9f, 0.85f),   // Emitter
            new Color(0.85f, 0.92f, 1f),    // Mirror
            new Color(0.95f, 0.8f, 0.2f),   // Receiver
            new Color(0.3f, 0.9f, 0.3f),    // Start
            new Color(1f, 0.82f, 0.15f),    // Goal
            new Color(0.3f, 0.75f, 0.35f),  // Checkpoint
            new Color(0.9f, 0.25f, 0.2f),   // Spikes
            new Color(0.75f, 0.3f, 0.25f),  // Shooter
            new Color(0.6f, 0.4f, 0.95f),   // Teleporter
            new Color(1f, 0.55f, 0.75f),    // Bounce
            new Color(0.7f, 0.9f, 1f),      // Wind
            new Color(0.75f, 0.6f, 1f),     // LowGravity
            new Color(1f, 0.8f, 0.3f),      // Rail
            new Color(0.4f, 1f, 0.6f),      // Swing
            new Color(0.85f, 0.3f, 0.3f),   // Guard
            new Color(0.85f, 0.3f, 0.3f),   // GuardPatrol
            new Color(0.3f, 0.95f, 0.45f),  // Magnet
            new Color(0.3f, 0.95f, 0.45f),  // MagnetSwitch
            new Color(0.8f, 0.65f, 0.4f),   // Seesaw
            new Color(0.95f, 0.75f, 0.2f),  // Car
            new Color(0.9f, 0.55f, 0.95f),  // Room
            new Color(1f, 0.35f, 0.3f),     // GoalZone
        };

        /// <summary>
        /// 终点区的十二条边（ARC-R206、R207）：从底面中心 bottom 起，高 0 到 2·half.Y。编辑器和对局画的是同一个形状。onlyFloor：只描底面四条边（对局里）。
        /// </summary>
        void ZoneOutline(RoomTable table, Vec3 bottom, Vec3 half, bool onlyFloor, float thick, Color c, System.Func<Vec3, Vector3> toWorld)
        {
            GroundBox(table, bottom, half.X, onlyFloor ? 0.03f : 0f, 2f * half.Y, half.Z, 0f, onlyFloor, thick, c, toWorld);
        }

        /// <summary>
        /// 一个方块形状的十二条边，跟着地面的形状画（ARC-R207、R208）：锚点 anchor 那一片地面坐标里，左右 ±hx、前后 ±hz、高 y0 到 y1，
        /// 每条边分几段，每一点都走 RoomTable.FromAnchor（平地上就是加一下，星球、壳上贴着弧走），再换成画面里的位置（toWorld）。
        /// yaw：在那一片地面里转的角度（与 Solid.Turned 的 yaw 同一个方向）。onlyFloor：只描 y0 那一圈。终点区和编辑器里的选中框都用它。
        /// </summary>
        void GroundBox(RoomTable table, Vec3 anchor, float hx, float y0, float y1, float hz, float yaw, bool onlyFloor, float thick, Color c, System.Func<Vec3, Vector3> toWorld)
        {
            float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
            System.Func<float, float, float, Vector3> at = (x, y, z) =>
            {
                var off = new Vec3(cy * x + sy * z, y, -sy * x + cy * z);
                return toWorld(table != null ? table.FromAnchor(anchor, off) : anchor + off);
            };
            const int Steps = 8;
            foreach (float y in onlyFloor ? new[] { y0 } : new[] { y0, y1 })
                for (int k = 0; k < Steps; k++)
                {
                    float u0 = -1f + 2f * k / Steps, u1 = -1f + 2f * (k + 1) / Steps;
                    EditLine(at(u0 * hx, y, -hz), at(u1 * hx, y, -hz), thick, c); EditLine(at(u0 * hx, y, hz), at(u1 * hx, y, hz), thick, c);
                    EditLine(at(-hx, y, u0 * hz), at(-hx, y, u1 * hz), thick, c); EditLine(at(hx, y, u0 * hz), at(hx, y, u1 * hz), thick, c);
                }
            if (!onlyFloor)
                foreach (var cx in new[] { -hx, hx }) foreach (var cz in new[] { -hz, hz }) EditLine(at(cx, y0, cz), at(cx, y1, cz), thick, c);
        }

        /// <summary>关卡里的一点在画面里的位置（星球、壳的房间按它的形状换）。</summary>
        Vector3 LevelToWorld(Vec3 p)
        {
            if (terrain == null) return V3v(p);
            var spot = terrain.Rooms.ToRoom(p);
            return ToWorld(spot.Room, new Vector3(spot.Pos.X, spot.Y, spot.Pos.Z));
        }

        void EditLine(Vector3 a, Vector3 b, float thick, Color c)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.01f) return;
            DrawRaw(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d / len), new Vector3(len, thick, 0.04f)), c);
        }

        /// <summary>selected：选中的那件（描一圈白边）；wiring：正在拖的线从哪件出发（-1 没有），拖到 wireTo。</summary>
        /// <summary>联动标签的颜色：跟着编号走（ARC-R130）。</summary>
        public static Color LinkColor(int number) { return MechColors[(number - 1) % MechColors.Length]; }

        /// <summary>一条联动的线：只走水平和竖直，不出现斜线（ARC-R136）——先横着走到对方的左右位置，再前后，最后上下。</summary>
        void EditWire(Vector3 a, Vector3 b, float thick, Color c)
        {
            Vector3 m1 = new Vector3(b.x, a.y, a.z), m2 = new Vector3(b.x, a.y, b.z);
            EditLine(a, m1, thick, c); EditLine(m1, m2, thick, c); EditLine(m2, b, thick, c);
        }

        /// <summary>编辑器里一件东西的朝向：用的是模拟核心里同一个算法（水平朝向加竖直面里的角度），画出来和对局里一致。</summary>
        static Quaternion EditRot(float yaw, float roll)
        {
            var t = Solid.Turned(default(Vec3), new Vec3(1f, 1f, 1f), yaw, 0f, roll);
            return Quaternion.LookRotation(new Vector3(t.AxisZ.X, t.AxisZ.Y, t.AxisZ.Z), new Vector3(t.AxisY.X, t.AxisY.Y, t.AxisY.Z));
        }

        /// <summary>编辑器里每件弯着画的东西的网（按件缓存）：位置、大小、房间都没变就不重建（与对局里的省法同一个道理）。</summary>
        struct BentKey { public Vec3 Pos; public float HX, HY, HZ; public int Room; public Vec3 RoomPos, RoomHalf; public RoomFloor Floor; }
        readonly Dictionary<int, KeyValuePair<BentKey, Mesh>> editBent = new Dictionary<int, KeyValuePair<BentKey, Mesh>>();

        /// <summary>
        /// 编辑器里放在星球、壳房间里的方块类（方块、门、平台、水、箱子、尖刺、横杆）画成弯的（用户 2026-12-13 09:24：“放在球面上的时候应该变成弯的”）：
        /// 和对局里同一个换法（CurvedPart.Bend → AddBentBox）。不在球面房间里的返回 false（照平的画）。
        /// </summary>
        bool EditBent(LevelEditor ed, EditItem it, RoomTable table, Color c)
        {
            var centreAt = LevelEditor.BodyCentre(it, table);
            int room = table.RoomOfPoint(centreAt);
            if (table.LevelSpace(room)) return false;
            var shape = table.Shape(room);
            LevelRoom lr = default(LevelRoom); var rooms = ed.RoomList(); if (room - 1 >= 0 && room - 1 < rooms.Length) lr = rooms[room - 1];
            var key = new BentKey { Pos = centreAt, HX = it.HalfX, HY = it.HalfY, HZ = ed.DepthOf(it), Room = room, RoomPos = lr.Pos, RoomHalf = lr.Half, Floor = lr.Floor };
            KeyValuePair<BentKey, Mesh> got;
            Mesh m;
            if (editBent.TryGetValue(it.Id, out got) && got.Key.Equals(key)) m = got.Value;
            else
            {
                var b = CurvedPart.Bend(table, room, new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = centreAt, Half = new Vec3(it.HalfX, it.HalfY, ed.DepthOf(it)) });
                Vector3 centre = U3(table.World(room, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                scratchV.Clear(); scratchN.Clear(); scratchI.Clear();
                AddBentBox(scratchV, scratchN, scratchI, b, shape, centre);
                m = ToMesh(got.Value, scratchV, scratchN, scratchI);
                editBent[it.Id] = new KeyValuePair<BentKey, Mesh>(key, m);
            }
            DrawRaw(m, lit, Matrix4x4.identity, c);
            return true;
        }

        public void DrawEditor(LevelEditor ed, int selected, int wiring, Vector3 wireTo, float layerY)
        {
            var linkNo = ed.LinkNumbers();
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f);
            // 联动的线画在东西的外面：横版在朝镜头的那一面前面，箱庭在东西上方一点
            Vector3 wireOff = ed.Side ? new Vector3(0f, 0f, -LevelEditor.Depth - 0.06f) : new Vector3(0f, 0.12f, 0f);
            if (ed.Side) EditLine(new Vector3(0f, ed.FailBelowY, ed.PlaneZ), new Vector3(ed.Size, ed.FailBelowY, ed.PlaneZ), 0.05f, new Color(0.8f, 0.2f, 0.2f, 1f));   // 失败线
            else
            {
                // 箱庭：工作高度那一层的边框（关卡的范围），东西摆在这一层上
                Color lc = new Color(0.9f, 0.9f, 0.5f, 1f); float n = ed.Size;
                EditLine(new Vector3(0f, layerY, 0f), new Vector3(n, layerY, 0f), 0.06f, lc); EditLine(new Vector3(n, layerY, 0f), new Vector3(n, layerY, n), 0.06f, lc);
                EditLine(new Vector3(n, layerY, n), new Vector3(0f, layerY, n), 0.06f, lc); EditLine(new Vector3(0f, layerY, n), new Vector3(0f, layerY, 0f), 0.06f, lc);
            }
            // 星球、壳房间（ARC-R165）：里面的东西按那一处球面的“上”立着画；球按对局里的房间表画（同一个 RoomTable.ForLevel）
            var curved = ed.CurvedTable();
            int roomNo = 0;
            foreach (var it in ed.Items)
            {
                float z = it.Pos.Z, depth = ed.DepthOf(it) * 2f;
                Color c = it.Water ? new Color(0.15f, 0.45f, 0.8f) : it.Hidden ? new Color(0.35f, 0.85f, 0.9f) * 0.6f : it.Cloaked ? new Color(0.45f, 0.2f, 0.45f) : EditColors[(int)it.Kind];
                var at = new Vector3(it.Pos.X, it.CentreY, z);
                Quaternion upRot = Quaternion.identity;
                if (curved != null && !LevelEditor.IsArea(it.Kind))
                {
                    var spot = curved.ToRoom(it.Pos);
                    if (!curved.LevelSpace(spot.Room))
                    {
                        V3 eu, up, ev;
                        curved.Shape(spot.Room).Frame(spot.Pos, out eu, out up, out ev);
                        upRot = Quaternion.FromToRotation(Vector3.up, U3(up));
                        if (it.Bottom) at = new Vector3(it.Pos.X, it.Pos.Y, it.Pos.Z) + U3(up) * it.HalfY;   // 脚踩在球面上：身体沿那里的“上”立起来
                    }
                }
                bool solid = it.Kind == EditKind.Block || it.Kind == EditKind.Door || it.Kind == EditKind.Platform || it.Kind == EditKind.Crate || it.Kind == EditKind.Hazard || it.Kind == EditKind.Spikes;
                var size = new Vector3(it.HalfX * 2f, it.HalfY * 2f, solid ? depth : 0.3f);
                if (it.Kind == EditKind.Sensor) size.z = 0.05f;
                if (it.Kind == EditKind.GoalZone)
                {
                    // 终点区：十二条边，贴着球面的就跟着弯（ARC-R207）；编辑器里关卡坐标就是画面坐标
                    ZoneOutline(curved, it.Pos, new Vec3(it.HalfX, it.HalfY, depth * 0.5f), false, 0.07f, c, V3v);
                }
                else if (it.Kind == EditKind.Room)
                {
                    // 房间：只描十二条边（一块范围，不挡路）
                    float rx = it.HalfX, ry = it.HalfY, rz = depth * 0.5f;
                    for (int sa = -1; sa <= 1; sa += 2)
                        for (int sb = -1; sb <= 1; sb += 2)
                        {
                            EditLine(at + new Vector3(-rx, sa * ry, sb * rz), at + new Vector3(rx, sa * ry, sb * rz), 0.07f, c);
                            EditLine(at + new Vector3(sa * rx, -ry, sb * rz), at + new Vector3(sa * rx, ry, sb * rz), 0.07f, c);
                            EditLine(at + new Vector3(sa * rx, sb * ry, -rz), at + new Vector3(sa * rx, sb * ry, rz), 0.07f, c);
                        }
                    if (it.Kind == EditKind.Room) roomNo++;   // 终点区不是房间：不算房间的编号
                    if (it.Kind == EditKind.Room && it.Floor != RoomFloor.Flat && curved != null)
                    {
                        // 星球、壳：画出那个球（三个互相垂直的圈），大小就是对局里的那个球（房间表里的形状）；占位的画法
                        float rad = curved.Shape(roomNo).Radius;
                        Color fc = it.Floor == RoomFloor.Planet ? new Color(0.45f, 0.8f, 0.5f) : new Color(0.5f, 0.75f, 0.95f);
                        for (int seg = 0; seg < 24; seg++)
                        {
                            float a0 = seg * Mathf.PI / 12f, a1 = (seg + 1) * Mathf.PI / 12f;
                            Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rad, p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rad;
                            EditLine(at + new Vector3(p0.x, p0.y, 0f), at + new Vector3(p1.x, p1.y, 0f), 0.07f, fc);
                            EditLine(at + new Vector3(p0.x, 0f, p0.y), at + new Vector3(p1.x, 0f, p1.y), 0.07f, fc);
                            EditLine(at + new Vector3(0f, p0.x, p0.y), at + new Vector3(0f, p1.x, p1.y), 0.07f, fc);
                        }
                    }
                }
                else if (it.Kind == EditKind.LowGravity)
                {
                    Vector3 a0 = at + new Vector3(-it.HalfX, -it.HalfY), a1 = at + new Vector3(it.HalfX, -it.HalfY), a2 = at + new Vector3(it.HalfX, it.HalfY), a3 = at + new Vector3(-it.HalfX, it.HalfY);
                    EditLine(a0, a1, 0.05f, c); EditLine(a1, a2, 0.05f, c); EditLine(a2, a3, 0.05f, c); EditLine(a3, a0, 0.05f, c);
                }
                else if (it.Kind == EditKind.Wind)
                {
                    // 气流：范围画成四条边的框，里面一支指着风向的箭头
                    Vector3 a0 = at + new Vector3(-it.HalfX, -it.HalfY), a1 = at + new Vector3(it.HalfX, -it.HalfY), a2 = at + new Vector3(it.HalfX, it.HalfY), a3 = at + new Vector3(-it.HalfX, it.HalfY);
                    EditLine(a0, a1, 0.05f, c); EditLine(a1, a2, 0.05f, c); EditLine(a2, a3, 0.05f, c); EditLine(a3, a0, 0.05f, c);
                    Vector3 d = Quaternion.Euler(0f, 0f, it.Roll) * Vector3.right;
                    EditLine(at - d * 0.8f, at + d * 0.8f, 0.12f, c); EditLine(at + d * 0.8f, at + d * 0.3f + new Vector3(-d.y, d.x) * 0.35f, 0.1f, c); EditLine(at + d * 0.8f, at + d * 0.3f - new Vector3(-d.y, d.x) * 0.35f, 0.1f, c);
                }
                else if (it.Kind == EditKind.Seesaw)
                {
                    // 跷跷板：两块板和中间一根连杆（示意）
                    DrawRaw(box, lit, Matrix4x4.TRS(at + Vector3.left * it.Power, Quaternion.identity, new Vector3(it.HalfX * 2f, it.HalfY * 2f, depth)), c);
                    DrawRaw(box, lit, Matrix4x4.TRS(at + Vector3.right * it.Power, Quaternion.identity, new Vector3(it.HalfX * 2f, it.HalfY * 2f, depth)), c);
                    EditLine(at + Vector3.left * it.Power, at + Vector3.right * it.Power, 0.06f, c * 0.7f);
                }
                else if (solid && curved != null && EditBent(ed, it, curved, c)) { }   // 放在星球、壳上：和对局里一样弯（AddBentBox）
                else DrawRaw(box, lit, Matrix4x4.TRS(at, upRot * EditRot(it.Yaw, it.Roll), size), it.Kind == EditKind.Sensor ? c * 0.5f : c);
                if (it.Kind == EditKind.Shooter) EditLine(at, at + Quaternion.Euler(0f, 0f, it.Roll) * Vector3.right * 1.2f, 0.12f, new Color(1f, 0.6f, 0.2f));
                if (it.Kind == EditKind.Emitter) EditLine(at, at + EditRot(it.Yaw, it.Roll) * Vector3.right * 1.5f, 0.08f, new Color(0.6f, 1f, 0.95f));
                if (it.Kind == EditKind.Mirror) DrawRaw(box, lit, Matrix4x4.TRS(at, EditRot(it.YawOn, it.RollOn), new Vector3(size.x, 0.03f, 0.1f)), new Color(0.95f, 0.45f, 0.85f) * 0.8f);   // 通了之后的角度：一条细线
                if (LevelEditor.TwoEnded(it.Kind))
                {
                    var b = new Vector3(it.PosB.X, it.PosB.Y + (it.Bottom ? it.HalfY : 0f), it.PosB.Z);
                    Quaternion upB = Quaternion.identity;
                    if (curved != null)
                    {
                        var sb = curved.ToRoom(it.PosB);
                        if (!curved.LevelSpace(sb.Room))
                        {
                            V3 eu, up, ev; curved.Shape(sb.Room).Frame(sb.Pos, out eu, out up, out ev);
                            upB = Quaternion.FromToRotation(Vector3.up, U3(up));
                            if (it.Bottom) b = new Vector3(it.PosB.X, it.PosB.Y, it.PosB.Z) + U3(up) * it.HalfY;
                        }
                    }
                    // 两头之间的路线：球面房间里沿着弧（与对局里它走的路线同一个换算，RoomTable.Along）；别处是直线
                    int ra, rb; bool across = ed.TeleportAcross(it, out ra, out rb);   // 两头在不同房间的传送装置：照跨房间联动，不把线拉过去（ARC-R185），两头的提示由编辑器界面写
                    int segs = across ? 0 : curved == null ? 1 : Mathf.Clamp(Mathf.CeilToInt((b - at).magnitude / 1.5f), 1, 32);
                    Vec3 pa = new Vec3(at.x, at.y, at.z), pb = new Vec3(b.x, b.y, b.z); Vector3 last = at;
                    for (int sg = 1; sg <= segs; sg++)
                    {
                        Vector3 q = sg == segs ? b : V3v(curved.Along(pa, pb, sg / (float)segs));
                        EditLine(last, q, 0.05f, c * 0.7f); last = q;
                    }
                    DrawRaw(box, lit, Matrix4x4.TRS(b, upB, new Vector3(size.x, size.y, 0.2f)), c * 0.45f);     // 另一头：暗一点的影子，可以拖
                }
                if (it.Id == selected && it.Kind == EditKind.GoalZone)
                {
                    // 选中的终点区：白框就是它那个形状外面一圈（平地上是盒子，星球、壳上跟着弯）（ARC-R208）
                    const float m = 0.08f;
                    GroundBox(curved, it.Pos, it.HalfX + m, -m, 2f * it.HalfY + m, depth * 0.5f + m, 0f, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected && it.Kind != EditKind.Room && curved != null && !curved.LevelSpace(curved.RoomOfPoint(LevelEditor.BodyCentre(it, curved))))
                {
                    // 选中的、放在星球或壳上的那件：白框跟着那里地面的形状弯（ARC-R208）；中心是它身体的中心，沿那里的“上”上下各一半
                    const float m = 0.08f; float hz = size.z * 0.5f + m;
                    GroundBox(curved, LevelEditor.BodyCentre(it, curved), it.HalfX + m, -it.HalfY - m, it.HalfY + m, hz, solid ? 0f : it.Yaw, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected)
                {
                    // 选中的那件：描出整个长方体的十二条边（3D 视角里从哪边看都看得出选中的是哪一件）
                    float hx = it.HalfX + 0.08f, hy = it.HalfY + 0.08f, hz = size.z * 0.5f + 0.08f; var q = upRot * EditRot(it.Yaw, it.Roll);
                    for (int sa = -1; sa <= 1; sa += 2)
                        for (int sb = -1; sb <= 1; sb += 2)
                        {
                            EditLine(at + q * new Vector3(-hx, sa * hy, sb * hz), at + q * new Vector3(hx, sa * hy, sb * hz), 0.06f, Color.white);
                            EditLine(at + q * new Vector3(sa * hx, -hy, sb * hz), at + q * new Vector3(sa * hx, hy, sb * hz), 0.06f, Color.white);
                            EditLine(at + q * new Vector3(sa * hx, sb * hy, -hz), at + q * new Vector3(sa * hx, sb * hy, hz), 0.06f, Color.white);
                        }
                }
                foreach (int src in it.Inputs)
                {
                    var s = ed.Find(src); if (s == null) continue;
                    if (it.Id != selected && src != selected) continue;   // 线只在选中它两头的某一件时才画（ARC-R130）；平时靠颜色加数字的标签认
                    if (ed.RoomOf(s) != ed.RoomOf(it))
                    {
                        // 跨房间的：不把线拉过去，只在选中的这一头画一小段，旁边的文字说连到哪个房间（ARC-R130）
                        var me = it.Id == selected ? at : new Vector3(s.Pos.X, s.CentreY, s.Pos.Z);
                        EditLine(me + wireOff, me + wireOff + Vector3.up * 1.5f, 0.08f, LinkColor(linkNo[src]));
                        continue;
                    }
                    EditWire(new Vector3(s.Pos.X, s.CentreY, s.Pos.Z) + wireOff, at + wireOff, 0.08f, LinkColor(linkNo[src]));
                }
            }
            if (wiring >= 0)
            {
                var s = ed.Find(wiring);
                if (s != null) EditWire(new Vector3(s.Pos.X, s.CentreY, s.Pos.Z) + wireOff, wireTo + wireOff, 0.1f, EditColors[(int)s.Kind] * pulse);
            }
        }
    }
}
