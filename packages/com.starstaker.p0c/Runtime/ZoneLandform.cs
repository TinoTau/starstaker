// P1g 地貌：由种子生成一张产区地图（WLD-74 至 WLD-98、WLD-89）。只有地形本身，不含怪物与战斗。
// 这里所有的尺寸（山丘高度、河宽、流沙带宽、崖高、岛屿大小、遗迹墙的排布）都是占位，不是规则。
using System.Collections.Generic;
using UnityEngine;

namespace StarStaker.P0c
{
    public enum Landform { Flat, Plain, Desert, Canyon, Archipelago, Ruins }

    public sealed class ZoneLandform
    {
        public const float Cell = 4f;
        public const float NoWater = -1000f;
        public const float PlateauH = 24f;        // 峡谷崖顶高度（占位）
        public const float CanyonFloorHalf = 18f; // 谷底半宽（占位）
        public const float RiverHalf = 7f;        // 平原河流半宽（占位）
        public const float CanyonRiverHalf = 5f;
        public const float QuickHalf = 18f;       // 流沙带半宽（占位）
        public const float RuinCeiling = 5.61f;   // 遗迹限高：与八角笼天花板一致（WLD-23）
        public const float ShallowDepth = 0.15f, DeepDepth = 0.8f; // 水深超过前者算涉水，超过后者过不去（WLD-87）

        public Landform Kind;
        public float Size;
        public int N;                // 每边的格子数；高度存在 (N+1)×(N+1) 个顶点上
        public float[] H;
        public bool[] Quick;         // 流沙
        public float Water = NoWater; // 当前水面高度；群岛的潮汐与峡谷的暴雨会改它
        public float Ceiling;        // 0 为没有限高
        public Vector2 Spawn;
        public Vector2 RoofHole;     // 遗迹：第 10 分钟顶部破裂的位置
        public readonly List<Vector3> NatMin = new List<Vector3>(), NatMax = new List<Vector3>(); // 天然障碍：不能拆（WLD-88）
        public int CurveCount;
        public Vector2[] Islands = new Vector2[0];
        public float[] IslandR = new float[0];

        readonly float[] cOff = new float[3], cA = new float[3], cB = new float[3], cF1 = new float[3], cF2 = new float[3], cP1 = new float[3], cP2 = new float[3], cFord = new float[3];
        float ox, oz;

        /// <summary>第 i 条曲线（河流、流沙带、峡谷的中线）在 x 处的 z。</summary>
        public float Curve(int i, float x)
        {
            return cOff[i] + cA[i] * Mathf.Sin(x * cF1[i] + cP1[i]) + cB[i] * Mathf.Sin(x * cF2[i] + cP2[i]);
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }
        float Noise(float x, float z, float f) { return Mathf.PerlinNoise(x * f + ox, z * f + oz); }

