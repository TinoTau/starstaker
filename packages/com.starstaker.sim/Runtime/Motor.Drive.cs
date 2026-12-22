// 车头会转（STN-R96.1“做，先做车头会转”；细节设计第一节，STN-R100 确认）：蓝图搭的载具有车头和车速，前后是油门和倒车，左右是转弯。
// 服务器和客户端预测走同一段（PlayerMotor.Step 里调 Drive）；玩家的摇杆、代打和装了核心的车（CarBots.cs）、阵型跟随都进同一个“车走一步”——
// 玩家直接给油门和方向，机器给“想往哪去”，由 DriveToward 换成油门和方向（一处定义）。
using System;

namespace StarStaker.Sim
{
    public static partial class PlayerMotor
    {
        const float TwoPi = 6.28318548f;

        /// <summary>
        /// 车走一步之前：按输入（MoveX 是左右、MoveZ 是前后，都是相对车头的）改车速和车头，返回这一步按哪个方向、多大比例走（和人走路的 Move 同一个意思，交给 Step 往下算）。
        /// stopped：硬直等不能动的时候，油门、方向都当松开（车照样按松手的减速滑停）。
        /// 轮子停着转不动，越快转得越灵（到最高车速的 WheelFullTurnAt 倍最灵）；履带、步足、浮空原地能转。倒车最高是前进的 ReverseMul 倍；倒车时左右照真车（往左打，车尾往左摆）。
        /// </summary>
        public static Vec2 Drive(ref MotorState s, InputCmd c, UnitDef def, MatchRuleSet rules, float dt, bool stopped)
        {
            var vr = rules.Vehicles; var lay = LayNow(def, s);   // 翻倒的车按这个倒向的走法、车速（STN-R96.3）；正着的就是车本来的
            int k = (int)(lay != null ? lay.Gait : def.Gait);
            float top = lay != null ? lay.Speed : def.Speed;
            // 变形以后翻倒了：方向键只管爬起来（STN-R102.3，GetUp），不开
            if (top <= 0f || def.Speed <= 0f || (def.Form != 0 && s.Lay != Lay.Upright)) { s.Speed = 0f; return new Vec2(0f, 0f); }
            float steer = stopped ? 0f : Clamp1(c.MoveX / 127f), throttle = stopped ? 0f : Clamp1(c.MoveZ / 127f);
            float want = throttle >= 0f ? throttle * top : throttle * top * vr.ReverseMul;
            // 往同一边推、还没到想要的车速：按加速；松手、反着推、超了：按松手的减速
            float rate = s.Speed * want >= 0f && Math.Abs(want) > Math.Abs(s.Speed) ? vr.Accel[k] : vr.Coast[k];
            s.Speed = Toward(s.Speed, want, rate * dt);
            float turn = vr.TurnDegPerSec[k] * (TwoPi / 360f);
            if (!vr.TurnInPlace[k]) turn *= Math.Min(1f, Math.Abs(s.Speed) / Math.Max(1e-3f, vr.WheelFullTurnAt * top));
            float back = s.Speed < 0f || (s.Speed == 0f && throttle < 0f) ? -1f : 1f;
            s.Facing = Wrap(s.Facing - steer * back * turn * dt);   // 往左打（steer 小于 0）车头往左：角度变大
            float f = s.Speed / def.Speed;   // 交给 Step 乘单位的速度（这个倒向的车速可以和正着的不一样）
            return new Vec2((float)Math.Cos(s.Facing) * f, (float)Math.Sin(s.Facing) * f);
        }

        /// <summary>
        /// 机器开车（代打、装了核心的车和阵型跟随）：想往 want 那边走（长度 0 到 1 是想要的车速占最高车速的比例），换成摇杆的左右（方向）和前后（油门）。
        /// 对得越准开得越快；差得多就边转边慢慢开；轮子停着转不动，所以要转的时候也给一点油门。
        /// </summary>
        public static Vec2 DriveToward(in MotorState s, UnitDef def, MatchRuleSet rules, Vec2 want)
        {
            float len = Math.Min(1f, want.Len);
            if (len < 1e-3f) return new Vec2(0f, 0f);
            float err = Wrap((float)Math.Atan2(want.Z, want.X) - s.Facing + TwoPi * 0.5f) - TwoPi * 0.5f;   // -π 到 π：正是要往左转
            float steer = Clamp1(-err / (TwoPi / 12f));   // 差 30 度以上打满方向
            float aligned = (float)Math.Cos(err);
            var lay = LayNow(def, s);
            float throttle = len * Math.Max(aligned, rules.Vehicles.TurnInPlace[(int)(lay != null ? lay.Gait : def.Gait)] ? 0f : DriveTurnThrottle);
            return new Vec2(steer, throttle);
        }
        const float DriveTurnThrottle = 0.35f;   // 轮子要转身时至少给这么多油门（占位）

        /// <summary>摇杆（左右、前后，相对车头）在地面上指的方向：火箭冲刺朝推的方向冲（ARC-R282），往左推就往车的左边冲。</summary>
        public static Vec2 StickWorld(float facing, InputCmd c)
        {
            float x = Clamp1(c.MoveX / 127f), z = Clamp1(c.MoveZ / 127f), cs = (float)Math.Cos(facing), sn = (float)Math.Sin(facing);
            return new Vec2(cs * z + sn * x, sn * z - cs * x);   // 前是 (cos, sin)，右是 (sin, -cos)
        }

        /// <summary>
        /// 车撞上东西、被挡住：车速按这一步实际走出去的比例降下来（不然顶着墙松开方向一下子就是满速）。
        /// 比的是这一步该走多远（Vel，已经算上了水、减速这些），所以只有真的被挡住才降。冲刺（火箭）那几步、在空中（跳起来、往下掉）时不管：
        /// 半空中被墙挡住要照旧认得出来（ARC-R294 火箭跳被外墙挡了一下就不算了）。
        /// </summary>
        static void Bumped(ref MotorState s, float moved, float dt)
        {
            float should = s.Vel.Len * dt;
            if (s.DashLeft > 0 || should < 1e-5f || moved >= should) return;
            s.Speed *= moved / should;
        }

        static float Clamp1(float v) { return v < -1f ? -1f : v > 1f ? 1f : v; }
        static float Toward(float v, float to, float step) { return v < to ? Math.Min(to, v + step) : Math.Max(to, v - step); }
        static float Wrap(float a) { a %= TwoPi; return a < 0f ? a + TwoPi : a; }
    }
}
