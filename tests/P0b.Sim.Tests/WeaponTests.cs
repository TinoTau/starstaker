using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>激光枪与榴弹炮（GDD-02-R006、R007；CMB-02、CMB-03、CMB-08、CMB-09）。</summary>
    public class WeaponTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, float ax, float bx, out int a, out int b)
        {
            var r = Cage.Rules().WithoutWindup();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, unitA); b = Cage.Join(s, Cage.Blue, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(ax, 24.5f); s.E[b].M.Pos = Cage.At(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        static void In(Simulation s, int e, byte buttons, float pitch = 0f, bool auto = true, float aim = 0f)
        {
            s.SubmitInput(e, InputCmd.From(new Vec2(0, 0), aim, buttons, 0f).WithVertical(0f, pitch, auto), seq++, 0, -1f);
        }

        static List<float> HitAmounts(EventLog log, int target)
        {
            var l = new List<float>();
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Hit && log.Recent[i].B == target && log.Recent[i].D == (int)HitVerdict.Hit) l.Add(log.Recent[i].V);
            return l;
        }

        [Fact]
        public void LaserDamageRampsWithFocusAndResetsWhenFireStops() // GDD-02-R006.1
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            s.E[b].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 100; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var h = HitAmounts(log, b);
            Assert.True(h.Count >= 30, "pulses " + h.Count);          // 每 0.1 秒一次
            Assert.Equal(3f, h[0], 2);
            Assert.Equal(9f, h[h.Count - 1], 1);                       // 3 秒聚焦到最大：3 倍
            Assert.True(h[10] > h[0] && h[20] > h[10]);
            Assert.True(s.FocusShown(a) > 0);
            // 停火一秒再开：从头聚焦；给界面看的进度松手后就是 0（不停在旧值上）
            for (int k = 0; k < 30; k++) { In(s, a, 0); s.Step(); }
            Assert.Equal(0, s.FocusShown(a));
            int before = HitAmounts(log, b).Count;
            In(s, a, InputCmd.Light); s.Step();
            h = HitAmounts(log, b);
            Assert.Equal(before + 1, h.Count);
            Assert.Equal(3f, h[h.Count - 1], 2);
        }

        [Fact]
        public void SweepingTheLaserOntoSomeoneElseBrieflyDoesNotLoseTheRamp() // EQP-56：不做锁定；0.5 秒内照回原目标，倍率不断
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            int other = Cage.Join(s, Cage.Blue, 0);
            s.E[other].M.SafeLeft = 0; s.E[other].M.Pos = Cage.At(10f, 32.5f); // 在出手者的侧面（+Z 方向 8 米）
            s.Step();
            s.E[b].Shield = 100000f; s.E[other].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 45; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var first = HitAmounts(log, b);
            float ramped = first[first.Count - 1];
            Assert.True(ramped > 5f, "the beam had not ramped: " + ramped);
            // 不松手，准星扫到另一个人身上 0.3 秒：光束跟着准星走（没有锁定），照的是另一个人，按基础伤害算（准星刚动过，带微追踪的 1.5 倍）
            for (int k = 0; k < 9; k++) { In(s, a, InputCmd.Light, 0f, true, 1.5708f); s.Step(); }
            Assert.Equal(first.Count, HitAmounts(log, b).Count);
            var onOther = HitAmounts(log, other);
            Assert.NotEmpty(onOther);
            Assert.Equal(4.5f, onOther[0], 2);
            // 照回原目标：倍率接着算，没有从头来
            for (int k = 0; k < 6; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var back = HitAmounts(log, b);
            Assert.True(back.Count > first.Count, "the beam did not come back");
            Assert.True(back[first.Count] >= ramped, "the ramp was lost: " + ramped + " -> " + back[first.Count]);
            // 在另一个人身上停了 1 秒：原来的聚焦过了宽限，从这个人聚起
            for (int k = 0; k < 30; k++) { In(s, a, InputCmd.Light, 0f, true, 1.5708f); s.Step(); }
            onOther = HitAmounts(log, other);
            Assert.True(onOther[onOther.Count - 1] > 3.5f, "the beam never started ramping on the new target");
            for (int k = 0; k < 3; k++) { In(s, a, InputCmd.Light); s.Step(); }
            back = HitAmounts(log, b);
            Assert.True(back[back.Count - 1] < ramped, "the old ramp survived a full second away");
        }

        [Fact]
        public void KeepingTheAimMovingOnTheTargetMakesTheLaserHitOneAndAHalfTimesAsHard() // GDD-02-R006.2 微追踪；倍率 1.5 来自用户
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            Assert.Equal(1.5f, s.Rules.Weapons[MatchRuleSet.WeaponLaser].MicroTrackMul);
            s.E[b].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            // 准星纹丝不动：没有加成（聚焦满了是 9）
            for (int k = 0; k < 100; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var h = HitAmounts(log, b);
            Assert.Equal(9f, h[h.Count - 1], 1);
            // 不松手，准星在目标身上小幅来回晃（±0.02 弧度，8 米外约 16 厘米）：1.5 倍
            int before = h.Count;
            for (int k = 0; k < 30; k++) { In(s, a, InputCmd.Light, 0f, true, (k / 3) % 2 == 0 ? 0.02f : -0.02f); s.Step(); }
            h = HitAmounts(log, b);
            Assert.True(h.Count >= before + 9, "the wiggling beam missed");
            Assert.Equal(13.5f, h[h.Count - 1], 1);
            // 不晃了：0.3 秒后加成消失
            for (int k = 0; k < 30; k++) { In(s, a, InputCmd.Light, 0f, true, -0.02f); s.Step(); }
            h = HitAmounts(log, b);
            Assert.Equal(9f, h[h.Count - 1], 1);
        }

        [Theory]
        [InlineData(0.3f, true)]   // 挡住 0.3 秒：宽限 0.5 秒以内，照回来倍率接着算
        [InlineData(1.0f, false)]  // 挡住 1 秒：从头聚焦
        public void ALaserKeepsItsRampIfItIsBackOnTheTargetWithinTheGrace(float blockedSec, bool kept) // EQP-56：“偏离目标0.5内切换回来能够继续维持高伤害”
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            Assert.Equal(0.5f, s.Rules.Weapons[MatchRuleSet.WeaponLaser].FocusGraceSec);
            s.E[b].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 45; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var h = HitAmounts(log, b);
            float ramped = h[h.Count - 1]; int count = h.Count;
            Assert.True(ramped > 5f);
            for (int z = 23; z <= 25; z++) Cage.Set(s, 14, z, true);       // 掩体挡在中间
            for (int k = 0; k < (int)(blockedSec * 30); k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Equal(count, HitAmounts(log, b).Count);
            for (int z = 23; z <= 25; z++) Cage.Set(s, 14, z, false);
            for (int k = 0; k < 6; k++) { In(s, a, InputCmd.Light); s.Step(); }
            h = HitAmounts(log, b);
            Assert.True(h.Count > count, "the beam did not come back");
            if (kept) Assert.True(h[count] >= ramped, "the ramp was lost: " + ramped + " -> " + h[count]); else Assert.Equal(3f, h[count], 2);
        }

        [Fact]
        public void ADodgeStillBreaksTheLasersFocus() // 闪避照旧躲得掉、照旧失焦（用户 21:48 否定了“穿闪避”）
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            s.E[b].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 45; k++) { In(s, a, InputCmd.Light); s.Step(); }
            int count = HitAmounts(log, b).Count;
            s.E[b].M.InvulnLeft = 6;
            for (int k = 0; k < 6; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Equal(count, HitAmounts(log, b).Count);
            for (int k = 0; k < 6; k++) { In(s, a, InputCmd.Light); s.Step(); }
            var h = HitAmounts(log, b);
            Assert.True(h.Count > count);
            Assert.Equal(3f, h[count], 2);
        }

        [Fact]
        public void ALaserBeamOnSomeoneItsSweepJustHitStartsAtFullFocus() // EQP-62：“激光横扫之后再用轻攻击能直接造成最大倍率的持续伤害”
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 16f, out a, out b);   // 6 米：在横扫的距离里
            s.E[b].Shield = 100000f;
            var log = new EventLog(); s.Events = log;
            In(s, a, InputCmd.Heavy); s.Step();
            for (int k = 0; k < 60 && HitAmounts(log, b).Count == 0; k++) { In(s, a, 0); s.Step(); }
            var h = HitAmounts(log, b);
            Assert.Single(h);                                                          // 横扫打中了
            // 横扫的间隔过了以后照射：第一束就是满聚焦（3 的 3 倍）
            for (int k = 0; k < 75 && HitAmounts(log, b).Count < 3; k++) { In(s, a, InputCmd.Light); s.Step(); }
            h = HitAmounts(log, b);
            Assert.True(h.Count >= 3, "the beam did not follow the sweep");
            Assert.Equal(9f, h[1], 1);
            Assert.Equal(9f, h[2], 1);
            // 没有被横扫打中的人：照射照常从头聚焦
            int c, d; var s2 = Open(MatchRuleSet.UnitLaser, 10f, 16f, out c, out d);
            s2.E[d].Shield = 100000f;
            var log2 = new EventLog(); s2.Events = log2;
            for (int k = 0; k < 12; k++) { In(s2, c, InputCmd.Light); s2.Step(); }
            Assert.Equal(3f, HitAmounts(log2, d)[0], 2);
        }

        [Fact]
        public void LaserIsBlockedByCoverAndLimitedByRange()
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            for (int z = 23; z <= 25; z++) Cage.Set(s, 14, z, true);
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 20; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Empty(HitAmounts(log, b));

            float range = MatchRuleSet.Station().Weapons[MatchRuleSet.WeaponLaser].Range;
            Assert.Equal(14f, range);                                        // 用户 2026-12-11：恢复 14 米（试过 18 米，穿上套装后偏强）
            s = Open(MatchRuleSet.UnitLaser, 10f, 10f + range + 1f, out a, out b); // 射程外 1 米：照不到
            log = new EventLog(); s.Events = log;
            for (int k = 0; k < 20; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Empty(HitAmounts(log, b));
            s = Open(MatchRuleSet.UnitLaser, 10f, 10f + range - 1f, out a, out b); // 射程内 1 米：照得到
            log = new EventLog(); s.Events = log;
            for (int k = 0; k < 20; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.NotEmpty(HitAmounts(log, b));
        }

        [Fact]
        public void GrenadeLobsOverCoverAndHighArcHitsHarder() // GDD-02-R007.2、CMB-03
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 10f, 18f, out a, out b);
            for (int z = 23; z <= 25; z++) Cage.Set(s, 14, z, true);
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitGrenade].Weapon];
            var log = new EventLog(); s.Events = log;
            float hi = Ballistics.HighArc(w.ProjectileSpeed, w.ArcGravity, 8f, -s.Rules.SightHeight);
            In(s, a, InputCmd.Light, hi, false); s.Step();
            for (int k = 0; k < 120; k++) { In(s, a, 0); s.Step(); }
            var h = HitAmounts(log, b);
            Assert.Single(h);
            Assert.True(h[0] > w.Damage * 1.3f, "high arc " + h[0]);
            Assert.Equal(s.Rules.Units[MatchRuleSet.UnitGrenade].MaxShield, s.E[a].Shield); // 不伤自己
        }

        [Fact]
        public void GrenadeExplodesOnCoverAndCoverShieldsWhoIsBehindIt()
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 10f, 14.8f, out a, out b);
            for (int z = 23; z <= 25; z++) Cage.Set(s, 13, z, true);
            var log = new EventLog(); s.Events = log;
            In(s, a, InputCmd.Light, 0f, false); s.Step();
            for (int k = 0; k < 60; k++) { In(s, a, 0); s.Step(); }
            Assert.Empty(HitAmounts(log, b));
            int booms = 0;
            for (int i = 0; i < log.Recent.Count; i++) if (log.Recent[i].Type == MatchEventType.Explode) booms++;
            Assert.Equal(1, booms);
        }

        [Fact]
        public void GrenadeDoesNotHurtTeammatesOrTheThrower() // CMB-09
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 10f, 16f, out a, out b);
            int mate = Cage.Join(s, Cage.Red, 0);
            s.E[mate].M.SafeLeft = 0; s.E[mate].M.Pos = Cage.At(16.8f, 24.5f);
            s.Step();
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitGrenade].Weapon];
            var log = new EventLog(); s.Events = log;
            In(s, a, InputCmd.Light, Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, 6f, -s.Rules.SightHeight), false); s.Step();
            for (int k = 0; k < 60; k++) { In(s, a, 0); s.Step(); }
            Assert.Single(HitAmounts(log, b));
            Assert.Empty(HitAmounts(log, mate));
            // 朝脚下打：炸在自己身边也不受伤
            float full = s.E[a].Shield;
            for (int k = 0; k < 40; k++) { In(s, a, 0); s.Step(); }
            In(s, a, InputCmd.Light, -1.3f, false); s.Step();
            for (int k = 0; k < 30; k++) { In(s, a, 0); s.Step(); }
            Assert.True(s.E[a].Shield >= full);
        }

        [Fact]
        public void GrenadeHasNoHeavyAttack() // GDD-02-R007.1
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 10f, 16f, out a, out b);
            In(s, a, InputCmd.Heavy); s.Step();
            Assert.Equal(0, s.ProjCount);
        }
    }
}
