// 对局里的机器人（对局模版 5e，TPL-R32、R33）：玩家用虚影摆放、车间自动出，都从仓库扣；名额满了挤掉最早的一台、素材全退；被打掉的不退。
using System;
using System.Linq;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Sim.Tests;
using Xunit;

namespace P0b.Sim.Tests
{
    public class RobotBuildTests
    {
        static Simulation Claim(out int player, int cap = -1, params string[] tuning)
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            if (tuning.Length > 0) p.Tuning = (p.Tuning ?? new string[0]).Concat(tuning).ToArray();
            var rules = MatchRuleSet.Create(name, p);
            Assert.Equal(50, rules.Pods.TotalUnits);   // TPL-R33：PvE 对局里玩家方的机器人上限是 50
            if (cap > 0) rules.Pods.TotalUnits = cap;
            var s = new Simulation(rules);
            player = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            return s;
        }
        /// <summary>仓库里放 hide 份普通素材、core 份高级素材（机器人核心用高级素材做，TPL-R34）。</summary>
        static void Stock(Simulation s, int player, int hide, int heart)
        {
            var have = new int[s.Rules.Materials.Length]; have[MatchRuleSet.MatHide] = hide; have[MatchRuleSet.MatCore] = heart;
            s.SetWarehouse(player, have);
        }
        static int Robots(Simulation s) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) n++; return n; }
        static Vec2 Near(Simulation s, int a, float dx, float dz) { var p = s.E[a].M.Pos; return new Vec2(p.X + dx, p.Z + dz); }

        // 摆一台：普通素材 2 份 + 机器人核心（高级素材 1 份，TPL-R34），从仓库扣；5 秒后落在虚影的位置
        [Fact]
        public void APlacedRobotIsPaidFromTheWarehouseAndLandsAfterFiveSeconds()
        {
            var s = Claim(out int a); int q = s.SlotOf[a]; int hide = MatchRuleSet.MatHide, heart = MatchRuleSet.MatCore;
            var cost = Simulation.RobotCost(s.Rules);
            Assert.Equal(2, cost[hide]); Assert.Equal(1, cost[heart]);
            var at = Near(s, a, 6f, 0f);
            Stock(s, a, 10, 0);
            Assert.Contains("not enough native-core", s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, at.X, at.Z));   // 没有高级素材：核心做不出来
            Stock(s, a, 10, 3);
            Assert.Contains("too far", s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, at.X + 40f, at.Z));
            Assert.Contains("not a robot", s.PlaceRobot(a, MatchRuleSet.UnitRifle, at.X, at.Z));
            Assert.Null(s.PlaceRobot(a, MatchRuleSet.UnitRobotRanged, at.X, at.Z));
            Assert.Equal(8, s.BuildFundsOf(q)[hide]); Assert.Equal(2, s.BuildFundsOf(q)[heart]);
            for (int t = 0; t < s.Rules.TickHz * 5 - 3; t++) s.Step();
            Assert.Equal(0, Robots(s));
            for (int t = 0; t < 6; t++) s.Step();
            Assert.Equal(1, Robots(s));
            int r = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) r = i;
            Assert.Equal(MatchRuleSet.UnitRobotRanged, s.E[r].Unit); Assert.Equal(s.E[a].Faction, s.E[r].Faction);
            Assert.True((s.E[r].M.Pos - at).Len < 2f);
            // 被敌方消灭：素材不退
            s.Damage(-1, -1, 0, r, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1000000f, 0, 0, -1); s.Step();
            Assert.Equal(0, Robots(s)); Assert.Equal(8, s.BuildFundsOf(q)[hide]); Assert.Equal(2, s.BuildFundsOf(q)[heart]);
            // PvP 对局里不能摆（PvP 的机器人是另一套规矩，也没有仓库，TPL-R34）
            var pvp = new Simulation(MatchRuleSet.Create("zone-4v4"));
            Assert.Contains("only in PvE matches", pvp.PlaceRobot(0, MatchRuleSet.UnitRobotMelee, 0f, 0f));
            Assert.Throws<InvalidOperationException>(() => pvp.SetWarehouse(0, new int[pvp.Rules.Materials.Length]));
        }

        // 名额满了再摆：最早的那一台被移除，它的素材全部退回来
        [Fact]
        public void PlacingPastTheCapRemovesTheOldestRobotAndRefundsIt()
        {
            var s = Claim(out int a, 3); int q = s.SlotOf[a]; int hide = MatchRuleSet.MatHide, heart = MatchRuleSet.MatCore;
            Stock(s, a, 20, 10);
            for (int k = 0; k < 3; k++)
            {
                var at = Near(s, a, 5f + k * 2f, 4f);
                Assert.Null(s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, at.X, at.Z));
                for (int t = 0; t < s.Rules.TickHz; t++) s.Step();
            }
            for (int t = 0; t < s.Rules.TickHz * 6; t++) s.Step();
            Assert.Equal(3, Robots(s)); Assert.Equal(20 - 6, s.BuildFundsOf(q)[hide]); Assert.Equal(7, s.BuildFundsOf(q)[heart]);
            int first = -1; for (int i = 0; i < s.Count && first < 0; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) first = i;
            var spot = Near(s, a, -6f, 0f);
            Assert.Null(s.PlaceRobot(a, MatchRuleSet.UnitRobotRanged, spot.X, spot.Z));
            Assert.False(s.E[first].Alive);   // 最早的那一台没了
            Assert.Equal(2, Robots(s));
            Assert.Equal(20 - 6, s.BuildFundsOf(q)[hide]); Assert.Equal(7, s.BuildFundsOf(q)[heart]);   // 新的一台花的，正好是被挤掉那一台退的
            for (int t = 0; t < s.Rules.TickHz * 6; t++) s.Step();
            Assert.Equal(3, Robots(s));
        }

        // 机器人车间自动出：每出一台扣一次和摆放一样的价钱；素材不够就停产，已经造好的直接发出来；到了上限也停
        [Fact]
        public void TheWorkshopChargesForEveryRobotAndStopsWhenNobodyCanPay()
        {
            // 这一条量的是车间收钱，不是打仗：不来土著（2026-12-19 修了“终点在墙里就不绕路”以后，土著走得到建筑跟前、会把机器人打掉，车间就接着造、接着收）
            var s = Claim(out int a, 4, "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000"); int q = s.SlotOf[a]; int hide = MatchRuleSet.MatHide, heart = MatchRuleSet.MatCore;
            Stock(s, a, 100, 4);   // 高级素材正好够建能源设施和机器人车间（各 2 份），建完一份不剩
            var bp = FortBuildTests.Source(s); var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            foreach (var kind in new[] { FacilityKind.Energy, FacilityKind.Workshop })
                for (int u = 0; u < baked.Units.Length; u++)
                    if (baked.Units[u].Kind == kind) { var piece = BuildPiece.Of(bp, u); var at = FortBuildTests.Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay)); }
            int afterBuildings = s.BuildFundsOf(q)[hide];
            // 没有高级素材了：车间建好了也一台不出，什么都不扣
            for (int t = 0; t < s.Rules.TickHz * 60; t++) s.Step();
            Assert.Equal(0, Robots(s)); Assert.Equal(afterBuildings, s.BuildFundsOf(q)[hide]);
            // 给 2 份高级素材：出两台就停（第三台付不起），两台不等凑满一舱，直接落地
            var have = s.BuildFundsOf(q); have[heart] = 2;
            s.SetWarehouse(a, have);   // 仓库换成“此刻能花的数加 2 份高级素材”（花掉的账跟着清零）
            for (int t = 0; t < s.Rules.TickHz * 60; t++) s.Step();
            Assert.Equal(2, Robots(s));
            Assert.Equal(afterBuildings - 4, s.BuildFundsOf(q)[hide]); Assert.Equal(0, s.BuildFundsOf(q)[heart]);
            // 给很多：出到上限 4 台就停，不再扣
            have = s.BuildFundsOf(q); have[heart] = 20; s.SetWarehouse(a, have);
            for (int t = 0; t < s.Rules.TickHz * 120; t++) s.Step();
            Assert.Equal(4, Robots(s)); Assert.Equal(18, s.BuildFundsOf(q)[heart]);
        }

        // 审查第三节“席位换人后，被挤掉的机器人的退款记到新来的人账上”：付钱的人走了、席位换了人，他那台被挤掉时不退给新来的人
        // （付钱的人已经不在这一局的账上：和上一局留下来的机器人被挤掉一样不退，TPL-R42）
        [Fact]
        public void AfterTheSeatChangesHandsASqueezedOutRobotIsNotRefundedToTheNewcomer()
        {
            var s = Claim(out int a, 1); int hide = MatchRuleSet.MatHide;
            Stock(s, a, 10, 3);
            var at = Near(s, a, 6f, 0f);
            Assert.Null(s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, at.X, at.Z));
            for (int t = 0; t < s.Rules.TickHz * 6; t++) s.Step();
            Assert.Equal(1, Robots(s));
            int seat = s.SlotOf[a];
            s.LeavePlayer(a); s.Step();
            int b = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.Equal(seat, s.SlotOf[b]);   // 新来的人坐进了同一个席位
            Stock(s, b, 10, 3);
            var at2 = Near(s, b, 6f, 0f);
            Assert.Null(s.PlaceRobot(b, MatchRuleSet.UnitRobotRanged, at2.X, at2.Z));   // 名额 1：挤掉走了的人那台
            var cost = Simulation.RobotCost(s.Rules);
            Assert.Equal(cost[hide], s.BuildSpentOf[seat][hide]);   // 新来的人花的就是他这一台的钱，没有白拿走了的人那台的退款
        }

        // 审查第三节“先摆机器人，5 秒内在落点上放建筑，机器人落进墙里”：落地时那一点被挡住了，就落在最近的空地上
        [Fact]
        public void APlacedRobotWhoseSpotGetsBuiltOnLandsBesideIt()
        {
            var s = Claim(out int a); Stock(s, a, 100, 3);
            var have = new int[s.Rules.Materials.Length]; for (int m = 0; m < have.Length; m++) have[m] = 100; s.SetWarehouse(a, have);
            var at = Near(s, a, 0f, 10f);
            Assert.Null(s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, at.X, at.Z));
            var wall = FortBuildTests.Piece(s, true);
            Assert.Null(s.PlaceBuilding(a, wall, at.X - wall.Parts[0].Pos.X, at.Z - wall.Parts[0].Pos.Z, 0, out int[] pay));   // 墙正压在落点上
            Assert.True(s.Terrain.CircleBlocked(Terrain.MainRoom, at.X, at.Z, s.Rules.SpawnClearRadius));
            for (int t = 0; t < s.Rules.TickHz * 6; t++) s.Step();
            int robot = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) robot = i;
            Assert.True(robot >= 0);
            var p = s.E[robot].M.Pos;
            Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, s.Rules.SpawnClearRadius), "the robot landed inside the wall at " + p.X + ", " + p.Z);
            Assert.True((p - at).Len < 10f);   // 就在旁边
        }
    }
}
