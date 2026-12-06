// P0a 核心：不依赖 UnityEngine 的基础类型。可用 dotnet test 独立验证。
using System;

namespace StarStaker.P0a.Core
{
    /// <summary>最小三维向量（避免依赖引擎或 System.Numerics）。</summary>
    public struct V3
    {
        public float x, y, z;
        public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.x + b.x, a.y + b.y, a.z + b.z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.x - b.x, a.y - b.y, a.z - b.z); }
        public static V3 operator *(V3 a, float s) { return new V3(a.x * s, a.y * s, a.z * s); }
        public float Length { get { return (float)Math.Sqrt(x * x + y * y + z * z); } }
        public float LengthXZ { get { return (float)Math.Sqrt(x * x + z * z); } }
        public static float DistSq(V3 a, V3 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y, dz = a.z - b.z;
            return dx * dx + dy * dy + dz * dz;
        }
        public V3 Normalized
        {
            get
            {
                float l = Length;
                return l > 1e-6f ? new V3(x / l, y / l, z / l) : new V3(0, 0, 0);
            }
        }
        public override string ToString() { return "(" + x + "," + y + "," + z + ")"; }
    }

    /// <summary>确定性随机数（xorshift32）。同一种子在所有平台结果一致。</summary>
    public sealed class Rng
    {
        uint s;
        public Rng(int seed) { s = (uint)seed * 2654435761u + 0x9E3779B9u; if (s == 0) s = 1; }
        public uint NextU()
        {
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }
        /// <summary>[0,1)</summary>
        public float Next01() { return (NextU() & 0xFFFFFF) / 16777216f; }
        public float Range(float a, float b) { return a + (b - a) * Next01(); }
        public int Range(int a, int bExclusive) { return a + (int)(NextU() % (uint)Math.Max(1, bExclusive - a)); }
    }
}
