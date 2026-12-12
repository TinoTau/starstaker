// 地形：1 米格子的占用网格。墙块是标准格子（P0-PLAN：只做标准碰撞体墙块）。
// 视线（GDD-01-R013.1 遮挡）与碰撞都查这张网格；格子可被清除，为分区摧毁留位置。
// 产区地图另有一张高度场（地面高度存在格子顶点上）、一个水位、每格的地表种类；八角笼这类平地没有高度场，地面高度处处为 0、没有水。
// 地貌的生成在 Landform.cs（同一个类的另一半）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        public readonly int N;
        public readonly float Size;
        readonly byte[] solid;
        public int Version; // 地形变化时递增，寻路场据此失效（TDD-05 A12）
        // ---------- 房间（ARC-R155：场地形状按房间取）----------
        // 一局里每个房间一个形状（平的、圆筒、球壳内壁、星球表面），房间编号就是房间表的下标；单位、子弹、场上的实体都记着自己在哪个房间。
        // 取形状只有 ShapeOf 一处。只有一个房间的玩法（八角笼、壳中斗、迷你星球……）这张表只有 0 号。
        RoomTable rooms = RoomTable.Single(ArenaShape.Flat);
        /// <summary>
        /// 主房间（0 号）：只有一个房间的玩法就是那个房间；内部关卡里是“房间外面”。
        /// 只用在确实属于主房间的东西上：八角笼、PvE、小队这些单房间玩法的出生点、落点、运兵舱、环境事件。
        /// </summary>
        public const int MainRoom = 0;
        int gridWrap; // 格子网格在 X 方向首尾相接的周长（格数）；0 为不接。由 SetRooms 从房间表推出来，不单独设
        /// <summary>这一局的房间表（形状、摆放、关卡里的范围）。</summary>
        public RoomTable Rooms { get { return rooms; } }
        /// <summary>room 号房间的形状。模拟核心与客户端取形状的唯一入口。</summary>
        public ArenaShape ShapeOf(int room) { return rooms.Shape(room); }
        /// <summary>这一局有几个房间。</summary>
        public int RoomCount { get { return rooms.Count; } }
        /// <summary>room 号房间的坐标是不是关卡坐标（平的房间与 0 号）：方块体、会动的方块体、格子、高度场、机关都只在关卡坐标里，球面房间里的查询不碰它们。</summary>
        public bool LevelSpace(int room) { return rooms.LevelSpace(room); }
        /// <summary>
        /// 定下这一局的房间表（服务器与客户端在创建地形的同一处各调一次，房间表来自 MatchRuleSet.MakeRooms）。
        /// 格子网格只有一张，铺在关卡坐标里（球面的房间不用格子）；圆筒的首尾相接是整张网格的性质（RoomTable 保证圆筒是唯一的房间）。
        /// </summary>
        public void SetRooms(RoomTable t)
        {
            if (t == null) throw new ArgumentNullException("t");
            int wrap = 0;
            for (int i = 0; i < t.Count; i++) if (t.Shape(i).Shell && !t.Shape(i).Sphere) wrap = N;
            rooms = t; gridWrap = wrap;
        }
        int Wx(int cx) { if (gridWrap == 0) return cx; cx %= gridWrap; return cx < 0 ? cx + gridWrap : cx; }

        // ---------- 高度场、水位、地表种类（产区地图；平地没有，H 为 null）----------
        public const float NoWater = -1000f;
        public const byte SurfaceNormal = 0, SurfaceQuicksand = 1;
        public float Cell;                 // 高度场格子的边长（米）
        public int HN;                     // 每边的格子数；高度存在 (HN+1)×(HN+1) 个顶点上
        public float[] H;                  // 顶点的地面高度；null 表示平地（高度处处为 0）
        public byte[] Surface;             // 每个高度场格子的地表种类（HN×HN）：SurfaceNormal、SurfaceQuicksand
        public float WaterLevel = NoWater; // 当前水面高度；NoWater 为没有水
        float invCell;
        /// <summary>
        /// 高度分带（WLD-80、86）：脚底低于 BandLowBelow 的算“低处”（谷底），高于 BandHighAbove 的算“高处”（崖顶）。
        /// 一高一低的两个地面单位不能互相攻击（Simulation 的伤害管线里只有一处用它）。默认两个数在无穷远，所有人都不在任何一带。
        /// </summary>
        public float BandLowBelow = float.NegativeInfinity, BandHighAbove = float.PositiveInfinity;
        public int Band(float feetY) { return feetY < BandLowBelow ? 1 : feetY > BandHighAbove ? 2 : 0; }
        public static bool BandsApart(int a, int b) { return a != 0 && b != 0 && a != b; }

        // 走路的规则数值。唯一的定义在规则集；持有地形的一方用 ApplyRules 照规则集设置（与 BodyHeight、SightHeight 同一处）
        public float MaxWalkSlope = 1f, DeepWaterDepth = 1f, NavCell = 1f, NavSlopeMargin = 1f;
        public float EdgeBuffer, ArenaSize;
        /// <summary>离场地最近的边还有多远。</summary>
        public float EdgeDistance(float x, float z) { return Math.Min(Math.Min(x, z), Math.Min(ArenaSize - x, ArenaSize - z)); }
        /// <summary>坡度与台阶判断的数值容差（米），不是玩法数值。StepEps：贴地下坡时允许的误差；ClimbEps：地面比脚底高出不到这么多不算“上坡”。</summary>
        public const float StepEps = 0.05f, ClimbEps = 0.001f;

        /// <summary>照规则集设置地形要用到的数值。模拟与客户端在创建地形的同一处各调一次。</summary>
        public void ApplyRules(MatchRuleSet rules)
        {
            SightHeight = rules.SightHeight; BodyHeight = rules.BodyHeight;
            MaxWalkSlope = rules.MaxWalkSlope; DeepWaterDepth = rules.DeepWaterDepth; EdgeBuffer = rules.EdgeBuffer; ArenaSize = rules.ArenaSize;
            if (NavCell != rules.NavCellSize || NavSlopeMargin != rules.NavSlopeMargin) { NavCell = rules.NavCellSize; NavSlopeMargin = rules.NavSlopeMargin; navVersion = -1; }
            if (rules.SolidLevel != null && Solids == null)
            {
                var level = SolidLevels.Build(rules.SolidLevel, rules.TickHz);
                Solids = level.Statics; Movers = level.Movers; Course = level.Course; MoverTick = int.MinValue; navVersion = -1;
                LoadMech(level);
                SetMoverTick(0);
            }
        }

        /// <summary>水位变化（潮汐、暴雨）。模拟调它；Version 递增，寻路场随之失效，宿主把新水位发给客户端。</summary>
        public void SetWaterLevel(float level)
        {
            if (level == WaterLevel) return;
            WaterLevel = level; Version++;
        }

        /// <summary>高度场在 (x,z) 处的地面高度（双线性插值）；平地为 0。不含掩体、顶棚这些格子的顶面（那是 Ground）。</summary>
        public float FieldHeight(float x, float z)
        {
            if (H == null) return 0f;
            float fx = x * invCell, fz = z * invCell, max = HN - 0.001f;
            if (fx < 0f) fx = 0f; else if (fx > max) fx = max;
            if (fz < 0f) fz = 0f; else if (fz > max) fz = max;
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int k = iz * (HN + 1) + ix;
            float a = H[k] + (H[k + 1] - H[k]) * tx, b = H[k + HN + 1] + (H[k + HN + 2] - H[k + HN + 1]) * tx;
            return a + (b - a) * tz;
        }

        /// <summary>高度场在 (x,z) 处的坡度（高差 ÷ 水平距离，取最陡的方向）；平地为 0。</summary>
        public float Slope(float x, float z)
        {
            if (H == null) return 0f;
            float fx = x * invCell, fz = z * invCell, max = HN - 0.001f;
            if (fx < 0f) fx = 0f; else if (fx > max) fx = max;
            if (fz < 0f) fz = 0f; else if (fz > max) fz = max;
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int k = iz * (HN + 1) + ix;
            float gx = ((H[k + 1] - H[k]) * (1f - tz) + (H[k + HN + 2] - H[k + HN + 1]) * tz) * invCell;
            float gz = ((H[k + HN + 1] - H[k]) * (1f - tx) + (H[k + HN + 2] - H[k + 1]) * tx) * invCell;
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        /// <summary>(x,z) 处的地面是不是陡得走不上去（崖壁）。按最陡的方向算，所以斜着走也上不去。</summary>
        public bool Steep(float x, float z) { return H != null && Slope(x, z) > MaxWalkSlope; }

        /// <summary>(x,z) 处的水深；没有水或在水面以上为负数。</summary>
        public float WaterDepth(float x, float z) { return WaterLevel - FieldHeight(x, z); }

        /// <summary>(x,z) 处是不是流沙（WLD-75）。</summary>
        public bool Quicksand(float x, float z)
        {
            if (Surface == null) return false;
            int cx = (int)(x * invCell), cz = (int)(z * invCell);
            return (uint)cx < (uint)HN && (uint)cz < (uint)HN && Surface[cz * HN + cx] == SurfaceQuicksand;
        }

        /// <summary>
        /// 从 (fx,fz) 到 (tx,tz)、脚底在 y 高度、半径 r 的身体能不能过去：玩家与机器人、怪物共用的唯一通行规则。
        /// 挡住的情况：掩体、墙、顶棚（Blocked3）；要去的地方地面比脚底高，而且那里是陡坡（坡度超过上限的崖壁；在空中撞上崖壁也一样）；
        /// 脚底在水面以下、要走进比脚下更深的深水（WLD-87：深水过不去；已经在深水里的只能往浅处走）。
        /// 脚底在水面以上（飞行、跳跃）不受水的限制；往下走永远不挡，走下陡坡就是坠落（PlayerMotor 按离开可行走地面时的高度算落差）。
        /// </summary>
        public bool MoveBlocked(int room, float fx, float fz, float tx, float tz, float r, float y)
        {
            if (Blocked3(room, tx, tz, r, y)) return true;
            if (H == null) return false;
            float ht = FieldHeight(tx, tz);
            if (ht > y + ClimbEps && Slope(tx, tz) > MaxWalkSlope) return true;
            if (y <= WaterLevel)
            {
                float depth = WaterLevel - ht;
                if (depth > DeepWaterDepth && depth > WaterLevel - FieldHeight(fx, fz)) return true;
            }
            return false;
        }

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
        bool SphereBlocksPoint(int room, V3 w)
        {
            var near = Near(w);
            if (near.Length == 0) return false;
            float y = ShapeOf(room).Altitude(w); // 离地面的高度
            for (int i = 0; i < near.Length; i++)
            {
                var c = Boxes[near[i]];
                if (y < c.Bottom || y > c.Top) continue;
                V3 d = w - c.Base;
                if (Math.Abs(V3.Dot(d, c.Eu)) <= c.HalfU && Math.Abs(V3.Dot(d, c.Ev)) <= c.HalfV) return true;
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
            list.Add(new BoxObj { Base = c.Base + c.Eu * ou + c.Ev * ov, Eu = c.Eu, Up = c.Up, Ev = c.Ev, HalfU = hu, HalfV = hv, Bottom = bottom, Top = top });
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
        bool SphereBody(int room, float x, float z, float r, float y, out float ground, out float head)
        {
            ground = 0f; head = float.MaxValue;
            V3 w = ShapeOf(room).World(new Vec2(x, z), y);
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

        // 格子的种类：0 空地，1 掩体（高 CoverHeight），2 不可越过的边界，3 顶棚（离地 RoofBottom 到 RoofTop 的一块板，下面可以站人）；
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
            if (k == 1) return CoverTop(cx, cz) > lo;
            if (k == 3) return hi >= RoofBottom && lo <= RoofTop;
            return true;
        }

        /// <summary>头顶有顶棚时，脚底最高能到哪里（身高顶到板底为止）；没有则不限。</summary>
        public float Headroom(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; SphereBody(room, x, z, r, y, out sg, out sh); return sh; }
            bool underRoof = y + BodyHeight <= RoofBottom; // 否则已经在板子的高度或更高
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            float space = float.MaxValue;
            if (Solids != null)
            {
                // 头顶的方块体：从脚边那一截的上沿往上找，身高顶到它的底面为止
                float up, from = y + FootClear(r);
                if (SolidsAbove(x, z, from, out up)) space = Math.Max(y, from + up - BodyHeight);
            }
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 3 && underRoof) return RoofBottom - BodyHeight;
                }
            return space;
        }

        public const float Tall = 1000f;
        public float CoverHeight = 1f; // 掩体高度（占位）：跳得上去，站在地面上的人打不过去
        /// <summary>
        /// 这一格掩体的顶面在多高：平地上就是 CoverHeight；有高度场时是这一格地面的高度再加 CoverHeight——掩体立在地面上，不是悬在海拔 CoverHeight 的地方
        /// （山丘上的掩体原来比地面还低、挡不住人；2026-12-11 小队用上地貌时改）。
        /// </summary>
        public float CoverTop(int cx, int cz) { return H == null ? CoverHeight : FieldHeight(cx + 0.5f, cz + 0.5f) + CoverHeight; }
        /// <summary>格子顶面的高度：空地 0，掩体 CoverHeight，场地边界不可越过。</summary>
        public float Height(int cx, int cz)
        {
            cx = Wx(cx);
            if ((uint)cx >= (uint)N || (uint)cz >= (uint)N) return Tall;
            byte v = solid[cz * N + cx];
            return v == 0 || v == 3 ? 0f : v == 1 ? CoverTop(cx, cz) : Tall;
        }

        /// <summary>脚底在 y 高度的圆是否被挡住：碰到比脚底高的格子。</summary>
        public bool Blocked3(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; return SphereBody(room, x, z, r, y, out sg, out sh); }
            if (Solids != null && SolidsBlockBody(x, z, r, y)) return true;
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 0) continue; // 空地：挡不挡由地面高度决定（MoveBlocked），这里只管格子里的东西
                    if (k == 3)
                    {
                        // 顶棚：身体碰到那块板才算挡住；站在板上面、或者整个人在板下面都可以通过
                        if (y + BodyHeight > RoofBottom && y < RoofTop - 0.05f) return true;
                    }
                    else if (Height(cx, cz) > y + 0.05f) return true;
                }
            return false;
        }

        /// <summary>圆脚下的地面高度（圆盖住的格子里最高的那个；边界墙不算）。</summary>
        public float Ground(int room, float x, float z, float r) { return Ground(room, x, z, r, 0f); }

        /// <summary>放在 (x,z)、放的人脚底在 y：这个东西落在哪个高度。方块体搭的场地（堡垒、内部关卡）里是脚下那一层的表面；别的场地是高度场（一直如此）。</summary>
        public float FloorBelow(int room, float x, float z, float y) { return Solids != null ? Ground(room, x, z, 0f, y) : FieldHeight(x, z); }

        /// <summary>脚底在 y 高度时脚下的地面：高度场（圆心处），与圆盖住的掩体顶面里最高的；人在顶棚上方时，顶棚的上表面就是地面。</summary>
        public float Ground(int room, float x, float z, float r, float y)
        {
            if (ShapeOf(room).Sphere) { float sg, sh; SphereBody(room, x, z, r, y, out sg, out sh); return sg; }
            int x0 = (int)Math.Floor(x - r), x1 = (int)Math.Floor(x + r);
            int z0 = (int)Math.Floor(z - r), z1 = (int)Math.Floor(z + r);
            float g = FieldHeight(x, z);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int k = Kind(cx, cz);
                    if (k == 0 || k == 2 || (k == 3 && y < RoofTop - 0.05f)) continue; // 空地与顶棚下面：就是高度场；边界墙不能站
                    float h = k == 3 ? RoofTop : CoverTop(cx, cz);
                    if (h > g) g = h;
                }
            float top;
            if (Solids != null && SolidsGround(x, z, r, y, out top) && top > g) g = top;
            return g;
        }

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
            float ax, ayw, az, bx, byw, bz;
            ShapeOf(room).ToWorld(a, ay, out ax, out ayw, out az); ShapeOf(room).ToWorld(b, by, out bx, out byw, out bz);
            float dx = bx - ax, dy = byw - ayw, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            int steps = (int)(len / 0.4f) + 1;
            if (ShapeOf(room).Sphere)
            {
                for (int i = 1; i < steps; i++)
                {
                    float t = i / (float)steps;
                    var sp = new V3(ax + dx * t, ayw + dy * t, az + dz * t);
                    if (ShapeOf(room).Outer && ShapeOf(room).Altitude(sp) < 0f) return false; // 迷你星球：视线钻进了地面，也就是对方在地平线下面
                    if (SphereBlocksPoint(room, sp)) return false;
                }
                return true;
            }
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
        void LoadShell(int room, string template, System.Collections.Generic.List<ZoneVolume> zones)
        {
            Array.Clear(solid, 0, solid.Length);
            CoverHeight = RoofTop;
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

        // ---------- 寻路格（地面单位绕路用）----------
        // 边长 NavCell 的格子：格子里有墙、或格子的中心与四角里有一处在深水里、有一处的坡度超过上限（按 NavSlopeMargin 留余量），就不能走。
        // 陡坡上下都不走，所以寻路不会把单位带下悬崖。地形变化（Version）后在下一次查询时重算。平地上 NavCell 是 1 米，这张表就是占用网格本身。
        int navVersion = -1, navN;
        bool[] navBlocked;
        public int NavN { get { return (int)Math.Ceiling(Size / NavCell); } }

        void EnsureNav()
        {
            if (navVersion == Version) return;
            navVersion = Version;
            navN = NavN;
            if (navBlocked == null || navBlocked.Length != navN * navN) navBlocked = new bool[navN * navN];
            float steep = MaxWalkSlope * NavSlopeMargin;
            for (int cz = 0; cz < navN; cz++)
                for (int cx = 0; cx < navN; cx++)
                {
                    bool blocked = false;
                    int x1 = (int)Math.Ceiling((cx + 1) * NavCell) - 1, z1 = (int)Math.Ceiling((cz + 1) * NavCell) - 1;
                    for (int z = (int)(cz * NavCell); z <= z1 && !blocked; z++)
                        for (int x = (int)(cx * NavCell); x <= x1; x++)
                            if (Solid(x, z)) { blocked = true; break; }
                    // 取中心与四角五处：寻路比实际的通行规则（MoveBlocked，逐点判断）保守，单位不会被带到差一点过不去的地方
                    for (int k = 0; H != null && !blocked && k < 5; k++)
                    {
                        float mx = (cx + (k == 0 ? 0.5f : k < 3 ? 0f : 1f)) * NavCell, mz = (cz + (k == 0 ? 0.5f : (k & 1) == 0 ? 1f : 0f)) * NavCell;
                        blocked = WaterDepth(mx, mz) > DeepWaterDepth || Slope(mx, mz) > steep;
                    }
                    // 方块体：这一格里有它占着的地方就不能走——取格子的正中与四角（各往里收一点）、半个身高处五个点，有一个在方块体里就算。
                    // 与格子墙“这一格里有墙格就不能走”是同一个意思；不按身体的宽度往外扩：
                    // 扩出去的那一圈格子人其实站得进去，寻路却说不能走，代打贴着墙打的时候会被当成“站在走不了的地方”硬拉开（2026-12-12 换堡垒时查出）
                    for (int k = 0; Solids != null && !blocked && k < 5; k++)
                    {
                        const float inset = 0.05f;
                        float mx = k == 0 ? (cx + 0.5f) * NavCell : (cx + (k < 3 ? 0f : 1f)) * NavCell + (k < 3 ? inset : -inset);
                        float mz = k == 0 ? (cz + 0.5f) * NavCell : (cz + ((k & 1) == 0 ? 1f : 0f)) * NavCell + ((k & 1) == 0 ? -inset : inset);
                        blocked = SolidsContain(new Vec3(mx, FieldHeight(mx, mz) + BodyHeight * 0.5f, mz));
                    }
                    navBlocked[cz * navN + cx] = blocked;
                }
        }

        /// <summary>寻路格 (cx,cz) 能不能走。范围之外不能走。</summary>
        public bool NavOpen(int cx, int cz)
        {
            EnsureNav();
            return (uint)cx < (uint)navN && (uint)cz < (uint)navN && !navBlocked[cz * navN + cx];
        }

        /// <summary>
        /// 地面单位能不能从 a 沿直线走到 b（寻路格上的 DDA）：沿途经过的每一格都要能走。能就直接走，不能才用寻路场。
        /// 平地上它与只看掩体的视线查询 Los(a, b) 是同一回事；有高度场时还要求沿途没有崖壁与深水（看得见不等于走得到）。
        /// </summary>
        /// <summary>
        /// 同上，但按身体的宽度查：中线之外，左右各偏 halfWidth 的两条平行线也都要走得通。
        /// 只查中线的话，贴着墙角的直线“走得通”，身体却被墙角挡住：单位朝目标直走、顶在墙角上一动不动（2026-12-11 双船自动对局里查出：决战中双方隔着 30 米互相看得见、各顶着一个墙角，打到时间到）。
        /// </summary>
        public bool WalkClear(int room, Vec2 a, Vec2 b, float halfWidth)
        {
            if (!WalkClear(room, a, b)) return false;
            Vec2 d = b - a;
            if (halfWidth <= 0f || d.LenSq < 1e-6f) return true;
            d = d.Normalized;
            var side = new Vec2(-d.Z, d.X) * halfWidth;
            return WalkClear(room, a + side, b + side) && WalkClear(room, a - side, b - side);
        }

        public bool WalkClear(int room, Vec2 a, Vec2 b)
        {
            if (ShapeOf(room).Shell) return Los(room, a, b);
            EnsureNav();
            float inv = 1f / NavCell;
            float ax = a.X * inv, az = a.Z * inv, bx = b.X * inv, bz = b.Z * inv;
            int x = (int)Math.Floor(ax), z = (int)Math.Floor(az);
            int x1 = (int)Math.Floor(bx), z1 = (int)Math.Floor(bz);
            float dx = bx - ax, dz = bz - az;
            int sx = dx > 0 ? 1 : -1, sz = dz > 0 ? 1 : -1;
            float tdx = dx != 0 ? Math.Abs(1f / dx) : float.MaxValue;
            float tdz = dz != 0 ? Math.Abs(1f / dz) : float.MaxValue;
            float tmx = dx != 0 ? ((dx > 0 ? x + 1 - ax : ax - x) * tdx) : float.MaxValue;
            float tmz = dz != 0 ? ((dz > 0 ? z + 1 - az : az - z) * tdz) : float.MaxValue;
            int guard = 2 * navN + 4;
            while (guard-- > 0)
            {
                if (x == x1 && z == z1) return true;
                float tin;
                if (tmx < tmz) { tin = tmx; tmx += tdx; x += sx; } else { tin = tmz; tmz += tdz; z += sz; }
                if (tin >= 1f) return true;   // 已经走过终点（与 Los 同一条）：终点正好在格子边上时不能接着往后查，否则朝 +X、+Z 走的会被终点后面的墙说成“走不通”
                if (!NavOpen(x, z)) return false;
            }
            return true;
        }
    }

    /// <summary>到某个目标寻路格的距离场（广度优先）。地面单位走不了直线时沿它前进。哪些格子能走来自 Terrain 的寻路格。</summary>
    public sealed class DistanceField
    {
        public readonly int N;
        public readonly ushort[] Dist;
        public int TargetCell = -1;
        public int TerrainVersion = -1;
        public int LastUsedTick, BuiltTick;
        readonly int[] queue;
        Terrain terrain;
        const ushort Unreached = ushort.MaxValue;

        public DistanceField(int n) { N = n; Dist = new ushort[n * n]; queue = new int[n * n]; }

        public void Build(Terrain t, int cx, int cz)
        {
            if (t.NavN != N) throw new InvalidOperationException("distance field of " + N + " cells built on a terrain with " + t.NavN + " navigation cells a side");
            for (int i = 0; i < Dist.Length; i++) Dist[i] = Unreached;
            terrain = t;
            TargetCell = cz * N + cx;
            TerrainVersion = t.Version;
            if (!t.NavOpen(cx, cz)) return;
            int head = 0, tail = 0;
            Dist[TargetCell] = 0;
            queue[tail++] = TargetCell;
            while (head < tail)
            {
                int c = queue[head++];
                int x = c % N, z = c / N;
                ushort d = (ushort)(Dist[c] + 1);
                if (x > 0 && Dist[c - 1] == Unreached && t.NavOpen(x - 1, z)) { Dist[c - 1] = d; queue[tail++] = c - 1; }
                if (x < N - 1 && Dist[c + 1] == Unreached && t.NavOpen(x + 1, z)) { Dist[c + 1] = d; queue[tail++] = c + 1; }
                if (z > 0 && Dist[c - N] == Unreached && t.NavOpen(x, z - 1)) { Dist[c - N] = d; queue[tail++] = c - N; }
                if (z < N - 1 && Dist[c + N] == Unreached && t.NavOpen(x, z + 1)) { Dist[c + N] = d; queue[tail++] = c + N; }
            }
        }

        /// <summary>从 pos 走不走得到目标。</summary>
        public bool Reached(Vec2 pos)
        {
            float cell = terrain.NavCell;
            int x = (int)Math.Floor(pos.X / cell), z = (int)Math.Floor(pos.Z / cell);
            return (uint)x < (uint)N && (uint)z < (uint)N && Dist[z * N + x] != Unreached;
        }

        /// <summary>从 pos 朝目标走的方向；到达或不可达时返回零向量。</summary>
        public Vec2 Direction(Vec2 pos)
        {
            float cell = terrain.NavCell;
            int x = (int)Math.Floor(pos.X / cell), z = (int)Math.Floor(pos.Z / cell);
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
            var target = new Vec2((x + bx + 0.5f) * cell, (z + bz + 0.5f) * cell);
            return (target - pos).Normalized;
        }
    }
}
