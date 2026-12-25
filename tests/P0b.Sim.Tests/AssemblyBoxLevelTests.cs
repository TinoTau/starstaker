// 拼装台上的箱庭关卡（STN-R142）第 1 步，数据和服务器：单独一种、单独一份草稿，和横版互不影响、互不收；星球、壳房间也收（STN-R151）；
// 手上那一件带前后位置、前后宽、水平朝向；旁观的人看得到、不写编号；方块的水平朝向存了再打开还在。
using System;
using System.Collections.Generic;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using At = StarStaker.Sim.Tests.AssemblyTests;

namespace StarStaker.Sim.Tests
{
    public class AssemblyBoxLevelTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>搭了一半的箱庭：一块地、一块水平转了 45 度又歪了 5 度的地板、一块板连着二层的一扇门；没有起点、终点。</summary>
        static LevelEditor Half()
        {
            var ed = new LevelEditor { Name = "my first box", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 3f, 10f);
            var slope = ed.Place(Piece("floor 4x2"), 20f, 6f, 14f); slope.Yaw = 45f; slope.Roll = 5f;
            var door = ed.Place(Piece("door"), 12f, 9.75f, 12f); var plate = ed.Place(Piece("plate (stays)"), 9f, 4.07f, 8f);
            Assert.Null(ed.Connect(plate.Id, door.Id));
            return ed;
        }
        static string HalfText() { return Half().ToBlueprint().ToText(); }

        [Fact]
        public void ABoxDraftStartsAsAnEmptyBoxAndReadsBackWordForWord()
        {
            var d = new AssemblyDraft(AssemblyKind.BoxLevel);
            Assert.False(d.Level.Side); Assert.Empty(d.Level.Solids);
            foreach (string text in new[] { HalfText(), Levels.BoxTest().ToText(), Levels.RoomsTest().ToText() })
            {
                Assert.Null(d.Set(text)); Assert.Equal(text, d.ToText());
                var again = new AssemblyDraft(AssemblyKind.BoxLevel); Assert.Null(again.Set(d.ToText())); Assert.Equal(text, again.ToText());
                Assert.Equal(text, LevelEditor.FromBlueprint(d.Level).ToBlueprint().ToText());   // 用编辑器打开再写出来也一样
            }
            Assert.Contains("as a whole", d.Add(0, new VehicleEditor().OnGround(0, 0f, 0f, 0f, 0f, 0f)));
            d.Clear(); Assert.False(d.Level.Side); Assert.Empty(d.Level.Solids);   // 清空以后还是箱庭
        }

        [Fact]
        public void SideLevelsAndBoxLevelsAreKeptApartAndCurvedRoomsAreBoxes()
        {
            AssemblyDraft side = new AssemblyDraft(AssemblyKind.Level), box = new AssemblyDraft(AssemblyKind.BoxLevel);
            Assert.Null(side.Set(Levels.SideTest().ToText())); Assert.Null(box.Set(HalfText()));
            Assert.Equal(AssemblyDraft.NotSide, side.Set(HalfText())); Assert.Equal(AssemblyDraft.NotBox, box.Set(Levels.SideTest().ToText()));
            foreach (var f in new Func<LevelBlueprint>[] { TestLevels.CurvedRoomsTest, TestLevels.CurvedBlocksTest, Levels.CurvedMechsTest, Levels.PlanetsTest })
            {
                var curved = new AssemblyDraft(AssemblyKind.BoxLevel); string t = f().ToText(); Assert.Null(curved.Set(t)); Assert.Equal(t, curved.ToText());   // 有星球、有壳的：收，一字不差
                Assert.Equal(t, LevelEditor.FromBlueprint(curved.Level).ToBlueprint().ToText());
            }
            var one = new LevelEditor { Name = "shell", Side = false }; var room = one.Place(Piece("room 24x10"), 30f, 10f, 30f);
            Assert.Null(new AssemblyDraft(AssemblyKind.BoxLevel).Set(one.ToBlueprint().ToText()));   // 平的房间：收
            one.NextFloor(room.Id); one.NextFloor(room.Id); Assert.Null(new AssemblyDraft(AssemblyKind.BoxLevel).Set(one.ToBlueprint().ToText()));   // 换成壳：也收
            Assert.Contains("too large", box.Set(HalfText() + new string('\n', AssemblyDraft.MaxTextChars)));
            Assert.Equal(Levels.SideTest().ToText(), side.ToText()); Assert.Equal(HalfText(), box.ToText());   // 都没变
            LevelBlueprint level;   // 存自己的那一份也是同一道关
            Assert.Null(AssemblyDraft.ReadLevel(HalfText(), AssemblyKind.BoxLevel, out level)); Assert.NotNull(level);
            Assert.Equal(AssemblyDraft.NotSide, AssemblyDraft.ReadLevel(HalfText(), AssemblyKind.Level, out level)); Assert.Null(level);
        }

