// 在台子上往星球、壳房间里摆，第 2 步手和点画面（STN-R151）：点球面、点弯着的东西的顶和侧面、点空处；手沿球面走、绕一圈回到原处，朝向跟着平移；
// 手下面多高、埋住了举到哪；再来一件沿弧往右排；拿起来不动就和原来一样。星球和壳、顶上和侧面和底下都量。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelCurvedHandTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly Vec3 Mid = new Vec3(60f, 60f, 60f), Top = new Vec3(0f, 1f, 0f);
        const float R = 15f;
        static LevelEditor Ball(bool shell)
        {
            var e = new LevelEditor { Name = "ball", Side = false, Size = 160f }; var room = e.Put(e.Held(Piece(shell ? "shell room (radius 10)" : "planet room (radius 10)"), Mid, 0f, 0f)); e.ResizeBall(room.Id, 5); return e;
        }
        static Vec3 Unit(Vec3 d) { return d * (1f / d.Len); }
        static Vec3 X(Vec3 a, Vec3 b) { return new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X); }
        /// <summary>从球心朝 d 看过去、离球面 up 米的那一点。</summary>
        static Vec3 At(bool shell, Vec3 d, float up) { return Mid + Unit(d) * (shell ? R - up : R + up); }
        static readonly Vec3[] Ways = { new Vec3(0f, 1f, 0f), new Vec3(0f, -1f, 0f), new Vec3(0f, 0f, 1f), new Vec3(1f, 0f, 0f), new Vec3(-1f, 0f, 0f), new Vec3(-0.6f, 0f, 0.8f), new Vec3(0.3f, -0.8f, 0.5f) };
        static void Everywhere(Action<bool, Vec3> look) { foreach (bool shell in new[] { false, true }) foreach (var d in Ways) look(shell, d); }
        static void Near(Vec3 want, Vec3 got, float by = 0.01f) { Assert.True((want - got).Len < by, want.X + "," + want.Y + "," + want.Z + " / " + got.X + "," + got.Y + "," + got.Z); }
        static LevelHand Hand(LevelEditor e, bool shell, Vec3 d, float up) { return e.Settled(LevelHand.On(At(shell, d, up)), false); }
        static Vec3 Right(LevelEditor e, LevelHand h) { return X(e.UpAt(h.At, false), h.Ahead); }
        /// <summary>镜头那样看着 p：在它的“上”那一边、往后退，俯 50 度，离 far 米。</summary>
        static void Look(LevelEditor e, LevelHand h, Vec3 p, float far, out Vec3 from, out Vec3 dir) { var up = e.UpAt(p, false); var ahead = e.Carried(h, p, false).Ahead; dir = ahead * 0.6428f - up * 0.766f; from = p - dir * far; }
        static Terrain.BoxObj Bent(LevelEditor e, int k) { var bp = e.ToBlueprint(); var t = RoomTable.ForLevel(bp.Rooms, bp.Size); return CurvedPart.Bend(t, t.RoomOfPoint(bp.Solids[k].Pos), bp.Solids[k]); }
        static Vec3 On(Terrain.BoxObj b, float x, float h, float z) { var w = b.P.ToWorld(x, h, z); return Mid + new Vec3(w.X, w.Y, w.Z); }

        [Fact]
        public void TappingTheBallPutsThePieceOnTheGroundThere()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var h = Hand(e, shell, d, 6f); Vec3 at, from, dir, p = At(shell, d, 0f); float rest = float.NaN; Look(e, h, p, 40f, out from, out dir);
                foreach (string n in new[] { "block 2x2", "door", "switch", "START" })
                {
                    var held = e.Held(Piece(n), h, 0f, 0f); rest = float.NaN;
                    Assert.True(e.Tapped(from, dir, held, h.At, out at, ref rest)); Assert.Equal(0f, rest); Near(At(shell, d, held.HalfY), at);
                    var put = e.Held(Piece(n), e.Carried(h, at, false), 0f, 0f); Assert.Equal(held.HalfY, e.HighAt(e.Middle(put), false), 2);
                }
                Assert.True(e.Tapped(from, dir, null, h.At, out at, ref rest)); Near(p, at);
                // 镜头斜着看过去的别处也点得准
                for (int k = 0; k < 8; k++)
                {
                    var q = e.Moved(h, 0, 5f * (float)Math.Cos(k), -6f, 5f * (float)Math.Sin(k), false); var line = q.At - from;
                    Assert.True(e.Tapped(from, line, null, h.At, out at, ref rest)); Near(q.At, at, 0.02f);
                }
                bool end; Assert.Same(e.Items[0], e.AtRay(from, dir, out end));   // 空着手：点到的是这个球
            });
        }

        [Fact]
        public void TappingABentBlockPutsThePieceOnItsTopOrAgainstItsSide()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var h = Hand(e, shell, d, 1f); var floor = e.Put(e.Held(Piece("floor 8x2"), h, 0f, 45f)); var b = Bent(e, 0); Vec3 at, from, dir; float rest = float.NaN; bool end;
                h = Hand(e, shell, d, 8f); var held = e.Held(Piece("block 2x2"), h, 0f, 45f);
                // 顶上靠边的地方：弯下去了也点得准，高度是顶那么高
                foreach (float x in new[] { 0f, 3.7f, -3.7f })
                {
                    var p = On(b, x, 2f, 1f); Look(e, h, p, 30f, out from, out dir); rest = float.NaN;
                    Assert.Same(floor, e.AtRay(from, dir, out end)); Assert.True(e.Tapped(from, dir, held, h.At, out at, ref rest)); Assert.Equal(2f, rest, 2); Near(On(b, x, 3f, 1f), at, 0.03f);
                }
                Look(e, h, On(b, 4.3f, 2f, 0f), 30f, out from, out dir); from = On(b, 4.3f, 9f, 0f); dir = On(b, 4.3f, 0f, 0f) - from; Assert.Same(e.Items[0], e.AtRay(from, dir, out end));   // 边外面：是球
                // 侧面：高度不变，水平贴着
                foreach (float s in new[] { 1f, -1f })
                {
                    var p = On(b, 4f * s, 1f, 0.5f); from = On(b, 6.5f * s, 1.6f, 0.5f); rest = 2f; Assert.True(e.Tapped(from, p - from, held, h.At, out at, ref rest)); Near(On(b, 5f * s, 8f, 0.5f), at, 0.03f); Assert.Equal(2f, rest);
                    p = On(b, 0.5f, 1f, 4f * s); from = On(b, 0.5f, 1.6f, 6.5f * s); Assert.True(e.Tapped(from, p - from, held, h.At, out at, ref rest)); Near(On(b, 0.5f, 8f, 5f * s), at, 0.03f);
                }
                // 从底下点到悬着的一块的底：不是顶，高度不变
                var hung = e.Put(e.Held(Piece("block 2x2"), Hand(e, shell, d, 10.5f), 0f, 45f)); rest = 2f; from = On(b, 0f, 8f, 0f); Assert.True(e.Tapped(from, On(b, 0f, 10f, 0f) - from, held, h.At, out at, ref rest)); Assert.Equal(2f, rest); Assert.Equal(8f, e.HighAt(at, false), 2); e.Remove(hung.Id);
                // 手从平地过来：和那一件的底一样平，原来平地上的高度不算数
                rest = 7f; from = On(b, 6.5f, 1.6f, 0f); e.Tapped(from, On(b, 4f, 1f, 0f) - from, e.Held(Piece("block 2x2"), new Vec3(5f, 7f, 5f), 0f, 0f), new Vec3(5f, 7f, 5f), out at, ref rest); Assert.True(float.IsNaN(rest)); Assert.Equal(1f, e.HighAt(at, false), 2);
                // 拿着的就是它：穿过去，落在球面上
                Look(e, h, On(b, 0f, 0f, 0f), 30f, out from, out dir); Assert.True(e.Tapped(from, dir, e.HeldAgain(floor.Id, h, 0f, 0f), h.At, out at, ref rest)); Assert.Equal(1f, e.HighAt(at, false), 2);
            });
        }

        [Fact]
        public void WhatIsBehindTheBallOrOnTheNearHalfOfAShellIsNotTapped()
        {
            foreach (bool shell in new[] { false, true })
            {
                var e = Ball(shell); bool end; Vec3 at; float rest = float.NaN; var far = e.Put(e.Held(Piece("block 2x2"), At(shell, new Vec3(0f, -1f, 0f), 1f), 0f, 0f)); var near = e.Put(e.Held(Piece("block 2x2"), At(shell, Top, 1f), 0f, 0f));
                Vec3 from = Mid + new Vec3(0.3f, 50f, 0.2f), dir = new Vec3(0f, -1f, 0f);
                Assert.Same(shell ? far : near, e.AtRay(from, dir, out end)); e.Tapped(from, dir, null, At(shell, Top, 1f), out at, ref rest); Near(At(shell, shell ? new Vec3(0f, -1f, 0f) : Top, 2f), at, 0.5f); Assert.Equal(2f, rest, 2);
                e.Remove(shell ? far.Id : near.Id); Assert.Same(e.Items[0], e.AtRay(from, dir, out end));   // 挡住的、背后的点不到
                Assert.True(e.Unseen(shell ? near : far, e.CurvedTable(), from)); Assert.False(e.Unseen(shell ? far : near, e.CurvedTable(), from)); Assert.False(e.Unseen(e.Items[0], e.CurvedTable(), from));   // 标签：看不到的不写
                Assert.Equal(shell, e.Covers(near, e.CurvedTable(), from, false)); Assert.False(e.Covers(far, e.CurvedTable(), from, false)); Assert.False(e.Covers(near, e.CurvedTable(), Mid, false));   // 镜头进了壳里：都看得到
            }
        }

        [Fact]
        public void TappingPastThePlanetGoesRoundAtTheHeightOfTheHandOrLeavesIt()
        {
            var e = Ball(false); Vec3 at; float rest = 5f; var hand = At(false, Top, 6f); Vec3 down = new Vec3(0f, -1f, 0f);
            Assert.True(e.Tapped(new Vec3(60f + 18f, 120f, 60f), down, null, hand, out at, ref rest)); Assert.Equal(6f, e.HighAt(at, false), 2); Assert.Equal(78f, at.X, 2); Assert.True(at.Y > 60f); Assert.Equal(5f, rest);
            Assert.False(e.Tapped(new Vec3(60f + 22f, 120f, 60f), down, null, hand, out at, ref rest));                 // 还在它的范围里、又没有球面：不动
            Assert.True(e.Tapped(new Vec3(110f, 120f, 60f), down, null, hand, out at, ref rest)); Near(new Vec3(110f, 45f, 60f), at); Assert.True(float.IsNaN(rest));   // 范围外面：平地，和球的最低处一样高
            Assert.False(e.Tapped(new Vec3(170f, 120f, 60f), down, null, hand, out at, ref rest));                      // 场地外面
            // 平地上有东西：照平地的算；手从球上过来，和它的底一样平
            e.Put(e.Held(Piece("floor 8x2"), new Vec3(130f, 5f, 130f), 0f, 0f)); rest = float.NaN; var held = e.Held(Piece("block 2x2"), hand, 0f, 0f);
            Assert.True(e.Tapped(new Vec3(130f, 100f, 130f), down, held, hand, out at, ref rest)); Near(new Vec3(130f, 7f, 130f), at); Assert.Equal(6f, rest, 3);
            Assert.True(e.Tapped(new Vec3(120f, 5.5f, 130f), new Vec3(1f, 0f, 0f), held, hand, out at, ref rest)); Near(new Vec3(125f, 5f, 130f), at); Assert.True(float.IsNaN(rest));
            e.Put(e.Held(Piece("block 2x2"), At(false, Top, 1f), 0f, 0f));
            // 举着的是房间：不落在球面上、也不落在球上的方块上，在关卡的高度上过去
            var room = e.Held(Piece("planet room (radius 10)"), new Vec3(20f, 30f, 20f), 0f, 0f); Assert.True(e.Tapped(new Vec3(60f, 120f, 60f), down, room, new Vec3(20f, 30f, 20f), out at, ref rest)); Near(new Vec3(60f, 30f, 60f), at);
        }

        [Fact]
        public void TheHandWalksRoundTheBallAndComesBackFacingTheSameWay()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var h0 = Hand(e, shell, d, 2f); Near(Right(e, h0), h0.Facing); float round = 2f * (float)Math.PI * R; const int Steps = 400;
                for (int view = 0; view < LevelEditor.Views; view += 3)
                    foreach (var (r, f) in new[] { (0f, 1f), (1f, 0f) })
                    {
                        var h = h0; float spin = 0f; Vec3 way = default(Vec3);
                        for (int k = 0; k < Steps; k++)
                        {
                            var was = h; h = e.Moved(h, view, r * round / Steps, 0f, f * round / Steps, false);
                            Assert.True((h.At - was.At).Len < 0.4f); Assert.True((h.Ahead - was.Ahead).Len < 0.03f && (h.Facing - was.Facing).Len < 0.03f);   // 哪儿都不乱转
                            Assert.Equal(0f, Vec3.Dot(h.Ahead, e.UpAt(h.At, false)), 3); Assert.Equal(2f, e.HighAt(h.At, false), 2); if (k == Steps / 2 - 1) Near(At(shell, d * -1f, 2f), h.At, 0.1f);
                            var step = Unit(h.At - was.At); if (k > 0) spin = Math.Max(spin, (step - way).Len); way = step;
                        }
                        Near(h0.At, h.At, 0.1f); Near(h0.Ahead, h.Ahead); Near(h0.Facing, h.Facing); Assert.True(spin < 0.03f);
                    }
                // 往画面哪边走：右、里头照第几个视角
                for (int view = 0; view < LevelEditor.Views; view++)
                {
                    double a = view * Math.PI / 4; Vec3 right = Right(e, h0), go = Unit(e.Moved(h0, view, 0f, 0f, 0.01f, false).At - h0.At), side = Unit(e.Moved(h0, view, 0.01f, 0f, 0f, false).At - h0.At);
                    Near(h0.Ahead * (float)Math.Cos(a) + right * (float)Math.Sin(a), go, 0.02f); Near(right * (float)Math.Cos(a) - h0.Ahead * (float)Math.Sin(a), side, 0.02f);
                }
                Near(At(shell, d, 5f), e.Moved(h0, 0, 0f, 3f, 0f, false).At); Near(At(shell, d, 0f), e.Moved(h0, 0, 0f, -9f, 0f, false).At);   // 不进地里
                var high = e.Moved(h0, 0, 0f, 99f, 0f, false); Assert.True(e.OnBall(high.At, false)); Assert.True(Vec3.Dot(high.At - Mid, d) > 0f);          // 不出这个球、壳里不越过球心
            });
        }

        [Fact]
        public void OnTheFlatTheHandGoesWhereItAlwaysDidAndEntersABallByItself()
        {
            var e = Ball(false); var h = LevelHand.On(new Vec3(5f, 4f, 5f));
            for (int v = 0; v < LevelEditor.Views; v++) { var by = LevelEditor.ByView(v, 0.25f, 0.5f); Near(new Vec3(5f + by.X, 5f, 5f + by.Z), e.Moved(h, v, 0.25f, 1f, 0.5f, false).At, 1e-4f); }
            var edge = e.Moved(h, 0, -50f, -50f, 500f, false); Near(new Vec3(0f, 0f, 160f), edge.At); Near(new Vec3(0f, 0f, 1f), edge.Ahead);
            var side = new LevelEditor(); Near(new Vec3(6f, 7f, 5f), side.Moved(h, 0, 1f, 3f, 9f, false).At);   // 横版：没有前后
            // 走进星球的范围：接着沿球面走；拿着房间：一直是平的
            var into = LevelHand.On(new Vec3(60f, 100f, 60f)); for (int k = 0; k < 40; k++) into = e.Moved(into, 0, 0f, -0.5f, 0f, false); Assert.True(e.OnBall(into.At, false)); Near(At(false, Top, 5f), into.At); Near(new Vec3(0f, 0f, 1f), into.Ahead);
            Near(new Vec3(60f, 61f, 60f), e.Moved(LevelHand.On(Mid), 0, 0f, 1f, 0f, true).At); Assert.False(e.OnBall(Mid, true));
            // 刚摆上一个球（手在球心）：到星球的顶上、壳的底上；在地里的抬上来
            foreach (bool shell in new[] { false, true }) { var b = Ball(shell); Near(At(shell, shell ? Top * -1f : Top, 0f), b.Settled(LevelHand.On(Mid), false).At); Near(Mid, b.Settled(LevelHand.On(Mid), true).At); }
            Near(At(false, Ways[3], 0f), e.Settled(LevelHand.On(At(false, Ways[3], -4f)), false).At);
            // 退出这个球：没有平地上的东西，就到球旁边靠镜头的那一边；出了场地换一边；四面都没有地方不动；朝向回到关卡的
            foreach (bool shell in new[] { false, true })
            {
                var b = Ball(shell); var h1 = Hand(b, shell, Ways[1], 3f); float rest;
                for (int v = 0; v < LevelEditor.Views; v++)
                {
                    var off = b.OffBall(h1, v, out rest); Assert.False(b.OnBall(off.At, false)); Assert.True(float.IsNaN(rest)); Assert.Equal(45f, off.At.Y, 3); Near(new Vec3(0f, 0f, 1f), off.Ahead);
                    double a = v * Math.PI / 4; Vec3 d = off.At - new Vec3(60f, 45f, 60f); Assert.InRange(d.Len, R, 30f); Near(new Vec3(-(float)Math.Sin(a), 0f, -(float)Math.Cos(a)), d * (1f / d.Len));
                }
                b.Size = 74f; var ball = b.Items[0]; b.Put(b.HeldAgain(ball.Id, new Vec3(16f, 20f, 16f), 0f, 0f)); var h2 = b.Settled(LevelHand.On(ball.Pos), false); var right = b.OffBall(h2, 0, out rest).At; Assert.True(right.X > 30f && Math.Abs(right.Z - 16f) < 0.01f);   // 靠镜头那边出了场地：到右边
                b.Size = 1f; Near(h2.At, b.OffBall(h2, 0, out rest).At);
                // 平地上有东西：到离球最近的那一件顶上；球上的、不能放东西的不算
                b.Size = 160f; b.Put(b.Held(Piece("block 2x2"), h2, 0f, 0f)); b.Put(b.Held(Piece("floor 8x2"), new Vec3(150f, 5f, 150f), 0f, 0f)); b.Put(b.Held(Piece("floor 4x2"), new Vec3(70f, 9f, 60f), 0f, 0f)); b.Put(b.Held(Piece("switch"), new Vec3(55f, 9f, 50f), 0f, 0f)); b.Put(b.Held(Piece("floor 4x2"), new Vec3(100f, 9f, 60f), 0f, 0f));
                Near(new Vec3(70f, 10f, 60f), b.OffBall(h2, 0, out rest).At); Assert.Equal(10f, rest, 3); var flat = LevelHand.On(new Vec3(150f, 50f, 10f)); Near(flat.At, b.OffBall(flat, 0, out rest).At);
            }
        }

        [Fact]
        public void WhatTheHandHoldsKeepsItsFacingAcrossTheEndsOfTheBall()
        {
            foreach (bool shell in new[] { false, true })
                foreach (string n in new[] { "floor 4x2", "door", "mirror" })
                {
                    var e = Ball(shell); var t = e.CurvedTable(); var h = Hand(e, shell, new Vec3(0.8f, shell ? -0.6f : 0.6f, 0.05f), 3f); Vec3 was = default(Vec3);
                    for (int k = 0; k < 200; k++)   // 从星球 +X 那一头旁边走过去：按关卡的 X 重取的话会转半圈
                    {
                        var it = e.Held(Piece(n), h, 0f, 45f); var x = e.Body(it).AxisX; if (k > 0) Assert.True((x - was).Len < 0.05f, n + " " + k);
                        float turn = LevelEditor.Catalogue[Piece(n)].Kind == EditKind.Door ? 0f : 0.7071f; Assert.Equal(turn == 0f ? 1f : turn, Vec3.Dot(x, h.Facing), 2); was = x;
                        h = e.Moved(h, 0, 0.1f, 0f, 0f, false);
                    }
                }
            // 转过 45 度的仍然按“没有微调过”的去对齐；5 度的不硬转
            var f = Ball(false); var hand = Hand(f, false, new Vec3(0.95f, 0.1f, 0.3f), 1f); var a = f.Put(f.Held(Piece("floor 4x2"), hand, 0f, 0f)); hand = f.NextTo(a, hand, 0f);
            var off = f.Moved(hand, 0, 0f, 0f, 0f, false); var up = f.UpAt(off.At, false); var side = X(up, off.Facing); double ten = 10 * Math.PI / 180; off.Facing = off.Facing * (float)Math.Cos(ten) + side * (float)Math.Sin(ten);
            Near(f.Body(f.Held(Piece("floor 4x2"), hand, 0f, 0f)).AxisX, f.Body(f.Held(Piece("floor 4x2"), off, 0f, 0f)).AxisX, 0.01f);
            Assert.True((f.Body(f.Held(Piece("floor 4x2"), hand, 0f, 0f)).AxisX - f.Body(f.Held(Piece("floor 4x2"), off, 0f, 5f)).AxisX).Len > 0.05f);
        }

        [Fact]
        public void APieceTakenUpAndPutBackIsWhereItWas()
        {
            Everywhere((shell, d) =>
            {
                foreach (string n in new[] { "floor 4x2", "door", "mirror", "platform", "crate" })
                {
                    var e = Ball(shell); var h = Hand(e, shell, d, 4f); var it = e.Put(e.Held(Piece(n), h, LevelEditor.FirstRoll(Piece(n)), 90f)); it.YawOn = 20f; if (n == "door") it.Yaw = 33f; var was = it.Copy();
                    var up = e.TakenUp(it, h); Near(e.Middle(it), up.At, 0.001f); e.Put(e.HeldAgain(it.Id, up, it.Roll, e.YawOf(it)));
                    Near(was.Pos, it.Pos, 0.001f); Near(was.PosB, it.PosB, 0.001f); Assert.Equal((was.Yaw, was.Roll, was.HalfX, was.HalfZ, 20f), (it.Yaw, it.Roll, it.HalfX, it.HalfZ, it.YawOn));
                    // 走远了再走回来，也还是原来那样（镜子通了以后的朝向也是）
                    var there = up; for (int k = 0; k < 30; k++) there = e.Moved(there, 1, 0f, 0f, 0.5f, false); var moved = e.HeldAgain(it.Id, there, it.Roll, e.YawOf(it));
                    if (n == "mirror") { var a = e.Body(moved).AxisX; Assert.Equal(Angles.WrapDeg(it.YawOn - it.Yaw), Angles.WrapDeg(moved.YawOn - moved.Yaw), 2); }
                    for (int k = 0; k < 30; k++) there = e.Moved(there, 1, 0f, 0f, -0.5f, false); Near(up.At, there.At, 0.02f); Near(up.Facing, there.Facing, 0.01f);
                }
            });
            // 新举起来的：长边朝画面的右边，不管上一件转成了什么样
            var n2 = Ball(false); var was2 = Hand(n2, false, Ways[3], 2f); was2 = n2.Moved(was2, 0, 3f, 0f, 9f, false); was2.Facing = was2.Ahead; var fresh = n2.Faced(was2, false); Near(Right(n2, was2), fresh.Facing); Near(was2.Ahead, fresh.Ahead); Near(new Vec3(1f, 0f, 0f), n2.Faced(LevelHand.On(new Vec3(5f, 5f, 5f)), false).Facing);
            // 房间：手在它的正中，平的
            var b = Ball(false); var ball = b.TakenUp(b.Items[0], Hand(b, false, Ways[1], 2f)); Near(Mid, ball.At); Near(new Vec3(0f, 0f, 1f), ball.Ahead);
        }

        [Fact]
        public void OneMoreGoesOnAlongTheArc()
        {
            Everywhere((shell, d) =>
            {
                foreach (float yaw in new[] { 0f, 45f, -90f })
                {
                    var e = Ball(shell); var h = Hand(e, shell, d, 1f); var first = Bent(e, Put(e, "floor 4x2", ref h, yaw));
                    for (int k = 1; k < 5; k++)
                    {
                        var b = Bent(e, Put(e, "floor 4x2", ref h, yaw)); float x, up, z; first.P.ToFlat(b.P.N * b.P.R, out x, out up, out z);
                        Assert.Equal(4f * k, x, 1); Assert.Equal(0f, z, 1); Assert.Equal(0f, b.Bottom, 2); Assert.True(V3.Dot(b.P.E1, first.P.Moved(x, z).E1) > 0.9999f);   // 一排，正好接上，朝向一样
                    }
                }
            });
            var hover = Ball(false); var hh = Hand(hover, false, Ways[2], 6f); var hung = hover.Put(hover.Held(Piece("block 2x2"), hh, 0f, 0f)); Assert.Equal(6f, hover.HighAt(hover.NextTo(hung, hh, 0f).At, false), 2);   // 悬着的：一样高
            var flat = Ball(false); var a = flat.Put(flat.Held(Piece("floor 4x2"), new Vec3(130f, 3f, 130f), 0f, 90f)); Near(LevelEditor.NextTo(a), flat.NextTo(a, LevelHand.On(a.Pos), 90f).At);
        }
        static int Put(LevelEditor e, string n, ref LevelHand h, float yaw) { var it = e.Put(e.Held(Piece(n), h, 0f, yaw)); h = e.NextTo(it, h, yaw); return e.Items.Count(i => i.Kind == EditKind.Block) - 1; }

        [Fact]
        public void TheLineUnderTheHandAndBuriedPiecesGoByTheUpOfThePlace()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); Func<float, Vec3> at = up => At(shell, d, up); Assert.Equal(0f, e.Under(at(6f), null, -5f), 3);
                var low = e.Put(e.Held(Piece("floor 4x2"), at(1f), 0f, 0f)); var top = e.Put(e.Held(Piece("block 2x2"), at(7f), 0f, 0f)); var h = e.Held(Piece("block 1x1"), At(shell, d * -1f, 5f), 0f, 0f);
                Assert.Equal(8f, e.Under(at(10f), null, 0f), 2); Assert.Equal(2f, e.Under(at(5f), null, 0f), 2); Assert.Equal(2f, e.Under(at(10f), e.HeldAgain(top.Id, at(10f), 0f, 0f), 0f), 2);
                Assert.Equal(2f, e.Buried(at(1f), h), 2); Assert.Equal(2f, e.Buried(at(2.2f), h), 2); foreach (float up in new[] { 2.5f, 4f }) Assert.True(float.IsNaN(e.Buried(at(up), h)));
                e.Put(e.Held(Piece("block 2x2"), at(3f), 0f, 0f)); Assert.Equal(4f, e.Buried(at(1f), h), 2); Assert.True(float.IsNaN(e.Buried(At(shell, d * -1f, 1f), h)));
                Assert.Equal(1f, e.HalfTall(low), 3); var m = e.Held(Piece("mirror"), at(5f), 90f, 30f); Assert.Equal(0.7f, e.HalfTall(m), 3);   // 立起来的镜子：沿那里的“上”量
            });
        }

        [Fact]
        public void TheSandTableAndTheGroundHoldWhatStandsOnTheBall()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var it = e.Put(e.Held(Piece("wall 1x4"), At(shell, d, 2f), 0f, 0f)); var b = e.Body(it); Near(it.Pos, b.Centre); Near(e.UpAt(it.Pos, false), b.AxisY); var door = e.Put(e.Held(Piece("door"), At(shell, d, 9f), 0f, 0f)); Near(At(shell, d, 9f), e.Body(door).Centre, 0.02f);
                var fit = LevelFit.Of(e, 3f); var c = e.Body(e.Items[0]); Near(Mid, c.Centre); Assert.Equal(R, c.Half.Y); Assert.True(fit.Tall >= 2f * R + 4f);
                if (!shell) { var body = e.Body(door); Assert.True(fit.BaseY <= body.Min.Y && fit.BaseY + fit.Tall >= body.Max.Y && fit.Wide * 0.5f >= Math.Abs(body.Centre.X - fit.MidX)); }
                // 另一头也立着
                var gate = e.Put(e.Held(Piece("teleporter"), At(shell, d, 0f), 0f, 0f)); var far = e.Body(gate, far: true); Near(e.UpAt(gate.PosB, false), far.AxisY); Assert.Equal(gate.HalfY, e.HighAt(e.Middle(gate, true), false), 3);
            });
        }

        [Fact]
        public void TheSixPlacesWhereAShellTouchesItsBoxAreInside()
        {
            var e = Ball(true); foreach (var d in new[] { Top, new Vec3(1f, 0f, 0f), new Vec3(0f, 0f, 1f) }) foreach (float s in new[] { 1f, -1f }) { Assert.True(e.OnBall(Mid + d * (s * (R + 1e-5f * 10f)), false)); Assert.False(e.OnBall(Mid + d * (s * (R + 0.01f)), false)); }
        }

        [Fact]
        public void TheFarEndHidesByItselfAndTheGroundKeepsTallPiecesInside()
        {
            // 壳里的平台：这一头在对面，另一头在朝着镜头的那半边墙上——点不到
            var s = Ball(true); var rail = s.Put(s.Held(Piece("rail (slide)"), At(true, Top * -1f, 1f), 0f, 0f)); rail.PosB = At(true, Top, 1f); bool end; Vec3 from = Mid + new Vec3(0.1f, 50f, 0.1f), down = new Vec3(0f, -1f, 0f);
            Assert.Same(rail, s.AtRay(from, down, out end)); Assert.False(end); Assert.True(s.Covers(rail, s.CurvedTable(), from, true));
            // 门在星球最右边横着立出去：场地缩小时算到它的顶
            var e = Ball(false); e.Put(e.HeldAgain(e.Items[0].Id, new Vec3(62f, 60f, 60f), 0f, 0f)); e.Put(e.Held(Piece("door"), new Vec3(77f + 1.75f, 60f, 60f), 0f, 0f)); e.Grow(-99); Assert.Equal(96f, e.Size);
        }

        [Fact]
        public void HiddenAndTiltedBlocksAreRefusedOnlyOnABall()
        {
            var e = Ball(false); var on = Hand(e, false, Ways[3], 3f); var flat = LevelHand.On(new Vec3(120f, 5f, 120f)); int hidden = Piece("ledge 3x0.5 (hidden)");
            Assert.Equal(LevelEditor.NotHiddenOnBall, e.WhyNotHere(e.Held(hidden, on, 0f, 0f))); Assert.Null(e.WhyNotHere(e.Held(hidden, flat, 0f, 0f))); Assert.Null(e.WhyNotHere(e.Held(Piece("block 2x2"), on, 0f, 0f))); Assert.Null(e.WhyNotHere(null));
            Assert.False(e.TiltsHere(EditKind.Block, on.At)); Assert.True(e.TiltsHere(EditKind.Mirror, on.At)); Assert.True(e.TiltsHere(EditKind.Block, flat.At)); Assert.False(e.TiltsHere(EditKind.Door, flat.At));
        }
    }
}
