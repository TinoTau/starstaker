// 房间表与弯曲的地面：位置、地面块、弯的会动件与零件（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;

namespace StarStaker.Sim
{
    /// <summary>房间里的一处：哪个房间，那个房间的地面坐标，离那里地面的高度（ARC-R155）。单位、弹道等的位置都是这样记的（MotorState.Room、Pos、Y）。</summary>
    public struct Spot
    {
        public int Room; public Vec2 Pos; public float Y;
        public Spot(int room, Vec2 pos, float y) { Room = room; Pos = pos; Y = y; }
    }

    /// <summary>
    /// 一局的房间表（ARC-R155、R144、R154）：每个房间的形状，和它在关卡里的摆放。房间编号就是这张表的下标。
    /// 只有一个房间的玩法（八角笼、壳中斗、迷你星球……）：只有 0 号。
    /// 内部关卡：0 号是“房间外面”（关卡里不在任何房间范围里的地方，平的），关卡蓝图里的第 k 个房间（LevelBlueprint.Rooms[k]）是 k+1 号。
    /// 平的房间与 0 号共用关卡坐标（方块体、机关都写在关卡坐标里）；星球、壳的房间各有一个球面，球心在房间的中心，
    /// 半径是房间三个方向里最小的那个半宽，地面坐标是相对这个球说的（球面摊开的正方形，边长取关卡的边长，好让快照的量化照旧）。
    /// 圆筒的“首尾相接”是整张格子网格的性质，所以圆筒只能是唯一的房间。
    /// </summary>
    public sealed class RoomTable
    {
        /// <summary>一局最多几个房间：房间编号在运动状态里、线上都是一个字节。Claude 先定的，不是玩法数值。</summary>
        public const int MaxRooms = 256;
        readonly ArenaShape[] shapes;
        readonly Vec3[] origins;      // 房间在关卡里的原点：球面房间是球心；平的房间是关卡原点
        readonly LevelRoom[] ranges;  // 关卡里的房间范围（只有关卡有；第 k 个是 k+1 号房间）

        RoomTable(ArenaShape[] s, Vec3[] o, LevelRoom[] r)
        {
            if (s.Length == 0) throw new ArgumentException("a match has at least one room");
            if (s.Length > MaxRooms) throw new ArgumentException("a match has at most " + MaxRooms + " rooms (room numbers are one byte on the wire and in MotorState), got " + s.Length);
            for (int i = 0; i < s.Length; i++)
                if (s[i].Shell && !s[i].Sphere && s.Length != 1) throw new ArgumentException("a cylinder room must be the only room of its match (the grid wraps as a whole)");
            shapes = s; origins = o; ranges = r;
        }

        /// <summary>只有一个房间（0 号）的玩法。</summary>
        public static RoomTable Single(ArenaShape shape) { return new RoomTable(new[] { shape }, new[] { new Vec3(0f, 0f, 0f) }, new LevelRoom[0]); }

        /// <summary>内部关卡：0 号是房间外面，第 k 个房间是 k+1 号。chart：关卡的边长（球面房间摊开后的正方形不超过它）。</summary>
        public static RoomTable ForLevel(LevelRoom[] rooms, float chart)
        {
            var s = new ArenaShape[rooms.Length + 1]; var o = new Vec3[rooms.Length + 1];
            s[0] = ArenaShape.Flat;
            for (int k = 0; k < rooms.Length; k++)
            {
                var rm = rooms[k];
                if (rm.Floor == RoomFloor.Flat) { s[k + 1] = ArenaShape.Flat; continue; }
                float radius = Math.Min(rm.Half.X, Math.Min(rm.Half.Y, rm.Half.Z));
                // 摊开的正方形和球面一样大（面积相同，地面坐标的一格大约就是 1 米，和 PvP 的球场一样；ARC-R166 时改）；不超过关卡的边长（快照按它量化）
                bool planet = rm.Floor == RoomFloor.Planet;
                s[k + 1] = new ArenaShape(radius, Math.Min(chart, radius * SquarePerRadius), planet, planet ? LevelBlueprint.PlanetCeiling : float.MaxValue);   // 星球的天花板（ARC-R168）；壳里升过球心就到了对面，没有天花板
                o[k + 1] = rm.Pos;
            }
            return new RoomTable(s, o, (LevelRoom[])rooms.Clone());
        }

