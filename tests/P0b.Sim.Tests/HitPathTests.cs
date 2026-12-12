using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 命中判定只有一条路径，就是八角笼的那一条（PVE-30、PVE-32）；决定手感的数值在规则集里，逻辑里不写数字（PVE-31）。
    /// </summary>
    public class HitPathTests
    {
        static readonly Func<MatchRuleSet>[] AllRuleSets =
        {
            MatchRuleSet.PublicArena, MatchRuleSet.SphereArena, MatchRuleSet.PlanetArena, MatchRuleSet.ShellArena,
            MatchRuleSet.Arena, MatchRuleSet.ArenaFourWay, MatchRuleSet.Raid,
            () => MatchRuleSet.ZonePvp(), () => MatchRuleSet.ZonePvpWorstCase(), MatchRuleSet.ZoneDouble,
        };

        [Fact]
        public void EveryRuleSetUsesTheOctagonHitPathAndItsNumbers()
        {
            var oct = MatchRuleSet.PublicArena();
            Assert.Equal(350f, oct.LagCompMaxMs);
            foreach (var make in AllRuleSets)
            {
                var r = make();
                Assert.True(oct.LagCompMaxMs == r.LagCompMaxMs, r.Name + " rewind cap");
                Assert.True(oct.ElasticPad == r.ElasticPad && oct.ElasticAngle == r.ElasticAngle, r.Name + " aim tolerance");
                Assert.True(oct.MeleeArcCos == r.MeleeArcCos && oct.MeleeVertical == r.MeleeVertical, r.Name + " melee arc");
                Assert.True(oct.ProjectileHitPad == r.ProjectileHitPad && oct.SightHeight == r.SightHeight && oct.BodyHeight == r.BodyHeight, r.Name + " body");
                Assert.True(oct.LockedShotLifeMul == r.LockedShotLifeMul && oct.LockedShotGraceSec == r.LockedShotGraceSec, r.Name + " locked shot life");
            }
        }

        // ---------------------------------------------------------------- 其他规则集现在走同一条路径

        static uint seq = 1;

        /// <summary>arena-4v4（原来不开弹性命中）：把第一名红方和若干蓝方摆到空地上。</summary>
        static Simulation PlainArena(int unit, out int a, out int[] foes)
        {
            var r = MatchRuleSet.Arena();
            r.WallDensity = 0f;
            r.InitialPlayerUnits = new[] { unit };
            var s = new Simulation(r);
            a = -1; var f = new List<int>();
            for (int i = 0; i < s.Count; i++)
            {
                if (s.E[i].Faction == 0 && a < 0) a = i;
                else if (s.E[i].Faction == 0) s.E[i].M.Pos = new Vec2(5f + f.Count, 55f); // 队友挪开
                else { f.Add(i); s.E[i].M.Pos = new Vec2(50f + f.Count, 5f); }           // 敌人先放到远处
            }
            foes = f.ToArray();
            s.E[a].M.Pos = new Vec2(20f, 30f);
            return s;
        }

        static void Idle(Simulation s, int ticks)
        {
            for (int k = 0; k < ticks; k++)
            {
                for (int i = 0; i < s.Count; i++)
                    if (s.E[i].Kind == EntityKind.Player) s.SubmitInput(i, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f);
                s.Step();
            }
        }

        [Fact]
        public void MeleeInOtherRuleSetsPicksTheEnemyInFrontNotTheNearestOne()
        {
            // 身后贴着一个敌人，正面稍远处还有一个。旧的“不补偿”路径先取最近的敌人，发现在身后就判定落空；
            // 八角笼的路径在正面扇形里取最近的，所以正面那个被打中
            int a; int[] foes;
            var s = PlainArena(MatchRuleSet.UnitSword, out a, out foes);
            int front = foes[0], behind = foes[1];
            s.E[behind].M.Pos = new Vec2(19.2f, 30f);
            s.E[front].M.Pos = new Vec2(22.0f, 30f);
            Idle(s, 2);
            float hpFront = s.E[front].Shield, hpBehind = s.E[behind].Shield;
            var w = s.Rules.Weapons[MatchRuleSet.WeaponSword];
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light), seq++, 0, -1f);
            s.Step();
            for (int k = 0; k < s.Ticks(w.WindupSec) + 1; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.E[front].Shield < hpFront - 30f, "sword did not hit the enemy in front");
            Assert.True(s.E[behind].Shield >= hpBehind, "sword hit the enemy behind");
        }

        [Fact]
        public void AimedRifleShotInOtherRuleSetsLocksAndFollowsTheTarget()
        {
            // 与 ArenaTests.AimedShotStillHitsATargetThatRunsAway 相同的情形，换成原来不开弹性命中的 arena-4v4
            int a; int[] foes;
            var s = PlainArena(MatchRuleSet.UnitRifle, out a, out foes);
            int b = foes[0];
            s.E[b].M.Pos = new Vec2(32f, 30f); // 12 米外，射程 16 米
            Idle(s, 2);
            var log = new EventLog(); s.Events = log;
            var w = s.Rules.Weapons[MatchRuleSet.WeaponRifle];
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light), seq++, 0, -1f);
            s.Step();
            bool locked = false;
            for (int k = 0; k < 40; k++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f);
                s.SubmitInput(b, InputCmd.From(new Vec2(0, 1), 0f, 0), seq++, 0, -1f); // 目标横向跑开
                s.Step();
                for (int p = 0; p < s.ProjCount; p++) if (s.Proj[p].Owner == a && s.Proj[p].Lock == b) locked = true;
            }
            Assert.True(locked, "the shot did not lock onto the target");
            int hits = 0;
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.A == a && e.B == b && e.D == (int)HitVerdict.Hit) hits++;
            Assert.Equal(1, hits);
        }

        // ---------------------------------------------------------------- 几何只有一份：直接验证它

        [Fact]
        public void AimGeometryToleranceGrowsWithDistanceAndRespectsRange()
        {
            var r = MatchRuleSet.PublicArena();
            var flat = ArenaShape.Flat;
            var dir = new Vec2(1, 0);
            float off;
            // 正前方 10 米：瞄中，偏离为 0
            Assert.True(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(10, 0), 0.8f, 0.45f, out off));
            Assert.Equal(0f, off, 4);
            // 偏出 1.5 米：10 米处容许 0.45 + 0.6 + 10 × 0.06 = 1.65 米，瞄中；2 米处容许 1.17 米，没瞄中
            Assert.True(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(10, 1.5f), 0.8f, 0.45f, out off));
            Assert.InRange(off, 0.90f, 0.92f);
            Assert.False(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(2, 1.5f), 0.8f, 0.45f, out off));
            // 射程之外、身后：都不算
            Assert.False(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(17, 0), 0.8f, 0.45f, out off));
            Assert.False(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(-3, 0), 0.8f, 0.45f, out off));
            // 手动俯仰：平射打不到头顶 5 米高处的目标；俯仰交给服务器时只看水平方向，算瞄中
            Assert.False(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, false, 16f, new Vec2(10, 0), 5.8f, 0.45f, out off));
            Assert.True(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(10, 0), 5.8f, 0.45f, out off));
            // 容许范围来自规则集：把放宽量调成 0，同一个 1.5 米的偏差就不算瞄中
            r.ElasticPad = 0f; r.ElasticAngle = 0f;
            Assert.False(HitGeometry.Aim(r, flat, new Vec2(0, 0), 0.8f, dir, 1f, 0f, true, 16f, new Vec2(10, 1.5f), 0.8f, 0.45f, out off));
        }

        [Fact]
        public void MeleeGeometryUsesTheArcReachAndVerticalRangeFromTheRuleSet()
        {
            var r = MatchRuleSet.PublicArena();
            var flat = ArenaShape.Flat;
            var dir = new Vec2(1, 0);
            float d2;
            Assert.True(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(2, 0), 0f, 0.45f, out d2));
            Assert.Equal(4f, d2, 4);
            Assert.True(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(1.2f, 1.6f), 0f, 0.45f, out d2));   // 偏 53 度：在左右各 60 度以内
            Assert.False(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(0.8f, 1.9f), 0f, 0.45f, out d2));  // 偏 67 度
            Assert.False(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(3, 0), 0f, 0.45f, out d2));        // 够不着：2.4 + 0.45
            Assert.False(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(2, 0), 1.6f, 0.45f, out d2));      // 高出 1.6 米，纵向范围 1.5
            r.MeleeArcCos = 0.9f; // 扇形收窄到左右各约 26 度
            Assert.False(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(1.2f, 1.6f), 0f, 0.45f, out d2));
            r.MeleeVertical = 2f;
            Assert.True(HitGeometry.Melee(r, flat, new Vec2(0, 0), 0f, dir, 2.4f, new Vec2(2, 0), 1.6f, 0.45f, out d2));
        }

        [Fact]
        public void SegmentGeometryUsesBodySizeAndHitPadFromTheRuleSet()
        {
            var r = MatchRuleSet.PublicArena();
            var flat = ArenaShape.Flat;
            float t;
            // 弹道从 (0,0) 飞到 (2,0)，高度 0.8；目标在 (1, 0.5)：半径 0.45 加余量 0.15，擦到
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), 0.8f, new Vec2(1, 0.5f), 0f, 0.45f, out t));
            Assert.Equal(0.5f, t, 4);
            Assert.False(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), 0.8f, new Vec2(1, 0.7f), 0f, 0.45f, out t));
            // 高度：身体从脚底到身高 1.8、余量 0.15，所以 1.95 以内擦到，再高就从头顶飞过
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), 1.8f, new Vec2(1, 0), 0f, 0.45f, out t));
            Assert.False(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), r.BodyHeight + r.ProjectileHitPad + 0.05f, new Vec2(1, 0), 0f, 0.45f, out t));
            r.ProjectileHitPad = 0.3f;
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), 0.8f, new Vec2(1, 0.7f), 0f, 0.45f, out t));
        }

        [Fact]
        public void BodyHeightIsOneRuleSetNumberUsedByBothTheHitVolumeAndTheTerrain() // M-10：身高只有一个定义
        {
            var r = MatchRuleSet.PublicArena();
            Assert.Equal(1.8f, r.BodyHeight);
            Assert.Equal(0.8f, r.SightHeight);
            var flat = ArenaShape.Flat;
            float t;
            // 纵向命中范围是 [脚底, 脚底 + BodyHeight]，上下各放宽 ProjectileHitPad；脚底抬高 3 米，范围跟着抬高
            float feet = 3f, pad = r.ProjectileHitPad;
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet + 0.01f, new Vec2(1, 0), feet, 0.45f, out t));
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet + r.BodyHeight, new Vec2(1, 0), feet, 0.45f, out t));
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet + r.BodyHeight + pad - 0.01f, new Vec2(1, 0), feet, 0.45f, out t));
            Assert.False(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet + r.BodyHeight + pad + 0.01f, new Vec2(1, 0), feet, 0.45f, out t));
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet - pad + 0.01f, new Vec2(1, 0), feet, 0.45f, out t));
            Assert.False(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet - pad - 0.01f, new Vec2(1, 0), feet, 0.45f, out t));
            // 改规则集里的这一个数，命中范围跟着变
            r.BodyHeight = 2.5f;
            Assert.True(HitGeometry.Segment(r, flat, new Vec2(0, 0), new Vec2(2, 0), feet + 2.4f, new Vec2(1, 0), feet, 0.45f, out t));

            // 地形用的是同一个数：模拟建地形时照规则集设置；顶棚下的净空 = 板底 - 身高
            var rules = MatchRuleSet.SphereArena();
            rules.BodyHeight = 1.5f;
            var s = new Simulation(rules);
            Assert.Equal(1.5f, s.Terrain.BodyHeight);
            Terrain.CoverObj roofed = default(Terrain.CoverObj); bool found = false;
            foreach (var c in s.Terrain.Covers) if (c.Type == 0) { roofed = c; found = true; break; }
            Assert.True(found, "no roofed cover on the sphere");
            Vec2 under; float y;
            V3 wu = roofed.Base + roofed.Eu * 1.5f; s.Terrain.ShapeOf(0).ToChart(wu.X, wu.Y, wu.Z, out under, out y);
            Assert.Equal(s.Terrain.RoofBottom - 1.5f, s.Terrain.Headroom(0, under.X, under.Z, 0.45f, 0f), 3);
        }

        // ---------------------------------------------------------------- 数值在规则集里

        [Fact]
        public void DurationsThatUsedToBeTickCountsGiveTheSameTicksAt30Hz()
        {
            var r = MatchRuleSet.PublicArena();
            Assert.Equal(30, r.TickHz);
            foreach (var w in r.Weapons)
            {
                Assert.Equal(4, PlayerMotor.Ticks(w.BurstGraceSec, 30));    // 原来写的是“冷却 + 4”
                Assert.Equal(8, PlayerMotor.Ticks(w.SweepShowSec, 30));     // 原来写的是 Tick + 6（0.2 秒）；PVE-48 统一为 0.25 秒，向上取整是 8
                Assert.Equal(2, PlayerMotor.Ticks(w.BeamShowGraceSec, 30)); // 原来写的是 pulse + 2
                Assert.Equal(180, PlayerMotor.Ticks(w.ArcLifeSec, 30));
            }
            Assert.Equal(2, PlayerMotor.Ticks(r.LockedShotGraceSec, 30));
            Assert.Equal(4, PlayerMotor.Ticks(r.StaggerLeadMinSec, 30));
            Assert.Equal(16, PlayerMotor.Ticks(r.StaggerLeadMaxSec, 30));
            Assert.Equal(2, PlayerMotor.Ticks(r.StaggerLeadMarginSec, 30));
            Assert.Equal(6, PlayerMotor.Ticks(r.UnitRetargetSec, 30));      // 原来写的是 (Tick + i) % 6
            var d = new BotDifficulty();
            Assert.Equal(6, PlayerMotor.Ticks(d.ReactionSec, 30));
            Assert.Equal(240, PlayerMotor.Ticks(d.RoamRepickSec, 30));
            Assert.Equal(36, PlayerMotor.Ticks(r.Weapons[MatchRuleSet.WeaponHammer].ChargeMaxSec, 30));
            // 同一个换算函数
            var s = new Simulation(r);
            Assert.Equal(PlayerMotor.Ticks(0.37f, r.TickHz), s.Ticks(0.37f));
        }

        [Fact]
        public void UnitAndWeaponTablesAreFilledByName()
        {
            var u = MatchRuleSet.DefaultUnits(); var w = MatchRuleSet.DefaultWeapons();
            Assert.Equal(MatchRuleSet.UnitCount, u.Length);
            Assert.Equal(MatchRuleSet.WeaponCount, w.Length);
            foreach (var x in u) Assert.NotNull(x);
            foreach (var x in w) Assert.NotNull(x);
            Assert.Equal("player-rifle", u[MatchRuleSet.UnitRifle].Name); Assert.Equal("rifle", w[u[MatchRuleSet.UnitRifle].Weapon].Name);
            Assert.Equal("player-sword", u[MatchRuleSet.UnitSword].Name); Assert.Equal("sword", w[u[MatchRuleSet.UnitSword].Weapon].Name);
            Assert.Equal("player-laser", u[MatchRuleSet.UnitLaser].Name); Assert.Equal("laser", w[u[MatchRuleSet.UnitLaser].Weapon].Name);
            Assert.Equal("player-grenade", u[MatchRuleSet.UnitGrenade].Name); Assert.Equal("grenade", w[u[MatchRuleSet.UnitGrenade].Weapon].Name);
            Assert.Equal("player-hammer", u[MatchRuleSet.UnitHammer].Name); Assert.Equal("hammer", w[u[MatchRuleSet.UnitHammer].Weapon].Name);
            Assert.Equal("monster", u[MatchRuleSet.UnitMonster].Name); Assert.Equal("claw", w[u[MatchRuleSet.UnitMonster].Weapon].Name);
            Assert.Equal("robot-melee", u[MatchRuleSet.UnitRobotMelee].Name); Assert.Equal("claw", w[u[MatchRuleSet.UnitRobotMelee].Weapon].Name);
            Assert.Equal("robot-ranged", u[MatchRuleSet.UnitRobotRanged].Name); Assert.Equal("bolter", w[u[MatchRuleSet.UnitRobotRanged].Weapon].Name);
            foreach (int p in MatchRuleSet.PlayerUnits) Assert.True(MatchRuleSet.IsPlayerUnit(p));
            Assert.False(MatchRuleSet.IsPlayerUnit(MatchRuleSet.UnitMonster));
            Assert.False(MatchRuleSet.IsPlayerUnit(MatchRuleSet.UnitRobotMelee));
            Assert.False(MatchRuleSet.IsPlayerUnit(MatchRuleSet.UnitRobotRanged));
            // 运兵舱的兵种来自规则集，没有写死的兜底
            Assert.Equal(new[] { MatchRuleSet.UnitRobotMelee }, new PodRules().PodUnitDefs);
            Assert.Equal(new[] { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged }, MatchRuleSet.ZonePvp().Pods.PodUnitDefs);
        }

        [Fact]
        public void SweepVerticalReachComesFromTheWeapon()
        {
            // 激光横扫在垂直方向够得着 2 米：把目标抬到 1.8 米高，默认扫得到；把武器的数值调成 1 米就扫不到
            foreach (bool narrowed in new[] { false, true })
            {
                var r = MatchRuleSet.PublicArena();
                r.TerrainTemplates = new[] { "open" };
                if (narrowed) r.Weapons[MatchRuleSet.WeaponLaser].SweepVertical = 1f;
                var s = new Simulation(r);
                int a = s.JoinPlayer(0, MatchRuleSet.UnitLaser), b = s.JoinPlayer(1, MatchRuleSet.UnitRifle);
                s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
                s.E[a].M.Pos = new Vec2(20f, 24.5f); s.E[b].M.Pos = new Vec2(24f, 24.5f);
                s.E[b].M.Flight = MatchRuleSet.MaxFlight; s.E[b].M.Hover = true; s.E[b].M.Y = 1.8f; s.E[b].M.PeakY = 1.8f;
                float before = s.E[b].Shield;
                var w = r.Weapons[MatchRuleSet.WeaponLaser];
                for (int k = 0; k < s.Ticks(w.HeavyWindupSec) + 3; k++)
                {
                    s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, k == 0 ? InputCmd.Heavy : (byte)0), seq++, 0, -1f);
                    s.Step();
                    s.E[b].M.Y = 1.8f; // 目标没有输入，原地悬停
                }
                if (narrowed) Assert.Equal(before, s.E[b].Shield);
                else Assert.True(s.E[b].Shield < before, "sweep did not reach a target 1.8 m up");
            }
        }
    }
}
