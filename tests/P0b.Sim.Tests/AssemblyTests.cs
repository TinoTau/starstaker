// 蓝图试验场的拼装台（STN-R61“举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西……优先看自己好友的，都是好友就随机看一个好友的”、
// R85“先载具”“看归档文件”（ARC-R228 粘表面、R412 45 度一档 5 度微调）“没有好友在拼时随机一个人，没人拼就空着”、R86 只拼在大厅中央、草稿每种一份存服务器、拼和保存不收素材）：
// 手上那一件离哪个面最近就粘在哪个面上；草稿只收零件目录里的、离台子不远的；每一步走对局消息、存服务器；旁观的人每人只看一个人，好友优先。
using System;
using System.Collections.Generic;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using Room = P0b.Sim.Tests.FortBuildNetTests.Room;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using Pipe = StarStaker.Sim.Tests.InnerTests.NetPipe;

namespace StarStaker.Sim.Tests
{
    public class AssemblyTests
    {
        static int Piece(string name) { return Array.FindIndex(VehicleEditor.Catalogue, c => c.Name == name); }
        static readonly int Block = Piece("body block 1x1x1"), Wheel = Piece("wheel");

        [Fact]
        public void TheFirstPieceGoesOnTheGroundInTheMiddleAndLaterOnesStickToTheFaceNearestTheHand()
        {
            var e = new VehicleEditor();
            BlueprintPart pose; int target;
            // 一件都没有：第一件放在地上正中，手在哪都一样
            Assert.True(e.HeldPose(Block, new Vec3(3f, 2f, -1f), 0f, 0f, 0f, out pose, out target));
            Assert.Equal(-1, target); Assert.Equal(0f, pose.Pos.X); Assert.Equal(0.5f, pose.Pos.Y, 3); Assert.Equal(0f, pose.Pos.Z);
            e.Parts.Add(pose);
            // 手在它上方：粘在顶面上
            Assert.True(e.HeldPose(Block, new Vec3(0.1f, 1.8f, 0f), 0f, 0f, 0f, out pose, out target));
            Assert.Equal(0, target); Assert.Equal(1.5f, pose.Pos.Y, 3); Assert.Equal(0f, pose.Pos.X, 3);
            // 手在 +x 一侧：粘在那个侧面上
            Assert.True(e.HeldPose(Block, new Vec3(1.6f, 0.5f, 0f), 0f, 0f, 0f, out pose, out target));
            Assert.Equal(0, target); Assert.Equal(1f, pose.Pos.X, 3); Assert.Equal(0.5f, pose.Pos.Y, 3);
            // 和 Attached 算出来的一样（不另写一套）
            var same = e.Attached(Block, 0, new Vec3(1f, 0f, 0f), new Vec3(0.5f, 0.5f, 0f), 0f, 0f, 0f);
            Assert.Equal(same.Pos.X, pose.Pos.X, 4); Assert.Equal(same.Pos.Y, pose.Pos.Y, 4); Assert.Equal(same.Pos.Z, pose.Pos.Z, 4);
            // 手离得远（HoldSnap 以外）：拼不上，悬在手上
            Assert.False(e.HeldPose(Block, new Vec3(4f, 0.5f, 0f), 0f, 0f, 0f, out pose, out target));
            Assert.Equal(-1, target); Assert.Equal(4f, pose.Pos.X, 3);
            // 转过 45 度的那一件：按它转过之后的面算（手在它斜上方，最近的是那个斜着的面）
            var t = e.Parts[0]; t.Yaw = 45f; e.Parts[0] = t;
            Vec3 n, hit; float d;
            Assert.Equal(0, e.NearestFace(new Vec3(1.2f, 0.5f, 1.2f), out n, out hit, out d));
            Assert.Equal(0.7071f, n.X, 3); Assert.Equal(0.7071f, Math.Abs(n.Z), 3);
        }

