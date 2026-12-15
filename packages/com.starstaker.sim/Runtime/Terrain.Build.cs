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
        /// 八角笼的掩体模板（MAP-02）写进一张 n×n 的格子：模板、中心对称、安全区及其出口不放掩体。
        /// 公共八角笼把它写进整张场地；空间站把它写进一张 48×48 的小格子，再搬到公共大厅的笼子里（Terrain.Station.cs）。只有这一处。
        /// </summary>
        public static void ArenaTemplateInto(byte[] cells, int n, string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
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
                            for (int w = 0; w < 4; w++) PutCell(cells, n, x + w, z);
                        }
                    }
                    break;
                case "pillars": // 立柱阵列
                    for (int gz = -3; gz <= 3; gz++)
                    for (int gx = -3; gx <= 3; gx++)
                    {
                        if (gx == 0 && gz == 0) continue;
                        int x = c + gx * 5, z = c + gz * 5;
                        PutCell(cells, n, x, z); PutCell(cells, n, x - 1, z); PutCell(cells, n, x, z - 1); PutCell(cells, n, x - 1, z - 1);
                    }
                    break;
                case "ring": // 环形壁垒：四个缺口
                    for (int a = 0; a < 360; a += 2)
                    {
                        int m = a % 90;
                        if (m > 36 && m < 54) continue;
                        double rad = a * Math.PI / 180.0;
                        PutCell(cells, n, (int)Math.Floor(c + Math.Cos(rad) * 9.0), (int)Math.Floor(c + Math.Sin(rad) * 9.0));
                    }
                    for (int k = -1; k <= 0; k++) { PutCell(cells, n, c + k, c - 1); PutCell(cells, n, c + k, c); }
                    break;
                case "open":
                    break;
                default:
                    throw new ArgumentException("unknown terrain template: " + template);
            }
            // 中心对称：把每个格子镜像一遍
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                    if (cells[z * n + x] != 0) { int mx = n - 1 - x, mz = n - 1 - z; cells[mz * n + mx] = 1; }
            // 安全区及其出口不放掩体
            if (zones != null)
                for (int i = 0; i < zones.Count; i++)
                {
                    var zv = zones[i];
                    for (int z = (int)zv.Min.Z - 2; z <= (int)zv.Max.Z + 2; z++)
                        for (int x = (int)zv.Min.X - 3; x <= (int)zv.Max.X + 3; x++)
                            if ((uint)x < (uint)n && (uint)z < (uint)n) cells[z * n + x] = 0;
                }
        }

        static void PutCell(byte[] cells, int n, int x, int z) { if ((uint)x < (uint)n && (uint)z < (uint)n) cells[z * n + x] = 1; }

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
            ArenaTemplateInto(solid, n, template, zones);
            if (octagon)
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                        if (OutsideOctagon(x, z)) solid[z * n + x] = 2;
            Version++;
        }

        void Put(int x, int z) { if ((uint)x < (uint)N && (uint)z < (uint)N) solid[z * N + x] = 1; }

        /// <summary>
        /// 占用网格打包，用于发给客户端：三张位图（“有东西”、“不可越过的边界”、“顶棚”）接在一起，再把成片的 0 压掉。
        /// 压法：一段一段写——u16 这一段开头有几个相同的字节、u8 是哪个字节、u16 后面跟几个原样的字节、那些字节。空间站那样大而空的场地从 94 KB 压到几 KB（进站时要下发）。
        /// </summary>
        public byte[] PackBits()
        {
            int half = (N * N + 7) / 8;
            var b = new byte[half * 3];
            for (int i = 0; i < N * N; i++)
            {
                if (solid[i] != 0) b[i >> 3] |= (byte)(1 << (i & 7));
                if (solid[i] == 2) b[half + (i >> 3)] |= (byte)(1 << (i & 7));
                if (solid[i] == 3) b[2 * half + (i >> 3)] |= (byte)(1 << (i & 7));
            }
            var o = new System.Collections.Generic.List<byte>(b.Length / 8 + 16);
            int at = 0;
            while (at < b.Length)
            {
                // 一片相同的字节（空地是成片的 0，场地外面是成片的 255）
                byte v = b[at]; int run = 1; while (at + run < b.Length && b[at + run] == v && run < 65535) run++;
                if (run < 4) run = 0;   // 太短不值得
                at += run;
                // 原样的一段：到下一片够长的相同字节（4 个以上）为止
                int lit = 0;
                while (at + lit < b.Length && lit < 65535)
                {
                    int same = 1; while (at + lit + same < b.Length && b[at + lit + same] == b[at + lit] && same < 4) same++;
                    if (same >= 4) break;
                    lit++;
                }
                o.Add((byte)run); o.Add((byte)(run >> 8)); o.Add(v); o.Add((byte)lit); o.Add((byte)(lit >> 8));
                for (int i = 0; i < lit; i++) o.Add(b[at + i]);
                at += lit;
            }
            return o.ToArray();
        }

        /// <summary>PackBits 的逆运算。解出来不是这张网格的三张位图那么长时报错。</summary>
        public void LoadBits(byte[] packed)
        {
            int half = (N * N + 7) / 8;
            var b = new byte[half * 3];
            int at = 0, p = 0;
            while (p + 5 <= packed.Length)
            {
                int run = packed[p] | (packed[p + 1] << 8), lit = packed[p + 3] | (packed[p + 4] << 8); byte v = packed[p + 2]; p += 5;
                if (run == 0 && lit == 0) break;   // 不是 PackBits 写出来的东西
                if (at + run + lit > b.Length || p + lit > packed.Length) { at = -1; break; }
                if (v != 0) for (int i = 0; i < run; i++) b[at + i] = v;
                at += run;
                Array.Copy(packed, p, b, at, lit); at += lit; p += lit;
            }
            if (at != b.Length || p != packed.Length) throw new ArgumentException("terrain data does not unpack to the " + b.Length + " bytes a " + N + " x " + N + " grid needs");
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
