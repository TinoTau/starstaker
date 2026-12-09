// P1g 地貌：单机产区原型（ZoneTestApp、ZonePve）用的地图。
// 地图的生成已经搬进模拟核心（packages/com.starstaker.sim/Runtime/Landform.cs：Terrain.LoadLandform），这里只是一层薄薄的转接：
// 向核心要一张地形，再换算成原型习惯的坐标（原点在地图中心）。所有尺寸与数值都来自核心的规则集，这里不再有自己的一份。
using System.Collections.Generic;
using UnityEngine;
using Landform = StarStaker.Sim.Landform;
using MatchParams = StarStaker.Sim.MatchParams;
using MatchRuleSet = StarStaker.Sim.MatchRuleSet;
using SimTerrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed class ZoneLandform
    {
        // 数值的唯一定义在核心的规则集（pve-zone）里；这里只是把原型用到的几个取出来
        static readonly MatchRuleSet Rules = MatchRuleSet.Create("pve-zone");
        public static readonly float Cell = Rules.Land.CellSize;
        public static readonly float NoWater = SimTerrain.NoWater;
        public static readonly float PlateauH = Rules.Land.CanyonPlateauHeight;   // 峡谷崖顶高度
        public static readonly float RuinCeiling = MatchRuleSet.OctagonCeiling;   // 遗迹限高：与八角笼天花板一致（WLD-23）
        public static readonly float ShallowDepth = Rules.ShallowWaterDepth, DeepDepth = Rules.DeepWaterDepth; // 水深超过前者算涉水，超过后者过不去（WLD-87）

        public Landform Kind;
        public float Size;
        public int N;                // 每边的格子数；高度存在 (N+1)×(N+1) 个顶点上
        public float[] H;            // 核心地形的高度数组本身（Terrain.H），不是副本
        public bool[] Quick;         // 流沙（按顶点；由核心按格子记的地表种类换算）
        public float Ceiling;        // 0 为没有限高
        public Vector2 Spawn;
        public Vector2 RoofHole;     // 遗迹：第 10 分钟顶部破裂的位置
        public readonly List<Vector3> NatMin = new List<Vector3>(), NatMax = new List<Vector3>(); // 天然障碍：不能拆（WLD-88）

        SimTerrain terrain;          // 核心生成的地形；坐标从 0 到 Size
        float half;

        /// <summary>当前水面高度；群岛的潮汐与峡谷的暴雨会改它。读写的都是核心地形的水位。</summary>
        public float Water
        {
            get { return terrain == null ? NoWater : terrain.WaterLevel; }
            set { if (terrain != null) terrain.SetWaterLevel(value); }
        }

        public int CurveCount { get { return terrain == null ? 0 : terrain.CurveCount; } }

        /// <summary>第 i 条曲线（河流、流沙带、峡谷的中线）在 x 处的 z。</summary>
        public float Curve(int i, float x) { return terrain.Curve(i, x + half) - half; }

        public void Generate(Landform kind, float size, int seed)
        {
            Kind = kind; Size = size; half = size * 0.5f;
            // 规则集只用来取数值（坡度、水深、地貌形状、限高）；地图的边长由原型自己选
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Landform = kind, TerrainSeed = seed });
            terrain = new SimTerrain(size);
            terrain.ApplyRules(rules);
            terrain.LoadLandform(kind, seed, rules.Land);
            N = terrain.HN;
            H = terrain.H;
            Quick = new bool[(N + 1) * (N + 1)];
            for (int iz = 0; iz <= N; iz++)
                for (int ix = 0; ix <= N; ix++)
                    Quick[iz * (N + 1) + ix] = terrain.Quicksand(Mathf.Min(ix * Cell, size - 0.01f), Mathf.Min(iz * Cell, size - 0.01f));
            Ceiling = rules.Ceiling < rules.Land.FlightCeiling ? rules.Ceiling : 0f; // 只有带限高的地貌（遗迹）才有天花板
            Spawn = new Vector2(terrain.Spawn.X - half, terrain.Spawn.Z - half);
            RoofHole = new Vector2(terrain.RoofHole.X - half, terrain.RoofHole.Z - half);
            NatMin.Clear(); NatMax.Clear();
            for (int i = 0; i < terrain.Obstacles.Length; i++)
            {
                var ob = terrain.Obstacles[i];
                NatMin.Add(new Vector3(ob.MinX - half, ob.Bottom, ob.MinZ - half));
                NatMax.Add(new Vector3(ob.MaxX - half, ob.Top, ob.MaxZ - half));
            }
        }

        public float HeightAt(float x, float z) { return terrain == null ? 0f : terrain.FieldHeight(x + half, z + half); }

        public bool QuickAt(float x, float z) { return terrain != null && terrain.Quicksand(x + half, z + half); }

        /// <summary>离 (x,z) 最近的那条峡谷。</summary>
        public int NearestCurve(float x, float z) { return terrain.NearestCurve(x + half, z + half); }

        /// <summary>群岛的潮位（WLD-116）：开局涨潮，第 5 分钟转退潮，第 10 分钟露出陆路并保持 3 分钟，之后重新隔断。数值在核心的 LandformRules 里。</summary>
        public static float TideAt(float t) { return Rules.Land.TideLevel(t); }
    }
}
