// 场地形状按房间取（ARC-R155）。
// 第 1 步：房间表、取形状的唯一入口、不同房间的东西互相不算（所有玩法只有 0 号房间，行为不变由三份机器人对打基线保证）。
// 第 2 步：内部关卡里的星球、壳房间——人进得去、受指向 / 背离球心的重力、绕着球走；传送装置换房间；起点、检查点、终点带房间。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class RoomShapeTests
    {
        // ------------------------------------------------------------------ 第 1 步：结构

        [Fact]
        public void EveryArenaRuleSetGivesExactlyOneRoomAndTheMatchTerrainHoldsIt()
        {
            foreach (var r in new[] { MatchRuleSet.PublicArena(), MatchRuleSet.SphereArena(), MatchRuleSet.ShellArena() })
            {
                var rooms = r.MakeRooms();
                Assert.Equal(1, rooms.Count);
                var s = new Simulation(r);
                Assert.Equal(1, s.Terrain.RoomCount);
                Assert.Equal(rooms.Shape(0).Shell, s.Terrain.ShapeOf(Terrain.MainRoom).Shell);
                Assert.Equal(rooms.Shape(0).Sphere, s.Terrain.ShapeOf(Terrain.MainRoom).Sphere);
                Assert.Equal(rooms.Shape(0).Radius, s.Terrain.ShapeOf(Terrain.MainRoom).Radius);
                for (int i = 0; i < s.Count; i++) Assert.Equal(Terrain.MainRoom, (int)s.E[i].M.Room); // 开局全在主房间
            }
        }

        [Fact]
        public void RoomTableRefusesWhatItCannotHold()
        {
            var many = new LevelRoom[RoomTable.MaxRooms];   // 加上 0 号（房间外面）就超了一个
            for (int i = 0; i < many.Length; i++) many[i] = new LevelRoom { Pos = new Vec3(i, 1f, 1f), Half = new Vec3(0.4f, 0.4f, 0.4f) };
            Assert.Throws<ArgumentException>(() => RoomTable.ForLevel(many, 64f));
            Assert.Equal(RoomTable.MaxRooms, RoomTable.ForLevel(new LevelRoom[RoomTable.MaxRooms - 1], 64f).Count);
        }

        [Fact]
        public void ALevelTableHasTheOutsideAsRoomZeroAndASphereForEachCurvedRoom()
        {
            var t = RoomTable.ForLevel(new[]
            {
                new LevelRoom { Pos = new Vec3(10f, 5f, 10f), Half = new Vec3(8f, 4f, 8f), Floor = RoomFloor.Flat },
                new LevelRoom { Pos = new Vec3(40f, 6f, 10f), Half = new Vec3(8f, 5f, 7f), Floor = RoomFloor.Planet },
                new LevelRoom { Pos = new Vec3(40f, 6f, 40f), Half = new Vec3(6f, 6f, 6f), Floor = RoomFloor.Shell },
            }, 64f);
            Assert.Equal(4, t.Count);
            Assert.False(t.Shape(0).Shell); Assert.False(t.Shape(1).Shell);
            Assert.True(t.Shape(2).Sphere); Assert.True(t.Shape(2).Outer); Assert.Equal(5f, t.Shape(2).Radius); Assert.Equal(5f * RoomTable.SquarePerRadius, t.Shape(2).Chart, 3);   // 半径：三个方向里最小的半宽；摊开的正方形与球面一样大（一格约 1 米，ARC-R166）
            Assert.True(t.Shape(3).Sphere); Assert.False(t.Shape(3).Outer); Assert.Equal(6f, t.Shape(3).Radius);
            Assert.True(t.LevelSpace(0)); Assert.True(t.LevelSpace(1)); Assert.False(t.LevelSpace(2)); Assert.False(t.LevelSpace(3));
            Assert.Equal(0, t.RoomOfPoint(new Vec3(30f, 1f, 30f)));   // 不在任何房间里：房间外面
            Assert.Equal(1, t.RoomOfPoint(new Vec3(10f, 5f, 10f)));
            Assert.Equal(3, t.RoomOfPoint(new Vec3(40f, 6f, 40f)));
            // 平的房间：坐标就是关卡坐标
            var flat = t.ToRoom(new Vec3(12f, 3f, 9f));
            Assert.Equal(1, flat.Room); Assert.Equal(12f, flat.Pos.X); Assert.Equal(9f, flat.Pos.Z); Assert.Equal(3f, flat.Y);
            // 星球：球心 +X 方向 6 米处是离球面 1 米高；换回关卡坐标还是那一点。球的半径是最小的半宽（这里是上下方向的 5 米）。
            // “北极”上方出了盒子也还算星球房间，直到离球面 12 米（9 级滞空的跳跃高度，ARC-R168）
            var side = t.ToRoom(new Vec3(46f, 6f, 10f));
            Assert.Equal(2, side.Room); Assert.Equal(1f, side.Y, 4);
            var back = t.ToLevel(side);
            Assert.Equal(46f, back.X, 3); Assert.Equal(6f, back.Y, 3); Assert.Equal(10f, back.Z, 3);
            Assert.Equal(2, t.RoomOfPoint(new Vec3(40f, 11.5f, 10f)));
            Assert.Equal(0, t.RoomOfPoint(new Vec3(40f, 6f + 5f + LevelBlueprint.PlanetCeiling + 0.1f, 10f)));
            // 壳：球心正下方 5 米处是离内壁 1 米高（“上”朝向球心）
            var low = t.ToRoom(new Vec3(40f, 1f, 40f));
            Assert.Equal(3, low.Room); Assert.Equal(1f, low.Y, 4);
        }

        [Fact]
        public void CylinderGridStillWrapsUnderTheRoomTable()
        {
            var t = new Terrain(40f);
            t.SetRooms(RoomTable.Single(new ArenaShape(40f, 20f)));
            t.Set(1, 5, true);
            Assert.True(t.Solid(41, 5));   // 首尾相接：41 就是 1
            Assert.True(t.Solid(-39, 5));
            var flat = new Terrain(40f);
            flat.Set(1, 5, true);
            Assert.True(flat.Solid(41, 5)); // 平地：越界一律算实心（边界），与圆筒的“接上”不同
            Assert.False(flat.Solid(2, 5));
        }

        [Fact]
        public void ZonesOnlyCountInTheirOwnRoom()
        {
            var t = new Terrain(40f);
            t.SetRooms(RoomTable.ForLevel(new[] { new LevelRoom { Pos = new Vec3(30f, 5f, 30f), Half = new Vec3(5f, 5f, 5f) } }, 40f));
            var z = new ZoneVolume { Min = new Vec2(0f, 0f), Max = new Vec2(10f, 10f), Flags = ZoneFlags.SafeZone, Owner = 0, Room = 1 };
            Assert.True(z.Contains(1, new Vec2(5f, 5f), t));
            Assert.False(z.Contains(0, new Vec2(5f, 5f), t));       // 同一个坐标，另一个房间：不在区域里
            Assert.True(z.Overlaps(1, 5f, 5f, 0.5f, t));
            Assert.False(z.Overlaps(0, 5f, 5f, 0.5f, t));
            var zones = new List<ZoneVolume> { z };
            Assert.True(PlayerMotor.InsideOwnSafeZone(1, new Vec2(5f, 5f), zones, 0, t));
            Assert.False(PlayerMotor.InsideOwnSafeZone(0, new Vec2(5f, 5f), zones, 0, t));
        }

        [Fact]
        public void FieldObjectsInAnotherRoomNeitherStopAttacksNorCarryPeople()
        {
            var rules = MatchRuleSet.PublicArena();
            var f = new MotorField();
            // 一块有顶面、有实体的敌方掩体放在 1 号房间
            f.Add(new Obstacle { Kind = SecondaryKind.Barrier, Flags = ObjFlags.Solid, Faction = 1, Room = 1, Pos = new Vec2(10f, 10f), Facing = 0f, Width = 4f, Body = 1f, Top = 1f });
            Vec2 a = new Vec2(8f, 10f), b = new Vec2(12f, 10f);
            Assert.True(f.StopsAttack(rules, 1, 0, a, b));           // 1 号房间里穿过它的一击：挡下
            Assert.False(f.StopsAttack(rules, 0, 0, a, b));          // 0 号房间里的这一击：碰不到 1 号房间的屏障
            Assert.True(f.TopUnder(1, new Vec2(10f, 10f), 1f) > 0f); // 1 号房间：顶面能站
            Assert.True(float.IsNegativeInfinity(f.TopUnder(0, new Vec2(10f, 10f), 1f))); // 0 号房间：脚下没有它
        }

        [Fact]
        public void MotorStatesInDifferentRoomsNeverMatch()
        {
            var a = new MotorState { Room = 0, Pos = new Vec2(3f, 3f) };
            var b = a; b.Room = 1;
            float err;
            Assert.True(MotorState.Same(in a, in a, ArenaShape.Flat, 0.05f, out err));
            Assert.False(MotorState.Same(in a, in b, ArenaShape.Flat, 0.05f, out err)); // 位置一样也不算：房间不同，坐标不是一回事
            Assert.True(float.IsPositiveInfinity(err));
        }

        // ------------------------------------------------------------------ 第 2 步：星球、壳的房间

        /// <summary>
        /// 测试关：1 号房间（平的）有地面、起点和两台传送装置；2 号房间是星球（半径 5 米），里面只有传送装置的另一头、一个检查点和终点；
        /// 3 号房间是壳（半径 5 米），里面只有第二台传送装置的另一头。
        /// </summary>
        static LevelBlueprint CurvedRooms(string onPlanet = null, float y = 6f, float z = 10f)
        {
            var bp = Levels.CurvedRoomsTest();
            if (onPlanet == null) return bp;
            var ed = LevelEditor.FromBlueprint(bp);
            int k = 0; while (LevelEditor.Catalogue[k].Name != onPlanet) k++;
            ed.Place(k, 60f, y, z);   // 星球的 -Z 一侧：编辑器贴着球面摆（ARC-R165）
            return ed.ToBlueprint();
        }

        uint seq = 1;
        void Step(Simulation s, int p, float mx, float mz)
        {
            s.SubmitInput(p, InputCmd.From(new Vec2(mx, mz), 0f, 0), seq++, 0, -1f);
            s.Step();
        }
        void Idle(Simulation s, int p, double sec) { for (int t = 0; t < sec * s.Rules.TickHz; t++) Step(s, p, 0f, 0f); }

        Simulation Open(LevelBlueprint bp, out int p)
        {
            string name = SolidLevels.Register(bp);
            var s = new Simulation(MatchRuleSet.Create(MatchRuleSet.InnerLevelPrefix + name, new MatchParams { Seed = 1, DynamicJoin = true }));
            p = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            return s;
        }

        static void PutAt(Simulation s, int e, Spot at)
        {
            s.E[e].M.Room = (byte)at.Room; s.E[e].M.Pos = at.Pos; s.E[e].M.Y = at.Y; s.E[e].M.PeakY = at.Y; s.E[e].M.Vel = new Vec2(0f, 0f); s.E[e].M.VelY = 0f; s.E[e].M.SafeLeft = 0;
        }

        // 第 3 步（ARC-R156、R158）起方块体可以放进去；ARC-R166 起守卫、车也可以；ARC-R167 起触发器、门也可以；会动的方块体、别的机关还不行
        [Fact]
        public void CurvedRoomsAcceptBlocksGuardsMechanismsAndWaterButNotTurningMovers()
        {
            var bp = CurvedRooms();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(RoomFloor.Planet, bp.Rooms[1].Floor); Assert.Equal(RoomFloor.Shell, bp.Rooms[2].Floor);
            var withBlock = CurvedRooms("block 2x2", 6f, 10f).Validate();
            Assert.True(withBlock.Count == 0, string.Join(" | ", withBlock));
            var plate = CurvedRooms("plate (stays)", 6f, 10f).Validate();
            Assert.True(plate.Count == 0, string.Join(" | ", plate));
            var turning = CurvedRooms("platform", 6f, 10f); turning.Movers[0].YawDegPerSec = 30f;
            Assert.Contains(turning.Validate(), m => m.StartsWith("mover") && m.Contains("cannot turn there yet"));
            // 检查点离开球面（悬在半空）也不行：和平的房间里“要站在方块体顶面上”同一条
            bp.Checkpoints[0] = new Vec3(66f, 6f, 16f);
            var floating = bp.Validate();
            Assert.True(floating.Count == 1 && floating[0].Contains("checkpoint 0") && floating[0].Contains("planet floor of room 2"), string.Join(" | ", floating));
        }

        [Fact]
        public void TheMatchHasAShapeForEachRoomAndThePlayerStartsInTheFlatOne()
        {
            int p; var s = Open(CurvedRooms(), out p);
            Assert.Equal(4, s.Terrain.RoomCount);
            Assert.True(s.Terrain.ShapeOf(2).Sphere && s.Terrain.ShapeOf(2).Outer && s.Terrain.ShapeOf(2).Radius == 5f);
            Assert.True(s.Terrain.ShapeOf(3).Sphere && !s.Terrain.ShapeOf(3).Outer);
            Assert.Equal(1, (int)s.E[p].M.Room);   // 起点在 1 号房间
            Idle(s, p, 0.5);
            Assert.Equal(1, (int)s.E[p].M.Room);
            Assert.Equal(2f, s.E[p].M.Y, 2);       // 站在 1 号房间的地面上（关卡坐标）
        }

        // 第 4 步（ARC-R161）：客户端的预测不做传送。服务器把人送走时运动状态里的 Warps 加一，客户端据此认出“是服务器送走的”：
        // 从服务器状态起重放，不算预测错了；之后在星球上走，预测与服务器一致
        [Fact]
        public void AClientIsTeleportedOntoThePlanetWithoutACorrectionAndThenPredictsWalkingOnIt()
        {
            string name = SolidLevels.Register(CurvedRooms());
            var rules = MatchRuleSet.Create(MatchRuleSet.InnerLevelPrefix + name, new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new InnerTests.NetPipe(); var buf = new byte[4096];
            int id = host.Connect(pipe);
            var core = pipe.Core;
            host.Receive(id, buf, core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            double now = 0;
            Action<int, Vec2> run = (ticks, move) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / rules.TickHz; pipe.Now = now;
                    int n = core.Tick(now, move, 0f, 0, buf);
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            run(5, new Vec2(0f, 0f));
            if (core.Entity < 0) host.Receive(id, buf, core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
            run(30, new Vec2(0f, 0f));
            var sim = host.Sim; int e = core.Entity;
            Assert.True(e >= 0);
            Assert.Equal(1, (int)sim.E[e].M.Room);
            int corrections = core.M.Corrections;
            // 走到通往星球的传送装置（21, 16）上
            for (int k = 0; k < 400 && sim.E[e].M.Room == 1; k++)
            {
                var to = new Vec2(21f - sim.E[e].M.Pos.X, 16f - sim.E[e].M.Pos.Z);
                run(1, to.LenSq > 0.04f ? to * (1f / (float)Math.Sqrt(to.LenSq)) : new Vec2(0f, 0f));
            }
            Assert.Equal(2, (int)sim.E[e].M.Room);
            Assert.Equal(1, (int)sim.E[e].M.Warps);
            run(20, new Vec2(0f, 0f));
            Assert.Equal(2, (int)core.Predicted.Room);
            Assert.Equal(1, core.M.Warps);
            // 在星球上绕着走 3 秒
            run(90, new Vec2(1f, 0f));
            run(10, new Vec2(0f, 0f));
            Assert.Equal(corrections, core.M.Corrections);
            Assert.True(sim.E[e].Alive);
            Assert.Equal(2, (int)core.Predicted.Room);
            Assert.True(sim.Terrain.ShapeOf(2).GroundDist(sim.E[e].M.Pos, core.Predicted.Pos) < 0.01f);
            Assert.Equal(sim.E[e].M.Y, core.Predicted.Y, 2);
        }

        [Fact]
        public void TheTeleporterTakesYouOntoThePlanetWhereGravityPullsToItsCentreAndYouCanWalkAround()
        {
            int p; var s = Open(CurvedRooms(), out p);
            Idle(s, p, 0.3);
            s.E[p].M.Pos = new Vec2(21f, 16f); s.E[p].M.Y = 2.1f; s.E[p].M.PeakY = 2.1f;
            Idle(s, p, 0.2);
            Assert.Equal(2, (int)s.E[p].M.Room);                      // 换到了星球的房间
            var landing = s.Terrain.Rooms.ToRoom(new Vec3(54.6f, 6f, 16f));
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(landing.Pos, s.E[p].M.Pos) < 0.5f);
            Idle(s, p, 1.0);
            Assert.Equal(0f, s.E[p].M.Y, 2);                          // 落到球面上：高度 0 是贴着球面（重力指向球心）
            // 绕着星球走：一直往前，高度一直贴着球面，走过的地面路程不短
            Vec2 from = s.E[p].M.Pos;
            for (int t = 0; t < 2 * s.Rules.TickHz; t++)
            {
                Step(s, p, 1f, 0f);
                Assert.True(Math.Abs(s.E[p].M.Y) < 0.05f, "tick " + t + ": left the surface, height " + s.E[p].M.Y);
            }
            Assert.Equal(2, (int)s.E[p].M.Room);
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(from, s.E[p].M.Pos) > 3f, "walked only " + s.Terrain.ShapeOf(2).GroundDist(from, s.E[p].M.Pos) + " m");
            // 星球上掉不下去：失败线是关卡坐标里的高度，只在平的房间里算
            Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
        }

        [Fact]
        public void TheShellRoomPullsYouOntoItsInnerWall()
        {
            int p; var s = Open(CurvedRooms(), out p);
            Idle(s, p, 0.3);
            s.E[p].M.Pos = new Vec2(21f, 22f); s.E[p].M.Y = 2.1f; s.E[p].M.PeakY = 2.1f;
            Idle(s, p, 0.2);
            Assert.Equal(3, (int)s.E[p].M.Room);
            Idle(s, p, 1.0);
            Assert.Equal(0f, s.E[p].M.Y, 2);   // 落到内壁上（重力背离球心）
            Assert.Equal(0, s.InnerFails[s.SlotOf[p]]);
        }

        [Fact]
        public void ACheckpointOnThePlanetIsWhereYouComeBackAndTheGoalThereClearsTheLevel()
        {
            int p; var s = Open(CurvedRooms(), out p);
            Idle(s, p, 0.3);
            int q = s.SlotOf[p];
            // 同样的地面坐标、同样的高度，但在 3 号房间（壳）里：碰不到星球上的检查点
            var cp = s.Terrain.Rooms.ToRoom(new Vec3(65f, 6f, 16f));
            Assert.Equal(2, cp.Room);
            PutAt(s, p, new Spot(3, cp.Pos, cp.Y));
            Idle(s, p, 0.2);
            Assert.True(s.E[p].Alive);
            Assert.Equal(-1, s.InnerCheckpoint);
            // 在星球上走到检查点跟前：记下
            PutAt(s, p, cp);
            Idle(s, p, 0.2);
            Assert.Equal(0, s.InnerCheckpoint);
            Assert.Equal(2, s.InnerMark(p).Room);
            // 倒下：回到星球上的那个检查点
            s.Damage(-1, -1, 0, p, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e6f, 0, 0, -1);
            Assert.False(s.E[p].Alive);
            Idle(s, p, s.Rules.RespawnSec + 0.5);
            Assert.True(s.E[p].Alive);
            Assert.Equal(2, (int)s.E[p].M.Room);
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(cp.Pos, s.E[p].M.Pos) < 0.5f);
            // 终点也在星球上
            Assert.True(s.InnerClearedTick < 0);
            PutAt(s, p, s.Terrain.Rooms.ToRoom(new Vec3(60f, 6f, 21.5f)));
            Idle(s, p, 0.2);
            Assert.True(s.InnerClearedTick >= 0);
        }
    
        // ------------------------------------------------------------------ 第 3 步：球面房间里的方块体跟着球面弯（ARC-R156、R158、R162）

        /// <summary>星球（2 号房间，半径 5 米，球心在关卡的 (60, 6, 16)）-Z 一侧放一块 2x2 的方块：中心离球面 1 米，所以底面贴着球面、顶面离球面 2 米。</summary>
        static LevelBlueprint BlockOnPlanet() { return CurvedRooms("block 2x2", 6f, 10f); }

        [Fact]
        public void ABlockInAPlanetRoomBecomesACurvedBlockOfThatRoomAndLeavesTheFlatSolids()
        {
            var bp = BlockOnPlanet();
            var level = bp.Build(30);
            Assert.Single(level.Curved);
            Assert.Equal(2, level.Curved[0].Room);
            Assert.Equal(0f, level.Curved[0].Box.Bottom, 3); Assert.Equal(2f, level.Curved[0].Box.Top, 3);
            Assert.Equal(bp.Solids.Length - 1, level.Statics.Items.Length);
            foreach (var st in level.Statics.Items) Assert.True(st.Centre.X < 40f, "a flat solid is in the planet room: " + st.Centre.X);
            int p; var s = Open(bp, out p);
            Assert.Single(s.Terrain.BoxesIn(2));
            Assert.Empty(s.Terrain.BoxesIn(1)); Assert.Empty(s.Terrain.BoxesIn(3));
        }

        [Fact]
        public void TheCurvedBlockStopsShotsAndSightAndCanBeStoodOn()
        {
            int p; var s = Open(BlockOnPlanet(), out p);
            var t = s.Terrain; var shape = t.ShapeOf(2);
            var top = t.Rooms.ToRoom(new Vec3(60f, 6f, 10f));          // 方块的中心
            Assert.Equal(2, top.Room); Assert.Equal(1f, top.Y, 3);
            Assert.True(t.BlocksAt(2, top.Pos, 1f));                   // 方块里面
            Assert.False(t.BlocksAt(2, top.Pos, 2.5f));                // 顶面上方
            Assert.False(t.BlocksAt(3, top.Pos, 1f));                  // 同样的坐标在壳房间里：没有方块
            Assert.Equal(2f, t.Ground(2, top.Pos.X, top.Pos.Z, 0.4f, 3f), 3);   // 站在顶面上
            // 隔着方块的两边互相看不见；绕开它就看得见
            Vec2 a, b, c; float ay, by, cy;
            shape.FromLocal(top.Pos, 0f, new Vec2(-3f, 0f), 0f, out a, out ay);
            shape.FromLocal(top.Pos, 0f, new Vec2(3f, 0f), 0f, out b, out by);
            shape.FromLocal(top.Pos, 0f, new Vec2(-3f, 2.5f), 0f, out c, out cy);
            Assert.False(t.Los(2, a, b));
            Assert.True(t.Los(2, a, c));
            // 人放在顶面上方：落在顶面上站住
            PutAt(s, p, new Spot(2, top.Pos, 2.6f));
            Idle(s, p, 1.0);
            Assert.True(s.E[p].Alive);
            Assert.Equal(2f, s.E[p].M.Y, 2);
        }

        [Fact]
        public void WalkingIntoTheCurvedBlockStopsAtItsSide()
        {
            int p; var s = Open(BlockOnPlanet(), out p);
            var shape = s.Terrain.ShapeOf(2);
            var centre = s.Terrain.Rooms.ToRoom(new Vec3(60f, 6f, 10f));
            Vec2 from; float fy;
            shape.FromLocal(centre.Pos, 0f, new Vec2(-4f, 0f), 0f, out from, out fy);   // 方块边上 3 米、地面上
            var box = s.Terrain.BoxesIn(2)[0];
            PutAt(s, p, new Spot(2, from, 0f));
            Idle(s, p, 0.3);
            float before = shape.GroundDist(s.E[p].M.Pos, centre.Pos);
            // 朝着方块走 2 秒：每一步按人脚下的坐标系朝方块的方向
            for (int k = 0; k < 60; k++)
            {
                Vec2 rel; float relY;
                shape.Local(s.E[p].M.Pos, s.E[p].M.Y, centre.Pos, 0f, out rel, out relY);
                float l = (float)Math.Sqrt(rel.LenSq);
                Step(s, p, rel.X / l, rel.Z / l);
            }
            float after = shape.GroundDist(s.E[p].M.Pos, centre.Pos);
            Assert.True(after < before - 1f, "did not walk towards the block: " + before + " -> " + after);
            Assert.True(after >= Math.Min(box.HalfU, box.HalfV) + 0.3f, "walked into the block: " + after);
            Assert.True(s.E[p].M.Y < 0.1f, "climbed onto the block: y=" + s.E[p].M.Y);
            Assert.True(s.E[p].Alive);
        }

        // ARC-R164（用户 2026-12-12 23:06：“应该改成和平地一致，符合大脑直觉”）：斜着顶着弯方块走，顺着它的墙面滑过去，不卡住
        [Fact]
        public void WalkingSlantwiseIntoTheCurvedBlockSlidesAlongItsSide()
        {
            // 方块转 30 度（和走路的两个方向都不平行：两个方向分开试的老办法在这里会卡住）
            var bp = BlockOnPlanet(); bp.Solids[bp.Solids.Length - 1].Yaw = 30f;
            int p; var s = Open(bp, out p);
            var shape = s.Terrain.ShapeOf(2);
            var centre = s.Terrain.Rooms.ToRoom(new Vec3(60f, 6f, 10f));
            var bx = s.Terrain.BoxesIn(2)[0];
            // 离方块 -U 那一面 1.2 米（按方块自己的朝向）
            V3 eu0, up0, ev0; shape.Frame(centre.Pos, out eu0, out up0, out ev0);
            Vec2 off = new Vec2(V3.Dot(bx.Eu, eu0), V3.Dot(bx.Eu, ev0)) * -2.2f;
            Vec2 from; float fy;
            shape.FromLocal(centre.Pos, 0f, off, 0f, out from, out fy);
            PutAt(s, p, new Spot(2, from, 0f));
            Idle(s, p, 0.3);
            float walked = 0f; Vec2 last = s.E[p].M.Pos;
            // 朝方块的那一面偏 20 度走（方向一开始定下，之后不变）：大半顶着墙、小半沿着墙——平地上这样会顺着墙慢慢滑过去
            Vec2 rel0; float relY0;
            shape.Local(s.E[p].M.Pos, s.E[p].M.Y, centre.Pos, 0f, out rel0, out relY0);
            float a = (float)Math.Atan2(rel0.Z, rel0.X) + 0.35f;
            for (int k = 0; k < 60; k++)
            {
                Step(s, p, (float)Math.Cos(a), (float)Math.Sin(a));
                if (k >= 30) walked += shape.GroundDist(last, s.E[p].M.Pos);   // 后一秒（已经贴上墙了）走了多远
                last = s.E[p].M.Pos;
            }
            var box = s.Terrain.BoxesIn(2)[0];
            Assert.True(walked > 1.2f, "stuck against the block: walked " + walked + " m in the last second");
            Assert.True(shape.GroundDist(s.E[p].M.Pos, centre.Pos) >= Math.Min(box.HalfU, box.HalfV) + 0.3f, "walked into the block");
            Assert.True(s.E[p].M.Y < 0.1f);
        }

        [Fact]
        public void BlocksInCurvedRoomsCannotBeTiltedOrHidden()
        {
            var tilted = BlockOnPlanet(); tilted.Solids[tilted.Solids.Length - 1].Pitch = 20f;
            Assert.Contains(tilted.Validate(), m => m.Contains("cannot be tilted"));
            var hidden = BlockOnPlanet(); hidden.HiddenSolids = new[] { hidden.Solids.Length - 1 };
            Assert.Contains(hidden.Validate(), m => m.Contains("cannot be hidden"));
        }

        // ------------------------------------------------------------------ 壳里（站在内壁上）：同样的机关、物体，同一套（ARC-R170）

    }
}
