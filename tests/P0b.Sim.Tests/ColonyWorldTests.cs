// 殖民星球上的产区：每颗 60 个，用“星球 + 1 到 60 的编号”来指（STN-R45、TPL-R05、R06）。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ColonyWorldTests
    {
        static Simulation Open(ZoneId slot)
        {
            string name = ColonyWorld.RuleName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true;
            return new Simulation(MatchRuleSet.Create(name, p));
        }

        // 每一号都开得出来：地貌、种子按号数；坐船来，船有落点
        [Fact]
        public void EveryZoneOnThePlanetCanBeVisited()
        {
            Assert.Equal(60, ColonyWorld.Zones);
            int count = 0;
            foreach (var slot in ColonyWorld.All())
            {
                count++;
                Assert.Equal(ColonyWorld.RulePrefix + slot.PlanetName + ":" + slot.Number, ColonyWorld.RuleName(slot));
                Assert.Equal(slot, ColonyWorld.Parse(slot.ToString())); Assert.InRange(slot.Number, 1, 60);
                var r = MatchRuleSet.Create(ColonyWorld.RuleName(slot));
                Assert.Equal(ColonyWorld.LandformOf(slot), r.Landform); Assert.Equal(ColonyWorld.SeedOf(slot), r.TerrainSeed);
                Assert.True(r.ArriveByShip); Assert.False(r.Pve.Enabled);
                Assert.Equal(ColonyWorld.IsPlaceholder(slot) || ColonyWorld.IsNative(slot), !Forts.IsNone(r.Pve.Fort.Layout));
            }
            Assert.Equal(120, count);
            // TPL-R06：产区按“星球 + 编号 1 到 60”来指，没有连着排的号
            foreach (string bad in new[] { "60", "x", "Ganymede:0", "Ganymede:61", "Enceladus:61", "Titan:1", "Ganymede", "Ganymede:x" })
                Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(ColonyWorld.RulePrefix + bad));
        }

        // 空地：没有堡垒，船落在地图的出生点，人出现在船旁边
        [Fact]
        public void AnEmptyZoneHasNoFortressAndTheShipLandsOnOpenGround()
        {
            var slot = new ZoneId(0, 2);
            Assert.False(ColonyWorld.IsPlaceholder(slot));
            var s = Open(slot); var t = s.Terrain;
            Assert.False(t.HasFort);
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.True(a >= 0);
            Assert.True(t.AtShip(s.E[a].M.Pos));
        }

        // STN-R50、R51：玩家开着船自己找地方落，各有各的船，同在一场游历里——
        // 挑的空地放得下就落在那；挑的地方落不了（压着堡垒、地图外面）照自动的；挑在港口的台面上落港口；有港口也可以挑旁边的空地；没挑的照自动的
        [Fact]
        public void EachPlayerPicksWhereTheirOwnShipLands()
        {
            ZoneId port = ZoneId.None, plain = ZoneId.None;
            foreach (int n in ColonyWorld.PlaceholderNumbers) { var slot = new ZoneId(0, n); var t0 = Open(slot).Terrain; if (t0.PortRoom >= 0) port = slot; else plain = slot; }
            var s = Open(plain); var t = s.Terrain;
            var auto = t.SpotFor(default(Vec2), false);
            Assert.Equal(ShipLandingKind.OpenGround, auto.Kind);
            var want = new Vec2(auto.Pos.X + 40f, auto.Pos.Z);
            Assert.Equal(ShipLandingKind.OpenGround, t.LandingAt(want));
            Assert.Equal(ShipLandingKind.None, t.LandingAt(t.FortCentre));       // 压着堡垒
            Assert.Equal(ShipLandingKind.None, t.LandingAt(new Vec2(2f, 2f)));   // 地图外面
            // 三个人进同一场：一个挑了空地，一个挑了落不了的地方，一个没挑
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle, want), b = s.JoinPlayer(-1, MatchRuleSet.UnitRifle, t.FortCentre), c = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            s.Step();
            Assert.True(a >= 0 && b >= 0 && c >= 0 && a != b && b != c);
            Assert.Equal(want.X, s.ShipOf(a).Pos.X, 2); Assert.Equal(want.Z, s.ShipOf(a).Pos.Z, 2);
            Assert.True(s.ShipOf(a).Near(s.E[a].M.Pos), "a is not beside their own ship");
            Assert.False(auto.Near(s.E[a].M.Pos));
            Assert.Equal(auto.Pos.X, s.ShipOf(b).Pos.X, 3); Assert.Equal(auto.Pos.X, s.ShipOf(c).Pos.X, 3);
            Assert.True(auto.Near(s.E[b].M.Pos)); Assert.True(auto.Near(s.E[c].M.Pos));
            // 走了再进来的人不带着上一个人挑的落点
            s.LeavePlayer(a); int again = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.Equal(auto.Pos.X, s.ShipOf(again).Pos.X, 3);
            // 有港口的那一座：挑在台面上落港口；挑旁边的空地就落空地，不硬去港口
            var sp = Open(port); var tp = sp.Terrain; var deck = tp.SpotFor(default(Vec2), false);
            Assert.Equal(ShipLandingKind.Port, deck.Kind);
            Assert.Equal(ShipLandingKind.Port, tp.LandingAt(deck.Pos));
            Assert.Equal(ShipLandingKind.Port, tp.SpotFor(deck.Pos, true).Kind);
            var beside = new Vec2(deck.Pos.X + 60f, deck.Pos.Z);
            Assert.Equal(ShipLandingKind.OpenGround, tp.LandingAt(beside));
            int d = sp.JoinPlayer(-1, MatchRuleSet.UnitRifle, beside); sp.Step();
            Assert.Equal(ShipLandingKind.OpenGround, sp.ShipOf(d).Kind); Assert.Equal(beside.X, sp.ShipOf(d).Pos.X, 2);
        }

        // STN-R51、R52：占领无主产区的那一局——这一号的地貌和种子，没有堡垒，是一局 PvE；文明等级是星球定的；打完不自动再开；地上没捡的不归谁
        [Fact]
        public void TheFightForAnEmptyZoneIsAPveMatchOnItsOwnGroundWithNoFortress()
        {
            var slot = new ZoneId(0, 2);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var r = MatchRuleSet.Create(name, p);
            Assert.True(r.Pve.Active); Assert.Equal(ColonyWorld.CivLevelOf(slot), r.Pve.CivLevel);
            Assert.Equal(ColonyWorld.LandformOf(slot), r.Landform); Assert.Equal(ColonyWorld.SeedOf(slot), r.TerrainSeed);
            Assert.True(Forts.IsNone(r.Pve.Fort.Layout)); Assert.False(r.Pve.HasLandlord); Assert.Equal(0f, r.Pve.RematchAfterSec); Assert.False(r.ArriveByShip);
            var s = new Simulation(r);
            Assert.False(s.Terrain.HasFort);
            Assert.True(s.JoinPlayer(-1, MatchRuleSet.UnitRifle) >= 0);
        }

        // 占位堡垒的那几号：有堡垒；有港口的船落在港口上，没有的落在堡垒外面的空地上；每次造出来是同一份
        [Fact]
        public void ThePlaceholderZonesHaveFortresses()
        {
            int ports = 0;
            foreach (int n in ColonyWorld.PlaceholderNumbers)
            {
                var slot = new ZoneId(0, n);
                var s = Open(slot); var t = s.Terrain;
                Assert.True(t.HasFort);
                Assert.Equal(t.PortRoom >= 0 ? ShipLandingKind.Port : ShipLandingKind.OpenGround, t.ShipLandingKind);
                if (t.PortRoom >= 0) ports++;
                Assert.Equal(s.Rules.Pve.Fort.Layout, Open(slot).Rules.Pve.Fort.Layout);
            }
            Assert.True(ports > 0 && ports < ColonyWorld.PlaceholderNumbers.Length);
        }

        // TPL-R04、R05：土卫二 5 级文明，60 个产区里有几个无主产区立着土著堡垒（不是每个都有）；木卫三（1 级）上没有。
        // 土著堡垒的产区能降落参观，船落在堡垒外的空地上（土著堡垒没有港口）；占领它的那一局还没做，开不出来。
        [Fact]
        public void EnceladusIsLevelFiveAndSomeOfItsEmptyZonesHoldNativeFortresses()
        {
            Assert.Equal(new[] { "Ganymede", "Enceladus" }, ColonyWorld.Planets);
            int natives = 0;
            Assert.Equal(new ZoneId(1, 17), ColonyWorld.Of("Enceladus", 17)); Assert.Equal("Enceladus:17", new ZoneId(1, 17).ToString());
            foreach (var slot in ColonyWorld.All())
            {
                bool second = slot.Planet == 1;
                Assert.Equal(second ? 5 : 1, ColonyWorld.CivLevelOf(slot));
                if (!second) { Assert.False(ColonyWorld.IsNative(slot)); continue; }
                Assert.False(ColonyWorld.IsPlaceholder(slot));
                if (!ColonyWorld.IsNative(slot)) { Assert.Null(ColonyWorld.Fort(slot)); continue; }
                natives++;
                var t = Open(slot).Terrain;
                Assert.True(t.FortBuildings > 0, "zone " + slot + ": the native fortress has no buildings");
                Assert.True(t.PortRoom < 0, "zone " + slot + ": a native fortress has no port");
                Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
                Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(ColonyWorld.ClaimName(slot)));
            }
            Assert.InRange(natives, 3, 20);
        }
    }
}
