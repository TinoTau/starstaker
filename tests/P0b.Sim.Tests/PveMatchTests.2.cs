// PveMatchTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：FortressDurabilityIsSharedEvenlyAmongItsWallBuildings、TwentyGruntsBreakOneWallBuildingInAboutFortySeconds、ADestroyedWallBuildingNoLongerBlocksShotsOrMovementOrAbsorbsDamage、NativeShotsThatHitTheWallDamageTheWallBuildingTheyHit、UnitsSeen、LevelOneHasOnlyMeleeAndFlyersLevelTwoAddsShooters、EntryPoints、Side、FromLevelThreeGruntsArriveOneSquadAtATimeEachAtADifferentStretchOfTheBorder、SquadsNoticeAPlayerOnlyUpCloseAndGiveUpChasingAfterAShortDistance……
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
        public void FortressDurabilityIsSharedEvenlyAmongItsWallBuildings()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // ARC-R39、R44：围墙被四个门断成四个拐角，是四栋外墙；总耐久平均分
            Assert.True(t.HasFort); Assert.Equal(8, t.FortBuildings); Assert.Equal(BuildingSet.First(8), t.FortBuildingMask);   // 四栋外墙 + 能源设施 + 机器人车间 + 指挥室（ARC-R352）+ 载具车间（ARC-R385）
            Assert.Equal(r.Pve.FortHealth / 8f, WallFull);
            Assert.Equal(FortFull(s), FortTotal(s));
            // 四个拐角各一栋
            var corners = new HashSet<int>();
            foreach (bool east in new[] { false, true })
                foreach (bool north in new[] { false, true })
                {
                    int k = t.FortBuildingAt(east, north); Assert.True(k >= 0); corners.Add(k);
                    int e = s.FortBuildingEntity(k);
                    Assert.Equal(EntityKind.Structure, s.E[e].Kind); Assert.Equal(0, s.E[e].Faction);
                    Assert.Equal(east, s.E[e].M.Pos.X > t.FortCentre.X); Assert.Equal(north, s.E[e].M.Pos.Z > t.FortCentre.Z);
                    Assert.Equal(t.FortBase, s.E[e].M.Y);
                }
            Assert.Equal(4, corners.Count);
            // 小怪拆西南角：只有那一栋掉耐久，掉的正好是小怪的出手伤害；总耐久等于四栋之和
            float d = t.FortHalf + 1.5f;
            int g = Native(s, r.Pve.NativeGrunt, t.FortCentre.X - d, t.FortCentre.Z - 10f);
            Run(s, 5);
            int sw = s.Terrain.FortBuildingAt(false, false);
            float hits = WallFull - s.E[s.FortBuildingEntity(sw)].Shield;
            float claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon].Damage;
            Assert.InRange(hits, 4f * claw, 6f * claw);            // 每秒一爪，5 秒
            Assert.Equal(0f, hits % claw);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) if (k != sw) Assert.Equal(WallFull, s.E[s.FortBuildingEntity(k)].Shield);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
            Assert.Equal(sw, s.E[g].SiegeBuilding);
            // 自己人的子弹打在墙上不掉耐久（同一条伤害管线的阵营那一关）
            int p = s.SlotEntity[0];
            s.Damage(p, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponRifle), 500f, 0, 0);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
            // 堡垒不自己恢复
            s.E[g].Alive = false;
            Run(s, 5);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
        }

        [Fact]
        public void TwentyGruntsBreakOneWallBuildingInAboutFortySeconds()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // 20 只小怪贴着西墙的南半段站成两排
            for (int k = 0; k < 20; k++) Native(s, r.Pve.NativeGrunt, t.FortCentre.X - t.FortHalf - 1.2f - (k % 2) * 1.3f, t.FortCentre.Z - 4f - (k / 2) * 1.5f);
            int p = s.SlotEntity[0];
            double took = -1;
            for (int tick = 1; tick <= 80 * r.TickHz && took < 0; tick++) { s.E[p].Shield = 300f; s.Step(); if (s.FortBuildingsLost > 0) took = tick / (double)r.TickHz; }
            // 原来的目标是 20 秒左右拆掉一个象限（PVE-08，8000）。总耐久不变、平均到六栋之后（ARC-R44、R46；四栋外墙 + 能源设施 + 车间），
            // 一栋是 10667，是原来一个象限的 4/3，所以是 27 秒左右；
            // ARC-R352（2026-12-14）内置堡垒加了指挥室、成了七栋：一栋 9143，是一个象限的 8/7，23 秒左右（原来断言 25 到 35，按同样的比例改成 21 到 30）
            // ARC-R385（2026-12-14）又加了载具车间、成了八栋：一栋 8000，正好是原来一个象限，20 秒左右（21 到 30 按同样的比例改成 18 到 26）
            // 挤在后排的有几只够不着，所以略多
            Assert.InRange(took, 18.0, 26.0);
            Assert.Equal(s.Terrain.FortBuildingAt(false, false), log.Of(MatchEventType.FortBuildingDestroyed)[0].B);
        }

        // ARC-R41（用户 2026-12-12 00:22）：“围墙生命值归零以后变成废墟，所有单位就可以通过了，当然围墙是按栋被破坏的”；
        // ARC-R46：0% 之前完整地挡路。原来这里查的是“下层被毁、上层还悬着”（PVE-57），外墙不再分上下层，那一段没有了
        [Fact]
        public void ADestroyedWallBuildingNoLongerBlocksShotsOrMovementOrAbsorbsDamage()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log, Rifle);
            var t = s.Terrain;
            float cx = t.FortCentre.X, cz = t.FortCentre.Z, half = t.FortHalf;
            int p = s.SlotEntity[0];
            Put(s, p, cx - half + 5f, cz - 10f);                   // 墙里
            int m = Native(s, r.Pve.NativeElite, cx - half - 6f, cz - 10f, true); // 墙外，正西
            float eye = t.FortBase + r.SightHeight, high = t.FortTop - 0.5f;
            int sw = t.FortBuildingAt(false, false);
            var inside = new Vec2(cx - half + 5f, cz - 10f); var outside = new Vec2(cx - half - 6f, cz - 10f);

            Assert.False(t.Los(0, inside, eye, outside, eye)); Assert.False(t.Los(0, inside, high, outside, high));
            Assert.True(t.MoveBlocked(0, cx - half + 2.6f, cz - 10f, cx - half + 2.3f, cz - 10f, 0.45f, t.FortBase));
            Assert.False(t.WalkClear(0, inside, outside));
            Press(s, p, 3.14159265f, InputCmd.Light, 45);          // 朝西连发
            Assert.Equal(EliteFull, s.E[m].Shield);                    // 全打在墙上
            Assert.Equal(FortFull(s), FortTotal(s));                    // 自己的墙不掉耐久

            // 打到只剩一点：仍然完整地挡路、挡视线
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 0.9f, 0, 0, -1);
            Assert.True(t.FortBuildingAlive(sw));
            Assert.False(t.Los(0, inside, eye, outside, eye)); Assert.False(t.WalkClear(0, inside, outside));
            // 打到 0：整栋变成废墟，走得过去、打得过去，从多高看都不挡
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), WallFull, 0, 0, -1);
            Assert.False(s.E[s.FortBuildingEntity(sw)].Alive); Assert.False(t.FortBuildingAlive(sw));
            Assert.True(t.Los(0, inside, eye, outside, eye)); Assert.True(t.Los(0, inside, high, outside, high));
            Assert.False(t.MoveBlocked(0, cx - half + 2.6f, cz - 10f, cx - half + 2.3f, cz - 10f, 0.45f, t.FortBase));
            Assert.True(t.WalkClear(0, inside, outside));
            // 整个拐角都没了：同一栋的南墙西半段也不挡了
            Assert.True(t.Los(0, new Vec2(cx - 10f, cz - half + 5f), eye, new Vec2(cx - 10f, cz - half - 6f), eye));
            // 别的拐角不受影响
            Assert.False(t.Los(0, new Vec2(cx + half - 5f, cz - 10f), eye, new Vec2(cx + half + 6f, cz - 10f), eye));
            float before = s.E[m].Shield;
            Press(s, p, 3.14159265f, InputCmd.Light, 45);
            Assert.True(s.E[m].Shield < before, "shots through the ruined wall did not reach the monster");
            // 已经是废墟的外墙不再吸收伤害（PVE-07）；拆墙的转去拆别的还在的外墙
            float total = FortTotal(s);
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), 500f, 0, 0, -1);
            Assert.Equal(total, FortTotal(s));
            Vec2 at;
            int next = t.NearestSiegeBuilding(outside, 60f, -1, out at);
            Assert.True(next >= 0 && next != sw, "the nearest standing wall from the ruined corner is " + next);
            Assert.True(t.FortBuildingIsWall(next));                                  // 还有外墙：下一个要拆的仍然是外墙，不是里面的设施（ARC-R43）
            Assert.Equal(1, s.FortBuildingsLost); Assert.Equal(FortFull(s) - WallFull, FortTotal(s)); // 七栋少了一栋
        }

        [Fact]
        public void NativeShotsThatHitTheWallDamageTheWallBuildingTheyHit()
        {
            var r = Quiet(Pve(Landform.Desert, 2));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // 投射角色在墙外十几米处停下来打（2 级文明的行为），不贴上来
            int sh = Native(s, r.Pve.NativeShooter, t.FortCentre.X + t.FortHalf + 25f, t.FortCentre.Z + 10f);
            int gr = Native(s, r.Pve.NativeGrunt, t.FortCentre.X + t.FortHalf + 25f, t.FortCentre.Z + 14f);
            int p = s.SlotEntity[0];
            float shooterAt = -1f, gruntAt = -1f;
            int ne = s.Terrain.FortBuildingAt(true, true);   // 外墙不再分上下层：投射的与近战的打的是同一栋
            for (int k = 0; k < 20 * r.TickHz; k++)
            {
                s.E[p].Shield = 300f;
                s.Step();
                if (shooterAt < 0f && s.E[s.FortBuildingEntity(ne)].Shield < WallFull) shooterAt = s.E[sh].M.Pos.X - (t.FortCentre.X + t.FortHalf);
                if (gruntAt < 0f && s.E[gr].SiegeBuilding == ne && s.E[gr].NextAttackTick > s.Tick) gruntAt = s.E[gr].M.Pos.X - (t.FortCentre.X + t.FortHalf);   // 近战的第一次出手
            }
            Assert.InRange(shooterAt, 9f, 14.5f);                  // 投射：隔着十几米就打到了墙
            Assert.InRange(gruntAt, 0f, 3.5f);                     // 近战：贴着墙才出手
            Assert.Equal(0f, s.E[sh].M.Vel.Len);                   // 停着打，不再往前
            Assert.True(s.E[sh].M.Pos.X - (t.FortCentre.X + t.FortHalf) > 9f);
        }

        // ------------------------------------------------------------------ 文明等级的行为（PVE-10）

        static HashSet<int> UnitsSeen(int civ, Landform lf, double seconds)
        {
            var r = Pve(lf, civ);
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f; r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f;
            Log log;
            var s = Start(r, out log);
            var seen = new HashSet<int>();
            Run(s, seconds, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Faction == r.WildFaction) seen.Add(s.E[i].Unit); });
            return seen;
        }

        [Fact]
        public void LevelOneHasOnlyMeleeAndFlyersLevelTwoAddsShooters()
        {
            var one = UnitsSeen(1, Landform.Plain, 60);
            Assert.Contains(MatchRuleSet.UnitNativeGrunt, one); Assert.Contains(MatchRuleSet.UnitNativeFlyer, one);
            Assert.DoesNotContain(MatchRuleSet.UnitNativeShooter, one);
            var two = UnitsSeen(2, Landform.Plain, 60);
            Assert.Contains(MatchRuleSet.UnitNativeShooter, two); Assert.Contains(MatchRuleSet.UnitNativeGrunt, two);
        }

        /// <summary>开局 20 秒里刷出来的怪物各自出现在哪里、哪一个 tick 出现（每只记它第一次在场时）。</summary>
        static List<KeyValuePair<int, Vec2>> EntryPoints(int civ, out MatchRuleSet r)
        {
            r = Pve(Landform.Desert, civ);
            r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.SpawnMul1 = 1f; // 按 4 人份的刷怪量取样（PVE-84）
            Log log; var rr = r;
            var s = Start(r, out log);
            var at = new List<KeyValuePair<int, Vec2>>(); var known = new HashSet<int>();
            Run(s, 20, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Faction == rr.WildFaction && known.Add(i)) at.Add(new KeyValuePair<int, Vec2>(s.Tick, s.E[i].M.Pos)); });
            return at;
        }

        static int Side(Vec2 p, float size) { float c = size * 0.5f, dx = p.X - c, dz = p.Z - c; return Math.Abs(dx) > Math.Abs(dz) ? (dx > 0 ? 3 : 2) : (dz > 0 ? 1 : 0); }

        [Fact]
        public void FromLevelThreeGruntsArriveOneSquadAtATimeEachAtADifferentStretchOfTheBorder()
        {
            // PVE-111：“最多让小怪按小队聚集，而不是大部队一起行动，让玩家有分头击破的机会”；1、2 级一只一只来，四面都有
            MatchRuleSet r2, r3;
            var loose = EntryPoints(2, out r2); var squad = EntryPoints(3, out r3);
            Assert.True(loose.Count > 25 && squad.Count > 25);
            var sides = new HashSet<int>(); foreach (var p in loose) sides.Add(Side(p.Value, 768f));
            Assert.True(sides.Count >= 3, "level 2 came from only " + sides.Count + " sides");
            var byTick = new SortedDictionary<int, List<Vec2>>();
            foreach (var p in squad) { if (!byTick.ContainsKey(p.Key)) byTick[p.Key] = new List<Vec2>(); byTick[p.Key].Add(p.Value); }
            Assert.True(byTick.Count >= 4, "only " + byTick.Count + " squads in 20 s");
            int last = -1; var seen = new HashSet<int>();
            foreach (var kv in byTick)
            {
                Assert.InRange(kv.Value.Count, 1, r3.Pve.SquadSize);                       // 一次进场不超过一队（个别出生点走不到堡垒的会少）
                int side = Side(kv.Value[0], 768f);
                foreach (var p in kv.Value)
                {
                    Assert.Equal(side, Side(p, 768f));
                    Assert.True((p - kv.Value[0]).Len <= 2f * r3.Pve.SquadSpreadM + 2f, "a squad was spread over " + (p - kv.Value[0]).Len + " m");
                }
                Assert.NotEqual(last, side);                                               // 下一队换一条边
                last = side; seen.Add(side);
            }
            Assert.True(seen.Count >= 3);
        }

        [Fact]
        public void SquadsNoticeAPlayerOnlyUpCloseAndGiveUpChasingAfterAShortDistance()
        {
            // PVE-114：“小队的追击范围不需要太大”——成队的小怪从盯上玩家的地方追出 SquadChaseDist 就放弃，一段时间内不再理他；
            // 同一名玩家能被几个小队盯上没有限制（“小队名额”已删除）
            var r = Quiet(Pve(Landform.Desert, 3));
            Log log; var s = Start(r, out log);
            s.Step();
            var t = s.Terrain;
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X + t.FortHalf + 60f, t.FortCentre.Z);
            var squads = new List<int>();
            for (int squad = 1; squad <= 5; squad++)
                for (int k = 0; k < 3; k++)
                {
                    int i = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X - 7f - k, s.E[p].M.Pos.Z + squad * 1.5f - 4f);
                    s.E[i].Squad = squad; squads.Add(i);
                }
            // 不成队的小怪按它自己的 AggroRange 盯人，不受这两个范围限制
            int looseOne = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X, s.E[p].M.Pos.Z + r.Pve.SquadNoticeDist + 3f);
            // 成队的要玩家近到 SquadNoticeDist 才盯上他：远一点的那只（仍在它自己的 AggroRange 内）不理他，照旧去拆堡垒
            int distant = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X, s.E[p].M.Pos.Z - r.Pve.SquadNoticeDist - 3f); s.E[distant].Squad = 9;
            for (int k = 0; k < r.TickHz; k++) { s.E[p].Shield = s.MaxShieldOf(p); s.Step(); }
            foreach (int i in squads) Assert.Equal(p, s.E[i].Target);                       // 五个小队都盯上了他
            Assert.Equal(-1, s.E[distant].Target); Assert.Equal(p, s.E[looseOne].Target);
            // 玩家一直往外跑（比小怪快）：小队追出一段就放弃，不成队的继续追
            var start = new Dictionary<int, Vec2>(); foreach (int i in squads) start[i] = s.E[i].M.Pos;
            float far = 0f, chased = 0f;
            for (int k = 0; k < 12 * r.TickHz; k++)
            {
                s.E[p].Shield = s.MaxShieldOf(p);
                Put(s, p, s.E[p].M.Pos.X + 4.4f / r.TickHz, s.E[p].M.Pos.Z);            // 略慢于小怪：不设范围的话它们会一直追到
                s.Step();
                foreach (int i in squads)
                {
                    far = Math.Max(far, (s.E[i].M.Pos - start[i]).Len);
                    // 规则本身（PVE-114）：追的时候，离开始追的地方不超过 SquadChaseDist（最多多走出一个 tick 的路）
                    if (s.E[i].Chasing) chased = Math.Max(chased, (s.E[i].M.Pos - s.E[i].ChaseFrom).Len);
                }
            }
            foreach (int i in squads) Assert.NotEqual(p, s.E[i].Target);
            // 原来的上限是“离一秒之后的位置不超过 SquadChaseDist + 6”：那个量把放弃之后回去拆堡垒走的路也算进去了，6 米是估的
            // （2026-12-11 直线行走的检查修正之后回去的路线变了，量到 24.04）。现在直接查规则：追击中离起追点的距离，上限是 SquadChaseDist 加一个找目标间隔的路程（18.9 米，原来是 24）
            Assert.True(far >= r.Pve.SquadChaseDist * 0.8f, "the squads hardly chased: " + far);
            // 追出范围是在“每次重新找目标之后”查的（每 UnitRetargetSec 一次），所以最多多走出一个找目标的间隔加一个 tick 的路
            float over = r.Units[r.Pve.NativeGrunt].Speed * (r.UnitRetargetSec + 1f / r.TickHz);
            Assert.True(chased <= r.Pve.SquadChaseDist + over, "a squad member chased " + chased + " m from where it started chasing; the limit is " + r.Pve.SquadChaseDist + " plus " + over);
            Assert.True(chased >= r.Pve.SquadChaseDist * 0.9f, "nobody chased close to the limit: " + chased);
        }

        /// <summary>八只同种怪物围着堡垒摆一圈，东北角的下层象限预先打掉一半；跑 25 秒后各自在拆哪一角（位 0 东、位 1 北）。</summary>
        const int NorthEast = 100;   // CornersAttacked 里代表“东北角那一栋外墙”的记号（别的外墙用它们自己的编号）
        static List<int> CornersAttacked(int civ, bool flyers)
        {
            var r = Quiet(Pve(Landform.Desert, civ));
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            s.E[s.FortBuildingEntity(s.Terrain.FortBuildingAt(true, true))].Shield *= 0.5f;
            var who = new List<int>();
            for (int k = 0; k < 8; k++)
            {
                float a = k * 0.785398f + 0.3f, d = t.FortHalf + 22f;
                who.Add(Native(s, flyers ? r.Pve.NativeFlyer : r.Pve.NativeGrunt, t.FortCentre.X + (float)Math.Cos(a) * d, t.FortCentre.Z + (float)Math.Sin(a) * d));
            }
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X, t.FortCentre.Z + 250f);      // 玩家远在一边：怪物没有可打的单位，只管拆堡垒
            for (int k = 0; k < 25 * r.TickHz; k++) s.Step();
            var corners = new List<int>();
            foreach (int i in who) if (s.E[i].SiegeBuilding >= 0) corners.Add(s.E[i].SiegeBuilding == t.FortBuildingAt(true, true) ? NorthEast : s.E[i].SiegeBuilding);
            return corners;
        }

        [Fact]
        public void LevelFourGoesForTheWeakestFortBuildingAndLevelFiveBringsTheFlyersAlong()
        {
            // 3 级：各拆各自最近的墙，四个角都有人
            var three = CornersAttacked(3, false);
            Assert.Equal(8, three.Count); Assert.Equal(4, new HashSet<int>(three).Count);
            // 4 级：地面怪物全去最薄弱的那一角；飞行怪物还是各打各的
            var four = CornersAttacked(4, false);
            Assert.Equal(8, four.Count); Assert.All(four, c => Assert.Equal(NorthEast, c));
            var fourAir = CornersAttacked(4, true);
            Assert.Equal(8, fourAir.Count); Assert.True(new HashSet<int>(fourAir).Count >= 3);
            // 5 级：飞行的与地面的打同一个目标（SPC-10）
            var fiveAir = CornersAttacked(5, true);
            Assert.Equal(8, fiveAir.Count); Assert.All(fiveAir, c => Assert.Equal(NorthEast, c));
            Assert.All(CornersAttacked(5, false), c => Assert.Equal(NorthEast, c));
        }

        [Fact]
        public void ElitesComeAsOneSquadOfThreeAtLevelFourAndTwoSquadsFromDifferentSidesAtLevelFive()
        {
            foreach (int civ in new[] { 3, 4, 5 })
            {
                var r = Quiet(Pve(Landform.Desert, civ));
                r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                Log log;
                var s = Start(r, out log);
                Run(s, 6);
                int want = civ == 5 ? 6 : civ == 4 ? 3 : 2, alive = 0;   // PVE-79：4 级起三只一队，5 级两队；PVE-102：1 至 3 级两只一队
                var where = new List<Vec2>();
                for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeElite) { alive++; where.Add(s.E[i].M.Pos); }
                if (civ == 5) Assert.True(Vec2.DistSq(where[0], where[3]) > 100f * 100f, "the two squads entered at the same place");
                if (civ >= 4) Assert.True(Vec2.DistSq(where[0], where[2]) < 30f * 30f, "one squad is scattered");
                Assert.Equal(want, alive); Assert.Equal(want, s.ElitesSpawned);
                Assert.Equal(want, log.Of(MatchEventType.PvePhase)[1].B);
            }
        }

        [Fact]
        public void ElitesGoForPlayersFirstThenTheWallsAndForRobotsOnlyWhenNoWallIsLeft()
        {
            // PVE-91
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            var c = s.Terrain.FortCentre;
            float out_ = s.Terrain.FortHalf + 25f;
            Put(s, p, c.X + out_ + 22f, c.Z); s.E[p].M.SafeLeft = 0;
            int robot = Robot(s, 0, c.X + out_ + 3f, c.Z);
            int elite = Native(s, MatchRuleSet.UnitNativeElite, c.X + out_, c.Z);
            Run(s, 0.5);
            Assert.Equal(p, s.E[elite].Target);                    // 机器人就在身边，玩家在 22 米外的视野里：打玩家
            // 玩家不在视野里：不理会身边的机器人，朝堡垒去拆墙
            Put(s, p, c.X, c.Z + 300f);
            float before = Vec2.DistSq(s.E[elite].M.Pos, c);
            Run(s, 3);
            Assert.NotEqual(robot, s.E[elite].Target); Assert.NotEqual(p, s.E[elite].Target);
            Assert.True(Vec2.DistSq(s.E[elite].M.Pos, c) < before, "the elite did not head for the fortress");
            // 墙都没了：才打机器人
            s.Terrain.SetFortBuildings(BuildingSet.None);
            Put(s, robot, s.E[elite].M.Pos.X + 3f, s.E[elite].M.Pos.Z);
            Run(s, 0.5);
            Assert.Equal(robot, s.E[elite].Target);
        }

        [Fact]
        public void TheSwarmIsSmallerForSmallerParties()
        {
            // PVE-84（占位）：单人 40%、2 人 60%、3 人 80%、4 人 100%
            var counts = new int[5];
            for (int party = 1; party <= 4; party++)
            {
                var r = Pve(Landform.Desert, 1, 1, party);
                r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.WormCycleSec = 1e6f;
                r.Units[MatchRuleSet.UnitNativeGrunt].MaxShield = 1e9f; r.Units[MatchRuleSet.UnitNativeFlyer].MaxShield = 1e9f;
                Log log;
                var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                Run(s, 40);
                counts[party] = s.MonstersAlive;
            }
            Assert.InRange(counts[1], (int)(counts[4] * 0.4f) - 3, (int)(counts[4] * 0.4f) + 3);
            Assert.True(counts[1] < counts[2] && counts[2] < counts[3] && counts[3] < counts[4]);
        }

        [Fact]
        public void TheChiefsShieldScalesWithThePartyAndElitesKeepTheirs()
        {
            // PVE-97：单位表里是四人的血量，人少则削弱。默认倍率都是 1（不变）；这里用数值覆盖给出倍率。精英血量不随人数变（PVE-100）
            float chief = MatchRuleSet.Create("pve-zone").Units[MatchRuleSet.UnitNativeBoss].MaxShield;
            for (int party = 1; party <= 4; party++)
            {
                var r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = 2, Party = party, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pve.BossShieldMul1=0.4", "Pve.BossShieldMul2=0.6", "Pve.BossShieldMul3=0.8", "Pve.BossEntryDist=60", GiantTuning } }));   // 后半段测部位门槛：首领用巨大化以后的
                r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                Log log;
                var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                Run(s, 6);
                int elite = -1;
                for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeElite) elite = i;
                Assert.Equal(EliteFull, s.MaxShieldOf(elite));
                Assert.True(Vec2.DistSq(s.E[elite].M.Pos, s.Terrain.FortCentre) > 150f * 150f, "elites still come from the edge");
                Run(s, 16);
                Assert.Equal(PvePhase.Boss, s.Phase);
                int boss = s.BossEntity, p = s.SlotEntity[0];
                float bossMul = new[] { 0f, 0.4f, 0.6f, 0.8f, 1f }[party];
                Assert.Equal(chief * bossMul, s.E[boss].Shield, 1);
                Assert.InRange(Math.Sqrt(Vec2.DistSq(s.E[boss].M.Pos, s.Terrain.FortCentre)), 20.0, 61.0);   // 首领在离堡垒 60 米处登场（PVE-101），之后朝堡垒走了一小段
                // 部位的破坏门槛跟着这一局的血量走：总血量的 6%
                float need = chief * bossMul * MatchRuleSet.PartBreakFraction;
                s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], need - 1f, 0, 0, MatchRuleSet.PartTail);
                Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartTail].Stage);
                s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], 2f, 0, 0, MatchRuleSet.PartTail);
                Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            }
        }

        [Fact]
        public void ElitesScaleWithThePartySquadsDoubleAtThreeAndFourAndEachSquadGainsOneAtTwoAndFour()
        {
            // PVE-82。文明 1 级（单人：1 队 2 只，PVE-102）与 5 级（单人：2 队各 3 只）
            foreach (int civ in new[] { 1, 5 })
                for (int party = 1; party <= 4; party++)
                {
                    var r = Quiet(Pve(Landform.Desert, civ, 1, party));
                    r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                    Log log;
                    var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                    Run(s, 6);
                    int squads = (civ == 5 ? 2 : 1) * (party >= 3 ? 2 : 1), per = (civ == 5 ? 3 : 2) + (party == 2 || party == 4 ? 1 : 0);
                    Assert.Equal(squads * per, s.ElitesSpawned);
                }
        }
    }
}
