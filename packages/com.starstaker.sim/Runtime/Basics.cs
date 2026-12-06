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
}
