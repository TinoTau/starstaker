// PveMatchTests 的第 7 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheOuterRoomKeepsTheBodyWhileThePlayerIsInsideAndPutsItBackAtTheEntrance、WanderingTheZoneWithoutAPveMatchStillLetsYouIntoTheBuildingsAsASecurityTest
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        // ARC-R212：人进了建筑的内部世界，外面的身体留在原地；客户端断开外面这条连接去连里面的房间，出来以后连回外面、回到入口。
        // 两条连接的先后不一定：连回外面可能比“离开了里面的房间”先到，这时等那一条到了再算通没通关
        [Fact]
        public void TheOuterRoomKeepsTheBodyWhileThePlayerIsInsideAndPutsItBackAtTheEntrance()
        {
            var rules = MatchRuleSet.Create("pve-infiltration-test", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            Assert.Equal(InfiltrationMode.Infiltrate, rules.Infiltration.Mode);
            var host = new ArenaHost(rules, 0);
            var buf = new byte[4096]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * rules.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); } };
            Func<string, InnerTests.NetPipe> connect = key =>
            {
                var pipe = new InnerTests.NetPipe { Now = now };
                int id = host.Connect(pipe); host.SetSessionKey(id, key);
                host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                lastId = id;
                return pipe;
            };
            var a = connect("guest:aaaaaaaa"); int ida = lastId;
            var c = connect("guest:cccccccc"); int idc = lastId;   // 主动 PvE 开打以后不能再进：两个人一开始就进
            run(0.2);
            int e = a.Core.Entity; Assert.True(e >= 0);
            int b = host.Sim.Terrain.FortBuildingAt(true, false);
            Put(host.Sim, e, host.Sim.FortEntrance[b].X, host.Sim.FortEntrance[b].Z);
            run(5.2);
            Assert.True(host.Sim.IsAway(e));
            // 客户端连里面的房间可能比服务器处理完“断开外面”还早（2026-12-13 Unity 里遇到：里面的房间被拒绝）：这时也认得出他在第 b 栋里面
            Assert.Equal(b, host.ParkedBuilding("guest:aaaaaaaa"));
            host.InnerStarted("guest:aaaaaaaa");
            // 断开外面：身体停放着（还在场、还在里面），房间不能关
            host.Disconnect(ida);
            Assert.Equal(1, host.ParkedCount); Assert.Equal(b, host.ParkedBuilding("guest:aaaaaaaa"));
            Assert.True(host.Sim.E[e].Deployed); Assert.True(host.Sim.IsAway(e));
            // 已经连进了里面：在里面待多久都等
            run(40);
            Assert.Equal(1, host.ParkedCount); Assert.True(host.Sim.E[e].Deployed);
            // 先连回外面（接回同一个身体，不算新进场；开打以后新进场会被拒绝，接回不会），后到“离开了里面、按过停止按钮”：这时才回到入口、渗透那一栋
            var a2 = connect("guest:aaaaaaaa");
            run(0.2);
            Assert.Equal(e, a2.Core.Entity); Assert.Equal(0, host.ParkedCount);
            Assert.True(host.Sim.IsAway(e));
            host.InnerDone("guest:aaaaaaaa", true, now);
            Assert.False(host.Sim.IsAway(e));
            Assert.True((host.Sim.FortDown[b] & BuildingDown.Infiltrated) != 0);
            Assert.True(Vec2.DistSq(host.Sim.FortEntrance[b], host.Sim.E[e].M.Pos) < 1e-4f);
            // 另一个人：进去以后出来了（没通关）但一直没连回外面——过一阵就当他走了
            int ec = c.Core.Entity; Assert.True(ec >= 0); int b2 = host.Sim.Terrain.FortBuildingAt(false, true);
            Put(host.Sim, ec, host.Sim.FortEntrance[b2].X, host.Sim.FortEntrance[b2].Z);
            run(5.2);
            host.Disconnect(idc);
            host.InnerStarted("guest:cccccccc");
            host.InnerDone("guest:cccccccc", false, now);
            Assert.Equal(1, host.ParkedCount);
            run(ArenaHost.ParkWaitBackSec + 1);
            Assert.Equal(0, host.ParkedCount); Assert.False(host.Sim.E[ec].Deployed);
            Assert.Equal(BuildingDown.None, host.Sim.FortDown[b2] & BuildingDown.Infiltrated);
        }
        static int lastId;

        // ARC-R216（用户 2026-12-13 17:29）：“玩家在自己或者其他人的产区闲逛时可以通过建筑的入口处开启渗透测试，进入内部世界，进行内部世界的闯关。而不是需要打PVE对局”
        [Fact]
        public void WanderingTheZoneWithoutAPveMatchStillLetsYouIntoTheBuildingsAsASecurityTest()
        {
            var r = MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            Assert.False(r.Pve.Active); Assert.Equal(InfiltrationMode.SecurityTest, r.Infiltration.Mode);
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }));   // 闲逛没有对局
            Log log;
            var s = Start(r, out log);
            int me = s.SlotEntity[0];
            // 没有对局：没有土著、没有对局时钟；堡垒照样在（同一座内置堡垒、八栋、除指挥室以外都挂了关卡），入口都开着
            Assert.Equal(PvePhase.None, s.Phase);
            Assert.True(s.Terrain.HasFort); Assert.Equal(8, s.Terrain.FortBuildings);
            for (int b = 0; b < 8; b++) if (b != 6) Assert.True(s.EntranceOpen(b));
            Assert.Equal(FacilityKind.Command, s.Terrain.Fort.Units[6].Kind); Assert.False(s.EntranceOpen(6));   // 指挥室不是内部世界，没有渗透用的入口（ARC-R354）
            Run(s, 0.2);
            StandAt(s, me, s.FortEntrance[4]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.ReturnFromInner(me, true);
            // 安保测试：通关了也不停摆（ARC-R13）
            Assert.Equal(BuildingDown.None, s.FortDown[4]); Assert.True(s.EntranceOpen(4));
            Run(s, 60);
            Assert.False(s.Ended);
        }
    }
}
