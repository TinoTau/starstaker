using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>公共八角笼规则集（V0.25.4–V0.25.6）。</summary>
    public partial class ArenaTests
    {
        static uint seq = 1;
        static void In(Simulation s, int e, Vec2 move, float aim, byte buttons) { s.SubmitInput(e, InputCmd.From(move, aim, buttons), seq++, 0, -1f); }
        static WeaponDef Kill() { return new WeaponDef { Name = "t", Class = DamageClass.Fixed, Damage = 99999f, Range = 5, CooldownSec = 1 }; }

        static Simulation Arena(Action<MatchRuleSet> tweak = null)
        {
            var r = Cage.Rules().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            if (tweak != null) tweak(r);
            return new Simulation(r);
        }

        [Fact]
        public void EightSeatsFourPerSideAndNoBalanceEnforced() // ARE-02
        {
            var s = Arena();
            Assert.Equal(StationLayout.TrialDummies, s.AliveCount());   // 站里还没有人：活着的只有试验区的那 6 个对手
            for (int k = 0; k < 4; k++) Assert.True(Cage.Join(s, Cage.Red, 0) >= 0); // 四人全进红方，蓝方为空：允许不对称
            int fifth = s.JoinPlayer(StationLayout.Visitors, 0);
            Assert.False(s.EnterCage(fifth, Cage.Red));                               // 红方满了：进不去，还是访客
            Assert.Equal(StationLayout.Visitors, s.E[fifth].Faction);
            for (int k = 0; k < 4; k++) Assert.True(Cage.Join(s, Cage.Blue, 0) >= 0);
            Assert.Equal(4, s.CageCount(Cage.Red)); Assert.Equal(4, s.CageCount(Cage.Blue));   // 笼子里一共 8 人；站里别的人是访客
        }

        [Fact]
        public void LeavingClearsRecordAndRejoinStartsFresh() // ARE-10
        {
            var s = Arena();
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            s.E[b].M.SafeLeft = 0;
            s.Damage(a, s.E[a].Faction, b, Kill());
            Assert.Equal(1, s.E[a].Kills);
            Assert.True(s.E[a].Golden);
            s.LeavePlayer(a);
            Assert.False(s.E[a].Deployed);
            Assert.False(s.E[a].Golden);
            int a2 = Cage.Join(s, Cage.Red, 0);
            Assert.Equal(0, s.E[a2].Kills);
        }

        [Fact]
        public void DeadPlayerWaits10SecondsThenRespawnsInOwnSafeZoneWithProtection() // ARE-04、ARE-18
        {
            var s = Arena();
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            s.E[b].M.SafeLeft = 0;
            s.Damage(a, s.E[a].Faction, b, Kill());
            for (int k = 0; k < 299; k++) s.Step();
            Assert.False(s.E[b].Alive);
            s.Step();
            Assert.True(s.E[b].Alive);
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[b].M.Room, s.E[b].M.Pos, s.Rules.Zones, Cage.Blue, s.Terrain));
            Assert.True(s.E[b].M.SafeLeft > 0);
        }

        [Fact]
        public void SafeZoneProtectionBlocksDamageAndExpiresAfter30Seconds() // ARE-18
        {
            var s = Arena();
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            float full = s.E[b].Shield;
            var w = new WeaponDef { Name = "t", Class = DamageClass.Fixed, Damage = 10f };
            s.Damage(a, s.E[a].Faction, b, w);
            Assert.Equal(full, s.E[b].Shield);
            for (int k = 0; k < 900; k++) s.Step(); // 站着不动 30 秒
            Assert.Equal(0, s.E[b].M.SafeLeft);
            s.Damage(a, s.E[a].Faction, b, w); // ARE-26：攻击可以打进安全区，对未处于无敌的玩家生效
            Assert.True(s.E[b].Shield < full);
        }

        [Fact]
        public void LeavingSafeZoneEndsProtectionAndReturningDoesNotRestoreIt() // ARE-19
        {
            var s = Arena(r => r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") });
            int a = Cage.Join(s, Cage.Red, 0);
            Assert.True(s.E[a].M.SafeLeft > 0);
            for (int k = 0; k < 90; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); } // 向场内走 3 秒
            Assert.False(PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, s.Rules.Zones, Cage.Red, s.Terrain));
            Assert.Equal(0, s.E[a].M.SafeLeft);
            // 往回走，一进安全区就停（再往西是红门，走出去就出笼子了）
            for (int k = 0; k < 120 && !PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, s.Rules.Zones, Cage.Red, s.Terrain); k++) { In(s, a, new Vec2(-1, 0), 3.14159f, 0); s.Step(); }
            for (int k = 0; k < 10; k++) { In(s, a, new Vec2(0, 0), 3.14159f, 0); s.Step(); }
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, s.Rules.Zones, Cage.Red, s.Terrain));
            Assert.Equal(StationLayout.Red, s.E[a].Faction);
            Assert.Equal(0, s.E[a].M.SafeLeft);
        }

        [Fact]
        public void CannotAttackWhileProtectedButCanAfterwards() // ARE-25
        {
            var s = Arena(r => r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") });   // 出生点正前方不要有掩体：子弹飞得出去才数得到
            int a = Cage.Join(s, Cage.Red, 0); // unit 0 = 步枪
            for (int k = 0; k < 30; k++) { In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); }
            Assert.Equal(0, s.ProjCount);
            s.E[a].M.SafeLeft = 0; // 无敌失效后仍在安全区内
            for (int k = 0; k < 5; k++) { In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); }
            Assert.True(s.ProjCount > 0);
        }

        [Fact]
        public void EnemyCannotWalkIntoOpposingSafeZone() // ARE-26
        {
            var s = Arena(r => r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") });
            int a = Cage.Join(s, Cage.Red, 0);
            for (int k = 0; k < 30 * 20; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); } // 一路向东走到蓝方安全区
            var blue = s.Rules.Zones[1];
            Assert.True(s.E[a].M.Pos.X < blue.Min.X);
            Assert.True(s.E[a].M.Pos.X > blue.Min.X - 2f);
        }

        [Fact]
        public void PlayersStayInsideOctagon() // ARE-13
        {
            var s = Arena(r => r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") });
            int a = Cage.Join(s, Cage.Red, 0);
            for (int k = 0; k < 30 * 30; k++)
            {
                In(s, a, new Vec2((float)Math.Cos(k * 0.01), (float)Math.Sin(k * 0.013)), 0f, InputCmd.Dodge);
                s.Step();
                Assert.False(s.Terrain.SolidAt(s.E[a].M.Pos.X, s.E[a].M.Pos.Z));
            }
        }

        [Fact]
        public void RoundLasts180SecondsAndResetsOnlyRoundStats() // ARE-06、ARE-09
        {
            var s = Arena();
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            s.E[b].M.SafeLeft = 0;
            s.Damage(a, s.E[a].Faction, b, Kill());
            var posBefore = s.E[a].M.Pos;
            for (int k = 0; k < 180 * 30 - 1; k++) s.Step();
            Assert.Equal(1, s.RoundIndex);
            Assert.Equal(1, s.E[a].RoundKills);
            s.Step();
            Assert.Equal(2, s.RoundIndex);
            Assert.Equal(0, s.E[a].RoundKills);
            Assert.Equal(1, s.E[a].Kills);        // 累计战绩跨回合保留
            Assert.False(s.E[a].Golden);
            Assert.Equal(posBefore.X, s.E[a].M.Pos.X); // 不重置位置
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
            int a = Cage.Join(s, Cage.Red, 0), a2 = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0), b2 = Cage.Join(s, Cage.Blue, 0);
            for (int i = 0; i < s.Count; i++) s.E[i].M.SafeLeft = 0;
            Assert.False(s.E[a].Golden);
            s.Damage(a, s.E[a].Faction, b, Kill());
            Assert.True(s.E[a].Golden);
            s.Damage(b2, s.E[b2].Faction, a2, Kill());
            Assert.True(s.E[a].Golden && s.E[b2].Golden); // 并列共享
            s.E[b].Alive = true; s.E[b].Shield = 100;
            s.Damage(b2, s.E[b2].Faction, a, Kill());
            Assert.False(s.E[a].Golden);                  // 被超越后实时转移
            Assert.True(s.E[b2].Golden);
        }

        [Fact]
        public void GoldenAtEndOfTwoConsecutiveRoundsIsRemoved() // ARE-21、ARE-29
        {
            var s = Arena();
            var log = new EventLog(); s.Events = log;
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            for (int round = 0; round < 2; round++)
            {
                s.E[b].Alive = true; s.E[b].Shield = 100; s.E[b].M.SafeLeft = 0;
                s.Damage(a, s.E[a].Faction, b, Kill());
                Assert.True(s.E[a].Deployed);
                while (s.RoundIndex == round + 1) s.Step();
            }
            Assert.True(s.E[a].Deployed);                                       // 移出的是笼子，人还在站里（ARE-22）
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction);
            Assert.True(s.CageHonored(a));                                      // 带着金边、变大
            Assert.Equal(1, log.CountByType[(int)MatchEventType.Removed]);
            Assert.True(s.EnterCage(a, Cage.Red)); // ARE-32：可以立刻再次进入
            Assert.False(s.E[a].Golden);            // ARE-23：再进笼子，金边就没了
        }

        [Fact]
        public void GoldenInNonConsecutiveRoundsIsNotRemoved()
        {
            var s = Arena();
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            for (int round = 0; round < 3; round++)
            {
                if (round != 1)
                {
                    s.E[b].Alive = true; s.E[b].Shield = 100; s.E[b].M.SafeLeft = 0;
                    s.Damage(a, s.E[a].Faction, b, Kill());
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
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            int first = s.TerrainIndex;
            // 走出安全区
            for (int k = 0; k < 60 * 9; k++) { In(s, a, new Vec2(1, 0), 0f, 0); s.Step(); }
            Assert.Equal(0, s.E[a].M.SafeLeft);
            Assert.Equal(0, log.CountByType[(int)MatchEventType.TerrainChanged]);
            // 第 10 回合末尾：b 死亡并在复活倒计时中，a 受伤
            s.E[b].M.SafeLeft = 0;
            s.Damage(a, s.E[a].Faction, b, Kill());
            int deaths = s.E[b].Deaths;
            s.E[a].Shield = 10f;
            while (s.RoundIndex <= 10) s.Step();
            Assert.Equal(1, log.CountByType[(int)MatchEventType.TerrainChanged]);
            Assert.NotEqual(first, s.TerrainIndex);                 // 不连续重复
            Assert.True(s.E[b].Alive);                              // 取消复活倒计时
            Assert.Equal(deaths, s.E[b].Deaths);                    // 不计额外死亡
            Assert.Equal(s.Rules.Units[s.E[a].Unit].MaxShield, s.E[a].Shield);
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, s.Rules.Zones, Cage.Red, s.Terrain));
            Assert.True(s.E[a].M.SafeLeft > 0);                       // 视同复活，重新获得无敌
            Assert.Equal(1, s.E[a].Kills);                          // 累计 K/D 保留
            Assert.Equal(0, s.E[a].RoundKills);
            Assert.Equal(0, s.ProjCount);
        }

        [Fact]
        public void TerrainTemplatesAreCentrallySymmetricAndKeepSafeZonesClear() // MAP-03
        {
            // 笼子里的掩体模板（空间站的地形模板名字里带着它）：在笼子自己的 48×48 格子里看；安全区的位置也换成笼子自己的坐标
            var r = Cage.Rules();
            var m = StationLayout.CageMin; int n = (int)StationLayout.CageSize;
            var zones = new List<ZoneVolume>();
            foreach (var zv in r.Zones) { var l = zv; l.Min = new Vec2(zv.Min.X - m.X, zv.Min.Z - m.Z); l.Max = new Vec2(zv.Max.X - m.X, zv.Max.Z - m.Z); zones.Add(l); }
            Assert.True(r.TerrainTemplates.Length >= 3);
            foreach (var tpl in r.TerrainTemplates)
            {
                var cells = new byte[n * n];
                Terrain.ArenaTemplateInto(cells, n, StationLayout.CageTemplate(tpl), zones);
                Func<int, int, bool> solid = (x, z) => cells[z * n + x] != 0;
                int solidInside = 0;
                for (int z = 0; z < n; z++)
                    for (int x = 0; x < n; x++)
                    {
                        int lx, lz;
                        if (!StationLayout.CageCell((int)m.X + x, (int)m.Z + z, out lx, out lz)) continue;   // 八角形外面
                        bool inZoneBand = false;
                        foreach (var zv in zones)
                            if (x >= (int)zv.Min.X - 3 && x <= (int)zv.Max.X + 3 && z >= (int)zv.Min.Z - 2 && z <= (int)zv.Max.Z + 2) inZoneBand = true;
                        if (inZoneBand) { Assert.False(solid(x, z), tpl + " blocks a safe zone"); continue; }
                        // 镜像点如果落在安全区留空带里则不比较
                        int mx = n - 1 - x, mz = n - 1 - z;
                        bool mirrorInBand = false;
                        foreach (var zv in zones)
                            if (mx >= (int)zv.Min.X - 3 && mx <= (int)zv.Max.X + 3 && mz >= (int)zv.Min.Z - 2 && mz <= (int)zv.Max.Z + 2) mirrorInBand = true;
                        if (!mirrorInBand) Assert.Equal(solid(x, z), solid(mx, mz));
                        if (solid(x, z)) solidInside++;
                    }
                Assert.True(solidInside > 10, tpl + " has no cover");
                // 两个入口之间连通：在站里真的铺上这张模板，从蓝方出生点走得到红方出生点
                var rr = Cage.Rules(StationLayout.CageTemplate(tpl));
                var t = new Simulation(rr).Terrain;
                var f = new DistanceField(t.N);
                f.Build(t, (int)rr.Factions[Cage.Blue].Spawn.X, (int)rr.Factions[Cage.Blue].Spawn.Z);
                Assert.NotEqual(ushort.MaxValue, f.Dist[(int)rr.Factions[Cage.Red].Spawn.Z * t.N + (int)rr.Factions[Cage.Red].Spawn.X]);
            }
        }

        [Fact]
        public void RifleOverheatsAfterFiveLightShotsAndHeavyDealsOneAndAHalfTimes() // GDD-02-R005.1
        {
            var r = Cage.Rules().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            var log = new EventLog(); s.Events = log;
            int a = Cage.Join(s, Cage.Red, 0), b = Cage.Join(s, Cage.Blue, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(20f, 24.5f); s.E[b].M.Pos = Cage.At(28f, 24.5f);
            int fired = 0, guard = 0;
            while (fired < 5 && guard++ < 300) { int before = s.E[a].M.Heat; In(s, a, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); if (s.E[a].M.Heat > before) fired++; }
            Assert.Equal(5, s.E[a].M.Heat);
            for (int k = 0; k < 20; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            log.Recent.Clear();
            s.E[b].Shield = 300f;
            In(s, a, new Vec2(0, 0), 0f, InputCmd.Heavy); s.Step();
            Assert.Equal(0, s.E[a].M.Heat);
            for (int k = 0; k < 15; k++) { In(s, a, new Vec2(0, 0), 0f, 0); s.Step(); }
            MatchEvent hit = default(MatchEvent); bool found = false;
            foreach (var e in log.Recent) if (e.Type == MatchEventType.Hit && e.A == a) { hit = e; found = true; }
            Assert.True(found);
            // 过热重击 1.5 倍（EQP-47：用户 2026-12-10 从 2 倍降到 1.5 倍）：45×1.5=67.5
            Assert.Equal(67.5f, hit.V, 1);
        }

        // ---------- 弹性命中（NET-02，用户裁决 2026-12-07） ----------
        static Simulation Range(out int a, out int b)
        {
            var r = Cage.Rules().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, 0); b = Cage.Join(s, Cage.Blue, 0);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(14f, 24.5f); s.E[b].M.Pos = Cage.At(34f, 24.5f);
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
            for (int z = 18; z < 32; z++) Cage.Set(s, 30, z, true); // 子弹飞行途中，目标前面出现一堵墙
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
            for (int k = 0; k < 20; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); seen.Add(s.E[b].M.Pos); }
            Vec2 old = seen[seen.Count - 7];
            float aim = (float)Math.Atan2(old.Z - s.E[a].M.Pos.Z, old.X - s.E[a].M.Pos.X);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), 9001, 0, s.Tick - 6f);
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, 1), 0f, 0); s.Step(); }
            Assert.Equal(1, HitsOn(log, b, HitVerdict.Hit));

            // 同样的事，但画面晚了 45 个 tick（1.5 秒），远超 350 毫秒的上限：超出的部分不补偿
            log.Recent.Clear();
            for (int k = 0; k < 60; k++) { In(s, b, new Vec2(0, -1), 0f, 0); s.Step(); seen.Add(s.E[b].M.Pos); }
            old = seen[seen.Count - 46];
            aim = (float)Math.Atan2(old.Z - s.E[a].M.Pos.Z, old.X - s.E[a].M.Pos.X);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), 9002, 0, s.Tick - 45f);
            for (int k = 0; k < 30; k++) { In(s, b, new Vec2(0, -1), 0f, 0); s.Step(); }
            Assert.Equal(0, HitsOn(log, b, HitVerdict.Hit));
        }

        [Fact]
        public void PlayersDoNotShoveEachOtherInTheArena() // NET-01：不因别人挤过来而被纠正
        {
            var s = Arena(r => r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") });
            int a = Cage.Join(s, Cage.Red, 0), a2 = Cage.Join(s, Cage.Red, 0);
            s.E[a].M.Pos = Cage.At(20f, 24.5f); s.E[a2].M.Pos = Cage.At(20.2f, 24.5f);
            for (int k = 0; k < 10; k++) s.Step();
            Assert.Equal(Cage.X(20f), s.E[a].M.Pos.X);
            Assert.Equal(Cage.X(20.2f), s.E[a2].M.Pos.X);
        }

        // ---------- 近战与远程的制衡（用户裁决 2026-12-07） ----------
        static Simulation Open(int unitA, int unitB, float ax, float bx, out int a, out int b)
        {
            var r = Cage.Rules().WithoutWindup();
            r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的
            r.TerrainTemplates = new[] { StationLayout.TemplateOf("open") };
            var s = new Simulation(r);
            a = Cage.Join(s, Cage.Red, unitA); b = Cage.Join(s, Cage.Blue, unitB);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].M.Pos = Cage.At(ax, 24.5f); s.E[b].M.Pos = Cage.At(bx, 24.5f);
            s.Step(); s.Step();
            return s;
        }

    }
}
