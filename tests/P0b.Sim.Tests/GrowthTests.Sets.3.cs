// GrowthTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EyeB2TagsHostilesInRangeSmokeClearsTheTagAndB4TagsBreedFromCarrierToCarrier
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class GrowthTests
    {
        [Fact]
        public void EyeB2TagsHostilesInRangeSmokeClearsTheTagAndB4TagsBreedFromCarrierToCarrier()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 0, 2);
            var s = Start(r, out log, out p);
            float d = r.Growth.Eye.ThrowDist, range = r.Growth.Eye.Radius, child = range * r.Growth.SetNumbers.AttachRadiusMul;
            int near = Native(s, p, Grunt, d + range - 2f), beyond = Native(s, p, Grunt, d + range + child - 3f);    // 第二只在母眼范围外、第一只的子眼范围内
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            Assert.True(s.HasStatus(near, StatusKind.EyeTag)); Assert.False(s.HasStatus(beyond, StatusKind.EyeTag));
            var tag = s.Status[(int)StatusKind.EyeTag][near];
            Assert.Equal(tag.SinceTick + s.Ticks(3.75f), tag.UntilTick); Assert.Equal(15f, r.Growth.Statuses[(int)StatusKind.EyeTag].PlayerSec);
            Assert.Equal(child, tag.Radius, 3);
            Wait(s, p, 1);
            Assert.False(s.HasStatus(beyond, StatusKind.EyeTag));                                                     // B2 不繁殖
            Assert.True(s.Vis[0][beyond]);                                                                            // 但子眼给了它周围的视野
            // 烟雾清除附着的眼（R014.2）：换上烟雾弹会销毁自己的眼（GDD-04-R015.3），所以由另一名玩家来扔
            var r2 = WithSet(SecondaryKind.Eye, 0, 2, 2);
            var s2 = new Simulation(r2);
            int a = Join(s2, 0, Rifle), b = Join(s2, 0, Rifle);
            s2.Step();
            var c = s2.Terrain.FortCentre;
            Put(s2, a, c.X - 10f, c.Z); Put(s2, b, c.X - 10f, c.Z + 2f); s2.E[a].M.SafeLeft = 0; s2.E[b].M.SafeLeft = 0;
            s2.Equip(b, (int)SecondaryKind.Smoke, 0, 0);
            int tagged = Native(s2, a, Grunt, d + range - 2f);
            Press(s2, a, InputCmd.Secondary); Wait(s2, a, 0.2);
            Assert.True(s2.HasStatus(tagged, StatusKind.EyeTag));
            Put(s2, b, s2.E[tagged].M.Pos.X - r2.Growth.Smoke.ThrowDist, s2.E[tagged].M.Pos.Z);
            Press(s2, b, InputCmd.Secondary); Wait(s2, a, 0.5);
            Assert.False(s2.HasStatus(tagged, StatusKind.EyeTag));
            s2.Equip(a, (int)SecondaryKind.Mine, 0, 0);                                                              // 换副武器：自己的真眼全部销毁
            for (int k = 0; k < s2.ObjectCount; k++) Assert.NotEqual(SecondaryKind.Eye, s2.Objects[k].Kind);

            r = WithSet(SecondaryKind.Eye, 0, 4);
            s = Start(r, out log, out p);
            near = Native(s, p, Grunt, d + range - 2f); beyond = Native(s, p, Grunt, d + range + child - 3f);
            int robot = s.Pods[0].First; Put(s, robot, s.E[near].M.Pos.X, s.E[near].M.Pos.Z + 2f); s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.3);
            Assert.True(s.HasStatus(near, StatusKind.EyeTag)); Assert.True(s.HasStatus(beyond, StatusKind.EyeTag));  // 进入子眼的范围即被附着（GDD-04-R012.2）
            Assert.Equal(s.Status[(int)StatusKind.EyeTag][near].Root, s.Status[(int)StatusKind.EyeTag][beyond].Root);
            Assert.False(s.HasStatus(robot, StatusKind.EyeTag));                                                      // 不传给释放者一方
            s.RemoveObject(0);                                                                                // 母眼没了，子眼还在（GDD-04-R015.1）
            Wait(s, p, 1);
            Assert.True(s.HasStatus(near, StatusKind.EyeTag) || s.HasStatus(beyond, StatusKind.EyeTag));

            // 混穿（EQP-20）：头顶的眼也带 B 套的附着
            r = WithSet(SecondaryKind.Eye, 2, 2);
            s = Start(r, out log, out p);
            near = Native(s, p, Grunt, range - 2f);
            Wait(s, p, 0.2);
            Assert.Equal(1, s.ObjectCount);                                                                           // 只有头顶那只，没有扔
            Assert.True(s.HasStatus(near, StatusKind.EyeTag));
        }
    }
}
