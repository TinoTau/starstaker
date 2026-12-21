// 载具的运动机构与变形（ARC-R260、R261、R270）：机构按规则转、伸；一辆车两种形态（全关、全开），各自验证、各自的走法；
// 驾驶室里按变形键，机构按各自的速度动过去，走完换成另一种形态。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleMechTests
    {
        static readonly VehicleRules R = new VehicleRules();

        [Fact]
        public void TheStriderRollsOnWheelsAndWalksOnItsLegsWhenTheHingesAreOpen()
        {
            var bp = Vehicles.Strider();
            var spec = VehicleSpec.Of(bp, R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            Assert.Equal(VehicleKind.Wheel, spec.Move);
            Assert.NotNull(spec.FormB);
            Assert.Equal(VehicleKind.Leg, spec.FormB.Move);                      // 腿转下来、比轮子低：按步足走（ARC-R232）
            Assert.True(spec.FormB.Speed < spec.Speed && spec.FormB.StepHeight > spec.StepHeight);
            Assert.True(spec.FormB.Height > spec.Height);                         // 被腿撑高了
            Assert.Equal(1f, spec.TransformSec, 3);                               // 90 度，每秒 90 度
            // 谁跟着谁动：右边的关节带着右边的腿，不带车身、轮子、另一条腿
            var rig = spec.Rig;
            Assert.Equal(2, rig.Joints.Length);
            int k = Array.IndexOf(rig.Joints, 6);
            Assert.True(rig.Moves(k, 8)); Assert.False(rig.Moves(k, 9)); Assert.False(rig.Moves(k, 0)); Assert.False(rig.Moves(k, 2));
            // 全开：右腿竖着、在关节正下方；全关就是原样；一半是 45 度
            var open = rig.Pose(1f);
            var legR = open.Parts[8];
            Assert.Equal(1.1f, legR.Pos.X, 3);
            Assert.Equal(0f, legR.Pos.Y - VehicleEditor.Extent(legR, new Vec3(0f, 1f, 0f)), 3);   // 腿底就是最低点，在地面上
            Assert.Same(bp, rig.Pose(0f));
            var half = rig.Pose(0.5f).Parts[8];
            Assert.True(half.Pos.X > 1.1f && half.Pos.X < 1.9f);
            // 文本：机构多一个数（Travel），读回来逐字相同；别的零件的写法不变
            string text = bp.ToText();
            Assert.Contains("part hinge -1 1.1 0.9 0 0.1 0.1 0.1 0 0 0 -90", text);
            Assert.Equal(text, Blueprint.Parse(text).ToText());
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint t 1\npart wheel -1 0 0 0 1 1 1 0 0 0 5\n"));
            Assert.Throws<FormatException>(() => Blueprint.Parse("blueprint t 1\npart hinge -1 0 0 0 1 1 1 0 0 0\n"));
        }

        // 变形后不合规矩的车（腿太短、转下去也够不着地）照样能转过去，但“全开”那种形态要合规矩：否则整辆车不合规矩
        [Fact]
        public void BothFormsHaveToBeValid()
        {
            var bp = Vehicles.Strider();
            bp.Parts[6].Travel = 0f; bp.Parts[7].Travel = 0f;                      // 机构不动：两种形态一样，照样合规矩
            Assert.True(VehicleSpec.Of(bp, R).Valid);
            var heavy = Vehicles.Strider();
            heavy.Parts[0].Half = new Vec3(1f, 0.9f, 1f); heavy.Parts[0].Pos = new Vec3(0f, 1.6f, 0f);   // 车身很重：四个轮子托得动（6 吨），两条腿托不动（5 吨）
            heavy.Parts[1].Pos = new Vec3(0f, 2.9f, 0f);
            var spec = VehicleSpec.Of(heavy, R);
            Assert.Equal(VehicleKind.Wheel, spec.Move); Assert.DoesNotContain(spec.Problems, p => p.StartsWith("too heavy"));
            Assert.Contains(spec.Problems, p => p.StartsWith("when transformed: too heavy"));
        }

        // 驾驶室里按变形键（ARC-R270）：一秒之后换成步足那种形态，走得慢；再按一下变回来；下车停着的是此刻的形态
        [Fact]
        public void PressingTransformInTheCockpitSwitchesFormsAfterTheMechanismsHaveMoved()
        {
            var r = MatchRuleSet.Create("vehicle-yard", MatchRuleSet.Create("vehicle-yard").Params);
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle); s.Step();
            short wheels = r.Yard.Units[4];
            Assert.Equal("vehicle:strider", r.Units[wheels].Name);
            int legs = r.Units[wheels].OtherForm;
            Assert.Equal(wheels + 1, legs); Assert.Equal(wheels, r.Units[legs].OtherForm);
            Assert.Equal(1, r.Units[legs].Form);
            int car = -1; for (int i = 0; i < s.Count; i++) if (s.E[i].IsCar && s.E[i].Unit == wheels) car = i;
            uint seq = 0;
            Action<int, Vec2, byte> run = (ticks, move, b) => { for (int t = 0; t < ticks; t++) { s.SubmitInput(p, InputCmd.From(move, 0f, b), seq++, 0, -1f); s.Step(); } };
            s.E[p].M.Pos = s.E[car].M.Pos + new Vec2(-2.5f, 0f); s.E[p].M.Y = 0f; s.E[p].M.VelY = 0f;
            run(5, new Vec2(0f, 0f), 0); run(1, new Vec2(0f, 0f), InputCmd.Jump); run(10, new Vec2(0f, 0f), 0);
            Assert.True(s.IsDriving(p)); Assert.Equal(wheels, s.E[p].Unit);
            float shield = s.E[p].Shield;
            run(3, new Vec2(0f, 0f), InputCmd.Transform);                         // 按住三个 tick：只算一次
            run(r.TickHz / 2, new Vec2(0f, 0f), 0);
            Assert.Equal(wheels, s.E[p].Unit);                                     // 机构还没走完
            run(r.TickHz, new Vec2(0f, 0f), 0);
            Assert.Equal(legs, s.E[p].Unit);
            Assert.Equal(shield, s.E[p].Shield);
            run(r.TickHz, new Vec2(0f, 1f), 0);                                    // 先加速到最高车速（STN-R96.1：前后是油门，车速慢慢上去）
            float x0 = s.E[p].M.Pos.X; run(r.TickHz, new Vec2(0f, 1f), 0);
            Assert.InRange(s.E[p].M.Pos.X - x0, r.Units[legs].Speed * 0.85f, r.Units[legs].Speed * 1.05f);   // 按步足的速度走
            // 再按一下，变回轮子
            run(1, new Vec2(0f, 0f), InputCmd.Transform); run(r.TickHz * 2, new Vec2(0f, 0f), 0);
            Assert.Equal(wheels, s.E[p].Unit);
            // 变成步足再下车：停着的是步足那种形态，再上车还是它
            run(1, new Vec2(0f, 0f), InputCmd.Transform); run(r.TickHz * 2, new Vec2(0f, 0f), 0);
            run(3, new Vec2(0f, -1f), InputCmd.Jump); run(r.TickHz * 2, new Vec2(0f, 0f), 0);
            Assert.False(s.IsDriving(p));
            Assert.Equal(legs, s.E[car].Unit);
        }
    }
}
