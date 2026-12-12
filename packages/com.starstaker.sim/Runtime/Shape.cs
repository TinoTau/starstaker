// 场地形状：位置一律存成“地面坐标 + 沿当地‘上’方向的高度”，由形状负责换算到真实三维。
// 平面场地（八角笼）：地面坐标就是平面坐标，“上”恒定。
// 壳体（壳中斗，ARN-02、ARN-08 至 ARN-12、ARN-32）：所有人站在内壁上，“上”朝向中心，头顶对面是另一侧的内壁。
//   球壳（ARN-32）：整个球面。地面坐标是把球面摊成一个正方形（八面体展开）后的两个数，只用来记录和传输位置，
//                   不能直接做加减；移动、距离、方向都通过这里的换算在真实空间里算。
//   圆筒（最初的原型，保留）：X 是沿内壁一圈的弧长（首尾相接），Z 是沿轴向的位置。
using System;

namespace StarStaker.Sim
{
    public struct V3
    {
        public float X, Y, Z;
        public V3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V3 operator *(V3 a, float s) { return new V3(a.X * s, a.Y * s, a.Z * s); }
        public static float Dot(V3 a, V3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static V3 Cross(V3 a, V3 b) { return new V3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        public float Len { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
        public V3 Normalized { get { float l = Len; return l > 1e-9f ? new V3(X / l, Y / l, Z / l) : new V3(1, 0, 0); } }
    }

    public sealed class ArenaShape
    {
        public static readonly ArenaShape Flat = new ArenaShape();

        public readonly bool Shell;    // 壳体（弯曲的场地）：圆筒或球壳
        public readonly bool Sphere;   // 球面：球壳的内壁，或星球的表面
        public readonly bool Outer;    // 迷你星球：站在球的外面，“上”背离球心，重力指向球心
        public bool Inner { get { return Shell && !Outer; } } // 站在内壁上：升过中心就到了对面
        public readonly float Circ;    // 圆筒：内壁一圈的长度
        public readonly float Radius;  // 内壁到中心（圆筒为轴心）的距离
        public readonly float Width;   // 圆筒：轴向宽度
        public readonly float Chart;   // 球壳：地面坐标的范围是 [0, Chart)

        ArenaShape() { }

        /// <summary>圆筒。</summary>
        public ArenaShape(float circ, float width)
        {
            Shell = true; Circ = circ; Width = width; Radius = circ / 6.28318548f;
        }

        /// <summary>球面：outer 为假是球壳的内壁（壳中斗），为真是星球的表面（迷你星球）。</summary>
        public ArenaShape(float radius, float chart, bool outer)
        {
            Shell = true; Sphere = true; Outer = outer; Radius = radius; Chart = chart;
        }

        /// <summary>离地面的高度对应的“到球心的距离”。</summary>
        float Rad(float y) { return Outer ? Radius + y : Radius - y; }
        /// <summary>真实空间里一个点离地面的高度。</summary>
        public float Altitude(V3 w) { return Outer ? w.Len - Radius : Radius - w.Len; }

        public float WrapU(float u)
        {
            if (!Shell || Sphere) return u;
            u %= Circ;
            return u < 0f ? u + Circ : u;
        }

        /// <summary>从 a 朝 b 走应该走的方向与大致距离（在 a 处的地面内）。圆筒上沿较短的一侧绕。</summary>
        public Vec2 Delta(Vec2 a, Vec2 b)
        {
            if (Sphere) { Vec2 rel; float ry; Local(a, 0f, b, 0f, out rel, out ry); return rel; }
            float dx = b.X - a.X;
            if (Shell) { if (dx > Circ * 0.5f) dx -= Circ; else if (dx < -Circ * 0.5f) dx += Circ; }
            return new Vec2(dx, b.Z - a.Z);
        }

        // 离内壁越高（越靠近中心），同样的移动速度转过的角度越大，也就是扫过的内壁越长（ARN-10）。
        // 但不能无限快：按“到中心的距离不小于半径的 35%”来算，在正中心时大约是地面上的 3 倍（占位）。
        float SweepRadius(float y) { return Outer ? Radius + y : Math.Max(Radius * 0.35f, Radius - y); }
        public float USpeedScale(float y) { return Shell ? Radius / SweepRadius(y) : 1f; }

        /// <summary>
        /// 内壁的重力在中心处抵消：越靠近中心越弱（ARN-12）。占位曲线：离内壁 70% 半径以内是完整重力，再往里线性减到中心处为 0。
        /// 不能从内壁起就线性减弱：那样榴弹朝上打会直接飞到对面，与“榴弹会掉回发射的这一边”（ARN-09）矛盾。
        /// </summary>
        public float GravityScale(float y)
        {
            if (!Shell || Outer) return 1f; // 星球表面：重力不随高度变（占位）
            float k = (Radius - y) / (Radius * 0.3f);
            return k < 0f ? 0f : k > 1f ? 1f : k;
        }

        // ---------- 球面与正方形的互换（八面体展开）：连续、没有极点，整个球面对应整个正方形 ----------
        V3 Dir(Vec2 p)
        {
            float u = p.X / Chart * 2f - 1f, v = p.Z / Chart * 2f - 1f;
            float au = Math.Abs(u), av = Math.Abs(v);
            float z = 1f - au - av, x, y;
            if (z >= 0f) { x = u; y = v; }
            else { x = (1f - av) * (u >= 0f ? 1f : -1f); y = (1f - au) * (v >= 0f ? 1f : -1f); }
            return new V3(x, y, z).Normalized;
        }

        Vec2 FromDir(V3 d)
        {
            float s = Math.Abs(d.X) + Math.Abs(d.Y) + Math.Abs(d.Z);
            float x = d.X / s, y = d.Y / s, u, v;
            if (d.Z >= 0f) { u = x; v = y; }
            else { u = (1f - Math.Abs(y)) * (x >= 0f ? 1f : -1f); v = (1f - Math.Abs(x)) * (y >= 0f ? 1f : -1f); }
            return new Vec2((u + 1f) * 0.5f * Chart, (v + 1f) * 0.5f * Chart);
        }

        /// <summary>球面上某个方向对应的地面坐标（给规则表摆放安全区、出生点用）。</summary>
        public Vec2 ChartOf(float dx, float dy, float dz) { return FromDir(new V3(dx, dy, dz).Normalized); }

        public V3 World(Vec2 p, float y)
        {
            if (!Shell) return new V3(p.X, y, p.Z);
            if (Sphere) return Dir(p) * Rad(y);
            float th = p.X / Radius, r = Radius - y;
            return new V3(r * (float)Math.Cos(th), r * (float)Math.Sin(th), p.Z);
        }

        public void ToWorld(Vec2 p, float y, out float wx, out float wy, out float wz)
        {
            V3 w = World(p, y); wx = w.X; wy = w.Y; wz = w.Z;
        }

        public void ToChart(float wx, float wy, float wz, out Vec2 p, out float y)
        {
            if (!Shell) { p = new Vec2(wx, wz); y = wy; return; }
            if (Sphere)
            {
                var w = new V3(wx, wy, wz);
                float l = w.Len;
                p = FromDir(l > 1e-5f ? w * (1f / l) : new V3(1, 0, 0)); y = Outer ? l - Radius : Radius - l;
                return;
            }
            float r = (float)Math.Sqrt(wx * wx + wy * wy);
            float th = (float)Math.Atan2(wy, wx);
            p = new Vec2(WrapU(th * Radius), wz); y = Radius - r;
        }

        /// <summary>地面坐标 p 处的坐标系：eu、ev 在地面内，up 朝向中心。三者满足 eu × up = ev。</summary>
        public void Frame(Vec2 p, out V3 eu, out V3 up, out V3 ev)
        {
            if (!Shell) { eu = new V3(1, 0, 0); up = new V3(0, 1, 0); ev = new V3(0, 0, 1); return; }
            if (Sphere)
            {
                V3 n = Dir(p);
                up = Outer ? n : n * -1f;
                // 在地面内取一个固定的参考方向；靠近参考轴的地方换另一根轴（那里的方向会突变，所以凡是需要连续的东西都在真实空间里记）
                V3 refAxis = Math.Abs(n.Z) < 0.9f ? new V3(0, 0, 1) : new V3(1, 0, 0);
                eu = V3.Cross(refAxis, n).Normalized;
                ev = V3.Cross(eu, up);
                return;
            }
            float th = p.X / Radius, c = (float)Math.Cos(th), s = (float)Math.Sin(th);
            eu = new V3(-s, c, 0); up = new V3(-c, -s, 0); ev = new V3(0, 0, 1);
        }

        /// <summary>以 o 为原点、o 处的“上”为纵轴，点 p 的相对位置：rel 是地面内的两个分量，relY 是高度差。</summary>
        public void Local(Vec2 o, float oy, Vec2 p, float py, out Vec2 rel, out float relY)
        {
            if (!Shell) { rel = p - o; relY = py - oy; return; }
            V3 d = World(p, py) - World(o, oy);
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            rel = new Vec2(V3.Dot(d, eu), V3.Dot(d, ev)); relY = V3.Dot(d, up);
        }

        /// <summary>Local 的逆运算。</summary>
        public void FromLocal(Vec2 o, float oy, Vec2 rel, float relY, out Vec2 p, out float py)
        {
            if (!Shell) { p = o + rel; py = oy + relY; return; }
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            V3 w = World(o, oy) + eu * rel.X + ev * rel.Z + up * relY;
            ToChart(w.X, w.Y, w.Z, out p, out py);
        }

        /// <summary>把 o 处坐标系里的向量换到 p 处的坐标系（向量在真实空间里不变）。</summary>
        public void Carry(Vec2 o, Vec2 p, ref Vec2 v, ref float vy)
        {
            if (!Shell) return;
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            V3 w = eu * v.X + ev * v.Z + up * vy;
            Frame(p, out eu, out up, out ev);
            v = new Vec2(V3.Dot(w, eu), V3.Dot(w, ev)); vy = V3.Dot(w, up);
        }

        /// <summary>在高度 y 处沿地面走一步 d（d 是当地坐标系里的位移）。高度不变：平行于内壁移动。</summary>
        public Vec2 Step(Vec2 p, float y, Vec2 d)
        {
            if (!Shell) return p + d;
            if (!Sphere) return new Vec2(WrapU(p.X + d.X * USpeedScale(y)), p.Z + d.Z);
            // 球壳：转过的角度 = 位移 / 到中心的距离（有下限）；在真实空间里走这一步，再落回同一高度
            float r = Rad(y);
            V3 eu, up, ev;
            Frame(p, out eu, out up, out ev);
            V3 w = World(p, y) + (eu * d.X + ev * d.Z) * (r / SweepRadius(y));
            Vec2 np; float ny;
            ToChart(w.X, w.Y, w.Z, out np, out ny);
            return np;
        }

        /// <summary>升过中心就到了对面：把“高度超过半径”的位置换成对面内壁上方的位置。</summary>
        public void Through(Vec2 p, float y, out Vec2 np, out float ny)
        {
            V3 w = World(p, y);
            ToChart(w.X, w.Y, w.Z, out np, out ny);
        }

        /// <summary>地面上两点之间的直线距离（真实空间）。</summary>
        public float GroundDist(Vec2 a, Vec2 b)
        {
            if (!Shell) return (float)Math.Sqrt(Vec2.DistSq(a, b));
            return (World(a, 0f) - World(b, 0f)).Len;
        }

        /// <summary>两处（地面坐标加高度）在真实空间里的距离的平方。平面场地上就是三个方向的差的平方和。</summary>
        public float DistSq3(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!Shell) { float dx = a.X - b.X, dy = ay - by, dz = a.Z - b.Z; return dx * dx + dy * dy + dz * dz; }
            V3 d = World(a, ay) - World(b, by);
            return V3.Dot(d, d);
        }
    }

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

        /// <summary>内部关卡：0 号是房间外面，第 k 个房间是 k+1 号。chart：球面房间摊开后正方形的边长（关卡的边长）。</summary>
        public static RoomTable ForLevel(LevelRoom[] rooms, float chart)
        {
            var s = new ArenaShape[rooms.Length + 1]; var o = new Vec3[rooms.Length + 1];
            s[0] = ArenaShape.Flat;
            for (int k = 0; k < rooms.Length; k++)
            {
                var rm = rooms[k];
                if (rm.Floor == RoomFloor.Flat) { s[k + 1] = ArenaShape.Flat; continue; }
                float radius = Math.Min(rm.Half.X, Math.Min(rm.Half.Y, rm.Half.Z));
                s[k + 1] = new ArenaShape(radius, chart, rm.Floor == RoomFloor.Planet);
                o[k + 1] = rm.Pos;
            }
            return new RoomTable(s, o, (LevelRoom[])rooms.Clone());
        }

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

        /// <summary>反过来：房间里的一处在关卡里是哪一点（画面、编辑器用）。</summary>
        public Vec3 ToLevel(Spot at)
        {
            var s = shapes[at.Room];
            if (!s.Sphere) return new Vec3(at.Pos.X, at.Y, at.Pos.Z);
            V3 w = s.World(at.Pos, at.Y); var o = origins[at.Room];
            return new Vec3(w.X + o.X, w.Y + o.Y, w.Z + o.Z);
        }
    }
}
