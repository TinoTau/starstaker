// 玩法挂到空间站的操作台上（STN-R113）：指挥室指挥席前面的两个操作台是作战台（产区主动 PvE、产区 PvP、双船），
// 公共大厅八角笼旁有一张战术小队报名台；站在跟前就是“够得着的那一件”（客户端按它开面板）。
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationConsoleTests
    {
        [Fact]
        public void TheBridgeHasTwoOperationsConsolesAndTheHallASquadTerminal()
        {
            var ops = StationProps.All.Where(p => p.Use == StationUse.Ops).ToList();
            Assert.Equal(2, ops.Count);
            Assert.All(ops, p => Assert.Equal(StationRoomKind.Bridge, StationLayout.KindOf(p.Ring, p.Room)));
            var squad = StationProps.All.Where(p => p.Use == StationUse.Squad).ToList();
            Assert.Single(squad);
            Assert.Equal(StationRoomKind.Hall, StationLayout.KindOf(squad[0].Ring, squad[0].Room));
            foreach (var p in ops.Concat(squad))
            {
                // 站在它跟前（朝房间中心那一边、外沿 0.5 米）：够得着的就是它
                var c = StationLayout.Centre(p.Ring, p.Room); var toMid = new Vec2(c.X - p.Centre.X, c.Z - p.Centre.Z);
                Vec2 at = p.Centre + toMid.Normalized * (System.Math.Max(p.HalfAlong, p.HalfBack) + 0.5f);
                Assert.True(StationProps.Near(at, p.Use), p.Name + " is not reachable from " + at.X + "," + at.Z);
            }
        }
    }
}
