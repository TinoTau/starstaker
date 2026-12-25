// InnerTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ACountdownPlateKeepsItsDoorOpenForItsTimeAndThenLetsGo、ABouncePadThrowsWhoeverStandsOnItToItsHeight、WindLiftsOrPushesWhoeverIsInside、InALowGravityZoneJumpsGoHigherAndFallsAreSlower、ARailCarriesWhoeverStepsOnItToItsEnd、HoldingJumpNearASwingPointHangsYouFromItAcrossAGap、ABreakableWallOpensForGoodWhenAnExplosionReachesIt、RisingWaterFloatsPlayersAndCratesUp、RailsAndWaterAreInTheEditorCatalogue、WaterComesInFixedShapesAndSeveralPiecesSideBySideMakeOneSurface……
using System;
using System.Collections.Generic;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // 触发倒计时的压力板（R83：倒计时走完“机关断开”）：踩一下，门开 3 秒，时间到了关；站着不走不会续；再踩重新开始。状态是剩下的时间，一档一档往下掉
        [Fact]
        public void ACountdownPlateKeepsItsDoorOpenForItsTimeAndThenLetsGo()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f, HoldSec = 3f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } }, 20f), out r, out p);
            Idle(s, p, 0.3); Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            Put(s, p, 10f, 2f); Idle(s, p, 0.1);
            Assert.Equal(InnerRules.CountdownSteps, s.MechState[0]); Assert.Equal(1, s.MechState[1]);
            Put(s, p, 6f, 2f); Idle(s, p, 1.4);
            Assert.InRange((int)s.MechState[0], InnerRules.CountdownSteps / 2 - 1, InnerRules.CountdownSteps / 2 + 1); Assert.Equal(1, s.MechState[1]);
            Idle(s, p, 1.7);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            // 一直站在上面：还是 3 秒就断
            Put(s, p, 10f, 2f); Idle(s, p, 3.3);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            // 走下来再踩：重新开始
            Put(s, p, 6f, 2f); Idle(s, p, 0.2); Put(s, p, 10f, 2f); Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[1]);
            // 3 秒够从板跑到门后面（10 米，每秒 6 米）：这就是它的玩法
            Assert.True(RunRight(s, p, 22f, 3) >= 0, "did not make it through the door in time; at x=" + s.E[p].M.Pos.X);
            // 既是倒计时又是踩过就一直通：搭错
            var both = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f, HoldSec = 3f, Latch = true };
            Assert.Contains("not both", string.Join(" | ", Flat(new[] { both }).Validate().ToArray()));
        }

        // ------------------------------------------------------------------ 弹跳垫、气流、多人同时触发（ARC-R86，用户 2026-12-12 11:34）

        // 弹跳垫：站上去就被弹起来，弹到它写的高度；跳不上去的高台靠它上得去；接了线、断着的时候不弹
        [Fact]
        public void ABouncePadThrowsWhoeverStandsOnItToItsHeight()
        {
            var pad = new MechPart { Kind = MechKind.Bounce, Pos = new Vec3(10f, 2f, 32f), Radius = 0.7f, Power = 4f };
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(40f, 2f, 32f), Radius = 0.8f, Latch = true };
            var wired = new MechPart { Kind = MechKind.Bounce, Pos = new Vec3(30f, 2f, 32f), Radius = 0.7f, Power = 4f, Inputs = new[] { 1 } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { pad, plate, wired }), out r, out p);
            Put(s, p, 10f, 2f);
            float top = 2f;
            for (int t = 0; t < 2 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.InRange(top, 2f + 3.7f, 2f + 4.1f);                         // 弹到 4 米上下（跳只有 1.2 米）
            Assert.True(s.E[p].Alive);
            // 没通的那一块不弹
            Put(s, p, 30f, 2f); top = 2f;
            for (int t = 0; t < r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.Equal(2f, top, 2);
            Put(s, p, 40f, 2f); Idle(s, p, 0.2); Put(s, p, 30f, 2f); top = 2f;
            for (int t = 0; t < r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.True(top > 5f, "the pad did not bounce once it was switched on: " + top);
        }

        // 气流：朝上的把人托起来、托到范围顶上；横着的把人推着走、推到墙为止
        [Fact]
        public void WindLiftsOrPushesWhoeverIsInside()
        {
            var up = new MechPart { Kind = MechKind.Wind, Pos = new Vec3(10f, 6f, 32f), Half = new Vec3(1f, 4f, 1.5f), Power = 8f, Turn = new Vec3(0f, 0f, 90f) };
            var side = new MechPart { Kind = MechKind.Wind, Pos = new Vec3(30f, 3f, 32f), Half = new Vec3(4f, 1.5f, 1.5f), Power = 5f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { up, side }, 36f), out r, out p);           // 36 米处有一堵墙
            Put(s, p, 10f, 2f);
            float top = 2f;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }
            Assert.InRange(top, 8f, 12.5f);                                    // 托到范围顶上（10 米）附近，出了范围就往下落、落回来又被托起
            Assert.True(s.E[p].M.Y > 5f, "the updraft let go: " + s.E[p].M.Y);
            // 横风：站着不动被推着走，推到墙跟前停住
            Put(s, p, 27f, 2f); Idle(s, p, 0.5);
            Assert.InRange(s.E[p].M.Pos.X, 29f, 30f);
            Idle(s, p, 3);
            Assert.InRange(s.E[p].M.Pos.X, 33.9f, 35.6f);
            // 风外面不受影响
            Put(s, p, 20f, 2f); Idle(s, p, 1); Assert.Equal(20f, s.E[p].M.Pos.X, 2); Assert.Equal(2f, s.E[p].M.Y, 2);
        }

        // 低重力的范围（ARC-R90 的第一种）：里面跳得高、落得慢；外面照常
        [Fact]
        public void InALowGravityZoneJumpsGoHigherAndFallsAreSlower()
        {
            var zone = new MechPart { Kind = MechKind.Gravity, Pos = new Vec3(20f, 8f, 32f), Half = new Vec3(4f, 6f, 1.5f), Power = 0.3f };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { zone }), out r, out p);
            Func<float, float[]> jumpAt = x =>
            {
                Put(s, p, x, 2f); Idle(s, p, 0.2);
                float top = 2f; int air = 0;
                Step(s, p, 0f, 0f, true);
                for (int t = 0; t < 6 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); top = Math.Max(top, s.E[p].M.Y); if (s.E[p].M.Y > 2.01f) air++; }
                return new[] { top - 2f, air / (float)r.TickHz };
            };
            var outside = jumpAt(8f); var inside = jumpAt(20f);
            Assert.InRange(outside[0], r.JumpHeight - 0.1f, r.JumpHeight + 0.1f);
            Assert.InRange(inside[0], r.JumpHeight / 0.3f - 0.4f, r.JumpHeight / 0.3f + 0.4f);     // 重力三成：跳三倍多高
            Assert.True(inside[1] > outside[1] * 2.5f, "air time inside " + inside[1] + " s, outside " + outside[1] + " s");
            Assert.Contains("gravity between", string.Join(" | ", Flat(new[] { new MechPart { Kind = MechKind.Gravity, Pos = new Vec3(20f, 8f, 32f), Half = new Vec3(4f, 6f, 1.5f), Power = 0f } }).Validate().ToArray()));
        }

        // 滑轨（ARC-R93“滑轨踩上去自动滑到头”）：踩上去不用按键就被带到另一头；中途按跳跃跳下来
        [Fact]
        public void ARailCarriesWhoeverStepsOnItToItsEnd()
        {
            var rail = new MechPart { Kind = MechKind.Rail, Pos = new Vec3(10f, 2.2f, 32f), Power = 8f, Track = new SolidTrack { A = new Vec3(10f, 2.2f, 32f), B = new Vec3(22f, 7f, 32f) } };
            MatchRuleSet r; int p;
            var s = Play(Flat(new[] { rail }), out r, out p);
            Put(s, p, 10.3f, 2f);
            float top = 2f; int t = 0;
            for (; t < 3 * r.TickHz && s.E[p].M.Pos.X < 21.9f; t++) { Step(s, p, -1f, 0f, false); top = Math.Max(top, s.E[p].M.Y); }   // 一路按着往回走也没用
            Assert.True(s.E[p].M.Pos.X >= 21.9f, "did not reach the end: x=" + s.E[p].M.Pos.X);
            Assert.InRange(top, 6.8f, 7.1f);
            Assert.InRange(t / (float)r.TickHz, 1.3f, 1.9f);                       // 约 12.9 米、每秒 8 米
            // 中途按跳跃：从轨上跳起来（能够到上面的东西）；还在轨的上方就落回轨上接着滑，一直到头
            Put(s, p, 10.3f, 2f); Idle(s, p, 0.5);
            float x0 = s.E[p].M.Pos.X, lineY = 2.2f + (x0 - 10f) / 12f * 4.8f; Assert.True(x0 > 12f);
            Step(s, p, 0f, 0f, true);
            float above = 0f;
            for (int k = 0; k < 10; k++) { Step(s, p, 0f, 0f, false); above = Math.Max(above, s.E[p].M.Y - lineY); }
            Assert.True(above > 0.8f, "the jump did not leave the rail: " + above);
            for (int k = 0; k < 3 * r.TickHz && s.E[p].M.Pos.X < 21.9f; k++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 21.9f, "did not land back on the rail and finish: x=" + s.E[p].M.Pos.X);
        }

        // 抓钩摆荡点（ARC-R92“人人都能用”，靠近按跳跃键就钩上）：跳起来按住跳跃键挂在点上，一路荡过跳不过去的大缺口；不按就掉下去
        [Fact]
        public void HoldingJumpNearASwingPointHangsYouFromItAcrossAGap()
        {
            // 两段地面，中间 8 米的缺口（跳只能过 3 米多）；缺口正上方 3 米高处一个摆荡点，绳长 4.2 米
            Func<LevelBlueprint> make = () => new LevelBlueprint
            {
                Name = "gap", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 2f, 32f), Goal = new Vec3(26f, 2f, 32f),
                Solids = new[] { Box(4f, 12f, 0f, 2f), Box(20f, 30f, 0f, 2f) },
                Mech = new[] { new MechPart { Kind = MechKind.Swing, Pos = new Vec3(16f, 5f, 32f), Radius = 4.2f } },
            };
            MatchRuleSet r; int p;
            // 不按跳跃键走过去：掉进缺口，回到起点
            var s = Play(make(), out r, out p);
            Put(s, p, 11f, 2f);
            for (int t = 0; t < 3 * r.TickHz && s.E[p].M.Pos.X < 20.5f && s.InnerFails[0] == 0; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X < 20.5f, "walked across the gap without the swing point");
            // 走到边上起跳，一直按着跳跃键往右：挂在点上荡过去，落在对面
            s = Play(make(), out r, out p);
            Put(s, p, 11f, 2f);
            float lowest = 9f, farthest = 0f;
            for (int t = 0; t < 6 * r.TickHz && s.E[p].M.Pos.X < 21f; t++)
            {
                Step(s, p, 1f, 0f, s.E[p].M.Pos.X > 11.6f && s.E[p].M.Pos.X < 19.8f);   // 荡到对面上方松开跳跃键：脱钩，落在对面
                if (s.E[p].M.Pos.X > 12.5f && s.E[p].M.Pos.X < 19.5f) { lowest = Math.Min(lowest, s.E[p].M.Y); var d = new Vec3(s.E[p].M.Pos.X - 16f, s.E[p].M.Y - 5f, 0f); farthest = Math.Max(farthest, d.Len); }
            }
            Assert.True(s.E[p].M.Pos.X >= 21f && s.E[p].Alive, "did not swing across: x=" + s.E[p].M.Pos.X + " y=" + s.E[p].M.Y);
            Assert.True(lowest > 0.6f, "dipped to y=" + lowest);                 // 没有掉到失败线
            Assert.InRange(farthest, 3.5f, 4.2f + 0.05f);                        // 一路上离点没有超过绳长
            Assert.Equal(0, s.InnerFails[0]);
        }

        // 能炸开的墙（ARC-R101“切换副武器是为了破坏某些墙壁”）：爆炸波及就开，开了不再关；打它、踩板都没用；离得远的爆炸不算
        [Fact]
        public void ABreakableWallOpensForGoodWhenAnExplosionReachesIt()
        {
            var ed = new LevelEditor { Name = "wall" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 20f, 5f);
            var wall = ed.Place(Piece("breakable wall"), 15f, 5.9f);
            Assert.True(wall.Latch);
            Assert.Empty(ed.Problems());                                         // 不用连线
            var bp = ed.ToBlueprint();
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitGrenade);
            int k = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Door);
            // 走过去：被墙挡住；用近战打也没用（这里直接核对状态）
            Assert.True(RunRight(s, p, 17f, 3) < 0);
            Assert.Equal(0, s.MechState[k]);
            // 10 米外的爆炸：够不着
            s.BlastAt(0, -1, -1, 0, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 2f, 0, -1, new Vec2(5f, 32f), 4.5f);
            s.Step(); Assert.Equal(0, s.MechState[k]);
            // 墙跟前的爆炸：开了，之后一直开着，人走得过去
            s.BlastAt(0, -1, -1, 0, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 2f, 0, -1, new Vec2(14f, 32f), 4.5f);
            s.Step(); Assert.Equal(1, s.MechState[k]);
            Idle(s, p, 3); Assert.Equal(1, s.MechState[k]);
            Assert.True(RunRight(s, p, 17f, 5) >= 0, "the wall still blocks: x=" + s.E[p].M.Pos.X);
        }

        // 水位升降（ARC-R91“浮在水面”）：水涨上去，浮在水面上的人和箱子都被托上去；水落下来，跟着落
        [Fact]
        public void RisingWaterFloatsPlayersAndCratesUp()
        {
            var bp = Flat(new[]
            {
                new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, 2f, 32f), Radius = 0.8f },
                new MechPart { Kind = MechKind.Platform, Mover = 0, Return = true, Inputs = new[] { 0 } },
                new MechPart { Kind = MechKind.Crate, Pos = new Vec3(29f, 2.6f, 32f), Half = new Vec3(0.5f, 0.5f, 0.5f) },
            });
            bp.Movers = new[] { new LevelMover { Water = true, PeriodSec = 6f, A = new Vec3(30f, 2.6f, 32f), B = new Vec3(30f, 5.6f, 32f),
                Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.3f, 0f), Half = new Vec3(3f, 0.3f, 1.5f) } } } };
            Assert.Contains(" water\n", bp.ToText()); Assert.True(LevelBlueprint.Parse(bp.ToText()).Movers[0].Water);
            MatchRuleSet r; int a;
            var s = Play(bp, out r, out a);
            Assert.True(s.Terrain.Movers[0].Water);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            // 两个人都要有输入才会动（没有输入的角色原地等着，不走移动的规则）：每个 tick 两个人各交一条
            Action<double> both = sec => { for (int k = 0; k < sec * r.TickHz; k++) { Send(s, b, InputCmd.From(new Vec2(0f, 0f), 0f, 0)); Step(s, a, 0f, 0f, false); } };
            Put(s, b, 31.5f, 2.6f); Put(s, a, 6f, 2f); both(1);
            Assert.Equal(2.6f, s.E[b].M.Y, 1); Assert.Equal(2.6f, CrateAt(s, 2).Y, 1);
            // 甲踩住板：水涨到顶，乙和箱子都在水面上
            Put(s, a, 10f, 2f); both(4);
            Assert.True(Math.Abs(s.E[b].M.Y - 5.6f) < 0.1f, "player at y=" + s.E[b].M.Y + " x=" + s.E[b].M.Pos.X + ", water top at " + s.Terrain.Movers[0].Group.Pose.Pos.Y + ", crate at " + CrateAt(s, 2).Y + ", states " + string.Join(",", s.MechState)); Assert.InRange(CrateAt(s, 2).Y, 5.55f, 5.7f);
            Assert.True(s.E[b].Alive);
            // 甲走开：水落回去，都跟着落
            Put(s, a, 6f, 2f); both(4);
            Assert.Equal(2.6f, s.E[b].M.Y, 1); Assert.InRange(CrateAt(s, 2).Y, 2.55f, 2.7f);
        }

        // 滑轨和水都在编辑器的目录里，变成蓝图再打开不走样
        [Fact]
        public void RailsAndWaterAreInTheEditorCatalogue()
        {
            var ed = new LevelEditor { Name = "rw" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 13f, 5f);
            var rail = ed.Place(Piece("rail (slide)"), 9f, 6f); ed.MoveEnd(rail.Id, 15f, 9f);
            var water = ed.Place(Piece("water 6x6"), 20f, 2f); ed.MoveEnd(water.Id, 20f, 5f);
            var plate = ed.Place(Piece("plate (hold)"), 11f, 4.1f);
            Assert.True(water.Water); Assert.True(water.Return);
            Assert.Null(ed.Connect(plate.Id, water.Id)); Assert.Null(ed.Connect(plate.Id, rail.Id));
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.True(bp.Movers[0].Water); Assert.Contains(bp.Mech, m => m.Kind == MechKind.Rail && m.Track.B.X == 15f);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Water);
        }

        // ARC-R176（用户 2026-12-13 08:40）：“水是预制件，准备几个不同形状的水，多放几个水就能扩大水面面积，不要给出缩放尺寸的接口”
        [Fact]
        public void WaterComesInFixedShapesAndSeveralPiecesSideBySideMakeOneSurface()
        {
            // 目录里有几种形状的水（左右 × 前后各不相同）
            var shapes = new HashSet<string>();
            foreach (var d in LevelEditor.Catalogue) if (d.Water) shapes.Add(d.HalfX + "x" + LevelEditor.BoxDepth(d));
            Assert.True(shapes.Count >= 3, "only " + shapes.Count + " water shapes");
            var ed = new LevelEditor { Name = "pond", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            ed.Place(Piece("START"), 8f, 3f, 10f);
            // 长条的水：转四分之一圈之后读回来还认得是同一件
            var strip = ed.Place(Piece("water 12x4"), 10f, 0.5f, 30f);
            Assert.Equal(6f, strip.HalfX); Assert.Equal(2f, strip.HalfZ);
            ed.Put(ed.HeldAgain(strip.Id, ed.Middle(strip), 0f, 90f)); strip = ed.Find(strip.Id);
            Assert.Equal(2f, strip.HalfX); Assert.Equal(6f, strip.HalfZ);
            // 两块 6x6 并排接在地板后面：顶面和地板一样高（2 米），一块接一块，不动（两头在同一处）
            var a = ed.Place(Piece("water 6x6"), 17f, 0.5f, 10f); ed.MoveEnd(a.Id, a.Pos.X, a.Pos.Y, a.Pos.Z);
            var b = ed.Place(Piece("water 6x6"), 23.2f, 0.5f, 10f); ed.MoveEnd(b.Id, b.Pos.X, b.Pos.Y, b.Pos.Z);
            Assert.Equal(14f, a.Pos.X - a.HalfX, 3); Assert.Equal(a.Pos.X + a.HalfX, b.Pos.X - b.HalfX, 3);      // 贴边吸齐
            ed.Place(Piece("GOAL"), 24f, 3.5f, 10f);
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Equal(2, again.Items.FindAll(it => it.Water && it.Piece == Piece("water 6x6")).Count);
            Assert.Single(again.Items.FindAll(it => it.Water && it.Piece == Piece("water 12x4")));
            // 从地板走过两块水：脚一直踩在 2 米高的水面上，接缝处不掉下去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float low = float.MaxValue;
            for (int t = 0; t < 4 * r.TickHz && s.E[p].M.Pos.X < 24f; t++) { Step(s, p, 1f, 0f, false); if (s.E[p].M.Pos.X > 14.5f) low = Math.Min(low, s.E[p].M.Y); }
            Assert.True(s.E[p].M.Pos.X >= 24f, "did not get across the water: x=" + s.E[p].M.Pos.X);
            Assert.Equal(2f, low, 1);
        }

        // ARC-R178（用户 2026-12-13 09:05）：“连在一起的水，给它们设置成同升同降就可以了”
        [Fact]
        public void WaterPiecesThatTouchRiseAndFallTogether()
        {
            var ed = new LevelEditor { Name = "pools", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            ed.Place(Piece("START"), 8f, 3f, 10f); ed.Place(Piece("GOAL"), 12f, 3f, 10f);
            var a = ed.Place(Piece("water 6x6"), 17f, 0.5f, 10f);
            var b = ed.Place(Piece("water 6x6"), 23.2f, 0.5f, 10f);   // 吸到 a 边上：连在一起
            var c = ed.Place(Piece("water 2x2"), 40f, 0.5f, 10f);     // 离得远：自己一块
            Assert.Equal(2, ed.WaterGroup(a).Count); Assert.Single(ed.WaterGroup(c));
            // 拖 b 的另一头：a 跟着（同样往上 2 米）；c 不动
            var cEnd = c.PosB;
            ed.MoveEnd(b.Id, b.Pos.X, b.Pos.Y + 2f, b.Pos.Z);
            Assert.Equal(a.Pos.Y + 2f, a.PosB.Y, 3); Assert.Equal(a.Pos.X, a.PosB.X, 3); Assert.Equal(cEnd, c.PosB);
            // 线连在 b 上，整片都听它的
            var plate = ed.Place(Piece("plate (stays)"), 13f, 2.07f, 10f);
            Assert.Null(ed.Connect(plate.Id, b.Id));
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Movers.Length);                                                  // 一片水是一组（两块），c 是另一组
            int pool = Array.FindIndex(bp.Movers, m => m.Parts.Length == 2);
            Assert.True(pool >= 0);
            Assert.Single(Array.FindAll(bp.Mech, m => m.Kind == MechKind.Platform));            // 只写一件机关
            Assert.Equal(pool, Array.Find(bp.Mech, m => m.Kind == MechKind.Platform).Mover);
            // 读回来还是三块水，两块连着；写出来一字不差
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(3, again.Items.FindAll(it => it.Water).Count);
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            // 对局里：压力板通了，站在 a 上的人（线没连在 a 上）也被托上去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(2, s.Terrain.Movers[pool].Group.Local.Items.Length);
            Put(s, p, 17f, 2f); s.E[p].M.Pos = new Vec2(17f, 10f); Idle(s, p, 0.3);   // 箱庭：前后也要放到水上
            float before = s.E[p].M.Y;
            s.MechState[Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Plate)] = 1;
            Idle(s, p, 6);
            Assert.True(s.E[p].M.Y > before + 1.8f, "the piece that was not wired did not rise with the one that was: " + before + " -> " + s.E[p].M.Y);
        }

        // 多人同时触发：要两个人的板，一个人踩不通，一个人加一只箱子也不通，两个人都踩上才通
        [Fact]
        public void APlateForTwoNeedsTwoPlayersAndACrateDoesNotCount()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(12f, 2f, 32f), Radius = 1.2f, People = 2 };
            MatchRuleSet r; int a;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } }, Crate(20f) }, 30f), out r, out a);
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, b, 6f, 2f);
            Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(0, s.MechState[1]);
            s.Terrain.SetFree(s.Terrain.Mech[2].Mover, new Vec3(12.6f, 2f, 32f)); Put(s, a, 11.4f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, b, 12.9f, 2.0f); s.Terrain.SetFree(s.Terrain.Mech[2].Mover, new Vec3(20f, 2f, 32f)); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[1]);
            Put(s, b, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
        }

        sealed class LatePipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore(); public double Now;
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, Now); }
        }

        // ARC-R201：“中途进来的人从最新的检查点开始加入闯关”——全队开到的检查点和有没有按下停止按钮都在快照里，观战时就知道；进场就在那个检查点
        [Fact]
        public void ALateJoinerSeesTheTeamsProgressAndStartsAtTheLatestCheckpoint()
        {
            var rules = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var buf = new byte[4096]; double now = 0;
            var pa = new LatePipe(); int ida = host.Connect(pa);
            host.Receive(ida, buf, pa.Core.WriteHello(buf, StarStaker.Sim.Net.Proto.SideAuto, StarStaker.Sim.Net.Proto.TierNone, "a"), 0);
            Action<int> run = ticks => { for (int k = 0; k < ticks; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; host.Tick(now); } };
            run(10);
            int a = pa.Core.Entity; Assert.True(a >= 0);
            var c = host.Sim.Terrain.Course;
            Put(host.Sim, a, c.Checkpoints[0].X, c.Checkpoints[0].Y); run(5);
            Assert.Equal(0, host.Sim.InnerCheckpoint);
            Put(host.Sim, a, c.Goal.X, c.Goal.Y); run(5);
            Assert.Equal(a, host.Sim.InnerClearedBy);
            // 乙这时才来：先观战（客户端播闯入的镜头），快照里已经有进度
            var pb = new LatePipe(); int idb = host.Connect(pb);
            host.Receive(idb, buf, pb.Core.WriteHello(buf, StarStaker.Sim.Net.Proto.SideSpectator, StarStaker.Sim.Net.Proto.TierNone, "b"), now);
            for (int k = 0; k < 10; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; pb.Now = now; host.Tick(now); }
            Assert.True(pb.Core.Entity < 0);
            Assert.Equal(0, pb.Core.InnerCheckpoint); Assert.Equal(a, pb.Core.InnerClearedBy);
            // 进场：出现在全队开到的检查点
            host.Receive(idb, buf, pb.Core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            for (int k = 0; k < 5; k++) { now += 1000.0 / rules.TickHz; pa.Now = now; pb.Now = now; host.Tick(now); }
            int b = pb.Core.Entity; Assert.True(b >= 0 && b != a);
            Assert.Equal(c.Checkpoints[0].X, host.Sim.E[b].M.Pos.X, 2);
        }

        // ARC-R195：“一人才有挑战速通，获得奖励”——一路上房间里只有自己才算单人；中途有人进来就不算了
        [Fact]
        public void OnlyARunWithNobodyElseInTheRoomCountsAsSolo()
        {
            var bp = LevelBlueprint.Parse("level solo 1 side 32 0.5 64\nstart 6.153579,0.70146275,32\ngoal 12.844302,0.70146275,32\nsolid 9.294302,-0.29853725,32 4,1,1.5 0 0 0\n");
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            var reached = log.Of(MatchEventType.InnerCleared);
            Assert.Single(reached); Assert.Equal(1, reached[0].D);   // 一个人从头到尾
            // 另一局：甲走到一半，乙进来，甲再到终点就不算单人；乙进来时房间里已经有人，也不算
            s = Play(bp, out r, out p); log = new Log(); s.Events = log;
            Idle(s, p, 0.3);
            int q = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            Put(s, q, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            reached = log.Of(MatchEventType.InnerCleared);
            Assert.Equal(2, reached.Count); Assert.Equal(0, reached[0].D); Assert.Equal(0, reached[1].D);
        }

        // ARC-R199（用户 2026-12-13）：“压力板显示数字……但数字不能超过在房间里的最大人数”；ARC-R195：一个人也能过
        [Fact]
        public void APlateAsksForAtMostAsManyPlayersAsAreInTheRoom()
        {
            var plate = new MechPart { Kind = MechKind.Plate, Pos = new Vec3(12f, 2f, 32f), Radius = 1.2f, People = 3 };
            MatchRuleSet r; int a;
            var s = Play(Flat(new[] { plate, new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 0 } } }, 30f), out r, out a);
            // 只有一个人：踩上去就开
            Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
            Put(s, a, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            // 两个人在场：一个人踩不开，两个人都踩上才开（板上写的是 3）
            int b = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, b, 6f, 2f); Put(s, a, 12f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, b, 12.9f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
            // 第三个人进来了：两个人又不够了
            int c = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, c, 6f, 2f); Idle(s, a, 0.3);
            Assert.Equal(0, s.MechState[0]);
            Put(s, c, 11.2f, 2f); Idle(s, a, 0.3);
            Assert.Equal(1, s.MechState[0]);
        }

        // 客户端预测弹跳垫与气流用的是同一段规则：被弹起来、被托起来的一路上不被校正
        [Fact]
        public void TheClientPredictsBouncePadsAndWind()
        {
            var ed = new LevelEditor { Name = "zones" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            ed.Place(Piece("bounce pad"), 11f, 4.2f);
            var wind = ed.Place(Piece("wind (fan)"), 18f, 7f);
            Assert.Equal(90f, wind.Roll); Assert.Equal(1f, wind.HalfX);                      // 朝上吹；转的只是朝向，范围不跟着转
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var lp = new LocalPlayer(bp);
            var sim = lp.Sim; int e = lp.Core.Entity;
            float top = 0f; int corrections = lp.Core.M.Corrections;
            for (int t = 0; t < 400 && sim.E[e].M.Pos.X < 21f; t++) { lp.Run(1, 1f, 0); top = Math.Max(top, sim.E[e].M.Y); }
            Assert.True(top > 4f + 3.5f, "the pad or the wind did not lift the player: " + top);
            Assert.True(sim.E[e].M.Pos.X >= 21f, "stuck at " + sim.E[e].M.Pos.X);
            Assert.Equal(corrections, lp.Core.M.Corrections);
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
        }
    }
}
