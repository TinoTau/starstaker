// 拼装台上的横版关卡（STN-R85.1 第三种，STN-R135）：草稿整份换、存取一字不差、搭一半也收、箱庭和太大的不收；旁观的人看得到关卡和手上那一件；只在蓝图试验场拼。
// 产区里拼的时候带上自己仓库还剩多少（STN-R135）。
using System;
using System.Collections.Generic;
using StarStaker.Sim.Net;
using Xunit;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using At = StarStaker.Sim.Tests.AssemblyTests;

namespace StarStaker.Sim.Tests
{
    public class AssemblyLevelTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>搭了一半的：一块地、一块板连着一扇门，没有起点、终点；名字里有空格。</summary>
        static LevelEditor Half()
        {
            var ed = new LevelEditor { Name = "my first level" };
            ed.Place(Piece("floor 8x2"), 10f, 3f);
            var door = ed.Place(Piece("door"), 12f, 5.75f); var plate = ed.Place(Piece("plate (stays)"), 9f, 4.07f);
            Assert.Null(ed.Connect(plate.Id, door.Id));
            return ed;
        }

        [Fact]
        public void ALevelDraftIsReplacedAsAWholeAndReadsBackWordForWord()
        {
            var d = new AssemblyDraft(AssemblyKind.Level);
            Assert.True(d.Level.Side); Assert.Empty(d.Level.Solids);   // 新的一份是空的横版
            string text = Half().ToBlueprint().ToText();
            Assert.Null(d.Set(text)); Assert.Equal(text, d.ToText()); Assert.Equal("my first level", d.Level.Name);
            var again = new AssemblyDraft(AssemblyKind.Level);
            Assert.Null(again.Set(d.ToText())); Assert.Equal(text, again.ToText());
            foreach (var bp in new[] { Levels.SideTest(), Levels.PuzzleTest(), Levels.LiftTest(), Levels.Showcase() })   // “打开存过的”里那四张样子
                { Assert.Null(again.Set(bp.ToText())); Assert.Equal(bp.ToText(), again.ToText()); }
            // 零件那几步对关卡不作数
            Assert.Contains("as a whole", d.Add(0, new VehicleEditor().OnGround(0, 0f, 0f, 0f, 0f, 0f)));
            Assert.NotNull(d.Remove(0)); Assert.Contains("only buildings", d.SetExtras("blueprint x 1"));
            Assert.Equal(text, d.ToText());
            d.Clear(); Assert.Empty(d.Level.Solids); Assert.True(d.Level.NoStart);
            Assert.Null(new AssemblyDraft(AssemblyKind.Fort).Level);
        }

        [Fact]
        public void WhatIsNotASideLevelIsRefusedAndChangesNothing()
        {
            var d = new AssemblyDraft(AssemblyKind.Level); string text = Half().ToBlueprint().ToText(); d.Set(text);
            Assert.Equal(AssemblyDraft.NotSide, d.Set(Levels.BoxTest().ToText()));
            Assert.Contains("not a level", d.Set("nonsense"));
            Assert.Contains("not a level", d.Set(text.Replace("my first level 1 ", "my first level 99999999999 ")));   // 数太大
            Assert.Contains("too large", d.Set(text + new string('\n', AssemblyDraft.MaxTextChars)));
            Assert.Contains("too large", d.Set(null));
            var many = new LevelEditor { Name = "many" };
            for (int i = 0; i <= LevelBlueprint.MaxSolids; i++) many.Place(Piece("block 1x1"), 2f + i % 50, 1f + i / 50);
            Assert.Contains("at most 400 blocks", d.Set(many.ToBlueprint().ToText()));
            many.Remove(many.Items[0].Id); Assert.Null(new AssemblyDraft(AssemblyKind.Level).Set(many.ToBlueprint().ToText()));   // 正好 400 块：收
            Assert.Equal(text, d.ToText());
        }

        [Fact]
        public void ALevelWhoseDoorPointsAtNoBlockIsRefused()
        {
            string text = Half().ToBlueprint().ToText(); Assert.Contains(" solid=", text);
            string broken = System.Text.RegularExpressions.Regex.Replace(text, @"solid=[0-9]+", "solid=77");
            Assert.NotEqual(text, broken);
            Assert.Contains("do not fit together", new AssemblyDraft(AssemblyKind.Level).Set(broken));
        }

