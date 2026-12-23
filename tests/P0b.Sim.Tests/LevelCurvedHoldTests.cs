// 在台子上往星球、壳房间里摆，第 1 步规则和数据（STN-R151）：水平转绕那里的“上”；按手的高度摞、悬空，挨着的对齐；挪动、改大小星球时里面的东西跟着走；
// 有两头的；连成一片的水；目录里的星球房间、壳房间。星球和壳、顶上和底下都量。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelCurvedHoldTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        const string Planet = "planet room (radius 10)", Shell = "shell room (radius 10)";
        static readonly Vec3 Mid = new Vec3(60f, 60f, 60f);
        static LevelEditor Ball(bool shell, float r = 15f)
        {
            var e = new LevelEditor { Name = "ball", Side = false, Size = 160f }; var room = e.Put(e.Held(Piece(shell ? Shell : Planet), Mid, 0f, 0f));
            e.ResizeBall(room.Id, (int)(r - 10f)); Assert.Equal((r, r, r), (room.HalfX, room.HalfY, room.HalfZ)); return e;
        }
        static Vec3 Unit(Vec3 d) { float n = (float)Math.Sqrt(Vec3.Dot(d, d)); return new Vec3(d.X / n, d.Y / n, d.Z / n); }
        /// <summary>从球心朝 d 看过去、离球面 up 米的那一点。</summary>
        static Vec3 At(bool shell, Vec3 d, float up, float r = 15f) { return Mid + Unit(d) * (shell ? r - up : r + up); }
        static readonly Vec3[] Ways = { new Vec3(0f, 1f, 0f), new Vec3(0f, -1f, 0f), new Vec3(0f, 0f, 1f), new Vec3(1f, 0f, 0f), new Vec3(-0.6f, 0f, 0.8f), new Vec3(0.3f, -0.8f, 0.5f), new Vec3(-0.9f, 0.1f, 0.2f) };
        static void Everywhere(Action<bool, Vec3> look) { foreach (bool shell in new[] { false, true }) foreach (var d in Ways) look(shell, d); }
        static void Near(Vec3 want, Vec3 got, float by = 0.01f) { Assert.True((want - got).Len < by, want.X + "," + want.Y + "," + want.Z + " / " + got.X + "," + got.Y + "," + got.Z); }
        /// <summary>对局里它真的成了什么样（弯方块）：按摆的先后。</summary>
        static Terrain.BoxObj[] Bent(LevelEditor e) { var bp = e.ToBlueprint(); var t = RoomTable.ForLevel(bp.Rooms, bp.Size); return bp.Solids.Select(s => CurvedPart.Bend(t, t.RoomOfPoint(s.Pos), s)).ToArray(); }
        static float Height(LevelEditor e, Vec3 p) { return e.CurvedTable().ToRoom(p).Y; }

        [Fact]
        public void ABlockTurnsAboutTheUpOfThePlaceItStandsOn()
        {
            Everywhere((shell, d) =>
            {
                var t = Ball(shell).CurvedTable();
                Func<float, Terrain.BoxObj> bend = yaw => CurvedPart.Bend(t, 1, new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = At(shell, d, 1f), Half = new Vec3(4f, 1f, 2f), Yaw = yaw });
                var zero = bend(0f).P;
                foreach (float yaw in new[] { 5f, 45f, 90f, 135f, -60f, 180f })
                {
                    var g = bend(yaw).P; double a = yaw * Math.PI / 180;
                    Assert.Equal(Math.Cos(a), V3.Dot(g.E1, zero.E1), 3); Assert.Equal(-Math.Sin(a), V3.Dot(g.E1, zero.E2), 3); Assert.Equal(0f, V3.Dot(g.E1, g.Up), 3);   // 和平地上 Solid.Turned 同一个方向
                }
            });
            // 星球顶上：就是关卡里的水平转（和以前一样）
            var top = CurvedPart.Bend(Ball(false).CurvedTable(), 1, new BlueprintPart { Class = PartClass.Wall, Pos = At(false, Ways[0], 1f), Half = new Vec3(1f, 1f, 1f), Yaw = 30f }).P.E1; var flat = Solid.Turned(Mid, new Vec3(1f, 1f, 1f), 30f, 0f, 0f).AxisX;
            Near(flat, new Vec3(top.X, top.Y, top.Z), 0.001f);
        }

        [Fact]
        public void PiecesStackHoverAndNeverSinkIntoTheBall()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); Func<string, float, EditItem> put = (n, up) => e.Put(e.Held(Piece(n), At(shell, d, up), LevelEditor.FirstRoll(Piece(n)), 0f));
                var one = put("block 2x2", 0.4f); Assert.Equal(1f, Height(e, one.Pos), 2);        // 手低了：贴着球面
                var two = put("block 2x2", 3.2f); Assert.Equal(3f, Height(e, two.Pos), 2);        // 差一点：和下面那块的顶对齐
                var three = put("block 2x2", 4.8f); Assert.Equal(5f, Height(e, three.Pos), 2);
                var cp = put("checkpoint", 6.95f); Assert.Equal(6f, Height(e, cp.Pos), 2);        // 脚踩在顶上
                var sw = put("switch", 9f); Assert.Equal(9f, Height(e, sw.Pos), 2);               // 悬空
                var boxes = Bent(e); Assert.Equal(new[] { 0f, 2f, 4f }, boxes.Select(b => (float)Math.Round(b.Bottom, 1)));
                for (int k = 0; k < 2; k++) Assert.Equal(boxes[k].Top, boxes[k + 1].Bottom, 2);
                string text = e.ToBlueprint().ToText(); Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
                Assert.DoesNotContain(e.Problems(), p => p.Contains("checkpoint"));               // 站在弯方块顶上：合规矩
                // 拿起来放低一层：不和自己对齐
                var again = e.HeldAgain(three.Id, At(shell, d, 4.9f), 0f, e.YawOf(three)); Assert.Equal(5f, Height(e, again.Pos), 2); Near(three.Pos, again.Pos);
            });
        }

        [Fact]
        public void ABlockPutBesideAnotherTouchesItAndFacesTheSameWay()
        {
            foreach (string n in new[] { "floor 4x2", "door" })
                Everywhere((shell, d) =>
                {
                    var e = Ball(shell); var c = LevelEditor.Catalogue[Piece(n)]; var a = e.Put(e.Held(Piece("floor 4x2"), At(shell, d, 1f), 0f, 30f)); var ga = Bent(e)[0].P;
                    float gap = 2f + c.HalfX, half = c.HalfY, aside = n == "door" ? 0.05f : 0.15f;   // 一样深的前后也对平；门浅一些，前后留在手那里
                    V3 w = ga.ToWorld(gap + 0.2f, half, aside); var hand = Mid + new Vec3(w.X, w.Y, w.Z);
                    // 差不多平行（差 10 度）：贴上去、转成一样；转 90 度的也认
                    var t = e.CurvedTable(); var ground = t.Shape(1).PatchAt(t.ToRoom(hand).Pos); var there = ga.Moved(gap, 0f);
                    float same = (float)(Math.Atan2(-V3.Dot(there.E1, ground.E2), V3.Dot(there.E1, ground.E1)) * 180 / Math.PI);
                    var b = e.Held(Piece(n), hand, 0f, (float)Math.Round(same / 45f) * 45f); if (n == "door" && Math.Abs(same) > 20f) return;   // 门自己转不了，差太多就不吸
                    float off = Math.Abs(Angles.WrapDeg(same - (float)Math.Round(same / 45f) * 45f)); if (off > 22f) return;
                    e.Put(b); var gb = Bent(e)[1]; float x, h, z; ga.ToFlat(gb.P.N * gb.P.R, out x, out h, out z);
                    Assert.Equal(gap, x, 2); Assert.Equal(n == "door" ? aside : 0f, z, 2); Assert.Equal(0f, gb.Bottom, 2);
                    Assert.True(Math.Abs(V3.Dot(gb.P.E1, there.E1)) > 0.9999f, n);
                    string text = e.ToBlueprint().ToText(); Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
                });
            // 按 5 度微调过的：不硬转过去，也不吸；离得远的不吸
            var f = Ball(false); f.Put(f.Held(Piece("floor 4x2"), At(false, Ways[0], 1f), 0f, 0f)); var p0 = Bent(f)[0].P;
            Func<float, Vec3> beside = x => { V3 w = p0.ToWorld(x, 1f, 0f); return Mid + new Vec3(w.X, w.Y, w.Z); };
            Assert.Equal(5f, f.Held(Piece("floor 4x2"), beside(4.2f), 0f, 5f).Yaw); Near(beside(4.2f), f.Held(Piece("floor 4x2"), beside(4.2f), 0f, 5f).Pos);
            Near(beside(4f), f.Held(Piece("floor 4x2"), beside(4.2f), 0f, 0f).Pos); Near(beside(4.6f), f.Held(Piece("floor 4x2"), beside(4.6f), 0f, 0f).Pos);
        }

        [Fact]
        public void BlocksCannotTiltOnABallAndADoorBroughtBackToTheFlatIsSquareAgain()
        {
            var e = Ball(false); var tilted = e.Held(Piece("floor 4x2"), At(false, Ways[3], 1f), 30f, 45f); Assert.Equal((0f, 45f), (tilted.Roll, tilted.Yaw));
            Assert.Equal(30f, e.Held(Piece("floor 4x2"), new Vec3(120f, 5f, 120f), 30f, 45f).Roll); Assert.Equal(30f, e.Held(Piece("mirror"), At(false, Ways[3], 2f), 30f, 45f).Roll);   // 平地上照旧能歪；镜子哪儿都能
            var door = e.Put(e.Held(Piece("door"), At(false, Ways[0], 1.75f), 0f, 0f)); door.Yaw = 20f; Assert.Equal(20f, e.HeldAgain(door.Id, At(false, Ways[0], 1.75f), 0f, 0f).Yaw);
            Assert.Equal(0f, e.HeldAgain(door.Id, new Vec3(120f, 5f, 120f), 0f, 0f).Yaw);
        }

        [Fact]
        public void WhatIsOnABallGoesWithItWhenItIsMovedOrResized()
        {
            foreach (bool shell in new[] { false, true })
            {
                var e = Ball(shell); var ball = e.Items[0]; var far = e.Put(e.Held(Piece(Planet), new Vec3(130f, 60f, 130f), 0f, 0f));
                var ids = new List<EditItem>(); foreach (var d in Ways) { ids.Add(e.Put(e.Held(Piece("block 2x2"), At(shell, d, 3f), 0f, 45f))); }
                var rail = e.Put(e.Held(Piece("rail (slide)"), At(shell, Ways[5], 6f), 0f, 0f)); var flat = e.Put(e.Held(Piece("block 2x2"), new Vec3(10f, 5f, 10f), 0f, 0f));
                var gate = e.Put(e.Held(Piece("teleporter"), At(shell, new Vec3(1f, 1f, 1f), 0f), 0f, 0f)); e.PutEnd(e.HeldEnd(gate.Id, new Vec3(130f, 71f, 130f), false)); Vec3 other = gate.PosB; Assert.Equal(3, e.CurvedTable().RoomOfPoint(other) + 1);
                float railEnd = Height(e, rail.PosB); Assert.InRange(railEnd, 5.9f, 6.1f);
                Action<Vec3, float> check = (mid, r) =>
                {
                    for (int k = 0; k < Ways.Length; k++) { Near(mid + Unit(Ways[k]) * (shell ? r - 3f : r + 3f), ids[k].Pos); Assert.Equal(45f, ids[k].Yaw); }
                    Assert.Equal(railEnd, Height(e, rail.PosB), 2); Assert.Equal(1, e.CurvedTable().RoomOfPoint(rail.PosB)); Assert.Equal(0f, Height(e, gate.Pos), 2);
                    Near(other, gate.PosB); Near(new Vec3(10f, 5f, 10f), flat.Pos); Near(new Vec3(130f, 60f, 130f), far.Pos);   // 别的星球上的那一头、平地上的、别的星球：不动
                };
                check(Mid, 15f);
                var to = new Vec3(50f, 70f, 45f); e.Put(e.HeldAgain(ball.Id, to, 0f, 0f)); check(to, 15f);
                e.Move(ball.Id, Mid.X, Mid.Y, Mid.Z); check(Mid, 15f);
                e.Adjust(ball.Id, LevelSetting.Radius, 4); check(Mid, 19f); Assert.Equal(19f, ball.HalfZ); e.Adjust(ball.Id, LevelSetting.Radius, -7); check(Mid, 12f);
                string text = e.ToBlueprint().ToText(); Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
                e.ResizeBall(ball.Id, -100); Assert.Equal(LevelEditor.BallMin, ball.HalfX); foreach (var it in ids) Assert.Equal(1, e.CurvedTable().RoomOfPoint(it.Pos));
                e.ResizeBall(ball.Id, 1000); Assert.Equal(e.Size * 0.5f, ball.HalfY);
            }
            // 平的房间：只是一块范围，里面的东西不动；它没有半径
            var f = new LevelEditor { Side = false }; var room = f.Place(Piece("room 24x10"), 20f, 6f, 20f); var b = f.Place(Piece("block 2x2"), 20f, 5f, 20f); f.Put(f.HeldAgain(room.Id, new Vec3(40f, 6f, 20f), 0f, 0f));
            Near(new Vec3(20f, 5f, 20f), b.Pos); Assert.DoesNotContain(LevelSetting.Radius, LevelEditor.SettingsOf(room, false)); Assert.Contains(LevelSetting.Deep, LevelEditor.SettingsOf(room, false));
        }

        [Fact]
        public void TheOtherEndFollowsAlongTheGroundAndLinesUp()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var p = e.Put(e.Held(Piece("platform"), At(shell, d, 4f), 0f, 0f)); var t = e.CurvedTable();
                Near(new Vec3(4f, 0f, 0f), t.ToAnchor(p.Pos, p.PosB), 0.02f);                                                   // 刚举起来：另一头沿地面 4 米，一样高
                var held = e.HeldAgain(p.Id, At(shell, new Vec3(d.Y, d.Z, d.X), 7f), 0f, 0f); Near(new Vec3(4f, 0f, 0f), t.ToAnchor(held.Pos, held.PosB), 0.02f);   // 整件挪过去：还是差这么多
                Vec3 hand = t.FromAnchor(p.Pos, new Vec3(0.2f, 0.3f, 6f)); var end = e.HeldEnd(p.Id, hand, false); Near(new Vec3(0f, 0f, 6f), t.ToAnchor(p.Pos, end.PosB), 0.02f); Near(p.Pos, end.Pos);   // 差一点：对平
                hand = t.FromAnchor(p.Pos, new Vec3(3f, 2f, 5f)); Near(new Vec3(3f, 2f, 5f), t.ToAnchor(p.Pos, e.HeldEnd(p.Id, hand, false).PosB), 0.02f);
            });
        }

        [Fact]
        public void WaterJoinedOnABallIsOneLevelSheetEverywhere()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell, 20f); var one = e.Put(e.Held(Piece("water 6x6"), At(shell, d, 1.5f, 20f), 0f, 0f)); var t = e.CurvedTable();
                e.Put(e.Held(Piece("water 6x6"), t.FromAnchor(one.Pos, new Vec3(6.1f, 0f, 0f)), 0f, 0f)); var bp = e.ToBlueprint(); Assert.Single(bp.Movers); Assert.Equal(2, bp.Movers[0].Parts.Length);
                bp.Start = bp.Goal = t.FromAnchor(one.Pos, new Vec3(0f, -1.5f, 12f)); bp.NoStart = bp.NoGoal = false; bp.Solids = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(5f, 5f, 5f), Half = new Vec3(1f, 1f, 1f) } };
                foreach (var b in bp.Build(30).CurvedMovers.Single().AtA) { Assert.Equal(0f, b.Bottom, 2); Assert.Equal(3f, b.Top, 2); }   // 原来星球侧面、底下第二块浮起来 1.4 到 3 米
                string text = e.ToBlueprint().ToText(); var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)); Assert.Equal(text, again.ToBlueprint().ToText());
                foreach (var it in again.Items.Where(i => i.Water)) Assert.Equal(1.5f, Height(again, it.Pos), 2);
            });
        }

        [Fact]
        public void SmallThingsAboutHoldingOverABall()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var a = e.Put(e.Held(Piece("floor 4x2"), At(shell, d, 1.2f), 0f, 0f)); Assert.Equal(1f, Height(e, a.Pos), 3); var t = e.CurvedTable();   // 离球面一点点：贴上去
                Vec3 near = t.FromAnchor(a.Pos, new Vec3(0.2f, 0f, 0.1f)); Near(near, e.HeldAgain(a.Id, near, 0f, 0f).Pos, 0.001f);                                    // 拿着的不和自己原来的地方对齐
                // 横过来（转 90 度）的墙：按横过来的宽贴着
                var ga = Bent(e)[0].P; V3 w = ga.ToWorld(3.6f, 2f, 0f); var hand = Mid + new Vec3(w.X, w.Y, w.Z); var ground = t.Shape(1).PatchAt(t.ToRoom(hand).Pos); var there = ga.Moved(3.6f, 0f);
                float same = (float)(Math.Atan2(-V3.Dot(there.E1, ground.E2), V3.Dot(there.E1, ground.E1)) * 180 / Math.PI), coarse = (float)Math.Round(same / 45f) * 45f; if (Math.Abs(Angles.WrapDeg(same - coarse)) > 22f) return;
                e.Put(e.Held(Piece("wall 1x4"), hand, 0f, Angles.WrapDeg(coarse + 90f))); var gb = Bent(e)[1]; float x, h, z; ga.ToFlat(gb.P.N * gb.P.R, out x, out h, out z); Assert.Equal(3.5f, x, 2); Assert.Equal(0f, V3.Dot(gb.P.E1, ga.Moved(x, z).E1), 3);
            });
            // 通到别的星球的传送装置：整件拿起来挪，那一头留在别的星球上
            var two = Ball(false); two.Put(two.Held(Piece(Planet), new Vec3(130f, 60f, 130f), 0f, 0f)); var gate = two.Put(two.Held(Piece("teleporter"), At(false, Ways[0], 0f), 0f, 0f)); two.PutEnd(two.HeldEnd(gate.Id, new Vec3(130f, 71f, 130f), false));
            Vec3 other = gate.PosB; two.Put(two.HeldAgain(gate.Id, At(false, Ways[1], 0f), 0f, 0f)); Near(At(false, Ways[1], 0f), gate.Pos); Near(other, gate.PosB, 0.001f);
            // 壳变得很小：里面悬得高的不越过球心、跑到对面去
            var s = Ball(true); var high = s.Put(s.Held(Piece("block 2x2"), At(true, Ways[3], 9f), 0f, 0f)); s.ResizeBall(s.Items[0].Id, -100); Assert.True(high.Pos.X > Mid.X);
        }

        [Fact]
        public void PlanetAndShellRoomsArePiecesOfTheCatalogue()
        {
            Assert.Equal(LevelEditor.Catalogue.Length, LevelEditor.CatalogueZh.Length); Assert.Equal("星球房间", LevelEditor.CatalogueZh[Piece(Planet)]); Assert.Equal("壳房间", LevelEditor.CatalogueZh[Piece(Shell)]);
            foreach (var (n, floor) in new[] { (Planet, RoomFloor.Planet), (Shell, RoomFloor.Shell), ("room 24x10", RoomFloor.Flat) })
            {
                var e = new LevelEditor { Side = false }; var r = e.Put(e.Held(Piece(n), new Vec3(30f, 30f, 30f), 0f, 0f)); Assert.Equal(floor, r.Floor);
                var back = LevelEditor.FromBlueprint(LevelBlueprint.Parse(e.ToBlueprint().ToText())).Items.Single(); Assert.Equal(floor, back.Floor); Assert.Equal(Piece(n), back.Piece);
                e.Adjust(r.Id, floor == RoomFloor.Flat ? LevelSetting.Wide : LevelSetting.Radius, 2); Assert.Equal(-1, LevelEditor.FromBlueprint(e.ToBlueprint()).Items.Single().Piece);
                var seen = e.HeldFrom(LevelEditor.HoldOf(r, false)); Assert.Equal((floor, r.HalfX, r.HalfY, r.HalfZ), (seen.Floor, seen.HalfX, seen.HalfY, seen.HalfZ));   // 改过大小的，旁观的人看到的还是星球
                Assert.Equal(RoomFloor.Flat, new LevelEditor().Held(Piece(n), 10f, 10f, 0f).Floor);   // 横版里只有平的
            }
        }
    }
}
