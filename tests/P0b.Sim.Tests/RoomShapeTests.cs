// 场地形状按房间取（ARC-R155）。
// 第 1 步：房间表、取形状的唯一入口、不同房间的东西互相不算（所有玩法只有 0 号房间，行为不变由三份机器人对打基线保证）。
// 第 2 步：内部关卡里的星球、壳房间——人进得去、受指向 / 背离球心的重力、绕着球走；传送装置换房间；起点、检查点、终点带房间。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class RoomShapeTests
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

        // 编辑器里的“curved blocks test”：合规矩，星球上三块、壳里两块，平的方块体里没有它们
        [Fact]
        public void TheCurvedBlocksTestLevelIsValidAndPutsItsBlocksIntoTheRightRooms()
        {
            var bp = Levels.CurvedBlocksTest();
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
            var ed = LevelEditor.FromBlueprint(Levels.CurvedRoomsTest());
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

        [Fact]
        public void ASwitchOnThePlanetDrivesAPlatformThereAndItStopsWhenSwitchedOff()
        {
            var bp = PlanetPlatform(true);
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            var start = s.Terrain.MoverCentre(0);
            Idle(s, p, 1.0);
            var still = s.Terrain.MoverCentre(0);
            Assert.True((still - start).Len < 1e-3f, "the platform moved without its switch");
            // 开关在 (-1, 1, 0) 方向：拿剑站到旁边打一下（直接把开关的状态设成通，开关挨打在别的测试里查过）
            int sw = MechOf(s, MechKind.Switch); s.MechState[sw] = 1;
            Idle(s, p, 1.0);
            var moved = s.Terrain.MoverCentre(0);
            Assert.True((moved - start).Len > 2f, "the switched-on platform did not move");
            Assert.InRange(FromCentre(moved), 20.1f, 20.3f);
            s.MechState[sw] = 0;
            Idle(s, p, 0.2); var a = s.Terrain.MoverCentre(0); Idle(s, p, 1.0);
            Assert.True((s.Terrain.MoverCentre(0) - a).Len < 1e-3f, "the platform kept going after its switch went off");
        }

        // 客户端站在球面上的平台上被带着走：预测与服务器一致，不算预测错了（与服务器同一段 Terrain.Carry）
        [Fact]
        public void AClientRidingAPlatformOnThePlanetPredictsItWithoutCorrections()
        {
            string name = SolidLevels.Register(PlanetPlatform(false));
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
            // 服务器把人送到平台顶上（算一次传送，客户端认得出来，不算预测错了）。平台此刻在哪一头不要紧：放在它此刻的中心正上方
            var plat = sim.Terrain.BoxesIn(2)[sim.Terrain.StaticBoxCount(2)];
            Vec2 chart; float alt; var shape = sim.Terrain.ShapeOf(2);
            shape.ToChart(plat.Base.X, plat.Base.Y, plat.Base.Z, out chart, out alt);
            PutAt(sim, e, new Spot(2, chart, plat.Top)); sim.E[e].M.Warps = (byte)((sim.E[e].M.Warps + 1) & MotorState.WarpMask);
            run(20, new Vec2(0f, 0f));
            Assert.Equal(2, (int)core.Predicted.Room);
            int corrections = core.M.Corrections;
            var start = sim.E[e].M.Pos;
            // 站着被带 4 秒（来回走的平台 6 秒一个来回），再在上面走两步
            run(120, new Vec2(0f, 0f));
            Assert.True(shape.GroundDist(start, sim.E[e].M.Pos) > 5f, "the server did not carry the player");
            Assert.InRange(sim.E[e].M.Y, 0.35f, 0.45f);
            run(10, new Vec2(0.3f, 0f)); run(15, new Vec2(0f, 0f));
            Assert.Equal(corrections, core.M.Corrections);
            Assert.True(shape.GroundDist(sim.E[e].M.Pos, core.Predicted.Pos) < 0.05f, "prediction drifted: " + shape.GroundDist(sim.E[e].M.Pos, core.Predicted.Pos));
            Assert.Equal(sim.E[e].M.Y, core.Predicted.Y, 2);
        }

        // 球面房间里单位互相挤开：距离按球面量，地面坐标展开的接缝两边也挤得开
        [Fact]
        public void TwoGuardsOnThePlanetArePushedApartEvenAcrossTheChartSeam()
        {
            var ed = LevelEditor.FromBlueprint(BigPlanet("guard (melee)"));
            int gp = -1; for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == "guard (melee)") gp = k;
            ed.Place(gp, 60f, 24f, 79f);
            var bp = ed.ToBlueprint();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            var g = new System.Collections.Generic.List<int>(); for (int i = 0; i < s.Count; i++) if (s.E[i].Posted) g.Add(i);
            Assert.Equal(2, g.Count);
            var shape = s.Terrain.ShapeOf(2);
            // 找一对地面坐标隔得远、球面上却挨着的点（展开的接缝两边）：从正方形的边上往外走一小步，换回地面坐标
            Vec2 a = default(Vec2), b = default(Vec2); bool found = false;
            for (int t = 1; t < 20 && !found; t++)
                foreach (var edge in new[] { new Vec2(0.05f, shape.Chart * t / 20f), new Vec2(shape.Chart * t / 20f, 0.05f), new Vec2(shape.Chart - 0.05f, shape.Chart * t / 20f), new Vec2(shape.Chart * t / 20f, shape.Chart - 0.05f) })
                {
                    V3 eu, up, ev; shape.Frame(edge, out eu, out up, out ev);
                    foreach (var dir in new[] { eu, eu * -1f, ev, ev * -1f })
                    {
                        V3 w = (shape.World(edge, 0f) + dir * 0.25f).Normalized * shape.Radius;
                        Vec2 pb; float yb; shape.ToChart(w.X, w.Y, w.Z, out pb, out yb);
                        if (Math.Sqrt(Vec2.DistSq(edge, pb)) > 8f) { a = edge; b = pb; found = true; break; }
                    }
                    if (found) break;
                }
            Assert.True(found, "no seam found");
            PutAt(s, g[0], new Spot(2, a, 0f)); PutAt(s, g[1], new Spot(2, b, 0f));
            PutAt(s, p, OnBigPlanet(s, -20f, 0f, 0f));   // 人在星球另一边，守卫不追
            float before = shape.GroundDist(s.E[g[0]].M.Pos, s.E[g[1]].M.Pos);
            Step(s, p, 0f, 0f);
            float after = shape.GroundDist(s.E[g[0]].M.Pos, s.E[g[1]].M.Pos);
            Assert.True(after > before + 0.2f, "not pushed apart: " + before + " -> " + after);
            Assert.InRange(s.E[g[0]].M.Y, -0.05f, 0.05f);
        }

        // 星球上的跷跷板：两块板在中心两侧、按球面的“上”升降；站上一头，这一头下去、另一头上来
        [Fact]
        public void ASeesawOnThePlanetTipsTowardTheSideSomeoneStandsOn()
        {
            var ed = LevelEditor.FromBlueprint(BigPlanet(null));
            int sp = -1; for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == "seesaw") sp = k;
            var at = OnPlanetDir(1f, 1f, 0f, 20f); ed.Place(sp, at.X, at.Y, at.Z);
            var bp = ed.ToBlueprint();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var level = bp.Build(30);
            Assert.Equal(2, level.CurvedMovers.Length);
            foreach (var cm in level.CurvedMovers) { Assert.Equal(0f, cm.Angle, 3); Assert.Equal(-2f * LevelEditor.SeesawTravel, cm.Rise, 2); }   // 只按球面的上下走
            int p; var s = Open(bp, out p);
            int still = s.Terrain.StaticBoxCount(2);
            Func<int, Terrain.BoxObj> pad = k => s.Terrain.BoxesIn(2)[still + k];
            Assert.Equal(pad(0).Top, pad(1).Top, 3);                                  // 一开始两头一样高
            Assert.Equal(2f * 0.2f + LevelEditor.SeesawTravel, pad(0).Top, 2);       // 编辑器把跷跷板抬到“板走到最低时刚好贴着球面”
            var shape = s.Terrain.ShapeOf(2);
            Assert.True((pad(0).Base - pad(1).Base).Len > 2f, "the two pads are not on either side");
            // 站到第一块板上
            Vec2 c0; float y0; shape.ToChart(pad(0).Base.X, pad(0).Base.Y, pad(0).Base.Z, out c0, out y0);
            PutAt(s, p, new Spot(2, c0, pad(0).Top));
            float top0 = pad(0).Top, top1 = pad(1).Top;
            Idle(s, p, 1.0);
            Assert.True(pad(0).Top < top0 - 0.5f, "the pad stood on did not go down");
            Assert.True(pad(1).Top > top1 + 0.5f, "the other pad did not come up");
            Assert.Equal(pad(0).Top, s.E[p].M.Y, 1);                                  // 人跟着板下去，还站在板上
            Idle(s, p, 1.0);
            Assert.InRange(pad(0).Bottom, -0.01f, 0.01f);                             // 走到最低：板底贴着球面，不钻进去
        }

        // ------------------------------------------------------------------ 范围类机关在球面上（在机关那一处的切平面里算）

        /// <summary>大星球上 (1, 1, 0) 方向放 what（别的东西都在星球的另一边）。</summary>
        static LevelBlueprint PlanetZone(string what, Action<LevelEditor, EditItem> more = null)
        {
            var ed = LevelEditor.FromBlueprint(BigPlanet(null));
            int k = -1; for (int i = 0; i < LevelEditor.Catalogue.Length; i++) if (LevelEditor.Catalogue[i].Name == what) k = i;
            var at = OnPlanetDir(1f, 1f, 0f, 20f);
            var it = ed.Place(k, at.X, at.Y, at.Z);
            if (more != null) more(ed, it);
            return ed.ToBlueprint();
        }

        [Fact]
        public void ABouncePadOnThePlanetLaunchesYouStraightAwayFromIt()
        {
            var bp = PlanetZone("bounce pad");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            PutAt(s, p, Ground(s, 1f, 1f, 0f));
            float top = 0f;
            for (int t = 0; t < 30; t++) { Step(s, p, 0f, 0f); top = Math.Max(top, s.E[p].M.Y); }
            Assert.InRange(top, 3.5f, 4.5f);                       // 弹到 Power（4 米）高，按球面的上量
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(Ground(s, 1f, 1f, 0f).Pos, s.E[p].M.Pos) < 0.2f, "the pad threw the player sideways");
        }

        [Fact]
        public void AnUpwardWindOnThePlanetLiftsYouAndALowGravityZoneLetsYouJumpHigher()
        {
            var bp = PlanetZone("wind (fan)");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            var home = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[MechOf(s, MechKind.Wind)].Pos);
            Assert.Equal(3f, home.Y, 2);                            // 气流的中心离球面半个高度
            PutAt(s, p, Ground(s, 1f, 1f, 0f));
            Idle(s, p, 1.0);
            Assert.True(s.E[p].M.Y > 2f, "the wind did not lift the player: " + s.E[p].M.Y);
            Assert.True(s.Terrain.ShapeOf(2).GroundDist(home.Pos, s.E[p].M.Pos) < 0.3f, "the upward wind blew the player sideways");
            // 低重力：同样起跳，跳得比平时高
            var low = PlanetZone("low gravity");
            Assert.True(low.Validate().Count == 0, string.Join(" | ", low.Validate()));
            int q; var s2 = Open(low, out q);
            PutAt(s2, q, Ground(s2, 1f, 1f, 0f));
            s2.SubmitInput(q, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s2.Step();
            float peak = 0f; for (int t = 0; t < 60; t++) { Step(s2, q, 0f, 0f); peak = Math.Max(peak, s2.E[q].M.Y); }
            Assert.True(peak > s2.Rules.JumpHeight * 2f, "low gravity did not let the jump go higher: " + peak);
        }

        [Fact]
        public void ARailOnThePlanetCarriesYouToItsOtherEndAlongTheSphere()
        {
            var to = OnPlanetDir(1f, 1f, 0.35f, 20f);
            var bp = PlanetZone("rail (slide)", (ed, it) => ed.MoveEnd(it.Id, to.X, to.Y, to.Z));
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            var rail = s.Terrain.Mech[MechOf(s, MechKind.Rail)];
            var a = s.Terrain.Rooms.ToRoom(rail.Pos); var b = s.Terrain.Rooms.ToRoom(rail.Track.B);
            PutAt(s, p, new Spot(2, a.Pos, a.Y));
            Idle(s, p, 1.5);
            var shape = s.Terrain.ShapeOf(2);
            Assert.True(shape.GroundDist(b.Pos, s.E[p].M.Pos) < 0.5f, "not carried to the rail's end: " + shape.GroundDist(b.Pos, s.E[p].M.Pos));
            Assert.InRange(s.E[p].M.Y, -0.05f, 0.6f);
        }

        // 摆荡点升到星球上空（编辑器按那里的“上”升高），人在它下面按住跳跃就挂住、掉不下去
        [Fact]
        public void ASwingPointRaisedAboveThePlanetHoldsYouUpWhileYouHoldJump()
        {
            var bp = PlanetZone("swing point", (ed, it) =>
            {
                ed.Raise(it.Id, 4f, true);
                Assert.Equal(4.3f, ed.CurvedTable().ToRoom(it.Pos).Y, 2);
                var drag = OnPlanetDir(1f, 1f, 0.02f, 20f); ed.Move(it.Id, drag.X, drag.Y, drag.Z);   // 拖着走：高度不变
                Assert.Equal(4.3f, ed.CurvedTable().ToRoom(it.Pos).Y, 2);
            });
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            var pt = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[MechOf(s, MechKind.Swing)].Pos);
            PutAt(s, p, new Spot(2, pt.Pos, 1.8f));
            for (int t = 0; t < 30; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step(); }
            Assert.True(s.E[p].M.Y > 1.0f, "fell off the swing point: " + s.E[p].M.Y);
            for (int t = 0; t < 45; t++) Step(s, p, 0f, 0f);   // 松开：掉回球面
            Assert.InRange(s.E[p].M.Y, -0.05f, 0.05f);
        }

        // 星球上的尖刺：底贴着球面；踩上去挨打，走开不挨；存下读回不变
        [Fact]
        public void SpikesOnThePlanetSitOnItAndHurtWhoeverStepsOnThem()
        {
            var bp = PlanetZone("spikes");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            int p; var s = Open(bp, out p);
            int k = MechOf(s, MechKind.Hazard);
            var centre = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[k].Track.A);
            Assert.Equal(2, centre.Room); Assert.Equal(0.2f, centre.Y, 2);          // 中心离球面半个高度
            PutAt(s, p, Ground(s, 1f, 1f, 0.3f));                                  // 旁边（4 米外）
            float shield = s.E[p].Shield;
            Idle(s, p, 0.5);
            Assert.Equal(shield, s.E[p].Shield);
            PutAt(s, p, Ground(s, 1f, 1f, 0f));
            Idle(s, p, 0.2);
            Assert.True(s.E[p].Shield < shield || !s.E[p].Alive, "the spikes did not hurt");
        }

        // 星球上来回走的横杆：沿着它自己那一处的切平面从一头走到另一头，走过的地方的人挨打
        [Fact]
        public void AMovingObstacleOnThePlanetSweepsAcrossAndHitsPeopleOnItsWay()
        {
            var end = OnPlanetDir(1f, 1f, 0.25f, 20f);
            var bp = PlanetZone("hazard bar", (ed, it) => ed.MoveEnd(it.Id, end.X, end.Y, end.Z));
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int k = MechOf(s, MechKind.Hazard);
            var mid = s.Terrain.Rooms.ToRoom(OnPlanetDir(1f, 1f, 0.125f, 20f));
            PutAt(s, p, new Spot(2, mid.Pos, 0f));
            float shield = s.E[p].Shield;
            Idle(s, p, s.Terrain.Mech[k].PeriodSec + 0.2);
            Assert.True(s.E[p].Shield < shield || !s.E[p].Alive, "the obstacle never reached the middle of its path");
        }

        // ARC-R169：弯方块的横向按弧长量——四面墙沿那里的“上”竖直，高处不往里收；画的点（BoxPoint）与判定的（BoxLocal）互为反运算
        [Fact]
        public void CurvedBlocksMeasureAcrossAlongTheArcSoTheirWallsStandStraightUp()
        {
            var box = new Terrain.BoxObj { P = GroundPatch.Make(new V3(0f, 1f, 0f), new V3(1f, 0f, 0f), 5f, true), HalfU = 1f, HalfV = 1f, Bottom = 0f, Top = 3f };
            foreach (float h in new[] { 0.1f, 1.5f, 2.9f })
            {
                float a, b;
                Terrain.BoxLocal(in box, Terrain.BoxPoint(in box, 0.95f, 0.3f, h), out a, out b);
                Assert.Equal(0.95f, a, 3); Assert.Equal(0.3f, b, 3);                       // 哪个高度上都一样：墙是竖直的
                Terrain.BoxLocal(in box, Terrain.BoxPoint(in box, 1.05f, 0f, h), out a, out b);
                Assert.True(a > box.HalfU);                                                  // 墙外一点在哪个高度上都在外面
            }
            // 弧长：离底面中心 1 米弧长的那一点，到底面中心的直线距离比 1 米短（半径 5 米：2·5·sin(0.1) ≈ 0.998）
            var edge = Terrain.BoxPoint(in box, 1f, 0f, 0f);
            Assert.Equal(2f * 5f * (float)Math.Sin(0.1), (edge - box.Base).Len, 3);
        }

        // 星球上的射击装置：瞄着人，弹丸沿着弧飞（一直离球面同样高），打中人
        [Fact]
        public void AShooterOnThePlanetFiresAlongTheArcAndHitsYou()
        {
            var bp = PlanetZone("shooter");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int k = MechOf(s, MechKind.Shooter);
            var home = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[k].Pos);
            PutAt(s, p, Ground(s, 1f, 1f, 0.45f));                                 // 沿球面约 8 米外
            float shield = s.E[p].Shield, maxOff = 0f;
            var now = new System.Collections.Generic.List<Vec3>();
            for (int t = 0; t < (int)((s.Rules.Weapons[s.Terrain.Mech[k].Weapon].CooldownSec + 2f) * s.Rules.TickHz) && s.E[p].Shield >= shield; t++)
            {
                Step(s, p, 0f, 0f);
                Bolts.At(s.Terrain, k, s.Tick, s.Rules, now, null);
                foreach (var bv in now) { var w = s.Terrain.ViewToLevel(k, bv); var sp = s.Terrain.Rooms.ToRoom(w); maxOff = Math.Max(maxOff, Math.Abs(sp.Y - home.Y)); }
            }
            Assert.True(s.E[p].Shield < shield || !s.E[p].Alive, "the shooter never hit");
            Assert.True(maxOff < 0.01f, "a bolt left the shooter's height above the planet: " + maxOff);
        }

        // 编辑器画两头之间的路线（ARC-R169、R170）：星球上沿着弧——两头一样高时，一路离球面都一样高，走一半就是弧长的一半；平的地方是直线
        [Fact]
        public void ThePathBetweenTwoEndsFollowsTheArcOnThePlanetAndIsStraightOnFlatGround()
        {
            var table = LevelEditor.FromBlueprint(BigPlanet(null)).CurvedTable();
            Vec3 a = OnPlanetDir(1f, 1f, 0f, 21f), b = OnPlanetDir(-1f, 1f, 0.5f, 21f);
            var sa = table.ToRoom(a); var sb = table.ToRoom(b);
            Assert.Equal(sa.Room, sb.Room); Assert.False(table.LevelSpace(sa.Room));
            var shape = table.Shape(sa.Room);
            Assert.True((table.Along(a, b, 0f) - a).Len < 1e-3f); Assert.True((table.Along(a, b, 1f) - b).Len < 1e-3f);
            float whole = shape.GroundDist(sa.Pos, sb.Pos);
            for (int i = 1; i < 10; i++)
            {
                var q = table.ToRoom(table.Along(a, b, i / 10f));
                Assert.Equal(sa.Room, q.Room);
                Assert.Equal(1f, q.Y, 2);                                                       // 一直离球面 1 米
                Assert.Equal(whole * i / 10f, shape.GroundDist(sa.Pos, q.Pos), 1);              // 沿弧均匀走
            }
            // 一头高一头低：高度均匀变
            Vec3 hi = OnPlanetDir(-1f, 1f, 0.5f, 23f);
            Assert.Equal(2f, table.ToRoom(table.Along(a, hi, 0.5f)).Y, 2);
            // 平的地方（房间外面）：关卡里的直线
            Vec3 f0 = new Vec3(5f, 3f, 5f), f1 = new Vec3(9f, 5f, 7f);
            Assert.True((table.Along(f0, f1, 0.5f) - new Vec3(7f, 4f, 6f)).Len < 1e-4f);
        }

        // ARC-R174、R175：没有地平线，但射击装置有攻击范围（沿球面量）：人在星球另一侧（弧长远过范围）就不开火
        [Fact]
        public void AShooterOnThePlanetDoesNotFireAtSomeoneBeyondItsRangeAroundTheArc()
        {
            var bp = PlanetZone("shooter");
            int p; var s = Open(bp, out p);
            int k = MechOf(s, MechKind.Shooter);
            PutAt(s, p, Ground(s, -1f, -1f, 0.3f));                                // 星球另一侧，沿球面远过 15 米
            var home = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[k].Pos);
            Assert.Equal(home.Room, s.E[p].M.Room);
            Assert.True(s.Terrain.ShapeOf(home.Room).GroundDist(home.Pos, s.E[p].M.Pos) > s.Rules.Weapons[MatchRuleSet.WeaponTrapShooter].Range + 5f);
            float shield = s.E[p].Shield;
            var now = new System.Collections.Generic.List<Vec3>();
            for (int t = 0; t < (int)((s.Rules.Weapons[s.Terrain.Mech[k].Weapon].CooldownSec * 2f + 1f) * s.Rules.TickHz); t++)
            {
                Step(s, p, 0f, 0f);
                Bolts.At(s.Terrain, k, s.Tick, s.Rules, now, null);
                Assert.Empty(now);
            }
            Assert.Equal(shield, s.E[p].Shield);
        }

        // 星球上的能源光束：从发射器沿着弧照过去（一直离球面同样高），照到 6 米弧长外的接收器；中间放一块方块就挡住
        [Fact]
        public void AnEmitterOnThePlanetShinesAlongTheArcOntoAReceiverAndABlockStopsIt()
        {
            Func<bool, LevelBlueprint> make = blocked =>
            {
                var probe = PlanetZone("emitter");
                int ps; var sp = Open(probe, out ps);
                int e0 = MechOf(sp, MechKind.Emitter);
                var far = sp.Terrain.ViewToLevel(e0, sp.Terrain.Mech[e0].Pos + new Vec3(6f, 0f, 0f));   // 沿发射方向 6 米弧长处
                var mid = sp.Terrain.ViewToLevel(e0, sp.Terrain.Mech[e0].Pos + new Vec3(3f, 0f, 0f));
                return PlanetZone("emitter", (ed, it) =>
                {
                    int rk = -1, bk = -1;
                    for (int i = 0; i < LevelEditor.Catalogue.Length; i++) { if (LevelEditor.Catalogue[i].Name == "receiver") rk = i; if (LevelEditor.Catalogue[i].Name == "block 1x1") bk = i; }
                    ed.Place(rk, far.X, far.Y, far.Z);
                    if (blocked) ed.Place(bk, mid.X, mid.Y, mid.Z);
                });
            };
            var bp = make(false);
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            Idle(s, p, 0.2);
            int rec = MechOf(s, MechKind.Receiver), em = MechOf(s, MechKind.Emitter);
            Assert.True(s.MechOn(rec), "the receiver was not lit");
            var segs = new System.Collections.Generic.List<BeamSeg>(); var lit = new bool[s.Terrain.Mech.Length];
            Beams.Trace(s.Terrain, s.Terrain.Mech, s.MechState, s.Rules.Inner.BeamMaxLen, s.Rules.Inner.BeamMaxBounces, segs, lit);
            float alt = s.Terrain.Rooms.ToRoom(s.Terrain.Mech[em].Pos).Y;
            Assert.True(segs.Count > 2, "the beam was drawn as one straight bar");
            foreach (var sg in segs) Assert.Equal(alt, s.Terrain.Rooms.ToRoom(sg.B).Y, 2);   // 沿弧走：离球面一直同样高
            var bp2 = make(true);
            Assert.True(bp2.Validate().Count == 0, string.Join(" | ", bp2.Validate()));
            int p2; var s2 = Open(bp2, out p2);
            Idle(s2, p2, 0.2);
            Assert.False(s2.MechOn(MechOf(s2, MechKind.Receiver)), "the block did not stop the beam");
        }

        // 星球上的箱子：推着它沿弧走，一直贴着球面；它挡人（是一块弯方块）
        [Fact]
        public void ACrateOnThePlanetIsPushedAlongTheArcAndStaysOnTheSurface()
        {
            var bp = PlanetZone("crate");
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            int p; var s = Open(bp, out p);
            int k = MechOf(s, MechKind.Crate), m = s.Terrain.Mech[k].Mover;
            var shape = s.Terrain.ShapeOf(2);
            Assert.Equal(1, s.Terrain.BoxesIn(2).Length - s.Terrain.StaticBoxCount(2));   // 箱子是一块弯方块
            var start = s.Terrain.FreePos[m];
            var behind = s.Terrain.Rooms.ToRoom(s.Terrain.ViewToLevel(k, start + new Vec3(-1.3f, 0f, 0f)));
            PutAt(s, p, new Spot(2, behind.Pos, 0f));
            for (int t = 0; t < 60; t++)
            {
                var c = s.Terrain.Rooms.ToRoom(s.Terrain.ViewToLevel(k, s.Terrain.FreePos[m] + new Vec3(3f, 0f, 0f)));   // 朝箱子前方走
                var d = shape.Delta(s.E[p].M.Pos, c.Pos); float l = (float)Math.Sqrt(d.LenSq);
                Step(s, p, d.X / l, d.Z / l);
            }
            var now = s.Terrain.FreePos[m];
            Assert.True(now.X > start.X + 0.5f, "the crate was not pushed along its long side: " + (now.X - start.X));
            Vec2 cp; float cy; s.Terrain.FromView(k, now, out cp, out cy);
            Assert.InRange(cy, -0.01f, 0.05f);                                     // 贴着球面
            // 人没有穿过箱子：人还在箱子后面
            var me = s.Terrain.ToView(k, s.E[p].M.Pos, s.E[p].M.Y);
            Assert.True(me.X < now.X, "the player walked through the crate");
        }

        // ------------------------------------------------------------------ 壳里（站在内壁上）：同样的机关、物体，同一套（ARC-R170）

        [Fact]
        public void InsideAShellThePlateDoorPlatformCrateBeamSpikesAndRailAllWorkTheSameWay()
        {
            InShell = true;
            try
            {
                // 压力板开门
                var bp = PlanetDoor("plate (stays)");
                Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
                Assert.Equal(RoomFloor.Shell, bp.Rooms[1].Floor);
                int p; var s = Open(bp, out p);
                Assert.True(s.Terrain.ShapeOf(2).Sphere && !s.Terrain.ShapeOf(2).Outer);
                int door = MechOf(s, MechKind.Door);
                Assert.Single(s.Terrain.BoxesIn(2));
                PutAt(s, p, Ground(s, 1f, 1f, 0f)); Idle(s, p, 0.3);
                Assert.True(s.MechOn(door)); Assert.Empty(s.Terrain.BoxesIn(2));
                // 门在壳里朝球心立起来：门那块方块的“上”指向球心
                Terrain.BoxObj box; int room; s.Terrain.DoorCurved(door, out room, out box);
                Assert.True(V3.Dot(box.Up, box.Base) < 0f);

                // 平台沿弧走、带人
                bp = PlanetPlatform(false);
                Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
                s = Open(bp, out p);
                var plat = s.Terrain.BoxesIn(2)[s.Terrain.StaticBoxCount(2)];
                Vec2 chart; float alt; s.Terrain.ShapeOf(2).ToChart(plat.Base.X, plat.Base.Y, plat.Base.Z, out chart, out alt);
                PutAt(s, p, new Spot(2, chart, plat.Top));
                for (int t = 0; t < 3 * s.Rules.TickHz - 2; t++) Step(s, p, 0f, 0f);
                var end = s.Terrain.Rooms.ToRoom(OnPlanetDir(0f, 1f, 1f, 20f));
                Assert.True(s.Terrain.ShapeOf(2).GroundDist(end.Pos, s.E[p].M.Pos) < 1f, "the shell platform did not carry the player");
                Assert.InRange(s.E[p].M.Y, 0.35f, 0.45f);

                // 箱子推得动、贴着内壁
                bp = PlanetZone("crate");
                Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
                s = Open(bp, out p);
                int k = MechOf(s, MechKind.Crate), m = s.Terrain.Mech[k].Mover;
                var start = s.Terrain.FreePos[m];
                var behind = s.Terrain.Rooms.ToRoom(s.Terrain.ViewToLevel(k, start + new Vec3(-1.3f, 0f, 0f)));
                PutAt(s, p, new Spot(2, behind.Pos, 0f));
                for (int t = 0; t < 60; t++)
                {
                    var c = s.Terrain.Rooms.ToRoom(s.Terrain.ViewToLevel(k, s.Terrain.FreePos[m] + new Vec3(3f, 0f, 0f)));
                    var d = s.Terrain.ShapeOf(2).Delta(s.E[p].M.Pos, c.Pos); float l = (float)Math.Sqrt(d.LenSq);
                    Step(s, p, d.X / l, d.Z / l);
                }
                Assert.True(s.Terrain.FreePos[m].X > start.X + 0.5f, "the crate in the shell was not pushed");
                Vec2 cp; float cy; s.Terrain.FromView(k, s.Terrain.FreePos[m], out cp, out cy);
                Assert.InRange(cy, -0.01f, 0.05f);

                // 光束沿弧照到接收器
                var probe = PlanetZone("emitter"); int ps; var sp = Open(probe, out ps);
                int e0 = MechOf(sp, MechKind.Emitter);
                var far = sp.Terrain.ViewToLevel(e0, sp.Terrain.Mech[e0].Pos + new Vec3(6f, 0f, 0f));
                bp = PlanetZone("emitter", (ed, it) => { int rk = -1; for (int i = 0; i < LevelEditor.Catalogue.Length; i++) if (LevelEditor.Catalogue[i].Name == "receiver") rk = i; ed.Place(rk, far.X, far.Y, far.Z); });
                Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
                s = Open(bp, out p); Idle(s, p, 0.2);
                Assert.True(s.MechOn(MechOf(s, MechKind.Receiver)), "the shell beam did not light the receiver");

                // 尖刺伤人
                bp = PlanetZone("spikes");
                s = Open(bp, out p);
                PutAt(s, p, Ground(s, 1f, 1f, 0f)); float shield = s.E[p].Shield; Idle(s, p, 0.2);
                Assert.True(s.E[p].Shield < shield || !s.E[p].Alive, "the shell spikes did not hurt");

                // 滑轨带到另一头
                var to = OnPlanetDir(1f, 1f, 0.35f, 20f);
                bp = PlanetZone("rail (slide)", (ed, it) => ed.MoveEnd(it.Id, to.X, to.Y, to.Z));
                s = Open(bp, out p);
                var rail = s.Terrain.Mech[MechOf(s, MechKind.Rail)];
                var ra = s.Terrain.Rooms.ToRoom(rail.Pos); var rb = s.Terrain.Rooms.ToRoom(rail.Track.B);
                PutAt(s, p, new Spot(2, ra.Pos, ra.Y)); Idle(s, p, 1.5);
                Assert.True(s.Terrain.ShapeOf(2).GroundDist(rb.Pos, s.E[p].M.Pos) < 0.5f, "the shell rail did not carry the player");
            }
            finally { InShell = false; }
        }

        // ARC-R171：星球上的水与平台同一套——一块会涨的水：通了涨上去，站在水面上的人被托上去；
        // 横向大到盖满整个星球就是海洋：同一段算法，站在星球哪儿都踩在水面上
        [Fact]
        public void WaterOnThePlanetRisesLikeAPlatformAndAnOceanIsTheSamePoolCoveringEverything()
        {
            var up = OnPlanetDir(1f, 1f, 0f, 20f + 1.5f + 2f);
            Func<float, LevelBlueprint> make = half => PlanetZone("water 6x6", (ed, it) =>
            {
                it.HalfX = half; it.HalfZ = half;
                ed.MoveEnd(it.Id, up.X, up.Y, up.Z);                                  // 另一头在上方 2 米（涨到那儿）
                int pk = -1; for (int i = 0; i < LevelEditor.Catalogue.Length; i++) if (LevelEditor.Catalogue[i].Name == "plate (stays)") pk = i;
                var pl = OnPlanetDir(-1f, 1f, 0f, 20f); var plate = ed.Place(pk, pl.X, pl.Y, pl.Z);
                Assert.Null(ed.Connect(plate.Id, it.Id));
            });
            var bp = make(3f);
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            var level = bp.Build(30);
            Assert.Single(level.CurvedMovers); Assert.Equal(2f, level.CurvedMovers[0].Rise, 2); Assert.Equal(0f, level.CurvedMovers[0].Angle, 3);
            int p; var s = Open(bp, out p);
            int still = s.Terrain.StaticBoxCount(2);
            Assert.True(s.Terrain.IsWaterBox(2, still));
            var water = s.Terrain.BoxesIn(2)[still];
            Vec2 c; float a; s.Terrain.ShapeOf(2).ToChart(water.Base.X, water.Base.Y, water.Base.Z, out c, out a);
            PutAt(s, p, new Spot(2, c, water.Top)); Idle(s, p, 0.3);
            float before = s.E[p].M.Y;
            s.MechState[MechOf(s, MechKind.Plate)] = 1;                                  // 压力板通了：水涨
            Idle(s, p, 6.0);
            Assert.True(s.E[p].M.Y > before + 1.8f, "the rising water did not lift the player: " + before + " -> " + s.E[p].M.Y);
            // 海洋：同一块水，横向大到盖满整个星球（半边长超过半圈 πR）。编辑器里没有放大缩小（ARC-R176：多放几块水拼成更大的水面），
            // 这里直接改大小，只是验证模拟这边一大块水也是同一段算法
            var ocean = make(70f);
            Assert.True(ocean.Validate().Count == 0, string.Join(" | ", ocean.Validate()));
            int q; var o = Open(ocean, out q);
            var sea = o.Terrain.BoxesIn(2)[o.Terrain.StaticBoxCount(2)];
            foreach (var dir in new[] { new Vec3(-1f, -1f, 0f), new Vec3(0f, 0f, -1f), new Vec3(0f, -1f, 0.2f) })   // 星球另一边、侧面、底下
            {
                var spot = o.Terrain.Rooms.ToRoom(OnPlanetDir(dir.X, dir.Y, dir.Z, 20f));
                Assert.True(o.Terrain.BlocksAt(2, spot.Pos, sea.Top - 0.5f), "the ocean does not cover " + dir.X + "," + dir.Y + "," + dir.Z);
            }
        }

        // ARC-R178：星球上连在一起的水同升同降——两块挨着的水是一组会动的方块体，线连在哪一块都托得起站在另一块上的人
        [Fact]
        public void TouchingWaterOnThePlanetRisesTogether()
        {
            var up = OnPlanetDir(1f, 1f, 0f, 20f + 1.5f + 2f);
            LevelEditor ed = null; EditItem a = null, b = null;
            var bp = PlanetZone("water 6x6", (e, it) =>
            {
                ed = e; a = it;
                var table = e.CurvedTable();
                var next = table.FromAnchor(a.Pos, new Vec3(6.2f, 0f, 0f));          // 沿 a 那一片地面坐标挪 6.2 米：边与边差 0.2 米
                int k = -1; for (int i = 0; i < LevelEditor.Catalogue.Length; i++) if (LevelEditor.Catalogue[i].Name == "water 6x6") k = i;
                b = e.Place(k, next.X, next.Y, next.Z);
                Assert.Equal(2, e.WaterGroup(a).Count);
                e.MoveEnd(a.Id, up.X, up.Y, up.Z);                                  // 另一头在上方 2 米：b 也跟着
                int pk = -1; for (int i = 0; i < LevelEditor.Catalogue.Length; i++) if (LevelEditor.Catalogue[i].Name == "plate (stays)") pk = i;
                var pl = OnPlanetDir(-1f, 1f, 0f, 20f); var plate = e.Place(pk, pl.X, pl.Y, pl.Z);
                Assert.Null(e.Connect(plate.Id, a.Id));
            });
            var t2 = ed.CurvedTable();
            Assert.Equal(t2.ToRoom(a.PosB).Y - t2.ToRoom(a.Pos).Y, t2.ToRoom(b.PosB).Y - t2.ToRoom(b.Pos).Y, 2);   // 同样涨 2 米
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Single(bp.Movers); Assert.Equal(2, bp.Movers[0].Parts.Length);
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var level = bp.Build(30);
            Assert.Single(level.CurvedMovers); Assert.Equal(2, level.CurvedMovers[0].AtA.Length); Assert.Equal(2f, level.CurvedMovers[0].Rise, 2);
            // 站在 b 上（线连的是 a）：压力板通了，一起涨上去
            int p; var s = Open(bp, out p);
            var boxes = s.Terrain.BoxesIn(2); int still = s.Terrain.StaticBoxCount(2);
            Assert.Equal(still + 2, boxes.Length);
            var bc = t2.ToRoom(BodyOf(b));
            PutAt(s, p, new Spot(2, bc.Pos, boxes[still + 1].Top)); Idle(s, p, 0.3);
            float before = s.E[p].M.Y;
            s.MechState[MechOf(s, MechKind.Plate)] = 1;
            Idle(s, p, 6.0);
            Assert.True(s.E[p].M.Y > before + 1.8f, "the unwired piece did not rise: " + before + " -> " + s.E[p].M.Y);
        }

        static Vec3 BodyOf(EditItem it) { return LevelEditor.BodyCentre(it, null); }

        // 多星球穿梭（ARC-R129；ARC-R185，用户 2026-12-13 10:00：“传送门的逻辑和跨房间关联机关一样就可以”）：
        // 两头在不同房间的传送装置把人从平地送上星球甲、再到星球乙、再进壳里，每一站都站得住；两头都能进的能送回来；编辑器照跨房间联动那样认出它跨了房间
        [Fact]
        public void TeleportersCarryYouBetweenPlanetsAndIntoAShellLikeAnyCrossRoomLink()
        {
            var bp = Levels.PlanetsTest();
            Assert.True(bp.Validate().Count == 0, string.Join(" | ", bp.Validate()));
            Assert.Equal(bp.ToText(), LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText())).ToBlueprint().ToText());
            var ed = LevelEditor.FromBlueprint(bp);
            var gates = ed.Items.FindAll(it => it.Kind == EditKind.Teleporter);
            Assert.Equal(3, gates.Count);
            foreach (var gt in gates) { int ra, rb; Assert.True(ed.TeleportAcross(gt, out ra, out rb)); Assert.NotEqual(ra, rb); }
            int p; var s = Open(bp, out p);
            var rooms = s.Terrain.Rooms;
            var tps = new List<int>(); for (int k = 0; k < s.Terrain.Mech.Length; k++) if (s.Terrain.Mech[k].Kind == MechKind.Teleport) tps.Add(k);
            Assert.Equal(3, tps.Count);
            int[] expectRoomOf = new int[3];
            foreach (int k in tps)
            {
                var m = s.Terrain.Mech[k];
                var from = rooms.ToRoom(m.Track.A); var to = rooms.ToRoom(m.Track.B);
                Assert.NotEqual(from.Room, to.Room);
                PutAt(s, p, new Spot(from.Room, from.Pos, from.Y)); Idle(s, p, 0.2);
                Assert.Equal(to.Room, (int)s.E[p].M.Room);
                Assert.True(rooms.Shape(to.Room).GroundDist(to.Pos, s.E[p].M.Pos) < 0.5f, "did not land on the far pad");
                // 走开一步，站一会儿：站得住（球面、壳里都贴着地）
                for (int t = 0; t < 15; t++) Step(s, p, 1f, 0f);   // 走下落点（两头都能进：站在上面过了重新生效的时间会被送回去）
                Idle(s, p, 2.0);
                Assert.True(s.E[p].Alive); Assert.Equal(to.Room, (int)s.E[p].M.Room);
                Assert.InRange(s.E[p].M.Y, to.Y - 0.3f, to.Y + 0.3f);
            }
            Assert.True(rooms.Shape(s.E[p].M.Room).Shell && !rooms.Shape(s.E[p].M.Room).Outer, "the last gate does not lead into a shell");
            // 两头都能进：从壳里踩回去，回到星球乙；落在星球乙的那一头上站着不动，不会又被送回壳里（踩上去的那一下才送）
            var last = s.Terrain.Mech[tps[2]]; var back = rooms.ToRoom(last.Track.B); var bpad = rooms.ToRoom(last.Track.A);
            PutAt(s, p, new Spot(back.Room, back.Pos, back.Y)); Idle(s, p, 0.2);
            Assert.Equal(bpad.Room, (int)s.E[p].M.Room);
            Idle(s, p, 3.0);
            Assert.Equal(bpad.Room, (int)s.E[p].M.Room);
            // 走下来再踩上去：送回壳里
            for (int t = 0; t < 15; t++) Step(s, p, 1f, 0f);
            Assert.Equal(bpad.Room, (int)s.E[p].M.Room);
            PutAt(s, p, new Spot(bpad.Room, bpad.Pos, bpad.Y)); Idle(s, p, 0.2);
            Assert.Equal(back.Room, (int)s.E[p].M.Room);
        }

        // 地面坐标的反面（对跖点）离原点半圈，不能被当成原点（ARC-R170 重构时查出的）
        [Fact]
        public void TheFarSideOfThePlanetIsHalfARoundAwayNotAtTheOrigin()
        {
            var g = GroundPatch.Make(new V3(0f, 1f, 0f), new V3(1f, 0f, 0f), 20f, true);
            float x, h, z; g.ToFlat(new V3(0f, -20f, 0f), out x, out h, out z);
            Assert.Equal((float)Math.PI * 20f, (float)Math.Sqrt(x * x + z * z), 2);
            Assert.Equal(0f, h, 3);
        }

        [Fact]
        public void MoversInCurvedRoomsMustKeepBothEndsThereAndCannotTurnYet()
        {
            var bp = PlanetPlatform(false);
            bp.Movers[0].B = new Vec3(16f, 3f, 16f);
            Assert.Contains(bp.Validate(), m => m.Contains("both of its ends must be in that room"));
            bp = PlanetPlatform(false); bp.Movers[0].YawDegPerSec = 30f;
            Assert.Contains(bp.Validate(), m => m.Contains("cannot turn there yet"));
        }

        [Fact]
        public void EveryMechanismKindAndWaterCanBeInCurvedRooms()
        {
            foreach (var kind in (MechKind[])Enum.GetValues(typeof(MechKind)))
                Assert.True(LevelBlueprint.OnCurvedNow(kind), kind + " is still refused in curved rooms");
        }
    }
}
