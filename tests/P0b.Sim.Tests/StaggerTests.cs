using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>双手锤与硬直（GDD-02-R004、R006.3；GDD-01-R005.3、R007）。</summary>
    public class StaggerTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, float ax, float bx, out int a, out int b, EventLog log = null)
        {
            var r = Cage.Rules().WithoutWindup();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            if (log != null) s.Events = log;
            a = Cage.Join(s, Cage.Red, unitA); b = Cage.Join(s, Cage.Blue, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(ax, 24.5f); s.E[b].M.Pos = Cage.At(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, byte buttons, float mx = 0f)
        {
            s.SubmitInput(e, InputCmd.From(new Vec2(mx, 0), 0f, buttons, 0f), seq++, 0, -1f);
        }

        static void Run(Simulation s, int a, int b, int ticks, byte ba, byte bb = 0, float mxa = 0f, float mxb = 0f)
        {
            for (int i = 0; i < ticks; i++) { In(s, a, ba, mxa); In(s, b, bb, mxb); s.Step(); }
        }

        static float Hp(Simulation s, int e) { return s.E[e].Shield; }

        /// <summary>锤的终结技：先蓄满重击（接在轻击之后，得一层势能），再接轻击（反向衔接）。返回终结那一击打掉多少。</summary>
        static float Finisher(Simulation s, int a, int b)
        {
            if (s.E[a].M.LastAct != PlayerMotor.ActLight) { Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 25, 0); }
            s.E[b].Shield = 300f;
            Run(s, a, b, 40, InputCmd.Heavy);
            Spin(s, a, b);                                         // 蓄满是大风车（EQP-46）：等它转完（转的时候连招不计时）再接下一下
            Assert.Equal(0, s.E[a].M.SpinLeft);
            s.E[b].Shield = 300f;
            Assert.True(s.E[a].M.Momentum >= 1);
            float before = Hp(s, b);
            Run(s, a, b, 1, InputCmd.Light);
            Run(s, a, b, 1, 0);
            return before - Hp(s, b);
        }

        /// <summary>等一场大风车转完、重击的间隔过去；途中把挨打的人的护盾补满（整场转下来打得死一个满盾的人），返回这段时间一共打掉多少。</summary>
        static float Spin(Simulation s, int a, int b)
        {
            float total = 0f;
            for (int k = 0; k < 75; k++) { float before = Hp(s, b); Run(s, a, b, 1, 0); total += Math.Max(0f, before - Hp(s, b)); s.E[b].Shield = 300f; }
            return total;
        }

        static float Finisher2(Simulation s, int a, int b) { float before = Hp(s, b); Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 1, 0); return before - Hp(s, b); }

        [Fact]
        public void HammerLightLungesToReachTarget() // CMB-20
        {
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 18f, 22.5f, out a, out b);
            float x0 = s.E[a].M.Pos.X, hp = Hp(s, b);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light, 2.5f), seq++, 0, -1f); In(s, b, 0); s.Step();
            Run(s, a, b, 8, 0);
            Assert.True(s.E[a].M.Pos.X > x0 + 1.5f); // 冲了出去
            Assert.True(Hp(s, b) < hp);            // 原本够不着（4.5 米），突进后打到
            Assert.Equal(0, s.E[b].M.StaggerLeft + s.E[b].M.PendStagger);
        }

        [Fact]
        public void ChargingMovesAtThreeQuarterSpeedAndReleaseStrikes() // GDD-02-R004.2
        {
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 10f, 40f, out a, out b);
            float x0 = s.E[a].M.Pos.X;
            Run(s, a, b, 30, InputCmd.Heavy, 0, 1f);
            float charged = s.E[a].M.Pos.X - x0;
            float x1 = s.E[a].M.Pos.X;
            Run(s, a, b, 60, 0); // 松开出手，等后摇结束
            float x2 = s.E[a].M.Pos.X;
            Run(s, a, b, 30, 0, 0, 1f);
            float normal = s.E[a].M.Pos.X - x2;
            Assert.InRange(charged / normal, 0.72f, 0.78f);
            Assert.True(Math.Abs(x2 - x1) < 0.3f);
        }

        [Fact]
        public void ChargeAddsDamageButOnlyFinisherStaggers() // GDD-02-R004.1、R004.2
        {
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 20f, 22f, out a, out b);
            float hp = Hp(s, b);
            Run(s, a, b, 5, InputCmd.Heavy); Run(s, a, b, 2, 0);
            float weak = hp - Hp(s, b);
            Run(s, a, b, 40, 0);
            s.E[b].Shield = 300f; hp = Hp(s, b);
            Run(s, a, b, 40, InputCmd.Heavy);
            float strong = hp - Hp(s, b) + Spin(s, a, b);              // 蓄满是大风车：把它转完的几下都算上
            Assert.True(weak > 0f && strong > weak * 1.5f, weak + " " + strong);
            Assert.Equal(0, s.E[b].M.StaggerLeft + s.E[b].M.PendStagger); // 蓄满也不硬直
            Run(s, a, b, 220, 0); s.E[b].Shield = 300f;               // 等连招过期
            Assert.Equal(0, s.E[a].M.LastAct);
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 25, 0);
            Run(s, a, b, 40, InputCmd.Heavy); Spin(s, a, b);           // 大风车转完、重击的间隔过去
            s.E[b].Shield = 300f;
            float fin = Finisher2(s, a, b);
            Assert.InRange(fin, 70f * 1.5f - 2f, 70f * 1.5f + 2f);    // 一层势能：轻击伤害 ×1.5
            Assert.True(s.E[b].M.StaggerLeft + s.E[b].M.PendStagger > 0);
            Assert.Equal(0, s.E[a].M.Momentum);                          // 势能被消耗
        }

        [Fact]
        public void MomentumBuildsForwardToThreeAndReverseSpendsIt() // GDD-02-R002
        {
            int a, b; var s = Open(MatchRuleSet.UnitSword, 10f, 40f, out a, out b);
            Run(s, a, b, 1, InputCmd.Dodge); Assert.Equal(0, s.E[a].M.Momentum);
            Run(s, a, b, 15, 0);
            Run(s, a, b, 1, InputCmd.Light); Assert.Equal(1, s.E[a].M.Momentum);   // 闪避→轻击
            Run(s, a, b, 20, 0);
            Run(s, a, b, 1, InputCmd.Light); Assert.Equal(1, s.E[a].M.Momentum);   // 重复同一个动作不加
            Run(s, a, b, 20, 0);
            Run(s, a, b, 1, InputCmd.Heavy); Assert.Equal(2, s.E[a].M.Momentum);   // 轻击→重击
            while (s.E[a].M.DodgeCd > 0) Run(s, a, b, 1, 0);
            Run(s, a, b, 1, InputCmd.Dodge); Assert.Equal(3, s.E[a].M.Momentum);   // 重击→闪避
            Run(s, a, b, 15, 0);
            Run(s, a, b, 1, InputCmd.Light); Assert.Equal(3, s.E[a].M.Momentum);   // 上限 3 层
            Run(s, a, b, 20, 0);
            Run(s, a, b, 1, InputCmd.Heavy);
            Run(s, a, b, 40, 0);
            Run(s, a, b, 1, InputCmd.Light);                                      // 重击→轻击：反向，终结技
            Assert.Equal(0, s.E[a].M.Momentum);
            Assert.True(s.E[a].M.DodgeCd <= 15);                                    // 剑的终结技让闪避很快转好（GDD-02-R003）
            Run(s, a, b, 20, 0);
            Run(s, a, b, 1, InputCmd.Heavy); Assert.Equal(1, s.E[a].M.Momentum);
            Run(s, a, b, 230, 0);
            Assert.Equal(0, s.E[a].M.Momentum);                                     // 太久不接，势能清零
        }

        [Fact]
        public void GrenadeBlastStaggers() // CMB-16
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 20f, 28f, out a, out b);
            for (int i = 0; i < 60 && s.E[b].M.StaggerLeft + s.E[b].M.PendStagger == 0; i++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, i == 0 ? InputCmd.Light : (byte)0, 0f).WithVertical(0f, 0.35f, false), seq++, 0, -1f);
                In(s, b, 0); s.Step();
            }
            Assert.True(s.E[b].Shield < 300f);
            Assert.True(s.E[b].M.StaggerLeft + s.E[b].M.PendStagger > 0);
        }

        [Fact]
        public void StaggeredPlayerCannotMoveAttackOrDodge() // GDD-01-R005.3
        {
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 20f, 22f, out a, out b);
            Finisher(s, a, b);
            Run(s, a, b, 2, 0);
            Assert.True(s.E[b].M.StaggerLeft > 0);
            float x = s.E[b].M.Pos.X, hpA = Hp(s, a);
            int left = s.E[b].M.StaggerLeft;
            Run(s, a, b, left - 1, 0, (byte)(InputCmd.Dodge | InputCmd.Light), 0f, 1f);
            Assert.True(Math.Abs(s.E[b].M.Pos.X - x) < 0.01f);
            Assert.Equal(0, s.E[b].M.InvulnLeft);
            Assert.Equal(hpA, Hp(s, a));
            Run(s, a, b, 6, 0, 0, 0f, 1f);
            Assert.True(s.E[b].M.Pos.X > x + 0.2f); // 硬直结束后恢复行动
        }

        [Fact]
        public void StaggerDecaysThenTargetBecomesImmune() // GDD-01-R007（比例为占位）
        {
            var log = new EventLog();
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 20f, 22f, out a, out b, log);
            s.Rules.StaggerImmuneSec = 20f; s.Rules.StaggerResetSec = 20f; // 蓄满是大风车之后（EQP-46）两次终结技隔得更久，超过了默认的清零与免疫时长；这条测的是衰减本身

            var secs = new List<float>();
            for (int n = 0; n < 5; n++)
            {
                Finisher(s, a, b);
                Run(s, a, b, 45, 0);
                s.E[b].M.Pos = Cage.At(22f, 24.5f); s.E[b].Shield = 300f;
            }
            for (int i = 0; i < log.Recent.Count; i++) if (log.Recent[i].Type == MatchEventType.Stagger) secs.Add(log.Recent[i].V);
            Assert.Equal(5, secs.Count);
            Assert.True(secs[0] > secs[1] && secs[1] > secs[2] && secs[2] > secs[3] && secs[3] > 0f, string.Join(",", secs));
            Assert.Equal(0f, secs[4]); // 第 4 次之后免疫
            Assert.True(s.E[b].StaggerImmuneUntil > 0);
        }

        [Fact]
        public void DodgingTargetIsNotStaggered() // 闪避优先
        {
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 20f, 22f, out a, out b);
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 25, 0);
            Run(s, a, b, 40, InputCmd.Heavy); Spin(s, a, b);           // 大风车转完、重击的间隔过去
            s.E[b].M.Pos = Cage.At(22f, 24.5f);
            float hp = Hp(s, b);
            In(s, a, 0); In(s, b, InputCmd.Dodge, 0f); s.Step(); // 对方先一步闪避
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 1, 0);
            Assert.True(Hp(s, b) >= hp);
            Assert.Equal(0, s.E[b].M.StaggerLeft + s.E[b].M.PendStagger);
        }

        [Fact]
        public void LaserHeavySweepsEveryoneInFrontAndStaggers() // GDD-02-R006.3
        {
            var r = Cage.Rules().WithoutWindup();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            int a = Cage.Join(s, Cage.Red, MatchRuleSet.UnitLaser), b = Cage.Join(s, Cage.Blue, 0), c = Cage.Join(s, Cage.Blue, 0), d = Cage.Join(s, Cage.Blue, 0);
            foreach (int e in new[] { a, b, c, d }) s.E[e].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(20f, 24.5f);
            s.E[b].M.Pos = Cage.At(24f, 23.6f); s.E[c].M.Pos = Cage.At(25f, 26f); // 面前左右各一个
            s.E[d].M.Pos = Cage.At(15f, 24.5f);                               // 背后
            s.Step(); s.Step();
            float hb = Hp(s, b), hc = Hp(s, c), hd = Hp(s, d);
            foreach (int e in new[] { b, c, d }) In(s, e, 0);
            In(s, a, InputCmd.Heavy); s.Step();
            Assert.True(Hp(s, b) < hb && Hp(s, c) < hc, $"a={s.E[a].M.Pos.X},{s.E[a].M.Pos.Z} f={s.E[a].Faction} cd={s.E[a].M.AttackCd} b={s.E[b].M.Pos.X},{s.E[b].M.Pos.Z} fb={s.E[b].Faction} dep={s.E[b].Deployed} hb={Hp(s,b)} hc={Hp(s,c)} beam={s.E[a].BeamUntilTick}");
            Assert.Equal(hd, Hp(s, d));
            Assert.True(s.E[b].M.StaggerLeft + s.E[b].M.PendStagger > 0);
            Assert.True(s.E[c].M.StaggerLeft + s.E[c].M.PendStagger > 0);
            Assert.Equal(0, s.E[d].M.StaggerLeft + s.E[d].M.PendStagger);
        }
    }
}
