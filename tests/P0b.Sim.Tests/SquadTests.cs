using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>战术小队 PvP 的场地和几条通用规矩（SQD-08 至 SQD-14）；在新写法 pvp-squad 上查。玩法本身（旗、船、肉鸽元素、决战）在 PvpSquadTests。</summary>
    public partial class SquadTests
    {
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public MatchEvent Last(MatchEventType t) { MatchEvent r = default(MatchEvent); foreach (var e in All) if (e.Type == t) r = e; return r; }
            public int Count(MatchEventType t) { int n = 0; foreach (var e in All) if (e.Type == t) n++; return n; }
        }

        static Simulation Start(out Log log, out int a, out int b, params string[] tuning)
        {
            // 这些测试查的是旗、船、道具这些玩法，站位按平地算：固定用平地图（地貌本身由 TheSquadArenaIsARandomLandform… 查）
            var all = new string[tuning.Length + 1]; all[0] = "Squad.Landforms=flat"; Array.Copy(tuning, 0, all, 1, tuning.Length);
            var r = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = all });
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            a = s.JoinPlayer(0, Rifle); b = s.JoinPlayer(1, Rifle);
            Assert.True(a >= 0 && b >= 0);
            s.Step();
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            return s;
        }

        static void Kill(Simulation s, int target) { s.Damage(-1, -1, 0, target, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        static void Run(Simulation s, double seconds) { for (int k = 0; k < (int)(seconds * s.Rules.TickHz); k++) s.Step(); }

        // 老的小队那一套（squad-4v4、Squad.cs 里的 InitSquad、StepSquad、几个判胜负的）r503 删了，这里原来查它的六条跟着删了，新写法的测试在 PvpSquadTests、PvpSquadEntryTests：
        // TheSquadModeHasNoRobotsAShipPerSideAndFifteenUpgradeItems…、DestroyingTheEnemyShipWins、APlayerShootsTheEnemyShipDown…ClientSees…（老的协议那一段）、
        // HoldingTheFlagInTheMiddleForTenMinutesInTotalWins、AfterTwentyMinutesNobodyRespawns…（连同 Squad.WinConditions 的写法检查）、AfterASquadMatchEnds…ServerStartsTheNextMatch（自动再开一局）。
        // 留下的是场地（对称地貌、出生点）、三角雷打船、分出胜负后不能动这几条，都改成在 pvp-squad 上查。

        // 小队自动对局里查出来的：平地视线（Terrain.Los 不带高度的那一版）在终点正好落在格子边上时（整数坐标，运输船就停在这种地方）
        // 会从终点旁边迈过去、一直查到场地边的墙，面对面站着却“看不见”。只有朝 +X、+Z 方向看才会碰到，所以表现成 0 方打不动 1 方的船。
        [Fact]
        public void SightAcrossOpenGroundToAPointExactlyOnACellEdgeIsNotBlockedFromEitherSide()
        {
            var t = new Terrain(80f);
            var ship0 = new Vec2(6f, 40f); var ship1 = new Vec2(74f, 40f);
            for (int k = -20; k <= 20; k++)
            {
                float dz = k * 0.013f;
                Assert.True(t.Los(0, new Vec2(71.05f, 40f + dz), ship1), "towards +X, offset " + dz);
                Assert.True(t.Los(0, new Vec2(8.95f, 40f + dz), ship0), "towards -X, offset " + dz);
                Assert.True(t.Los(0, new Vec2(40f + dz, 71.05f), new Vec2(40f, 74f)), "towards +Z, offset " + dz);
                Assert.True(t.Los(0, new Vec2(40f + dz, 8.95f), new Vec2(40f, 6f)), "towards -Z, offset " + dz);
            }
        }

        // SQD-08（用户 2026-12-11）：“三角雷百分比伤害对运输船和建筑伤害都降低为3%，不能让玩家依赖”
        [Fact]
        public void ATriMineTakesThreePercentOffATransportShipAndAThirdOffAPlayer()
        {
            var rules = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 3, DynamicJoin = true });
            var mine = rules.Weapons[MatchRuleSet.WeaponTriMine];
            Assert.Equal(0.03f, mine.StructureShieldFraction);
            Assert.Equal(0.33f, mine.MaxShieldFraction);
            Assert.True(rules.Units[MatchRuleSet.UnitShip].Structure);
            Log log; int a, b;
            var s = Start(out log, out a, out b);
            s.Wear(a, Loadout.Parse(rules.Equip.WeaponItem(Rifle) + ";sec:mine"));
            int ship = s.PveShipOf(1);
            float throwDist = rules.Growth.Mine.ThrowDist;
            // 甲站在对方的船西边、正好一扔的距离上；乙（对方玩家）站在船边上：一颗雷同时炸到船和乙
            s.E[a].M.Pos = s.E[ship].M.Pos + new Vec2(-throwDist - 3f, 0f);
            s.E[b].M.Pos = s.E[ship].M.Pos + new Vec2(-3.5f, 0f); s.E[b].M.InvulnLeft = 0; s.E[b].M.SafeLeft = 0;
            float shipFull = s.MaxShieldOf(ship), playerFull = s.MaxShieldOf(b);
            s.E[ship].Shield = shipFull; s.E[b].Shield = playerFull;
            uint seq = 1;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), seq++, 0, -1f); s.Step();
            Run(s, rules.Growth.Mine.FlightSec + rules.Growth.Mine.FuseSec + 0.2);
            Assert.Equal(1, log.Count(MatchEventType.Explode));
            Assert.Equal(shipFull * 0.97f, s.E[ship].Shield, 0);
            Assert.True(s.E[b].Shield <= playerFull * 0.67f + 1f && s.E[b].Shield >= playerFull * 0.66f - 1f, "the player next to the ship has " + s.E[b].Shield + " of " + playerFull);
        }

        // SQD-09、SQD-13（用户 2026-12-11 16:54）：“暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”
        [Theory]
        [InlineData("pvp-squad", "flat")]
        [InlineData("pvp-squad", "plain")]
        [InlineData("pvp-squad", "desert")]
        [InlineData("pvp-squad", "canyon")]
        [InlineData("pvp-squad", "ruins")]
        [InlineData("pvp-dualship", "flat")]
        [InlineData("pvp-dualship", "plain")]
        [InlineData("pvp-dualship", "desert")]
        [InlineData("pvp-dualship", "ruins")]
        public void TheSquadArenaIsARandomLandformWhoseRightHalfIsTheMirrorImageOfItsLeftHalf(string mode, string landform)
        {
            int differentMaps = 0; string first = null;
            for (int seed = 1; seed <= 4; seed++)
            {
                var r = MatchRuleSet.Create(mode, new MatchParams { Seed = seed, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=" + landform } });
                Assert.True(r.LandformTerrain);
                Assert.Equal(landform, r.Landform.ToString().ToLowerInvariant());
                var s = new Simulation(r);
                var t = s.Terrain; int n = t.N; var sb = new System.Text.StringBuilder();
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        Assert.True(t.Kind(x, z) == t.Kind(n - 1 - x, z), mode + " " + landform + " seed " + seed + ": cell " + x + "," + z + " differs from its mirror");
                        sb.Append((char)('0' + t.Kind(x, z)));
                    }
                // 地面的高度、水也左右对称
                for (int k = 0; k < 400; k++)
                {
                    float x = 1f + (k % 20) * (r.ArenaSize * 0.5f - 2f) / 20f, z = 1f + (k / 20) * (r.ArenaSize - 2f) / 20f;
                    Assert.Equal(t.FieldHeight(x, z), t.FieldHeight(r.ArenaSize - x, z), 3);
                    sb.Append((int)(t.FieldHeight(x, z) * 10f)).Append(',');
                }
                if (first == null) first = sb.ToString(); else if (first != sb.ToString()) differentMaps++;
                // 旗在中线上；两条船、每一对出生点互为镜像；出生点站得住，走得到旗
                Assert.Equal(r.ArenaSize * 0.5f, t.FlagSpot.X, 3);
                Vec2 a = t.ShipSpots[0], b = t.ShipSpots[1];   // 船停的位置是场地定的（小队、双船的船都停在这上面）
                Assert.True(Math.Abs(a.X + b.X - r.ArenaSize) < 0.01f && Math.Abs(a.Z - b.Z) < 0.01f, "the ships are not mirror images: " + a.X + "," + a.Z + " and " + b.X + "," + b.Z);
                Assert.Equal(r.Squad.SpawnPoints, s.SquadSpawns[0].Length);
                var toFlag = new DistanceField(t.NavN);
                toFlag.Build(t, (int)Math.Floor(t.FlagSpot.X / t.NavCell), (int)Math.Floor(t.FlagSpot.Z / t.NavCell));
                for (int k = 0; k < s.SquadSpawns[0].Length; k++)
                {
                    Vec2 p0 = s.SquadSpawns[0][k], p1 = s.SquadSpawns[1][k];
                    Assert.True(Math.Abs(p0.X + p1.X - r.ArenaSize) < 0.01f && Math.Abs(p0.Z - p1.Z) < 0.01f);
                    Assert.False(t.CircleBlocked(0, p0.X, p0.Z, 0.6f)); Assert.False(t.CircleBlocked(0, p1.X, p1.Z, 0.6f));
                    Assert.True(toFlag.Reached(p0) && toFlag.Reached(p1), "spawn point " + k + " cannot reach the flag");
                    Assert.True(t.FieldHeight(p0.X, p0.Z) >= t.WaterLevel - 0.01f, "spawn point " + k + " is under water");
                }
            }
            Assert.True(differentMaps >= 2, "the maps are not random: " + differentMaps + " of 3 differ from the first");
        }

        // 代打落在寻路没有的格子上（深水边上、深水里、陡坡上）时，照通行规则走得出去；要去的地方本身走不了时改去它旁边能走的地
        [Fact]
        public void ABotStandingWhereThePathGridHasNoCellWalksOutTheWayTheMovementRuleAllows()
        {
            var r = MatchRuleSet.Create("pvp-dualship", new MatchParams { Seed = 5, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=archipelago" } });
            Assert.Equal(Landform.Archipelago, r.Landform);
            var s = new Simulation(r); var t = s.Terrain; var v = new WorldView(s, 0);
            int inWater = 0, onLand = 0, pits = 0;
            for (float z = 2f; z < r.ArenaSize - 2f; z += 1.7f)
                for (float x = 2f; x < r.ArenaSize - 2f; x += 1.7f)
                {
                    var p = new Vec2(x, z); Vec2 escape;
                    bool open = t.NavOpen((int)Math.Floor(x / t.NavCell), (int)Math.Floor(z / t.NavCell));
                    Assert.Equal(!open, v.OffWalkableGround(p, out escape));
                    var near = v.NearestWalkable(p);
                    Assert.True(t.NavOpen((int)Math.Floor(near.X / t.NavCell), (int)Math.Floor(near.Z / t.NavCell)), "the nearest walkable spot to " + x + "," + z + " is not walkable");
                    if (open) { onLand++; Assert.Equal(p.X, near.X); Assert.Equal(p.Z, near.Z); continue; }
                    Assert.True(Math.Abs(escape.Len - 1f) < 0.01f);
                    if (t.WaterDepth(x, z) <= 0f || t.Steep(x, z)) continue;
                    inWater++;
                    // 站在水里：迈出去的那一步没有被“深水只能往浅处走”挡住
                    var to = p + escape * 0.5f;
                    float depthHere = t.WaterDepth(x, z), depthThere = t.WaterDepth(to.X, to.Z);
                    // 水底的小坑：四周一步之外全都更深，照 WLD-87 哪边都迈不出去（人也一样，只能跳），这种点不查
                    bool pit = true;
                    for (int k = 0; k < 16 && pit; k++) pit = t.WaterDepth(x + 0.5f * (float)Math.Cos(k * Math.PI / 8.0), z + 0.5f * (float)Math.Sin(k * Math.PI / 8.0)) > depthHere;
                    if (pit) { pits++; continue; }
                    Assert.True(depthThere <= t.DeepWaterDepth || depthThere <= depthHere, "from " + x + "," + z + " (depth " + depthHere + ") the way out leads into deeper water (" + depthThere + ")");
                }
            Assert.True(inWater > 100 && onLand > 100, "the map has " + inWater + " water samples and " + onLand + " land samples");
            Assert.True(pits * 50 < inWater, pits + " of " + inWater + " water samples are pits with no way out on foot");
            // 平地场地没有这种地方
            var flat = new Simulation(MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 5, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=flat" } }));
            Vec2 none; Assert.False(new WorldView(flat, 0).OffWalkableGround(flat.FlagPos, out none));
        }

        // 每一局按种子从 Squad.Landforms 里挑一种地貌；客户端握手时从同样的参数挑到同一种、生成同一张地形（它只收到规则名、种子与调参）
        [Fact]
        public void EachSquadMatchPicksItsLandformFromTheSeedAndTheClientBuildsTheSameGround()
        {
            var seen = new System.Collections.Generic.HashSet<Landform>();
            for (int seed = 1; seed <= 24; seed++)
            {
                var r = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = seed, DynamicJoin = true });
                seen.Add(r.Landform);
                var s = new Simulation(r);
                var again = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = seed, DynamicJoin = true });
                Assert.Equal(r.Landform, again.Landform);
                var c = new Terrain(again.ArenaSize); c.LoadZone(again);
                Assert.Equal(s.Terrain.N, c.N);
                for (int z = 0; z < c.N; z++) for (int x = 0; x < c.N; x++) Assert.True(s.Terrain.Kind(x, z) == c.Kind(x, z), "seed " + seed + ": the client's cell " + x + "," + z + " differs");
                Assert.Equal(s.Terrain.Obstacles.Length, c.Obstacles.Length);
                Assert.Equal(s.FlagPos.Z, c.FlagSpot.Z);
            }
            Assert.True(seen.Count >= 4, "24 seeds gave only " + seen.Count + " landforms");
            // SQD-14（用户 2026-12-11 21:46）：“群岛不进小队模式”；双船仍然有群岛
            Assert.DoesNotContain(Landform.Archipelago, seen);
            Assert.DoesNotContain("archipelago", MatchRuleSet.Create("pvp-squad").Squad.Landforms);
            Assert.Contains("archipelago", MatchRuleSet.Create("pvp-dualship").Squad.Landforms);
            Assert.Equal(30000f, MatchRuleSet.Create("pvp-squad").Units[MatchRuleSet.UnitShip].MaxShield);   // 小队的船（双船的船更脆，8000，DSH-08；原来在双船那条测试里核对）
            var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 1, Tuning = new[] { "Squad.Landforms=moon" } }));
            Assert.Contains("moon", ex.Message);
        }
    }
}
