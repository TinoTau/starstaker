// 双船迁移第二步（TPL-R124、R125；设计文档 V0.27.6 第一百四十四、一百四十七节）：双船做成产区 PvP 那一套上的第二张模版表（pvp-dualship）。
// 200 米对称地貌，两边都乘船、都没有堡垒；船每方一艘、各记归属。
//   胜负：任一方的船被打掉对方赢；20 分钟进决战（不能复活、安全区失效），先被全灭的一方输；5 分钟到时没有一方全灭、同一步双方全灭都是平局；不看外墙（没有堡垒）。
//   出生、复活：两边都在自己船边的那几个复活点，按安全区的规矩。运兵舱：两边都只能投在己方单位附近（没有车间可走出来）。
//   机器人全照产区 PvP：每方 100 台、五种主武器、名单和修理包、打人减半；对方的机器人被打掉时掉肉鸽元素。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class DualShipPvpTests
    {
        const string Name = "pvp-dualship";
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public List<MatchEvent> Of(MatchEventType t) { return All.Where(e => e.Type == t).ToList(); }
        }

        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            var tuning = new[] { "Squad.Landforms=flat" }.Concat(more).ToArray();
            return MatchRuleSet.Create(Name, new MatchParams { Seed = 5, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        }
        /// <summary>每方一个人入场，开战。p[f] 是 f 方的那个人。</summary>
        static Simulation Match(out int[] p, out Log log, params string[] more)
        {
            var s = new Simulation(Rules(1, more)); log = new Log(); s.Events = log;
            p = new[] { s.JoinPlayer(0, Rifle), s.JoinPlayer(1, Rifle) };
            Assert.True(p[0] >= 0 && p[1] >= 0);
            s.Step();
            Assert.True(s.MatchRunning);
            return s;
        }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        /// <summary>打倒（环境伤害）。刚入场、刚复活的人在自己的圈里无敌：先把无敌去掉。</summary>
        static void Kill(Simulation s, int e) { s.E[e].M.SafeLeft = 0; s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        static void Put(Simulation s, int e, Vec2 at) { s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0, 0); s.E[e].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f; }
        static List<int> Robots(Simulation s, int f) { var l = new List<int>(); for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == f && s.E[e].Alive && s.E[e].Deployed) l.Add(e); return l; }
        /// <summary>投一舱；返回被拒绝的原因（0 是没被拒绝，这时等它落地）。</summary>
        static int Drop(Simulation s, Log log, int f, Vec2 at)
        {
            int refused = log.Of(MatchEventType.PodRefused).Count;
            s.SubmitDeployPod(f, at, at); s.Step();
            var now = log.Of(MatchEventType.PodRefused);
            int why = now.Count > refused ? now[now.Count - 1].B : 0;
            if (why == 0) Run(s, s.Rules.Pods.DropDelaySec + 0.2f);
            return why;
        }
        /// <summary>船侧面（南北向）离船身最近的一块空地。</summary>
        static Vec2 Beside(Simulation s, Vec2 ship, float radius)
        {
            for (float d = radius + 6f; d < radius + 40f; d += 2f)
                foreach (float sign in new[] { 1f, -1f })
                {
                    var q = new Vec2(ship.X, ship.Z + sign * d);
                    if (q.Z > 4f && q.Z < s.Rules.ArenaSize - 4f && !s.Terrain.CircleBlocked(Terrain.MainRoom, q.X, q.Z, 2.5f)) return q;
                }
            throw new InvalidOperationException("no open ground beside the ship");
        }
        static float NearestSpawn(Simulation s, int f, Vec2 at) { return s.SquadSpawns[f].Min(q => (q - at).Len); }

        // 模版：产区 PvP 那一套（不是老的小队那一套）；两边对等，各有船和运兵舱，都在自己船边；没有堡垒、没有土著、没有仓库；决战到时是平局；地貌的招牌事件不开
        [Fact]
        public void TwoEqualSidesEachWithAShipAndPodsOnTheZoneMatchSystemWithNoFortress()
        {
            var r = Rules(1);
            Assert.Contains(Name, MatchRuleSet.Names);
            Assert.True(r.Pve.Enabled && r.Pve.Pvp && r.Pve.Active);
            Assert.True(r.MirroredGround && r.LandformTerrain); Assert.Equal(200f, r.ArenaSize);
            Assert.Equal(2, r.Factions.Length); Assert.True(r.IsHostile(0, 1));
            Assert.True(r.Pve.Ship && r.Pve.ShipEachSide);
            for (int f = 0; f < 2; f++)
            {
                Assert.Equal(4, r.Factions[f].Players); Assert.True(r.Factions[f].HasPods);
                Assert.True(r.Pve.HasShip(f)); Assert.Equal(SidePlace.OwnShip, r.Factions[f].Place);
            }
            Assert.True(Forts.IsNone(r.Pve.Fort.Layout)); Assert.False(r.Pve.HasLandlord);
            Assert.Equal(0, r.Pve.CivLevel); Assert.Equal(0, r.Pve.MaxMonsters); Assert.False(r.Pve.Warehouse); Assert.False(r.Pve.Build.Enabled);
            Assert.Equal(1200f, r.Pve.MatchSec); Assert.Equal(300f, r.Pve.PvpShowdownSec); Assert.True(r.Pve.PvpTimeoutDraw);
            Assert.Equal(30f, r.SafeInvulnSec); Assert.True(r.Growth.Enabled);
            Assert.All(r.Pve.Lands, land => Assert.Equal(ZoneEvent.None, land.Event));
            // 产区 PvP 的地貌事件还在（这一条只管双船）
            Assert.Contains(MatchRuleSet.Create("pvp-zone").Pve.Lands, land => land.Event != ZoneEvent.None);
        }

        // 机器人全照产区 PvP（TPL-R124）：两张表的运兵舱、机器人的身板和倍率、船的血量逐项一样
        [Fact]
        public void TheRobotsAndPodsAreTheSameAsZonePvp()
        {
            var d = Rules(1); var z = MatchRuleSet.Create("pvp-zone");
            Assert.Equal(z.Pods.TotalUnits, d.Pods.TotalUnits); Assert.Equal(z.Pods.PodSize, d.Pods.PodSize);
            Assert.Equal(z.Pods.StartCharges, d.Pods.StartCharges); Assert.Equal(z.Pods.MaxCharges, d.Pods.MaxCharges); Assert.Equal(z.Pods.ChargeIntervalSec, d.Pods.ChargeIntervalSec);
            Assert.Equal(z.Pods.ProduceEverySec, d.Pods.ProduceEverySec); Assert.Equal(z.Pods.PodUnitDefs, d.Pods.PodUnitDefs);
            Assert.Equal(z.Pve.RobotVsUnitMul, d.Pve.RobotVsUnitMul); Assert.Equal(z.Pve.RobotVsBuildingMul, d.Pve.RobotVsBuildingMul); Assert.Equal(z.Pve.ForgedRobotShield, d.Pve.ForgedRobotShield);
            Assert.Equal(0.5f, d.Pve.RobotVsUnitMul); Assert.Equal(1.5f, d.Pve.ForgedRobotShield);
            Assert.Equal(z.Units.Length, d.Units.Length);
            int robots = 0;
            for (int u = 0; u < z.Units.Length; u++)
            {
                Assert.Equal(z.Units[u].Name, d.Units[u].Name); Assert.Equal(z.Units[u].Weapon, d.Units[u].Weapon);
                if (!z.Units[u].Name.StartsWith("robot-", StringComparison.Ordinal)) continue;   // 机器人的身板（临时的、每种主武器的）
                robots++; Assert.Equal(z.Units[u].MaxShield, d.Units[u].MaxShield); Assert.Equal(z.Units[u].Speed, d.Units[u].Speed);
            }
            Assert.True(robots >= 2 + 5, "expected the two base robots and one unit per main weapon, found " + robots);
            Assert.Equal(8000f, d.Units[MatchRuleSet.UnitShip].MaxShield);
            Assert.Equal(z.Growth.RobotElementChance, d.Growth.RobotElementChance);
        }

        // 船每方一艘、各记归属，停在对称地貌给的位置上（左右对称）；没有堡垒，一栋建筑都没有
        [Fact]
        public void EachSideHasItsOwnShipOnTheMirroredGround()
        {
            var s = new Simulation(Rules(1));
            Assert.False(s.Terrain.HasFort); Assert.Equal(0, s.Terrain.FortBuildings);
            Assert.Equal(2, s.Terrain.ShipSpots.Length);
            int a = s.PveShipOf(0), b = s.PveShipOf(1);
            Assert.True(a >= 0 && b >= 0 && a != b);
            for (int f = 0; f < 2; f++)
            {
                int ship = s.PveShipOf(f);
                Assert.True(s.IsPveShip(ship)); Assert.True(s.E[ship].Alive); Assert.Equal(f, s.E[ship].Faction);
                Assert.Equal(MatchRuleSet.UnitShip, s.E[ship].Unit); Assert.Equal(8000f, s.E[ship].Shield);
                Assert.Equal(s.Terrain.ShipSpots[f].X, s.E[ship].M.Pos.X); Assert.Equal(s.Terrain.ShipSpots[f].Z, s.E[ship].M.Pos.Z);
            }
            Assert.Equal(s.Rules.ArenaSize - s.E[a].M.Pos.X, s.E[b].M.Pos.X, 3); Assert.Equal(s.E[a].M.Pos.Z, s.E[b].M.Pos.Z, 3);
            Assert.True(s.E[a].M.Pos.X < 100f);
            Assert.Equal(-1, s.PveShipOf(2)); Assert.False(s.IsPveShip(0));
            // 产区 PvP 还是全场一艘，归进攻方
            var z = new Simulation(MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true }));
            Assert.Equal(-1, z.PveShipOf(z.Rules.Pve.Defenders)); Assert.Equal(z.PveShipEntity, z.PveShipOf(z.Rules.Pve.Attackers)); Assert.False(z.IsPveShip(z.PveShipEntity + 1));
        }

        // 六种地貌都摆得下：两艘船、每方三个复活点
        [Theory]
        [InlineData("flat")]
        [InlineData("plain")]
        [InlineData("desert")]
        [InlineData("canyon")]
        [InlineData("archipelago")]
        [InlineData("ruins")]
        public void EveryLandformHoldsTheTwoShipsAndTheirSpawnPoints(string landform)
        {
            var r = MatchRuleSet.Create(Name, new MatchParams { Seed = 5, Party = 1, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=" + landform } });
            var s = new Simulation(r);
            Assert.Equal(landform, r.Landform.ToString().ToLowerInvariant());
            for (int f = 0; f < 2; f++)
            {
                Assert.True(s.E[s.PveShipOf(f)].Alive);
                Assert.Equal(3, s.SquadSpawns[f].Length);
                Assert.Equal(3, s.Terrain.SafeRings.Count(ring => ring.Faction == f));
            }
            s.JoinPlayer(0, Rifle); s.JoinPlayer(1, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            Run(s, 3f);
            Assert.False(s.Ended);
        }

        // 出生、复活：两边都在自己船边的那几个复活点（场地摆的），每个点一小圈己方的安全区；入场、复活后无敌；能自己选复活点
        [Fact]
        public void BothSidesSpawnAndRespawnAtTheSpawnPointsBesideTheirOwnShip()
        {
            var s = Match(out int[] p, out Log log);
            var r = s.Rules;
            Assert.Equal(6, s.Terrain.SafeRings.Length);
            for (int f = 0; f < 2; f++)
            {
                Assert.Equal(3, s.SquadSpawns[f].Length);
                Vec2 ship = s.E[s.PveShipOf(f)].M.Pos;
                foreach (var q in s.SquadSpawns[f])
                {
                    Assert.InRange((q - ship).Len, r.Squad.SpawnRing - 0.01f, r.Squad.SpawnRing + 0.01f);
                    Assert.Contains(s.Terrain.SafeRings, ring => ring.Faction == f && ring.At.X == q.X && ring.At.Z == q.Z && ring.Radius == r.Pve.PvpSpawnSafeRadius);
                }
                Assert.InRange(NearestSpawn(s, f, s.E[p[f]].M.Pos), 0f, 2f);
                Assert.True(NearestSpawn(s, 1 - f, s.E[p[f]].M.Pos) > 50f);
                Assert.True(s.E[p[f]].M.SafeLeft > 0);   // 入场在自己的圈里无敌
            }
            // 复活：回到自己船边；选了第 2 个点就在第 2 个点
            for (int f = 0; f < 2; f++)
            {
                s.SubmitSpawnChoice(p[f], 2);
                Kill(s, p[f]); s.Step(); Assert.False(s.E[p[f]].Alive);
                Run(s, r.RespawnSec + 1f);
                Assert.True(s.E[p[f]].Alive);
                Assert.InRange((s.E[p[f]].M.Pos - s.SquadSpawns[f][2]).Len, 0f, 2f);
                Assert.True(s.E[p[f]].M.SafeLeft > 0);
            }
            Assert.False(s.Ended);
        }

        // 运兵舱：两边都只能投在己方单位（玩家、机器人）附近；没有车间可走出来（不放光标的那一下两边都投不出来）
        [Fact]
        public void BothSidesDropPodsOnlyBesideTheirOwnUnitsAndThereIsNoWorkshopToWalkOutOf()
        {
            var s = Match(out int[] p, out Log log);
            for (int f = 0; f < 2; f++)
            {
                Vec2 far = s.SquadSpawns[1 - f][1];                                   // 对方船边：离己方单位远
                Assert.Equal(Simulation.RefusedNoFriendly, Drop(s, log, f, far));
                Assert.NotEqual(0, Drop(s, log, f, Simulation.FromWorkshop));          // 没有车间
                Assert.Empty(Robots(s, f));
                Assert.Equal(0, Drop(s, log, f, s.E[p[f]].M.Pos));                     // 自己脚下：行
                var mine = Robots(s, f);
                Assert.Equal(10, mine.Count);
                Assert.All(mine, e => Assert.True((s.E[e].M.Pos - s.E[p[f]].M.Pos).Len < 30f));
                // 第二舱可以投在己方机器人旁边：人走到场地另一头去了也行
                Vec2 beside = s.E[mine[0]].M.Pos;
                Put(s, p[f], Beside(s, s.E[s.PveShipOf(1 - f)].M.Pos, s.Rules.Units[MatchRuleSet.UnitShip].Radius));
                Assert.True((s.E[p[f]].M.Pos - beside).Len > s.Rules.Pods.MaxDistFromFriendly + 20f);
                Assert.Equal(0, Drop(s, log, f, beside));
                Assert.True(Robots(s, f).Count > 10);
            }
        }

        // 任一方的船被打掉，对方赢，当场结束
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void WhenEitherShipIsDestroyedTheOtherSideWins(int loser)
        {
            var s = Match(out int[] p, out Log log);
            Run(s, 1f);
            Kill(s, s.PveShipOf(loser)); s.Step();
            Assert.True(s.Ended); Assert.True(s.MatchOver);
            Assert.Equal(1 - loser, s.Winner);
            Assert.True(s.E[s.PveShipOf(1 - loser)].Alive);
            var end = log.Of(MatchEventType.MatchEnd); Assert.Single(end); Assert.Equal(1 - loser, end[0].A);
        }

        // 没有堡垒的对局不看外墙（第一步欠的测试，TPL-R124“排除堡垒建筑的条件”）：一段外墙都没有，这一局也不因此结束——开局不结束，进了决战也不结束
        [Fact]
        public void AMatchWithNoFortressIsNotDecidedByOuterWalls()
        {
            var s = Match(out int[] p, out Log log, "Pve.MatchSec=5", "Pve.PvpShowdownSec=60");
            Assert.False(s.Terrain.HasFort); Assert.Equal(0, s.OuterWallsStanding);
            Run(s, 3f);
            Assert.False(s.Ended); Assert.Equal(PvePhase.Swarm, s.Phase);
            Run(s, 4f);
            Assert.True(s.Showdown); Assert.False(s.Ended);
            Assert.Empty(log.Of(MatchEventType.MatchEnd));
        }

        // 决战（TPL-R124“双船需要加上决赛规则”）：到 20 分钟开始，机器人报废、安全区失效、玩家不能复活；先被全灭的一方输
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void InTheShowdownNobodyRespawnsSafeZonesEndAndTheSideWipedOutFirstLoses(int loser)
        {
            var s = Match(out int[] p, out Log log, "Pve.MatchSec=30", "Pve.PvpShowdownSec=60");
            Assert.Equal(0, Drop(s, log, 0, s.E[p[0]].M.Pos)); Assert.Equal(10, Robots(s, 0).Count);
            // 决战以前被打倒：能复活，不算输
            Kill(s, p[loser]); s.Step(); Assert.False(s.E[p[loser]].Alive);
            Run(s, s.Rules.RespawnSec + 1f);
            Assert.True(s.E[p[loser]].Alive); Assert.False(s.Ended); Assert.False(s.Showdown);
            Assert.NotEmpty(s.Terrain.SafeRings);
            Run(s, 30f);
            Assert.True(s.Showdown); Assert.Single(log.Of(MatchEventType.Showdown)); Assert.False(s.Ended);
            Assert.Empty(Robots(s, 0));                                   // 临时机器人报废
            Assert.Empty(s.Terrain.SafeRings); Assert.True(s.Terrain.SafeZonesEnded);
            Assert.Equal(0, s.E[p[0]].M.SafeLeft); Assert.Equal(0, s.E[p[1]].M.SafeLeft);
            Kill(s, p[loser]); s.Step();
            Assert.True(s.Ended); Assert.Equal(1 - loser, s.Winner);      // 决战里先被全灭的一方输
            Run(s, s.Rules.RespawnSec + 1f);
            Assert.False(s.E[p[loser]].Alive);                            // 不再复活
        }

        // 决战里同一步双方都被全灭：没有守方，平局（产区 PvP 是守方赢）
        [Fact]
        public void BothSidesWipedOutInTheSameStepOfTheShowdownIsADraw()
        {
            var s = Match(out int[] p, out Log log, "Pve.MatchSec=3", "Pve.PvpShowdownSec=60");
            Run(s, 4f);
            Assert.True(s.Showdown); Assert.False(s.Ended);
            Kill(s, p[0]); Kill(s, p[1]); s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Draw, s.Phase); Assert.Equal(-1, s.Winner);
        }

        // 决战 5 分钟到时没有一方被全灭：平局，没有赢家（TPL-R125）
        [Fact]
        public void WhenTheShowdownRunsOutWithBothSidesStandingItIsADraw()
        {
            var s = Match(out int[] p, out Log log, "Pve.MatchSec=5", "Pve.PvpShowdownSec=10");
            Run(s, 14f);
            Assert.True(s.Showdown); Assert.False(s.Ended);
            Run(s, 2f);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Draw, s.Phase); Assert.Equal(-1, s.Winner); Assert.True(s.MatchOver);
            Assert.True(s.E[s.PveShipOf(0)].Alive && s.E[s.PveShipOf(1)].Alive);
        }

        // 肉鸽是机器人掉的（TPL-R78、R85）：对方的机器人被己方打掉，地上掉一个元素，只有打掉它的那一方能捡；环境弄坏的不掉。两边一样
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void AnEnemyRobotDestroyedDropsAnElementForTheSideThatKilledIt(int killer)
        {
            var s = Match(out int[] p, out Log log, "Growth.RobotElementChance=1");
            int owner = 1 - killer;
            foreach (int e in p) s.E[e].M.SafeLeft = 0;
            Assert.Equal(0, Drop(s, log, owner, s.E[p[owner]].M.Pos));
            var bots = Robots(s, owner);
            Kill(s, bots[0]);
            Assert.Empty(log.Of(MatchEventType.ElementDropped));
            var rifle = s.Rules.Weapons[s.Rules.Units[Rifle].Weapon];
            Vec2 at = s.E[bots[1]].M.Pos;
            for (int k = 0; k < 400 && s.E[bots[1]].Alive; k++) s.Damage(p[killer], killer, 0, bots[1], rifle, 1e9f, 0, 0, -1);
            Assert.False(s.E[bots[1]].Alive);
            Assert.Single(log.Of(MatchEventType.ElementDropped));
            // 打掉它的那一方的人走过去捡得到；机器人的主人捡不到
            Put(s, p[owner], at); Run(s, 0.5f);
            Assert.Empty(log.Of(MatchEventType.ElementTaken));
            Put(s, p[owner], s.SquadSpawns[owner][0]);
            Put(s, p[killer], at); Run(s, 0.5f);
            var taken = log.Of(MatchEventType.ElementTaken); Assert.Single(taken); Assert.Equal(p[killer], taken[0].A);
        }

        // 可以带自己造的机器人和修理包（TPL-R125）：两边都能交名单，名单里的先投；带修理包的被打掉以后原地修好
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void EitherSideBringsItsOwnForgedRobotsAndRepairKits(int f)
        {
            var s = new Simulation(Rules(1)); var log = new Log(); s.Events = log;
            s.SetRoster(f, new[] { new ForgedRobot { Id = 11, Kind = "robot-melee", Kits = 1 }, new ForgedRobot { Id = 12, Kind = "robot-ranged", Enhance = "speed5+shield10", Rog = 1, Weapon = "laser", Kits = 0 } });
            var p = new[] { s.JoinPlayer(0, Rifle), s.JoinPlayer(1, Rifle) }; s.Step();
            Assert.Equal(0, Drop(s, log, f, s.E[p[f]].M.Pos));
            var bots = Robots(s, f);
            Assert.Equal("robot-melee", s.Rules.Units[s.E[bots[0]].Unit].Name); Assert.Equal(1, s.KitsLeft(bots[0]));
            Assert.Equal("robot-ranged+laser", s.Rules.Units[s.E[bots[1]].Unit].Name); Assert.Equal(10, s.AttrOf(bots[1], Attr.Shield));
            Kill(s, bots[0]); s.Step();
            Assert.True(s.E[bots[0]].Alive); Assert.True(s.Covering(bots[0])); Assert.Equal(0, s.KitsLeft(bots[0])); Assert.Equal(1, s.RosterKitsUsed(f, 0));
            Run(s, RobotForge.ReviveSec + 0.5f);
            Assert.False(s.Covering(bots[0])); Assert.Equal(s.MaxShieldOf(bots[0]), s.E[bots[0]].Shield);
        }

        // 永久标靶（肉鸽远程追踪 6 级）对建筑一类的目标不生效（TPL-R129）：打对方的船不挂标靶、船只挨这一枪本身的伤害；打对方的机器人照旧挂上
        [Fact]
        public void ThePermanentMarkDoesNotTakeOnATransportShip()
        {
            var s = Match(out int[] p, out Log log, "Growth.StartMainLevel=6");
            Assert.Equal(6, s.MainLevel(p[0], Rog.Track));
            var rifle = s.Rules.Weapons[s.Rules.Units[Rifle].Weapon];
            Assert.Equal(0, Drop(s, log, 1, s.E[p[1]].M.Pos));
            int robot = Robots(s, 1)[0], ship = s.PveShipOf(1);
            s.Damage(p[0], 0, 0, robot, rifle, 5f, 0, 0, -1);
            Assert.True(s.HasStatus(robot, StatusKind.Mark));                 // 对照：机器人挂得上
            float before = s.E[ship].Shield;
            for (int k = 0; k < 5; k++) s.Damage(p[0], 0, 0, ship, rifle, 5f, 0, 0, -1);
            Assert.False(s.HasStatus(ship, StatusKind.Mark));
            Assert.InRange(before - s.E[ship].Shield, 1f, s.Rules.Units[MatchRuleSet.UnitShip].MaxShield * s.Rules.Growth.Six.MarkDamage * 0.9f);   // 五枪加起来还不到一发派生弹道（最大护盾的 1%）
        }

        // 双方人数一样才开战（TPL-R80）：一边到了、另一边没到，钟不走，也投不了运兵舱
        [Fact]
        public void TheMatchStartsOnlyWhenBothSidesAreIn()
        {
            var s = new Simulation(Rules(1)); var log = new Log(); s.Events = log;
            int a = s.JoinPlayer(0, Rifle); Run(s, 2f);
            Assert.False(s.MatchRunning); Assert.Equal(0, s.MatchTick);
            s.SubmitDeployPod(0, s.E[a].M.Pos, s.E[a].M.Pos); Run(s, s.Rules.Pods.DropDelaySec + 1f);
            Assert.Empty(Robots(s, 0));
            s.JoinPlayer(1, Rifle); s.Step();
            Assert.True(s.MatchRunning);
        }

        // 代打和两种指挥在这张表上跑得起来（打法第四步再调，这里只看不出错、两边都在打）：2 对 2 的“熟练”代打打 4 分钟，
        // 两边都投出了运兵舱（攒三舱一起投，TPL-R116；个别落点被地形挡住会被拒绝）、两边都有机器人被打掉；代打的投舱点都在己方单位附近（没有走“从车间出来”那一条）
        [Theory]
        [InlineData("flat", 5)]
        [InlineData("canyon", 9)]
        public void BotsAndCommandersPlayTheNewTable(string landform, int seed)
        {
            var r = MatchRuleSet.Create(Name, new MatchParams { Seed = seed, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=" + landform } });
            var s = new Simulation(r); var log = new Log(); s.Events = log;
            var profile = OpponentProfiles.Find("skilled"); var from = new BotDifficulty { UseGrowth = true, Pathfind = true };
            var brains = new List<IController>(); var views = new List<WorldView>(); var pick = new Rng(seed * 31 + 5);
            for (int k = 0; k < 2; k++)
                for (int f = 0; f < 2; f++)
                {
                    int unit = MatchRuleSet.PlayerUnits[k % MatchRuleSet.PlayerUnits.Length], e = s.JoinPlayer(f, unit);
                    Assert.True(e >= 0);
                    OpponentProfiles.Dress(s, e, profile, unit, pick);
                    brains.Add(new BotIndividual(e, profile.Style(from), 7919 * (e + 1) + seed)); views.Add(new WorldView(s, f));
                }
            for (int f = 0; f < 2; f++)
            {
                brains.Add(new BotCommander(-1, s.Terrain.ShipSpotOf(1 - f))); views.Add(new WorldView(s, f));
                brains.Add(new RobotCommander()); views.Add(new WorldView(s, f));
            }
            for (int t = 0; t < 240 * r.TickHz && !s.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s);
                s.Step();
            }
            var called = log.Of(MatchEventType.PodCalled);
            var robotsLost = log.Of(MatchEventType.Kill).Where(e => s.E[e.B].Kind == EntityKind.Robot).ToList();
            for (int f = 0; f < 2; f++)
            {
                Assert.True(called.Count(e => e.A == f) >= 2, "side " + f + " called " + called.Count(e => e.A == f) + " pods in four minutes; refused: " + log.Of(MatchEventType.PodRefused).Count(e => e.A == f));
                Assert.True(robotsLost.Count(e => s.E[e.B].Faction == f) > 0, "side " + f + " lost no robots in four minutes");
            }
            Assert.DoesNotContain(log.Of(MatchEventType.PodRefused), e => e.B == Simulation.RefusedBlocked && e.X < 0f);   // 没有哪一下是朝“车间”（-1, -1）投的
        }

        // 船每方一艘：两边的近战机器人都打得着对方那一艘（船身比近战够得着的距离大，量到船的外沿；一舱都是自己造的近战机器人）
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void RobotsOrderedOntoTheEnemyShipDamageIt(int f)
        {
            var s = Match(out int[] p, out Log log);
            int ship = s.PveShipOf(1 - f); Vec2 at = s.E[ship].M.Pos;
            float radius = s.Rules.Units[MatchRuleSet.UnitShip].Radius;
            Vec2 stand = Beside(s, at, radius);   // 对方船的侧面（出生点和掩体在朝中场的一侧）
            s.E[p[f]].M.SafeLeft = 0; Put(s, p[f], stand);
            s.SetRoster(f, Enumerable.Range(0, 10).Select(k => new ForgedRobot { Id = 20 + k, Kind = "robot-melee" }).ToArray());
            Assert.Equal(0, Drop(s, log, f, stand));
            Assert.All(Robots(s, f), e => Assert.Equal(0f, s.Rules.Weapons[s.Rules.Units[s.E[e].Unit].Weapon].ProjectileSpeed));
            foreach (int e in Robots(s, f)) s.SubmitRobotOrder(f, e, RobotOrderKind.Attack, at, at, ship);
            float before = s.E[ship].Shield;
            Run(s, 20f);
            // 十台都贴着船身打：至少打出“十台不停手打 20 秒”的一半（机器人打别的单位减半，TPL-R115）。量到船心的话它们得挤进船身里才够得着，只打得出一成
            var claw = s.Rules.Weapons[MatchRuleSet.WeaponClaw];
            float full = 10 * claw.Damage * s.Rules.Pve.RobotVsUnitMul * 20f / claw.CooldownSec, dealt = before - s.E[ship].Shield;
            Assert.True(dealt > full * 0.5f, "ten melee robots beside the enemy ship dealt " + dealt + " in twenty seconds; standing against its hull they should deal about " + full);
        }
    }
}