        [Fact]
        public void WheelsNearAnEdgeStickToTheSideSoTheyTouchTheGround()
        {
            // 手在平板侧边、略高过顶面：离手最近的是顶面，但轮子（移动组件）侧面优先——粘在侧面、贴地、托重（Unity 查看 r573：三个轮子载重还是一个轮子的）
            var e = new VehicleEditor(); BlueprintPart pose; int t;
            e.HeldPose(Piece("body plate 2x0.5x2"), new Vec3(0f, 0f, 0f), 0f, 0f, 0f, out pose, out t); e.Parts.Add(pose);
            e.HeldPose(Piece("driver seat"), new Vec3(0f, 1.3f, 0f), 0f, 0f, 0f, out pose, out t); e.Parts.Add(pose);
            foreach (var hand in new[] { new Vec3(1.4f, 0.8f, 0.6f), new Vec3(-1.4f, 0.8f, 0.6f), new Vec3(0.6f, 0.8f, 1.4f), new Vec3(0.6f, 0.8f, -1.4f) })
            {
                Assert.True(e.HeldPose(Wheel, hand, 0f, 0f, 0f, out pose, out t));
                Assert.Equal(0.4f, pose.Pos.Y, 3);   // 贴地
                e.Parts.Add(pose);
            }
            var spec = e.Spec(new VehicleRules());
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            Assert.Equal(4, spec.Contact.Count(c => c));   // 四个轮子都在干活
            // 别的零件照旧：方块拿到同一处，粘在顶面上
            Assert.True(e.HeldPose(Block, new Vec3(0.6f, 0.8f, 1.4f), 0f, 0f, 0f, out pose, out t));
            Assert.True(pose.Pos.Y > 0.5f);
        }

        [Fact]
        public void AHandInsideThePlateStillPutsTheWheelOnASideNotUnderneath()
        {
            // 手默认 0.3 米高，常常落在平板里面：离得最近的是底面，轮子粘到平板底下正中，看不见、却拼得上，还比别的轮子低、把它们顶离了地（Unity 查看 r574）。
            // 移动组件：手在一件零件里面时只粘它的侧面
            var e = new VehicleEditor(); BlueprintPart pose; int t;
            e.HeldPose(Piece("body plate 2x0.5x2"), new Vec3(0f, 0f, 0f), 0f, 0f, 0f, out pose, out t); e.Parts.Add(pose);
            Assert.True(e.HeldPose(Wheel, new Vec3(0.2f, 0.05f, 0.1f), 0f, 0f, 0f, out pose, out t));
            Assert.Equal(0, t);
            Assert.True(Math.Abs(pose.Pos.X) > 1f || Math.Abs(pose.Pos.Z) > 1f, "wheel at " + pose.Pos.X + ", " + pose.Pos.Y + ", " + pose.Pos.Z);   // 在侧面，不在底下
            Assert.Equal(0.4f, pose.Pos.Y, 3);                                                                                                  // 贴地
            // 方块照旧：手在平板里面靠底，粘底面
            Assert.True(e.HeldPose(Block, new Vec3(0.2f, 0.05f, 0.1f), 0f, 0f, 0f, out pose, out t));
            Assert.True(pose.Pos.Y < 0f);
        }

        [Fact]
        public void AWheelDoesNotStickToAnotherWheel()
        {
            // 拼第二个轮子：手在第一个轮子外面，预览不粘到那个轮子上，还是粘车身（Unity 查看 r578：要连按 8 次“推远”才到另一边）
            var e = new VehicleEditor(); BlueprintPart pose; int t;
            e.HeldPose(Piece("body plate 2x0.5x2"), new Vec3(0f, 0f, 0f), 0f, 0f, 0f, out pose, out t); e.Parts.Add(pose);
            Assert.True(e.HeldPose(Wheel, new Vec3(1.4f, 0.1f, 0f), 0f, 0f, 0f, out pose, out t)); e.Parts.Add(pose);
            int first = e.Parts.Count - 1;
            Vec3 n, hit; float d;
            Assert.Equal(first, e.NearestFace(new Vec3(pose.Pos.X + 0.5f, pose.Pos.Y, pose.Pos.Z), out n, out hit, out d));   // 离手最近的确实是那个轮子
            Assert.True(e.HeldPose(Wheel, new Vec3(pose.Pos.X + 0.5f, pose.Pos.Y, pose.Pos.Z), 0f, 0f, 0f, out pose, out t));
            Assert.NotEqual(first, t);
            Assert.Equal(0, t);                                                // 粘在车身上
            // 方块照旧可以粘在轮子上
            Assert.True(e.HeldPose(Block, new Vec3(e.Parts[first].Pos.X + 0.5f, e.Parts[first].Pos.Y, e.Parts[first].Pos.Z), 0f, 0f, 0f, out pose, out t));
            Assert.Equal(first, t);
        }

