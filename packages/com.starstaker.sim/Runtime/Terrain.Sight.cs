// 地形：视线、壳体场地的模板、圆形身体挡不挡（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Los、LosShell、LoadShell、SolidAt、Set、CircleBlocked、ClearDisc
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>三维视线：沿途格子的顶面高于连线则被挡，地面（高度场）高于连线也被挡。起点和终点所在的格子不算。水不挡视线。</summary>
        public bool Los(int room, Vec2 a, float ay, Vec2 b, float by)
        {
            if (ShapeOf(room).Shell) return LosShell(room, a, ay, b, by);
            if (Solids != null && SolidsBlockSight(a, ay, b, by)) return false;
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
                float tin;
                if (tmx < tmz) { tin = tmx; tmx += tdx; x += sx; } else { tin = tmz; tmz += tdz; z += sz; }
                if (x == x1 && z == z1) return true;
                if (tin >= 1f) return true; // 已经走过终点：终点正好落在格子的角上时，上面那一步可能从角的另一侧迈过去，不能接着往终点后面查
                float tout = Math.Min(1f, Math.Min(tmx, tmz));
                float ya = ay + (by - ay) * tin, yb = ay + (by - ay) * tout;
                if (H != null && ya < FieldHeight(a.X + dx * tin, a.Z + dz * tin)) return false; // 连线钻进了地面：中间隔着山丘、崖壁
                if (BlocksSpan(x, z, Math.Min(ya, yb), Math.Max(ya, yb))) return false;
            }
            return true;
        }

        /// <summary>壳体里的视线：真实空间里的直线会穿过中空，所以沿这条直线逐点取样，换回内壁坐标后看有没有被掩体挡住。</summary>
        bool LosShell(int room, Vec2 a, float ay, Vec2 b, float by)
        {
            var shape = ShapeOf(room);
            if (shape.Sphere)
            {
                // 星球、壳（ARC-R172）：视线沿 a 那一片地面坐标里的直线走，也就是沿着弧面——没有地平线，只有掩体挡得住
                Vec2 rel; float ry; shape.Local(a, ay, b, by, out rel, out ry);
                float flat = (float)Math.Sqrt(rel.LenSq + ry * ry);
                int n = (int)(flat / 0.4f) + 1;
                V3 eu, up, ev; shape.Frame(a, out eu, out up, out ev);
                var g = GroundPatch.Make(shape.World(a, 0f) * (1f / shape.Radius), eu, shape.Radius, shape.Outer);
                for (int i = 1; i < n; i++)
                {
                    float t = i / (float)n;
                    if (SphereBlocksPoint(room, g.ToWorld(rel.X * t, ay + ry * t, rel.Z * t))) return false;
                }
                return true;
            }
            if (stationCage)
            {
                // 空间站（STN-R27：站里的八角笼就是基线，要和平地上的八角笼一样）：视线贴着地面走——地面坐标里的直线、高度线性变化，
                // 和星球、壳一样没有“地平线”，只有掩体和墙挡得住（ARC-R172）。真实空间里的直线会从弯的地面上方越过矮掩体，那样 1 米的掩体远了就挡不住人
                float ddx = b.X - a.X, half = shape.Circ * 0.5f;
                if (ddx > half) ddx -= shape.Circ; else if (ddx < -half) ddx += shape.Circ;   // 沿圆环取近的那一边
                float ddz = b.Z - a.Z;
                int count = (int)((float)Math.Sqrt(ddx * ddx + ddz * ddz) / 0.4f) + 1;
                int fx = Wx((int)Math.Floor(a.X)), fz = (int)Math.Floor(a.Z), tx = Wx((int)Math.Floor(b.X)), tz = (int)Math.Floor(b.Z);
                for (int i = 1; i < count; i++)
                {
                    float t = i / (float)count, y = ay + (by - ay) * t;
                    int cx = Wx((int)Math.Floor(a.X + ddx * t)), cz = (int)Math.Floor(a.Z + ddz * t);
                    if ((cx == fx && cz == fz) || (cx == tx && cz == tz)) continue;   // 起点和终点所在的格子不算
                    if (BlocksSpan(cx, cz, y, y)) return false;
                }
                return true;
            }
            float ax, ayw, az, bx, byw, bz;
            shape.ToWorld(a, ay, out ax, out ayw, out az); shape.ToWorld(b, by, out bx, out byw, out bz);
            float dx = bx - ax, dy = byw - ayw, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            int steps = (int)(len / 0.4f) + 1;
            int sx = Wx((int)Math.Floor(a.X)), sz = (int)Math.Floor(a.Z), ex = Wx((int)Math.Floor(b.X)), ez = (int)Math.Floor(b.Z);
            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                Vec2 p; float y;
                ShapeOf(room).ToChart(ax + dx * t, ayw + dy * t, az + dz * t, out p, out y);
                int cx = Wx((int)Math.Floor(p.X)), cz = (int)Math.Floor(p.Z);
                // 起点和终点所在的格子不算（人就贴着或站在掩体上）；顶棚例外：人在板下、对方在板上时，同一格里也挡得住
                if (((cx == sx && cz == sz) || (cx == ex && cz == ez)) && Kind(cx, cz) != 3) continue;
                if (BlocksSpan(cx, cz, y, y)) return false;
            }
            return true;
        }

        /// <summary>
        /// 壳体内壁的掩体（ARN-30）：比人高的柱子，顶上有一圈伸出去的顶棚。远远看得到，贴近可以躲，也挡得住空中的攻击；
        /// 一开始跳不上去。轴向两端是不可越过的端壁。
        /// </summary>
        /// <summary>壳体场地里的掩体（墙）有多高，按模板：壳中斗的掩体比人高（ARN-30）；空间站的墙一直到顶。服务器生成场地、客户端收到场地时都问这一处。</summary>
        public float ShellCoverHeight(string template) { return StationLayout.IsTemplate(template) ? StationLayout.Ceiling : RoofTop; }

        /// <summary>
        /// 壳体场地按哪张模板：定下墙高；是空间站的话，记下“公共大厅的八角笼里掩体是矮的、飞行限高照八角笼”（STN-R24，CoverTop、CeilingAt）。
        /// 服务器生成场地（LoadShell）和客户端收到场地（ClientCore）都调这一处。
        /// </summary>
        public void UseShellTemplate(string template) { CoverHeight = ShellCoverHeight(template); stationCage = StationLayout.IsTemplate(template); }
        bool stationCage;

        /// <summary>这一处最高能飞到多高：空间站的八角笼里照八角笼的限高（ARE-05），别处就是规则里的顶高。</summary>
        public float CeilingAt(Vec2 p, float ceiling) { return stationCage && StationLayout.InCage(p) ? Math.Min(ceiling, MatchRuleSet.OctagonCeiling) : ceiling; }

        void LoadShell(int room, string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
            UseShellTemplate(template);
            if (StationLayout.IsTemplate(template)) { LoadStation(StationLayout.CageTemplate(template), zones); return; }   // 空间站：墙按 StationLayout 立（Terrain.Station.cs）
            Array.Clear(solid, 0, solid.Length);
            int w = (int)ShapeOf(room).Width;
            if (template != "open")
                for (int u = 4; u < N - 1; u += 6)
                    for (int r = 0; r < 3; r++)
                        if (((u / 6) + r) % 2 == 0)
                        {
                            int v = 4 + r * 6;
                            if (v >= w - 1) continue;
                            for (int dz = -1; dz <= 1; dz++)
                                for (int dx = -1; dx <= 2; dx++)
                                    if (v + dz >= 0 && v + dz < w) solid[(v + dz) * N + Wx(u + dx)] = 3;
                            Put(u, v); Put(u + 1, v);
                        }
            if (zones != null)
                for (int i = 0; i < zones.Count; i++)
                {
                    var zv = zones[i];
                    for (int z = (int)zv.Min.Z - 1; z <= (int)zv.Max.Z + 1; z++)
                        for (int x = (int)zv.Min.X - 2; x <= (int)zv.Max.X + 2; x++)
                            if ((uint)x < (uint)N && (uint)z < (uint)N) solid[z * N + x] = 0;
                }
            for (int z = w; z < N; z++) for (int x = 0; x < N; x++) solid[z * N + x] = 2;
            Version++;
        }

        public bool SolidAt(float x, float z) { return Solid((int)Math.Floor(x), (int)Math.Floor(z)); }

        public void Set(int cx, int cz, bool s)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return;
            solid[cz * N + cx] = (byte)(s ? 1 : 0);
            Version++;
        }

        /// <summary>
        /// 这个位置能不能放下一个半径 r 的东西（出生点、运兵舱落点用）：与墙重叠（近似为外接正方形），或在深水里、在崖壁上，都不行。
        /// 半径可大于半格，因此按格子范围检查而不是只查四角。
        /// </summary>
        public bool CircleBlocked(int room, float x, float z, float r) { return CircleBlocked(room, x, z, r, FieldHeight(x, z)); }

        /// <summary>同上，方块体按脚底在 y 的高度来看（人站在方块体搭的楼层上时，看的是那一层，不是地面那一层）。</summary>
        public bool CircleBlocked(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) return Blocked3(room, x, z, r, 0f); // 球面：只有球面上的掩体（高度场、水、关卡的方块体都不在这个坐标里）
            if (WaterDepth(x, z) > DeepWaterDepth || Steep(x, z)) return true;
            if (Solids != null && SolidsBlockBody(x, z, r, y)) return true;
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    if (Solid(cx, cz)) return true;
            return false;
        }

        /// <summary>站在地面上的两点之间是否无遮挡（只给两个地面坐标的查询：机器人玩家的索敌）。有高度场时按两点各自的地面高度走三维视线。</summary>
        public bool Los(int room, Vec2 a, Vec2 b)
        {
            if (ShapeOf(room).Shell) return LosShell(room, a, SightHeight, b, SightHeight);
            if (H != null) return Los(room, a, FieldHeight(a.X, a.Z) + SightHeight, b, FieldHeight(b.X, b.Z) + SightHeight);
            if (Solids != null && SolidsBlockSight(a, SightHeight, b, SightHeight)) return false;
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
                float tin;
                if (tmx < tmz) { tin = tmx; tmx += tdx; x += sx; } else { tin = tmz; tmz += tdz; z += sz; }
                // 已经走过终点（与带高度的那一版同一条）：终点正好落在格子的边、角上时（例如整数坐标），这一步可能从另一侧迈过去，
                // 之后永远碰不到终点那一格，一直查到场地边的墙上——明明面对面站着却“看不见”
                if (tin >= 1f) return true;
                if (Solid(x, z)) return false;
            }
            return true;
        }

        /// <summary>把以 p 为圆心、半径 r 以内的墙格清掉（规则放进场地的出生点；不动场地最外圈）。</summary>
        public void ClearDisc(Vec2 p, float r)
        {
            for (int cz = (int)Math.Floor(p.Z - r); cz <= (int)Math.Floor(p.Z + r); cz++)
                for (int cx = (int)Math.Floor(p.X - r); cx <= (int)Math.Floor(p.X + r); cx++)
                {
                    if (cx < 1 || cz < 1 || cx >= N - 1 || cz >= N - 1) continue;
                    float dx = cx + 0.5f - p.X, dz = cz + 0.5f - p.Z;
                    if (dx * dx + dz * dz <= r * r) solid[cz * N + cx] = 0;
                }
            Version++;
        }
    }
}
