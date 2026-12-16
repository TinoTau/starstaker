// 设施种类（ARC-R382 至 R387，用户 2026-12-14 19:16–19:22）：指挥室、能源设施、机器人车间、载具车间、港口、七种娱乐设施；
// 载具只在载具车间造；港口和娱乐设施先只有零件和屋子。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FacilityKindTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        sealed class Log : IEventSink { public readonly List<MatchEvent> All = new List<MatchEvent>(); public void OnEvent(in MatchEvent e) { All.Add(e); } }
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }

        // ARC-R383、R387：种类表是唯一的一处——每种有自己的存档词、目录里有一件、有价钱；存成文本读回来还是那一种
        [Fact]
        public void EveryFacilityKindIsInTheTableTheCatalogueThePricesAndSurvivesTheBlueprintText()
        {
            var kinds = (FacilityKind[])Enum.GetValues(typeof(FacilityKind));
            Assert.Equal(13, kinds.Length); Assert.Equal(kinds.Length, Facilities.All.Length);
            Assert.Equal(kinds.Length, R.Pve.Fort.CostFacilityMaterial.Length); Assert.Equal(kinds.Length, R.Pve.Fort.CostFacilityCount.Length);
            var words = new HashSet<string>(); int fun = 0;
            foreach (var k in kinds)
            {
                var info = Facilities.Of(k);
                Assert.Equal(k, info.Kind); Assert.Equal((int)k, Facilities.IndexOfWord(info.Word));
                Assert.True(words.Add(info.Word), info.Word);
                if (info.Entertainment) fun++;
                if (k != FacilityKind.None) Assert.Contains(VehicleEditor.FortCatalogue, p => p.Class == PartClass.Facility && p.Facility == k && p.Name == info.Name);
                var bp = new Blueprint { Name = "one", Version = 1, Parts = new[] { new BlueprintPart { Class = PartClass.Facility, Kind = k, Group = -1, Pos = new Vec3(0f, 2f, 0f), Half = new Vec3(3f, 2f, 3f) } } };
                Assert.Equal(k, Blueprint.Parse(bp.ToText()).Parts[0].Kind);
            }
            Assert.Equal(7, fun);   // NPC-16、NPC-61：酒吧、赌场、健身房、影院、庭院、神龛、黑市
            Assert.Equal(-1, Facilities.IndexOfWord("wall")); Assert.Equal(-1, Facilities.IndexOfWord("cannon"));
            // 旧存档里的词没有变
            Assert.Equal("facility", Facilities.Of(FacilityKind.None).Word); Assert.Equal("energy", Facilities.Of(FacilityKind.Energy).Word);
            Assert.Equal("workshop", Facilities.Of(FacilityKind.Workshop).Word); Assert.Equal("command", Facilities.Of(FacilityKind.Command).Word);
        }

        /// <summary>一排设施：两座能源设施、指挥室，再加 extra 里的几种，沿 x 每 8 米一座。</summary>
        static VehicleEditor Row(params string[] extra)
        {
            var e = new VehicleEditor(true) { Name = "facility row" };
            var names = new List<string> { "energy facility", "energy facility", "command room" }; names.AddRange(extra);
            for (int k = 0; k < names.Count; k++) e.PlaceOnGround(Piece(names[k]), -20f + 8f * (k % 6), -8f + 12f * (k / 6), 0f, 0f, 0f);
            return e;
        }

        // ARC-R386、R387：港口、娱乐设施是能摆的零件，每座都有大门和室内（ARC-R358）；娱乐设施耗电（NPC-09），港口、载具车间自己不耗电
        [Fact]
        public void PortsAndEntertainmentAreBuildingsWithARoomAndEntertainmentDrawsPower()
        {
            var f = R.Pve.Fort;
            Assert.Equal(f.WorkshopPower, f.FacilityPower(FacilityKind.Workshop));
            foreach (var k in new[] { FacilityKind.None, FacilityKind.Energy, FacilityKind.Command, FacilityKind.VehicleWorkshop, FacilityKind.Port }) Assert.Equal(0f, f.FacilityPower(k));
            foreach (var k in new[] { FacilityKind.Bar, FacilityKind.Casino, FacilityKind.Gym, FacilityKind.Cinema, FacilityKind.Courtyard, FacilityKind.Shrine, FacilityKind.BlackMarket }) Assert.Equal(f.EntertainmentPower, f.FacilityPower(k));
            Assert.True(f.EntertainmentPower > 0f);

            var e = Row("port", "bar", "casino", "gym", "cinema", "courtyard", "shrine", "black market", "vehicle workshop");   // 载具车间排在一排的最后：大门外的车位不被下一座压住（TPL-R44、R45）
            var spec = e.FortSpec(R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Equal(12, spec.Facilities); Assert.Equal(1, spec.VehicleWorkshops); Assert.Equal(0, spec.Workshops);
            Assert.Equal(2 * f.EnergyOutput, spec.Supply); Assert.Equal(7 * f.EntertainmentPower, spec.Demand);
            // 只有一座能源设施时七座娱乐设施的电不够（ARC-R302：耗电不能超过发电）
            var one = new VehicleEditor(true);
            string[] names = { "energy facility", "command room", "bar", "casino", "gym", "cinema", "courtyard", "shrine", "black market" };
            for (int k = 0; k < names.Length; k++) one.PlaceOnGround(Piece(names[k]), -20f + 8f * (k % 6), -8f + 12f * (k / 6), 0f, 0f, 0f);
            Assert.True(7 * f.EntertainmentPower > f.EnergyOutput);
            Assert.False(one.FortSpec(R).Valid);

            // 放进对局：每座都是一栋、都有一间带大门的屋子；娱乐设施排在“其他”那一级，有电时都在工作
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f;
            var s = new Simulation(r);
            s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); s.Step();
            Assert.Equal(12, s.Terrain.FortBuildings); Assert.Equal(12, s.Terrain.FortRooms.Length);
            Assert.Equal(7 * f.EntertainmentPower, s.PowerDemand); Assert.Equal(2 * f.EnergyOutput, s.PowerSupply);
            for (int b = 0; b < 12; b++) Assert.True(s.FortBuildingWorking(b));
            Assert.True(s.AnyFacilityWorking(FacilityKind.Port)); Assert.True(s.AnyFacilityWorking(FacilityKind.Cinema));
            // 一座能源设施被毁：电只剩 200，七座娱乐设施（210）按建筑编号给到第七座不够，它断电；排在它前面的照常
            int energy = -1, last = -1;
            for (int b = 0; b < 12; b++) { var u = s.Terrain.Fort.Units[b]; if (u.Kind == FacilityKind.Energy && energy < 0) energy = b; if (Facilities.Of(u.Kind).Entertainment) last = b; }
            s.Damage(-1, -1, 0, s.FortBuildingEntity(energy), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            s.Step();
            Assert.Equal(f.EnergyOutput, s.PowerSupply);
            Assert.Equal(BuildingDown.Unpowered, s.FortDown[last]);
            for (int b = 0; b < 12; b++) if (b != last && b != energy) Assert.True(s.FortBuildingWorking(b), "building " + b);
        }

        // ARC-R385：“彻底分开”——只有机器人车间的堡垒造不了载具；只有载具车间的堡垒造得了载具、出不了机器人
        [Fact]
        public void VehiclesAreBuiltOnlyAtAVehicleWorkshopAndRobotsOnlyAtARobotWorkshop()
        {
            foreach (bool vehicleShop in new[] { false, true })
            {
                var e = Row(vehicleShop ? "vehicle workshop" : "robot workshop");
                string name = Forts.Register(e.ToBlueprint(), R);
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name, "Vehicles.BuildCostScale=0" } });
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f;
                var log = new Log(); var s = new Simulation(r) { Events = log };
                int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
                int unit = r.AddVehicleUnit(Vehicles.Buggy());
                Assert.Equal(vehicleShop, s.MayBuildVehicles(p));
                int car = s.BuildVehicle(p, unit);
                Assert.Equal(vehicleShop, car >= 0);
                if (!vehicleShop) { var no = log.All.FindLast(x => x.Type == MatchEventType.VehicleRefused); Assert.Equal((int)VehicleRefusal.NoWorkshop, no.B); }
                Assert.Equal(!vehicleShop, s.AnyFacilityWorking(FacilityKind.Workshop));          // 出机器人看的是机器人车间（Simulation.Commands）
                Assert.Equal(vehicleShop, s.AnyFacilityWorking(FacilityKind.VehicleWorkshop));
            }
        }

        // ARC-R382：室内“先只摆样子”——能源设施、机器人车间、没有功能的设施屋里有摆设（只是画面），都在墙里面、不挡门口到屋子正中那一条；
        // ARC-R386、R387：港口、娱乐设施屋里先空着
        [Fact]
        public void InteriorPropsAreForShowAndStayInsideTheWallsAndOffTheWayIn()
        {
            foreach (var k in new[] { FacilityKind.None, FacilityKind.Energy, FacilityKind.Workshop, FacilityKind.VehicleWorkshop }) Assert.NotEmpty(Facilities.Of(k).Props);
            foreach (var info in Facilities.All)
            {
                if (info.Kind == FacilityKind.Port || info.Entertainment || info.Kind == FacilityKind.Command) Assert.Empty(info.Props);
                float scale = R.Pve.Fort.Command.Scale, inside = 3f - R.Pve.Fort.Command.WallThick;
                foreach (var q in info.Props)
                {
                    Assert.True(Math.Abs(q.X) + q.HalfX * scale <= inside && Math.Abs(q.Z) + q.HalfZ * scale <= inside, info.Name + " prop pokes through a wall");
                    Assert.True(q.HalfY * 2f * scale <= 4f - R.Pve.Fort.Command.RoofThick, info.Name + " prop pokes through the roof");
                    bool onTheWayIn = q.X + q.HalfX * scale > 0f && Math.Abs(q.Z) - q.HalfZ * scale < R.Pve.Fort.Command.DoorHalfWidth;
                    Assert.False(onTheWayIn, info.Name + " prop stands between the door and the middle of the room");
                }
            }
        }
    }
}