        [Fact]
        public void EveryKindIsStoredAtItsOwnPath()
        {
            Assert.Equal(AssemblyDraft.Kinds, Enum.GetValues(typeof(AssemblyKind)).Length);
            Assert.Equal(AssemblyDraft.Kinds, AssemblyDraft.Paths.Distinct().Count());
            Assert.Equal("/side-levels", AssemblyDraft.Paths[(int)AssemblyKind.Level]); Assert.Equal("/box-levels", AssemblyDraft.Paths[(int)AssemblyKind.BoxLevel]);
            Assert.Equal("/vehicles", AssemblyDraft.Paths[(int)AssemblyKind.Vehicle]); Assert.Equal("/forts", AssemblyDraft.Paths[(int)AssemblyKind.Fort]);
        }

        [Fact]
        public void ABoxLevelOnThePadHasItsOwnDraftAndIsSeenByOthersWithThePieceInTheHand()
        {
            var room = At.Station(); var saved = new Dictionary<AssemblyKind, string>();
            room.Host.DraftSave = (who, kind, t) => saved[kind] = t;
            room.Host.DraftLoad = (who, kind) => kind == AssemblyKind.Level ? Levels.SideTest().ToText() : kind == AssemblyKind.BoxLevel ? Levels.BoxTest().ToText() : null;
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            At.Put(room, a, At.Beside, levels: true); At.Put(room, b, -At.Beside - 3f, levels: true); room.Run(0.1);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.BoxLevel));
            foreach (var c in new[] { a, b }) { Assert.Equal(AssemblyKind.BoxLevel, c.Core.AsmDraft.Kind); Assert.Equal(Levels.BoxTest().ToText(), c.Core.AsmDraft.ToText()); }
            string text = HalfText();
            At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, text));
            Assert.Equal(text, b.Core.AsmDraft.ToText()); Assert.Equal(text, saved[AssemblyKind.BoxLevel]); Assert.False(saved.ContainsKey(AssemblyKind.Level));
            // 手上举着的：前后位置、前后宽、朝向，改了哪一样旁观的人都看得到；不存
            var h = new LevelHold { Piece = Piece("platform"), At = new Vec2(12f, 6f), End = new Vec2(16f, 7f), Half = new Vec2(1.5f, 0.2f), Roll = 5f, Depth = 9f, EndDepth = 11f, HalfDepth = 1.5f, Yaw = -45f };
            var steps = new List<LevelHold> { h }; h.Depth = 9.25f; steps.Add(h); h.EndDepth = 12f; steps.Add(h); h.HalfDepth = 2f; steps.Add(h); h.Yaw = -40f; steps.Add(h);
            foreach (var s in steps)
            {
                At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, s));
                var got = b.Core.AsmDraft.HeldLevel; Assert.True(b.Core.AsmDraft.Held);
                Assert.Equal((s.Depth, s.EndDepth, s.HalfDepth, s.Yaw, s.Roll), (got.Depth, got.EndDepth, got.HalfDepth, got.Yaw, got.Roll));
            }
            Assert.Equal(text, saved[AssemblyKind.BoxLevel]);
            foreach (float bad in new[] { float.NaN, -1f, LevelBlueprint.MaxSize + 1f }) { h.HalfDepth = bad; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.False(b.Core.AsmDraft.Held); }
            // 不是箱庭的：不收，说为什么，台子上的没变
            At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, Levels.SideTest().ToText())); Assert.Equal(AssemblyDraft.NotBox, a.Core.AsmNote);
            Assert.Equal(text, a.Core.AsmDraft.ToText()); Assert.Equal(text, saved[AssemblyKind.BoxLevel]);
            // 有星球、有壳的：收，旁观的人也看得到
            string planets = Levels.PlanetsTest().ToText(); At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, planets)); Assert.Equal(planets, b.Core.AsmDraft.ToText());
            At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, text));
            // 换成横版改一步、再换回来：各有各的
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Level)); Assert.Equal(Levels.SideTest().ToText(), b.Core.AsmDraft.ToText());
            At.Send(room, ida, a.Core.WriteAsmClear(room.Buf)); Assert.True(a.Core.AsmDraft.Level.Side); Assert.Equal(text, saved[AssemblyKind.BoxLevel]);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.BoxLevel)); Assert.Equal(text, a.Core.AsmDraft.ToText()); Assert.Equal(text, b.Core.AsmDraft.ToText());
            Assert.Equal(0, room.Host.CallsFailed);
        }

        [Fact]
        public void InAZoneBoxLevelsAreNotAssembledEither()
        {
            var room = At.Visit(); var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            At.Face(room.Host.Sim, a, At.Open(room.Host.Sim, 0f)); room.Run(0.1);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.BoxLevel));
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("only in the inner-world security test room", a.Core.AsmNote);
        }

        [Fact]
        public void ThePieceInTheHandIsRebuiltWithItsDepthAndAPickedOneIsFoundOnItsOwnFloorSpot()
        {
            var ed = Half(); var slope = ed.Items.Single(i => i.Yaw != 0f); slope.HalfZ = 3f;
            var seen = LevelEditor.FromBlueprint(ed.ToBlueprint()).HeldFrom(LevelEditor.HoldOf(slope, false));
            Assert.Equal((slope.Pos.X, slope.Pos.Y, slope.Pos.Z, 45f, 5f, 3f), (seen.Pos.X, seen.Pos.Y, seen.Pos.Z, seen.Yaw, seen.Roll, seen.HalfZ));
            var p = ed.Place(Piece("platform"), 30f, 5f, 20f); ed.MoveEnd(p.Id, 30f, 5f, 27f); Assert.Equal(27f, ed.HeldFrom(LevelEditor.HoldOf(p, false)).PosB.Z);
            // 同一种的两件，左右、高低一样，只差前后：认得出选中的是哪一件
            var near = ed.Place(Piece("switch"), 40f, 5f, 20f); var far = ed.Place(Piece("switch"), 40f, 5f, 30f);
            Assert.Same(far, ed.PickedBy(LevelEditor.HoldOf(far, true))); Assert.Same(near, ed.PickedBy(LevelEditor.HoldOf(near, true)));
            // 横版：前后不看，都在那个平面上
            var side = new LevelEditor(); var h = LevelEditor.HoldOf(side.Place(Piece("switch"), 9f, 5f), true); h.Depth = 0f; h.Yaw = 45f;
            Assert.NotNull(side.PickedBy(h)); Assert.Equal(side.PlaneZ, side.HeldFrom(h).Pos.Z); Assert.Equal(0f, side.HeldFrom(h).Yaw);
        }

        [Fact]
        public void OnlyWatchersOfABoxLevelSeeNoNumbers()
        {
            LevelEditor side = new LevelEditor(), box = new LevelEditor { Side = false };
            Assert.True(side.ShowsNumbers(true)); Assert.True(side.ShowsNumbers(false)); Assert.True(box.ShowsNumbers(true)); Assert.False(box.ShowsNumbers(false));
        }

        [Fact]
        public void ABlockKeepsTheWayItFacesWhenTheLevelIsOpened()
        {
            var bp = TestLevels.CurvedBlocksTest(); Assert.Equal(new[] { -45f, 45f }, bp.Solids.Select(s => s.Yaw).Where(y => y != 0f).OrderBy(y => y));   // “弯方块测试”：原来一打开就变正
            Assert.Equal(bp.Solids.Select(s => s.Yaw), LevelEditor.FromBlueprint(bp).ToBlueprint().Solids.Select(s => s.Yaw));
            var turned = LevelEditor.FromBlueprint(LevelBlueprint.Parse(HalfText())).Items.Single(i => i.Yaw != 0f); Assert.Equal(45f, turned.Yaw); Assert.Equal(5f, turned.Roll);
        }

        [Fact]
        public void ATurnedBlockLinesUpOnlyWhenItIsSquareToTheOthers()
        {
            var ed = new LevelEditor { Side = false }; ed.Place(Piece("floor 4x2"), 10f, 3f, 10f);   // 右边沿 x = 12，前边沿 z = 12
            var b = ed.Place(Piece("wall 1x4"), 30f, 4f, 10f);   // 左右半宽 0.5，前后半宽 1.5
            ed.Move(b.Id, 12.7f, 4f, 10f); Assert.Equal(12.5f, b.Pos.X, 3);
            b.Yaw = 45f; ed.Move(b.Id, 12.7f, 4f, 10f); Assert.Equal(12.7f, b.Pos.X, 3);   // 斜着的不吸
            b.Yaw = 90f; ed.Move(b.Id, 13.7f, 4f, 10f); Assert.Equal(13.5f, b.Pos.X, 3);   // 横过来：左右、前后的宽对调
            ed.Move(b.Id, 30f, 4f, 10f); var c = ed.Place(Piece("block 1x1"), 32.2f, 4f, 10f); Assert.Equal(32f, c.Pos.X, 3);   // 别的也照它横过来的边对齐
            b.Yaw = 45f; ed.Move(c.Id, 32.2f, 4f, 10f); Assert.Equal(32.2f, c.Pos.X, 3);
        }
    }
}
