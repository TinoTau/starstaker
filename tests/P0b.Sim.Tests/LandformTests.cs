using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 产区地形（核心重构第 4 步）：高度场、水、坡度进了 Terrain；地貌由（地貌、边长、种子）在核心里生成，服务器与客户端各自生成同一张；
    /// 玩家、怪物、机器人走同一条通行规则；视线、弹道、榴弹落点都看地面高度；峡谷的崖顶与谷底不能互相攻击（WLD-80、86）。
    /// 测试用的都是生成出来的真实地图（规则集 pve-zone），位置按地图自己的曲线（Terrain.Curve）与规则集里的形状数值摆。
    /// </summary>
    public class LandformTests
    {
        static readonly Landform[] All = (Landform[])Enum.GetValues(typeof(Landform));

        static MatchRuleSet Zone(Landform lf, int terrainSeed = 1, int monsters = 0)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = lf, TerrainSeed = terrainSeed, Monsters = monsters, DynamicJoin = true, LagCompMaxMs = 350f });
        }

        /// <summary>带一台机器人的产区（规则集本身没有机器人，这里只给测试加一台；不经过宿主）。</summary>
        static MatchRuleSet ZoneWithRobot(Landform lf)
        {
            var r = Zone(lf);
            r.Factions[0].HasPods = true; r.Pods.TotalUnits = 1; r.Pods.PodSize = 1;
            return r;
        }

        static int First(Simulation s, EntityKind kind)
        {
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == kind) return i;
            throw new InvalidOperationException("no " + kind + " in this match");
        }

        /// <summary>把实体放到 (x,z) 的地面上（liftY 大于 0 则悬在地面以上这么高）。</summary>
        static void Put(Simulation s, int e, float x, float z, float liftY = 0f)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z) + liftY; s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        static uint seq = 1;

        static void Walk(Simulation s, int e, float dx, float dz, int ticks, byte buttons = 0, Action each = null)
        {
            for (int k = 0; k < ticks; k++)
            {
                s.SubmitInput(e, InputCmd.From(new Vec2(dx, dz), (float)Math.Atan2(dz, dx), buttons), seq++, 0, -1f);
                s.Step();
                if (each != null) each();
            }
        }

        static void Run(Simulation s, int ticks, Action each = null)
        {
            for (int k = 0; k < ticks; k++) { s.Step(); if (each != null) each(); }
        }

        const float FarFromRampAndBridge = 620f; // 峡谷 0：缓坡在 x≈215，石桥在 x≈476

        /// <summary>沿第 i 条曲线找一处河：三个相邻取样点的河心都满足条件（深水段或浅滩的中段，离两者的交界远）。</summary>
        static float RiverX(Terrain t, int curve, bool ford, float from = 60f, float to = 700f)
        {
            for (float x = from; x <= to; x += 4f)
            {
                bool ok = true;
                for (float dx = -8f; dx <= 8f && ok; dx += 8f)
                {
                    float bed = t.FieldHeight(x + dx, t.Curve(curve, x + dx));
                    ok = ford ? bed > -0.7f && bed < -0.3f : bed < -1.9f;
                }
                if (ok) return x;
            }
            throw new InvalidOperationException("no " + (ford ? "ford" : "deep stretch") + " on curve " + curve);
        }

        // ------------------------------------------------------------------ 高度场与生成

        [Fact]
        public void EveryLandformIsGeneratedDeterministicallyFromLandformSizeAndSeed() // WLD-89
        {
            foreach (var lf in All)
            {
                var r = Zone(lf, 3);
                var a = new Terrain(r.ArenaSize); a.ApplyRules(r); a.LoadLandform(lf, 3, r.Land);
                var b = new Terrain(r.ArenaSize); b.ApplyRules(r); b.LoadLandform(lf, 3, r.Land);
                var c = new Terrain(r.ArenaSize); c.ApplyRules(r); c.LoadLandform(lf, 4, r.Land);
                Assert.Equal(192, a.HN); Assert.Equal(4f, a.Cell);
                Assert.Equal(193 * 193, a.H.Length);
                AssertSameTerrain(a, b, lf + " generated twice");
                bool differs = false;
                for (int i = 0; i < a.H.Length && !differs; i++) differs = a.H[i] != c.H[i];
                Assert.True(differs == (lf != Landform.Flat && lf != Landform.Yard), lf + ": another seed gives " + (differs ? "another" : "the same") + " map");   // 平地与载具试验场（ARC-R229，手画的）不随种子变
                for (int i = 0; i < a.H.Length; i++) Assert.False(float.IsNaN(a.H[i]) || float.IsInfinity(a.H[i]), lf + " height " + i);
                // 出生点不用生成整张图也算得出来，规则集里各阵营的出生点就是它
                Assert.Equal(a.Spawn.X, Terrain.LandformSpawn(lf, r.ArenaSize, 3, r.Land).X);
                Assert.Equal(a.Spawn.Z, r.Factions[0].Spawn.Z);
                Assert.False(a.CircleBlocked(0, a.Spawn.X, a.Spawn.Z, r.SpawnClearRadius), lf + ": spawn point is blocked");
            }
        }

        [Fact]
        public void HeightQueryIsBilinearBetweenTheVertices()
        {
            var r = Zone(Landform.Plain);
            var t = new Simulation(r).Terrain;
            int n = t.HN + 1;
            for (int iz = 0; iz < t.HN; iz += 7)
                for (int ix = 0; ix < t.HN; ix += 5)
                {
                    float h00 = t.H[iz * n + ix], h10 = t.H[iz * n + ix + 1], h01 = t.H[(iz + 1) * n + ix], h11 = t.H[(iz + 1) * n + ix + 1];
                    float x = ix * t.Cell, z = iz * t.Cell;
                    Assert.Equal(h00, t.FieldHeight(x, z), 4);                                             // 顶点上就是顶点的高度
                    Assert.Equal((h00 + h10) * 0.5f, t.FieldHeight(x + t.Cell * 0.5f, z), 4);              // 边的中点是两端的平均
                    Assert.Equal((h00 + h10 + h01 + h11) * 0.25f, t.FieldHeight(x + t.Cell * 0.5f, z + t.Cell * 0.5f), 4); // 格子中心是四角的平均
                }
            // 地图之外取边上的值，不越界
            Assert.Equal(t.FieldHeight(0f, 0f), t.FieldHeight(-50f, -50f));
            Assert.Equal(t.FieldHeight(768f, 768f), t.FieldHeight(900f, 900f));
        }

        [Fact]
        public void LandformsHaveTheShapesTheRulesAskFor() // WLD-74、75、78、79、87、98
        {
            // 平原：一条河，有深水段也有浅滩
            var plain = new Simulation(Zone(Landform.Plain)).Terrain; var pr = Zone(Landform.Plain);
            Assert.Equal(0f, plain.WaterLevel);
            float deepX = RiverX(plain, 0, false), fordX = RiverX(plain, 0, true);
            Assert.True(plain.WaterDepth(deepX, plain.Curve(0, deepX)) > pr.DeepWaterDepth);
            float fd = plain.WaterDepth(fordX, plain.Curve(0, fordX));
            Assert.True(fd > pr.ShallowWaterDepth && fd <= pr.DeepWaterDepth, "ford depth " + fd);

            // 沙漠：没有水，有一条横贯地图的流沙带，也有高地
            var desert = new Simulation(Zone(Landform.Desert)).Terrain; var dr = Zone(Landform.Desert);
            Assert.Equal(Terrain.NoWater, desert.WaterLevel);
            bool high = false;
            for (float x = 2f; x < 768f; x += 4f)
            {
                Assert.True(desert.Quicksand(x, desert.Curve(0, x)), "quicksand band is broken at x " + x);
                Assert.False(desert.Quicksand(x, desert.Curve(0, x) + dr.Land.QuickHalfWidth + 6f));
                for (float z = 2f; z < 768f; z += 16f) high |= desert.FieldHeight(x, z) > dr.Land.DesertPlateauHeight * 0.8f;
            }
            Assert.True(high, "desert has no plateau");

            // 峡谷：三条，各有一座石桥（悬空的板：下面能走，上面与崖顶齐平）
            var cr = Zone(Landform.Canyon); var canyon = new Simulation(cr).Terrain;
            Assert.Equal(3, canyon.CurveCount); Assert.Equal(3, canyon.Obstacles.Length);
            foreach (var ob in canyon.Obstacles)
            {
                float bx = (ob.MinX + ob.MaxX) * 0.5f, bz = (ob.MinZ + ob.MaxZ) * 0.5f;
                Assert.Equal(cr.Land.CanyonPlateauHeight, ob.Top); Assert.Equal(cr.Land.CanyonPlateauHeight - cr.Land.CanyonBridgeThickness, ob.Bottom);
                Assert.True(canyon.FieldHeight(bx, bz) < 1f, "bridge is not over the canyon floor");
                Assert.False(canyon.Blocked3(0, bx, bz, 0.45f, canyon.FieldHeight(bx, bz)));                        // 桥下能走
                Assert.Equal(ob.Top, canyon.Ground(0, bx, bz, 0.45f, ob.Top), 3);                                   // 桥面能站
                Assert.True(canyon.Blocked3(0, bx, bz, 0.45f, ob.Bottom));                                           // 桥身是实心的
                Assert.Equal(ob.Top, canyon.FieldHeight(bx, ob.MinZ + 1f), 3);                                   // 两端搭在崖顶上，走上桥不用抬脚
                Assert.Equal(ob.Top, canyon.FieldHeight(bx, ob.MaxZ - 1f), 3);
            }

            // 群岛：大部分是深水；出生点在岛上
            var ar = Zone(Landform.Archipelago); var sea = new Simulation(ar).Terrain;
            Assert.Equal(7, sea.Islands.Length);
            Assert.True(sea.FieldHeight(sea.Spawn.X, sea.Spawn.Z) > 5f);
            // 相邻两岛之间有水下的沙脊：平时在深水里，退到最低潮时露出来成为陆路（WLD-116）
            Vec2 mid = (sea.Islands[0] + sea.Islands[1]) * 0.5f;
            float ridge = sea.FieldHeight(mid.X, mid.Z);
            Assert.True(sea.WaterLevel - ridge > ar.DeepWaterDepth, "ridge is not under water at normal tide");
            Assert.True(ar.Land.TideLevel(ar.Land.TideLowSec + 1f) - ridge <= ar.DeepWaterDepth, "ridge does not surface at low tide");
            Assert.Equal(0f, ar.Land.TideLevel(0f)); Assert.Equal(ar.Land.TideHigh, ar.Land.TideLevel(ar.Land.TideTurnSec), 3);

            // 遗迹：成排的残墙，限高同八角笼（WLD-23），墙高过限高；出生点周围没有墙
            var rr = Zone(Landform.Ruins); var ruins = new Simulation(rr).Terrain;
            Assert.Equal(MatchRuleSet.PublicArena().Ceiling, rr.Ceiling);
            Assert.True(ruins.Obstacles.Length > 100);
            Assert.True(ruins.CoverHeight > rr.Ceiling);
            foreach (var ob in ruins.Obstacles)
            {
                Assert.True(ruins.Solid((int)(ob.MinX + 0.5f), (int)(ob.MinZ + 0.5f)));
                Assert.True(Math.Abs((ob.MinX + ob.MaxX) * 0.5f - 384f) > rr.Land.RuinSpawnClear - 4f || Math.Abs((ob.MinZ + ob.MaxZ) * 0.5f - 384f) > rr.Land.RuinSpawnClear - 4f);
            }
            // 没有限高的地貌：飞行上限高过最高的地面
            Assert.True(cr.Ceiling > cr.Land.CanyonPlateauHeight + 10f);
        }

        // ------------------------------------------------------------------ 服务器与客户端的地形

        sealed class Pipe : IOutbox
        {
            public ClientCore Core = new ClientCore(); public double Now; public int Bytes, Largest;
            // 入场时另有一条装备清单（SGear，V0.27.2）：它与地形无关，不计入“握手加地形”的字节数
            public void Send(byte[] data, int len) { if (data[0] != Proto.SGear) { Bytes += len; if (len > Largest) Largest = len; } Core.OnMessage(data, len, Now); }
        }

        static void AssertSameTerrain(Terrain a, Terrain b, string what)
        {
            Assert.Equal(a.N, b.N); Assert.Equal(a.HN, b.HN); Assert.Equal(a.Cell, b.Cell);
            Assert.Equal(a.H.Length, b.H.Length);
            for (int i = 0; i < a.H.Length; i++)
                Assert.True(BitConverter.SingleToInt32Bits(a.H[i]) == BitConverter.SingleToInt32Bits(b.H[i]), what + ": height vertex " + i + " differs: " + a.H[i] + " vs " + b.H[i]);
            Assert.Equal(a.Surface, b.Surface);
            for (int z = 0; z < a.N; z++) for (int x = 0; x < a.N; x++) Assert.True(a.Kind(x, z) == b.Kind(x, z), what + ": cell " + x + "," + z);
            Assert.Equal(a.WaterLevel, b.WaterLevel);
            Assert.Equal(a.CoverHeight, b.CoverHeight); Assert.Equal(a.RoofBottom, b.RoofBottom); Assert.Equal(a.RoofTop, b.RoofTop);
            Assert.Equal(a.BandLowBelow, b.BandLowBelow); Assert.Equal(a.BandHighAbove, b.BandHighAbove);
            Assert.Equal(a.Landform, b.Landform); Assert.Equal(a.Spawn.X, b.Spawn.X); Assert.Equal(a.Spawn.Z, b.Spawn.Z);
            Assert.Equal(a.RoofHole.X, b.RoofHole.X); Assert.Equal(a.RoofHole.Z, b.RoofHole.Z);
            Assert.Equal(a.CurveCount, b.CurveCount);
            for (int i = 0; i < a.CurveCount; i++) for (float x = 0f; x < 768f; x += 96f) Assert.Equal(a.Curve(i, x), b.Curve(i, x));
            Assert.Equal(a.Obstacles.Length, b.Obstacles.Length);
            for (int i = 0; i < a.Obstacles.Length; i++)
            {
                Assert.Equal(a.Obstacles[i].MinX, b.Obstacles[i].MinX); Assert.Equal(a.Obstacles[i].MaxX, b.Obstacles[i].MaxX);
                Assert.Equal(a.Obstacles[i].MinZ, b.Obstacles[i].MinZ); Assert.Equal(a.Obstacles[i].MaxZ, b.Obstacles[i].MaxZ);
                Assert.Equal(a.Obstacles[i].Bottom, b.Obstacles[i].Bottom); Assert.Equal(a.Obstacles[i].Top, b.Obstacles[i].Top);
            }
            Assert.Equal(a.MaxWalkSlope, b.MaxWalkSlope); Assert.Equal(a.DeepWaterDepth, b.DeepWaterDepth); Assert.Equal(a.NavCell, b.NavCell);
            Assert.Equal(a.BodyHeight, b.BodyHeight); Assert.Equal(a.SightHeight, b.SightHeight);
        }

        [Fact]
        public void ClientRegeneratesTheServersTerrainBitForBitForEveryLandformAndSeveralSeeds()
        {
            foreach (var lf in All)
                foreach (int seed in new[] { 1, 7, 123456789 })
                {
                    var host = new ArenaHost(Zone(lf, seed), 0);
                    var pipe = new Pipe();
                    int id = host.Connect(pipe);
                    var buf = new byte[64];
                    host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
                    host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), 0);
                    string what = lf + " seed " + seed;
                    Assert.True(pipe.Core.Welcomed && pipe.Core.Entity >= 0, what);
                    Assert.Null(MatchRuleSet.FirstDifference(host.Rules, pipe.Core.Rules));
                    Assert.Equal(lf, pipe.Core.Rules.Landform); Assert.Equal(seed, pipe.Core.Rules.TerrainSeed); Assert.Equal(768f, pipe.Core.Rules.ArenaSize);
                    Assert.NotNull(pipe.Core.Terrain);
                    AssertSameTerrain(host.Sim.Terrain, pipe.Core.Terrain, what);
                    Assert.Equal(EquipRules.TestCatalogue().Length, pipe.Core.Inventory.Length);   // 仓库清单随入场到了客户端
                    // 握手加地形一共只有几十个字节：高度场（15 万字节）没有上线
                    Assert.True(pipe.Bytes < 100 && pipe.Largest < 60, what + ": welcome and terrain took " + pipe.Bytes + " bytes");
                }
        }

        [Fact]
        public void WaterLevelChangesReachTheClientWithoutRegeneratingTheMap()
        {
            var host = new ArenaHost(Zone(Landform.Archipelago, 2), 0);
            var pipe = new Pipe();
            int id = host.Connect(pipe);
            var buf = new byte[64];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), 0);
            var before = pipe.Core.Terrain; int seen = pipe.Core.TerrainVersionSeen;
            host.Tick(33); pipe.Now = 33;
            Assert.Equal(seen, pipe.Core.TerrainVersionSeen);            // 水位没变就不重发
            host.Sim.Terrain.SetWaterLevel(-3.2f);                        // 退潮（第 5 步由模拟按时钟调用）
            host.Tick(66);
            Assert.Same(before, pipe.Core.Terrain);
            Assert.Equal(-3.2f, pipe.Core.Terrain.WaterLevel);
            Assert.True(pipe.Core.TerrainVersionSeen > seen);
            AssertSameTerrain(host.Sim.Terrain, pipe.Core.Terrain, "after the tide");

            // 消息里的地貌、种子与握手里的规则集对不上：两边不是同一张图，客户端报错
            var w = new W(new byte[32]);
            var other = Zone(Landform.Plain, 2);
            Proto.WriteLandform(ref w, other, host.Sim.Terrain);
            Assert.Throws<ProtocolException>(() => pipe.Core.OnMessage(w.B, w.N, 70));
        }

        [Fact]
        public void HeightsBelowZeroSurviveTheSnapshot()
        {
            // 河床、海底在 0 以下：快照里的高度带偏移，读回来仍是负数
            var s = new Simulation(Zone(Landform.Plain, 1, 1));
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle), m = First(s, EntityKind.Monster);
            float fordX = RiverX(s.Terrain, 0, true), c = s.Terrain.Curve(0, fordX);
            Put(s, p, fordX, c - 6f); Put(s, m, fordX, c);
            s.E[m].M.Vel = new Vec2(0, 0);
            Wire snap = null;
            for (int k = 0; k < 12 && (snap == null || !snap.Entities.ContainsKey(m)); k++) // 视野每 3 个 tick 更新一次；近处的怪物隔一次快照写一次
            {
                s.E[m].M.Pos = new Vec2(fordX, c); // 怪物会朝玩家走：每次放回河心
                s.Step();
                snap = Wire.Snapshot(s, p, 0);
            }
            Assert.True(s.E[m].M.Y < -0.3f);
            var e = snap.Entities[m];
            Assert.True(Math.Abs(e.Y - s.E[m].M.Y) <= 0.011f, "monster in the ford is at " + s.E[m].M.Y + ", the snapshot says " + e.Y);
        }

        // ------------------------------------------------------------------ 玩家：坡、悬崖、水、限高

        [Fact]
        public void PlayerIsStoppedByACliffButWalksUpTheRamp() // WLD-78
        {
            var s = new Simulation(Zone(Landform.Canyon)); var L = s.Rules.Land; var t = s.Terrain;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, p, x, c + L.CanyonFloorHalfWidth - 4f);
            Walk(s, p, 0f, 1f, 150);
            Assert.True(s.E[p].M.Pos.Z > c + L.CanyonFloorHalfWidth - 1f, "player did not reach the wall");
            Assert.True(s.E[p].M.Pos.Z < c + L.CanyonFloorHalfWidth + L.CanyonWallWidth * 0.5f, "player climbed the cliff to z-c " + (s.E[p].M.Pos.Z - c));
            Assert.True(s.E[p].M.Y < L.CanyonPlateauHeight * 0.25f, "player climbed the cliff to " + s.E[p].M.Y);
            Assert.Equal(t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z), s.E[p].M.Y, 3); // 站在地面上

            // 同一条峡谷的缓坡：一路走上崖顶，脚始终贴着地面
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac; c = t.Curve(0, rampX);
            Put(s, p, rampX, c + L.CanyonFloorHalfWidth - 4f);
            float worstGap = 0f;
            Walk(s, p, 0f, 1f, 30 * 14, 0, () => worstGap = Math.Max(worstGap, Math.Abs(s.E[p].M.Y - t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z))));
            Assert.Equal(L.CanyonPlateauHeight, s.E[p].M.Y, 2);
            Assert.True(worstGap < 0.02f, "feet left the ramp by " + worstGap);
            Assert.Equal(s.Rules.Units[s.E[p].Unit].MaxShield, s.E[p].Shield); // 没有摔伤
        }

        [Fact]
        public void PlayerWalkingOffACliffFallsAndWalkingDownASlopeDoesNot()
        {
            var s = new Simulation(Zone(Landform.Canyon)); var L = s.Rules.Land; var t = s.Terrain;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            float max = s.Rules.Units[s.E[p].Unit].MaxShield;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, p, x, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 6f);
            Assert.Equal(L.CanyonPlateauHeight, s.E[p].M.Y, 3);
            bool airborne = false;
            Walk(s, p, 0f, -1f, 120, 0, () => airborne |= s.E[p].M.Y > t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z) + 1f);
            Assert.True(airborne, "player never left the ground");
            Assert.True(s.E[p].M.Y < 1f, "player is at " + s.E[p].M.Y);
            Assert.True(s.E[p].Alive);
            float lost = max - s.E[p].Shield;
            Assert.True(lost > 100f, "a 23 m fall cost only " + lost); // 坠落伤害照规则集：超过安全高度的每米 FallDamagePerM

            // 走下缓坡不算坠落：全程贴地，不掉护盾
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac; c = t.Curve(0, rampX);
            Put(s, p, rampX, c + L.CanyonFloorHalfWidth + L.CanyonRampWallWidth + 4f);
            s.E[p].Shield = max;
            float worstGap = 0f;
            Walk(s, p, 0f, -1f, 30 * 11, 0, () => worstGap = Math.Max(worstGap, s.E[p].M.Y - t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z)));
            Assert.True(s.E[p].M.Y < 1f, "player is at " + s.E[p].M.Y);
            Assert.True(worstGap < 0.02f, "feet left the ramp by " + worstGap);
            Assert.Equal(max, s.E[p].Shield);
        }

        [Fact]
        public void DeepWaterStopsAPlayerOnFootAndShallowWaterSlowsHim() // WLD-87
        {
            var s = new Simulation(Zone(Landform.Plain)); var t = s.Terrain; var r = s.Rules;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            float deepX = RiverX(t, 0, false), c = t.Curve(0, deepX);
            Put(s, p, deepX, c - 12f);
            Walk(s, p, 0f, 1f, 150);
            float depth = t.WaterDepth(s.E[p].M.Pos.X, s.E[p].M.Pos.Z);
            Assert.True(s.E[p].M.Pos.Z < c - 2f, "player crossed deep water to z-c " + (s.E[p].M.Pos.Z - c));
            Assert.True(depth > 0f && depth <= r.DeepWaterDepth + 0.02f, "player stands in water " + depth + " m deep");

            // 浅滩：走得过去，水里的速度是 ShallowWaterSpeedFactor 倍
            float fordX = RiverX(t, 0, true); c = t.Curve(0, fordX);
            Put(s, p, fordX, c - 12f);
            float speed = r.Units[s.E[p].Unit].Speed / r.TickHz, inFord = -1f, onLand = -1f, last = s.E[p].M.Pos.Z;
            Walk(s, p, 0f, 1f, 220, 0, () =>
            {
                float z = s.E[p].M.Pos.Z, step = z - last; last = z;
                if (Math.Abs(z - c) < 2f) inFord = step;
                if (z - c > 11f && onLand < 0f) onLand = step;
            });
            Assert.True(s.E[p].M.Pos.Z > c + 12f, "player did not cross the ford");
            Assert.Equal(speed * r.ShallowWaterSpeedFactor, inFord, 3);
            Assert.Equal(speed, onLand, 3);
        }

        [Fact]
        public void FlightIgnoresSlopeAndWaterButStopsAtTheCeiling() // WLD-23
        {
            // 飞过深水
            var s = new Simulation(Zone(Landform.Plain)); var t = s.Terrain;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            float deepX = RiverX(t, 0, false), c = t.Curve(0, deepX);
            Put(s, p, deepX, c - 12f, 3f); s.E[p].M.Flight = MatchRuleSet.MaxFlight; s.E[p].M.Hover = true;
            Walk(s, p, 0f, 1f, 150);
            Assert.True(s.E[p].M.Pos.Z > c + 10f, "flying player did not cross the river");

            // 没有限高的地貌：升到 Land.FlightCeiling 为止
            Walk(s, p, 0f, 0f, 30 * 12, InputCmd.Jump);
            Assert.Equal(s.Rules.Land.FlightCeiling, s.E[p].M.Y, 2);
            Assert.Equal(s.Rules.Ceiling, s.Rules.Land.FlightCeiling);

            // 飞上悬崖
            var sc = new Simulation(Zone(Landform.Canyon)); var L = sc.Rules.Land;
            int q = sc.JoinPlayer(0, MatchRuleSet.UnitRifle);
            float x = FarFromRampAndBridge; c = sc.Terrain.Curve(0, x);
            Put(sc, q, x, c + 10f, L.CanyonPlateauHeight + 2f); sc.E[q].M.Flight = MatchRuleSet.MaxFlight; sc.E[q].M.Hover = true;
            Walk(sc, q, 0f, 1f, 150);
            Assert.True(sc.E[q].M.Pos.Z > c + L.CanyonFloorHalfWidth + L.CanyonWallWidth, "flying player did not pass over the cliff edge");
            // 飞得不够高则撞在崖壁上
            Put(sc, q, x, c + 10f, 5f); sc.E[q].M.Hover = true;
            Walk(sc, q, 0f, 1f, 150);
            Assert.True(sc.E[q].M.Pos.Z < c + L.CanyonFloorHalfWidth + L.CanyonWallWidth, "player flew through the cliff");

            // 遗迹：限高同八角笼
            var sr = new Simulation(Zone(Landform.Ruins));
            int u = sr.JoinPlayer(0, MatchRuleSet.UnitRifle);
            sr.E[u].M.Flight = MatchRuleSet.MaxFlight;
            Walk(sr, u, 0f, 0f, 30 * 4, InputCmd.Jump);
            Assert.Equal(MatchRuleSet.OctagonCeiling, sr.E[u].M.Y, 2);
        }

        // ------------------------------------------------------------------ 怪物与机器人：同一条通行规则

        /// <summary>
        /// 怪物只会追看得见的敌人：放一名不动的玩家当目标（没有输入的玩家停在原处，悬在空中也一样）。
        /// 目标所在的寻路格走不到时（崖壁中段、深水），怪物朝它直走，于是正好撞上要测的地形。
        /// </summary>
        static Simulation MonsterAndBait(Landform lf, out int monster, out int bait, float flyHeight = 0f)
        {
            var r = Zone(lf, 1, 1);
            r.Units[MatchRuleSet.UnitMonster].FlyHeight = flyHeight;
            var s = new Simulation(r);
            bait = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            monster = First(s, EntityKind.Monster);
            return s;
        }

        static Simulation RobotOnly(Landform lf, out int robot, float flyHeight = 0f)
        {
            var r = ZoneWithRobot(lf);
            r.Units[MatchRuleSet.UnitRobotMelee].FlyHeight = flyHeight;
            var s = new Simulation(r);
            robot = First(s, EntityKind.Robot);
            return s;
        }

        static void Order(Simulation s, int robot, float x, float z) { s.SubmitRobotOrder(0, robot, RobotOrderKind.Move, new Vec2(x, z), new Vec2(x, z), -1); }

        [Fact]
        public void MonsterAndRobotAreStoppedByACliff()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Canyon, out m, out bait); var L = s.Rules.Land;
            float x = FarFromRampAndBridge, c = s.Terrain.Curve(0, x);
            Put(s, m, x, c + L.CanyonFloorHalfWidth - 6f);
            Put(s, bait, x, c + L.CanyonFloorHalfWidth + 4f, 14f); s.E[bait].M.Hover = true; // 悬在崖壁中段上方
            Run(s, 180);
            Assert.Equal(bait, s.E[m].Target);
            Assert.True(s.E[m].M.Pos.Z > c + L.CanyonFloorHalfWidth - 3f, "monster did not walk to the wall");
            Assert.True(s.E[m].M.Y < L.CanyonPlateauHeight * 0.2f, "monster climbed the cliff to " + s.E[m].M.Y);
            Assert.Equal(s.Terrain.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z), s.E[m].M.Y, 3);

            int rb;
            var s2 = RobotOnly(Landform.Canyon, out rb);
            c = s2.Terrain.Curve(0, x);
            Put(s2, rb, x, c + L.CanyonFloorHalfWidth - 6f);
            Order(s2, rb, x, c + L.CanyonFloorHalfWidth + 4f);
            Run(s2, 180);
            Assert.True(s2.E[rb].M.Pos.Z > c + L.CanyonFloorHalfWidth - 3f, "robot did not walk to the wall");
            Assert.True(s2.E[rb].M.Y < L.CanyonPlateauHeight * 0.2f, "robot climbed the cliff to " + s2.E[rb].M.Y);
        }

        [Fact]
        public void MonsterAndRobotFallOffACliff()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Canyon, out m, out bait); var L = s.Rules.Land; var t = s.Terrain;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, m, x, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 4f);
            Assert.Equal(L.CanyonPlateauHeight, s.E[m].M.Y, 3);
            Put(s, bait, x, c + L.CanyonFloorHalfWidth + 2f, 22f); s.E[bait].M.Hover = true; // 悬在崖壁下半段的上方，与崖顶差不多高
            bool airborne = false;
            Run(s, 240, () => airborne |= s.E[m].M.Y > t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z) + 1f);
            Assert.True(airborne, "monster never left the ground");
            Assert.True(s.E[m].M.Y < L.CanyonPlateauHeight * 0.7f, "monster is still at " + s.E[m].M.Y);
            Assert.Equal(t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z), s.E[m].M.Y, 3); // 落到了地面上

            // 机器人：目的地在谷底的深水里（走不到），于是直走，跌下悬崖，一直走到深水边上停住
            int rb;
            var s2 = RobotOnly(Landform.Canyon, out rb); var t2 = s2.Terrain;
            float dx = RiverX(t2, 0, false, 540f); c = t2.Curve(0, dx);
            Put(s2, rb, dx, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 4f);
            Order(s2, rb, dx, c);
            airborne = false;
            Run(s2, 30 * 14, () => airborne |= s2.E[rb].M.Y > t2.FieldHeight(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z) + 1f);
            Assert.True(airborne, "robot never left the ground");
            Assert.True(s2.E[rb].M.Y < 1f, "robot is at " + s2.E[rb].M.Y);
            Assert.True(Math.Abs(s2.E[rb].M.Pos.Z - c) < L.CanyonRiverHalfWidth + 1f, "robot did not walk on to the river");
            Assert.True(t2.WaterDepth(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z) <= s2.Rules.DeepWaterDepth + 0.02f, "robot walked into deep water");
        }

        [Fact]
        public void DeepWaterStopsAMonsterAndARobot()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            Put(s, m, x, c - 11f);
            Put(s, bait, x, c, 6f); s.E[bait].M.Hover = true; // 悬在河心上方
            Run(s, 240);
            Assert.Equal(bait, s.E[m].Target);
            float depth = t.WaterDepth(s.E[m].M.Pos.X, s.E[m].M.Pos.Z);
            Assert.True(s.E[m].M.Pos.Z > c - 8f && s.E[m].M.Pos.Z < c - 2.5f, "monster is at z-c " + (s.E[m].M.Pos.Z - c));
            Assert.True(depth > 0f && depth <= s.Rules.DeepWaterDepth + 0.02f, "monster stands in water " + depth + " m deep");

            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb); var t2 = s2.Terrain;
            Put(s2, rb, x, c - 11f);
            Order(s2, rb, x, c);
            Run(s2, 240);
            depth = t2.WaterDepth(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z);
            Assert.True(s2.E[rb].M.Pos.Z > c - 8f && s2.E[rb].M.Pos.Z < c - 2.5f, "robot is at z-c " + (s2.E[rb].M.Pos.Z - c));
            Assert.True(depth > 0f && depth <= s2.Rules.DeepWaterDepth + 0.02f, "robot stands in water " + depth + " m deep");
        }

        [Fact]
        public void ShallowWaterSlowsAMonsterAndARobot()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait); var t = s.Terrain; var r = s.Rules;
            float x = RiverX(t, 0, true), c = t.Curve(0, x);
            Put(s, m, x, c - 9f);
            Put(s, bait, x, c + 9f);
            float last = s.E[m].M.Pos.Z, inFord = -1f;
            Run(s, 300, () => { float z = s.E[m].M.Pos.Z, step = z - last; last = z; if (Math.Abs(z - c) < 1.5f) inFord = step; });
            Assert.True(s.E[m].M.Pos.Z > c + 5f, "monster did not cross the ford: z-c " + (s.E[m].M.Pos.Z - c));
            Assert.Equal(r.Units[MatchRuleSet.UnitMonster].Speed / r.TickHz * r.ShallowWaterSpeedFactor, inFord, 3);

            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb);
            Put(s2, rb, x, c - 10f);
            Order(s2, rb, x, c + 10f);
            last = s2.E[rb].M.Pos.Z; inFord = -1f;
            Run(s2, 300, () => { float z = s2.E[rb].M.Pos.Z, step = z - last; last = z; if (Math.Abs(z - c) < 1.5f) inFord = step; });
            Assert.True(Vec2.DistSq(s2.E[rb].M.Pos, new Vec2(x, c + 10f)) < 4f, "robot did not cross the ford");
            Assert.Equal(s2.Rules.Units[MatchRuleSet.UnitRobotMelee].Speed / s2.Rules.TickHz * s2.Rules.ShallowWaterSpeedFactor, inFord, 3);
        }

        [Fact]
        public void FlyingUnitsIgnoreGroundPassabilityAndStopAtTheCeiling() // WLD-83、WLD-101
        {
            // 会飞的怪物：直接飞过深水
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait, 4f); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            Put(s, m, x, c - 9f); Put(s, bait, x, c + 9f);
            float overWater = -1f;
            Run(s, 150, () => { if (Math.Abs(s.E[m].M.Pos.Z - c) < 1f) overWater = s.E[m].M.Y; });
            Assert.True(s.E[m].M.Pos.Z > c + 5f, "flying monster did not cross the river: z-c " + (s.E[m].M.Pos.Z - c));
            Assert.Equal(t.WaterLevel + 4f, overWater, 3);          // 在水面以上 FlyHeight
            Assert.Equal(t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z) + 4f, s.E[m].M.Y, 3);

            // 会飞的怪物：直接飞上悬崖
            var sc = MonsterAndBait(Landform.Canyon, out m, out bait, 4f); var L = sc.Rules.Land;
            float cx = FarFromRampAndBridge, cc = sc.Terrain.Curve(0, cx);
            Put(sc, m, cx, cc + L.CanyonFloorHalfWidth - 6f);
            Put(sc, bait, cx, cc + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 2f, 8f); sc.E[bait].M.Hover = true;
            Run(sc, 240);
            Assert.True(sc.E[m].M.Y > L.CanyonPlateauHeight, "flying monster stayed at " + sc.E[m].M.Y);
            Assert.True(sc.E[m].M.Pos.Z > cc + L.CanyonFloorHalfWidth + L.CanyonWallWidth - 1f);

            // 会飞的机器人：直接飞过深水去目的地（不绕浅滩）
            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb, 3f);
            Put(s2, rb, x, c - 10f);
            Order(s2, rb, x, c + 10f);
            float farthest = 0f;
            Run(s2, 150, () => farthest = Math.Max(farthest, Math.Abs(s2.E[rb].M.Pos.X - x)));
            Assert.True(Vec2.DistSq(s2.E[rb].M.Pos, new Vec2(x, c + 10f)) < 4f, "flying robot did not arrive");
            Assert.True(farthest < 1f, "flying robot took a detour of " + farthest);

            // 限高：遗迹里飞行高度到天花板为止（怪物与机器人相同）
            var sr = MonsterAndBait(Landform.Ruins, out m, out bait, 9f);
            Run(sr, 3);
            Assert.Equal(sr.Rules.Ceiling, sr.E[m].M.Y, 3);
            var sr2 = RobotOnly(Landform.Ruins, out rb, 9f);
            Put(sr2, rb, 384f, 384f);
            Run(sr2, 3);
            Assert.Equal(sr2.Rules.Ceiling, sr2.E[rb].M.Y, 3);
        }

        // ------------------------------------------------------------------ 寻路

        [Fact]
        public void GroundUnitCrossesThePlainRiverAtAFord()
        {
            int rb;
            var s = RobotOnly(Landform.Plain, out rb); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            var goal = new Vec2(x, c + 15f);
            Put(s, rb, x, c - 15f);
            Assert.False(t.WalkClear(0, s.E[rb].M.Pos, goal));     // 直线上是深水
            Order(s, rb, goal.X, goal.Z);
            float deepest = 0f, detour = 0f; int arrived = -1;
            for (int k = 0; k < 30 * 120 && arrived < 0; k++)
            {
                s.Step();
                deepest = Math.Max(deepest, t.WaterDepth(s.E[rb].M.Pos.X, s.E[rb].M.Pos.Z));
                detour = Math.Max(detour, Math.Abs(s.E[rb].M.Pos.X - x));
                if (Vec2.DistSq(s.E[rb].M.Pos, goal) < 4f) arrived = k;
            }
            Assert.True(arrived >= 0, "robot did not reach the far bank; it is at " + s.E[rb].M.Pos.X + "," + s.E[rb].M.Pos.Z + " (goal " + goal.X + "," + goal.Z + ")");
            Assert.True(deepest > s.Rules.ShallowWaterDepth && deepest <= s.Rules.DeepWaterDepth + 0.02f, "deepest water on the way: " + deepest);
            Assert.True(detour > 8f, "robot did not go round by a ford");
        }

        [Fact]
        public void GroundUnitGoesDownIntoACanyonByTheRamp()
        {
            int rb;
            var s = RobotOnly(Landform.Canyon, out rb); var t = s.Terrain; var L = s.Rules.Land;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            var goal = new Vec2(x, c + L.CanyonFloorHalfWidth - 6f);                // 谷底，与出生点在河的同一侧
            Put(s, rb, t.Spawn.X, t.Spawn.Z);
            Assert.Equal(L.CanyonPlateauHeight, s.E[rb].M.Y, 3);
            Order(s, rb, goal.X, goal.Z);
            float worstDrop = 0f, lastY = s.E[rb].M.Y, westmost = float.MaxValue; int arrived = -1;
            for (int k = 0; k < 30 * 400 && arrived < 0; k++)
            {
                s.Step();
                worstDrop = Math.Max(worstDrop, lastY - s.E[rb].M.Y); lastY = s.E[rb].M.Y;
                westmost = Math.Min(westmost, s.E[rb].M.Pos.X);
                if (Vec2.DistSq(s.E[rb].M.Pos, goal) < 4f) arrived = k;
            }
            Assert.True(arrived >= 0, "robot did not reach the canyon floor; it is at " + s.E[rb].M.Pos.X + "," + s.E[rb].M.Pos.Z + " height " + s.E[rb].M.Y);
            Assert.True(s.E[rb].M.Y < 1f);
            Assert.True(worstDrop < 0.5f, "robot dropped " + worstDrop + " m in one tick: it fell instead of walking down");
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac;
            Assert.True(westmost < rampX + L.CanyonRampHalfLength, "robot never went as far as the ramp (x " + rampX + "); westmost " + westmost);
        }

        [Fact]
        public void HundredsOfUnitsShareOneDistanceFieldPerGoal()
        {
            // 400 台机器人去同一个走不了直线的目的地：寻路场只算一张，每台机器人每 tick 只查表
            var r = MatchRuleSet.Create("pve-zone-400robots", new MatchParams { Seed = 1, Landform = Landform.Canyon, TerrainSeed = 1, DynamicJoin = true });
            var s = new Simulation(r); var t = s.Terrain;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 30 * 25; k++)
            {
                if (k % 15 == 0) s.SubmitDeployPod(0, s.E[p].M.Pos, s.E[p].M.Pos);
                s.Step();
            }
            int deployed = 0;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) deployed++;
            Assert.Equal(400, deployed);
            int builds = s.NavFieldBuilds;
            var goal = new Vec2(620f, t.Curve(0, 620f) + 10f);          // 谷底：要绕到缓坡才下得去
            s.SubmitRobotOrder(0, -1, RobotOrderKind.Move, goal, goal, -1);
            float before = 0f, after = 0f;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot) before += s.E[i].M.Pos.X;
            for (int k = 0; k < 30 * 30; k++) s.Step();
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot) after += s.E[i].M.Pos.X;
            Assert.Equal(1, s.NavFieldBuilds - builds);
            // 缓坡在西边（x≈215），目的地在东边（x=620）：30 秒里整队先往西走了一大段
            Assert.True((before - after) / 400f > 60f, "robots moved west by only " + (before - after) / 400f + " m on average");
        }

        // ------------------------------------------------------------------ 视线与弹道

        [Fact]
        public void AHillBetweenTwoPointsBlocksLineOfSightAndVisibility() // GDD-01-R013.1
        {
            // 在沙漠里找一道隆起：两边相距 36 米的两点，连线从隆起下面穿过
            var s = new Simulation(Zone(Landform.Desert, 1, 1)); var t = s.Terrain; float sight = s.Rules.SightHeight;
            Vec2 a = new Vec2(0, 0), b = new Vec2(0, 0); bool found = false;
            for (float z = 40f; z < 728f && !found; z += 4f)
                for (float x = 40f; x < 728f && !found; x += 4f)
                {
                    float hm = t.FieldHeight(x, z), ha = t.FieldHeight(x - 18f, z), hb = t.FieldHeight(x + 18f, z);
                    if (hm - Math.Max(ha, hb) < 4f || t.Quicksand(x, z)) continue;
                    a = new Vec2(x - 18f, z); b = new Vec2(x + 18f, z); found = true;
                }
            Assert.True(found, "no ridge on this map");
            float ya = t.FieldHeight(a.X, a.Z), yb = t.FieldHeight(b.X, b.Z);
            Assert.False(t.Los(0, a, ya + sight, b, yb + sight));
            Assert.False(t.Los(0, b, yb + sight, a, ya + sight));
            Assert.False(t.Los(0, a, b));                              // 只给地面坐标的查询也一样
            Assert.True(t.Los(0, a, ya + 20f, b, yb + 20f));          // 两边都升到隆起以上就看得见
            Assert.True(t.Los(0, a, ya + sight, new Vec2(a.X, a.Z + 6f), t.FieldHeight(a.X, a.Z + 6f) + sight)); // 近处没有遮挡

            // 模拟里：隔着隆起，玩家看不见怪物，怪物也不会把玩家当目标；玩家飞到隆起以上就看见了
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle), m = First(s, EntityKind.Monster);
            Put(s, p, a.X, a.Z); Put(s, m, b.X, b.Z);
            s.E[m].M.Vel = new Vec2(0, 0);
            Run(s, s.Rules.VisibilityEveryTicks * 2);
            Assert.False(s.Vis[0][m]);
            Assert.False(s.Vis[s.Rules.WildFaction][p]);
            Assert.Equal(-1, s.E[m].Target);
            Put(s, p, a.X, a.Z, 20f); s.E[p].M.Hover = true;
            Run(s, s.Rules.VisibilityEveryTicks * 2);
            Assert.True(s.Vis[0][m]);
        }

        static MatchEvent? FirstEvent(EventLog log, MatchEventType type)
        {
            for (int i = 0; i < log.Recent.Count; i++) if (log.Recent[i].Type == type) return log.Recent[i];
            return null;
        }

        [Fact]
        public void GrenadeLandsOnRaisedGround()
        {
            var s = new Simulation(Zone(Landform.Canyon)); var t = s.Terrain; var L = s.Rules.Land;
            var log = new EventLog(); s.Events = log;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitGrenade);
            // 崖顶（24 米高）上平抛：落点在崖顶的地面上，不是在高度 0
            Put(s, p, t.Spawn.X, t.Spawn.Z);
            Walk(s, p, 0f, 0f, 10, InputCmd.Light);
            for (int k = 0; k < 120; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            var ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "grenade never exploded");
            Assert.True(ex.Value.X - t.Spawn.X > 6f, "grenade exploded at the muzzle");
            float ground = t.FieldHeight(ex.Value.X, ex.Value.Z);
            Assert.Equal(L.CanyonPlateauHeight, ground, 2);
            Assert.InRange(ex.Value.P / 100f, ground - 0.01f, ground + 0.8f);

            // 在缓坡上朝上坡抛：落在比出手处更高的坡面上
            log.Recent.Clear();
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac, c = t.Curve(0, rampX);
            Put(s, p, rampX, c + L.CanyonFloorHalfWidth + 12f);
            float from = s.E[p].M.Y;
            for (int k = 0; k < 60; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, 0), seq++, 0, -1f); s.Step(); } // 等冷却
            for (int k = 0; k < 10; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            for (int k = 0; k < 120; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, 0), seq++, 0, -1f); s.Step(); }
            ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "second grenade never exploded");
            ground = t.FieldHeight(ex.Value.X, ex.Value.Z);
            Assert.True(ground > from + 2f, "grenade landed at ground height " + ground + ", thrown from " + from);
            Assert.InRange(ex.Value.P / 100f, ground - 0.01f, ground + 1.2f);
        }

        // ------------------------------------------------------------------ 峡谷：崖顶与谷底不能互相攻击（WLD-80、86）

        static int Verdicts(EventLog log, int a, int b, HitVerdict v)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
            {
                var e = log.Recent[i];
                if (e.Type == MatchEventType.Hit && e.A == a && e.B == b && e.D == (int)v) n++;
            }
            return n;
        }

        [Fact]
        public void PlateauAndCanyonFloorCannotAttackEachOtherExceptFlyingUnits()
        {
            int m, p;
            var s = MonsterAndBait(Landform.Canyon, out m, out p); var L = s.Rules.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            float top = c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 1f;
            var rifle = s.Rules.Weapons[MatchRuleSet.WeaponRifle]; var claw = s.Rules.Weapons[MatchRuleSet.WeaponClaw];
            float pMax = s.Rules.Units[s.E[p].Unit].MaxShield, mMax = s.Rules.Units[s.E[m].Unit].MaxShield;
            int wild = s.Rules.WildFaction;

            // 分带是地形上的数据：谷底一带、崖顶一带，中间的坡不属于任何一带
            Put(s, p, x, top); Put(s, m, x, c + 10f);
            Assert.Equal(2, s.BandOf(p)); Assert.Equal(1, s.BandOf(m));
            Assert.Equal(0, t.Band(L.CanyonPlateauHeight * 0.5f));

            // 崖顶打谷底：无效；谷底打崖顶：同样无效
            s.Damage(p, 0, m, rifle);
            Assert.Equal(mMax, s.E[m].Shield);
            Assert.Equal(1, Verdicts(log, p, m, HitVerdict.Blocked));
            s.Damage(m, wild, p, claw);
            Assert.Equal(pMax, s.E[p].Shield);
            Assert.Equal(1, Verdicts(log, m, p, HitVerdict.Blocked));

            // 飞行中的玩家不受限：打得到谷底，也被谷底打得到
            Put(s, p, x, top, 3f); s.E[p].M.Flight = MatchRuleSet.MaxFlight; s.E[p].M.Hover = true;
            Assert.Equal(0, s.BandOf(p));
            s.Damage(p, 0, m, rifle);
            Assert.True(s.E[m].Shield < mMax);
            s.Damage(m, wild, p, claw);
            Assert.True(s.E[p].Shield < pMax);

            // 站在坡上（两带之间）的人与两边都能互相攻击
            s.E[p].M.Hover = false; s.E[p].M.Y = L.CanyonPlateauHeight * 0.5f; s.E[m].Shield = mMax;
            s.Damage(p, 0, m, rifle);
            Assert.True(s.E[m].Shield < mMax);

            // 会飞的怪物不受限
            int fm, fp;
            var s2 = MonsterAndBait(Landform.Canyon, out fm, out fp, 4f);
            Put(s2, fp, x, top); Put(s2, fm, x, c + 10f);
            s2.Step();
            Assert.Equal(2, s2.BandOf(fp)); Assert.Equal(0, s2.BandOf(fm));
            s2.Damage(fm, s2.Rules.WildFaction, fp, claw);
            Assert.True(s2.E[fp].Shield < pMax);
            s2.Damage(fp, 0, fm, rifle);
            Assert.True(s2.E[fm].Shield < mMax);
        }

        [Fact]
        public void BeamFromThePlateauDoesNotHurtTheCanyonFloorThroughTheRealHitPath()
        {
            // 走真实的出手路径（输入、前摇、瞄准、伤害管线）。崖高 24 米，超出所有武器的射程，所以只为这条测试把激光的射程调到够得着
            var r = Zone(Landform.Canyon, 1, 1);
            r.Weapons[MatchRuleSet.WeaponLaser].Range = 80f;
            r.Units[MatchRuleSet.UnitMonster].AggroRange = 0f; // 怪物不动
            var s = new Simulation(r); var L = r.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitLaser), m = First(s, EntityKind.Monster);
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, p, x, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 0.5f);   // 崖边
            Put(s, m, x, c - 10f);                                                 // 谷底，河对岸
            float mMax = r.Units[s.E[m].Unit].MaxShield; s.E[m].Shield = mMax;
            Run(s, 3);
            Assert.True(s.Vis[0][m], "the monster on the canyon floor should be visible from the cliff edge");
            float aim = -1.5707964f; // 朝 -z
            for (int k = 0; k < 30; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            Assert.True(Verdicts(log, p, m, HitVerdict.Blocked) > 0, "the beam never reached the hit path");
            Assert.Equal(0, Verdicts(log, p, m, HitVerdict.Hit));
            Assert.Equal(mMax, s.E[m].Shield);

            // 同一个位置升空（飞行中）：打得到
            log.Recent.Clear();
            s.E[p].M.Flight = MatchRuleSet.MaxFlight; s.E[p].M.Y += 2f; s.E[p].M.Hover = true;
            for (int k = 0; k < 30; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            Assert.True(Verdicts(log, p, m, HitVerdict.Hit) > 0, "a flying player should hit the canyon floor");
            Assert.True(s.E[m].Shield < mMax);
        }

        [Fact]
        public void GrenadeThrownFromThePlateauIsDetonatedOverTheCanyon() // WLD-86
        {
            int m, p;
            var r = Zone(Landform.Canyon, 1, 1);
            var s = new Simulation(r); var L = r.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            p = s.JoinPlayer(0, MatchRuleSet.UnitGrenade); m = First(s, EntityKind.Monster);
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            float edge = c + L.CanyonFloorHalfWidth + L.CanyonWallWidth;
            Put(s, p, x, edge + 3f);
            Put(s, m, x, c + L.CanyonFloorHalfWidth - 2f);        // 谷底，就在崖下
            float mMax = r.Units[s.E[m].Unit].MaxShield; s.E[m].Shield = mMax;
            float aim = -1.5707964f;
            for (int k = 0; k < 10; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            for (int k = 0; k < 150; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, 0), seq++, 0, -1f); s.Step(); }
            var ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "grenade never exploded");
            // 飞到谷底一带的上空就被引爆：在半空，离出手处不远；没有它本来会一路落到谷底
            Assert.True(ex.Value.P / 100f > t.BandHighAbove, "grenade exploded at height " + ex.Value.P / 100f + ", not in the air over the canyon");
            Assert.True(ex.Value.Z < edge && ex.Value.Z > c, "grenade exploded at z-c " + (ex.Value.Z - c));
            Assert.Equal(mMax, s.E[m].Shield);
        }

        // ------------------------------------------------------------------ 平地不变

        [Fact]
        public void FlatArenasHaveNoHeightfieldAndTheirTerrainAnswersAsBefore()
        {
            var rng = new Rng(11);
            foreach (string name in MatchRuleSet.Names)
            {
                var r = MatchRuleSet.Create(name);
                if (r.LandformTerrain) continue;
                if (r.SolidLevel != null) continue;   // 带方块体的场地不是“只有平地与格子掩体”的场地，由 SolidTests 查
                var s = new Simulation(r); var t = s.Terrain;
                Assert.Null(t.Solids);
                Assert.Null(t.H); Assert.Null(t.Surface);
                Assert.Equal(Terrain.NoWater, t.WaterLevel);
                Assert.Equal(1f, t.NavCell); Assert.Equal(t.N, t.NavN);
                Assert.Equal(0, t.Band(-5f)); Assert.Equal(0, t.Band(0f)); Assert.Equal(0, t.Band(500f));
                int rounds = r.TerrainTemplates == null ? 1 : r.TerrainTemplates.Length;
                for (int round = 0; round < rounds; round++)
                {
                    if (round > 0) t.LoadArenaTemplate(0, r.TerrainTemplates[round], r.Octagon, r.Zones);
                    for (int k = 0; k < 4000; k++)
                    {
                        float x = rng.Range(-2f, r.ArenaSize + 2f), z = rng.Range(-2f, r.ArenaSize + 2f), y = rng.Range(0f, 3f), rad = rng.Range(0.3f, 0.7f);
                        float x2 = x + rng.Range(-1f, 1f), z2 = z + rng.Range(-1f, 1f);
                        Assert.Equal(0f, t.FieldHeight(x, z));
                        Assert.False(t.Quicksand(x, z));
                        Assert.True(t.WaterDepth(x, z) < -900f);
                        // 通行规则在平地上就是原来的“身体有没有碰到掩体”
                        Assert.Equal(t.Blocked3(0, x2, z2, rad, y), t.MoveBlocked(0, x, z, x2, z2, rad, y));
                        // 弹道：在地面以下，或在掩体里
                        if (y > 0f) Assert.True(t.BlocksAt(0, new Vec2(x, z), -y));
                        if (t.ShapeOf(0).Shell) continue;
                        // 脚下的地面：原来的算法（圆盖住的格子里最高的顶面；顶棚只在人已经在它上面时才算；边界不算）
                        float g = 0f;
                        for (int cz = (int)Math.Floor(z - rad); cz <= (int)Math.Floor(z + rad); cz++)
                            for (int cx = (int)Math.Floor(x - rad); cx <= (int)Math.Floor(x + rad); cx++)
                            {
                                int kind = t.Kind(cx, cz);
                                float h = kind == 1 ? t.CoverHeight : kind == 3 && y >= t.RoofTop - 0.05f ? t.RoofTop : 0f;
                                if (h > g) g = h;
                            }
                        Assert.Equal(g, t.Ground(0, x, z, rad, y));
                        // 地面单位“能不能直走”与只看掩体的视线查询是同一回事（起点在场地里面时）
                        var a = new Vec2(rng.Range(1f, r.ArenaSize - 1f), rng.Range(1f, r.ArenaSize - 1f)); var b = new Vec2(rng.Range(1f, r.ArenaSize - 1f), rng.Range(1f, r.ArenaSize - 1f));
                        Assert.Equal(t.Los(0, a, b), t.WalkClear(0, a, b));
                    }
                }
            }
        }

        [Fact]
        public void FlatLandformPlaysLikeAnEmptyArena()
        {
            // 地貌“平地”是有高度场的地形，只是高度全为 0、没有水：玩家在上面走、跳、落地，与没有高度场的空场地逐位相同
            var zr = Zone(Landform.Flat);
            zr.Growth.Enabled = false; // 这条比的是地形：成长线（血瓶的充能次数在运动状态里）关掉，两边才是同一种对局
            var flat = new MatchRuleSet { Name = "t", ArenaSize = 768f, TerrainTemplates = new[] { "open" }, DynamicJoin = true, Ceiling = zr.Ceiling,
                                          Weapons = MatchRuleSet.DefaultWeapons(), Units = MatchRuleSet.DefaultUnits(), Factions = new[] { new FactionSetup { Players = 4, Spawn = zr.Factions[0].Spawn } } };
            var a = new Simulation(zr); var b = new Simulation(flat);
            Assert.NotNull(a.Terrain.H); Assert.Null(b.Terrain.H);
            int pa = a.JoinPlayer(0, MatchRuleSet.UnitSword), pb = b.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.Equal(pa, pb);
            var rng = new Rng(5);
            for (int k = 0; k < 900; k++)
            {
                var move = new Vec2(rng.Range(-1f, 1f), rng.Range(-1f, 1f)); float aim = rng.Range(0f, 6.28f);
                byte buttons = (byte)((rng.Next01() < 0.05f ? InputCmd.Jump : 0) | (rng.Next01() < 0.1f ? InputCmd.Light : 0) | (rng.Next01() < 0.02f ? InputCmd.Dodge : 0));
                var cmd = InputCmd.From(move, aim, buttons, 2f);
                a.SubmitInput(pa, cmd, (uint)(k + 1), 0, -1f); b.SubmitInput(pb, cmd, (uint)(k + 1), 0, -1f);
                a.Step(); b.Step();
                float err;
                Assert.True(MotorState.Same(in a.E[pa].M, in b.E[pb].M, ArenaShape.Flat, 0f, out err), "tick " + k + ": motor states differ by " + err);
            }
            Assert.Equal(a.StateHash(), b.StateHash());
        }

        // ------------------------------------------------------------------ 联网：产区里的预测

        [Theory]
        [InlineData(Landform.Plain, 300f)]
        [InlineData(Landform.Canyon, 150f)]
        [InlineData(Landform.Archipelago, 200f)]
        public void ClientPredictionNeedsNoCorrectionOnSlopesWaterAndCliffs(Landform lf, float roam)
        {
            // 4 个真实的客户端在产区里游走 120 秒（150 毫秒延迟、1% 丢包）：上坡下坡、涉水、跌下悬崖，服务器一次都不用纠正
            var r = NetHarness.Run(Zone(lf, 1, 40), 2, 4, 120, 3, 66, false, true, roam);
            Assert.Equal(0.0, r.CorrectionsPerMin);
            Assert.True(r.MaxY - r.MinY > 3f, lf + ": simulated players stayed on level ground (" + r.MinY + " to " + r.MaxY + ")");
            if (lf != Landform.Plain) Assert.True(r.WadeTicks > 100, lf + ": nobody waded");
            Assert.True(r.KbpsDown > 0);
        }
    }
}
