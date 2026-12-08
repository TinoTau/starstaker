using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>前摇、连发减速、连段闪避（CMB-21、CMB-22）。用正式规则，不去掉前摇。</summary>
    public class TempoTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, float ax, float bx, out int a, out int b)
        {
            var r = MatchRuleSet.PublicArena();
            r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, unitA); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = new Vec2(ax, 24.5f); s.E[b].M.Pos = new Vec2(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        static void Run(Simulation s, int a, int b, int ticks, byte ba, float mxa = 0f, byte bb = 0)
        {
            for (int i = 0; i < ticks; i++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(mxa, 0), 0f, ba, 0f), seq++, 0, -1f);
                s.SubmitInput(b, InputCmd.From(new Vec2(0, 0), 0f, bb, 0f), seq++, 0, -1f);
                s.Step();
            }
        }

        [Fact]
        public void AttackLandsOnlyAfterWindupAndDodgeCancelsIt() // CMB-21
        {
            int a, b; var s = Open(MatchRuleSet.UnitSword, 20f, 22f, out a, out b);
            float hp = s.E[b].Shield;
            Run(s, a, b, 1, InputCmd.Light);
            Assert.True(s.E[a].M.WindLeft > 0);
            Assert.Equal(hp, s.E[b].Shield);          // 前摇中还没打到
            Run(s, a, b, 6, 0);
            Assert.True(s.E[b].Shield < hp);          // 前摇结束才出手
            Run(s, a, b, 30, 0);
            hp = s.E[b].Shield;
            Run(s, a, b, 1, InputCmd.Heavy);
            Assert.True(s.E[a].M.WindLeft > 0);
            Run(s, a, b, 1, InputCmd.Dodge);          // 前摇中闪避：取消这一击
            Assert.Equal(0, s.E[a].M.WindLeft);
            Run(s, a, b, 12, 0);
            Assert.True(s.E[b].Shield >= hp);
        }

        [Fact]
        public void StaggerInterruptsWindup() // CMB-21
        {
            int a, b; var s = Open(MatchRuleSet.UnitRifle, 20f, 24f, out a, out b);
            Run(s, a, b, 1, InputCmd.Heavy);
            Assert.True(s.E[a].M.WindLeft > 0);
            s.E[a].M.StaggerLeft = 10;
            Run(s, a, b, 15, 0);
            Assert.Equal(0, s.E[a].M.WindLeft);
            Assert.Equal(300f, s.E[b].Shield);
        }

        [Fact]
        public void RifleBurstHasNoWindupAfterFirstShotButMovesSlower() // CMB-22
        {
            int a, b; var s = Open(MatchRuleSet.UnitRifle, 10f, 40f, out a, out b);
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitRifle].Weapon];
            Run(s, a, b, 1, InputCmd.Light, 1f);
            Assert.True(s.E[a].M.WindLeft > 0);                      // 第一发有前摇
            int ammo0 = 0; int shots = 0; bool windAgain = false;
            Run(s, a, b, 6, InputCmd.Light, 1f);
            ammo0 = s.E[a].M.Ammo;
            for (int i = 0; i < 60; i++)
            {
                int before = s.E[a].M.Ammo;
                Run(s, a, b, 1, InputCmd.Light, 1f);
                if (s.E[a].M.Ammo != before) shots++;
                if (s.E[a].M.WindLeft > 0) windAgain = true;
            }
            Assert.False(windAgain);                               // 按住连发：之后没有前摇
            Assert.True(shots >= 6);
            Assert.True(s.E[a].M.Bursting);
            float x0 = s.E[a].M.Pos.X;
            Run(s, a, b, 15, InputCmd.Light, 1f);
            float burstSpeed = (s.E[a].M.Pos.X - x0) / 0.5f;
            Assert.InRange(burstSpeed, 6f * w.BurstMoveFactor - 0.3f, 6f * w.BurstMoveFactor + 0.3f); // 连发时更慢
            Run(s, a, b, 40, 0, 1f);
            Assert.False(s.E[a].M.Bursting);                         // 停火后恢复
        }

        [Fact]
        public void ChainDodgeAfterHeavyIgnoresCooldown() // CMB-21
        {
            int a, b; var s = Open(MatchRuleSet.UnitSword, 10f, 40f, out a, out b);
            Run(s, a, b, 1, InputCmd.Dodge); Run(s, a, b, 12, 0);
            Assert.True(s.E[a].M.DodgeCd > 100);
            float x = s.E[a].M.Pos.X;
            Run(s, a, b, 1, InputCmd.Dodge); Run(s, a, b, 10, 0);
            Assert.True(Math.Abs(s.E[a].M.Pos.X - x) < 0.1f);        // 冷却中，平时闪不了
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
            Run(s, a, b, 1, InputCmd.Heavy); Run(s, a, b, 14, 0);  // 闪避→轻击→重击
            Assert.Equal(2, s.E[a].M.Momentum);
            Assert.True(s.E[a].M.DodgeCd > 0);
            Run(s, a, b, 1, InputCmd.Dodge, 1f);                   // 重击之后接闪避：不用等冷却
            Assert.True(s.E[a].M.InvulnLeft > 0);
            Assert.Equal(3, s.E[a].M.Momentum);
        }

        static float MinStepAfterDodge(int unit, bool chain)
        {
            int a, b; var s = Open(unit, 10f, 40f, out a, out b);
            if (chain)
            {
                Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
                Run(s, a, b, 1, InputCmd.Heavy); Run(s, a, b, 14, 0);
            }
            Run(s, a, b, 1, InputCmd.Dodge, 1f);
            Run(s, a, b, 8, 0, 1f);                 // 闪避的冲刺阶段
            float prev = s.E[a].M.Pos.X, first = 0f;
            Run(s, a, b, 1, 0, 1f);
            first = s.E[a].M.Pos.X - prev;            // 冲刺结束后第一个 tick 走了多远
            return first * 30f;
        }

        [Fact]
        public void ActiveDodgeGlidesOutButChainDodgeStopsShort() // CMB-28
        {
            float active = MinStepAfterDodge(MatchRuleSet.UnitSword, false);
            float chained = MinStepAfterDodge(MatchRuleSet.UnitSword, true);
            Assert.True(active > 12f, "active " + active);   // 主动闪避：刚结束时仍远快于走路的 6 米/秒
            Assert.InRange(chained, 5.5f, 6.5f);             // 连段闪避：直接回到走路速度
        }
    }
}
