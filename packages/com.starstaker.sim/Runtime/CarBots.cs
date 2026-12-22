// 车队第二轮：自己开、自己打的车（STN-R99.3“驾驶座和核心可以同装……没人开就听 RTS 指令”、STN-R111“载具装了机器人核心就可以接受rts指令”）。
// 就是停着的、装了机器人核心的车：只装核心的（没人能开）、驾驶座和核心同装、此刻没人开的。都是载具——在载具车间门口造、停在停车场、占车位，
// 不算机器人名额、不走运兵舱（机器人是运兵舱投的带主武器的小兵，STN-R111）。
// 怎么动：机器人的那套脑子（UnitBrains：索敌、移动、攻击、巡逻、跟随指令）算出“想往哪去”，由 PlayerMotor.DriveToward 换成油门和方向，
// 进和玩家开车同一个“车走一步”（PlayerMotor.Step：车头会转、按车的规矩翻）。打：车上的攻击组件各自瞄准、轮流开火（ARC-R269，StepArms），
// 一直扣着扳机——射程里没有敌人的那件自己让给下一件。有人开着的车不听指令；人下车后原地待命（LeaveCar）。
// 翻倒了：等 1.5 秒自己起身（STN-R110.5）。土著现在不开车，以后土著开车走同一段。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>
        /// 听 RTS 指令的单位：机器人、停着的装了核心的车（STN-R99.3、R111）。客户端选单位、服务器收指令都按这一条。
        /// 停着的车在场上是 Monster 类的实体（ARC-R99），只有它们的单位是蓝图载具。
        /// </summary>
        public static bool Commandable(EntityKind kind, UnitDef def)
        {
            return kind == EntityKind.Robot || (kind == EntityKind.Monster && def.Vehicle != null && def.RobotCore);
        }

        /// <summary>i 这一步自己开、自己打：组装好了、没人开的装了核心的车。</summary>
        bool SelfDriven(int i)
        {
            var d = Rules.Units[E[i].Unit];
            return d.Vehicle != null && E[i].Alive && E[i].Deployed && Commandable(E[i].Kind, d) && Tick >= E[i].ReadyTick;
        }

        /// <summary>每个实体这一步想往哪去（UnitBrains 算，长度 0 到 1）：自己开的车由 StepSelfDriven 换成油门和方向。</summary>
        Vec2[] carWant = new Vec2[0];

        /// <summary>
        /// 自己开的车追着目标开到多近就停下来打：车上够得最远的那件（火炮、激光炮按射程，铁笼按扔得多远）的 CarStandOff 倍；只有锯齿的（或没有攻击组件的）开到跟前去碰。
        /// </summary>
        float StandOff(UnitDef def)
        {
            float reach = 0f;
            if (def.Posed != null)
                foreach (var p in def.Posed.Parts)
                    reach = Math.Max(reach, RangedReach(p.Vehicle));
            return reach * CarStandOff;
        }
        const float CarStandOff = 0.8f;   // 停在射程的八成（占位：目标往后退一点还够得着）

        /// <summary>自己开的车每一步：想往哪去换成油门和方向、走一步（和玩家开车同一段，会翻），扣着扳机让攻击组件自己找目标。玩家走完之后调。</summary>
        void StepSelfDriven()
        {
            for (int i = 0; i < Count; i++)
            {
                if (E[i].Kind == EntityKind.Player || !SelfDriven(i)) continue;
                var def = Rules.Units[E[i].Unit];
                // 翻倒了（翻的那一下走完）：等 SelfRightSec 秒自己起身（STN-R110.5；客户端在这段时间画一个晃着往上撑的占位动画，P0cApp.Lay.cs）
                if (E[i].M.Lay == Lay.Upright) E[i].RightAt = 0;
                else if (E[i].M.FlipLeft == 0 && E[i].RightAt == 0) E[i].RightAt = Tick + Math.Max(1, Ticks(Rules.Vehicles.SelfRightSec));
                else if (E[i].RightAt > 0 && Tick >= E[i].RightAt) { PlayerMotor.Right(ref E[i].M, Rules); E[i].RightAt = 0; }
                var cmd = InputCmd.From(PlayerMotor.DriveToward(E[i].M, def, Rules, carWant[i]), 0f, 0);
                var res = PlayerMotor.Step(ref E[i].M, cmd, Terrain, Rules, def, E[i].Faction, Field);
                if (res.Tipped) Tipped(i);
                if (!E[i].Alive || armReady.Length == 0) continue;
                int a = ArmSeat(i);
                if (armReady[a].Length != (def.Posed != null ? def.Posed.Parts.Length : 0)) ResetArms(a, E[i].Unit);
                StepArms(i, a, true);
            }
        }
    }
}
