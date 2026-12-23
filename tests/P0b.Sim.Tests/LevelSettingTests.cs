// 拼装台上横版关卡的机关（STN-R135 第 3 步）：连线先点哪头都行、连不上说为什么；两头的东西单独挪一头；每一件能改哪些设置、改到哪为止；旁观的人认得出选中的是哪一件、编号数得一样。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class LevelSettingTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        static LevelEditor Again(LevelEditor e) { return LevelEditor.FromBlueprint(LevelBlueprint.Parse(e.ToBlueprint().ToText())); }

        [Fact]
        public void PartsAreLinkedWhicheverEndIsTappedFirst()
        {
            var e = new LevelEditor(); var sw = e.Place(Piece("switch"), 10f, 5f); var door = e.Place(Piece("door"), 20f, 5f); var other = e.Place(Piece("door"), 24f, 5f);
            Assert.Null(e.Link(sw.Id, door.Id)); Assert.Equal(new[] { sw.Id }, door.Inputs.ToArray());
            Assert.Null(e.Link(other.Id, sw.Id)); Assert.Equal(new[] { sw.Id }, other.Inputs.ToArray()); Assert.Empty(sw.Inputs);
            Assert.Equal(LevelEditor.AlreadyLinked, e.Link(sw.Id, door.Id)); Assert.Equal(LevelEditor.AlreadyLinked, e.Link(door.Id, sw.Id)); Assert.Single(door.Inputs);
            // 两头都行的（线路接线路）：先点的控制后点的
            var r1 = e.Place(Piece("relay"), 12f, 8f); var r2 = e.Place(Piece("relay"), 14f, 8f);
            Assert.Null(e.Link(r1.Id, r2.Id)); Assert.Equal(new[] { r1.Id }, r2.Inputs.ToArray()); Assert.Empty(r1.Inputs);
        }

        [Fact]
        public void WhatCannotBeLinkedSaysWhyAndChangesNothing()
        {
            var e = new LevelEditor(); var sw = e.Place(Piece("switch"), 10f, 5f); var sw2 = e.Place(Piece("switch"), 12f, 5f); var key = e.Place(Piece("key"), 14f, 5f);
            var platform = e.Place(Piece("platform"), 20f, 5f); var floor = e.Place(Piece("floor 8x2"), 30f, 3f); var broken = e.Place(Piece("breakable wall"), 40f, 5f);
            string before = e.ToBlueprint().ToText();
            Assert.Contains("is not controlled", e.Link(sw.Id, sw2.Id)); Assert.Contains("is not controlled", e.Link(sw.Id, floor.Id)); Assert.Contains("gives no on/off", e.Link(platform.Id, floor.Id));
            Assert.Contains("only opens doors", e.Link(key.Id, platform.Id)); Assert.Contains("only opens doors", e.Link(platform.Id, key.Id));
            Assert.Contains("cannot read itself", e.Link(sw.Id, sw.Id)); Assert.Equal("nothing there", e.Link(sw.Id, 999));
            Assert.Contains("blasts break", e.Link(sw.Id, broken.Id));   // 炸得开的墙连了也通不过检查：一开始就说
            Assert.Equal(before, e.ToBlueprint().ToText());
            Assert.True(LevelEditor.Links(sw)); Assert.True(LevelEditor.Links(platform)); Assert.False(LevelEditor.Links(floor)); Assert.False(LevelEditor.Links(broken));
        }

        [Fact]
        public void EitherEndOfATwoEndedPartMovesAloneAndLinesUp()
        {
            var e = new LevelEditor(); var p = e.Place(Piece("platform"), 10f, 5f); Assert.True(e.AsksForEnd(p));
            string before = e.ToBlueprint().ToText();
            var far = e.HeldEnd(p.Id, 20f, 9f, false);
            Assert.Equal(before, e.ToBlueprint().ToText());   // 还没定下来
            Assert.Equal(10f, far.Pos.X, 3); Assert.Equal(20f, far.PosB.X, 3); Assert.Equal(9f, far.PosB.Y, 3);
            e.PutEnd(far); Assert.Equal(10f, p.Pos.X, 3); Assert.Equal(20f, p.PosB.X, 3); Assert.Equal(9f, p.PosB.Y, 3);
            e.PutEnd(e.HeldEnd(p.Id, 12f, 6f, true)); Assert.Equal(12f, p.Pos.X, 3); Assert.Equal(6f, p.Pos.Y, 3); Assert.Equal(20f, p.PosB.X, 3); Assert.Equal(9f, p.PosB.Y, 3);   // 只挪这一头
            // 差一点就横平竖直：对平
            var flat = e.HeldEnd(p.Id, 30f, 6.2f, false); Assert.Equal(6f, flat.PosB.Y, 3); Assert.Equal(30f, flat.PosB.X, 3);
            var up = e.HeldEnd(p.Id, 12.2f, 15f, false); Assert.Equal(12f, up.PosB.X, 3); Assert.Equal(15f, up.PosB.Y, 3);
            Assert.Equal(6.5f, e.HeldEnd(p.Id, 30f, 6.5f, false).PosB.Y, 3);
            // 位置记在底边的（巡逻守卫、传送装置）：手在身体中间，另一头也站在地上
            e.Place(Piece("floor 8x2"), 40f, 3f); var g = e.Place(Piece("guard patrol (melee)"), 38f, 4.9f); Assert.Equal(4f, g.Pos.Y, 3);
            e.PutEnd(e.HeldEnd(g.Id, 42f, 5f, false)); Assert.Equal(4f, g.PosB.Y, 3); Assert.Equal(42f, g.PosB.X, 3);
            var air = e.Place(Piece("guard patrol (melee)"), 20f, 30f); Assert.Equal(air.Pos.Y, e.HeldEnd(air.Id, 26f, air.CentreY + 0.2f, false).PosB.Y, 3);   // 悬空的也对平：比的是身体中间
            Assert.Null(e.HeldEnd(e.Place(Piece("door"), 50f, 5f).Id, 1f, 1f, false)); Assert.Null(e.HeldEnd(999, 1f, 1f, false));
        }

        [Fact]
        public void WaterJoinedToOtherWaterKeepsRisingTogether()
        {
            var e = new LevelEditor(); var a = e.Place(Piece("water 2x2"), 10f, 5f); Assert.True(e.AsksForEnd(a));
            var b = e.Place(Piece("water 2x2"), 12f, 5f); Assert.False(e.AsksForEnd(b));
            e.PutEnd(e.HeldEnd(b.Id, 12f, 9f, false)); Assert.Equal(12f, b.PosB.X, 3); Assert.Equal(9f, b.PosB.Y, 3); Assert.Equal(10f, a.PosB.X, 3); Assert.Equal(9f, a.PosB.Y, 3);   // 挪的是后放的那块：整片照它
            e.Adjust(b.Id, LevelSetting.Sec, 2); Assert.Equal(9f, b.Sec); Assert.Equal(9f, a.Sec);
        }

        [Fact]
        public void OnlySettingsThatDoSomethingAreOffered()
        {
            var e = new LevelEditor(); Func<string, EditItem> put = n => e.Place(Piece(n), 5f + 4f * e.Items.Count, 6f);
            Action<EditItem, LevelSetting[]> has = (it, want) => Assert.Equal(want, LevelEditor.SettingsOf(it).ToArray());
            var plate = put("plate (hold)"); has(plate, new[] { LevelSetting.Latch, LevelSetting.People });
            e.Adjust(plate.Id, LevelSetting.Latch, 1); Assert.True(plate.Latch); has(plate, new[] { LevelSetting.Latch });
            has(put("plate (countdown)"), new[] { LevelSetting.Latch, LevelSetting.Sec }); has(put("floor 8x2"), new LevelSetting[0]);
            has(put("sensor"), new[] { LevelSetting.Who }); has(put("mirror"), new[] { LevelSetting.RollOn }); has(put("room 24x10"), new[] { LevelSetting.Wide, LevelSetting.Tall });
            has(put("teleporter"), new[] { LevelSetting.Return });
            foreach (string n in new[] { "bounce pad", "wind (fan)", "rail (slide)", "swing point", "low gravity" }) has(put(n), new[] { LevelSetting.Power });
            var timer = put("timer"); has(timer, new[] { LevelSetting.OnSec, LevelSetting.OffSec });   // 没连线：自己循环
            var p = put("platform"); has(p, new[] { LevelSetting.Sec });
            Assert.Null(e.Link(plate.Id, timer.Id)); has(timer, new[] { LevelSetting.Sec, LevelSetting.Invert });
            Assert.Null(e.Link(plate.Id, p.Id)); has(p, new[] { LevelSetting.Sec, LevelSetting.Return, LevelSetting.Invert });
            Assert.Null(e.Link(timer.Id, p.Id)); has(p, new[] { LevelSetting.Sec, LevelSetting.Return, LevelSetting.All, LevelSetting.Invert });
            // 列出来的没有一样是按了没反应的；没列出来的按了不动
            foreach (var it in e.Items.ToArray())
                foreach (LevelSetting s in Enum.GetValues(typeof(LevelSetting)))
                {
                    bool offered = LevelEditor.SettingsOf(it).Contains(s); string was = e.ToBlueprint().ToText();
                    e.Adjust(it.Id, s, 1); Assert.True(offered == (was != e.ToBlueprint().ToText()), it.Kind + " " + s);
                }
        }

        [Fact]
        public void SettingsStopAtTheirLimitsAndSurviveSaving()
        {
            var e = new LevelEditor(); Func<string, EditItem> put = n => e.Place(Piece(n), 5f + 4f * e.Items.Count, 6f);
            var checks = new List<Tuple<EditItem, LevelSetting, Func<EditItem, float>, float, float, float>>();
            Action<string, LevelSetting, Func<EditItem, float>, float, float, float> add = (n, s, get, step, lo, hi) => checks.Add(Tuple.Create(put(n), s, get, step, lo, hi));
            add("plate (hold)", LevelSetting.People, i => i.People, 1f, 0f, 4f); add("platform", LevelSetting.Sec, i => i.Sec, 0.5f, 1f, 60f);
            add("bounce pad", LevelSetting.Power, i => i.Power, 0.5f, 1f, 30f); add("swing point", LevelSetting.Power, i => i.Power, 0.5f, 1.5f, 12f); add("low gravity", LevelSetting.Power, i => i.Power, 0.1f, 0.1f, 3f);
            foreach (var c in checks)
            {
                float was = c.Item3(c.Item1); e.Adjust(c.Item1.Id, c.Item2, 1); Assert.Equal(was + c.Item4, c.Item3(c.Item1), 3);
                e.Adjust(c.Item1.Id, c.Item2, -1); Assert.Equal(was, c.Item3(c.Item1), 3);
                for (int k = 0; k < 200; k++) e.Adjust(c.Item1.Id, c.Item2, 1); Assert.Equal(c.Item6, c.Item3(c.Item1), 3);
                for (int k = 0; k < 200; k++) e.Adjust(c.Item1.Id, c.Item2, -1); Assert.Equal(c.Item5, c.Item3(c.Item1), 3);
            }
            var down = put("gravity (upside down)"); for (int k = 0; k < 40; k++) e.Adjust(down.Id, LevelSetting.Power, -1); Assert.Equal(-0.1f, down.Power, 3);   // 倒着的不会变成 0、也不会正过来
            e.Adjust(down.Id, LevelSetting.Power, 4); Assert.Equal(-0.5f, down.Power, 3);
            var mirror = put("mirror"); e.Adjust(mirror.Id, LevelSetting.RollOn, 1); Assert.Equal(-40f, mirror.RollOn); e.Adjust(mirror.Id, LevelSetting.RollOn, 9); Assert.Equal(5f, mirror.RollOn); Assert.Equal(45f, mirror.Roll);
            var sensor = put("sensor"); foreach (var who in new[] { SensorWho.Hostiles, SensorWho.Anyone, SensorWho.Players }) { e.Adjust(sensor.Id, LevelSetting.Who, 1); Assert.Equal(who, sensor.Who); }
            var room = put("room 24x10"); e.Adjust(room.Id, LevelSetting.Wide, 1); e.Adjust(room.Id, LevelSetting.Tall, -1); Assert.Equal(13f, room.HalfX); Assert.Equal(4f, room.HalfY);
            e.Adjust(sensor.Id, LevelSetting.Who, 1); var back = Again(e);
            Assert.Equal(SensorWho.Hostiles, back.Items.Single(i => i.Kind == EditKind.Sensor).Who); Assert.Equal(5f, back.Items.Single(i => i.Kind == EditKind.Mirror).RollOn, 3); Assert.Equal(13f, back.Items.Single(i => i.Kind == EditKind.Room).HalfX, 3);
        }

        [Fact]
        public void ATimerThatReadsNothingCanBeSetToCycle()
        {
            var e = new LevelEditor { Name = "timer" }; e.Place(Piece("floor 8x2"), 10f, 3f); e.Place(Piece("START"), 8f, 5f); e.Place(Piece("GOAL"), 12f, 5f);
            var t = e.Place(Piece("timer"), 10f, 8f); Assert.Contains("needs an on time and an off time", string.Join(";", e.Problems()));
            e.Adjust(t.Id, LevelSetting.OnSec, 1); e.Adjust(t.Id, LevelSetting.OffSec, 1); Assert.Equal(1f, t.OnSec); Assert.Equal(1f, t.OffSec); Assert.Empty(e.Problems());
        }

        [Fact]
        public void AWatcherFindsThePickedPieceAndCountsTheSameNumbers()
        {
            // 摆的先后和从左到右不一样；看的人是从文本读回来的，编号（Id）全不同
            var e = new LevelEditor(); var right = e.Place(Piece("switch"), 30f, 5f); var left = e.Place(Piece("plate (hold)"), 10f, 5f); var door = e.Place(Piece("door"), 20f, 5f); var over = e.Place(Piece("relay"), 30f, 9f);
            var room = e.Place(Piece("room 24x10"), 40f, 6f);
            foreach (var s in new[] { right, left, over }) Assert.Null(e.Link(s.Id, door.Id));
            Assert.Equal(new[] { 1, 2, 3 }, new[] { left, right, over }.Select(i => e.LinkNumbers()[i.Id]).ToArray());
            // 同一个房间里后摆的在左边：它是第一个
            var late = e.Place(Piece("switch"), 29f, 5f); Assert.Null(e.Link(late.Id, door.Id)); Assert.Equal("room-1_1", e.LinkNames()[late.Id]); Assert.Equal("room-1_2", e.LinkNames()[right.Id]);
            var w = Again(e);
            foreach (var it in e.Items)
            {
                var h = LevelEditor.HoldOf(it, true); Assert.True(h.Ok); var seen = w.PickedBy(h);
                Assert.NotNull(seen); Assert.Equal(it.Kind, seen.Kind); Assert.Equal(it.Pos.X, seen.Pos.X, 3);
                int a, b; Assert.Equal(e.LinkNumbers().TryGetValue(it.Id, out a), w.LinkNumbers().TryGetValue(seen.Id, out b)); Assert.Equal(a, b);
                string na, nb; e.LinkNames().TryGetValue(it.Id, out na); w.LinkNames().TryGetValue(seen.Id, out nb); Assert.Equal(na, nb);
            }
            Assert.Null(w.PickedBy(LevelEditor.HoldOf(door, false)));   // 举着的不算选中
            var gone = LevelEditor.HoldOf(door, true); gone.At.X += 1f; Assert.Null(w.PickedBy(gone));
            // 改过大小的房间拿在手上：看的人看到的是房间、是改过的大小
            e.Adjust(room.Id, LevelSetting.Wide, 3); var held = w.HeldFrom(LevelEditor.HoldOf(e.Held(room.Id, 44f, 8f, 0f, true), false));
            Assert.Equal(EditKind.Room, held.Kind); Assert.Equal(15f, held.HalfX); Assert.Equal(44f, held.Pos.X, 3); Assert.Equal(8f, held.Pos.Y, 3);
            var p = e.Place(Piece("platform"), 10f, 12f); var end = w.HeldFrom(LevelEditor.HoldOf(e.HeldEnd(p.Id, 18f, 15f, false), false)); Assert.Equal(18f, end.PosB.X, 3); Assert.Equal(15f, end.PosB.Y, 3); Assert.Equal(10f, end.Pos.X, 3);
        }
    }
}
