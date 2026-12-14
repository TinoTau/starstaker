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
    public partial class LandformTests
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

        // ------------------------------------------------------------------ 平地不变

    }
}
