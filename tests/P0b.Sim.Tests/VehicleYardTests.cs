// 载具搭建第一段 V1b（ARC-R229“搭好能在试验场里开”、R230“联网的试验场”）：蓝图算出来的性能真的管着怎么走——
// 坡道、台阶、水按各自的走法；浮空器浮在地面、水面上；上车、下车是内部世界那辆车的做法；联网时客户端的预测与服务器一致。
using System;
using System.Collections.Generic;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class VehicleYardTests
    {
        static MatchRuleSet Yard() { return MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params); }
        static readonly string[] Names = { "buggy", "crawler", "walker", "skimmer" };

        /// <summary>一辆车（第 k 辆的单位）从 (x,z) 朝 +x 开 ticks 个 tick，返回最后的运动状态。用的是玩家的移动函数（服务器与客户端预测同一个）。</summary>
        static MotorState Drive(Simulation s, int k, float x, float z, int ticks, float dirX = 1f, float dirZ = 0f) { float top; return Drive(s, k, x, z, ticks, out top, dirX, dirZ); }

        /// <summary>同上；top 是一路上到过的最高处（开上平台、台阶之后会从另一头开下去）。</summary>
        static MotorState Drive(Simulation s, int k, float x, float z, int ticks, out float top, float dirX = 1f, float dirZ = 0f)
        {
            var r = s.Rules; var def = r.Units[r.Yard.Units[k]];
            var m = new MotorState { Pos = new Vec2(x, z), Room = Terrain.MainRoom, Facing = (float)Math.Atan2(dirZ, dirX) };   // 车头朝要开的方向，油门踩到底（STN-R96.1 车头会转）
            m.Y = s.Terrain.Ground(m.Room, x, z, def.Radius, 10f) + (def.Mobility.Hover ? def.HoverHeight : 0f); m.PeakY = m.Y;
            var go = InputCmd.From(new Vec2(0f, 1f), (float)Math.Atan2(dirZ, dirX), 0);
            top = m.Y;
            for (int t = 0; t < ticks; t++) { PlayerMotor.Step(ref m, go, s.Terrain, r, def, 0); top = Math.Max(top, m.Y); }
            return m;
        }

        [Fact]
        public void TheYardParksTheFourBuiltInVehiclesEachAsItsOwnUnit()
        {
            var r = Yard(); var s = new Simulation(r);
            Assert.Equal(Landform.Yard, r.Landform);
            Assert.Equal(6, r.Yard.Units.Length);   // 四辆各走一种路的，加一辆会变形的 strider（ARC-R270），加一辆带攻击组件的 warbuggy（ARC-R269）
            int parked = 0;
            for (int i = 0; i < s.Count; i++)
            {
                if (!s.E[i].IsCar || !s.E[i].Alive) continue;
                var def = r.Units[s.E[i].Unit];
                Assert.True(def.Drivable && def.OwnMobility && def.Vehicle != null);
                Assert.Equal(VehicleSpec.Of(def.Vehicle, r.Vehicles).Speed, def.Speed);
                parked++;
            }
            Assert.Equal(6, parked);
            Assert.True(r.Units[MatchRuleSet.UnitCar].Drivable && !r.Units[MatchRuleSet.UnitCar].OwnMobility);   // 内部世界的占位小车照旧按走路的规矩
            // 地面的载具一点水也进不去；浮空器坡度、水都不管
            Assert.Equal(0f, r.Units[r.Yard.Units[0]].Mobility.DeepWater);
            Assert.True(r.Units[r.Yard.Units[3]].Mobility.Hover);
            Assert.Throws<ArgumentException>(() => { var p = MatchRuleSet.Create("vehicle-yard").Params; p.Landform = Landform.Plain; MatchRuleSet.Create("vehicle-yard", p); });
        }

        // ARC-R233 的表：轮子爬得上 30 度、上不去 40 度；履带上得去 40 度、上不去 50 度；步足上得去 50 度（tan 50° ≈ 1.19 < 1.4）
        [Fact]
        public void EachVehicleClimbsTheRampsItsMoversAllow()
        {
            var s = new Simulation(Yard());
            float top = SolidLevels.VehicleYardRampTop;
            Func<int, int, bool> climbs = (k, ramp) => { float high; Drive(s, k, 30f, SolidLevels.VehicleYardRampZ[ramp], 30 * 8, out high); return high > top - 0.3f; };
            Assert.True(climbs(0, 0)); Assert.True(climbs(0, 1)); Assert.False(climbs(0, 2));
            Assert.True(climbs(1, 2)); Assert.False(climbs(1, 3));
            Assert.True(climbs(2, 3));
        }

        // ARC-R233 的表：轮子迈得上 0.25 米、迈不上 0.5；履带迈得上 0.5、迈不上 1；步足迈得上 1、迈不上 1.5
        [Fact]
        public void EachVehicleClimbsTheStepsItsMoversAllow()
        {
            var s = new Simulation(Yard());
            Func<int, int, bool> steps = (k, step) => { float high; Drive(s, k, 36f, SolidLevels.VehicleYardStepZ[step], 30 * 5, out high); return high > SolidLevels.VehicleYardStepHeight[step] - 0.05f; };
            Assert.True(steps(0, 0)); Assert.False(steps(0, 1));
            Assert.True(steps(1, 1)); Assert.False(steps(1, 2));
            Assert.True(steps(2, 2)); Assert.False(steps(2, 3));
        }

        // WLD-59：地面载具不能过水——开到池塘边就停；浮空器浮在水面上开过去（ARC-R232 浮空优先）
        [Fact]
        public void GroundVehiclesStopAtTheWaterAndTheSkimmerFloatsAcross()
        {
            var s = new Simulation(Yard()); var L = s.Rules.Land;
            float z = (L.YardPondShallowToZ + L.YardPondMaxZ) * 0.5f;   // 深的那一边
            for (int k = 0; k < 3; k++)
            {
                var m = Drive(s, k, 50f, z, 30 * 8);
                Assert.True(m.Pos.X < L.YardPondMinX + 4f, Names[k] + " drove into the pond to x " + m.Pos.X);
            }
            var hover = Drive(s, 3, 50f, z, 30 * 8);
            Assert.True(hover.Pos.X > L.YardPondMaxX, "the skimmer did not cross the pond: x " + hover.Pos.X);
            var mid = Drive(s, 3, 50f, z, 30 * 4);   // 正在池塘上方：离水面 HoverHeight（STN-R96.1 起车速从 0 慢慢加上去，原来 3 秒到这里，现在多开 1 秒）
            Assert.InRange(mid.Pos.X, L.YardPondMinX + 4f, L.YardPondMaxX - 4f);
            Assert.Equal(s.Terrain.WaterLevel + s.Rules.Units[s.Rules.Yard.Units[3]].HoverHeight, mid.Y, 3);
            // 浮空器也上得去 50 度的坡道
            float hoverTop; Drive(s, 3, 30f, SolidLevels.VehicleYardRampZ[3], 30 * 6, out hoverTop);
            Assert.True(hoverTop > SolidLevels.VehicleYardRampTop);
        }

        // 搭好能在试验场里开（ARC-R229）：联网的房间里跳到车上坐进去，人换成这辆车的单位、速度是蓝图算出来的；开的时候客户端的预测不被校正；按住下加跳下车
        [Fact]
        public void APlayerOverTheNetworkGetsInDrivesAndGetsOut()
        {
            var host = new ArenaHost(Yard(), 0);
            var box = new Box(); int session = host.Connect(box);
            var core = new ClientCore(); var buf = new byte[1 << 16]; double now = 0;
            Action<int, Vec2, byte> run = (ticks, move, buttons) =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / 30;
                    int n = core.Tick(now, move, 0f, buttons, buf);
                    if (n > 0) host.Receive(session, buf, n, now);
                    host.Tick(now);
                    while (box.Out.Count > 0) { var m = box.Out.Dequeue(); core.OnMessage(m, m.Length, now); }
                }
            };
            for (int k = 0; k < 5; k++) { now += 1000.0 / 30; host.Tick(now); }
            host.Receive(session, buf, core.WriteHello(buf, 0, Proto.TierNone, "driver"), now);
            run(5, new Vec2(0f, 0f), 0);
            if (core.Entity < 0) host.Receive(session, buf, core.WriteJoin(buf, Proto.SideAuto), now);
            run(20, new Vec2(0f, 0f), 0);
            var sim = host.Sim; int p = core.Entity;
            Assert.True(p >= 0);
            int buggy = -1;
            for (int i = 0; i < sim.Count; i++) if (sim.E[i].IsCar && sim.E[i].Unit == sim.Rules.Yard.Units[0]) buggy = i;
            // 落到车顶上（从车顶以上掉下来）
            sim.E[p].M.Pos = sim.E[buggy].M.Pos; sim.E[p].M.Y = sim.E[buggy].M.Y + 3f; sim.E[p].M.PeakY = sim.E[p].M.Y; sim.E[p].M.VelY = 0f;
            for (int t = 0; t < 60 && !sim.IsDriving(p); t++) run(1, new Vec2(0f, 0f), 0);
            Assert.True(sim.IsDriving(p), "dropping onto the buggy did not put the player in it");
            Assert.Equal(sim.Rules.Yard.Units[0], sim.E[p].Unit);
            run(15, new Vec2(0f, 0f), 0);   // 客户端收到换了单位
            Assert.Equal(sim.Rules.Yard.Units[0], core.Unit);
            int corrections = core.M.Corrections;
            run(30, new Vec2(0f, 1f), 0);   // 先加速到最高车速（STN-R96.1：前后是油门）
            float x0 = sim.E[p].M.Pos.X;
            run(30, new Vec2(0f, 1f), 0);
            float speed = (sim.E[p].M.Pos.X - x0) / 1f;
            Assert.InRange(speed, sim.Rules.Units[sim.Rules.Yard.Units[0]].Speed * 0.85f, sim.Rules.Units[sim.Rules.Yard.Units[0]].Speed * 1.05f);
            Assert.Equal(corrections, core.M.Corrections);
            Assert.Equal(sim.E[p].M.Pos.X, core.Predicted.Pos.X, 1);
            // 按住下 + 跳跃：下车，车停在原地、车头朝着开的方向
            run(3, new Vec2(0f, -1f), InputCmd.Jump);
            Assert.False(sim.IsDriving(p));
            Assert.True(sim.E[buggy].Alive);
            Assert.Equal(sim.E[p].M.Pos.X, sim.E[buggy].M.Pos.X, 1);
        }

        // ARC-R247：车身多高就按多高算——2 米高的 buggy 从梁底 2.3 米的低梁下面钻过去，2.8 米高的 walker 过不去
        [Fact]
        public void ALowBeamLetsTheLowBuggyUnderAndStopsTheTallWalker()
        {
            var s = new Simulation(Yard()); var vr = s.Rules.Vehicles;
            Assert.True(VehicleSpec.Of(Vehicles.Buggy(), vr).Height < SolidLevels.VehicleYardBeamBottom && VehicleSpec.Of(Vehicles.Walker(), vr).Height > SolidLevels.VehicleYardBeamBottom);
            float z = SolidLevels.VehicleYardBeamZ, x = SolidLevels.VehicleYardBeamX;
            Assert.True(Drive(s, 0, x - 8f, z, 30 * 2).Pos.X > x + 3f, "the buggy did not get under the beam");
            Assert.True(Drive(s, 2, x - 8f, z, 30 * 5).Pos.X < x, "the walker went through the beam");
        }

        // ARC-R245：在半空中下车开降落伞——慢慢落、落地不摔伤、落地就收起；车落回地面
        [Fact]
        public void GettingOutHighUpOpensAParachute()
        {
            var r = Yard(); var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle); s.Step();
            int skimmer = -1;
            for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Unit == r.Yard.Units[3]) skimmer = i;
            s.E[p].M.Pos = s.E[skimmer].M.Pos + new Vec2(-2f, 0f); s.E[p].M.Y = 0f; s.E[p].M.VelY = 0f;
            uint seq = 0;
            for (int t = 0; t < 5; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step();
            for (int t = 0; t < r.TickHz * 2; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.IsDriving(p));
            s.E[p].M.Y = 20f; s.E[p].M.PeakY = 20f;                                    // 当作一辆飞得很高的大浮空车
            for (int t = 0; t < 3 && s.IsDriving(p); t++) { s.E[p].M.Y = Math.Max(s.E[p].M.Y, 20f); s.SubmitInput(p, InputCmd.From(new Vec2(0f, -1f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step(); }
            Assert.False(s.IsDriving(p));
            Assert.True(s.E[p].M.Chute);
            float shield = s.E[p].Shield, slowest = 0f;
            for (int t = 0; t < r.TickHz * 12 && s.E[p].M.Chute; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); slowest = Math.Min(slowest, s.E[p].M.VelY); }
            Assert.False(s.E[p].M.Chute, "y " + s.E[p].M.Y + " vely " + s.E[p].M.VelY + " alive " + s.E[p].Alive + " deployed " + s.E[p].Deployed + " unit " + s.E[p].Unit + " ground " + s.Terrain.Ground(0, s.E[p].M.Pos.X, s.E[p].M.Pos.Z, 0.5f, 5f) + " peak " + s.E[p].M.PeakY + " pos " + s.E[p].M.Pos.X + "," + s.E[p].M.Pos.Z);                                               // 落地收起
            Assert.Equal(0f, s.E[p].M.Y, 2);
            Assert.True(slowest >= -r.ChuteFallSpeed - 0.01f);
            Assert.Equal(shield, s.E[p].Shield);                                        // 没摔伤
            Assert.True(s.E[skimmer].M.Y < 1f, "the empty vehicle stayed up in the air at " + s.E[skimmer].M.Y);
            // 从低处下车不开伞
            var m = new MotorState { Pos = new Vec2(30f, 48f), Room = Terrain.MainRoom, Y = 20f, PeakY = 20f };
            for (int t = 0; t < r.TickHz * 3; t++) PlayerMotor.Step(ref m, InputCmd.From(new Vec2(0f, 0f), 0f, 0), s.Terrain, r, r.Units[MatchRuleSet.UnitRifle], 0);
            Assert.False(m.Chute);
        }

        // ARC-R241：人在车旁跳起就默认要驾驶，不管车多高（walker 的车顶 2.8 米，跳不到）；走过去不跳不上车
        [Fact]
        public void JumpingBesideAVehicleGetsYouInHoweverTallItIs()
        {
            var r = Yard(); var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle); s.Step();
            int walker = -1;
            for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Unit == r.Yard.Units[2]) walker = i;
            Assert.True(VehicleSpec.Of(Vehicles.Walker(), r.Vehicles).Height > 2.5f);
            Vec2 at = s.E[walker].M.Pos; float beside = r.Units[r.Yard.Units[2]].Radius + 0.8f;
            s.E[p].M.Pos = new Vec2(at.X - beside, at.Z); s.E[p].M.Y = s.E[walker].M.Y; s.E[p].M.PeakY = s.E[p].M.Y; s.E[p].M.VelY = 0f;
            uint seq = 0;
            for (int t = 0; t < 10; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.False(s.IsDriving(p));                                                    // 站在旁边不跳：不上车
            s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step();
            s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step();
            Assert.True(s.IsDriving(p), "jumping beside the walker did not put the player in it");
            Assert.Equal(r.Yard.Units[2], s.E[p].Unit);
            // 离得远（车身以外超过 CarBesideReach）起跳：不上车
            var s2 = new Simulation(r); int p2 = s2.JoinPlayer(0, MatchRuleSet.UnitRifle); s2.Step();
            s2.E[p2].M.Pos = new Vec2(at.X - r.Units[r.Yard.Units[2]].Radius - r.Inner.CarBesideReach - 1f, at.Z); s2.E[p2].M.Y = s.E[walker].M.Y; s2.E[p2].M.VelY = 0f;
            for (int t = 0; t < 5; t++) { s2.SubmitInput(p2, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s2.Step(); }
            s2.SubmitInput(p2, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s2.Step(); s2.Step();
            Assert.False(s2.IsDriving(p2));
        }

        // ARC-R244：载具越大飞得越高——小的贴地飞，大的像空中堡垒；升上去是按飞行的上升速度慢慢升的
        [Fact]
        public void BiggerHoverVehiclesFlyHigher()
        {
            var vr = new VehicleRules();
            Func<float, VehicleSpec> barge = len =>
            {
                var parts = new List<BlueprintPart>
                {
                    new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Body, Group = -1, Pos = new Vec3(0f, 0.4f, 0f), Half = new Vec3(len * 0.5f, 0.1f, 1f) },
                    new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Seat, Group = -1, Pos = new Vec3(0f, 0.9f, 0f), Half = new Vec3(0.4f, 0.4f, 0.4f) },
                };
                for (float x = -len * 0.5f + 1f; x < len * 0.5f; x += 2f)   // 每两米一个浮空器，挨着车身底下
                    parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(x, 0.15f, 0f), Half = new Vec3(1f, 0.15f, 1f) });
                return VehicleSpec.Of(new Blueprint { Name = "barge", Parts = parts.ToArray() }, vr);
            };
            var small = VehicleSpec.Of(Vehicles.Skimmer(), vr); var mid = barge(8f); var big = barge(16f);
            Assert.True(mid.Valid, string.Join("; ", mid.Problems)); Assert.True(big.Valid, string.Join("; ", big.Problems));
            Assert.Equal(vr.HoverHeight, small.HoverHeight);                                   // 小的贴地飞
            Assert.True(mid.HoverHeight > small.HoverHeight + 3f && big.HoverHeight > mid.HoverHeight + 8f);
            Assert.Equal(VehicleSize.Large, big.Size);
            // 坐进去之后慢慢升到浮空高度
            var r = Yard(); var s = new Simulation(r); var def = big.Unit();
            var m = new MotorState { Pos = new Vec2(30f, 48f), Room = Terrain.MainRoom };
            var idle = InputCmd.From(new Vec2(0f, 0f), 0f, 0);
            PlayerMotor.Step(ref m, idle, s.Terrain, r, def, 0);
            Assert.InRange(m.Y, 0.01f, r.FlySpeed / r.TickHz + 0.01f);
            for (int t = 0; t < r.TickHz * 10; t++) PlayerMotor.Step(ref m, idle, s.Terrain, r, def, 0);
            Assert.Equal(big.HoverHeight, m.Y, 2);
        }

        sealed class Box : IOutbox
        {
            public readonly Queue<byte[]> Out = new Queue<byte[]>();
            public void Send(byte[] data, int len) { var c = new byte[len]; Array.Copy(data, c, len); Out.Enqueue(c); }
        }
    }
}
