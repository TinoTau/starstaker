// 产区 PvP 里每一方带进来的自有机器人（设计文档 V0.27.6 第一百一十六节；TPL-R85、R88、R98、R101）：名单里的先投、每台各自的强化和主武器；
// 带修理包的被打掉原地修起来（修的时候是掩体）、没有的退出本局；决战里在场的自有机器人变成打不坏的掩体。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpRosterTests
    {
        const int Def = 0, Att = 1;
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public int Count(MatchEventType t) { return All.Count(e => e.Type == t); }
        }

        static MatchRuleSet Rules(params string[] more)
        {
            var tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" }.Concat(more).ToArray();
            return MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        }
        static ForgedRobot Plain(long id, string kind, int kits) { return new ForgedRobot { Id = id, Kind = kind, Kits = kits }; }
        static ForgedRobot Strong(long id, string kind, string weapon, int kits) { return new ForgedRobot { Id = id, Kind = kind, Enhance = "speed5+shield10", Rog = 1, Weapon = weapon, Kits = kits }; }

        /// <summary>开一局：进攻方带 roster，开战，进攻方在落点投下第一舱并落地。返回进攻方第一舱的机器人（按名单顺序）。</summary>
        static Simulation Match(ForgedRobot[] roster, out int d, out int a, out Log log, out List<int> robots, params string[] more)
        {
            var s = new Simulation(Rules(more)); log = new Log(); s.Events = log;
            if (roster != null) s.SetRoster(Att, roster);
            d = s.JoinPlayer(Def, Rifle); a = s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            Vec2 at = s.SquadSpawns[Att][0];
            s.SubmitDeployPod(Att, at, at); s.Step(); Run(s, s.Rules.Pods.DropDelaySec + 0.2f);
            robots = new List<int>();
            for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == Att && s.E[e].Alive && s.E[e].Deployed) robots.Add(e);
            Assert.Equal(10, robots.Count);
            return s;
        }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static void Kill(Simulation s, int e) { s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }

        // 名单里的先投、按名单顺序；每台各自的兵种、强化、肉鸽维度、主武器、修理包；名单投完以后是临时机器人；没交名单的一方全是临时的
        [Fact]
        public void TheRosterGoesInTheFirstPodsEachRobotWithItsOwnEnhancementAndWeapon()
        {
            var roster = new[] { Plain(11, "robot-melee", 1), Strong(12, "robot-ranged", "laser", 0), Plain(13, "robot-ranged", 0) };
            var s = Match(roster, out int d, out int a, out Log log, out List<int> r);
            var rules = s.Rules;
            Assert.Equal("robot-melee", rules.Units[s.E[r[0]].Unit].Name); Assert.Equal(1, s.KitsLeft(r[0])); Assert.Equal(-1, s.RobotRogDim(r[0])); Assert.Equal(0, s.AttrOf(r[0], Attr.Shield));
            Assert.Equal("robot-ranged+laser", rules.Units[s.E[r[1]].Unit].Name);
            Assert.Equal(MatchRuleSet.WeaponNamed("laser"), rules.Units[s.E[r[1]].Unit].Weapon);
            Assert.Equal(5, s.AttrOf(r[1], Attr.Speed)); Assert.Equal(10, s.AttrOf(r[1], Attr.Shield)); Assert.Equal(1, s.RobotRogDim(r[1])); Assert.Equal(0, s.KitsLeft(r[1]));
            // 造出来的机器人护盾的底子是临时机器人的 1.5 倍（TPL-R118、R119）：没强化的就是这个底子；强化的在它上面再按 10 点护盾词条放大。临时的不放大。肉鸽维度照旧生效
            float plainMax = rules.Units[rules.UnitNamed("robot-ranged")].MaxShield;
            Assert.Equal(1.5f, MatchRuleSet.PvpForgedRobotShield);
            Assert.Equal(plainMax * MatchRuleSet.PvpForgedRobotShield * rules.Equip.ShieldMul(10), s.MaxShieldOf(r[1]), 3); Assert.Equal(s.MaxShieldOf(r[1]), s.E[r[1]].Shield, 3);
            Assert.Equal(plainMax * MatchRuleSet.PvpForgedRobotShield, s.MaxShieldOf(r[2]), 3); Assert.Equal(s.MaxShieldOf(r[2]), s.E[r[2]].Shield, 3);
            Assert.Equal(rules.Units[s.E[r[3]].Unit].MaxShield, s.MaxShieldOf(r[3]), 3);
            Assert.Equal(3, rules.RobotRogLevel);
            Assert.Equal("robot-ranged", rules.Units[s.E[r[2]].Unit].Name);
            // 第 4 台起是临时机器人：随机的主武器、没有强化、没有肉鸽、没有修理包
            var temps = new HashSet<string>();
            for (int k = 3; k < 10; k++)
            {
                temps.Add(rules.Units[s.E[r[k]].Unit].Name);
                Assert.Contains(rules.Units[s.E[r[k]].Unit].Name, RobotForge.Weapons.Select(RobotForge.UnitFor));   // 临时机器人每台随机一种主武器（TPL-R105）
                Assert.Equal(-1, s.RobotRogDim(r[k])); Assert.Equal(0, s.KitsLeft(r[k])); Assert.Equal(0, s.AttrOf(r[k], Attr.Shield)); Assert.Equal(0, s.AttrOf(r[k], Attr.Speed));
            }
            Assert.True(temps.Count > 1, "the seven temporary robots all rolled the same weapon");
            Assert.Equal(3, s.RosterOf(Att).Length); Assert.Empty(s.RosterOf(Def));
            // 守方没交名单：从车间走出来的全是临时的
            s.SubmitDeployPod(Def, Simulation.FromWorkshop, Simulation.FromWorkshop); Run(s, 1f);
            int defenders = 0;
            for (int e = 0; e < s.Count; e++)
                if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == Def && s.E[e].Alive && s.E[e].Deployed) { defenders++; Assert.Equal(-1, s.RobotRogDim(e)); Assert.Equal(0, s.KitsLeft(e)); }
            Assert.Equal(10, defenders);
            // 规则集里每种兵 × 每种主武器都有一个单位，别的规则集没有
            foreach (string w in RobotForge.Weapons) Assert.True(rules.UnitNamed(RobotForge.UnitFor(w)) >= 0);
            Assert.Equal(-1, MatchRuleSet.Create("pve-zone").UnitNamed("robot-ranged+laser"));
        }

        // 修理包（TPL-R88“原地满血复活”、TPL-R102“每个机器人每局只能带一个修理包”、TPL-R108：用修理包复活照原来的做法）：
        // 被打掉时用掉它，原地修 10 秒——不动、不受伤害；修完满血。再被打掉就退出本局。临时机器人、没带修理包的一下就没
        [Fact]
        public void ARepairKitBringsARobotBackWhereItFellAndWithoutOneItIsOut()
        {
            var roster = new[] { Plain(11, "robot-melee", 1), Plain(12, "robot-ranged", 0) };
            var s = Match(roster, out int d, out int a, out Log log, out List<int> r);
            Vec2 fell = s.E[r[0]].M.Pos;
            Kill(s, r[0]);
            Assert.True(s.E[r[0]].Alive); Assert.True(s.Covering(r[0])); Assert.Equal(0, s.KitsLeft(r[0])); Assert.Equal(1, s.RosterKitsUsed(Att, 0)); Assert.False(s.RosterOut(Att, 0));
            Assert.Equal(1, log.Count(MatchEventType.RobotRepair));
            Kill(s, r[0]); Run(s, 5f); Kill(s, r[0]);   // 修的时候打不动
            Assert.True(s.E[r[0]].Alive); Assert.True(s.Covering(r[0])); Assert.False(s.RosterOut(Att, 0));
            Assert.True(Vec2.DistSq(fell, s.E[r[0]].M.Pos) < 0.01f, "the robot moved while it was being repaired");
            Assert.True(s.E[r[0]].Shield < s.MaxShieldOf(r[0]) * 0.1f);
            // 玩家这时候给它下指令也不打断：它是在用修理包复活，不是在执行“维修”指令（TPL-R108）
            Vec2 away = new Vec2(fell.X, fell.Z + 20f); s.SubmitPlayerRobotOrder(Att, r[0], RobotOrderKind.Move, away, -1); Run(s, 1f);
            Assert.True(s.Covering(r[0])); Assert.True(Vec2.DistSq(fell, s.E[r[0]].M.Pos) < 0.01f);
            Run(s, RobotForge.ReviveSec - 6f + 0.2f);
            Assert.False(s.Covering(r[0])); Assert.Equal(s.MaxShieldOf(r[0]), s.E[r[0]].Shield, 3);
            // 修理包用掉了：这一下就没了，记下退出本局
            Kill(s, r[0]); Assert.False(s.E[r[0]].Alive); Assert.True(s.RosterOut(Att, 0)); Assert.Equal(1, s.RosterKitsUsed(Att, 0));
            // 没带修理包的自有机器人、临时机器人
            Kill(s, r[1]); Assert.False(s.E[r[1]].Alive); Assert.True(s.RosterOut(Att, 1)); Assert.Equal(0, s.RosterKitsUsed(Att, 1));
            Kill(s, r[2]); Assert.False(s.E[r[2]].Alive);
            Assert.Equal(1, log.Count(MatchEventType.RobotRepair));
        }

        // 玩家下的“维修”指令（GDD-06-R012.1；TPL-R107、R108“我说的修理是玩家主动下达修理指令，那是原地修理”）：原地逐渐回血，
        // 修的时候照样挨打，再给它下别的指令修理就打断。临时机器人、自有机器人同一条
        [Fact]
        public void ARepairOrderHealsGraduallyCanBeHurtAndIsInterruptedByTheNextOrder()
        {
            var s = Match(null, out int d, out int a, out Log log, out List<int> r);
            int e = r[0]; float full = s.MaxShieldOf(e);
            s.E[e].Shield = full * 0.2f;
            Vec2 here = s.E[e].M.Pos;
            s.SubmitPlayerRobotOrder(Att, e, RobotOrderKind.Repair, here, -1); Run(s, 3f);
            Assert.Equal(RobotOrderKind.Repair, s.E[e].Order);
            float gained = s.E[e].Shield - full * 0.2f;
            Assert.InRange(gained, full * s.Rules.RobotRepairPerSec * 3f * 0.8f, full * s.Rules.RobotRepairPerSec * 3f * 1.3f + 12f);   // 逐渐回：3 秒回的是每秒那个比例的三倍上下，不是一下满
            Assert.True(s.E[e].Shield < full);
            Assert.True(Vec2.DistSq(here, s.E[e].M.Pos) < 1f, "the robot wandered off while repairing");
            float before = s.E[e].Shield;
            s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 30f, 0, 0, -1);
            Assert.InRange(s.E[e].Shield, before - 30.01f, before - 29.99f);   // 修的时候照样挨打
            Vec2 away = new Vec2(here.X, here.Z + 25f);
            s.SubmitPlayerRobotOrder(Att, e, RobotOrderKind.Move, away, -1); s.Step();
            Assert.Equal(RobotOrderKind.Move, s.E[e].Order);   // 下了别的指令：不再修
            float at = s.E[e].Shield; Run(s, 3f);
            Assert.True(s.E[e].Shield - at < gained * 0.5f,   // 只剩机器人自己那点恢复
                 "the repair went on after the next order: gained " + (s.E[e].Shield - at) + " in 3 s, while repairing it gained " + gained + ", full " + full);
            Assert.True(Vec2.DistSq(here, s.E[e].M.Pos) > 9f, "the robot did not follow the next order");
        }

        // 决战（GDD-06-R011）：临时机器人报废；在场的自有机器人变成打不坏的掩体，不动，不算退出本局，也不用修理包
        [Fact]
        public void InTheShowdownTheSidesOwnRobotsBecomeCoverThatCannotBeDestroyed()
        {
            var roster = new[] { Plain(11, "robot-melee", 1), Plain(12, "robot-ranged", 0) };
            var s = Match(roster, out int d, out int a, out Log log, out List<int> r, "Pve.MatchSec=8");
            Assert.False(s.Showdown);
            Run(s, 8f);
            Assert.True(s.Showdown);
            Assert.True(s.E[r[0]].Alive); Assert.True(s.E[r[1]].Alive); Assert.True(s.Covering(r[0])); Assert.True(s.Covering(r[1]));
            for (int k = 2; k < 10; k++) Assert.False(s.E[r[k]].Alive);
            Vec2 at = s.E[r[1]].M.Pos;
            Kill(s, r[0]); Kill(s, r[1]); Run(s, 30f);
            if (!s.Ended) { Assert.True(s.Covering(r[0])); Assert.True(s.Covering(r[1])); }
            Assert.True(s.E[r[0]].Alive); Assert.True(s.E[r[1]].Alive);
            Assert.True(Vec2.DistSq(at, s.E[r[1]].M.Pos) < 0.01f);
            Assert.False(s.RosterOut(Att, 0)); Assert.False(s.RosterOut(Att, 1)); Assert.Equal(0, s.RosterKitsUsed(Att, 0)); Assert.Equal(1, s.KitsLeft(r[0]));
        }

        // 一舱里可以只放几台自己的（TPL-R104：把一堆一堆的机器人拖进运兵舱）：位置空着的是临时机器人；第二个运兵舱从第 11 个位置开始
        [Fact]
        public void EmptyPlacesInThePodsAreTemporaryRobots()
        {
            var roster = new ForgedRobot[12];
            roster[0] = Strong(1, "robot-ranged", "laser", 0); roster[2] = Plain(2, "robot-melee", 1); roster[11] = Strong(3, "robot-melee", "hammer", 1);
            var s = Match(roster, out int d, out int a, out Log log, out List<int> r);
            Assert.Equal("robot-ranged+laser", s.Rules.Units[s.E[r[0]].Unit].Name);
            Assert.Equal(-1, s.RobotRogDim(r[1])); Assert.Equal(0, s.KitsLeft(r[1])); Assert.Contains(s.Rules.Units[s.E[r[1]].Unit].Name, RobotForge.Weapons.Select(RobotForge.UnitFor));
            Assert.Equal(1, s.KitsLeft(r[2]));
            Kill(s, r[1]); Assert.False(s.E[r[1]].Alive);   // 空位上的临时机器人：一下就没，也不记在名单的账上
            Run(s, 61f);   // 等下一次充能
            Vec2 at = s.E[a].M.Pos; s.SubmitDeployPod(Att, at, at); s.Step(); Run(s, s.Rules.Pods.DropDelaySec + 0.2f);
            int second = r[0] + 11;   // 第二舱的第 2 台
            Assert.True(s.E[second].Alive); Assert.Equal("robot-melee+hammer", s.Rules.Units[s.E[second].Unit].Name); Assert.Equal(1, s.KitsLeft(second));
            Assert.Equal(-1, s.RobotRogDim(r[0] + 10));
        }

        // 没开战不能投运兵舱（2026-12-19：守方真人还没到，代打指挥先把玩家编好的第 1 舱放出来了）；开战以后照常
        [Fact]
        public void NoPodCanBeCalledBeforeBothSidesHaveArrived()
        {
            var s = new Simulation(Rules()); var log = new Log(); s.Events = log;
            s.SetRoster(Def, new[] { Plain(1, "robot-melee", 1) });
            int d = s.JoinPlayer(Def, Rifle); s.Step();
            Assert.False(s.MatchRunning);
            s.SubmitDeployPod(Def, Simulation.FromWorkshop, Simulation.FromWorkshop); Run(s, 3f);
            Assert.Equal(0, log.Count(MatchEventType.PodCalled)); Assert.Equal(0, s.Pods[Def].PodsUsed);
            for (int e = 0; e < s.Count; e++) Assert.False(s.E[e].Kind == EntityKind.Robot && s.E[e].Alive);
            int a = s.JoinPlayer(Att, Rifle); s.Step(); Assert.True(s.MatchRunning);
            s.SubmitDeployPod(Def, Simulation.FromWorkshop, Simulation.FromWorkshop); Run(s, 1f);
            Assert.Equal(1, log.Count(MatchEventType.PodCalled));
        }

        // 测试用的落点（Pve.PvpTestLandingDist）：进攻方的船落在堡垒西边外墙外 40 米左右，不设就是原来那块进攻方落点
        [Fact]
        public void TheTestLandingPutsTheAttackersShipBesideTheFortress()
        {
            var far = new Simulation(Rules()).Terrain; var near = new Simulation(Rules("Pve.PvpTestLandingDist=40")).Terrain;
            float farGap = far.FortCentre.X - far.FortHalf - far.ShipLanding.X, nearGap = near.FortCentre.X - near.FortHalf - near.ShipLanding.X;
            Assert.True(farGap > 200f, "the normal landing is only " + farGap + " m from the wall");
            Assert.InRange(nearGap, 20f, 90f);
            Assert.InRange(Math.Abs(near.ShipLanding.Z - near.FortCentre.Z), 0f, 45f);
        }

        // 分出胜负以后场上不再有伤害、玩家不能再操作（和战术小队同一条，SQD-12）：结算画面出来了就不该接着打
        [Fact]
        public void OnceTheMatchIsDecidedNothingTakesDamageAnyMore()
        {
            var s = Match(new[] { Plain(1, "robot-melee", 1) }, out int d, out int a, out Log log, out List<int> r, "Pve.MatchSec=4", "Pve.PvpShowdownSec=2");
            Kill(s, r[9]); Assert.False(s.E[r[9]].Alive);   // 没分出胜负时照常打得死
            Run(s, 7f);
            Assert.True(s.Ended); Assert.True(s.MatchOver);
            s.E[a].M.SafeLeft = 0; s.E[d].M.SafeLeft = 0;
            float shieldA = s.E[a].Shield, shieldD = s.E[d].Shield; int walls = s.OuterWallsStanding; float fort = s.DefenderFortLeft01();
            Kill(s, a); Kill(s, d); Kill(s, s.FortBuildingEntity(0)); Run(s, 1f);
            Assert.True(s.E[a].Alive); Assert.True(s.E[d].Alive); Assert.True(s.E[a].Shield >= shieldA); Assert.True(s.E[d].Shield >= shieldD);
            Assert.Equal(walls, s.OuterWallsStanding); Assert.Equal(fort, s.DefenderFortLeft01(), 4);
            Assert.False(new Simulation(MatchRuleSet.Create("pve-zone")).MatchOver);
        }

        // 分出胜负以后机器人站住不出手、运兵舱不再充能（2026-12-19 在 Unity 里看到结算后机器人还在走、还飞弹道、“可投”还在涨）。
        // 这里用“外墙全毁、进攻方赢”收场（不是决战），机器人都还活着
        [Fact]
        public void OnceTheMatchIsDecidedRobotsStandStillAndPodsStopCharging()
        {
            var s = Match(null, out int d, out int a, out Log log, out List<int> r);
            Run(s, 2f);
            Vec2 before = s.E[r[0]].M.Pos; Run(s, 1f);
            for (int b = 0; b < Simulation.FortBuildingCount(s.Rules); b++) Kill(s, s.FortBuildingEntity(b));
            Run(s, 0.2f);
            Assert.True(s.Ended); Assert.False(s.Showdown); Assert.True(s.MatchOver); Assert.Equal(Att, s.Winner);
            int charges = s.Pods[Att].Charges; var at = new List<Vec2>(); foreach (int e in r) { Assert.True(s.E[e].Alive); at.Add(s.E[e].M.Pos); }
            Run(s, 70f);
            Assert.Equal(charges, s.Pods[Att].Charges);
            for (int k = 0; k < r.Count; k++) Assert.True(Vec2.DistSq(at[k], s.E[r[k]].M.Pos) < 0.25f, "robot " + k + " kept walking after the match was decided");
        }

        // 名单不合规矩的收不进来
        [Fact]
        public void ARosterThatBreaksTheRulesIsRefused()
        {
            var s = new Simulation(Rules());
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, Enumerable.Range(0, 101).Select(k => Plain(k, "robot-melee", 0)).ToArray()));
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, new[] { Plain(1, "robot-tank", 0) }));
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, new[] { Plain(1, "robot-melee", RobotForge.MaxKits + 1) }));
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, new[] { new ForgedRobot { Id = 1, Kind = "robot-melee", Enhance = "shield11", Rog = 0, Weapon = "rifle" } }));
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, new[] { new ForgedRobot { Id = 1, Kind = "robot-melee", Enhance = "shield5", Rog = 0, Weapon = "bow" } }));
            Assert.Throws<ArgumentException>(() => s.SetRoster(Att, new[] { new ForgedRobot { Id = 1, Kind = "robot-melee", Usable = false } }));
            s.SetRoster(Att, Enumerable.Range(0, 100).Select(k => Plain(k, "robot-melee", 0)).ToArray());   // 正好 100 台可以
            var t = Match(new[] { Plain(1, "robot-melee", 0) }, out int d, out int a, out Log log, out List<int> r);
            Assert.Throws<InvalidOperationException>(() => t.SetRoster(Att, new ForgedRobot[0]));   // 投过运兵舱以后不能再交
            Assert.Throws<InvalidOperationException>(() => new Simulation(MatchRuleSet.Create("pve-zone")).SetRoster(0, new ForgedRobot[0]));
        }

        // 强化机器人拿着玩家的主武器真的会打人（TPL-R101）：五种武器各一台，放在一个站着不动的对方玩家跟前，20 秒里打掉他的护盾
        [Theory]
        [InlineData("rifle")] [InlineData("sword")] [InlineData("laser")] [InlineData("grenade")] [InlineData("hammer")]
        public void AnEnhancedRobotFightsWithThePlayersMainWeaponItRolled(string weapon)
        {
            var s = Match(new[] { Strong(1, "robot-melee", weapon, 0) }, out int d, out int a, out Log log, out List<int> r);
            for (int k = 1; k < 10; k++) Kill(s, r[k]);   // 只留那一台
            Vec2 p = s.E[r[0]].M.Pos;
            float full = s.MaxShieldOf(d); bool hurt = false;
            for (int k = 0; k < 20 * s.Rules.TickHz && !hurt; k++)
            {
                if (k % 10 == 0 && s.E[d].Alive) { s.E[d].M.Room = (byte)Terrain.MainRoom; s.E[d].M.Pos = new Vec2(p.X + 5f, p.Z); s.E[d].M.Vel = new Vec2(0, 0); s.E[d].M.Y = s.Terrain.FieldHeight(p.X + 5f, p.Z); s.E[d].M.VelY = 0f; s.E[d].M.SafeLeft = 0; }
                s.Step();
                hurt = !s.E[d].Alive || s.E[d].Shield < full * 0.8f;
            }
            Assert.True(hurt, "the enhanced robot with a " + weapon + " did not hurt a player standing 5 m away in 20 s (shield " + s.E[d].Shield + " of " + full + ")");
        }
    }
}
