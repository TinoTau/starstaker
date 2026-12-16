// PveMatchTests 的第 6 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EveryFacilityIsABuildingOfItsOwnAndTheFortressHealthIsSharedAmongAllBuildings、NativesTearDownEveryWallBeforeTheyTouchAFacility、TheMatchIsLostOnlyWhenEveryBuildingIncludingFacilitiesIsDestroyed、AnUnknownFortressLayoutIsRejected、PowerSim、Built、TurretFires、WithItsEnergyFacilityRunningEveryWallWeaponAndTheWorkshopIsPowered、DestroyingTheEnergyFacilityCutsPowerToTheWallWeaponsAndTheWorkshop、DestroyingTheWorkshopStopsRobotProductionButNotTheWallWeapons……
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
        // ARC-R39（用户 2026-12-12 00:22）：“功能设施每个都是独立一栋”；ARC-R44：“围墙血量也是按堡垒用生命值除以总建筑数量来平均分配的，
        // 也就是说玩家在产区里的建筑越多，每个围墙的血量就越低”；ARC-R46：建筑总数把外墙与功能设施合在一起数
        [Fact]
        public void EveryFacilityIsABuildingOfItsOwnAndTheFortressHealthIsSharedAmongAllBuildings()
        {
            var r = Quiet(PveWithFacilities(1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Assert.Equal(7, t.FortBuildings); Assert.Equal(BuildingSet.First(7), t.FortBuildingMask);
            var fac = Facilities(t);
            Assert.Equal(3, fac.Count);                                   // 贴在一起的两座也各算一栋
            float each = r.Pve.FortHealth / 7f;
            Assert.Equal(each, r.Units[MatchRuleSet.UnitFortBuilding].MaxShield);
            Assert.True(each < r.Pve.FortHealth / 4f);                    // 建筑多了（七栋对只有四栋外墙的），每栋外墙的耐久就低了
            for (int b = 0; b < 7; b++) Assert.Equal(each, s.E[s.FortBuildingEntity(b)].Shield);
            // 现有玩法的堡垒是八栋（四栋外墙 + 能源设施 + 机器人车间 + 指挥室 ARC-R352 + 载具车间 ARC-R385）
            Assert.Equal(8, new Simulation(Quiet(Pve(Landform.Desert, 1))).Terrain.FortBuildings);
            // 设施和外墙一样挡路；被打成废墟之后不挡（ARC-R41）
            var u = t.Fort.Units[fac[0]];
            float midZ = (u.Min.Z + u.Max.Z) * 0.5f;
            var west = new Vec2(u.Min.X - 2f, midZ); var east = new Vec2(u.Max.X + 2f, midZ);
            Assert.False(t.WalkClear(0, west, east));
            Raze(s, fac[0]);
            Assert.False(t.FortBuildingAlive(fac[0])); Assert.True(t.WalkClear(0, west, east));
            Assert.False(s.Ended);
        }

        // ARC-R43（用户 2026-12-12 00:22）：“机器人和土著单位还是优先攻击外墙的，直到拆完外墙才会开始攻击功能设施”；
        // ARC-R46：有门、有缺口也先把外墙全部拆完
        [Theory]
        [InlineData(1)]
        [InlineData(4)]   // 4 级文明起集中打“最薄弱的一栋”：最薄弱的也只在外墙里挑，直到外墙拆完
        public void NativesTearDownEveryWallBeforeTheyTouchAFacility(int civ)
        {
            var r = Quiet(PveWithFacilities(civ));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            var fac = Facilities(t);
            float each = r.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X + 15f, t.FortCentre.Z + t.FortHalf + 30f);   // 玩家站到北墙外面远处：土著看不见他，只会去拆堡垒
            // 六只小怪已经在堡垒里面，就站在西南那座设施旁边：离设施 2 米，离最近的外墙 10 米以上
            var u = t.Fort.Units[fac[0]];
            for (int k = 0; k < 6; k++) Native(s, r.Pve.NativeGrunt, u.Min.X + k * 0.8f, u.Max.Z + 2f + (k % 2) * 1.2f);
            // 让那座设施成为全堡垒耐久最少的一栋：集中打最薄弱一栋的文明也不该去打它
            s.Damage(-1, -1, 0, s.FortBuildingEntity(fac[0]), W(s, MatchRuleSet.WeaponEnvironment), each * 0.5f, 0, 0, -1);
            float wounded = s.E[s.FortBuildingEntity(fac[0])].Shield;
            for (int tick = 0; tick < 25 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            Assert.Equal(wounded, s.E[s.FortBuildingEntity(fac[0])].Shield);                       // 外墙还在：设施一下都没挨
            Assert.Equal(each, s.E[s.FortBuildingEntity(fac[1])].Shield); Assert.Equal(each, s.E[s.FortBuildingEntity(fac[2])].Shield);
            float walls = 0f;
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) walls += s.E[s.FortBuildingEntity(b)].Shield;
            Assert.True(walls < 4f * each, "the natives next to a facility went and attacked the walls instead");
            // 外墙全部拆完：这才开始打设施
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) Raze(s, b);
            Assert.False(s.Ended);                                                                // 还有设施：对局没有输（ARC-R46）
            for (int tick = 0; tick < 25 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            float left = 0f; foreach (int b in fac) left += s.E[s.FortBuildingEntity(b)].Shield;
            Assert.True(left < wounded + 2f * each, "with every wall gone the natives attack the facilities");
        }

        // ARC-R46：现有 PvE 的失败条件是堡垒的全部建筑被摧毁。外墙上的占位炮台跟着外墙没了；功能设施没有武器
        [Fact]
        public void TheMatchIsLostOnlyWhenEveryBuildingIncludingFacilitiesIsDestroyed()
        {
            var r = Quiet(PveWithFacilities(1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            var fac = Facilities(t);
            int p = s.SlotEntity[0];
            for (int tick = 0; tick < 5; tick++) s.Step();
            Assert.True(s.MatchRunning);
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) Raze(s, b);
            Assert.True(s.MatchRunning); Assert.Equal(4, s.FortBuildingsLost);
            // 外墙没了之后，站在设施旁边的敌人不会挨炮台打
            Put(s, p, t.FortCentre.X + 15f, t.FortCentre.Z + t.FortHalf + 30f);
            var u = t.Fort.Units[fac[0]];
            int m = Native(s, r.Pve.NativeElite, u.Min.X - 2f, u.Min.Z - 2f, true);
            for (int tick = 0; tick < 5 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            Assert.Equal(EliteFull, s.E[m].Shield);
            Raze(s, fac[0]); Raze(s, fac[1]);
            Assert.True(s.MatchRunning);
            Raze(s, fac[2]);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(7, s.FortBuildingsLost); Assert.True(t.FortBuildingMask.IsEmpty);
        }

        [Fact]
        public void AnUnknownFortressLayoutIsRejected()
        {
            var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = 1, Party = 1,
                Tuning = new[] { "Pve.Fort.Layout=castle" } }));
            Assert.Contains("castle", ex.Message);
        }

        // ------------------------------------------------------------------ 设施状态与供电（统一架构 A3 第二步）
        // ARC-06：每栋建筑只回答“现在工作吗”，不工作的原因是并列的标记（被毁、断电、被渗透）。
        // 用户 2026-12-12 06:57：堡垒里一座能源设施（固定发电量，占位）、一座机器人车间；断电先后 …> 外墙武器 > 机器人车间 > 其他；
        // 炮台保持占位，只是耗电、缺电就停。GDD-06-R015.4：车间能源不足时停止生产，恢复供能后继续。

        const int EnergyB = 4, WorkshopB = 5;   // 现有堡垒的蓝图里，四栋外墙之后是能源设施、车间

        static Simulation PowerSim(out MatchRuleSet r, params string[] tuning)
        {
            r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning }));
            r.Pods.ProduceEverySec = 2f;        // Quiet 把车间关了；这里要看它开工、停工
            r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
            r.Pve.Fort.WeaponsFire = true;   // Quiet 把堡垒的攻击组件也关了；这里要看它开火、停火
            Log log;
            var s = Start(r, out log);
            Assert.Equal(FacilityKind.Energy, s.Terrain.Fort.Units[EnergyB].Kind); Assert.Equal(FacilityKind.Workshop, s.Terrain.Fort.Units[WorkshopB].Kind);
            Run(s, 0.2);
            return s;
        }

        /// <summary>车间这段时间里造了几台（待发的加上已经发出去的）。</summary>
        static int Built(Simulation s)
        {
            int n = s.Pods[0].Waiting;
            for (int i = s.Pods[0].First; i < s.Pods[0].First + s.Rules.Pods.TotalUnits; i++) if (s.E[i].Alive) n++;
            return n;
        }

        /// <summary>这栋外墙墙角上的攻击组件此刻会不会开火：在激光炮的射程里放一只不动的飞行怪物，看它掉不掉护盾。</summary>
        static bool TurretFires(Simulation s, int wall)
        {
            var tw = s.Rules.Weapons[MatchRuleSet.WeaponVehicleLaser];   // 墙角上的激光炮（ARC-R298）：在它的射程里放靶子
            Vec2 corner = s.Terrain.FortBuildingCorner(wall, 0f); Vec2 dir = (corner - s.Terrain.FortCentre).Normalized;
            int m = Native(s, s.Rules.Pve.NativeFlyer, corner.X + dir.X * (tw.Range - 5f), corner.Z + dir.Z * (tw.Range - 5f), true);
            float full = s.E[m].Shield;
            Run(s, 1.25);   // 原来占位炮台的 0.5 秒冷却 × 2.5：激光炮轮到就打，等这么久足够；时长不变，后面数车间造了几台的测试不受影响
            bool hit = s.E[m].Shield < full || !s.E[m].Alive;
            s.E[m].Alive = false; s.E[m].Deployed = false;
            return hit;
        }

        [Fact]
        public void WithItsEnergyFacilityRunningEveryWallWeaponAndTheWorkshopIsPowered()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            Assert.Equal(200f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);   // 四栋外墙上的攻击组件各 15、车间 40；发电 200（ARC-R279、R298）
            for (int b = 0; b < 6; b++) Assert.True(s.FortBuildingWorking(b));
            Assert.True(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
            int before = Built(s);
            Run(s, 6.2);
            Assert.Equal(before + 3, Built(s));                                      // 每 2 秒一台
        }

        // ARC-R09（用户 2026-12-11 22:14）：“功能设施的外部被破坏以后里面的功能一起停摆”
        [Fact]
        public void DestroyingTheEnergyFacilityCutsPowerToTheWallWeaponsAndTheWorkshop()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int built = Built(s);
            Raze(s, EnergyB);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            Assert.Equal(BuildingDown.Destroyed, s.FortDown[EnergyB]);
            for (int b = 0; b < 4; b++) Assert.Equal(BuildingDown.Unpowered, s.FortDown[b]);
            Assert.Equal(BuildingDown.Unpowered, s.FortDown[WorkshopB]);
            Assert.False(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
            Run(s, 10);
            Assert.Equal(built, Built(s));                                           // 停产
            Assert.False(s.Ended);                                                   // 没了电不等于输
        }

        [Fact]
        public void DestroyingTheWorkshopStopsRobotProductionButNotTheWallWeapons()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int built = Built(s);
            Raze(s, WorkshopB);
            Assert.Equal(200f, s.PowerSupply); Assert.Equal(60f, s.PowerDemand);     // 废墟不耗电；发电 200（ARC-R279）
            Run(s, 10);
            Assert.Equal(built, Built(s));
            Assert.True(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
        }

        // 用户 2026-12-12 06:57：断电先后 “…> 外墙武器 > 机器人车间 > 其他”。先后是严格的：给到第一栋不够的为止，排在后面的不会越过它拿到电
        [Theory]
        [InlineData(100f, 4, true)]
        [InlineData(99f, 4, false)]     // 差一点：先保四座炮台（60），车间（40）断开
        [InlineData(60f, 4, false)]
        [InlineData(59f, 3, false)]     // 炮台也不够了：按建筑编号保前三座
        [InlineData(55f, 3, false)]     // 剩下的 10 不够第四座炮台，也不会拿去给车间
        [InlineData(15f, 1, false)]
        [InlineData(0f, 0, false)]
        public void WhenPowerIsShortWallWeaponsAreKeptBeforeTheWorkshop(float output, int turretsOn, bool workshopOn)
        {
            MatchRuleSet r;
            var s = PowerSim(out r, "Pve.Fort.EnergyOutput=" + output.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(output, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            for (int b = 0; b < 4; b++) Assert.Equal(b < turretsOn, s.FortBuildingWorking(b));
            Assert.Equal(workshopOn, s.FortBuildingWorking(WorkshopB));
            Assert.True(s.FortBuildingWorking(EnergyB));
            // PowerClass 的次序就是裁定的次序（ARC-R38 加上 06:57 这一条）
            Assert.True(PowerClass.Portal < PowerClass.Hover && PowerClass.Hover < PowerClass.Move && PowerClass.Move < PowerClass.WallWeapon
                && PowerClass.WallWeapon < PowerClass.Workshop && PowerClass.Workshop < PowerClass.Other);
        }

        // GDD-06-R015.4：“车间能源不足时停止生产/补充PvE机器人，恢复供能后继续”
        [Fact]
        public void TheWorkshopPausesWithoutPowerAndCarriesOnFromWhereItStoppedWhenPowerReturns()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            Run(s, 1.0);                                   // 第一台造到一半多
            int built = Built(s);
            r.Pve.Fort.EnergyOutput = 60f;                 // 发电量掉到只够炮台（测试里直接改规则；玩法里是能源设施被渗透、以后是动物跑了）
            Run(s, 20);
            Assert.Equal(BuildingDown.Unpowered, s.FortDown[WorkshopB]);
            Assert.Equal(built, Built(s));
            r.Pve.Fort.EnergyOutput = 100f;
            Run(s, 1.1);                                   // 停电前已经造了约 1.2 秒，恢复后再有约 0.8 秒就出第一台
            Assert.Equal(built + 1, Built(s));
            Run(s, 2.0);
            Assert.Equal(built + 2, Built(s));
        }

        // ARC-R07（用户 2026-12-11 22:05）：“外墙武器全部停摆，这个停摆与能源分配无关，甚至仍然会消耗能源”；
        // ARC-R11（22:14）：“功能设施建筑被渗透以后确实应该停止机器人生产，停止设施功能，以及能源供应（能源设施）……可以被分别渗透，被分别停摆”；
        // ARC-R12：“停摆是无限持续的”。渗透的玩法在 A5，这里只查状态的后果
        [Fact]
        public void AnInfiltratedBuildingStopsWorkingForTheRestOfTheMatch()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int se = s.Terrain.FortBuildingAt(true, false), ne = s.Terrain.FortBuildingAt(true, true);
            // 一栋外墙被渗透：它的炮台停摆，电照样占着；别的外墙不受影响；外墙本身还立着、照样挡路
            s.InfiltrateFortBuilding(se);
            Assert.Equal(BuildingDown.Infiltrated, s.FortDown[se]);
            Assert.Equal(100f, s.PowerDemand);
            Assert.False(TurretFires(s, se)); Assert.True(TurretFires(s, ne));
            Assert.True(s.Terrain.FortBuildingAlive(se));
            Assert.Equal(WallFull, s.E[s.FortBuildingEntity(se)].Shield);            // 渗透不扣耐久（ARC-R08）
            // 车间被渗透：停产，电照样占着（ARC-R56，用户 2026-12-12 07:29：“被渗透的功能设施也占电，渗透的意思是仍在运行但是不会产出结果”）
            int built = Built(s);
            s.InfiltrateFortBuilding(WorkshopB);
            Assert.Equal(100f, s.PowerDemand);
            Run(s, 10);
            Assert.Equal(built, Built(s));
            // 能源设施被渗透：完全不发电（ARC-R56），剩下的炮台全部断电
            s.InfiltrateFortBuilding(EnergyB);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            Assert.False(TurretFires(s, ne));
            Assert.Equal(BuildingDown.Infiltrated | BuildingDown.Unpowered, s.FortDown[se]);
            // 无限持续
            Run(s, 60);
            Assert.Equal(0f, s.PowerSupply); Assert.False(s.FortBuildingWorking(WorkshopB)); Assert.False(s.FortBuildingWorking(se));
            // 被毁的建筑不能再被渗透（ARC-R03）
            Raze(s, ne);
            Assert.Throws<InvalidOperationException>(() => s.InfiltrateFortBuilding(ne));
        }

        // 只有方墙的布局没有能源设施也没有车间：炮台不工作、不生产机器人（没有另一条“没有设施就照旧”的路）
        [Fact]
        public void AFortressWithoutAnEnergyFacilityOrAWorkshopHasNoTurretFireAndNoRobots()
        {
            MatchRuleSet r;
            r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=walls" } }));
            r.Pods.ProduceEverySec = 2f; r.Pve.Fort.WeaponsFire = true;
            Log log;
            var s = Start(r, out log);
            Run(s, 10);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(60f, s.PowerDemand);
            Assert.Equal(0, Built(s));
            Assert.False(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
        }

        // ------------------------------------------------------------------ 从外面闯进内部世界（ARC-R203 第 2 步的模拟那一半；ARC-R03、R12、R13、R210、R212、R214）

        static Simulation InfiltrationSim(InfiltrationMode mode, out Log log, out int me)
        {
            var r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f }));
            r.Infiltration.Mode = mode;
            var s = Start(r, out log);
            me = s.SlotEntity[0];
            Run(s, 0.2);
            return s;
        }

        static void StandAt(Simulation s, int e, Vec2 p) { Put(s, e, p.X, p.Z); }

        // ARC-R210（用户 2026-12-13 15:46）：“外墙上会给一个入口……玩家走到附近时头上会出现一个饼图进行倒计时，等待5秒以后进入内部世界”
        [Fact]
        public void StandingFiveSecondsAtAnEntranceTakesYouIntoThatBuildingsInnerWorld()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            int n = s.Terrain.FortBuildings;
            Assert.Equal(8, s.FortEntrance.Length);
            Assert.Equal(FacilityKind.Command, s.Terrain.Fort.Units[6].Kind); Assert.False(s.EntranceOpen(6));   // 指挥室不挂关卡、没有渗透用的入口（ARC-R354）
            // 其余每栋都挂了关卡、都开着；外墙的入口在围墙外面，三座设施（能源设施、机器人车间、载具车间）的入口在院子里、在设施外面
            for (int b = 0; b < n; b++)
            {
                if (b == 6) continue;
                Assert.True(s.EntranceOpen(b));
                var u = s.Terrain.Fort.Units[b]; var e = s.FortEntrance[b];
                Assert.False(e.X >= u.Min.X && e.X <= u.Max.X && e.Z >= u.Min.Z && e.Z <= u.Max.Z);
                float far = Math.Max(Math.Abs(e.X - s.Terrain.FortCentre.X), Math.Abs(e.Z - s.Terrain.FortCentre.Z));
                if (u.Class == PartClass.Wall) Assert.True(far > s.Rules.Pve.Fort.HalfSize); else Assert.True(far < s.Rules.Pve.Fort.HalfSize - s.Rules.Pve.Fort.WallThickness);
            }
            int b0 = 4;   // 能源设施
            StandAt(s, me, s.FortEntrance[b0]);
            Run(s, 2.5);
            Assert.False(s.IsAway(me));
            Assert.InRange(s.InfiltrateProgress01(0), 0.45f, 0.55f);   // 饼图走了一半
            // 走开：清零；回来重新数
            StandAt(s, me, s.FortEntrance[b0] + new Vec2(s.Rules.Infiltration.EntranceRadius + 1f, 0f));
            Run(s, 0.1);
            Assert.Equal(0f, s.InfiltrateProgress01(0));
            StandAt(s, me, s.FortEntrance[b0]);
            Run(s, 4.9);
            Assert.False(s.IsAway(me)); Assert.Equal(0, log.Count(MatchEventType.InnerEnter));
            Run(s, 0.2);
            Assert.True(s.IsAway(me)); Assert.Equal(b0, s.InnerAway[0]);
            var ev = log.Of(MatchEventType.InnerEnter);
            Assert.Single(ev); Assert.Equal(me, ev[0].A); Assert.Equal(b0, ev[0].B);
        }

        // ARC-R212：“玩家进入内部世界后身体留在原地，但不能攻击”；ARC-R214（15:58）：“玩家就在外部的身体变成半透明，无法被攻击”
        [Fact]
        public void TheBodyLeftOutsideStaysPutCannotAttackAndCannotBeHurtOrTargeted()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            StandAt(s, me, s.FortEntrance[0]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            var at = s.E[me].M.Pos; float shield = s.E[me].Shield;
            // 按着往前走、按着攻击：不动，也打不出去
            for (int k = 0; k < 30; k++) { s.SubmitInput(me, InputCmd.From(new Vec2(1f, 0f), 0f, 1), seq++, 0, -1f); s.Step(); }
            Assert.True(Vec2.DistSq(at, s.E[me].M.Pos) < 1e-4f);
            Assert.Equal(0, log.Count(MatchEventType.Hit));
            // 什么伤害都不算；土著那一方看不见他（不会把他当目标），自己一方看得见
            s.Damage(-1, s.Rules.WildFaction, 0, me, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.True(s.E[me].Alive); Assert.Equal(shield, s.E[me].Shield);
            Run(s, 0.2);
            Assert.False(s.Vis[s.Rules.WildFaction][me]);
            Assert.True(s.Vis[s.E[me].Faction][me]);
        }

        // ARC-R212：“出来时回到入口处”；ARC-R07、R12：PvE 剧情模式里通关就渗透那一栋，一次性，被渗透过的不能再进
        [Fact]
        public void ComingOutAfterTheStopButtonInfiltratesTheBuildingOnceAndClosesItsEntrance()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            int b = s.Terrain.FortBuildingAt(true, false);
            StandAt(s, me, s.FortEntrance[b]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.E[me].M.Pos = s.FortEntrance[b] + new Vec2(1f, 1f);   // 外面的身体就算被挪了一点，出来也回到入口
            s.ReturnFromInner(me, true);
            Assert.False(s.IsAway(me));
            Assert.True(Vec2.DistSq(s.FortEntrance[b], s.E[me].M.Pos) < 1e-6f);
            Assert.True((s.FortDown[b] & BuildingDown.Infiltrated) != 0);
            Assert.False(s.EntranceOpen(b));
            var ret = log.Of(MatchEventType.InnerReturn);
            Assert.Single(ret); Assert.Equal(b, ret[0].B); Assert.Equal(1, ret[0].C);
            // 站在已经被渗透的那栋入口旁边：不再倒计时
            Run(s, 6);
            Assert.False(s.IsAway(me)); Assert.Equal(1, log.Count(MatchEventType.InnerEnter));
            // 另一栋：进去了但没通关就出来（右上角离开），不渗透，入口还开着；不在里面的人调它是错
            int b2 = s.Terrain.FortBuildingAt(false, true);
            StandAt(s, me, s.FortEntrance[b2]);
            Run(s, 5.2);
            s.ReturnFromInner(me, false);
            Assert.Equal(BuildingDown.None, s.FortDown[b2] & BuildingDown.Infiltrated);
            Assert.True(s.EntranceOpen(b2));
            // 出来就站在入口上：不马上又被送回去（2026-12-13 Unity 里遇到），要先走出那一圈再回来才重新倒计时
            Run(s, 6);
            Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(0));
            StandAt(s, me, s.FortEntrance[b2] + new Vec2(s.Rules.Infiltration.EntranceRadius + 1f, 0f));
            Run(s, 0.1);
            StandAt(s, me, s.FortEntrance[b2]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.ReturnFromInner(me, false);
            Assert.Throws<InvalidOperationException>(() => s.ReturnFromInner(me, true));
        }

        // ARC-R13：游历里的安保测试不造成停摆；ARC-R03：建筑被打成废墟以后内部世界不再允许进入
        [Fact]
        public void ASecurityTestNeverShutsABuildingDownAndARuinHasNoEntrance()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.SecurityTest, out log, out me);
            StandAt(s, me, s.FortEntrance[5]);
            Run(s, 5.2);
            s.ReturnFromInner(me, true);
            Assert.Equal(BuildingDown.None, s.FortDown[5] & BuildingDown.Infiltrated);
            Assert.True(s.EntranceOpen(5));
            Assert.Equal(0, log.Of(MatchEventType.InnerReturn)[0].C);
            int w = s.Terrain.FortBuildingAt(true, true);
            Raze(s, w);
            Assert.False(s.EntranceOpen(w));
            StandAt(s, me, s.FortEntrance[w]);
            Run(s, 6);
            Assert.False(s.IsAway(me));
        }

        // ARC-R212：现有的守堡垒 PvE（以及 PvP）不开放入口；规则集不开就没有入口、没有饼图，快照也不多写
        [Fact]
        public void WithoutInfiltrationThereAreNoEntrancesAndTheSnapshotCarriesNothingExtra()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.None, out log, out me);
            Assert.Empty(s.FortEntrance); Assert.False(s.EntranceOpen(0)); Assert.False(s.IsAway(me));
            Assert.Equal(InfiltrationMode.None, MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }).Infiltration.Mode);
            Assert.Equal(InfiltrationMode.None, MatchRuleSet.Station().Infiltration.Mode);
            // 开着的时候：快照多一段，一人一行（饼图几成、在哪一栋里面），读回来对得上
            var s2 = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            StandAt(s2, me, s2.FortEntrance[1]);
            Run(s2, 2.5);
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s2, me, s2.E[me].Faction, null);
            var rd = new R(w.B, 0, w.N); rd.U8();
            var h = Proto.ReadSnapshotHeader(ref rd, false, true, true);   // v83：有堡垒的局快照头里多了门的位掩码（ARC-R305）
            Assert.Single(h.InfEntity); Assert.Equal(me, h.InfEntity[0]); Assert.Equal(-1, h.InfBuilding[0]); Assert.InRange(h.InfProgress[0], 0.45f, 0.55f);
            Run(s2, 2.7);
            w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s2, me, s2.E[me].Faction, null);
            rd = new R(w.B, 0, w.N); rd.U8();
            h = Proto.ReadSnapshotHeader(ref rd, false, true, true);
            Assert.Equal(1, h.InfBuilding[0]); Assert.Equal(0f, h.InfProgress[0]);
        }
    }
}
