// 拼装台上拼建筑（STN-R126；第二种，STN-R85.1）：和拼载具同一套举起、旋转、拼上（VehicleEditor.Hold.cs）、同一套消息和草稿（Assembly.cs、ArenaHost.Assembly.cs），
// 不一样的是：外墙、设施每一件都能放地上，武器、门、机关要粘；草稿带着挂的内部关卡和屋里的家具；一座最多 600 件、不限 48 米地块；手上那一件挪了不重发整份。
using System;
using System.Collections.Generic;
using StarStaker.Sim.Net;
using Xunit;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using At = StarStaker.Sim.Tests.AssemblyTests;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class AssemblyFortTests
    {
        static readonly int Wall = Piece("wall 8 m"), Energy = Piece("energy facility"), Command = Piece("command room"), Cannon = Piece("cannon"), Door = Piece("door 4 m"),
            Float = Piece("float component (lifts what it is glued to)"), Hinge = Piece("hinge (door, turns 90)"), Bar = Piece("bar");

        static BlueprintPart Hold(VehicleEditor e, int piece, Vec3 hand, bool fits, int target)
        {
            BlueprintPart pose; int t;
            Assert.Equal(fits, e.HeldPose(piece, hand, 0f, 0f, 0f, out pose, out t)); Assert.Equal(target, t);
            return pose;
        }

        [Fact]
        public void WallsAndFacilitiesGoOnTheGroundAnywhereAndTheRestMustStick()
        {
            var e = new VehicleEditor(true);
            // 第一件也放在手底下（不像载具总在正中）
            var w = Hold(e, Wall, new Vec3(10f, 1f, -6f), true, -1);
            Assert.Equal(10f, w.Pos.X, 3); Assert.Equal(3f, w.Pos.Y, 3); Assert.Equal(-6f, w.Pos.Z, 3);
            e.Parts.Add(w);
            // 离开 3 米以上：再放一件在地上；3 米以内（载具是 1.5 米）：接在墙头上，底面对齐
            Assert.Equal(-1, HeldTarget(e, Wall, new Vec3(14f + VehicleEditor.FortHoldSnap + 0.5f, 1f, -6f)));
            var next = Hold(e, Wall, new Vec3(14f + VehicleEditor.FortHoldSnap - 0.5f, 1f, -6f), true, 0);
            Assert.Equal(18f, next.Pos.X, 3); Assert.Equal(3f, next.Pos.Y, 3);
            // 火炮：手边没有建筑就拼不上；墙顶上可以
            Hold(e, Cannon, new Vec3(30f, 1f, 20f), false, -1);
            var gun = Hold(e, Cannon, new Vec3(10f, 7f, -6f), true, 0);
            Assert.Equal(6.25f, gun.Pos.Y, 3);
            e.Parts.Add(gun);
            // 炮上面什么都不粘：手贴着炮，设施还是粘在墙上，不粘炮
            Assert.Equal(0, HeldTarget(e, Cannon, new Vec3(10f, 7f, -6f)));
        }
        static int HeldTarget(VehicleEditor e, int piece, Vec3 hand) { BlueprintPart p; int t; e.HeldPose(piece, hand, 0f, 0f, 0f, out p, out t); return t; }

        [Fact]
        public void ADoorSticksToTheSideOfAWallAndAFloatComponentOnlyToAWall()
        {
            var e = new VehicleEditor(true);
            e.PlaceOnGround(Wall, 0f, 0f, 0f, 0f, 0f);
            // 手在墙顶上方：门照样粘在墙头侧面、立在地上，不插进墙里
            var d = Hold(e, Door, new Vec3(3.8f, 6.5f, 0f), true, 0);
            Assert.Equal(3f, d.Pos.Y, 3); Assert.True(Math.Abs(d.Pos.X) > 4f || Math.Abs(d.Pos.Z) > 1f, "door at " + d.Pos.X + ", " + d.Pos.Z);
            // 浮空组件：只粘外墙，不粘设施
            var f = new VehicleEditor(true);
            f.PlaceOnGround(Energy, 0f, 0f, 0f, 0f, 0f);
            Hold(f, Float, new Vec3(0f, 5f, 0f), false, -1);
            Hold(e, Float, new Vec3(0f, 7f, 0f), true, 0);
            // 机关上可以粘（墙粘在转动关节上跟着它动）
            e.Parts.Add(Hold(e, Hinge, new Vec3(0f, 6.5f, 0f), true, 0));
            Assert.Equal(1, HeldTarget(e, Wall, new Vec3(0f, 6.6f, 0f)));
        }

        /// <summary>一段墙、一座酒吧（摆着两件家具）、一座能源设施、一段离得远的墙；第一段墙挂着横版关卡。</summary>
        static AssemblyDraft Fort()
        {
            var e = new VehicleEditor(true); var d = new AssemblyDraft(AssemblyKind.Fort);
            Assert.Null(d.Add(0, e.OnGround(Wall, 0f, -20f, 0f, 0f, 0f)));
            Assert.Null(d.Add(1, e.OnGround(Bar, 0f, 0f, 0f, 0f, 0f)));
            Assert.Null(d.Add(2, e.OnGround(Energy, 12f, 0f, 0f, 0f, 0f)));
            Assert.Null(d.Add(3, e.OnGround(Wall, 60f, 30f, 0f, 0f, 0f)));   // 离中心 60 米：原来的 48 米地块外面
            Assert.Null(d.SetExtras("blueprint x 1\ninner 0 door side-test\nfurn 1 table 0.5 0 0\nfurn 1 chair -0.5 0 1"));
            return d;
        }

        [Fact]
        public void TheDraftKeepsInnerLevelsAndFurnitureAndTheyFollowTheirPart()
        {
            var d = Fort();
            Assert.Single(d.Inner); Assert.Equal(2, d.Furniture.Count);
            string text = d.ToText();
            var back = new AssemblyDraft(AssemblyKind.Fort); Assert.Null(back.Set(text)); Assert.Equal(text, back.ToText());
            // 拿掉最前面那段墙：它挂的关卡没了，酒吧的家具跟着酒吧往前挪一位
            string extras = d.ExtrasText(); var wall = d.Parts[0];
            Assert.Null(d.Remove(0));
            Assert.Empty(d.Inner); Assert.All(d.Furniture, f => Assert.Equal(0, f.Part));
            // 撤销：放回原来的位置，后面的编号挪回去；关卡整份换回来，和拿掉以前一字不差
            Assert.Null(d.Add(0, wall)); Assert.All(d.Furniture, f => Assert.Equal(1, f.Part));
            Assert.Null(d.SetExtras(extras)); Assert.Equal(text, d.ToText());
            // 拿掉酒吧：屋里的家具跟着没了
            Assert.Null(d.Remove(1)); Assert.Empty(d.Furniture); Assert.Single(d.Inner);
            // 编辑器里也带着（存成蓝图用它）
            var bp = Fort().Editor("f").ToBlueprint(); Assert.Single(bp.Inner); Assert.Equal(2, bp.Furniture.Length);
            // 清空：都没了
            d.Clear(); Assert.Empty(d.Parts); Assert.Empty(d.Inner); Assert.Empty(d.Furniture);
        }

        [Fact]
        public void BrokenExtrasAreRefusedAndChangeNothing()
        {
            var d = Fort(); string text = d.ToText();
            Assert.Contains("not a facility", d.SetExtras("blueprint x 1\nfurn 0 table 0 0 0"));   // 外墙里摆不了家具
            Assert.Contains("part 9", d.SetExtras("blueprint x 1\ninner 9 door side-test"));
            Assert.Contains("without parts", d.SetExtras(text));
            Assert.Contains("not a blueprint", d.SetExtras("nonsense"));
            Assert.Contains("too large", d.SetExtras("blueprint x 1\n" + new string(' ', AssemblyDraft.MaxTextChars)));
            Assert.Equal(text, d.ToText());
            // 载具没有这两样
            Assert.Contains("only buildings", new AssemblyDraft(AssemblyKind.Vehicle).SetExtras("blueprint x 1"));
            // 整份换也查
            Assert.NotNull(d.Set(text.Replace("furn 1 table", "furn 0 table"))); Assert.Equal(text, d.ToText());
        }

        [Fact]
        public void AFortDraftTakesFortPartsFarOutAndSixHundredOfThem()
        {
            var e = new VehicleEditor(true); var d = new AssemblyDraft(AssemblyKind.Fort);
            Assert.Equal(FortSpec.MaxParts, d.Limit); Assert.Equal(AssemblyDraft.MaxParts, new AssemblyDraft(AssemblyKind.Vehicle).Limit);
            Assert.Contains("parts library", d.Add(0, new VehicleEditor().OnGround(0, 0f, 0f, 0f, 0f, 0f)));   // 载具的方块不是建筑的零件
            Assert.Contains("too far", d.Add(0, e.OnGround(Wall, FortSpec.MaxHalf + 1f, 0f, 0f, 0f, 0f)));
            for (int k = 0; k < FortSpec.MaxParts; k++) Assert.Null(d.Add(k, e.OnGround(Wall, -80f + k % 20 * 8f, k / 20 * 4f, 0f, 0f, 0f)));
            Assert.Contains("at most 600", d.Add(0, d.Parts[0]));
            // 整份发给客户端一条消息装得下
            Assert.True(d.ToText().Length <= AssemblyDraft.MaxTextChars);
        }

        [Fact]
        public void BuildingsAreAssembledOnTheSamePadWithTheirOwnDraftAndTheWatcherSeesThem()
        {
            var room = At.Station(); var saved = new Dictionary<AssemblyKind, string>(); string stored = Fort().ToText();
            room.Host.DraftLoad = (who, kind) => kind == AssemblyKind.Fort ? stored : null;
            room.Host.DraftSave = (who, kind, text) => saved[kind] = text;
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            At.Put(room, a, At.Beside); At.Put(room, b, -20f); room.Run(0.1);
            // 先拼一件载具，再换成建筑：建筑的草稿是服务器存着的那一份，关卡、家具都在；旁观的人看到的一样
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            At.Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 0, new VehicleEditor().OnGround(0, 0f, 0f, 0f, 0f, 0f)));
            string car = saved[AssemblyKind.Vehicle];
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Fort));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Equal(AssemblyKind.Fort, a.Core.AsmDraft.Kind);
            Assert.Equal(stored, a.Core.AsmDraft.ToText()); Assert.Equal(stored, b.Core.AsmDraft.ToText());
            Assert.Equal(car, saved[AssemblyKind.Vehicle]);   // 载具的那一份没动
            // 家具整份换：存上、两边都看到
            At.Send(room, ida, a.Core.WriteAsmExtras(room.Buf, "blueprint x 1\nfurn 1 table 0 0 0"));
            Assert.Single(b.Core.AsmDraft.Furniture); Assert.Empty(b.Core.AsmDraft.Inner); Assert.Contains("furn 1 table", saved[AssemblyKind.Fort]);
            // 手上举着一段墙挪来挪去：旁观的人看得到，不重发整份（自己和旁观的都没收到新的一份），一条只有几十个字节，也不存
            int seqA = a.Core.AsmSeq, seqB = b.Core.AsmSeq; string before = saved[AssemblyKind.Fort];
            var held = new VehicleEditor(true).OnGround(Wall, 30f, 10f, 45f, 0f, 0f);
            At.Send(room, ida, a.Core.WriteAsmHold(room.Buf, true, held));
            Assert.True(b.Core.AsmDraft.Held); Assert.Equal(45f, b.Core.AsmDraft.HeldPart.Yaw); Assert.Equal(30f, b.Core.AsmDraft.HeldPart.Pos.X);
            Assert.Equal(seqA, a.Core.AsmSeq); Assert.Equal(seqB, b.Core.AsmSeq); Assert.Equal(before, saved[AssemblyKind.Fort]);
            var far = held; far.Pos.X = 10000f;   // 离台子太远的：看着的人当作他空着手（r614）
            At.Send(room, ida, a.Core.WriteAsmHold(room.Buf, true, far)); Assert.False(b.Core.AsmDraft.Held);
            At.Send(room, ida, a.Core.WriteAsmHold(room.Buf, true, held)); Assert.True(b.Core.AsmDraft.Held);
            At.Send(room, ida, a.Core.WriteAsmHold(room.Buf, false, held)); Assert.False(b.Core.AsmDraft.Held);
            // 拼着的时候绕到离台边 5 米（不拼了要 6 米）：照样能换一种，不用走回台边
            At.Put(room, a, AssemblyPad.Prop.HalfAlong + 5f); room.Run(0.1);
            // 换回载具：还是刚才那一件
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(AssemblyKind.Vehicle, b.Core.AsmDraft.Kind); Assert.Single(a.Core.AsmDraft.Parts);
        }

        [Fact]
        public void AFortOfSixHundredPartsGoesOverTheMatch()
        {
            var room = At.Station(); var d = new AssemblyDraft(AssemblyKind.Fort); var e = new VehicleEditor(true);
            for (int k = 0; k < FortSpec.MaxParts; k++) Assert.Null(d.Add(k, e.OnGround(k % 20 == 0 ? Bar : Wall, -80.25f + k % 20 * 8f, k / 20 * 6f, 45f, 0f, 0f)));
            var furn = new System.Text.StringBuilder("blueprint x 1\n");
            for (int k = 0; k < FortSpec.MaxParts; k += 20) for (int n = 0; n < 6; n++) furn.Append("furn ").Append(k).Append(" table 0.5 0.25 1\n");
            Assert.Null(d.SetExtras(furn.ToString()));
            room.Host.DraftLoad = (who, kind) => d.ToText();
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3); At.Put(room, a, At.Beside);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Fort));
            Assert.Equal(d.ToText(), a.Core.AsmDraft.ToText());
        }

        [Fact]
        public void WhatIsLargerThanThePadIsShrunkToFitItAndTheHandFollows()
        {
            var e = new VehicleEditor(true); var lab = AssemblyPad.Lab; const AssemblyKind fort = AssemblyKind.Fort;   // 台子半边 3 米
            Assert.Equal(AssemblySpot.FortScale, lab.Fit(fort, e.Parts).Scale);                                   // 建筑从一半大小起
            e.PlaceOnGround(Wall, 0f, 0f, 0f, 0f, 0f); Assert.Equal(0.5f, lab.Fit(fort, e.Parts).Scale, 5);        // 8 米长、6 米高：一半正好放得下
            e.PlaceOnGround(Wall, 40f, 0f, 0f, 0f, 0f);                                                          // 一共 48 米长：缩到正好占满、摆在正中
            var fit = lab.Fit(fort, e.Parts); Assert.Equal(lab.Half / 24f, fit.Scale, 5); Assert.Equal(20f, fit.Mid.X, 3); Assert.Equal(0f, fit.Mid.Z, 3);
            var tall = new VehicleEditor(true); tall.Parts.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, 21f, 0f), Half = new Vec3(4f, 3f, 1f) });
            Assert.Equal(lab.Half / 24f, lab.Fit(fort, tall.Parts).Scale, 5);                                    // 堆高了也缩
            var field = lab; field.Lab = false; Assert.Equal(1f, field.Fit(fort, e.Parts).Scale);                // 游历里按真的大小
            // 载具：放得下就是原大、不挪；拼出台子才缩、才摆正
            var car = new VehicleEditor(); car.PlaceOnGround(1, 1f, 0f, 0f, 0f, 0f);
            Assert.Equal(1f, lab.Fit(AssemblyKind.Vehicle, car.Parts).Scale); Assert.Equal(0f, lab.Fit(AssemblyKind.Vehicle, car.Parts).Mid.X);
            car.PlaceOnGround(1, 8f, 0f, 0f, 0f, 0f); Assert.Equal(lab.Half / 4.5f, lab.Fit(AssemblyKind.Vehicle, car.Parts).Scale, 5); Assert.Equal(4.5f, lab.Fit(AssemblyKind.Vehicle, car.Parts).Mid.X, 3);
            // 手：不偏的时候朝台子正中伸；缩小以后，伸同样远在拼的东西里走得更远
            var me = new Vec2(lab.Centre.X + 4f, lab.Centre.Z);
            var h = new AssemblyFit { Spot = lab, Scale = 1f }.Hand(me, 0f, 1f, 2f); Assert.Equal(3f, h.X, 4); Assert.Equal(2f, h.Y); Assert.Equal(0f, h.Z, 4);
            h = fit.Hand(me, 0f, 1f, 2f); Assert.Equal(44f, h.X, 3); Assert.Equal(2f, h.Y);
            // 反过来：要手到哪一点，就到哪一点（四面、台子外面都一样）
            foreach (var at in new[] { new Vec3(10f, 1f, 7f), new Vec3(-20f, 0f, -3f), new Vec3(0f, 5f, 26f) })
            {
                float swing, reach; fit.Aim(me, at, out swing, out reach);
                h = fit.Hand(me, swing, reach, at.Y);
                Assert.Equal(at.X, h.X, 2); Assert.Equal(at.Y, h.Y); Assert.Equal(at.Z, h.Z, 2);
            }
        }

        [Fact]
        public void OneMoreRunsStraightOnAndNothingIsBuriedInWhatIsThere()
        {
            // Unity 第二十八次查看：连按“再来一件”“拼上”，三段墙前后贴成一大块；现在一段接一段成一排、对齐中线（转过 45 度的也一样）
            foreach (float yaw in new[] { 0f, 45f, 90f })
            {
                var e = new VehicleEditor(true); BlueprintPart p; int t = -1;
                Assert.True(e.HeldPose(Wall, new Vec3(3.3f, 1f, -2.2f), yaw, 0f, 0f, out p, out t));
                for (int k = 0; k < 4; k++)
                {
                    var hand = e.NextHand(p, t); e.Parts.Add(p); var last = p;
                    Assert.True(e.HeldPose(Wall, hand, yaw, 0f, 0f, out p, out t)); Assert.Equal(k, t);
                    Vec3 d = p.Pos - last.Pos; Assert.Equal(8f, Math.Sqrt(d.X * d.X + d.Z * d.Z), 2); Assert.Equal(0f, d.Y, 3);
                    Assert.Equal(e.Parts[0].Pos.X + (k + 1) * d.X, p.Pos.X, 2); Assert.Equal(e.Parts[0].Pos.Z + (k + 1) * d.Z, p.Pos.Z, 2);   // 在一条直线上
                }
            }
            // 手偏了中线一点（在墙头外面）：照样对齐
            var w = new VehicleEditor(true); w.PlaceOnGround(Wall, 0f, 0f, 0f, 0f, 0f);
            Assert.Equal(0f, Hold(w, Wall, new Vec3(5f, 1f, 0.8f), true, 0).Pos.Z, 3);
            // 往上摞的，再来一件接着往上
            var up = Hold(w, Wall, new Vec3(0f, 6.5f, 0f), true, 0); Assert.Equal(9f, up.Pos.Y, 3); var next = w.NextHand(up, 0); Assert.Equal(12.5f, next.Y, 3);
            // 和已有的叠在一起：拼不上（原来零件数加一、看着却少一段）
            w.PlaceOnGround(Wall, 8f, 0f, 0f, 0f, 0f);
            Hold(w, Wall, new Vec3(4.6f, 2.9f, 0f), false, 0);
            Assert.True(w.Buried(w.Parts[1])); Assert.False(w.Buried(w.OnGround(Wall, 16f, 0f, 0f, 0f, 0f)));
        }

        [Fact]
        public void AFortBuiltOffToOneSideIsSavedAroundItsCentre()
        {
            var e = new VehicleEditor(true); e.PlaceOnGround(Wall, 40f, 10f, 0f, 0f, 0f); e.PlaceOnGround(Wall, 60f, 10f, 0f, 0f, 0f);
            e.Recentre();
            Assert.Equal(-10f, e.Parts[0].Pos.X, 3); Assert.Equal(10f, e.Parts[1].Pos.X, 3); Assert.Equal(0f, e.Parts[0].Pos.Z, 3); Assert.Equal(3f, e.Parts[0].Pos.Y, 3);
            var car = new VehicleEditor(); car.PlaceOnGround(0, 5f, 0f, 0f, 0f, 0f); car.Recentre(); Assert.Equal(5f, car.Parts[0].Pos.X);   // 载具存的时候本来就挪
        }

        [Fact]
        public void NothingSticksUnderAWallStandingOnTheGround()
        {
            // 手在墙里面、贴着地（刚拼上一段，手还在原处）：离得最近的是底面，但粘上去就沉到地下了——粘别的面
            var e = new VehicleEditor(true); e.PlaceOnGround(Wall, 0f, 0f, 0f, 0f, 0f);
            var p = Hold(e, Wall, new Vec3(0f, 0.2f, 0f), true, 0); Assert.True(p.Pos.Y - 3f > -1e-3f, "wall at " + p.Pos.Y);
            // 悬空的板底下照样能粘（空中堡垒）
            var f = new VehicleEditor(true); f.Parts.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, 20f, 0f), Half = new Vec3(4f, 0.5f, 4f) });
            Assert.True(Hold(f, Piece("wall post 2 m"), new Vec3(0f, 18.5f, 0f), true, 0).Pos.Y < 19f);
        }

        [Fact]
        public void APartIsFoundAgainInTheLibraryItCameFrom()
        {
            var e = new VehicleEditor(true);
            for (int k = 0; k < e.Pieces.Length; k++) Assert.Equal(k, VehicleEditor.PieceIndex(e.Pieces, e.OnGround(k, 0f, 0f, 45f, 0f, 0f)));
            Assert.Equal(-1, VehicleEditor.PieceIndex(VehicleEditor.Catalogue, e.OnGround(Wall, 0f, 0f, 0f, 0f, 0f)));
        }

        [Fact]
        public void InAVisitOnlyThoseTheServerNamesAssembleBuildings()
        {
            // STN-R126.2 起产区里能现场拼（LooseFortTests）；没有服务器说谁能建（单机、没有主人的产区）就谁也不能
            var room = At.Visit(); var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            At.Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Fort));
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("only the landlord", a.Core.AsmNote); Assert.Empty(room.Host.Loose);
        }

        [Fact]
        public void AFortressLargerThanTheBuiltInOneStandsOnGroundClearedForAllOfIt()
        {
            // STN-R126.1：搭得比 48 米大的那一座进 PvE：整平的地、清掉的残墙按它占的那一块，最远的那段墙也贴着地
            var e = new VehicleEditor(true) { Name = "wide" };
            e.PlaceOnGround(Energy, 0f, 0f, 0f, 0f, 0f); e.PlaceOnGround(Command, -10f, 8f, 0f, 0f, 0f);
            foreach (float s in new[] { -1f, 1f }) { e.PlaceOnGround(Wall, s * 90f, 0f, 0f, 0f, 0f); e.PlaceOnGround(Wall, 0f, s * 90f, 0f, 0f, 0f); }
            string name = Forts.Register(e.ToBlueprint(), MatchRuleSet.Create("pve-zone"));
            foreach (var land in new[] { Landform.Canyon, Landform.Ruins })
            {
                var s = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = land, TerrainSeed = 2, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } }));
                var t = s.Terrain;
                Assert.Equal(94f, t.FortHalf);
                for (float x = -94f; x <= 94f; x += 4f)
                    for (float z = -94f; z <= 94f; z += 4f)
                    {
                        Assert.Equal(t.FortBase, t.FieldHeight(t.FortCentre.X + x, t.FortCentre.Z + z), 3);
                        Assert.Equal(0, t.Kind((int)(t.FortCentre.X + x), (int)(t.FortCentre.Z + z)));
                    }
                s.Step();
            }
        }
    }
}
