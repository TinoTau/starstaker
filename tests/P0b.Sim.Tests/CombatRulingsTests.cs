using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>2026-12-10 12:28 的一批裁定：锤的横挥与大风车（EQP-46）、步枪的倍率与闪避后增伤（EQP-47）、爆头（EQP-48）、机器人与怪物的远程会打偏（PVE-119）。</summary>
    public class CombatRulingsTests
    {
        static uint seq = 1;

        static Simulation Open(int unitA, float ax, float bx, out int a, out int b, EventLog log)
        {
            var r = Cage.Rules().WithoutWindup();
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            s.Events = log;
            a = Cage.Join(s, Cage.Red, unitA); b = Cage.Join(s, Cage.Blue, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(ax, 24.5f); s.E[b].M.Pos = Cage.At(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        static void Run(Simulation s, int a, int b, int ticks, byte buttons, float pitch = float.NaN)
        {
            for (int i = 0; i < ticks; i++)
            {
                var c = InputCmd.From(new Vec2(0, 0), 0f, buttons, 0f);
                if (!float.IsNaN(pitch)) c = c.WithVertical(0f, pitch, false);
                s.SubmitInput(a, c, seq++, 0, -1f);
                s.SubmitInput(b, InputCmd.From(new Vec2(0, 0), 0f, 0, 0f), seq++, 0, -1f);
                s.E[b].Shield = 300f;
                s.Step();
            }
        }

        static List<float> Hits(EventLog log, int a, int b)
        {
            var v = new List<float>();
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.A == a && e.B == b && e.V > 0f) v.Add(e.V);
            return v;
        }

        [Fact]
        public void AShortHammerChargeIsOneSwingInFrontAndALongOneIsAWindmillAllAround()
        {
            var log = new EventLog();
            int a, b; var s = Open(MatchRuleSet.UnitHammer, 20f, 18.2f, out a, out b, log);   // b 在 a 的背后（a 面朝 +X）
            var w = s.Rules.Weapons[MatchRuleSet.WeaponHammer];
            // 蓄不到 0.3 秒：一记横挥，只打正面，背后的人打不到
            Run(s, a, b, 4, InputCmd.Heavy); Run(s, a, b, 30, 0);
            Assert.Empty(Hits(log, a, b)); Assert.Equal(0, s.E[a].M.SpinLeft);
            s.E[b].M.Pos = Cage.At(22f, 24.5f); log.Recent.Clear();
            Run(s, a, b, 4, InputCmd.Heavy); Run(s, a, b, 30, 0);
            Assert.Single(Hits(log, a, b));
            // 蓄够了：大风车，转着打周围一圈，背后的人也挨打，而且不止一下；转的时候可以跳
            s.E[b].M.Pos = Cage.At(18.2f, 24.5f); log.Recent.Clear();
            Run(s, a, b, 30, InputCmd.Heavy); Run(s, a, b, 1, 0);
            Assert.True(s.E[a].M.SpinLeft > 0);
            float y0 = s.E[a].M.Y;
            Run(s, a, b, 1, InputCmd.Jump); Run(s, a, b, 5, 0);
            Assert.True(s.E[a].M.Y > y0 + 0.2f, "could not jump while spinning"); Assert.True(s.E[a].M.SpinLeft > 0);
            Run(s, a, b, 60, 0);
            Assert.Equal(0, s.E[a].M.SpinLeft);
            var hits = Hits(log, a, b);
            Assert.True(hits.Count >= 3, "the windmill hit only " + hits.Count + " times");
            float charge = 30f / PlayerMotor.Ticks(w.ChargeMaxSec, 30);
            float each = w.HeavyDamage * (w.ChargeMinMul + (1f - w.ChargeMinMul) * charge) * w.SpinHitFraction;
            foreach (float v in hits) Assert.InRange(v, each - 0.5f, each + 0.5f);
        }

        [Fact]
        public void ASwordSweepHitsEveryoneInAWideArcAndItsChopOnlyThoseStraightAhead()
        {
            // EQP-50：近战都是范围攻击；轻击是横扫（宽），重击是劈砍（窄）；够多远看范围等级
            var log = new EventLog();
            int a, b; var s = Open(MatchRuleSet.UnitSword, 20f, 21.6f, out a, out b, log);
            int c = Cage.Join(s, Cage.Blue, 0); s.E[c].M.SafeLeft = 0;
            Action place = () => { s.E[a].M.Pos = Cage.At(20f, 24.5f); s.E[b].M.Pos = Cage.At(21.6f, 24.5f); s.E[c].M.Pos = Cage.At(21.8f, 25.4f); s.E[c].Shield = 300f; }; // c 在 b 旁边：离正前方约 27 度（突进之后更偏）
            place(); Run(s, a, b, 3, 0); log.Recent.Clear();                                       // 站定几个 tick：命中按上一个 tick 的位置判
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
            Assert.Single(Hits(log, a, b)); Assert.Single(Hits(log, a, c));                       // 横扫：两个都挨上，伤害相同
            Assert.Equal(Hits(log, a, b)[0], Hits(log, a, c)[0], 2);
            Run(s, a, b, 40, 0); place(); Run(s, a, b, 3, 0); log.Recent.Clear();
            Run(s, a, b, 1, InputCmd.Heavy); Run(s, a, b, 30, 0);
            Assert.Single(Hits(log, a, b)); Assert.Empty(Hits(log, a, c));                        // 劈砍：只有正前方的
        }

        [Fact]
        public void TheRifleHitsOneAndAHalfTimesAsHardForFiveSecondsAfterADodgeAndReloadsFaster()
        {
            // GDD-02-R005.2 此前没有实现；倍率按 EQP-47 是 1.5
            var log = new EventLog();
            int a, b; var s = Open(MatchRuleSet.UnitRifle, 20f, 26f, out a, out b, log);
            var w = s.Rules.Weapons[MatchRuleSet.WeaponRifle];
            Assert.Equal(1.5f, w.OverheatMultiplier); Assert.Equal(1.5f, w.DodgeBuffMul); Assert.Equal(5f, w.DodgeBuffSec); Assert.True(w.ReloadSec < 1.5f);
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
            Assert.Equal(w.Damage, Hits(log, a, b)[0], 2);
            Run(s, a, b, 1, InputCmd.Dodge); Run(s, a, b, 30, 0);
            s.E[a].M.Pos = Cage.At(20f, 24.5f); s.E[b].M.Pos = Cage.At(26f, 24.5f); log.Recent.Clear();
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
            Assert.Equal(w.Damage * 1.5f, Hits(log, a, b)[0], 2);
            Run(s, a, b, (int)(w.DodgeBuffSec * 30), 0); log.Recent.Clear();
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);
            Assert.Equal(w.Damage, Hits(log, a, b)[0], 2);
        }

        [Fact]
        public void AShotAimedAtTheHeadHitsOneAndAHalfTimesAsHard()
        {
            // EQP-48：抬枪瞄着头（身高的 78% 以上）打是爆头；平着打身体不是；自动俯仰（俯视、触屏）不算
            var log = new EventLog();
            int a, b; var s = Open(MatchRuleSet.UnitRifle, 20f, 26f, out a, out b, log);
            var r = s.Rules; var w = r.Weapons[MatchRuleSet.WeaponRifle];
            float head = (float)Math.Atan2(r.BodyHeight * 0.9f - r.SightHeight, 6f);
            Run(s, a, b, 1, InputCmd.Light, 0f); Run(s, a, b, 20, 0, 0f);
            Assert.Equal(w.Damage, Hits(log, a, b)[0], 2);
            log.Recent.Clear();
            Run(s, a, b, 1, InputCmd.Light, head); Run(s, a, b, 20, 0, head);
            Assert.Equal(w.Damage * r.HeadshotMul, Hits(log, a, b)[0], 2);
            Assert.Equal(1, s.E[a].Headshots);
            log.Recent.Clear();
            Run(s, a, b, 1, InputCmd.Light); Run(s, a, b, 20, 0);           // 自动俯仰
            Assert.Equal(w.Damage, Hits(log, a, b)[0], 2);
        }

        [Theory]
        [InlineData(MatchRuleSet.UnitNativeShooter, false)]
        [InlineData(MatchRuleSet.UnitNativeFlyer, true)]
        public void MonstersMissSomeOfTheirShotsAndMoreOfThemWhenFlying(int unit, bool flying)
        {
            // PVE-119：站着不动的靶子，地面的怪物也有一部分打偏，飞着的更多
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.Fort.WeaponsFire = false;   // 堡垒上的攻击组件不开火（原来是把占位炮台的伤害设成 0，ARC-R298 换掉了）
            var log = new EventLog { Capacity = 1000000 };
            var s = new Simulation(r); s.Events = log;
            int p = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle));
            s.Step();
            Vec2 at = new Vec2(s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            s.E[p].M.Pos = at; s.E[p].M.Y = s.Terrain.FieldHeight(at.X, at.Z);
            int m = -1;
            for (int i = 0; i < s.BossEntity && m < 0; i++) if (s.E[i].Kind == EntityKind.Monster && s.E[i].Faction == r.WildFaction && !s.E[i].Alive) m = i;
            s.E[m].Unit = (short)unit; s.E[m].Deployed = true; s.E[m].Alive = true; s.E[m].Shield = 1e7f; s.E[m].Target = -1; s.E[m].SiegeBuilding = -1;
            // 飞行怪物在 10 米高处、射程 12 米：水平离得近才够得着（它按水平距离判断够不够，离远了打出去的弹道飞不到，这是现状，另记）
            float dx = flying ? 3f : 8f;
            s.E[m].M.Pos = at + new Vec2(dx, 0f); s.E[m].M.Y = s.Terrain.FieldHeight(at.X + dx, at.Z) + r.Units[unit].FlyHeight;
            int shots = 0, seen = 0;
            for (int k = 0; k < 30 * 400; k++)
            {
                s.E[p].Shield = 1e7f; s.E[p].M.Pos = at;
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0, 0f), seq++, 0, -1f);
                s.Step();
                for (int j = 0; j < s.ProjCount; j++) if (s.Proj[j].Owner == m && s.Proj[j].Id != seen && s.Proj[j].Id > seen) { seen = s.Proj[j].Id; shots++; }
            }
            int hits = 0;
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.A == m && e.B == p && e.V > 0f) hits++;
            Assert.True(shots > 100, "only " + shots + " shots");
            float want = 1f - (flying ? r.NpcMissChanceFlying : r.NpcMissChance), got = hits / (float)shots;
            Assert.InRange(got, want - 0.1f, want + 0.1f);
        }
    }
}
