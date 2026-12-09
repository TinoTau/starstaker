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
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = party, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = ("Growth.DefaultSecondary=" + (int)kind + " Growth.SetA=" + a + " Growth.SetB=" + b + " " + extra).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f; r.Pve.HurricaneEverySec = 1e6f;
            r.Weapons[MatchRuleSet.WeaponFortTurret].Damage = 0f;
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
            Assert.True(s.ObjectStops(s.Rules.WildFaction, right, left, 50f)); Assert.True(s.ObjectStops(0, left, right, 50f));
            Assert.False(s.ObjectStops(0, new Vec2(left.X, left.Z + 6f), new Vec2(right.X, right.Z + 6f), 50f)); // 从旁边过去的不挡
            // 怪物走不进去
            s.E[near].M.StaggerLeft = 0;
            Put(s, p, o.Pos.X - 4f, o.Pos.Z);                                                             // 玩家躲在掩体后面，怪物从另一边直线过来
            Wait(s, p, 3);
            Assert.True(Vec2.DistSq(s.E[near].M.Pos, o.Pos) >= o.Body * o.Body - 0.01f, "the native walked into the giant mine");
            Wait(s, p, 8);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(0, log.Count(MatchEventType.Explode));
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
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + d + blast + 0.5f, s.E[p].M.Pos.Z + 1f); s.E[robot].Order = RobotOrderKind.Repair;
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
            int a = s2.JoinPlayer(0, Rifle), b = s2.JoinPlayer(0, Rifle);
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
            Assert.True(s.ObjectStops(s.Rules.WildFaction, outer, inner, 500f)); Assert.True(s.ObjectStops(0, inner, outer, 500f)); // 双方的攻击都挡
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
            Assert.False(s.ObjectStops(0, inner, outer, 500f)); Assert.True(s.ObjectStops(s.Rules.WildFaction, outer, inner, 500f));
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
            Assert.Equal(2, s.MainLevel(p, Rog.Range)); Assert.True(s.BuffSaved[q] > 0);              // 剩余的增益存着
            n = Native(s, p, Elite, 2f);
            s.Damage(p, 0, 0, n, s.Rules.Weapons[MatchRuleSet.WeaponRifle], 5f, 0, 0, -1);            // 有效命中：继续
            Assert.Equal(3, s.MainLevel(p, Rog.Range)); Assert.Equal(0, s.BuffSaved[q]);
            // 再死一次即时复活、又存起来；没命中就再死：丢失
            Kill(s, n, p); Wait(s, p, 0.2);
            Assert.True(s.E[p].Alive && s.BuffSaved[q] > 0);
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

        // ------------------------------------------------------------------ 烟雾弹与真眼的套装：角色身上的状态
        const int Monster = MatchRuleSet.UnitMonster;

        [Fact]
        public void SmokeA2PoisonsHostilesInTheCloudSoTheyStopRegenerating()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 2, 0);
            var s = Start(r, out log, out p);
            float d = r.Growth.Smoke.ThrowDist;
            int inside = Native(s, p, Monster, d), outside = Native(s, p, Monster, d + r.Growth.Smoke.Radius + 6f);        // 用会自己恢复的怪物：土著没有护盾恢复
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + d, s.E[p].M.Pos.Z + 1f); s.E[robot].Order = RobotOrderKind.Repair;
            s.E[inside].Shield = 20f; s.E[outside].Shield = 20f;
            Press(s, p, InputCmd.Secondary); Wait(s, p, r.Growth.Smoke.SpreadSec + 0.2);
            Assert.True(s.HasStatus(inside, StatusKind.Poison)); Assert.False(s.HasStatus(outside, StatusKind.Poison));
            Assert.False(s.HasStatus(robot, StatusKind.Poison)); Assert.False(s.HasStatus(p, StatusKind.Poison));  // 不落在释放者一方（GDD-04-R012.4）
            float poisoned = s.E[inside].Shield, healthy = s.E[outside].Shield;
            Assert.True(poisoned <= 20f + 3f, "poison must not let it regenerate");                                 // 中毒之前可能回了一点
            Assert.Equal(60f, r.Growth.Statuses[(int)StatusKind.Poison].PlayerSec); Assert.Equal(15f, r.Growth.Statuses[(int)StatusKind.Poison].OtherSec);
            Wait(s, p, 4);
            Assert.Equal(poisoned, s.E[inside].Shield); Assert.True(s.E[outside].Shield > healthy + 5f);             // 没有直接伤害，只是不恢复
            // 烟散了以后毒还在，到 15 秒为止；到期后恢复
            int since = s.Status[(int)StatusKind.Poison][inside].SinceTick;
            Assert.Equal(since + 15 * 30, s.Status[(int)StatusKind.Poison][inside].UntilTick);                       // 在云里反复接触不刷新（R013.2）……
            s.E[inside].M.Pos = s.E[outside].M.Pos + new Vec2(3f, 0f);                                               // 挪出云外（离另一只 3 米，碰不到）
            Wait(s, p, 12);
            Assert.False(s.HasStatus(inside, StatusKind.Poison));
            Assert.False(s.HasStatus(outside, StatusKind.Poison));                                                    // A2 不传染
            Wait(s, p, 2);
            Assert.True(s.E[inside].Shield > poisoned);
        }

        [Fact]
        public void SmokeA4PoisonSpreadsByTouchAmongTheReleasersEnemiesOnly()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 4, 0);
            var s = Start(r, out log, out p);
            float d = r.Growth.Smoke.ThrowDist, far = d + r.Growth.Smoke.Radius + 10f;
            int first = Native(s, p, Grunt, d), second = Native(s, p, Grunt, far), third = Native(s, p, Grunt, far + 1.2f), apart = Native(s, p, Grunt, far + 8f);
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + far, s.E[p].M.Pos.Z + 1.2f); s.E[robot].Order = RobotOrderKind.Repair;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 1);
            Assert.True(s.HasStatus(first, StatusKind.Poison)); Assert.False(s.HasStatus(second, StatusKind.Poison));
            int root = s.Status[(int)StatusKind.Poison][first].Root;
            s.E[first].M.Pos = s.E[second].M.Pos + new Vec2(-1.2f, 0f);                                              // 中毒的走过去贴上第二只
            Press(s, p, 0, 1);
            Assert.True(s.HasStatus(second, StatusKind.Poison)); Assert.False(s.HasStatus(third, StatusKind.Poison)); // 一个 tick 只传一层（R017）
            Press(s, p, 0, 1);
            Assert.True(s.HasStatus(third, StatusKind.Poison));                                                       // 次级感染者继续传（R013.1）
            Assert.Equal(root, s.Status[(int)StatusKind.Poison][third].Root);                                         // 同一条传播链
            Wait(s, p, 1);
            Assert.False(s.HasStatus(apart, StatusKind.Poison)); Assert.False(s.HasStatus(robot, StatusKind.Poison)); // 没碰到的、释放者一方的都不会
            int until = s.Status[(int)StatusKind.Poison][second].UntilTick;
            Wait(s, p, 3);
            Assert.Equal(until, s.Status[(int)StatusKind.Poison][second].UntilTick);                                  // 贴在一起也不刷新（R013.2）
            Wait(s, p, 12.5);
            Assert.True(s.HasStatus(second, StatusKind.Poison) || s.HasStatus(third, StatusKind.Poison) || s.HasStatus(first, StatusKind.Poison), "the pack should keep re-infecting itself"); // 到期即可再感染：抱团的代价（R013.3、R013.4）
        }

        [Fact]
        public void SmokeB2CloaksWhoeverIsInsideAndB4LingersTenSecondsUntilAnAttack()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Smoke, 0, 2);
            r.Growth.Smoke.LifeSec = 60f;
            var s = Start(r, out log, out p);
            int wild = r.WildFaction;
            float d = r.Growth.Smoke.ThrowDist;
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);                                                         // 离堡垒远一点：堡垒里是安全区，不能开火
            Vec2 home = s.E[p].M.Pos;
            int watcher = Native(s, p, Grunt, -6f);                                                                  // 在云外、离玩家很近地看着
            Press(s, p, InputCmd.Secondary); Wait(s, p, r.Growth.Smoke.SpreadSec + 0.2);
            Assert.True(s.Vis[wild][p]);
            Put(s, p, home.X + d, home.Z); Put(s, watcher, home.X + d + 1.5f, home.Z);                               // 都进云：只有释放者一方隐形（EQP-18）
            int robot = s.Pods[0].First; Put(s, robot, home.X + d, home.Z + 1.5f); s.E[robot].Order = RobotOrderKind.Repair;
            Wait(s, p, 0.3);
            Assert.True(s.HasStatus(p, StatusKind.Cloak)); Assert.False(s.Vis[wild][p]);
            Assert.True(s.HasStatus(robot, StatusKind.Cloak)); Assert.False(s.Vis[wild][robot]);                     // 己方机器人也隐形
            Assert.False(s.HasStatus(watcher, StatusKind.Cloak)); Assert.True(s.Vis[0][watcher]);                    // 对敌方不生效
            // 云里攻击：短暂显形，随后重新隐形（R011.3）
            Press(s, p, InputCmd.Light, 12);
            Assert.True(s.Vis[wild][p], "attacking inside the cloud should reveal briefly; cloak=" + s.HasStatus(p, StatusKind.Cloak) + " reveal=" + s.Status[1][p].RevealUntil + " tick=" + s.Tick + " hits=" + log.Count(MatchEventType.Hit) + " safe=" + s.E[p].M.SafeLeft+ " alive=" + s.E[p].Alive);
            Wait(s, p, r.Growth.Statuses[(int)StatusKind.Cloak].RevealSec + 0.3);
            Assert.False(s.Vis[wild][p]);
            // B2：出云即现形
            Put(s, p, home.X - 12f, home.Z); Put(s, watcher, home.X - 16f, home.Z);
            Wait(s, p, 0.3);
            Assert.False(s.HasStatus(p, StatusKind.Cloak)); Assert.True(s.Vis[wild][p]);

            // B4：出云后再隐形 10 秒；主动攻击解除
            r = WithSet(SecondaryKind.Smoke, 0, 4);
            r.Growth.Smoke.LifeSec = 60f;
            s = Start(r, out log, out p);
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            home = s.E[p].M.Pos;
            watcher = Native(s, p, Grunt, -16f);
            Press(s, p, InputCmd.Secondary); Wait(s, p, r.Growth.Smoke.SpreadSec + 0.2);
            Put(s, p, home.X + d, home.Z); Wait(s, p, 0.3);
            Put(s, p, home.X - 12f, home.Z); Wait(s, p, 5);
            Assert.True(s.HasStatus(p, StatusKind.Cloak)); Assert.False(s.Vis[wild][p]);
            Wait(s, p, 5.5);
            Assert.False(s.HasStatus(p, StatusKind.Cloak)); Assert.True(s.Vis[wild][p]);                             // 10 秒到
            Put(s, p, home.X + d, home.Z); Wait(s, p, 0.3); Put(s, p, home.X - 12f, home.Z); Wait(s, p, 1);
            Assert.True(s.HasStatus(p, StatusKind.Cloak));
            Press(s, p, InputCmd.Light, 12);
            Assert.False(s.HasStatus(p, StatusKind.Cloak));                                                           // 攻击解除
        }

        [Fact]
        public void EyeA2KeepsAVisibleEyeOverheadAndA4AddsAHiddenOneOverheadNeitherUsingTheQuota()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 2, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Wait(s, p, 0.1);
            Assert.Equal(1, s.ObjectCount);
            Assert.Equal(ObjFlags.Uncounted | ObjFlags.WithCarrier, s.Objects[0].Flags);                             // 可见（没有 Hidden）
            Assert.Equal(r.Growth.Eye.Capacity, s.SecCharges[q]);                                                    // 不花充能
            Put(s, p, s.E[p].M.Pos.X + 9f, s.E[p].M.Pos.Z - 4f); Wait(s, p, 0.1);
            Assert.Equal(s.E[p].M.Pos.X, s.Objects[0].Pos.X, 1); Assert.Equal(s.E[p].M.Pos.Z, s.Objects[0].Pos.Z, 1); // 随主人移动
            Press(s, p, InputCmd.Secondary); Wait(s, p, 1); Press(s, p, InputCmd.Secondary); Wait(s, p, 0.1);
            Assert.Equal(3, s.ObjectCount);                                                                           // 头顶的不占两只的部署额度
            Kill(s, Native(s, p, Elite, 2f), p); Wait(s, p, 0.2);
            Assert.Equal(2, s.ObjectCount);                                                                           // 主人不在，头顶的眼也不在；扔出去的还在

            r = WithSet(SecondaryKind.Eye, 4, 0, 1, "Growth.StartSecLevel=3");
            s = Start(r, out log, out p);
            Wait(s, p, 0.1);
            Assert.Equal(2, s.ObjectCount);
            int roam = (s.Objects[0].Flags & ObjFlags.Hidden) != 0 ? 0 : 1;
            Assert.Equal(ObjFlags.Hidden | ObjFlags.Uncounted | ObjFlags.WithCarrier, s.Objects[roam].Flags);
            Assert.Equal(r.Growth.Eye.Radius, s.Objects[roam].Radius);                                               // 无肉鸽加成
            Put(s, p, s.E[p].M.Pos.X - 7f, s.E[p].M.Pos.Z + 5f); Wait(s, p, 0.1);
            Assert.Equal(s.E[p].M.Pos.X, s.Objects[roam].Pos.X, 1); Assert.Equal(s.E[p].M.Pos.Z, s.Objects[roam].Pos.Z, 1); // 直接浮在主人头顶（EQP-19）
        }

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
            int a = s2.JoinPlayer(0, Rifle), b = s2.JoinPlayer(0, Rifle);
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
            int robot = s.Pods[0].First; Put(s, robot, s.E[near].M.Pos.X, s.E[near].M.Pos.Z + 2f); s.E[robot].Order = RobotOrderKind.Repair;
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
