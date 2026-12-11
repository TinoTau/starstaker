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

    /// <summary>一组长方体（一栋定型后的建筑、一张内部关卡的静止部分）。查询逐个过外包范围；数量上来之后的分格粗筛是 A1 后面的事。</summary>
    public sealed class SolidSet
    {
        public readonly Solid[] Items;
        public SolidSet(Solid[] items) { Items = items ?? throw new ArgumentNullException("items"); }

        /// <summary>射线最先碰到哪一个；都没碰到返回 -1。</summary>
        public int Ray(Vec3 from, Vec3 dir, float maxT, out float t)
        {
            int hit = -1; t = maxT;
            for (int i = 0; i < Items.Length; i++)
            {
                float ti;
                if (Items[i].Ray(from, dir, t, out ti) && (hit < 0 || ti < t)) { t = ti; hit = i; }
            }
            return hit;
        }

        public bool BlocksBody(float x, float z, float r, float feetY, float height)
        {
            for (int i = 0; i < Items.Length; i++) if (Items[i].BlocksBody(x, z, r, feetY, height)) return true;
            return false;
        }

        /// <summary>从 fromY 往下，最高的一个表面；没有返回 false。</summary>
        public bool GroundBelow(float x, float z, float fromY, out float y) { Vec3 n; return GroundBelow(x, z, fromY, out y, out n); }

        public bool GroundBelow(float x, float z, float fromY, out float y, out Vec3 normal)
        {
            bool any = false; y = 0f; normal = new Vec3(0f, 1f, 0f);
            for (int i = 0; i < Items.Length; i++)
            {
                float yi; Vec3 ni;
                if (Items[i].TopBelow(x, z, fromY, out yi, out ni) && (!any || yi > y)) { y = yi; normal = ni; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 半径 r 的身体从 fromY 往下落到 (x, z)，脚下是什么（ARC-R17、R21、R22，用户 2026-12-11 22:30、22:39）：
        /// “站得住就站，站不住就滑落”“多少宽度能容纳一个单位就能站”“落到不能站的顶面上就从一边滑落”。
        ///   None：正下方没有方块体。
        ///   Stand：站得住——脚下那一处的坡度不超过 maxSlope（升高 ÷ 水平距离），并且身体一圈（FootRim 个点）底下都有高度相近的表面托着。
        ///   Slide：站不住——slide 是滑下去的水平方向：太陡时顺着坡往下；托不住时朝没有东西托着的那一边。
        /// y 是脚下表面的高度。几块方块体拼成的一片顶面当作一片来看（一圈的点由哪一块托着都算）。
        /// </summary>
        public Footing FootingBelow(float x, float z, float r, float fromY, float maxSlope, out float y, out Vec2 slide)
        {
            slide = new Vec2(0f, 0f);
            Vec3 n;
            if (!GroundBelow(x, z, fromY, out y, out n)) return Footing.None;
            float flat = (float)Math.Sqrt(n.X * n.X + n.Z * n.Z);
            if (n.Y <= 0f || flat > maxSlope * n.Y)
            {
                // 太陡（或者落在侧面、底面上）：顺着表面朝外的水平方向滑下去
                slide = flat > 0f ? new Vec2(n.X / flat, n.Z / flat) : new Vec2(1f, 0f);
                return Footing.Slide;
            }
            float allow = r * maxSlope + FootTolerance, ox = 0f, oz = 0f; int open = 0;
            for (int k = 0; k < FootRim; k++)
            {
                double ang = k * 2.0 * Math.PI / FootRim;
                float cx = (float)Math.Cos(ang), cz = (float)Math.Sin(ang), yk;
                if (GroundBelow(x + cx * r, z + cz * r, fromY, out yk) && Math.Abs(yk - y) <= allow) continue;
                ox += cx; oz += cz; open++;
            }
            if (open == 0) return Footing.Stand;
            float len = (float)Math.Sqrt(ox * ox + oz * oz);
            // 两边对称地悬空（比身体窄的一道墙顶）：朝外的方向互相抵消，取这块表面在水平面里最窄的那个方向
            slide = len > 0.01f ? new Vec2(ox / len, oz / len) : new Vec2(-n.Z, n.X).LenSq > 0.01f ? new Vec2(-n.Z, n.X).Normalized : NarrowSide(x, z, r, fromY, y, allow);
            return Footing.Slide;
        }

        /// <summary>身体一圈取几个点查脚下有没有东西托着；高度相差在“r × maxSlope + FootTolerance”以内算同一片表面。几何上的量，不是玩法数值。</summary>
        public const int FootRim = 8;
        public const float FootTolerance = 0.05f;

        Vec2 NarrowSide(float x, float z, float r, float fromY, float y, float allow)
        {
            for (int k = 0; k < FootRim; k++)
            {
                double ang = k * 2.0 * Math.PI / FootRim;
                float cx = (float)Math.Cos(ang), cz = (float)Math.Sin(ang), yk;
                if (!GroundBelow(x + cx * r, z + cz * r, fromY, out yk) || Math.Abs(yk - y) > allow) return new Vec2(cx, cz);
            }
            return new Vec2(1f, 0f);
        }
    }
}
