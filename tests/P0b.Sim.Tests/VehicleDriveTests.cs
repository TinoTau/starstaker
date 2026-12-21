// 车头会转（STN-R96.1“做，先做车头会转”；细节设计第一节，STN-R100 确认的数值）：蓝图搭的载具有车头和车速——
// 前后是油门和倒车、左右是转弯；往前沿车头走；轮子停着转不动、履带原地转；倒车最高一半、倒车时左右照真车；松手滑停；
// 机器（代打、以后的车形机器人）用 DriveToward 把“想往哪去”换成油门和方向，开得到目标点。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleDriveTests
    {
        static readonly Vec2 Gas = new Vec2(0f, 1f), Back = new Vec2(0f, -1f), Left = new Vec2(-1f, 0f);

        static VehicleArmsTests.Rig Car(Blueprint bp) { var g = VehicleArmsTests.Drive(bp: bp); g.Park(); g.Run(3, 0); return g; }

        [Fact]
        public void ThrottleDrivesAlongTheHeadingAndTheSpeedBuildsUp()
        {
            var g = Car(Vehicles.Buggy());
            var def = g.R.Units[g.S.E[g.P].Unit];
            Assert.Equal(VehicleKind.Wheel, def.Gait);
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run(1, Gas, 0);
            Assert.InRange(g.S.E[g.P].M.Speed, 0.01f, g.R.Vehicles.Accel[(int)VehicleKind.Wheel] / g.R.TickHz + 1e-4f);   // 一下子不是满速
            g.Run(g.R.TickHz * 3, Gas, 0);
            Assert.Equal(def.Speed, g.S.E[g.P].M.Speed, 3);
            Vec2 d = g.S.E[g.P].M.Pos - p0;
            Assert.True(d.X > 10f && Math.Abs(d.Z) < 0.5f, "drove " + d.X + ", " + d.Z);   // 车头朝 +x：往 +x 走
            // 车头转到 +z：同样踩油门，往 +z 走
            g.S.E[g.P].M.Facing = (float)(Math.PI / 2); g.S.E[g.P].M.Speed = 0f;
            p0 = g.S.E[g.P].M.Pos;
            g.Run(g.R.TickHz * 2, Gas, 0);
            d = g.S.E[g.P].M.Pos - p0;
            Assert.True(d.Z > 5f && Math.Abs(d.X) < 0.5f, "drove " + d.X + ", " + d.Z);
            // 松手：按松手的减速滑停，不是一下子停住
            float v0 = g.S.E[g.P].M.Speed;
            g.Run(g.R.TickHz / 2, 0);
            Assert.Equal(Math.Max(0f, v0 - g.R.Vehicles.Coast[(int)VehicleKind.Wheel] * 0.5f), g.S.E[g.P].M.Speed, 2);
        }

        [Fact]
        public void WheelsNeedSpeedToTurnButTracksTurnOnTheSpot()
        {
            var g = Car(Vehicles.Buggy());
            g.Run(g.R.TickHz, Left, 0);
            Assert.Equal(0f, g.S.E[g.P].M.Facing, 4);                                   // 轮子：停着打方向，车头不动
            g.Run(g.R.TickHz, new Vec2(-1f, 1f), 0);
            Assert.True(g.S.E[g.P].M.Facing > 0.3f && g.S.E[g.P].M.Facing < Math.PI, "heading " + g.S.E[g.P].M.Facing);   // 开起来往左打：车头往左（角度变大）
            var t = Car(Vehicles.Crawler());
            Assert.Equal(VehicleKind.Track, t.R.Units[t.S.E[t.P].Unit].Gait);
            Vec2 p0 = t.S.E[t.P].M.Pos;
            t.Run(t.R.TickHz, Left, 0);
            float want = t.R.Vehicles.TurnDegPerSec[(int)VehicleKind.Track] * (float)Math.PI / 180f;
            Assert.Equal(want, t.S.E[t.P].M.Facing, 2);                                // 履带：原地往左转，一秒转 100 度
            Assert.True((t.S.E[t.P].M.Pos - p0).Len < 0.05f);                          // 原地转，不挪窝
        }

        [Fact]
        public void ReverseIsHalfSpeedAndSteersLikeACar()
        {
            var g = Car(Vehicles.Buggy());
            var def = g.R.Units[g.S.E[g.P].Unit];
            float x0 = g.S.E[g.P].M.Pos.X;
            g.Run(g.R.TickHz * 3, Back, 0);
            Assert.Equal(-def.Speed * g.R.Vehicles.ReverseMul, g.S.E[g.P].M.Speed, 3);   // 倒车最高是前进的一半
            Assert.True(g.S.E[g.P].M.Pos.X < x0 - 5f);
            g.Run(g.R.TickHz / 2, new Vec2(-1f, -1f), 0);                              // 倒车往左打：车尾往左摆，车头往右（角度变小）
            Assert.True(Math.Sin(g.S.E[g.P].M.Facing) < -0.1f, "heading " + g.S.E[g.P].M.Facing);
        }

        [Fact]
        public void PushingIntoAWallTakesTheSpeedAway()
        {
            var g = Car(Vehicles.Crawler());
            var fc = g.S.Terrain.FortCentre; var me = g.R.Units[g.S.E[g.P].Unit];
            VehicleArmsTests.Put(g.S, g.P, fc.X + g.S.Terrain.FortHalf + me.Radius + 3f, fc.Z + g.S.Terrain.FortHalf * 0.5f);   // 东边外墙外面，车头朝墙
            g.S.E[g.P].M.Facing = (float)Math.PI;
            g.Run(g.R.TickHz * 2, Gas, 0);
            Assert.True(g.S.E[g.P].M.Speed < me.Speed * 0.2f, "still at " + g.S.E[g.P].M.Speed);   // 顶着墙：车速没了（不然一松方向一下子就是满速）
        }

        [Fact]
        public void DriveTowardBringsAMachineDriverToAPointBehindIt()
        {
            foreach (var bp in new[] { Vehicles.Buggy(), Vehicles.Crawler() })
            {
                var g = Car(bp);
                var def = g.R.Units[g.S.E[g.P].Unit];
                var m = g.S.E[g.P].M;
                Vec2 goal = m.Pos + new Vec2(-12f, 12f);   // 在车的左后方
                bool there = false;
                for (int t = 0; t < g.R.TickHz * 15 && !there; t++)
                {
                    Vec2 to = goal - m.Pos;
                    Vec2 stick = PlayerMotor.DriveToward(in m, def, g.R, to.Len > 4f ? to.Normalized : to * 0.25f);
                    PlayerMotor.Step(ref m, InputCmd.From(stick, 0f, 0), g.S.Terrain, g.R, def, 0);
                    there = (goal - m.Pos).Len < 2f;
                }
                Assert.True(there, bp.Name + " ended " + (goal - m.Pos).Len + " m away");
            }
            // 已经对准了：油门踩满、方向不打
            var s = new MotorState { Facing = 0f };
            var d2 = VehicleArmsTests.Drive(bp: Vehicles.Buggy());
            Vec2 st = PlayerMotor.DriveToward(in s, d2.R.Units[d2.S.E[d2.P].Unit], d2.R, new Vec2(1f, 0f));
            Assert.Equal(0f, st.X, 4); Assert.Equal(1f, st.Z, 4);
        }

        [Fact]
        public void GettingInTakesTheParkedCarsHeadingAndStartsFromStandstill()
        {
            var g = Car(Vehicles.Crawler());
            g.Run(g.R.TickHz, new Vec2(-1f, 1f), 0);
            float heading = g.S.E[g.P].M.Facing;
            g.Run(3, Back, InputCmd.Jump); g.Run(g.R.TickHz, 0);                      // 下车（按住后退再跳，ARC-R95）
            Assert.False(g.S.IsDriving(g.P));
            Assert.Equal(0f, g.S.E[g.P].M.Speed);
            int car = -1; for (int i = 0; i < g.S.Count; i++) if (g.S.E[i].IsCar && g.S.E[i].Alive && (g.S.E[i].M.Pos - g.S.E[g.P].M.Pos).Len < 6f) car = i;
            Assert.True(car >= 0);
            Assert.Equal(heading, g.S.E[car].M.Facing, 2);                            // 车头朝着下车时开的方向
            // 人走开、转身，再跳上去：车头还是车停着的方向，从停着开起
            g.S.E[g.P].M.Pos = g.S.E[car].M.Pos + new Vec2(-2.5f, 0f); g.S.E[g.P].M.Y = g.S.E[car].M.Y; g.S.E[g.P].M.VelY = 0f; g.S.E[g.P].M.Facing = 2f;
            g.Run(5, 0); g.Run(1, InputCmd.Jump); g.Run(10, 0);
            Assert.True(g.S.IsDriving(g.P));
            Assert.Equal(heading, g.S.E[g.P].M.Facing, 2);
            Assert.Equal(0f, g.S.E[g.P].M.Speed);
        }
    }
}
