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

        // NPC-34、WLD-52：堡垒的范围撑满了产区——四面都放不下，船落在产区边上那片沼泽森林的正中
        [Fact]
        public void AZoneBuiltFullSendsTheShipToTheSwamp()
        {
            var s = Open(LandingScene.FullRules); var t = s.Terrain;
            Assert.Equal(ShipLandingKind.Wild, t.ShipLandingKind);
            float x0, z0, x1, z1; ZoneFort.LandingPatch(s.Rules, out x0, out z0, out x1, out z1);
            Assert.Equal((x0 + x1) * 0.5f, t.ShipLanding.X, 3); Assert.Equal((z0 + z1) * 0.5f, t.ShipLanding.Z, 3);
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
