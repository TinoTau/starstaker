// RoomShapeTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheCurvedBlocksTestLevelIsValidAndPutsItsBlocksIntoTheRightRooms、TheEditorPutsThingsOntoTheSphereWhereverYouPointInTheRoom、BigPlanet、OnBigPlanet、AGoalZoneOnThePlanetFollowsTheSphereAndCoversTheButtonWhileAGuardIsInIt、AGuardOnThePlanetChasesYouAroundItAndAttacks、AGuardPulledAwayOnThePlanetRunsBackToItsPost、ACarParkedOnThePlanetSitsOnItAndCanBeDrivenAround、ThePvpSphereCoversAreCurvedBlocksOfTheMainRoom、OnPlanetDir……
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class RoomShapeTests
    {
        // 编辑器里的“curved blocks test”：合规矩，星球上三块、壳里两块，平的方块体里没有它们
        [Fact]
        public void TheCurvedBlocksTestLevelIsValidAndPutsItsBlocksIntoTheRightRooms()
        {
            var bp = TestLevels.CurvedBlocksTest();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            Assert.Equal(3, s.Terrain.BoxesIn(2).Length);
            Assert.Equal(2, s.Terrain.BoxesIn(3).Length);
            foreach (var b in s.Terrain.BoxesIn(2)) Assert.InRange(b.Bottom, -0.01f, 0.01f);   // 底面都贴着球面
            foreach (var b in s.Terrain.BoxesIn(3)) Assert.InRange(b.Bottom, -0.01f, 0.01f);
        }

        // 第 5 步（ARC-R165）：编辑器里往星球、壳房间里放东西、拖东西，都贴着球面——方块的底在球面上，起点、检查点、传送装置的那一头脚踩在球面上
        [Fact]
        public void TheEditorPutsThingsOntoTheSphereWhereverYouPointInTheRoom()
        {
            var ed = LevelEditor.FromBlueprint(TestLevels.CurvedRoomsTest());
            Func<string, int> piece = name => { int k = 0; while (LevelEditor.Catalogue[k].Name != name) k++; return k; };
            var table = ed.CurvedTable();
            Assert.NotNull(table);
            // 星球（2 号房间，球心 (60, 6, 16)，半径 5）：指着离球心 2 米、斜上方的一点
            var block = ed.Place(piece("block 2x2"), 61.5f, 7.2f, 14.8f);
            var on = table.ToRoom(block.Pos);
            Assert.Equal(2, on.Room); Assert.Equal(block.HalfY, on.Y, 3);          // 中心离球面半个高：底贴着球面
            var cp = ed.Place(piece("checkpoint"), 57f, 5f, 18f);
            var cpOn = table.ToRoom(cp.Pos);
            Assert.Equal(2, cpOn.Room); Assert.Equal(0f, cpOn.Y, 3);                 // 脚踩在球面上
            // 拖过去：还是贴着球面
            ed.Move(block.Id, 58f, 4f, 13f);
            Assert.Equal(block.HalfY, table.ToRoom(block.Pos).Y, 3);
            // 壳（3 号房间）：贴着内壁
            var inShell = ed.Place(piece("block 1x1"), 61f, 3f, 61f);
            var sOn = table.ToRoom(inShell.Pos);
            Assert.Equal(3, sOn.Room); Assert.Equal(inShell.HalfY, sOn.Y, 3);
            // 平的房间里照旧（不贴球面）
            var flat = ed.Place(piece("block 1x1"), 14f, 2.5f, 14f);
            Assert.Equal(1, table.ToRoom(flat.Pos).Room);
            var bp = ed.ToBlueprint();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
        }

        // ------------------------------------------------------------------ ARC-R166：守卫、车放进球面房间

        /// <summary>
        /// 大一点的星球（半径 20 米，球心 (60, 24, 60)）：平的房间里起点、传送装置；传送装置通到星球 -X 一侧。
        /// what 指定的那一件放在星球 +X 一侧（从传送落点隔着半个星球），终点在 -Z 一侧。
        /// </summary>
        /// <summary>为真时，下面几张“大星球”测试关的那个房间换成壳（站在内壁上）：壳中斗里同样的机关、物体走的是同一套（ARC-R170）。</summary>
        static bool InShell;

        static LevelBlueprint BigPlanet(string what)
        {
            var ed = new LevelEditor { Name = "big-planet", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException(name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", 12f + 8f * i, 1f, 12f + 8f * j);
            at("room 24x10", 16f, 6f, 16f);
            var planet = at("room 24x10", 60f, 24f, 60f); planet.HalfX = 20f; planet.HalfY = 20f; planet.HalfZ = 20f; ed.NextFloor(planet.Id); if (InShell) ed.NextFloor(planet.Id);
            at("START", 11f, 2.9f, 11f);
            var tp = at("teleporter", 21f, 2.1f, 16f); ed.MoveEnd(tp.Id, 41f, 24f, 60f);
            at("GOAL", 60f, 24f, 41f);
            if (what != null) at(what, 79f, 24f, 60f);
            return ed.ToBlueprint();
        }

        static Spot OnBigPlanet(Simulation s, float dx, float dy, float dz) { return s.Terrain.Rooms.ToRoom(new Vec3(60f + dx, 24f + dy, 60f + dz)); }

        // ARC-R207（用户 2026-12-13 14:41）：“迷你星球和壳也能作为终点房间，所以终点区域需要能够画在曲面上”
        [Fact]
        public void AGoalZoneOnThePlanetFollowsTheSphereAndCoversTheButtonWhileAGuardIsInIt()
        {
            var ed = LevelEditor.FromBlueprint(BigPlanet(null));
            int zp = -1, gp = -1;
            for (int k = 0; k < LevelEditor.Catalogue.Length; k++) { if (LevelEditor.Catalogue[k].Kind == EditKind.GoalZone) zp = k; if (LevelEditor.Catalogue[k].Name == "guard (melee)") gp = k; }
            var zone = ed.Place(zp, 60f, 24f, 41f);                  // 终点在星球 -Z 一侧：区也划在那里，编辑器把它的底贴到球面上
            ed.Place(gp, 63f, 24f, 41.5f);                           // 区里一个守卫（贴着球面）
            var bp = ed.ToBlueprint();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.True(bp.HasGoalZone);
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            int p; var s = Open(bp, out p);
            var rooms = s.Terrain.Rooms;
            Assert.Equal(2, rooms.RoomOfPoint(bp.GoalZonePos));
            Assert.InRange(rooms.ToRoom(bp.GoalZonePos).Y, -0.05f, 0.05f);   // 底面贴着球面
            int g = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Posted) g = i;
            Idle(s, p, 0.2);
            Assert.True(s.InnerCoverUp);                                    // 区里有守卫：按钮罩着
            // 人站到终点上：罩着就不算
            var goal = rooms.ToRoom(bp.Goal);
            PutAt(s, p, goal); Idle(s, p, 0.2);
            Assert.True(s.InnerClearedTick < 0);
            // 把守卫挪到星球另一边（沿球面离区很远）：罩子没了，站着的人当场算按下
            PutAt(s, g, OnBigPlanet(s, 0f, 0f, 19.5f)); s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step();
            Assert.False(s.InnerCoverUp);
            Assert.True(s.InnerClearedTick >= 0);
            // 区的范围按球面量：沿球面在区边上一点点里面的守卫算在区里，一点点外面的不算
            var anchorOff = new Vec3(zone.HalfX - 0.3f, 0f, 0f);
            PutAt(s, g, rooms.ToRoom(rooms.FromAnchor(bp.GoalZonePos, anchorOff))); s.Step();
            Assert.True(s.InnerCoverUp);
            PutAt(s, g, rooms.ToRoom(rooms.FromAnchor(bp.GoalZonePos, new Vec3(zone.HalfX + 0.3f, 0f, 0f)))); s.Step();
            Assert.False(s.InnerCoverUp);
        }

        [Fact]
        public void AGuardOnThePlanetChasesYouAroundItAndAttacks()
        {
            var bp = BigPlanet("guard (melee)");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int g = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Posted) g = i;
            Assert.True(g >= 0);
            var shape = s.Terrain.ShapeOf(2);
            Assert.Equal(2, (int)s.E[g].M.Room); Assert.Equal(0f, s.E[g].M.Y, 2);   // 站在球面上
            // 人放在离守卫 5 米的地方（沿球面绕过去一点）
            var near = OnBigPlanet(s, 19.4f, 0f, 5f);
            PutAt(s, p, new Spot(2, near.Pos, 0f));
            float before = shape.GroundDist(s.E[g].M.Pos, s.E[p].M.Pos), shield = s.E[p].Shield;
            Idle(s, p, 4.0);
            Assert.True(s.E[g].Alive && s.E[g].M.Room == 2);
            Assert.InRange(s.E[g].M.Y, -0.05f, 0.05f);                              // 一直贴着球面
            Assert.True(shape.GroundDist(s.E[g].M.Pos, s.E[p].M.Pos) < before - 2f, "the guard did not come closer");
            Assert.True(s.E[p].Shield < shield || !s.E[p].Alive, "the guard never hit");
        }

        [Fact]
        public void AGuardPulledAwayOnThePlanetRunsBackToItsPost()
        {
            int p; var s = Open(BigPlanet("guard (melee)"), out p);
            int g = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].Posted) g = i;
            var post = s.E[g].M.Pos;
            // 守卫被挪到离岗位 14 米（超过追踪距离加缓冲距离）的地方；人在星球另一边，离它很远
            var away = OnBigPlanet(s, 14f, 14f, 0f);
            s.E[g].M.Pos = away.Pos; s.E[g].M.Y = 0f;
            PutAt(s, p, new Spot(2, OnBigPlanet(s, -20f, 0f, 0f).Pos, 0f));
            Assert.True(s.PostDistSq(g, s.E[g].M.Pos) > 12f * 12f);
            Idle(s, p, 5.0);
            Assert.True(s.PostDistSq(g, s.E[g].M.Pos) <= s.Rules.RobotArriveDist * s.Rules.RobotArriveDist + 0.5f, "not back at its post: " + Math.Sqrt(s.PostDistSq(g, s.E[g].M.Pos)) + " m");
            Assert.InRange(s.E[g].M.Y, -0.05f, 0.05f);
        }

        [Fact]
        public void ACarParkedOnThePlanetSitsOnItAndCanBeDrivenAround()
        {
            var bp = BigPlanet("car (placeholder)");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int car = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar) car = i;
            Assert.True(car >= 0);
            Assert.Equal(2, (int)s.E[car].M.Room);
            Idle(s, p, 1.0);
            Assert.True(s.E[car].Alive); Assert.InRange(s.E[car].M.Y, -0.05f, 0.05f);
            // 从车顶上方落下来：坐进去
            PutAt(s, p, new Spot(2, s.E[car].M.Pos, s.Rules.Inner.CarTopHeight + 1f));
            s.E[p].M.PeakY = s.E[p].M.Y;
            Idle(s, p, 1.0);
            Assert.True(s.IsDriving(p), "did not get into the car");
            var from = s.E[p].M.Pos;
            for (int k = 0; k < 60; k++) Step(s, p, 1f, 0f);
            Assert.True(s.IsDriving(p) && s.E[p].Alive, "the car was lost on the planet");
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(from, s.E[p].M.Pos) > 3f, "the car did not drive");
            Assert.InRange(s.E[p].M.Y, -0.05f, 0.5f);
        }

        // PvP 的迷你星球、壳中斗：掩体就是这一套弯的方块（ARC-R162），只是放在 0 号房间
        [Fact]
        public void ThePvpSphereCoversAreCurvedBlocksOfTheMainRoom()
        {
            foreach (var name in new[] { "mini-planet", "shell-arena" })
            {
                var s = new Simulation(MatchRuleSet.Create(name, new MatchParams { Seed = 1 }));
                var boxes = s.Terrain.BoxesIn(Terrain.MainRoom);
                Assert.True(boxes.Length > 40, name + ": " + boxes.Length);
                var b = boxes[0];
                var shape = s.Terrain.ShapeOf(Terrain.MainRoom);
                Assert.Equal(shape.Radius, b.Base.Len, 2);   // 底面中心在球面上
                Vec2 chart; float y;
                shape.ToChart(b.Base.X, b.Base.Y, b.Base.Z, out chart, out y);
                Assert.True(s.Terrain.BlocksAt(Terrain.MainRoom, chart, (b.Bottom + b.Top) * 0.5f), name);
            }
        }
    
        // ------------------------------------------------------------------ ARC-R167：触发器、门放进球面房间

        /// <summary>大星球（半径 20 米，球心 (60, 24, 60)）上从球心朝 (ax, ay, az) 方向、离球心 r 的那一点（关卡坐标）。</summary>
        static Vec3 OnPlanetDir(float ax, float ay, float az, float r)
        {
            float n = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
            return new Vec3(60f + ax / n * r, 24f + ay / n * r, 60f + az / n * r);
        }

        static Spot Ground(Simulation s, float ax, float ay, float az) { var sp = s.Terrain.Rooms.ToRoom(OnPlanetDir(ax, ay, az, 20f)); return new Spot(sp.Room, sp.Pos, 0f); }

        /// <summary>
        /// 大星球上：(1, 1, 0) 方向放 trigger（压力板、钥匙卡……），(0, 1, 1) 方向放一扇门，连起来。门在星球上变成一块弯方块。
        /// </summary>
        static LevelBlueprint PlanetDoor(string trigger)
        {
            var ed = new LevelEditor { Name = "planet-door", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException(name); };
            Func<string, Vec3, EditItem> at = (name, v) => ed.Place(piece(name), v.X, v.Y, v.Z);
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", new Vec3(12f + 8f * i, 1f, 12f + 8f * j));
            at("room 24x10", new Vec3(16f, 6f, 16f));
            var planet = at("room 24x10", new Vec3(60f, 24f, 60f)); planet.HalfX = 20f; planet.HalfY = 20f; planet.HalfZ = 20f; ed.NextFloor(planet.Id); if (InShell) ed.NextFloor(planet.Id);
            at("START", new Vec3(11f, 2.9f, 11f));
            var tp = at("teleporter", new Vec3(21f, 2.1f, 16f)); ed.MoveEnd(tp.Id, 41f, 24f, 60f);
            at("GOAL", new Vec3(60f, 24f, 41f));
            var t = at(trigger, OnPlanetDir(1f, 1f, 0f, 20f)); var door = at("door", OnPlanetDir(0f, 1f, 1f, 20f));
            Assert.Null(ed.Connect(t.Id, door.Id));
            return ed.ToBlueprint();
        }

        static int MechOf(Simulation s, MechKind kind) { for (int k = 0; k < s.Terrain.Mech.Length; k++) if (s.Terrain.Mech[k].Kind == kind) return k; return -1; }

        [Fact]
        public void APlateOnThePlanetOpensADoorThereThatIsACurvedBlock()
        {
            var bp = PlanetDoor("plate (stays)");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());   // 存下、读回来不变（门的底在球面上）
            var level = bp.Build(30);
            Assert.Single(level.Curved); Assert.Equal(0f, level.Curved[0].Box.Bottom, 2); Assert.Equal(3.5f, level.Curved[0].Box.Top, 2);   // 门的底贴着球面
            int p; var s = Open(bp, out p);
            int plate = MechOf(s, MechKind.Plate), door = MechOf(s, MechKind.Door);
            Terrain.BoxObj box; int room;
            Assert.True(s.Terrain.DoorCurved(door, out room, out box)); Assert.Equal(2, room);
            Assert.Single(s.Terrain.BoxesIn(2));                         // 关着：门那块弯方块挡在星球上
            var doorSpot = Ground(s, 0f, 1f, 1f);
            Assert.True(s.Terrain.BlocksAt(2, doorSpot.Pos, 1f), "the closed door does not block");
            // 站到旁边（没踩上板）：门不开
            PutAt(s, p, Ground(s, 1f, 1f, 0.3f)); Idle(s, p, 0.3);
            Assert.False(s.MechOn(plate)); Assert.Single(s.Terrain.BoxesIn(2));
            // 踩上去：门开，弯方块拿掉
            PutAt(s, p, Ground(s, 1f, 1f, 0f)); Idle(s, p, 0.3);
            Assert.True(s.MechOn(plate)); Assert.True(s.MechOn(door));
            Assert.Empty(s.Terrain.BoxesIn(2));
            Assert.False(s.Terrain.BlocksAt(2, doorSpot.Pos, 1f), "the open door still blocks");
            // 走开：这块板一直通着（stays），门不关
            PutAt(s, p, Ground(s, 1f, 1f, 0.3f)); Idle(s, p, 0.5);
            Assert.True(s.MechOn(door)); Assert.Empty(s.Terrain.BoxesIn(2));
        }

        [Fact]
        public void APlainPlateOnThePlanetLetsTheDoorCloseOnlyWhenNobodyStandsInIt()
        {
            var bp = PlanetDoor("plate (hold)");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int door = MechOf(s, MechKind.Door);
            PutAt(s, p, Ground(s, 1f, 1f, 0f)); Idle(s, p, 0.3);
            Assert.True(s.MechOn(door));
            // 人站在门洞里时离开了板（这里直接搬过去）：门不关在人身上（与平的房间同一条）
            PutAt(s, p, Ground(s, 0f, 1f, 1f)); Idle(s, p, 0.5);
            Assert.True(s.MechOn(door), "the door closed on someone standing in it");
            PutAt(s, p, Ground(s, 0f, 1f, -1f)); Idle(s, p, 0.3);
            Assert.False(s.MechOn(door)); Assert.Single(s.Terrain.BoxesIn(2));
        }

        [Fact]
        public void AKeyPickedUpOnThePlanetOpensTheDoorThereWhenYouWalkUpToIt()
        {
            var bp = PlanetDoor("key");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int key = MechOf(s, MechKind.Key), door = MechOf(s, MechKind.Door);
            PutAt(s, p, Ground(s, 1f, 1f, 0f)); Idle(s, p, 0.2);
            Assert.Equal(p, s.KeyCarrier[key]);
            // 带着的钥匙卡画在人头顶上：关卡里的那一点离星球心 20 + 身高多一点
            var c = s.KeyAt[key]; float r = (float)Math.Sqrt((c.X - 60f) * (c.X - 60f) + (c.Y - 24f) * (c.Y - 24f) + (c.Z - 60f) * (c.Z - 60f));
            Assert.InRange(r, 21f, 23f);
            // 走到门跟前（门的薄边朝关卡 X：从 X 方向挨过去，离门面不到 1.2 米）
            PutAt(s, p, Ground(s, 0.05f, 1f, 1f)); Idle(s, p, 0.2);
            Assert.True(s.MechOn(key)); Assert.True(s.MechOn(door));
            Assert.Empty(s.Terrain.BoxesIn(2));
        }

        [Fact]
        public void ASensorOnThePlanetSeesYouOnlyWithinItsRadiusMeasuredAlongTheSphere()
        {
            var bp = PlanetDoor("sensor");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int sensor = MechOf(s, MechKind.Sensor); float radius = s.Terrain.Mech[sensor].Radius;
            var shape = s.Terrain.ShapeOf(2); var home = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[sensor].Pos);
            Assert.Equal(2, home.Room); Assert.Equal(radius, home.Y, 2);   // 感应器的中心悬在球面上一个半径高
            PutAt(s, p, Ground(s, 1f, 1f, 0.3f)); Idle(s, p, 0.2);
            Assert.True(shape.GroundDist(home.Pos, s.E[p].M.Pos) > radius);
            Assert.False(s.MechOn(sensor));
            PutAt(s, p, Ground(s, 1f, 1f, 0f)); Idle(s, p, 0.2);
            Assert.True(s.MechOn(sensor));
        }

        // 编辑器里的“curved mechanisms test”：合规矩；四扇门都在星球上变成弯方块；存下、读回来不变
        [Fact]
        public void TheCurvedMechanismsTestLevelIsValidAndItsDoorsAndPlatformAreCurvedBlocksOnThePlanet()
        {
            var bp = Levels.CurvedMechsTest();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            int p; var s = Open(bp, out p);
            int doors = 0;
            for (int k = 0; k < s.Terrain.Mech.Length; k++)
            {
                if (s.Terrain.Mech[k].Kind != MechKind.Door) continue;
                Terrain.BoxObj box; int room;
                Assert.True(s.Terrain.DoorCurved(k, out room, out box)); Assert.Equal(2, room);
                Assert.Equal(0f, box.Bottom, 2);
                doors++;
            }
            Assert.Equal(4, doors);
            Assert.Equal(4, s.Terrain.StaticBoxCount(2)); Assert.Equal(7, s.Terrain.BoxesIn(2).Length);   // 四扇门，后面是平台、水、箱子
            Idle(s, p, 0.3);
            Assert.True(s.MechOn(MechOf(s, MechKind.Receiver)), "the beam in the test level does not reach its receiver");
            Assert.Equal(2, s.Terrain.Rooms.RoomOfPoint(Levels.CurvedMechsTest().Goal));
        }

        // ARC-R168：星球房间的范围是离球心不超过“半径 + 9 级滞空的跳跃高度”的球，那也是它的天花板
        [Fact]
        public void APlanetRoomReachesNineFlightLevelsOfJumpAboveItsSurfaceAndThatIsItsCeiling()
        {
            var rules = new MatchRuleSet();
            Assert.Equal(rules.JumpHeight / rules.GravityScale(9), LevelBlueprint.PlanetCeiling, 4);   // 1.2 / 0.1 = 12 米（跳跃高度是占位）
            Assert.Equal(12f, LevelBlueprint.PlanetCeiling, 3);
            var rooms = new[] { new LevelRoom { Pos = new Vec3(60f, 24f, 60f), Half = new Vec3(20f, 20f, 20f), Floor = RoomFloor.Planet } };
            // 正对盒子面、离球面 5 米：原来出了盒子，现在算星球房间
            Assert.Equal(0, LevelBlueprint.RoomAt(rooms, new Vec3(60f, 24f, 85f)));
            Assert.Equal(0, LevelBlueprint.RoomAt(rooms, new Vec3(60f, 24f + 31.9f, 60f)));
            Assert.Equal(-1, LevelBlueprint.RoomAt(rooms, new Vec3(60f, 24f + 32.1f, 60f)));
            // 盒子的角（离球心 34.6 米）不算了：范围是球
            Assert.Equal(-1, LevelBlueprint.RoomAt(rooms, new Vec3(79.9f, 43.9f, 79.9f)));
            // 平的房间伸进星球的范围（盒子外、天花板以内）算重叠
            var bp = BigPlanet(null);
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            var near = new System.Collections.Generic.List<LevelRoom>(bp.Rooms) { new LevelRoom { Pos = new Vec3(60f, 24f, 88f), Half = new Vec3(4f, 4f, 3f), Floor = RoomFloor.Flat } };
            bp.Rooms = near.ToArray();
            Assert.Contains(bp.Validate(), m => m.Contains("overlap") && m.Contains("12 m above its surface"));   // 提示里的米数取一位小数
            // 对局里：在星球上往上飞（满级滞空）最高到 12 米
            bp = BigPlanet(null);
            int p; var sim = Open(bp, out p);
            Assert.Equal(12f, sim.Terrain.ShapeOf(2).Top, 3);
            PutAt(sim, p, OnBigPlanet(sim, 0f, 20f, 0f)); sim.E[p].M.Room = 2; sim.E[p].M.Y = 11f; sim.E[p].M.VelY = 20f;
            Step(sim, p, 0f, 0f);
            Assert.True(sim.E[p].M.Y <= 12f + 1e-4f, "rose through the planet room's ceiling: " + sim.E[p].M.Y);
            Assert.True(sim.E[p].M.Y > 11.5f);
        }

        // 正对盒子面的门（中心离球面 1.75 米）也在星球房间里（ARC-R168 之前它出了盒子）
        [Fact]
        public void ADoorFacingTheRoomBoxSideIsStillOnThePlanet()
        {
            var ed = LevelEditor.FromBlueprint(BigPlanet(null));
            int door = -1; for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == "door") door = k;
            int sw = -1; for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == "switch") sw = k;
            var d = ed.Place(door, 60f, 24f, 80f); var w = ed.Place(sw, 60f, 24f, 80f - 0.01f); ed.Move(w.Id, 74f, 38f, 60f);
            Assert.Null(ed.Connect(w.Id, d.Id));
            var bp = ed.ToBlueprint();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            var level = bp.Build(30);
            Assert.Single(level.Curved); Assert.Equal(2, level.Curved[0].Room); Assert.Equal(0f, level.Curved[0].Box.Bottom, 2);
        }

        // ------------------------------------------------------------------ ARC-R166：会动的方块体在球面上沿弧走

        /// <summary>大星球上一块平台：从 (1, 1, 0) 方向走到 (0, 1, 1) 方向（隔着 60 度的弧），6 秒一个来回。controlled：由一个开关控制（开关在 (-1, 1, 0) 方向）。</summary>
        static LevelBlueprint PlanetPlatform(bool controlled)
        {
            var ed = new LevelEditor { Name = "planet-platform", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException(name); };
            Func<string, Vec3, EditItem> at = (name, v) => ed.Place(piece(name), v.X, v.Y, v.Z);
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", new Vec3(12f + 8f * i, 1f, 12f + 8f * j));
            at("room 24x10", new Vec3(16f, 6f, 16f));
            var planet = at("room 24x10", new Vec3(60f, 24f, 60f)); planet.HalfX = 20f; planet.HalfY = 20f; planet.HalfZ = 20f; ed.NextFloor(planet.Id); if (InShell) ed.NextFloor(planet.Id);
            at("START", new Vec3(11f, 2.9f, 11f));
            var tp = at("teleporter", new Vec3(21f, 2.1f, 16f)); ed.MoveEnd(tp.Id, 41f, 24f, 60f);
            at("GOAL", new Vec3(60f, 24f, 41f));
            var plat = at("platform", OnPlanetDir(1f, 1f, 0f, 20f)); var to = OnPlanetDir(0f, 1f, 1f, 20f); ed.MoveEnd(plat.Id, to.X, to.Y, to.Z);
            if (controlled) Assert.Null(ed.Connect(at("switch", OnPlanetDir(-1f, 1f, 0f, 20f)).Id, plat.Id));
            return ed.ToBlueprint();
        }

        static float FromCentre(Vec3 p) { return (float)Math.Sqrt((p.X - 60f) * (p.X - 60f) + (p.Y - 24f) * (p.Y - 24f) + (p.Z - 60f) * (p.Z - 60f)); }

        [Fact]
        public void APlatformOnThePlanetGoesAlongTheArcAndCarriesWhoeverStandsOnIt()
        {
            var bp = PlanetPlatform(false);
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var level = bp.Build(30);
            Assert.Single(level.CurvedMovers); Assert.Equal(2, level.CurvedMovers[0].Room);
            Assert.Equal((float)(Math.PI / 3), level.CurvedMovers[0].Angle, 2);   // 60 度的弧
            Assert.Equal(0f, level.CurvedMovers[0].Rise, 2);
            Assert.Empty(level.Movers[0].Group.Local.Items);                       // 关卡坐标里没有它的方块
            int p; var s = Open(bp, out p);
            int still = s.Terrain.StaticBoxCount(2);
            Assert.Equal(still + 1, s.Terrain.BoxesIn(2).Length);
            var plat = s.Terrain.BoxesIn(2)[still];
            Assert.Equal(0f, plat.Bottom, 2); Assert.Equal(0.4f, plat.Top, 2);
            // 站到平台上，等它走半个来回（3 秒）：人跟着到了 (0, 1, 1) 方向那一头，一直站在平台顶上、贴着球面那么高
            PutAt(s, p, new Spot(2, Ground(s, 1f, 1f, 0f).Pos, plat.Top)); s.E[p].M.Y = plat.Top;
            float minAlt = 99f, maxAlt = -99f;
            for (int t = 0; t < 3 * s.Rules.TickHz - 2; t++) { Step(s, p, 0f, 0f); minAlt = Math.Min(minAlt, s.E[p].M.Y); maxAlt = Math.Max(maxAlt, s.E[p].M.Y); }
            Assert.Equal(2, (int)s.E[p].M.Room);
            Assert.InRange(minAlt, 0.35f, 0.45f); Assert.InRange(maxAlt, 0.35f, 0.45f);
            var end = s.Terrain.Rooms.ToRoom(OnPlanetDir(0f, 1f, 1f, 20f));
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(end.Pos, s.E[p].M.Pos) < 1.0f, "not carried to the other end: " + s.Terrain.ShapeOf(2).GroundDist(end.Pos, s.E[p].M.Pos));
            // 平台的中心一直在球面上（离球心 20 + 半个厚度），不走弦（弦的中点离球心只有 17.3 米）
            var mid = s.Terrain.MoverCentre(0);
            Assert.InRange(FromCentre(mid), 20.1f, 20.3f);
        }
    }
}
