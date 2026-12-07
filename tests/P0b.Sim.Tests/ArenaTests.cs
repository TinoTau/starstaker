using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>公共八角笼规则集（V0.25.4–V0.25.6）。</summary>
    public class ArenaTests
    {
        static uint seq = 1;
        static void In(Simulation s, int e, Vec2 move, float aim, byte buttons) { s.SubmitInput(e, InputCmd.From(move, aim, buttons), seq++, 0, -1f); }
        static WeaponDef Kill() { return new WeaponDef { Name = "t", Class = DamageClass.Fixed, Damage = 99999f, Range = 5, CooldownSec = 1 }; }

        static Simulation Arena(Action<MatchRuleSet> tweak = null)
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            if (tweak != null) tweak(r);
            return new Simulation(r);
        }

        [Fact]
        public void EightSeatsFourPerSideAndNoBalanceEnforced() // ARE-02
        {
            var s = Arena();
            Assert.Equal(0, s.AliveCount());
            for (int k = 0; k < 4; k++) Assert.True(s.JoinPlayer(0, 0) >= 0); // 四人全进红方，蓝方为空：允许不对称
            Assert.Equal(-1, s.JoinPlayer(0, 0));
            for (int k = 0; k < 4; k++) Assert.True(s.JoinPlayer(1, 0) >= 0);
            Assert.Equal(-1, s.JoinPlayer(-1, 0));
            Assert.Equal(8, s.AliveCount());
        }

        [Fact]
        public void LeavingClearsRecordAndRejoinStartsFresh() // ARE-10
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            s.E[b].SafeLeft = 0;
            s.Damage(a, 0, b, Kill());
            Assert.Equal(1, s.E[a].Kills);
            Assert.True(s.E[a].Golden);
            s.LeavePlayer(a);
            Assert.False(s.E[a].Deployed);
            Assert.False(s.E[a].Golden);
            int a2 = s.JoinPlayer(0, 0);
            Assert.Equal(0, s.E[a2].Kills);
        }

        [Fact]
        public void DeadPlayerWaits10SecondsThenRespawnsInOwnSafeZoneWithProtection() // ARE-04、ARE-18
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            s.E[b].SafeLeft = 0;
            s.Damage(a, 0, b, Kill());
            for (int k = 0; k < 299; k++) s.Step();
            Assert.False(s.E[b].Alive);
            s.Step();
            Assert.True(s.E[b].Alive);
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[b].Pos, s.Rules.Zones, 1));
            Assert.True(s.E[b].SafeLeft > 0);
        }

        [Fact]
        public void SafeZoneProtectionBlocksDamageAndExpiresAfter30Seconds() // ARE-18
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            float full = s.E[b].Shield;
            var w = new WeaponDef { Name = "t", Class = DamageClass.Fixed, Damage = 10f };
            s.Damage(a, 0, b, w);
            Assert.Equal(full, s.E[b].Shield);
            for (int k = 0; k < 900; k++) s.Step(); // 站着不动 30 秒
            Assert.Equal(0, s.E[b].SafeLeft);
            s.Damage(a, 0, b, w); // ARE-26：攻击可以打进安全区，对未处于无敌的玩家生效
            Assert.True(s.E[b].Shield < full);
        }

        [Fact]
        public void LeavingSafeZoneEndsProtectionAndReturningDoesNotRestoreIt() // ARE-19
        {
            var s = Arena(r => r.TerrainTemplates = new[] { "open" });
            int a = s.JoinPlayer(0, 0);
            Assert.True(s.E[a].SafeLeft > 0);
            for (int k = 0; k < 90; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); } // 向场内走 3 秒
            Assert.False(PlayerMotor.InsideOwnSafeZone(s.E[a].Pos, s.Rules.Zones, 0));
            Assert.Equal(0, s.E[a].SafeLeft);
            for (int k = 0; k < 120; k++) { In(s, a, new Vec2(-1, 0), 3.14159f, 0); s.Step(); }
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[a].Pos, s.Rules.Zones, 0));
            Assert.Equal(0, s.E[a].SafeLeft);
        }

        [Fact]
        public void CannotAttackWhileProtectedButCanAfterwards() // ARE-25
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0); // unit 0 = 步枪
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); }
            Assert.Equal(0, s.ProjCount);
            s.E[a].SafeLeft = 0; // 无敌失效后仍在安全区内
            for (int k = 0; k < 5; k++) { In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); }
            Assert.True(s.ProjCount > 0);
        }

        [Fact]
        public void EnemyCannotWalkIntoOpposingSafeZone() // ARE-26
        {
            var s = Arena(r => r.TerrainTemplates = new[] { "open" });
            int a = s.JoinPlayer(0, 0);
            for (int k = 0; k < 30 * 20; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); } // 一路向东走到蓝方安全区
            var blue = s.Rules.Zones[1];
            Assert.True(s.E[a].Pos.X < blue.Min.X);
            Assert.True(s.E[a].Pos.X > blue.Min.X - 2f);
        }

        [Fact]
        public void PlayersStayInsideOctagon() // ARE-13
        {
            var s = Arena(r => r.TerrainTemplates = new[] { "open" });
            int a = s.JoinPlayer(0, 0);
            for (int k = 0; k < 30 * 30; k++)
            {
                In(s, a, new Vec2((float)Math.Cos(k * 0.01), (float)Math.Sin(k * 0.013)), 0f, InputCmd.Dodge);
                s.Step();
                Assert.False(s.Terrain.SolidAt(s.E[a].Pos.X, s.E[a].Pos.Z));
            }
        }

        [Fact]
        public void RoundLasts180SecondsAndResetsOnlyRoundStats() // ARE-06、ARE-09
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            s.E[b].SafeLeft = 0;
            s.Damage(a, 0, b, Kill());
            var posBefore = s.E[a].Pos;
            for (int k = 0; k < 180 * 30 - 1; k++) s.Step();
            Assert.Equal(1, s.RoundIndex);
            Assert.Equal(1, s.E[a].RoundKills);
            s.Step();
            Assert.Equal(2, s.RoundIndex);
            Assert.Equal(0, s.E[a].RoundKills);
            Assert.Equal(1, s.E[a].Kills);        // 累计战绩跨回合保留
            Assert.False(s.E[a].Golden);
            Assert.Equal(posBefore.X, s.E[a].Pos.X); // 不重置位置
        }

        [Fact]
        public void RoundClockRunsWithNobodyPresent() // ARE-17
        {
            var s = Arena();
            for (int k = 0; k < 180 * 30 * 2; k++) s.Step();
            Assert.Equal(3, s.RoundIndex);
        }

        [Fact]
        public void GoldenEdgeGoesToRoundKillLeaderAndIsSharedOnTie() // ARE-07
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), a2 = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0), b2 = s.JoinPlayer(1, 0);
            for (int i = 0; i < s.Count; i++) s.E[i].SafeLeft = 0;
            Assert.False(s.E[a].Golden);
            s.Damage(a, 0, b, Kill());
            Assert.True(s.E[a].Golden);
            s.Damage(b2, 1, a2, Kill());
            Assert.True(s.E[a].Golden && s.E[b2].Golden); // 并列共享
            s.E[b].Alive = true; s.E[b].Shield = 100;
            s.Damage(b2, 1, a, Kill());
            Assert.False(s.E[a].Golden);                  // 被超越后实时转移
            Assert.True(s.E[b2].Golden);
        }

        [Fact]
        public void GoldenAtEndOfTwoConsecutiveRoundsIsRemoved() // ARE-21、ARE-29
        {
            var s = Arena();
            var log = new EventLog(); s.Events = log;
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            for (int round = 0; round < 2; round++)
            {
                s.E[b].Alive = true; s.E[b].Shield = 100; s.E[b].SafeLeft = 0;
                s.Damage(a, 0, b, Kill());
                Assert.True(s.E[a].Deployed);
                while (s.RoundIndex == round + 1) s.Step();
            }
            Assert.False(s.E[a].Deployed);
            Assert.Equal(1, log.CountByType[(int)MatchEventType.Removed]);
            Assert.True(s.JoinPlayer(0, 0) >= 0); // ARE-32：可以立刻再次进入
        }

        [Fact]
        public void GoldenInNonConsecutiveRoundsIsNotRemoved()
        {
            var s = Arena();
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            for (int round = 0; round < 3; round++)
            {
                if (round != 1)
                {
                    s.E[b].Alive = true; s.E[b].Shield = 100; s.E[b].SafeLeft = 0;
                    s.Damage(a, 0, b, Kill());
                }
                while (s.RoundIndex == round + 1) s.Step();
            }
            Assert.True(s.E[a].Deployed);
        }

        [Fact]
        public void TerrainRotatesEvery10RoundsAndSendsEveryoneHomeFullAndProtected() // MAP-04、MAP-05、MAP-11、ARE-27
        {
            var s = Arena(r => { r.RoundSec = 2f; r.RemoveOnConsecutiveGolden = false; });
            var log = new EventLog(); s.Events = log;
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            int first = s.TerrainIndex;
            // 走出安全区
            for (int k = 0; k < 60 * 9; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); }
            Assert.Equal(0, s.E[a].SafeLeft);
            Assert.Equal(0, log.CountByType[(int)MatchEventType.TerrainChanged]);
            // 第 10 回合末尾：b 死亡并在复活倒计时中，a 受伤
            s.E[b].SafeLeft = 0;
            s.Damage(a, 0, b, Kill());
            int deaths = s.E[b].Deaths;
            s.E[a].Shield = 10f;
            while (s.RoundIndex <= 10) s.Step();
            Assert.Equal(1, log.CountByType[(int)MatchEventType.TerrainChanged]);
            Assert.NotEqual(first, s.TerrainIndex);                 // 不连续重复
            Assert.True(s.E[b].Alive);                              // 取消复活倒计时
            Assert.Equal(deaths, s.E[b].Deaths);                    // 不计额外死亡
            Assert.Equal(s.Rules.Units[s.E[a].Unit].MaxShield, s.E[a].Shield);
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[a].Pos, s.Rules.Zones, 0));
            Assert.True(s.E[a].SafeLeft > 0);                       // 视同复活，重新获得无敌
            Assert.Equal(1, s.E[a].Kills);                          // 累计 K/D 保留
            Assert.Equal(0, s.E[a].RoundKills);
            Assert.Equal(0, s.ProjCount);
        }

        [Fact]
        public void TerrainTemplatesAreCentrallySymmetricAndKeepSafeZonesClear() // MAP-03
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            foreach (var tpl in r.TerrainTemplates)
            {
                var t = new Terrain(r.ArenaSize);
                t.LoadArenaTemplate(tpl, true, r.Zones);
                int n = t.N, solidInside = 0;
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        if (t.OutsideOctagon(x, z)) continue;
                        bool inZoneBand = false;
                        foreach (var zv in r.Zones)
                            if (x >= (int)zv.Min.X - 3 && x <= (int)zv.Max.X + 3 && z >= (int)zv.Min.Z - 2 && z <= (int)zv.Max.Z + 2) inZoneBand = true;
                        if (inZoneBand) { Assert.False(t.Solid(x, z), tpl + " blocks a safe zone"); continue; }
                        // 镜像点如果落在安全区留空带里则不比较
                        int mx = n - 1 - x, mz = n - 1 - z;
                        bool mirrorInBand = false;
                        foreach (var zv in r.Zones)
                            if (mx >= (int)zv.Min.X - 3 && mx <= (int)zv.Max.X + 3 && mz >= (int)zv.Min.Z - 2 && mz <= (int)zv.Max.Z + 2) mirrorInBand = true;
                        if (!mirrorInBand) Assert.Equal(t.Solid(x, z), t.Solid(mx, mz));
                        if (t.Solid(x, z)) solidInside++;
                    }
                Assert.True(solidInside > 10, tpl + " has no cover");
                // 两个入口之间连通
                var f = new DistanceField(n);
                f.Build(t, (int)r.Factions[1].Spawn.X, (int)r.Factions[1].Spawn.Z);
                Assert.NotEqual(ushort.MaxValue, f.Dist[(int)r.Factions[0].Spawn.Z * n + (int)r.Factions[0].Spawn.X]);
            }
        }

        [Fact]
        public void RifleOverheatsAfterFiveLightShotsAndHeavyDealsDouble() // GDD-02-R005.1
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            var log = new EventLog(); s.Events = log;
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            s.E[a].SafeLeft = 0; s.E[b].SafeLeft = 0;
            s.E[a].Pos = new Vec2(20f, 24.5f); s.E[b].Pos = new Vec2(28f, 24.5f);
            int fired = 0, guard = 0;
            while (fired < 5 && guard++ < 300) { int before = s.E[a].Heat; In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); if (s.E[a].Heat > before) fired++; }
            Assert.Equal(5, s.E[a].Heat);
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            log.Recent.Clear();
            s.E[b].Shield = 300f;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Heavy); s.Step();
            Assert.Equal(0, s.E[a].Heat);
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            MatchEvent hit = default(MatchEvent); bool found = false;
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.A == a) { hit = e; found = true; }
            Assert.True(found);
            // 45×2=90，未超过远程单次上限 300×37.5%=112.5
            Assert.Equal(90f, hit.V, 1);
        }

        // ---------- 弹性命中（NET-02，用户裁决 2026-12-07） ----------
        static Simulation Range(out int a, out int b)
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, 0); b = s.JoinPlayer(1, 0);
            s.E[a].SafeLeft = 0; s.E[b].SafeLeft = 0;
            s.E[a].Pos = new Vec2(14f, 24.5f); s.E[b].Pos = new Vec2(34f, 24.5f);
            s.Step(); s.Step(); // 记录位置历史
            return s;
        }

        static int HitsOn(EventLog log, int target, HitVerdict v)
        {
            int n = 0;
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.B == target && e.D == (int)v) n++;
            return n;
        }

        [Fact]
        public void AimedShotStillHitsATargetThatRunsAway() // 瞄中了就是中了，跑是跑不掉的
        {
            int a, b; var s = Range(out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); // 朝 +X 开一枪，此刻瞄中
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); } // 目标立刻横向跑开
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void WithoutElasticHitTheSameShotMisses()
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { "open" }; r.ElasticHit = false;
            var s = new Simulation(r);
            int a = s.JoinPlayer(0, 0), b = s.JoinPlayer(1, 0);
            s.E[a].SafeLeft = 0; s.E[b].SafeLeft = 0;
            s.E[a].Pos = new Vec2(14f, 24.5f); s.E[b].Pos = new Vec2(34f, 24.5f);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Light);
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); }
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void DodgeBeatsALockedShot() // 闪避优先于命中
        {
            int a, b; var s = Range(out a, out b);
            var log = new EventLog(); s.Events = log;
            float before = s.E[b].Shield;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Light);
            s.Step();
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, 1), 0f, k == 5 ? InputCmd.Dodge : (byte)0); s.Step(); } // 子弹快到时闪避
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit));
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Dodged));
            Assert.Equal(before, s.E[b].Shield);
        }

        [Fact]
        public void CoverStopsALockedShot() // 掩体是实物，躲到后面不算命中
        {
            int a, b; var s = Range(out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Light);
            s.Step();
            for (int z = 18; z < 32; z++) s.Terrain.Set(30, z, true); // 子弹飞行途中，目标前面出现一堵墙
            for (int k = 0; k < 30; k++) s.Step();
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit) + HitsOn(log, b, HitVerdict.Dodged));
            Assert.Equal(0, s.ProjCount);
        }

        [Fact]
        public void ShotAimedWideDoesNotLock()
        {
            int a, b; var s = Range(out a, out b);
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), 0.35f, InputCmd.Light); // 偏了约 20 度：20 米外偏出 7 米，远超容许范围
            for (int k = 0; k < 30; k++) s.Step();
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void SlightlyOffAimStillLocksAndFartherTargetsGetMoreLeeway() // 弹性范围随距离放宽
        {
            int a, b; var s = Range(out a, out b); // 相距 20 米
            var log = new EventLog(); s.Events = log;
            In(s, a, new Vec2(0, 0), 0.08f, InputCmd.Light); // 偏了约 4.6 度：20 米外偏出 1.6 米，仍在容许范围 2.25 米内
            for (int k = 0; k < 30; k++) s.Step();
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Hit));
            Assert.True(s.Rules.ElasticTolerance(0.45f, 25f) > s.Rules.ElasticTolerance(0.45f, 5f) + 1f);
        }

        [Fact]
        public void ElasticHitUsesWhereTheShooterSawTheTargetUpToTheCap()
        {
            // 目标一直横向移动。出手者看到的是 6 个 tick（200 毫秒）之前的位置，朝那个位置开枪
            int a, b; var s = Range(out a, out b);
            var log = new EventLog(); s.Events = log;
            var seen = new System.Collections.Generic.List<Vec2>();
            for (int k = 0; k < 20; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); seen.Add(s.E[b].Pos); }
            Vec2 old = seen[seen.Count - 7];
            float aim = (float)Math.Atan2(old.Z - s.E[a].Pos.Z, old.X - s.E[a].Pos.X);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), 9001, 0, s.Tick - 6f);
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); }
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Hit));

            // 同样的事，但画面晚了 45 个 tick（1.5 秒），远超 350 毫秒的上限：超出的部分不补偿
            log.Recent.Clear();
            for (int k = 0; k < 60; k++) { In(s, b, new Vec2(0, -1), 0f, 0); s.Step(); seen.Add(s.E[b].Pos); }
            old = seen[seen.Count - 46];
            aim = (float)Math.Atan2(old.Z - s.E[a].Pos.Z, old.X - s.E[a].Pos.X);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), 9002, 0, s.Tick - 45f);
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, -1), 0f, 0); s.Step(); }
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void PlayersDoNotShoveEachOtherInTheArena() // NET-01：不因别人挤过来而被纠正
        {
            var s = Arena(r => r.TerrainTemplates = new[] { "open" });
            int a = s.JoinPlayer(0, 0), a2 = s.JoinPlayer(0, 0);
            s.E[a].Pos = new Vec2(20f, 24.5f); s.E[a2].Pos = new Vec2(20.2f, 24.5f);
            for (int k = 0; k < 10; k++) s.Step();
            Assert.Equal(20f, s.E[a].Pos.X);
            Assert.Equal(20.2f, s.E[a2].Pos.X);
        }

        // ---------- 近战与远程的制衡（用户裁决 2026-12-07） ----------
        static Simulation Open(int unitA, int unitB, float ax, float bx, out int a, out int b)
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { "open" };
            var s = new Simulation(r);
            a = s.JoinPlayer(0, unitA); b = s.JoinPlayer(1, unitB);
            s.E[a].SafeLeft = 0; s.E[b].SafeLeft = 0;
            s.E[a].Pos = new Vec2(ax, 24.5f); s.E[b].Pos = new Vec2(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

        [Fact]
        public void SwordAndRifleHaveTheSameBaseSpeed() // 停止攻击就能以相同的基本速度脱离
        {
            var r = MatchRuleSet.PublicArena().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            Assert.Equal(r.Units[0].Speed, r.Units[1].Speed);
        }

        static float Travel(Simulation s, int e, Vec2 dir, byte buttons, int ticks, float lunge = 0f)
        {
            var p0 = s.E[e].Pos;
            for (int k = 0; k < ticks; k++) { s.SubmitInput(e, InputCmd.From(dir, (float)Math.Atan2(dir.Z, dir.X), buttons, lunge), seq++, 0, -1f); s.Step(); }
            return (float)Math.Sqrt(Vec2.DistSq(p0, s.E[e].Pos));
        }

        [Fact]
        public void RifleCanSprayWhileMovingButAtHalfSpeed() // 允许移动输出，开火期间减速
        {
            int a, b;
            var s = Open(0, 0, 36f, 12f, out a, out b);
            float free = Travel(s, a, new Vec2(-1, 0), 0, 60);
            s.E[a].Pos = new Vec2(36f, 24.5f);
            float firing = Travel(s, a, new Vec2(-1, 0), InputCmd.Light, 60);
            Assert.InRange(firing / free, 0.45f, 0.6f);
            // 停止攻击后恢复全速
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            s.E[a].Pos = new Vec2(36f, 24.5f);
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
                int before = s.E[a].Ammo;
                bool cdReady = s.E[a].AttackCd <= 1;
                In(s, a, new Vec2(0, 0), 3.14159f, InputCmd.Light); s.Step();
                bool fired = cdReady && s.E[a].AttackCd > 1;
                if (fired) { shots++; if (shots == w.MagSize) lastId = ticks; gap = 0; } else { gap++; if (gap > longestGap) longestGap = gap; }
            }
            Assert.True(lastId > 0);
            Assert.InRange(longestGap, (int)(w.ReloadSec * 30) - 2, (int)(w.ReloadSec * 30) + 2); // 打空 15 发后停了约 1.5 秒
            // 重击之后也要换弹
            for (int k = 0; k < 90; k++) { In(s, a, new Vec2(0, 0), 3.14159f, 0); s.Step(); }
            In(s, a, new Vec2(0, 0), 3.14159f, InputCmd.Heavy); s.Step();
            Assert.Equal((int)Math.Ceiling((w.HeavyCooldownSec + w.ReloadSec) * 30 - 1e-3), s.E[a].AttackCd);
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
            Assert.Equal(10f + w.LungeMax, s.E[a].Pos.X, 1);
            // 重击不突进
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            float x = s.E[a].Pos.X;
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Heavy, 99f), seq++, 0, -1f); s.Step();
            for (int k = 0; k < 6; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            Assert.Equal(x, s.E[a].Pos.X, 2);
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
            s.E[b].Pos = new Vec2(10f, 30f);
            In(s, a, new Vec2(1, 0), 0f, InputCmd.Dodge); In(s, b, new Vec2(1, 0), 0f, InputCmd.Dodge); s.Step();
            for (int k = 0; k < 8; k++) { In(s, a, new Vec2(0, 0), 0f, 0); In(s, b, new Vec2(0, 0), 0f, 0); s.Step(); }
            float sword = s.E[a].Pos.X - 10f, rifle = s.E[b].Pos.X - 10f;
            Assert.Equal(rifle * 1.6f, sword, 1);
        }

        [Fact]
        public void BotsFightInThePublicArena()
        {
            var m = new MatchInstance(MatchRuleSet.PublicArena().WithoutWindup());
            for (int k = 0; k < 8; k++)
            {
                int e = m.Sim.JoinPlayer(k % 2, k % 4 < 2 ? 0 : 1);
                m.AddController(new BotIndividual(e, new BotDifficulty(), 100 + k), k % 2);
            }
            for (int k = 0; k < 30 * 120; k++) m.Step();
            Assert.True(m.Log.CountByType[(int)MatchEventType.Kill] >= 3, "kills=" + m.Log.CountByType[(int)MatchEventType.Kill]);
        }
    }
}
