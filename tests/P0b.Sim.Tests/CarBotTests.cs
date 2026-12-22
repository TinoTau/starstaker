// 车队第二轮（STN-R99.3、R111；CarBots.cs）：装了机器人核心的车没人开时自己开、自己打、听 RTS 指令——
// 只装核心的无人车照载具在载具车间门口造、占车位、不算机器人名额、坐不进去；听移动指令时按车头开（PlayerMotor：车速、转弯）、
// 有目标时攻击组件自己开火；被重击照车的规矩翻；驾驶座和核心同装的车有人开着就不听，人下车后原地待命；没装核心的车不听；
// 留在产区上记成载具；产区 PvP 的进攻方什么载具都造不了（ARC-R255、STN-R111.2）。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class CarBotTests
    {
        /// <summary>PvE 一局（不刷小怪、车间不自己出机器人），守方一名玩家站在外面；仓库里每种素材各 100 份。free：造车不花素材。</summary>
        static Simulation Zone(out int p, out VehicleArmsTests.Log log, bool free = false, int cap = -1)
        {
            var tuning = new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000" };
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = free ? tuning.Concat(new[] { "Vehicles.BuildCostScale=0" }).ToArray() : tuning });
            r.Pve.Fort.WeaponsFire = false; r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f;
            if (cap > 0) r.Pods.TotalUnits = cap;
            log = new VehicleArmsTests.Log();
            var s = new Simulation(r) { Events = log };
            p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var stock = new int[r.Materials.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = 100;
            s.SetWarehouse(p, stock);
            return s;
        }
        static void Run(Simulation s, int ticks) { for (int t = 0; t < ticks; t++) s.Step(); }
        /// <summary>等车组装好（BuildSec 秒）。</summary>
        static void Land(Simulation s) { Run(s, (int)Math.Ceiling(s.Rules.Vehicles.BuildSec * s.Rules.TickHz) + 3); }
        /// <summary>造一辆没人开的 warbuggy（驾驶座换成机器人核心），等它组装好。</summary>
        static int WarBot(Simulation s, int p)
        {
            var bp = Vehicles.WarBuggy(); bp.Name = "warbot";
            int seat = Array.FindIndex(bp.Parts, x => x.Vehicle == VehicleKind.Seat); bp.Parts[seat].Vehicle = VehicleKind.Core;
            int bot = s.BuildVehicle(p, s.Rules.AddVehicleUnit(bp)); Land(s);
            return bot;
        }
        /// <summary>车放到外面的空地上（离堡垒 20 米），车头朝 +x。</summary>
        static Vec2 Outside(Simulation s, int e)
        {
            var at = s.Terrain.FortCentre + new Vec2(s.Terrain.FortHalf + 20f, 0f);
            VehicleArmsTests.Put(s, e, at.X, at.Z); s.E[e].M.Facing = 0f;
            return at;
        }

        [Fact]
        public void AnUnmannedCarIsBuiltAtTheVehicleWorkshopAsAVehicleNotARobot()
        {
            var s = Zone(out int p, out var log); var r = s.Rules; int q = s.SlotOf[p];
            var bp = VehicleCoreTests.WithCore(false);
            int unit = r.AddVehicleUnit(bp);
            var cost = r.VehicleCost(bp);
            var before = (int[])s.BuildFundsOf(q).Clone();
            int robotsBefore = Enumerable.Range(0, s.Count).Count(i => s.E[i].Kind == EntityKind.Robot && s.E[i].Alive);
            int car = s.BuildVehicle(p, unit);
            Assert.True(car >= s.VehicleFirst);                                                                  // 载具位：停车场的车，占车位
            for (int m = 0; m < cost.Length; m++) Assert.Equal(before[m] - cost[m], s.BuildFundsOf(q)[m]);   // 收的是这份蓝图的价钱（核心是高级素材）
            Assert.True(s.E[car].IsCar); Assert.NotEqual(EntityKind.Robot, s.E[car].Kind);
            Vec2 shop = new Vec2(0f, 0f);
            foreach (var b in s.Terrain.Fort.Units) if (b.Kind == FacilityKind.VehicleWorkshop) shop = new Vec2((b.Min.X + b.Max.X) * 0.5f, (b.Min.Z + b.Max.Z) * 0.5f);
            Assert.InRange((s.E[car].M.Pos - shop).Len, 2f, 14f);                                                // 载具车间门口
            Land(s);
            Assert.Equal(robotsBefore, Enumerable.Range(0, s.Count).Count(i => s.E[i].Kind == EntityKind.Robot && s.E[i].Alive));   // 不算机器人、不走运兵舱
            Assert.Empty(log.Of(MatchEventType.VehicleRefused));
        }

        [Fact]
        public void AnUnmannedCarDrivesToAMoveOrderTurningByItsNose()
        {
            var s = Zone(out int p, out var log, true);
            int bot = s.BuildVehicle(p, s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(false))); Land(s);
            Vec2 at = Outside(s, bot);
            Vec2 goal = at + new Vec2(0f, 25f);                                  // 在车的左边：要先拐过去
            s.SubmitPlayerRobotOrder(s.E[bot].Faction, bot, RobotOrderKind.Move, goal, -1);
            float fastest = 0f, d0 = (goal - at).Len; double leftmost = 0;
            for (int t = 0; t < s.Rules.TickHz * 8; t++)
            {
                Vec2 was = s.E[bot].M.Pos;
                s.Step();
                fastest = Math.Max(fastest, s.E[bot].M.Speed); leftmost = Math.Max(leftmost, Math.Sin(s.E[bot].M.Facing));
                if (t == s.Rules.TickHz * 2) Assert.InRange((s.E[bot].M.Pos - was).Len, s.E[bot].M.Speed / s.Rules.TickHz * 0.8f, s.E[bot].M.Speed / s.Rules.TickHz * 1.2f);   // 一步只走一次（不再按走路的规矩多挪一次）
            }
            Assert.True(fastest > 1f);                                           // 车有车速（车头会转那一套，不是按走路的规矩滑过去）
            Assert.True((goal - s.E[bot].M.Pos).Len < d0 * 0.3f);
            Assert.True(leftmost > 0.7);                                         // 一路上车头拐向了左边（朝目标）
        }

        [Fact]
        public void ItsArmsFireOnTheirOwnAtAnEnemyInRange()
        {
            var s = Zone(out int p, out var log, true);
            int bot = WarBot(s, p);
            Vec2 at = Outside(s, bot);
            int foe = VehicleArmsTests.Target(s, at.X + 10f, at.Z);
            Run(s, s.Rules.TickHz * 3);
            Assert.Contains(log.Of(MatchEventType.VehicleFire), e => e.A == bot);   // 火炮、激光炮各自瞄准、轮流开火（ARC-R269）
            Assert.True(s.E[foe].Shield < s.Rules.Units[s.E[foe].Unit].MaxShield);
        }

        // 分出胜负以后（结算画面出来了）：没人开的车不再开火（r614；和机器人同一条）。有人开着的见 VehicleArmsTests
        [Fact]
        public void AnUnmannedCarStopsFiringOnceTheMatchIsDecided()
        {
            var s = Zone(out int p, out var log, true); int bot = WarBot(s, p);
            Vec2 at = Outside(s, bot);
            VehicleArmsTests.Target(s, at.X + 10f, at.Z);
            Run(s, s.Rules.TickHz * 3);
            Assert.Contains(log.Of(MatchEventType.VehicleFire), e => e.A == bot);
            VehicleArmsTests.Decide(s); log.All.Clear();
            Run(s, s.Rules.TickHz * 3);
            Assert.DoesNotContain(log.Of(MatchEventType.VehicleFire), e => e.A == bot);
        }

        [Fact]
        public void AHardHitRollsAnUnmannedCarLikeACar()
        {
            var s = Zone(out int p, out var log, true);
            int bot = s.BuildVehicle(p, s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(false))); Land(s);
            Vec2 at = Outside(s, bot);
            int foe = VehicleArmsTests.Target(s, at.X, at.Z + 3f);
            float full = s.MaxShieldOf(bot), shield = s.E[bot].Shield;
            s.TipByImpact(foe, bot, 100f);
            Assert.Equal(Lay.Right, s.E[bot].M.Lay);                             // 往被推的那边倒
            Assert.Equal(shield - full * s.Rules.Vehicles.FlipDamage, s.E[bot].Shield, 2);
        }

        [Fact]
        public void AParkedCarWithACoreTakesOrdersUntilSomeoneDrivesItAndWaitsWhereHeGetsOut()
        {
            var g = VehicleArmsTests.Drive(bp: VehicleCoreTests.WithCore(true)); g.Park(); g.Run(3, 0);
            var s = g.S; int p = g.P; var r = g.R;
            g.Run(3, new Vec2(0f, -1f), InputCmd.Jump);                          // 下车：车停在原地待命
            Assert.False(s.IsDriving(p));
            int car = -1; for (int c = 0; c < s.Count; c++) if (s.E[c].IsCar && s.E[c].Alive) car = c;
            Vec2 left = s.E[car].M.Pos;
            g.Run(r.TickHz * 2, 0);
            Assert.True((s.E[car].M.Pos - left).Len < 0.3f);                    // 人下车后原地待命
            Vec2 goal = left + new Vec2(25f, 0f);
            s.SubmitPlayerRobotOrder(s.E[car].Faction, car, RobotOrderKind.Move, goal, -1);
            g.Run(r.TickHz * 6, 0);
            Assert.True((s.E[car].M.Pos - left).Len > 10f);                     // 没人开：听指令开过去
            // 人坐进去：给车的指令不管用（车已经不在场上，是人在开）
            VehicleArmsTests.Put(s, p, s.E[car].M.Pos.X - r.Units[s.E[car].Unit].Radius - 0.5f, s.E[car].M.Pos.Z);
            g.Run(2, 0); g.Run(6, InputCmd.Jump); g.Run(r.TickHz, 0);
            Assert.True(s.IsDriving(p));
            Vec2 driven = s.E[p].M.Pos;
            s.SubmitPlayerRobotOrder(s.E[car].Faction, car, RobotOrderKind.Move, driven + new Vec2(-25f, 0f), -1);
            g.Run(r.TickHz * 2, 0);
            Assert.True((s.E[p].M.Pos - driven).Len < 0.5f);
            // 没装核心的车：不听
            var b = VehicleArmsTests.Drive(bp: Vehicles.Buggy()); b.Park(); b.Run(3, 0);
            b.Run(3, new Vec2(0f, -1f), InputCmd.Jump);
            int plain = -1; for (int c = 0; c < b.S.Count; c++) if (b.S.E[c].IsCar && b.S.E[c].Alive) plain = c;
            Vec2 stay = b.S.E[plain].M.Pos;
            Assert.False(Simulation.Commandable(b.S.E[plain].Kind, b.R.Units[b.S.E[plain].Unit]));
            b.S.SubmitPlayerRobotOrder(b.S.E[plain].Faction, plain, RobotOrderKind.Move, stay + new Vec2(25f, 0f), -1);
            b.Run(b.R.TickHz * 4, 0);
            Assert.True((b.S.E[plain].M.Pos - stay).Len < 0.3f);
        }

        [Fact]
        public void AnUnmannedCarLeftOnTheZoneIsKeptWithTheVehicles()
        {
            var s = Zone(out int p, out var log, true);
            int unit = s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(false));
            s.BuildVehicle(p, unit); Land(s);
            int shown;
            Assert.Contains(unit, s.KeptVehicleUnits(out shown));                                               // 留在产区上：和别的车一样记成载具
            Assert.DoesNotContain(unit, s.KeptRobotUnits());
        }

        [Fact]
        public void TheAttackersOfAZonePvpBuildNoVehicleAtAll()
        {
            // 产区 PvP 的进攻方不带载具（ARC-R255）：只装核心的也一样（STN-R111.2）
            var s = new Simulation(MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" } }));
            int d = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle)), a = s.JoinPlayer(1, MatchRuleSet.UnitRifle);
            s.Step();
            Assert.False(s.MayBuildVehicles(a));
            Assert.Equal(-1, s.BuildVehicle(a, s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(false))));
            Assert.Equal(-1, s.BuildVehicle(a, s.Rules.AddVehicleUnit(VehicleCoreTests.WithCore(true))));
        }
    }
}
