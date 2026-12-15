using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 玩家的每一种出手都要能打到非玩家单位（怪物、机器人），不只是打到玩家（代码审查 H-01）。
    /// 规则集是正式的公共八角笼（弹性命中开启、带前摇），只额外放进一只怪物和一台敌方机器人当靶子。
    /// </summary>
    public class NonPlayerHitTests
    {
        const float AttackerX = 14f, LineZ = 24.5f;

        static Simulation Open(int unit, EntityKind targetKind, float dist, out int a, out int t, EventLog log)
        {
            var r = Cage.Rules();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            r.Monsters = 1;
            r.Factions[Cage.Blue].HasPods = true; r.Pods.TotalUnits = 1; r.Pods.PodSize = 1;
            // 靶子不还手也不走动：野怪阵营不把别人当敌人（别人照样把它当敌人）；机器人用“维修”指令原地待命
            int n = r.FactionCount;
            r.Hostile = new bool[n, n];
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++) r.Hostile[x, y] = x != y && x != r.WildFaction;
            var s = new Simulation(r);
            s.Events = log;
            a = Cage.Join(s, Cage.Red, unit);
            s.E[a].M.SafeLeft = 0; s.E[a].M.Pos = Cage.At(AttackerX, LineZ);
            t = -1;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == targetKind) { t = i; break; }
            Assert.True(t >= 0);
            s.E[t].Deployed = true; s.E[t].Alive = true; s.E[t].Order = RobotOrderKind.Repair;
            s.E[t].M.Pos = Cage.At(AttackerX + dist, LineZ); s.E[t].OrderPos = s.E[t].M.Pos; s.E[t].Shield = 100000f;
            s.Step(); s.Step();
            return s;
        }

        static uint seq = 1;

        /// <summary>按住 hold 个 tick，再松开 idle 个 tick。画面时间取两个 tick 之前，和真实客户端一样带延迟补偿。</summary>
        static void Fire(Simulation s, int a, byte buttons, int hold, int idle, float lunge = 0f, float pitch = 0f, bool autoPitch = true)
        {
            for (int k = 0; k < hold + idle; k++)
            {
                byte b = k < hold ? buttons : (byte)0;
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, b, lunge).WithVertical(0f, pitch, autoPitch), seq++, 0, s.Tick - 2f);
                s.Step();
            }
        }

        static int Hits(EventLog log, int a, int t)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
            {
                var e = log.Recent[i];
                if (e.Type == MatchEventType.Hit && e.A == a && e.B == t && e.D == (int)HitVerdict.Hit && e.V > 0f) n++;
            }
            return n;
        }

        static void AssertHits(string what, EntityKind kind, EventLog log, Simulation s, int a, int t)
        {
            Assert.True(Hits(log, a, t) > 0, what + " did not hit the " + kind);
            Assert.True(s.E[t].Shield < 100000f, what + " did not damage the " + kind);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void SwordLightHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitSword, kind, 2.0f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 1, 20);
            AssertHits("sword light", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void SwordLightWithLungeHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitSword, kind, 4.2f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 1, 20, 2.5f);
            AssertHits("sword lunge", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void SwordHeavyHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitSword, kind, 2.0f, out a, out t, log);
            Fire(s, a, InputCmd.Heavy, 1, 20);
            AssertHits("sword heavy", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void LaserBeamHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitLaser, kind, 8f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 30, 5);
            AssertHits("laser beam", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void LaserSweepHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitLaser, kind, 5f, out a, out t, log);
            Fire(s, a, InputCmd.Heavy, 1, 25);
            AssertHits("laser sweep", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void HammerLightHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitHammer, kind, 2.5f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 1, 20);
            AssertHits("hammer light", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void HammerChargedHeavyHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitHammer, kind, 2.5f, out a, out t, log);
            Fire(s, a, InputCmd.Heavy, 40, 20);
            AssertHits("hammer heavy", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void RifleHitsNonPlayer(EntityKind kind)
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitRifle, kind, 10f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 1, 30);
            AssertHits("rifle", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void GrenadeBlastHitsNonPlayer(EntityKind kind)
        {
            // 手动给俯仰（第一、第三人称）：落点在靶子脚下
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitGrenade, kind, 8f, out a, out t, log);
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitGrenade].Weapon];
            float pitch = Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, 8f, -s.Rules.SightHeight);
            Fire(s, a, InputCmd.Light, 1, 60, 0f, pitch, false);
            AssertHits("grenade blast", kind, log, s, a, t);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void GrenadeAutoAimHitsNonPlayer(EntityKind kind)
        {
            // 俯仰交给服务器（触屏、MOBA 视角）：服务器要能瞄到非玩家，否则按 30 度抛出，飞过头
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitGrenade, kind, 8f, out a, out t, log);
            Fire(s, a, InputCmd.Light, 1, 60);
            AssertHits("grenade auto-aim", kind, log, s, a, t);
        }
    }
}
