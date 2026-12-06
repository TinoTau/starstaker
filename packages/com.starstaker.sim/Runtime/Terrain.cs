// 地形：1 米格子的占用网格。墙块是标准格子（P0-PLAN：只做标准碰撞体墙块）。
// 视线（GDD-01-R013.1 遮挡）与碰撞都查这张网格；格子可被清除，为分区摧毁留位置。
using System;

namespace StarStaker.Sim
{
    public sealed class Terrain
    {
        public readonly int N;
        public readonly float Size;
        readonly byte[] solid;
        public int Version; // 地形变化时递增，寻路场据此失效（TDD-05 A12）

        public Terrain(float size)
        {
            Size = size;
            N = (int)Math.Ceiling(size);
            solid = new byte[N * N];
        }

        public bool Solid(int cx, int cz)
        {
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return true;
            return solid[cz * N + cx] != 0;
        }

        public bool SolidAt(float x, float z) { return Solid((int)Math.Floor(x), (int)Math.Floor(z)); }

        public void Set(int cx, int cz, bool s)
        {
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return;
            solid[cz * N + cx] = (byte)(s ? 1 : 0);
            Version++;
        }

        /// <summary>圆是否与墙重叠（近似为外接正方形）。半径可大于半格，因此按格子范围检查而不是只查四角。</summary>
        public bool CircleBlocked(float x, float z, float r)
        {
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    if (Solid(cx, cz)) return true;
            return false;
        }

        /// <summary>两点之间是否无遮挡（网格 DDA）。</summary>
        public bool Los(Vec2 a, Vec2 b)
        {
            int x = (int)Math.Floor(a.X), z = (int)Math.Floor(a.Z);
            int x1 = (int)Math.Floor(b.X), z1 = (int)Math.Floor(b.Z);
            float dx = b.X - a.X, dz = b.Z - a.Z;
            int sx = dx > 0 ? 1 : -1, sz = dz > 0 ? 1 : -1;
            float tdx = dx != 0 ? Math.Abs(1f / dx) : float.MaxValue;
            float tdz = dz != 0 ? Math.Abs(1f / dz) : float.MaxValue;
            float tmx = dx != 0 ? ((dx > 0 ? x + 1 - a.X : a.X - x) * tdx) : float.MaxValue;
            float tmz = dz != 0 ? ((dz > 0 ? z + 1 - a.Z : a.Z - z) * tdz) : float.MaxValue;
            int guard = 2 * N + 4;
            while (guard-- > 0)
            {
                if (x == x1 && z == z1) return true;
                if (tmx < tmz) { tmx += tdx; x += sx; } else { tmz += tdz; z += sz; }
                if (Solid(x, z)) return false;
            }
            return true;
        }

        /// <summary>随机生成墙段。出生点和 keepClear 周围留空。</summary>
        public static Terrain Generate(float size, float density, Rng rng, Vec2[] keepClear, float clearRadius)
        {
            var t = new Terrain(size);
            int n = t.N;
            for (int z = 2; z < n - 2; z++)
            for (int x = 2; x < n - 2; x++)
            {
                if (rng.Next01() >= density) continue;
                bool horiz = (rng.NextU() & 1) == 0;
                int len = rng.Range(4, 13);
                for (int k = 0; k < len; k++)
                {
                    int cx = horiz ? x + k : x, cz = horiz ? z : z + k;
                    if (cx >= n - 2 || cz >= n - 2) break;
                    bool clear = false;
                    if (keepClear != null)
                        for (int i = 0; i < keepClear.Length; i++)
                            if (Vec2.DistSq(new Vec2(cx + 0.5f, cz + 0.5f), keepClear[i]) < clearRadius * clearRadius) { clear = true; break; }
                    if (!clear) t.solid[cz * n + cx] = 1;
                }
            }
            t.Version = 1;
            return t;
        }

        /// <summary>格子是否在八边形场地之外。</summary>
        public bool OutsideOctagon(int cx, int cz)
        {
            float c = N * 0.5f;
            float dx = Math.Abs(cx + 0.5f - c), dz = Math.Abs(cz + 0.5f - c);
            float a = c - 0.5f;
            return dx > a || dz > a || dx + dz > a * 1.41421354f;
        }

