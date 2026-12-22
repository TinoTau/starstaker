// 游历也供电（STN-R119.2“游历也要供电，电力不足就显现出来”；取代 r565 的“游历里不供电”）：游历的房间每一步照同一份供电计划算一遍，
// 断电的情况变了发给在场的人（SFortPower）；地主改了计划，游历里也是电力系统重启一次（STN-R118.2）。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using Room = P0b.Sim.Tests.FortBuildNetTests.Room;
using NetT = P0b.Sim.Tests.FortBuildNetTests;

namespace StarStaker.Sim.Tests
{
    public class VisitPowerTests
    {
        static Room VisitRoom(ZoneState z, params string[] more)
        {
            var p = new MatchParams { Seed = 1, Landform = z.Landform, TerrainSeed = z.Seed, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)) }.Concat(more).ToArray() };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create("zone-visit", p), 0) };
        }

        [Fact]
        public void AVisitHasPowerTooAndAShortageReachesTheClient()
        {
            var z = ZonePowerTests.Zone(); var rows = ZonePower.Rows(z.Layout, "", MatchRuleSet.Create("pve-zone"));
            var w0 = ZonePowerTests.Row(rows, FacilityKind.Workshop, 0); var w1 = ZonePowerTests.Row(rows, FacilityKind.Workshop, 1);
            w1.Off = true;
            // 能源设施一点电都不发：电不够，用电的都断电；地主关着的那一座是“关着”
            var room = VisitRoom(z, "Pve.Fort.PowerPlan=" + ZonePower.ToPlan(rows), "Pve.Fort.EnergyOutput=0");
            Assert.False(room.Host.Rules.Pve.Active);   // 这是游历，不是对局
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            var sim = room.Host.Sim;
            Assert.Equal(sim.Terrain.FortBuildings, sim.FortDown.Length);
            Assert.True((sim.FortDown[w0.Building] & BuildingDown.Unpowered) != 0);
            Assert.Equal(BuildingDown.SwitchedOff | BuildingDown.Unpowered, sim.FortDown[w1.Building]);
            Assert.True(sim.PowerDemand > 0f); Assert.Equal(0f, sim.PowerSupply);
            // 在场的客户端收到了（SFortPower）
            Assert.Equal(sim.FortDown.Length, a.Core.VisitDown.Length);
            Assert.Equal(sim.FortDown[w0.Building], a.Core.VisitDown[w0.Building]); Assert.Equal(sim.FortDown[w1.Building], a.Core.VisitDown[w1.Building]);
            Assert.Equal(0, a.Core.VisitSupply); Assert.Equal((int)sim.PowerDemand, a.Core.VisitDemand);
            // 地主改了计划（不关那一座了）：游历里也是电力系统重启一次，之后照新计划；客户端跟着变
            w1.Off = false; int seq = sim.FortPowerSeq;
            sim.RestartPower(ZonePower.ToPlan(rows));
            room.Run(room.Host.Rules.Pve.Fort.PowerRestartSec + 0.5);
            Assert.Contains(a.Core.Events, e => e.Type == MatchEventType.PowerRestart);   // 在场的人收到“电力系统重启中”（Unity 第二十一次查看：游历里没看到这条消息）
            Assert.False(sim.PowerRestarting); Assert.True(sim.FortPowerSeq > seq);
            Assert.Equal(BuildingDown.Unpowered, sim.FortDown[w1.Building]);   // 不再是“关着”，只是没电
            Assert.Equal(BuildingDown.Unpowered, a.Core.VisitDown[w1.Building]);
        }
    }
}
