// 一座堡垒里的“哪几栋”（还在的、是外墙的、正在修的……）。
// 原来是一个 32 位整数、一位一栋，所以一座堡垒最多 30 栋；TPL-R25“建筑数量没有上限，放得越多越难防御，让玩家自己考虑”，
// TPL-R26 选了“留一个玩家实际碰不到的技术顶”：这里装得下 256 栋，上限定在 Terrain.MaxFortBuildings（250）。
using System;

namespace StarStaker.Sim
{
    public struct BuildingSet : IEquatable<BuildingSet>
    {
        public const int Capacity = 256, Words = 8;
        ulong a, b, c, d;

        public static readonly BuildingSet None = new BuildingSet();
        /// <summary>前 n 栋都在。</summary>
        public static BuildingSet First(int n)
        {
            if ((uint)n > Capacity) throw new ArgumentOutOfRangeException("n", "a set of buildings holds " + Capacity + "; asked for the first " + n);
            var s = new BuildingSet();
            s.a = Low(n); s.b = Low(n - 64); s.c = Low(n - 128); s.d = Low(n - 192);
            return s;
        }
        static ulong Low(int n) { return n <= 0 ? 0ul : n >= 64 ? ulong.MaxValue : (1ul << n) - 1ul; }

        public bool Has(int k)
        {
            if ((uint)k >= Capacity) return false;
            ulong bit = 1ul << (k & 63);
            switch (k >> 6) { case 0: return (a & bit) != 0; case 1: return (b & bit) != 0; case 2: return (c & bit) != 0; default: return (d & bit) != 0; }
        }
        public BuildingSet With(int k) { return Set(k, true); }
        public BuildingSet Without(int k) { return Set(k, false); }
        BuildingSet Set(int k, bool on)
        {
            if ((uint)k >= Capacity) throw new ArgumentOutOfRangeException("k", "building " + k + " is outside a set of " + Capacity);
            var s = this; ulong bit = 1ul << (k & 63);
            switch (k >> 6)
            {
                case 0: s.a = on ? s.a | bit : s.a & ~bit; break;
                case 1: s.b = on ? s.b | bit : s.b & ~bit; break;
                case 2: s.c = on ? s.c | bit : s.c & ~bit; break;
                default: s.d = on ? s.d | bit : s.d & ~bit; break;
            }
            return s;
        }
        public bool IsEmpty { get { return (a | b | c | d) == 0; } }

        public static BuildingSet operator &(BuildingSet x, BuildingSet y) { x.a &= y.a; x.b &= y.b; x.c &= y.c; x.d &= y.d; return x; }
        public static BuildingSet operator |(BuildingSet x, BuildingSet y) { x.a |= y.a; x.b |= y.b; x.c |= y.c; x.d |= y.d; return x; }
        public static bool operator ==(BuildingSet x, BuildingSet y) { return x.a == y.a && x.b == y.b && x.c == y.c && x.d == y.d; }
        public static bool operator !=(BuildingSet x, BuildingSet y) { return !(x == y); }
        public bool Equals(BuildingSet o) { return this == o; }
        public override bool Equals(object o) { return o is BuildingSet && this == (BuildingSet)o; }
        public override int GetHashCode() { return (a ^ (b * 31) ^ (c * 961) ^ (d * 29791)).GetHashCode(); }
        public override string ToString()
        {
            var t = new System.Text.StringBuilder("{");
            for (int k = 0; k < Capacity; k++) if (Has(k)) { if (t.Length > 1) t.Append(','); t.Append(k); }
            return t.Append('}').ToString();
        }

        /// <summary>第 i 个 32 位的字（联网时一字一字发，只发到最后一个不是 0 的）。</summary>
        public uint Word(int i)
        {
            ulong w = (i >> 1) == 0 ? a : (i >> 1) == 1 ? b : (i >> 1) == 2 ? c : d;
            return (uint)((i & 1) == 0 ? w : w >> 32);
        }
        public int UsedWords { get { for (int i = Words - 1; i >= 0; i--) if (Word(i) != 0) return i + 1; return 0; } }
        public BuildingSet WithWord(int i, uint v)
        {
            var s = this; ulong keep = (i & 1) == 0 ? 0xFFFFFFFF00000000ul : 0x00000000FFFFFFFFul, put = (i & 1) == 0 ? v : (ulong)v << 32;
            switch (i >> 1)
            {
                case 0: s.a = (s.a & keep) | put; break;
                case 1: s.b = (s.b & keep) | put; break;
                case 2: s.c = (s.c & keep) | put; break;
                default: s.d = (s.d & keep) | put; break;
            }
            return s;
        }

        /// <summary>并进状态校验值。前 32 栋以内时和原来“一个 32 位整数”的算法逐位相同（旧的回放、基线不变）。</summary>
        public ulong Fold(ulong h)
        {
            h = (h ^ Word(0)) * 1099511628211UL;
            for (int i = 1, n = UsedWords; i < n; i++) h = (h ^ Word(i)) * 1099511628211UL;
            return h;
        }
    }
}
