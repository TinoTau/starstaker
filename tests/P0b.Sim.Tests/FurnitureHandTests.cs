// 拼装台上的家具（STN-R128）：在蓝图里是一件完整的零件——举起、转、放进屋里、整件拿走；吸格子、不重叠（垫子除外）；绑 AI 识别的物体只换外观、不多占地方；不是自己的物体要取下来。
using System;
using Xunit;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using At = StarStaker.Sim.Tests.AssemblyTests;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class FurnitureHandTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static float Scale { get { return R.Pve.Fort.Command.Scale; } }
        static int Kind(string word) { int k = Furnishings.IndexOfWord(word); Assert.True(k >= 0, word); return k; }
        const string Sofa = "00000000000000aa", Lamp = "00000000000000bb";

        /// <summary>能源设施、指挥室、一座转了 90 度的酒吧，酒吧顶上摞着一座健身房。</summary>
        static VehicleEditor Fort(out int command, out int bar, out int gym)
        {
            var e = new VehicleEditor(true) { Name = "f" };
            e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            command = e.PlaceOnGround(Piece("command room"), 0f, 14f, 0f, 0f, 0f);
            bar = e.PlaceOnGround(Piece("bar"), 6f, 0f, 90f, 0f, 0f);
            Vec3 hit, n; Assert.Equal(bar, e.Ray(new Vec3(6f, 20f, 0f), new Vec3(0f, -1f, 0f), out hit, out n));
            gym = e.Attach(Piece("gym"), bar, n, hit, 0f, 0f, 0f);
            return e;
        }

        FurnitureFit Hold(VehicleEditor e, string word, Vec3 hand, int turns, out Furnishing f) { return e.HeldFurniture(Kind(word), null, hand, turns, R.Pve.Fort.Command, out f); }

        [Fact]
        public void AHeldPieceOfFurnitureGoesIntoTheRoomUnderTheHand()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym); Furnishing f;
            Assert.Equal(FurnitureFit.Ok, Hold(e, "stool", new Vec3(6f, 0.3f, 1f), 0, out f));
            Assert.Equal(bar, f.Part);
            // 屋子转了 90 度：屋里的坐标也跟着转；画出来的方块正好在手底下（吸到 0.25 米的格子上）、立在地板上
            var box = e.FurnitureBox(f, Scale, null);
            Assert.InRange(Math.Abs(box.Pos.X - 6f), 0f, 0.13f); Assert.InRange(Math.Abs(box.Pos.Z - 1f), 0f, 0.13f);
            Assert.InRange(box.Pos.Y - box.Half.Y, 0.05f, 0.07f);
            Assert.True(Math.Abs(f.X) > 0.8f && Math.Abs(f.Z) < 0.13f, f.X + ", " + f.Z);
            // 手举高：楼上那一间
            Assert.Equal(FurnitureFit.Ok, Hold(e, "stool", new Vec3(6f, 6f, 1f), 0, out f)); Assert.Equal(gym, f.Part);
            // 墙外面一点点还算这间屋（夹回屋里）；远了、指挥室里都不行
            Assert.Equal(FurnitureFit.Ok, Hold(e, "stool", new Vec3(6f + 3.5f, 0.3f, 0f), 0, out f)); Assert.Equal(bar, f.Part);
            Assert.Equal(FurnitureFit.NoRoom, Hold(e, "stool", new Vec3(6f + 4.5f, 0.3f, 0f), 0, out f));
            Assert.Equal(FurnitureFit.NoRoom, Hold(e, "stool", new Vec3(0f, 0.3f, 14f), 0, out f));
        }

        [Fact]
        public void FurnitureDoesNotOverlapExceptMatsAndARoomHoldsSoMany()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym); Furnishing f;
            Assert.Equal(FurnitureFit.Ok, Hold(e, "table", new Vec3(6f, 0.3f, 0f), 0, out f)); e.Furniture.Add(f);
            Assert.Equal(FurnitureFit.Overlaps, Hold(e, "chair", new Vec3(6f, 0.3f, 0.2f), 0, out f));
            Assert.Equal(FurnitureFit.Ok, Hold(e, "chair", new Vec3(6f, 5f, 0.2f), 0, out f));            // 楼上同一处：不是一间屋
            Assert.Equal(FurnitureFit.Ok, Hold(e, "mat", new Vec3(6f, 0.3f, 0f), 0, out f)); e.Furniture.Add(f);   // 垫子垫在桌子底下
            Assert.Equal(FurnitureFit.Ok, Hold(e, "chair", new Vec3(6f, 0.3f, 1.5f), 0, out f));          // 桌子旁边
            while (e.FurnitureIn(bar) < Furnishings.MaxPerFacility) e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("mat") });
            Assert.Equal(FurnitureFit.Full, Hold(e, "mat", new Vec3(6f, 0.3f, 1.5f), 0, out f));
            Assert.Equal(FurnitureFit.Ok, Hold(e, "mat", new Vec3(6f, 5f, 1.5f), 0, out f));
        }

        // STN-R129：门口要空着（垫子除外）；走进酒吧，桌子挡人，垫子不挡；以前存的蓝图里堵着门口的椅子移除，别的一件不动（STN-R131）
        [Fact]
        public void FurnitureStaysOutOfTheDoorwayAndStandsInTheWay()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym); Furnishing f; var c = R.Pve.Fort.Command;
            var s = Solid.Turned(e.Parts[bar].Pos, e.Parts[bar].Half, 90f, 0f, 0f); Func<float, float, Vec3> at = (x, z) => e.Parts[bar].Pos + s.AxisX * x + s.AxisZ * z - new Vec3(0f, 1.7f, 0f);
            Assert.Equal(FurnitureFit.Doorway, Hold(e, "chair", at(2.2f, 0f), 0, out f));
            Assert.Equal(FurnitureFit.Doorway, Hold(e, "chair", at(2.2f, 1.2f), 0, out f));
            Assert.Equal(FurnitureFit.Ok, Hold(e, "chair", at(2.2f, 2f), 0, out f));     // 门边的墙角
            Assert.Equal(FurnitureFit.Ok, Hold(e, "chair", at(1.2f, 0f), 0, out f));     // 再往里
            Assert.Equal(FurnitureFit.Ok, Hold(e, "mat", at(1.9f, 0f), 0, out f));

            e = new VehicleEditor(true) { Name = "walk" };
            e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f); e.PlaceOnGround(Piece("command room"), 0f, 14f, 0f, 0f, 0f);
            bar = e.PlaceOnGround(Piece("bar"), 6f, 0f, 0f, 0f, 0f);
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("chair"), X = 2.25f });   // 堵着门口（旧蓝图）
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("mat"), X = 1.9f });    // 门口的垫子
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("mat"), X = 0.7f });
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("table"), X = -0.5f });
            var bp = e.ToBlueprint();
            Assert.Equal(1, Furnishings.ClearDoorways(bp, c)); Assert.Equal(0, Furnishings.ClearDoorways(bp, c));
            Assert.Equal(new[] { Kind("mat"), Kind("mat"), Kind("table") }, Array.ConvertAll(bp.Furniture, x => x.Kind));
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.Register(bp, R) } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var sim = new Simulation(r); int me = sim.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); sim.Step();
            var room = Array.Find(sim.Terrain.FortRooms, x => x.Kind == FacilityKind.Bar);
            Assert.Empty(Array.Find(sim.Terrain.FortRooms, x => x.Kind == FacilityKind.Energy).Blocks);   // 固定的那几件不挡（STN-R130）
            Assert.Single(room.Blocks);                                                        // 只有桌子
            Assert.Equal(Furnishings.All[Kind("table")].HalfX * Scale, room.Blocks[0].Half.X, 4);
            sim.E[me].M.Pos = room.DoorOut; sim.E[me].M.Y = sim.Terrain.FieldHeight(room.DoorOut.X, room.DoorOut.Z); sim.E[me].M.Vel = new Vec2(0f, 0f);
            var goal = room.Point(-2.2f, 0f); float nearest = 99f;
            for (int k = 0; k < 6 * r.TickHz; k++)
            {
                var to = (goal - sim.E[me].M.Pos).Normalized; sim.SubmitInput(me, new InputCmd { MoveX = (sbyte)(to.X * 127f), MoveZ = (sbyte)(to.Z * 127f) }, (uint)k + 1, 0, 0f);
                sim.Step();
                nearest = Math.Min(nearest, (sim.E[me].M.Pos - room.Point(-0.5f, 0f)).Len);
            }
            Assert.True(room.Holds(sim.E[me].M.Pos), "the player never got through the door");
            float edge = room.Blocks[0].Half.X; Assert.InRange(nearest, edge, edge + 0.6f);      // 走到桌子跟前，停在外面
            Assert.True((sim.E[me].M.Pos - goal).Len > 1f, "walked through the table");
        }

        [Fact]
        public void APointOnTheScreenFindsTheFurnitureOrTheFloorOfTheRoom()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym); Furnishing f; int part; Vec3 hit, down = new Vec3(0f, -1f, 0f);
            e.Remove(gym);
            Hold(e, "crate", new Vec3(6f, 0.3f, 1f), 0, out f); e.Furniture.Add(f);
            Assert.Equal(0, e.FurnitureRay(new Vec3(6f, 20f, 1f), down, Scale, out part, out hit)); Assert.Equal(bar, part);
            Assert.Equal(-1, e.FurnitureRay(new Vec3(6f, 20f, -1.5f), down, Scale, out part, out hit)); Assert.Equal(bar, part); Assert.InRange(hit.Y, 0f, 0.1f);
            Assert.Equal(-1, e.FurnitureRay(new Vec3(0f, 20f, 14f), down, Scale, out part, out hit)); Assert.Equal(-1, part);   // 指挥室
        }

        [Fact]
        public void ARecognisedObjectOnlyChangesHowTheFurnitureLooks()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym); Furnishing f;
            var look = new FurnitureLook { Id = Sofa, Name = "sofa", HalfX = 2f, HalfY = 1f, HalfZ = 0.5f };
            Assert.Equal(FurnitureFit.Ok, e.HeldFurniture(Kind("table"), Sofa, new Vec3(6f, 0.3f, 0f), 0, R.Pve.Fort.Command, out f));
            Assert.Equal(Sofa, f.Look);
            for (int turns = 0; turns < 2; turns++)
            {
                f.Turns = turns; var plain = Furnishings.Prop(f); var q = Furnishings.Dressed(plain, look);
                Assert.True(q.HalfX <= plain.HalfX + 1e-4f && q.HalfY <= plain.HalfY + 1e-4f && q.HalfZ <= plain.HalfZ + 1e-4f);   // 放得进原来的地方
                Assert.True(q.HalfX > plain.HalfX - 1e-3f || q.HalfY > plain.HalfY - 1e-3f || q.HalfZ > plain.HalfZ - 1e-3f);      // 正好顶到一边
                Assert.Equal(4f, turns == 0 ? q.HalfX / q.HalfZ : q.HalfZ / q.HalfX, 3); Assert.Equal(2f, Math.Max(q.HalfX, q.HalfZ) / q.HalfY, 3);   // 比例是物体的，跟着转
                float hx, hz, px, pz; Furnishings.Extent(f, Scale, out hx, out hz); var bare = f; bare.Look = null; Furnishings.Extent(bare, Scale, out px, out pz);
                Assert.Equal(px, hx); Assert.Equal(pz, hz);                                                   // 占的地方不变
            }
            Assert.Equal(Furnishings.Prop(f).HalfX, Furnishings.Dressed(Furnishings.Prop(f), null).HalfX);     // 拿不到物体：占位的样子
        }

        [Fact]
        public void TheLookIsWrittenInTheBlueprintAndTakenOffWhenItIsNotYours()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym);
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("table"), Look = Sofa });
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("chair"), X = 1f, Look = Lamp });
            e.Furniture.Add(new Furnishing { Part = gym, Kind = Kind("mat") });
            string text = e.ToBlueprint().ToText();
            Assert.Contains("furn " + bar + " table 0 0 0 " + Sofa + "\n", text);
            Assert.EndsWith("furn " + gym + " mat 0 0 0\n", text);                                             // 没绑的写法和原来一样
            var bp = Blueprint.Parse(text);
            Assert.Equal(text, bp.ToText()); Assert.Equal(Lamp, bp.Furniture[1].Look); Assert.Null(bp.Furniture[2].Look);
            Assert.Throws<FormatException>(() => Blueprint.Parse(text.Replace(Sofa, "sofa")));
            Assert.Equal(1, Furnishings.KeepLooks(bp.Furniture, id => id == Sofa));
            Assert.Equal(Sofa, bp.Furniture[0].Look); Assert.Null(bp.Furniture[1].Look); Assert.Equal(3, bp.Furniture.Length);   // 家具还在，只是样子换回占位的
            // 摆在屋里、落进对局以后，画的人还知道绑的是哪一个
            Assert.True(FortSpec.Of(bp, R, null).Valid, string.Join("; ", FortSpec.Of(bp, R, null).Problems.ToArray()));
            var t = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.Register(bp, R) } })).Terrain;
            Assert.Contains(t.FortRooms, r => r.Kind == FacilityKind.Bar && r.Props.Length == 2 && r.Props[0].Look == Sofa && r.Props[1].Look == null);
        }

        // 客户端改了家具、改了浮空高度发回服务器：台子上收下的和改的一样，零件一件没动、挂的关卡还在
        [Fact]
        public void FurnitureAndFloatHeightTravelThroughTheDraft()
        {
            int command, bar, gym; var e = Fort(out command, out bar, out gym);
            int wall = e.PlaceOnGround(Piece("wall 8 m"), -14f, -16f, 0f, 0f, 0f); Vec3 hit, n;
            Assert.Equal(wall, e.Ray(new Vec3(-14f, 20f, -16f), new Vec3(0f, -1f, 0f), out hit, out n));
            int lift = e.Attach(Piece("float component (lifts what it is glued to)"), wall, n, hit, 0f, 0f, 0f);
            e.SetInner(wall, InnerEntry.WallPanel, "side-test");
            var room = At.Station(); int id; var a = room.Connect(NetT.Me, out id); room.Run(0.3);
            At.Put(room, a, At.Beside); At.Send(room, id, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Fort));
            At.Send(room, id, a.Core.WriteAsmSet(room.Buf, AssemblyDraft.ToText(e)));
            Assert.Equal("", a.Core.AsmNote); Assert.Equal(e.Parts.Count, a.Core.AsmDraft.Parts.Count);
            e.Furniture.Add(new Furnishing { Part = bar, Kind = Kind("table"), Look = Sofa });
            At.Send(room, id, a.Core.WriteAsmExtras(room.Buf, AssemblyDraft.ExtrasText(e)));
            Assert.Equal(Sofa, a.Core.AsmDraft.Furniture[0].Look); Assert.Equal("side-test", a.Core.AsmDraft.Inner[0].Level);
            var spec = e.FortSpec(R);
            Assert.Equal(7f, e.SetFloatHeight(spec.LiftGroup, wall, 7f, R.Pve.Fort));
            At.Send(room, id, a.Core.WriteAsmSet(room.Buf, AssemblyDraft.ToText(e)));
            Assert.Equal("", a.Core.AsmNote); Assert.Equal(7f, a.Core.AsmDraft.Parts[lift].Travel);
            Assert.Equal("side-test", Assert.Single(a.Core.AsmDraft.Inner).Level); Assert.Single(a.Core.AsmDraft.Furniture);   // 整份换也带着关卡和家具
            Assert.Equal(AssemblyDraft.ToText(e), a.Core.AsmDraft.ToText());
        }
    }
}
