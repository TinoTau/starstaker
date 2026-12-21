// 指挥室里的储物箱与传送门（ARC-R350、R353、R363、R375，ARC-R30、R31、R35、R38、R366）。做法见 CommandBox.cs。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        // ARC-R350：“储物箱，用来切换武器装备，存入素材”；ARC-R363：“储物箱就是仓库，只要玩家跑回指挥室存放，就能带出局外，另外玩家背包里的也能带出局外”；
        // ARC-R375：“室内可以打开储物箱……有必要的话给一个交互键”
        [Fact]
        public void TheStorageBoxTakesTheCarriedMaterialsAndBothStoredAndCarriedGoHome()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain; int q = s.SlotOf[p];
            s.MaterialsOf[q][2] = 7; s.MaterialsOf[q][5] = 3;
            int used = s.PackUsed(q);
            Assert.True(used > 0);
            // 不在箱子旁：交互键不起作用；换装也不行
            Assert.False(s.AtCommandBox(p)); Assert.False(s.CanSwitchHere(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.Equal(7, s.MaterialsOf[q][2]); Assert.Equal(0, log.Count(MatchEventType.Stored));
            // 走到箱子旁：能换装；按交互键，背包里的都存进去，背包的格子腾出来
            WalkTo(s, p, t.CommandBox(0), () => s.AtCommandBox(p));
            Assert.True(s.AtCommandBox(p)); Assert.True(s.CanSwitchHere(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.Equal(0, s.MaterialsOf[q][2]); Assert.Equal(0, s.MaterialsOf[q][5]);
            Assert.Equal(7, s.StoredOf[q][2]); Assert.Equal(3, s.StoredOf[q][5]);
            Assert.Equal(0, s.PackUsed(q));
            var ev = log.Of(MatchEventType.Stored);
            Assert.Single(ev); Assert.Equal(p, ev[0].A); Assert.Equal(10, (int)ev[0].C);
            // 再捡到的在背包里；带出对局的是两处合起来
            s.MaterialsOf[q][2] = 4;
            var home = s.TakeHomeMaterials(q);
            Assert.Equal(11, home[2]); Assert.Equal(3, home[5]);
            // 没东西可存：不发事件
            s.MaterialsOf[q][2] = 0;
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.Single(log.Of(MatchEventType.Stored));
        }

        // ARC-R30：“按开出堡垒的顺序绑定传送门；另一头在指挥室里；玩家复活后可以通过传送门快速抵达前线；只有己方玩家可以通过”；
        // ARC-R366：“指挥室只有复活点时不耗电，有传送门时按传送门数量耗电”；ARC-R38、R54：传送门排在供电的最前
        [Fact]
        public void APortalInTheCommandRoomTakesThePlayerToItsVehicleAndDrawsPowerPerBoundPortal()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain; var c = r.Pve.Fort.Command;
            int n = Simulation.VehicleSlotCount(r);
            Assert.True(n >= 2);
            Stand(s, p, 0.2);
            float before = s.PowerDemand;
            Assert.Equal(0, s.PortalMask);
            // 第 1 个名额的载具在场（开到了堡垒外面很远的地方）：第 1 扇门能用，指挥室多耗一扇门的电，排在传送门那一级
            int car = s.VehicleFirst + 1;
            Vec2 front = t.FortCentre + new Vec2(t.FortHalf + 60f, 0f);
            Put(s, car, front.X, front.Z);
            Stand(s, p, 0.2);
            Assert.Equal(1 << 1, s.PortalMask); Assert.True(s.PortalWorks(0, 1)); Assert.False(s.PortalWorks(0, 0));
            Assert.Equal(before + c.PortalPower, s.PowerDemand);
            // 站在没绑车的那扇门上按交互键：不动
            WalkTo(s, p, t.CommandPortal(0, 0, n), () => s.PortalUnder(p) == 0);
            Assert.Equal(0, s.PortalUnder(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.True(s.Sheltered(p));
            // 站在第 1 扇门上按交互键：到了车旁边，恢复原来的大小；不是从大门走出来的，没有无敌
            WalkTo(s, p, t.CommandPortal(0, 1, n), () => s.PortalUnder(p) == 1);
            Assert.Equal(1, s.PortalUnder(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.False(s.Sheltered(p));
            Assert.True((s.E[p].M.Pos - front).Len <= c.PortalLanding + 1f);
            Assert.Equal(0, s.E[p].M.SafeLeft);
            var ev = log.Of(MatchEventType.PortalUsed);
            Assert.Single(ev); Assert.Equal(p, ev[0].A); Assert.Equal(1, ev[0].B);
            // 车没了：门不能用，电也不耗了
            s.E[car].Alive = false; s.E[car].Deployed = false;
            Stand(s, p, 0.2);
            Assert.Equal(0, s.PortalMask); Assert.Equal(before, s.PowerDemand);
        }
    }
}
