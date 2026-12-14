// 地形：往场地里加墙、八角笼与清场（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：AddWall、Generate、ScatterWalls、OutsideOctagon、LoadArenaTemplate、Put、PackBits、LoadBits
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>从 a 到 b 砌一道一格厚的墙（规则放进场地的掩体）。</summary>
        public void AddWall(Vec2 a, Vec2 b)
        {
            float len = (b - a).Len; int steps = (int)(len * 2f) + 1;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int cx = (int)Math.Floor(a.X + (b.X - a.X) * t), cz = (int)Math.Floor(a.Z + (b.Z - a.Z) * t);
                if (cx < 1 || cz < 1 || cx >= N - 1 || cz >= N - 1) continue;
                solid[cz * N + cx] = 1;
            }
            Version++;
        }

        /// <summary>随机生成墙段。出生点和 keepClear 周围留空。</summary>
        public static Terrain Generate(float size, float density, Rng rng, Vec2[] keepClear, float clearRadius)
        {
            var t = new Terrain(size);
            t.ScatterWalls(density, rng, keepClear, clearRadius);
            t.Version = 1;
            return t;
        }

        /// <summary>在这张地形上随机撒墙段（Generate 与小队的平地图共用）。出生点和 keepClear 周围留空。</summary>
        public void ScatterWalls(float density, Rng rng, Vec2[] keepClear, float clearRadius)
        {
            var t = this;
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
            Version++;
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
        public void LoadArenaTemplate(int room, string template, bool octagon, System.Collections.Generic.List<ZoneVolume> zones)
        {
            if (ShapeOf(room).Sphere) { LoadSphere(room, template, zones); return; }
            if (ShapeOf(room).Shell) { LoadShell(room, template, zones); return; }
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
                        if (OutsideOctagon(x, z)) solid[z * n + x] = 2;
            Version++;
        }

        void Put(int x, int z) { if ((uint)x < (uint)N && (uint)z < (uint)N) solid[z * N + x] = 1; }

        /// <summary>占用网格按位打包，用于发给客户端。</summary>
        public byte[] PackBits()
        {
            // 三张位图：“有东西”、“不可越过的边界”、“顶棚”
            int half = (N * N + 7) / 8;
            var b = new byte[half * 3];
            for (int i = 0; i < N * N; i++)
            {
                if (solid[i] != 0) b[i >> 3] |= (byte)(1 << (i & 7));
                if (solid[i] == 2) b[half + (i >> 3)] |= (byte)(1 << (i & 7));
                if (solid[i] == 3) b[2 * half + (i >> 3)] |= (byte)(1 << (i & 7));
            }
            return b;
        }

        /// <summary>PackBits 的逆运算。长度不是这张网格的三张位图时报错。</summary>
        public void LoadBits(byte[] b)
        {
            int half = (N * N + 7) / 8;
            if (b.Length != half * 3) throw new ArgumentException("terrain bitmap is " + b.Length + " bytes; a " + N + " x " + N + " grid needs " + (half * 3));
            for (int i = 0; i < N * N; i++)
            {
                int s = (b[i >> 3] >> (i & 7)) & 1;
                if (s != 0 && ((b[half + (i >> 3)] >> (i & 7)) & 1) != 0) s = 2;
                else if (s != 0 && ((b[2 * half + (i >> 3)] >> (i & 7)) & 1) != 0) s = 3;
                solid[i] = (byte)s;
            }
            Version++;
        }
    }
}
