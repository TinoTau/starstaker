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
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, unitA); b = s.JoinPlayer(1, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = new Vec2(ax, 24.5f); s.E[b].M.Pos = new Vec2(bx, 24.5f);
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
            // 停火一秒再开：从头聚焦
            for (int k = 0; k < 30; k++) { In(s, a, 0); s.Step(); }
            int before = HitAmounts(log, b).Count;
            In(s, a, InputCmd.Light); s.Step();
            h = HitAmounts(log, b);
            Assert.Equal(before + 1, h.Count);
            Assert.Equal(3f, h[h.Count - 1], 2);
        }

        [Fact]
        public void LaserIsBlockedByCoverAndLimitedByRange()
        {
            int a, b; var s = Open(MatchRuleSet.UnitLaser, 10f, 18f, out a, out b);
            for (int z = 23; z <= 25; z++) s.Terrain.Set(14, z, true);
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 20; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Empty(HitAmounts(log, b));

            s = Open(MatchRuleSet.UnitLaser, 10f, 10f + 15f, out a, out b); // 射程 14 米
            log = new EventLog(); s.Events = log;
            for (int k = 0; k < 20; k++) { In(s, a, InputCmd.Light); s.Step(); }
            Assert.Empty(HitAmounts(log, b));
        }

        [Fact]
        public void GrenadeLobsOverCoverAndHighArcHitsHarder() // GDD-02-R007.2、CMB-03
        {
            int a, b; var s = Open(MatchRuleSet.UnitGrenade, 10f, 18f, out a, out b);
            for (int z = 23; z <= 25; z++) s.Terrain.Set(14, z, true);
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
            for (int z = 23; z <= 25; z++) s.Terrain.Set(13, z, true);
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
            int mate = s.JoinPlayer(0, 0);
            s.E[mate].M.SafeLeft = 0; s.E[mate].M.Pos = new Vec2(16.8f, 24.5f);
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
