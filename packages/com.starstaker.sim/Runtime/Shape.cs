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
        public ArenaShape(float radius, float chart, bool outer) : this(radius, chart, outer, float.MaxValue) { }

        /// <summary>top：这个球面房间的天花板（离球面最高能到多高）；PvP 的球场不设（float.MaxValue，用玩法的 Ceiling）。</summary>
        public ArenaShape(float radius, float chart, bool outer, float top)
        {
            Shell = true; Sphere = true; Outer = outer; Radius = radius; Chart = chart; Top = top;
        }

        /// <summary>
        /// 天花板：脚底离地面最高能到多高（与玩法的 Ceiling 取小的那个）。内部关卡的星球房间是 9 级滞空的跳跃高度（ARC-R168，LevelBlueprint.PlanetCeiling）；
        /// 其余形状不设（float.MaxValue）。
        /// </summary>
        public readonly float Top = float.MaxValue;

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

        // ---- 弧面坐标（ARC-R169：“所有物体的延伸和移动都按弧面来，迷你星球的意思就是把平面坐标变成弧面坐标”） ----
        /// <summary>
        /// 从球面上 n（单位向量，从球心指出去）出发、沿球面走到 w 那个方向：走过的弧长分到 n 处的两根切线方向 e1、e2 上（a、b）。rc 是量弧长用的半径（球面的半径）。
        /// 平面上的“相对位置”到了球面上就是这个：离得多远按弧长算，与高度无关。
        /// </summary>
        public static void ArcLog(V3 n, V3 e1, V3 e2, float rc, V3 w, out float a, out float b)
        {
            a = 0f; b = 0f;
            float wl = w.Len; if (wl < 1e-6f) return;
            V3 u = w * (1f / wl); float cs = V3.Dot(n, u); V3 t = u - n * cs; float sn = t.Len;
            if (sn < 1e-7f) { if (cs < 0f) a = rc * (float)Math.PI; return; }   // 正对面（对跖点）：离原点半圈，方向任取长边方向；不能当成原点
            float s = rc * (float)Math.Atan2(sn, cs) / sn;
            a = V3.Dot(t, e1) * s; b = V3.Dot(t, e2) * s;
        }

        /// <summary>ArcLog 的逆：从 n 沿球面朝 e1·a + e2·b 的方向走那么长的弧，到的那个方向（单位向量）。</summary>
        public static V3 ArcExp(V3 n, V3 e1, V3 e2, float rc, float a, float b)
        {
            float d = (float)Math.Sqrt(a * a + b * b);
            if (d < 1e-7f) return n;
            float th = d / rc;
            return n * (float)Math.Cos(th) + (e1 * a + e2 * b) * ((float)Math.Sin(th) / d);
        }

        /// <summary>chart 那一处的一片地面坐标（球面房间；ARC-R170）：长边方向 e1。</summary>
        public GroundPatch PatchAt(Vec2 chart, V3 e1) { return GroundPatch.Make(World(chart, 0f) * (1f / Radius), e1, Radius, Outer); }

        /// <summary>chart 那一处的一片地面坐标，长边方向取关卡的 X 投到切平面上（CurvedPart.LevelX）。</summary>
        public GroundPatch PatchAt(Vec2 chart)
        {
            V3 eu, up, ev; Frame(chart, out eu, out up, out ev);
            return PatchAt(chart, CurvedPart.LevelX(up, eu));
        }

        /// <summary>同 Local，但地面内的两个分量按弧长算（ARC-R169）。平的场地与 Local 相同。</summary>
        public void ArcLocal(Vec2 o, float oy, Vec2 p, float py, out Vec2 rel, out float relY)
        {
            if (!Sphere) { Local(o, oy, p, py, out rel, out relY); return; }
            V3 eu, up, ev; Frame(o, out eu, out up, out ev);
            float a, h, b; PatchAt(o, eu).ToFlat(World(p, py), out a, out h, out b);   // o 那一片地面坐标（ARC-R170）
            rel = new Vec2(a, b); relY = h - oy;
        }

        /// <summary>以 o 为原点、o 处的“上”为纵轴，点 p 的相对位置：rel 是地面内的两个分量，relY 是高度差。</summary>
        public void Local(Vec2 o, float oy, Vec2 p, float py, out Vec2 rel, out float relY)
        {
            if (!Shell) { rel = p - o; relY = py - oy; return; }
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            if (Sphere)
            {
                // 星球、壳（ARC-R170、R172）：o 那一片地面坐标里的位置——横向按弧长，高度差按离球面量。子弹、视线、索敌、命中都由此按弧面走，没有地平线
                float a, h, b; GroundPatch.Make(World(o, 0f) * (1f / Radius), eu, Radius, Outer).ToFlat(World(p, py), out a, out h, out b);
                rel = new Vec2(a, b); relY = h - oy;
                return;
            }
            V3 d = World(p, py) - World(o, oy);
            rel = new Vec2(V3.Dot(d, eu), V3.Dot(d, ev)); relY = V3.Dot(d, up);
        }

        /// <summary>Local 的逆运算。</summary>
        public void FromLocal(Vec2 o, float oy, Vec2 rel, float relY, out Vec2 p, out float py)
        {
            if (!Shell) { p = o + rel; py = oy + relY; return; }
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            V3 w = Sphere ? GroundPatch.Make(World(o, 0f) * (1f / Radius), eu, Radius, Outer).ToWorld(rel.X, oy + relY, rel.Z)   // 星球、壳：沿地面坐标走（ARC-R170、R172）
                          : World(o, oy) + eu * rel.X + ev * rel.Z + up * relY;
            ToChart(w.X, w.Y, w.Z, out p, out py);
        }

        /// <summary>把 o 处坐标系里的向量换到 p 处的坐标系（向量在真实空间里不变）。</summary>
        public void Carry(Vec2 o, Vec2 p, ref Vec2 v, ref float vy)
        {
            if (!Shell) return;
            V3 eu, up, ev;
            Frame(o, out eu, out up, out ev);
            if (Sphere)
            {
                // 星球、壳：o 那一片沿地面挪到 p，方向跟着转过去（沿弧飞的东西方向不变，ARC-R172）；竖直的那一份还是竖直的
                var g = GroundPatch.Make(World(o, 0f) * (1f / Radius), eu, Radius, Outer);
                float a, h, b; g.ToFlat(World(p, 0f), out a, out h, out b);
                var moved = g.Moved(a, b);
                V3 tw = moved.E1 * v.X + moved.E2 * v.Z;
                Frame(p, out eu, out up, out ev);
                v = new Vec2(V3.Dot(tw, eu), V3.Dot(tw, ev));
                return;
            }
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
            if (Sphere) { Vec2 rel; float ry; Local(a, 0f, b, 0f, out rel, out ry); return (float)Math.Sqrt(rel.LenSq); }   // 沿球面的弧长（ARC-R172）
            return (World(a, 0f) - World(b, 0f)).Len;
        }

        /// <summary>两处（地面坐标加高度）在真实空间里的距离的平方。平面场地上就是三个方向的差的平方和。</summary>
        public float DistSq3(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!Shell) { float dx = a.X - b.X, dy = ay - by, dz = a.Z - b.Z; return dx * dx + dy * dy + dz * dz; }
            if (Sphere) { Vec2 rel; float ry; Local(a, ay, b, by, out rel, out ry); return rel.LenSq + ry * ry; }   // 地面坐标里的距离（ARC-R172）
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
        public Vec2 D; public float Rise;

        /// <summary>A 到 B 转过的角度（弧度）。</summary>
        public float Angle { get { return AtA.Length == 0 ? 0f : (float)Math.Sqrt(D.LenSq) / AtA[0].P.R; } }

        public Terrain.BoxObj Pose(int part, float u)
        {
            var b = AtA[part];
            b.P = b.P.Moved(D.X * u, D.Z * u);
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
        /// 离球面的高度上下各 Half.Y；长、宽在那一点的切平面里，长边朝着它在关卡里长边的方向（投到切平面上；几乎竖直时用那里的坐标轴）。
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
            V3 eu, up, ev;
            shape.Frame(chart, out eu, out up, out ev);
            var axis = Solid.Turned(p.Pos, p.Half, p.Yaw, 0f, 0f).AxisX;
            V3 a = new V3(axis.X, axis.Y, axis.Z);
            V3 t = a - up * V3.Dot(a, up);
            V3 e1 = t.Len > 1e-3f ? t.Normalized : eu;
            return new Terrain.BoxObj { P = shape.PatchAt(chart, e1), HalfU = p.Half.X, HalfV = p.Half.Z, Bottom = yc - p.Half.Y, Top = yc + p.Half.Y };
        }

        /// <summary>关卡的 X 方向投到“上”为 up 的切平面里（几乎竖直时用 fallback）：弯的方块的长边、锚点坐标系的 X 都按它。</summary>
        public static V3 LevelX(V3 up, V3 fallback)
        {
            V3 t = new V3(1f, 0f, 0f) - up * up.X;
            return t.Len > 1e-3f ? t.Normalized : fallback;
        }
    }
}