        /// <summary>
        /// 按模板重建八角笼地形（MAP-01–03，TDD-05 A12）。模板中心对称；zones 内不放掩体。
        /// 就地改写，Version 递增，寻路场随之失效。
        /// </summary>
        public void LoadArenaTemplate(string template, bool octagon, System.Collections.Generic.List<ZoneVolume> zones)
        {
            Array.Clear(solid, 0, solid.Length);
            int n = N;
            int c = n / 2;
            switch (template)
            {
                case "staggered": // 交错掩体
                    for (int row = -2; row <= 2; row++)
                    {
                        int z = c + row * 6;
                        int off = (row & 1) == 0 ? 0 : 5;
                        for (int k = -2; k <= 2; k++)
                        {
                            int x = c + k * 10 + off - 2;
                            for (int w = 0; w < 4; w++) Put(x + w, z);
                        }
                    }
                    break;
                case "pillars": // 立柱阵列
                    for (int gz = -3; gz <= 3; gz++)
                    for (int gx = -3; gx <= 3; gx++)
                    {
                        if (gx == 0 && gz == 0) continue;
                        int x = c + gx * 5, z = c + gz * 5;
                        Put(x, z); Put(x - 1, z); Put(x, z - 1); Put(x - 1, z - 1);
                    }
                    break;
                case "ring": // 环形壁垒：四个缺口
                    for (int a = 0; a < 360; a += 2)
                    {
                        int m = a % 90;
                        if (m > 36 && m < 54) continue;
                        double rad = a * Math.PI / 180.0;
                        Put((int)Math.Floor(c + Math.Cos(rad) * 9.0), (int)Math.Floor(c + Math.Sin(rad) * 9.0));
                    }
                    for (int k = -1; k <= 0; k++) { Put(c + k, c - 1); Put(c + k, c); }
                    break;
                case "open":
                    break;
                default:
                    throw new ArgumentException("unknown terrain template: " + template);
            }
            // 中心对称：把每个格子镜像一遍
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    if (solid[z * n + x] != 0) { int mx = n - 1 - x, mz = n - 1 - z; solid[mz * n + mx] = 1; }
            // 安全区及其出口不放掩体
            if (zones != null)
                for (int i = 0; i < zones.Count; i++)
                {
                    var zv = zones[i];
                    for (int z = (int)zv.Min.Z - 2; z <= (int)zv.Max.Z + 2; z++)
                        for (int x = (int)zv.Min.X - 3; x <= (int)zv.Max.X + 3; x++)
                            if ((uint)x < (uint)n && (uint)z < (uint)n) solid[z * n + x] = 0;
                }
            if (octagon)
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                        if (OutsideOctagon(x, z)) solid[z * n + x] = 1;
            Version++;
        }

        void Put(int x, int z) { if ((uint)x < (uint)N && (uint)z < (uint)N) solid[z * N + x] = 1; }

        /// <summary>占用网格按位打包，用于发给客户端。</summary>
        public byte[] PackBits()
        {
            var b = new byte[(N * N + 7) / 8];
            for (int i = 0; i < N * N; i++) if (solid[i] != 0) b[i >> 3] |= (byte)(1 << (i & 7));
            return b;
        }

        public void LoadBits(byte[] b, int offset)
        {
            for (int i = 0; i < N * N; i++) solid[i] = (byte)((b[offset + (i >> 3)] >> (i & 7)) & 1);
            Version++;
        }
    }

    /// <summary>到某个目标格子的距离场（广度优先）。机器人在看不见目标时沿它前进。</summary>
    public sealed class DistanceField
    {
        public readonly int N;
        public readonly ushort[] Dist;
        public int TargetCell = -1;
        public int TerrainVersion = -1;
        public int LastUsedTick;
        readonly int[] queue;
        const ushort Unreached = ushort.MaxValue;

        public DistanceField(int n) { N = n; Dist = new ushort[n * n]; queue = new int[n * n]; }

        public void Build(Terrain t, int cx, int cz)
        {
            for (int i = 0; i < Dist.Length; i++) Dist[i] = Unreached;
            TargetCell = cz * N + cx;
            TerrainVersion = t.Version;
            if (t.Solid(cx, cz)) return;
            int head = 0, tail = 0;
            Dist[TargetCell] = 0;
            queue[tail++] = TargetCell;
            while (head < tail)
            {
                int c = queue[head++];
                int x = c % N, z = c / N;
                ushort d = (ushort)(Dist[c] + 1);
                if (x > 0 && Dist[c - 1] == Unreached && !t.Solid(x - 1, z)) { Dist[c - 1] = d; queue[tail++] = c - 1; }
                if (x < N - 1 && Dist[c + 1] == Unreached && !t.Solid(x + 1, z)) { Dist[c + 1] = d; queue[tail++] = c + 1; }
                if (z > 0 && Dist[c - N] == Unreached && !t.Solid(x, z - 1)) { Dist[c - N] = d; queue[tail++] = c - N; }
                if (z < N - 1 && Dist[c + N] == Unreached && !t.Solid(x, z + 1)) { Dist[c + N] = d; queue[tail++] = c + N; }
            }
        }

        /// <summary>从 pos 朝目标走的方向；到达或不可达时返回零向量。</summary>
        public Vec2 Direction(Vec2 pos)
        {
            int x = (int)Math.Floor(pos.X), z = (int)Math.Floor(pos.Z);
            if ((uint)x >= (uint)N || (uint)z >= (uint)N) return new Vec2(0, 0);
            int c = z * N + x;
            ushort best = Dist[c];
            if (best == 0 || best == Unreached) return new Vec2(0, 0);
            int bx = 0, bz = 0;
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dz == 0) continue;
                int nx = x + dx, nz = z + dz;
                if ((uint)nx >= (uint)N || (uint)nz >= (uint)N) continue;
                ushort d = Dist[nz * N + nx];
                if (d >= best) continue;
                // 斜向移动要求两条直边都可走，避免切墙角
                if (dx != 0 && dz != 0 && (Dist[z * N + nx] == Unreached || Dist[nz * N + x] == Unreached)) continue;
                best = d; bx = dx; bz = dz;
            }
            if (bx == 0 && bz == 0) return new Vec2(0, 0);
            // 朝下一格的中心走，避免贴墙卡住
            var target = new Vec2(x + bx + 0.5f, z + bz + 0.5f);
            return (target - pos).Normalized;
        }
    }
}
