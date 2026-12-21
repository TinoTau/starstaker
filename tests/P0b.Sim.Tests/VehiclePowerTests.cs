// 载具耗电（ARC-R274，用户 2026-12-13 21:23）：开着的车按会动的零件耗堡垒的电，排在所有建筑之后；电不够时开不动、浮空的落地、攻击组件和机构都停。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehiclePowerTests
    {
        // 会动的零件才耗电：车身、驾驶座不耗
        [Fact]
        public void OnlyMovingPartsUsePower()
        {
            var r = MatchRuleSet.Create("pve-zone").Vehicles;
            Assert.Equal(0f, r.Power[(int)VehicleKind.Body]); Assert.Equal(0f, r.Power[(int)VehicleKind.Seat]);
            for (int k = (int)VehicleKind.Wheel; k < VehicleRules.KindCount; k++) Assert.True(r.Power[k] > 0f, ((VehicleKind)k) + " moves but uses no power");
            var buggy = VehicleSpec.Of(Vehicles.Buggy(), r);
            Assert.Equal(4f * r.Power[(int)VehicleKind.Wheel], buggy.Power);
            var war = VehicleSpec.Of(Vehicles.WarBuggy(), r);
            Assert.Equal(war.Power, war.FormB.Power);   // 两种形态零件一样
        }

        // 堡垒的电先给建筑，剩下的才给开着的车：电够时车照常开；不够时车断电——开不动、攻击组件不开火、变不了形；建筑一栋也不断
        [Fact]
        public void TheFortressIsPoweredFirstAndAnUnpoweredVehicleCannotMoveFireOrTransform()
        {
            // 发电 100：建筑正好用完（外墙炮台 4 × 15 + 车间 40），车分不到电
            var g = VehicleArmsTests.Drive(energy: 100f);
            var at = g.Park();
            g.Run(2, 0);
            var unit = g.R.Units[g.S.E[g.P].Unit];
            Assert.True(g.S.E[g.P].M.NoPower);
            Assert.Equal(100f + unit.Power, g.S.PowerDemand);                        // 车的耗电算在耗电里
            for (int b = 0; b < g.S.FortDown.Length; b++) Assert.True(g.S.FortBuildingWorking(b));   // 建筑照常工作
            int t = VehicleArmsTests.Target(g.S, at.X + 9f, at.Z);
            float x0 = g.S.E[g.P].M.Pos.X;
            g.Run(g.R.TickHz * 2, new Vec2(0f, 1f), InputCmd.Light);
            Assert.InRange(g.S.E[g.P].M.Pos.X - x0, -0.01f, 0.01f);                  // 开不动
            Assert.Empty(g.L.Of(MatchEventType.VehicleFire));                       // 不开火
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Assert.Equal(0, g.R.Units[g.S.E[g.P].Unit].Form);                       // 变不了形
            Assert.Empty(g.L.Of(MatchEventType.VehicleTransform));
            // 能源设施多发出电来：车有电了，照常开、开火
            g.R.Pve.Fort.EnergyOutput = 100f + unit.Power;
            g.Run(2, 0);
            Assert.False(g.S.E[g.P].M.NoPower);
            g.Run(g.R.TickHz, new Vec2(0f, 1f), 0);                                  // 先加速（STN-R96.1：前后是油门）
            x0 = g.S.E[g.P].M.Pos.X;
            g.Run(g.R.TickHz, new Vec2(0f, 1f), InputCmd.Light);
            Assert.True(g.S.E[g.P].M.Pos.X - x0 > unit.Speed * 0.5f);
            Assert.NotEmpty(g.L.Of(MatchEventType.VehicleFire));
            // 下车：车不再耗电
            g.Run(3, 0);
            g.Run(3, new Vec2(0f, -1f), InputCmd.Jump);
            g.Run(5, 0);
            Assert.False(g.S.IsDriving(g.P));
            // 车还在场：指挥室里绑它的那扇传送门耗电（ARC-R366“有传送门时按传送门数量耗电”；原来是 100）
            Assert.Equal(100f + g.R.Pve.Fort.Command.PortalPower, g.S.PowerDemand);
            Assert.False(g.S.E[g.P].M.NoPower);
        }

        // ARC-R274“浮空载具会落地”：断了电的浮空车慢慢落到地面（同降落伞的下落），不摔坏
        [Fact]
        public void AnUnpoweredHoverVehicleSettlesToTheGroundWithoutHarm()
        {
            var g = VehicleArmsTests.Drive(bp: Vehicles.Skimmer());
            var at = g.Park();
            g.Run(g.R.TickHz * 2, 0);
            var unit = g.R.Units[g.S.E[g.P].Unit];
            float ground = g.S.Terrain.FieldHeight(at.X, at.Z);
            Assert.InRange(g.S.E[g.P].M.Y - ground, unit.HoverHeight - 0.05f, unit.HoverHeight + 0.05f);
            float shield = g.S.E[g.P].Shield;
            g.R.Pve.Fort.EnergyOutput = 100f;
            float y0 = g.S.E[g.P].M.Y;
            g.Run(3, 0);
            Assert.True(g.S.E[g.P].M.NoPower);
            for (int k = 0; k < g.R.TickHz * 2; k++)
            {
                float before = g.S.E[g.P].M.Y;
                g.Run(1, 0);
                Assert.True(before - g.S.E[g.P].M.Y <= g.R.ChuteFallSpeed / g.R.TickHz + 1e-3f);   // 慢慢往下
            }
            Assert.True(g.S.E[g.P].M.Y < y0);
            Assert.InRange(g.S.E[g.P].M.Y - ground, -0.01f, 0.01f);
            Assert.Equal(shield, g.S.E[g.P].Shield);
            // 来电了：又浮起来
            g.R.Pve.Fort.EnergyOutput = 200f;
            g.Run(g.R.TickHz * 2, 0);
            Assert.InRange(g.S.E[g.P].M.Y - ground, unit.HoverHeight - 0.05f, unit.HoverHeight + 0.05f);
        }

        // 没有堡垒供电的地方（试验场、内部世界；PvP 现在还造不了车）：车不耗电，一直有电
        [Fact]
        public void WithoutAFortressGridVehiclesAreAlwaysPowered()
        {
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r);
            int p = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle)); s.Step();
            int car = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Unit == r.Yard.Units[0]) car = i;
            uint seq = 0;
            Action<int, Vec2, byte> run = (ticks, move, b) => { for (int t = 0; t < ticks; t++) { s.SubmitInput(p, InputCmd.From(move, 0f, b), seq++, 0, -1f); s.Step(); } };
            s.E[p].M.Pos = s.E[car].M.Pos + new Vec2(-2.5f, 0f); s.E[p].M.Y = s.E[car].M.Y; s.E[p].M.VelY = 0f;
            run(5, new Vec2(0f, 0f), 0); run(1, new Vec2(0f, 0f), InputCmd.Jump); run(10, new Vec2(0f, 0f), 0);
            Assert.True(s.IsDriving(p));
            float x0 = s.E[p].M.Pos.X; run(r.TickHz, new Vec2(0f, 1f), 0);   // 前后是油门（STN-R96.1）
            Assert.False(s.E[p].M.NoPower);
            Assert.True(s.E[p].M.Pos.X - x0 > 1f);
        }
    }
}