        /// <summary>和半径 1 的球面积相同的正方形的边长：√(4π)。</summary>
        public const float SquarePerRadius = 3.5449077f;

        public int Count { get { return shapes.Length; } }
        public ArenaShape Shape(int room) { return shapes[room]; }
        /// <summary>这个房间的坐标是不是就是关卡坐标（平的房间、圆筒与 0 号；只有球面房间不是）：方块体、会动的方块体、格子、机关、高度场都在关卡坐标里。</summary>
        public bool LevelSpace(int room) { return !shapes[room].Sphere; }

        /// <summary>关卡里的一点（编辑器、蓝图里写的位置）在哪个房间：落在哪个房间的范围里；都不在是 0 号。范围只在这里用。</summary>
        public int RoomOfPoint(Vec3 p) { return LevelBlueprint.RoomAt(ranges, p) + 1; }

        /// <summary>关卡里写的一点换成房间里的一处：先看它在哪个房间，再换成那个房间的坐标（球面房间：从球心看它的方向与离球面的高度）。</summary>
        public Spot ToRoom(Vec3 p)
        {
            int r = RoomOfPoint(p); var s = shapes[r];
            if (!s.Sphere) return new Spot(r, new Vec2(p.X, p.Z), p.Y);
            Vec2 c; float y; var o = origins[r];
            s.ToChart(p.X - o.X, p.Y - o.Y, p.Z - o.Z, out c, out y);
            return new Spot(r, c, y);
        }

        /// <summary>反过来：房间里的一处在关卡里是哪一点（编辑器、蓝图用）。关卡坐标里的房间（平的、圆筒）原样返回。</summary>
        public Vec3 ToLevel(Spot at)
        {
            if (LevelSpace(at.Room)) return new Vec3(at.Pos.X, at.Y, at.Pos.Z);
            V3 w = World(at.Room, at.Pos, at.Y);
            return new Vec3(w.X, w.Y, w.Z);
        }

        /// <summary>
        /// 锚点 anchor 加上偏移 off（写在锚点那一片地面坐标里：横向两个是弧长，off.Y 是离球面高出多少）落在 room 号球面房间的哪一处（地面坐标与离球面的高度）。
        /// 会动的方块体的几块（CurvedMover.Make）、连在一起的水（编辑器，ARC-R178）都按它摆。
        /// </summary>
        public void AnchorChart(int room, Vec3 anchor, Vec3 off, out Vec2 chart, out float y)
        {
            var shape = shapes[room];
            float ya;
            ToChart(room, new V3(anchor.X, anchor.Y, anchor.Z), out chart, out ya);
            y = ya + off.Y;
            if (off.X == 0f && off.Z == 0f) return;
            V3 w = shape.PatchAt(chart).ToWorld(off.X, 0f, off.Z);
            float yy; shape.ToChart(w.X, w.Y, w.Z, out chart, out yy);
        }

        /// <summary>同上，换回关卡里的一点。关卡坐标里的房间就是 anchor + off。</summary>
        public Vec3 FromAnchor(Vec3 anchor, Vec3 off)
        {
            int room = RoomOfPoint(anchor);
            if (LevelSpace(room)) return anchor + off;
            Vec2 c; float y; AnchorChart(room, anchor, off, out c, out y);
            return ToLevel(new Spot(room, c, y));
        }

        /// <summary>FromAnchor 的反面：关卡里的一点 p 写成锚点那一片地面坐标里的偏移。</summary>
        public Vec3 ToAnchor(Vec3 anchor, Vec3 p)
        {
            int room = RoomOfPoint(anchor);
            if (LevelSpace(room)) return p - anchor;
            var shape = shapes[room];
            Vec2 ca, cp; float ya, yp;
            ToChart(room, new V3(anchor.X, anchor.Y, anchor.Z), out ca, out ya);
            ToChart(room, new V3(p.X, p.Y, p.Z), out cp, out yp);
            float x, h, z; shape.PatchAt(ca).ToFlat(shape.World(cp, 0f), out x, out h, out z);
            return new Vec3(x, yp - ya, z);
        }