        public void Generate(Landform kind, float size, int seed)
        {
            Kind = kind; Size = size;
            N = Mathf.RoundToInt(size / Cell);
            H = new float[(N + 1) * (N + 1)];
            Quick = new bool[(N + 1) * (N + 1)];
            NatMin.Clear(); NatMax.Clear();
            Water = NoWater; Ceiling = 0f; Spawn = Vector2.zero; CurveCount = 0;
            Islands = new Vector2[0]; IslandR = new float[0];
            var rng = new System.Random(seed * 7919 + (int)kind * 31 + (int)size);
            ox = (float)rng.NextDouble() * 500f; oz = (float)rng.NextDouble() * 500f;
            float half = size * 0.5f;

            for (int i = 0; i < 3; i++)
            {
                cA[i] = size * 0.06f; cB[i] = size * 0.03f;
                cF1[i] = 6.2832f / (size * 0.9f); cF2[i] = 6.2832f / (size * 0.37f);
                cP1[i] = (float)rng.NextDouble() * 6.2832f; cP2[i] = (float)rng.NextDouble() * 6.2832f;
                cFord[i] = (float)rng.NextDouble() * 6.2832f;
            }
            float sideSign = rng.Next(2) == 0 ? -1f : 1f;
            if (kind == Landform.Plain || kind == Landform.Desert)
            {
                CurveCount = 1;
                cOff[0] = sideSign * size * (0.20f + 0.10f * (float)rng.NextDouble());
                if (kind == Landform.Plain) Water = 0f;
            }
            else if (kind == Landform.Canyon)
            {
                CurveCount = size >= 512f ? 3 : 2;
                if (CurveCount == 2) { cOff[0] = -size * 0.25f; cOff[1] = size * 0.25f; }
                else { cOff[0] = -size * 0.30f; cOff[1] = 0f; cOff[2] = size * 0.30f; }
                Spawn = new Vector2(0f, (Curve(0, 0f) + Curve(1, 0f)) * 0.5f);
                Water = 0f;
                for (int i = 0; i < CurveCount; i++)
                {
                    // 狭长的岩石桥（WLD-78）：横跨峡谷，顶面与崖顶齐平，下面能通行
                    float xb = Mathf.Round((i % 2 == 0 ? 1f : -1f) * size * 0.12f / Cell) * Cell;
                    float z0 = Curve(i, xb), span = CanyonFloorHalf + 8f + 3f;
                    NatMin.Add(new Vector3(xb - 4f, PlateauH - 3f, z0 - span));
                    NatMax.Add(new Vector3(xb + 4f, PlateauH + 0.3f, z0 + span));
                }
            }
            else if (kind == Landform.Archipelago)
            {
                Water = 0f;
                int count = size >= 512f ? 7 : 5;
                Islands = new Vector2[count]; IslandR = new float[count];
                Islands[0] = Vector2.zero; IslandR[0] = size * 0.16f;
                for (int i = 1; i < count; i++)
                {
                    Vector2 best = Vector2.zero; float bestD = -1f;
                    for (int tries = 0; tries < 12; tries++)
                    {
                        var p = new Vector2(((float)rng.NextDouble() * 2f - 1f) * half * 0.78f, ((float)rng.NextDouble() * 2f - 1f) * half * 0.78f);
                        float d = 1e9f;
                        for (int j = 0; j < i; j++) d = Mathf.Min(d, (p - Islands[j]).magnitude);
                        if (d > bestD) { bestD = d; best = p; }
                    }
                    Islands[i] = best; IslandR[i] = size * (0.08f + 0.06f * (float)rng.NextDouble());
                }
            }

            for (int iz = 0; iz <= N; iz++)
                for (int ix = 0; ix <= N; ix++)
                {
                    float x = -half + ix * Cell, z = -half + iz * Cell;
                    int k = iz * (N + 1) + ix;
                    float h = 0f;
                    switch (kind)
                    {
                        case Landform.Plain:
                        {
                            // 带山丘的起伏（WLD-74），一条河作屏障：深的过不去，浅滩可涉水（WLD-87）
                            float hill = 0.5f + 7f * Mathf.Pow(Noise(x, z, 0.012f), 1.5f);
                            float d = Mathf.Abs(z - Curve(0, x));
                            h = Mathf.Lerp(0.4f, hill, Smooth((d - RiverHalf) / 20f));
                            if (d < RiverHalf)
                            {
                                bool ford = Mathf.Sin(x * 6.2832f / 110f + cFord[0]) > 0.55f;
                                float bed = ford ? -0.5f : -2.5f;
                                h = Mathf.Lerp(bed, 0.4f, Smooth((d - (RiverHalf - 2f)) / 2f));
                            }
                            break;
                        }
                        case Landform.Desert:
                        {
                            // 沙丘、高地（WLD-75），一条横贯地图的流沙带（WLD-85）
                            float d = Mathf.Abs(z - Curve(0, x));
                            float dune = 0.8f + 3f * Noise(x, z, 0.02f);
                            float mask = Smooth((Noise(x + 300f, z + 300f, 0.008f) - 0.55f) / 0.12f) * Smooth((d - 30f) / 20f);
                            h = dune + 12f * mask;
                            if (d < QuickHalf) { h = 0.3f; Quick[k] = true; }
                            else h = Mathf.Lerp(0.3f, h, Smooth((d - QuickHalf) / 12f));
                            break;
                        }
                        case Landform.Canyon:
                        {
                            // 峡谷群（WLD-78）：崖顶是高原，谷底是河流或石滩（WLD-79）；每条峡谷有一处缓坡可以上下
                            float t = 1f; float bed = 1000f;
                            for (int i = 0; i < CurveCount; i++)
                            {
                                float d = Mathf.Abs(z - Curve(i, x));
                                float rampX = (i % 2 == 0 ? -1f : 1f) * size * 0.22f;
                                float wall = Mathf.Lerp(8f, 56f, Smooth(1f - Mathf.Abs(x - rampX) / 20f));
                                t = Mathf.Min(t, Smooth((d - CanyonFloorHalf) / wall));
                                if (d < CanyonRiverHalf)
                                {
                                    bool ford = Mathf.Sin(x * 6.2832f / 90f + cFord[i]) > 0.3f;
                                    bed = Mathf.Lerp(ford ? -0.5f : -2.5f, 0.5f, Smooth((d - (CanyonRiverHalf - 2f)) / 2f));
                                }
                            }
                            h = 0.5f + (PlateauH - 0.5f) * t;
                            if (bed < 999f) h = bed;
                            break;
                        }
                        case Landform.Archipelago:
                        {
                            // 岛屿加海底的沙脊：退到最低潮时沙脊露出水面，岛与岛之间出现陆路（WLD-116）
                            h = -5f;
                            var p = new Vector2(x, z);
                            for (int i = 0; i < Islands.Length; i++)
                            {
                                float q = (p - Islands[i]).magnitude / IslandR[i];
                                h = Mathf.Max(h, 8f - 13f * q * q);
                            }
                            for (int i = 0; i + 1 < Islands.Length; i++)
                                h = Mathf.Max(h, -2f - 3f * Smooth(SegDist(p, Islands[i], Islands[i + 1]) / 14f));
                            h += (Noise(x, z, 0.05f) - 0.5f) * 0.6f;
                            break;
                        }
                        case Landform.Ruins:
                            h = 0.3f * Noise(x, z, 0.03f);
                            break;
                    }
                    H[k] = h;
                }

            if (kind == Landform.Ruins)
            {
                // 遗迹：一排排残墙，墙有缺口（WLD-98），不能拆（WLD-88）；整张图限高（WLD-23）
                Ceiling = RuinCeiling;
                RoofHole = new Vector2(((float)rng.NextDouble() * 2f - 1f) * half * 0.5f, ((float)rng.NextDouble() * 2f - 1f) * half * 0.5f);
                for (int axis = 0; axis < 2; axis++)
                    for (float line = -half + 24f; line <= half - 24f + 0.01f; line += 48f)
                    {
                        float t = -half + 8f;
                        while (t < half - 12f)
                        {
                            float len = Mathf.Round((12f + (float)rng.NextDouble() * 20f) / Cell) * Cell;
                            float gap = Mathf.Round((8f + (float)rng.NextDouble() * 8f) / Cell) * Cell;
                            float t1 = Mathf.Min(t + len, half - 8f);
                            bool skip = rng.NextDouble() < 0.25;
                            bool centre = Mathf.Abs(line) < 22f && t < 22f && t1 > -22f; // 出生点周围留空
                            if (!skip && !centre)
                            {
                                if (axis == 0) { NatMin.Add(new Vector3(t, 0f, line - 2f)); NatMax.Add(new Vector3(t1, RuinCeiling, line + 2f)); }
                                else { NatMin.Add(new Vector3(line - 2f, 0f, t)); NatMax.Add(new Vector3(line + 2f, RuinCeiling, t1)); }
                            }
                            t = t1 + gap;
                        }
                    }
            }
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return (p - (a + ab * t)).magnitude;
        }

