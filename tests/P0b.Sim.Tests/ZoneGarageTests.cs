// 产区的停车场（TPL-R43 至 R47）：车位上只停一台（地主最后开过的，没有就是最后造的）；菜单选一台停上来、原来那台收起来；开走了换下一台；
// 一个产区最多 16 台，再造一台拆掉最早的、素材退回（上一局留下来的退进产区主人的仓库）。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZoneGarageTests
    {
        static MatchRuleSet Pve(params string[] more)
        {
            var tuning = new List<string> { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000" }; tuning.AddRange(more);
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning.ToArray() });
        }
        static int[] Cars(MatchRuleSet r, params string[] names) { var u = new int[names.Length]; for (int k = 0; k < u.Length; k++) u[k] = r.AddVehicleUnit(Vehicles.Blueprint(names[k])); return u; }
        static List<int> OnField(Simulation s) { var l = new List<int>(); for (int k = 0; k < s.Rules.Vehicles.BuildSlots; k++) if (s.E[s.VehicleFirst + k].Alive) l.Add(s.VehicleFirst + k); return l; }
        static void Beside(Simulation s, int p, Vec2 at) { s.E[p].M.Pos = at; s.E[p].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[p].M.PeakY = s.E[p].M.Y; s.E[p].M.VelY = 0f; }

        [Fact]
        public void OneCarStandsOnTheParkingSpaceAndThePlayerCanSwapItFromTheMenu()
        {
            var r = Pve(); var s = new Simulation(r);
            var u = Cars(r, "buggy", "crawler", "skimmer");
            FortParking.Spot spot; Assert.True(s.ParkingSpot(out spot));
            s.ParkKept(u, 1, true);   // 该停的是第 2 台（地主最后开过的）
            Assert.Single(OnField(s));
            int parked = s.ParkedCar;
            Assert.Equal(u[1], s.E[parked].Unit); Assert.True((s.E[parked].M.Pos - spot.Centre).Len < 0.01f);
            Assert.Equal(s.MaxShieldOf(parked), s.E[parked].Shield); Assert.True(s.E[parked].ReadyTick <= s.Tick);   // 满血、马上能开（TPL-R41）
            Assert.Equal(new[] { u[0], u[2] }, s.GarageUnits());
            Assert.Equal(3, s.ZoneCarCount());
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            Assert.Contains("too far", s.PickVehicle(p, 1));
            Beside(s, p, spot.Centre + spot.Out * (spot.Half + 2f));
            Assert.Contains("no vehicle number 5", s.PickVehicle(p, 5));
            Assert.Null(s.PickVehicle(p, 1));   // 选收着的第 2 台（skimmer）：它停上车位，原来那台收起来
            Assert.Single(OnField(s));
            Assert.Equal(u[2], s.E[s.ParkedCar].Unit);
            Assert.Equal(new[] { u[0], u[1] }, s.GarageUnits());   // 收着的按先后排
            // 开走了（挪出车位）：下一个 tick 车位上停下一台——该停的那台（第 2 台）还收着，就停它
            int gone = s.ParkedCar;
            s.E[gone].M.Pos = spot.Centre + spot.Out * 15f; s.Step();
            Assert.Equal(2, OnField(s).Count);
            Assert.Equal(u[1], s.E[s.ParkedCar].Unit);
            Assert.Equal(new[] { u[0] }, s.GarageUnits());
            int shown; Assert.Equal(new[] { u[0], u[1], u[2] }, s.KeptVehicleUnits(out shown)); Assert.Equal(1, shown);   // 打完时全收回来，按先后
        }

        // 地主坐进哪一台，车位上该停的就是哪一台；别人开的不算
        [Fact]
        public void TheCarTheLandlordLastDroveIsTheOneShown()
        {
            var r = Pve(); var s = new Simulation(r);
            var u = Cars(r, "buggy", "crawler");
            s.ParkKept(u, 0, false);
            int landlord = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)), other = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle));
            s.LandlordSlot = s.SlotOf[landlord]; s.Step();
            FortParking.Spot spot; s.ParkingSpot(out spot);
            uint seq = 0;
            Action<int> getIn = who =>
            {
                int car = s.ParkedCar;
                Beside(s, who, s.E[car].M.Pos + new Vec2(r.Units[s.E[car].Unit].Radius + 0.8f, 0f)); s.E[who].M.Y = s.E[car].M.Y;
                for (int t = 0; t < 5; t++) { s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
                s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step();
                for (int t = 0; t < 2; t++) { s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
                Assert.True(s.IsDriving(who));
            };
            getIn(other);   // 别人开走了第 1 台：车位上换第 2 台，该停的还是第 1 台
            int shown; s.KeptVehicleUnits(out shown); Assert.Equal(0, shown); Assert.False(s.ShownByLandlord);
            Assert.Equal(u[1], s.E[s.ParkedCar].Unit);
            getIn(landlord);   // 地主开走了第 2 台
            s.KeptVehicleUnits(out shown); Assert.Equal(1, shown); Assert.True(s.ShownByLandlord);
            Assert.Equal(2, s.ZoneCarCount());   // 正被人开着的车也算这个产区的
        }

        // 一个产区最多 16 台（这里调成 3 台）：再造一台，最早的那台拆掉、素材退回——这一局造的退给造的人，上一局留下来的退进产区主人的仓库
        [Fact]
        public void BuildingPastTheCapScrapsTheEarliestCarAndRefundsIt()
        {
            var r = Pve("Vehicles.BuildSlots=3"); var s = new Simulation(r);
            var u = Cars(r, "buggy", "crawler");
            s.ParkKept(u, -1, false);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            int q = s.SlotOf[p];
            int buggy = u[0]; var cost = r.VehicleCost(Vehicles.Blueprint("buggy"));
            var stock = new int[r.Materials.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = cost[m] * 10; s.SetWarehouse(p, stock);
            Assert.True(s.BuildVehicle(p, buggy) >= 0);   // 第 3 台：没满，什么都不拆
            Assert.Equal(3, s.ZoneCarCount()); Assert.Equal(new int[r.Materials.Length], s.LandlordRefund);
            Assert.True(s.BuildVehicle(p, buggy) >= 0);   // 第 4 台：最早的（上一局留下来的 buggy，停在车位上）拆掉，素材退进主人的仓库
            Assert.Equal(3, s.ZoneCarCount()); Assert.Equal(cost, s.LandlordRefund);
            for (int m = 0; m < cost.Length; m++) Assert.Equal(stock[m] - 2 * cost[m], s.BuildFundsOf(q)[m]);
            Assert.True(s.BuildVehicle(p, buggy) >= 0);   // 第 5 台：拆上一局留下来的 crawler
            Assert.True(s.BuildVehicle(p, buggy) >= 0);   // 第 6 台：拆这一局造的第一台，素材退给造的人
            Assert.Equal(3, s.ZoneCarCount());
            for (int m = 0; m < cost.Length; m++) Assert.Equal(stock[m] - 3 * cost[m], s.BuildFundsOf(q)[m]);
            // 付不起的那一台：什么都不拆
            s.SetWarehouse(p, new int[r.Materials.Length]);
            Assert.Equal(-1, s.BuildVehicle(p, buggy)); Assert.Equal(3, s.ZoneCarCount());
        }

        // 联网：服务器把停车场里收着的车发给客户端（SGarage），客户端选一台（CBuild 的 BuildPickVehicle），结果回给他（SBuild）
        [Fact]
        public void TheClientSeesTheParkingAndPicksACar()
        {
            var r = Pve();
            var host = new StarStaker.Sim.Net.ArenaHost(r, 0);
            host.PlaceKept(new ZoneKeeps { Vehicles = new[] { Vehicles.Blueprint("buggy").ToText(), Vehicles.Blueprint("crawler").ToText(), Vehicles.Blueprint("skimmer").ToText() }, Shown = 0, RobotShown = "robot-ranged" });
            var buf = new byte[StarStaker.Sim.Net.Proto.MaxMessage]; double now = 0;
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, r.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), now);
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(0.3);
            var sim = host.Sim; var c = pipe.Core;
            Assert.Equal(sim.GarageUnits(), c.Garage);
            Assert.Equal(MatchRuleSet.UnitRobotRanged, c.ShowcaseUnit);   // 展示位上的模特也发过来了（TPL-R50）
            Assert.Equal(2, c.Garage.Length);
            Assert.Equal("crawler", c.Rules.Units[c.Garage[0]].Vehicle.Name);
            FortParking.Spot spot; sim.ParkingSpot(out spot);
            int me = c.Entity; Outdoors.Out(sim, me);
            Beside(sim, me, spot.Centre + spot.Out * (spot.Half + 2f));
            host.Receive(id, buf, c.WriteBuildPickVehicle(buf, 1), now);
            Assert.True(c.BuildOk, c.BuildReason); Assert.Equal(StarStaker.Sim.Net.Proto.BuildPickVehicle, c.BuildAction);
            run(0.2);
            Assert.Equal("skimmer", sim.Rules.Units[sim.E[sim.ParkedCar].Unit].Vehicle.Name);
            Assert.Equal(new[] { "buggy", "crawler" }, Array.ConvertAll(c.Garage, u => c.Rules.Units[u].Vehicle.Name));
            host.Receive(id, buf, c.WriteBuildPickVehicle(buf, 7), now);
            Assert.False(c.BuildOk); Assert.Contains("no vehicle number 7", c.BuildReason);
        }

        // 游历（TPL-R43：没在打对局时看到的产区状态）：机器人收着、不摆出来（TPL-R49），展示位上站模特（TPL-R50）；停车场的车位上停着一台，谁都能从菜单选车开（TPL-R44）；
        // 游历里不能造车
        [Fact]
        public void AVisitShowsTheParkingAndTheShowcaseButKeepsTheRobotsAway()
        {
            var ground = ZoneState.Rules(Landform.Plain, 1);
            var fort = Blueprints.Fort(MatchRuleSet.Create("pve-zone").Pve.Fort);
            var placed = ZoneFort.Place(new Blueprint { Name = "zone" }, fort, ground.ArenaSize * 0.5f, ground.ArenaSize * 0.5f, 0, true, ground, ZoneFort.Ground(ground));
            Assert.True(placed.Valid, string.Join("; ", placed.Problems.ToArray()));
            string id = Forts.RegisterZone(placed.Result, ground, true);
            var p = new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + id } };
            var r = MatchRuleSet.Create("zone-visit", p);
            Assert.False(r.Pve.Active); Assert.True(r.ShowsZoneKeeps);
            var host = new StarStaker.Sim.Net.ArenaHost(r, 0);
            host.PlaceKept(new ZoneKeeps { Robots = new[] { "robot-melee" }, Vehicles = new[] { Vehicles.Blueprint("buggy").ToText(), Vehicles.Blueprint("crawler").ToText() }, Shown = 1, RobotShown = "robot-melee" });
            var s = host.Sim;
            for (int i = 0; i < s.Count; i++) Assert.False(s.E[i].Kind == EntityKind.Robot && s.E[i].Alive);   // 对局之外机器人收着
            Assert.Equal(MatchRuleSet.UnitRobotMelee, s.ShowcaseUnit);
            FortParking.Spot show; Assert.True(FortParking.Find(s.Terrain, FacilityKind.Workshop, r.Pve.Fort, out show));   // 机器人车间门口有展示位
            Assert.Equal("crawler", r.Units[s.E[s.ParkedCar].Unit].Vehicle.Name);   // 车位上停的是该停的那台
            int a = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle));
            for (int t = 0; t < r.TickHz * 5; t++) s.Step();
            Assert.False(s.MayBuildVehicles(a));   // 游历里不能造车
            FortParking.Spot spot; Assert.True(s.ParkingSpot(out spot));
            Beside(s, a, spot.Centre + spot.Out * (spot.Half + 2f));
            Assert.Null(s.PickVehicle(a, 0));   // 访客也能选
            Assert.Equal("buggy", r.Units[s.E[s.ParkedCar].Unit].Vehicle.Name);
        }

        // 展示位上的模特是最后造或摆的那一种机器人（TPL-R50）；它不是实体、不占名额
        [Fact]
        public void TheShowcaseShowsTheLastRobotKindBuiltOrPlaced()
        {
            var r = Pve(); var s = new Simulation(r);
            Assert.Equal(-1, s.ShowcaseUnit);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var stock = new int[r.Materials.Length]; stock[MatchRuleSet.MatHide] = 50; stock[MatchRuleSet.MatCore] = 50; s.SetWarehouse(p, stock);
            var at = s.E[p].M.Pos;
            Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotRanged, at.X + 4f, at.Z));
            Assert.Equal(MatchRuleSet.UnitRobotRanged, s.ShowcaseUnit);
            Assert.Null(s.PlaceRobot(p, MatchRuleSet.UnitRobotMelee, at.X - 4f, at.Z));
            Assert.Equal(MatchRuleSet.UnitRobotMelee, s.ShowcaseUnit);
            for (int t = 0; t < r.TickHz * 6; t++) s.Step();
            int robots = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive) robots++;
            Assert.Equal(2, robots);   // 模特不是一台机器人
        }

        // 游历里地主坐进留下来的哪一台，报的是存着的第几台（审查 12-17 第三节：原来房间关掉时按模拟里的下标存，读不了的蓝图跳过以后对错车），
        // 一坐进去就报（原来等房间关掉，异常关闭、服务器重启就丢了）
        [Fact]
        public void TheHostReportsTheStoredCarTheLandlordGetsIntoRightAway()
        {
            var r = Pve(); var host = new StarStaker.Sim.Net.ArenaHost(r, 0); const string Landlord = "guest:aaaaaaaa";
            host.LandlordKey = Landlord;
            var skipped = host.PlaceKept(new ZoneKeeps { Vehicles = new[] { "not a blueprint", Vehicles.Buggy().ToText(), Vehicles.Crawler().ToText() }, Shown = -1 });
            Assert.Single(skipped);
            int drove = -1, reports = 0; host.LandlordDroveKept = k => { drove = k; reports++; };
            var buf = new byte[StarStaker.Sim.Net.Proto.MaxMessage]; double now = 0;
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, Landlord);
            host.Receive(id, buf, pipe.Core.WriteHello(buf, r.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), now);
            Action<int> tick = n => { for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            tick(10);
            var s = host.Sim; int me = pipe.Core.Entity; Assert.True(me >= 0);
            FortParking.Spot spot; Assert.True(s.ParkingSpot(out spot));
            Beside(s, me, spot.Centre + spot.Out * (spot.Half + 2f));
            if (s.E[s.ParkedCar].Unit != r.Units.Length - 1) Assert.Null(s.PickVehicle(me, 0));   // 车位上换成 crawler（存着的第 3 台，模拟里的第 2 台）
            tick(1);
            Assert.Equal(r.Units.Length - 1, s.E[s.ParkedCar].Unit);
            Assert.Equal(0, reports);   // 还没开：不报
            int car = s.ParkedCar; uint seq = 0;
            Beside(s, me, s.E[car].M.Pos + new Vec2(r.Units[s.E[car].Unit].Radius + 0.8f, 0f)); s.E[me].M.Y = s.E[car].M.Y;
            for (int t = 0; t < 5; t++) { s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); tick(1); }
            s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); tick(1);
            for (int t = 0; t < 2; t++) { s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); tick(1); }
            Assert.True(s.IsDriving(me));
            Assert.Equal(2, drove); Assert.Equal(1, reports);   // 存着的第 3 台（下标 2），不是模拟里的下标 1
        }
    }
}
