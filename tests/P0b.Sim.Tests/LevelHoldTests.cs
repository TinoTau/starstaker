// 拼装台上摆横版关卡（STN-R135）：举着的会摆成什么样、摆上、拿起来挪（线和设置还在）、45 度和 5 度、按住越来越快、台子上缩成多大；零件库五页、每一件有中文名。
using System;
using System.Linq;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public class LevelHoldTests
    {

        // 内置的关卡、测试按名字找零件：名字写错了当场报错，不会摆成别的
        [Fact]
        public void APieceIsFoundByItsNameOrNotAtAll()
        {
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++) Assert.Equal(LevelEditor.Catalogue[k].Name, LevelEditor.Catalogue[LevelEditor.PieceNamed(LevelEditor.Catalogue[k].Name)].Name);
            Assert.Throws<InvalidOperationException>(() => LevelEditor.PieceNamed("floor 8x3"));
        }

        [Fact]
        public void WhatIsHeldIsNotInTheLevelUntilItIsPutAndLandsWherePlaceWouldPutIt()
        {
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++)
            {
                // 每一件：举着再摆上，和旧编辑器直接放在那里，一字不差
                LevelEditor a = new LevelEditor(), b = new LevelEditor();
                foreach (var e in new[] { a, b }) e.Place(Piece("floor 8x2"), 10f, 3f);
                var h = a.Held(k, 12.2f, 5.1f, LevelEditor.FirstRoll(k));
                Assert.Single(a.Items); Assert.Equal(0, h.Id);
                var put = a.Put(h); b.Place(k, 12.2f, 5.1f);
                Assert.NotEqual(0, put.Id); Assert.Same(put, a.Find(put.Id));
                Assert.Equal(b.ToBlueprint().ToText(), a.ToBlueprint().ToText());
            }
            Assert.Equal(90f, LevelEditor.FirstRoll(Piece("wind (fan)"))); Assert.Equal(45f, LevelEditor.FirstRoll(Piece("mirror"))); Assert.Equal(0f, LevelEditor.FirstRoll(Piece("wall 1x4")));
            // 水接上水：跟着那一片同升同降（ARC-R178）
            var w = new LevelEditor(); var one = w.Place(Piece("water 2x2"), 10f, 5f); one.Sec = 3f; w.SyncWater(one.Id);
            Assert.Equal(3f, w.Put(w.Held(Piece("water 2x2"), 12.1f, 5f, 0f)).Sec);
        }

        [Fact]
        public void PiecesMayFloatAndLineUpOnlyWhenClose()
        {
            var e = new LevelEditor(); e.Place(Piece("floor 4x2"), 10f, 3f);   // 右边沿 x = 12，顶面 y = 4
            var far = e.Held(Piece("block 1x1"), 20f, 9.1f, 0f); Assert.Equal(20f, far.Pos.X, 3); Assert.Equal(9.1f, far.Pos.Y, 3);   // 悬空：手在哪就在哪
            var near = e.Held(Piece("block 1x1"), 12.7f, 3.4f, 0f); Assert.Equal(12.5f, near.Pos.X, 3); Assert.Equal(3.5f, near.Pos.Y, 3);   // 贴着右边、顶面对平
            Assert.Equal(12.7f, e.Held(Piece("block 1x1"), 12.7f, 3.4f, 5f).Pos.X, 3);   // 斜着的不吸
        }

        [Fact]
        public void AStandingPieceIsPickedUpAndMovedWithItsLinksAndSettings()
        {
            var e = new LevelEditor(); e.Place(Piece("floor 8x2"), 10f, 3f);
            var door = e.Place(Piece("door"), 12f, 5.75f); var plate = e.Place(Piece("plate (stays)"), 9f, 4.07f); Assert.Null(e.Connect(plate.Id, door.Id)); door.Invert = true;
            string before = e.ToBlueprint().ToText();
            var h = e.HeldAgain(door.Id, new Vec3(20f, 8f, e.PlaneZ), 0f, 0f);
            Assert.Equal(before, e.ToBlueprint().ToText()); Assert.Empty(h.Inputs);   // 还没摆：原来那件没动
            Assert.Same(door, e.Put(h)); Assert.Equal(3, e.Items.Count);
            Assert.Equal(20f, door.Pos.X, 3); Assert.True(door.Invert); Assert.Equal(new[] { plate.Id }, door.Inputs.ToArray());
            // 离原来的地方很近：不会被自己吸回去
            var block = e.Place(Piece("block 1x1"), 40f, 10f);
            Assert.Equal(40.2f, e.HeldAgain(block.Id, new Vec3(40.2f, 10f, e.PlaneZ), 0f, 0f).Pos.X, 3);
            Assert.Null(e.HeldAgain(999, new Vec3(0f, 0f, e.PlaneZ), 0f, 0f));
            Assert.Equal(50f, e.Put(e.HeldAgain(block.Id, new Vec3(41f, 10f, e.PlaneZ), 50f, 0f)).Roll);   // 拿起来转了角度
            // 两头的：整件一起挪
            var p = e.Place(Piece("platform"), 30f, 10f); e.MoveEnd(p.Id, 33f, 15f);
            e.Put(e.HeldAgain(p.Id, new Vec3(31f, 12f, e.PlaneZ), 0f, 0f)); Assert.Equal(34f, p.PosB.X, 3); Assert.Equal(17f, p.PosB.Y, 3);
        }

        [Fact]
        public void StartGoalAndGoalZoneStayTheOnlyOnes()
        {
            var e = new LevelEditor();
            foreach (string n in new[] { "START", "GOAL", "goal zone (guards inside keep the stop button covered)" })
            {
                e.Put(e.Held(Piece(n), 5f, 5f, 0f)); int count = e.Items.Count;
                var again = e.Put(e.Held(Piece(n), 9f, 6f, 0f)); Assert.Equal(count, e.Items.Count); Assert.Equal(9f, again.Pos.X, 3);
            }
            e.Put(e.Held(Piece("checkpoint"), 5f, 5f, 0f)); e.Put(e.Held(Piece("checkpoint"), 9f, 5f, 0f)); Assert.Equal(2, e.Items.Count(i => i.Kind == EditKind.Checkpoint));
        }

        [Fact]
        public void PiecesTurnByFortyFiveOrFiveDegreesAndASlopeIsAValidLevel()
        {
            Assert.Equal(45f, LevelEditor.Turned(0f, false, false)); Assert.Equal(-45f, LevelEditor.Turned(0f, false, true));
            Assert.Equal(50f, LevelEditor.Turned(45f, true, false)); Assert.Equal(-5f, LevelEditor.Turned(0f, true, true));
            Assert.Equal(-175f, LevelEditor.Turned(180f, true, false));
            var e = new LevelEditor { Name = "slope" };
            e.Put(e.Held(Piece("floor 8x2"), 10f, 3f, 0f)); e.Put(e.Held(Piece("START"), 8f, 5f, 0f)); e.Put(e.Held(Piece("GOAL"), 11f, 5f, 0f));
            var slope = e.Put(e.Held(Piece("floor 8x2"), 20f, 6f, 5f)); Assert.Equal(5f, slope.Roll);
            Assert.Equal(0f, e.Held(Piece("door"), 20f, 6f, 5f).Roll);   // 门不能转
            Assert.Empty(e.Problems());
            Assert.Equal(5f, LevelEditor.FromBlueprint(LevelBlueprint.Parse(e.ToBlueprint().ToText())).Items.Single(i => i.Pos.X == 20f).Roll, 3);
        }

        [Fact]
        public void HoldingAButtonStepsOncePausesThenGoesFasterAndFaster()
        {
            const float dt = 1f / 60f; var h = new HoldRepeat();
            Assert.Equal(1, h.Steps(true, dt));
            int quiet = 0; for (float t = 0f; t < HoldRepeat.Pause - dt; t += dt) quiet += h.Steps(false, dt);
            Assert.Equal(0, quiet);
            var perHalf = new int[14]; for (int k = 0; k < perHalf.Length; k++) for (int f = 0; f < 30; f++) perHalf[k] += h.Steps(false, dt);
            var g = new HoldRepeat(); g.Steps(true, dt); float second = 0f; while (g.Steps(false, dt) == 0) second += dt;
            Assert.InRange(second, HoldRepeat.Pause + 0.1f, HoldRepeat.Pause + 0.3f);   // 第二步在停完以后才来：点一下不会走两步
            Assert.InRange(perHalf[0], 2, 6);
            for (int k = 1; k < 8; k++) Assert.True(perHalf[k] > perHalf[k - 1], k + ": " + perHalf[k] + " after " + perHalf[k - 1]);
            Assert.InRange(perHalf[13], 29, 31);   // 到顶：每秒 60 步
            Assert.Equal(1, h.Steps(true, dt)); Assert.Equal(0, h.Steps(false, dt));   // 松开再按：从头来
        }

        [Fact]
        public void TheModelOnThePadShrinksToWhatHasBeenBuilt()
        {
            var e = new LevelEditor(); var empty = LevelFit.Of(e, 3f);
            Assert.Equal(6f / LevelFit.LeastWide, empty.Scale, 4);
            e.Place(Piece("block 1x1"), 30f, 10f); var one = LevelFit.Of(e, 3f);
            Assert.Equal(empty.Scale, one.Scale, 4); Assert.Equal(30f, one.MidX, 3); Assert.Equal(10f - 0.5f - LevelFit.Margin, one.BaseY, 3);   // 一小块：不放大
            e.Place(Piece("block 1x1"), 60f, 10f); var wide = LevelFit.Of(e, 3f);
            Assert.Equal(6f / 35f, wide.Scale, 4); Assert.Equal(45f, wide.MidX, 3);
            foreach (float x in new[] { 29.5f, 60.5f }) Assert.InRange(wide.OnPad(new Vec3(x, 10f, e.PlaneZ)).X, -3f, 3f);
            Assert.Equal(0f, wide.OnPad(new Vec3(45f, wide.BaseY, e.PlaneZ)).Y, 4); Assert.Equal(0f, wide.OnPad(new Vec3(45f, 0f, e.PlaneZ)).Z, 4);
            e.Place(Piece("block 1x1"), 45f, 60f); var tall = LevelFit.Of(e, 3f);
            Assert.True(tall.OnPad(new Vec3(45f, 60.5f, e.PlaneZ)).Y <= LevelFit.MostTall);
            // 平台的另一头也算
            var p = new LevelEditor(); var it = p.Place(Piece("platform"), 10f, 5f); p.MoveEnd(it.Id, 60f, 5f); Assert.Equal(35f, LevelFit.Of(p, 3f).MidX, 3);
        }

        [Fact]
        public void TheCameraLooksStraightUnlessThatPutsItBelowThePad()
        {
            Assert.Equal(0f, LevelFit.Tilt(LevelFit.CameraClear, 3f)); Assert.Equal(0f, LevelFit.Tilt(2f, 3f));
            foreach (float dist in new[] { 0.4f, 0.66f, 3.7f, 12f })
                foreach (float up in new[] { 0.1f, 0f, -0.07f, -0.3f })
                {
                    float t = LevelFit.Tilt(up, dist), cam = up + dist * (float)Math.Sin(t * Math.PI / 180);   // 镜头比台面高多少
                    if (t < LevelFit.MostTilt) Assert.Equal(LevelFit.CameraClear, cam, 3); else Assert.True(cam < LevelFit.CameraClear);
                    Assert.InRange(t, 0.1f, LevelFit.MostTilt);
                }
        }

        [Fact]
        public void EveryPieceHasAChineseNameAndAPage()
        {
            Assert.Equal(LevelEditor.Catalogue.Length, LevelEditor.CatalogueZh.Length);
            Assert.Equal(LevelEditor.CatalogueZh.Length, LevelEditor.CatalogueZh.Distinct().Count());
            // 几处抽查：中间错位一格就对不上
            foreach (var kv in new[] { ("START", "起点"), ("wall 1x4", "墙 1×4"), ("mirror", "镜子"), ("room 24x10", "房间"), ("magnet switch", "磁力开关"), ("teleporter", "传送装置") }) Assert.Equal(kv.Item2, LevelEditor.CatalogueZh[Piece(kv.Item1)]);
            var pages = LevelEditor.Catalogue.GroupBy(c => LevelEditor.PageOf(c.Kind)).ToDictionary(g => g.Key, g => g.Count());
            Assert.Equal(Enumerable.Range(0, LevelEditor.Pages), pages.Keys.OrderBy(k => k)); Assert.All(pages.Values, n => Assert.InRange(n, 1, 24));
        }

        // Unity 第三十二次查看：压力板薄，点它总选中下面的地板
        [Fact]
        public void TappingAThinPartInASideLevelPicksItNotTheFloorItSitsOn()
        {
            var ed = new LevelEditor(); int K(string n) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == n); Assert.True(k >= 0, n); return k; }
            var floor = ed.Place(K("floor 8x2"), 10f, 3f); var plate = ed.Place(K("plate (stays)"), 9f, 4.07f); var goal = ed.Place(K("goal zone (guards inside keep the stop button covered)"), 9f, 6f);
            EditItem Tap(float x, float y) { bool end; return ed.AtRay(new Vec3(x, y, ed.PlaneZ - 20f), new Vec3(0f, 0f, 1f), out end); }
            Assert.Same(plate, Tap(9f, plate.CentreY)); Assert.Same(plate, Tap(9f, 3.9f)); Assert.Same(plate, Tap(9f, plate.CentreY + 0.2f));   // 稍微点偏一点也算
            Assert.Same(floor, Tap(9f, 3.2f)); Assert.Same(floor, Tap(12f, 3.95f));
            Assert.Same(goal, Tap(9f, 6f));   // 范围最后才算
            ed.Place(Array.FindIndex(LevelEditor.Catalogue, c => c.Kind == EditKind.LowGravity), 13f, 3.5f); Assert.Same(floor, Tap(13f, 3.2f));   // 大块的机关罩着地板：不抢
            ed.Side = false; Assert.Same(floor, Tap(9f, 3.9f));   // 箱庭照旧：先碰到谁是谁
        }
    }
}
