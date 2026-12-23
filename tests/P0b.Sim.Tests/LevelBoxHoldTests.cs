// 在台子上拼箱庭第 2 步“摆起来”（STN-R142）：点画面放到顶上、贴着侧面、空处高度不变；水平转和歪（45 度、5 度），门、平台、陷阱一次 90 度；
// 转了视角按画面的方向挪；沙盘缩成多大；手下面离多高；斜着的方块点得准、存了再打开角度还在。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelBoxHoldTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        static LevelEditor Box() { return new LevelEditor { Name = "box", Side = false }; }
        static void Near(Vec3 want, Vec3 got) { Assert.Equal(want.X, got.X, 3); Assert.Equal(want.Y, got.Y, 3); Assert.Equal(want.Z, got.Z, 3); }
        static readonly Vec3 Down = new Vec3(0f, -1f, 0f);

        [Fact]
        public void WhatIsHeldLandsWherePlaceWouldPutIt()
        {
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++)
            {
                LevelEditor a = Box(), b = Box();
                foreach (var e in new[] { a, b }) e.Place(Piece("floor 8x2"), 10f, 3f, 10f);
                var h = a.Held(k, new Vec3(12.2f, 5.1f, 13.7f), LevelEditor.FirstRoll(k), 0f); Assert.Single(a.Items);
                a.Put(h); b.Place(k, 12.2f, 5.1f, 13.7f); Assert.Equal(b.ToBlueprint().ToText(), a.ToBlueprint().ToText());
            }
        }

        [Fact]
        public void BlocksTurnFlatAndTiltDoorsPlatformsAndTrapsTurnByQuartersAndTheRestDoNotTurn()
        {
            var e = Box();
            foreach (string n in new[] { "floor 8x2", "wall 1x4", "emitter", "mirror" })
            {
                var k = LevelEditor.Catalogue[Piece(n)].Kind; Assert.True(e.Tilts(k), n);
                Assert.Equal(45f, e.TurnedYaw(k, 0f, false, false)); Assert.Equal(-5f, e.TurnedYaw(k, 0f, true, true));
                var h = e.Held(Piece(n), new Vec3(30f, 9f, 30f), 5f, 45f); Assert.Equal((5f, 45f), (h.Roll, h.Yaw));
            }
            foreach (string n in new[] { "door", "platform", "hazard bar", "spikes (small)" })
            {
                var c = LevelEditor.Catalogue[Piece(n)]; Assert.False(e.Tilts(c.Kind), n); Assert.False(e.Faces(c.Kind), n);
                Assert.Equal(90f, e.TurnedYaw(c.Kind, 0f, false, false)); Assert.Equal(90f, e.TurnedYaw(c.Kind, 0f, true, false)); Assert.Equal(-90f, e.TurnedYaw(c.Kind, 0f, false, true));
                foreach (float yaw in new[] { 90f, -90f, 180f, 0f })
                {
                    var h = e.Held(Piece(n), new Vec3(30f, 9f, 30f), 45f, yaw); bool swapped = Math.Abs(yaw) == 90f; float deep = LevelEditor.BoxDepth(c);
                    Assert.Equal((0f, 0f), (h.Yaw, h.Roll)); Assert.Equal(swapped ? (deep, c.HalfX) : (c.HalfX, deep), (h.HalfX, h.HalfZ));
                }
            }
            foreach (string n in new[] { "shooter", "wind (fan)", "switch", "START" })
            {
                var k = LevelEditor.Catalogue[Piece(n)].Kind; Assert.False(e.Tilts(k) || e.Faces(k) || e.Quarters(k), n); Assert.Equal(0f, e.TurnedYaw(k, 0f, false, false));
                Assert.Equal((LevelEditor.FirstRoll(Piece(n)), 0f), (e.Held(Piece(n), new Vec3(30f, 9f, 30f), 45f, 45f).Roll, e.Held(Piece(n), new Vec3(30f, 9f, 30f), 45f, 45f).Yaw));
            }
            var up = e.Held(Piece("emitter"), new Vec3(30f, 9f, 30f), 90f, 0f); Assert.Equal(LevelEditor.Catalogue[Piece("emitter")].HalfY, e.HalfTall(up), 3);   // 发射器转的只是朝向，占的地方不变
            // 横版：没有水平朝向，射击装置、气流照旧能转
            var side = new LevelEditor(); var s = side.Held(Piece("floor 8x2"), new Vec3(10f, 3f, 5f), 5f, 45f); Assert.Equal((5f, 0f, side.PlaneZ), (s.Roll, s.Yaw, s.Pos.Z));
            Assert.Equal(LevelEditor.Catalogue[Piece("door")].HalfX, side.Held(Piece("door"), new Vec3(10f, 3f, 5f), 0f, 90f).HalfX); Assert.True(side.Tilts(EditKind.Shooter) && side.Tilts(EditKind.Wind));
        }

        [Fact]
        public void APieceTakenUpKeepsItsAnglesAndTheyAreStillThereAfterSavingAndOpening()
        {
            var e = Box(); var block = e.Put(e.Held(Piece("floor 4x2"), new Vec3(10f, 3f, 10f), 5f, -40f)); var door = e.Put(e.Held(Piece("door"), new Vec3(20f, 5f, 20f), 0f, 90f));
            Assert.Equal(-40f, e.YawOf(block)); Assert.Equal(0f, e.YawOf(door)); float wide = door.HalfX;
            // 拿起来不转就摆：和原来一样
            e.Put(e.HeldAgain(block.Id, new Vec3(12f, 4f, 13f), block.Roll, e.YawOf(block))); e.Put(e.HeldAgain(door.Id, new Vec3(22f, 5f, 24f), 0f, e.YawOf(door)));
            Near(new Vec3(12f, 4f, 13f), block.Pos); Assert.Equal((-40f, 5f), (block.Yaw, block.Roll)); Assert.Equal(24f, door.Pos.Z, 3); Assert.Equal(wide, door.HalfX); Assert.Equal(2, e.Items.Count);
            // 再转：方块接着原来的角度，门转回去
            e.Put(e.HeldAgain(block.Id, block.Pos, 10f, e.TurnedYaw(block.Kind, -40f, true, false))); Assert.Equal((-35f, 10f), (block.Yaw, block.Roll));
            e.Put(e.HeldAgain(door.Id, new Vec3(22f, 5f, 24f), 0f, 90f)); Assert.Equal(wide, door.HalfZ); Assert.NotEqual(wide, door.HalfX);
            string text = e.ToBlueprint().ToText(); var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)); Assert.Equal(text, again.ToBlueprint().ToText());
            var b = again.Items.Single(i => i.Kind == EditKind.Block && i.Yaw != 0f); Assert.Equal((-35f, 10f), (b.Yaw, b.Roll));
            Assert.Null(e.HeldAgain(999, block.Pos, 0f, 0f));
            // 改过大小的终点区再从零件库举一个摆上：挪过来，大小还是改过的
            var zone = e.Place(Piece("goal zone (guards inside keep the stop button covered)"), 30f, 6f, 30f); e.ResizeRoom(zone.Id, 0, 2); float big = zone.HalfX;
            Assert.Same(zone, e.Put(e.Held(Piece("goal zone (guards inside keep the stop button covered)"), new Vec3(40f, 6f, 40f), 0f, 0f))); Assert.Equal(big, zone.HalfX); Assert.Equal(40f, zone.Pos.Z, 3);
        }

        [Fact]
        public void TappingATopPutsThePieceOnIt()
        {
            var e = Box(); e.Place(Piece("floor 8x2"), 10f, 3f, 10f); float rest = float.NaN; Vec3 at;   // 顶面高 4 米，左右、前后 6 到 14
            // 斜着看下去（50 度），指着顶面上 (11, 4, 9)
            Vec3 dir = new Vec3(0f, -(float)Math.Sin(50 * Math.PI / 180), (float)Math.Cos(50 * Math.PI / 180)), from = new Vec3(11f, 4f, 9f) - dir * 20f;
            foreach (string n in new[] { "block 2x2", "door", "switch", "START" })
            {
                rest = float.NaN; var h = e.Held(Piece(n), new Vec3(40f, 20f, 40f), 0f, 0f);
                Assert.True(e.Tapped(from, dir, h, 20f, out at, ref rest)); Assert.Equal(4f, rest, 3); Near(new Vec3(11f, 4f + h.HalfY, 9f), at);
                var put = e.Held(Piece(n), at, 0f, 0f); Assert.Equal(4f, put.CentreY - put.HalfY, 3);   // 底正好在顶面上
            }
            // 歪着的：最低的那一点贴着顶面
            var slope = e.Held(Piece("floor 4x2"), new Vec3(40f, 20f, 40f), 45f, 30f); e.Tapped(from, dir, slope, 20f, out at, ref rest);
            Assert.Equal(4f + 3f * (float)Math.Sqrt(0.5), at.Y, 3); Assert.Equal(at.Y - 4f, e.HalfTall(slope), 3);
            // 空着手：就是点到的那一点；二层挡着一层：点到的是二层
            Assert.True(e.Tapped(from, dir, null, 20f, out at, ref rest)); Near(new Vec3(11f, 4f, 9f), at); Assert.Equal(0f, e.HalfTall(null));
            var up = e.Place(Piece("floor 8x2"), 10f, 11f, 10f); Assert.True(e.Tapped(new Vec3(11f, 40f, 9f), Down, null, 0f, out at, ref rest)); Assert.Equal(12f, at.Y, 3); Assert.Equal(12f, rest, 3);
            // 拿起来的就是二层那一块：不算它自己，落到一层上
            Assert.True(e.Tapped(new Vec3(11f, 40f, 9f), Down, e.HeldAgain(up.Id, up.Pos, 0f, 0f), 11f, out at, ref rest)); Assert.Equal(5f, at.Y, 3); Assert.Equal(4f, rest, 3);
            // 房间、感应范围不是能放东西的：穿过去
            e.Remove(up.Id); e.Place(Piece("room 24x10"), 10f, 9f, 10f); e.Place(Piece("sensor"), 11f, 6f, 9f); e.Tapped(new Vec3(11f, 40f, 9f), Down, null, 0f, out at, ref rest); Assert.Equal(4f, at.Y, 3);
            // 斜坡的面也算顶
            var ramp = e.Place(Piece("floor 8x2"), 40f, 10f, 40f); ramp.Roll = 30f; rest = float.NaN; Assert.True(e.Tapped(new Vec3(40f, 40f, 40f), Down, null, 0f, out at, ref rest)); Assert.Equal(10f + 1f / (float)Math.Cos(Math.PI / 6), at.Y, 3); Assert.Equal(at.Y, rest, 3);
        }

        [Fact]
        public void TappingASideKeepsTheHeightAndEmptySpaceMovesAtTheHeightOfTheHand()
        {
            var e = Box(); e.Place(Piece("floor 8x2"), 10f, 3f, 10f); float rest = 7f; Vec3 at; var h = e.Held(Piece("block 2x2"), new Vec3(40f, 3f, 40f), 0f, 0f);
            Assert.True(e.Tapped(new Vec3(0f, 2.5f, 9f), new Vec3(1f, 0f, 0f), h, 3f, out at, ref rest)); Near(new Vec3(5f, 3f, 9f), at);   // 左边那一面在 x = 6：中心退一米
            Assert.True(e.Tapped(new Vec3(9f, 2.5f, 30f), new Vec3(0f, 0f, -1f), h, 3f, out at, ref rest)); Near(new Vec3(9f, 3f, 15f), at);   // 后面那一面在 z = 14
            var turned = e.Held(Piece("block 2x2"), new Vec3(40f, 3f, 40f), 0f, 45f); e.Tapped(new Vec3(0f, 2.5f, 9f), new Vec3(1f, 0f, 0f), turned, 3f, out at, ref rest); Assert.Equal(6f - (float)Math.Sqrt(2), at.X, 3);   // 斜着的：角贴着
            // 地板上立着一块：点它的侧面，是它的侧面，不是它底下的地板
            foreach (bool floorFirst in new[] { true, false })
            {
                var on = Box(); if (floorFirst) on.Place(Piece("floor 8x2"), 10f, 3f, 10f); on.Place(Piece("block 2x2"), 10f, 5f, 10f); if (!floorFirst) on.Place(Piece("floor 8x2"), 10f, 3f, 10f);
                on.Tapped(new Vec3(0f, 6.3f, 10f), new Vec3(1f, -0.2f, 0f), h, 5f, out at, ref rest); Near(new Vec3(8f, 5f, 10f), at);
            }
            Vec3 dir = new Vec3(0f, -0.6f, 0.8f);
            Assert.True(e.Tapped(new Vec3(40f, 15f, 20f), dir, h, 9f, out at, ref rest)); Near(new Vec3(40f, 9f, 28f), at);
            Assert.Equal(7f, rest);   // 没点到顶：不变
            Assert.False(e.Tapped(new Vec3(40f, 15f, 20f), new Vec3(0f, 0.6f, 0.8f), h, 9f, out at, ref rest)); Assert.False(e.Tapped(new Vec3(40f, 15f, 20f), new Vec3(0f, 0f, 1f), h, 9f, out at, ref rest));   // 天上
        }

        [Fact]
        public void ATurnedBlockIsTappedWhereItIsDrawn()
        {
            foreach (bool side in new[] { false, true })
            {
                var e = new LevelEditor { Side = side }; var b = e.Place(Piece("floor 8x2"), 20f, 10f, 20f); b.Roll = 45f; bool end;
                float z = b.Pos.Z; Vec3 along = new Vec3(0f, 0f, 1f);
                Assert.Same(b, e.AtRay(new Vec3(22.5f, 12.5f, z - 20f), along, out end));    // 抬起来的那一头：原来点不到
                Assert.Null(e.AtRay(new Vec3(23.5f, 10f, z - 20f), along, out end));         // 没转过的盒子里、其实是空的
            }
            var box = Box(); var w = box.Place(Piece("floor 8x2"), 20f, 10f, 20f); w.HalfZ = 0.5f; w.Yaw = 45f; bool far;
            Assert.Same(w, box.AtRay(new Vec3(22.5f, 40f, 17.5f), Down, out far)); Assert.Null(box.AtRay(new Vec3(23.5f, 40f, 20f), Down, out far)); Assert.Null(box.AtRay(new Vec3(22.5f, 40f, 22.5f), Down, out far));
        }

        [Fact]
        public void TheHandMovesTheWayThePictureFacesFromEveryView()
        {
            for (int v = 0; v < LevelEditor.Views; v++)
            {
                double a = v * Math.PI / 4;
                foreach (var (r, f) in new[] { (0.25f, 0f), (-0.25f, 0f), (0f, 0.25f), (0f, -0.25f) })
                {
                    var by = LevelEditor.ByView(v, r, f); double x = r * Math.Cos(a) + f * Math.Sin(a), z = f * Math.Cos(a) - r * Math.Sin(a);   // 画面的右边、里头在关卡里朝哪
                    double len = Math.Sqrt(by.X * by.X + by.Z * by.Z); Assert.Equal(0f, by.Y);
                    Assert.Equal(x / 0.25, by.X / len, 4); Assert.Equal(z / 0.25, by.Z / len, 4);
                    foreach (float c in new[] { by.X, by.Z }) Assert.True(c == 0f || Math.Abs(c) == 0.25f, v + ": " + c);   // 落在 0.25 米的格子上
                }
            }
        }

        [Fact]
        public void TheSandTableShrinksToWhatHasBeenBuiltInAllThreeDirections()
        {
            var e = Box(); var empty = LevelFit.Of(e, 3f); Assert.Equal((24f, 24f), (empty.Wide, empty.Deep)); Assert.Equal(6f / 24f, empty.Scale, 4);
            e.Place(Piece("block 1x1"), 30f, 10f, 20f); var one = LevelFit.Of(e, 3f); Assert.Equal(empty.Scale, one.Scale, 4); Assert.Equal((30f, 20f), (one.MidX, one.MidZ)); Near(new Vec3(0f, 0f, 0f), one.OnPad(new Vec3(30f, 7.5f, 20f)));
            e.Place(Piece("block 1x1"), 30f, 10f, 50f); var deep = LevelFit.Of(e, 3f); Assert.Equal(6f / 37f, deep.Scale, 4); Assert.Equal(35f, deep.MidZ, 3);   // 1×1 的方块前后 3 米
            foreach (float z in new[] { 18.5f, 51.5f }) Assert.InRange(deep.OnPad(new Vec3(30f, 10f, z)).Z, -3f, 3f);
            e.Place(Piece("block 1x1"), 30f, 60f, 35f); Assert.InRange(LevelFit.Of(e, 3f).OnPad(new Vec3(30f, 60.5f, 35f)).Y, 3f, LevelFit.MostTall);
            // 另一头、斜着伸出去的角也装得下
            var p = Box(); var it = p.Place(Piece("platform"), 10f, 5f, 10f); p.MoveEnd(it.Id, 10f, 5f, 60f); Assert.Equal(35f, LevelFit.Of(p, 3f).MidZ, 3);
            var t = Box(); t.Place(Piece("floor 8x2"), 30f, 10f, 30f).Yaw = 45f; t.Place(Piece("floor 8x2"), 60f, 10f, 30f).Yaw = 45f; Assert.Equal(30f + 8f * (float)Math.Sqrt(2) + 4f, LevelFit.Of(t, 3f).Wide, 2);
            Assert.Equal(0f, LevelFit.Of(new LevelEditor(), 3f).Deep);
        }

        [Fact]
        public void TheLineUnderTheHandEndsOnTheFirstTopBelow()
        {
            var e = Box(); e.Place(Piece("floor 8x2"), 10f, 3f, 10f); var up = e.Place(Piece("block 2x2"), 10f, 9f, 10f);
            Assert.Equal(4f, e.Under(new Vec3(8f, 15f, 8f), null, 1f), 3); Assert.Equal(10f, e.Under(new Vec3(10f, 15f, 10f), null, 1f), 3);
            Assert.Equal(4f, e.Under(new Vec3(10f, 12f, 10f), e.HeldAgain(up.Id, new Vec3(10f, 12f, 10f), 0f, 0f), 1f), 3);   // 拿着的那一件原来的地方不算
            Assert.Equal(1f, e.Under(new Vec3(40f, 15f, 40f), null, 1f)); Assert.Equal(0.5f, e.Under(new Vec3(40f, 0.5f, 40f), null, 1f));   // 下面什么都没有：到台面
        }

        // Unity 第三十七次查看：从零件库挑一件，手停在地板的高度，整个埋在地板里
        [Fact]
        public void APieceTakenIntoAHandThatIsInsideABlockComesUpOntoIt()
        {
            var e = Box(); var floor = e.Place(Piece("floor 8x2"), 10f, 3f, 10f); var h = e.Held(Piece("block 1x1"), new Vec3(40f, 20f, 40f), 0f, 0f);
            Assert.Equal(4f, e.Buried(new Vec3(10f, 3f, 10f), h), 3); Assert.Equal(4f, e.Buried(new Vec3(10f, 4.2f, 10f), h), 3);   // 整个埋着、埋了一截
            Assert.Equal(4f, e.Buried(new Vec3(10f, 1.8f, 10f), h), 3);                                                             // 只有上半截伸进去
            foreach (float y in new[] { 4.5f, 9f }) Assert.True(float.IsNaN(e.Buried(new Vec3(10f, y, 10f), h)));                  // 正好在顶上、悬空
            Assert.True(float.IsNaN(e.Buried(new Vec3(40f, 3f, 40f), h)));                                                          // 下面什么都没有
            e.Place(Piece("block 2x2"), 10f, 5f, 10f); Assert.Equal(6f, e.Buried(new Vec3(10f, 3f, 10f), h), 3);                   // 上面还压着一块：到最上面
            Assert.True(float.IsNaN(Box().Buried(new Vec3(1f, 1f, 1f), h)));
            Assert.True(float.IsNaN(e.Buried(new Vec3(6.6f, 3f, 6.6f), e.HeldAgain(floor.Id, floor.Pos, 0f, 0f))));                 // 拿着的就是它：不算
        }

        [Fact]
        public void OneMoreGoesOnInTheDirectionThePieceFacesAndEndsLineUpInDepthToo()
        {
            var e = Box(); var a = e.Put(e.Held(Piece("floor 4x2"), new Vec3(10f, 3f, 10f), 0f, 0f)); Near(new Vec3(14f, 3f, 10f), LevelEditor.NextTo(a));
            var b = e.Put(e.Held(Piece("floor 4x2"), new Vec3(30f, 3f, 30f), 0f, 90f)); Near(new Vec3(30f, 3f, 26f), LevelEditor.NextTo(b));
            var next = e.Held(Piece("floor 4x2"), LevelEditor.NextTo(b), 0f, 90f); Near(new Vec3(30f, 3f, 26f), next.Pos);   // 正好接上
            var s = new LevelEditor(); Near(new Vec3(14f, 3f, s.PlaneZ), LevelEditor.NextTo(s.Put(s.Held(Piece("floor 4x2"), 10f, 3f, 5f))));   // 横版不变
            var p = e.Place(Piece("platform"), 40f, 10f, 40f); var far = e.HeldEnd(p.Id, new Vec3(40.2f, 10.1f, 50f), false); Near(new Vec3(40f, 10f, 50f), far.PosB); Near(p.Pos, far.Pos);
            Near(new Vec3(46f, 15f, 40f), e.HeldEnd(p.Id, new Vec3(46f, 15f, 40.3f), false).PosB); Near(new Vec3(46f, 15f, 41f), e.HeldEnd(p.Id, new Vec3(46f, 15f, 41f), false).PosB);
        }
    }
}