        [Fact]
        public void FacingAWallTheFieldSpotGoesToTheOpenSideInstead()
        {
            // 游历里点“拼装”：脚前被墙挡着就在身边空着的那一边拼（Unity 查看 r574：用鼠标点键时人朝着按钮，转不了身）
            var g = VehicleArmsTests.Drive();
            var t = g.S.Terrain; var fc = t.FortCentre;
            var at = new Vec2(fc.X + t.FortHalf + 1f, fc.Z + t.FortHalf * 0.5f);   // 东边外墙外面一米
            AssemblySpot spot;
            Assert.True(t.CircleBlocked(Terrain.MainRoom, at.X - AssemblyPad.FieldHalf - 1.5f, at.Z, AssemblyPad.FieldHalf));   // 正对着墙：脚前是墙
            Assert.Null(AssemblyPad.Here(t, at, (float)Math.PI, out spot));
            Assert.False(t.CircleBlocked(Terrain.MainRoom, spot.Centre.X, spot.Centre.Z, AssemblyPad.FieldHalf));
            Assert.True(spot.Centre.X > at.X, "spot at " + spot.Centre.X);                                   // 在背对墙的那一边
            // 脚前空着：就在脚前
            Assert.Null(AssemblyPad.Here(t, at, 0f, out spot));
            Assert.Equal(at.X + AssemblyPad.FieldHalf + 1.5f, spot.Centre.X, 3); Assert.Equal(at.Z, spot.Centre.Z, 3);
        }

        [Fact]
        public void TurningIsFortyFiveDegreesAStepOrFiveDegreesFineOnAllThreeAxes()
        {
            float yaw = 0f, pitch = 0f, roll = 0f;
            VehicleEditor.Turn(ref yaw, ref pitch, ref roll, 0, false, false); Assert.Equal(45f, yaw);
            VehicleEditor.Turn(ref yaw, ref pitch, ref roll, 1, true, false); Assert.Equal(5f, pitch);
            VehicleEditor.Turn(ref yaw, ref pitch, ref roll, 2, false, true); Assert.Equal(-45f, roll);
            for (int k = 0; k < 4; k++) VehicleEditor.Turn(ref yaw, ref pitch, ref roll, 0, false, false);
            Assert.Equal(-135f, yaw);   // 225 折回 (-180, 180]
            // 摆好的零件也是这一套（Rotate）
            var e = new VehicleEditor(); e.PlaceOnGround(Block, 0f, 0f, 0f, 0f, 0f);
            e.Rotate(0, 1, true, true); Assert.Equal(-5f, e.Parts[0].Pitch);
        }

