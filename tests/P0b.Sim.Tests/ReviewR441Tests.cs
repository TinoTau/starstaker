// 代码审查 r420 至 r440（2026-12-18）后修的几条（V0.27.6 第八十九节，r441）：不限时的占领局里精英的位置循环用、打死守指挥室的首领不算赢、
// 不是地主的人离开时当场结清（TPL-R75 第 4 条“乙”）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Tests;
using Xunit;

namespace P0b.Sim.Tests
{
    public class ReviewR441Tests
    {
        // 审查 X2：有土著堡垒的占领局不限时，精英一波一波一直来，留的位置只够“首领登场前”的那几波；
        // 原来多出来的精英接着往后写，把守指挥室的首领、能源动物、土著建筑的实体盖掉（4 人局第 12 分钟）。现在位置循环用，没有空位的那几只不来
        [Fact]
        public void AnUntimedClaimKeepsItsChiefAndBuildingsHoweverManyEliteWavesCome()
        {
            var slot = ColonyWorld.FirstNative(); string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 4;
            // 把一局缩短：精英 30 秒一波，留的位置是 30 至 150 秒的 5 波；第 6 波（180 秒）起原来就写出界
            p.Tuning = new[] { "PlayersUnhurtForTest=true", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.MatchSec=240", "Pve.BossLastSec=60", "Pve.EliteEverySec=30" };
            var s = new Simulation(MatchRuleSet.Create(name, p));
            for (int k = 0; k < 4; k++) s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            s.Step();
            Assert.False(s.Rules.Pve.Timed);
            int boss = s.BossAt(0); Assert.True(s.Rules.Pve.IsBoss(s.E[boss].Unit));
            for (int t = 0; t < 4 * 60 * s.Rules.TickHz; t++) { s.E[s.PveShipEntity].Shield = 1e9f; s.Step(); }
            Assert.False(s.Ended);
            Assert.True(s.ElitesSpawned > 0);
            Assert.True(s.Rules.Pve.IsBoss(s.E[boss].Unit)); Assert.True(s.E[boss].Posted);   // 首领还是首领、还守着岗位
            for (int b = 0; b < s.Terrain.FortBuildings; b++) Assert.Equal(EntityKind.Structure, s.E[s.FortBuildingEntity(b)].Kind);   // 建筑还是建筑
            for (int e = 0; e < s.Count; e++) if (s.E[e].Alive && s.E[e].Unit == s.Rules.Pve.NativeElite) Assert.True(e < boss || (e >= s.GarrisonFirst && e < s.GarrisonFirst + s.GarrisonCount), "an elite sits in entity " + e + ": not an elite slot, not the garrison");   // 驻军里本来就有精英
        }

        // 第六十五节第 4 条（用户 TPL-R57 确认）：有土著堡垒的占领局里打死守指挥室的首领不算赢，要拿下土著堡垒
        [Fact]
        public void KillingTheChiefWhoGuardsTheCommandRoomDoesNotWinTheClaim()
        {
            var s = NativeGarrisonTests.Claim(out int a, "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Pve.Boss.GrowAt=0");
            int boss = s.BossAt(0); Assert.True(s.E[boss].Alive);
            s.Damage(-1, s.Rules.Pve.Defenders, 0, boss, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            for (int k = 0; k < s.Rules.TickHz; k++) s.Step();
            Assert.False(s.E[boss].Alive);
            Assert.False(s.Ended); Assert.NotEqual(PvePhase.Won, s.Phase);
        }

        // TPL-R75 第 4 条（“只有地主的仓库需要在对战中冻结，其他人就是进进出出而已”，选“乙”）：不是地主的人离开时，这一局花的和背包一起当场结清，仓库随即放开；
        // 登记占领的人（这一局的地主）花的不在离开时结，仓库押着等打完
        [Fact]
        public void SomeoneWhoIsNotTheLandlordSettlesWhatTheySpentOnLeavingAndIsReleasedAtOnce()
        {
            var room = FortBuildNetTests.Open(30, 0, new ZoneId(0, 4)); var released = new List<string>();
            room.Host.WarehouseRelease = k => released.Add(k);
            var a = room.Connect(FortBuildNetTests.Me, out int ida); var b = room.Connect(FortBuildNetTests.Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim; int hide = MatchRuleSet.MatHide;
            sim.BuildSpentOf[sim.SlotOf[b.Core.Entity]][hide] = 3; sim.BuildSpentOf[sim.SlotOf[a.Core.Entity]][hide] = 4;   // 两个人各花了一点
            room.Host.Disconnect(idb); room.Run(0.2);
            var left = room.Left[room.Left.Count - 1];
            Assert.Equal(FortBuildNetTests.Other, left.Player); Assert.NotNull(left.Spent); Assert.Equal(3, left.Spent[hide]);   // 队友：离开时就结
            Assert.Equal(new[] { FortBuildNetTests.Other }, released.ToArray());                                                  // 仓库当场放开
            room.Host.Disconnect(ida); room.Run(0.2);
            left = room.Left[room.Left.Count - 1];
            Assert.Equal(FortBuildNetTests.Me, left.Player); Assert.Null(left.Spent);                                             // 地主：离开时只带走背包，花的等打完
            Assert.Equal(new[] { FortBuildNetTests.Other }, released.ToArray());                                                  // 仓库还押着
        }

        // 审查第三节“席位换人后退款记错人”里车的那一半（原来只有机器人有测试）：造车的人走了、席位换了人，他那台车被挤掉时退进产区主人的仓库（TPL-R47），不退给新来的人
        [Fact]
        public void AfterTheSeatChangesHandsAScrappedCarIsRefundedToTheLandlordNotTheNewcomer()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Vehicles.BuildSlots=1" } });
            var s = new Simulation(r);
            int buggy = r.AddVehicleUnit(Vehicles.Blueprint("buggy")); var cost = r.VehicleCost(Vehicles.Blueprint("buggy"));
            var stock = new int[r.Materials.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = cost[m] * 10;
            int a = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            s.SetWarehouse(a, stock);
            Assert.True(s.BuildVehicle(a, buggy) >= 0);
            int seat = s.SlotOf[a];
            s.LeavePlayer(a); s.Step();
            int b = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            Assert.Equal(seat, s.SlotOf[b]);   // 新来的人坐进了同一个席位
            s.SetWarehouse(b, stock);
            Assert.True(s.BuildVehicle(b, buggy) >= 0);   // 上限 1 台：挤掉走了的人那台
            Assert.Equal(1, s.ZoneCarCount());
            Assert.Equal(cost, s.LandlordRefund);   // 退进产区主人的仓库
            for (int m = 0; m < cost.Length; m++) Assert.Equal(stock[m] - cost[m], s.BuildFundsOf(seat)[m]);   // 新来的人只花了自己这一台的钱，没有白拿退款
        }

        // 审查第三节“放、拆一栋后按栋记的状态编号错位”里“正在渗透哪一栋”那一条（FortCarry 的 Remap，原来没有测试）：拆掉前面的一栋，编号往前挪一位，记着的跟着挪
        [Fact]
        public void WhichBuildingAPlayerIsInfiltratingFollowsTheBuildingWhenTheNumbersShift()
        {
            var s = NativeClaimTests.Claim(out int a);
            int q = s.SlotOf[a]; Assert.True(s.InfiltrateAt.Length > q);
            var piece = FortBuildTests.Piece(s, true);
            var at1 = FortBuildTests.Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at1.X, at1.Z, 0, out int[] p1));
            var at2 = FortBuildTests.Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at2.X, at2.Z, 0, out int[] p2));
            int n = s.Terrain.FortBuildings;
            s.InfiltrateAt[q] = n - 1;                       // 记着的是后放的那一栋
            Assert.Null(s.RemoveBuilding(a, n - 2, out int[] back));   // 拆掉先放的那一栋
            Assert.Equal(n - 2, s.InfiltrateAt[q]);          // 后放的那一栋现在是 n-2
            s.InfiltrateAt[q] = n - 2;
            Assert.Null(s.RemoveBuilding(a, n - 2, out back));         // 再把它拆掉：记着的变成“没有”
            Assert.Equal(-1, s.InfiltrateAt[q]);
        }
    }
}
