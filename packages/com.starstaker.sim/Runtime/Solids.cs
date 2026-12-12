// 方块体（ARC-04，统一架构第一段 A1 的第一步）：堡垒的外部与内部关卡共用的碰撞几何。
// 外部是任意朝向的长方体（ARC-R01：“建筑外观是自由角度碰撞”），内部关卡是与坐标轴对齐的长方体——后者只是朝向为零的前者，代码只有这一份。
// 这个文件只有几何：射线、身体（竖直的胶囊）与长方体的相交，长方体顶面的高度。还没有接进移动、视线、弹道、寻路（A1 的后几步）；现有玩法不经过这里。
using System;

namespace StarStaker.Sim
{
    public struct Vec3
    {
        public float X, Y, Z;
        public Vec3(float x, float y, float z) { X = x; Y = y; Z = z; }
        public static Vec3 operator +(Vec3 a, Vec3 b) { return new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static Vec3 operator -(Vec3 a, Vec3 b) { return new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static Vec3 operator *(Vec3 a, float s) { return new Vec3(a.X * s, a.Y * s, a.Z * s); }
        public static float Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public float Len { get { return (float)Math.Sqrt(X * X + Y * Y + Z * Z); } }
    }

    /// <summary>一个长方体：中心、三个半边长、三条互相垂直的单位轴（长方体自己的 x、y、z 在世界里的方向）。</summary>
    public struct Solid
    {
        public Vec3 Centre, Half;
        public Vec3 AxisX, AxisY, AxisZ;
        public Vec3 Min, Max;   // 世界坐标下的外包范围（粗筛用）

        /// <summary>与坐标轴对齐的长方体（内部关卡用的规整几何）。</summary>
        public static Solid Aligned(Vec3 centre, Vec3 half) { return Turned(centre, half, 0f, 0f, 0f); }

        /// <summary>
        /// 任意朝向的长方体。先绕自己的 z 轴滚转 roll，再绕 x 轴俯仰 pitch，最后绕竖直的 y 轴偏航 yaw（角度）。
        /// 三个角都是 0 时与 Aligned 逐位相同。
        /// </summary>
        public static Solid Turned(Vec3 centre, Vec3 half, float yawDeg, float pitchDeg, float rollDeg)
        {
            if (half.X <= 0f || half.Y <= 0f || half.Z <= 0f) throw new ArgumentException("a solid needs three positive half sizes, got " + half.X + ", " + half.Y + ", " + half.Z);
            var s = new Solid { Centre = centre, Half = half };
            if (yawDeg == 0f && pitchDeg == 0f && rollDeg == 0f)
            {
                s.AxisX = new Vec3(1f, 0f, 0f); s.AxisY = new Vec3(0f, 1f, 0f); s.AxisZ = new Vec3(0f, 0f, 1f);
            }
            else
            {
                double y = yawDeg * Math.PI / 180.0, p = pitchDeg * Math.PI / 180.0, r = rollDeg * Math.PI / 180.0;
                float cy = (float)Math.Cos(y), sy = (float)Math.Sin(y), cp = (float)Math.Cos(p), sp = (float)Math.Sin(p), cr = (float)Math.Cos(r), sr = (float)Math.Sin(r);
                // R = Ry(yaw) · Rx(pitch) · Rz(roll)；三条轴是 R 的三列
                s.AxisX = new Vec3(cy * cr + sy * sp * sr, cp * sr, -sy * cr + cy * sp * sr);
                s.AxisY = new Vec3(-cy * sr + sy * sp * cr, cp * cr, sy * sr + cy * sp * cr);
                s.AxisZ = new Vec3(sy * cp, -sp, cy * cp);
            }
            float ex = Math.Abs(s.AxisX.X) * half.X + Math.Abs(s.AxisY.X) * half.Y + Math.Abs(s.AxisZ.X) * half.Z;
            float ey = Math.Abs(s.AxisX.Y) * half.X + Math.Abs(s.AxisY.Y) * half.Y + Math.Abs(s.AxisZ.Y) * half.Z;
            float ez = Math.Abs(s.AxisX.Z) * half.X + Math.Abs(s.AxisY.Z) * half.Y + Math.Abs(s.AxisZ.Z) * half.Z;
            s.Min = new Vec3(centre.X - ex, centre.Y - ey, centre.Z - ez); s.Max = new Vec3(centre.X + ex, centre.Y + ey, centre.Z + ez);
            return s;
        }

        /// <summary>世界里的一点换到长方体自己的坐标（原点在中心）。</summary>
        public Vec3 ToLocal(Vec3 p) { var d = p - Centre; return new Vec3(Vec3.Dot(d, AxisX), Vec3.Dot(d, AxisY), Vec3.Dot(d, AxisZ)); }
        Vec3 DirToLocal(Vec3 d) { return new Vec3(Vec3.Dot(d, AxisX), Vec3.Dot(d, AxisY), Vec3.Dot(d, AxisZ)); }

        /// <summary>
        /// 从 from 沿 dir 走 maxT 以内（dir 不必是单位长，t 按 dir 的倍数算）会不会碰到这个长方体；碰到时 t 是进入的位置（起点在里面时是 0）。
        /// </summary>
        public bool Ray(Vec3 from, Vec3 dir, float maxT, out float t)
        {
            Vec3 o = ToLocal(from), d = DirToLocal(dir);
            float t0 = 0f, t1 = maxT;
            t = 0f;
            if (!Slab(o.X, d.X, Half.X, ref t0, ref t1) || !Slab(o.Y, d.Y, Half.Y, ref t0, ref t1) || !Slab(o.Z, d.Z, Half.Z, ref t0, ref t1)) return false;
            t = t0;
            return true;
        }

        static bool Slab(float o, float d, float h, ref float t0, ref float t1)
        {
            if (d == 0f) return o >= -h && o <= h;
            float a = (-h - o) / d, b = (h - o) / d;
            if (a > b) { float s = a; a = b; b = s; }
            if (a > t0) t0 = a;
            if (b < t1) t1 = b;
            return t0 <= t1;
        }

        /// <summary>
        /// 两个长方体是不是碰在一起或者相距不超过 tol（分离轴：两个长方体各三条轴，加上两两叉乘的九条）。
        /// 定型时用来判断两个零件是不是粘成了一体（Bake）。
        /// </summary>
        public bool Touches(Solid o, float tol)
        {
            Vec3 d = o.Centre - Centre;
            var a = new[] { AxisX, AxisY, AxisZ }; var b = new[] { o.AxisX, o.AxisY, o.AxisZ };
            var ha = new[] { Half.X, Half.Y, Half.Z }; var hb = new[] { o.Half.X, o.Half.Y, o.Half.Z };
            for (int i = 0; i < 3; i++) if (Apart(a[i], d, a, ha, b, hb, tol)) return false;
            for (int i = 0; i < 3; i++) if (Apart(b[i], d, a, ha, b, hb, tol)) return false;
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                {
                    var c = new Vec3(a[i].Y * b[j].Z - a[i].Z * b[j].Y, a[i].Z * b[j].X - a[i].X * b[j].Z, a[i].X * b[j].Y - a[i].Y * b[j].X);
                    float len = c.Len;
                    if (len < 1e-5f) continue;   // 两条轴平行：这条叉乘轴不提供新的方向
                    if (Apart(c * (1f / len), d, a, ha, b, hb, tol)) return false;
                }
            return true;
        }

        static bool Apart(Vec3 axis, Vec3 d, Vec3[] a, float[] ha, Vec3[] b, float[] hb, float tol)
        {
            float ra = 0f, rb = 0f;
            for (int k = 0; k < 3; k++) { ra += ha[k] * Math.Abs(Vec3.Dot(a[k], axis)); rb += hb[k] * Math.Abs(Vec3.Dot(b[k], axis)); }
            return Math.Abs(Vec3.Dot(d, axis)) > ra + rb + tol;
        }

        /// <summary>一点到长方体的距离的平方（点在里面是 0）。</summary>
        public float DistSq(Vec3 p)
        {
            Vec3 l = ToLocal(p);
            float dx = Math.Max(0f, Math.Abs(l.X) - Half.X), dy = Math.Max(0f, Math.Abs(l.Y) - Half.Y), dz = Math.Max(0f, Math.Abs(l.Z) - Half.Z);
            return dx * dx + dy * dy + dz * dz;
        }

        /// <summary>
        /// 线段 a-b 到长方体的最近距离的平方。点到凸体的距离沿着线段是一个凸函数，所以用三分法找最小值：固定 SegmentSteps 步，
        /// 各端算出来逐位相同。SegmentSteps 步之后参数的误差是线段长度的 (2/3)^SegmentSteps 倍（40 步约一千万分之一）。
        /// </summary>
        public float DistSqSegment(Vec3 a, Vec3 b)
        {
            float lo = 0f, hi = 1f;
            Vec3 ab = b - a;
            for (int k = 0; k < SegmentSteps; k++)
            {
                float m1 = lo + (hi - lo) / 3f, m2 = hi - (hi - lo) / 3f;
                if (DistSq(a + ab * m1) <= DistSq(a + ab * m2)) hi = m2; else lo = m1;
            }
            return DistSq(a + ab * ((lo + hi) * 0.5f));
        }
        public const int SegmentSteps = 40;

        /// <summary>
        /// 脚底在 feetY、身高 height、半径 r 的身体（竖直的胶囊：与现有的“圆柱加身高”同一个量级的近似）站在 (x, z) 时与这个长方体有没有重叠。
        /// </summary>
        public bool BlocksBody(float x, float z, float r, float feetY, float height)
        {
            if (x + r < Min.X || x - r > Max.X || z + r < Min.Z || z - r > Max.Z || feetY > Max.Y || feetY + height < Min.Y) return false;
            float lo = feetY + r, hi = feetY + height - r;
            if (hi < lo) { lo = hi = feetY + height * 0.5f; }   // 身高不到直径：退化成一个球
            return DistSqSegment(new Vec3(x, lo, z), new Vec3(x, hi, z)) < r * r;
        }

        /// <summary>
        /// 被这个长方体挡住的身体该朝哪个水平方向让开（墙面朝外的方向）：身体到长方体的距离朝哪边增大得最快。
        /// 用来把“顶着墙走”分解成“沿着墙面走”。身体的中线已经在长方体里面（距离处处是 0）时给不出方向，返回 false。
        /// </summary>
        public bool PushOut(float x, float z, float r, float feetY, float height, out Vec2 n)
        {
            const float e = 0.05f;   // 量方向用的步长（米），几何上的量
            float lo = feetY + r, hi = feetY + height - r;
            if (hi < lo) { lo = hi = feetY + height * 0.5f; }
            float gx = DistSqSegment(new Vec3(x + e, lo, z), new Vec3(x + e, hi, z)) - DistSqSegment(new Vec3(x - e, lo, z), new Vec3(x - e, hi, z));
            float gz = DistSqSegment(new Vec3(x, lo, z + e), new Vec3(x, hi, z + e)) - DistSqSegment(new Vec3(x, lo, z - e), new Vec3(x, hi, z - e));
            float len = (float)Math.Sqrt(gx * gx + gz * gz);
            n = len > 1e-6f ? new Vec2(gx / len, gz / len) : new Vec2(0f, 0f);
            return len > 1e-6f;
        }

        /// <summary>从 (x, fromY, z) 竖直往下看，这个长方体的表面在多高；正下方没有它（或者 fromY 在它里面、下面）时返回 false。</summary>
        public bool TopBelow(float x, float z, float fromY, out float y) { Vec3 n; return TopBelow(x, z, fromY, out y, out n); }

        /// <summary>同上，并给出那一处表面朝外的方向（单位长）。</summary>
        public bool TopBelow(float x, float z, float fromY, out float y, out Vec3 normal)
        {
            normal = new Vec3(0f, 1f, 0f);
            if (!TopOnly(x, z, fromY, out y)) return false;
            // 落点在哪一个面上：竖直往下的射线最后穿进的那一对面（进入得最晚的那条轴）。
            // 不能用“落点离哪个面最近”来判断：落点正好在棱上（两块并排的接缝）时会认成侧面
            Vec3 o = ToLocal(new Vec3(x, fromY, z)), d = DirToLocal(new Vec3(0f, -1f, 0f));
            float ex = Entry(o.X, d.X, Half.X), ey = Entry(o.Y, d.Y, Half.Y), ez = Entry(o.Z, d.Z, Half.Z);
            if (ey >= ex && ey >= ez) normal = AxisY * (d.Y > 0f ? -1f : 1f);
            else if (ex >= ez) normal = AxisX * (d.X > 0f ? -1f : 1f);
            else normal = AxisZ * (d.Z > 0f ? -1f : 1f);
            return true;
        }

        /// <summary>射线在这条轴上进入那一对面的位置；与这对面平行时是负无穷（这条轴不决定进入点）。</summary>
        static float Entry(float o, float d, float h) { return d == 0f ? float.NegativeInfinity : Math.Min((-h - o) / d, (h - o) / d); }

        bool TopOnly(float x, float z, float fromY, out float y)
        {
            y = 0f;
            if (x < Min.X || x > Max.X || z < Min.Z || z > Max.Z || fromY < Min.Y) return false;
            float t;
            if (!Ray(new Vec3(x, fromY, z), new Vec3(0f, -1f, 0f), fromY - Min.Y, out t) || t <= 0f) return false;
            y = fromY - t;
            return true;
        }
    }

    public enum Footing { None, Stand, Slide }

    /// <summary>
    /// 一组长方体（一栋定型后的建筑、一张内部关卡的静止部分）。
    /// 粗筛：水平面上按 GridCell 米一格分格，每格记下外包范围盖到它的长方体；问一个点、一个身体时只看它所在的那几格。射线逐个过外包范围。
    /// </summary>
    public sealed class SolidSet
    {
        public readonly Solid[] Items;
        public const float GridCell = 4f;   // 粗筛的格子边长（米）：只影响快慢，不影响结果
        readonly float gridX, gridZ; readonly int gridW, gridH;
        readonly int[][] cells;
        static readonly int[] none = new int[0];

        public SolidSet(Solid[] items)
        {
            Items = items ?? throw new ArgumentNullException("items");
            if (items.Length == 0) { cells = new int[0][]; return; }
            float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
            for (int i = 0; i < items.Length; i++)
            {
                minX = Math.Min(minX, items[i].Min.X); minZ = Math.Min(minZ, items[i].Min.Z);
                maxX = Math.Max(maxX, items[i].Max.X); maxZ = Math.Max(maxZ, items[i].Max.Z);
            }
            gridX = minX; gridZ = minZ;
            gridW = (int)Math.Floor((maxX - minX) / GridCell) + 1; gridH = (int)Math.Floor((maxZ - minZ) / GridCell) + 1;
            var lists = new System.Collections.Generic.List<int>[gridW * gridH];
            for (int i = 0; i < items.Length; i++)
            {
                int x0 = CellX(items[i].Min.X), x1 = CellX(items[i].Max.X), z0 = CellZ(items[i].Min.Z), z1 = CellZ(items[i].Max.Z);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (lists[z * gridW + x] == null) lists[z * gridW + x] = new System.Collections.Generic.List<int>();
                        lists[z * gridW + x].Add(i);
                    }
            }
            cells = new int[lists.Length][];
            for (int c = 0; c < lists.Length; c++) cells[c] = lists[c] == null ? none : lists[c].ToArray();
        }

        int CellX(float x) { return Math.Min(gridW - 1, Math.Max(0, (int)Math.Floor((x - gridX) / GridCell))); }
        int CellZ(float z) { return Math.Min(gridH - 1, Math.Max(0, (int)Math.Floor((z - gridZ) / GridCell))); }

        /// <summary>水平面上的点 (x, z) 所在的那一格里的长方体（下标）；在所有长方体的范围之外时是空的。</summary>
        int[] At(float x, float z)
        {
            if (cells.Length == 0 || x < gridX || z < gridZ || x > gridX + gridW * GridCell || z > gridZ + gridH * GridCell) return none;
            return cells[CellZ(z) * gridW + CellX(x)];
        }

        /// <summary>这一点在不在某个长方体里面。</summary>
        public bool Contains(Vec3 p)
        {
            int[] near = At(p.X, p.Z);
            for (int k = 0; k < near.Length; k++)
            {
                var s = Items[near[k]];
                if (p.X < s.Min.X || p.X > s.Max.X || p.Y < s.Min.Y || p.Y > s.Max.Y || p.Z < s.Min.Z || p.Z > s.Max.Z) continue;
                if (s.DistSq(p) == 0f) return true;
            }
            return false;
        }

        /// <summary>射线最先碰到哪一个；都没碰到返回 -1。</summary>
        public int Ray(Vec3 from, Vec3 dir, float maxT, out float t)
        {
            int hit = -1; t = maxT;
            Vec3 end = from + dir * maxT;
            float lx = Math.Min(from.X, end.X), hx = Math.Max(from.X, end.X), ly = Math.Min(from.Y, end.Y), hy = Math.Max(from.Y, end.Y), lz = Math.Min(from.Z, end.Z), hz = Math.Max(from.Z, end.Z);
            for (int i = 0; i < Items.Length; i++)
            {
                if (hx < Items[i].Min.X || lx > Items[i].Max.X || hy < Items[i].Min.Y || ly > Items[i].Max.Y || hz < Items[i].Min.Z || lz > Items[i].Max.Z) continue;
                float ti;
                if (Items[i].Ray(from, dir, t, out ti) && (hit < 0 || ti < t)) { t = ti; hit = i; }
            }
            return hit;
        }

        public bool BlocksBody(float x, float z, float r, float feetY, float height)
        {
            if (cells.Length == 0 || x + r < gridX || z + r < gridZ || x - r > gridX + gridW * GridCell || z - r > gridZ + gridH * GridCell) return false;
            int x0 = CellX(x - r), x1 = CellX(x + r), z0 = CellZ(z - r), z1 = CellZ(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int[] near = cells[cz * gridW + cx];
                    for (int k = 0; k < near.Length; k++) if (Items[near[k]].BlocksBody(x, z, r, feetY, height)) return true;
                }
            return false;
        }

        /// <summary>挡住这个身体的第一块长方体的墙面朝外的水平方向；没有被挡住（或者给不出方向）返回 false。</summary>
        public bool PushOut(float x, float z, float r, float feetY, float height, out Vec2 n)
        {
            n = new Vec2(0f, 0f);
            if (cells.Length == 0 || x + r < gridX || z + r < gridZ || x - r > gridX + gridW * GridCell || z - r > gridZ + gridH * GridCell) return false;
            int x0 = CellX(x - r), x1 = CellX(x + r), z0 = CellZ(z - r), z1 = CellZ(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int[] near = cells[cz * gridW + cx];
                    for (int k = 0; k < near.Length; k++)
                        if (Items[near[k]].BlocksBody(x, z, r, feetY, height)) return Items[near[k]].PushOut(x, z, r, feetY, height, out n);
                }
            return false;
        }

        /// <summary>从 fromY 往下，最高的一个表面；没有返回 false。</summary>
        public bool GroundBelow(float x, float z, float fromY, out float y) { Vec3 n; return GroundBelow(x, z, fromY, out y, out n); }

        public bool GroundBelow(float x, float z, float fromY, out float y, out Vec3 normal)
        {
            bool any = false; y = 0f; normal = new Vec3(0f, 1f, 0f);
            int[] near = At(x, z);
            for (int k = 0; k < near.Length; k++)
            {
                float yi; Vec3 ni;
                if (Items[near[k]].TopBelow(x, z, fromY, out yi, out ni) && (!any || yi > y)) { y = yi; normal = ni; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 半径 r 的身体从 fromY 往下落到 (x, z)，脚下是什么（ARC-R17、R21、R22，用户 2026-12-11 22:30、22:39）：
        /// “站得住就站，站不住就滑落”“多少宽度能容纳一个单位就能站”“落到不能站的顶面上就从一边滑落”。
        ///   None：脚下不是方块体（正下方没有，或者方块体的表面不比场地的地面高）。
        ///   Stand：站得住——脚下那一处的坡度不超过 maxSlope（升高 ÷ 水平距离），并且身体一圈（FootRim 个点）底下都有高度相近的表面托着。
        ///   Slide：站不住——slide 是滑下去的水平方向：太陡时顺着坡往下；托不住时朝没有东西托着的那一边；
        ///          身体的正中已经悬空、只有边上还搭着一块时，朝离开那一块的方向。
        /// y 是托着身体的那个表面的高度。floor 是场地本身的地面高度（可以为 null：没有地面）；几块方块体拼成的顶面、方块体与地面相接的地方都当作一片来看。
        /// </summary>
        public Footing FootingBelow(float x, float z, float r, float fromY, float maxSlope, Func<float, float, float> floor, out float y, out Vec2 slide)
        {
            slide = new Vec2(0f, 0f);
            Vec3 n;
            float allow = r * maxSlope + FootTolerance;
            float baseY = floor != null ? floor(x, z) : float.NegativeInfinity;
            bool onSolid = GroundBelow(x, z, fromY, out y, out n) && y > baseY;
            float sx = 0f, sz = 0f, ox = 0f, oz = 0f, rimTop = float.NegativeInfinity; int open = 0, held = 0;
            for (int k = 0; k < FootRim; k++)
            {
                double ang = k * 2.0 * Math.PI / FootRim;
                float cx = (float)Math.Cos(ang), cz = (float)Math.Sin(ang), px = x + cx * r, pz = z + cz * r, yk;
                bool solidK = GroundBelow(px, pz, fromY, out yk);
                float floorK = floor != null ? floor(px, pz) : float.NegativeInfinity;
                if (onSolid)
                {
                    // 这一点底下最高的表面（方块体或地面）比脚下低出一截：这一边悬空
                    float under = solidK ? Math.Max(yk, floorK) : floorK;
                    if (under < y - allow) { ox += cx; oz += cz; open++; }
                }
                else if (solidK && yk > Math.Max(baseY, floorK) + allow)
                {
                    // 正中悬空，这一点还搭在一块高出地面的方块体上
                    sx += cx; sz += cz; held++; if (yk > rimTop) rimTop = yk;
                }
            }
            if (!onSolid)
            {
                if (held == 0) { y = baseY; return Footing.None; }
                y = rimTop;
                float hl = (float)Math.Sqrt(sx * sx + sz * sz);
                slide = hl > 0.01f ? new Vec2(-sx / hl, -sz / hl) : new Vec2(1f, 0f);
                return Footing.Slide;
            }
            float flat = (float)Math.Sqrt(n.X * n.X + n.Z * n.Z);
            if (n.Y <= 0f || flat > maxSlope * n.Y)
            {
                // 太陡（或者落在侧面上）：顺着表面朝外的水平方向滑下去
                slide = flat > 0f ? new Vec2(n.X / flat, n.Z / flat) : new Vec2(1f, 0f);
                return Footing.Slide;
            }
            if (open == 0) return Footing.Stand;
            float len = (float)Math.Sqrt(ox * ox + oz * oz);
            if (len > 0.01f) { slide = new Vec2(ox / len, oz / len); return Footing.Slide; }
            // 两边对称地悬空（正站在比身体窄的一道墙顶的中线上）：朝外的方向互相抵消，取一圈里第一个悬空的方向
            for (int k = 0; k < FootRim; k++)
            {
                double ang = k * 2.0 * Math.PI / FootRim;
                float cx = (float)Math.Cos(ang), cz = (float)Math.Sin(ang), yk;
                float under = GroundBelow(x + cx * r, z + cz * r, fromY, out yk) ? yk : float.NegativeInfinity;
                if (floor != null) under = Math.Max(under, floor(x + cx * r, z + cz * r));
                if (under < y - allow) { slide = new Vec2(cx, cz); break; }
            }
            return Footing.Slide;
        }

        /// <summary>身体一圈取几个点查脚下有没有东西托着；比脚下低不超过“r × maxSlope + FootTolerance”算同一片表面。几何上的量，不是玩法数值。</summary>
        public const int FootRim = 8;
        public const float FootTolerance = 0.05f;

        /// <summary>
        /// 身体脚下最高的方块体表面：正中的那一处，加上一圈 FootRim 个点里站得住的表面（坡度不超过 maxSlope）中最高的——
        /// 半个身子搭在台子上也是被它托着，与格子掩体“圆盖住的格子里最高的”同一个意思。一圈里太陡的面不托人：否则人会被陡板的边架在半空。
        /// </summary>
        public bool GroundUnderBody(float x, float z, float r, float fromY, float maxSlope, out float y)
        {
            bool any = GroundBelow(x, z, fromY, out y);
            for (int k = 0; k < FootRim; k++)
            {
                double ang = k * 2.0 * Math.PI / FootRim;
                float yk; Vec3 n;
                if (!GroundBelow(x + (float)Math.Cos(ang) * r, z + (float)Math.Sin(ang) * r, fromY, out yk, out n)) continue;
                if (n.Y <= 0f || (float)Math.Sqrt(n.X * n.X + n.Z * n.Z) > maxSlope * n.Y) continue;
                if (!any || yk > y) { y = yk; any = true; }
            }
            return any;
        }
    }

    /// <summary>一组方块体整体所在的位置与朝向（只绕竖直轴转：载具、移动平台都不会侧翻，ARC-R34）。</summary>
    public struct SolidPose
    {
        public Vec3 Pos; public float YawDeg;
        public SolidPose(Vec3 pos, float yawDeg) { Pos = pos; YawDeg = yawDeg; }
    }

    /// <summary>
    /// 会动的一组方块体（ARC-R27、R34：载具是会动的建筑单位；内部关卡的移动平台与它共用）。
    /// 方块体存的是这一组自己的坐标（Local）；整组带着一个位置与朝向。查询时把问题换到这一组自己的坐标里去问 Local，再把答案换回来——
    /// 因为只绕竖直轴转，竖直的身体换过去还是竖直的，所以与静止的方块体是同一套判断，没有第二份。
    /// </summary>
    public sealed class SolidGroup
    {
        public readonly SolidSet Local;
        public SolidPose Pose;
        public SolidGroup(SolidSet local, SolidPose pose) { Local = local ?? throw new ArgumentNullException("local"); Pose = pose; }

        void Turn(out float c, out float s) { double a = Pose.YawDeg * Math.PI / 180.0; c = (float)Math.Cos(a); s = (float)Math.Sin(a); }

        /// <summary>世界里的一点换到这一组自己的坐标。朝向的约定与 Solid.Turned 的 yaw 相同。</summary>
        public Vec3 ToLocal(Vec3 p)
        {
            float c, s; Turn(out c, out s);
            float dx = p.X - Pose.Pos.X, dz = p.Z - Pose.Pos.Z;
            return new Vec3(c * dx - s * dz, p.Y - Pose.Pos.Y, s * dx + c * dz);
        }

        public Vec3 ToWorld(Vec3 l)
        {
            float c, s; Turn(out c, out s);
            return new Vec3(Pose.Pos.X + c * l.X + s * l.Z, Pose.Pos.Y + l.Y, Pose.Pos.Z - s * l.X + c * l.Z);
        }

        Vec3 DirToLocal(Vec3 d) { float c, s; Turn(out c, out s); return new Vec3(c * d.X - s * d.Z, d.Y, s * d.X + c * d.Z); }
        Vec2 DirToWorld(Vec2 d) { float c, s; Turn(out c, out s); return new Vec2(c * d.X + s * d.Z, -s * d.X + c * d.Z); }

        public bool BlocksBody(float x, float z, float r, float feetY, float height)
        {
            Vec3 l = ToLocal(new Vec3(x, feetY, z));
            return Local.BlocksBody(l.X, l.Z, r, l.Y, height);
        }

        public bool GroundBelow(float x, float z, float fromY, out float y)
        {
            Vec3 l = ToLocal(new Vec3(x, fromY, z));
            if (!Local.GroundBelow(l.X, l.Z, l.Y, out y)) return false;
            y += Pose.Pos.Y;
            return true;
        }

        public int Ray(Vec3 from, Vec3 dir, float maxT, out float t) { return Local.Ray(ToLocal(from), DirToLocal(dir), maxT, out t); }

        public bool Contains(Vec3 p) { return Local.Contains(ToLocal(p)); }

        /// <summary>同 SolidSet.FootingBelow；这一组底下没有“场地的地面”，所以只看这一组自己的表面。</summary>
        public Footing FootingBelow(float x, float z, float r, float fromY, float maxSlope, out float y, out Vec2 slide)
        {
            Vec3 l = ToLocal(new Vec3(x, fromY, z));
            var f = Local.FootingBelow(l.X, l.Z, r, l.Y, maxSlope, null, out y, out slide);
            y += Pose.Pos.Y;
            slide = DirToWorld(slide);
            return f;
        }

        /// <summary>
        /// 这一组从 before 动到现在的位置与朝向时，原来在世界里 p 这一点、跟着它一起动的东西（站在它上面的人）现在在哪。
        /// </summary>
        public Vec3 Carried(Vec3 p, SolidPose before)
        {
            var now = Pose; Pose = before;
            Vec3 l = ToLocal(p);
            Pose = now;
            return ToWorld(l);
        }
    }

    /// <summary>
    /// 一组方块体怎么动（内部关卡的移动平台、升降机，IWA-06）：在 A、B 两点之间来回，走一个来回用 PeriodTicks 个 tick；同时每个 tick 转 YawDegPerTick 度。
    /// 位置只由 tick 决定，所以服务器与客户端的预测各自算出来的是同一个位置。载具不用它：载具的位置来自它自己的移动（以后接）。
    /// </summary>
    public struct SolidTrack
    {
        public Vec3 A, B; public int PeriodTicks; public float YawDeg, YawDegPerTick;

        public SolidPose At(int tick)
        {
            if (PeriodTicks <= 0) return new SolidPose(A, YawDeg + YawDegPerTick * tick);
            return new SolidPose(A + (B - A) * U(tick), YawDeg + YawDegPerTick * tick);
        }

        /// <summary>tick 这一刻走到了 A 到 B 的几分之几（0 到 1，来回）。不走的（周期为 0）是 0。球面上的会动的方块体按它沿弧走（ARC-R166）。</summary>
        public float U(int tick)
        {
            if (PeriodTicks <= 0) return 0f;
            int phase = ((tick % PeriodTicks) + PeriodTicks) % PeriodTicks;
            float u = phase * 2f / PeriodTicks;
            if (u > 1f) u = 2f - u;
            return u;
        }
    }

    /// <summary>场地上一组会动的方块体：它的形状、怎么动、上一个 tick 在哪（带着上面的人走要用）。</summary>
    public sealed class SolidMover
    {
        public SolidGroup Group; public SolidTrack Track; public SolidPose Prev;
        public bool Water;   // 画成水（规则上没有区别）
    }
}
