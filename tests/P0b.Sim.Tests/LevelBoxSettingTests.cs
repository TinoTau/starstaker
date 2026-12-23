// 在台子上拼箱庭第 3 步“机关和房间”（STN-R142）：发射器、镜子朝哪边（ARC-R138“不限角度”）、房间和终点区的深、场地多大（ARC-R145、R150）；
// 连线、另一头在另一层和另一个房间、跨房间的名字。设置里横版也有的那些在 LevelSettingTests。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelBoxSettingTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        const string Zone = "goal zone (guards inside keep the stop button covered)";
        static LevelEditor Box(float size = 64f) { return new LevelEditor { Name = "box", Side = false, Size = size }; }
        static LevelEditor Again(LevelEditor e) { string t = e.ToBlueprint().ToText(); var b = LevelEditor.FromBlueprint(LevelBlueprint.Parse(t)); Assert.Equal(t, b.ToBlueprint().ToText()); return b; }

        [Fact]
        public void ABoxOffersFacingAndDepthOnTopOfWhatASideLevelOffersAndEveryOneDoesSomething()
        {
            LevelEditor box = Box(768f), side = new LevelEditor { Size = 768f }; int extra = 0;
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++)
            {
                EditItem b = box.Place(k, 20f + 12f * k, 20f, 300f), s = side.Place(k, 20f + 12f * k, 20f);
                var more = LevelEditor.SettingsOf(b, false).Except(LevelEditor.SettingsOf(b)).ToArray(); extra += more.Length;
                Assert.Equal(b.Kind == EditKind.Emitter ? new[] { LevelSetting.Yaw } : b.Kind == EditKind.Mirror ? new[] { LevelSetting.Yaw, LevelSetting.YawOn } : b.Floor != RoomFloor.Flat ? new[] { LevelSetting.Radius } : LevelEditor.IsArea(b.Kind) ? new[] { LevelSetting.Deep } : new LevelSetting[0], more);
                foreach (LevelSetting set in Enum.GetValues(typeof(LevelSetting)))
                    foreach (var e in new[] { box, side })
                    {
                        var it = e == box ? b : s; string was = e.ToBlueprint().ToText(); bool offered = LevelEditor.SettingsOf(it, e.Side).Contains(set);
                        e.Adjust(it.Id, set, 1); Assert.True(offered == (was != e.ToBlueprint().ToText()), it.Kind + " " + set + (e.Side ? " side" : " box"));
                    }
            }
            Assert.Equal(7, extra);   // 发射器 1、镜子 2、房间 1、终点区 1，星球、壳各 1（半径）
        }

        [Fact]
        public void EmittersAndMirrorsFaceAnyDegreeAndKeepItAfterSaving()
        {
            var e = Box(); var em = e.Place(Piece("emitter"), 10f, 5f, 10f); var mi = e.Put(e.Held(Piece("mirror"), new Vec3(20f, 5f, 10f), LevelEditor.FirstRoll(Piece("mirror")), 90f));
            Assert.Equal((90f, 90f, 45f, -45f), (mi.Yaw, mi.YawOn, mi.Roll, mi.RollOn));   // 新的：通了以后只换歪的角度
            e.Adjust(em.Id, LevelSetting.Yaw, 1); Assert.Equal(1f, em.Yaw); e.Adjust(em.Id, LevelSetting.Yaw, -4); Assert.Equal(-3f, em.Yaw); e.SetYaw(em.Id, 137f); Assert.Equal(137f, em.Yaw);
            e.Adjust(em.Id, LevelSetting.Yaw, 60); Assert.Equal(-163f, em.Yaw);   // 转过一圈接着数
            e.Adjust(mi.Id, LevelSetting.YawOn, -7); Assert.Equal((90f, 83f), (mi.Yaw, mi.YawOn)); e.Adjust(mi.Id, LevelSetting.Yaw, 2); Assert.Equal((92f, 83f), (mi.Yaw, mi.YawOn));
            e.Adjust(mi.Id, LevelSetting.YawOn, 1); Assert.Equal(84f, mi.YawOn); e.Adjust(mi.Id, LevelSetting.YawOn, -1); Assert.Equal(83f, e.HeldAgain(mi.Id, mi.Pos, 45f, 10f).YawOn);   // 各改各的；举着的样子也不变
            // 拿起来转：通了以后的那一个不跟着变
            e.Put(e.HeldAgain(mi.Id, new Vec3(22f, 5f, 10f), 40f, e.TurnedYaw(mi.Kind, e.YawOf(mi), true, false))); Assert.Equal((97f, 83f), (mi.Yaw, mi.YawOn));
            var back = Again(e); Assert.Equal(-163f, back.Items.Single(i => i.Kind == EditKind.Emitter).Yaw); var m = back.Items.Single(i => i.Kind == EditKind.Mirror); Assert.Equal((97f, 83f), (m.Yaw, m.YawOn));
        }

        [Fact]
        public void RoomsAndTheGoalZoneGrowInAllThreeDirectionsUpToTheGround()
        {
            var e = Box(); var room = e.Place(Piece("room 24x10"), 30f, 10f, 30f); var zone = e.Place(Piece(Zone), 30f, 8f, 30f);
            foreach (var it in new[] { room, zone })
            {
                float x = it.HalfX, y = it.HalfY, z = it.HalfZ;
                e.Adjust(it.Id, LevelSetting.Deep, 3); Assert.Equal((x, y, z + 3f), (it.HalfX, it.HalfY, it.HalfZ)); e.Adjust(it.Id, LevelSetting.Wide, -1); e.Adjust(it.Id, LevelSetting.Tall, 1); Assert.Equal((x - 1f, y + 1f, z + 3f), (it.HalfX, it.HalfY, it.HalfZ));
                e.Adjust(it.Id, LevelSetting.Deep, -100); Assert.Equal(LevelEditor.RoomMinHalf, it.HalfZ); e.Adjust(it.Id, LevelSetting.Deep, 100); Assert.Equal(32f, it.HalfZ);
                e.Adjust(it.Id, LevelSetting.Deep, -20);
            }
            var back = Again(e); Assert.Equal(12f, back.Items.Single(i => i.Kind == EditKind.Room).HalfZ); Assert.Equal(12f, back.Items.Single(i => i.Kind == EditKind.GoalZone).HalfZ);
            // 改过大小的转 90 度：宽、深对调
            e.Put(e.HeldAgain(room.Id, new Vec3(30f, 10f, 30f), 0f, 90f)); Assert.Equal((12f, 11f), (room.HalfX, room.HalfZ));
        }

        [Fact]
        public void TheGroundGrowsTo768MetresAndNeverShrinksPastWhatStandsOnIt()
        {
            var e = Box(); e.Grow(1); Assert.Equal(80f, e.Size); e.Grow(-1); Assert.Equal(64f, e.Size); e.Grow(-9); Assert.Equal(LevelEditor.LeastSize, e.Size);
            e.Grow(100); Assert.Equal(LevelBlueprint.MaxSize, e.Size); Assert.Equal(LevelBlueprint.MaxSize, Again(e).Size);
            e.Place(Piece("block 2x2"), 10f, 3f, 70f); e.Grow(-100); Assert.Equal(80f, e.Size);                                        // 前后也算：71 米进到 80
            var p = e.Place(Piece("platform"), 10f, 3f, 10f); e.MoveEnd(p.Id, 10f, 3f, 100f); e.Grow(100); e.Grow(-100); Assert.Equal(112f, e.Size);   // 另一头也算
            var side = new LevelEditor(); side.Place(Piece("block 2x2"), 90f, 3f); side.Grow(100); side.Grow(-100); Assert.Equal(96f, side.Size); // 横版只看左右
            foreach (var (from, by, to) in new[] { (40f, 1, 48f), (40f, -1, 32f), (72f, -1, 64f), (72f, 1, 80f) }) { var o = Box(from); o.Grow(by); Assert.Equal(to, o.Size); }   // 不在格子上的先进到格子上
            var over = Box(32f); over.Place(Piece("block 2x2"), 50f, 3f, 10f); over.Grow(-1); Assert.Equal(32f, over.Size);           // 已经出了边：缩小不会反而变大
            // 房间比场地大：检查说伸出去了；场地加大、挪进来就行
            var r = Box(); r.Place(Piece("floor 8x2"), 10f, 3f, 10f); r.Place(Piece("START"), 8f, 5f, 10f); r.Place(Piece("GOAL"), 12f, 5f, 10f); var room = r.Place(Piece("room 24x10"), 60f, 8f, 60f);
            Assert.Contains(r.Problems(), t => t.Contains("reaches outside the level")); r.Grow(1); Assert.Empty(r.Problems());
        }

        [Fact]
        public void TheOtherEndMayStandOnAnotherFloorInAnotherRoomAndLinksSayWhichRoom()
        {
            var e = Box(96f); foreach (float x in new[] { 16f, 60f }) { e.Place(Piece("floor 8x2"), x, 1f, 16f); e.Place(Piece("room 24x10"), x, 6f, 16f); }
            e.Place(Piece("floor 8x2"), 60f, 7f, 16f);   // 第二个房间的二层，顶面 8 米
            var tp = e.Put(e.Held(Piece("teleporter"), new Vec3(16f, 2.1f, 16f), 0f, 0f)); Assert.True(e.AsksForEnd(tp));
            float rest = float.NaN; Vec3 at; var held = e.HeldEnd(tp.Id, new Vec3(20f, 2.1f, 16f), false);
            Assert.True(e.Tapped(new Vec3(61f, 40f, 15f), new Vec3(0f, -1f, 0f), held, 2.1f, out at, ref rest)); e.PutEnd(e.HeldEnd(tp.Id, at, false));
            Assert.Equal((61f, 15f), (tp.PosB.X, tp.PosB.Z)); Assert.Equal(8f, tp.PosB.Y, 3); Assert.Equal(16f, tp.Pos.X); Assert.Equal(2f, tp.Pos.Y, 3);
            int a, b; Assert.True(e.TeleportAcross(tp, out a, out b)); Assert.Equal((0, 1), (a, b));
            // 连线：先点哪头都行；跨房间写对面在哪个房间
            var plate = e.Place(Piece("plate (stays)"), 14f, 2.07f, 14f); var door = e.Place(Piece("door"), 60f, 9.75f, 18f); var near = e.Place(Piece("switch"), 58f, 9f, 14f);
            Assert.Null(e.Link(door.Id, plate.Id)); Assert.Null(e.Link(near.Id, door.Id)); Assert.Equal(new[] { plate.Id, near.Id }, door.Inputs);
            var cross = Assert.Single(e.CrossRoomLinks(plate.Id)); Assert.Equal((door.Id, 1, false), (cross.Other, cross.Room, cross.From)); Assert.Equal("room-1_1", e.LinkNames()[plate.Id]); Assert.Equal("room-2_1", e.LinkNames()[near.Id]);
            Assert.Contains(LevelSetting.All, LevelEditor.SettingsOf(door, false)); e.Adjust(door.Id, LevelSetting.All, 1);
            var back = Again(e); var d = back.Items.Single(i => i.Kind == EditKind.Door); Assert.Equal(2, d.Inputs.Count); Assert.True(d.All); Assert.Equal(8f, back.Items.Single(i => i.Kind == EditKind.Teleporter).PosB.Y, 3);
        }
    }
}
