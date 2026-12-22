// 产区管理（STN-R67）：面板上的数（ZoneSummary）——文明等级、外墙几段设施几座、耐久、全修好要多少、哪种素材不够、发电用电、还缺什么；
// 空间站银行里单独的产区管理柜台（STN-R67.2）。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using Room = P0b.Sim.Tests.FortBuildNetTests.Room;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class ZoneManageTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static readonly Terrain Ground = ZoneFort.Ground(R);

        /// <summary>落在产区里的一座：一段墙、一座能源设施、一座机器人车间、指挥室（withCommand）。</summary>
        static ZoneState Zone(bool withCommand = true)
        {
            var e = new VehicleEditor(true) { Name = "managed" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("robot workshop"), 10f, 0f, 0f, 0f, 0f);
            if (withCommand) e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);
            Vec2 s = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(s.X), (float)Math.Round(s.Z) + 30f, 0, true, R, Ground);
            Assert.True(placed.Result != null, string.Join("; ", placed.Problems));
            return new ZoneState { Landform = R.Landform, Seed = R.TerrainSeed, Materials = new int[R.Materials.Length], RepairOwed = new float[R.Materials.Length], Layout = placed.Result, Slot = new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57) };
        }

        [Fact]
        public void TheSummaryCountsBuildingsAndPowerTheSameWayTheFortressCheckDoes()
        {
            var z = Zone(); var s = ZoneSummary.Of(z, R);
            var spec = FortSpec.Of(z.Layout, R, null, true);
            Assert.True(s.Built); Assert.Equal(z.Layout.Parts.Length, s.Parts);
            Assert.Equal(1, s.Walls); Assert.Equal(3, s.Facilities);
            Assert.Equal(R.Pve.Fort.EnergyOutput, s.Supply); Assert.Equal(spec.Demand, s.Demand); Assert.True(s.Demand > 0f);
            Assert.Empty(s.Missing); Assert.False(s.Damaged); Assert.Equal(1f, s.Health01);
            Assert.All(s.Need, n => Assert.Equal(0f, n)); Assert.All(s.Short, b => Assert.False(b));
            // 文明等级是星球定的（STN-R54）：土卫二 5 级（TPL-R05）
            Assert.True(z.Slot.Valid); Assert.Equal(ColonyWorld.CivLevelOf(z.Slot), s.Civ); Assert.Equal(5, s.Civ);
        }

        [Fact]
        public void DamageShowsAsHealthTheRepairBillAndWhichMaterialsTheWarehouseLacks()
        {
            var z = Zone();
            z.Health = Enumerable.Repeat(1f, z.Layout.Parts.Length).ToArray();
            z.Health[0] = 0.5f;   // 那段墙坏了一半
            var s = ZoneSummary.Of(z, R);
            Assert.True(s.Damaged); Assert.Equal((z.Layout.Parts.Length - 0.5f) / z.Layout.Parts.Length, s.Health01, 5);
            var need = ZoneRepair.Need(z.Layout, z.Health, R);
            Assert.Equal(need, s.Need);
            int wallMat = R.Pve.Fort.CostWallMaterial;
            Assert.True(s.Need[wallMat] > 0f);
            for (int m = 0; m < s.Short.Length; m++) Assert.Equal(m == wallMat, s.Short[m]);   // 仓库是空的：只有修墙要的那一种不够
            // 仓库里够了就不缺；维修账上还没结的零头也要扣掉（ARC-R335）
            z.Materials[wallMat] = (int)Math.Ceiling(s.Need[wallMat]);
            Assert.False(ZoneSummary.Of(z, R).Short[wallMat]);
            z.RepairOwed[wallMat] = z.Materials[wallMat];
            Assert.True(ZoneSummary.Of(z, R).Short[wallMat]);
        }

        [Fact]
        public void AnEmptyZoneAndAZoneMissingItsCommandRoomSaySo()
        {
            var empty = new ZoneState { Landform = R.Landform, Seed = R.TerrainSeed, Materials = new int[R.Materials.Length], Layout = new Blueprint { Name = "none", Parts = new BlueprintPart[0] } };
            var s = ZoneSummary.Of(empty, R);
            Assert.False(s.Built); Assert.Equal(0, s.Civ); Assert.Equal(0, s.Walls + s.Facilities); Assert.Equal(0f, s.Supply);
            var lacking = ZoneSummary.Of(Zone(false), R);
            Assert.Contains(FortSpec.NeedsCommandRoom, lacking.Missing);
        }

        // STN-R67.2“在银行，单独一个柜台”：银行里有且只有一张产区管理柜台，是固定的功能物件；站在它面前够得着的是它，站在银行职员面前够得着的还是职员
        [Fact]
        public void TheBankHasOneSeparateZoneDesk()
        {
            var desks = Enumerable.Range(0, StationProps.All.Length).Where(i => StationProps.All[i].Use == StationUse.ZoneDesk).ToArray();
            Assert.Single(desks);
            var p = StationProps.All[desks[0]];
            Assert.Equal(StationProps.ZoneDeskName, p.Name);
            Assert.Equal(StationRoomKind.Bank, StationLayout.KindOf(p.Ring, p.Room));
            Assert.True(p.Functional && p.Solid);
            var c = p.Centre; float inward = p.Ring == 0 ? 1f : -1f;
            Assert.Equal(desks[0], StationProps.UsableNear(new Vec2(c.X, c.Z + inward * (p.HalfBack + 1f)), StationProps.Reach));
            for (int i = 0; i < StationProps.All.Length; i++)
            {
                var t = StationProps.All[i];
                if (t.Use != StationUse.Bank) continue;
                Assert.Equal(i, StationProps.UsableNear(new Vec2(t.Centre.X, t.Centre.Z + inward * (t.HalfBack + 1f)), StationProps.Reach));
            }
            // 不和银行里别的挡人的摆设叠在一起
            foreach (var o in StationProps.All)
            {
                if (o.Ring != p.Ring || o.Room != p.Room || o.Name == p.Name || !o.Solid) continue;
                bool apart = Math.Abs(o.Along - p.Along) >= o.HalfAlong + p.HalfAlong || Math.Abs(o.Back - p.Back) >= o.HalfBack + p.HalfBack;
                Assert.True(apart, "the zone desk overlaps " + o.Name);
            }
        }

        // STN-R70：产区的名字两种——标准名字“某某星系某某星球几号产区”，和地主自己起的；起了名字的写“名字（标准名字）”
        [Fact]
        public void AZoneHasAStandardNameAndTheOneItsOwnerGaveIt()
        {
            var z57 = new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57);
            Assert.Equal("太阳系土卫二 57 号产区", ColonyWorld.NameOf(z57, true));
            Assert.Equal("Sol Enceladus zone 57", ColonyWorld.NameOf(z57, false));
            Assert.Equal("太阳系木卫三 1 号产区", ColonyWorld.NameOf(new ZoneId(0, 1), true));
            Assert.Throws<ArgumentException>(() => ColonyWorld.NameOf(ZoneId.None, true));
            Assert.Equal("太阳系土卫二 57 号产区", ZoneNaming.Shown(z57, "", true));
            Assert.Equal("首都（太阳系土卫二 57 号产区）", ZoneNaming.Shown(z57, "首都", true));
            // 起名字的规矩：去掉两头空白；最多 MaxLength 个字；不能有换行；空的是不起名
            Assert.Equal("首 都", ZoneNaming.Clean("  首 都 "));
            Assert.Equal("", ZoneNaming.Clean("   ")); Assert.Equal("", ZoneNaming.Clean(null));
            Assert.Equal(new string('名', ZoneNaming.MaxLength), ZoneNaming.Clean(new string('名', ZoneNaming.MaxLength)));
            Assert.Throws<ArgumentException>(() => ZoneNaming.Clean(new string('名', ZoneNaming.MaxLength + 1)));
            Assert.Throws<ArgumentException>(() => ZoneNaming.Clean("a\nb"));
            // 名字写进产区的那份文字再读回来一样（带空格、带汉字）；没起名字的那份和原来一个样
            var z = Zone();
            string plain = z.ToText();
            Assert.Equal("", ZoneState.Parse(plain).Name);
            z.Name = "my 首都 #1";
            var back = ZoneState.Parse(z.ToText());
            Assert.Equal("my 首都 #1", back.Name); Assert.Equal(z.Slot, back.Slot); Assert.True(back.Mine);
            Assert.Equal(z.Layout.Parts.Length, back.Layout.Parts.Length);
            z.Name = ""; Assert.Equal(plain, z.ToText());
        }

        static Room VisitRoom(ZoneState z, string rules = "zone-visit")
        {
            var p = new MatchParams { Seed = 1, Landform = z.Landform, TerrainSeed = z.Seed, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)) } };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create(rules, p), 0) };
        }

        // STN-R71“能不能不把人赶出去？就算重叠了把人从建筑的位置挤开”：地主在局外落了蓝图，正在这个产区里游历的人不用出去——
        // 场地当场换成新的一座，新建筑压着的人挤到旁边的空地上、不受伤；在场的每个人、之后进来的人看到的都是新的一座；存着的损伤照样带过去。
        // 对局（不是游历）里不换。
        [Fact]
        public void TheLandlordSwapsTheFortressWhileVisitorsAreInsideAndWhoeverItLandsOnIsPushedAside()
        {
            var z = Zone();
            var room = VisitRoom(z);
            var a = room.Connect(P0b.Sim.Tests.FortBuildNetTests.Me, out int ida); var b = room.Connect(P0b.Sim.Tests.FortBuildNetTests.Other, out int idb);
            room.Run(0.3);
            var sim = room.Host.Sim; int me = a.Core.Entity;
            Assert.True(me >= 0 && sim.E[me].Alive);
            int before = sim.Terrain.FortBuildings; Assert.Equal(4, before);
            // 要加建的一段墙：堡垒北边 24 米的空地上；先让这个人站到那块地的正中
            Vec2 s0 = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            float wx = (float)Math.Round(s0.X), wz = (float)Math.Round(s0.Z) + 54f;
            var e = new VehicleEditor(true) { Name = "one wall" }; e.PlaceOnGround(Piece("wall 8 m"), 0f, 0f, 0f, 0f, 0f);
            var placed = ZoneFort.Place(z.Layout, e.ToBlueprint(), wx, wz, 0, false, R, Ground);
            Assert.True(placed.Valid, string.Join("; ", placed.Problems));
            sim.E[me].M.Pos = new Vec2(wx, wz);
            float radius = sim.Rules.Units[sim.E[me].Unit].Radius;
            Assert.False(sim.Terrain.CircleBlocked(Terrain.MainRoom, wx, wz, radius, sim.E[me].M.Y));
            float shield = sim.E[me].Shield;

            Assert.True(room.Host.SwapZoneFort(placed.Result, null, room.Now));
            Assert.Equal(before + 1, sim.Terrain.FortBuildings);
            Vec2 now = sim.E[me].M.Pos;
            Assert.True(sim.E[me].Alive); Assert.Equal(shield, sim.E[me].Shield);
            Assert.False(sim.Terrain.CircleBlocked(Terrain.MainRoom, now.X, now.Z, radius, sim.E[me].M.Y), "still inside the new wall");
            float moved = (float)Math.Sqrt((now.X - wx) * (now.X - wx) + (now.Z - wz) * (now.Z - wz));
            Assert.InRange(moved, 0.1f, 32f);
            room.Run(0.3);
            foreach (var pipe in new[] { a, b })
            {
                Assert.Equal(before + 1, pipe.Core.Terrain.FortBuildings);
                Assert.Equal(placed.Result.ToText(), pipe.Core.FortLayout.ToText());
            }
            Assert.True(a.Core.Entity == me && sim.E[me].Alive);   // 人还在这一局里，没被请出去
            // 之后进来的人也是新的一座
            var c = room.Connect("guest:cccccccc", out int idc); room.Run(0.3);
            Assert.Equal(before + 1, c.Core.Terrain.FortBuildings);
            // 存着的损伤带过去：新的一座里第一块零件是废墟
            var hp = Enumerable.Repeat(1f, placed.Result.Parts.Length).ToArray(); hp[0] = 0f;
            // STN-R73“在内部关卡时建筑发生变化应该直接结束关卡，把人传送出去”：外面这边，正在某栋内部关卡里的人当场算出来了（里面那一局由服务器通知他离开）
            sim.InnerAway[sim.SlotOf[me]] = 1; Assert.True(sim.IsAway(me));
            Assert.True(room.Host.SwapZoneFort(placed.Result, hp, room.Now));
            Assert.False(sim.IsAway(me));
            Assert.False(sim.Terrain.FortBuildingAlive(sim.Terrain.Fort.UnitOfSolid[0]));
            room.Run(0.3);
            Assert.False(a.Core.Terrain.FortBuildingAlive(a.Core.Terrain.Fort.UnitOfSolid[0]));
            // 整座拆光也行
            Assert.True(room.Host.SwapZoneFort(null, null, room.Now)); room.Run(0.3);
            Assert.False(sim.Terrain.HasFort); Assert.False(a.Core.Terrain.HasFort);

            // 没换过的游历：进来的人不收整座（场地就是开局的那一座）；PvE 对局里不换
            var plain = VisitRoom(z); var d = plain.Connect(P0b.Sim.Tests.FortBuildNetTests.Me, out int idd); plain.Run(0.3);
            Assert.Null(d.Core.FortLayout); Assert.Equal(before, d.Core.Terrain.FortBuildings);
            var match = VisitRoom(z, "pve-zone");
            Assert.False(match.Host.SwapZoneFort(placed.Result, null, 0));
            Assert.Throws<InvalidOperationException>(() => match.Host.Sim.SwapFortLayout(placed.Result, null));
        }

        // STN-R122.3“直接算成一个数”：收着车、有载具车间的产区，面板上的用电算上传送门——开局停到车位上的那一台绑在每间指挥室的传送门上。
        // 和游历开局时模拟算的一样；没有车的和原来一样。产区的文字带上“cars N”一行，读回来一样
        [Fact]
        public void ThePanelPowerCountsThePortalsOfTheCarOnTheParkingSpaceLikeTheVisitDoes()
        {
            var e = new VehicleEditor(true) { Name = "cars" };
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 12f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("vehicle workshop"), 14f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -12f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -12f, 14f, 0f, 0f, 0f);
            Vec2 sp = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(sp.X), (float)Math.Round(sp.Z) + 30f, 0, true, R, Ground);
            Assert.True(placed.Result != null && placed.Valid, string.Join("; ", placed.Problems));
            var z = new ZoneState { Landform = R.Landform, Seed = R.TerrainSeed, Materials = new int[R.Materials.Length], RepairOwed = new float[R.Materials.Length], Layout = placed.Result, Slot = new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57) };
            float plain = ZoneSummary.Of(z, R).Demand;
            z.Cars = 2;
            var withCars = ZoneSummary.Of(z, R);
            Assert.Equal(plain + 2 * R.Pve.Fort.Command.PortalPower, withCars.Demand, 3);   // 两间指挥室，各绑一台
            // 游历开局：收着的两台进停车场，一台停到车位上——模拟算出来的用电和面板一样
            var p = new MatchParams { Seed = 1, Landform = z.Landform, TerrainSeed = z.Seed, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)) } };
            var visit = MatchRuleSet.Create("zone-visit", p); var s = new Simulation(visit);
            int buggy = visit.AddVehicleUnit(Vehicles.Blueprint("buggy")), crawler = visit.AddVehicleUnit(Vehicles.Blueprint("crawler"));
            s.ParkKept(new[] { buggy, crawler }, 0, true);
            for (int k = 0; k < 5; k++) s.Step();
            Assert.Equal(withCars.Demand, s.PowerDemand, 3);
            // 文字带着车数，读回来一样；没有车的不多那一行
            var back = ZoneState.Parse(z.ToText());
            Assert.Equal(2, back.Cars); Assert.Equal(withCars.Demand, ZoneSummary.Of(back, R).Demand, 3);
            z.Cars = 0; Assert.DoesNotContain("\ncars ", z.ToText()); Assert.Equal(0, ZoneState.Parse(z.ToText()).Cars);
            // STN-R123.1 用电实时更新：有房间开着时服务器带上那里此刻的电（live 一行），面板就用它；读回来一样
            z.Cars = 2; z.Live = true; z.LiveSupply = 400f; z.LiveDemand = s.PowerDemand + 37.5f;
            var live = ZoneState.Parse(z.ToText());
            Assert.True(live.Live); Assert.Equal(2, live.Cars); Assert.Equal(400f, live.LiveSupply, 3); Assert.Equal(s.PowerDemand + 37.5f, live.LiveDemand, 3);
            var liveSum = ZoneSummary.Of(live, R);
            Assert.Equal(400f, liveSum.Supply, 3); Assert.Equal(s.PowerDemand + 37.5f, liveSum.Demand, 3);
            z.Live = false; Assert.DoesNotContain("\nlive ", z.ToText()); Assert.False(ZoneState.Parse(z.ToText()).Live);
        }
    }
}
