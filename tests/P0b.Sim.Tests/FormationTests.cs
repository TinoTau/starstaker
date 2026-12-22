// 车队第三轮：阵型（STN-R97.2；细节设计第三节第 5 条，STN-R100 确认；Formations.cs）——
// 四种格子的位置；点阵型时按谁离哪个格近分一次；跟着队长、队长转向格子跟着转；够得着的敌人就打、不追出去；
// 下“移动”时按阵型排在目的地；攻击指令散了阵型；装了核心的车也能排阵型。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FormationTests
    {
        static uint seq;
        /// <summary>PvE 一局（不刷小怪），守方一名玩家站在堡垒外面的空地上、面朝 +x，身边落 n 台远程机器人。</summary>
        static Simulation Squad(out int p, out int[] bots, int n, VehicleArmsTests.Log log = null)
        {
            var s = PveWith(out p, log);
            var at = s.Terrain.FortCentre + new Vec2(s.Terrain.FortHalf + 30f, 0f);
            VehicleArmsTests.Put(s, p, at.X, at.Z); s.E[p].M.Facing = 0f;
            for (int k = 0; k < n; k++) Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotRanged, at.X + 4f - k * 2.5f, at.Z + 6f));
            Run(s, p, (int)Math.Ceiling(s.Rules.Pve.Build.RobotSeconds * s.Rules.TickHz) + 3);
            bots = Enumerable.Range(0, s.Count).Where(i => s.E[i].Kind == EntityKind.Robot && s.E[i].Alive).ToArray();
            Assert.Equal(n, bots.Length);
            return s;
        }
        static Simulation PveWith(out int p, VehicleArmsTests.Log log)
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Vehicles.BuildCostScale=0" } });
            r.Pve.Fort.WeaponsFire = false; r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f;
            var s = new Simulation(r) { Events = log };
            p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var stock = new int[r.Materials.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = 100;
            s.SetWarehouse(p, stock);
            return s;
        }
        /// <summary>走 ticks 步；玩家按 move 走（不按键）。</summary>
        static void Run(Simulation s, int p, int ticks, Vec2 move = default(Vec2))
        {
            for (int t = 0; t < ticks; t++) { s.SubmitInput(p, InputCmd.From(move, move.LenSq > 0f ? (float)Math.Atan2(move.Z, move.X) : 0f, 0), seq++, 0, -1f); s.Step(); }
        }
        static void Form(Simulation s, int p, int[] bots, RobotOrderKind shape) { foreach (int b in bots) s.SubmitPlayerRobotOrder(s.E[p].Faction, b, shape, s.E[p].M.Pos, p); }
        /// <summary>b 的格子在场上的哪一点（按队长此刻的位置和 b 记着的朝向）。</summary>
        static Vec2 Slot(Simulation s, int p, int b)
        {
            Vec2 o = s.E[b].FormOffset; float h = s.E[b].FormHeading, c = (float)Math.Cos(h), sn = (float)Math.Sin(h);
            return s.E[p].M.Pos + new Vec2(o.X * c - o.Z * sn, o.X * sn + o.Z * c);
        }

        [Fact]
        public void TheFourShapesPutTheirSlotsWhereTheyBelong()
        {
            float d0 = 3f, sp = 2.5f;
            for (int k = 0; k < 5; k++)
            {
                var col = Simulation.FormationSlot(RobotOrderKind.Column, k, 5, d0, sp);
                Assert.Equal(-(d0 + k * sp), col.X, 4); Assert.Equal(0f, col.Z, 4);                          // 纵队：一个接一个排在后面
                var line = Simulation.FormationSlot(RobotOrderKind.Line, k, 5, d0, sp);
                Assert.Equal(0f, line.X, 4); Assert.Equal((k % 2 == 0 ? 1 : -1) * (d0 + k / 2 * sp), line.Z, 4);   // 横排：左右交替，队长在中间
                var wedge = Simulation.FormationSlot(RobotOrderKind.Wedge, k, 5, d0, sp);
                Assert.True(wedge.X < 0f); Assert.Equal(-wedge.X, Math.Abs(wedge.Z), 4); Assert.Equal(k % 2 == 0, wedge.Z > 0f);   // 楔形：往后 45 度、左右交替
            }
            // 围一圈：圈够大放得下（相邻两格不比间距近），各格离队长一样远
            int n = 12; float rr = Math.Max(d0, sp / (2f * (float)Math.Sin(Math.PI / n)));
            for (int k = 0; k < n; k++)
            {
                var a = Simulation.FormationSlot(RobotOrderKind.Ring, k, n, d0, sp); var b = Simulation.FormationSlot(RobotOrderKind.Ring, (k + 1) % n, n, d0, sp);
                Assert.Equal(rr, a.Len, 3);
                Assert.True((a - b).Len >= sp * 0.99f);
            }
            Assert.True(Simulation.FormationSlot(RobotOrderKind.Ring, 0, n, d0, sp).X < 0f);   // 从正后方起
        }

        [Fact]
        public void PickingAShapeHandsOutTheSlotsOnceNearestFirstAndTheyGetThere()
        {
            var s = Squad(out int p, out int[] bots, 4);
            float d0 = s.Rules.Units[s.E[p].Unit].Radius + s.Rules.Units[MatchRuleSet.UnitRobotRanged].Radius + s.Rules.FormationGap;
            Vec2 slot0 = s.E[p].M.Pos + new Vec2(-d0, 0f);                                 // 第一格：队长正后方
            int nearest = bots.OrderBy(b => (s.E[b].M.Pos - slot0).LenSq).First();
            Form(s, p, bots, RobotOrderKind.Column);
            Run(s, p, 1);
            Assert.All(bots, b => Assert.Equal((byte)RobotOrderKind.Column, s.E[b].FormShape));
            Assert.Equal(4, bots.Select(b => s.E[b].FormOffset.X).Distinct().Count());   // 各占一格
            Assert.Equal(-d0, s.E[nearest].FormOffset.X, 3);                                // 离第一格最近的那台分到第一格
            var offsets = bots.ToDictionary(b => b, b => s.E[b].FormOffset);
            Run(s, p, s.Rules.TickHz * 8);
            foreach (int b in bots) Assert.True((s.E[b].M.Pos - Slot(s, p, b)).Len < s.Rules.RobotArriveDist + 1f);   // 都到了自己的格
            foreach (int b in bots) { Assert.Equal(offsets[b].X, s.E[b].FormOffset.X); Assert.Equal(offsets[b].Z, s.E[b].FormOffset.Z); }   // 分了以后不换
            foreach (int b in bots) Assert.True(s.E[b].M.Pos.X < s.E[p].M.Pos.X);         // 队长面朝 +x：纵队在后面
        }

        [Fact]
        public void WhenTheLeaderTurnsTheSlotsTurnWithHim()
        {
            var s = Squad(out int p, out int[] bots, 3);
            Form(s, p, bots, RobotOrderKind.Column);
            Run(s, p, s.Rules.TickHz * 6);
            Run(s, p, s.Rules.TickHz * 8, new Vec2(0f, 1f));                              // 队长往 +z 走
            Run(s, p, s.Rules.TickHz * 3);
            foreach (int b in bots) Assert.True(s.E[b].M.Pos.Z < s.E[p].M.Pos.Z - 1f && Math.Abs(s.E[b].M.Pos.X - s.E[p].M.Pos.X) < 3f);   // 纵队转到了他身后（-z 那边）
        }

        [Fact]
        public void InFormationTheyShootWhatTheyCanReachButDoNotChase()
        {
            var log = new VehicleArmsTests.Log();
            var s = Squad(out int p, out int[] bots, 2, log);
            Form(s, p, bots, RobotOrderKind.Line);
            Run(s, p, s.Rules.TickHz * 5);
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitRobotRanged].Weapon];
            // 视野里、射程外的敌人：不追出去
            float aggro = s.Rules.Units[MatchRuleSet.UnitRobotRanged].AggroRange;
            Assert.True(aggro > w.Range + 4f);
            int far = VehicleArmsTests.Target(s, s.E[p].M.Pos.X + (w.Range + aggro) * 0.5f + 2f, s.E[p].M.Pos.Z);   // 看见了（追得着的距离里）、打不着
            Run(s, p, s.Rules.TickHz * 4);
            foreach (int b in bots) Assert.True((s.E[b].M.Pos - Slot(s, p, b)).Len < s.Rules.RobotArriveDist + 1f);
            // 够得着的：照打
            s.E[far].M.Pos = s.E[p].M.Pos + new Vec2(w.Range * 0.6f, 0f);
            float full = s.E[far].Shield;
            Run(s, p, s.Rules.TickHz * 4);
            Assert.True(s.E[far].Shield < full);
            foreach (int b in bots) Assert.True((s.E[b].M.Pos - Slot(s, p, b)).Len < s.Rules.RobotArriveDist + 1f);
        }

        [Fact]
        public void AMoveKeepsTheShapeAtTheGoalAndAnAttackBreaksIt()
        {
            var s = Squad(out int p, out int[] bots, 3);
            Form(s, p, bots, RobotOrderKind.Line);
            Run(s, p, s.Rules.TickHz * 3);
            Vec2 goal = s.E[p].M.Pos + new Vec2(25f, 0f);
            foreach (int b in bots) s.SubmitPlayerRobotOrder(s.E[p].Faction, b, RobotOrderKind.Move, goal, -1);
            Run(s, p, s.Rules.TickHz * 10);
            foreach (int b in bots) Assert.True((s.E[b].M.Pos - (goal + s.E[b].FormOffset)).Len < s.Rules.RobotArriveDist + 1f);   // 一字排开在目的地（队长到目的地是 +x：格子不用转），不挤在一点
            foreach (int b in bots) s.SubmitPlayerRobotOrder(s.E[p].Faction, b, RobotOrderKind.Attack, goal, -1);
            Run(s, p, 1);
            Assert.All(bots, b => Assert.Equal(0, s.E[b].FormShape));
        }

        [Fact]
        public void ACarWithACoreKeepsItsPlaceInTheFormationToo()
        {
            var s = PveWith(out int p, null);
            var at = s.Terrain.FortCentre + new Vec2(s.Terrain.FortHalf + 30f, 0f);
            VehicleArmsTests.Put(s, p, at.X, at.Z); s.E[p].M.Facing = 0f;
            int bot = s.BuildVehicle(p, s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(false)));
            Run(s, p, (int)Math.Ceiling(s.Rules.Vehicles.BuildSec * s.Rules.TickHz) + 3);
            VehicleArmsTests.Put(s, bot, at.X + 8f, at.Z + 8f);
            Form(s, p, new[] { bot }, RobotOrderKind.Column);
            Run(s, p, s.Rules.TickHz * 10);
            Assert.True((s.E[bot].M.Pos - Slot(s, p, bot)).Len < s.Rules.RobotArriveDist + 1.5f);   // 开到自己的格（按车头开）
            Assert.True(s.E[bot].M.Pos.X < s.E[p].M.Pos.X);
        }
    }
}