        public float HeightAt(float x, float z)
        {
            if (H == null) return 0f;
            float half = Size * 0.5f;
            float fx = Mathf.Clamp((x + half) / Cell, 0f, N - 0.001f), fz = Mathf.Clamp((z + half) / Cell, 0f, N - 0.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int k = iz * (N + 1) + ix;
            float a = Mathf.Lerp(H[k], H[k + 1], tx), b = Mathf.Lerp(H[k + N + 1], H[k + N + 2], tx);
            return Mathf.Lerp(a, b, tz);
        }

        public bool QuickAt(float x, float z)
        {
            if (Quick == null || Kind != Landform.Desert) return false;
            return Mathf.Abs(z - Curve(0, x)) < QuickHalf;
        }

        /// <summary>离 (x,z) 最近的那条峡谷。</summary>
        public int NearestCurve(float x, float z)
        {
            int best = 0; float bd = 1e9f;
            for (int i = 0; i < CurveCount; i++)
            {
                float d = Mathf.Abs(z - Curve(i, x));
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        /// <summary>群岛的潮位（WLD-116）：开局涨潮，第 5 分钟转退潮，第 10 分钟露出陆路并保持 3 分钟，之后重新隔断。数值为占位。</summary>
        public static float TideAt(float t)
        {
            if (t <= 0f) return 0f;
            if (t < 300f) return Mathf.Lerp(0f, 2.5f, t / 300f);
            if (t < 600f) return Mathf.Lerp(2.5f, -3.2f, (t - 300f) / 300f);
            if (t < 780f) return -3.2f;
            if (t < 840f) return Mathf.Lerp(-3.2f, 0f, (t - 780f) / 60f);
            return 0f;
        }
    }
}
