// ArenaTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：SwordAndRifleHaveTheSameBaseSpeed、Travel、RifleCanSprayWhileMovingButAtHalfSpeed、RifleReloadsAfterFifteenShotsAndAfterAHeavyShot、SwordLightAttackLungesForward、LungeReachesAndHitsATargetBeyondSwordRange、SwingingSwordIsFasterThanAFiringRifleButSlowerThanAFleeingOne、SwordDodgesFartherThanRifle、BotsFightInThePublicArena
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class ArenaTests
    {
        [Fact]
        public void SwordAndRifleHaveTheSameBaseSpeed() // 停止攻击就能以相同的基本速度脱离
        {
            var r = Cage.Rules().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            Assert.Equal(r.Units[0].Speed, r.Units[1].Speed);
        }

        static float Travel(Simulation s, int e, Vec2 dir, byte buttons, int ticks, float lunge = 0f)
        {
            var p0 = s.E[e].M.Pos;
            for (int k = 0; k < ticks; k++) { s.SubmitInput(e, InputCmd.From(dir, (float)Math.Atan2(dir.Z, dir.X), buttons, lunge), seq++, 0, -1f); s.Step(); }
            return (float)Math.Sqrt(Vec2.DistSq(p0, s.E[e].M.Pos));
        }

        [Fact]
        public void RifleCanSprayWhileMovingButAtHalfSpeed() // 允许移动输出，开火期间减速
        {
            int a, b;
            var s = Open(0, 0, 36f, 12f, out a, out b);
            float free = Travel(s, a, new Vec2(-1, 0), 0, 60);
            s.E[a].M.Pos = Cage.At(36f, 24.5f);
            float firing = Travel(s, a, new Vec2(-1, 0), InputCmd.Light, 60);
            Assert.InRange(firing / free, 0.45f, 0.6f);
            // 停止攻击后恢复全速
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            s.E[a].M.Pos = Cage.At(36f, 24.5f);
            Assert.Equal(free, Travel(s, a, new Vec2(-1, 0), 0, 60), 2);
        }

        [Fact]
        public void RifleReloadsAfterFifteenShotsAndAfterAHeavyShot() // 持续扫射需要换弹
        {
            int a, b;
            var s = Open(0, 0, 10f, 40f, out a, out b);
            var w = s.Rules.Weapons[1];
            int shots = 0, lastId = 0, ticks = 0, longestGap = 0, gap = 0;
            // 按住轻击 8 秒
            for (; ticks < 240; ticks++)
            {
                int before = s.E[a].M.Ammo;
                bool cdReady = s.E[a].M.AttackCd <= 1;
                In(s, a, new Vec2(0, 0), 3.14159f, InputCmd.Light); s.Step();
                bool fired = cdReady && s.E[a].M.AttackCd > 1;
                if (fired) { shots++; if (shots == w.MagSize) lastId = ticks; gap = 0; } else { gap++; if (gap > longestGap) longestGap = gap; }
            }
            Assert.True(lastId > 0);
            Assert.InRange(longestGap, (int)(w.ReloadSec * 30) - 2, (int)(w.ReloadSec * 30) + 2); // 打空 15 发后停了约 1.5 秒
            // 重击之后也要换弹
            for (int k = 0; k < 90; k++) { In(s, a, new Vec2(0, 0), 3.14159f, 0); s.Step(); }
            In(s, a, new Vec2(0, 0), 3.14159f, InputCmd.Heavy); s.Step();
            Assert.Equal((int)Math.Ceiling((w.HeavyCooldownSec + w.ReloadSec) * 30 - 1e-3), s.E[a].M.AttackCd);
        }

        [Fact]
        public void SwordLightAttackLungesForward() // 一边挥剑一边往前冲
        {
            int a, b;
            var s = Open(1, 0, 10f, 40f, out a, out b);
            var w = s.Rules.Weapons[0];
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light, 99f), seq++, 0, -1f); // 请求很远，上限 2.5 米
            s.Step();
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            Assert.Equal(Cage.X(10f) + w.LungeMax, s.E[a].M.Pos.X, 1);
            // 重击不突进
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            float x = s.E[a].M.Pos.X;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Heavy, 99f), seq++, 0, -1f); s.Step();
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            Assert.Equal(x, s.E[a].M.Pos.X, 2);
        }

        [Fact]
        public void LungeReachesAndHitsATargetBeyondSwordRange()
        {
            int a, b;
            var s = Open(1, 0, 20f, 24.3f, out a, out b); // 相距 4.3 米，剑的射程 2.4 米
            var log = new EventLog(); s.Events = log;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light, 2.5f), 500, 0, -1f);
            s.Step();
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void SwingingSwordIsFasterThanAFiringRifleButSlowerThanAFleeingOne()
        {
            // 这是整套制衡的核心：枪手开着火退不掉，停火转身就能脱身
            int a, b;
            var s = Open(1, 0, 8f, 40f, out a, out b);
            float swinging = Travel(s, a, new Vec2(1, 0), InputCmd.Light, 135, 99f) / 4.5f;
            var s2 = Open(0, 0, 36f, 12f, out a, out b);
            float firing = Travel(s2, a, new Vec2(-1, 0), InputCmd.Light, 60) / 2f;
            float fleeing = s.Rules.Units[0].Speed;
            Assert.True(swinging > firing + 1f, "swinging " + swinging + " firing " + firing);
            Assert.True(swinging < fleeing, "swinging " + swinging + " fleeing " + fleeing);
            Assert.True(swinging > fleeing * 0.8f, "swinging " + swinging);
        }

        [Fact]
        public void SwordDodgesFartherThanRifle() // 近战闪避距离更长
        {
            int a, b;
            var s = Open(1, 0, 10f, 10f, out a, out b);
            s.E[b].M.Pos = Cage.At(10f, 30f);
            In(s, a, new Vec2(1, 0), 0f, InputCmd.Dodge); In(s, b, new Vec2(1, 0), 0f, InputCmd.Dodge); s.Step();
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0f, 0); In(s, b, new Vec2(0, 0), 0f, 0); s.Step(); }
            float sword = s.E[a].M.Pos.X - Cage.X(10f), rifle = s.E[b].M.Pos.X - Cage.X(10f);
            Assert.Equal(rifle * 1.6f, sword, 1);
        }

        [Fact]
        public void BotsFightInTheCage()
        {
            var s = new Simulation(Cage.Rules().WithoutWindup());
            var log = new EventLog(); s.Events = log;
            var brains = new List<BotIndividual>(); var views = new List<WorldView>();
            for (int k = 0; k < 8; k++)
            {
                int e = Cage.Join(s, Cage.Red + k % 2, k % 4 < 2 ? 0 : 1);
                brains.Add(new BotIndividual(e, new BotDifficulty(), 100 + k)); views.Add(new WorldView(s, Cage.Red + k % 2));
            }
            for (int k = 0; k < 30 * 120; k++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s);
                s.Step();
            }
            Assert.True(log.CountByType[(int)MatchEventType.Kill] >= 3, "kills=" + log.CountByType[(int)MatchEventType.Kill]);
        }
    }
}
