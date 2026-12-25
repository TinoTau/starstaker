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
        /// 终点区的十二条边（ARC-R206、R207）：从底面中心 bottom 起，高 0 到 2·half.Y。编辑器和对局画的是同一个形状。yaw：水平转了多少度（星球、壳上）。onlyFloor：只描底面四条边（对局里）。
        /// </summary>
        void ZoneOutline(RoomTable table, Vec3 bottom, Vec3 half, float yaw, bool onlyFloor, float thick, Color c, System.Func<Vec3, Vector3> toWorld)
        {
            GroundBox(table, bottom, half.X, onlyFloor ? 0.03f : 0f, 2f * half.Y, half.Z, yaw, onlyFloor, thick, c, toWorld);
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

        float editLines = 1f;   // 线画粗几倍（台子上的缩小模型退远了看）
        /// <summary>气流、重力区的示意：那里立着的一个框（左右、上下）。</summary>
        void EditSquare(Vector3 at, Quaternion rot, EditItem it, Color c)
        {
            Vector3 x = rot * Vector3.right * it.HalfX, y = rot * Vector3.up * it.HalfY;
            EditLine(at - x - y, at + x - y, 0.05f, c); EditLine(at + x - y, at + x + y, 0.05f, c); EditLine(at + x + y, at - x + y, 0.05f, c); EditLine(at - x + y, at - x - y, 0.05f, c);
        }

        void EditLine(Vector3 a, Vector3 b, float thick, Color c)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.01f) return;
            DrawRaw(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d / len), new Vector3(len, thick * editLines, 0.04f * editLines)), c);
        }

        /// <summary>selected：选中的那件（描一圈白边）；wiring：正在拖的线从哪件出发（-1 没有），拖到 wireTo。</summary>
        /// <summary>联动标签的颜色：跟着编号走（ARC-R130）。</summary>
        public static Color LinkColor(int number) { return MechColors[(number - 1) % MechColors.Length]; }

        /// <summary>
        /// 一条联动的线：只走水平和竖直，不出现斜线（ARC-R136）——先横着走到对方的左右位置，再前后，最后上下。off：线离东西多远。
        /// 两头在同一个星球、壳上：同样三段，沿球面走，离地面高出 off.y。
        /// </summary>
        void EditWire(RoomTable table, Vector3 a, Vector3 b, Vector3 off, float thick, Color c)
        {
            Vec3 from = new Vec3(a.x, a.y, a.z), to = new Vec3(b.x, b.y, b.z);
            if (table != null && !table.LevelSpace(table.RoomOfPoint(from)) && table.RoomOfPoint(to) == table.RoomOfPoint(from))
            {
                Vec3 d = table.ToAnchor(from, to), p0 = new Vec3(0f, off.y, 0f);
                foreach (var p1 in new[] { new Vec3(d.X, off.y, 0f), new Vec3(d.X, off.y, d.Z), new Vec3(d.X, d.Y + off.y, d.Z) })
                {
                    int segs = Mathf.Clamp(Mathf.CeilToInt((p1 - p0).Len), 1, 48);
                    for (int k = 0; k < segs; k++) EditLine(V3v(table.FromAnchor(from, p0 + (p1 - p0) * (k / (float)segs))), V3v(table.FromAnchor(from, p0 + (p1 - p0) * ((k + 1) / (float)segs))), thick, c);
                    p0 = p1;
                }
                return;
            }
            a += off; b += off;
            Vector3 m1 = new Vector3(b.x, a.y, a.z), m2 = new Vector3(b.x, a.y, b.z);
            EditLine(a, m1, thick, c); EditLine(m1, m2, thick, c); EditLine(m2, b, thick, c);
        }

        /// <summary>编辑器里一件东西的朝向：用的是模拟核心里同一个算法（水平朝向加竖直面里的角度），画出来和对局里一致。</summary>
        static Quaternion EditRot(float yaw, float roll)
        {
            var t = Solid.Turned(default(Vec3), new Vec3(1f, 1f, 1f), yaw, 0f, roll);
            return Quaternion.LookRotation(new Vector3(t.AxisZ.X, t.AxisZ.Y, t.AxisZ.Z), new Vector3(t.AxisY.X, t.AxisY.Y, t.AxisY.Z));
        }

        /// <summary>关卡里的 p 那一处，左右、上、前后朝哪：平地上不转；星球、壳上是那一片地面坐标（和对局里机关的坐标系同一个）。</summary>
        static Quaternion GroundRot(RoomTable table, Vec3 p)
        {
            if (table == null) return Quaternion.identity;
            var spot = table.ToRoom(p); if (table.LevelSpace(spot.Room)) return Quaternion.identity;
            var g = table.Shape(spot.Room).PatchAt(spot.Pos); return Quaternion.LookRotation(U3(g.E2), U3(g.Up));
        }

        KeyValuePair<Mesh, Mesh> planetFloor, shellFloor;   // 半径 1 米的星球、壳的地面（画的时候放大到那么大）
        /// <summary>编辑器里的一个星球、壳：和对局里一样的格子地面，挡得住背面的东西；壳朝着镜头的那半边自己就不画。</summary>
        void EditBall(Vector3 centre, float radius, bool planet)
        {
            var got = planet ? planetFloor : shellFloor;
            if (got.Key == null) { got = BallFloor(new ArenaShape(1f, 1f, planet), Vector3.zero); if (planet) planetFloor = got; else shellFloor = got; }
            var at = Matrix4x4.TRS(centre, Quaternion.identity, Vector3.one * radius); Color c = planet ? new Color(0.2f, 0.36f, 0.26f) : new Color(0.22f, 0.32f, 0.42f);
            DrawRaw(got.Key, lit, at, c); DrawRaw(got.Value, lit, at, c * 1.25f);
        }

        /// <summary>编辑器里每件弯着画的东西的网（按件缓存）：位置、大小、房间都没变就不重建（与对局里的省法同一个道理）。</summary>
        struct BentKey { public Vec3 Pos; public float HX, HY, HZ, Yaw; public int Room; public Vec3 RoomPos, RoomHalf; public RoomFloor Floor; }
        readonly Dictionary<int, KeyValuePair<BentKey, Mesh>> editBent = new Dictionary<int, KeyValuePair<BentKey, Mesh>>();

        /// <summary>
        /// 编辑器里放在星球、壳房间里的方块类（方块、门、平台、水、箱子、尖刺、横杆）画成弯的（用户 2026-12-13 09:24：“放在球面上的时候应该变成弯的”）：
        /// 和对局里同一个换法（CurvedPart.Bend → AddBentBox）。不在球面房间里的返回 false（照平的画）。id：缓存记在哪一格（手上举着的单独一格，它和原来那件编号一样）。
        /// </summary>
        bool EditBent(LevelEditor ed, EditItem it, RoomTable table, Color c, int id)
        {
            var centreAt = LevelEditor.BodyCentre(it, table);
            int room = table.RoomOfPoint(centreAt);
            if (table.LevelSpace(room)) return false;
            var shape = table.Shape(room);
            var key = new BentKey { Pos = centreAt, HX = it.HalfX, HY = it.HalfY, HZ = ed.DepthOf(it), Yaw = it.Yaw, Room = room, RoomPos = table.Origin(room), RoomHalf = new Vec3(shape.Radius, 0f, 0f), Floor = shape.Outer ? RoomFloor.Planet : RoomFloor.Shell };
            KeyValuePair<BentKey, Mesh> got;
            Mesh m;
            if (editBent.TryGetValue(id, out got) && got.Key.Equals(key)) m = got.Value;
            else
            {
                var b = CurvedPart.Bend(table, room, new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = centreAt, Half = new Vec3(it.HalfX, it.HalfY, ed.DepthOf(it)), Yaw = it.Yaw });
                Vector3 centre = U3(table.World(room, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                scratchV.Clear(); scratchN.Clear(); scratchI.Clear();
                AddBentBox(scratchV, scratchN, scratchI, b, shape, centre);
                m = ToMesh(got.Value, scratchV, scratchN, scratchI);
                editBent[id] = new KeyValuePair<BentKey, Mesh>(key, m);
            }
            DrawRaw(m, lit, Matrix4x4.identity, c);
            return true;
        }

        Matrix4x4? modelFrame;   // 不是 null：正在画台子上的缩小模型，关卡坐标先换到台子上（DrawRaw 里乘）
        readonly LevelEditor modelHand = new LevelEditor();

        /// <summary>关卡坐标换到台子上（LevelFit），台面正中是原点；turn：沙盘绕自己的正中转成什么样（手在星球、壳上时，把那里转到朝上），转了以后抬高到最低的角也不低过台面。不转时就是 LevelFit.OnPad。</summary>
        public static Matrix4x4 LevelOnPad(LevelFit fit, Quaternion turn)
        {
            Vector3 x = turn * Vector3.right, y = turn * Vector3.up, z = turn * Vector3.forward;
            float lift = (Mathf.Abs(x.y) * fit.Wide + Mathf.Abs(y.y) * fit.Tall + Mathf.Abs(z.y) * fit.Deep) * 0.5f;
            return Matrix4x4.TRS(new Vector3(0f, lift * fit.Scale, 0f), turn, Vector3.one * fit.Scale) * Matrix4x4.Translate(new Vector3(-fit.MidX, -fit.BaseY - fit.Tall * 0.5f, -fit.MidZ));
        }
        /// <summary>关卡坐标换到画面里：台子照台面正中那一点的“上”立着（空间站的地面是弯的）。</summary>
        public Matrix4x4 LevelModelMatrix(Vector3 origin, LevelFit fit, Quaternion turn) { return Matrix4x4.TRS(ToWorld(origin), FrameRot(origin), Vector3.one) * LevelOnPad(fit, turn); }

        /// <summary>拼装台上的关卡：横版（STN-R135）是一块竖着的板，前面立着关卡的缩小模型；箱庭（STN-R142）是一块沙盘，底下一层板；held 是手上那一件（半透明，null 没有）；selected 描白边；wiring 正在从哪一件拖线（-1 没有），拖到 wireTo；lines 线画粗几倍；hand 是手在哪（箱庭：从那里往下画一条竖线和一个落点，看得出悬空多高；null 不画）；farEnd：手上挪的是另一头，白边描在那一头；turn：沙盘转成什么样（LevelOnPad），底下的板不转；seenBy：从哪台镜头看（壳朝着它的那半边墙上的东西不画，STN-R151.3）。画法和关卡编辑器同一段。</summary>
        public void DrawLevelModel(Vector3 origin, LevelFit fit, LevelEditor ed, EditItem held, int selected, int wiring = -1, Vector3 wireTo = default(Vector3), float lines = 1f, Vec3? hand = null, bool farEnd = false, Quaternion? turn = null, Camera seenBy = null)
        {
            var frame = LevelModelMatrix(origin, fit, turn ?? Quaternion.identity); modelFrame = LevelModelMatrix(origin, fit, Quaternion.identity); editLines = Mathf.Max(1f, lines);
            try
            {
                float x0 = fit.MidX - fit.Wide * 0.5f, x1 = fit.MidX + fit.Wide * 0.5f;
                var board = new Color(0.16f, 0.19f, 0.26f);
                float top = fit.BaseY + Mathf.Min(0.08f / fit.Scale, LevelFit.Margin - 0.2f);   // 箱庭的板抬高一点：空间站的地是弯的，台面两边翘起来会盖住平的板（Unity 第三十七次查看）
                if (ed.Side) DrawRaw(box, lit, Matrix4x4.TRS(new Vector3(fit.MidX, fit.BaseY + fit.Tall * 0.5f, fit.MidZ + LevelEditor.Depth + 0.3f), Quaternion.identity, new Vector3(fit.Wide, fit.Tall, 0.3f)), board);
                else DrawRaw(box, lit, Matrix4x4.TRS(new Vector3(fit.MidX, (fit.BaseY + top) * 0.5f, fit.MidZ), Quaternion.identity, new Vector3(fit.Wide, top - fit.BaseY, fit.Deep)), board);
                EditFrame(ed, x0, x1, fit.MidZ - fit.Deep * 0.5f, fit.MidZ + fit.Deep * 0.5f, top + 0.02f);
                modelFrame = frame; var balls = ed.CurvedTable(); Vec3? eye = null;
                if (seenBy != null) { Vector3 e = frame.inverse.MultiplyPoint3x4(seenBy.transform.position); eye = new Vec3(e.x, e.y, e.z); }
                var gone = eye.HasValue && hand.HasValue ? ed.InTheWay(eye.Value, hand.Value, held != null && held.Kind == EditKind.Room) : null;
                DrawEditorItems(ed, selected, wiring, wireTo, balls, eye, false, gone);
                if (hand != null)
                {
                    // 竖线沿那里的“上”：球面上指着球心
                    Vec3 h = hand.Value; bool room = held != null && held.Kind == EditKind.Room; float land = ed.Under(h, held, top); var amber = new Color(1f, 0.75f, 0.2f);
                    Vector3 foot = V3v(ed.AtHeight(h, land, room)), up = V3v(ed.UpAt(h, room)); var flat = room ? Quaternion.identity : GroundRot(balls, h);
                    EditLine(V3v(h), foot, 0.05f, amber);
                    float r = 0.35f * editLines; foot += up * 0.05f;   // 落点：一个平放的十字，每一臂的外端贴着那里的地面（在壳里照平的画，外端会伸到壳外面去）
                    foreach (var arm in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
                    {
                        Vector3 e = foot + flat * arm * r;
                        EditLine(foot, V3v(ed.AtHeight(new Vec3(e.x, e.y, e.z), land + 0.05f, room)), 0.05f, amber);
                    }
                }
                if (held == null) return;
                modelHand.Items.Clear(); modelHand.Items.Add(held); modelHand.PlaneZ = ed.PlaneZ; modelHand.Side = ed.Side;
                float keep = Alpha; Alpha = 0.55f; DrawEditorItems(modelHand, held.Id, -1, Vector3.zero, balls, held.Kind == EditKind.Room ? eye : null, farEnd); Alpha = keep;
            }
            finally { modelFrame = null; editLines = 1f; }
        }

        /// <summary>横版：失败线，从左右 x0 画到 x1；箱庭：高 y 那一层的边框（沙盘的边）。</summary>
        void EditFrame(LevelEditor ed, float x0, float x1, float z0, float z1, float y)
        {
            if (ed.Side) { if (ed.FailBelowY > -1000f) EditLine(new Vector3(x0, ed.FailBelowY, ed.PlaneZ), new Vector3(x1, ed.FailBelowY, ed.PlaneZ), 0.05f, new Color(0.8f, 0.2f, 0.2f, 1f)); return; }
            Color lc = new Color(0.9f, 0.9f, 0.5f, 1f);
            EditLine(new Vector3(x0, y, z0), new Vector3(x1, y, z0), 0.06f, lc); EditLine(new Vector3(x1, y, z0), new Vector3(x1, y, z1), 0.06f, lc);
            EditLine(new Vector3(x1, y, z1), new Vector3(x0, y, z1), 0.06f, lc); EditLine(new Vector3(x0, y, z1), new Vector3(x0, y, z0), 0.06f, lc);
        }

        /// <summary>curved：关卡的 CurvedTable()（手上举着的那一件不在关卡里，也按关卡的球面立着、弯着）；eye：镜头在关卡里的哪里（null：不管挡没挡住，全画）；gone：哪些球挡着手，只画线（LevelEditor.InTheWay）。</summary>
        void DrawEditorItems(LevelEditor ed, int selected, int wiring, Vector3 wireTo, RoomTable curved, Vec3? eye = null, bool farEnd = false, bool[] gone = null)
        {
            var linkNo = ed.LinkNumbers();
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f);
            // 联动的线画在东西的外面：横版在朝镜头的那一面前面，箱庭在东西上方一点
            Vector3 wireOff = ed.Side ? new Vector3(0f, 0f, -LevelEditor.Depth - 0.06f) : new Vector3(0f, 0.12f, 0f);
            // 星球、壳房间（ARC-R165）：里面的东西按那一处球面的“上”立着画；球按对局里的房间表画（同一个 RoomTable.ForLevel）
            foreach (var it in ed.Items)
            {
                float z = it.Pos.Z, depth = ed.DepthOf(it) * 2f;
                Color c = it.Water ? new Color(0.15f, 0.45f, 0.8f) : it.Hidden ? new Color(0.35f, 0.85f, 0.9f) * 0.6f : it.Cloaked ? new Color(0.45f, 0.2f, 0.45f) : EditColors[(int)it.Kind];
                var at = new Vector3(it.Pos.X, it.CentreY, z);
                Quaternion upRot = Quaternion.identity;
                if (curved != null && !LevelEditor.IsArea(it.Kind)) { upRot = GroundRot(curved, it.Pos); at = V3v(LevelEditor.BodyCentre(it, curved)); }   // 脚踩在球面上：身体沿那里的“上”立起来
                var facing = upRot * EditRot(it.Yaw, 0f);   // 连它自己水平转的那一下
                bool covers = eye.HasValue && ed.Covers(it, curved, eye.Value, false, gone), coversFar = eye.HasValue && LevelEditor.TwoEnded(it.Kind) && ed.Covers(it, curved, eye.Value, true, gone);   // 在壳朝着镜头的那半边墙上：不画
                if (!ed.Side && it.Kind == EditKind.Block) c *= 0.8f + 0.4f * Mathf.PingPong(it.CentreY * 0.3f, 1f);   // 高低不同的方块深浅不一样：从上往下看，摆在地板上的那块才看得出来（同上）
                bool solid = it.Kind == EditKind.Block || it.Kind == EditKind.Door || it.Kind == EditKind.Platform || it.Kind == EditKind.Crate || it.Kind == EditKind.Hazard || it.Kind == EditKind.Spikes;
                bool pad = !ed.Side && (it.Kind == EditKind.Plate || it.Kind == EditKind.Bounce || it.Kind == EditKind.Teleporter);   // 踩的垫子：前后和左右一样宽，和对局里画的一样（原来只有 0.3 米的一条，Unity 第四十二次查看）
                var size = new Vector3(it.HalfX * 2f, it.HalfY * 2f, solid || it.Kind == EditKind.Seesaw ? depth : pad ? it.HalfX * 2f : 0.3f);
                if (it.Kind == EditKind.Sensor) size.z = 0.05f;
                if (covers) { }
                else if (it.Kind == EditKind.GoalZone)
                {
                    // 终点区：十二条边，贴着球面的就跟着弯（ARC-R207）；编辑器里关卡坐标就是画面坐标
                    ZoneOutline(curved, it.Pos, new Vec3(it.HalfX, it.HalfY, depth * 0.5f), it.Yaw, false, 0.07f, c, V3v);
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
                    if (it.Floor != RoomFloor.Flat)
                    {
                        // 星球、壳：画出那个球，外加三个互相垂直的圈；大小就是对局里的那个球（最短的半宽，RoomTable.ForLevel）；占位的画法
                        float rad = Mathf.Min(rx, Mathf.Min(ry, rz));
                        if (gone == null || !gone[ed.RoomNumber(it)]) EditBall(at, rad, it.Floor == RoomFloor.Planet);   // 挡住手的球只留线
                        Color fc = it.Floor == RoomFloor.Planet ? new Color(0.45f, 0.8f, 0.5f) : new Color(0.5f, 0.75f, 0.95f);
                        for (int seg = 0; seg < 24; seg++)
                        {
                            float a0 = seg * Mathf.PI / 12f, a1 = (seg + 1) * Mathf.PI / 12f;
                            Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rad, p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rad;
                            foreach (var ring in new[] { Quaternion.identity, Quaternion.Euler(90f, 0f, 0f), Quaternion.Euler(0f, 90f, 0f) })
                            {
                                Vector3 q0 = ring * new Vector3(p0.x, p0.y, 0f), q1 = ring * new Vector3(p1.x, p1.y, 0f);
                                if (it.Floor == RoomFloor.Shell && eye.HasValue && Vector3.Dot(q0 + q1, at + (q0 + q1) * 0.5f - V3v(eye.Value)) < 0f) continue;   // 壳朝着镜头的那半边：线也不画
                                EditLine(at + q0, at + q1, 0.07f, fc);
                            }
                        }
                    }
                }
                else if (it.Kind == EditKind.LowGravity)
                {
                    EditSquare(at, facing, it, c);
                }
                else if (it.Kind == EditKind.Wind)
                {
                    // 气流：范围画成四条边的框，里面一支指着风向的箭头
                    EditSquare(at, facing, it, c);
                    var blow = facing * Quaternion.Euler(0f, 0f, it.Roll); Vector3 d = blow * Vector3.right, w = blow * Vector3.up;
                    EditLine(at - d * 0.8f, at + d * 0.8f, 0.12f, c); EditLine(at + d * 0.8f, at + d * 0.3f + w * 0.35f, 0.1f, c); EditLine(at + d * 0.8f, at + d * 0.3f - w * 0.35f, 0.1f, c);
                }
                else if (it.Kind == EditKind.Seesaw)
                {
                    // 跷跷板：两块板和中间一根连杆（示意）
                    foreach (float side in new[] { -it.Power, it.Power })
                    {
                        Vector3 along = EditRot(it.Yaw, 0f) * new Vector3(side, 0f, 0f); Vec3 o = new Vec3(along.x, along.y, along.z), p = curved != null ? curved.FromAnchor(it.Pos, o) : it.Pos + o;   // 球面上两块板沿弧摆在两边（和对局里同一个换算）
                        DrawRaw(box, lit, Matrix4x4.TRS(V3v(p), Quaternion.FromToRotation(upRot * Vector3.up, GroundRot(curved, p) * Vector3.up) * facing, new Vector3(it.HalfX * 2f, it.HalfY * 2f, depth)), c); EditLine(at, V3v(p), 0.06f, c * 0.7f);
                    }
                }
                else if (solid && curved != null && EditBent(ed, it, curved, c, ReferenceEquals(ed, modelHand) ? -1 : it.Id)) { }   // 放在星球、壳上：和对局里一样弯（AddBentBox）
                else DrawRaw(box, lit, Matrix4x4.TRS(at, upRot * EditRot(it.Yaw, it.Roll), size), it.Kind == EditKind.Sensor ? c * 0.5f : c);
                if (it.Kind == EditKind.Shooter && !covers) EditLine(at, at + facing * Quaternion.Euler(0f, 0f, it.Roll) * Vector3.right * 1.2f, 0.12f, new Color(1f, 0.6f, 0.2f));
                if (it.Kind == EditKind.Emitter && !covers) EditLine(at, at + upRot * EditRot(it.Yaw, it.Roll) * Vector3.right * 1.5f, 0.08f, new Color(0.6f, 1f, 0.95f));
                if (it.Kind == EditKind.Mirror && !covers) DrawRaw(box, lit, Matrix4x4.TRS(at, upRot * EditRot(it.YawOn, it.RollOn), new Vector3(size.x, 0.03f, 0.1f)), new Color(0.95f, 0.45f, 0.85f) * 0.8f);   // 通了之后的角度：一条细线
                if (LevelEditor.TwoEnded(it.Kind))
                {
                    var b = V3v(LevelEditor.Middle(it, curved, true)); var upB = GroundRot(curved, it.PosB);
                    // 两头之间的路线：球面房间里沿着弧（与对局里它走的路线同一个换算，RoomTable.Along）；别处是直线
                    int ra, rb; bool across = ed.TeleportAcross(it, out ra, out rb) || covers || coversFar || it.Kind == EditKind.Teleporter && curved != null && curved.RoomOfPoint(it.Pos) != curved.RoomOfPoint(it.PosB);   // 两头在不同房间的传送装置：照跨房间联动，不把线拉过去（ARC-R185），两头的提示由编辑器界面写
                    int segs = across ? 0 : curved == null ? 1 : Mathf.Clamp(Mathf.CeilToInt((b - at).magnitude / 1.5f), 1, 32);
                    Vec3 pa = new Vec3(at.x, at.y, at.z), pb = new Vec3(b.x, b.y, b.z); Vector3 last = at;
                    for (int sg = 1; sg <= segs; sg++)
                    {
                        Vector3 q = sg == segs ? b : V3v(curved.Along(pa, pb, sg / (float)segs));
                        EditLine(last, q, 0.05f, c * 0.7f); last = q;
                    }
                    if (!coversFar) DrawRaw(box, lit, Matrix4x4.TRS(b, upB, new Vector3(size.x, size.y, ed.Side || !(solid || pad) ? 0.2f : size.z)), c * 0.45f);     // 另一头：暗一点的影子，可以拖
                }
                bool end2 = farEnd && LevelEditor.TwoEnded(it.Kind);   // 白边描在另一头
                if (it.Id == selected && (end2 ? coversFar : covers)) { }
                else if (it.Id == selected && it.Kind == EditKind.GoalZone)
                {
                    // 选中的终点区：白框就是它那个形状外面一圈（平地上是盒子，星球、壳上跟着弯）（ARC-R208）
                    const float m = 0.08f;
                    GroundBox(curved, it.Pos, it.HalfX + m, -m, 2f * it.HalfY + m, depth * 0.5f + m, it.Yaw, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected && it.Kind != EditKind.Room && curved != null && !curved.LevelSpace(curved.RoomOfPoint(end2 ? it.PosB : it.Pos)))
                {
                    // 选中的、放在星球或壳上的那件：白框跟着那里地面的形状弯（ARC-R208）；中心是它身体的中心，沿那里的“上”上下各一半
                    const float m = 0.08f; float hz = size.z * 0.5f + m;
                    GroundBox(curved, LevelEditor.Middle(it, curved, end2), it.HalfX + (it.Kind == EditKind.Seesaw ? it.Power : 0f) + m, -it.HalfY - m, it.HalfY + m, hz, it.Yaw, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected)
                {
                    // 选中的那件：描出整个长方体的十二条边（3D 视角里从哪边看都看得出选中的是哪一件）
                    float hx = it.HalfX + (it.Kind == EditKind.Seesaw ? it.Power : 0f) + 0.08f, hy = it.HalfY + 0.08f, hz = (it.Kind == EditKind.Room ? depth : size.z) * 0.5f + 0.08f; var q = upRot * EditRot(it.Yaw, it.Roll);
                    if (end2) at = V3v(LevelEditor.Middle(it, curved, true));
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
                        var one = it.Id == selected ? it : s; Vector3 me = V3v(LevelEditor.BodyCentre(one, curved)), lift = GroundRot(curved, one.Pos) * Vector3.up;
                        if (!ed.Side) me += lift * wireOff.y; else me += wireOff;
                        EditLine(me, me + lift * 1.5f, 0.08f, LinkColor(linkNo[src]));
                        continue;
                    }
                    EditWire(curved, V3v(LevelEditor.BodyCentre(s, curved)), V3v(LevelEditor.BodyCentre(it, curved)), wireOff, 0.08f, LinkColor(linkNo[src]));
                }
            }
            if (wiring >= 0)
            {
                var s = ed.Find(wiring);
                if (s != null) EditWire(curved, V3v(LevelEditor.BodyCentre(s, curved)), wireTo, wireOff, 0.1f, EditColors[(int)s.Kind] * pulse);
            }
        }
    }
}
