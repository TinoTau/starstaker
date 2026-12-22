// 运输船落点的测试场景（STN-R44）和“游历也显示废墟”（STN-R43）。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LandingSceneTests
    {
        static Simulation Open(string rules)
        {
            var p = MatchRuleSet.Create(rules).Params; p.Seed = 3; p.DynamicJoin = true;
            return new Simulation(MatchRuleSet.Create(rules, p));
        }

        // STN-R40、R43：港口开局就是废墟——游历里也是废墟；船落在堡垒外面的空地上，不在港口上
        [Fact]
        public void APortInRuinsSendsTheShipToOpenGroundInAVisit()
        {
            var s = Open(LandingScene.RuinRules); var t = s.Terrain;
            int port = -1;
            for (int k = 0; k < t.FortRooms.Length; k++) if (t.FortRooms[k].Kind == FacilityKind.Port) port = k;
            Assert.True(port >= 0, "the scene's fortress has no port");
            Assert.False(t.FortBuildingAlive(t.FortRooms[port].Building));
            Assert.Equal(-1, t.PortRoom);
            for (int k = 0; k < t.FortRooms.Length; k++) if (k != port) Assert.True(t.FortBuildingAlive(t.FortRooms[k].Building));
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            Assert.False(t.FortRooms[port].OverDeck(t.ShipLanding));
        }

        // 堡垒的外包范围撑满了产区（四个角上各一段墙）、正东南西北都在地图外面：船落在离建筑最近的空地，不去沼泽森林
        // （用户 2026-12-22 08:53“堡垒整体就是主基地”、选“离建筑最近的空地”。原来这里断言落在沼泽森林正中：外包范围撑满当作“建满了”，现在不算了；
        // 真的哪里都落不了才去沼泽森林，见 TravelTests.WhenNothingFitsTheShipLandsInTheWildPatchAtTheEdgeOfTheZone）
        [Fact]
        public void AZoneSpreadToItsCornersLandsTheShipBesideTheNearestBuilding()
        {
            var s = Open(LandingScene.FullRules); var t = s.Terrain;
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            float x0, z0, x1, z1; ZoneFort.LandingPatch(s.Rules, out x0, out z0, out x1, out z1);
            Assert.False(t.ShipLanding.X > x0 && t.ShipLanding.X < x1 && t.ShipLanding.Z > z0 && t.ShipLanding.Z < z1, "landed in the swamp patch");
            float near = float.MaxValue;
            foreach (var u in t.Fort.Units)
            {
                float dx = Math.Max(0f, Math.Max(u.Min.X - t.ShipLanding.X, t.ShipLanding.X - u.Max.X)), dz = Math.Max(0f, Math.Max(u.Min.Z - t.ShipLanding.Z, t.ShipLanding.Z - u.Max.Z));
                near = Math.Min(near, (float)Math.Sqrt(dx * dx + dz * dz));
            }
            Assert.InRange(near, ZoneFort.LandingGap + ZoneFort.ShipHalfLong - 0.01f, ZoneFort.LandingGap + ZoneFort.ShipHalfLong + 4f);   // 留出空当、又紧挨着：隔 4 米试一处
        }

        // 两个场景两端各造一遍是同一份（名字、堡垒、落点都一样）
        [Fact]
        public void TheScenesAreTheSameEachTimeTheyAreMade()
        {
            foreach (string name in new[] { LandingScene.RuinRules, LandingScene.FullRules })
            {
                var a = Open(name); var b = Open(name);
                Assert.Equal(a.Rules.Pve.Fort.Layout, b.Rules.Pve.Fort.Layout);
                Assert.Equal(a.Terrain.ShipLanding.X, b.Terrain.ShipLanding.X); Assert.Equal(a.Terrain.ShipLanding.Z, b.Terrain.ShipLanding.Z);
            }
        }
    }
}
