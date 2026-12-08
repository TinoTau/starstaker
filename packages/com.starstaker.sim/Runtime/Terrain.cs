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
        public ArenaShape Shape = ArenaShape.Flat; // 场地形状；壳体上 X 方向首尾相接
        int Wx(int cx) { if (!Shape.Shell || Shape.Sphere) return cx; cx %= N; return cx < 0 ? cx + N : cx; }

        // ---------- 球面场地（壳中斗、迷你星球）上的掩体：格子在球面上会变形，所以掩体记成一个个带朝向的方块 ----------
        // 一处掩体由几个方块拼成。种类（用户裁定：要有高低差和墙角，也要有顶部防护；ARN-30、ARN-38、ARN-39）：
        //   0 柱子加顶棚；1 墙角（L 形的两面墙，角上有顶棚）；2 两级平台（跳得上去的高低差）；3 掩体房（三面墙加顶，一面开口）
        public struct CoverObj
        {
            public V3 Base, Eu, Up, Ev;     // 这处掩体的中心（地面上）与它自己的坐标系
            public Vec2 Chart;              // 中心的地面坐标
            public int Type;
            public float HalfU, HalfV, RoofHalfU, RoofHalfV; // 种类 0 的柱子与顶棚的尺寸（其他种类不用）
        }
        public struct BoxObj
        {
            public V3 Base, Eu, Up, Ev;     // 方块底面中心在真实空间里的位置（在地面上）与朝向
            public float HalfU, HalfV;      // 半长、半宽
            public float Bottom, Top;       // 离地面的高度范围：从 Bottom 到 Top 是实心的，Top 上面可以站人
        }
        public CoverObj[] Covers = new CoverObj[0];
        public BoxObj[] Boxes = new BoxObj[0];
        int[][] buckets; int bn; float bmin; const float BucketSize = 6f;
        static readonly int[] NoCovers = new int[0];

        int[] Near(V3 w)
        {
            if (buckets == null) return NoCovers;
            int x = (int)((w.X - bmin) / BucketSize), y = (int)((w.Y - bmin) / BucketSize), z = (int)((w.Z - bmin) / BucketSize);
            if ((uint)x >= (uint)bn || (uint)y >= (uint)bn || (uint)z >= (uint)bn) return NoCovers;
            return buckets[(z * bn + y) * bn + x] ?? NoCovers;
        }

        /// <summary>球面场地：真实空间里的一个点是不是在某个方块里面。</summary>
        bool SphereBlocksPoint(V3 w)
        {
            var near = Near(w);
            if (near.Length == 0) return false;
            float y = Shape.Altitude(w); // 离地面的高度
            for (int i = 0; i < near.Length; i++)
            {
                var c = Boxes[near[i]];
                if (y < c.Bottom || y > c.Top) continue;
                V3 d = w - c.Base;
                if (Math.Abs(V3.Dot(d, c.Eu)) <= c.HalfU && Math.Abs(V3.Dot(d, c.Ev)) <= c.HalfV) return true;
            }
            return false;
        }

        /// <summary>地面坐标 p、高度 y 的点有没有被地形挡住（弹道用）。</summary>
        public bool BlocksAt(Vec2 p, float y)
        {
            if (Shape.Sphere) return SphereBlocksPoint(Shape.World(p, y));
            return BlocksSpan((int)Math.Floor(p.X), (int)Math.Floor(p.Z), y, y);
        }

        void AddBox(System.Collections.Generic.List<BoxObj> list, CoverObj c, float ou, float ov, float hu, float hv, float bottom, float top)
        {
            list.Add(new BoxObj { Base = c.Base + c.Eu * ou + c.Ev * ov, Eu = c.Eu, Up = c.Up, Ev = c.Ev, HalfU = hu, HalfV = hv, Bottom = bottom, Top = top });
        }

        /// <summary>
        /// 球面场地的掩体：在球面上均匀撒点（斐波那契点阵），四种掩体轮流摆放，朝向各不相同；安全区附近不放。
        /// 服务器与客户端用同一段代码各自生成，不需要传输。
        /// </summary>
        public void LoadSphere(string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
            CoverHeight = RoofTop;
            var list = new System.Collections.Generic.List<CoverObj>();
            var boxes = new System.Collections.Generic.List<BoxObj>();
            float R = Shape.Radius, H = RoofTop, rb = RoofBottom;
            int count = template == "open" ? 0 : (int)(4f * 3.14159274f * R * R / 150f); // 大约每 150 平方米一处
            for (int i = 0; i < count; i++)
            {
                float zc = 1f - 2f * (i + 0.5f) / count, rr = (float)Math.Sqrt(Math.Max(0f, 1f - zc * zc)), a = i * 2.39996323f;
                Vec2 chart = Shape.ChartOf(rr * (float)Math.Cos(a), rr * (float)Math.Sin(a), zc);
                bool skip = false;
                if (zones != null)
                    for (int k = 0; k < zones.Count; k++)
                        if (zones[k].Radius > 0f && Shape.GroundDist(zones[k].Center, chart) < zones[k].Radius + 6f) skip = true;
                if (skip) continue;
                V3 eu, up, ev;
                Shape.Frame(chart, out eu, out up, out ev);
                float yaw = i * 1.7f, cy = (float)Math.Cos(yaw), sy = (float)Math.Sin(yaw);
                V3 e1 = eu * cy + ev * sy;
                var c = new CoverObj { Base = Shape.World(chart, 0f), Eu = e1, Up = up, Ev = V3.Cross(e1, up), Chart = chart, Type = list.Count % 4,
                                       HalfU = 1f, HalfV = 0.5f, RoofHalfU = 2f, RoofHalfV = 1.5f };
                list.Add(c);
                switch (c.Type)
                {
                    case 0: // 柱子加顶棚：贴近可以躲，挡得住空中的攻击
                        AddBox(boxes, c, 0f, 0f, c.HalfU, c.HalfV, 0f, H);
                        AddBox(boxes, c, 0f, 0f, c.RoofHalfU, c.RoofHalfV, rb, H);
                        break;
                    case 1: // 墙角：两面比人高的墙拼成 L 形，角上有一块顶棚。背靠墙角只需要看两个方向
                        AddBox(boxes, c, 0f, -2f, 2.3f, 0.3f, 0f, H);
                        AddBox(boxes, c, -2f, 0f, 0.3f, 2.3f, 0f, H);
                        AddBox(boxes, c, -0.9f, -0.9f, 1.4f, 1.4f, rb, H);
                        break;
                    case 2: // 两级平台：第一级 1 米（跳得上去），第二级 2 米（从第一级再跳上去）。站得高看得远，但没有遮挡
                        AddBox(boxes, c, 0f, 0f, 2.6f, 2.0f, 0f, 1f);
                        AddBox(boxes, c, 1.2f, 0f, 1.2f, 1.2f, 0f, 2f);
                        break;
                    default: // 掩体房：三面墙加顶，一面开口。里面只有一个方向要看
                        AddBox(boxes, c, 0f, -1.8f, 2.1f, 0.3f, 0f, H);
                        AddBox(boxes, c, 0f, 1.8f, 2.1f, 0.3f, 0f, H);
                        AddBox(boxes, c, -1.8f, 0f, 0.3f, 2.1f, 0f, H);
                        AddBox(boxes, c, 0f, 0f, 2.1f, 2.1f, rb, H);
                        break;
                }
            }
            Covers = list.ToArray();
            Boxes = boxes.ToArray();
            // 按真实空间里的立方格子分桶，查询时只看附近的方块
            bmin = -R - 6f; bn = (int)Math.Ceiling((2f * R + 12f) / BucketSize);
            var tmp = new System.Collections.Generic.List<int>[bn * bn * bn];
            for (int i = 0; i < Boxes.Length; i++)
            {
                V3 c = Boxes[i].Base + Boxes[i].Up * ((Boxes[i].Bottom + Boxes[i].Top) * 0.5f);
                float reach = (float)Math.Sqrt(Boxes[i].HalfU * Boxes[i].HalfU + Boxes[i].HalfV * Boxes[i].HalfV) + 2.2f;
                for (int z = (int)((c.Z - reach - bmin) / BucketSize); z <= (int)((c.Z + reach - bmin) / BucketSize); z++)
                    for (int y = (int)((c.Y - reach - bmin) / BucketSize); y <= (int)((c.Y + reach - bmin) / BucketSize); y++)
                        for (int x = (int)((c.X - reach - bmin) / BucketSize); x <= (int)((c.X + reach - bmin) / BucketSize); x++)
                        {
                            if ((uint)x >= (uint)bn || (uint)y >= (uint)bn || (uint)z >= (uint)bn) continue;
                            int b = (z * bn + y) * bn + x;
                            if (tmp[b] == null) tmp[b] = new System.Collections.Generic.List<int>();
                            tmp[b].Add(i);
                        }
            }
            buckets = new int[tmp.Length][];
            for (int b = 0; b < tmp.Length; b++) if (tmp[b] != null) buckets[b] = tmp[b].ToArray();
            Version++;
        }

        /// <summary>
        /// 球面场地上脚底在 y 高度、半径 r 的人与方块的关系。返回是否被挡住；
        /// ground：脚下能站的最高的面（没有则为 0）；head：头顶最低的障碍允许脚底到多高（没有则不限）。
        /// </summary>
        bool SphereBody(float x, float z, float r, float y, out float ground, out float head)
        {
            ground = 0f; head = float.MaxValue;
            V3 w = Shape.World(new Vec2(x, z), y);
            var near = Near(w);
            bool blocked = false;
            for (int i = 0; i < near.Length; i++)
            {
                var c = Boxes[near[i]];
                V3 d = w - c.Base;
                float lx = Math.Abs(V3.Dot(d, c.Eu)), lz = Math.Abs(V3.Dot(d, c.Ev));
                if (lx > c.HalfU + r || lz > c.HalfV + r) continue;
                if (y >= c.Top - 0.05f)
                {
                    // 在这个方块上方：它的顶面可以站（脚要踩在面上，不能只是蹭到边）
                    if (lx <= c.HalfU + r * 0.5f && lz <= c.HalfV + r * 0.5f && c.Top > ground) ground = c.Top;
                }
                else if (y + BodyHeight <= c.Bottom) { if (c.Bottom - BodyHeight < head) head = c.Bottom - BodyHeight; } // 整个人在它下面：头顶到它的底面为止
                else blocked = true; // 身体与它重叠
            }
            return blocked;
        }

        public Terrain(float size)
        {
            Size = size;
            N = (int)Math.Ceiling(size);
            solid = new byte[N * N];
        }

        public bool Solid(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return true;
            byte k = solid[cz * N + cx];
            return k == 1 || k == 2; // 顶棚下面是空的，不算实心
        }

        // 格子的种类：0 空地，1 掩体（高 CoverHeight），2 不可越过的边界，3 顶棚（离地 RoofBottom 到 RoofTop 的一块板，下面可以站人）
        public float RoofBottom = 2.2f, RoofTop = 2.5f;
        /// <summary>
        /// 身高，与只给两个地面坐标的视线查询（机器人、怪物、机器人玩家的索敌）在弯曲场地上取的视线高度。
        /// 唯一的定义在规则集（MatchRuleSet.BodyHeight、SightHeight）；持有地形的一方在创建地形的同一处照规则集设置这两个数。
        /// </summary>
        public float BodyHeight, SightHeight;
        public int Kind(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return 2;
            return solid[cz * N + cx];
        }

        /// <summary>这个格子在高度 lo 到 hi 之间有没有东西挡着（视线、弹道用）。</summary>
        public bool BlocksSpan(int cx, int cz, float lo, float hi)
        {
            int k = Kind(cx, cz);
            if (k == 0) return false;
            if (k == 1) return CoverHeight > lo;
            if (k == 3) return hi >= RoofBottom && lo <= RoofTop;
            return true;
        }

        /// <summary>头顶有顶棚时，脚底最高能到哪里（身高顶到板底为止）；没有则不限。</summary>
        public float Headroom(float x, float z, float r, float y)
        {
            if (Shape.Sphere) { float sg, sh; SphereBody(x, z, r, y, out sg, out sh); return sh; }
            if (y + BodyHeight > RoofBottom) return float.MaxValue; // 已经在板子的高度或更高
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    if (Kind(cx, cz) == 3) return RoofBottom - BodyHeight;
            return float.MaxValue;
        }

        public const float Tall = 1000f;
        public float CoverHeight = 1f; // 掩体高度（占位）：跳得上去，站在地面上的人打不过去
        /// <summary>格子顶面的高度：空地 0，掩体 CoverHeight，场地边界不可越过。</summary>
        public float Height(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return Tall;
            byte v = solid[cz * N + cx];
            return v == 0 || v == 3 ? 0f : v == 1 ? CoverHeight : Tall;
        }

        /// <summary>脚底在 y 高度的圆是否被挡住：碰到比脚底高的格子。</summary>
        public bool Blocked3(float x, float z, float r, float y)
        {
            if (Shape.Sphere) { float sg, sh; return SphereBody(x, z, r, y, out sg, out sh); }
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    if (Kind(cx, cz) == 3)
                    {
                        // 顶棚：身体碰到那块板才算挡住；站在板上面、或者整个人在板下面都可以通过
                        if (y + BodyHeight > RoofBottom && y < RoofTop - 0.05f) return true;
                    }
                    else if (Height(cx, cz) > y + 0.05f) return true;
                }
            return false;
        }

        /// <summary>圆脚下的地面高度（圆盖住的格子里最高的那个；边界墙不算）。</summary>
        public float Ground(float x, float z, float r) { return Ground(x, z, r, 0f); }

        /// <summary>脚底在 y 高度时脚下的地面：人在顶棚上方时，顶棚的上表面就是地面。</summary>
        public float Ground(float x, float z, float r, float y)
        {
            if (Shape.Sphere) { float sg, sh; SphereBody(x, z, r, y, out sg, out sh); return sg; }
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            float g = 0f;
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    float h = Kind(cx, cz) == 3 ? (y >= RoofTop - 0.05f ? RoofTop : 0f) : Height(cx, cz);
                    if (h < Tall && h > g) g = h;
                }
            return g;
        }

        /// <summary>三维视线：沿途格子的顶面高于连线则被挡。起点和终点所在的格子不算。</summary>
        public bool Los(Vec2 a, float ay, Vec2 b, float by)
        {
            if (Shape.Shell) return LosShell(a, ay, b, by);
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
                float tout = Math.Min(1f, Math.Min(tmx, tmz));
                float ya = ay + (by - ay) * tin, yb = ay + (by - ay) * tout;
                if (BlocksSpan(x, z, Math.Min(ya, yb), Math.Max(ya, yb))) return false;
            }
            return true;
        }

        /// <summary>壳体里的视线：真实空间里的直线会穿过中空，所以沿这条直线逐点取样，换回内壁坐标后看有没有被掩体挡住。</summary>
        bool LosShell(Vec2 a, float ay, Vec2 b, float by)
        {
            float ax, ayw, az, bx, byw, bz;
            Shape.ToWorld(a, ay, out ax, out ayw, out az); Shape.ToWorld(b, by, out bx, out byw, out bz);
            float dx = bx - ax, dy = byw - ayw, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            int steps = (int)(len / 0.4f) + 1;
            if (Shape.Sphere)
            {
                for (int i = 1; i < steps; i++)
                {
                    float t = i / (float)steps;
                    var sp = new V3(ax + dx * t, ayw + dy * t, az + dz * t);
                    if (Shape.Outer && Shape.Altitude(sp) < 0f) return false; // 迷你星球：视线钻进了地面，也就是对方在地平线下面
                    if (SphereBlocksPoint(sp)) return false;
                }
                return true;
            }
            int sx = Wx((int)Math.Floor(a.X)), sz = (int)Math.Floor(a.Z), ex = Wx((int)Math.Floor(b.X)), ez = (int)Math.Floor(b.Z);
            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                Vec2 p; float y;
                Shape.ToChart(ax + dx * t, ayw + dy * t, az + dz * t, out p, out y);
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
        void LoadShell(string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
            Array.Clear(solid, 0, solid.Length);
            CoverHeight = RoofTop;
            int w = (int)Shape.Width;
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

        /// <summary>圆是否与墙重叠（近似为外接正方形）。半径可大于半格，因此按格子范围检查而不是只查四角。</summary>
        public bool CircleBlocked(float x, float z, float r)
        {
            if (Shape.Sphere) return Blocked3(x, z, r, 0f);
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
            if (Shape.Shell) return LosShell(a, SightHeight, b, SightHeight);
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
            if (Shape.Sphere) { LoadSphere(template, zones); return; }
            if (Shape.Shell) { LoadShell(template, zones); return; }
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
