// 车队第一轮：机器人核心零件（STN-R97.1、R99.3“驾驶座和核心可以同装”、R111；细节设计第三节第 1、2 条，STN-R100 确认）——
// 只装核心、不装驾驶座的是没人能开的无人车（坐不进去）；两样都装的算车（坐得进去，没人开时听指令）；两样都没有不合规；核心按机器人的核心收高级素材，
// 没有驾驶座就不收操纵杆。装了核心的车怎么动在 CarBotTests。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleCoreTests
    {
        /// <summary>小车把驾驶座换成机器人核心（seat：留着驾驶座、另加一个核心）。</summary>
        internal static Blueprint WithCore(bool seat)
        {
            var bp = Vehicles.Buggy(); bp.Name = seat ? "corebuggy" : "botbuggy";
            var parts = bp.Parts.ToList();
            int s = parts.FindIndex(p => p.Vehicle == VehicleKind.Seat);
            var core = parts[s]; core.Vehicle = VehicleKind.Core; core.Half = new Vec3(0.3f, 0.3f, 0.3f);
            core.Pos = new Vec3(parts[s].Pos.X - (seat ? 0.7f : 0f), parts[s].Pos.Y - parts[s].Half.Y + 0.3f, parts[s].Pos.Z);   // 坐在驾驶座的那块车身上
            if (seat) parts.Add(core);
            else parts[s] = core;
            bp.Parts = parts.ToArray();
            return bp;
        }

        [Fact]
        public void ACoreWithoutASeatMakesAnUnmannedCarAndWithASeatADrivableOne()
        {
            var r = new VehicleRules();
            var bot = VehicleSpec.Of(WithCore(false), r);
            Assert.True(bot.Valid, string.Join("; ", bot.Problems));
            Assert.True(bot.Unmanned); Assert.True(bot.HasCore); Assert.False(bot.HasSeat);
            Assert.False(bot.Unit().Drivable); Assert.True(bot.Unit().RobotCore);
            var both = VehicleSpec.Of(WithCore(true), r);
            Assert.True(both.Valid, string.Join("; ", both.Problems));
            Assert.False(both.Unmanned);
            Assert.True(both.Unit().Drivable); Assert.True(both.Unit().RobotCore);
            var plain = VehicleSpec.Of(Vehicles.Buggy(), r);
            Assert.False(plain.Unmanned); Assert.True(plain.Unit().Drivable); Assert.False(plain.Unit().RobotCore);
            // 两样都没有、两个核心：不合规
            var none = Vehicles.Buggy(); none.Parts = none.Parts.Where(p => p.Vehicle != VehicleKind.Seat).ToArray();
            Assert.Contains("needs a driver seat or a robot core", VehicleSpec.Of(none, r).Problems);
            var two = WithCore(false); var extra = two.Parts.First(p => p.Vehicle == VehicleKind.Core); extra.Pos = new Vec3(extra.Pos.X - 0.6f, extra.Pos.Y, extra.Pos.Z);
            two.Parts = two.Parts.Concat(new[] { extra }).ToArray();
            Assert.Contains(VehicleSpec.Of(two, r).Problems, p => p.StartsWith("one robot core only", StringComparison.Ordinal));
            // 存档的文本里写成 core，读回来一样
            var back = Blueprint.Parse(WithCore(true).ToText());
            Assert.Equal(1, back.Parts.Count(p => p.Vehicle == VehicleKind.Core));
            Assert.Equal(WithCore(true).ContentId(), back.ContentId());
        }

        [Fact]
        public void TheCoreCostsWhatARobotsCoreCostsAndAStickIsOnlyForASeat()
        {
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1 });
            var plain = rules.VehicleCost(Vehicles.Buggy());
            var bot = rules.VehicleCost(WithCore(false));
            var both = rules.VehicleCost(WithCore(true));
            int core = Simulation.RobotCost(rules)[MatchRuleSet.MatCore];   // 一台机器人的核心（TPL-R34）
            Assert.True(core > 0);
            Assert.Equal(0, bot[MatchRuleSet.MatHeart]);                    // 没有驾驶座：不收操纵杆
            Assert.Equal(core, bot[MatchRuleSet.MatCore]);
            Assert.Equal(plain[MatchRuleSet.MatHeart], both[MatchRuleSet.MatHeart]);   // 有驾驶座：照收操纵杆
            Assert.Equal(plain[MatchRuleSet.MatCore] + core, both[MatchRuleSet.MatCore]);
            Assert.Equal(plain[MatchRuleSet.MatHide], both[MatchRuleSet.MatHide]);      // 核心不另收普通素材
        }

        [Fact]
        public void NobodyGetsIntoAnUnmannedCar()
        {
            var g = VehicleArmsTests.Drive(bp: Vehicles.Buggy()); g.Park(); g.Run(3, 0);
            var s = g.S; int p = g.P; var r = g.R;
            g.Run(3, new Vec2(0f, -1f), InputCmd.Jump);                       // 下车
            Assert.False(s.IsDriving(p));
            int car = -1; for (int c = 0; c < s.Count; c++) if (s.E[c].IsCar && s.E[c].Alive) car = c;
            Assert.True(car >= 0);
            var def = r.Units[s.E[car].Unit];
            float rad = def.Radius;
            def.Drivable = false;                                             // 当它是只装了核心的（无人车）
            g.Run(r.TickHz * 2, 0);
            VehicleArmsTests.Put(s, p, s.E[car].M.Pos.X - rad - 0.5f, s.E[car].M.Pos.Z);
            g.Run(2, 0);
            g.Run(6, InputCmd.Jump); g.Run(r.TickHz, 0);
            Assert.False(s.IsDriving(p));
            def.Drivable = true;                                              // 对照：装了驾驶座的，同样跳一下就坐进去了
            VehicleArmsTests.Put(s, p, s.E[car].M.Pos.X - rad - 0.5f, s.E[car].M.Pos.Z);
            g.Run(2, 0);
            g.Run(6, InputCmd.Jump); g.Run(r.TickHz, 0);
            Assert.True(s.IsDriving(p));
        }
    }
}
