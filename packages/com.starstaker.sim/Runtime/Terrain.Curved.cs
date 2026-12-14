// 地形：球面房间里跟着球面弯的方块（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：BoxesIn、SetCurved、CurvedDistSq、CurvedBody、CurvedCentre、Near、Beside、BoxLocal、BoxPoint、Round……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        // ---------- 球面房间里的方块（ARC-R156、R158：跟着球面弯；ARC-R162：PvP 的壳中斗、迷你星球与内部关卡的球面房间用同一套） ----------
        // 一块弯的方块 = 以它底面中心为原点、贴着球面的那一小片坐标里的一个长方体：高度按离球面的距离量（顶面、底面跟着球面弯），
        // 左右前后按它中心处的切平面量。判断一个点在不在里面，就是把点换到这块方块的那片坐标里，再做和平地上一样的长方体判断。
        // PvP 的掩体（柱子、墙角、平台、掩体房）由 LoadSphere 按规则生成成这样的方块；内部关卡里放在星球、壳房间里的方块体在定型时换成这样的方块（LevelBlueprint）。
        public struct CoverObj
        {
            public V3 Base, Eu, Up, Ev;     // 这处掩体的中心（地面上）与它自己的坐标系
            public Vec2 Chart;              // 中心的地面坐标
            public int Type;
            public float HalfU, HalfV, RoofHalfU, RoofHalfV; // 种类 0 的柱子与顶棚的尺寸（其他种类不用）
        }
        /// <summary>一块弯的方块。坐标都在它那个球面房间自己的坐标里（球心是原点；画面上再加上房间的位置，RoomTable.World）。</summary>
        public struct BoxObj
        {
            public GroundPatch P;           // 方块所在的那一片地面坐标：原点是底面中心正下方那一点（ARC-R170：方块就是平地上的长方体写在这一片里）
            public float HalfU, HalfV;      // 半长、半宽（地面坐标里，弧长）
            public V3 Base { get { return P.N * P.R; } }   // 原点在真实空间里（球面上）
            public V3 Eu { get { return P.E1; } }
            public V3 Ev { get { return P.E2; } }
            public V3 Up { get { return P.Up; } }
            public float Bottom, Top;       // 离地面的高度范围：从 Bottom 到 Top 是实心的，Top 上面可以站人
        }
        /// <summary>PvP 球场上每处掩体的中心与种类（规则生成时记下，机器人找掩体、测试用）。只有 PvP 的球场有。</summary>
        public CoverObj[] Covers = new CoverObj[0];

        /// <summary>一个球面房间里的全部方块，按真实空间里的立方格子分好桶（查询时只看附近的方块）。</summary>
        sealed class CurvedBlocks
        {
            public readonly BoxObj[] Boxes;
            readonly int[][] buckets; readonly int bn; readonly float bmin;
            const float BucketSize = 6f;
            static readonly int[] none = new int[0];

            /// <summary>radius：这个房间的球的半径。桶铺满“球外再加 6 米”，放得更高的方块再往外扩。</summary>
            /// sweep：会动的方块（ARC-R166）沿轨迹的几处位置（不动的是 null）：桶按这几处都盖上，它走到哪都查得到。
            public CurvedBlocks(BoxObj[] boxes, float radius, BoxObj[][] sweep = null)
            {
                Boxes = boxes;
                float extent = radius + 6f;
                for (int i = 0; i < boxes.Length; i++)
                    foreach (var b in Places(boxes, sweep, i))
                    {
                        if (Everywhere(sweep, i)) continue;
                        float far = b.P.R + Math.Max(Math.Abs(b.Top), Math.Abs(b.Bottom)) + Reach(b);
                        if (far > extent) extent = far;
                    }
                bmin = -extent; bn = (int)Math.Ceiling(2f * extent / BucketSize);
                var tmp = new System.Collections.Generic.List<int>[bn * bn * bn];
                for (int i = 0; i < boxes.Length; i++)
                foreach (var bx in Places(boxes, sweep, i))
                {
                    if (Everywhere(sweep, i)) break;   // 走到哪都可能的（箱子）：下面另外放进每一个桶
                    V3 c = bx.P.ToWorld(0f, (bx.Bottom + bx.Top) * 0.5f, 0f);
                    float reach = Reach(bx) + (sweep != null && sweep[i] != null ? SweepGap(sweep[i]) : 0f);
                    for (int z = (int)((c.Z - reach - bmin) / BucketSize); z <= (int)((c.Z + reach - bmin) / BucketSize); z++)
                        for (int y = (int)((c.Y - reach - bmin) / BucketSize); y <= (int)((c.Y + reach - bmin) / BucketSize); y++)
                            for (int x = (int)((c.X - reach - bmin) / BucketSize); x <= (int)((c.X + reach - bmin) / BucketSize); x++)
                            {
                                if ((uint)x >= (uint)bn || (uint)y >= (uint)bn || (uint)z >= (uint)bn) continue;
                                int b = (z * bn + y) * bn + x;
                                if (tmp[b] == null) tmp[b] = new System.Collections.Generic.List<int>();
                                if (tmp[b].Count == 0 || tmp[b][tmp[b].Count - 1] != i) tmp[b].Add(i);
                            }
                }
                // 能被推到房间里任何地方的方块（箱子，sweep 是空数组）：每个桶都放上（这种方块很少）
                if (sweep != null)
                    for (int i = 0; i < boxes.Length; i++)
                        if (Everywhere(sweep, i))
                            for (int b = 0; b < tmp.Length; b++) { if (tmp[b] == null) tmp[b] = new System.Collections.Generic.List<int>(); tmp[b].Add(i); }
                buckets = new int[tmp.Length][];
                for (int b = 0; b < tmp.Length; b++) if (tmp[b] != null) buckets[b] = tmp[b].ToArray();
            }

            static bool Everywhere(BoxObj[][] sweep, int i) { return sweep != null && sweep[i] != null && sweep[i].Length == 0; }

            static System.Collections.Generic.IEnumerable<BoxObj> Places(BoxObj[] boxes, BoxObj[][] sweep, int i)
            {
                if (sweep == null || sweep[i] == null) { yield return boxes[i]; yield break; }
                foreach (var b in sweep[i]) yield return b;
            }

            /// <summary>轨迹上相邻两处之间最远隔多远的一半：各处之间的地方也要盖到。</summary>
            static float SweepGap(BoxObj[] path)
            {
                float gap = 0f;
                for (int q = 1; q < path.Length; q++) { float d = (path[q].Base - path[q - 1].Base).Len + Math.Abs(path[q].Top - path[q - 1].Top); if (d > gap) gap = d; }
                return gap * 0.5f;
            }

            /// <summary>方块中心到它最远的角（水平）再加 2.2 米（人的半径、身高留的余量）：分桶时它盖到哪些格子。</summary>
            static float Reach(BoxObj b) { return (float)Math.Sqrt(b.HalfU * b.HalfU + b.HalfV * b.HalfV) + 2.2f; }

            public int[] Near(V3 w)
            {
                int x = (int)((w.X - bmin) / BucketSize), y = (int)((w.Y - bmin) / BucketSize), z = (int)((w.Z - bmin) / BucketSize);
                if ((uint)x >= (uint)bn || (uint)y >= (uint)bn || (uint)z >= (uint)bn) return none;
                return buckets[(z * bn + y) * bn + x] ?? none;
            }
        }
        CurvedBlocks[] curved = new CurvedBlocks[0];   // 下标是房间号；没有方块的房间是 null
        static readonly int[] NoCovers = new int[0];

        /// <summary>room 号房间（球面房间）里的方块；没有就是空的。画面、测试用。</summary>
        public BoxObj[] BoxesIn(int room) { return room < curved.Length && curved[room] != null ? curved[room].Boxes : new BoxObj[0]; }

        /// <summary>定下 room 号房间里的方块（换掉原来的）。PvP 的掩体（LoadSphere）与内部关卡的方块（ApplyRules）都从这里进。</summary>
        void SetCurved(int room, BoxObj[] boxes, BoxObj[][] sweep = null)
        {
            if (curved.Length < RoomCount) Array.Resize(ref curved, RoomCount);
            curved[room] = boxes.Length > 0 ? new CurvedBlocks(boxes, ShapeOf(room).Radius, sweep) : null;
            Version++; CurvedVersion++;
        }

        /// <summary>球面房间里的方块变了几次（门开关）：画面据此重建那几块的网（地形的其余部分不变）。</summary>
        public int CurvedVersion;

        /// <summary>
        /// room 号房间里一处（地面坐标 p、离球面 y）离弯方块 c 有多远（平方）：在 c 的那片坐标里量，长、宽方向上超出的部分与高度上超出的部分合起来。
        /// 在里面是 0。星球、壳房间里的门、能炸开的墙用它（ARC-R167）。
        /// </summary>
        public float CurvedDistSq(int room, in BoxObj c, Vec2 p, float y)
        {
            V3 w = ShapeOf(room).World(p, y);
            float a, b; BoxLocal(in c, w, out a, out b);
            float h = ShapeOf(room).Altitude(w);
            a = Math.Abs(a) - c.HalfU; b = Math.Abs(b) - c.HalfV;
            if (a < 0f) a = 0f; if (b < 0f) b = 0f;
            float v = h < c.Bottom ? c.Bottom - h : h > c.Top ? h - c.Top : 0f;
            return a * a + b * b + v * v;
        }

        /// <summary>半径 r、脚底在 y、身高 height 的身体和弯方块 c 重不重叠（与 SphereBody 判“挡住”同一条：水平按圆、高度上有重叠）。</summary>
        public bool CurvedBody(int room, in BoxObj c, Vec2 p, float y, float r, float height)
        {
            V3 w = ShapeOf(room).World(p, y);
            float lx, lz;
            return Beside(in c, w, r, out lx, out lz) && Round(in c, w, r) && y < c.Top && y + height > c.Bottom;
        }

        /// <summary>弯方块 c 的中心在关卡（画面）里的哪一点。</summary>
        public Vec3 CurvedCentre(int room, in BoxObj c)
        {
            Vec2 chart; float y;
            ShapeOf(room).ToChart(c.Base.X, c.Base.Y, c.Base.Z, out chart, out y);
            return rooms.ToLevel(new Spot(room, chart, (c.Bottom + c.Top) * 0.5f));
        }

        int[] Near(int room, V3 w) { return room < curved.Length && curved[room] != null ? curved[room].Near(w) : NoCovers; }

        /// <summary>
        /// 点 w（球面房间自己的坐标）在不在方块 c 的那一小片坐标里、水平范围以内：按 c 中心处的切平面量；
        /// 还要和 c 在球的同一边（否则球对面的点投到切平面上也会落进范围）。
        /// </summary>
        internal static bool Beside(in BoxObj c, V3 w, float margin, out float lx, out float lz)
        {
            BoxLocal(in c, w, out lx, out lz); lx = Math.Abs(lx); lz = Math.Abs(lz);
            return lx <= c.HalfU + margin && lz <= c.HalfV + margin;   // 按弧长量：球的另一边离得远，自然不在里面（不另外判“同一半球”，大到盖满星球的水也是同一条，ARC-R171）
        }

        /// <summary>
        /// 真实空间里的一点 w 在弯方块 c 自己的那片坐标里的横向位置：从方块底面中心沿球面量过去的弧长，分到长边、宽边两个方向（ARC-R169：弧面坐标）。
        /// 与高度无关——方块的四面墙沿着那里的“上”竖直，不往里收也不往外张。
        /// </summary>
        public static void BoxLocal(in BoxObj c, V3 w, out float a, out float b)
        {
            float h; c.P.ToFlat(w, out a, out h, out b);
        }

        /// <summary>弯方块 c 的那片坐标里横向 (a, b)、离球面 h 的那一点（真实空间，房间自己的坐标）。画方块、摆掩体的小块用。</summary>
        public static V3 BoxPoint(in BoxObj c, float a, float b, float h) { return c.P.ToWorld(a, h, b); }

        /// <summary>半径 r 的圆（身体）和方块 c 在它那片坐标里重不重叠：圆心到长方形最近一点的距离不超过 r（角那里是圆的）。先用 Beside 粗筛过。</summary>
        static bool Round(in BoxObj c, V3 w, float r)
        {
            float a, b; BoxLocal(in c, w, out a, out b);
            float pa = Math.Abs(a) - c.HalfU, pb = Math.Abs(b) - c.HalfV;
            if (pa < 0f) pa = 0f; if (pb < 0f) pb = 0f;
            return pa * pa + pb * pb <= r * r;
        }

        /// <summary>球面房间：真实空间里的一个点（房间自己的坐标）是不是在某个方块里面。</summary>
        bool SphereBlocksPoint(int room, V3 w, int skip = -1)
        {
            var near = Near(room, w);
            if (near.Length == 0) return false;
            float y = ShapeOf(room).Altitude(w); // 离地面的高度
            var boxes = curved[room].Boxes;
            for (int i = 0; i < near.Length; i++)
            {
                if (near[i] == skip) continue;   // 不算自己（箱子问“放不放得下”时）
                var c = boxes[near[i]];
                if (y < c.Bottom || y > c.Top) continue;
                float lx, lz;
                if (Beside(in c, w, 0f, out lx, out lz)) return true;
            }
            return false;
        }

        /// <summary>地面坐标 p、高度 y 的点有没有被地形挡住（弹道用）：在地面以下，或在掩体、墙、顶棚里面。</summary>
        public bool BlocksAt(int room, Vec2 p, float y)
        {
            if (ShapeOf(room).Sphere) return y < 0f || SphereBlocksPoint(room, ShapeOf(room).World(p, y)); // 球面：钻进了地面（高度为负），或在掩体里；关卡的方块体不在这个坐标里
            if (y < FieldHeight(p.X, p.Z)) return true; // 钻进了地面
            if (Solids != null && SolidsContain(new Vec3(p.X, y, p.Z))) return true;
            return BlocksSpan((int)Math.Floor(p.X), (int)Math.Floor(p.Z), y, y);
        }

        void AddBox(System.Collections.Generic.List<BoxObj> list, CoverObj c, float ou, float ov, float hu, float hv, float bottom, float top)
        {
            // 掩体里的小块：掩体中心那一片地面坐标沿地面挪 (ou, ov)（ARC-R170）
            float rc = c.Base.Len;
            var patch = GroundPatch.Make(c.Base * (1f / rc), c.Eu, rc, V3.Dot(c.Up, c.Base) > 0f).Moved(ou, ov);
            list.Add(new BoxObj { P = patch, HalfU = hu, HalfV = hv, Bottom = bottom, Top = top });
        }

        /// <summary>
        /// 球面场地的掩体：在球面上均匀撒点（斐波那契点阵），四种掩体轮流摆放，朝向各不相同；安全区附近不放。
        /// 服务器与客户端用同一段代码各自生成，不需要传输。
        /// </summary>
        public void LoadSphere(int room, string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
            CoverHeight = RoofTop;
            var list = new System.Collections.Generic.List<CoverObj>();
            var boxes = new System.Collections.Generic.List<BoxObj>();
            float R = ShapeOf(room).Radius, H = RoofTop, rb = RoofBottom;
            int count = template == "open" ? 0 : (int)(4f * 3.14159274f * R * R / 150f); // 大约每 150 平方米一处
            for (int i = 0; i < count; i++)
            {
                float zc = 1f - 2f * (i + 0.5f) / count, rr = (float)Math.Sqrt(Math.Max(0f, 1f - zc * zc)), a = i * 2.39996323f;
                Vec2 chart = ShapeOf(room).ChartOf(rr * (float)Math.Cos(a), rr * (float)Math.Sin(a), zc);
                bool skip = false;
                if (zones != null)
                    for (int k = 0; k < zones.Count; k++)
                        if (zones[k].Radius > 0f && ShapeOf(room).GroundDist(zones[k].Center, chart) < zones[k].Radius + 6f) skip = true;
                if (skip) continue;
                V3 eu, up, ev;
                ShapeOf(room).Frame(chart, out eu, out up, out ev);
                float yaw = i * 1.7f, cy = (float)Math.Cos(yaw), sy = (float)Math.Sin(yaw);
                V3 e1 = eu * cy + ev * sy;
                var c = new CoverObj { Base = ShapeOf(room).World(chart, 0f), Eu = e1, Up = up, Ev = V3.Cross(e1, up), Chart = chart, Type = list.Count % 4,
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
            SetCurved(room, boxes.ToArray());
        }
    }
}
