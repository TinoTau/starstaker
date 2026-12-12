using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class SimTests
    {
        // 两个阵营各一名玩家、空场地的最小规则集
        static MatchRuleSet Duel(float gap = 1.5f, int players = 1)
        {
            return new MatchRuleSet
            {
                Name = "test", ArenaSize = 60f, WallDensity = 0f, PlayersRespawn = false,
                Weapons = MatchRuleSet.DefaultWeapons(), Units = MatchRuleSet.DefaultUnits(),
                Factions = new[]
                {
                    new FactionSetup { Players = players, Spawn = new Vec2(30f - gap * 0.5f, 30f) },
                    new FactionSetup { Players = players, Spawn = new Vec2(30f + gap * 0.5f, 30f) },
                },
            };
        }

        static Simulation Make(MatchRuleSet r)
        {
            var s = new Simulation(r);
            return s;
        }

        static void Place(Simulation s, int i, float x, float z) { s.E[i].M.Pos = new Vec2(x, z); }

        static WeaponDef W(DamageClass c, float dmg, DamageFlags f = DamageFlags.None)
        {
            return new WeaponDef { Name = "t", Class = c, Damage = dmg, Range = 5, CooldownSec = 1, Flags = f };
        }

        [Fact]
        public void MeleeSingleHitIsCappedAt45Percent() // GDD-01-R009.1
        {
            var s = Make(Duel());
            float max = s.Rules.Units[s.E[1].Unit].MaxShield;
            s.Damage(0, 0, 1, W(DamageClass.Melee, 99999f));
            Assert.Equal(max * 0.55f, s.E[1].Shield, 2);
            Assert.True(s.E[1].Alive);
        }

        [Fact]
        public void RangedSingleHitIsCappedAt37Point5Percent() // GDD-01-R009.2
        {
            var s = Make(Duel());
            float max = s.Rules.Units[s.E[1].Unit].MaxShield;
            s.Damage(0, 0, 1, W(DamageClass.Ranged, 99999f));
            Assert.Equal(max * 0.625f, s.E[1].Shield, 2);
        }

        [Fact]
        public void SourceWithBypassFlagIgnoresCap() // EXP-15，TDD-05 A4
        {
            var s = Make(Duel());
            s.Damage(0, 0, 1, W(DamageClass.Melee, 99999f, DamageFlags.BypassSingleHitCap));
            Assert.False(s.E[1].Alive);
        }

        [Fact]
        public void ShieldZeroMeansDeathAndEmitsKillEvent() // GDD-01-R003.2，TDD-05 A8
        {
            var s = Make(Duel());
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 3; k++) s.Damage(0, 0, 1, W(DamageClass.Melee, 99999f));
            Assert.False(s.E[1].Alive);
            Assert.Equal(1, log.CountByType[(int)MatchEventType.Kill]);
            Assert.Equal(1, s.FactionKills[0]);
            Assert.Equal(0, log.Recent[0].A);
            Assert.Equal(1, log.Recent[0].B);
        }

        [Fact]
        public void SameFactionTakesNoDamage() // TDD-05 A1
        {
            var s = Make(Duel(players: 2));
            // 实体 0、1 属于阵营 0
            Assert.Equal(s.E[0].Faction, s.E[1].Faction);
            float before = s.E[1].Shield;
            s.Damage(0, 0, 1, W(DamageClass.Melee, 50f));
            Assert.Equal(before, s.E[1].Shield);
        }

        [Fact]
        public void FourFactionsAreAllMutuallyHostile() // CRU-03
        {
            var r = MatchRuleSet.ArenaFourWay();
            for (int a = 0; a < 4; a++)
                for (int b = 0; b < 4; b++)
                    Assert.Equal(a != b, r.IsHostile(a, b));
            Assert.True(r.IsHostile(0, r.WildFaction));
        }

        [Fact]
        public void HostilityTableCanMakeFactionsAllies() // 关系表是数据
        {
            var r = Duel();
            r.Hostile = new bool[3, 3]; // 全部不敌对
            var s = Make(r);
            float before = s.E[1].Shield;
            s.Damage(0, 0, 1, W(DamageClass.Melee, 50f));
            Assert.Equal(before, s.E[1].Shield);
        }

        static uint seq = 1;
        static void In(Simulation s, int e, Vec2 move, float aim, byte buttons) { s.SubmitInput(e, InputCmd.From(move, aim, buttons), seq++, 0, -1f); }

        [Fact]
        public void DodgeGivesInvulnerabilityFor0Point3SecondsAnd6SecondCooldown() // GDD-01-R005.1、R005.2
        {
            var s = Make(Duel(gap: 20f));
            In(s, 1, new Vec2(0, 0), 0f, InputCmd.Dodge);
            s.Step();
            Assert.Equal(9, s.E[1].M.InvulnLeft);    // 0.3 秒 × 30Hz
            Assert.Equal(180, s.E[1].M.DodgeCd);     // 6 秒 × 30Hz
            float before = s.E[1].Shield;
            var log = new EventLog(); s.Events = log;
            s.Damage(0, 0, 1, W(DamageClass.Melee, 50f));
            Assert.Equal(before, s.E[1].Shield);
            Assert.Equal((int)HitVerdict.Dodged, log.Recent[0].D); // 被闪避挡下的攻击也有事件
            for (int k = 0; k < 9; k++) { In(s, 1, new Vec2(0, 0), 0f, 0); s.Step(); }
            Assert.Equal(0, s.E[1].M.InvulnLeft);
            s.Damage(0, 0, 1, W(DamageClass.Melee, 50f));
            Assert.True(s.E[1].Shield < before);
            // 冷却中再次闪避无效
            In(s, 1, new Vec2(0, 0), 0f, InputCmd.Dodge); s.Step();
            Assert.Equal(0, s.E[1].M.InvulnLeft);
            Assert.Equal(170, s.E[1].M.DodgeCd);
        }

        [Fact]
        public void ShieldRegenIsNotInterruptedByHits() // GDD-01-R004
        {
            var s = Make(Duel(gap: 20f));
            s.Damage(0, 0, 1, W(DamageClass.Melee, 100f));
            float a = s.E[1].Shield;
            s.Step();
            float b = s.E[1].Shield;
            Assert.True(b > a);
            s.Damage(0, 0, 1, W(DamageClass.Melee, 1f));
            float c = s.E[1].Shield;
            s.Step();
            Assert.Equal(b - a, s.E[1].Shield - c, 3);
        }

        [Fact]
        public void LastValidCommandWins() // GDD-06-R012.2
        {
            var r = MatchRuleSet.ZonePvpWorstCase(0);
            r.WallDensity = 0f;
            var s = Make(r);
            s.SubmitDeployPod(0, s.E[0].M.Pos, new Vec2(100, 100));
            for (int k = 0; k < 30; k++) s.Step();
            int robot = FirstDeployedRobot(s, 0);
            Assert.True(robot >= 0);
            s.SubmitRobotOrder(0, -1, RobotOrderKind.Move, new Vec2(50, 50), new Vec2(50, 50), -1);
            s.SubmitRobotOrder(0, -1, RobotOrderKind.Move, new Vec2(80, 120), new Vec2(80, 120), -1);
            s.Step();
            Assert.Equal(80f, s.E[robot].OrderPos.X);
            Assert.Equal(120f, s.E[robot].OrderPos.Z);
            Assert.Equal(80f, s.Rally[0].X);
        }

        static int FirstDeployedRobot(Simulation s, int f)
        {
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind == EntityKind.Robot && s.E[i].Faction == f && s.E[i].Deployed) return i;
            return -1;
        }

        static int DeployedRobots(Simulation s, int f)
        {
            int n = 0;
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind == EntityKind.Robot && s.E[i].Faction == f && s.E[i].Deployed) n++;
            return n;
        }

        [Fact]
        public void PodChargesStartAt2GainOnePerMinuteAndCapAt5() // GDD-06-R028
        {
            var r = MatchRuleSet.ZonePvp(0);
            var s = Make(r);
            Assert.Equal(2, s.Pods[0].Charges);
            for (int k = 0; k < 30 * 60; k++) s.Step();
            Assert.Equal(3, s.Pods[0].Charges);
            for (int k = 0; k < 30 * 60 * 5; k++) s.Step();
            Assert.Equal(5, s.Pods[0].Charges);
        }

        [Fact]
        public void PodLandsAfter3SecondsWith10Robots() // GDD-06-R027，投放延迟 3 秒
        {
            var r = MatchRuleSet.ZonePvp(0);
            r.WallDensity = 0f;
            var s = Make(r);
            var log = new EventLog(); s.Events = log;
            s.SubmitDeployPod(0, s.E[0].M.Pos, new Vec2(100, 100));
            s.Step();
            Assert.Equal(1, s.Pods[0].Charges);
            Assert.Equal(90, s.Pods[0].Remaining);
            for (int k = 0; k < 89; k++) s.Step();
            Assert.Equal(0, DeployedRobots(s, 0));
            s.Step();
            Assert.Equal(10, DeployedRobots(s, 0));
            Assert.Equal(1, log.CountByType[(int)MatchEventType.PodLanded]);
        }

        [Fact]
        public void PodsStopAfter100Units() // GDD-06-R027
        {
            var r = MatchRuleSet.ZonePvp(0);
            r.WallDensity = 0f;
            r.Pods.StartCharges = 50; r.Pods.MaxCharges = 50;
            var s = Make(r);
            var log = new EventLog(); s.Events = log;
            for (int k = 0; k < 12; k++) { s.SubmitDeployPod(0, s.E[0].M.Pos, new Vec2(100, 100)); s.Step(); }
            for (int k = 0; k < 120; k++) s.Step();
            Assert.Equal(100, DeployedRobots(s, 0));
            Assert.Equal(0, s.Pods[0].Remaining);
            Assert.Equal(10, log.CountByType[(int)MatchEventType.PodCalled]);
            Assert.Equal(2, log.CountByType[(int)MatchEventType.PodRefused]);
        }

        [Fact]
        public void PodRefusedFarFromFriendlyAndInsideNoDropZone() // GDD-06-R031
        {
            var r = MatchRuleSet.ZonePvp(0);
            r.WallDensity = 0f;
            r.Zones.Add(new ZoneVolume { Min = new Vec2(25, 95), Max = new Vec2(35, 105), Flags = ZoneFlags.NoPodDrop });
            var s = Make(r);
            var log = new EventLog(); s.Events = log;
            s.SubmitDeployPod(0, new Vec2(150, 30), new Vec2(100, 100)); // 远离己方单位
            s.SubmitDeployPod(0, new Vec2(30, 100), new Vec2(100, 100)); // 禁投区内（堡垒内部）
            s.Step();
            Assert.Equal(2, s.Pods[0].Charges);
            Assert.Equal(2, log.CountByType[(int)MatchEventType.PodRefused]);
            Assert.Equal(Simulation.RefusedNoFriendly, log.Recent[0].B);
            Assert.Equal(Simulation.RefusedZone, log.Recent[1].B);
        }

        [Fact]
        public void EnemyBehindWallIsHiddenAndLeftOutOfSnapshot() // GDD-01-R013.1
        {
            var r = Duel(gap: 10f);
            var s = Make(r);
            Place(s, 0, 25f, 30.5f); Place(s, 1, 35f, 30.5f);
            s.Step();
            Assert.True(s.Vis[0][1]);
            // 快照用的是真实客户端收到的那一种格式（Proto.WriteSnapshot）：看得见时带着敌人的位置
            var open = Wire.Snapshot(s, 0, 0).Entities[1];
            Assert.False(open.Hidden);
            Assert.Equal(35f, open.Pos.X, 1); Assert.Equal(30.5f, open.Pos.Z, 1);
            Assert.True(open.Shield01 > 0.9f);

            for (int z = 20; z < 41; z++) s.Terrain.Set(30, z, true); // 中间立一堵墙
            for (int k = 0; k < r.VisibilityEveryTicks; k++) s.Step();
            Assert.False(s.Vis[0][1]);
            Assert.False(s.Vis[1][0]);
            // 被墙挡住后：计分牌那一行还在（ARE-08），但位置、高度、朝向、护盾都不写进去（GDD-01-R013.1）
            var walled = Wire.Snapshot(s, 0, 0).Entities[1];
            Assert.True(walled.Hidden);
            Assert.Equal(0f, walled.Pos.X); Assert.Equal(0f, walled.Pos.Z); Assert.Equal(0f, walled.Y); Assert.Equal(0f, walled.Facing); Assert.Equal(0f, walled.Shield01);

            // 观战者有单独的可见性规则（A9）：照样看得见
            var watched = Wire.Snapshot(s, -1, -1).Entities[1];
            Assert.False(watched.Hidden);
            Assert.Equal(35f, watched.Pos.X, 1); Assert.Equal(30.5f, watched.Pos.Z, 1);
        }

        [Fact]
        public void BotCannotReadHiddenEnemy() // TDD-05 A6：AI 的感知只来自可见性查询
        {
            var s = Make(Duel(gap: 10f));
            Place(s, 0, 25f, 30.5f); Place(s, 1, 35f, 30.5f);
            for (int z = 20; z < 41; z++) s.Terrain.Set(30, z, true);
            for (int k = 0; k < 3; k++) s.Step();
            var view = new WorldView(s, 0);
            Entity e;
            Assert.False(view.TryGet(1, out e));
            Assert.Equal(-1, view.NearestVisibleHostile(0, s.E[0].M.Pos, 100f));
            Assert.True(view.TryGet(0, out e));
        }

        [Fact]
        public void ProjectileIsStoppedByWall()
        {
            var s = Make(Duel(gap: 10f));
            Place(s, 0, 25f, 30.5f); Place(s, 1, 35f, 30.5f);
            for (int z = 20; z < 41; z++) s.Terrain.Set(30, z, true);
            float before = s.E[1].Shield;
            for (int k = 0; k < 60; k++) { In(s, 0, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); } // 实体 0 持步枪，朝 +X 射击
            Assert.Equal(before, s.E[1].Shield);
        }

        [Fact]
        public void ProjectileHitsEnemyInTheOpen()
        {
            var s = Make(Duel(gap: 10f));
            Place(s, 0, 25f, 30.5f); Place(s, 1, 35f, 30.5f);
            float max = s.Rules.Units[s.E[1].Unit].MaxShield;
            for (int k = 0; k < 20; k++) { In(s, 0, new Vec2(0, 0), 0f, InputCmd.Light); s.Step(); }
            Assert.True(s.E[1].Shield < max);
        }

        [Fact]
        public void KillTargetEvaluatorEndsMatch() // TDD-05 A3
        {
            var r = Duel();
            r.WinEvaluator = "kills"; r.KillTarget = 1;
            var s = Make(r);
            var log = new EventLog(); s.Events = log;
            s.Damage(0, 0, 1, W(DamageClass.Fixed, 99999f));
            s.Step();
            Assert.True(s.Ended);
            Assert.Equal(0, s.Winner);
            Assert.Equal(1, log.CountByType[(int)MatchEventType.MatchEnd]);
        }

        [Fact]
        public void PlayersRespawnAfterConfiguredDelay() // TDD-05 A5 的最小形态
        {
            var r = Duel(gap: 20f);
            r.PlayersRespawn = true; r.RespawnSec = 2f;
            var s = Make(r);
            s.Damage(0, 0, 1, W(DamageClass.Fixed, 99999f));
            for (int k = 0; k < 59; k++) s.Step();
            Assert.False(s.E[1].Alive);
            s.Step();
            Assert.True(s.E[1].Alive);
            Assert.Equal(s.Rules.Units[s.E[1].Unit].MaxShield, s.E[1].Shield);
        }

        [Fact]
        public void SameSeedGivesIdenticalMatch()
        {
            ulong a = Run(7), b = Run(7), c = Run(8);
            Assert.Equal(a, b);
            Assert.NotEqual(a, c);
        }

        static ulong Run(int seed)
        {
            var r = MatchRuleSet.ZonePvpWorstCase(20);
            r.Seed = seed;
            var m = new ArenaHost(r, 0);
            m.FillWithBots(new BotDifficulty());
            for (int k = 1; k <= 900; k++) m.Tick(k * 1000.0 / r.TickHz);
            return m.Sim.StateHash();
        }

        [Fact]
        public void WorstCaseScenarioActuallyFieldsAllRobotsAndFights()
        {
            var r = MatchRuleSet.ZonePvpWorstCase(30);
            var m = new ArenaHost(r, 0);
            m.FillWithBots(new BotDifficulty());
            int peak = 0;
            for (int k = 1; k <= 30 * 60; k++)
            {
                m.Tick(k * 1000.0 / r.TickHz);
                peak = Math.Max(peak, DeployedRobots(m.Sim, 0) + DeployedRobots(m.Sim, 1));
            }
            Assert.Equal(200, peak);
            Assert.True(m.EventCounts[(int)MatchEventType.Kill] > 20, "kills=" + m.EventCounts[(int)MatchEventType.Kill]);
            // 没有单位被挤进墙里或挤出场外
            for (int i = 0; i < m.Sim.Count; i++)
            {
                if (!m.Sim.E[i].Alive || !m.Sim.E[i].Deployed) continue;
                var p = m.Sim.E[i].M.Pos;
                Assert.False(m.Sim.Terrain.SolidAt(p.X, p.Z), "entity " + i + " inside wall");
                Assert.InRange(p.X, 0f, r.ArenaSize); Assert.InRange(p.Z, 0f, r.ArenaSize);
            }
        }

        [Fact]
        public void TickDoesNotAllocate()
        {
            // 每个玩家席位一个连接，经真实的握手入场：tick 里包含给每个连接写快照
            var rules = MatchRuleSet.ZonePvpWorstCase(30);
            rules.DynamicJoin = true;
            var m = new ArenaHost(rules, 0);
            Assert.Equal(8, NetHarness.SeatEveryone(m, 0).Count);
            double dt = 1000.0 / rules.TickHz; int tick = 0;
            for (int k = 0; k < 600; k++) m.Tick(++tick * dt); // 预热：弹道池扩容、事件表增长
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 300; k++) m.Tick(++tick * dt);
            long per = (GC.GetAllocatedBytesForCurrentThread() - before) / 300;
            Assert.True(per < 256, "allocated per tick: " + per);
        }
    }
}
