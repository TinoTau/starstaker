// 载具车间的停车场（TPL-R44、R45、R46）：大门外（车间自己的 +x）一个 6 米见方的车位，别的零件不能压；车间转了向，车位跟着转。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FortParkingTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static VehicleEditor Fort(float yaw, float barX, float barZ)
        {
            var e = new VehicleEditor(true) { Name = "parking" };
            e.PlaceOnGround(Piece("energy facility"), -16f, -12f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -16f, 12f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("vehicle workshop"), 0f, 0f, yaw, 0f, 0f);
            e.PlaceOnGround(Piece("bar"), barX, barZ, 0f, 0f, 0f);
            return e;
        }
        static bool Blocked(VehicleEditor e) { return e.FortSpec(R).Problems.Exists(p => p.Contains("parking space")); }

        [Fact]
        public void TheParkingSpaceInFrontOfTheVehicleWorkshopMustStayClear()
        {
            Assert.Equal(6f, R.Pve.Fort.ParkingSize);
            // 车间朝 +x：大门外 3 米到 9 米是车位
            Assert.True(Blocked(Fort(0f, 8f, 0f)));              // 压在车位上
            Assert.False(Blocked(Fort(0f, 0f, 14f)));            // 在旁边
            Assert.False(Blocked(Fort(0f, 16f, 0f)));            // 车位外面（只差一点也不算）
            var ok = Fort(0f, 0f, 14f).FortSpec(R); Assert.True(ok.Valid, string.Join("; ", ok.Problems.ToArray()));
            // 车间转了 90 度：车位跟着大门转到另一边，原来那块地不再是车位
            var spot = FortParking.Of(Bake.Run(Fort(90f, 0f, 14f).ToBlueprint(), new Vec3(0f, 0f, 0f)), FacilityKind.VehicleWorkshop, R.Pve.Fort.ParkingSize);
            Assert.Single(spot);
            Assert.True(Math.Abs(spot[0].Centre.X) < 0.01f && Math.Abs(Math.Abs(spot[0].Centre.Z) - 6f) < 0.01f, "spot at " + spot[0].Centre.X + ", " + spot[0].Centre.Z);
            Assert.False(Blocked(Fort(90f, 8f, 0f)));
            // 内置的默认堡垒本来就留着车位
            Assert.True(FortSpec.Of(Blueprints.Fort(R.Pve.Fort), R).Valid);
        }

        // 机器人车间门口的展示位（TPL-R50“照停车场：门口自带一块，别的零件不能压”）：3 米见方
        [Fact]
        public void TheShowcaseInFrontOfTheRobotWorkshopMustStayClear()
        {
            Assert.Equal(3f, R.Pve.Fort.ShowcaseSize);
            Func<float, VehicleEditor> fort = barX =>
            {
                var e = new VehicleEditor(true) { Name = "showcase" };
                e.PlaceOnGround(Piece("energy facility"), -16f, -12f, 0f, 0f, 0f);
                e.PlaceOnGround(Piece("command room"), -16f, 12f, 0f, 0f, 0f);
                e.PlaceOnGround(Piece("robot workshop"), 0f, 0f, 0f, 0f, 0f);
                e.PlaceOnGround(Piece("bar"), barX, 0f, 0f, 0f, 0f);
                return e;
            };
            Assert.Contains(fort(6.5f).FortSpec(R).Problems, p => p.Contains("showcase in front of the robot workshop"));   // 门外 3 到 6 米是展示位
            Assert.DoesNotContain(fort(10f).FortSpec(R).Problems, p => p.Contains("showcase"));
        }
    }
}
