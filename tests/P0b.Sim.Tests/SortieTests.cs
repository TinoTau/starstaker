// 车队第四轮（STN-R99.4、R100、R101、R110、R111）：停车场“出击”——收着的车直接摆到车位外面，连续出击互相挤开，不收素材、不改名额；
// 产区 PvP 的守方停车场里的车都能开出来、能出击，进攻方不能；装了核心、没人开的车翻倒了等 1.5 秒自己起身。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class SortieTests
    {
        static MatchRuleSet Pve()
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000" } });
        }
        static int[] Cars(MatchRuleSet r, params string[] names) { var u = new int[names.Length]; for (int k = 0; k < u.Length; k++) u[k] = r.AddVehicleUnit(Vehicles.Blueprint(names[k])); return u; }
        static List<int> OnField(Simulation s) { var l = new List<int>(); for (int k = 0; k < s.Rules.Vehicles.BuildSlots; k++) if (s.E[s.VehicleFirst + k].Alive) l.Add(s.VehicleFirst + k); return l; }
        static void Beside(Simulation s, int p, Vec2 at) { s.E[p].M.Pos = at; s.E[p].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[p].M.PeakY = s.E[p].M.Y; s.E[p].M.VelY = 0f; }

        [Fact]
        public void SortieSetsTheCarsOutsideTheParkingAndEachNewOnePushesTheLastAside()
        {
            var r = Pve(); var s = new Simulation(r);
            var u = Cars(r, "buggy", "crawler", "skimmer", "walker");
            s.ParkKept(u, 0, false);                                                 // 第 1 台停在车位上，另外三台收着
            FortParking.Spot spot; Assert.True(s.ParkingSpot(out spot));
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var funds = (int[])s.BuildFundsOf(s.SlotOf[p]).Clone();
            Assert.Contains("too far", s.SortieVehicle(p, 0));
            Beside(s, p, spot.Centre + spot.Side * (spot.Half + 3f));
            int parked = s.ParkedCar;
            Assert.Null(s.SortieVehicle(p, 0));                                      // crawler 出击
            Assert.Null(s.SortieVehicle(p, 0));                                      // skimmer 出击：把 crawler 挤开
            Assert.Null(s.SortieVehicle(p, 0));                                      // walker 出击：接着挤
            Assert.Empty(s.GarageUnits());
            Assert.Equal(parked, s.ParkedCar);                                       // 车位上原来那台不动
            var outCars = OnField(s).Where(c => c != parked).ToList();
            Assert.Equal(3, outCars.Count);
            foreach (int c in outCars)
            {
                Vec2 d = s.E[c].M.Pos - spot.Centre;
                Assert.True(Vec2.Dot(d, spot.Out) > spot.Half);                      // 都在车位外面
                Assert.True(s.E[c].ReadyTick <= s.Tick);                             // 马上能开
            }
            for (int a = 0; a < outCars.Count; a++)
                for (int b = a + 1; b < outCars.Count; b++)
                    Assert.True((s.E[outCars[a]].M.Pos - s.E[outCars[b]].M.Pos).Len >= r.Units[s.E[outCars[a]].Unit].Radius + r.Units[s.E[outCars[b]].Unit].Radius);   // 互相挤开，不叠在一起
            Assert.Equal(funds, s.BuildFundsOf(s.SlotOf[p]));                        // 不收素材
            Assert.Equal(4, s.ZoneCarCount());
            Assert.Contains("no vehicle number 0", s.SortieVehicle(p, 0));          // 都出去了
        }

        [Fact]
        public void InAZonePvpTheDefendersCarsComeOutAndTheAttackersCannotTakeThem()
        {
            // STN-R101：停车场里的车是造好的，PvP 不带仓库也照样开得出来、能出击；进攻方不带载具（ARC-R255）
            var r = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" } });
            var host = new StarStaker.Sim.Net.ArenaHost(r, 0);
            Assert.Empty(host.PlaceKept(new ZoneKeeps { Vehicles = new[] { Vehicles.Blueprint("buggy").ToText(), Vehicles.Blueprint("crawler").ToText(), Vehicles.Blueprint("skimmer").ToText() }, Shown = 0 }));
            var s = host.Sim;
            Assert.True(s.ParkedCar >= 0);                                           // 车位上停着守方的车
            Assert.Equal(2, s.GarageUnits().Length);
            int d = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)), a = s.JoinPlayer(r.Pve.Attackers, MatchRuleSet.UnitRifle);
            s.Step();
            FortParking.Spot spot; Assert.True(s.ParkingSpot(out spot));
            Beside(s, d, spot.Centre + spot.Side * (spot.Half + 3f));
            Beside(s, a, spot.Centre + spot.Side * -(spot.Half + 3f));
            Assert.Contains("own side", s.SortieVehicle(a, 0));
            Assert.Contains("own side", s.PickVehicle(a, 0));
            Assert.Null(s.SortieVehicle(d, 0));
            Assert.Null(s.PickVehicle(d, 0));
            Assert.Equal(2, OnField(s).Count);                                       // 出击的一台 + 车位上换上的一台（原来那台收回去了）
            Assert.Single(s.GarageUnits());
        }

        [Fact]
        public void AnUnmannedCarOnItsSideGetsUpByItselfAfterOneAndAHalfSeconds()
        {
            var r = Pve(); r.Pve.Fort.WeaponsFire = false;
            var s = new Simulation(r);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            var u = r.AddVehicleUnit(VehicleCoreTests.WithCore(false));
            var plainU = r.AddVehicleUnit(Vehicles.Blueprint("buggy"));
            s.ParkKept(new[] { u, plainU }, 0, false);
            FortParking.Spot spot; s.ParkingSpot(out spot);
            Beside(s, p, spot.Centre + spot.Side * (spot.Half + 3f));
            Assert.Null(s.SortieVehicle(p, 0));                                      // 没核心的 buggy 也出来（对照）
            int bot = s.ParkedCar, plain = OnField(s).First(c => c != bot);
            s.E[bot].M.Lay = Lay.Left; s.E[plain].M.Lay = Lay.Left;
            int wait = (int)Math.Ceiling(r.Vehicles.SelfRightSec * r.TickHz);
            for (int t = 0; t < wait - 3; t++) s.Step();
            Assert.NotEqual(Lay.Upright, s.E[bot].M.Lay);                            // 还在等（侧着站不住的会接着翻，照车的规矩）
            for (int t = 0; t < 6; t++) s.Step();
            Assert.Equal(Lay.Upright, s.E[bot].M.Lay);                               // 1.5 秒后自己起身
            Assert.NotEqual(Lay.Upright, s.E[plain].M.Lay);                          // 没核心的照旧倒着、等人推
        }
    }
}
