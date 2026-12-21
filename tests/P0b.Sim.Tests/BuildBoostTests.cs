// 站定加速建造（STN-R72“玩家可以通过在建筑旁站定3秒来加速建筑制造过程，这也是多人产区的玩法”；STN-R72.3“每人加一倍，可叠加”）：
// 人在一栋还在建的建筑旁边 3 米以内、连续 3 秒没移动也没出手，这一栋就建得快；一个人 2 倍速，两个人 3 倍；挪了位置、出了手从头算；离得远的不算。
using System;
using Xunit;
using FortBuildTests = P0b.Sim.Tests.FortBuildTests;

namespace StarStaker.Sim.Tests
{
    public class BuildBoostTests
    {
        /// <summary>占领局里放下一段外墙（20 秒建成），返回模拟；players：几个人。人先都站在远处。</summary>
        static Simulation WallUnderConstruction(int players, out int[] who)
        {
            var s = FortBuildTests.Claim(out int a);
            who = new int[players]; who[0] = a;
            for (int k = 1; k < players; k++) who[k] = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            s.Step();
            var piece = FortBuildTests.Piece(s, true); var at = FortBuildTests.Spot(s, a, piece);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            Assert.True(s.UnderConstruction(0));
            foreach (int p in who) Stand(s, p, 15f);   // 都先离开 15 米：不算在旁边
            return s;
        }

        /// <summary>把人放到这一栋占地外面 away 米的地方（+x 一侧）。</summary>
        static void Stand(Simulation s, int p, float away, float dz = 0f)
        {
            var u = s.Terrain.Fort.Units[0];
            s.E[p].M.Pos = new Vec2(u.Max.X + away, (u.Min.Z + u.Max.Z) * 0.5f + dz); s.E[p].M.Vel = new Vec2(0f, 0f);
        }

        /// <summary>往前跑，返回建成用了多少秒（从现在起）；最多跑 limit 秒。每一步调 each（没有就不调）。</summary>
        static float SecondsToFinish(Simulation s, float limit, Action<int> each = null)
        {
            int hz = s.Rules.TickHz;
            for (int t = 0; t < limit * hz; t++)
            {
                if (each != null) each(t);
                s.Step();
                if (!s.UnderConstruction(0)) return (t + 1) / (float)hz;
            }
            return float.PositiveInfinity;
        }

        [Fact]
        public void NobodyNearItTakesTheFullTwentySeconds()
        {
            var s = WallUnderConstruction(1, out int[] who);
            Assert.Equal(0, s.BuildHelpers(0));
            Assert.InRange(SecondsToFinish(s, 25f), 19.8f, 20.2f);
        }

        [Fact]
        public void OnePlayerStandingStillBesideItDoublesTheSpeedAfterThreeSeconds()
        {
            var s = WallUnderConstruction(1, out int[] who);
            Stand(s, who[0], 1.5f);
            int hz = s.Rules.TickHz;
            for (int t = 0; t < 2.5f * hz; t++) s.Step();
            Assert.Equal(0, s.BuildHelpers(0));          // 还没站满 3 秒
            for (int t = 0; t < 1f * hz; t++) s.Step();
            Assert.Equal(1, s.BuildHelpers(0));
            // 已经过了 3.5 秒；前 3 秒照常，之后 2 倍速：一共 3 + 17 / 2 = 11.5 秒
            Assert.InRange(3.5f + SecondsToFinish(s, 25f), 11.3f, 11.8f);
        }

        [Fact]
        public void TwoPlayersStackToThreeTimesTheSpeed()
        {
            var s = WallUnderConstruction(2, out int[] who);
            Stand(s, who[0], 1.5f, -1.5f); Stand(s, who[1], 1.5f, 1.5f);
            // 3 + 17 / 3 = 8.67 秒
            Assert.InRange(SecondsToFinish(s, 25f, t => { if (t == 4 * s.Rules.TickHz) Assert.Equal(2, s.BuildHelpers(0)); }), 8.5f, 8.9f);
        }

        [Fact]
        public void MovingAttackingOrStandingTooFarAwayDoesNotCount()
        {
            // 每 2 秒挪一下：永远站不满 3 秒
            var s = WallUnderConstruction(1, out int[] who);
            int hz = s.Rules.TickHz;
            Assert.InRange(SecondsToFinish(s, 25f, t => { if (t % (2 * hz) == 0) Stand(s, who[0], 1.5f, (t / (2 * hz)) % 2 * 0.5f); }), 19.8f, 20.2f);
            // 站着不动但一直按着攻击：不算
            s = WallUnderConstruction(1, out who);
            Stand(s, who[0], 1.5f);
            int q = s.SlotOf[who[0]];
            Assert.InRange(SecondsToFinish(s, 25f, t => { s.LastInput[q].Buttons |= InputCmd.Light; Assert.Equal(0, s.BuildHelpers(0)); }), 19.8f, 20.2f);
            // 站在 4 米外（够不着 3 米）：不算
            s = WallUnderConstruction(1, out who);
            Stand(s, who[0], 4f);
            Assert.InRange(SecondsToFinish(s, 25f), 19.8f, 20.2f);
        }
    }
}