        /// <summary>
        /// 关卡里 a、b 两点之间那条路线上的第 u 处（0 是 a，1 是 b）。同一个球面房间里：平地上的直线换到弧面上（ARC-R169、R170）——
        /// 在 a 那一片地面坐标（GroundPatch）里走直线，横向按弧长、离球面的高度均匀变，与会动的方块体沿弧走（CurvedMover）是同一个换算。
        /// 关卡坐标里的房间、两点不在同一个房间：关卡里的直线。编辑器画两头之间的路线用它。
        /// </summary>
        public Vec3 Along(Vec3 a, Vec3 b, float u)
        {
            var sa = ToRoom(a);
            if (LevelSpace(sa.Room) || RoomOfPoint(b) != sa.Room) return a + (b - a) * u;
            var shape = shapes[sa.Room]; var g = shape.PatchAt(sa.Pos); var o = O3(sa.Room);
            float xa, ha, za, xb, hb, zb;
            g.ToFlat(new V3(a.X, a.Y, a.Z) - o, out xa, out ha, out za);
            g.ToFlat(new V3(b.X, b.Y, b.Z) - o, out xb, out hb, out zb);
            V3 w = g.ToWorld(xa + (xb - xa) * u, ha + (hb - ha) * u, za + (zb - za) * u) + o;
            return new Vec3(w.X, w.Y, w.Z);
        }

        /// <summary>
        /// 画面里的位置：room 号房间里的一处（地面坐标 + 高度）在真实三维空间里的哪一点。所有房间画在同一个空间里：
        /// 平的房间就是关卡坐标；圆筒按它自己弯；球面房间的球心摆在关卡里它的房间中心（PvP 的单房间球场球心在原点）。
        /// </summary>
        public V3 World(int room, Vec2 p, float y) { return shapes[room].World(p, y) + O3(room); }

        /// <summary>反过来：真实空间里的一点在 room 号房间里是哪一处。</summary>
        public void ToChart(int room, V3 w, out Vec2 p, out float y) { var o = O3(room); shapes[room].ToChart(w.X - o.X, w.Y - o.Y, w.Z - o.Z, out p, out y); }

        /// <summary>房间在关卡里的原点：球面房间是球心。</summary>
        public Vec3 Origin(int room) { return origins[room]; }
        V3 O3(int room) { var o = origins[room]; return new V3(o.X, o.Y, o.Z); }
    }
}

namespace StarStaker.Sim
{
    /// <summary>
    /// 内部关卡里放在星球、壳房间里的一块方块体，换成跟着球面弯的方块（ARC-R156、R158）：room 是它在的房间，Box 在那个房间自己的坐标里。
    /// </summary>
    /// <summary>
    /// 地面坐标的一小片（ARC-R169、R170：“把水平地面变成弧面”）。平地上的东西怎么写，在球面房间里就照样写在这一片里：
    /// 横向两个方向 (x, z) 是从原点 N 沿球面走过的弧长（分到长边方向 E1、宽边方向 E2 上），h 是离球面多高。
    /// 只有“地面坐标 → 真实空间”这一步（ToWorld / ToFlat）知道是弧面：墙沿半径竖直、光束和平台沿弧走、东西的移动，都是这一步顺带出来的。
    /// 东西在地面坐标里挪 (dx, dz)，就是把它这一片沿球面挪过去（Moved），朝向跟着转。
    /// </summary>
    public struct GroundPatch
    {
        public V3 N, E1, E2;   // 原点（从球心指出去的单位向量）与那里的长边、宽边方向
        public float R;        // 球面的半径：弧长都按它量
        public bool Outer;     // 站在球外（星球）；否则站在内壁上（壳），“上”朝球心

        public V3 Up { get { return Outer ? N : N * -1f; } }

        /// <summary>长边方向在这一片里水平转 deg 度以后朝哪：绕这里的“上”转，和平地上 Solid.Turned 的水平转同一个方向。</summary>
        public V3 Turned(float deg) { double a = deg * Math.PI / 180; return E1 * (float)Math.Cos(a) - E2 * (float)Math.Sin(a); }

