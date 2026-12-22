// 空间站与产区之间坐运输船来回（V0.27.5 第十六、十七节，STN-R33 起）：游历产区时人出现在停着的运输船旁边；
// 船落在哪——有港口（带斜坡的高台，STN-R40）落在高台上，没有港口、港口被毁落堡垒外面的空地，建满了落在产区边上的沼泽森林里；从船边或港口才能走。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class TravelTests
    {
        static Simulation Visit(string layout, out int a)
        {
            var r = layout == null ? MatchRuleSet.Create("zone-visit") : MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.Fort.Layout=" + layout } });
            var s = new Simulation(r);
            a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            s.Step();
            return s;
        }

        static void ShipIsClear(Simulation s)
        {
            var t = s.Terrain; Vec2 p = t.ShipLanding; float m = ZoneFort.ShipHalfLong;
            Assert.InRange(p.X, m, t.Size - m); Assert.InRange(p.Z, m, t.Size - m);
            Assert.False(t.CircleBlocked(Terrain.MainRoom, p.X, p.Z, 1.5f), "the ship sits on something");
        }

        // STN-R33、R35、NPC-29：没有港口——船停在堡垒外面的空地上；人出现在船旁边（不在指挥室里），够得着船；走远了就够不着；PvE 对局不是坐船来的
        [Fact]
        public void WithoutAPortTheShipLandsOnOpenGroundOutsideTheFortressAndYouArriveBesideIt()
        {
            int a; var s = Visit(null, out a); var t = s.Terrain;
            Assert.True(s.Rules.ArriveByShip);
            Assert.Equal(-1, t.PortRoom);
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            ShipIsClear(s);
            Assert.True(Math.Max(Math.Abs(t.ShipLanding.X - t.FortCentre.X), Math.Abs(t.ShipLanding.Z - t.FortCentre.Z)) >= t.FortHalf + ZoneFort.LandingGap, "the ship sits on the fortress");
            Assert.True(t.AtShip(s.E[a].M.Pos), "arrived away from the ship");
            Assert.False(t.InCommandRoom(s.E[a].M.Room, s.E[a].M.Pos, s.E[a].M.Y));
            Assert.False(t.AtShip(new Vec2(t.ShipLanding.X, t.ShipLanding.Z + ZoneFort.ShipHalfWide + ZoneFort.ShipReach + 1f)));
            var pve = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }));
            Assert.False(pve.Rules.ArriveByShip); Assert.Equal(ShipLandingKind.None, pve.Terrain.ShipLandingKind);
        }

        static Simulation WithPort(out int a, bool small = false)
        {
            // 搭一座带港口的堡垒：两座能源设施、指挥室一排摆开，港口在它们南边（港口是一座大高台）
            var rules0 = MatchRuleSet.Create("zone-visit");
            var e = new VehicleEditor(true) { Name = small ? "fort with an old small port" : "fort with a port" };
            string[] names = { "energy facility", "energy facility", "command room" };
            for (int k = 0; k < names.Length; k++) { string n = names[k]; e.PlaceOnGround(Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == n), -8f + 8f * k, 12f, 0f, 0f, 0f); }
            e.PlaceOnGround(Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == "port"), 0f, -6f, 0f, 0f, 0f);
            Assert.True(e.FortSpec(rules0).Valid, string.Join("; ", e.FortSpec(rules0).Problems.ToArray()));
            var bp = e.ToBlueprint();
            if (small)
            {
                // 旧蓝图里的港口：6 米见方、4 米高。存成文字再读回来（存档就是这样读的）
                for (int k = 0; k < bp.Parts.Length; k++) if (bp.Parts[k].Class == PartClass.Facility && bp.Parts[k].Kind == FacilityKind.Port) { bp.Parts[k].Half = new Vec3(3f, 2f, 3f); bp.Parts[k].Pos = new Vec3(bp.Parts[k].Pos.X, 2f, bp.Parts[k].Pos.Z); }
                bp = Blueprint.Parse(bp.ToText());
            }
            return Visit(Forts.Register(bp, rules0), out a);
        }

        // STN-R40、NPC-28、STN-R35：港口是一座带斜坡的高台——船停在台面上，人出现在船旁边、站在台面上；台面和斜坡上都算在港口；
        // 从斜坡脚走得上台面；它不是屋子（没有“屋里”）
        [Fact]
        public void ThePortIsARaisedDeckWithARampAndTheShipLandsOnIt()
        {
            int a; var s = WithPort(out a); var t = s.Terrain;
            int port = t.PortRoom;
            Assert.True(port >= 0, "the test fortress has no port");
            var room = t.FortRooms[port];
            Assert.True(room.Open); Assert.Equal(room.FloorY + ZoneFort.PortDeckHeight, room.DeckY, 3);
            Assert.Equal(ShipLandingKind.Port, t.ShipLandingKind);
            Assert.True(room.OnDeck(t.ShipLanding, room.DeckY, 0.3f), "the ship is not on the deck");
            Assert.Equal(room.DeckY, t.StandHeight(Terrain.MainRoom, t.ShipLanding.X, t.ShipLanding.Z), 2);
            // 人：在船旁边、站在台面上、不算在屋里
            Assert.True(t.AtShip(s.E[a].M.Pos), "arrived away from the ship");
            Assert.Equal(room.DeckY, s.E[a].M.Y, 2);
            Assert.True(t.AtPort(Terrain.MainRoom, s.E[a].M.Pos, s.E[a].M.Y));
            Assert.Equal(-1, t.FortRoomAt(s.E[a].M.Room, s.E[a].M.Pos, s.E[a].M.Y));
            Assert.False(room.Holds(s.E[a].M.Pos)); Assert.False(room.AtDoor(room.Door));
            // 从斜坡脚外面朝台面走：走上去了
            Vec2 into = new Vec2(-room.Box.AxisX.X, -room.Box.AxisX.Z);
            s.E[a].M = new MotorState { Room = s.E[a].M.Room, Pos = room.DoorOut, Y = t.StandHeight(Terrain.MainRoom, room.DoorOut.X, room.DoorOut.Z) };
            uint seq = 1;
            for (int k = 0; k < 90; k++) { s.SubmitInput(a, InputCmd.From(into, 0f, 0, 0f), seq++, 0, -1f); s.Step(); }
            // 斜坡脚上（还没走上去）也算在港口：r364 在 Unity 里站在斜坡下半截按 G 没有反应
            Assert.True(t.AtPort(Terrain.MainRoom, room.Point(room.Box.Half.X - 0.5f, 0f), room.FloorY + 0.2f), "the foot of the ramp does not count as the port");
            Assert.True(s.E[a].M.Y > room.DeckY - 0.1f, "did not walk up the ramp: y=" + s.E[a].M.Y + " deck " + room.DeckY);
            Assert.True(t.AtPort(Terrain.MainRoom, s.E[a].M.Pos, s.E[a].M.Y));
            Assert.False(t.AtPort(Terrain.MainRoom, new Vec2(t.FortCentre.X + t.FortHalf + 30f, t.FortCentre.Z), 0f));
        }

        // STN-R40：港口被摧毁就落在堡垒外面的空地上。STN-R41：旧蓝图里的小港口读进来就更新成高台，船照样停在台面上
        [Fact]
        public void ADestroyedPortSendsTheShipToOpenGroundAndAnOldSmallPortIsUpdated()
        {
            int a; var s = WithPort(out a); var t = s.Terrain;
            Assert.Equal(ShipLandingKind.Port, t.ShipLandingKind);
            t.FortBuildingMask = t.FortBuildingMask.Without(t.FortRooms[t.PortRoom].Building);   // 港口那一栋被毁
            Assert.Equal(-1, t.PortRoom);
            t.PlaceShip(s.Rules);
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            ShipIsClear(s);
            int b; var old = WithPort(out b, true);
            var deck = old.Terrain.FortRooms[old.Terrain.PortRoom];
            Assert.Equal(ZoneFort.PortHalf.X, deck.Box.Half.X, 3); Assert.Equal(ZoneFort.PortHalf.Z, deck.Box.Half.Z, 3);
            Assert.Equal(ZoneFort.PortDeckHeight, deck.DeckY - deck.FloorY, 3); Assert.Equal(0f, deck.FloorY, 3);
            Assert.Equal(ShipLandingKind.Port, old.Terrain.ShipLandingKind);
            Assert.True(old.Terrain.AtShip(old.E[b].M.Pos)); Assert.Equal(deck.DeckY, old.E[b].M.Y, 2);
        }

        // NPC-34、WLD-52：哪里都放不下（产区建满了）——落在产区边上那片不能建设的沼泽森林的正中
        [Fact]
        public void WhenNothingFitsTheShipLandsInTheWildPatchAtTheEdgeOfTheZone()
        {
            int a; var s = Visit(null, out a); var t = s.Terrain;
            t.WaterLevel = 1e6f;   // 当作哪里都落不了：整张地图都在水下（原来是把外包范围撑满整张地图；2026-12-22 起外包范围外落不了还会找离建筑最近的空地，撑满不再等于没地方落）
            t.PlaceShip(s.Rules);
            Assert.Equal(ShipLandingKind.Wild, t.ShipLandingKind);
            float x0, z0, x1, z1; ZoneFort.LandingPatch(s.Rules, out x0, out z0, out x1, out z1);
            Assert.InRange(t.ShipLanding.X, x0, x1); Assert.InRange(t.ShipLanding.Z, z0, z1);
        }
    }
}
