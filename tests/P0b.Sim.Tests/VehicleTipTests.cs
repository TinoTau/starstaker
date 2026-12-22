// 车会翻第一步（STN-R96、R103、R104；细节设计第二节第 1 至 4 条）：六种倒向、一次翻 90 度；定型时每种倒向各算一份（支撑范围、重心、倾翻余量）；
// 没变形的车：坡太陡、台阶太高、挨了带冲击的一下、被敌对的车撞就往那边翻；变形以后只有巨大化首领的技能、被车撞才翻；翻一次掉 5% 耐久。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleTipTests
    {
        static VehicleArmsTests.Rig Car(Blueprint bp) { var g = VehicleArmsTests.Drive(bp: bp); g.Park(); g.Run(3, 0); return g; }

        [Fact]
        public void RollingOneWayGoesRoundTheFourSidesNinetyDegreesAtATime()
        {
            // 一直往左翻：正着 → 往左倒 → 四脚朝天 → 往右倒 → 正着
            Assert.Equal(Lay.Left, VehicleLays.Next(Lay.Upright, 1));
            Assert.Equal(Lay.Upside, VehicleLays.Next(Lay.Left, 1));
            Assert.Equal(Lay.Right, VehicleLays.Next(Lay.Upside, 1));
            Assert.Equal(Lay.Upright, VehicleLays.Next(Lay.Right, 1));
            // 往前翻：车头着地 → 四脚朝天；往后翻回来
            Assert.Equal(Lay.Front, VehicleLays.Next(Lay.Upright, 0));
            Assert.Equal(Lay.Upside, VehicleLays.Next(Lay.Front, 0));
            Assert.Equal(Lay.Upright, VehicleLays.Next(Lay.Front, 2));
            Assert.Equal(Lay.Back, VehicleLays.Next(Lay.Upright, 2));
            Assert.Equal(Lay.Right, VehicleLays.Next(Lay.Upright, 3));
        }

        [Fact]
        public void EachLayIsBakedFromItsOwnLowestPartsAndAWideLowCarHasMoreMargin()
        {
            var r = new VehicleRules();
            var buggy = VehicleSpec.Of(Vehicles.Buggy(), r); var walker = VehicleSpec.Of(Vehicles.Walker(), r);
            var up = buggy.Lays[(int)Lay.Upright];
            for (int i = 0; i < buggy.Blueprint.Parts.Length; i++) Assert.Equal(buggy.Blueprint.Parts[i].Vehicle == VehicleKind.Wheel, up.Support[i]);   // 正着：四个轮子贴地
            Assert.Equal(up.Margin[1], up.Margin[3], 3);                                    // 左右对称
            // 照算：车身 3.6、驾驶座 0.512、四个轮子各 0.256 立方米；重心高 (3.6×0.9 + 0.512×1.6 + 1.024×0.4) ÷ 5.136 ≈ 0.870；轮子外沿 1.4 米 → 余量 1.4 ÷ 0.870 ≈ 1.609
            Assert.Equal(0.870f, up.ComHeight, 2);
            Assert.Equal(1.609f, up.Margin[1], 2);
            Assert.True(up.Margin[1] > walker.Lays[(int)Lay.Upright].Margin[1], "the wide low buggy should be harder to roll than the tall walker");
            // 四脚朝天：贴地的是最高的那件（驾驶座）
            var upside = buggy.Lays[(int)Lay.Upside];
            for (int i = 0; i < buggy.Blueprint.Parts.Length; i++) Assert.Equal(buggy.Blueprint.Parts[i].Vehicle == VehicleKind.Seat, upside.Support[i]);
            // 车顶装了轮子：四脚朝天时轮子贴地（STN-R96.3“如果玩家在车顶安装了车轮，就可以继续开”——能开是下一步，这里先看贴地）
            var bp = Vehicles.Buggy(); var parts = bp.Parts.ToList();
            foreach (var w in bp.Parts.Where(p => p.Vehicle == VehicleKind.Wheel).ToArray()) { var top = w; top.Pos = new Vec3(w.Pos.X, 2.4f, w.Pos.Z); parts.Add(top); }
            bp.Parts = parts.ToArray();
            var roofed = VehicleSpec.Of(bp, r).Lays[(int)Lay.Upside];
            Assert.Equal(4, Enumerable.Range(0, bp.Parts.Length).Count(i => roofed.Support[i] && bp.Parts[i].Vehicle == VehicleKind.Wheel));
        }

        /// <summary>试验场的地面在 (x0..x1, z0..z1) 一块改成往 -z 倾斜的坡（正切 tan），返回坡中间的一点。</summary>
        static Vec2 SideSlope(Terrain t, float tan)
        {
            int n = t.HN + 1; float x0 = 40f, x1 = 70f, z0 = 20f, z1 = 50f;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    float x = ix * t.Cell, z = iz * t.Cell;
                    if (x >= x0 && x <= x1 && z >= z0 && z <= z1) t.H[iz * n + ix] = 5f + (z - z0) * tan;
                }
            return new Vec2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f);
        }

        [Fact]
        public void OnASteepSideSlopeTheTallWalkerRollsDownhillButTheWideBuggyStaysUp()
        {
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r);
            int buggy = r.Yard.Units[0], walker = r.Yard.Units[2];
            float mb = r.Units[buggy].Lays[0].Margin[3], mw = r.Units[walker].Lays[0].Margin[3];
            float tan = (mb + mw) * 0.5f;                                            // 比步行机的余量陡、比小车的缓
            Vec2 at = SideSlope(s.Terrain, tan);
            Func<int, MotorState> sit = u =>
            {
                var m = new MotorState { Pos = at, Room = Terrain.MainRoom, Facing = 0f };   // 车头朝 +x：坡往车的右边（-z）低下去
                m.Y = s.Terrain.FieldHeight(at.X, at.Z); m.PeakY = m.Y;
                for (int k = 0; k < 3; k++) PlayerMotor.Step(ref m, InputCmd.From(new Vec2(0f, 0f), 0f, 0), s.Terrain, r, r.Units[u], 0);
                return m;
            };
            var w = sit(walker);
            Assert.Equal(Lay.Right, w.Lay);                                           // 往下坡（右边）倒
            Assert.True(w.FlipLeft > 0);
            Assert.Equal(Lay.Upright, sit(buggy).Lay);
            // 浮空的车浮着，坡再陡也不翻
            SideSlope(s.Terrain, mw * 4f);
            Assert.Equal(Lay.Upright, sit(r.Yard.Units[3]).Lay);
        }

        [Fact]
        public void DrivingOffALedgeRollsTheCarOverTheDrop()
        {
            // 一块 2.5 米高的平台（掩体格子），平台边在 z = 35；小车（台阶只迈得上 0.3 米）右边还踩在平台上，车身中间（重心）已经悬在平台外
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r); var t = s.Terrain; int n = t.HN + 1;
            for (int iz = 0; iz < n; iz++) for (int ix = 0; ix < n; ix++) { float x = ix * t.Cell, z = iz * t.Cell; if (x >= 36f && x <= 84f && z >= 16f && z <= 54f) t.H[iz * n + ix] = 0f; }
            for (int cz = 20; cz < 35; cz++) for (int cx = 40; cx < 80; cx++) t.Set(cx, cz, true);
            t.CoverHeight = 2.5f;
            var def = r.Units[r.Yard.Units[0]];
            var m = new MotorState { Pos = new Vec2(60f, 35.4f), Room = Terrain.MainRoom, Facing = 0f };
            m.Y = t.Ground(Terrain.MainRoom, m.Pos.X, m.Pos.Z, def.Radius, 5f); m.PeakY = m.Y;
            Assert.True(m.Y > 2.4f);                                                  // 还托在平台上
            PlayerMotor.Step(ref m, InputCmd.From(new Vec2(0f, 0f), 0f, 0), t, r, def, 0);
            Assert.Equal(Lay.Left, m.Lay);                                            // 往悬空的那边（左边，+z）倒
            // 浮空的车浮着，平台边上不翻
            var hover = r.Units[r.Yard.Units[3]];
            var h = new MotorState { Pos = new Vec2(60f, 35.4f), Room = Terrain.MainRoom, Facing = 0f };
            h.Y = t.Ground(Terrain.MainRoom, h.Pos.X, h.Pos.Z, hover.Radius, 5f) + hover.HoverHeight; h.PeakY = h.Y;
            for (int k = 0; k < 10; k++) PlayerMotor.Step(ref h, InputCmd.From(new Vec2(0f, 0f), 0f, 0), t, r, hover, 0);
            Assert.Equal(Lay.Upright, h.Lay);
        }

        [Fact]
        public void BackingOffALedgeDropsTheTailAndPointsTheNoseUp()
        {
            // 倒车开出平台边：车尾先掉，往后倒（车尾着地），车头朝天——开车的人看出去是朝上的（Unity 查看 r578 子代理觉得朝下，这里钉死规则）
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r); var t = s.Terrain; int n = t.HN + 1;
            for (int iz = 0; iz < n; iz++) for (int ix = 0; ix < n; ix++) { float x = ix * t.Cell, z = iz * t.Cell; if (x >= 36f && x <= 84f && z >= 16f && z <= 54f) t.H[iz * n + ix] = 0f; }
            for (int cz = 20; cz < 50; cz++) for (int cx = 60; cx < 80; cx++) t.Set(cx, cz, true);   // 平台在 x ≥ 60，车尾那边（-x）是落差
            t.CoverHeight = 2.5f;
            var def = r.Units[r.Yard.Units[0]];
            var m = new MotorState { Pos = new Vec2(59.6f, 35f), Room = Terrain.MainRoom, Facing = 0f };   // 车头朝 +x（平台里），车身中间已经退到平台外
            m.Y = t.Ground(Terrain.MainRoom, m.Pos.X, m.Pos.Z, def.Radius, 5f); m.PeakY = m.Y;
            PlayerMotor.Step(ref m, InputCmd.From(new Vec2(0f, 0f), 0f, 0), t, r, def, 0);
            Assert.Equal(Lay.Back, m.Lay);
            Assert.Equal(1f, VehicleLays.Turn(Lay.Back, new Vec3(1f, 0f, 0f)).Y, 4);   // 车身的车头方向转到朝上（客户端画车、驾驶舱的歪法用的是同一个 Turn）
        }

        [Fact]
        public void TippingOnTheGroundInAMatchAlsoCostsFivePercent()
        {
            // 对局里开出平台边翻了（PlayerMotor 报上来）：和被打翻一样掉 5%（小车的台阶只迈得上 0.3 米，平台 2.5 米高）
            var g = Car(Vehicles.Buggy());
            var t = g.S.Terrain; Vec2 at = g.S.E[g.P].M.Pos;
            int cx0 = (int)at.X - 6, cz0 = (int)at.Z - 8;
            for (int cz = cz0; cz < (int)at.Z; cz++) for (int cx = cx0; cx < cx0 + 12; cx++) t.Set(cx, cz, true);   // 车的右边（-z）是一块掩体平台
            t.CoverHeight = 2.5f;
            float top = t.CoverTop(cx0, cz0);
            g.S.E[g.P].M.Pos = new Vec2(at.X, (int)at.Z + 0.4f); g.S.E[g.P].M.Y = t.Ground(Terrain.MainRoom, at.X, (int)at.Z + 0.4f, g.R.Units[g.S.E[g.P].Unit].Radius, top + 1f); g.S.E[g.P].M.PeakY = g.S.E[g.P].M.Y;
            float shield = g.S.E[g.P].Shield, full = g.S.MaxShieldOf(g.P);
            for (int k = 0; k < 10 && g.S.E[g.P].M.Lay == Lay.Upright; k++) g.Run(1, 0);
            Assert.Equal(Lay.Left, g.S.E[g.P].M.Lay);
            Assert.Equal(shield - full * g.R.Vehicles.FlipDamage, g.S.E[g.P].Shield, 2);
        }

        [Fact]
        public void EveryLayTurnsAndTurnsBackAndPointsItsOwnAxisDown()
        {
            var v = new Vec3(0.3f, -1.7f, 2.9f);
            for (int k = 0; k < VehicleLays.Count; k++)
            {
                var l = (Lay)k;
                Vec3 back = VehicleLays.Back(l, VehicleLays.Turn(l, v));
                Assert.Equal(v.X, back.X, 4); Assert.Equal(v.Y, back.Y, 4); Assert.Equal(v.Z, back.Z, 4);
            }
            // 往左倒：车身的左边（+z）朝下、车顶朝左；车头着地：车身的 +x 朝下
            Assert.Equal(-1f, VehicleLays.Turn(Lay.Left, new Vec3(0f, 0f, 1f)).Y, 4); Assert.Equal(1f, VehicleLays.Turn(Lay.Left, new Vec3(0f, 1f, 0f)).Z, 4);
            Assert.Equal(-1f, VehicleLays.Turn(Lay.Right, new Vec3(0f, 0f, -1f)).Y, 4);
            Assert.Equal(-1f, VehicleLays.Turn(Lay.Front, new Vec3(1f, 0f, 0f)).Y, 4); Assert.Equal(1f, VehicleLays.Turn(Lay.Front, new Vec3(0f, 1f, 0f)).X, 4);
            Assert.Equal(-1f, VehicleLays.Turn(Lay.Back, new Vec3(-1f, 0f, 0f)).Y, 4);
            Assert.Equal(-1f, VehicleLays.Turn(Lay.Upside, new Vec3(0f, 1f, 0f)).Y, 4);
        }

        [Fact]
        public void AHardHitRollsAnUntransformedCarAwayFromTheHitterAndCostsFivePercent()
        {
            var g = Car(Vehicles.Walker());
            var def = g.R.Units[g.S.E[g.P].Unit];
            int foe = VehicleArmsTests.Target(g.S, g.S.E[g.P].M.Pos.X, g.S.E[g.P].M.Pos.Z + 3f);   // 从车的左边打过来
            float full = g.S.MaxShieldOf(g.P), shield = g.S.E[g.P].Shield;
            float soft = def.Lays[0].Margin[3] * def.Mass / g.R.Vehicles.ImpactPerStaggerSec;   // 刚好不够的冲击（硬直秒数）
            g.S.TipByImpact(foe, g.P, soft * 0.9f);
            Assert.Equal(Lay.Upright, g.S.E[g.P].M.Lay);
            g.S.TipByImpact(foe, g.P, soft * 1.1f);
            Assert.Equal(Lay.Right, g.S.E[g.P].M.Lay);                               // 往被推的那边（右边）倒
            Assert.Equal(shield - full * g.R.Vehicles.FlipDamage, g.S.E[g.P].Shield, 2);
            Assert.Equal(full, g.S.MaxShieldOf(g.P));
            // 翻倒的那一下（0.6 秒）开不了（倒着以后能不能开看贴地的有没有移动组件，VehicleTipAfterTests）
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run((int)(g.R.Vehicles.FlipSec * g.R.TickHz) - 1, new Vec2(0f, 1f), 0);
            Assert.True((g.S.E[g.P].M.Pos - p0).Len < 0.05f);
        }

        [Fact]
        public void ATransformedCarOnlyFallsToAGiantChiefOrARam()
        {
            var g = Car(Vehicles.Strider());
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Assert.Equal(1, g.R.Units[g.S.E[g.P].Unit].Form);
            int foe = VehicleArmsTests.Target(g.S, g.S.E[g.P].M.Pos.X, g.S.E[g.P].M.Pos.Z + 3f);
            g.S.TipByImpact(foe, g.P, 100f);                                          // 普通的怪：再大的冲击也不翻（STN-R103）
            Assert.Equal(Lay.Upright, g.S.E[g.P].M.Lay);
            g.S.E[foe].Unit = (short)g.R.Pve.NativeBossGiant;                          // 巨大化的首领（有方块体）
            Assert.NotNull(g.R.Units[g.S.E[foe].Unit].Body);
            g.S.TipByImpact(foe, g.P, 100f);
            Assert.Equal(Lay.Right, g.S.E[g.P].M.Lay);
        }

        [Fact]
        public void AnEnemyCarRammingInRollsBothOverAwayFromEachOther()
        {
            Assert.Equal(Lay.Back, Ram(true, out Lay hit));   // 撞人的往后（离开对方那边）倒
            Assert.Equal(Lay.Left, hit);                      // 被撞的车头朝 +x：右边（-z）被撞，往左（离开对方那边）倒
            Assert.Equal(Lay.Upright, Ram(false, out hit));   // 友军的车互相穿过，不算撞
            Assert.Equal(Lay.Upright, hit);
        }

        /// <summary>开着的步行机全速往 +z 冲向一辆停着不动的同款车（hostile：敌对的），返回自己和对方的倒向。</summary>
        static Lay Ram(bool hostile, out Lay other)
        {
            var g = Car(Vehicles.Walker());
            var r = g.R; var s = g.S; int a = g.P;
            r.Vehicles.RamMinSpeed = 1f;
            int b = s.JoinPlayer(0, MatchRuleSet.UnitRifle); s.Step();
            s.E[b].Unit = s.E[a].Unit; s.E[b].Shield = s.MaxShieldOf(b);
            if (hostile) s.E[b].Faction = (byte)r.WildFaction;
            Vec2 at = s.E[a].M.Pos; float reach = r.Units[s.E[a].Unit].Radius * 2f;
            VehicleArmsTests.Put(s, b, at.X, at.Z + reach + 0.3f); s.E[b].M.Facing = 0f;
            s.E[a].M.Facing = (float)Math.PI / 2; s.E[a].M.Speed = r.Units[s.E[a].Unit].Speed;
            for (int t = 0; t < 15 && s.E[a].M.Lay == Lay.Upright; t++) g.Run(1, new Vec2(0f, 1f), 0);
            other = s.E[b].M.Lay;
            return s.E[a].M.Lay;
        }
    }
}
