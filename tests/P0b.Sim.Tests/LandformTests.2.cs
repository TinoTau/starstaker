// LandformTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：MonsterAndRobotAreStoppedByACliff、MonsterAndRobotFallOffACliff、DeepWaterStopsAMonsterAndARobot、ShallowWaterSlowsAMonsterAndARobot、FlyingUnitsIgnoreGroundPassabilityAndStopAtTheCeiling、GroundUnitCrossesThePlainRiverAtAFord、GroundUnitGoesDownIntoACanyonByTheRamp、HundredsOfUnitsShareOneDistanceFieldPerGoal、AHillBetweenTwoPointsBlocksLineOfSightAndVisibility、GrenadeLandsOnRaisedGround……
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class LandformTests
    {
        [Fact]
        public void MonsterAndRobotAreStoppedByACliff()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Canyon, out m, out bait); var L = s.Rules.Land;
            float x = FarFromRampAndBridge, c = s.Terrain.Curve(0, x);
            Put(s, m, x, c + L.CanyonFloorHalfWidth - 6f);
            Put(s, bait, x, c + L.CanyonFloorHalfWidth + 4f, 14f); s.E[bait].M.Hover = true; // 悬在崖壁中段上方
            Run(s, 180);
            Assert.Equal(bait, s.E[m].Target);
            Assert.True(s.E[m].M.Pos.Z > c + L.CanyonFloorHalfWidth - 3f, "monster did not walk to the wall");
            Assert.True(s.E[m].M.Y < L.CanyonPlateauHeight * 0.2f, "monster climbed the cliff to " + s.E[m].M.Y);
            Assert.Equal(s.Terrain.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z), s.E[m].M.Y, 3);

            int rb;
            var s2 = RobotOnly(Landform.Canyon, out rb);
            c = s2.Terrain.Curve(0, x);
            Put(s2, rb, x, c + L.CanyonFloorHalfWidth - 6f);
            Order(s2, rb, x, c + L.CanyonFloorHalfWidth + 4f);
            Run(s2, 180);
            Assert.True(s2.E[rb].M.Pos.Z > c + L.CanyonFloorHalfWidth - 3f, "robot did not walk to the wall");
            Assert.True(s2.E[rb].M.Y < L.CanyonPlateauHeight * 0.2f, "robot climbed the cliff to " + s2.E[rb].M.Y);
        }

        [Fact]
        public void MonsterAndRobotFallOffACliff()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Canyon, out m, out bait); var L = s.Rules.Land; var t = s.Terrain;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, m, x, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 4f);
            Assert.Equal(L.CanyonPlateauHeight, s.E[m].M.Y, 3);
            Put(s, bait, x, c + L.CanyonFloorHalfWidth + 2f, 22f); s.E[bait].M.Hover = true; // 悬在崖壁下半段的上方，与崖顶差不多高
            bool airborne = false;
            Run(s, 240, () => airborne |= s.E[m].M.Y > t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z) + 1f);
            Assert.True(airborne, "monster never left the ground");
            Assert.True(s.E[m].M.Y < L.CanyonPlateauHeight * 0.7f, "monster is still at " + s.E[m].M.Y);
            Assert.Equal(t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z), s.E[m].M.Y, 3); // 落到了地面上

            // 机器人：目的地在谷底的深水里（走不到），于是直走，跌下悬崖，一直走到深水边上停住
            int rb;
            var s2 = RobotOnly(Landform.Canyon, out rb); var t2 = s2.Terrain;
            float dx = RiverX(t2, 0, false, 540f); c = t2.Curve(0, dx);
            Put(s2, rb, dx, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 4f);
            Order(s2, rb, dx, c);
            airborne = false;
            Run(s2, 30 * 14, () => airborne |= s2.E[rb].M.Y > t2.FieldHeight(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z) + 1f);
            Assert.True(airborne, "robot never left the ground");
            Assert.True(s2.E[rb].M.Y < 1f, "robot is at " + s2.E[rb].M.Y);
            Assert.True(Math.Abs(s2.E[rb].M.Pos.Z - c) < L.CanyonRiverHalfWidth + 1f, "robot did not walk on to the river");
            Assert.True(t2.WaterDepth(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z) <= s2.Rules.DeepWaterDepth + 0.02f, "robot walked into deep water");
        }

        [Fact]
        public void DeepWaterStopsAMonsterAndARobot()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            Put(s, m, x, c - 11f);
            Put(s, bait, x, c, 6f); s.E[bait].M.Hover = true; // 悬在河心上方
            Run(s, 240);
            Assert.Equal(bait, s.E[m].Target);
            float depth = t.WaterDepth(s.E[m].M.Pos.X, s.E[m].M.Pos.Z);
            Assert.True(s.E[m].M.Pos.Z > c - 8f && s.E[m].M.Pos.Z < c - 2.5f, "monster is at z-c " + (s.E[m].M.Pos.Z - c));
            Assert.True(depth > 0f && depth <= s.Rules.DeepWaterDepth + 0.02f, "monster stands in water " + depth + " m deep");

            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb); var t2 = s2.Terrain;
            Put(s2, rb, x, c - 11f);
            Order(s2, rb, x, c);
            Run(s2, 240);
            depth = t2.WaterDepth(s2.E[rb].M.Pos.X, s2.E[rb].M.Pos.Z);
            Assert.True(s2.E[rb].M.Pos.Z > c - 8f && s2.E[rb].M.Pos.Z < c - 2.5f, "robot is at z-c " + (s2.E[rb].M.Pos.Z - c));
            Assert.True(depth > 0f && depth <= s2.Rules.DeepWaterDepth + 0.02f, "robot stands in water " + depth + " m deep");
        }

        [Fact]
        public void ShallowWaterSlowsAMonsterAndARobot()
        {
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait); var t = s.Terrain; var r = s.Rules;
            float x = RiverX(t, 0, true), c = t.Curve(0, x);
            Put(s, m, x, c - 9f);
            Put(s, bait, x, c + 9f);
            float last = s.E[m].M.Pos.Z, inFord = -1f;
            Run(s, 300, () => { float z = s.E[m].M.Pos.Z, step = z - last; last = z; if (Math.Abs(z - c) < 1.5f) inFord = step; });
            Assert.True(s.E[m].M.Pos.Z > c + 5f, "monster did not cross the ford: z-c " + (s.E[m].M.Pos.Z - c));
            Assert.Equal(r.Units[MatchRuleSet.UnitMonster].Speed / r.TickHz * r.ShallowWaterSpeedFactor, inFord, 3);

            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb);
            Put(s2, rb, x, c - 10f);
            Order(s2, rb, x, c + 10f);
            last = s2.E[rb].M.Pos.Z; inFord = -1f;
            Run(s2, 300, () => { float z = s2.E[rb].M.Pos.Z, step = z - last; last = z; if (Math.Abs(z - c) < 1.5f) inFord = step; });
            Assert.True(Vec2.DistSq(s2.E[rb].M.Pos, new Vec2(x, c + 10f)) < 4f, "robot did not cross the ford");
            Assert.Equal(s2.Rules.Units[MatchRuleSet.UnitRobotMelee].Speed / s2.Rules.TickHz * s2.Rules.ShallowWaterSpeedFactor, inFord, 3);
        }

        [Fact]
        public void FlyingUnitsIgnoreGroundPassabilityAndStopAtTheCeiling() // WLD-83、WLD-101
        {
            // 会飞的怪物：直接飞过深水
            int m, bait;
            var s = MonsterAndBait(Landform.Plain, out m, out bait, 4f); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            Put(s, m, x, c - 9f); Put(s, bait, x, c + 9f);
            float overWater = -1f;
            Run(s, 150, () => { if (Math.Abs(s.E[m].M.Pos.Z - c) < 1f) overWater = s.E[m].M.Y; });
            Assert.True(s.E[m].M.Pos.Z > c + 5f, "flying monster did not cross the river: z-c " + (s.E[m].M.Pos.Z - c));
            Assert.Equal(t.WaterLevel + 4f, overWater, 3);          // 在水面以上 FlyHeight
            Assert.Equal(t.FieldHeight(s.E[m].M.Pos.X, s.E[m].M.Pos.Z) + 4f, s.E[m].M.Y, 3);

            // 会飞的怪物：直接飞上悬崖
            var sc = MonsterAndBait(Landform.Canyon, out m, out bait, 4f); var L = sc.Rules.Land;
            float cx = FarFromRampAndBridge, cc = sc.Terrain.Curve(0, cx);
            Put(sc, m, cx, cc + L.CanyonFloorHalfWidth - 6f);
            Put(sc, bait, cx, cc + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 2f, 8f); sc.E[bait].M.Hover = true;
            Run(sc, 240);
            Assert.True(sc.E[m].M.Y > L.CanyonPlateauHeight, "flying monster stayed at " + sc.E[m].M.Y);
            Assert.True(sc.E[m].M.Pos.Z > cc + L.CanyonFloorHalfWidth + L.CanyonWallWidth - 1f);

            // 会飞的机器人：直接飞过深水去目的地（不绕浅滩）
            int rb;
            var s2 = RobotOnly(Landform.Plain, out rb, 3f);
            Put(s2, rb, x, c - 10f);
            Order(s2, rb, x, c + 10f);
            float farthest = 0f;
            Run(s2, 150, () => farthest = Math.Max(farthest, Math.Abs(s2.E[rb].M.Pos.X - x)));
            Assert.True(Vec2.DistSq(s2.E[rb].M.Pos, new Vec2(x, c + 10f)) < 4f, "flying robot did not arrive");
            Assert.True(farthest < 1f, "flying robot took a detour of " + farthest);

            // 限高：遗迹里飞行高度到天花板为止（怪物与机器人相同）
            var sr = MonsterAndBait(Landform.Ruins, out m, out bait, 9f);
            Run(sr, 3);
            Assert.Equal(sr.Rules.Ceiling, sr.E[m].M.Y, 3);
            var sr2 = RobotOnly(Landform.Ruins, out rb, 9f);
            Put(sr2, rb, 384f, 384f);
            Run(sr2, 3);
            Assert.Equal(sr2.Rules.Ceiling, sr2.E[rb].M.Y, 3);
        }

        // ------------------------------------------------------------------ 寻路

        [Fact]
        public void GroundUnitCrossesThePlainRiverAtAFord()
        {
            int rb;
            var s = RobotOnly(Landform.Plain, out rb); var t = s.Terrain;
            float x = RiverX(t, 0, false), c = t.Curve(0, x);
            var goal = new Vec2(x, c + 15f);
            Put(s, rb, x, c - 15f);
            Assert.False(t.WalkClear(0, s.E[rb].M.Pos, goal));     // 直线上是深水
            Order(s, rb, goal.X, goal.Z);
            float deepest = 0f, detour = 0f; int arrived = -1;
            for (int k = 0; k < 30 * 120 && arrived < 0; k++)
            {
                s.Step();
                deepest = Math.Max(deepest, t.WaterDepth(s.E[rb].M.Pos.X, s.E[rb].M.Pos.Z));
                detour = Math.Max(detour, Math.Abs(s.E[rb].M.Pos.X - x));
                if (Vec2.DistSq(s.E[rb].M.Pos, goal) < 4f) arrived = k;
            }
            Assert.True(arrived >= 0, "robot did not reach the far bank; it is at " + s.E[rb].M.Pos.X + "," + s.E[rb].M.Pos.Z + " (goal " + goal.X + "," + goal.Z + ")");
            Assert.True(deepest > s.Rules.ShallowWaterDepth && deepest <= s.Rules.DeepWaterDepth + 0.02f, "deepest water on the way: " + deepest);
            Assert.True(detour > 8f, "robot did not go round by a ford");
        }

        [Fact]
        public void GroundUnitGoesDownIntoACanyonByTheRamp()
        {
            int rb;
            var s = RobotOnly(Landform.Canyon, out rb); var t = s.Terrain; var L = s.Rules.Land;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            var goal = new Vec2(x, c + L.CanyonFloorHalfWidth - 6f);                // 谷底，与出生点在河的同一侧
            Put(s, rb, t.Spawn.X, t.Spawn.Z);
            Assert.Equal(L.CanyonPlateauHeight, s.E[rb].M.Y, 3);
            Order(s, rb, goal.X, goal.Z);
            float worstDrop = 0f, lastY = s.E[rb].M.Y, westmost = float.MaxValue; int arrived = -1;
            for (int k = 0; k < 30 * 400 && arrived < 0; k++)
            {
                s.Step();
                worstDrop = Math.Max(worstDrop, lastY - s.E[rb].M.Y); lastY = s.E[rb].M.Y;
                westmost = Math.Min(westmost, s.E[rb].M.Pos.X);
                if (Vec2.DistSq(s.E[rb].M.Pos, goal) < 4f) arrived = k;
            }
            Assert.True(arrived >= 0, "robot did not reach the canyon floor; it is at " + s.E[rb].M.Pos.X + "," + s.E[rb].M.Pos.Z + " height " + s.E[rb].M.Y);
            Assert.True(s.E[rb].M.Y < 1f);
            Assert.True(worstDrop < 0.5f, "robot dropped " + worstDrop + " m in one tick: it fell instead of walking down");
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac;
            Assert.True(westmost < rampX + L.CanyonRampHalfLength, "robot never went as far as the ramp (x " + rampX + "); westmost " + westmost);
        }

        [Fact]
        public void HundredsOfUnitsShareOneDistanceFieldPerGoal()
        {
            // 400 台机器人去同一个走不了直线的目的地：寻路场只算一张，每台机器人每 tick 只查表
            var r = MatchRuleSet.Create("pve-zone-400robots", new MatchParams { Seed = 1, Landform = Landform.Canyon, TerrainSeed = 1, DynamicJoin = true });
            var s = new Simulation(r); var t = s.Terrain;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 30 * 25; k++)
            {
                if (k % 15 == 0) s.SubmitDeployPod(0, s.E[p].M.Pos, s.E[p].M.Pos);
                s.Step();
            }
            int deployed = 0;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) deployed++;
            Assert.Equal(400, deployed);
            int builds = s.NavFieldBuilds;
            var goal = new Vec2(620f, t.Curve(0, 620f) + 10f);          // 谷底：要绕到缓坡才下得去
            s.SubmitRobotOrder(0, -1, RobotOrderKind.Move, goal, goal, -1);
            float before = 0f, after = 0f;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot) before += s.E[i].M.Pos.X;
            for (int k = 0; k < 30 * 30; k++) s.Step();
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot) after += s.E[i].M.Pos.X;
            Assert.Equal(1, s.NavFieldBuilds - builds);
            // 缓坡在西边（x≈215），目的地在东边（x=620）：30 秒里整队先往西走了一大段
            Assert.True((before - after) / 400f > 60f, "robots moved west by only " + (before - after) / 400f + " m on average");
        }

        // ------------------------------------------------------------------ 视线与弹道

        [Fact]
        public void AHillBetweenTwoPointsBlocksLineOfSightAndVisibility() // GDD-01-R013.1
        {
            // 在沙漠里找一道隆起：两边相距 36 米的两点，连线从隆起下面穿过
            var s = new Simulation(Zone(Landform.Desert, 1, 1)); var t = s.Terrain; float sight = s.Rules.SightHeight;
            Vec2 a = new Vec2(0, 0), b = new Vec2(0, 0); bool found = false;
            for (float z = 40f; z < 728f && !found; z += 4f)
                for (float x = 40f; x < 728f && !found; x += 4f)
                {
                    float hm = t.FieldHeight(x, z), ha = t.FieldHeight(x - 18f, z), hb = t.FieldHeight(x + 18f, z);
                    if (hm - Math.Max(ha, hb) < 4f || t.Quicksand(x, z)) continue;
                    a = new Vec2(x - 18f, z); b = new Vec2(x + 18f, z); found = true;
                }
            Assert.True(found, "no ridge on this map");
            float ya = t.FieldHeight(a.X, a.Z), yb = t.FieldHeight(b.X, b.Z);
            Assert.False(t.Los(0, a, ya + sight, b, yb + sight));
            Assert.False(t.Los(0, b, yb + sight, a, ya + sight));
            Assert.False(t.Los(0, a, b));                              // 只给地面坐标的查询也一样
            Assert.True(t.Los(0, a, ya + 20f, b, yb + 20f));          // 两边都升到隆起以上就看得见
            Assert.True(t.Los(0, a, ya + sight, new Vec2(a.X, a.Z + 6f), t.FieldHeight(a.X, a.Z + 6f) + sight)); // 近处没有遮挡

            // 模拟里：隔着隆起，玩家看不见怪物，怪物也不会把玩家当目标；玩家飞到隆起以上就看见了
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle), m = First(s, EntityKind.Monster);
            Put(s, p, a.X, a.Z); Put(s, m, b.X, b.Z);
            s.E[m].M.Vel = new Vec2(0, 0);
            Run(s, s.Rules.VisibilityEveryTicks * 2);
            Assert.False(s.Vis[0][m]);
            Assert.False(s.Vis[s.Rules.WildFaction][p]);
            Assert.Equal(-1, s.E[m].Target);
            Put(s, p, a.X, a.Z, 20f); s.E[p].M.Hover = true;
            Run(s, s.Rules.VisibilityEveryTicks * 2);
            Assert.True(s.Vis[0][m]);
        }

        static MatchEvent? FirstEvent(EventLog log, MatchEventType type)
        {
            for (int i = 0; i < log.Recent.Count; i++) if (log.Recent[i].Type == type) return log.Recent[i];
            return null;
        }

        [Fact]
        public void GrenadeLandsOnRaisedGround()
        {
            var s = new Simulation(Zone(Landform.Canyon)); var t = s.Terrain; var L = s.Rules.Land;
            var log = new EventLog(); s.Events = log;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitGrenade);
            // 崖顶（24 米高）上平抛：落点在崖顶的地面上，不是在高度 0
            Put(s, p, t.Spawn.X, t.Spawn.Z);
            Walk(s, p, 0f, 0f, 10, InputCmd.Light);
            for (int k = 0; k < 120; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            var ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "grenade never exploded");
            Assert.True(ex.Value.X - t.Spawn.X > 6f, "grenade exploded at the muzzle");
            float ground = t.FieldHeight(ex.Value.X, ex.Value.Z);
            Assert.Equal(L.CanyonPlateauHeight, ground, 2);
            Assert.InRange(ex.Value.P / 100f, ground - 0.01f, ground + 0.8f);

            // 在缓坡上朝上坡抛：落在比出手处更高的坡面上
            log.Recent.Clear();
            float rampX = 384f - 768f * L.CanyonRampOffsetFrac, c = t.Curve(0, rampX);
            Put(s, p, rampX, c + L.CanyonFloorHalfWidth + 12f);
            float from = s.E[p].M.Y;
            for (int k = 0; k < 60; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, 0), seq++, 0, -1f); s.Step(); } // 等冷却
            for (int k = 0; k < 10; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            for (int k = 0; k < 120; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 1.5707964f, 0), seq++, 0, -1f); s.Step(); }
            ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "second grenade never exploded");
            ground = t.FieldHeight(ex.Value.X, ex.Value.Z);
            Assert.True(ground > from + 2f, "grenade landed at ground height " + ground + ", thrown from " + from);
            Assert.InRange(ex.Value.P / 100f, ground - 0.01f, ground + 1.2f);
        }

        // ------------------------------------------------------------------ 峡谷：崖顶与谷底不能互相攻击（WLD-80、86）

        static int Verdicts(EventLog log, int a, int b, HitVerdict v)
        {
            int n = 0;
            for (int i = 0; i < log.Recent.Count; i++)
            {
                var e = log.Recent[i];
                if (e.Type == MatchEventType.Hit && e.A == a && e.B == b && e.D == (int)v) n++;
            }
            return n;
        }

        [Fact]
        public void PlateauAndCanyonFloorCannotAttackEachOtherExceptFlyingUnits()
        {
            int m, p;
            var s = MonsterAndBait(Landform.Canyon, out m, out p); var L = s.Rules.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            float top = c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 1f;
            var rifle = s.Rules.Weapons[MatchRuleSet.WeaponRifle]; var claw = s.Rules.Weapons[MatchRuleSet.WeaponClaw];
            float pMax = s.Rules.Units[s.E[p].Unit].MaxShield, mMax = s.Rules.Units[s.E[m].Unit].MaxShield;
            int wild = s.Rules.WildFaction;

            // 分带是地形上的数据：谷底一带、崖顶一带，中间的坡不属于任何一带
            Put(s, p, x, top); Put(s, m, x, c + 10f);
            Assert.Equal(2, s.BandOf(p)); Assert.Equal(1, s.BandOf(m));
            Assert.Equal(0, t.Band(L.CanyonPlateauHeight * 0.5f));

            // 崖顶打谷底：无效；谷底打崖顶：同样无效
            s.Damage(p, 0, m, rifle);
            Assert.Equal(mMax, s.E[m].Shield);
            Assert.Equal(1, Verdicts(log, p, m, HitVerdict.Blocked));
            s.Damage(m, wild, p, claw);
            Assert.Equal(pMax, s.E[p].Shield);
            Assert.Equal(1, Verdicts(log, m, p, HitVerdict.Blocked));

            // 飞行中的玩家不受限：打得到谷底，也被谷底打得到
            Put(s, p, x, top, 3f); s.E[p].M.Flight = MatchRuleSet.MaxFlight; s.E[p].M.Hover = true;
            Assert.Equal(0, s.BandOf(p));
            s.Damage(p, 0, m, rifle);
            Assert.True(s.E[m].Shield < mMax);
            s.Damage(m, wild, p, claw);
            Assert.True(s.E[p].Shield < pMax);

            // 站在坡上（两带之间）的人与两边都能互相攻击
            s.E[p].M.Hover = false; s.E[p].M.Y = L.CanyonPlateauHeight * 0.5f; s.E[m].Shield = mMax;
            s.Damage(p, 0, m, rifle);
            Assert.True(s.E[m].Shield < mMax);

            // 会飞的怪物不受限
            int fm, fp;
            var s2 = MonsterAndBait(Landform.Canyon, out fm, out fp, 4f);
            Put(s2, fp, x, top); Put(s2, fm, x, c + 10f);
            s2.Step();
            Assert.Equal(2, s2.BandOf(fp)); Assert.Equal(0, s2.BandOf(fm));
            s2.Damage(fm, s2.Rules.WildFaction, fp, claw);
            Assert.True(s2.E[fp].Shield < pMax);
            s2.Damage(fp, 0, fm, rifle);
            Assert.True(s2.E[fm].Shield < mMax);
        }

        [Fact]
        public void BeamFromThePlateauDoesNotHurtTheCanyonFloorThroughTheRealHitPath()
        {
            // 走真实的出手路径（输入、前摇、瞄准、伤害管线）。崖高 24 米，超出所有武器的射程，所以只为这条测试把激光的射程调到够得着
            var r = Zone(Landform.Canyon, 1, 1);
            r.Weapons[MatchRuleSet.WeaponLaser].Range = 80f;
            r.Units[MatchRuleSet.UnitMonster].AggroRange = 0f; // 怪物不动
            var s = new Simulation(r); var L = r.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            int p = s.JoinPlayer(0, MatchRuleSet.UnitLaser), m = First(s, EntityKind.Monster);
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            Put(s, p, x, c + L.CanyonFloorHalfWidth + L.CanyonWallWidth + 0.5f);   // 崖边
            Put(s, m, x, c - 10f);                                                 // 谷底，河对岸
            float mMax = r.Units[s.E[m].Unit].MaxShield; s.E[m].Shield = mMax;
            Run(s, 3);
            Assert.True(s.Vis[0][m], "the monster on the canyon floor should be visible from the cliff edge");
            float aim = -1.5707964f; // 朝 -z
            for (int k = 0; k < 30; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            Assert.True(Verdicts(log, p, m, HitVerdict.Blocked) > 0, "the beam never reached the hit path");
            Assert.Equal(0, Verdicts(log, p, m, HitVerdict.Hit));
            Assert.Equal(mMax, s.E[m].Shield);

            // 同一个位置升空（飞行中）：打得到
            log.Recent.Clear();
            s.E[p].M.Flight = MatchRuleSet.MaxFlight; s.E[p].M.Y += 2f; s.E[p].M.Hover = true;
            for (int k = 0; k < 30; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            Assert.True(Verdicts(log, p, m, HitVerdict.Hit) > 0, "a flying player should hit the canyon floor");
            Assert.True(s.E[m].Shield < mMax);
        }

        [Fact]
        public void GrenadeThrownFromThePlateauIsDetonatedOverTheCanyon() // WLD-86
        {
            int m, p;
            var r = Zone(Landform.Canyon, 1, 1);
            var s = new Simulation(r); var L = r.Land; var t = s.Terrain;
            var log = new EventLog(); s.Events = log;
            p = s.JoinPlayer(0, MatchRuleSet.UnitGrenade); m = First(s, EntityKind.Monster);
            float x = FarFromRampAndBridge, c = t.Curve(0, x);
            float edge = c + L.CanyonFloorHalfWidth + L.CanyonWallWidth;
            Put(s, p, x, edge + 3f);
            Put(s, m, x, c + L.CanyonFloorHalfWidth - 2f);        // 谷底，就在崖下
            float mMax = r.Units[s.E[m].Unit].MaxShield; s.E[m].Shield = mMax;
            float aim = -1.5707964f;
            for (int k = 0; k < 10; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            for (int k = 0; k < 150; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), aim, 0), seq++, 0, -1f); s.Step(); }
            var ex = FirstEvent(log, MatchEventType.Explode);
            Assert.True(ex.HasValue, "grenade never exploded");
            // 飞到谷底一带的上空就被引爆：在半空，离出手处不远；没有它本来会一路落到谷底
            Assert.True(ex.Value.P / 100f > t.BandHighAbove, "grenade exploded at height " + ex.Value.P / 100f + ", not in the air over the canyon");
            Assert.True(ex.Value.Z < edge && ex.Value.Z > c, "grenade exploded at z-c " + (ex.Value.Z - c));
            Assert.Equal(mMax, s.E[m].Shield);
        }
    }
}
