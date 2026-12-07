// 权威模拟的基础类型。模拟在 XZ 平面上进行（P0b 只测地面战斗的开销；飞行高度留待 P0c）。
using System;

namespace StarStaker.Sim
{
    public struct Vec2
    {
        public float X, Z;
        public Vec2(float x, float z) { X = x; Z = z; }
        public static Vec2 operator +(Vec2 a, Vec2 b) { return new Vec2(a.X + b.X, a.Z + b.Z); }
        public static Vec2 operator -(Vec2 a, Vec2 b) { return new Vec2(a.X - b.X, a.Z - b.Z); }
        public static Vec2 operator *(Vec2 a, float s) { return new Vec2(a.X * s, a.Z * s); }
        public float LenSq { get { return X * X + Z * Z; } }
        public float Len { get { return (float)Math.Sqrt(X * X + Z * Z); } }
        public Vec2 Normalized
        {
            get { float l = Len; return l > 1e-6f ? new Vec2(X / l, Z / l) : new Vec2(0, 0); }
        }
        public static float DistSq(Vec2 a, Vec2 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return dx * dx + dz * dz; }
        public static float Dot(Vec2 a, Vec2 b) { return a.X * b.X + a.Z * b.Z; }
    }

    /// <summary>确定性随机数（xorshift32），与 P0a 相同的算法。</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed * 2654435761u + 0x9E3779B9u; if (s == 0) s = 1; }
        public uint NextU() { s ^= s << 13; s ^= s >> 17; s ^= s << 5; return s; }
        public float Next01() { return (NextU() & 0xFFFFFF) / 16777216f; }
        public float Range(float a, float b) { return a + (b - a) * Next01(); }
        public int Range(int a, int bExclusive) { return a + (int)(NextU() % (uint)Math.Max(1, bExclusive - a)); }
    }

    /// <summary>抛射弹的出手仰角：初速 v、重力 g，打到水平距离 d、高度差 dy 的点。够不着时返回 45 度。</summary>
    public static class Ballistics
    {
        public static float LowArc(float v, float g, float d, float dy) { return Arc(v, g, d, dy, false); }
        public static float HighArc(float v, float g, float d, float dy) { return Arc(v, g, d, dy, true); }
        static float Arc(float v, float g, float d, float dy, bool high)
        {
            if (d < 0.05f) d = 0.05f;
            float v2 = v * v, disc = v2 * v2 - g * (g * d * d + 2f * dy * v2);
            if (disc < 0f) return 0.7853982f;
            float r = (float)Math.Sqrt(disc);
            return (float)Math.Atan((high ? v2 + r : v2 - r) / (g * d));
        }
    }
}
