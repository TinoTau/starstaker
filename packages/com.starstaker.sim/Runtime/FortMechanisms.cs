// 堡垒上的机关在对局外自己来回动（清单第 4 项；ARC-R389，用户 2026-12-14 19:49：“闲逛时机关自己来回动”）。
//
// 依据：BLD-10 开合门、升降台这类机关在战斗中禁止使用，游历时可以体验；BLD-06 机关用于观赏和搞笑；
//   ARC-R296 对局里只有堡垒的攻击组件会动，墙、门、别的机关都收着（没有动）。
// 做法：机关就是载具上的那三种机构零件（转动关节、伸缩、来回摆），摆姿势用的是载具的同一段（VehicleRig.Pose）。
//   转动关节、伸缩：从关走到开、停一下、走回关、停一下，周而复始（各按载具的机构速度，最慢的走完算一趟）；来回摆的照载具的正弦摆。
//   只是看着玩：挡人的方块体、建筑的范围都不变（还是全关时的样子），所以这里只算“此刻摆成什么样”，由画面去画。
//   按 tick 算，看同一个产区的人看到的是同一刻的样子。什么时候动由画面决定：没有 PvE 对局的闲逛（ARC-R216）和编辑器里；对局里不调这里（ARC-R296）。
using System;

namespace StarStaker.Sim
{
    public static class FortMechanisms
    {
        /// <summary>来回走的机关此刻开了几成（0 全关、1 全开）：moveSec 秒走过去，停 holdSec 秒，moveSec 秒走回来，再停 holdSec 秒。</summary>
        public static float Phase(double sec, float moveSec, float holdSec)
        {
            double move = Math.Max(1e-3, moveSec), hold = Math.Max(0.0, holdSec), t = sec % (2.0 * (move + hold));
            if (t < move) return (float)(t / move);
            if (t < move + hold) return 1f;
            if (t < 2.0 * move + hold) return (float)(1.0 - (t - move - hold) / move);
            return 0f;
        }

        /// <summary>堡垒蓝图的机关（零件与定型出来的方块体一一对应：Baked.Parts）。</summary>
        public static VehicleRig Rig(Baked fort) { return new VehicleRig(new Blueprint { Name = "fort", Version = 1, Parts = fort.Parts }, true); }

        /// <summary>第 tick 个 tick 时堡垒的零件摆成什么样（位置相对蓝图原点，与 Baked.Parts 同一套坐标）；没有机关就是原样。摆在 buf 里。</summary>
        public static Blueprint Pose(VehicleRig rig, double tick, MatchRuleSet rules, VehicleRig.PoseBuffer buf)
        {
            if (!rig.HasJoints) return rig.Base;
            float f = rig.HasForms ? Phase(tick / rules.TickHz, rig.TransformSec(rules.Vehicles), rules.Pve.Fort.MechHoldSec) : 0f;
            float swing = rig.HasSwing ? VehicleRig.SwingAt(tick, rules.TickHz, rules.Vehicles.SwingPeriodSec) : 0f;
            return rig.Pose(f, swing, buf);
        }
    }
}