        /// <summary>这一片里的偏移 off，换成水平转了 deg 度的那一片里的（Turned 那样转）。</summary>
        public static Vec3 Into(Vec3 off, float deg) { double a = deg * Math.PI / 180; float c = (float)Math.Cos(a), s = (float)Math.Sin(a); return new Vec3(off.X * c - off.Z * s, off.Y, off.X * s + off.Z * c); }

        /// <summary>原点 n、长边方向 e1（在切平面里）的一片。宽边方向 = 长边 × 上。</summary>
        public static GroundPatch Make(V3 n, V3 e1, float r, bool outer)
        {
            var g = new GroundPatch { N = n, E1 = e1, R = r, Outer = outer };
            g.E2 = V3.Cross(e1, g.Up);
            return g;
        }

        /// <summary>真实空间（房间自己的坐标，球心是原点）里的一点在这一片的地面坐标：横向弧长 x、z，离球面 h。</summary>
        public void ToFlat(V3 w, out float x, out float h, out float z)
        {
            ArenaShape.ArcLog(N, E1, E2, R, w, out x, out z);
            float l = w.Len; h = Outer ? l - R : R - l;
        }

        /// <summary>这一片的地面坐标 (x, h, z) 在真实空间里的哪一点。</summary>
        public V3 ToWorld(float x, float h, float z)
        {
            return ArenaShape.ArcExp(N, E1, E2, R, x, z) * (Outer ? R + h : R - h);
        }

        /// <summary>把这一片沿地面挪 (dx, dz)：原点沿球面走过去，长边、宽边方向跟着转（平地上就是平移）。</summary>
        public GroundPatch Moved(float dx, float dz)
        {
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d < 1e-7f) return this;
            V3 t = (E1 * dx + E2 * dz) * (1f / d), k = V3.Cross(N, t);
            float a = d / R;
            var g = this;
            g.N = Turn(N, k, a); g.E1 = Turn(E1, k, a); g.E2 = Turn(E2, k, a);
            return g;
        }

