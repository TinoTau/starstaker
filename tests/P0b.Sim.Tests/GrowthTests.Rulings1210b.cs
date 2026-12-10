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
            float head = (float)Math.Atan2(h * 0.9f - r.SightHeight, 6f);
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
            for (int k = 0; k < 20; k++) { s.WallHitTick[0] = s.Tick; s.WallHitAt[0] = wall; run(1); }
            Assert.True((s.E[robots[0]].M.Pos - post).Len < 3f, "the robot the player commanded left its post");
            for (int k = 1; k < N; k++) Assert.True((s.E[robots[k]].M.Pos - wall).Len < 8f, "a robot did not go to the wall under attack: " + (s.E[robots[k]].M.Pos - wall).Len + " m away");
            // 两段同时挨打：各去离自己最近的一段，不来回跑
            Vec2 west = s.Terrain.FortCentre + new Vec2(-s.Terrain.FortHalf - r.Pve.WallStandOff, 0f);
            Put(s, robots[1], west.X - 4f, west.Z);
            for (int k = 0; k < 10; k++) { s.WallHitTick[0] = s.Tick; s.WallHitAt[0] = wall; s.WallHitTick[4] = s.Tick; s.WallHitAt[4] = west; run(1); }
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
    }
}
