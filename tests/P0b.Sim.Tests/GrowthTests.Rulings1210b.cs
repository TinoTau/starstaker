// 2026-12-10 17:59 的几条裁定：追踪等级与爆头二选一（ROG-08）、永久标靶的派生弹道没有上限（ROG-09）、
// 机器人的自动指挥——没有指令时均匀铺开、发现敌人就近聚拢、打完再铺开（PVE-122），以及指令执行不下去时向信标处集合（PVE-123）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public sealed partial class GrowthTests
    {
        [Fact]
        public void AHeadshotNeedsTrackingLevelZero()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Speed, out log, out p, out r);          // 追踪 0 级
            int t = Native(s, p, Elite, 6f); s.E[t].Shield = 1e7f;
            float h = r.Units[Elite].Height > 0f ? r.Units[Elite].Height : r.BodyHeight;
            float head = (float)Math.Atan2(h * 0.9f - r.SightHeight, 6f - r.Units[Elite].Radius);   // 瞄的是子弹碰到它身体表面时的高度（精英现在 3.6 米高，ARC-R481：仰角大了，到身体中心的距离不能再当成一样）
            Action shoot = () =>
            {
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Light).WithVertical(0f, head, false), seq++, 0, -1f); s.Step();
                for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0).WithVertical(0f, head, false), seq++, 0, -1f); s.Step(); }
            };
            shoot();
            Assert.Equal(1, s.E[p].Headshots);
            // 升了追踪（哪怕 1 级）：同样的一枪不再是爆头
            s.RogMain[s.SlotOf[p]][Rog.Track] = 1;
            shoot();
            Assert.Equal(1, s.E[p].Headshots);
            s.RogMain[s.SlotOf[p]][Rog.Track] = 0;
            shoot();
            Assert.Equal(2, s.E[p].Headshots);
        }

        [Fact]
        public void EveryMarkedTargetGetsItsOwnTrackingShotWithNoCap()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Track, out log, out p, out r);
            const int N = 11;                                                // 原来的占位上限是 8
            var marked = new int[N];
            for (int k = 0; k < N; k++)
            {
                double a = -1.4 + 0.25 * k;
                marked[k] = Native(s, p, Elite, (float)(6.0 * Math.Cos(a)), (float)(6.0 * Math.Sin(a))); s.E[marked[k]].Shield = 1e7f;
            }
            for (int k = 0; k < N; k++)
            {
                // 直接上标记（标记怎么来的由另一个测试管）：这里只看出手时派生多少发
                Assert.True(s.Afflict(marked[k], StatusKind.Mark, s.E[p].Faction, p, false, 0f, 0, -1f));
            }
            s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.0f, InputCmd.Light), seq++, 0, -1f); s.Step();   // 朝没人的方向开一枪
            int tracers = 0;
            for (int k = 0; k < 10 && tracers == 0; k++)                     // 出膛的那一个 tick 数一次
            {
                for (int j = 0; j < s.ProjCount; j++) if (s.Proj[j].Owner == p && s.Proj[j].Weapon == MatchRuleSet.WeaponMarkShot) tracers++;
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.0f, 0), seq++, 0, -1f); s.Step();
            }
            Assert.Equal(N, tracers);
        }

        [Fact]
        public void UncommandedRobotsSpreadEvenlyAroundTheBeaconGatherOnAnEnemyAndAllGoToAWallUnderAttack()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p);
            var brain = new RobotCommander(); var view = new WorldView(s, r.Pve.Defenders);
            Vec2 c = s.Beacon[r.Pve.Defenders];
            const int N = 8;
            float ring = Math.Max(brain.SpreadMinRadius, N * brain.SpreadSpacing / (2f * (float)Math.PI));
            var robots = new int[N];
            for (int k = 0; k < N; k++)
            {
                robots[k] = s.Pods[r.Pve.Defenders].First + k;
                Put(s, robots[k], c.X + 1f + 0.8f * k, c.Z - 1f - 0.5f * k);    // 落地时挤在信标旁
                s.E[robots[k]].Shield = s.MaxShieldOf(robots[k]);
            }
            Put(s, p, s.Terrain.FortCentre.X, s.Terrain.FortCentre.Z);          // 玩家待在堡垒里，不碍事
            Action<double> run = sec =>
            {
                for (int k = 0; k < (int)(sec * r.TickHz); k++) { brain.Think(view, s); s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            };
            Func<float> worstGap = () =>
            {
                var a = new List<double>();
                foreach (int e in robots) a.Add(Math.Atan2(s.E[e].M.Pos.Z - c.Z, s.E[e].M.Pos.X - c.X));
                a.Sort();
                double worst = 0;
                for (int k = 0; k < N; k++) { double gap = k + 1 < N ? a[k + 1] - a[k] : a[0] + 2 * Math.PI - a[k]; worst = Math.Max(worst, Math.Abs(gap - 2 * Math.PI / N)); }
                return (float)worst;
            };
            Action spread = () =>
            {
                foreach (int e in robots) Assert.InRange((s.E[e].M.Pos - c).Len, ring - 2.5f, ring + 2.5f);
                Assert.True(worstGap() < 0.3f, "robots are not evenly spread: the worst gap is off by " + worstGap() + " rad");
            };
            // 1. 没有敌人：围绕信标均匀铺开（PVE-122）
            run(40); spread();
            // 2. 远处（援助范围以内）来了一个敌人：都向它聚拢
            // （最近的机器人刚好看得见它，但它在每一台机器人自己的索敌距离以外：只有自动指挥会调机器人过去；离圆对面的那几台也在援助范围 60 米以内）
            // 玩家站到它旁边去看着它（它不动、不出手），机器人自己看不到那么远
            int foe = Native(s, p, Elite, 0f); Put(s, foe, c.X, c.Z - ring - 35f); s.E[foe].Shield = 1e7f;
            Put(s, p, c.X + 8f, c.Z - ring - 35f);
            Assert.True(ring + 35f + ring < brain.GatherRange);
            run(20);
            // 同一个敌人最多 GatherMax 台（PVE-125）：靠拢的正好这么多，其余的留在圆上
            int closed = 0;
            foreach (int e in robots)
            {
                if ((s.E[e].M.Pos - s.E[foe].M.Pos).Len < 8f) closed++;
                else Assert.True((s.E[e].M.Pos - c).Len <= ring + 2.5f, "a robot beyond the cap left the beacon");   // 留在信标周围（同伴走开后它们在圆上会换格子，所以不要求正好在圆周上）
            }
            Assert.Equal(brain.GatherMax, closed);
            // 3. 敌人没了：回到信标周围重新铺匀
            s.E[foe].Alive = false; s.E[foe].Deployed = false;
            Put(s, p, s.Terrain.FortCentre.X, s.Terrain.FortCentre.Z);
            run(50); spread();
            // 4. 外墙挨打（PVE-124）：没有指令的全部去那格墙外侧；玩家指挥过的那台不去（PVE-121）
            Vec2 post = c + new Vec2(0f, -25f);
            s.SubmitPlayerRobotOrder(r.Pve.Defenders, robots[0], RobotOrderKind.Move, post, -1);
            run(12);
            Vec2 wall = s.Terrain.FortCentre + new Vec2(s.Terrain.FortHalf + r.Pve.WallStandOff, 0f);   // 东墙外侧
            for (int k = 0; k < 20; k++) { s.BuildingHitTick[0] = s.Tick; s.BuildingHitAt[0] = wall; run(1); }
            Assert.True((s.E[robots[0]].M.Pos - post).Len < 3f, "the robot the player commanded left its post");
            for (int k = 1; k < N; k++) Assert.True((s.E[robots[k]].M.Pos - wall).Len < 8f, "a robot did not go to the wall under attack: " + (s.E[robots[k]].M.Pos - wall).Len + " m away");
            // 两段同时挨打：各去离自己最近的一段，不来回跑
            Vec2 west = s.Terrain.FortCentre + new Vec2(-s.Terrain.FortHalf - r.Pve.WallStandOff, 0f);
            Put(s, robots[1], west.X - 4f, west.Z);
            for (int k = 0; k < 10; k++) { s.BuildingHitTick[0] = s.Tick; s.BuildingHitAt[0] = wall; s.BuildingHitTick[4] = s.Tick; s.BuildingHitAt[4] = west; run(1); }
            Assert.True((s.E[robots[1]].M.Pos - west).Len < 6f, "the robot next to the west wall did not stay with it");
            for (int k = 2; k < N; k++) Assert.True((s.E[robots[k]].M.Pos - wall).Len < 8f, "a robot at the east wall was pulled away");
            // 警报过去（WallAlarmSec 以后）：回信标铺开
            run(brain.WallAlarmSec + 45);
            run(30);                                                         // 西边那台要绕回来
            for (int k = 1; k < N; k++) Assert.InRange((s.E[robots[k]].M.Pos - c).Len, 0f, brain.SpreadMinRadius + 6f);
        }

        [Fact]
        public void ANativeHittingTheWallRaisesTheWallAlarmAtThatSpot()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p);
            var view = new WorldView(s, r.Pve.Defenders);
            Vec2 at, here = s.Terrain.FortCentre; Assert.False(view.WallAlarm(5f, here, out at));
            Vec2 fc = s.Terrain.FortCentre;
            int n = Native(s, p, MatchRuleSet.UnitNativeGrunt, 0f, 0f, false);
            Put(s, n, fc.X + s.Terrain.FortHalf + 2f, fc.Z + 6f);               // 贴着东墙外
            for (int k = 0; k < 30 * 20 && !view.WallAlarm(5f, here, out at); k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(view.WallAlarm(5f, here, out at), "a native next to the wall never attacked it");
            Assert.True(at.X > fc.X + s.Terrain.FortHalf - 1f, "the alarm spot is not outside the east wall: " + at.X);
            Assert.False(new WorldView(s, r.WildFaction).WallAlarm(5f, here, out at));  // 攻方没有墙可守
        }

        [Fact]
        public void DyingDoesNotChangeHowManyFlaskChargesAreLeft()
        {
            // EQP-33。2026-12-10 在 Unity 里实测发现：没喝过血瓶，死一次复活后次数变成 0
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p);
            s.E[p].M.FlaskCharges = 2;
            int n = Native(s, p, Elite, 3f); s.E[p].Shield = 1f; s.E[p].M.SafeLeft = 0;
            s.Damage(n, r.WildFaction, p, r.Weapons[r.Units[Elite].Weapon]);
            Assert.False(s.E[p].Alive);
            for (int k = 0; k < 30 * 60 && !s.E[p].Alive; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.E[p].Alive, "the player did not respawn");
            Assert.Equal(2, s.E[p].M.FlaskCharges);
        }

        [Fact]
        public void ARobotWhoseOrderCanNoLongerBeCarriedOutHoldsItsGround()
        {
            // PVE-123 修正：攻击、跟随的对象没了，被玩家指挥过的机器人原地待命（不回信标）
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p);
            Vec2 c = s.Terrain.FortCentre;
            int robot = s.Pods[r.Pve.Defenders].First;
            Put(s, robot, c.X + r.Pve.Fort.HalfSize + 30f, c.Z); s.E[robot].Shield = s.MaxShieldOf(robot);
            Vec2 was = s.E[robot].M.Pos;
            int gone = -1;
            for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Kind == EntityKind.Monster && !s.E[i].Alive) { gone = i; break; }
            Assert.True(gone >= 0);
            foreach (var kind in new[] { RobotOrderKind.Attack, RobotOrderKind.Follow })
            {
                s.SubmitPlayerRobotOrder(r.Pve.Defenders, robot, kind, was, gone);
                for (int k = 0; k < 30 * 10; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
                Assert.True((s.E[robot].M.Pos - was).Len < 1f, "the robot left its place under a " + kind + " order whose target is gone");
            }
        }

        [Fact]
        public void InAPvpZoneEachSideHasTheSameRobotCommanderAndTheRobotsSpreadAndFight()
        {
            // PVE-122：“不管是PVE还是PVP对局，都应该有一个AI指挥”。产区 4v4：双方各投运兵舱，机器人围绕集合点铺开，碰上了就打
            var r = MatchRuleSet.Create("zone-4v4", new MatchParams { Seed = 7, DynamicJoin = true, LagCompMaxMs = 350f });
            var s = new Simulation(r);
            var log = new Log(); s.Events = log;
            var brains = new List<IController>(); var views = new List<WorldView>();
            var commanders = new List<RobotCommander>();
            for (int f = 0; f < r.Factions.Length; f++)
            {
                if (!r.Factions[f].HasPods) continue;
                int anchor = s.JoinPlayer(f, Rifle);
                Assert.True(anchor >= 0);
                brains.Add(new BotCommander(anchor, new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f))); views.Add(new WorldView(s, f));
                var rc = new RobotCommander(); commanders.Add(rc);
                brains.Add(rc); views.Add(new WorldView(s, f));
            }
            Assert.True(commanders.Count >= 2);
            bool spreadSeen = false; int robotDeaths = 0;
            for (int t = 0; t < 30 * 240; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s);
                s.Step();
                if (t % 30 != 0) continue;
                // 某一刻：一方没在打的机器人里，至少有三台的指令地点落在围绕集合点的圆上（铺开的格子）
                for (int f = 0; f < r.Factions.Length && !spreadSeen; f++)
                {
                    if (!r.Factions[f].HasPods) continue;
                    int n = 0, onRing = 0;
                    for (int e = 0; e < s.Count; e++) if (s.E[e].Alive && s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == f) n++;
                    if (n < 3) continue;
                    float radius = Math.Max(commanders[0].SpreadMinRadius, n * commanders[0].SpreadSpacing / (2f * (float)Math.PI));
                    for (int e = 0; e < s.Count; e++)
                        if (s.E[e].Alive && s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == f && s.E[e].Order == RobotOrderKind.Move
                            && Math.Abs((s.E[e].OrderPos - s.Rally[f]).Len - radius) < 0.5f) onRing++;
                    if (onRing >= 3) spreadSeen = true;
                }
            }
            foreach (var e in log.All) if (e.Type == MatchEventType.Kill && e.B >= 0 && e.B < s.Count && s.E[e.B].Kind == EntityKind.Robot) robotDeaths++;
            Assert.True(spreadSeen, "no side ever had three robots ordered onto the ring around its rally point");
            Assert.True(robotDeaths > 0, "the two sides' robots never fought");
        }

        [Fact]
        public void AimAssistPicksBodiesAndEyesByTheRulesForEachView()
        {
            // ROG-08、ROG-10。一个敌人离准星 20 像素，他头顶的真眼离准星 50 像素；另有一只远处的眼离准星 200 像素。吸附半径 60 像素
            var bodyPos = new List<Vec2> { new Vec2(10, 10) };
            var eyePos = new List<Vec2> { new Vec2(10.5f, 10), new Vec2(40, 40) };
            int at;
            Func<bool, int, bool, float, float, AimPickKind> pick = (close, track, ranged, bodyPx, eyePx) =>
                AimAssist.Pick(close, track, ranged, 60f, 1.5f, new List<float> { bodyPx }, bodyPos, new List<float> { eyePx, 200f }, eyePos, out at);
            // 第一、第三人称：没升追踪不吸附；升了追踪谁近瞄谁——平着瞄是身体，抬高枪口（眼更近）换到眼上
            Assert.Equal(AimPickKind.None, pick(true, 0, true, 20f, 50f));
            Assert.Equal(AimPickKind.Body, pick(true, 1, true, 20f, 50f));
            Assert.Equal(AimPickKind.Eye, pick(true, 1, true, 50f, 20f));
            Assert.Equal(AimPickKind.Eye, pick(true, 6, false, 50f, 20f));
            // 俯视、远程：不管追踪几级都吸附，而且眼优先——身体更近也瞄眼；眼不在半径里，但就在指着的那个敌人头顶上，也瞄眼
            Assert.Equal(AimPickKind.Eye, pick(false, 0, true, 20f, 50f));
            Assert.Equal(AimPickKind.Eye, pick(false, 0, true, 20f, 90f));
            Assert.Equal(0, AimAssist.Pick(false, 0, true, 60f, 1.5f, new List<float> { 20f }, bodyPos, new List<float> { 90f, 200f }, eyePos, out at) == AimPickKind.Eye ? at : -1);
            // 俯视、近战：谁近瞄谁，头顶的眼不优先
            Assert.Equal(AimPickKind.Body, pick(false, 0, false, 20f, 50f));
            Assert.Equal(AimPickKind.Body, pick(false, 0, false, 20f, 90f));
            // 什么都不在半径里：不吸附
            Assert.Equal(AimPickKind.None, pick(false, 6, true, 80f, 90f) == AimPickKind.Eye ? AimPickKind.Eye : AimAssist.Pick(false, 6, true, 60f, 1.5f, new List<float> { 80f }, bodyPos, new List<float> { 90f }, new List<Vec2> { new Vec2(40, 40) }, out at));
        }

        [Fact]
        public void APoisonedPlayersFlaskIsUsedUpButRestoresNothing()
        {
            // EQP-53：中了毒（烟雾弹套装的毒素，禁止恢复）喝血瓶——次数照扣，护盾不回；毒解了再喝才回
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p);
            float max = s.MaxShieldOf(p);
            s.E[p].Shield = 30f;
            Assert.True(s.Afflict(p, StatusKind.Poison, r.WildFaction, -1, false, 0f, 0, 4f));   // 毒 4 秒
            Press(s, p, InputCmd.Flask);
            Assert.Equal(2, s.E[p].M.FlaskCharges);
            for (int k = 0; k < 90; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.Equal(0, s.E[p].M.FlaskLeft);
            Assert.InRange(s.E[p].Shield, 29.9f, 30.1f);
            for (int k = 0; k < 60; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.False(s.HasStatus(p, StatusKind.Poison));
            s.E[p].Shield = 30f;                                             // 毒解了以后自动恢复会涨一点，重新摆回去
            Press(s, p, InputCmd.Flask);
            for (int k = 0; k < 90; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.Equal(1, s.E[p].M.FlaskCharges);
            Assert.True(s.E[p].Shield >= 30f + max * r.Growth.Flask.HealFraction - 0.5f, "the flask restored only " + (s.E[p].Shield - 30f));
        }

        [Fact]
        public void APvpMatchWithGrowthSendsEachPlayerTheirGrowthState()
        {
            // 开了局内成长的 PvP 对局（八角笼加 Growth.Enabled=true）：客户端从快照里读到自己的副武器、肉鸽等级、血瓶，和 PvE 一样（协议 38）
            var rules = MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Growth.Enabled=true", "Growth.StartMainLevel=3" } });
            Assert.False(rules.Pve.Active);
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new GearPipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            Assert.True(pipe.Core.Welcomed);
            Assert.True(pipe.Core.Rules.Growth.Enabled);
            host.Sim.Equip(pipe.Core.Entity, (int)SecondaryKind.Smoke, 0, 0);
            double now = 0;
            for (int k = 0; k < 60; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            var g = pipe.Core.Growth;
            Assert.True(g.Seen && g.Own, "the client never received its growth state");
            Assert.Equal((int)SecondaryKind.Smoke, g.SecKind);
            Assert.Equal(3, g.Main[Rog.Track]);
            Assert.Equal(rules.Growth.Flask.Charges, pipe.Core.Predicted.FlaskCharges);
            Assert.False(pipe.Core.Pve.Seen);
        }

        [Fact]
        public void AFlyingMeleeBotApproachesAboveMeleeReachAndComesDownToStrike()
        {
            // 满级飞行的近战代打（量“飞行对近战的作用”用）：靠近的路上飞在地面近战够不着的高度，到跟前降下来出手
            var s = new Simulation(MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));
            var r = s.Rules;
            int a = s.JoinPlayer(0, MatchRuleSet.UnitSword), b = s.JoinPlayer(1, MatchRuleSet.UnitSword);
            s.Step();
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 10f; x <= 34f && free; x += 0.5f) free = !s.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Put(s, a, 14f, row); Put(s, b, 32f, row); s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[b].M.Flight = MatchRuleSet.MaxFlight;
            var bot = new BotIndividual(b, new BotDifficulty { AimErrorRad = 0f }, 7);
            var view = new WorldView(s, s.E[b].Faction);
            uint n = 1; bool high = false, hit = false; float full = s.E[a].Shield, dyAtHit = 0f;
            for (int k = 0; k < 30 * 20 && !hit; k++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), n++, 0, -1f);
                bot.Think(view, s);
                s.Step();
                float dy = s.E[b].M.Y - s.E[a].M.Y, d = (s.E[b].M.Pos - s.E[a].M.Pos).Len;
                if (d > 8f && dy > r.MeleeVertical) high = true;
                if (s.E[a].Shield < full) { hit = true; dyAtHit = dy; }
            }
            Assert.True(high, "the flying bot never rose above melee reach on its way in");
            Assert.True(hit, "the flying bot never came down and hit the player on the ground");
            Assert.True(Math.Abs(dyAtHit) <= r.MeleeVertical + 0.4f, "the hit landed from " + dyAtHit + " m above, beyond melee reach"); // 0.4：出手到命中之间还在动
        }

        [Fact]
        public void SmokeHidesATargetButABotStillShootsWhereItLastSawIt()
        {
            // 烟雾弹只挡视线、不是掩体（用户 2026-12-10 21:11）：烟不挡子弹；代打看不见目标以后朝最后看见的地方打，照样打得中
            var s = new Simulation(MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));
            int a = s.JoinPlayer(0, MatchRuleSet.UnitSword), b = s.JoinPlayer(1, Rifle);
            s.Step();
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 10f; x <= 34f && free; x += 0.5f) free = !s.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Put(s, a, 14f, row); Put(s, b, 28f, row); s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.E[a].Shield = 1e6f;                                       // 挨得住：只看打不打得中
            s.Equip(a, (int)SecondaryKind.Smoke, 0, 0);
            var bot = new BotIndividual(b, new BotDifficulty { AimErrorRad = 0f }, 7);
            var view = new WorldView(s, s.E[b].Faction);
            uint n = 1;
            Action<int, byte> run = (ticks, buttons) =>
            {
                for (int k = 0; k < ticks; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, k == 0 ? buttons : (byte)0), n++, 0, -1f); bot.Think(view, s); s.Step(); }
            };
            run(45, 0);                                                 // 先看见、开打
            Assert.True(s.E[a].Shield < 1e6f, "the bot did not open fire before the smoke");
            run(30 * 3, InputCmd.Secondary);                            // 朝对手扔烟，等它散开
            Assert.True(view.SmokeBlocksSight(0, s.E[b].M.Pos, s.E[a].M.Pos), "the smoke is not between the two");
            Assert.Equal(-1, view.NearestVisibleHostile(0, s.E[b].M.Pos, 100f));
            float before = s.E[a].Shield;
            run(30, 0);
            Assert.True(s.E[a].Shield < before, "shots stopped landing once the target was behind smoke");
        }

        [Fact]
        public void AFlyingRangedBotHoversPicksMeleeFirstAndDoesNotChase()
        {
            // 用户 2026-12-10 21:27：“让激光悬停在空中针对近战，而不是追击”。满级飞行的远程代打：看得见近战就先打近战；射程外的目标不追
            var s = new Simulation(MatchRuleSet.Create("arena-4v4", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));
            int rifle = s.JoinPlayer(0, Rifle), sword = s.JoinPlayer(0, MatchRuleSet.UnitSword), b = s.JoinPlayer(1, MatchRuleSet.UnitLaser);
            s.Step();
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 8f; x <= 36f && free; x += 0.5f) free = !s.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Assert.True(row > 0f, "no clear row in this arena");
            float range = s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitLaser].Weapon].Range;
            // 步枪手近、在射程外一点；剑手远一些。两个都看得见
            Put(s, b, 34f, row); Put(s, rifle, 34f - range - 2f, row); Put(s, sword, 34f - range - 6f, row);
            foreach (int e in new[] { rifle, sword, b }) { s.E[e].M.SafeLeft = 0; s.E[e].Shield = s.MaxShieldOf(e); }
            s.E[b].M.Flight = MatchRuleSet.MaxFlight;
            var bot = new BotIndividual(b, new BotDifficulty { AimErrorRad = 0f }, 7);
            var view = new WorldView(s, s.E[b].Faction);
            uint n = 1; float x0 = s.E[b].M.Pos.X;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    s.SubmitInput(rifle, InputCmd.From(new Vec2(0, 0), 0f, 0), n++, 0, -1f); s.SubmitInput(sword, InputCmd.From(new Vec2(0, 0), 0f, 0), n++, 0, -1f);
                    bot.Think(view, s); s.Step();
                }
            };
            run(30 * 4);
            Assert.True(Math.Abs(s.E[b].M.Pos.X - x0) < 1f, "the hovering bot chased a target outside its range (moved " + (s.E[b].M.Pos.X - x0) + " m)");
            Assert.True(s.E[b].M.Y > s.Terrain.FieldHeight(s.E[b].M.Pos.X, s.E[b].M.Pos.Z) + s.Rules.MeleeVertical, "the bot is not hovering above melee reach");
            // 两个都走进射程：剑手更远，但先打的是剑手
            Put(s, rifle, 34f - range * 0.5f, row); Put(s, sword, 34f - range * 0.7f, row);
            float rifleBefore = s.E[rifle].Shield, swordBefore = s.E[sword].Shield;
            run(30 * 2);
            Assert.True(s.E[sword].Shield < swordBefore, "the melee player in range was not attacked");
            Assert.Equal(rifleBefore, s.E[rifle].Shield);
        }
    }
}