        [Fact]
        public void ALevelOnThePadIsSavedPerKindAndSeenByOthersWithThePieceInTheHand()
        {
            var room = At.Station();
            var saved = new Dictionary<AssemblyKind, string>();
            room.Host.DraftSave = (who, kind, t) => saved[kind] = t;
            room.Host.DraftLoad = (who, kind) => kind == AssemblyKind.Level ? Levels.SideTest().ToText() : null;
            room.Host.WarehouseStock = who => throw new InvalidOperationException("nobody asks at the proving ground");
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            At.Put(room, a, At.Beside, levels: true); At.Put(room, b, -At.Beside - 3f, levels: true); room.Run(0.1);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Level));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Equal(Proto.AsmWatch, b.Core.AsmMode);
            foreach (var c in new[] { a, b }) { Assert.Equal(AssemblyKind.Level, c.Core.AsmDraft.Kind); Assert.Equal(Levels.SideTest().ToText(), c.Core.AsmDraft.ToText()); }   // 存着的那一份接着拼
            string text = Half().ToBlueprint().ToText();
            At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, text));
            Assert.Equal(text, a.Core.AsmDraft.ToText()); Assert.Equal(text, b.Core.AsmDraft.ToText()); Assert.Equal(text, saved[AssemblyKind.Level]);
            Assert.Equal(text, new LevelEditorText(b.Core.AsmDraft.Level).Text);   // 看的人打得开
            // 手上举着一块平台：看的人看得到，不存；自己的不回发
            var h = new LevelHold { Piece = Piece("platform"), At = new Vec2(12f, 6f), End = new Vec2(16f, 7f), Roll = 5f }; int seq = b.Core.AsmSeq;
            At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h));
            Assert.True(b.Core.AsmDraft.Held); Assert.True(h.Same(b.Core.AsmDraft.HeldLevel)); Assert.Equal(seq, b.Core.AsmSeq); Assert.Equal(text, saved[AssemblyKind.Level]);
            h.Roll = 10f; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.Equal(10f, b.Core.AsmDraft.HeldLevel.Roll);   // 原地只转了 5 度也发
            // 空着手、选中一件：看的人在自己那一份里认得出是哪一件，线和白边画得出来；改过大小的房间照改过的画
            h.Half = new Vec2(1.5f, 0.2f); h.Picked = true; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h));
            Assert.True(b.Core.AsmDraft.HeldLevel.Picked); Assert.Equal(1.5f, b.Core.AsmDraft.HeldLevel.Half.X); Assert.Equal(0.2f, b.Core.AsmDraft.HeldLevel.Half.Z);
            h.Picked = false; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.False(b.Core.AsmDraft.HeldLevel.Picked);
            h.Half.X = -1f; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.False(b.Core.AsmDraft.Held);
            h.Half.X = 2f; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.True(b.Core.AsmDraft.Held);
            h.Half.X = 3f; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.Equal(3f, b.Core.AsmDraft.HeldLevel.Half.X);   // 只改了大小也发
            // 后来的人一进来也看得到手上那一件
            var late = room.Connect("guest:late-0000000001", out int idl); room.Run(0.3); At.Put(room, late, -At.Beside - 4f, levels: true); room.Run(0.2);
            Assert.Equal(Proto.AsmWatch, late.Core.AsmMode); Assert.True(h.Same(late.Core.AsmDraft.HeldLevel));
            // 不是目录里的：看的人看到的是空着手
            h.Piece = LevelEditor.Catalogue.Length; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h));
            Assert.False(b.Core.AsmDraft.Held);
            h.Piece = 0; h.Roll = float.NaN; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.False(b.Core.AsmDraft.Held);
            // 箱庭：不收，说为什么，台子上的没变
            At.Send(room, ida, a.Core.WriteAsmSet(room.Buf, Levels.BoxTest().ToText()));
            Assert.Equal(AssemblyDraft.NotSide, a.Core.AsmNote); Assert.Equal(text, a.Core.AsmDraft.ToText()); Assert.Equal(text, saved[AssemblyKind.Level]);
            // 走到蓝图试验场换成载具、再走回来：各有各的
            At.Put(room, a, At.Beside); At.Put(room, b, -At.Beside - 3f); room.Run(0.2);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle)); Assert.Null(b.Core.AsmDraft.Level);
            h.Roll = 0f; At.Send(room, ida, a.Core.WriteAsmHoldLevel(room.Buf, true, h)); Assert.False(b.Core.AsmDraft.Held);   // 拼载具时发来关卡的件：当作空着手
            At.Put(room, a, At.Beside, levels: true); room.Run(0.2); At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Level)); Assert.Equal(text, a.Core.AsmDraft.ToText());
            Assert.Empty(a.Core.AsmStock); Assert.Equal(0, room.Host.CallsFailed);
        }
        sealed class LevelEditorText { public readonly string Text; public LevelEditorText(LevelBlueprint bp) { Text = LevelEditor.FromBlueprint(bp).ToBlueprint().ToText(); } }

        // STN-R145：关卡只在安保测试房间拼，载具、建筑只在蓝图试验场拼；各看各的房间
        [Fact]
        public void LevelsAreBuiltInTheSecurityRoomAndVehiclesAndBuildingsAtTheProvingGrounds()
        {
            var room = At.Station(); var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); var c = room.Connect("guest:third-000000001", out int idc); room.Run(0.3);
            foreach (AssemblyKind kind in Enum.GetValues(typeof(AssemblyKind)))
            {
                bool level = AssemblyDraft.IsLevel(kind);
                At.Put(room, a, At.Beside, levels: !level); At.Put(room, b, -At.Beside - 3f, levels: level); At.Put(room, c, -At.Beside - 3f, levels: !level); room.Run(0.2);
                At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, kind));   // 走错了房间：不收，说该去哪
                Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("walk up to the assembly pad in the middle of the " + (level ? "inner-world security test room" : "blueprint proving ground"), a.Core.AsmNote);
                At.Put(room, a, At.Beside, levels: level); room.Run(0.2); At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, kind)); room.Run(0.2);
                Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Equal(kind, a.Core.AsmDraft.Kind); Assert.Equal(AssemblyPad.For(kind).Centre, a.Core.AsmAt.Centre);
                Assert.Equal(Proto.AsmWatch, b.Core.AsmMode); Assert.Equal(kind, b.Core.AsmDraft.Kind); Assert.Equal(Proto.AsmNone, c.Core.AsmMode);   // 同一间房的看得到，另一间的看不到
                // 拼着的时候换成另一间房的那几种：不收，手上这一份还在拼
                At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, level ? AssemblyKind.Vehicle : AssemblyKind.Level)); Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Equal(kind, a.Core.AsmDraft.Kind);
                At.Send(room, ida, a.Core.WriteAsmClose(room.Buf));
            }
            Assert.Equal(0, room.Host.CallsFailed);
        }

        [Fact]
        public void InAZoneLevelsAreNotAssembledAndTheWarehouseIsShownToTheBuilderOnly()
        {
            var room = At.Visit(); int[] stock = { 7, 0, 300000 };
            room.Host.WarehouseStock = who => { Assert.Equal(NetT.Me, who); return stock; };
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            At.Face(room.Host.Sim, a, At.Open(room.Host.Sim, 0f)); At.Face(room.Host.Sim, b, At.Open(room.Host.Sim, 8f)); room.Run(0.1);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Level));
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("only in the inner-world security test room", a.Core.AsmNote);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Equal(stock, a.Core.AsmStock);
            Assert.Equal(Proto.AsmWatch, b.Core.AsmMode); Assert.Empty(b.Core.AsmStock);
            stock = new[] { 6, 0, 300000 };   // 每一步都重发
            At.Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 0, new VehicleEditor().OnGround(0, 0f, 0f, 0f, 0f, 0f)));
            Assert.Equal(6, a.Core.AsmStock[0]);
            // 仓库读不出来：照样拼，只是不写
            room.Host.WarehouseStock = who => throw new InvalidOperationException("database is locked");
            At.Send(room, ida, a.Core.WriteAsmClear(room.Buf));
            Assert.Empty(a.Core.AsmDraft.Parts); Assert.Empty(a.Core.AsmStock); Assert.Equal(1, room.Host.CallsFailed);
        }
    }
}