        /// <summary>v 绕单位向量 k 转 a 弧度（罗德里格斯公式）。</summary>
        public static V3 Turn(V3 v, V3 k, float a)
        {
            float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            return v * c + V3.Cross(k, v) * s + k * (V3.Dot(k, v) * (1f - c));
        }
    }

    /// <summary>
    /// 星球、壳房间里的一组会动的方块体（ARC-R166）：每块在轨迹起点 A 的弯方块，加上 A 到 B 在地面坐标里的位移 D 与高度变化 Rise。
    /// 走到 u（0 到 1，SolidTrack.U）时，每块的那一片沿地面挪 u × D、高度加 u × Rise——与平地上“A + (B − A) × u”是同一句话（ARC-R170）。
    /// </summary>
    public struct CurvedMover
    {
        public int Mover, Room;
        public Terrain.BoxObj[] AtA;
        public Vec2 D; public float Rise;   // D 写在第一块的那一片里
        Vec2[] each;                        // 几块的：同一段位移写在各自那一片里（各块转的角度可以不一样；一起走，不散开）

        /// <summary>A 到 B 转过的角度（弧度）。</summary>
        public float Angle { get { return AtA.Length == 0 ? 0f : (float)Math.Sqrt(D.LenSq) / AtA[0].P.R; } }

        public Terrain.BoxObj Pose(int part, float u)
        {
            var b = AtA[part];
            var d = each != null ? each[part] : D;
            b.P = b.P.Moved(d.X * u, d.Z * u);
            b.Bottom += Rise * u; b.Top += Rise * u;
            return b;
        }

        /// <summary>
        /// 蓝图里的第 m 组会动的方块体（在 room 号球面房间里）换成这样。轨迹的两头各有一个“锚点”（关卡里的一点，落在球面房间里）：
        /// 每块在那一头的中心 = 锚点 + 它在关卡里离锚点的偏移，偏移写在锚点那一片地面坐标里（关卡的 X → 长边方向，Y → 上，Z → 宽边方向）。
        /// 平台的锚点就是它自己那一头的中心（偏移是 0）；跷跷板的两块板的锚点是跷跷板的中心（板在两侧、上下走）。A 到 B 的位移按第一块量。
        /// </summary>
        public static CurvedMover Make(RoomTable table, int room, int m, LevelMover lm, Vec3 anchorA, Vec3 anchorB)
        {
            var cm = new CurvedMover { Mover = m, Room = room, AtA = new Terrain.BoxObj[lm.Parts.Length] };
            float ya0 = 0f, yb0;
            for (int i = 0; i < lm.Parts.Length; i++)
            {
                var p = lm.Parts[i];
                Vec2 c; float y;
                Place(table, room, anchorA, lm.A + p.Pos - anchorA, out c, out y);
                if (i == 0) ya0 = y;
                cm.AtA[i] = CurvedPart.BendAt(table.Shape(room), c, y, p);
            }
            Vec2 cb0;
            Place(table, room, anchorB, lm.B + lm.Parts[0].Pos - anchorB, out cb0, out yb0);
            float dx, dh, dz;
            cm.AtA[0].P.ToFlat(table.Shape(room).World(cb0, 0f), out dx, out dh, out dz);   // B 在 A 那一片地面坐标里的位置
            cm.D = new Vec2(dx, dz);
            cm.Rise = yb0 - ya0;
            if (lm.Parts.Length > 1 && (dx != 0f || dz != 0f))
            {
                cm.each = new Vec2[lm.Parts.Length];
                for (int i = 0; i < cm.each.Length; i++)
                {
                    var p = cm.AtA[i].P; float x, h, z; cm.AtA[0].P.ToFlat(p.N * p.R, out x, out h, out z);
                    var there = cm.AtA[0].P.Moved(x, z); V3 go = there.E1 * dx + there.E2 * dz;
                    cm.each[i] = i == 0 ? cm.D : new Vec2(V3.Dot(go, p.E1), V3.Dot(go, p.E2));
                }
            }
            return cm;
        }

        /// <summary>锚点 anchor 加上偏移 off（写在锚点那一片地面坐标里）落在球面房间的哪一处：地面坐标与离球面的高度。偏移是 0 就是锚点自己。</summary>
        static void Place(RoomTable table, int room, Vec3 anchor, Vec3 off, out Vec2 chart, out float y) { table.AnchorChart(room, anchor, off, out chart, out y); }
    }

    public struct CurvedPart
    {
        public int Room;
        public Terrain.BoxObj Box;

        /// <summary>
        /// 关卡里写的一块方块体（中心、三个半边长、转角）换成 room 号房间里弯的方块：中心正下方那一点是它的底面中心，
        /// 离球面的高度上下各 Half.Y；长、宽在那一点的切平面里，长边是那里的地面坐标的 X（LevelX，机关的坐标系也是它）绕那里的“上”转 Yaw 度（STN-R151：原来是先在关卡里转、再压到切平面上，星球侧面怎么转都不动、底下是反的）。
        /// 只认水平的转角（Validate 不让球面房间里的方块体有俯仰、侧倾）。
        /// </summary>
        public static Terrain.BoxObj Bend(RoomTable table, int room, BlueprintPart p)
        {
            Vec2 chart; float yc;
            table.ToChart(room, new V3(p.Pos.X, p.Pos.Y, p.Pos.Z), out chart, out yc);
            return BendAt(table.Shape(room), chart, yc, p);
        }

        /// <summary>同 Bend，中心已经换成了地面坐标 chart、离球面 yc（只用 p 的半边长与转角）。</summary>
        public static Terrain.BoxObj BendAt(ArenaShape shape, Vec2 chart, float yc, BlueprintPart p)
        {
            var ground = shape.PatchAt(chart);
            return new Terrain.BoxObj { P = p.Yaw == 0f ? ground : shape.PatchAt(chart, ground.Turned(p.Yaw)), HalfU = p.Half.X, HalfV = p.Half.Z, Bottom = yc - p.Half.Y, Top = yc + p.Half.Y };
        }

        /// <summary>关卡的 X 方向投到“上”为 up 的切平面里（几乎竖直时用 fallback）：弯的方块的长边、锚点坐标系的 X 都按它。</summary>
        public static V3 LevelX(V3 up, V3 fallback)
        {
            V3 t = new V3(1f, 0f, 0f) - up * up.X;
            return t.Len > 1e-3f ? t.Normalized : fallback;
        }
    }
}
