// 产区地貌（WLD-74 至 WLD-101、WLD-89）：由（地貌、边长、种子）确定性地生成高度场、水位、流沙、天然障碍。
// 服务器与客户端各自调用这同一段代码，得到逐位相同的地形，所以不需要传输高度数据。
// 只用核心自己的随机数（Rng）与自己的噪声、正弦（加减乘与取整），不依赖任何平台的数学库。
// 坐标与 Terrain、Simulation 相同：X、Z 从 0 到边长。形状数值全部在 LandformRules 里（都是占位，不是规则）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>地貌的种类（WLD-74 起）。Flat 是没有起伏的测试场。数值写进握手，不要改次序。</summary>
    public enum Landform : byte { Flat = 0, Plain = 1, Desert = 2, Canyon = 3, Archipelago = 4, Ruins = 5, Yard = 6 /* 载具试验场（ARC-R229），不是产区的地貌 */ }

    /// <summary>地貌的形状数值。全部是占位（PVE-37：先做出完整的一版，再调）；改这里的数，地图跟着变。</summary>
    public sealed class LandformRules
    {
        public float CellSize = 4f;               // 高度场格子的边长（米）；高度存在格子的顶点上
        public float FlightCeiling = 40f;         // 没有限高的地貌里，脚底最高能到的高度（米，绝对高度）：比最高的地面（峡谷崖顶 24 米）高出一截
        // ---- 曲线（河流、流沙带、峡谷的中线）：两个正弦叠加 ----
        public float CurveAmp1Frac = 0.06f, CurveAmp2Frac = 0.03f;     // 两个正弦的振幅，占边长的比例
        public float CurveWave1Frac = 0.9f, CurveWave2Frac = 0.37f;    // 两个正弦的波长，占边长的比例
        public float BandOffsetMinFrac = 0.20f, BandOffsetRangeFrac = 0.10f; // 平原的河、沙漠的流沙带离地图中线多远（占边长的比例：最小值与随机范围）
        // ---- 河（平原的河与峡谷底的河共用；WLD-74、79、87）----
        public float RiverBankSlopeWidth = 2f;    // 河岸到河床的斜坡宽度
        public float RiverFordBed = -0.5f;        // 浅滩的河床高度：水深 0.5 米，可涉水
        public float RiverDeepBed = -2.5f;        // 深水段河心的河床高度
        public float RiverShoulderBed = -1.5f;    // 深水段靠岸处的河床高度：河床从河心向两岸逐渐变浅（落水的人只能往回走，见 Terrain.MoveBlocked）
        // ---- 平原（WLD-74）----
        public float PlainHillBase = 0.5f, PlainHillHeight = 7f;       // 山丘：最低处与起伏的幅度
        public float PlainHillNoiseScale = 0.012f;                     // 山丘噪声的空间频率（每米）
        public float PlainHillSharpness = 1f;     // 0：噪声原样；1：噪声的 1.5 次方（山丘更尖、平地更多）
        public float PlainRiverHalfWidth = 7f, PlainRiverBankHeight = 0.4f, PlainRiverBankBlend = 20f; // 河的半宽、河岸高度、河岸到山丘的过渡宽度
        public float PlainFordWavelength = 110f, PlainFordThreshold = 0.55f; // 浅滩沿河的分布：正弦超过阈值的那一段是浅滩（约每 110 米一处，宽约 35 米）
        // ---- 沙漠（WLD-75、85）----
        public float DesertDuneBase = 0.8f, DesertDuneHeight = 3f, DesertDuneNoiseScale = 0.02f;
        public float DesertPlateauHeight = 12f, DesertPlateauNoiseScale = 0.008f, DesertPlateauNoiseOffset = 300f;
        public float DesertPlateauThreshold = 0.62f, DesertPlateauEdge = 0.12f;  // 高地：噪声超过阈值的地方；边缘的过渡
        public float DesertPlateauClearOfBand = 30f, DesertPlateauBandBlend = 20f; // 高地离流沙带至少这么远，再经这么宽过渡到全高
        public float QuickHalfWidth = 18f, QuickHeight = 0.3f, QuickEdgeBlend = 12f; // 流沙带：半宽、带内高度、带边到沙丘的过渡
        // ---- 峡谷（WLD-78、79、80、86）----
        public float CanyonPlateauHeight = 24f, CanyonFloorHeight = 0.5f, CanyonFloorHalfWidth = 18f;
        public float CanyonWallWidth = 8f;        // 崖壁的水平宽度（24 米高差挤在 8 米里：走不上去）
        public float CanyonRampWallWidth = 56f, CanyonRampHalfLength = 20f, CanyonRampEdgeBlend = 8f, CanyonRampOffsetFrac = 0.22f; // 每条峡谷一处缓坡：坡的水平宽度、沿峡谷的半长（含两侧过渡）、两侧过渡回崖壁的宽度、离地图中线的距离
        public float CanyonThreeFromSize = 512f;  // 边长不小于它时三条峡谷，否则两条
        public float CanyonOffsetTwoFrac = 0.25f, CanyonOffsetThreeFrac = 0.30f; // 两条、三条峡谷时各条离地图中线的距离
        public float CanyonRiverHalfWidth = 5f, CanyonFordWavelength = 90f, CanyonFordThreshold = 0.3f;
        public float CanyonBridgeOffsetFrac = 0.12f, CanyonBridgeHalfWidth = 4f, CanyonBridgeThickness = 3f; // 天然石桥：位置、半宽、厚度；顶面与崖顶齐平
        public float CanyonBridgeOverhang = 16f;  // 石桥两端搭在崖顶上的长度（超出崖壁之外）
        public float CanyonFloorBandFrac = 0.25f, CanyonPlateauBandFrac = 0.75f; // 脚底低于（高于）崖高的这个比例算“谷底”（“崖顶”）：两者之间的地面单位不能互相攻击（WLD-80）
        // ---- 群岛（WLD-90、116）----
        public float SeaBed = -5f;
        public int IslandsSmall = 5, IslandsLarge = 7; public float IslandsLargeFromSize = 512f;
        public float MainIslandRadiusFrac = 0.16f, IslandRadiusMinFrac = 0.08f, IslandRadiusRangeFrac = 0.06f;
        public float IslandPeak = 8f, IslandFalloff = 13f;             // 岛心高度；到岛的半径处下降这么多
        public int IslandPlacementTries = 12; public float IslandSpreadFrac = 0.78f; // 每个岛试这么多个位置取最远的；位置范围占半边长的比例
        public float RidgeTop = -2f, RidgeDrop = 3f, RidgeHalfWidth = 14f; // 连接各岛的水下沙脊：脊顶高度、到脊边下降多少、半宽
        public float SeaNoiseScale = 0.05f, SeaNoiseAmp = 0.6f;
        // 潮位（WLD-116）：开局涨潮，到 TideTurnSec 转退潮，到 TideLowSec 露出陆路并保持 TideHoldSec，再用 TideReturnSec 回到 0。第 5 步的模拟按它调水位。
        public float TideHigh = 2.5f, TideLow = -3.2f, TideTurnSec = 300f, TideLowSec = 600f, TideHoldSec = 180f, TideReturnSec = 60f;
        // ---- 遗迹（WLD-23、94、98）----
        // 载具试验场（ARC-R229）：平地（高 0），水面在地面以下一点；一块池塘，浅的一边能蹚水、深的一边不能（WLD-87），地面载具都不能下水（WLD-59）。占位，为了试验
        public float YardWaterLevel = -0.3f, YardShallowBed = -0.8f, YardDeepBed = -2.5f;
        public float YardPondMinX = 64f, YardPondMaxX = 88f, YardPondMinZ = 36f, YardPondMaxZ = 64f, YardPondShallowToZ = 48f;   // 池塘的范围；z 小于 YardPondShallowToZ 的一边是浅的
        public float YardSpawnX = 10f;   // 出生点离西边多远（南北居中）
        public float RuinGroundNoiseAmp = 0.3f, RuinGroundNoiseScale = 0.03f;
        public float RuinRowSpacing = 48f, RuinRowInset = 24f;         // 残墙一排排的间距；第一排离地图边缘多远
        public float RuinWallThickness = 4f, RuinWallHeight = 8f;      // 墙厚；墙高（高过限高，飞不过去）
        public float RuinWallLenMin = 12f, RuinWallLenRange = 20f, RuinGapMin = 8f, RuinGapRange = 8f; // 每段墙与每个缺口的长度：最小值与随机范围
        public float RuinSkipChance = 0.25f;      // 一段墙整段缺失的概率
        public float RuinEdgeStart = 8f, RuinEdgeEnd = 12f;            // 墙从离边缘多远开始；离另一边多远就不再起新墙
        public float RuinSpawnClear = 22f;        // 出生点（地图中心）周围这么大的范围不放墙
        public float RuinRoofHoleSpreadFrac = 0.5f; // 第 10 分钟顶部破裂的位置：离中心不超过半边长的这个比例

        /// <summary>群岛在对局第 t 秒的潮位（WLD-116）。</summary>
        public float TideLevel(float t)
        {
            if (t <= 0f) return 0f;
            if (t < TideTurnSec) return TideHigh * (t / TideTurnSec);
            if (t < TideLowSec) return TideHigh + (TideLow - TideHigh) * ((t - TideTurnSec) / (TideLowSec - TideTurnSec));
            if (t < TideLowSec + TideHoldSec) return TideLow;
            if (t < TideLowSec + TideHoldSec + TideReturnSec) return TideLow * (1f - (t - TideLowSec - TideHoldSec) / TideReturnSec);
            return 0f;
        }
    }

    public sealed partial class Terrain
    {
        /// <summary>天然障碍（WLD-88：不能拆）：一个长方体。碰撞与视线查的是它盖住的格子（石桥是顶棚格，残墙是掩体格）；这张表给画面用。</summary>
        public struct Obstacle { public float MinX, MinZ, MaxX, MaxZ, Bottom, Top; }

        public Landform Landform;
        public Vec2 Spawn;                 // 这张地图的出生点
        public Vec2 RoofHole;              // 遗迹：第 10 分钟顶部破裂的位置（WLD-117）
        public Obstacle[] Obstacles = new Obstacle[0];
        public Vec2[] Islands = new Vec2[0];
        public float[] IslandRadius = new float[0];
        public int CurveCount { get { return layout == null ? 0 : layout.CurveCount; } }
        LandLayout layout;

        /// <summary>第 i 条曲线（河流、流沙带、峡谷的中线）在 x 处的 z。</summary>
        public float Curve(int i, float x) { return layout.Curve(i, x); }

        /// <summary>离 (x,z) 最近的那条曲线。</summary>
        public int NearestCurve(float x, float z)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < CurveCount; i++)
            {
                float d = Math.Abs(z - Curve(i, x));
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ---------- 确定性的数学：只用加减乘、取整与平方根 ----------
        const float TwoPi = 6.28318548f;

        /// <summary>正弦的近似（误差约千分之一）：地图上的曲线只需要“波浪形”，不需要精确的正弦；这样各平台算出来逐位相同。</summary>
        public static float Wave(float rad)
        {
            float t = rad * (1f / TwoPi);
            t -= (float)Math.Floor(t);                    // 一个周期映射到 [0,1)
            float a = t * 2f, s;
            if (a < 1f) s = 4f * a * (1f - a); else { a -= 1f; s = -4f * a * (1f - a); }
            return s * (0.775f + 0.225f * Math.Abs(s));
        }

        static float Smooth(float t) { if (t <= 0f) return 0f; if (t >= 1f) return 1f; return t * t * (3f - 2f * t); }
        static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        static float Lattice(int x, int z, uint seed)
        {
            uint h = (uint)x * 0x8DA6B343u ^ (uint)z * 0xD8163841u ^ seed * 0xCB1AB31Fu;
            h ^= h >> 13; h *= 0x5BD1E995u; h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12;
            return (h & 0xFFFFFF) / 16777216f;
        }

        static float ValueNoise(float x, float z, uint seed)
        {
            float fx = (float)Math.Floor(x), fz = (float)Math.Floor(z);
            int ix = (int)fx, iz = (int)fz;
            float tx = x - fx, tz = z - fz;
            tx = tx * tx * (3f - 2f * tx); tz = tz * tz * (3f - 2f * tz);
            float a = Lerp(Lattice(ix, iz, seed), Lattice(ix + 1, iz, seed), tx);
            float b = Lerp(Lattice(ix, iz + 1, seed), Lattice(ix + 1, iz + 1, seed), tx);
            return Lerp(a, b, tz);
        }

        /// <summary>平滑的噪声，取值 0 到 1（两层值噪声叠加）。同样的输入在任何平台上结果逐位相同。</summary>
        public static float Noise(float x, float z, uint seed)
        {
            return (ValueNoise(x, z, seed) * 2f + ValueNoise(x * 2f + 37.5f, z * 2f + 11.25f, seed ^ 0x9E3779B9u)) * (1f / 3f);
        }

        /// <summary>地图的骨架：曲线、岛屿、出生点。由种子算出，不需要生成整张高度场，所以规则集也能用它取出生点。</summary>
        sealed class LandLayout
        {
            public int CurveCount;
            public readonly float[] Off = new float[3], A = new float[3], B = new float[3], F1 = new float[3], F2 = new float[3], P1 = new float[3], P2 = new float[3], Ford = new float[3];
            public Vec2[] Islands = new Vec2[0]; public float[] IslandR = new float[0];
            public Vec2 Spawn, RoofHole;
            public uint NoiseSeed;
            public Rng Rng;
            public float Curve(int i, float x) { return Off[i] + A[i] * Wave(x * F1[i] + P1[i]) + B[i] * Wave(x * F2[i] + P2[i]); }
        }

        static LandLayout MakeLayout(Landform kind, float size, int seed, LandformRules L)
        {
            var o = new LandLayout();
            var rng = new Rng(seed * 7919 + (int)kind * 31 + (int)size);
            o.Rng = rng;
            o.NoiseSeed = rng.NextU();
            float half = size * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                o.A[i] = size * L.CurveAmp1Frac; o.B[i] = size * L.CurveAmp2Frac;
                o.F1[i] = TwoPi / (size * L.CurveWave1Frac); o.F2[i] = TwoPi / (size * L.CurveWave2Frac);
                o.P1[i] = rng.Next01() * TwoPi; o.P2[i] = rng.Next01() * TwoPi; o.Ford[i] = rng.Next01() * TwoPi;
            }
            float side = (rng.NextU() & 1) == 0 ? -1f : 1f;
            o.Spawn = new Vec2(half, half);
            switch (kind)
            {
                case Landform.Plain:
                case Landform.Desert:
                    o.CurveCount = 1;
                    o.Off[0] = half + side * size * (L.BandOffsetMinFrac + L.BandOffsetRangeFrac * rng.Next01());
                    break;
                case Landform.Canyon:
                    o.CurveCount = size >= L.CanyonThreeFromSize ? 3 : 2;
                    if (o.CurveCount == 2) { o.Off[0] = half - size * L.CanyonOffsetTwoFrac; o.Off[1] = half + size * L.CanyonOffsetTwoFrac; }
                    else { o.Off[0] = half - size * L.CanyonOffsetThreeFrac; o.Off[1] = half; o.Off[2] = half + size * L.CanyonOffsetThreeFrac; }
                    o.Spawn = new Vec2(half, (o.Curve(0, half) + o.Curve(1, half)) * 0.5f); // 第一、二条峡谷之间的崖顶
                    break;
                case Landform.Archipelago:
                {
                    int count = size >= L.IslandsLargeFromSize ? L.IslandsLarge : L.IslandsSmall;
                    o.Islands = new Vec2[count]; o.IslandR = new float[count];
                    o.Islands[0] = new Vec2(half, half); o.IslandR[0] = size * L.MainIslandRadiusFrac;
                    for (int i = 1; i < count; i++)
                    {
                        Vec2 best = o.Islands[0]; float bestD = -1f;
                        for (int tries = 0; tries < L.IslandPlacementTries; tries++)
                        {
                            var p = new Vec2(half + (rng.Next01() * 2f - 1f) * half * L.IslandSpreadFrac, half + (rng.Next01() * 2f - 1f) * half * L.IslandSpreadFrac);
                            float d = float.MaxValue;
                            for (int j = 0; j < i; j++) d = Math.Min(d, (p - o.Islands[j]).Len);
                            if (d > bestD) { bestD = d; best = p; }
                        }
                        o.Islands[i] = best; o.IslandR[i] = size * (L.IslandRadiusMinFrac + L.IslandRadiusRangeFrac * rng.Next01());
                    }
                    break;
                }
                case Landform.Yard:
                    o.Spawn = new Vec2(L.YardSpawnX, half);
                    break;
                case Landform.Ruins:
                    o.RoofHole = new Vec2(half + (rng.Next01() * 2f - 1f) * half * L.RuinRoofHoleSpreadFrac, half + (rng.Next01() * 2f - 1f) * half * L.RuinRoofHoleSpreadFrac);
                    break;
            }
            return o;
        }

        /// <summary>这张地图的出生点（不生成高度场）。规则集用它给阵营定出生点。</summary>
        public static Vec2 LandformSpawn(Landform kind, float size, int seed, LandformRules L) { return MakeLayout(kind, size, seed, L).Spawn; }

        /// <summary>河床：浅滩是平的；深水段从河心向两岸逐渐变浅；最靠岸的一段斜坡接到岸上。d 是到河心的距离。</summary>
        static float RiverBed(float d, float halfWidth, bool ford, float bank, LandformRules L)
        {
            float inner = halfWidth - L.RiverBankSlopeWidth;
            float t = d / inner; if (t > 1f) t = 1f;
            float bed = ford ? L.RiverFordBed : Lerp(L.RiverDeepBed, L.RiverShoulderBed, t);
            return Lerp(bed, bank, Smooth((d - inner) / L.RiverBankSlopeWidth));
        }

        static float SegDist(Vec2 p, Vec2 a, Vec2 b)
        {
            Vec2 ab = b - a;
            float t = Vec2.Dot(p - a, ab) / Math.Max(1e-4f, ab.LenSq);
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return (p - (a + ab * t)).Len;
        }

        static float RoundTo(float v, float step) { return (float)Math.Floor(v / step + 0.5f) * step; }

        /// <summary>
        /// 按规则集造出产区的地形：地貌生成的高度场；开了 PvE 对局的，或者能从外面闯进建筑的内部世界的（在产区里闲逛做安保测试，ARC-R216），
        /// 再在出生点放一座堡垒。模拟与客户端都只调这一个函数，所以两边逐位相同。
        /// </summary>
        public void LoadZone(MatchRuleSet rules)
        {
            LoadLandform(rules.Landform, rules.TerrainSeed, rules.Land);
            if (rules.HasFortress && Forts.IsNone(rules.Pve.Fort.Layout)) PlaceNoFortress(Spawn);   // 产区里还没有堡垒（ARC-R320）
            else if (rules.HasFortress && Forts.IsZone(rules.Pve.Fort.Layout)) PlaceZoneFortress(Forts.Blueprint(rules.Pve.Fort.Layout), rules.Pve.Fort);   // 产区里立着的那一座（ARC-R316）
            else if (rules.HasFortress) PlaceFortress(Spawn, rules.Pve.Fort);
            if (rules.Squad.Active) LoadSquadGround(rules);
            PlaceShip(rules);   // 坐运输船来的玩法：船停在哪（Terrain.Landing.cs）
            if (rules.Pve.Ship) { ShipSafeRadius = rules.Pve.ShipSafeRadius; ShipSafeFaction = rules.Pve.Defenders; }   // 守方运输船周围的安全区（TPL-R23）
        }

        /// <summary>
        /// 按（地貌、种子）重建这张地形：高度场、水位、流沙、天然障碍、出生点。就地改写，Version 递增。
        /// 同样的（地貌、边长、种子、形状数值）在任何地方生成的结果逐位相同（WLD-89）。
        /// </summary>
        public void LoadLandform(Landform kind, int seed, LandformRules L)
        {
            for (int r = 0; r < RoomCount; r++) if (ShapeOf(r).Shell) throw new InvalidOperationException("landforms are generated on flat ground only (room " + r + " is curved)");
            Array.Clear(solid, 0, solid.Length);
            Landform = kind;
            Cell = L.CellSize; invCell = 1f / Cell;
            HN = (int)Math.Floor(Size / Cell + 0.5f);
            H = new float[(HN + 1) * (HN + 1)];
            Surface = new byte[HN * HN];
            WaterLevel = NoWater;
            BandLowBelow = float.NegativeInfinity; BandHighAbove = float.PositiveInfinity;
            var obstacles = new List<Obstacle>();
            layout = MakeLayout(kind, Size, seed, L);
            var lay = layout; var rng = lay.Rng; uint ns = lay.NoiseSeed;
            Spawn = lay.Spawn; RoofHole = lay.RoofHole; Islands = lay.Islands; IslandRadius = lay.IslandR;
            float size = Size, half = size * 0.5f;
            if (kind == Landform.Plain || kind == Landform.Canyon || kind == Landform.Archipelago) WaterLevel = 0f;
            if (kind == Landform.Yard) WaterLevel = L.YardWaterLevel;

            for (int iz = 0; iz <= HN; iz++)
                for (int ix = 0; ix <= HN; ix++)
                {
                    float x = ix * Cell, z = iz * Cell;
                    float h = 0f;
                    switch (kind)
                    {
                        case Landform.Plain:
                        {
                            // 带山丘的起伏（WLD-74），一条河作屏障：深的过不去，浅滩可涉水（WLD-87）
                            float n = Noise(x * L.PlainHillNoiseScale, z * L.PlainHillNoiseScale, ns);
                            float hill = L.PlainHillBase + L.PlainHillHeight * Lerp(n, n * (float)Math.Sqrt(n), L.PlainHillSharpness);
                            float d = Math.Abs(z - lay.Curve(0, x));
                            h = Lerp(L.PlainRiverBankHeight, hill, Smooth((d - L.PlainRiverHalfWidth) / L.PlainRiverBankBlend));
                            if (d < L.PlainRiverHalfWidth)
                                h = RiverBed(d, L.PlainRiverHalfWidth, Wave(x * TwoPi / L.PlainFordWavelength + lay.Ford[0]) > L.PlainFordThreshold, L.PlainRiverBankHeight, L);
                            break;
                        }
                        case Landform.Desert:
                        {
                            // 沙丘、高地（WLD-75），一条横贯地图的流沙带（WLD-85）
                            float d = Math.Abs(z - lay.Curve(0, x));
                            float dune = L.DesertDuneBase + L.DesertDuneHeight * Noise(x * L.DesertDuneNoiseScale, z * L.DesertDuneNoiseScale, ns);
                            float pn = Noise((x + L.DesertPlateauNoiseOffset) * L.DesertPlateauNoiseScale, (z + L.DesertPlateauNoiseOffset) * L.DesertPlateauNoiseScale, ns);
                            float mask = Smooth((pn - L.DesertPlateauThreshold) / L.DesertPlateauEdge) * Smooth((d - L.DesertPlateauClearOfBand) / L.DesertPlateauBandBlend);
                            h = dune + L.DesertPlateauHeight * mask;
                            if (d < L.QuickHalfWidth) h = L.QuickHeight;
                            else h = Lerp(L.QuickHeight, h, Smooth((d - L.QuickHalfWidth) / L.QuickEdgeBlend));
                            break;
                        }
                        case Landform.Canyon:
                        {
                            // 峡谷群（WLD-78）：崖顶是高原，谷底是河流或石滩（WLD-79）；每条峡谷有一处缓坡可以上下
                            float t = 1f, bed = 0f; bool river = false;
                            for (int i = 0; i < lay.CurveCount; i++)
                            {
                                float d = Math.Abs(z - lay.Curve(i, x));
                                float rampX = half + (i % 2 == 0 ? -1f : 1f) * size * L.CanyonRampOffsetFrac;
                                float wall = Lerp(L.CanyonWallWidth, L.CanyonRampWallWidth, Smooth((L.CanyonRampHalfLength - Math.Abs(x - rampX)) / L.CanyonRampEdgeBlend));
                                t = Math.Min(t, Smooth((d - L.CanyonFloorHalfWidth) / wall));
                                if (d < L.CanyonRiverHalfWidth)
                                {
                                    river = true;
                                    bed = RiverBed(d, L.CanyonRiverHalfWidth, Wave(x * TwoPi / L.CanyonFordWavelength + lay.Ford[i]) > L.CanyonFordThreshold, L.CanyonFloorHeight, L);
                                }
                            }
                            h = river ? bed : L.CanyonFloorHeight + (L.CanyonPlateauHeight - L.CanyonFloorHeight) * t;
                            break;
                        }
                        case Landform.Archipelago:
                        {
                            // 岛屿加海底的沙脊：退到最低潮时沙脊露出水面，岛与岛之间出现陆路（WLD-116）
                            h = L.SeaBed;
                            var p = new Vec2(x, z);
                            for (int i = 0; i < lay.Islands.Length; i++)
                            {
                                float q = (p - lay.Islands[i]).Len / lay.IslandR[i];
                                h = Math.Max(h, L.IslandPeak - L.IslandFalloff * q * q);
                            }
                            for (int i = 0; i + 1 < lay.Islands.Length; i++)
                                h = Math.Max(h, L.RidgeTop - L.RidgeDrop * Smooth(SegDist(p, lay.Islands[i], lay.Islands[i + 1]) / L.RidgeHalfWidth));
                            h += (Noise(x * L.SeaNoiseScale, z * L.SeaNoiseScale, ns) - 0.5f) * L.SeaNoiseAmp;
                            break;
                        }
                        case Landform.Yard:
                            // 池塘：范围里面是池底（浅的一边、深的一边），外面是平地；边上的斜坡由格子插值出来
                            if (x > L.YardPondMinX && x < L.YardPondMaxX && z > L.YardPondMinZ && z < L.YardPondMaxZ) h = z < L.YardPondShallowToZ ? L.YardShallowBed : L.YardDeepBed;
                            break;
                        case Landform.Ruins:
                            h = L.RuinGroundNoiseAmp * Noise(x * L.RuinGroundNoiseScale, z * L.RuinGroundNoiseScale, ns);
                            break;
                    }
                    H[iz * (HN + 1) + ix] = h;
                }

            if (kind == Landform.Desert)
                for (int cz = 0; cz < HN; cz++)
                    for (int cx = 0; cx < HN; cx++)
                        if (Math.Abs((cz + 0.5f) * Cell - lay.Curve(0, (cx + 0.5f) * Cell)) < L.QuickHalfWidth) Surface[cz * HN + cx] = SurfaceQuicksand;

            if (kind == Landform.Canyon)
            {
                float rise = L.CanyonPlateauHeight - L.CanyonFloorHeight;
                BandLowBelow = L.CanyonFloorHeight + rise * L.CanyonFloorBandFrac;
                BandHighAbove = L.CanyonFloorHeight + rise * L.CanyonPlateauBandFrac;
                // 狭长的岩石桥（WLD-78）：横跨峡谷，顶面与崖顶齐平，下面能通行。用顶棚格表示（一块悬空的板）
                RoofBottom = L.CanyonPlateauHeight - L.CanyonBridgeThickness; RoofTop = L.CanyonPlateauHeight;
                for (int i = 0; i < lay.CurveCount; i++)
                {
                    float xb = RoundTo(half + (i % 2 == 0 ? 1f : -1f) * size * L.CanyonBridgeOffsetFrac, Cell);
                    float z0 = RoundTo(lay.Curve(i, xb), 1f), span = L.CanyonFloorHalfWidth + L.CanyonBridgeOverhang;
                    var ob = new Obstacle { MinX = xb - L.CanyonBridgeHalfWidth, MaxX = xb + L.CanyonBridgeHalfWidth, MinZ = z0 - span, MaxZ = z0 + span, Bottom = RoofBottom, Top = RoofTop };
                    obstacles.Add(ob); Stamp(ob, 3);
                }
            }

            if (kind == Landform.Ruins)
            {
                // 遗迹：一排排残墙，墙有缺口（WLD-98），不能拆（WLD-88）。用掩体格表示，墙高是这张地形的掩体高度
                CoverHeight = L.RuinWallHeight;
                float ht = L.RuinWallThickness * 0.5f;
                for (int axis = 0; axis < 2; axis++)
                    for (float line = L.RuinRowInset; line <= size - L.RuinRowInset + 0.01f; line += L.RuinRowSpacing)
                    {
                        float t = L.RuinEdgeStart;
                        while (t < size - L.RuinEdgeEnd)
                        {
                            float len = RoundTo(L.RuinWallLenMin + rng.Next01() * L.RuinWallLenRange, Cell);
                            float gap = RoundTo(L.RuinGapMin + rng.Next01() * L.RuinGapRange, Cell);
                            float t1 = Math.Min(t + len, size - L.RuinEdgeStart);
                            bool skip = rng.Next01() < L.RuinSkipChance;
                            bool centre = Math.Abs(line - half) < L.RuinSpawnClear && t < half + L.RuinSpawnClear && t1 > half - L.RuinSpawnClear; // 出生点周围留空
                            if (!skip && !centre)
                            {
                                var ob = axis == 0 ? new Obstacle { MinX = t, MaxX = t1, MinZ = line - ht, MaxZ = line + ht, Bottom = 0f, Top = L.RuinWallHeight }
                                                   : new Obstacle { MinX = line - ht, MaxX = line + ht, MinZ = t, MaxZ = t1, Bottom = 0f, Top = L.RuinWallHeight };
                                obstacles.Add(ob); Stamp(ob, 1);
                            }
                            t = t1 + gap;
                        }
                    }
            }
            Obstacles = obstacles.ToArray();
            Version++;
        }

        /// <summary>
        /// 把这张地形变成左右对称的（SQD-13，用户 2026-12-11：“随机地貌随机地形生成半张地图，然后生成对称的另一半”）：留下 X 较小的那一半，
        /// 另一半是它沿场地中线翻过去的样子——高度、地表、墙与掩体、天然障碍都翻。两方的出生点左右各一个时，两边的地形完全一样。
        /// 用“翻”而不是“转半圈”：翻过去的两半在中线上高度相接，转半圈的话中线两侧的高度对不上，会多出一道断崖。
        /// </summary>
        public void MirrorLeftToRight()
        {
            if (H != null)
            {
                int w = HN + 1;
                for (int iz = 0; iz <= HN; iz++)
                    for (int ix = HN / 2 + 1; ix <= HN; ix++) H[iz * w + ix] = H[iz * w + (HN - ix)];
                for (int cz = 0; cz < HN; cz++)
                    for (int cx = (HN + 1) / 2; cx < HN; cx++) Surface[cz * HN + cx] = Surface[cz * HN + (HN - 1 - cx)];
            }
            for (int z = 0; z < N; z++)
                for (int x = (N + 1) / 2; x < N; x++) solid[z * N + x] = solid[z * N + (N - 1 - x)];
            if (Obstacles != null && Obstacles.Length > 0)
            {
                float half = Size * 0.5f;
                var list = new List<Obstacle>();
                for (int k = 0; k < Obstacles.Length; k++)
                {
                    var o = Obstacles[k];
                    if (o.MinX >= half) continue;                      // 整个在右半边：被翻过来的盖掉了
                    if (o.MaxX > half) o.MaxX = half;                  // 跨着中线的：只留左半截
                    list.Add(o);
                    var m = o; m.MinX = Size - o.MaxX; m.MaxX = Size - o.MinX;
                    list.Add(m);
                }
                Obstacles = list.ToArray();
            }
            Version++;
        }

        /// <summary>把一个天然障碍盖住的 1 米格子记成 kind（1 掩体，3 顶棚）。</summary>
        void Stamp(Obstacle o, byte kind)
        {
            int x0 = (int)Math.Floor(o.MinX), x1 = (int)Math.Ceiling(o.MaxX) - 1, z0 = (int)Math.Floor(o.MinZ), z1 = (int)Math.Ceiling(o.MaxZ) - 1;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if ((uint)x < (uint)N && (uint)z < (uint)N) solid[z * N + x] = kind;
        }
    }
}
