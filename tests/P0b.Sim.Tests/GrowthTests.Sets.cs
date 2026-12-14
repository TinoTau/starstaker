using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>套装效果（V0.27.2，GDD-03）：单独一套的 2 件、4 件，以及 A、B 两套混穿。混穿没有专门的代码，这里验证的是各效果独立作用之后正好是规则库写的组合。</summary>
    public partial class GrowthTests
    {
        static MatchRuleSet WithSet(SecondaryKind kind, int a, int b, int party = 1, string extra = "")
        {
            var r = Outfitted("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = party, DynamicJoin = true, LagCompMaxMs = 350f }, extra, (int)kind, a, b);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.Fort.WeaponsFire = false;   // 堡垒上的攻击组件不开火（原来是把占位炮台的伤害设成 0，ARC-R298 换掉了）
            r.Growth.ElementDropChance = 0f; r.Growth.CommonDropChance = 0f; r.Growth.RareDropChance = 0f;
            return r;
        }

        [Fact]
        public void SetEffectsAreTheUnionOfTheRowsWhosePieceCountIsMet()
        {
            var g = new GrowthRules();
            Assert.Equal(20, g.Sets.Length);
            Assert.Equal(Trait.None, g.TraitsFor(SecondaryKind.Mine, 0, 0)); Assert.Equal(Trait.None, g.TraitsFor(SecondaryKind.Mine, 1, 1));
            Assert.Equal(Trait.MineGiant, g.TraitsFor(SecondaryKind.Mine, 2, 0)); Assert.Equal(Trait.MineGiant, g.TraitsFor(SecondaryKind.Mine, 3, 1));
            Assert.Equal(Trait.MineGiant | Trait.MineSplit, g.TraitsFor(SecondaryKind.Mine, 4, 0));                       // 4 件包含 2 件
            Assert.Equal(Trait.MineGiant | Trait.MineStealth, g.TraitsFor(SecondaryKind.Mine, 2, 2));                     // 2+2
            Assert.Equal(Trait.MineGiant | Trait.MineStealth | Trait.MineRemote, g.TraitsFor(SecondaryKind.Mine, 2, 4));  // 2+4
            Assert.Equal(Trait.MineGiant | Trait.MineSplit | Trait.MineStealth, g.TraitsFor(SecondaryKind.Mine, 4, 2));   // 4+2
            Assert.Equal(Trait.BarrierFollow, g.TraitsFor(SecondaryKind.Barrier, 2, 0));                                  // 只对这一种副武器生效（GDD-05-R010.1）
            Assert.Throws<ArgumentException>(() => g.TraitsFor(SecondaryKind.Mine, 4, 4));                                // 一共只有六件
            foreach (var e in g.Sets) Assert.True(Simulation.Implemented(e.Trait), e.Name);                               // 表里的 20 条都有实现
            Assert.False(Simulation.Implemented((Trait)(1u << 30)));                                                      // 没登记的效果：带着它开局会报错，不悄悄当作没有
        }

        [Fact]
        public void MineA2IsAnIndestructibleCoverForTenSecondsThatNeverExplodes()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 2, 0);
            var s = Start(r, out log, out p);
            int near = Native(s, p, Grunt, r.Growth.Mine.ThrowDist + 4f);
            Press(s, p, InputCmd.Secondary);
            var o = s.Objects[0];
            Assert.Equal(ObjFlags.NoBlast | ObjFlags.Solid | ObjFlags.Indestructible, o.Flags);
            Assert.Equal(r.Growth.SetNumbers.GiantRadius, o.Body); Assert.Equal(0f, o.Gravity);       // 没有引力（R027）
            Assert.Equal(s.Tick + 10 * 30, o.DieTick);
            // 物理掩体：双方的攻击都穿不过去，打它也打不坏
            Vec2 left = new Vec2(o.Pos.X - 5f, o.Pos.Z), right = new Vec2(o.Pos.X + 5f, o.Pos.Z);
            Assert.True(s.ObjectStops(0, s.Rules.WildFaction, right, left, 50f)); Assert.True(s.ObjectStops(0, 0, left, right, 50f));
            Assert.False(s.ObjectStops(0, 0, new Vec2(left.X, left.Z + 6f), new Vec2(right.X, right.Z + 6f), 50f)); // 从旁边过去的不挡
            // 怪物走不进去
            s.E[near].M.StaggerLeft = 0;
            Put(s, p, o.Pos.X - 4f, o.Pos.Z);                                                             // 玩家躲在掩体后面，怪物从另一边直线过来
            Wait(s, p, 3);
            Assert.True(Vec2.DistSq(s.E[near].M.Pos, o.Pos) >= o.Body * o.Body - 0.01f, "the native walked into the giant mine");
            Wait(s, p, 8);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(0, log.Count(MatchEventType.Explode));
        }

        // ARC-R120（用户 2026-12-12 15:59）：“外部世界的屏障和掩体也要改高度设定，允许跳上巨大化的三角雷”
        // 在外面（PvE 场地）：巨大化的三角雷平地上走不进去，跳得上去、站得住；从它上面整段飞过去的一击不挡，高度以内的照样挡
        [Fact]
        public void OutsideTheGiantMineCanBeJumpedOntoAndAttacksAboveItPass()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 2, 0);
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            var o = s.Objects[0];
            float top = o.Y + r.Growth.SetNumbers.CoverTopHeight;
            Assert.True(r.Growth.SetNumbers.CoverTopHeight > 0f && r.Growth.SetNumbers.CoverTopHeight < r.JumpHeight);
            // 从外面平着走：被挡在边上
            Put(s, p, o.Pos.X - o.Body - 1.5f, o.Pos.Z);
            for (int k = 0; k < 40; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(1f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.E[p].M.Pos.X < o.Pos.X - o.Body + 0.05f, "walked into the giant mine at ground level");
            // 跳着走：上到顶面，站得住
            bool stood = false;
            for (int k = 0; k < 90 && !stood; k++)
            {
                bool onGround = s.E[p].M.Y <= s.Terrain.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z) + 0.001f;
                s.SubmitInput(p, InputCmd.From(new Vec2(1f, 0f), 0f, onGround ? InputCmd.Jump : (byte)0), seq++, 0, -1f); s.Step();
                stood = Math.Abs(s.E[p].M.Y - top) < 1e-3f && s.E[p].M.VelY == 0f;
            }
            Assert.True(stood, "never stood on the giant mine: y=" + s.E[p].M.Y + " top=" + top);
            Wait(s, p, 0.5); Assert.Equal(top, s.E[p].M.Y, 3);
            // 攻击：高度以内的被挡；整段在顶面之上的过去
            Vec2 left = new Vec2(o.Pos.X - 5f, o.Pos.Z), right = new Vec2(o.Pos.X + 5f, o.Pos.Z);
            Assert.True(s.ObjectStops(0, s.Rules.WildFaction, -1, right, o.Y + 0.5f, left, o.Y + 0.5f, 50f));
            Assert.False(s.ObjectStops(0, s.Rules.WildFaction, -1, right, top + 0.5f, left, top + 0.5f, 50f));
            Assert.True(s.ObjectStops(0, s.Rules.WildFaction, -1, right, top + 2f, left, o.Y + 0.2f, 50f));      // 从上面斜着打下来、穿过它的高度
        }

        [Fact]
        public void MineA4ExplodesAndSplitsIntoSixOrdinaryMines()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 4, 0, 1, "Growth.StartSecLevel=2");
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.True((s.Objects[0].Flags & ObjFlags.Solid) != 0);                                  // 4 件包含 2 件：先是巨大化的掩体
            Assert.True((s.Objects[0].Flags & ObjFlags.NoBlast) == 0);                                // 但母雷会爆炸（R027 备注）
            Vec2 mother = s.Objects[0].Pos;
            Wait(s, p, r.Growth.SetNumbers.GiantSec + 0.1);
            Assert.Equal(1, log.Count(MatchEventType.Explode));
            Assert.Equal(6, s.ObjectCount);
            for (int k = 0; k < 6; k++)
            {
                Assert.Equal(Trait.None, s.Objects[k].Traits); Assert.Equal(ObjFlags.None, s.Objects[k].Flags); Assert.Equal(0f, s.Objects[k].Body); // 普通子雷
                Assert.Equal(2, s.Objects[k].LvRange);                                                 // 继承肉鸽等级（R005.4）
                Assert.InRange(Math.Sqrt(Vec2.DistSq(s.Objects[k].Pos, mother)), 1f, r.Growth.SetNumbers.SplitRing + 0.1f);
            }
            Wait(s, p, r.Growth.Mine.FlightSec + r.Growth.Mine.FuseSec + 0.1);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(7, log.Count(MatchEventType.Explode));       // 子雷各自爆炸，不再分裂
        }

        [Fact]
        public void MineB2IsHiddenAndPullsHostilesButNotFriends()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 2);
            r.Growth.Mine.FuseSec = 4f;
            var s = Start(r, out log, out p);
            float d = r.Growth.Mine.ThrowDist, blast = r.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius;
            int inside = Native(s, p, Grunt, d + blast + 0.5f), outside = Native(s, p, Grunt, d + blast * 1.2f + 3f); // 一只在爆炸范围外、引力范围内，一只更远
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + d + blast + 0.5f, s.E[p].M.Pos.Z + 1f); s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
            Press(s, p, InputCmd.Secondary);
            var o = s.Objects[0];
            Assert.Equal(ObjFlags.Hidden, o.Flags); Assert.Equal(o.Radius * r.Growth.SetNumbers.GravityRadiusMul, o.Gravity);
            float before = (s.E[inside].M.Pos - o.Pos).Len, far = (s.E[outside].M.Pos - o.Pos).Len, friend = (s.E[robot].M.Pos - o.Pos).Len;
            Wait(s, p, 2);
            Assert.True((s.E[inside].M.Pos - o.Pos).Len < before - 1f, "the hostile in the gravity range was not pulled");
            Assert.Equal(far, (s.E[outside].M.Pos - o.Pos).Len, 2);
            Assert.Equal(friend, (s.E[robot].M.Pos - o.Pos).Len, 2);                                  // 友方不受影响
            Wait(s, p, 3);
            Assert.Equal(1, log.Count(MatchEventType.Explode));                                        // 照常爆炸
        }

        [Fact]
        public void MineB4WaitsForTheRemoteDetonationUpToThirtySeconds()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 4);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(ObjFlags.Hidden | ObjFlags.Remote, s.Objects[0].Flags);                      // 继承 B2 的隐形
            Assert.True(s.Objects[0].Gravity > 0f);                                                    // 与引力
            Wait(s, p, 5);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(0, log.Count(MatchEventType.Explode));       // 过了普通引信也不炸
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.1);                                         // 再按一次：引爆
            Assert.Equal(0, s.ObjectCount); Assert.Equal(1, log.Count(MatchEventType.Explode));
            Assert.Equal(0, s.SecCharges[q]);                                                          // 引爆不是又扔了一颗
            // 不引爆：30 秒到了自己炸
            s.SecCharges[q] = 1; Wait(s, p, 1); Press(s, p, InputCmd.Secondary);
            Wait(s, p, r.Growth.SetNumbers.RemoteMaxSec - 0.5);
            Assert.Equal(1, s.ObjectCount);
            Wait(s, p, 1);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(2, log.Count(MatchEventType.Explode));
        }

        [Fact]
        public void MixedMineSetsComeOutAsTheRuleBookDescribesThem()
        {
            Log log; int p;
            // A2+B2：隐形、不可破坏的引力掩体，持续 10 秒，无爆炸伤害（R007.3）
            var s = Start(WithSet(SecondaryKind.Mine, 2, 2), out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(ObjFlags.NoBlast | ObjFlags.Solid | ObjFlags.Indestructible | ObjFlags.Hidden, s.Objects[0].Flags);
            Assert.True(s.Objects[0].Gravity > 0f); Assert.Equal(s.Tick + 10 * 30, s.Objects[0].DieTick);
            Wait(s, p, 10.2); Assert.Equal(0, s.ObjectCount); Assert.Equal(0, log.Count(MatchEventType.Explode));
            // A2+B4：持续 30 秒的隐形引力掩体（R007.1）
            s = Start(WithSet(SecondaryKind.Mine, 2, 4), out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(ObjFlags.NoBlast | ObjFlags.Solid | ObjFlags.Indestructible | ObjFlags.Hidden | ObjFlags.Remote, s.Objects[0].Flags);
            Assert.True(s.Objects[0].Gravity > 0f); Assert.Equal(s.Tick + 30 * 30, s.Objects[0].DieTick);
            // A4+B2：母雷隐形且有引力，分裂出的子雷为普通雷（R007.2）
            s = Start(WithSet(SecondaryKind.Mine, 4, 2), out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.True((s.Objects[0].Flags & ObjFlags.Hidden) != 0 && s.Objects[0].Gravity > 0f);
            Wait(s, p, 10.2);
            Assert.Equal(6, s.ObjectCount);
            for (int k = 0; k < 6; k++) { Assert.Equal(ObjFlags.None, s.Objects[k].Flags); Assert.Equal(0f, s.Objects[k].Gravity); }
        }

        [Fact]
        public void BarrierA2FollowsItsCasterAndA4SharesAQuarterOfItsShieldWithEachFriendOnce()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Barrier, 2, 0);
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            Put(s, p, s.E[p].M.Pos.X + 7f, s.E[p].M.Pos.Z + 3f);
            Press(s, p, 0, 2, 1.5708f);                                                               // 转向北
            Assert.Equal(s.E[p].M.Pos.X, s.Objects[0].Pos.X, 1); Assert.Equal(s.E[p].M.Pos.Z + r.Growth.Barrier.Ahead, s.Objects[0].Pos.Z, 1);
            // A4：两名玩家
            r = WithSet(SecondaryKind.Barrier, 4, 0, 2);
            var s2 = new Simulation(r);
            int a = Join(s2, 0, Rifle), b = Join(s2, 0, Rifle);
            s2.Step();
            var c = s2.Terrain.FortCentre;
            Put(s2, a, c.X - 10f, c.Z); Put(s2, b, c.X + 10f, c.Z); s2.E[a].M.SafeLeft = 0;
            s2.E[a].Shield = 300f; s2.E[b].Shield = 50f;
            s2.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), 1, 0, -1f); s2.Step();
            float full = 1200f;
            // 施法者自己就在屏障旁：先分给他（他是满的，屏障照样扣）；队友走过来再分一次，各一次
            Assert.Equal(full * 0.75f, s2.Objects[0].Hp, 1);
            Put(s2, b, s2.Objects[0].Pos.X, s2.Objects[0].Pos.Z);
            s2.Step();
            Assert.Equal(full * 0.75f * 0.75f, s2.Objects[0].Hp, 1);
            Assert.InRange(s2.E[b].Shield, 50f + full * 0.75f * 0.25f, 50f + full * 0.75f * 0.25f + 0.5f); // 加上这一个 tick 的自动恢复
            for (int k = 0; k < 30; k++) s2.Step();
            Assert.Equal(full * 0.75f * 0.75f, s2.Objects[0].Hp, 1);                                  // 不递归、不重复
        }

        [Fact]
        public void BarrierB2BlocksBothSidesAndCannotBeBrokenAndB4LetsFriendsThrough()
        {
            Log log; int p;
            var s = Start(WithSet(SecondaryKind.Barrier, 0, 2), out log, out p);
            Press(s, p, InputCmd.Secondary);
            var o = s.Objects[0];
            Vec2 inner = new Vec2(o.Pos.X - 1.5f, o.Pos.Z), outer = new Vec2(o.Pos.X + 1.5f, o.Pos.Z);
            Assert.True(s.ObjectStops(0, s.Rules.WildFaction, outer, inner, 500f)); Assert.True(s.ObjectStops(0, 0, inner, outer, 500f)); // 双方的攻击都挡
            Assert.Equal(o.MaxHp, s.Objects[0].Hp);                                                    // 打不坏
            int n = Native(s, p, Grunt, 6f, 0f, false); s.E[n].M.StaggerLeft = 0;
            Wait(s, p, 4);
            Assert.True(s.E[n].M.Pos.X > o.Pos.X - 0.3f, "the native walked through the solid barrier");
            Assert.Equal(1, s.ObjectCount);
            // B4：友方通行，敌方仍然被挡
            s = Start(WithSet(SecondaryKind.Barrier, 0, 4), out log, out p);
            Press(s, p, InputCmd.Secondary);
            o = s.Objects[0];
            inner = new Vec2(o.Pos.X - 1.5f, o.Pos.Z); outer = new Vec2(o.Pos.X + 1.5f, o.Pos.Z);
            Assert.False(s.ObjectStops(0, 0, inner, outer, 500f)); Assert.True(s.ObjectStops(0, s.Rules.WildFaction, outer, inner, 500f));
            Assert.Equal(o.MaxHp, s.Objects[0].Hp);
        }

        [Fact]
        public void StationA2RevivesAtOnceAndPausesTheBuffUntilTheNextHit()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Station, 2, 0, 1, "Growth.StartMainLevel=2");
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z); Wait(s, p, 0.1);
            Assert.Equal(3, s.MainLevel(p, Rog.Range)); Assert.Equal(Trait.StationRevive, s.BuffTraits[q]);
            int n = Native(s, p, Elite, 2f);
            Kill(s, n, p);
            Wait(s, p, 0.2);
            Assert.True(s.E[p].Alive, "no instant revive");                                           // 不用等 5 秒
            Outdoors.Out(s, p);                                                                       // 复活在指挥室里（ARC-R350）：放回外面接着看增益的事
            Assert.Equal(2, s.MainLevel(p, Rog.Range)); Assert.True(s.BuffSaved[q] > 0);              // 剩余的增益存着
            n = Native(s, p, Elite, 2f);
            s.Damage(p, 0, 0, n, s.Rules.Weapons[MatchRuleSet.WeaponRifle], 5f, 0, 0, -1);            // 有效命中：继续
            Assert.Equal(3, s.MainLevel(p, Rog.Range)); Assert.Equal(0, s.BuffSaved[q]);
            // 再死一次即时复活、又存起来；没命中就再死：丢失
            Kill(s, n, p); Wait(s, p, 0.2);
            Assert.True(s.E[p].Alive && s.BuffSaved[q] > 0);
            Outdoors.Out(s, p);
            Kill(s, Native(s, p, Elite, 2f), p);
            Assert.Equal(0, s.BuffSaved[q]); Assert.Equal(Trait.None, s.BuffTraits[q]);
            Wait(s, p, 0.5);
            Assert.False(s.E[p].Alive);                                                                // 这一次要正常等复活
        }

        [Fact]
        public void StationA4CanBeClaimedAgainAndB2DoublesTheBuffWithoutRegenWhileB4Regenerates()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Station, 4, 0);
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            s.Objects[0].DieTick = int.MaxValue;
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);
            Wait(s, p, r.Growth.Station.BuffMinSec - 1);
            Assert.Equal(1, log.Count(MatchEventType.StationBuff)); Assert.Equal(5, s.Objects[0].Uses);
            Wait(s, p, 2);
            Assert.Equal(2, log.Count(MatchEventType.StationBuff)); Assert.Equal(4, s.Objects[0].Uses); // 续杯（R021.1）
            foreach (int b in new[] { 2, 4 })
            {
                r = WithSet(SecondaryKind.Station, 0, b);
                s = Start(r, out log, out p);
                int q = s.SlotOf[p];
                Press(s, p, InputCmd.Secondary);
                Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z); Wait(s, p, 0.1);
                Assert.InRange(s.BuffUntilTick[q] - s.Tick, 30 * 30 - 10, 30 * 30);                    // 时长翻倍：30 秒
                s.E[p].Shield = 100f; Wait(s, p, 5);
                if (b == 2) Assert.Equal(100f, s.E[p].Shield); else Assert.Equal(115f, s.E[p].Shield, 1); // 毒酒不回盾，永生之酒照常
            }
        }

        [Fact]
        public void EyesCanBeShotDownOnceFoundAndTheSpeedLevelRefundsCooldownAndBarriersStopSmoke()
        {
            // 两名玩家分属两方打不了，这里用 PvE：真眼的敌人是土著一方，直接以土著阵营的名义出手
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 0, 0, 1, "Growth.StartSecLevel=3");
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p], wild = r.WildFaction;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            var eye = s.Objects[0];
            Vec2 a = eye.Pos + new Vec2(3f, 0f), b = eye.Pos - new Vec2(3f, 0f);
            Assert.False(s.ObjectStops(0, wild, a, b, 30f));                                             // 隐形、没被发现：打不中（R012.2）
            s.Objects[0].SeenBy |= 1u << wild;                                                         // 被敌方真眼发现过：永久显形
            Assert.True(s.ObjectStops(0, wild, a, b, 30f)); Assert.Equal(eye.MaxHp - 30f, s.Objects[0].Hp);
            Assert.False(s.ObjectStops(0, 0, a, b, 30f));                                                 // 自己一方的攻击不打它
            int ready = s.SecReadyTick[q];
            Assert.True(ready > 0);
            Assert.True(s.ObjectStops(0, wild, a, b, 500f));
            Assert.Equal(0, s.ObjectCount);                                                            // 打坏了
            Assert.Equal(ready - s.Ticks(20f), s.SecReadyTick[q]);                                     // 速度 3 级：冷却减 20 秒（1 级 10、满级 5 级 30，R012.3）

            // 附着的真眼：携带者在己方真眼范围里时显形，友方朝他打的一击打在子眼上
            r = WithSet(SecondaryKind.Eye, 0, 2);
            s = Start(r, out log, out p);
            int carrier = Native(s, p, Grunt, r.Growth.Eye.ThrowDist + 2f);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            Assert.True(s.HasStatus(carrier, StatusKind.EyeTag));
            Vec2 c = s.E[carrier].M.Pos;
            Assert.False(s.ObjectStops(0, wild, c + new Vec2(3f, 0f), c - new Vec2(3f, 0f), 500f));       // 土著没有自己的真眼：子眼不显形，打不到
            s.Objects[s.ObjectCount++] = new FieldObject { Kind = SecondaryKind.Eye, Faction = (byte)wild, Owner = carrier, Pos = c, Radius = 10f, DieTick = int.MaxValue, AspectSet = s.Objects[0].AspectSet, Id = 999 };
            float hp = s.Status[(int)StatusKind.EyeTag][carrier].Hp;
            Assert.Equal(s.MaxShieldOf(p) * r.Growth.Eye.AttachedShieldFraction, hp);
            Assert.True(s.ObjectStops(0, wild, c + new Vec2(3f, 0f), c - new Vec2(3f, 0f), hp - 1f)); Assert.True(s.HasStatus(carrier, StatusKind.EyeTag));
            Assert.True(s.ObjectStops(0, wild, c + new Vec2(3f, 0f), c - new Vec2(3f, 0f), 2f)); Assert.False(s.HasStatus(carrier, StatusKind.EyeTag));

            // 自己头上的子眼不吃自己的出手（2026-12-11）：这一击从携带者自己身上出发，必然穿过自己；算进去的话他每一枪都打在自己头上的眼上
            int carrier2 = Native(s, p, Grunt, r.Growth.Eye.ThrowDist + 2f);
            s.SecReadyTick[q] = 0;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            Assert.True(s.HasStatus(carrier2, StatusKind.EyeTag));
            Vec2 c2 = s.E[carrier2].M.Pos;
            s.Objects[s.ObjectCount++] = new FieldObject { Kind = SecondaryKind.Eye, Faction = (byte)wild, Owner = carrier2, Pos = c2, Radius = 10f, DieTick = int.MaxValue, AspectSet = s.Objects[0].AspectSet, Id = 998 };
            float hp2 = s.Status[(int)StatusKind.EyeTag][carrier2].Hp;
            Assert.False(s.ObjectStops(0, wild, carrier2, c2, c2 + new Vec2(0f, 6f), 5f));               // 携带者自己朝外打：不被自己头上的眼挡
            Assert.Equal(hp2, s.Status[(int)StatusKind.EyeTag][carrier2].Hp);
            Assert.True(s.ObjectStops(0, wild, carrier, c2 + new Vec2(0f, 3f), c2 - new Vec2(0f, 3f), 5f)); // 队友的一击穿过他（横着穿，不经过地上那只母眼）：照旧先打在子眼上
            Assert.Equal(hp2 - 5f, s.Status[(int)StatusKind.EyeTag][carrier2].Hp);

            // 屏障阻挡烟雾扩散（R016.3）：烟在屏障这一边，屏障另一边不在烟里
            var r2 = WithSet(SecondaryKind.Smoke, 0, 0, 2);
            var s2 = new Simulation(r2);
            int smoker = Join(s2, 0, Rifle), waller = Join(s2, 0, Rifle);
            s2.Step();
            var fc = s2.Terrain.FortCentre;
            Put(s2, smoker, fc.X - 40f, fc.Z); Put(s2, waller, fc.X - 40f + r2.Growth.Smoke.ThrowDist + 1f, fc.Z); s2.E[smoker].M.SafeLeft = 0; s2.E[waller].M.SafeLeft = 0;
            s2.Equip(waller, (int)SecondaryKind.Barrier, 0, 0);
            Press(s2, waller, InputCmd.Secondary);                                                     // 屏障立在烟心的东侧 1 + Ahead 米处，朝东
            Press(s2, smoker, InputCmd.Secondary); Wait(s2, smoker, r2.Growth.Smoke.SpreadSec + 0.2);
            int smokeAt = s2.Objects[0].Kind == SecondaryKind.Smoke ? 0 : 1;
            var cloud = s2.Objects[smokeAt]; var wall = s2.Objects[1 - smokeAt];
            Assert.True(s2.InSmoke(in cloud, cloud.Pos + new Vec2(-3f, 0f)));                          // 屏障这一边
            Assert.True(Vec2.DistSq(wall.Pos + new Vec2(1.5f, 0f), cloud.Pos) < cloud.Radius * cloud.Radius);
            Assert.False(s2.InSmoke(in cloud, wall.Pos + new Vec2(1.5f, 0f)));                         // 屏障后面：在半径以内，但烟过不来
            Assert.True(s2.InSmoke(in cloud, cloud.Pos + new Vec2(0f, cloud.Radius - 0.5f)));          // 绕不到屏障的侧面还是有烟
        }

        sealed class TimedPipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

    }
}
