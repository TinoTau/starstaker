// PveMatchTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：MonsterMeleeHasAWindupThatWalkingAwayDodgesAndAStaggerInterrupts、FortWeaponsStayRetractedUntilAnEnemyComesInRangeThenDeployFireAndRetractAgain、FortWeaponsShootTheNearestEnemyInRangeAndDieWithTheirWallBuilding、WhoPushesWhomWhenBodiesOverlap、PlayersCannotWalkDeeperIntoTheEdgeBufferButCanWalkOutOfIt、RisingWaterCarriesWhoeverItCoversBackToTheShoreTheyLastStoodOn、TideOpensLandBridgesForGroundUnitsAndClosesThemAgain、ArchipelagoHasOnlyFlyersUntilTheLandBridgesAndRuinsOnlyGroundUnitsUntilTheRoofBreaks、RoofBreakDropsDebrisOnEveryoneUnderItAndLetsTheFlyersIn、BossFight……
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
        public void MonsterMeleeHasAWindupThatWalkingAwayDodgesAndAStaggerInterrupts()
        {
            // PVE-67：小怪的近战先举手（前摇），走完时目标还在够得着的范围里才打中
            var r = Quiet(Pve(Landform.Plain, 1));
            var claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon];
            Assert.True(claw.WindupSec > 0f);
            Log log;
            var s = Start(r, out log);
            var c = s.Terrain.FortCentre; float x = c.X + s.Terrain.FortHalf + 40f;
            int p = s.SlotEntity[0];
            int wind = (int)Math.Ceiling(claw.WindupSec * r.TickHz);
            Action<int> untilWinding = e => { for (int k = 0; k < 3 * r.TickHz && s.E[e].M.WindLeft == 0; k++) s.Step(); Assert.True(s.E[e].M.WindLeft > 0, "the monster never started its attack"); }; // 它要先发现目标
            // 1. 站着不动：举手期间不掉血、看得见前摇，走完挨打
            Put(s, p, x, c.Z); int m = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z);
            untilWinding(m);
            Assert.Equal(p + 1, s.E[m].WindTargetPlus1);
            Assert.Equal(300f, s.E[p].Shield);
            for (int k = 0; k < wind + 1; k++) s.Step();
            Assert.InRange(s.E[p].Shield, 300f - claw.Damage, 300f - claw.Damage + 1f); // 挨了一下（之后护盾会慢慢回）
            // 2. 举手之后走开：落空
            s.E[m].Alive = false; Put(s, p, x, c.Z + 30f); s.E[p].Shield = 300f;
            int m2 = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z + 30f);
            untilWinding(m2);
            Put(s, p, x - 4f, c.Z + 30f);
            for (int k = 0; k < wind + 1; k++) { Put(s, p, x - 4f, c.Z + 30f); s.Step(); }
            Assert.Equal(300f, s.E[p].Shield);
            // 3. 举手时被硬直：前摇取消，这一下不打出来
            s.E[m2].Alive = false; Put(s, p, x, c.Z + 60f);
            int m3 = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z + 60f);
            untilWinding(m3);
            s.E[m3].M.StaggerLeft = wind + 3;
            for (int k = 0; k < wind + 2; k++) s.Step();
            Assert.Equal(300f, s.E[p].Shield); Assert.Equal(0, s.E[m3].WindTargetPlus1);
        }

        // ARC-R300（用户 2026-12-14：“要有收起和展开”）：攻击组件平时收着；射程里有敌人才展开，展开完了才出手；附近没敌人一段时间收回去；断电时停在原处
        [Fact]
        public void FortWeaponsStayRetractedUntilAnEnemyComesInRangeThenDeployFireAndRetractAgain()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.Fort.WeaponsFire = true;
            float range = r.Weapons[MatchRuleSet.WeaponVehicleLaser].Range;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            int b = t.FortBuildingAt(true, false);
            Run(s, 1);
            for (int k = 0; k < t.FortBuildings; k++) Assert.Equal(0f, s.FortArmDeploy01(k));   // 没有敌人：都收着
            Vec2 corner = t.FortBuildingCorner(b, 0f), dir = (corner - t.FortCentre).Normalized;
            int m = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (range - 5f), corner.Z + dir.Z * (range - 5f), true);
            float full = s.E[m].Shield;
            // 展开到一半：还不出手
            Run(s, r.Pve.Fort.ArmDeploySec * 0.5f);
            Assert.InRange(s.FortArmDeploy01(b), 0.3f, 0.7f);
            Assert.Equal(full, s.E[m].Shield);
            // 展开完了就打
            Run(s, r.Pve.Fort.ArmDeploySec * 0.5f + 0.6f);
            Assert.Equal(1f, s.FortArmDeploy01(b));
            Assert.True(s.E[m].Shield < full || !s.E[m].Alive, "deployed arms did not fire at a flyer in range");
            // 敌人没了：等 ArmRetractDelaySec 之前还展开着，之后收回去
            s.E[m].Alive = false;
            Run(s, r.Pve.Fort.ArmRetractDelaySec - 0.5f);
            Assert.Equal(1f, s.FortArmDeploy01(b));
            Run(s, 0.5f + r.Pve.Fort.ArmDeploySec + 0.2f);
            Assert.Equal(0f, s.FortArmDeploy01(b));
            // 断电（能源设施毁掉）：敌人来了也不展开
            for (int k = 0; k < t.FortBuildings; k++)
                if (t.Fort.Units[k].Kind == FacilityKind.Energy) s.Damage(-1, -1, 0, s.FortBuildingEntity(k), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 100f, 0, 0, -1);
            Run(s, 0.2);
            Assert.False(s.FortBuildingWorking(b));
            int m2 = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (range - 5f), corner.Z + dir.Z * (range - 5f), true);
            Run(s, r.Pve.Fort.ArmDeploySec + 0.5f);
            Assert.Equal(0f, s.FortArmDeploy01(b));
            Assert.True(s.E[m2].Alive);
        }

        [Fact]
        public void FortWeaponsShootTheNearestEnemyInRangeAndDieWithTheirWallBuilding()
        {
            // ARC-R298（取代 PVE-72 的占位炮台）：每栋外墙墙角上的火炮、激光炮打射程内最近的敌人，飞行的也打；那一栋被毁就不再开火
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.Fort.WeaponsFire = true;
            var tw = new WeaponDef { Range = Math.Max(r.Weapons[MatchRuleSet.WeaponVehicleCannon].Range, r.Weapons[MatchRuleSet.WeaponVehicleLaser].Range), CooldownSec = r.Weapons[MatchRuleSet.WeaponVehicleLaser].CooldownSec };   // 够得着的最远处、两下之间多久
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            int oct = s.Terrain.FortBuildingAt(true, false);
            Vec2 corner = t.FortBuildingCorner(oct, 0f);
            Vec2 opposite = t.FortBuildingCorner(s.Terrain.FortBuildingAt(false, true), 0f);
            float away = (opposite - corner).Len;
            Assert.True(away > tw.Range + 5f, "the fortress is too small for this test");
            // 放在这个角外面：只有这一角的两座（上下层）够得着
            Vec2 dir = (corner - t.FortCentre).Normalized;
            int m = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (tw.Range - 5f), corner.Z + dir.Z * (tw.Range - 5f), true);
            float full = s.E[m].Shield;
            Run(s, tw.CooldownSec * 2.5f);
            Assert.True(s.E[m].Shield < full || !s.E[m].Alive, "the turret did not fire at a flyer in range");
            // 射程之外：不打
            int far = Native(s, r.Pve.NativeGrunt, corner.X + dir.X * (tw.Range + 20f), corner.Z + dir.Z * (tw.Range + 20f), true);
            s.E[m].Alive = false;
            float farFull = s.E[far].Shield;
            Run(s, 2);
            Assert.Equal(farFull, s.E[far].Shield);
            // 这一角的上下两层都毁掉：进到射程里也没人打它
            s.Damage(-1, -1, 0, s.FortBuildingEntity(oct), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1);
            s.Damage(-1, -1, 0, s.FortBuildingEntity(oct | 2), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1);
            Put(s, far, corner.X + dir.X * 3f, corner.Z + dir.Z * 3f);
            float d0 = float.MaxValue;
            for (int k = 0; k < s.Terrain.FortBuildings; k++) if (s.E[s.FortBuildingEntity(k)].Alive && t.FortBuildingIsWall(k)) d0 = Math.Min(d0, (t.FortBuildingCorner(k, 0f) - s.E[far].M.Pos).Len);
            Assert.True(d0 > tw.Range, "another corner is still in range: " + d0);
            Run(s, 2);
            Assert.Equal(farFull, s.E[far].Shield);
        }

        [Fact]
        public void WhoPushesWhomWhenBodiesOverlap()
        {
            // PVE-47、64：玩家挤开敌方怪物和能源动物，自己不动；穿过友军机器人；首领挤不动，谁碰到它谁被挡开（玩家也是）
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var c = s.Terrain.FortCentre; float x = c.X + s.Terrain.FortHalf + 40f;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            Func<int, int, float> gap = (a, b2) => (s.E[a].M.Pos - s.E[b2].M.Pos).Len;
            // 敌方怪物
            Put(s, p, x, c.Z); int m = Native(s, r.Pve.NativeGrunt, x + 0.3f, c.Z, true);
            Vec2 at = s.E[p].M.Pos; s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.True(gap(p, m) >= r.Units[s.E[p].Unit].Radius + r.Units[r.Pve.NativeGrunt].Radius - 0.01f);
            s.E[m].Alive = false;
            // 能源动物（中立）：同样被挡开
            int an = s.AnimalFirst; Put(s, an, x + 0.3f, c.Z); s.E[an].M.StaggerLeft = 1000000;
            s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.True(gap(p, an) >= r.Units[s.E[p].Unit].Radius + r.Units[s.E[an].Unit].Radius - 0.01f);
            s.E[an].Alive = false;
            // 友军机器人、另一名玩家：互相穿过
            int rb = Robot(s, 0, x + 0.3f, c.Z); Put(s, p2, x - 0.3f, c.Z);
            Vec2 rAt = s.E[rb].M.Pos, p2At = s.E[p2].M.Pos; s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.Equal(rAt.X, s.E[rb].M.Pos.X); Assert.Equal(p2At.X, s.E[p2].M.Pos.X);
            s.E[rb].Alive = false; Put(s, p2, x, c.Z + 200f);
            // 首领：不让路；玩家、怪物碰到它都被挡到它的身体之外
            int boss = Boss(s, x + 2f, c.Z, true); Vec2 bAt = s.E[boss].M.Pos;
            int m2 = Native(s, r.Pve.NativeGrunt, x + 2f, c.Z + 2f, true);
            for (int k = 0; k < 5; k++) s.Step();
            float br = r.Units[s.E[boss].Unit].Radius;
            Assert.Equal(bAt.X, s.E[boss].M.Pos.X); Assert.Equal(bAt.Z, s.E[boss].M.Pos.Z);
            Assert.True(gap(p, boss) >= br + r.Units[s.E[p].Unit].Radius - 0.01f, "player is inside the chief: " + gap(p, boss));
            Assert.True(gap(m2, boss) >= br + r.Units[r.Pve.NativeGrunt].Radius - 0.01f, "monster is inside the chief: " + gap(m2, boss));
            // 悬停在首领头顶之上的玩家碰不到它
            Put(s, p, x + 2f, c.Z, r.HeightOf(r.Units[s.E[boss].Unit]) + 1f); s.E[p].M.Hover = true; Vec2 above = s.E[p].M.Pos;   // 没巨大化的首领没有单独的身高，用通用的（ARC-R459）
            s.Step();
            Assert.Equal(above.X, s.E[p].M.Pos.X);
        }

        [Fact]
        public void PlayersCannotWalkDeeperIntoTheEdgeBufferButCanWalkOutOfIt()
        {
            // PVE-53：场地边缘留一圈玩家不能主动到达的缓冲带；被卷进去的可以走出来
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain; float b = r.EdgeBuffer, z = 384f, y = t.FieldHeight(b + 1f, z);
            Assert.True(b > 0f);
            var zones = new List<ZoneVolume>();
            Assert.False(PlayerMotor.Blocked(0, new Vec2(b + 2f, z), b + 1f, z, 0.45f, t, zones, 0, y));   // 缓冲带之外：照常走
            Assert.True(PlayerMotor.Blocked(0, new Vec2(b + 0.2f, z), b - 0.2f, z, 0.45f, t, zones, 0, y)); // 往缓冲带里走：挡住
            Assert.True(PlayerMotor.Blocked(0, new Vec2(b - 2f, z), b - 2.5f, z, 0.45f, t, zones, 0, y));   // 已经在里面：不能更深
            Assert.False(PlayerMotor.Blocked(0, new Vec2(b - 2f, z), b - 1.5f, z, 0.45f, t, zones, 0, y));  // 但可以往外走
            Assert.Equal(0f, MatchRuleSet.Station().EdgeBuffer);                                         // 空间站（八角笼在里面）没有缓冲带
        }

        [Fact]
        public void RisingWaterCarriesWhoeverItCoversBackToTheShoreTheyLastStoodOn()
        {
            // PVE-55：水涨上来漫过站着的单位时，把他送回最近站过的干地；路上要 DisplaceSec，期间不能行动。飞着的不受影响
            var r = Quiet(Pve(Landform.Canyon, 1));
            r.Pve.FloodAtSec = 2f; r.Pve.FloodHoldUntilSec = 40f; r.Pve.FloodFallUntilSec = 50f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Run(s, 2.1 + r.Pve.DisplaceSec + 0.2);                 // 暴雨开始，所有人先被冲到出口
            int washed = log.Of(MatchEventType.Displaced).Count;
            // 在谷底找一处现在还不深、涨到头会变深的地方；旁边的岸是干的
            float x = 300f, zc = t.Curve(0, x), peak = t.WaterLevel + r.Pve.FloodRise;
            float z = zc;
            for (float d = 0f; d < 60f; d += 0.5f) { z = zc + d; float g = t.FieldHeight(x, z); if (t.WaterLevel - g <= r.DeepWaterDepth - 0.3f && peak - g > r.DeepWaterDepth + 0.2f) break; }
            Assert.True(t.WaterDepth(x, z) <= r.DeepWaterDepth && peak - t.FieldHeight(x, z) > r.DeepWaterDepth, "no spot on the canyon floor that the flood will cover");
            int m = Native(s, r.Pve.NativeElite, x, z, true); s.E[m].M.StaggerLeft = 100000; // 站着不动
            int fl = Native(s, r.Pve.NativeFlyer, x, z + 1f, true); s.E[fl].M.StaggerLeft = 100000;
            int p = s.SlotEntity[0]; Put(s, p, x + 3f, z);
            Run(s, r.Pve.FloodRiseSec + r.Pve.DisplaceSec + 0.5);
            var moved = log.Of(MatchEventType.Displaced);
            int nm = 0, np = 0, nf = 0;
            for (int k = washed; k < moved.Count; k++) { if (moved[k].A == m) nm++; if (moved[k].A == p) np++; if (moved[k].A == fl) nf++; Assert.Equal((int)ZoneEvent.Flood, moved[k].B); }
            Assert.True(nm >= 1 && np >= 1, "monster moved " + nm + " times, player " + np); // 水一级一级涨，岸一步一步退：可能被送不止一次
            Assert.Equal(0, nf);                                   // 飞行怪物没有
            foreach (int i in new[] { m, p })
            {
                Assert.True(s.E[i].Alive);
                Assert.True(t.WaterDepth(s.E[i].M.Pos.X, s.E[i].M.Pos.Z) <= r.DeepWaterDepth, "entity " + i + " is still in deep water");
            }
            Assert.InRange(s.E[fl].M.Pos.X, x - 3f, x + 3f);       // 飞行怪物还在原处（只被旁边的单位挤开一点）
            Assert.Equal(0, s.E[p].Deaths);
        }

        [Fact]
        public void TideOpensLandBridgesForGroundUnitsAndClosesThemAgain()
        {
            var r = Quiet(Pve(Landform.Archipelago, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Assert.True(t.Islands.Length > 1);
            var field = new DistanceField(t.NavN);
            Func<bool> linked = () =>
            {
                field.Build(t, (int)(t.FortCentre.X / t.NavCell), (int)(t.FortCentre.Z / t.NavCell));
                bool any = false;
                for (int k = 1; k < t.Islands.Length; k++) any |= field.Reached(t.Islands[k]);
                return any;
            };
            Assert.False(linked());                                // 开局：各岛被海隔开，地面单位过不来
            int versions0 = t.Version;
            Run(s, 300);
            Assert.Equal(2.5f, t.WaterLevel, 3); Assert.False(linked()); Assert.False(s.LandBridges);
            Run(s, 301);
            Assert.Equal(-3.25f, t.WaterLevel, 3);                 // 退潮（-3.2 取到 0.25 的台阶上）
            Assert.True(s.LandBridges); Assert.True(linked());     // 沙脊露出水面：走得过来
            // 沙脊上的一点：开局在深水里，现在玩家、怪物、机器人都走得上去（同一条通行规则）
            Vec2 ridge = new Vec2(0, 0); bool found = false;
            for (int k = 1; k < t.Islands.Length && !found; k++)
                for (float u = 0.05f; u < 0.95f && !found; u += 0.01f)
                {
                    var q = t.Islands[0] + (t.Islands[k] - t.Islands[0]) * u;
                    if (t.FieldHeight(q.X, q.Z) < -r.DeepWaterDepth - 0.3f && t.WaterDepth(q.X, q.Z) <= 0f && !t.Steep(q.X, q.Z)) { ridge = q; found = true; }
                }
            Assert.True(found);
            float ry = t.FieldHeight(ridge.X, ridge.Z);
            foreach (float radius in new[] { r.Units[Rifle].Radius, r.Units[r.Pve.NativeGrunt].Radius, r.Units[MatchRuleSet.UnitRobotMelee].Radius })
                Assert.False(t.MoveBlocked(0, ridge.X - 0.3f, ridge.Z, ridge.X, ridge.Z, radius, t.FieldHeight(ridge.X - 0.3f, ridge.Z)));
            var tide = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(tide); Assert.Equal((int)ZoneEvent.Tide, tide[0].A); Assert.Equal((int)ZoneStage.Start, tide[0].B);
            Run(s, 250);                                           // 第 851 秒：潮水回来了
            Assert.Equal(0f, t.WaterLevel); Assert.False(s.LandBridges); Assert.False(linked());
            Assert.True(t.WaterDepth(ridge.X, ridge.Z) > r.DeepWaterDepth);
            Assert.Equal(2, log.Of(MatchEventType.ZoneEvent).Count);
            // 851 秒里水位只变了几十次（每 0.25 米一级），不是两万五千次
            Assert.InRange(t.Version - versions0, 40, 60);
        }

        [Fact]
        public void ArchipelagoHasOnlyFlyersUntilTheLandBridgesAndRuinsOnlyGroundUnitsUntilTheRoofBreaks()
        {
            // 群岛平时只有飞行怪物（WLD-96）
            var isles = UnitsSeen(1, Landform.Archipelago, 40);
            Assert.Single(isles); Assert.Contains(MatchRuleSet.UnitNativeFlyer, isles);
            var rules = Pve(Landform.Archipelago, 1);
            Assert.Equal(rules.Land.TideLowSec, rules.Pve.Lands[(int)Landform.Archipelago].GroundFromSec);
            Assert.Equal(rules.Land.TideLowSec + rules.Land.TideHoldSec, rules.Pve.Lands[(int)Landform.Archipelago].GroundUntilSec);
            // 遗迹平时只有地面怪物（WLD-97）
            var ruins = UnitsSeen(1, Landform.Ruins, 40);
            Assert.Single(ruins); Assert.Contains(MatchRuleSet.UnitNativeGrunt, ruins);
        }

        [Fact]
        public void RoofBreakDropsDebrisOnEveryoneUnderItAndLetsTheFlyersIn()
        {
            var r = Pve(Landform.Ruins, 1);
            r.Pve.Lands[(int)Landform.Ruins].FlyersFromSec = 20f;
            r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f; r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain; var hole = t.RoofHole;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            bool flyerBefore = false;
            Run(s, 19.5, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeFlyer) flyerBefore = true; });
            Assert.False(flyerBefore); Assert.False(s.RoofBroken);
            for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Kind == EntityKind.Monster) s.E[i].Alive = false;   // 清场：只看落石
            Put(s, p, hole.X + 3f, hole.Z); s.E[p].Shield = 300f;
            int m = Native(s, r.Pve.NativeElite, hole.X - 3f, hole.Z, true);
            int rb = Robot(s, 0, hole.X, hole.Z + 3f);
            Put(s, p2, hole.X + r.Pve.RoofBreakRadius + 6f, hole.Z); s.E[p2].Shield = 300f;                      // 破口范围之外
            float robotFull = s.E[rb].Shield;
            Run(s, 0.6);
            Assert.True(s.RoofBroken);
            Assert.True(s.E[p].Shield >= 299f);                                                                    // 破顶不造成伤害（PVE-60）：玩家
            Assert.True(s.E[m].Shield >= EliteFull - 30f);                                                             // 怪物（刚涌进来的飞行怪物可能已经开火，所以留一点余量）
            Assert.True(s.E[rb].Shield >= robotFull - 30f);                                // 机器人
            Assert.True(s.E[p2].Shield >= 299f);
            var ev = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(ev); Assert.Equal((int)ZoneEvent.RoofBreak, ev[0].A); Assert.Equal(hole.X, ev[0].X);
            // 破顶之后：飞行怪物从破口涌入
            var entered = new List<Vec2>(); var known = new HashSet<int>();
            Run(s, 15, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeFlyer && known.Add(i)) entered.Add(s.E[i].M.Pos); });
            Assert.True(entered.Count >= 3);
            Assert.All(entered, q => Assert.True(Vec2.DistSq(q, hole) < 10f * 10f));
            Assert.Equal(MatchRuleSet.OctagonCeiling, r.Ceiling); // 限高不解除（WLD-121）
        }

        // ------------------------------------------------------------------ 首领的可破坏部位（PVE-17 至 26）

        static Simulation BossFight(out Log log, out int boss, params int[] units)
        {
            var r = Giant(Quiet(Pve(Landform.Desert, 1)));   // 部位只有巨大化以后的首领有（ARC-R464）
            var s = Start(r, out log, units);
            var c = s.Terrain.FortCentre;
            boss = Boss(s, c.X + 80f, c.Z, true);
            return s;
        }

        [Fact]
        public void PartDamageIsCountedApartFromBodyHealthAndBreaksAtSixPercent()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Hammer);
            int p = s.SlotEntity[0];
            var hammer = W(s, MatchRuleSet.WeaponHammer);
            float max = s.Rules.Units[s.E[boss].Unit].MaxShield;
            Assert.Equal(15000f, max);
            // 打在头上 899：总血量少 899，头没破；别的部位没有累计
            s.Damage(p, 0, 0, boss, hammer, 899f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(max - 899f, s.E[boss].Shield);
            Assert.Equal(899f, s.Parts[boss][MatchRuleSet.PartHead].BreakDamage); Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            for (int k = 1; k < 7; k++) Assert.Equal(0f, s.Parts[boss][k].BreakDamage);
            // 没打在部位上的伤害只扣总血量
            s.Damage(p, 0, 0, boss, hammer, 3000f, 0, 0, -1);
            Assert.Equal(max - 3899f, s.E[boss].Shield); Assert.Equal(899f, s.Parts[boss][MatchRuleSet.PartHead].BreakDamage);
            Assert.Empty(log.Of(MatchEventType.PartBroken));
            // 再 1 点：累计到总血量的 6%（900），头被破坏。总血量还剩一大半
            s.Damage(p, 0, 0, boss, hammer, 1f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            Assert.Equal(max - 3900f, s.E[boss].Shield);
            var broke = log.Of(MatchEventType.PartBroken);
            Assert.Single(broke); Assert.Equal(p, broke[0].A); Assert.Equal(boss, broke[0].B); Assert.Equal(MatchRuleSet.PartHead, broke[0].C); Assert.Equal(MatchRuleSet.MatCrest, broke[0].D);
            var drop = log.Of(MatchEventType.MaterialDrop);
            Assert.Single(drop); Assert.Equal(p, drop[0].A); Assert.Equal(MatchRuleSet.MatCrest, drop[0].C); Assert.Equal(MatchRuleSet.PartHead, drop[0].D);
            Assert.Equal(1, s.PartsBroken); Assert.Equal(0, s.PartsSevered);
            // 部位的事件位置就是那个部位（头的主方块在身体前方，四脚形态下是 4 米，ARC-R462；原来两脚站立时是半米）
            var chief = s.Rules.Units[s.E[boss].Unit].Body;
            Assert.Equal(s.E[boss].M.Pos.X + chief.Blocks[chief.MainBlock[MatchRuleSet.PartHead]].Centre.X, broke[0].X, 2);
            // 首领的血量打空了，部位状态不影响死亡；部位不会因为总血量低而自己破
            Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartChest].Stage);
        }

        [Fact]
        public void SwordRifleAndLaserSeverHammerAndGrenadeOnlyBreak()
        {
            foreach (int weapon in new[] { MatchRuleSet.WeaponHammer, MatchRuleSet.WeaponGrenade, MatchRuleSet.WeaponSword, MatchRuleSet.WeaponRifle, MatchRuleSet.WeaponLaser, MatchRuleSet.WeaponClaw })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                int p = s.SlotEntity[0];
                var w = W(s, weapon);
                int tail = MatchRuleSet.PartTail;
                // 任何武器都能破坏
                s.Damage(p, 0, 0, boss, w, 900f, 0, 0, tail);
                Assert.Equal(PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Single(log.Of(MatchEventType.PartBroken));
                // 破坏那一下多出来的不带进断裂；之后再打总血量的 9%（1350）。打已破坏的部位有 1.5 倍加成（PVE-93），断裂按加成后的伤害累计：898 × 1.5 = 1347，再 2 × 1.5 = 3
                s.Rules.Pve.BrokenPartDamageMul = 1.5f;   // 这条测的是机制，倍率在这里写定（默认值是 1.3，PVE-96）
                s.Damage(p, 0, 0, boss, w, 898f, 0, 0, tail);
                Assert.Equal(PartState.Broken, s.Parts[boss][tail].Stage);
                s.Damage(p, 0, 0, boss, w, 2f, 0, 0, tail);
                bool severs = weapon == MatchRuleSet.WeaponSword || weapon == MatchRuleSet.WeaponRifle || weapon == MatchRuleSet.WeaponLaser;
                Assert.Equal(severs ? PartState.Severed : PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Equal(severs ? 1350f : 0f, s.Parts[boss][tail].SeverDamage);   // 不能断裂的武器，伤害根本不计入断裂
                Assert.Equal(severs ? 1 : 0, log.Of(MatchEventType.PartSevered).Count);
                Assert.Equal(severs ? 2 : 1, log.Of(MatchEventType.MaterialDrop).Count);
                if (severs)
                {
                    var e = log.Of(MatchEventType.PartSevered)[0];
                    Assert.Equal(tail, e.C); Assert.Equal(MatchRuleSet.MatTail, e.D); Assert.Equal(1, s.PartsSevered);
                }
                // 锤子打了再多也断不了；之后换剑，从 0 开始累计断裂
                s.Damage(p, 0, 0, boss, w, 3000f, 0, 0, tail);
                Assert.Equal(severs ? PartState.Severed : PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Equal(15000f - 900f - 1350f - 4500f, s.E[boss].Shield);   // 总血量：破坏之前照常扣，破坏之后打这个部位都是 1.5 倍（PVE-93）
            }
        }

        [Fact]
        public void HandsAndFeetAreArmourOnlyAndNeverSevered()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword);
            int p = s.SlotEntity[0];
            var sword = W(s, MatchRuleSet.WeaponSword);
            foreach (int part in new[] { MatchRuleSet.PartHandL, MatchRuleSet.PartHandR, MatchRuleSet.PartFootL, MatchRuleSet.PartFootR, MatchRuleSet.PartHead, MatchRuleSet.PartChest })
            {
                s.E[boss].Shield = 15000f;
                s.Damage(p, 0, 0, boss, sword, 900f, 0, 0, part);
                Assert.Equal(PartState.Broken, s.Parts[boss][part].Stage);
                s.Damage(p, 0, 0, boss, sword, 6000f, 0, 0, part);   // 能断裂的武器再打 40% 的血量
                Assert.Equal(PartState.Broken, s.Parts[boss][part].Stage);
                Assert.Equal(0f, s.Parts[boss][part].SeverDamage);
            }
            Assert.Equal(6, s.PartsBroken); Assert.Equal(0, s.PartsSevered); Assert.Empty(log.Of(MatchEventType.PartSevered));
        }
    }
}
