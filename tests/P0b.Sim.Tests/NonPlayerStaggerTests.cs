using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 怪物和机器人都能被硬直（PVE-34），走的是和玩家同一个硬直函数、同一份状态；延迟补偿对它们同样生效（PVE-35）。
    /// 规则集是公共八角笼原样（带前摇，没有用 WithoutWindup），只换成空场并放进一只怪物和一台敌方机器人。
    /// </summary>
    public class NonPlayerStaggerTests
    {
        const float AttackerX = 14f, LineZ = 24.5f;
        uint seq = 1;

        /// <summary>passive：靶子不还手也不走动（野怪阵营不把别人当敌人；机器人用“维修”指令待命）。否则按正常敌对关系行动。</summary>
        static Simulation Open(int unit, EntityKind targetKind, float dist, bool passive, out int a, out int t, EventLog log)
        {
            var r = Cage.Rules();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            r.Monsters = 1;
            r.Factions[Cage.Blue].HasPods = true; r.Pods.TotalUnits = 1; r.Pods.PodSize = 1;
            if (passive)
            {
                int n = r.FactionCount;
                r.Hostile = new bool[n, n];
                for (int x = 0; x < n; x++)
                    for (int y = 0; y < n; y++) r.Hostile[x, y] = x != y && x != r.WildFaction;
            }
            var s = new Simulation(r);
            s.Events = log;
            a = Cage.Join(s, Cage.Red, unit);
            s.E[a].M.SafeLeft = 0; s.E[a].M.Pos = Cage.At(AttackerX, LineZ);
            t = -1;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.E[i].Kind == EntityKind.Player) continue;
                if (s.E[i].Kind == targetKind && t < 0) { t = i; continue; }
                s.E[i].Deployed = false; s.E[i].Alive = false; // 另一种靶子不上场
            }
            Assert.True(t >= 0);
            s.E[t].Deployed = true; s.E[t].Alive = true;
            if (passive) s.E[t].Order = RobotOrderKind.Repair;
            s.E[t].M.Pos = Cage.At(AttackerX + dist, LineZ); s.E[t].OrderPos = s.E[t].M.Pos; s.E[t].Shield = 100000f;
            s.Step(); s.Step();
            return s;
        }

        void Fire(Simulation s, int a, byte buttons, int hold, int idle, float pitch = 0f, bool autoPitch = true, float viewLagTicks = 2f)
        {
            for (int k = 0; k < hold + idle; k++)
            {
                byte b = k < hold ? buttons : (byte)0;
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, b, 0f).WithVertical(0f, pitch, autoPitch), seq++, 0, s.Tick - viewLagTicks);
                s.Step();
            }
        }

        static List<float> StaggerSecs(EventLog log, int t)
        {
            var v = new List<float>();
            for (int i = 0; i < log.Recent.Count; i++)
                if (log.Recent[i].Type == MatchEventType.Stagger && log.Recent[i].B == t) v.Add(log.Recent[i].V);
            return v;
        }

        static void AssertStaggered(string what, EntityKind kind, EventLog log, Simulation s, int t)
        {
            var secs = StaggerSecs(log, t);
            Assert.True(secs.Count > 0 && secs[0] > 0f, what + " did not stagger the " + kind);
        }

        /// <summary>出手之后逐 tick 观察：靶子是否真的进入了硬直状态（不只是发了事件）。</summary>
        bool RunUntilStaggerStarts(Simulation s, int a, int t, int maxTicks)
        {
            for (int k = 0; k < maxTicks; k++)
            {
                if (s.E[t].M.StaggerLeft > 0) return true;
                Fire(s, a, 0, 0, 1);
            }
            return s.E[t].M.StaggerLeft > 0;
        }

        // ---------------------------------------------------------------- 四种造成硬直的出手，各打怪物与机器人

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void HammerChargedHeavyFinisherStaggersNonPlayer(EntityKind kind) // GDD-02-R004.1
        {
            // 锤的蓄力重击只有作为终结技（闪避之后直接重击，消耗势能）才造成硬直；单纯蓄满不硬直，对玩家也一样
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitHammer, kind, 2.5f, true, out a, out t, log);
            s.E[a].M.LastAct = PlayerMotor.ActDodge; s.E[a].M.Momentum = 2; s.E[a].M.ChainLeft = 200;
            Fire(s, a, InputCmd.Heavy, 40, 1);
            AssertStaggered("hammer charged heavy (finisher)", kind, log, s, t);
            Assert.True(RunUntilStaggerStarts(s, a, t, 5), "stagger never started on the " + kind);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void HammerChargedHeavyWithoutMomentumDoesNotStaggerNonPlayer(EntityKind kind) // 与玩家相同：蓄满也不硬直
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitHammer, kind, 2.5f, true, out a, out t, log);
            Fire(s, a, InputCmd.Heavy, 40, 10);
            Assert.True(s.E[t].Shield < 100000f, "charged heavy did not hit the " + kind);
            Assert.Empty(StaggerSecs(log, t));
            Assert.Equal(0, s.E[t].M.StaggerLeft + s.E[t].M.PendStagger);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void FinisherStaggersNonPlayer(EntityKind kind) // GDD-02-R002、R004.1：重击之后接轻击
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitHammer, kind, 2.5f, true, out a, out t, log);
            s.E[a].M.LastAct = PlayerMotor.ActHeavy; s.E[a].M.Momentum = 1; s.E[a].M.ChainLeft = 200;
            Fire(s, a, InputCmd.Light, 1, 8);
            AssertStaggered("hammer finisher", kind, log, s, t);
            Assert.True(RunUntilStaggerStarts(s, a, t, 5), "stagger never started on the " + kind);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void LaserSweepStaggersNonPlayer(EntityKind kind) // GDD-02-R006.3
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitLaser, kind, 5f, true, out a, out t, log);
            Fire(s, a, InputCmd.Heavy, 1, 11);
            AssertStaggered("laser sweep", kind, log, s, t);
            Assert.True(RunUntilStaggerStarts(s, a, t, 5), "stagger never started on the " + kind);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void GrenadeBlastStaggersNonPlayer(EntityKind kind) // CMB-16
        {
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitGrenade, kind, 8f, true, out a, out t, log);
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitGrenade].Weapon];
            float pitch = Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, 8f, -s.Rules.SightHeight);
            Fire(s, a, InputCmd.Light, 1, 0, pitch, false);
            bool started = false;
            for (int k = 0; k < 60 && !started; k++) { Fire(s, a, 0, 0, 1, pitch, false); started = s.E[t].M.StaggerLeft > 0; }
            AssertStaggered("grenade blast", kind, log, s, t);
            Assert.True(started, "stagger never started on the " + kind);
        }

        // ---------------------------------------------------------------- 硬直期间不行动

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void StaggeredNonPlayerDoesNotMoveOrAttack(EntityKind kind)
        {
            // 靶子按正常敌对关系行动：会朝玩家走过来并出手
            var log = new EventLog(); int a, t;
            var s = Open(MatchRuleSet.UnitLaser, kind, 7.5f, false, out a, out t, log);
            float startDist = s.E[t].M.Pos.X - s.E[a].M.Pos.X;
            Fire(s, a, InputCmd.Heavy, 1, 0);
            Assert.True(RunUntilStaggerStarts(s, a, t, 20), "sweep did not stagger the approaching " + kind);
            Assert.True(s.E[t].M.Pos.X - s.E[a].M.Pos.X < startDist - 0.5f, kind + " was not approaching before the stagger");

            Vec2 held = s.E[t].M.Pos;
            int nextAttack = s.E[t].NextAttackTick;
            int ticks = 1; // 观察到硬直的那个 tick，它已经没有行动
            s.E[t].M.Pos = held = new Vec2(s.E[a].M.Pos.X + 1.5f, Cage.Z(LineZ)); // 挪到贴身：够得着也不许出手
            float shield = s.E[a].Shield;
            while (s.E[t].M.StaggerLeft > 0)
            {
                Fire(s, a, 0, 0, 1);
                ticks++;
                Assert.Equal(held.X, s.E[t].M.Pos.X);
                Assert.Equal(held.Z, s.E[t].M.Pos.Z);
                Assert.Equal(nextAttack, s.E[t].NextAttackTick);      // 没有出手
                Assert.True(s.E[a].Shield >= shield, kind + " attacked while staggered");
                shield = s.E[a].Shield;
            }
            // 时长：激光横扫的基础硬直，第一次不衰减
            var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitLaser].Weapon];
            Assert.Equal(s.Ticks(w.StaggerSec * s.Rules.StaggerDecay[0]), ticks);
            // 硬直结束后恢复行动：贴身的敌人出手了
            Fire(s, a, 0, 0, 3);
            Assert.True(s.E[t].NextAttackTick > nextAttack, kind + " did not resume attacking after the stagger");
            Assert.True(s.E[a].Shield < shield, kind + " did not damage the player after the stagger");
        }

        // ---------------------------------------------------------------- 衰减与免疫：与玩家逐次相同

        List<float> SweepRepeatedly(EntityKind kind, out int immuneUntil)
        {
            var log = new EventLog(); int a, t;
            Simulation s;
            if (kind == EntityKind.Player)
            {
                var r = Cage.Rules();
                r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
                s = new Simulation(r);
                s.Events = log;
                a = Cage.Join(s, Cage.Red, MatchRuleSet.UnitLaser); t = Cage.Join(s, Cage.Blue, MatchRuleSet.UnitRifle);
                s.E[a].M.SafeLeft = 0; s.E[t].M.SafeLeft = 0;
                s.E[a].M.Pos = Cage.At(AttackerX, LineZ); s.E[t].M.Pos = Cage.At(AttackerX + 5f, LineZ);
                s.Step(); s.Step();
            }
            else s = Open(MatchRuleSet.UnitLaser, kind, 5f, true, out a, out t, log);

            uint targetSeq = 1;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    if (kind == EntityKind.Player) s.SubmitInput(t, InputCmd.From(new Vec2(0, 0), 3.14159274f, 0), targetSeq++, 0, -1f);
                    Fire(s, a, 0, 0, 1);
                }
            };
            Action sweep = () =>
            {
                if (kind == EntityKind.Player) s.SubmitInput(t, InputCmd.From(new Vec2(0, 0), 3.14159274f, 0), targetSeq++, 0, -1f);
                Fire(s, a, InputCmd.Heavy, 1, 0);
                s.E[t].Shield = Math.Max(s.E[t].Shield, 300f);
            };
            // 6 次横扫，间隔约 2 秒（前摇 0.35 秒加冷却 1.5 秒）：前 4 次逐次衰减，之后免疫
            for (int n = 0; n < 6; n++) { sweep(); run(60); }
            immuneUntil = s.E[t].StaggerImmuneUntil;
            // 等免疫期过去再扫一次：从头算
            run(s.Ticks(s.Rules.StaggerImmuneSec));
            sweep(); run(20);
            return StaggerSecs(log, t);
        }

        [Fact]
        public void PlayerStaggerDecaysToImmunityThenStartsOver() // GDD-01-R007：作为下面对照的基准
        {
            int immune;
            var secs = SweepRepeatedly(EntityKind.Player, out immune);
            Assert.Equal(7, secs.Count);
            Assert.True(secs[0] > secs[1] && secs[1] > secs[2] && secs[2] > secs[3] && secs[3] > 0f, string.Join(",", secs));
            Assert.Equal(0f, secs[4]);
            Assert.Equal(0f, secs[5]);
            Assert.Equal(secs[0], secs[6]);
            Assert.True(immune > 0);
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void NonPlayerStaggerDecayAndImmunityMatchPlayers(EntityKind kind)
        {
            int immunePlayer, immune;
            var player = SweepRepeatedly(EntityKind.Player, out immunePlayer);
            var secs = SweepRepeatedly(kind, out immune);
            Assert.Equal(player.Count, secs.Count);
            for (int i = 0; i < secs.Count; i++) Assert.Equal(player[i], secs[i]);
            Assert.Equal(immunePlayer, immune); // 免疫到同一个 tick
        }

        // ---------------------------------------------------------------- 延迟补偿（PVE-35）

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void LagCompensationRewindsNonPlayers(EntityKind kind)
        {
            // 靶子先站在瞄准线上，然后被挪到线外。出手者的画面还停在挪走之前：应当判中（按他看到的位置）。
            foreach (bool staleView in new[] { true, false })
            {
                var log = new EventLog(); int a, t;
                var s = Open(MatchRuleSet.UnitLaser, kind, 8f, true, out a, out t, log);
                Fire(s, a, 0, 0, 6);
                float seen = s.Tick;                       // 出手者画面停在这个 tick
                s.E[t].M.Pos = Cage.At(AttackerX + 8f, LineZ + 6f);
                float before = s.E[t].Shield;
                var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitLaser].Weapon];
                int wind = s.Ticks(w.WindupSec);
                for (int k = 0; k < wind + 1; k++)
                {
                    float view = staleView ? seen : s.Tick; // 对照：画面是最新的，看到的是挪走之后
                    s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light), seq++, 0, view);
                    s.Step();
                }
                Assert.True(s.Tick - seen <= s.Rules.LagCompMaxMs * s.Rules.TickHz / 1000f, "test rewinds further than the cap");
                if (staleView) Assert.True(s.E[t].Shield < before, "laser aimed at where the shooter saw the " + kind + " did not hit");
                else Assert.Equal(before, s.E[t].Shield);
            }
        }

        [Theory]
        [InlineData(EntityKind.Monster)]
        [InlineData(EntityKind.Robot)]
        public void LagCompensationRewindsNonPlayersForMelee(EntityKind kind)
        {
            foreach (bool staleView in new[] { true, false })
            {
                var log = new EventLog(); int a, t;
                var s = Open(MatchRuleSet.UnitSword, kind, 2f, true, out a, out t, log);
                Fire(s, a, 0, 0, 6);
                float seen = s.Tick;
                s.E[t].M.Pos = Cage.At(AttackerX + 2f, LineZ + 8f);
                float before = s.E[t].Shield;
                var w = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitSword].Weapon];
                int wind = s.Ticks(w.WindupSec);
                for (int k = 0; k < wind + 1; k++)
                {
                    float view = staleView ? seen : s.Tick;
                    s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light), seq++, 0, view);
                    s.Step();
                }
                // 近战命中后还要过一遍视线检查（按回退后的位置），这里是空场，不会挡
                if (staleView) Assert.True(s.E[t].Shield < before, "sword swung at where the shooter saw the " + kind + " did not hit");
                else Assert.Equal(before, s.E[t].Shield);
            }
        }
    }
}
