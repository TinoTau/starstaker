// 星球、壳上的平台、陷阱、机关、终点区有自己的水平朝向（STN-R153.3“以简化用户操作为目标”）：手走到哪都不转；挨着、压在方块上就自己转成平行；
// 对局里和编辑器里朝的是同一个方向；几块水一起走不散开；存了再打开一字不差；回到平地上只有横平竖直。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelCurvedFacingTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly Vec3 Mid = new Vec3(60f, 60f, 60f);
        const float R = 15f;
        const string Zone = "goal zone (guards inside keep the stop button covered)";
        static readonly string[] Turning = { "platform", "water 12x4", "plate (hold)", "switch", "hazard bar", "sensor", "relay", "crate", "receiver", "bounce pad", "wind (fan)", "low gravity", "seesaw", "magnet switch", "spikes (wide)", "shooter", Zone };
        static LevelEditor Ball(bool shell)
        {
            var e = new LevelEditor { Name = "ball", Side = false, Size = 160f }; var room = e.Put(e.Held(Piece(shell ? "shell room (radius 10)" : "planet room (radius 10)"), Mid, 0f, 0f)); e.ResizeBall(room.Id, 5); return e;
        }
        static Vec3 At(bool shell, Vec3 d, float up) { return Mid + d * ((shell ? R - up : R + up) / d.Len); }
        static readonly Vec3[] Ways = { new Vec3(0f, 1f, 0f), new Vec3(0f, -1f, 0.1f), new Vec3(1f, 0.05f, 0.1f), new Vec3(-1f, 0.02f, -0.1f), new Vec3(-0.6f, 0.1f, 0.8f) };
        static void Everywhere(Action<bool, Vec3> look) { foreach (bool shell in new[] { false, true }) foreach (var d in Ways) look(shell, d); }
        static void Near(Vec3 want, Vec3 got, float by = 0.01f) { Assert.True((want - got).Len < by, want.X + "," + want.Y + "," + want.Z + " / " + got.X + "," + got.Y + "," + got.Z); }
        static Vec3 V(V3 v) { return new Vec3(v.X, v.Y, v.Z); }
        static LevelHand Hand(LevelEditor e, bool shell, Vec3 d, float up) { return e.Settled(LevelHand.On(At(shell, d, up)), false); }
        static float Flat(Vec3 a, Vec3 b) { return Math.Max(Math.Abs(Vec3.Dot(a, b)), (float)Math.Sqrt(Math.Max(0f, 1f - Vec3.Dot(a, b) * Vec3.Dot(a, b)))); }   // 平行、或者正好差 90 度是 1
        /// <summary>补上起点、终点和一块地板：能开一局。</summary>
        static LevelBlueprint Whole(LevelBlueprint bp) { bp.NoStart = bp.NoGoal = false; bp.Start = bp.Goal = new Vec3(5f, 6f, 5f); bp.Solids = bp.Solids.Append(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(5f, 5f, 5f), Half = new Vec3(1f, 1f, 1f) }).ToArray(); return bp; }
        static Terrain Load(LevelBlueprint bp) { return new Simulation(Whole(bp).PlayRules()).Terrain; }

        [Fact]
        public void EveryPieceKeepsItsFacingWhereverTheHandGoes()
        {
            foreach (bool shell in new[] { false, true })
                foreach (string n in Turning)
                {
                    var e = Ball(shell); var h = Hand(e, shell, new Vec3(0.8f, shell ? -0.6f : 0.6f, 0.05f), 6f); Vec3 was = default(Vec3);
                    for (int k = 0; k < 160; k++)
                    {
                        var it = e.Held(Piece(n), h, LevelEditor.FirstRoll(Piece(n)), 0f); var x = e.Body(it).AxisX; if (k > 0) Assert.True((x - was).Len < 0.05f, n + " " + k); Near(h.Facing, x); was = x; h = e.Moved(h, 0, 0.12f, 0f, 0f, false);
                    }
                }
            // 只能一次转 90 度的：转一下是宽和深对调，朝向不另外转
            var b = Ball(false); var at = Hand(b, false, Ways[2], 5f); var p = b.Held(Piece("water 12x4"), at, 0f, 90f); Assert.Equal((2f, 6f), (p.HalfX, p.HalfZ)); Near(at.Facing, b.Body(p).AxisX);
        }

        [Fact]
        public void WhatIsPutOnOrBesideABlockTurnsToMatchItByItself()
        {
            Everywhere((shell, d) =>
            {
                foreach (float yaw in new[] { 30f, -20f, 45f })
                    foreach (string n in new[] { "plate (hold)", "platform", "hazard bar", "spikes", "crate", "bounce pad", "sensor", "door" })
                    {
                        var e = Ball(shell); var h = Hand(e, shell, d, 1f); var floor = e.Put(e.Held(Piece("floor 8x2"), h, 0f, yaw)); var x = e.Body(floor).AxisX; var c = LevelEditor.Catalogue[Piece(n)];
                        var it = e.Held(Piece(n), Hand(e, shell, d, 2f + c.HalfY), 0f, 0f); Assert.True(Flat(x, e.Body(it).AxisX) > 0.9999f, n + " " + yaw); Assert.Equal(2f + c.HalfY, e.HighAt(e.Middle(it), false), 2); Near(e.AtHeight(e.Middle(floor), 2f + c.HalfY, false), e.Middle(it), 0.05f);
                    }
                // 方块自己能随意转：差得多就听玩家的
                var f = Ball(shell); var g = Hand(f, shell, d, 1f); var low = f.Put(f.Held(Piece("floor 8x2"), g, 0f, 40f)); Assert.True(Flat(f.Body(low).AxisX, f.Body(f.Held(Piece("block 1x1"), Hand(f, shell, d, 2.5f), 0f, 0f)).AxisX) < 0.99f);
                var m = Ball(shell); var c0 = Hand(m, shell, d, 1f); m.Put(m.Held(Piece("floor 8x2"), c0, 0f, 15f)); var mid = m.Held(Piece("block 2x2"), Hand(m, shell, d, 3f), 0f, 0f); Near(c0.Facing, m.Body(mid).AxisX);   // 边没有对上的：方块不自己转
            });
        }

        [Fact]
        public void TheMatchTurnsThemTheSameWayTheEditorDoesAndTheTextComesBackTheSame()
        {
            Everywhere((shell, d) =>
            {
                foreach (string n in Turning)
                {
                    var e = Ball(shell); var h = Hand(e, shell, d, n == "low gravity" ? 4f : 3f); double a = 0.6; var side = e.Body(e.Held(Piece("block 1x1"), h, 0f, 90f)).AxisX; h.Facing = h.Facing * (float)Math.Cos(a) + side * (float)Math.Sin(a);
                    var it = e.Put(e.Held(Piece(n), h, LevelEditor.FirstRoll(Piece(n)), 0f)); if (it.Kind == EditKind.Hazard) e.PutEnd(e.HeldEnd(it.Id, e.Moved(h, 0, 3f, 0f, 0f, false).At, false));
                    string text = e.ToBlueprint().ToText(); var back = LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)); Assert.Equal(text, back.ToBlueprint().ToText());
                    var again = back.Items.Single(i => i.Kind == it.Kind); Assert.Equal(it.Yaw, again.Yaw); Assert.Equal(it.Power, again.Power); Near(it.Pos, again.Pos, 0.001f); Assert.True(Math.Abs(it.Yaw) > 1f, n);
                    if (n == Zone || n == "relay") continue;
                    var t = Load(LevelBlueprint.Parse(text)); var x = e.Body(it).AxisX;
                    if (it.Kind == EditKind.Platform) { var b = t.BoxesIn(1).Single(); Near(x, V(b.P.E1)); Assert.Equal((it.HalfX, it.HalfZ), (b.HalfU, b.HalfV)); }
                    else if (it.Kind == EditKind.Seesaw)
                    {
                        var two = t.BoxesIn(1); Assert.Equal(2, two.Length); var g = e.CurvedTable().Shape(1).PatchAt(e.CurvedTable().ToRoom(it.Pos).Pos); g = GroundPatch.Make(g.N, g.Turned(it.Yaw), g.R, g.Outer);
                        foreach (var (b, s) in new[] { (two[0], -1f), (two[1], 1f) }) { var there = g.Moved(s * it.Power, 0f); Near(V(there.N), V(b.P.N)); Near(V(there.E1), V(b.P.E1)); }
                    }
                    else
                    {
                        int k = Array.FindIndex(t.Mech, m => m.Kind != MechKind.Relay); var o = t.ViewToLevel(k, t.Mech[k].Kind == MechKind.Hazard ? t.Mech[k].Track.A : t.Mech[k].Pos); var step = t.ViewToLevel(k, (t.Mech[k].Kind == MechKind.Hazard ? t.Mech[k].Track.A : t.Mech[k].Pos) + new Vec3(0.02f, 0f, 0f)) - o;
                        Near(x, step * (1f / step.Len), 0.02f); V3 up, e2; Assert.True(t.ViewAxes(k, t.Mech[k].Kind == MechKind.Hazard ? t.Mech[k].Track.A : t.Mech[k].Pos, out up, out e2)); Near(e.Body(it).AxisZ, V(e2)); Near(e.Body(it).AxisY, V(up));   // 画的也是这个朝向
                        if (it.Kind == EditKind.Crate) Near(x, V(t.BoxesIn(1).Single().P.E1));
                    }
                }
            });
        }

        [Fact]
        public void WaterMadeOfSeveralPiecesMovesAsOneEvenBesideTheEndsOfTheBall()
        {
            foreach (bool shell in new[] { false, true })
                foreach (float turn in new[] { 0f, 90f })
                {
                    var e = Ball(shell); var h = Hand(e, shell, Ways[2], 1.5f); var one = e.Put(e.Held(Piece("water 6x6"), h, 0f, 0f)); h = e.NextTo(one, h, 0f); h = e.Moved(h, 0, 0f, 0f, 0f, false);
                    var two = e.Held(Piece("water 6x6"), h, 0f, 0f); two = e.Put(two); two.Yaw = Angles.WrapDeg(two.Yaw + turn); Assert.Equal(2, e.WaterGroup(one).Count);
                    e.PutEnd(e.HeldEnd(one.Id, e.Moved(e.TakenUp(one, h), 0, 0f, 0f, 7f, false).At, false));
                    string text = e.ToBlueprint().ToText(); Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
                    var cm = Whole(e.ToBlueprint()).Build(30).CurvedMovers.Single(); float gap = 0f;
                    for (int q = 0; q <= 10; q++) { float x, y, z; var a = cm.Pose(0, q / 10f); a.P.ToFlat(cm.Pose(1, q / 10f).P.N * R, out x, out y, out z); float far = (float)Math.Sqrt(x * x + z * z); if (q == 0) gap = far; Assert.InRange(far, gap - 0.7f, gap + 0.7f); Assert.True(Math.Abs(V3.Dot(a.P.E1, (turn == 0f ? cm.Pose(1, q / 10f).P.E1 : cm.Pose(1, q / 10f).P.E2))) > 0.9f); }
                    Assert.InRange(gap, 5.8f, 6.2f);
                }
        }

        [Fact]
        public void LongWaterTurnedAnyWayStillJoinsEndToEnd()
        {
            Everywhere((shell, d) =>
            {
                var e = Ball(shell); var h = Hand(e, shell, d, 1.5f); h.Facing = h.Ahead; var one = e.Put(e.Held(Piece("water 12x4"), h, 0f, 0f)); e.Put(e.Held(Piece("water 12x4"), e.NextTo(one, h, 0f), 0f, 0f)); Assert.Equal(2, e.WaterGroup(one).Count);
            });
        }

        [Fact]
        public void TheGoalZoneCoversTheTurnedBoxThatIsDrawn()
        {
            foreach (float face in new[] { 0f, 30f, 90f })
            {
                var off = GroundPatch.Into(new Vec3(3f, 2f, 1f), face); var g = Ball(false).CurvedTable().Shape(1).PatchAt(new Vec2(9f, 13f)); V3 w = g.ToWorld(3f, 0f, 1f); float x, h, z; GroundPatch.Make(g.N, g.Turned(face), g.R, g.Outer).ToFlat(w, out x, out h, out z);
                Near(new Vec3(x, 2f, z), off);
            }
            // 对局里：扁长的终点区转了 90 度，守卫站在原来的长边那一头就在外面，站在转过去的那一头就在里面
            foreach (bool turned in new[] { false, true })
                foreach (bool along in new[] { false, true })
                {
                    var e = Ball(false); var h = Hand(e, false, Ways[4], 0f); var zone = e.Put(e.Held(Piece(Zone), h, 0f, 0f)); zone.HalfX = 9f; zone.HalfZ = 2f; zone.Yaw = Angles.WrapDeg(zone.Yaw + (turned ? 90f : 0f)); zone.Piece = -1;
                    e.Put(e.Held(Piece("guard (native)"), e.Moved(h, 0, along ? 7f : 0f, 0f, along ? 0f : 7f, false), 0f, 0f));
                    var bp = LevelBlueprint.Parse(e.ToBlueprint().ToText()); Assert.Equal(zone.Yaw, bp.GoalZoneFace); bp.NoStart = bp.NoGoal = false; bp.Start = new Vec3(120f, 6f, 120f); bp.Goal = zone.Pos; bp.Solids = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(120f, 5f, 120f), Half = new Vec3(2f, 1f, 2f) } };
                    var sim = new Simulation(bp.PlayRules()); for (int k = 0; k < 5; k++) sim.Step(); Assert.Equal(along != turned, sim.InnerCoverUp);
                }
        }

        [Fact]
        public void BackOnTheFlatNothingIsLeftTurned()
        {
            foreach (string n in Turning.Concat(new[] { "door" }))
            {
                var e = Ball(false); var it = e.Put(e.Held(Piece(n), Hand(e, false, Ways[2], 4f), LevelEditor.FirstRoll(Piece(n)), 0f)); it.Yaw = 25f; Assert.Contains("25", e.ToBlueprint().ToText());
                Assert.Equal(0f, e.HeldAgain(it.Id, LevelHand.On(new Vec3(130f, 5f, 130f)), it.Roll, 0f).Yaw);   // 拿到平地上
                e.Remove(e.Items[0].Id); Assert.Equal(0f, it.Yaw); Assert.DoesNotContain("face=", e.ToBlueprint().ToText());   // 球删掉了
            }
            var b = Ball(false); var block = b.Put(b.Held(Piece("block 2x2"), Hand(b, false, Ways[2], 4f), 0f, 0f)); block.Yaw = 25f; b.Remove(b.Items[0].Id); Assert.Equal(25f, block.Yaw); var plate = b.Place(Piece("plate (hold)"), 100f, 5f, 100f); plate.Yaw = 25f; Assert.DoesNotContain("face=", b.ToBlueprint().ToText());   // 方块在平地上也能是任意角度
        }
    }
}
