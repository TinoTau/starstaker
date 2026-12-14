// 堡垒上的机关在对局外自己来回动（ARC-R389，用户 2026-12-14 19:49：“闲逛时机关自己来回动”）。只是画面：这里测的是“此刻摆成什么样”的算法。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FortMechanismTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }

        /// <summary>一段 8 米的墙，东头粘一个转动关节，关节上再粘一根 2 米的墙柱；旁边另有能源设施和指挥室。返回各件的序号。</summary>
        static VehicleEditor Gate(string joint, out int wall, out int hinge, out int leaf)
        {
            var e = new VehicleEditor(true) { Name = "gate" };
            e.PlaceOnGround(Piece("energy facility"), -12f, 10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), 12f, 10f, 0f, 0f, 0f);
            wall = e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(wall, e.Ray(V(10f, 3f, -10f), V(-1f, 0f, 0f), out hit, out n));
            hinge = e.Attach(Piece(joint), wall, n, hit, 0f, 0f, 0f);
            Assert.Equal(hinge, e.Ray(V(10f, 3f, -10f), V(-1f, 0f, 0f), out hit, out n));
            leaf = e.Attach(Piece("wall post 2 m"), hinge, n, hit, 0f, 0f, 0f);
            return e;
        }

        // 堡垒没有驾驶座：机关两边体积大的那一边不动——墙不动，墙柱跟着关节转；别的建筑都不动
        [Fact]
        public void OnAFortressTheBiggerSideOfAJointStaysAndTheSmallerSideMoves()
        {
            int wall, hinge, leaf;
            var e = Gate("hinge (door, turns 90)", out wall, out hinge, out leaf);
            var bp = new Blueprint { Name = "g", Version = 1, Parts = e.Parts.ToArray() };
            var rig = new VehicleRig(bp, true);
            Assert.True(rig.Fortress && rig.HasJoints && rig.HasForms && !rig.HasSwing);
            Assert.Single(rig.Joints);
            for (int i = 0; i < bp.Parts.Length; i++) Assert.Equal(i == leaf, rig.Moves(0, i));
            // 全开：墙柱绕关节转了 90 度；堡垒不像载具那样把最低点挪回地面——没动的零件一丝不差
            var open = rig.Pose(1f);
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                if (i == leaf) continue;
                Assert.Equal(bp.Parts[i].Pos.X, open.Parts[i].Pos.X); Assert.Equal(bp.Parts[i].Pos.Y, open.Parts[i].Pos.Y); Assert.Equal(bp.Parts[i].Pos.Z, open.Parts[i].Pos.Z);
                Assert.Equal(bp.Parts[i].Yaw, open.Parts[i].Yaw);
            }
            float before = (bp.Parts[leaf].Pos - bp.Parts[hinge].Pos).Len, after = (open.Parts[leaf].Pos - bp.Parts[hinge].Pos).Len;
            Assert.Equal(before, after, 3);                                              // 离关节一样远
            Assert.True((open.Parts[leaf].Pos - bp.Parts[leaf].Pos).Len > 1f);            // 确实挪了地方
            // 载具的规矩没有变：同一份零件按载具算（没有驾驶座）什么都不动
            var asVehicle = new VehicleRig(bp);
            for (int i = 0; i < bp.Parts.Length; i++) Assert.False(asVehicle.Moves(0, i));
            // 编辑器的开关（堡垒模式）用的是同一段
            var prev = e.Preview(1f);
            Assert.Equal(open.Parts[leaf].Pos.X, prev.Parts[leaf].Pos.X, 4); Assert.Equal(open.Parts[leaf].Pos.Z, prev.Parts[leaf].Pos.Z, 4);
        }

        // “自己来回动”：从关走到开、停一下、走回关、停一下，周而复始
        [Fact]
        public void MechanismsGoThereHoldComeBackHoldAndRepeat()
        {
            Assert.Equal(0f, FortMechanisms.Phase(0.0, 2f, 1f));
            Assert.Equal(0.5f, FortMechanisms.Phase(1.0, 2f, 1f), 5);
            Assert.Equal(1f, FortMechanisms.Phase(2.0, 2f, 1f), 5);
            Assert.Equal(1f, FortMechanisms.Phase(2.9, 2f, 1f));
            Assert.Equal(0.5f, FortMechanisms.Phase(4.0, 2f, 1f), 5);
            Assert.Equal(0f, FortMechanisms.Phase(5.5, 2f, 1f));
            Assert.Equal(0.5f, FortMechanisms.Phase(6.0 + 1.0, 2f, 1f), 5);   // 一轮 6 秒，第二轮一样

            int wall, hinge, leaf;
            var e = Gate("hinge (door, turns 90)", out wall, out hinge, out leaf);
            var baked = Bake.Run(new Blueprint { Name = "g", Version = 1, Parts = e.Parts.ToArray() }, V(100f, 0f, 100f));
            var rig = FortMechanisms.Rig(baked);
            var buf = new VehicleRig.PoseBuffer();
            float move = rig.TransformSec(R.Vehicles), hold = R.Pve.Fort.MechHoldSec;
            Assert.Equal(90f / R.Vehicles.HingeDegPerSec, move, 4); Assert.True(hold > 0f);
            Func<double, Vec3> leafAt = sec => FortMechanisms.Pose(rig, sec * R.TickHz, R, buf).Parts[leaf].Pos;
            Vec3 shut = baked.Parts[leaf].Pos, wide = rig.Pose(1f).Parts[leaf].Pos;
            Assert.Equal(0f, (leafAt(0) - shut).Len, 4);
            Assert.Equal(0f, (leafAt(move + hold * 0.5) - wide).Len, 3);                 // 走到头停着
            Assert.Equal(0f, (leafAt(2 * move + hold * 1.5) - shut).Len, 3);             // 走回来停着
            float mid = (leafAt(move * 0.5) - shut).Len;
            Assert.True(mid > 0.1f && mid < (wide - shut).Len);                          // 半路上
            Assert.Equal(0f, (leafAt(2 * (move + hold) + move * 0.5) - leafAt(move * 0.5)).Len, 3);   // 周而复始

            // 没有机关的堡垒：原样，不新建东西
            var plain = FortMechanisms.Rig(Bake.Run(Blueprints.Fort(R.Pve.Fort), V(0f, 0f, 0f)));
            Assert.False(plain.HasJoints);
            Assert.Same(plain.Base, FortMechanisms.Pose(plain, 123, R, buf));
        }

        // 来回摆的机关照载具的正弦摆；对局里挡人的方块体不跟着动（ARC-R296：对局里机关收着）
        [Fact]
        public void ASwingSwaysAndTheSolidsThatBlockNeverMove()
        {
            int wall, hinge, leaf;
            var e = Gate("swing (sways 45)", out wall, out hinge, out leaf);
            var bp = new Blueprint { Name = "g", Version = 1, Parts = e.Parts.ToArray() };
            var baked = Bake.Run(bp, V(0f, 0f, 0f));
            var before = baked.Solids.Items[leaf].Centre;
            var rig = FortMechanisms.Rig(baked);
            Assert.True(rig.HasSwing && !rig.HasForms);
            var buf = new VehicleRig.PoseBuffer();
            double quarter = R.Vehicles.SwingPeriodSec * R.TickHz * 0.25;
            var a = FortMechanisms.Pose(rig, quarter, R, buf).Parts[leaf].Pos;
            var b = FortMechanisms.Pose(rig, quarter * 3.0, R, new VehicleRig.PoseBuffer()).Parts[leaf].Pos;
            Assert.True((a - bp.Parts[leaf].Pos).Len > 0.5f); Assert.True((a - b).Len > 1f);   // 摆到两头
            Assert.Equal(before.X, baked.Solids.Items[leaf].Centre.X); Assert.Equal(before.Z, baked.Solids.Items[leaf].Centre.Z);   // 定型出来的方块体没有被改
            Assert.Equal(bp.Parts[leaf].Pos.X, baked.Parts[leaf].Pos.X);
        }
    }
}
