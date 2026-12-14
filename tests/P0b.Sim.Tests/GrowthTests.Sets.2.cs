// GrowthTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：AClientPredictsBeingStoppedByAnEnemyBarrierWalkingThroughAFriendlyB4BarrierAndBeingPulledByAGravityMine、TheOverheadEyeIsABodyInTheAirAndCoversAndGravityActOnPlayers、ABotBringsDownAnOverheadEyeByJumpingToStrikeItOrAimingUpAtIt、SmokeA2PoisonsHostilesInTheCloudSoTheyStopRegenerating、SmokeA4PoisonSpreadsByTouchAmongTheReleasersEnemiesOnly、SmokeB2CloaksWhoeverIsInsideAndB4LingersTenSecondsUntilAnAttack、EyeA2KeepsAVisibleEyeOverheadAndA4AddsAHiddenOneOverheadNeitherUsingTheQuota
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class GrowthTests
    {
        [Fact]
        public void AClientPredictsBeingStoppedByAnEnemyBarrierWalkingThroughAFriendlyB4BarrierAndBeingPulledByAGravityMine()
        {
            // 第三批（EQP-59、GDD-03-R006.2、R018）：物理掩体挡玩家走路、屏障 B 四件对己方放行、引力雷拉玩家——经过真实的宿主与真实的客户端，
            // 客户端的移动预测和服务器走的是同一段代码（MotorField.Apply），所以不该被服务器拉回来
            var rules = MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var sim = host.Sim;
            var buf = new byte[1024];
            // 三名玩家：红方的 owner 放屏障（B 套 4 件：对己方放行）与引力雷（B 套：引力），红方的 friend，蓝方的 enemy
            string barrierB4 = rules.Equip.BotOutfit(Rifle, (int)SecondaryKind.Barrier, 1, 0, 0).ToString();
            string mineB = rules.Equip.BotOutfit(Rifle, (int)SecondaryKind.Mine, 1, 0, 0).ToString();
            var pipes = new[] { new TimedPipe(), new TimedPipe(), new TimedPipe() };
            var ids = new int[3]; var ent = new int[3];
            int[] sides = { 0, 0, 1 };
            for (int k = 0; k < 3; k++)
            {
                ids[k] = host.Connect(pipes[k]);
                host.SetSavedLoadout(ids[k], k == 0 ? barrierB4 : rules.Equip.WeaponItem(Rifle));
                host.Receive(ids[k], buf, pipes[k].Core.WriteHello(buf, sides[k], StarStaker.Sim.Net.Proto.TierNone, "p" + k), 0);
                ent[k] = host.GetSession(ids[k]).Entity;
                Assert.True(ent[k] >= 0);
            }
            int owner = ent[0], friend = ent[1], enemy = ent[2];
            double now = 0;
            var move = new Vec2[3]; var aim = new float[3]; var keys = new byte[3];
            Action<int> run = ticks =>
            {
                for (int t = 0; t < ticks; t++)
                {
                    now += 1000.0 / rules.TickHz;
                    for (int k = 0; k < 3; k++)
                    {
                        pipes[k].Now = now;
                        int n = pipes[k].Core.Tick(now, move[k], aim[k], keys[k], buf);
                        if (n > 0) host.Receive(ids[k], buf, n, now);
                    }
                    host.Tick(now);
                }
            };
            // 一排从 x = 10 到 34 都没有东西挡着的
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 10f; x <= 34f && free; x += 0.5f) free = !sim.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Assert.True(row > 0f, "no clear lane in the arena");
            Action<int, float> place = (e, x) => { Put(sim, e, x, row); sim.E[e].M.SafeLeft = 0; };
            Func<int, float> gap = k => (pipes[k].Core.Predicted.Pos - sim.E[ent[k]].M.Pos).Len;
            run(5);
            // ---- 屏障（B 套 4 件）：owner 朝东放一面
            place(owner, 14f); place(friend, 12f); place(enemy, 30f);
            run(10);
            keys[0] = InputCmd.Secondary; run(1); keys[0] = 0; run(5);
            int wall = -1;
            for (int k = 0; k < sim.ObjectCount; k++) if (sim.Objects[k].Kind == SecondaryKind.Barrier) wall = k;
            Assert.True(wall >= 0, "the barrier was not placed");
            Assert.True((sim.Objects[wall].Flags & ObjFlags.Solid) != 0 && (sim.Objects[wall].Flags & ObjFlags.FriendPass) != 0);
            float wallX = sim.Objects[wall].Pos.X;
            // 敌人从东边朝它走 3 秒：被挡在东边；他的客户端自己就预测到了，没有被大幅拉回
            place(enemy, wallX + 4f); place(friend, wallX - 4f);
            run(20);
            int eLarge = pipes[2].Core.M.LargeCorrections, fLarge = pipes[1].Core.M.LargeCorrections;
            move[2] = new Vec2(-1, 0); aim[2] = 3.14159265f;
            move[1] = new Vec2(1, 0);
            run(90);
            Assert.True(sim.E[enemy].M.Pos.X > wallX, "the enemy walked through the barrier: x " + sim.E[enemy].M.Pos.X + ", barrier at " + wallX);
            Assert.True(sim.E[enemy].M.Pos.X < wallX + 2.5f, "the enemy never reached the barrier");
            Assert.Equal(eLarge, pipes[2].Core.M.LargeCorrections); Assert.InRange(gap(2), 0f, 0.05f);
            // 同一方的 friend 从西边走过去：屏障对己方放行，走到了东边；同样没有被拉回
            Assert.True(sim.E[friend].M.Pos.X > wallX + 1f, "the friend was stopped by a barrier that lets its own side through: x " + sim.E[friend].M.Pos.X + ", barrier at " + wallX);
            Assert.Equal(fLarge, pipes[1].Core.M.LargeCorrections); Assert.InRange(gap(1), 0f, 0.05f);
            move[1] = new Vec2(0, 0); move[2] = new Vec2(0, 0);

            // ---- 引力雷（B 套）：owner 换成三角雷的 B 套，朝东扔一颗；站在引力范围里的敌人被持续拉过去，己方不被拉
            sim.Wear(owner, Loadout.Parse(mineB));                    // 换副武器：之前的屏障随之消失（EQP-58）
            Assert.Equal(0, sim.ObjectCount);
            place(owner, 14f); place(enemy, 30f); place(friend, 10f);
            run(10);
            keys[0] = InputCmd.Secondary; run(1); keys[0] = 0;
            run(sim.Ticks(rules.Growth.Mine.FlightSec) + 3);
            int mine = -1;
            for (int k = 0; k < sim.ObjectCount; k++) if (sim.Objects[k].Kind == SecondaryKind.Mine && sim.Objects[k].Gravity > 0f) mine = k;
            Assert.True(mine >= 0, "no gravity mine on the field");
            Vec2 at = sim.Objects[mine].Pos; float reach = sim.Objects[mine].Gravity;
            place(enemy, at.X + reach * 0.7f); place(friend, at.X - reach * 0.7f);
            run(8);
            eLarge = pipes[2].Core.M.LargeCorrections; fLarge = pipes[1].Core.M.LargeCorrections;
            float e0 = sim.E[enemy].M.Pos.X, f0 = sim.E[friend].M.Pos.X;
            run(20);
            Assert.True(sim.E[enemy].M.Pos.X < e0 - 0.3f, "the enemy standing in the gravity field was not pulled: moved " + (e0 - sim.E[enemy].M.Pos.X));
            Assert.Equal(f0, sim.E[friend].M.Pos.X, 2);               // 己方不被拉
            Assert.Equal(eLarge, pipes[2].Core.M.LargeCorrections); Assert.InRange(gap(2), 0f, 0.05f); // 被拉动是预测出来的，不是靠校正一顿一顿
            Assert.Equal(fLarge, pipes[1].Core.M.LargeCorrections);
        }

        [Fact]
        public void TheOverheadEyeIsABodyInTheAirAndCoversAndGravityActOnPlayers()
        {
            // 两方玩家对打：八角笼里打开成长线。a 是红方，b 是蓝方
            Func<Simulation> arena = () => new Simulation(MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));
            var s = arena();
            var r = s.Rules;
            int a = Join(s, 0, Rifle), b = Join(s, 1, Rifle);
            s.Step();
            uint n = 1;
            Action<InputCmd, InputCmd, int> both = (ca, cb, ticks) => { for (int k = 0; k < ticks; k++) { s.SubmitInput(a, ca, n, 0, -1f); s.SubmitInput(b, cb, n, 0, -1f); n++; s.Step(); } };
            var idle = InputCmd.From(new Vec2(0, 0), 0f, 0);
            const float west = 3.14159265f;
            float d = r.Growth.Mine.ThrowDist;
            // 八角笼中间有掩体：找一排从 x = 10 到 34 都没有东西挡着的
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 10f; x <= 34f && free; x += 0.5f) free = !s.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Assert.True(row > 0f, "no clear lane in the arena");
            Put(s, a, 16f, row); Put(s, b, 16f + d, row); s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.Equip(a, (int)SecondaryKind.Eye, 2, 0);                                                   // 头顶一只可见的真眼
            s.Equip(b, (int)SecondaryKind.Mine, 0, 0);
            both(idle, idle, 2);
            Assert.Equal(1, s.ObjectCount);
            float full = s.Objects[0].MaxHp;
            Assert.Equal(r.Growth.SetNumbers.OverheadHeight, s.Objects[0].Lift); Assert.Equal(s.MaxShieldOf(a) * r.Growth.Eye.ShieldFraction, full);
            // 范围伤害直接炸得到：b 朝 a 扔一颗三角雷，真眼掉 33% 护盾
            both(idle, InputCmd.From(new Vec2(0, 0), west, 0), 3);                                      // 先转过身
            both(idle, InputCmd.From(new Vec2(0, 0), west, InputCmd.Secondary), 1);
            both(idle, idle, s.Ticks(r.Growth.Mine.FlightSec + r.Growth.Mine.FuseSec) + 6);
            int eye = 0; for (int k = 0; k < s.ObjectCount; k++) if (s.Objects[k].Kind == SecondaryKind.Eye) eye = k;
            Assert.Equal(full * (1f - r.Weapons[MatchRuleSet.WeaponTriMine].MaxShieldFraction), s.Objects[eye].Hp, 2);
            float hp = s.Objects[eye].Hp, shield = s.E[a].Shield;
            // 平着朝人开枪：打的是人，头顶的眼不替他挡，自己也不掉血
            both(idle, InputCmd.From(new Vec2(0, 0), west, InputCmd.Light), 30);
            Assert.True(s.E[a].Shield < shield - 10f, "level shots should hit the player"); Assert.Equal(hp, s.Objects[eye].Hp);
            // 专门抬枪瞄准头顶：打在眼上，打空即摧毁；之后 60 秒才重新生成
            var up = InputCmd.From(new Vec2(0, 0), west, InputCmd.Light);
            up.Pitch = (sbyte)Math.Round(Math.Atan2(r.Growth.SetNumbers.OverheadHeight - r.SightHeight, d) * 127.0 / 1.5707963);
            both(idle, idle, 30);                                                                       // 等还在路上的那几发落完
            shield = s.E[a].Shield;
            for (int k = 0; k < 120 && s.ObjectCount > 0; k++) both(idle, up, 1);
            Assert.Equal(0, s.ObjectCount);
            Assert.True(s.E[a].Shield >= shield, "shots aimed at the eye should pass over the player");   // 眼还在的时候，这样瞄的每一枪都打在眼上，不被吸到人身上
            both(idle, idle, s.Ticks(r.Growth.SetNumbers.OverheadRespawnSec) - 120);
            Assert.Equal(0, s.ObjectCount);
            both(idle, idle, 130);
            Assert.Equal(1, s.ObjectCount);

            // 物理掩体挡玩家走路（敌我都挡）；玩家的移动与客户端预测走同一段代码
            s = arena(); r = s.Rules; n = 1;
            a = Join(s, 0, Rifle); b = Join(s, 1, Rifle);
            s.Step();
            Put(s, a, 14f, row); s.E[a].M.SafeLeft = 0;
            s.Equip(a, (int)SecondaryKind.Mine, 2, 0);                                                  // 巨大化：打不坏的掩体
            both(InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), idle, 1);
            Vec2 cover = s.Objects[0].Pos; float body = s.Objects[0].Body;
            Put(s, b, cover.X + 6f, row); s.E[b].M.SafeLeft = 0;
            var eastward = InputCmd.From(new Vec2(1, 0), 0f, 0); var westward = InputCmd.From(new Vec2(-1, 0), west, 0);
            for (int k = 0; k < 90; k++)
            {
                var before = s.E[b].M;
                both(eastward, westward, 1);
                PlayerMotor.Step(ref before, westward, s.Terrain, r, r.Units[Rifle], s.E[b].Faction, s.Field);
                Assert.Equal(s.E[b].M.Pos.X, before.Pos.X, 4);                                           // 同样的输入加同样的场上实体，客户端算出来的位置与服务器一致
            }
            Assert.InRange(s.E[b].M.Pos.X, cover.X + body - 0.01f, cover.X + body + 0.3f);              // 敌人被挡在掩体外
            Assert.InRange(s.E[a].M.Pos.X, cover.X - body - 0.3f, cover.X - body + 0.01f);              // 自己人也过不去（没有友方放行）

            // 引力：敌方的隐形雷把玩家往它那边拉，自己一方不受影响
            s = arena(); r = s.Rules; n = 1;
            a = Join(s, 0, Rifle); b = Join(s, 1, Rifle);
            s.Step();
            Put(s, a, 14f, row); s.E[a].M.SafeLeft = 0;
            s.Equip(a, (int)SecondaryKind.Mine, 0, 4);                                                  // 隐形、引力、等遥控（不会自己马上炸）
            both(InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), idle, 1);
            Vec2 mine = s.Objects[0].Pos; float pull = s.Objects[0].Gravity;
            Assert.True(pull > 0f);
            // 蓝方看不见这颗雷；只有它正拉着的人才会收到它（标着“看不见”，只用于预测自己被拉动，客户端不画）
            Put(s, b, mine.X + pull + 10f, row);
            Assert.False(s.ObjectVisibleTo(1, in s.Objects[0])); Assert.False(s.ObjectSentTo(b, 1, in s.Objects[0]));
            Put(s, b, mine.X + pull - 1f, row); s.E[b].M.SafeLeft = 0;
            Put(s, a, mine.X - pull + 1f, row);
            Assert.True(s.ObjectSentTo(b, 1, in s.Objects[0]));
            float bx = s.E[b].M.Pos.X, ax = s.E[a].M.Pos.X;
            both(idle, idle, 60);
            Assert.InRange(bx - s.E[b].M.Pos.X, 2f * r.Growth.SetNumbers.GravityPull - 0.1f, 2f * r.Growth.SetNumbers.GravityPull + 0.1f); // 两秒被拉近了两秒的量
            Assert.Equal(ax, s.E[a].M.Pos.X, 3);
        }

        [Theory]
        [InlineData(MatchRuleSet.UnitSword)]
        [InlineData(MatchRuleSet.UnitHammer)]
        [InlineData(MatchRuleSet.UnitRifle)]
        [InlineData(MatchRuleSet.UnitLaser)]
        public void ABotBringsDownAnOverheadEyeByJumpingToStrikeItOrAimingUpAtIt(int unit)
        {
            // 代打的机器人会打高处的东西（EQP-32）：近战走到眼底下起跳、升到够得着再挥；远程自己抬枪。红方站着不动，头顶一只真眼
            var s = new Simulation(MatchRuleSet.Create("public-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));
            var r = s.Rules;
            int a = Join(s, 0, Rifle), b = Join(s, 1, unit);
            s.Step();
            float row = -1f;
            for (float z = 12f; z <= 36f && row < 0f; z += 1f)
            {
                bool free = true;
                for (float x = 10f; x <= 34f && free; x += 0.5f) free = !s.Terrain.CircleBlocked(0, x, z, 0.8f);
                if (free) row = z;
            }
            Put(s, a, 16f, row); Put(s, b, 28f, row); s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            s.Equip(a, (int)SecondaryKind.Eye, 2, 0);
            var bot = new BotIndividual(b, new BotDifficulty { UseGrowth = true, HuntEyesRange = 40f, AimErrorRad = 0f }, 7);
            var view = new WorldView(s, s.E[b].Faction);
            uint n = 1; bool jumped = false, down = false; float shield = 0f;
            for (int k = 0; k < 30 * 30 && !down; k++)
            {
                s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), n++, 0, -1f);
                bot.Think(view, s);
                s.Step();
                if (k == 2) { Assert.Equal(1, s.ObjectCount); shield = s.E[a].Shield; }
                if (s.E[b].M.Y > s.Terrain.FieldHeight(s.E[b].M.Pos.X, s.E[b].M.Pos.Z) + 0.5f) jumped = true;
                down = k > 2 && s.ObjectCount == 0;
            }
            Assert.True(down, "the bot did not bring the eye down in 30 seconds");
            bool melee = unit == MatchRuleSet.UnitSword || unit == MatchRuleSet.UnitHammer;
            Assert.Equal(melee, jumped);                                                                 // 近战是跳起来打到的；远程不用跳
            // 远程抬枪打眼不伤到下面的人；近战是范围攻击（EQP-50），跳起来挥的那一下够得着谁就打谁，眼的主人站在正下方也会挨到
            if (!melee) Assert.True(s.E[a].Shield >= shield - 1f, "the eye's owner was hit while the bot aimed up at the eye");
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
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + d, s.E[p].M.Pos.Z + 1f); s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
            s.E[inside].Shield = 20f; s.E[outside].Shield = 20f;
            Press(s, p, InputCmd.Secondary); Wait(s, p, r.Growth.Smoke.SpreadSec + 0.2);
            Assert.True(s.HasStatus(inside, StatusKind.Poison)); Assert.False(s.HasStatus(outside, StatusKind.Poison));

            // 换装：切换之前的套装增益随切换消失，副武器的实体也直接消失（EQP-58）。另开一局验证，不影响下面的断言
            {
                Log log2; int p2;
                var r2 = WithSet(SecondaryKind.Smoke, 2, 0);
                var s2 = Start(r2, out log2, out p2);
                int victim = Native(s2, p2, Monster, d);
                Press(s2, p2, InputCmd.Secondary); Wait(s2, p2, r2.Growth.Smoke.SpreadSec + 0.2);
                Assert.True(s2.HasStatus(victim, StatusKind.Poison)); Assert.True(s2.ObjectCount > 0);
                s2.Equip(p2, (int)SecondaryKind.Mine, 0, 0);
                Assert.False(s2.HasStatus(victim, StatusKind.Poison));
                Assert.Equal(0, s2.ObjectCount);
            }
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
            int robot = s.Pods[0].First; Put(s, robot, s.E[p].M.Pos.X + far, s.E[p].M.Pos.Z + 1.2f); s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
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
            int robot = s.Pods[0].First; Put(s, robot, home.X + d, home.Z + 1.5f); s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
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
            Assert.Equal(ObjFlags.Uncounted | ObjFlags.WithCarrier | ObjFlags.Hittable, s.Objects[0].Flags);         // 可见（没有 Hidden）；有实体，打得中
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
            Assert.Equal(ObjFlags.Hidden | ObjFlags.Uncounted | ObjFlags.WithCarrier | ObjFlags.Hittable, s.Objects[roam].Flags);
            Assert.Equal(r.Growth.Eye.Radius, s.Objects[roam].Radius);                                               // 无肉鸽加成
            Put(s, p, s.E[p].M.Pos.X - 7f, s.E[p].M.Pos.Z + 5f); Wait(s, p, 0.1);
            Assert.Equal(s.E[p].M.Pos.X, s.Objects[roam].Pos.X, 1); Assert.Equal(s.E[p].M.Pos.Z, s.Objects[roam].Pos.Z, 1); // 直接浮在主人头顶（EQP-19）
        }
    }
}
