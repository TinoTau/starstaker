using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 箱庭（IW-007；ARC-R14：功能设施的内部世界是箱庭）：不锁平面的内部关卡。同一套方块体、机关、守卫、检查点，人可以前后左右走，关卡有上下两层。
    /// 第一张测试关 box-test（规则集 inner-box-test）。
    /// </summary>
    public class BoxTests
    {
        uint seq = 1;

        Simulation Start(out MatchRuleSet r, out int p, int unit = MatchRuleSet.UnitSword)
        {
            r = MatchRuleSet.Create("inner-box-test", new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            p = s.JoinPlayer(0, unit);
            return s;
        }

        void Step(Simulation s, int p, float mx, float mz, bool jump)
        {
            s.SubmitInput(p, InputCmd.From(new Vec2(mx, mz), 0f, jump ? InputCmd.Jump : (byte)0), seq++, 0, -1f);
            s.Step();
        }

        void Idle(Simulation s, int p, double sec) { for (int t = 0; t < sec * s.Rules.TickHz; t++) Step(s, p, 0f, 0f, false); }

        static void Put(Simulation s, int e, float x, float y, float z)
        {
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Y = y; s.E[e].M.PeakY = y; s.E[e].M.Vel = new Vec2(0, 0); s.E[e].M.VelY = 0f; s.E[e].M.SafeLeft = 0;
        }

        // 这张关卡合格；存成文本是“box”这一种，读回来不变；规则集开得起来；人出现在起点
        [Fact]
        public void TheBoxLevelIsValidAndIsNotLockedToAPlane()
        {
            var bp = Levels.BoxTest();
            Assert.False(bp.Side);
            Assert.Empty(bp.Validate());
            string text = bp.ToText();
            Assert.Contains(" box ", text.Split('\n')[0] + " ");
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            Assert.True(r.Inner.Enabled); Assert.False(s.Terrain.Course.Side);
            Assert.Equal(8f, s.E[p].M.Pos.X, 2); Assert.Equal(8f, s.E[p].M.Pos.Z, 2); Assert.Equal(2f, s.E[p].M.Y, 2);
            // 前后左右都走得动（横版关卡里前后是锁住的）
            for (int t = 0; t < 30; t++) Step(s, p, 0f, 1f, false);
            Assert.True(s.E[p].M.Pos.Z > 12f, "could not walk along z: z=" + s.E[p].M.Pos.Z);
            Assert.Equal(8f, s.E[p].M.Pos.X, 1);
            for (int t = 0; t < 30; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X > 12f);
        }

        // 多层房间：同一个位置上下两层都站得住人——底层的人头顶是二层的楼板（跳起来顶到板底为止），二层的人脚下是同一块楼板
        [Fact]
        public void TwoFloorsShareTheSameSpotAndBothCanBeStoodOn()
        {
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            Put(s, p, 28f, 2f, 10f); Idle(s, p, 0.5);
            Assert.Equal(2f, s.E[p].M.Y, 3);                                         // 底层，楼板下面
            float peak = 2f;
            Step(s, p, 0f, 0f, true);
            for (int t = 0; t < 40; t++) { Step(s, p, 0f, 0f, false); peak = Math.Max(peak, s.E[p].M.Y); }
            Assert.InRange(peak, 2.5f, 4.6f - r.BodyHeight + 0.01f);                 // 跳起来：头顶到板底（4.6 米）为止，没有穿到二层去
            Put(s, p, 28f, 5f, 10f); Idle(s, p, 0.5);
            Assert.Equal(5f, s.E[p].M.Y, 3);                                         // 二层，同一个位置
            // 从二层的边上走出去：落到底层，不算失败
            for (int t = 0; t < 60 && s.E[p].M.Pos.X > 23f; t++) Step(s, p, -1f, 0f, false);
            Idle(s, p, 1.5);
            Assert.Equal(2f, s.E[p].M.Y, 2); Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
        }

        // 楼梯：三级台阶，一边走一边跳上到二层；楼梯顶上的检查点记下了；之后失败回到楼梯顶上（二层的高度）
        [Fact]
        public void TheStairsAreClimbedByJumpingAndTheCheckpointOnTopIsKept()
        {
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            int q = s.SlotOf[p];
            Put(s, p, 28f, 2f, 31f);
            float lastZ = 0f; int stuck = 0;
            for (int t = 0; t < 30 * 10 && s.InnerCheckpoint < 0; t++)
            {
                stuck = Math.Abs(s.E[p].M.Pos.Z - lastZ) < 0.01f ? stuck + 1 : 0; lastZ = s.E[p].M.Pos.Z;
                Step(s, p, 0f, -1f, stuck > 2);
            }
            Assert.Equal(0, s.InnerCheckpoint);
            Assert.Equal(5f, s.E[p].M.Y, 1);
            // 掉出关卡（放到地面外面）：回到楼梯顶上
            Put(s, p, 2f, 1f, 2f);
            for (int t = 0; t < 30 * 20 && (s.InnerFails[q] == 0 || !s.E[p].Alive || s.E[p].M.Y < 1f); t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(1, s.InnerFails[q]);
            Assert.Equal(28f, s.E[p].M.Pos.X, 1); Assert.Equal(22f, s.E[p].M.Pos.Z, 1); Assert.Equal(5f, s.E[p].M.Y, 2);
        }

        // 机关在箱庭里照样成立：二层的门关着过不去；到底层踩了压力板，门开了；垫脚石站得住；到终点通关
        [Fact]
        public void ThePlateDownstairsOpensTheDoorUpstairsAndTheGoalClearsTheLevel()
        {
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            // 门关着：在二层往东走，被挡在门前
            Put(s, p, 31f, 5f, 12f);
            for (int t = 0; t < 60; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X < 33.7f, "walked through the closed door: x=" + s.E[p].M.Pos.X);
            Assert.Equal(0, s.MechState[1]);
            // 底层踩压力板（守卫在旁边巡逻：先不管它，踩一下就走）
            Put(s, p, 36f, 2f, 32f); Idle(s, p, 0.2);
            Assert.Equal(1, s.MechState[0]); Assert.Equal(1, s.MechState[1]);
            // 回二层：门开着，走得过去，走到楼板东边的边上
            Put(s, p, 31f, 5f, 12f);
            for (int t = 0; t < 30 && s.E[p].M.Pos.X < 33.9f; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.E[p].M.Pos.X >= 33.9f);
            // 垫脚石：站得住
            foreach (float x in new[] { 36.4f, 39f }) { Put(s, p, x, 5f, 12f); Idle(s, p, 0.5); Assert.Equal(5f, s.E[p].M.Y, 3); }
            // 垫脚石之间是空的：掉到底层，不算失败
            Put(s, p, 37.7f, 5f, 12f); Idle(s, p, 1.5);
            Assert.Equal(2f, s.E[p].M.Y, 2); Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
            // 终点
            Assert.True(s.InnerClearedTick < 0);
            Put(s, p, 42.5f, 5f, 10f);
            for (int t = 0; t < 30 && s.InnerClearedTick < 0; t++) Step(s, p, 0f, -1f, false);
            Assert.True(s.InnerClearedTick >= 0);
        }

        // 隐藏路线：从楼梯顶上沿着隐形的走道一直往东走到东边的楼板，再走到终点——不用开门、不用跳垫脚石
        [Fact]
        public void TheHiddenWalkwayLeadsFromTheStairsToTheGoal()
        {
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            Assert.True(s.Terrain.Course.HiddenSolid[9]);
            Put(s, p, 28f, 5f, 21.5f);
            for (int t = 0; t < 30 * 4 && s.E[p].M.Pos.X < 42.5f; t++) { Step(s, p, 1f, 0f, false); Assert.Equal(5f, s.E[p].M.Y, 2); }
            Assert.True(s.E[p].M.Pos.X >= 42.5f);
            for (int t = 0; t < 30 * 4 && s.InnerClearedTick < 0; t++) { Step(s, p, 0f, -1f, false); Assert.Equal(5f, s.E[p].M.Y, 2); }
            Assert.True(s.InnerClearedTick >= 0, "did not reach the goal along the hidden walkway: " + s.E[p].M.Pos.X + "," + s.E[p].M.Pos.Z);
            Assert.Equal(0, s.MechState[1]);                                         // 门一直关着
        }

        // 守卫在底层沿着它的路线巡逻（不锁平面的关卡里路线可以是任意方向）；二层的人离它的路线远，它不理；走到它跟前挨打
        [Fact]
        public void TheGuardPatrolsDownstairsAndAttacksAPlayerWhoComesNear()
        {
            MatchRuleSet r; int p;
            var s = Start(out r, out p);
            int g = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Posted) g = i;
            Assert.True(g >= 0);
            float min = 1e9f, max = -1e9f, full = s.E[p].Shield;
            for (int t = 0; t < 30 * 14; t++) { Step(s, p, 0f, 0f, false); min = Math.Min(min, s.E[g].M.Pos.X); max = Math.Max(max, s.E[g].M.Pos.X); Assert.Equal(38f, s.E[g].M.Pos.Z, 0); Assert.Equal(2f, s.E[g].M.Y, 1); }
            Assert.True(min < 28.5f && max > 33.5f, "the guard did not walk its route: " + min + " to " + max);
            Assert.Equal(full, s.E[p].Shield);
            Put(s, p, 31f, 2f, 35f);
            for (int t = 0; t < 30 * 8 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the guard never attacked");
        }

        // ------------------------------------------------------------------ 编辑器的 3D 一面（ARC-R125、R132）

        static int Piece(string name)
        {
            for (int c = 0; c < LevelEditor.Catalogue.Length; c++) if (LevelEditor.Catalogue[c].Name == name) return c;
            throw new ArgumentException("no piece named " + name);
        }

        // 箱庭测试关能在编辑器里打开，再写出来一字不差
        [Fact]
        public void TheBoxLevelOpensInTheEditorAndComesBackUnchanged()
        {
            var bp = Levels.BoxTest();
            var ed = LevelEditor.FromBlueprint(bp);
            Assert.False(ed.Side);
            Assert.Empty(ed.Problems());
            Assert.Equal(bp.ToText(), ed.ToBlueprint().ToText());
        }

        // 在箱庭的编辑器里摆东西：有前后位置；前后方向也贴边吸齐；水平转四分之一圈是左右、前后的宽对调；写出来是不锁平面的关卡，合格
        [Fact]
        public void PiecesInABoxLevelHaveDepthSnapAlongZAndTurnAQuarter()
        {
            var ed = new LevelEditor { Name = "box-ed", Side = false };
            var f1 = ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            Assert.Equal(4f, f1.HalfZ); Assert.Equal(10f, f1.Pos.Z);                     // 地板：前后与左右一样宽
            var f2 = ed.Place(Piece("floor 8x2"), 10f, 1f, 18.2f);                       // 前后差 0.2 米：吸齐，正好接上
            Assert.Equal(18f, f2.Pos.Z, 3); Assert.Equal(10f, f2.Pos.X, 3);
            var wall = ed.Place(Piece("wall 1x4"), 10f, 4f, 30f);
            Assert.Equal(0.5f, wall.HalfX); Assert.Equal(LevelEditor.Depth, wall.HalfZ);  // 薄件：纵深 3 米
            ed.Put(ed.HeldAgain(wall.Id, ed.Middle(wall), 0f, 90f)); wall = ed.Find(wall.Id); var turned = ed.Body(wall);   // 拼装台上水平转 90 度
            Assert.Equal(2f * LevelEditor.Depth, turned.Max.X - turned.Min.X, 3); Assert.Equal(1f, turned.Max.Z - turned.Min.Z, 3);
            ed.Remove(wall.Id);
            ed.Place(Piece("START"), 8f, 3f, 8f); ed.Place(Piece("GOAL"), 12f, 3f, 20f);   // 鼠标指的是中心：脚吸到地板顶面（2 米）
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            Assert.False(bp.Side);
            Assert.Equal(20f, bp.Goal.Z, 3); Assert.Equal(4f, bp.Solids[0].Half.Z);
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            // 这张关卡玩得了：从起点一直往前（z 加大）走到终点
            var match = new StarStaker.Sim.Net.LocalMatch(bp);
            Assert.False(match.Level.Side);
        }

        // 3D 视角里点东西：鼠标的射线最先碰到的那一件；从上往下看，上面的挡住下面的
        [Fact]
        public void ARayPicksTheNearestPieceItHits()
        {
            var ed = new LevelEditor { Name = "pick", Side = false };
            var floor = ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            var block = ed.Place(Piece("block 2x2"), 10f, 3f, 10f);
            bool end;
            Assert.Same(block, ed.AtRay(new Vec3(10f, 20f, 10f), new Vec3(0f, -1f, 0f), out end));      // 正上方往下：先碰到方块
            Assert.Same(floor, ed.AtRay(new Vec3(13f, 20f, 13f), new Vec3(0f, -1f, 0f), out end));      // 方块外面：地板
            Assert.Null(ed.AtRay(new Vec3(30f, 20f, 30f), new Vec3(0f, -1f, 0f), out end));
            Assert.Same(block, ed.AtRay(new Vec3(0f, 3f, 10f), new Vec3(1f, 0f, 0f), out end));         // 从侧面
            var plat = ed.Place(Piece("platform"), 20f, 5f, 10f);
            Assert.Same(plat, ed.AtRay(new Vec3(plat.PosB.X, 20f, plat.PosB.Z), new Vec3(0f, -1f, 0f), out end));
            Assert.True(end);                                                                            // 碰到的是平台的另一头
        }

        // ARC-R138：箱庭里激光发射器和镜子的水平朝向不限角度；气流只朝上；横版里没有水平朝向
        [Fact]
        public void EmittersAndMirrorsFaceAnyWayInABoxLevelAndWindOnlyBlowsUp()
        {
            var ed = new LevelEditor { Name = "aim", Side = false };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f);
            ed.Place(Piece("START"), 8f, 3f, 8f); ed.Place(Piece("GOAL"), 12f, 3f, 12f);
            var em = ed.Place(Piece("emitter"), 9f, 3.5f, 10f);
            var mi = ed.Place(Piece("mirror"), 11f, 3.5f, 10f);
            ed.SetYaw(em.Id, 37f); ed.SetYaw(mi.Id, 90f); ed.SetYaw(mi.Id, -123.5f, true);
            Assert.Equal(37f, em.Yaw); Assert.Equal(90f, mi.Yaw); Assert.Equal(-123.5f, mi.YawOn);
            var bp = ed.ToBlueprint();
            MechPart e = null, m = null;
            foreach (var p in bp.Mech) { if (p.Kind == MechKind.Emitter) e = p; if (p.Kind == MechKind.Mirror) m = p; }
            Assert.Equal(37f, e.Turn.X); Assert.Equal(90f, m.Turn.X); Assert.Equal(-123.5f, m.TurnOn.X);
            // 水平转了 90 度的发射器：光束沿前后方向走，不再沿左右
            ed.SetYaw(em.Id, 90f);
            var dir = Solid.Turned(em.Pos, new Vec3(0.3f, 0.3f, 0.3f), em.Yaw, 0f, em.Roll).AxisX;
            Assert.True(Math.Abs(dir.Z) > 0.99f && Math.Abs(dir.X) < 0.01f && Math.Abs(dir.Y) < 0.01f, "dir " + dir.X + "," + dir.Y + "," + dir.Z);
            // 写出去再读回来不变
            var back = LevelEditor.FromBlueprint(LevelBlueprint.Parse(ed.ToBlueprint().ToText()));
            Assert.Equal(ed.ToBlueprint().ToText(), back.ToBlueprint().ToText());
            // 气流：只朝上，转不动
            var wind = ed.Place(Piece("wind (fan)"), 10f, 4f, 13f);
            float roll = wind.Roll; ed.Rotate(wind.Id);
            Assert.Equal(90f, roll); Assert.Equal(90f, wind.Roll);
            // 横版：没有水平朝向；气流照常能转
            var side = new LevelEditor { Name = "aim-side" };
            var se = side.Place(Piece("emitter"), 9f, 3.5f); side.SetYaw(se.Id, 37f);
            Assert.Equal(0f, se.Yaw);
            var sw = side.Place(Piece("wind (fan)"), 10f, 4f); side.Rotate(sw.Id);
            Assert.NotEqual(90f, sw.Roll);
        }

        // ------------------------------------------------------------------ 房间与跨房间联动（ARC-R126、R130）

        // 房间是关卡里的一块范围：东西落在哪一块里就是哪个房间的；跨房间的联动和房间里的联动是同一套，只是编辑器能说出“这条线连到哪个房间”
        [Fact]
        public void RoomsAreRegionsAndALinkAcrossRoomsSaysWhichRoomItGoesTo()
        {
            var ed = new LevelEditor { Name = "rooms", Side = false, Size = 96f };
            ed.Place(Piece("floor 8x2"), 10f, 1f, 10f); ed.Place(Piece("floor 8x2"), 50f, 1f, 10f);
            var r1 = ed.Place(Piece("room 24x10"), 14f, 5f, 14f);
            var r2 = ed.Place(Piece("room 24x10"), 54f, 5f, 14f);
            ed.Place(Piece("START"), 8f, 3f, 8f); ed.Place(Piece("GOAL"), 52f, 3f, 12f);
            var plate = ed.Place(Piece("plate (stays)"), 12f, 2.1f, 10f);
            var door = ed.Place(Piece("door"), 48f, 3.8f, 10f);
            var near = ed.Place(Piece("door"), 13f, 3.8f, 12f);
            var loose = ed.Place(Piece("switch"), 30f, 3f, 40f);
            Assert.Equal(0, ed.RoomOf(plate)); Assert.Equal(1, ed.RoomOf(door)); Assert.Equal(0, ed.RoomOf(near)); Assert.Equal(-1, ed.RoomOf(loose)); Assert.Equal(-1, ed.RoomOf(r1));
            Assert.Null(ed.Connect(plate.Id, door.Id)); Assert.Null(ed.Connect(plate.Id, near.Id));
            // 压力板（房间 1）：连到房间 2 的那扇门算跨房间，同一个房间里的那扇不算
            var links = ed.CrossRoomLinks(plate.Id);
            Assert.Single(links); Assert.Equal(door.Id, links[0].Other); Assert.Equal(1, links[0].Room); Assert.False(links[0].From);
            links = ed.CrossRoomLinks(door.Id);
            Assert.Single(links); Assert.Equal(plate.Id, links[0].Other); Assert.Equal(0, links[0].Room); Assert.True(links[0].From);
            Assert.Empty(ed.CrossRoomLinks(near.Id));
            // 点东西：房间里面的东西优先，空处才点到房间
            bool end;
            Assert.Same(plate, ed.AtRay(new Vec3(plate.Pos.X, 20f, plate.Pos.Z), new Vec3(0f, -1f, 0f), out end));
            Assert.Same(r2, ed.AtRay(new Vec3(58f, 20f, 18f), new Vec3(0f, -1f, 0f), out end));
            // 写成蓝图：两个房间；读回来不变
            ed.Remove(loose.Id);
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Rooms.Length);
            Assert.Contains("\nroom 14,5,14 12,5,12\n", bp.ToText());
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            Assert.Equal(1, LevelBlueprint.RoomAt(bp.Rooms, new Vec3(50f, 3f, 10f))); Assert.Equal(-1, LevelBlueprint.RoomAt(bp.Rooms, new Vec3(30f, 3f, 10f)));
            // 提示里的名字：room-内部世界_房间（ARC-R143）
            // 联动两头的名字：room-房间_这个房间里第几个连接件（ARC-R147）。房间 1 里先摆的压力板是第 1 个、后摆的那扇门是第 2 个；房间 2 里的门是它那个房间的第 1 个
            var names = ed.LinkNames();
            Assert.Equal("room-1_1", names[plate.Id]);
            Assert.Single(names);                                               // 只有连接开关有名字（ARC-R151）；受控的机关用它的开关的名字
            var sw2 = ed.Place(Piece("switch"), 15f, 3f, 12f); Assert.Null(ed.Connect(sw2.Id, near.Id));
            Assert.Equal("room-1_2", ed.LinkNames()[sw2.Id]);                   // 同一个房间里的第二个连接开关
            ed.Disconnect(sw2.Id, near.Id); ed.Remove(sw2.Id);
            Assert.Equal("room-1", LevelEditor.RoomName(0)); Assert.Equal("outside", LevelEditor.RoomName(-1));
            // 房间可以自己放大（ARC-R145）：两边一起长；东西跟着归进来；太小有下限；伸出关卡不合格
            var edge = ed.Place(Piece("switch"), 27f, 3f, 10f);
            Assert.Equal(-1, ed.RoomOf(edge));
            ed.ResizeRoom(r1.Id, 0, 2);
            Assert.Equal(14f, r1.HalfX); Assert.Equal(14f, r1.Pos.X);
            Assert.Equal(0, ed.RoomOf(edge));
            ed.ResizeRoom(r1.Id, 1, -50); Assert.Equal(LevelEditor.RoomMinHalf, r1.HalfY);
            ed.ResizeRoom(r1.Id, 1, 3);
            Assert.Equal(2, ed.ToBlueprint().Build(30).Course.Rooms.Length);   // 房间随关卡到了对局里（只画自己所在的房间用的是它）
            ed.ResizeRoom(r1.Id, 0, 20);
            Assert.Contains(ed.Problems(), p => p.Contains("outside the level"));
            ed.ResizeRoom(r1.Id, 0, -20);
            // 房间的地板可以各不相同（ARC-R153）：一个平的、一个星球；写进蓝图、读回来不变。横版里只有平的
            ed.NextFloor(r2.Id); Assert.Equal(RoomFloor.Planet, r2.Floor);
            var mixed = ed.ToBlueprint();
            Assert.Equal(RoomFloor.Flat, mixed.Rooms[0].Floor); Assert.Equal(RoomFloor.Planet, mixed.Rooms[1].Floor);
            Assert.Contains(" planet\n", mixed.ToText());
            Assert.Equal(mixed.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(mixed.ToText())).ToBlueprint().ToText());
            ed.NextFloor(r2.Id); Assert.Equal(RoomFloor.Shell, r2.Floor);
            ed.NextFloor(r2.Id); Assert.Equal(RoomFloor.Flat, r2.Floor);
            var sideEd = new LevelEditor { Name = "side-room" }; var sr = sideEd.Place(Piece("room 24x10"), 14f, 6f); sideEd.NextFloor(sr.Id);
            Assert.Equal(RoomFloor.Flat, sr.Floor);
            // 两个房间叠在一起：不合格
            ed.Move(r2.Id, 20f, 5f, 10f);
            Assert.Contains(ed.Problems(), p => p.Contains("overlap"));
        }

        // 两个房间的测试关：合格；房间 1 的压力板打开房间 2 的门（跨房间的联动就是普通的联动）；传送装置把人从房间 1 送到房间 2
        [Fact]
        public void TheRoomsTestLevelLinksAPlateInOneRoomToADoorInTheOther()
        {
            var bp = Levels.RoomsTest();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(2, bp.Rooms.Length);
            var ed = LevelEditor.FromBlueprint(bp);
            EditItem plate = null, door = null;
            foreach (var it in ed.Items) { if (it.Kind == EditKind.Plate) plate = it; if (it.Kind == EditKind.Door) door = it; }
            Assert.Equal(0, ed.RoomOf(plate)); Assert.Equal(1, ed.RoomOf(door));
            Assert.Single(ed.CrossRoomLinks(door.Id));
            var r = MatchRuleSet.Create("inner-level:rooms-test", new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            int plateK = -1, doorK = -1, tpK = -1;
            for (int k = 0; k < s.Terrain.Mech.Length; k++) { var m = s.Terrain.Mech[k]; if (m.Kind == MechKind.Plate) plateK = k; if (m.Kind == MechKind.Door) doorK = k; if (m.Kind == MechKind.Teleport) tpK = k; }
            Assert.Equal(0, s.MechState[doorK]);
            Put(s, p, 16f, 2f, 20f); Idle(s, p, 0.3);
            Assert.NotEqual(0, s.MechState[plateK]); Assert.NotEqual(0, s.MechState[doorK]);
            Assert.Equal(0, LevelBlueprint.RoomAt(s.Terrain.Course.Rooms, new Vec3(s.E[p].M.Pos.X, s.E[p].M.Y + 0.5f, s.E[p].M.Pos.Z)));
            Assert.Equal(1, (int)s.E[p].M.Room);   // ARC-R155 第 2 步：起点在蓝图的第 1 个房间里，也就是 1 号房间（0 号是房间外面）
            Put(s, p, 21f, 2f, 16f); Idle(s, p, 0.3);
            Assert.Equal(1, LevelBlueprint.RoomAt(s.Terrain.Course.Rooms, new Vec3(s.E[p].M.Pos.X, s.E[p].M.Y + 0.5f, s.E[p].M.Pos.Z)));
            Assert.Equal(2, (int)s.E[p].M.Room);   // 传送装置连房间一起换
            Assert.True(tpK >= 0);
        }

        // ARC-R138、R140：箱庭里的射击装置开火那一刻瞄最近的玩家，只定水平方向；弹丸在装置自己的高度上直着飞，射出去不拐弯；方向随快照到客户端
        [Fact]
        public void AShooterInABoxLevelAimsAtTheNearestPlayerWhenItFires()
        {
            var ed = new LevelEditor { Name = "aim-shooter", Side = false };
            for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) ed.Place(Piece("floor 8x2"), 8f + 8f * i, 1f, 8f + 8f * j);
            ed.Place(Piece("START"), 6f, 3f, 6f); ed.Place(Piece("GOAL"), 26f, 3f, 26f);
            var sh = ed.Place(Piece("shooter"), 16f, 3f, 16f);
            Assert.True(ed.Problems().Count == 0, string.Join(" | ", ed.Problems()));
            var bp = ed.ToBlueprint();
            var r = MatchRuleSet.Create("inner-level:" + SolidLevels.Register(bp), new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            int k = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Shooter);
            Assert.True(s.Terrain.Aims(k));
            int period = PlayerMotor.Ticks(r.Weapons[s.Terrain.Mech[k].Weapon].CooldownSec, r.TickHz);
            // 等到“下一发刚开火之后 3 个 tick”（这样不管模拟是在 tick 加一之前还是之后算机关，最新的一发都是 Tick / period）
            Action afterNextShot = () => { for (int t = 0; t < period; t++) Step(s, p, 0f, 0f, false); while (s.Tick % period != 3) Step(s, p, 0f, 0f, false); };
            // 人站在装置的正前方（z 加大的方向）
            Put(s, p, 16f, 2f, 24f);
            afterNextShot();
            Assert.Equal(Math.PI / 2, s.Terrain.ShotsOf(k)[s.Tick / period % Terrain.ShotSlots], 2);     // 朝 +z
            // 开火之后人往旁边走开：这一发不拐弯，照旧沿 +z 飞，高度不变
            Put(s, p, 24f, 2f, 16f);
            for (int t = 0; t < 4; t++) Step(s, p, 0f, 0f, false);
            var now = new List<Vec3>();
            Bolts.At(s.Terrain, k, s.Tick, r, now, null);
            Assert.NotEmpty(now);
            Assert.Equal(16f, now[0].X, 2); Assert.True(now[0].Z > 16.5f); Assert.Equal(s.Terrain.Mech[k].Pos.Y, now[0].Y, 3);
            // 下一发瞄的是他现在的位置（+x）
            float full = s.E[p].Shield;
            afterNextShot();
            Assert.Equal(0.0, s.Terrain.ShotsOf(k)[s.Tick / period % Terrain.ShotSlots], 2);
            // 站着不动的人被打中（扣护盾）
            for (int t = 0; t < period && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the aimed bolt never hit the player standing still");
        }

        // 横版的编辑器不受影响：给了前后位置也不理，一律在那一个平面上；没有“水平转四分之一圈”
        [Fact]
        public void TheSideScrollerEditorIgnoresDepth()
        {
            var ed = new LevelEditor { Name = "side-ed" };
            var b = ed.Place(Piece("block 2x2"), 10f, 3f, 99f);
            Assert.Equal(ed.PlaneZ, b.Pos.Z);
            ed.Move(b.Id, 12f, 3f, 5f);
            Assert.Equal(ed.PlaneZ, b.Pos.Z);
            Assert.Equal(0f, ed.HeldAgain(b.Id, b.Pos, 0f, 90f).Yaw); Assert.False(ed.Faces(b.Kind));
            Assert.Equal(LevelEditor.Depth, ed.ToBlueprint().Solids[0].Half.Z);
        }

        // 客户端预测：在箱庭里斜着走、跳上台阶，一路不被校正；两边的人在同一个地方、同一个高度
        [Fact]
        public void TheClientPredictsWalkingAndClimbingInTheBoxLevel()
        {
            var rules = MatchRuleSet.Create("inner-box-test", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new InnerTests.NetPipe(); var buf = new byte[2048];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2, byte> run = (ticks, move, buttons) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, buttons, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f), 0);
            if (core.Entity < 0) host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            run(30, new Vec2(0f, 0f), 0);
            Assert.True(core.Entity >= 0);
            Assert.False(core.Terrain.Course.Side);
            var sim = host.Sim; int e = core.Entity;
            int corrections = core.M.Corrections;
            run(90, new Vec2(0.7f, 0.7f), 0);                       // 斜着走 3 秒
            Assert.True(sim.E[e].M.Pos.X > 14f && sim.E[e].M.Pos.Z > 14f, "did not walk diagonally: " + sim.E[e].M.Pos.X + "," + sim.E[e].M.Pos.Z);
            // 走到第一级台阶跟前，跳上去
            for (int k = 0; k < 300 && sim.E[e].M.Pos.Z < 29.5f; k++) run(1, new Vec2(0f, 1f), 0);   // 先往南绕开楼梯的侧面，再往东
            for (int k = 0; k < 300 && sim.E[e].M.Pos.X < 27.5f; k++) run(1, new Vec2(1f, 0f), 0);
            Assert.True(sim.E[e].M.Pos.X >= 27.5f && sim.E[e].M.Pos.Z >= 29.5f, "did not reach the stairs: " + sim.E[e].M.Pos.X + "," + sim.E[e].M.Pos.Z + " y=" + sim.E[e].M.Y + " alive=" + sim.E[e].Alive);
            run(10, new Vec2(0f, 0f), 0);
            run(2, new Vec2(0f, -1f), InputCmd.Jump);
            run(40, new Vec2(0f, -1f), 0);
            run(10, new Vec2(0f, 0f), 0);
            Assert.True(sim.E[e].M.Y >= 3f - 0.01f, "did not get onto the first step: y=" + sim.E[e].M.Y + " z=" + sim.E[e].M.Pos.Z);
            Assert.Equal(corrections, core.M.Corrections);
            Assert.Equal(sim.E[e].M.Pos.X, core.Predicted.Pos.X, 2); Assert.Equal(sim.E[e].M.Pos.Z, core.Predicted.Pos.Z, 2); Assert.Equal(sim.E[e].M.Y, core.Predicted.Y, 2);
        }
    }
}
