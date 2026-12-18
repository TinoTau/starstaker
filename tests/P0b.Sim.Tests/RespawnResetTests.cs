using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 重生是个人状态重置（PVE-33）：玩家操作造成的状态不带过死亡。
    /// 重构第 1 步留下 6 组仍会带过死亡的状态，这里每组一个用例，另加两个从玩家角度看的行为用例。
    /// 规则集是公共八角笼原样，只把地形换成空场。
    /// </summary>
    public class RespawnResetTests
    {
        static Simulation Arena(out int a, out int b)
        {
            var r = Cage.Rules();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, MatchRuleSet.UnitHammer);
            b = Cage.Join(s, Cage.Blue, MatchRuleSet.UnitRifle);
            s.Step();
            return s;
        }

        static void Kill(Simulation s, int a, int b)
        {
            s.E[a].M.SafeLeft = 0;
            s.E[a].Shield = 1f;
            s.Damage(b, s.E[b].Faction, a, s.Rules.Weapons[s.Rules.Units[s.E[b].Unit].Weapon]);
            Assert.False(s.E[a].Alive);
        }

        static void WaitForRespawn(Simulation s, int a)
        {
            for (int k = 0; k < s.Ticks(s.Rules.RespawnSec) + 2 && !s.E[a].Alive; k++) s.Step();
            Assert.True(s.E[a].Alive, "did not respawn");
        }

        [Fact]
        public void RespawnClearsStaggerAndPendingStagger()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.StaggerLeft = 20; s.E[a].M.PendStagger = 15; s.E[a].M.PendStaggerSeq = 5u;
            Kill(s, a, b);
            Assert.Equal(20, s.E[a].M.StaggerLeft); // 死亡本身不清：清理发生在重生
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.StaggerLeft);
            Assert.Equal(0, s.E[a].M.PendStagger);
            Assert.Equal(0u, s.E[a].M.PendStaggerSeq);
        }

        [Fact]
        public void RespawnClearsHeavyCharge()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.ChargeTicks = 30;
            Kill(s, a, b);
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.ChargeTicks);
        }

        [Fact]
        public void RespawnClearsDodgeGlide()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.GlideLeft = 6; s.E[a].M.DashDir = new Vec2(1f, 0f); s.E[a].M.DashSpeed = 22f;
            Kill(s, a, b);
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.GlideLeft);
            Assert.Equal(0f, s.E[a].M.DashDir.X);
            Assert.Equal(0f, s.E[a].M.DashDir.Z);
            Assert.Equal(0f, s.E[a].M.DashSpeed);
        }

        [Fact]
        public void RespawnClearsBurst()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.BurstLeft = 12; s.E[a].M.Bursting = true;
            Kill(s, a, b);
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.BurstLeft);
            Assert.False(s.E[a].M.Bursting);
        }

        [Fact]
        public void RespawnClearsDodgeCooldown()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.DodgeCd = s.Ticks(s.Rules.DodgeCooldownSec) + s.Ticks(s.Rules.RespawnSec) + 100; // 长到复活时一定还没走完
            Kill(s, a, b);
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.DodgeCd);
        }

        [Fact]
        public void RespawnClearsMomentumAndCombo()
        {
            int a, b; var s = Arena(out a, out b);
            s.E[a].M.Momentum = 3; s.E[a].M.LastAct = PlayerMotor.ActHeavy; s.E[a].M.ChainLeft = 200;
            Kill(s, a, b);
            WaitForRespawn(s, a);
            Assert.Equal(0, s.E[a].M.Momentum);
            Assert.Equal(0, s.E[a].M.LastAct);
            Assert.Equal(0, s.E[a].M.ChainLeft);
        }

        [Fact]
        public void StaggerJudgedBeforeDeathDoesNotStartAfterRespawn() // 审查 H-02 点名的回归
        {
            // 硬直已经判定、约定从之后的某个输入序号开始，人先死了：复活后走到那个序号不应该硬直
            int a, b; var s = Arena(out a, out b);
            uint seq = 1;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f);
            s.Step();
            s.E[a].M.PendStagger = 24; s.E[a].M.PendStaggerSeq = seq + 3;
            Kill(s, a, b);
            while (!s.E[a].Alive) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            var start = s.E[a].M.Pos;
            for (int k = 0; k < 10; k++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 1), 1.5707964f, 0), seq++, 0, -1f);
                s.Step();
                Assert.Equal(0, s.E[a].M.StaggerLeft);
            }
            Assert.True(Vec2.DistSq(start, s.E[a].M.Pos) > 1f, "player did not move after respawn");
        }

        [Fact]
        public void ChargeHeldAtDeathDoesNotFireAfterRespawn()
        {
            // 锤蓄力到一半死亡：复活后（离开安全区无敌）不按重击键，不应该打出蓄力重击
            int a, b; var s = Arena(out a, out b);
            var log = new EventLog(); s.Events = log;
            uint seq = 1;
            s.E[a].M.SafeLeft = 0;
            for (int k = 0; k < 15; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Heavy), seq++, 0, -1f); s.Step(); }
            Assert.True(s.E[a].M.ChargeTicks > 0, "hammer did not charge");
            Kill(s, a, b);
            // 倒下以后还按着一会儿再松开（TPL-R83 以后，复活那一刻还按着重击就是在安全区里按攻击：解除无敌、重新蓄力——那是新的一下，不是这条测试要看的）
            for (int dead = 0; !s.E[a].Alive; dead++) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, dead < 30 ? InputCmd.Heavy : (byte)0), seq++, 0, -1f); s.Step(); }
            s.E[a].M.SafeLeft = 0;
            Assert.Equal(0, s.E[a].M.ChargeTicks);
            for (int k = 0; k < 5; k++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f);
                s.Step();
                Assert.Equal(0, s.E[a].M.AttackCd); // 松手没有触发出手
            }
        }
    }
}
