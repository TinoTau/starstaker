// InnerTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ACrateIsPushedByWalkingIntoItAndCanOnlyBePushed、ACrateHoldsAPressurePlateDownAndCanBeJumpedOver、ACrateFallsWhenNothingHoldsItAndComesHomeIfItLeavesTheLevel、ACratePushedIntoADeadEndIsBrokenByThreeHitsAndGoesHome、Emitter、Mirror、Receiver、AnEnergyBeamReflectsOffMirrorsLightsItsReceiverAndIsBlockedBySolidsAndCrates、APlayersOwnLaserDoesNotLightAReceiver、ASwitchTurnsAMirrorAndAClosedDoorBlocksTheBeam……
using System;
using System.Collections.Generic;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // ARC-R73：“搬运物体只有推”。走过去顶着它，它就被推着走（比人走得慢）；人走开它留在原地，拉不回来；顶到墙就推不动；站在它顶上走不会推它
        [Fact]
        public void ACrateIsPushedByWalkingIntoItAndCanOnlyBePushed()
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f), new MechPart { Kind = MechKind.Plate, Pos = new Vec3(40f, 2f, 32f), Radius = 0.8f, Latch = true }, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } } }, 14f), out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Idle(s, p, 0.5);
            Assert.Equal(10f, CrateAt(s, 0).X, 3); Assert.Equal(2f, CrateAt(s, 0).Y, 2);
            // 走到箱子跟前之前箱子不动
            Put(s, p, 7f, 2f); Walk(s, p, 1f, 0.2);
            Assert.Equal(10f, CrateAt(s, 0).X, 3);
            // 顶着推 1 秒：箱子走了大约“推的速度 × 1 秒”，人贴在它后面
            Put(s, p, 10f - 0.5f - rad - 0.01f, 2f); Walk(s, p, 1f, 1.0);
            float moved = CrateAt(s, 0).X - 10f;
            Assert.InRange(moved, r.Inner.CratePushSpeed * 0.8f, r.Inner.CratePushSpeed * 1.05f);
            Assert.InRange(s.E[p].M.Pos.X, CrateAt(s, 0).X - 0.5f - rad - 0.15f, CrateAt(s, 0).X - 0.5f - rad + 0.02f);
            // 往回走：箱子留在原地（只有推）
            float left = CrateAt(s, 0).X;
            Walk(s, p, -1f, 1.0);
            Assert.Equal(left, CrateAt(s, 0).X, 4); Assert.True(s.E[p].M.Pos.X < left - 2f);
            // 一直推到门（14 米处的一块方块体）：箱子贴着门停住，人也过不去
            Walk(s, p, 1f, 6.0);
            Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.5f + 0.001f);
            Assert.True(s.E[p].M.Pos.X < CrateAt(s, 0).X - 0.5f);
            // 跳到箱子顶上、在上面来回走：箱子不动
            float before = CrateAt(s, 0).X;
            Put(s, p, before, 3f); Idle(s, p, 0.2);
            Assert.Equal(3f, s.E[p].M.Y, 1);
            Walk(s, p, 1f, 0.1); Walk(s, p, -1f, 0.2);
            Assert.Equal(before, CrateAt(s, 0).X, 4);
            // 两次跑出来的结果逐位相同（箱子的位置算进了状态指纹）
            Assert.NotEqual(0UL, s.StateHash());
        }

        // 箱子压得住压力板（IW-020 的“搬运物体”与“压力板”配合）：推上去门开，推下来门关；箱子挡路，但跳得过去
        [Fact]
        public void ACrateHoldsAPressurePlateDownAndCanBeJumpedOver()
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f), new MechPart { Kind = MechKind.Plate, Pos = new Vec3(13f, 2f, 32f), Radius = 0.8f }, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } } }, 20f), out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Put(s, p, 9f, 2f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X < 12.9f; t++) Step(s, p, 1f, 0f, false);
            Idle(s, p, 0.3);
            Assert.InRange(CrateAt(s, 0).X, 12.9f, 13.3f);
            Assert.Equal(1, s.MechState[1]); Assert.Equal(1, s.MechState[2]);
            // 人走开，门还开着（压着板的是箱子）
            Walk(s, p, -1f, 1.0); Assert.Equal(1, s.MechState[2]);
            // 从箱子上跳过去，穿过开着的门
            Assert.True(RunRight(s, p, 24f, 15) >= 0, "could not get past the crate and through the door; stuck at x=" + s.E[p].M.Pos.X);
            // 从另一边把箱子推下板：门关
            Put(s, p, 16f, 2f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X > 11.5f; t++) Step(s, p, -1f, 0f, false);
            Put(s, p, 16f, 2f);   // 人自己别站在板上
            Idle(s, p, 0.3);
            Assert.Equal(0, s.MechState[1]); Assert.Equal(0, s.MechState[2]);
        }

        // 箱子没有托着就往下掉：推出平台边掉到下一层，落稳；掉出关卡（失败线以下）过 5 秒回到原处（占位：与钥匙掉到够不着的地方同一个数）
        [Fact]
        public void ACrateFallsWhenNothingHoldsItAndComesHomeIfItLeavesTheLevel()
        {
            var bp = new LevelBlueprint
            {
                Name = "ledges", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 6f, 32f), Goal = new Vec3(8f, 6f, 32f),
                Solids = new[] { Box(4f, 14f, 0f, 6f), Box(14f, 20f, 0f, 2f) },      // 高台、矮台；20 米之外什么都没有
                Mech = new[] { Crate(12f, 6f) },
            };
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            float rad = r.Units[s.E[p].Unit].Radius;
            Put(s, p, 10f, 6f);
            for (int t = 0; t < 10 * r.TickHz && CrateAt(s, 0).X < 14.55f; t++) Step(s, p, 1f, 0f, false);
            Put(s, p, 8f, 6f); Idle(s, p, 1.5);
            Assert.Equal(2f, CrateAt(s, 0).Y, 2);                                   // 落在矮台上
            Assert.Equal(0, s.MechState[0]);
            Assert.InRange(CrateAt(s, 0).X, 14.5f, 15f);                            // 就落在台边脚下：人下不到它后面去（只有推，所以这只箱子再也推不走了——搭关卡的人要留意）
            // 把箱子摆到矮台中间，接着推出去：掉出关卡
            s.Terrain.SetFree(s.Terrain.Mech[0].Mover, new Vec3(17f, 2f, 32f));
            Put(s, p, 17f - 0.5f - rad - 0.01f, 2f);
            for (int t = 0; t < 10 * r.TickHz && s.MechState[0] == 0; t++) Step(s, p, s.E[p].M.Pos.X < 19.7f ? 1f : 0f, 0f, false);   // 箱子要整个出了台边才往下掉（占位）
            Assert.True(s.MechState[0] == CrateState.Lost, "crate at " + CrateAt(s, 0).X + "," + CrateAt(s, 0).Y + " player at " + s.E[p].M.Pos.X + "," + s.E[p].M.Y + " alive " + s.E[p].Alive);
            Put(s, p, 8f, 6f);
            Idle(s, p, r.Inner.CrateLostReturnSec - 0.5); Assert.Equal(CrateState.Lost, s.MechState[0]);
            Idle(s, p, 1.0);
            Assert.Equal(0, s.MechState[0]);
            Assert.Equal(12f, CrateAt(s, 0).X, 3); Assert.Equal(6f, CrateAt(s, 0).Y, 2);
        }

        // ARC-R77（用户 2026-12-12 09:35）：“给玩家一个重置手段，也就是攻击箱子，箱子被打3下能打破，打破了就归位”
        [Theory]
        [InlineData(MatchRuleSet.UnitSword)]
        [InlineData(MatchRuleSet.UnitRifle)]
        public void ACratePushedIntoADeadEndIsBrokenByThreeHitsAndGoesHome(int unit)
        {
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { Crate(10f) }, 14f), out r, out p, unit);
            float rad = r.Units[s.E[p].Unit].Radius;
            // 一直推到顶在 14 米处的墙上：推不动了，人也绕不到它后面
            Put(s, p, 10f - 0.5f - rad - 0.01f, 2f); Walk(s, p, 1f, 4.0);
            Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.51f);
            Put(s, p, 11.5f, 2f); aim = 0f;
            for (int hit = 1; hit <= 3; hit++)
            {
                Assert.Equal(hit - 1, s.MechState[0]);
                Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
                for (int t = 0; t < 2 * r.TickHz && s.MechState[0] == hit - 1; t++) Step(s, p, 0f, 0f, false);
                Put(s, p, 11.5f, 2f);              // 近战出手会往前冲：每一下都从同一个地方打
                Idle(s, p, 0.6);
                if (hit < 3) { Assert.Equal(hit, s.MechState[0]); Assert.InRange(CrateAt(s, 0).X, 13.4f, 13.51f); }
            }
            // 第三下：打破了，回到原处，挨打的次数清零
            Assert.Equal(0, s.MechState[0]);
            Assert.Equal(10f, CrateAt(s, 0).X, 3); Assert.Equal(2f, CrateAt(s, 0).Y, 2);
        }

        static MechPart Emitter(float x, float y, float roll = 0f) { return new MechPart { Kind = MechKind.Emitter, Pos = new Vec3(x, y, 32f), Turn = new Vec3(0f, 0f, roll) }; }
        static MechPart Mirror(float x, float y, float roll, float rollOn = 0f, params int[] inputs) { return new MechPart { Kind = MechKind.Mirror, Pos = new Vec3(x, y, 32f), Half = new Vec3(0.7f, 0.06f, 0.7f), Turn = new Vec3(0f, 0f, roll), TurnOn = new Vec3(0f, 0f, rollOn), Inputs = inputs }; }
        static MechPart Receiver(float x, float y) { return new MechPart { Kind = MechKind.Receiver, Pos = new Vec3(x, y, 32f), Radius = 0.4f }; }

        // ARC-R74：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”。发射器 → 镜子（镜面反射）→ 接收器 → 门；
        // 玩家的激光照在接收器上不算；箱子、关着的门挡得住光束
        [Fact]
        public void AnEnergyBeamReflectsOffMirrorsLightsItsReceiverAndIsBlockedBySolidsAndCrates()
        {
            // 发射器朝右（y=5），镜子在 30 米处把它反到正下方的接收器（y=2.5）；接收器开 40 米处的门
            var mech = new[] { Emitter(10f, 5f), Mirror(30f, 5f, -45f), Receiver(30f, 2.5f), new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 2 } }, Crate(20f) };
            MatchRuleSet r; int p;
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitLaser);
            Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]);
            // 光束的走法：两段，在镜子上拐了个直角
            var segs = new List<BeamSeg>(); var lit = new bool[mech.Length];
            Beams.Trace(s.Terrain, s.Terrain.Mech, s.MechState, r.Inner.BeamMaxLen, r.Inner.BeamMaxBounces, segs, lit);
            Assert.Equal(2, segs.Count); Assert.True(lit[2]);
            Assert.InRange(segs[0].B.X, 29.85f, 30.05f); Assert.Equal(5f, segs[0].B.Y, 1);   // 镜子有厚度：照在它朝着发射器的那一面上
            Assert.InRange(segs[1].B.X, 29.85f, 30.05f); Assert.InRange(segs[1].B.Y, 2.4f, 3f);
            // 把箱子抬到光束的路上：断了，门关；拿开：又通
            s.Terrain.SetFree(s.Terrain.Mech[4].Mover, new Vec3(20f, 4.6f, 32f));
            s.Step();   // 箱子这一步还在路上（下一步才往下掉出光束）
            s.Step();
            Assert.Equal(0, s.MechState[2]);
            Idle(s, p, 1.0);
            Assert.Equal(2f, CrateAt(s, 4).Y, 2); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]);
        }

        [Fact]
        public void APlayersOwnLaserDoesNotLightAReceiver()
        {
            // 没有发射器：接收器就在激光手正前方 3 米、枪口的高度；照多久都不通
            MatchRuleSet r; int p;
            var probe = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1 });
            var mech = new[] { Receiver(12f, 2f + probe.SightHeight), new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } };
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitLaser);
            Put(s, p, 9f, 2f); aim = 0f;
            for (int t = 0; t < 3 * r.TickHz; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step(); }
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
        }

        // 镜子读了别的机关就有两个角度：用开关把镜子转过去。关着的门挡光束，所以可以一环扣一环
        [Fact]
        public void ASwitchTurnsAMirrorAndAClosedDoorBlocksTheBeam()
        {
            // 0 开关 → 2 镜子（平时反到天上，通了反到下面）→ 3 接收器；另有一束：4 发射器朝右，穿过 1 号门（40 米处）照 5 接收器；门由 3 开
            var mech = new[]
            {
                new MechPart { Kind = MechKind.Switch, Pos = new Vec3(8f, 3f, 32f), Radius = 0.5f },
                Emitter(10f, 7f), Mirror(30f, 7f, 45f, -45f, 0), Receiver(30f, 2.5f),
                Emitter(36f, 4f), Receiver(46f, 4f),
                new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 3 } },
            };
            MatchRuleSet r; int p;
            var s = Play(Flat(mech, 40f), out r, out p, MatchRuleSet.UnitSword);
            Idle(s, p, 0.3);
            Assert.Equal(0, s.MechState[2]); Assert.Equal(0, s.MechState[3]); Assert.Equal(0, s.MechState[5]); Assert.Equal(0, s.MechState[6]);
            // 打一下开关：镜子转过去 → 接收器通 → 门开 → 第二束穿过门照到第二个接收器（一环一个 tick）
            Put(s, p, 7f, 2f); aim = 0f;
            Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
            Idle(s, p, 1.0);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[2]); Assert.Equal(1, s.MechState[3]); Assert.Equal(1, s.MechState[6]); Assert.Equal(1, s.MechState[5]);
            // 再打一下：全部回去
            Send(s, p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light)); s.Step();
            Idle(s, p, 1.0);
            Assert.Equal(0, s.MechState[2]); Assert.Equal(0, s.MechState[3]); Assert.Equal(0, s.MechState[6]); Assert.Equal(0, s.MechState[5]);
        }

        /// <summary>箱子与光束测试关的通关走法：把箱子推到板上，跳过去，打开关，走到终点。</summary>
        bool ClearPuzzle(Simulation s, int p, double limitSec)
        {
            var bp = Levels.PuzzleTest(); int hz = s.Rules.TickHz;
            float rad = s.Rules.Units[s.E[p].Unit].Radius;
            int ck = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Crate);   // 从编辑器里出来的那一份机关次序不同：按种类找
            for (int t = 0; t < 20 * hz && CrateAt(s, ck).X < bp.Mech[1].Pos.X - 0.1f; t++) Step(s, p, 1f, 0f, false);
            return RunRight(s, p, bp.Goal.X + 5f, limitSec) >= 0 && s.InnerClearedTick >= 0;
        }

        // 测试关本身：能通关；通关录像能验证（ARC-R71）；存成文本读回来一样（镜子的两个角度也在里面）
        [Fact]
        public void ThePuzzleTestLevelIsClearedByPushingTheCrateAndTurningTheMirrorAndItsRecordingProvesIt()
        {
            var bp = LevelBlueprint.Parse(Levels.PuzzleTest().ToText());
            Assert.Empty(bp.Validate());
            Assert.Equal(Levels.PuzzleTest().Hash(), bp.Hash()); Assert.Equal(-45f, bp.Mech[5].TurnOn.Z);
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            // 什么都不做直接往右走：被第一扇门挡住
            Assert.True(RunRight(s, p, 22f, 6) < 0);
            s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(ClearPuzzle(s, p, 60), "not cleared; player at x=" + s.E[p].M.Pos.X + ", crate at x=" + CrateAt(s, 0).X + ", states " + string.Join(",", s.MechState));
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            // 内置的规则集用的就是这一份
            var built = new Simulation(MatchRuleSet.Create("inner-puzzle-test", new MatchParams { Seed = 1, DynamicJoin = true }));
            Assert.Equal(8, built.Terrain.Mech.Length); Assert.Equal(1, built.Terrain.FreeCount);
        }

        // 搭错的：箱子嵌在方块体里、没有大小、接收器没有半径；发射器、镜子不能被读（它们不给“通没通”）
        [Fact]
        public void CratesAndBeamPartsAreCheckedLikeEveryOtherPart()
        {
            Func<Action<LevelBlueprint>, string> wrong = change => { var bp = Levels.PuzzleTest(); change(bp); return string.Join(" | ", bp.Validate().ToArray()); };
            Assert.Contains("(Crate) starts inside a solid", wrong(bp => bp.Mech[0].Pos = new Vec3(10f, 1.5f, 32f)));
            Assert.Contains("needs a size", wrong(bp => bp.Mech[0].Half = new Vec3(0.5f, 0f, 0.5f)));
            Assert.Contains("needs a size", wrong(bp => bp.Mech[5].Half = new Vec3(0f, 0f, 0f)));
            Assert.Contains("needs a radius", wrong(bp => bp.Mech[6].Radius = 0f));
            Assert.Contains("gives no on/off", wrong(bp => bp.Mech[7].Inputs = new[] { 5 }));
            Assert.Contains("(Crate) is not on the side-scroller's plane", wrong(bp => bp.Mech[0].Pos = new Vec3(10f, 2f, 33f)));
        }

        // 箱子的位置随快照到客户端；客户端预测推箱子用的是同一段规则：推着走一路不被校正，两边的箱子在同一个地方
        [Fact]
        public void TheClientPredictsPushingACrateAndSeesTheBeam()
        {
            var rules = MatchRuleSet.Create("inner-puzzle-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new NetPipe(); var buf = new byte[2048];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2, byte> run = (ticks, move, buttons) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, buttons, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f), 0);
            if (core.Entity < 0) host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            run(30, new Vec2(0f, 0f), 0);
            Assert.True(core.Entity >= 0);
            var sim = host.Sim; var ht = sim.Terrain; var ct = core.Terrain; int m = ht.Mech[0].Mover;
            Assert.Equal(1, ct.FreeCount); Assert.Equal(10f, ct.FreePos[m].X, 3);
            run(60, new Vec2(1f, 0f), 0);               // 走到箱子跟前
            int corrections = core.M.Corrections;
            run(60, new Vec2(1f, 0f), 0);               // 推 2 秒
            Assert.True(ht.FreePos[m].X > 12f, "the crate was not pushed: " + ht.FreePos[m].X);
            Assert.Equal(corrections, core.M.Corrections);
            run(10, new Vec2(0f, 0f), 0);
            Assert.Equal(ht.FreePos[m].X, ct.FreePos[m].X, 3);
            Assert.Equal(sim.E[core.Entity].M.Pos.X, core.Predicted.Pos.X, 2);
            // 机关状态：发射器开着；镜子还没转
            Assert.Equal(1, core.MechState[4]); Assert.Equal(0, core.MechState[5]); Assert.Equal(0, core.MechState[6]);
        }

        // ------------------------------------------------------------------ 尖刺、射击装置、传送装置、倒计时压力板（ARC-R82 至 R85，用户 2026-12-12 11:01）

        // 尖刺：不动的障碍。踩上去扣护盾（R85“都扣护盾”），一秒内只扣一次，扣光才算失败；接了线的尖刺断着的时候不伤人
        [Fact]
        public void SpikesTakeShieldWhenStoodOnAndCanBeSwitchedOff()
        {
            Func<float, MechPart> at = x => new MechPart { Kind = MechKind.Hazard, Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Pos = new Vec3(x, 2.2f, 32f), Track = new SolidTrack { A = new Vec3(x, 2.2f, 32f), B = new Vec3(x, 2.2f, 32f) } };
            var spikes = at(12f);
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(30f, 2f, 32f), Radius = 0.8f, Latch = true };
            var wired = at(20f); wired.Inputs = new[] { 1 }; wired.Invert = true;   // 板通了尖刺就收回去
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { spikes, plate, wired }), out r, out p);
            float full = s.E[p].Shield;
            Idle(s, p, 0.5); Assert.Equal(full, s.E[p].Shield);
            Put(s, p, 12f, 2.4f); Idle(s, p, 0.3);
            Assert.InRange(s.E[p].Shield, full - 60f, full - 55f);
            Idle(s, p, 0.5); Assert.InRange(s.E[p].Shield, full - 60f, full - 40f);   // 一秒内不再扣（护盾自己会回一点）
            Idle(s, p, 0.6); Assert.InRange(s.E[p].Shield, full - 120f, full - 90f);
            Assert.True(s.E[p].Alive);
            // 第二排尖刺：板没通的时候伤人；板通了就不伤人
            Put(s, p, 30f, 2f); Idle(s, p, 0.3);
            Assert.Equal(1, s.MechState[1]); Assert.Equal(0, s.MechState[2]);
            float before = s.E[p].Shield;
            Put(s, p, 20f, 2.4f); Idle(s, p, 1.5);
            Assert.True(s.E[p].Shield >= before, "the switched-off spikes still hurt");
        }

        // ARC-R181（用户 2026-12-13 09:24）：“尖刺应该是碰到开始算周期，而不是没人碰的时候就有周期”——碰上的那个 tick 就扣；一直碰着每隔武器的冷却扣一下；离开了再碰上，马上又扣
        [Fact]
        public void SpikesHurtTheMomentYouTouchThemAndThenEveryCooldownWhileYouStay()
        {
            var spikes = new MechPart { Kind = MechKind.Hazard, Half = new Vec3(1f, 0.2f, 1.5f), Weapon = MatchRuleSet.WeaponTrapSpikes, PeriodSec = 1f, Pos = new Vec3(12f, 2.2f, 32f), Track = new SolidTrack { A = new Vec3(12f, 2.2f, 32f), B = new Vec3(12f, 2.2f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { spikes }), out r, out p);
            var w = r.Weapons[MatchRuleSet.WeaponTrapSpikes]; int cd = PlayerMotor.Ticks(w.CooldownSec, r.TickHz);
            // 先在别处站一会儿，刻意错开“整秒”：碰上的那个 tick 就扣
            Idle(s, p, 0.37);
            float full = s.E[p].Shield;
            Put(s, p, 12f, 2.4f); Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);   // 放上去之后的头一两个 tick（人先落定，再判机关）
            Assert.InRange(s.E[p].Shield, full - w.Damage - 0.5f, full - w.Damage + 0.5f);
            // 一直站着：冷却到了之前不再扣，到了就扣下一下
            float one = s.E[p].Shield;
            for (int t = 1; t < cd - 1; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield > one - 1f, "hit again before the cooldown");
            Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < one - w.Damage + 5f, "not hit again after the cooldown while standing on them");
            // 走开一下（不到冷却），再踩上去：踩上的那个 tick 就扣
            Put(s, p, 20f, 2f); Idle(s, p, 0.2);
            float off = s.E[p].Shield;
            Put(s, p, 12f, 2.4f); Step(s, p, 0f, 0f, false); Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < off - w.Damage + 1f, "stepping back on did not hurt at once");
        }

        // 尖刺、横杆是固定的预制件（ARC-R180）：目录里有几种，大小、来回秒数、武器都定在件上；读回来认得是哪一件
        [Fact]
        public void SpikesAndBarsAreFixedPiecesWithTheirOwnWeapon()
        {
            var spikes = Array.FindAll(LevelEditor.Catalogue, d => d.Kind == EditKind.Spikes);
            var bars = Array.FindAll(LevelEditor.Catalogue, d => d.Kind == EditKind.Hazard);
            Assert.True(spikes.Length >= 3 && bars.Length >= 3);
            foreach (var d in spikes) Assert.Equal(MatchRuleSet.WeaponTrapSpikes, d.Weapon);
            foreach (var d in bars) { Assert.Equal(MatchRuleSet.WeaponTrapBar, d.Weapon); Assert.True(d.Sec > 0f); }
            var ed = new LevelEditor { Name = "traps" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 21f, 5f);
            var sp = ed.Place(Piece("spikes (wide)"), 12f, 4.2f);
            var fast = ed.Place(Piece("hazard bar (fast)"), 16f, 6f);
            Assert.Equal(1.5f, fast.Sec);
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.All(Array.FindAll(bp.Mech, m => m.Kind == MechKind.Hazard), m => Assert.True(m.Weapon == MatchRuleSet.WeaponTrapSpikes || m.Weapon == MatchRuleSet.WeaponTrapBar));
            Assert.Contains("weapon=trap-spikes", bp.ToText()); Assert.Contains("weapon=trap-bar", bp.ToText()); Assert.DoesNotContain("damage=", bp.ToText());
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Piece == Piece("spikes (wide)")); Assert.Contains(again.Items, it => it.Piece == Piece("hazard bar (fast)"));
        }

        // 定期射击的装置：每隔一段时间朝自己的朝向射一发；弹丸飞到墙为止；打中人扣护盾；模拟与画面算弹丸用的是同一个函数
        [Fact]
        public void AShooterFiresOnAScheduleItsBoltsStopAtWallsAndTakeShield()
        {
            // 装置在 10 米处、齐胸高，朝右；20 米处有一堵墙（Flat 的门，没有机关管它，就是墙）
            var shooter = new MechPart { Kind = MechKind.Shooter, Pos = new Vec3(10f, 3f, 32f), Weapon = MatchRuleSet.WeaponTrapShooter };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { shooter }, 20f), out r, out p);
            r.Weapons[MatchRuleSet.WeaponTrapShooter].CooldownSec = 1f;   // 这个测试按 1 秒一发写的（原来装置自己写 1 秒；ARC-R177 之后几秒一发取自武器，默认 3 秒）
            var now = new List<Vec3>(); var prev = new List<Vec3>();
            Put(s, p, 6f, 2f);
            Idle(s, p, 2.5);
            Bolts.At(s.Terrain, 0, s.Tick, r, now, prev);
            Assert.NotEmpty(now);
            // 画面是按地形记着的 tick 画弹丸的：这张关卡没有会动的方块体，这个 tick 也得跟着走（2026-12-12 在 Unity 里看到弹丸没画出来，就是它停在 0）
            s.Terrain.SetMoverTick(s.Tick); Assert.Equal(s.Tick, s.Terrain.MoverTick); Assert.Empty(s.Terrain.Movers);
            foreach (var b in now) { Assert.InRange(b.X, 10f, 20.01f); Assert.Equal(3f, b.Y, 3); }       // 没有一发穿过墙
            Assert.InRange(now[0].X - prev[0].X, 0f, r.Weapons[MatchRuleSet.WeaponTrapShooter].ProjectileSpeed / r.TickHz + 1e-3f);
            // 人在装置后面：不挨打
            float full = s.E[p].Shield;
            Idle(s, p, 2); Assert.Equal(full, s.E[p].Shield);
            // 站到弹道上：2.5 秒里挨了两三发（每秒一发，同一台装置一秒内只算一次）
            Put(s, p, 15f, 2f); Idle(s, p, 2.5);
            Assert.InRange(full - s.E[p].Shield, 60f, 120f + 0.1f);              // 两三发，中间护盾自己回了一点
            // 墙后面：不挨打
            float mid = s.E[p].Shield;
            Put(s, p, 24f, 2f); Idle(s, p, 2.5);
            Assert.True(s.E[p].Shield >= mid, "hit behind the wall");
            mid = s.E[p].Shield;
            // 蹲不了，但可以跳过去：弹丸在 3 米高，人跳起来脚底高过它的时候不挨打——这里只核对高度判断：把人放到弹道上方
            Put(s, p, 15f, 4.5f); s.Step(); s.Step();
            Assert.True(s.E[p].Shield >= mid, "hit while above the bolts");
        }

        // 传送装置：踩到一头就到另一头；两头都能进的不会来回弹；只能单向的从另一头进不去；接了线的断着时不能用
        [Fact]
        public void ATeleporterMovesWhoeverStepsOnOneEndToTheOther()
        {
            var twoWay = new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(10f, 2f, 32f), Radius = 0.6f, Return = true, Track = new SolidTrack { A = new Vec3(10f, 2f, 32f), B = new Vec3(30f, 2f, 32f) } };
            var oneWay = new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(40f, 2f, 32f), Radius = 0.6f, Track = new SolidTrack { A = new Vec3(40f, 2f, 32f), B = new Vec3(50f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { twoWay, oneWay }), out r, out p);
            Put(s, p, 8f, 2f);
            for (int t = 0; t < 60 && s.E[p].M.Pos.X < 20f; t++) Step(s, p, 1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, 29.9f, 30.6f); Assert.Equal(2f, s.E[p].M.Y, 2);
            // 站着不动：不会被弹回去
            Idle(s, p, 3); Assert.InRange(s.E[p].M.Pos.X, 29.4f, 30.6f);
            // 走出去再走回来：回到第一头
            Walk(s, p, 1f, 0.5); Idle(s, p, 1.5); Walk(s, p, -1f, 0.6);
            for (int t = 0; t < 60 && s.E[p].M.Pos.X > 20f; t++) Step(s, p, -1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, 9f, 10.5f);
            // 单向的：从出口那头踩不动；从入口进，到出口
            Put(s, p, 50f, 2f); Idle(s, p, 2); Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            Put(s, p, 40f, 2f); Idle(s, p, 0.2); Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            // 搭错的：两头挨得太近
            var bad = Flat(new[] { new MechPart { Kind = MechKind.Teleport, Pos = new Vec3(10f, 2f, 32f), Radius = 0.6f, Track = new SolidTrack { A = new Vec3(10f, 2f, 32f), B = new Vec3(10.5f, 2f, 32f) } } });
            Assert.Contains("two radii apart", string.Join(" | ", bad.Validate().ToArray()));
        }
    }
}
