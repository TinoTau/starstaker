// RoomShapeTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ASwitchOnThePlanetDrivesAPlatformThereAndItStopsWhenSwitchedOff、AClientRidingAPlatformOnThePlanetPredictsItWithoutCorrections、TwoGuardsOnThePlanetArePushedApartEvenAcrossTheChartSeam、ASeesawOnThePlanetTipsTowardTheSideSomeoneStandsOn、PlanetZone、ABouncePadOnThePlanetLaunchesYouStraightAwayFromIt、AnUpwardWindOnThePlanetLiftsYouAndALowGravityZoneLetsYouJumpHigher、ARailOnThePlanetCarriesYouToItsOtherEndAlongTheSphere、ASwingPointRaisedAboveThePlanetHoldsYouUpWhileYouHoldJump、SpikesOnThePlanetSitOnItAndHurtWhoeverStepsOnThem……
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class RoomShapeTests
    {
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
                ed.Put(ed.HeldAgain(it.Id, ed.AtHeight(it.Pos, 4.3f, false), 0f, 0f)); it = ed.Find(it.Id);   // 拼装台上举高 4 米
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
    }
}
