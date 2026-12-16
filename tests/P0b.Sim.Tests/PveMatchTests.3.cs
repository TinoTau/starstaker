// PveMatchTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheWorkshopSendsPodsOfTenUpToFiftyRobotsAndRefillsLosses、TheBeaconMustBeNextToTheFortressOrToOwnRobots、AnEnergyAnimalIsCapturedByStayingCloseForTenToTwentySeconds、AnEnergyAnimalRunsAwayLosesProgressFastWhenNotFollowedAndIsNobodysTarget、HurricaneBlowsUnshelteredPlayersMonstersAndRobotsToTheEdge、SandwormEatsWhateverStandsOnTheQuicksandButNotWhatFliesAboveIt、SandwormEatsTheChiefToo、CanyonFloodWashesEveryoneToTheCanyonMouthAndTheWaterRisesInSteps、SparringBotsWaitForThePartyAndDoNotLockItOut、AfterAMatchEndsTheServerStartsAnotherOneWithTheSamePlayers……
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        [Fact]
        public void TheWorkshopSendsPodsOfTenUpToFiftyRobotsAndRefillsLosses()
        {
            var r = Pve(Landform.Desert, 1);
            r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f;
            r.Pods.TotalUnits = 50; r.Pods.ProduceEverySec = 2f;   // 这条测的是车间的机制（R036、R055），按规则库的 50 台、原型的每 2 秒一台来量；默认值在 PVE-76 改成了 20 台、8 秒
            Log log;
            var s = Start(r, out log);
            int first = s.Pods[0].First, max = 0;
            Func<int> alive = () => { int n = 0; for (int i = first; i < first + 50; i++) if (s.E[i].Alive) n++; return n; };
            Run(s, 19.9);
            Assert.Equal(0, alive()); Assert.Equal(9, s.Pods[0].Waiting); Assert.Empty(log.Of(MatchEventType.PodCalled)); // 不满 10 台不发
            Run(s, 0.2);
            Assert.Single(log.Of(MatchEventType.PodCalled)); Assert.Equal(0, alive());
            Run(s, 3);                                             // 3 秒后落地
            Assert.Equal(10, alive());
            Vec2 beacon = s.Beacon[0];
            Assert.True(Math.Abs(beacon.X - s.Terrain.FortCentre.X) < 0.01f && beacon.Z < s.Terrain.FortCentre.Z - s.Terrain.FortHalf); // 默认落点在堡垒旁
            for (int i = first; i < first + 50; i++)
                if (s.E[i].Alive) { Assert.True(Vec2.DistSq(s.E[i].M.Pos, beacon) < 6f * 6f); Assert.True(Vec2.DistSq(s.E[i].M.Pos, s.E[i].OrderPos) < 1.5f * 1.5f); } // 没下集合点：在落点待命（只是互相挤开了一点）
            Run(s, 120, () => max = Math.Max(max, alive()));
            Assert.Equal(50, alive()); Assert.Equal(50, max); Assert.Equal(0, s.Pods[0].Waiting);
            var called = log.Of(MatchEventType.PodCalled);
            Assert.Equal(5, called.Count); Assert.All(called, e => Assert.Equal(10, e.B));
            // 近战与远程两种轮换
            int melee = 0; for (int i = first; i < first + 50; i++) if (s.E[i].Unit == MatchRuleSet.UnitRobotMelee) melee++;
            Assert.Equal(30, melee);
            // 打掉 3 台：车间补上，到上限时不足一舱也发（R055）
            for (int k = 0; k < 3; k++) s.Damage(-1, -1, 0, first + k, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.Equal(47, alive());
            Run(s, 30, () => max = Math.Max(max, alive()));
            Assert.Equal(50, alive()); Assert.Equal(50, max);
            called = log.Of(MatchEventType.PodCalled);
            int refill = 0; for (int k = 5; k < called.Count; k++) { Assert.True(called[k].B < 10); refill += called[k].B; }
            Assert.Equal(3, refill);
        }

        [Fact]
        public void TheBeaconMustBeNextToTheFortressOrToOwnRobots()
        {
            var r = Pve(Landform.Desert, 1);
            r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f;
            r.Pods.TotalUnits = 50; r.Pods.ProduceEverySec = 2f;   // 同上：按每 2 秒一台的节奏量信标（默认值在 PVE-76 改成了 8 秒）
            Log log;
            var s = Start(r, out log);
            var c = s.Terrain.FortCentre;
            Vec2 home = s.Beacon[0];
            var near = new Vec2(c.X + 40f, c.Z); var far = new Vec2(c.X + 150f, c.Z);
            s.SubmitDeployPod(0, far, far); s.Step();
            Assert.Equal(home.X, s.Beacon[0].X);                   // 离堡垒和机器人都远：拒绝
            var refused = log.Of(MatchEventType.PodRefused);
            Assert.Single(refused); Assert.Equal(Simulation.RefusedNoFriendly, refused[0].B);
            s.SubmitDeployPod(0, near, near); s.Step();
            Assert.Equal(near.X, s.Beacon[0].X); Assert.Single(log.Of(MatchEventType.BeaconPlaced));
            Run(s, 23);
            int first = s.Pods[0].First;
            Assert.True(s.E[first].Alive && Vec2.DistSq(s.E[first].M.Pos, near) < 6f * 6f); // 下一舱落在信标处
            // 机器人旁边也可以放：把一台机器人挪到远处，信标跟过去
            Put(s, first, far.X, far.Z); s.E[first].Order = RobotOrderKind.Repair; s.E[first].OrderPos = far;
            s.SubmitDeployPod(0, new Vec2(far.X + 5f, far.Z), new Vec2(far.X + 5f, far.Z)); s.Step();
            Assert.Equal(far.X + 5f, s.Beacon[0].X);
            // 那台机器人没了：信标不再合法，下一舱回到堡垒旁（R054）
            s.Damage(-1, -1, 0, first, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Run(s, 20);
            Assert.Equal(home.X, s.Beacon[0].X); Assert.Equal(home.Z, s.Beacon[0].Z);
        }

        // ------------------------------------------------------------------ 能源动物（PVE-12）

        [Fact]
        public void AnEnergyAnimalIsCapturedByStayingCloseForTenToTwentySeconds()
        {
            bool sawLow = false, sawHigh = false;
            for (int seed = 1; seed <= 8; seed++)
            {
                var r = Quiet(Pve(Landform.Desert, 1, seed));
                r.Pve.Animals.FirstSec = 1f;
                Log log;
                var s = Start(r, out log);
                int p = s.SlotEntity[0];
                Run(s, 1.1);
                var appeared = log.Of(MatchEventType.AnimalAppeared);
                Assert.Single(appeared);
                int a = appeared[0].A; bool high = appeared[0].B == 1;
                Assert.Equal(r.NeutralFaction, s.E[a].Faction);
                float d0 = (s.E[a].M.Pos - s.E[p].M.Pos).Len;
                Assert.InRange(d0, 30f, 90f);
                // 玩家每个 tick 都贴在它旁边 4 米处：进度一直涨
                double took = -1;
                for (int k = 1; k <= 25 * r.TickHz && took < 0; k++)
                {
                    Put(s, p, s.E[a].M.Pos.X + 4f, s.E[a].M.Pos.Z);
                    s.Step();
                    if (!s.E[a].Alive) took = k / (double)r.TickHz;
                }
                if (high) { Assert.InRange(took, 15.0, 20.05); sawHigh = true; } else { Assert.InRange(took, 10.0, 15.05); sawLow = true; }
                var cap = log.Of(MatchEventType.AnimalCaptured);
                Assert.Single(cap); Assert.Equal(p, cap[0].A); Assert.Equal(a, cap[0].B); Assert.Equal(high ? 1 : 0, cap[0].C);
                Assert.Equal(1, s.AnimalsCaptured);
            }
            Assert.True(sawLow && sawHigh);
        }

        [Fact]
        public void AnEnergyAnimalRunsAwayLosesProgressFastWhenNotFollowedAndIsNobodysTarget()
        {
            var r = Quiet(Pve(Landform.Desert, 1, 2));
            r.Pve.Animals.FirstSec = 1f; r.Pve.Animals.EveryMinSec = 1e6f; r.Pve.Animals.EveryMaxSec = 2e6f;
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            Run(s, 1.1);
            int a = log.Of(MatchEventType.AnimalAppeared)[0].A;
            Vec2 at = s.E[a].M.Pos;
            Run(s, 2);
            Assert.Equal(at.X, s.E[a].M.Pos.X);                    // 玩家离得远：它不动
            // 玩家走到 15 米处停住：它背着玩家跑开，直到 25 米以外
            Put(s, p, at.X - 15f, at.Z);
            Run(s, 5);
            float d = (s.E[a].M.Pos - s.E[p].M.Pos).Len;
            Assert.InRange(d, 24.5f, 27f);
            Assert.True(s.E[a].M.Pos.X > at.X + 5f);
            Assert.Equal(0f, s.AnimalProgress(a));
            // 紧跟 6 秒，再离开 3 秒：进度按两倍速度掉光（跟丢了掉得快）
            for (int k = 0; k < 6 * r.TickHz; k++) { Put(s, p, s.E[a].M.Pos.X + 4f, s.E[a].M.Pos.Z); s.Step(); }
            float held = s.AnimalProgress(a);
            Assert.InRange(held, 0.3f, 0.61f);
            Put(s, p, s.E[a].M.Pos.X + 200f, s.E[a].M.Pos.Z);
            Run(s, 1.5);
            Assert.InRange(s.AnimalProgress(a), held * 0.45f, held * 0.55f);
            Run(s, 1.6);
            Assert.Equal(0f, s.AnimalProgress(a));
            // 中立：机器人、怪物不打它，玩家的子弹也伤不到它
            int g = Native(s, r.Pve.NativeElite, s.E[a].M.Pos.X + 3f, s.E[a].M.Pos.Z + 60f);
            Put(s, g, s.E[a].M.Pos.X + 3f, s.E[a].M.Pos.Z);
            int rb = s.Pods[0].First; Put(s, rb, s.E[a].M.Pos.X - 3f, s.E[a].M.Pos.Z); s.E[rb].Order = RobotOrderKind.Move; s.E[rb].OrderPos = s.E[rb].M.Pos;
            s.E[rb].PlayerOrdered = true;   // 玩家派它来的：没有指令的机器人不追到离信标这么远（ARC-R469）
            s.E[g].M.StaggerLeft = 0;
            Run(s, 3);
            Assert.Equal(100f, s.E[a].Shield);
            Assert.True(s.E[rb].Target == g || !s.E[g].Alive || s.E[g].Shield < EliteFull); // 机器人打的是怪物
            s.Damage(p, 0, a, W(s, MatchRuleSet.WeaponRifle), 50f, 0, 0);
            Assert.Equal(100f, s.E[a].Shield);
            // 太久没人抓到就离开
            s.E[g].Alive = false;
            Run(s, r.Pve.Animals.LifeSec);
            Assert.False(s.E[a].Alive); Assert.Single(log.Of(MatchEventType.AnimalLeft)); Assert.Equal(0, s.AnimalsCaptured);
        }

        // ------------------------------------------------------------------ 地貌的招牌事件（PVE-13、PVE-09）：玩家、怪物、机器人一视同仁

        [Fact]
        public void HurricaneBlowsUnshelteredPlayersMonstersAndRobotsToTheEdge()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.HurricaneEverySec = 4f;
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain; var c = t.FortCentre;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            Run(s, 4.1);
            Assert.True(s.HurricaneOn);                            // 按时来
            var ev = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(ev); Assert.Equal((int)ZoneEvent.Hurricane, ev[0].A); Assert.Equal((int)ZoneStage.Start, ev[0].B); Assert.Equal(r.Pve.HurricaneRadius, ev[0].V);
            float fromCentre = (s.HurricanePos - new Vec2(384f, 384f)).Len;
            Assert.InRange(fromCentre, 384f * 1.3f - 3f, 384f * 1.3f);  // 从产区外面进来
            // 把风眼挪到堡垒东边 60 米的空地上，三种单位摆在风里；另外三个躲在墙边 3 米处（PVE-09：离墙 6 米以内算躲好）；首领也在风里
            var open = new Vec2(c.X + t.FortHalf + 60f, c.Z);
            s.HurricanePos = new Vec2(c.X + t.FortHalf + 14f, c.Z);
            Put(s, p, s.HurricanePos.X + 10f, c.Z + 3f); s.E[p].Shield = 123f;
            int m = Native(s, r.Pve.NativeElite, s.HurricanePos.X + 10f, c.Z - 3f, true);
            int rb = Robot(s, 0, s.HurricanePos.X + 12f, c.Z);
            Put(s, p2, c.X + t.FortHalf + 3f, c.Z + 8f);
            int m2 = Native(s, r.Pve.NativeElite, c.X + t.FortHalf + 3f, c.Z - 8f, true);
            int rb2 = Robot(s, 1, c.X + t.FortHalf + 3f, c.Z + 12f);
            int boss = Boss(s, s.HurricanePos.X + 8f, c.Z + 8f, true);
            Assert.True(t.NearWall(s.E[p2].M.Pos, r.Pve.ShelterDist)); Assert.False(t.NearWall(s.E[p].M.Pos, r.Pve.ShelterDist));
            float fort = FortTotal(s);
            s.Step();
            float edge = 768f - r.Pve.HurricaneEdgeInset - r.Pve.HurricaneEdgeSpread - 0.1f;
            // 怪物、机器人：被卷向东边界，路上要“在风里转 2 秒 + 被抛出去 1 秒”（PVE-127；原先是 DisplaceSec，PVE-61），这一刻还在半路；没有伤害
            float carry = r.Pve.CarrySec(ZoneEvent.Hurricane);
            Assert.Equal(2f, r.Pve.HurricaneSpinSec); Assert.Equal(r.Pve.HurricaneSpinSec + r.Pve.HurricaneThrowSec, carry);
            Assert.True(s.E[m].CarryTo.X > edge && s.E[m].M.Pos.X < edge && s.E[m].Alive && s.E[m].Shield == EliteFull);
            Assert.True(s.E[rb].CarryTo.X > edge && s.E[rb].M.Pos.X < edge && s.E[rb].Alive);
            Assert.Equal(s.E[rb].CarryTo.X, s.E[rb].OrderPos.X);

            Assert.False(s.E[p].Alive);                                                       // 玩家：被卷走，过一会儿出现在边界
            Assert.True(s.E[p2].Alive && s.E[m2].M.Pos.X < c.X + 40f && s.E[rb2].M.Pos.X < c.X + 40f); // 躲好的三个都没动
            Assert.True(s.E[boss].M.Pos.X < c.X + 60f);                                       // 首领吹不动
            Assert.True(FortTotal(s) < fort);                                                 // 风罩住堡垒：拆墙
            var moved = log.Of(MatchEventType.Displaced);
            Assert.Equal(3, moved.Count);
            Assert.All(moved, e => Assert.Equal((int)ZoneEvent.Hurricane, e.B));
            s.HurricanePos = new Vec2(-500f, -500f);               // 风走远
            float mx0 = s.E[m].M.Pos.X;
            Run(s, carry * 0.5);
            Assert.InRange(s.E[m].M.Pos.X, mx0 + 1f, edge);        // 半路上：沿直线被带着走，不是瞬移
            Run(s, carry * 0.5 + 0.1);
            Assert.True(s.E[p].Alive && s.E[p].M.Pos.X > edge);
            Assert.True(s.E[m].M.Pos.X > edge && s.E[rb].M.Pos.X > edge && s.E[m].Shield == EliteFull); // 怪物、机器人也到了
            Assert.InRange(s.E[p].Shield, 123f, 126f);            // 护盾原样（只多了重新出现后几个 tick 的自然恢复）
            Assert.Equal(0, s.E[p].Deaths); Assert.Empty(log.Of(MatchEventType.Kill));
        }

        [Fact]
        public void SandwormEatsWhateverStandsOnTheQuicksandButNotWhatFliesAboveIt()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain;
            s.Step();
            // 预兆：这一轮沙虫要经过的那一段流沙带
            var warn = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(warn); Assert.Equal((int)ZoneEvent.Sandworm, warn[0].A); Assert.Equal((int)ZoneStage.Warning, warn[0].B);
            float x = s.WormCentreX, z = t.Curve(0, x);
            Assert.True(t.Quicksand(x, z));
            int p = s.SlotEntity[0], flyer = s.SlotEntity[1];
            Put(s, p, x, z);
            Put(s, flyer, x + 2f, z, 5f); s.E[flyer].M.Flight = MatchRuleSet.MaxFlight; s.E[flyer].M.Hover = true;  // 飞在流沙上空的玩家
            int m = Native(s, r.Pve.NativeElite, x - 2f, z, true);
            int air = Native(s, r.Pve.NativeFlyer, x + 4f, z, true);                                                // 飞行怪物
            int rb = Robot(s, 0, x - 4f, z);
            int dry = Native(s, r.Pve.NativeElite, x, z + r.Land.QuickHalfWidth + 20f, true);                        // 流沙带外面
            Assert.False(t.Quicksand(s.E[dry].M.Pos.X, s.E[dry].M.Pos.Z));
            Run(s, r.Pve.WormWarnSec - 0.5);
            Assert.True(s.E[p].Alive && s.E[m].Alive && s.E[rb].Alive);    // 10 秒预兆期间没事
            Assert.Empty(log.Of(MatchEventType.Kill));
            Run(s, r.Pve.WormPassSec + 1.0);
            Assert.False(s.E[p].Alive); Assert.False(s.E[m].Alive); Assert.False(s.E[rb].Alive);   // 玩家、怪物、机器人都被吃掉
            Assert.True(s.E[flyer].Alive && s.E[air].Alive && s.E[dry].Alive);
            var kills = log.Of(MatchEventType.Kill);
            Assert.Equal(3, kills.Count); Assert.All(kills, e => Assert.Equal(-1, e.A));
            var stages = log.Of(MatchEventType.ZoneEvent);
            Assert.Equal(3, stages.Count); Assert.Equal((int)ZoneStage.Start, stages[1].B); Assert.Equal((int)ZoneStage.End, stages[2].B);
            Assert.Equal(1, s.E[p].Deaths);
        }

        [Fact]
        public void SandwormEatsTheChiefToo()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 59f;
            Log log;
            var s = Start(r, out log);
            Run(s, 1.1);
            Assert.Equal(PvePhase.Boss, s.Phase);
            float x = s.WormCentreX;
            Boss(s, x, s.Terrain.Curve(0, x), true);
            float full = r.Units[s.E[s.BossEntity].Unit].MaxShield;
            Run(s, r.Pve.WormWarnSec + r.Pve.WormPassSec);
            Assert.True(s.E[s.BossEntity].Alive);                  // 一轮只咬一口：扣总血量的四分之一（PVE-59）
            Assert.InRange(s.E[s.BossEntity].Shield, full * (1f - r.Pve.WormBossFraction) - 1f, full * (1f - r.Pve.WormBossFraction) + 1f);
            Assert.Equal(PvePhase.Boss, s.Phase);
            // 剩下的血不够一口：下一轮被咬死，对局立即结束
            s.E[s.BossEntity].Shield = full * r.Pve.WormBossFraction * 0.5f;
            for (int k = 0; k < 4 && s.E[s.BossEntity].Alive; k++)
            {
                Run(s, r.Pve.WormCycleSec - r.Pve.WormWarnSec - r.Pve.WormPassSec + 0.1);
                x = s.WormCentreX; Boss(s, x, s.Terrain.Curve(0, x), true);
                Run(s, r.Pve.WormWarnSec + r.Pve.WormPassSec);
            }
            Assert.False(s.E[s.BossEntity].Alive);
            Assert.Equal(PvePhase.Won, s.Phase);
        }

        [Fact]
        public void CanyonFloodWashesEveryoneToTheCanyonMouthAndTheWaterRisesInSteps()
        {
            var r = Quiet(Pve(Landform.Canyon, 1));
            r.Pve.FloodAtSec = 2f; r.Pve.FloodHoldUntilSec = 20f; r.Pve.FloodFallUntilSec = 30f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain; var c = t.FortCentre;
            int p = s.SlotEntity[0];
            Put(s, p, c.X + 40f, c.Z); s.E[p].Shield = 200f;
            int m = Native(s, r.Pve.NativeElite, c.X + 44f, c.Z, true);
            int fl = Native(s, r.Pve.NativeFlyer, c.X + 48f, c.Z, true);
            int rb = Robot(s, 0, c.X + 52f, c.Z);
            float water0 = t.WaterLevel; int version0 = t.Version;
            var levels = new List<float>();
            Run(s, 2.1 + r.Pve.DisplaceSec, () => { if (levels.Count == 0 || levels[levels.Count - 1] != t.WaterLevel) levels.Add(t.WaterLevel); }); // 冲到出口要 DisplaceSec
            float mouth = 768f - r.Pve.FloodMouthInset - r.Pve.FloodMouthSpread - r.Pve.LandingSpread - 0.1f;
            foreach (int i in new[] { m, fl, rb })
            {
                Assert.True(s.E[i].M.Pos.X > mouth, "entity " + i + " is at x " + s.E[i].M.Pos.X);
                float off = Math.Abs(s.E[i].M.Pos.Z - t.Curve(t.NearestCurve(s.E[i].M.Pos.X, s.E[i].M.Pos.Z), s.E[i].M.Pos.X));
                Assert.True(off < r.Pve.FloodBankOffset + r.Pve.FloodBankSpread + r.Pve.LandingSpread + 1f);   // 在峡谷出口，中线旁边
                Assert.True(s.E[i].Alive);
            }
            Assert.Equal(4, log.Of(MatchEventType.Displaced).Count);
            Run(s, 0.2);
            Assert.True(s.E[p].Alive && s.E[p].M.Pos.X > mouth); Assert.Equal(0, s.E[p].Deaths);
            Assert.True(s.Flooded);
            // 水位：10 秒涨 1.2 米，每 0.25 米一级；停到第 20 秒，第 30 秒退回原样。水位变化的次数是有限的几次，不是每个 tick 一次
            Run(s, 10, () => { if (levels[levels.Count - 1] != t.WaterLevel) levels.Add(t.WaterLevel); });
            Assert.Equal(water0 + 1.25f, t.WaterLevel, 3);
            for (int k = 1; k < levels.Count; k++) Assert.Equal(r.Pve.WaterStep, levels[k] - levels[k - 1], 3);
            Assert.Equal(6, levels.Count);
            Run(s, 20);
            Assert.Equal(water0, t.WaterLevel);
            Assert.InRange(t.Version - version0, 10, 10);          // 5 级上去，5 级下来
        }

        [Fact]
        public void SparringBotsWaitForThePartyAndDoNotLockItOut()
        {
            // 服务器带 3 个陪练机器人、小队 1 人：机器人不抢先开战；真人进场后开战，机器人随后补进来
            var r = Pve(Landform.Plain, 1);
            var host = new ArenaHost(r, 3);
            double now = 0;
            Action<double> run = seconds => { for (int k = 0; k < (int)(seconds * r.TickHz); k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(5);
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            int bots = 0; foreach (int e in host.Sim.SlotEntity) if (host.Sim.E[e].Deployed) bots++;
            Assert.Equal(0, bots);
            var pipe = new Pipe { Now = now }; var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), now);
            run(2);
            Assert.True(pipe.Core.Welcomed && pipe.Core.Entity >= 0 && pipe.Core.Rejected == 0);
            Assert.Equal(PvePhase.Swarm, host.Sim.Phase);
            int deployed = 0; foreach (int e in host.Sim.SlotEntity) if (host.Sim.E[e].Deployed) deployed++;
            Assert.Equal(4, deployed);                             // 真人 1 + 机器人 3
        }

        [Fact]
        public void AfterAMatchEndsTheServerStartsAnotherOneWithTheSamePlayers()
        {
            var p = Pve(Landform.Plain, 1).Params;
            p.Tuning = new[] { "Pve.MatchSec=6", "Pve.BossLastSec=3", "Pve.RematchAfterSec=2" };
            var r = MatchRuleSet.Create("pve-zone", p);
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe(); var buf = new byte[64];
            double now = 0;
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), now);
            Action<double> run = seconds => { for (int k = 0; k < (int)(seconds * r.TickHz); k++) { now += 1000.0 / r.TickHz; pipe.Now = now; host.Tick(now); } };
            run(6.5);
            Assert.True(host.Sim.Ended); Assert.Equal(PvePhase.TimeUp, host.Sim.Phase); Assert.Equal(0, host.Rematches);
            var first = host.Sim;
            host.Sim.Damage(-1, -1, 0, host.Sim.FortBuildingEntity(0), r.Weapons[MatchRuleSet.WeaponEnvironment], WallFull * 2f, 0, 0, -1); // 上一局留下一个被毁的象限
            run(1.0);
            Assert.Same(first, host.Sim);                          // 还没到时间：不重开
            run(1.5);
            Assert.Equal(1, host.Rematches); Assert.NotSame(first, host.Sim);
            Assert.False(host.Sim.Ended); Assert.Equal(PvePhase.Swarm, host.Sim.Phase);   // 小队（1 人）已经在场：新的一局立刻开战
            Assert.Equal(r.Seed + 1, host.Rules.Seed);             // 换了随机种子，其余数值（连同覆盖）不变
            Assert.Equal(6f, host.Rules.Pve.MatchSec);
            Assert.Equal(0, host.Sim.FortBuildingsLost);                 // 堡垒完好如初
            var c = pipe.Core;
            Assert.True(c.Welcomed && c.Entity >= 0 && c.Rejected == 0);
            Assert.Null(MatchRuleSet.FirstDifference(host.Rules, c.Rules));
            Assert.True(c.Terrain.FortBuildingAlive(0));
            run(1.0);
            Assert.True(c.Alive); Assert.Equal(PvePhase.Swarm, c.Pve.Phase);
            Assert.InRange(host.Sim.MatchTick, 1, 3 * r.TickHz);
            run(8.0);                                              // 第二局也打完、又重开：可以一直打下去
            Assert.Equal(2, host.Rematches);
        }

        [Fact]
        public void TuningOverridesReachTheClientAndBadOnesAreRefusedWithAReason()
        {
            var p = Pve(Landform.Canyon, 2).Params;
            p.Tuning = new[] { "Pve.MatchSec=240", "Pve.HeavyEntryDist=70", "Units.native-chief.Speed=6", "Pve.Lands.Canyon.FlyerShare=0.5", "Pve.Civ.3.Squads=false", "MaxWalkSlope=1.2", "Weapons.rifle.Severs=false" };
            var r = MatchRuleSet.Create("pve-zone", p);
            Assert.Equal(240f, r.Pve.MatchSec); Assert.Equal(70f, r.Pve.HeavyEntryDist); Assert.Equal(6f, r.Units[r.Pve.NativeBoss].Speed);
            Assert.Equal(0.5f, r.Pve.Lands[(int)Landform.Canyon].FlyerShare); Assert.False(r.Pve.Civ[3].Squads); Assert.Equal(1.2f, r.MaxWalkSlope);
            Assert.False(r.Weapons[MatchRuleSet.WeaponRifle].Severs);
            // 握手：客户端按同样的名字、参数与覆盖造出完全相同的规则集；宿主接受这份规则集
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe(); var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "t"), 0);
            Assert.True(pipe.Core.Welcomed);
            Assert.Null(MatchRuleSet.FirstDifference(r, pipe.Core.Rules));
            Assert.Equal(240f, pipe.Core.Rules.Pve.MatchSec);
            // 写错的覆盖：报错并说出哪里不对，不悄悄忽略
            foreach (string bad in new[] { "Pve.NoSuchField=1", "Pve.MatchSec", "Pve.MatchSec=fast", "Units.no-such-unit.Speed=1", "Pve.Fort=3", "Units.native-chief=1" })
            {
                p.Tuning = new[] { bad };
                var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pve-zone", p));
                Assert.Contains(bad, ex.Message);
            }
            // 首领在指定的距离登场
            var q = Quiet(Pve(Landform.Plain, 1)); q.Pve.MatchSec = 20f; q.Pve.BossLastSec = 15f; q.Pve.HeavyEntryDist = 70f;
            Log log; var s = Start(q, out log);
            Run(s, 6);
            Assert.True(s.E[s.BossEntity].Alive);
            Assert.InRange((s.E[s.BossEntity].M.Pos - s.Terrain.FortCentre).Len, 60f, 80f);
        }
    }
}
