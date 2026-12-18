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
        /// <summary>
        /// 正在走的这一步按哪一种走法（载具，ARC-R229）：迈得上去的台阶有多高（0：没有另外的台阶，脚边那一截只按坡度算，FootClear）、是不是浮空（浮空时脚边那一截就是 StepUp）。
        /// 平时是走路的规矩（StepUp 0、不浮空）；Motor.Step 给自带走法的单位（UnitDef.OwnMobility）在走这一步时换上它的，走完换回来（BeginMove、EndMove）。
        /// </summary>
        public float StepUp; public bool HoverMove;
        /// <summary>这一步的身体是倒圆的圆柱（载具，ARC-R247；见 RoundedBlocks），不是胶囊。</summary>
        public bool RoundedBody;

        /// <summary>
        /// 一种走法（ARC-R229 载具；BLD-08 由零件算出来）：爬得上去的最大坡度、能进多深的水、迈得上去的台阶、是不是浮空；
        /// 还有对地形的身体有多高（BodyHeight）、是不是倒圆的圆柱（Rounded，ARC-R247 载具；否则是胶囊）——ARC-R34 的简化底盘外形。
        /// </summary>
        public struct Mobility { public float MaxSlope, DeepWater, StepUp, BodyHeight; public bool Hover, Rounded; }

        /// <summary>这一步换成单位自己的走法，返回原来的（走完交给 EndMove）。坡度、水、台阶的判断全在地形里，都读这几项，所以换了这里就全换了。</summary>
        public Mobility BeginMove(Mobility m)
        {
            // 这几项是整个地形共用的：一步没走完又开始另一步（嵌套、并行）会互相盖掉，而且看不出来——当场报错（代码审查 2026-12-14 C9）
            if (moving) throw new InvalidOperationException("a unit's move began while another unit's move was still under way: the terrain holds one way of moving at a time");
            moving = true;
            var old = new Mobility { MaxSlope = MaxWalkSlope, DeepWater = DeepWaterDepth, StepUp = StepUp, BodyHeight = BodyHeight, Hover = HoverMove, Rounded = RoundedBody };
            MaxWalkSlope = m.MaxSlope; DeepWaterDepth = m.DeepWater; StepUp = m.StepUp; BodyHeight = m.BodyHeight; HoverMove = m.Hover; RoundedBody = m.Rounded;
            return old;
        }
        bool moving;
        public void EndMove(Mobility old) { moving = false; MaxWalkSlope = old.MaxSlope; DeepWaterDepth = old.DeepWater; StepUp = old.StepUp; BodyHeight = old.BodyHeight; HoverMove = old.Hover; RoundedBody = old.Rounded; }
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
                LoadCurvedLevel();   // 星球、壳房间里的方块：按房间分好，交给那个房间（与 PvP 球场的掩体同一套，ARC-R162）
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
        const int NearGoalCells = 6;   // 终点在墙里时往外找几圈能走的格子

        public DistanceField(int n) { N = n; Dist = new ushort[n * n]; queue = new int[n * n]; }

        public void Build(Terrain t, int cx, int cz)
        {
            if (t.NavN != N) throw new InvalidOperationException("distance field of " + N + " cells built on a terrain with " + t.NavN + " navigation cells a side");
            for (int i = 0; i < Dist.Length; i++) Dist[i] = Unreached;
            terrain = t;
            TargetCell = cz * N + cx;
            TerrainVersion = t.Version;
            int head = 0, tail = 0;
            if (t.NavOpen(cx, cz)) { Dist[TargetCell] = 0; queue[tail++] = TargetCell; }
            else if (t.NavWalled(cx, cz))
            {
                // 终点那一格里是墙（指挥机器人去的点落在墙里、贴着堡垒外墙——2026-12-19 查出：遗迹上进攻方的机器人朝外墙去，终点在墙里，
                // 这张场整张都是“到不了”，它们就直着走、顶在残墙上不动）：从它周围最近的一圈能走的格子起算，走到墙跟前为止。
                // 终点在深水里、陡坡上的照旧算到不了（单位直着走过去，归档里的“跌下悬崖”“走到深水边停住”靠的是这个）
                for (int r = 1; r <= NearGoalCells && tail == 0; r++)
                    for (int dz = -r; dz <= r; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                            int x = cx + dx, z = cz + dz;
                            if ((uint)x >= (uint)N || (uint)z >= (uint)N || !t.NavOpen(x, z)) continue;
                            Dist[z * N + x] = 0; queue[tail++] = z * N + x;
                        }
            }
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
