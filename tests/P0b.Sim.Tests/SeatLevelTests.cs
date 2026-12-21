// 对手档案定的肉鸽起始等级是给坐在那个席位上的那个人的（OpponentProfile.cs 的 SetSeatLevels）：他走了，下一个坐这个席位的人不带着它（代码审查 2026-12-20）。
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class SeatLevelTests
    {
        [Fact]
        public void TheNextPlayerInASeatDoesNotInheritAProfilesStartingLevels()
        {
            var r = MatchRuleSet.Create("pvp-dualship", new MatchParams { Seed = 3, Party = 1, DynamicJoin = true });
            var s = new Simulation(r);
            int bot = s.JoinPlayer(0, MatchRuleSet.UnitRifle); int q = s.SlotOf[bot];
            OpponentProfiles.Dress(s, bot, OpponentProfiles.Find("maxed"), MatchRuleSet.UnitRifle, new Rng(1));
            Assert.Equal(r.Growth.MainMax, s.RogMain[q][Rog.Range]);   // 满配：主武器各项满级
            s.LeavePlayer(bot);
            int human = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            Assert.Equal(q, s.SlotOf[human]);                          // 同一个席位
            s.Wear(human, Loadout.Parse("weapon:rifle:1-0-0"));
            Assert.Equal(System.Math.Max(1, r.Growth.StartMainLevel), (int)s.RogMain[q][Rog.Range]);   // 照他自己的武器和整局的起始等级，不是满配的 6
        }
    }
}
