// 车会翻第二步：翻了以后（STN-R96.3、R99.2、R102.3、R103、R104；细节设计第二节第 5、7 条）——
// 没变形的车：倒着时贴地的有移动组件照样能开（车顶装了轮子的四脚朝天照样开）；炮跟着车一起转、照样打；下车推一把（推一下就正，四脚朝天也是，STN-R107.2）；
// 变形以后的车：倒着不开，同一个方向按三下方向键往那边爬起来（只往离正着近的那边）；重心出了支撑范围、往正着那边，自己撑起来；
// 快照里翻倒着的车带倒向（别人看得到）。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleTipAfterTests
    {
        static VehicleArmsTests.Rig Car(Blueprint bp) { var g = VehicleArmsTests.Drive(bp: bp); g.Park(); g.Run(3, 0); return g; }
        static readonly Vec2 Gas = new Vec2(0f, 1f);

        /// <summary>小车的车顶上再装三个轮子（贴着车身顶面）：四脚朝天时这三个轮子着地（比底下四个托得少，开得慢一些）。</summary>
        static Blueprint RoofWheels()
        {
            var bp = Vehicles.Buggy(); bp.Name = "roofbuggy"; var parts = bp.Parts.ToList();
            var w = bp.Parts.First(p => p.Vehicle == VehicleKind.Wheel);
            foreach (var at in new[] { new Vec3(1.1f, 1.6f, 0.6f), new Vec3(1.1f, 1.6f, -0.6f), new Vec3(-1.1f, 1.6f, 0f) }) { var top = w; top.Pos = at; parts.Add(top); }
            bp.Parts = parts.ToArray();
            return bp;
        }

        [Fact]
        public void UpsideDownWithWheelsOnTheRoofItStillDrivesWithoutThemItCannot()
        {
            var g = Car(RoofWheels());
            var def = g.R.Units[g.S.E[g.P].Unit];
            Assert.True(def.Lays[(int)Lay.Upside].CanDrive);
            Assert.Equal(VehicleKind.Wheel, def.Lays[(int)Lay.Upside].Gait);
            Assert.True(def.Lays[(int)Lay.Upside].Speed < def.Speed - 0.1f);   // 车顶三个轮子托得少：倒着开得慢
            def.Lays = def.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, 1f })).ToArray();   // 站得稳（只看开）
            g.S.E[g.P].M.Lay = Lay.Upside;
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run(g.R.TickHz * 3, Gas, 0);
            Assert.True((g.S.E[g.P].M.Pos - p0).Len > 3f, "drove " + (g.S.E[g.P].M.Pos - p0).Len);   // STN-R96.3“如果玩家在车顶安装了车轮，就可以继续开”
            Assert.Equal(def.Lays[(int)Lay.Upside].Speed, g.S.E[g.P].M.Speed, 2);   // 按这个倒向的车速
            var b = Car(Vehicles.Buggy());
            var bd = b.R.Units[b.S.E[b.P].Unit];
            Assert.False(bd.Lays[(int)Lay.Upside].CanDrive);
            bd.Lays = bd.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, 1f })).ToArray();   // 四脚朝天站得稳（只看能不能开）
            b.S.E[b.P].M.Lay = Lay.Upside;
            p0 = b.S.E[b.P].M.Pos;
            b.Run(b.R.TickHz * 2, Gas, 0);
            Assert.True((b.S.E[b.P].M.Pos - p0).Len < 0.05f);
        }

        [Fact]
        public void ALyingCarMeetsTheGroundWithThatLaysBody()
        {
            // 对地形的身体换成这个倒向的那一份（细节设计第二节第 4 条“碰撞圆柱的高……换成新倒向那一份的”）：步行机侧倒以后没有正着那么高
            var r = new VehicleRules();
            var def = VehicleSpec.Of(Vehicles.Walker(), r).Unit();
            var lying = new MotorState { Lay = Lay.Left };
            Assert.Equal(def.Lays[(int)Lay.Left].Height, PlayerMotor.MobilityNow(def, lying).BodyHeight, 3);
            Assert.True(PlayerMotor.MobilityNow(def, lying).BodyHeight < def.Mobility.BodyHeight - 0.3f);
            Assert.Equal(def.Mobility.BodyHeight, PlayerMotor.MobilityNow(def, new MotorState()).BodyHeight);   // 正着：车本来的
        }

        [Fact]
        public void ALyingCarsGunsTurnWithItAndStillFire()
        {
            var g = Car(Vehicles.WarBuggy());
            var def = g.R.Units[g.S.E[g.P].Unit];
            def.Lays = def.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, 1f })).ToArray();   // 侧倒站得稳（这辆车侧倒本来站不住，会接着翻）
            g.S.E[g.P].M.Lay = Lay.Left;
            Vec2 at = g.S.E[g.P].M.Pos;
            VehicleArmsTests.Target(g.S, at.X + 8f, at.Z);
            g.Run(g.R.TickHz, InputCmd.Light);
            var fire = g.L.Of(MatchEventType.VehicleFire);
            Assert.NotEmpty(fire);
            var part = g.R.Units[g.S.E[g.P].Unit].Posed.Parts[fire[0].B];
            Vec3 t = VehicleLays.Turn(Lay.Left, part.Pos);                    // 往左倒：零件跟着车一起转（车头朝 +x，车身的 y 转到 +z）
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);
            Assert.Equal(at.X + t.X, fire[0].X, 2); Assert.Equal(at.Z + t.Z, fire[0].Z, 2);
            Assert.True(Math.Abs(t.Z) > 0.5f);                                 // 炮口确实转到车的左边去了
        }

        [Fact]
        public void OnePushRightsACarEvenUpsideDown()
        {
            var g = Car(Vehicles.Buggy());
            var s = g.S; int p = g.P; var r = g.R;
            s.E[p].M.Lay = Lay.Upside;
            g.Run(3, new Vec2(0f, -1f), InputCmd.Jump);                       // 下车（按住后退再跳，ARC-R95）：车照样倒着
            Assert.False(s.IsDriving(p));
            g.Run(r.TickHz, 0);
            int car = s.LyingCarNear(p);
            Assert.True(car >= 0);
            Assert.Equal(Lay.Upside, s.E[car].M.Lay);
            float rad = r.Units[s.E[car].Unit].Radius;
            VehicleArmsTests.Put(s, p, s.E[car].M.Pos.X - rad - 1f, s.E[car].M.Pos.Z);   // 站在车旁（外沿 1 米）
            int hold = (int)Math.Ceiling(r.Vehicles.PushSec * r.TickHz);
            g.Run(hold - 2, InputCmd.Transform); g.Run(1, 0);
            Assert.Equal(Lay.Upside, s.E[car].M.Lay);                         // 没推够 1 秒、松手了：不算
            g.Run(hold, InputCmd.Transform); g.Run(1, 0);
            Assert.Equal(Lay.Upright, s.E[car].M.Lay);                        // 四脚朝天推一下也就正着（STN-R107.2，取代 STN-R99.2 的推两下）
            // 离得远推不动
            s.E[car].M.Lay = Lay.Front;
            VehicleArmsTests.Put(s, p, s.E[car].M.Pos.X - rad - r.Vehicles.PushReach - 1f, s.E[car].M.Pos.Z);
            g.Run(hold + 2, InputCmd.Transform);
            Assert.Equal(Lay.Front, s.E[car].M.Lay);
        }

        static VehicleArmsTests.Rig Transformed()
        {
            var g = Car(Vehicles.Strider());
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Assert.Equal(1, g.R.Units[g.S.E[g.P].Unit].Form);
            return g;
        }

        /// <summary>同一个方向按 n 下（按下一个 tick、松开一个 tick）。</summary>
        static void Taps(VehicleArmsTests.Rig g, Vec2 dir, int n) { for (int k = 0; k < n; k++) { g.Run(1, dir, 0); g.Run(1, 0); } }

        [Fact]
        public void ATransformedCarGetsUpWithThreeTapsTowardUpright()
        {
            var g = Transformed();
            var def = g.R.Units[g.S.E[g.P].Unit];
            def.Lays = def.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, 1f })).ToArray();   // 都站得稳：只看按键爬起来
            g.S.E[g.P].M.Lay = Lay.Left;
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run(g.R.TickHz, Gas, 0);
            Assert.True((g.S.E[g.P].M.Pos - p0).Len < 0.05f);                 // 变形以后倒着：不开
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);
            Taps(g, new Vec2(-1f, 0f), 3);                                     // 往左：越爬越倒，不算
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);
            Taps(g, new Vec2(1f, 0f), 2);
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);                         // 两下不够
            float shield = g.S.E[g.P].Shield;
            Taps(g, new Vec2(1f, 0f), 1);
            Assert.Equal(Lay.Upright, g.S.E[g.P].M.Lay);                      // 第三下：往右爬起来
            g.Run(g.R.TickHz, 0);
            Assert.Equal(shield, g.S.E[g.P].Shield);                          // 爬起来不扣耐久
            g.S.E[g.P].M.Lay = Lay.Upside;
            Taps(g, new Vec2(1f, 0f), 3);
            g.Run(g.R.TickHz, 0);
            Assert.Equal(Lay.Upright, g.S.E[g.P].M.Lay);                      // 四脚朝天：按三下也一次站正（STN-R107.2“按3下就站起了”）
            // 没变形的车按方向键不爬（它推一把、靠变形撑起来）
            var b = Car(Vehicles.Buggy());
            var bd = b.R.Units[b.S.E[b.P].Unit];
            bd.Lays = bd.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, 1f })).ToArray();
            b.S.E[b.P].M.Lay = Lay.Left;
            Taps(b, new Vec2(1f, 0f), 4);
            Assert.Equal(Lay.Left, b.S.E[b.P].M.Lay);
        }

        [Fact]
        public void AFormWhoseWeightHangsOutsideItsFeetRollsItselfButATransformedOneOnlyTowardUpright()
        {
            // 没变形的车：重心在支撑范围外面（余量小于 0），平地上也往那边倒
            var b = Car(Vehicles.Buggy());
            var bd = b.R.Units[b.S.E[b.P].Unit];
            bd.Lays = bd.Lays.Select(l => Copy(l, new[] { 1f, -0.5f, 1f, 1f })).ToArray();   // 往左站不住
            b.S.E[b.P].M.Lay = Lay.Front;
            b.Run(3, 0);
            Assert.Equal(VehicleLays.Next(Lay.Front, 1), b.S.E[b.P].M.Lay);
            // 变形以后：往左翻是离正着更远（侧倒 → 四脚朝天），不翻；往右站不住、往右是翻正：自己撑起来（STN-R96.3“靠变形把自己撑起来”）
            var g = Transformed();
            var def = g.R.Units[g.S.E[g.P].Unit];
            def.Lays = def.Lays.Select(l => Copy(l, new[] { 1f, -0.5f, 1f, 1f })).ToArray();
            g.S.E[g.P].M.Lay = Lay.Left;
            g.Run(3, 0);
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);
            def.Lays = def.Lays.Select(l => Copy(l, new[] { 1f, 1f, 1f, -0.5f })).ToArray();
            g.Run(3, 0);
            Assert.Equal(Lay.Upright, g.S.E[g.P].M.Lay);
        }

        [Fact]
        public void RollingOnAfterAFallIsTheSameFallAndCostsFivePercentOnce()
        {
            // 往左怎么倒都站不住：从正着倒下去以后接着翻（STN-R107.3“不要多段伤害，一次完整倒地扣5%”）
            var b = Car(Vehicles.Buggy());
            var bd = b.R.Units[b.S.E[b.P].Unit];
            bd.Lays = bd.Lays.Select(l => Copy(l, new[] { 1f, -0.5f, 1f, 1f })).ToArray();
            float full = b.S.MaxShieldOf(b.P), shield = b.S.E[b.P].Shield;
            var seen = new System.Collections.Generic.HashSet<Lay>();
            for (int k = 0; k < b.R.TickHz * 3 && !seen.Contains(Lay.Upside); k++) { b.Run(1, 0); seen.Add(b.S.E[b.P].M.Lay); }   // 滚回正着以后再倒是又一次，看到四脚朝天就停
            Assert.Contains(Lay.Left, seen); Assert.Contains(Lay.Upside, seen);   // 真的连着翻了好几下
            Assert.Equal(shield - full * b.R.Vehicles.FlipDamage, b.S.E[b.P].Shield, 2);
            // 倒着又被打翻一下：也是同一次倒地，不扣
            var g = Car(Vehicles.Walker());
            var def = g.R.Units[g.S.E[g.P].Unit];
            g.S.E[g.P].M.Lay = Lay.Right;
            float s0 = g.S.E[g.P].Shield;
            int foe = VehicleArmsTests.Target(g.S, g.S.E[g.P].M.Pos.X, g.S.E[g.P].M.Pos.Z + 3f);
            g.S.TipByImpact(foe, g.P, 100f);
            Assert.NotEqual(Lay.Right, g.S.E[g.P].M.Lay);
            Assert.Equal(s0, g.S.E[g.P].Shield, 2);
        }

        static VehicleLay Copy(VehicleLay l, float[] margin) { return new VehicleLay { Support = l.Support, Com = l.Com, ComHeight = l.ComHeight, Margin = margin, Reach = l.Reach, Lift = l.Lift, Height = l.Height, CanDrive = l.CanDrive, Gait = l.Gait, Speed = l.Speed, Mobility = l.Mobility }; }

        [Fact]
        public void TheSnapshotCarriesTheLayOfALyingCarAndNothingExtraForAnUprightOne()
        {
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle); s.Step();
            int car = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Alive) car = i;
            var up = Wire.Snapshot(s, p, s.E[p].Faction);
            Assert.Equal(Lay.Upright, up.Entities[car].Lay);
            s.E[car].M.Lay = Lay.Back;
            var laid = Wire.Snapshot(s, p, s.E[p].Faction);
            Assert.Equal(Lay.Back, laid.Entities[car].Lay);
            Assert.Equal(up.Bytes + 1, laid.Bytes);                           // 正着的车一个字节也不多
        }
    }
}