        [Fact]
        public void ADraftTakesOnlyPiecesFromTheLibraryNearThePadAndAtMostTwoHundred()
        {
            var d = new AssemblyDraft(AssemblyKind.Vehicle);
            var e = new VehicleEditor();
            var block = e.OnGround(Block, 0f, 0f, 0f, 0f, 0f);
            Assert.Null(d.Add(0, block));
            var odd = block; odd.Half = new Vec3(0.7f, 0.5f, 0.5f);
            Assert.Contains("parts library", d.Add(1, odd));                    // 目录里没有这个尺寸（ARC-R248）
            var far = block; far.Pos = new Vec3(30f, 0.5f, 0f);
            Assert.Contains("too far", d.Add(1, far));
            var nan = block; nan.Yaw = float.NaN;
            Assert.Contains("broken number", d.Add(1, nan));
            Assert.Contains("no such place", d.Add(5, block));
            var wall = block; wall.Class = PartClass.Wall;
            Assert.NotNull(d.Add(1, wall));                                      // 载具的草稿里没有外墙
            Assert.Single(d.Parts);
            // 撤销拆掉的那一件：放回原来的位置
            var wheel = e.OnGround(Wheel, 1f, 0f, 0f, 0f, 0f);
            Assert.Null(d.Add(0, wheel));
            Assert.Equal(VehicleKind.Wheel, d.Parts[0].Vehicle); Assert.Equal(VehicleKind.Body, d.Parts[1].Vehicle);
            // 存成文本再读回来一样；读不了的整份不收、什么都不变
            string text = d.ToText();
            var back = new AssemblyDraft(AssemblyKind.Vehicle); Assert.Null(back.Set(text));
            Assert.Equal(text, back.ToText());
            Assert.NotNull(back.Set("blueprint draft 1\npart nonsense"));
            Assert.Equal(text, back.ToText());
            for (int k = d.Parts.Count; k < AssemblyDraft.MaxParts; k++) Assert.Null(d.Add(k, block));
            Assert.Contains("at most 200", d.Add(0, block));
        }

        // ---------------------------------------------------------------- 联网：空间站里的拼装台

