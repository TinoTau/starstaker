// 审查第三节：当场建造放一栋、拆一栋以后建筑重新编号，按栋记的对局状态要跟着对回去（FortCarry.cs）。
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class FortCarryTests
    {
        static int BuildingAt(Simulation s, Vec3 min)
        {
            for (int b = 0; b < s.Terrain.FortBuildings; b++)
            {
                var u = s.Terrain.Fort.Units[b];
                if (u.Min.X == min.X && u.Min.Y == min.Y && u.Min.Z == min.Z) return b;
            }
            return -1;
        }

        // 土著的一栋被渗透了，玩家接着放一栋：那一栋还是渗透过的（原来重新定型时渗透标记全清掉）
        [Fact]
        public void AnInfiltratedBuildingStaysInfiltratedAfterAnotherIsPlaced()
        {
            var s = NativeClaimTests.Claim(out int a);
            var min = s.Terrain.Fort.Units[0].Min;
            s.InfiltrateFortBuilding(0);
            var piece = FortBuildTests.Piece(s, true); var at = FortBuildTests.Spot(s, a, piece);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            int b = BuildingAt(s, min);
            Assert.True(b >= 0);
            Assert.NotEqual(BuildingDown.None, s.FortDown[b] & BuildingDown.Infiltrated);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) if (k != b) Assert.Equal(BuildingDown.None, s.FortDown[k] & BuildingDown.Infiltrated);
        }

        // 土著正在拆后放的那一栋，玩家拆掉先放的那一栋：编号挪了，土著拆的还是原来那一栋；它正在拆的被拆掉了就变成“没有”
        [Fact]
        public void WhatANativeIsTearingDownFollowsTheBuildingWhenTheNumbersShift()
        {
            var s = FortBuildTests.Claim(out int a);
            var piece = FortBuildTests.Piece(s, true);
            var at1 = FortBuildTests.Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at1.X, at1.Z, 0, out int[] p1));
            var at2 = FortBuildTests.Spot(s, a, piece); Assert.Null(s.PlaceBuilding(a, piece, at2.X, at2.Z, 0, out int[] p2));
            Assert.Equal(2, s.Terrain.FortBuildings);
            var secondMin = s.Terrain.Fort.Units[1].Min;
            int m1 = -1, m2 = -1;
            for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Monster) { if (m1 < 0) m1 = e; else if (m2 < 0) { m2 = e; break; } }
            Assert.True(m1 >= 0 && m2 >= 0);
            s.E[m1].SiegeBuilding = 1; s.E[m2].SiegeBuilding = 0;
            Assert.Null(s.RemoveBuilding(a, 0, out int[] back));
            Assert.Equal(1, s.Terrain.FortBuildings);
            Assert.Equal(BuildingAt(s, secondMin), s.E[m1].SiegeBuilding);
            Assert.Equal(0, s.E[m1].SiegeBuilding);
            Assert.Equal(-1, s.E[m2].SiegeBuilding);
        }
    }
}
