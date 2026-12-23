// RoomShapeTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：InsideAShellThePlateDoorPlatformCrateBeamSpikesAndRailAllWorkTheSameWay、WaterOnThePlanetRisesLikeAPlatformAndAnOceanIsTheSamePoolCoveringEverything、TouchingWaterOnThePlanetRisesTogether、BodyOf、TeleportersCarryYouBetweenPlanetsAndIntoAShellLikeAnyCrossRoomLink、TheFarSideOfThePlanetIsHalfARoundAwayNotAtTheOrigin、MoversInCurvedRoomsMustKeepBothEndsThereAndCannotTurnYet、EveryMechanismKindAndWaterCanBeInCurvedRooms
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class RoomShapeTests
    {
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

        // STN-R151：贴着弯方块走到墙角，绕着角过去（和平地一样按圆角算）；原来方块真的转过角度时会顶死在角上
        [Theory]
        [InlineData(0f)] [InlineData(10f)] [InlineData(30f)] [InlineData(45f)] [InlineData(60f)]
        public void WalkingAlongACurvedBlockGoesRoundItsCorner(float yaw)
        {
            foreach (float lean in new[] { 0.35f, -0.35f })
            {
                var bp = BlockOnPlanet(); bp.Solids[bp.Solids.Length - 1].Yaw = yaw; int p; var s = Open(bp, out p);
                var shape = s.Terrain.ShapeOf(2); var centre = s.Terrain.Rooms.ToRoom(new Vec3(60f, 6f, 10f)); var box = s.Terrain.BoxesIn(2)[0];
                V3 eu, up, ev; shape.Frame(centre.Pos, out eu, out up, out ev); Vec2 from; float y;
                shape.FromLocal(centre.Pos, 0f, new Vec2(V3.Dot(box.Eu, eu), V3.Dot(box.Eu, ev)) * -2.2f, 0f, out from, out y);
                PutAt(s, p, new Spot(2, from, 0f)); Idle(s, p, 0.3);
                Vec2 to; shape.Local(s.E[p].M.Pos, s.E[p].M.Y, centre.Pos, 0f, out to, out y); float a = (float)Math.Atan2(to.Z, to.X) + lean;
                for (int k = 0; k < 75; k++)
                {
                    Step(s, p, (float)Math.Cos(a), (float)Math.Sin(a));
                    float x, h, z; box.P.ToFlat(shape.World(s.E[p].M.Pos, 0f), out x, out h, out z); float dx = Math.Max(0f, Math.Abs(x) - box.HalfU), dz = Math.Max(0f, Math.Abs(z) - box.HalfV);
                    Assert.True(dx * dx + dz * dz > 0.44f * 0.44f, yaw + ": walked into the block");
                }
                Assert.True(shape.GroundDist(s.E[p].M.Pos, centre.Pos) > 3f, yaw + " " + lean + ": stuck on the corner");   // 2.5 秒：早就绕过去了
            }
        }
    }
}