        internal static Room Station()
        {
            var p = new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create(StationLayout.Name, p), 0) };
        }
        internal static void Put(Room room, Pipe who, float dx, float dz = 0f, bool levels = false)
        {
            var c = (levels ? AssemblyPad.Levels : AssemblyPad.Lab).Centre; var sim = room.Host.Sim;
            sim.E[who.Core.Entity].M.Pos = new Vec2(c.X + dx, c.Z + dz); sim.E[who.Core.Entity].M.Vel = new Vec2(0f, 0f);
        }
        internal static float Beside { get { return AssemblyPad.Prop.HalfAlong + 1f; } }   // 台边外 1 米
        internal static void Send(Room room, int id, int n) { room.Host.Receive(id, room.Buf, n, room.Now); room.Run(0.1); }
        static BlueprintPart OnPad(int piece, float x = 0f) { return new VehicleEditor().OnGround(piece, x, 0f, 0f, 0f, 0f); }

        [Fact]
        public void EachStepGoesOverTheMatchIsSavedAndIsSeenBySomeoneWatchingInTheRoom()
        {
            var room = Station();
            var saved = new Dictionary<string, string>();
            room.Host.DraftSave = (who, kind, text) => { Assert.Equal(AssemblyKind.Vehicle, kind); saved[who] = text; };
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            // 离台子远：开不了
            Put(room, a, 20f); Put(room, b, -20f); room.Run(0.1);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("walk up to the assembly pad", a.Core.AsmNote);
            Assert.Equal(Proto.AsmNone, b.Core.AsmMode);   // 在蓝图试验场里，但没人在拼：空着
            // 走到跟前：开始拼，台子上是自己的（空的）；b 在同一间房里，看的就是他
            Put(room, a, Beside);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Empty(a.Core.AsmDraft.Parts);
            Assert.Equal(Proto.AsmWatch, b.Core.AsmMode); Assert.Equal(a.Core.Entity, b.Core.AsmOwner);
            // 拼上一件：两边都看到；存服务器
            Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 0, OnPad(Block)));
            Assert.Single(a.Core.AsmDraft.Parts); Assert.Single(b.Core.AsmDraft.Parts);
            Assert.Contains("part body", saved[NetT.Me]);
            // 手上举着一只轮子、转了 45 度：旁观的人看得到，不存
            var held = OnPad(Wheel, 2f); held.Yaw = 45f; string before = saved[NetT.Me];
            Send(room, ida, a.Core.WriteAsmHold(room.Buf, true, held));
            Assert.True(b.Core.AsmDraft.Held); Assert.Equal(45f, b.Core.AsmDraft.HeldPart.Yaw); Assert.Equal(before, saved[NetT.Me]);
            // 拼上去：手上空了，两件
            Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 1, held));
            Assert.Equal(2, b.Core.AsmDraft.Parts.Count); Assert.False(b.Core.AsmDraft.Held);
            // 不是目录里的：不收，告诉他为什么，什么都不变
            var odd = OnPad(Block); odd.Half = new Vec3(2f, 2f, 2f);
            Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 2, odd));
            Assert.Contains("parts library", a.Core.AsmNote); Assert.Equal(2, a.Core.AsmDraft.Parts.Count); Assert.Equal(2, b.Core.AsmDraft.Parts.Count);
            // 拆一件（拿下来重举）
            Send(room, ida, a.Core.WriteAsmRemove(room.Buf, 0));
            Assert.Single(b.Core.AsmDraft.Parts); Assert.Equal(VehicleKind.Wheel, b.Core.AsmDraft.Parts[0].Vehicle);
            // b 走出蓝图试验场：不看了
            Put(room, b, 60f); room.Run(0.1);
            Assert.Equal(Proto.AsmNone, b.Core.AsmMode);
            Put(room, b, -20f); room.Run(0.1);
            Assert.Equal(Proto.AsmWatch, b.Core.AsmMode);
            // a 走开：不拼了，b 那里空着
            Put(room, a, 20f); room.Run(0.2);
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("walked away", a.Core.AsmNote);
            Assert.Equal(Proto.AsmNone, b.Core.AsmMode);
            // 再回来拼：接着上次的（存在服务器上的这一份还在宿主手里）
            Put(room, a, Beside);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Single(a.Core.AsmDraft.Parts);
        }

        [Fact]
        public void ADraftSavedOnTheServerComesBackTheFirstTimeYouAssemble()
        {
            var room = Station();
            var d = new AssemblyDraft(AssemblyKind.Vehicle); d.Add(0, OnPad(Block)); d.Add(1, OnPad(Wheel, 2f));
            string text = d.ToText(); string asked = null;
            room.Host.DraftLoad = (who, kind) => { asked = who; return text; };
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            Put(room, a, Beside);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(NetT.Me, asked);
            Assert.Equal(2, a.Core.AsmDraft.Parts.Count);
            // 清空、整份换
            Send(room, ida, a.Core.WriteAsmClear(room.Buf)); Assert.Empty(a.Core.AsmDraft.Parts);
            Send(room, ida, a.Core.WriteAsmSet(room.Buf, text)); Assert.Equal(2, a.Core.AsmDraft.Parts.Count);
        }

        [Fact]
        public void AWatcherSeesAFriendFirstAndOtherwiseARandomAssembler()
        {
            const string Viewer = "guest:cccccccc", Friend = NetT.Other, Stranger = NetT.Me;
            var room = Station();
            room.Host.AreFriends = (x, y) => (x == Viewer && y == Friend) || (x == Friend && y == Viewer);
            var s = room.Connect(Stranger, out int ids); var f = room.Connect(Friend, out int idf); var v = room.Connect(Viewer, out int idv); room.Run(0.3);
            Put(room, s, Beside); Put(room, f, -Beside); Put(room, v, 0f, 12f); room.Run(0.1);
            // 只有不是好友的在拼：看他（没有好友在拼时随机一个正在拼的人）
            Send(room, ids, s.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmWatch, v.Core.AsmMode); Assert.Equal(s.Core.Entity, v.Core.AsmOwner);
            // 好友也开始拼：换成好友
            Send(room, idf, f.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(f.Core.Entity, v.Core.AsmOwner);
            // 好友一直在拼：一直看他
            Send(room, ids, s.Core.WriteAsmAdd(room.Buf, 0, OnPad(Block)));
            room.Run(1.0);
            Assert.Equal(f.Core.Entity, v.Core.AsmOwner); Assert.Empty(v.Core.AsmDraft.Parts);
            // 好友不拼了：回到那个陌生人
            Send(room, idf, f.Core.WriteAsmClose(room.Buf));
            Assert.Equal(s.Core.Entity, v.Core.AsmOwner); Assert.Single(v.Core.AsmDraft.Parts);
            // 拼着的人自己看到的是自己的（不看别人）
            Assert.Equal(Proto.AsmOwn, s.Core.AsmMode);
            // 来回十次：好友一开始拼，每一次都换成好友（不是碰巧随机挑中的）
            for (int k = 0; k < 10; k++)
            {
                Send(room, idf, f.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle)); Assert.Equal(f.Core.Entity, v.Core.AsmOwner);
                Send(room, idf, f.Core.WriteAsmClose(room.Buf)); Assert.Equal(s.Core.Entity, v.Core.AsmOwner);
            }
        }

        // ---------------------------------------------------------------- 游历里随时随地拼（STN-R93：自己的、别人的产区都行；脚前那一块；拼上驾驶座就能开，变成车时一次扣素材）

        static readonly MatchRuleSet ZoneRules = MatchRuleSet.Create("pve-zone");
        static int FortPiece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>游历一块产区（堡垒有能源设施、指挥室）；more 是多给的规则覆盖。</summary>
        internal static Room Visit(params string[] more)
        {
            var e = new VehicleEditor(true) { Name = "visit" };
            e.PlaceOnGround(FortPiece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(FortPiece("command room"), -10f, 8f, 0f, 0f, 0f);
            var ground = ZoneFort.Ground(ZoneRules);
            var spawn = Terrain.LandformSpawn(ZoneRules.Landform, ZoneRules.ArenaSize, ZoneRules.TerrainSeed, ZoneRules.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(spawn.X), (float)Math.Round(spawn.Z) + 30f, 0, true, ZoneRules, ground);
            Assert.True(placed.Result != null, string.Join("; ", placed.Problems));
            var tuning = new System.Collections.Generic.List<string> { "Pve.Fort.Layout=" + Forts.RegisterZone(placed.Result, ZoneState.Rules(ZoneRules.Landform, ZoneRules.TerrainSeed)) };
            tuning.AddRange(more);
            var p = new MatchParams { Seed = 1, Landform = ZoneRules.Landform, TerrainSeed = ZoneRules.TerrainSeed, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning.ToArray() };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create("zone-visit", p), 0) };
        }

        /// <summary>把人摆到 at、面朝 +x。</summary>
        internal static void Face(Simulation sim, Pipe who, Vec2 at) { sim.E[who.Core.Entity].M.Pos = at; sim.E[who.Core.Entity].M.Vel = new Vec2(0f, 0f); sim.E[who.Core.Entity].M.Facing = 0f; }

        /// <summary>一辆合规的车（零件都是零件库里的）：平板车身、上面驾驶座（seat 为假：换成机器人核心，STN-R111 的无人车）、两侧各两只轮子。</summary>
        static BlueprintPart[] Car(bool seat = true)
        {
            var e = new VehicleEditor();
            e.PlaceOnGround(Piece("body plate 2x0.5x2"), 0f, 0f, 0f, 0f, 0f);
            var top = e.Parts[0].Pos.Y + 0.25f;
            e.Attach(Piece(seat ? "driver seat" : "robot core"), 0, new Vec3(0f, 1f, 0f), new Vec3(0f, top, 0f), 0f, 0f, 0f);
            foreach (float sz in new[] { 1f, -1f }) foreach (float x in new[] { -0.75f, 0.75f })
                e.Attach(Wheel, 0, new Vec3(0f, 0f, sz), new Vec3(x, e.Parts[0].Pos.Y, sz), 0f, 0f, 0f);
            var spec = e.Spec(new VehicleRules());
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            return e.Parts.ToArray();
        }

        /// <summary>一块空地：出生点往 -x 一段（一路往 +x 摆不会碰到堡垒）。</summary>
        internal static Vec2 Open(Simulation sim, float dz) { var s = Terrain.LandformSpawn(sim.Rules.Landform, sim.Rules.ArenaSize, sim.Rules.TerrainSeed, sim.Rules.Land); return new Vec2(s.X - 40f, s.Z + dz); }

        [Fact]
        public void InAVisitAnyoneAssemblesOnTheGroundInFrontOfThemAndPeopleNearbyWatch()
        {
            var room = Visit();
            room.Host.LandlordKey = "guest:someone-else";   // 这是别人的产区：访客照样能拼（STN-R93.1）
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            var sim = room.Host.Sim;
            Face(sim, a, Open(sim, 0f)); Face(sim, b, Open(sim, 60f)); room.Run(0.1);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode);
            var at = a.Core.AsmAt;
            Assert.False(at.Lab);
            Assert.Equal(sim.E[a.Core.Entity].M.Pos.X + AssemblyPad.FieldHalf + 1.5f, at.Centre.X, 3);   // 脚前那一块
            Assert.Equal(sim.Terrain.FieldHeight(at.Centre.X, at.Centre.Z), at.Top);
            // 另一个人在 60 米外：看不到；走到 20 米以内：看到他拼的
            Assert.Equal(Proto.AsmNone, b.Core.AsmMode);
            Face(sim, b, new Vec2(at.Centre.X, at.Centre.Z + 10f)); room.Run(0.1);
            Assert.Equal(Proto.AsmWatch, b.Core.AsmMode); Assert.Equal(at.Centre.X, b.Core.AsmAt.Centre.X, 3);
            // 他自己也能在自己脚前拼（各在各的地方）
            Face(sim, b, Open(sim, 60f)); room.Run(0.1);
            Send(room, idb, b.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            Assert.Equal(Proto.AsmOwn, b.Core.AsmMode); Assert.NotEqual(at.Centre.Z, b.Core.AsmAt.Centre.Z);
            // 走开 6 米以外：不拼了
            Face(sim, a, new Vec2(at.Centre.X + AssemblyPad.FieldHalf + AssemblyPad.KeepReach + 1f, at.Centre.Z)); room.Run(0.2);
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("walked away", a.Core.AsmNote);
        }

        [Fact]
        public void AValidVehicleBecomesARealCarRightThereAndTheBuilderDrivesItPayingOnce()
        {
            var room = Visit();
            int[] paid = null; string payer = null;
            room.Host.FieldCarPay = (who, cost) => { payer = who; paid = cost; return null; };   // 服务器从他的仓库扣（这里只记下扣了多少）
            var kept = new List<string>(); room.Host.FieldCarKept = text => kept.Add(text);   // 存进这个产区的停车场（STN-R94.1）
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            var sim = room.Host.Sim; int q = sim.SlotOf[a.Core.Entity];
            Face(sim, a, Open(sim, 0f)); room.Run(0.1);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            var car = Car();
            // 还没拼完（只有车身）：上不了车，还在拼
            Send(room, ida, a.Core.WriteAsmAdd(room.Buf, 0, car[0]));
            Send(room, ida, a.Core.WriteAsmBoard(room.Buf));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Contains("driver seat", a.Core.AsmNote);
            Assert.True(sim.Driving[q] < 0); Assert.Null(paid);   // 没成的不扣
            for (int k = 1; k < car.Length; k++) Send(room, ida, a.Core.WriteAsmAdd(room.Buf, k, car[k]));
            var spot = a.Core.AsmAt;
            Send(room, ida, a.Core.WriteAsmBoard(room.Buf));
            // 一次扣：照兑换蓝图的同一张价钱表（游历里也照算），扣的是他自己的
            Assert.Equal(NetT.Me, payer);
            var bp = room.Host.SessionDraft(ida).Editor(AssemblyDraft.DraftName).ToBlueprint();
            Assert.Equal(sim.Rules.VehicleCost(bp, true), paid); Assert.True(paid.Sum() > 0);
            Assert.Equal(new int[sim.Rules.Materials.Length], sim.Rules.VehicleCost(bp));   // 游历不带仓库：车间那条路不收（和原来一样）
            Assert.Single(kept); Assert.Equal(bp.ContentId(), Blueprint.Parse(kept[0]).ContentId());
            // 当场变成车、人坐进去，不用等；不拼了（草稿还在）
            Assert.True(sim.Driving[q] >= 0);
            Assert.True(sim.Rules.Units[sim.E[a.Core.Entity].Unit].Vehicle != null);
            Assert.True(Vec2.DistSq(sim.E[a.Core.Entity].M.Pos, spot.Centre) < 1f);
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("driving", a.Core.AsmNote);
            Assert.Equal(car.Length, room.Host.SessionDraft(ida).Parts.Count);
        }

        [Fact]
        public void AnUnmannedCarMadeOnAVisitWaitsRightThereAndNobodyGetsIn()
        {
            // 只装核心的无人车（STN-R111）：“造出来”照样一次扣、存进停车场，就停在拼的那一块，人不上车
            var room = Visit();
            int[] paid = null; room.Host.FieldCarPay = (who, cost) => { paid = cost; return null; };
            var kept = new List<string>(); room.Host.FieldCarKept = text => kept.Add(text);
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            var sim = room.Host.Sim; int q = sim.SlotOf[a.Core.Entity];
            Face(sim, a, Open(sim, 0f)); room.Run(0.1);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            var car = Car(false);
            for (int k = 0; k < car.Length; k++) Send(room, ida, a.Core.WriteAsmAdd(room.Buf, k, car[k]));
            var spot = a.Core.AsmAt;
            Send(room, ida, a.Core.WriteAsmBoard(room.Buf));
            Assert.NotNull(paid); Assert.Single(kept);
            Assert.True(sim.Driving[q] < 0);                                                     // 人不上车
            Assert.Contains(Enumerable.Range(0, sim.Count), i => sim.E[i].IsCar && sim.E[i].Alive && Vec2.DistSq(sim.E[i].M.Pos, spot.Centre) < 1f
                && !sim.Rules.Units[sim.E[i].Unit].Drivable && sim.Rules.Units[sim.E[i].Unit].RobotCore);   // 停在拼的那一块，等指令
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Contains("nobody drives it", a.Core.AsmNote);
        }

        [Fact]
        public void WithoutTheMaterialsTheDraftStaysADraft()
        {
            var room = Visit();
            room.Host.FieldCarPay = (who, cost) => "not enough materials in your warehouse";   // 服务器说仓库不够
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            var sim = room.Host.Sim; int q = sim.SlotOf[a.Core.Entity];
            Face(sim, a, Open(sim, 0f)); room.Run(0.1);
            Send(room, ida, a.Core.WriteAsmOpen(room.Buf, AssemblyKind.Vehicle));
            var car = Car();
            for (int k = 0; k < car.Length; k++) Send(room, ida, a.Core.WriteAsmAdd(room.Buf, k, car[k]));
            int units = room.Host.Rules.Units.Length;
            Send(room, ida, a.Core.WriteAsmBoard(room.Buf));
            Assert.True(sim.Driving[q] < 0);
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Contains("not enough materials", a.Core.AsmNote);   // 还在拼，告诉他没成
            Assert.Equal(units, room.Host.Rules.Units.Length);   // 没付成就不登记成这一局的一种车：不占车种名额（审查 12-22 B2）
        }

        [Fact]
        public void OnlyTheStationAndAZoneVisitHaveAssemblyNotAMatch()
        {
            Assert.False(AssemblyPad.Possible(MatchRuleSet.Create("pve-zone")));
            // 坐船来的另外两种：产区 PvP、占领无主产区——都是对局，不能拼（STN-R93.1 只有游历）
            Assert.False(AssemblyPad.Possible(MatchRuleSet.Create("pvp-zone")));
            Assert.False(AssemblyPad.Possible(MatchRuleSet.Create(ColonyWorld.ClaimName(new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57)))));
            Assert.True(AssemblyPad.Possible(MatchRuleSet.Create("zone-visit")));
            Assert.True(AssemblyPad.Possible(MatchRuleSet.Create(StationLayout.Name)));
            Assert.True(AssemblyPad.Lab.Lab);
        }
    }
}
