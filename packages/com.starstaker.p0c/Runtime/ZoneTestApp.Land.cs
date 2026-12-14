// 产区单机原型：地貌（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Say、Regenerate、PlacedCount、BuildTerrainMesh、C32、RefreshTerrainVisual、Surface、ToEdge、Sheltered、NextEventAt……
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp
    {
        // ------------------------------------------------------------------ 地貌
        void Say(string text) { if (quietPlace) return; msg = text; msgUntil = Time.unscaledTime + 4f; }

        /// <summary>换边长、换地貌、换种子时：重新生成地图，清空摆过的东西，时钟归零。</summary>
        void Regenerate()
        {
            land.Generate((Landform)landIdx, Size, seed);
            blocks.Clear(); robots.Clear();
            for (int i = 0; i < land.NatMin.Count; i++)
                blocks.Add(new Block { Min = land.NatMin[i], Max = land.NatMax[i], Col = ColRock, Natural = true });
            clockOn = false; clock = 0f; clockMul = 1;
            windOn = false; windCount = 0; wormCycleIdx = -1; flooded = false; carried = false; roofBroken = false;
            flying = false; velY = 0f;
            pos = new Vector3(land.Spawn.x, land.HeightAt(land.Spawn.x, land.Spawn.y), land.Spawn.y);
            lastSafe = pos;
            BuildTerrainMesh();
            staticDirty = true;
        }

        int PlacedCount()
        {
            int n = 0;
            for (int i = 0; i < blocks.Count; i++) if (!blocks[i].Natural) n++;
            return n;
        }

        void BuildTerrainMesh()
        {
            int n = land.N, vn = (n + 1) * (n + 1);
            tv = new Vector3[vn]; tc = new Color32[vn];
            var uv = new Vector2[vn];
            var idx = new int[n * n * 6];
            float half = Size * 0.5f;
            for (int iz = 0; iz <= n; iz++)
                for (int ix = 0; ix <= n; ix++)
                {
                    int k = iz * (n + 1) + ix;
                    tv[k] = new Vector3(-half + ix * ZoneLandform.Cell, 0f, -half + iz * ZoneLandform.Cell);
                    uv[k] = new Vector2((ix + 0.5f) / (n + 1), (iz + 0.5f) / (n + 1));
                }
            int t = 0;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int k = iz * (n + 1) + ix;
                    idx[t++] = k; idx[t++] = k + n + 1; idx[t++] = k + 1;
                    idx[t++] = k + 1; idx[t++] = k + n + 1; idx[t++] = k + n + 2;
                }
            if (terrainMesh == null) terrainMesh = new Mesh();
            terrainMesh.Clear();
            terrainMesh.indexFormat = IndexFormat.UInt32;
            terrainMesh.vertices = tv;
            terrainMesh.uv = uv;
            terrainMesh.triangles = idx;
            if (terrainTex != null) Destroy(terrainTex);
            terrainTex = new Texture2D(n + 1, n + 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (terrainMat != null)
            {
                if (terrainMat.HasProperty("_BaseMap")) terrainMat.SetTexture("_BaseMap", terrainTex);
                if (terrainMat.HasProperty("_MainTex")) terrainMat.SetTexture("_MainTex", terrainTex);
            }
            RefreshTerrainVisual();
        }

        static Color32 C32(float r, float g, float b) { return new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255); }

        /// <summary>水面高度变了（潮汐、暴雨）之后重画：水下的顶点抬到水面并涂成水色。</summary>
        void RefreshTerrainVisual()
        {
            int vn = tv.Length;
            float w = land.Water;
            for (int k = 0; k < vn; k++)
            {
                float h = land.H[k];
                float depth = w - h;
                Color32 c;
                if (depth > ZoneLandform.DeepDepth) c = C32(0.10f, 0.26f, 0.46f);
                else if (depth > ZoneLandform.ShallowDepth) c = C32(0.32f, 0.58f, 0.72f);
                else if (land.Quick[k]) c = C32(0.66f, 0.52f, 0.30f);
                else
                {
                    switch (land.Kind)
                    {
                        case Landform.Plain: { float g = Mathf.Clamp01(h / 8f); c = C32(0.27f + 0.20f * g, 0.42f + 0.10f * g, 0.24f); break; }
                        case Landform.Desert: { float g = Mathf.Clamp01(h / 14f); c = C32(0.82f - 0.12f * g, 0.72f - 0.20f * g, 0.50f - 0.14f * g); break; }
                        case Landform.Canyon: { float g = Mathf.Clamp01(h / ZoneLandform.PlateauH); c = C32(0.52f + 0.12f * g, 0.48f - 0.10f * g, 0.42f - 0.14f * g); break; }
                        case Landform.Archipelago: { float g = Mathf.Clamp01((h - w) / 5f); c = C32(0.85f - 0.50f * g, 0.80f - 0.25f * g, 0.60f - 0.32f * g); break; }
                        case Landform.Ruins: c = C32(0.38f, 0.40f, 0.36f); break;
                        default: c = C32(Palette[ColGround].r, Palette[ColGround].g, Palette[ColGround].b); break;
                    }
                }
                tc[k] = c;
                tv[k].y = depth > 0f ? w : h;
            }
            terrainMesh.vertices = tv;
            terrainMesh.RecalculateNormals();
            terrainMesh.RecalculateBounds();
            terrainTex.SetPixels32(tc);
            terrainTex.Apply(false);
            shownWater = w;
        }

        /// <summary>地面或水面的高度：机器人、特效贴着它画。</summary>
        float Surface(float x, float z) { return Mathf.Max(land.HeightAt(x, z), land.Water); }

        static void ToEdge(ref Vector3 p, float half)
        {
            if (Mathf.Abs(p.x) >= Mathf.Abs(p.z)) p.x = (p.x >= 0f ? 1f : -1f) * (half - 3f);
            else p.z = (p.z >= 0f ? 1f : -1f) * (half - 3f);
        }

        bool Sheltered(Vector3 p)
        {
            // 占位判定：离任何一个方块 6 米以内算“躲好了”。规则没有定义怎样才算躲避
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (p.x > b.Min.x - 6f && p.x < b.Max.x + 6f && p.z > b.Min.z - 6f && p.z < b.Max.z + 6f) return true;
            }
            return false;
        }

        /// <summary>下一个招牌事件的时刻（对局时钟，秒）；没有则为负。</summary>
        float NextEventAt()
        {
            switch (land.Kind)
            {
                case Landform.Plain: return (Mathf.Floor(clock / 180f) + 1f) * 180f;
                case Landform.Desert: return Mathf.Floor(clock / WormCycle) * WormCycle + (clock % WormCycle < WormWarn ? WormWarn : WormCycle + WormWarn);
                case Landform.Canyon: return clock < 600f ? 600f : -1f;
                case Landform.Archipelago: return clock < 300f ? 300f : clock < 600f ? 600f : clock < 780f ? 780f : -1f;
                case Landform.Ruins: return clock < 600f ? 600f : -1f;
            }
            return -1f;
        }

        void StepEvents(float dt)
        {
            if (!clockOn) return;
            float prev = clock;
            clock += dt * clockMul;
            float sdt = dt * clockMul;
            float half = Size * 0.5f;
            switch (land.Kind)
            {
                case Landform.Plain:
                {
                    // 每 3 分钟一次飓风，路线随机（WLD-114）
                    if (Mathf.Floor(clock / 180f) > Mathf.Floor(prev / 180f) && !windOn)
                    {
                        windOn = true; windCount++;
                        float a = (float)rng.NextDouble() * 6.2832f, b = a + 3.1416f + ((float)rng.NextDouble() - 0.5f) * 1.6f;
                        windPos = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * half * 1.3f;
                        windEnd = new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * half * 1.3f;
                        Say("HURRICANE: take shelter next to a building");
                    }
                    if (windOn)
                    {
                        const float radius = 18f, speed = 20f; // 占位
                        Vector2 d = windEnd - windPos;
                        float step = speed * sdt;
                        if (d.magnitude <= step) { windOn = false; break; }
                        windPos += d.normalized * step;
                        // 经过处的外墙被随机破坏
                        for (int i = blocks.Count - 1; i >= 0; i--)
                        {
                            var bl = blocks[i];
                            if (bl.Natural || bl.Col != 0) continue;
                            var c = new Vector2((bl.Min.x + bl.Max.x) * 0.5f, (bl.Min.z + bl.Max.z) * 0.5f);
                            if ((c - windPos).magnitude < radius && rng.NextDouble() < sdt * 0.6f) { blocks.RemoveAt(i); staticDirty = true; }
                        }
                        // 没躲好的被吹到产区边缘，没有伤害
                        if ((new Vector2(pos.x, pos.z) - windPos).magnitude < radius && !Sheltered(pos))
                        {
                            ToEdge(ref pos, half); pos.y = land.HeightAt(pos.x, pos.z); velY = 0f; blown++;
                            Say("blown to the edge of the zone (no damage)");
                        }
                        for (int i = 0; i < robots.Count; i++)
                        {
                            var r = robots[i];
                            if ((new Vector2(r.Pos.x, r.Pos.z) - windPos).magnitude < radius && !Sheltered(r.Pos)) { ToEdge(ref r.Pos, half); r.Target = r.Pos; robots[i] = r; }
                        }
                    }
                    break;
                }
                case Landform.Desert:
                {
                    // 沙虫周期性经过流沙带：先有 10 秒沙面隆起的预兆，再出现（WLD-81）；碰到就被吃，不分敌我（WLD-76、82）；飞过上空安全（WLD-83）
                    int cyc = Mathf.FloorToInt(clock / WormCycle);
                    if (cyc != wormCycleIdx)
                    {
                        wormCycleIdx = cyc;
                        wormX0 = ((float)rng.NextDouble() * 2f - 1f) * (half - WormStretch);
                        Say("the sand is swelling: sandworm in 10 s");
                    }
                    float ph = clock - cyc * WormCycle;
                    if (ph >= WormWarn && ph < WormWarn + WormPass)
                    {
                        float hx = WormHeadX(ph);
                        if (!flying && pos.y <= land.HeightAt(pos.x, pos.z) + 0.5f && land.QuickAt(pos.x, pos.z) && pos.x < hx + 6f && pos.x > hx - 48f)
                        {
                            eaten++;
                            pos = new Vector3(land.Spawn.x, land.HeightAt(land.Spawn.x, land.Spawn.y), land.Spawn.y); velY = 0f;
                            Say("EATEN by the sandworm (respawned at the centre)");
                        }
                        for (int i = robots.Count - 1; i >= 0; i--)
                        {
                            var r = robots[i];
                            if (land.QuickAt(r.Pos.x, r.Pos.z) && r.Pos.x < hx + 6f && r.Pos.x > hx - 48f) robots.RemoveAt(i);
                        }
                    }
                    break;
                }
                case Landform.Canyon:
                {
                    // 第 10 分钟暴雨（WLD-115）：所有人被冲进峡谷，一直冲到峡谷出口，期间不能行动
                    if (clock >= 600f && !flooded)
                    {
                        flooded = true; carried = true; flying = false; washed++;
                        carryCurve = land.NearestCurve(pos.x, pos.z);
                        Say("RAINSTORM: everyone is washed down to the canyon mouth");
                        for (int i = 0; i < robots.Count; i++)
                        {
                            var r = robots[i];
                            int c = land.NearestCurve(r.Pos.x, r.Pos.z);
                            float ex = half - 10f - (float)rng.NextDouble() * 20f;
                            r.Pos = new Vector3(ex, 0f, land.Curve(c, ex) + ((float)rng.NextDouble() - 0.5f) * 20f); r.Target = r.Pos;
                            robotHoldUntil = 680f; // 暴雨退去之前，被冲下来的机器人留在出口
                            robots[i] = r;
                        }
                    }
                    float w = clock < 600f ? 0f : clock < 610f ? Mathf.Lerp(0f, 1.2f, (clock - 600f) / 10f) : clock < 660f ? 1.2f : clock < 680f ? Mathf.Lerp(1.2f, 0f, (clock - 660f) / 20f) : 0f;
                    land.Water = w;
                    break;
                }
                case Landform.Archipelago:
                {
                    land.Water = ZoneLandform.TideAt(clock);
                    if (prev < 300f && clock >= 300f) Say("high tide: the islands are at their smallest, the tide turns");
                    if (prev < 600f && clock >= 600f) Say("LOW TIDE: land bridges link the islands, ground monsters attack for 3 minutes");
                    if (prev < 780f && clock >= 780f) Say("the tide returns: land bridges are cut again");
                    break;
                }
                case Landform.Ruins:
                {
                    // 第 10 分钟顶部破裂，飞行怪物涌入；限高不解除（WLD-117、121）
                    if (clock >= 600f && !roofBroken) { roofBroken = true; staticDirty = true; Say("THE ROOF BREAKS: flying monsters pour in (height limit stays)"); }
                    break;
                }
            }
        }

        float WormHeadX(float ph) { return wormX0 - WormStretch + (ph - WormWarn) / WormPass * (WormStretch * 2f + 48f); }

        /// <summary>浮桥和叠在浮桥上的方块跟着水面走；水退到海底以下就搁浅在海底。</summary>
        void UpdateFloats()
        {
            if (land.Water <= ZoneLandform.NoWater + 1f) return;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b.Float) continue;
                float support = Mathf.Max(land.Water, land.HeightAt(b.SupX, b.SupZ) + 0.5f);
                float h = b.Max.y - b.Min.y, y0 = support + b.Rel;
                if (Mathf.Abs(y0 - b.Min.y) > 1e-4f) { b.Min.y = y0; b.Max.y = y0 + h; blocks[i] = b; staticDirty = true; }
            }
        }

        /// <summary>暴雨把玩家冲向峡谷出口：先被冲到最近的峡谷中线，再沿着峡谷冲到出口。</summary>
        void CarryStep(float dt)
        {
            float half = Size * 0.5f, step = 30f * dt * clockMul;
            float cz = land.Curve(carryCurve, pos.x);
            if (Mathf.Abs(pos.z - cz) > 2f) pos.z = Mathf.MoveTowards(pos.z, cz, step);
            else { pos.x = Mathf.MoveTowards(pos.x, half - 12f, step); pos.z = land.Curve(carryCurve, pos.x); }
            pos.y = Mathf.MoveTowards(pos.y, Surface(pos.x, pos.z), step);
            velY = 0f;
            if (pos.x >= half - 12.5f)
            {
                // 冲到出口后被甩上河边的石滩（河道中间是深水，站不住）
                carried = false;
                pos.z = land.Curve(carryCurve, pos.x) + 10f;
                pos.y = land.HeightAt(pos.x, pos.z); grounded = true; lastSafe = pos;
                Say("washed to the canyon mouth: everyone ends up here");
            }
        }
    }
}
