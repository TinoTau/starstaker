// 运动状态与走一步的结果（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public struct MotorState
    {
        public byte Room;              // 在哪个房间（Terrain.ShapeOf 的下标；ARC-R155）：Pos、Y 是相对这个房间的形状说的。只通过传送装置换（ARC-R157）
        public byte Warps;             // 被传送装置送走过几次（0..WarpMask，到头从 0 再数）：只有服务器改。客户端校正时据此认出“是服务器把我送走的”，不算预测错了
        public const int WarpMask = 31; // 线上占 5 位（和几个开关挤在一个字节里）
        public Vec2 Pos, Vel;
        public float Facing;           // 朝哪：人是瞄准的方向；蓝图搭的载具是车头（STN-R96.1“车头会转”，Motor.Drive.cs）
        public float Speed;            // 蓝图搭的载具的车速（米每秒，正是往前、负是倒车）；人用不到，一直是 0
        public Lay Lay;                // 蓝图搭的载具的倒向（STN-R96 车会翻，VehicleLay.cs）；人一直是 Upright
        public byte FlipLeft;          // 正在翻倒：还剩几个 tick（这期间开不了，炮照样打）
        public byte UpDir, UpTaps, UpStick;   // 变形以后翻倒了按方向键爬起来（STN-R102.3）：按的哪个方向、按了几下、上一步摇杆在哪个方向（255 为没推）
        public int DodgeCd, InvulnLeft, DashLeft, AttackCd, SafeLeft;
        public int StallLeft, LungeCd; // 出手后的停顿；突进冷却
        public Vec2 DashDir;
        public float DashSpeed;        // 当前冲刺的速度（闪避或突进）
        public byte Heat;
        public byte Ammo;              // 弹匣余量；0 表示尚未装填（首次出手时装满）
        // ---- 高度（P1a）----
        public float Y, VelY;          // 脚底高度与纵向速度
        public float PeakY;            // 离地以来到过的最高处，用来算坠落高度
        public byte Flight;            // 飞行等级 0..10（装备词条；ARN-06、ARN-16、ARN-22）
        public bool Hover;             // 正在飞行：停在空中不下落，直到落地
        public bool Chute;             // 开着降落伞（ARC-R245：在半空中下浮空车）：下落最快 ChuteFallSpeed，落地不摔伤，落地就收起
        public bool RocketJump;        // 火箭跳在空中（ARC-R283）：落地那一下砸到身边的敌人（MotorResult.RocketLanded），落地不摔伤；半空中被挡了一下（撞到外墙）就不算了，照常摔（ARC-R294）
        public bool FromFort;          // 上一次踩的是浮着的己方堡垒（ARC-R422）：从上面掉下来落地不摔伤；落在别处那一下清掉
        public bool CommandSmall;      // 身体是指挥室里的小个子（ARC-R371）：在屋里时是；出了屋，等原样大小放得下的那一步才变回去
        public bool CommandOut;        // 这一次出生、复活以后已经从指挥室的大门走出来过（拿过那 30 秒无敌，ARC-R369）：再进再出不再给。出生、复活时整个运动状态换新，自然清掉
        public bool NoPower;           // 开着的载具断了电（ARC-R274、R277：堡垒的电先给堡垒，剩下的才给载具）：开不动，浮空的慢慢落地（同降落伞的下落，不摔伤）。服务器每 tick 定，跟着运动状态发给客户端
        public float DashVelY;         // 空中突进的纵向速度（ARN-28）；闪避为 0
        public int StaggerLeft;        // 硬直：不能移动、出手、闪避（GDD-01-R005.3、R007）
        public int StopLeft, PendStop; public uint PendStopSeq;   // 卡肉（ARC-R458、R471、R489）：打中巨大化首领以后，攻击动作停在半路这么多 tick——出手间隔、出手后的停顿、连段与大风车的计时不走，别的照常；Pend* 同硬直：从约定的输入序号起生效
        public int PendStagger; public uint PendStaggerSeq; // 已经判定、还没开始的硬直：从这个输入序号起生效（让被打的人的画面不被拉回）
        public int GlideLeft;          // 主动闪避收尾的滑行还剩多久（CMB-28）
        public int WindLeft;           // 前摇还剩多久；到 0 时出手（CMB-21）
        public bool WindHeavy;         // 前摇中的这一击是重击
        public byte WindLunge; public float WindLungePitch; public bool WindLungeTarget; // 按下时请求的突进，出手时使用
        public int BurstLeft;          // 大于 0：刚开过火，继续按住算连发（CMB-22）
        public bool Bursting;          // 正在连发：移速更慢
        public byte Momentum;          // 势能层数（GDD-02-R002）
        public byte LastAct;           // 上一个连招动作：0 无，1 闪避，2 轻击，3 重击
        public int ChainLeft;          // 连招还能保留多久
        public int ChargeTicks;        // 重击蓄力了多久（双手锤）
        public bool FlipInvert;        // 壳体里刚越过轴心：升降输入反向，直到松开，这样按住“升”会一路飞到对面
        public int HangLeft;           // 空中滞留：这段时间不受重力（ARN-19）
        public bool DashFloat;         // 当前这次冲刺不受重力（有飞行等级的闪避、突进；ARN-14、ARN-18）
        public byte AttrSpeed;         // 装备的“移动速度”属性等级 0..10（GDD-05-R006）：走路的速度按它放大；闪避、突进不变
        public byte Slow;              // 被减速的百分比（死斗，肉鸽近战追踪 6 级）：服务器每次处理输入前写入，客户端从快照拿到
        public byte SpinLeft;          // 大风车还要转多少 tick（双手锤蓄力重击，EQP-46）；0 为没在转
        public byte FlaskLeft;         // 正在喝血瓶：这个动作还剩多少 tick（前摇加后摇）；0 为没在喝
        public byte FlaskCharges;      // 血瓶还剩几次
        public byte RogSpeed;          // 主武器“速度”维度此刻的等级（GDD-04）：出手间隔按它缩短。服务器每次处理输入前写入，客户端从快照拿到

        /// <summary>
        /// 两份运动状态是否一致：客户端校正时拿“当时预测的”与“服务器发来的”比，唯一的比较函数。
        /// 房间必须相同；位置与高度允许 posEps 以内的误差（posErr 返回实际误差，按所在房间的形状算：shape 由调用方按 a.Room 取）；其余字段必须逐个相等。
        /// 新增字段时在这里加一行；测试 MotorStateTests 会逐字段检查有没有漏。
        /// </summary>
        public static bool Same(in MotorState a, in MotorState b, ArenaShape shape, float posEps, out float posErr)
        {
            if (a.Room != b.Room || a.Warps != b.Warps) { posErr = float.PositiveInfinity; return false; } // 不在同一个房间、中间被传送过：位置没法比，一定不一致
            float errY = a.Y - b.Y;
            posErr = (float)Math.Sqrt(shape.Delta(a.Pos, b.Pos).LenSq + errY * errY);
            return posErr <= posEps
                && a.Vel.X == b.Vel.X && a.Vel.Z == b.Vel.Z && a.Facing == b.Facing && a.Speed == b.Speed && a.Lay == b.Lay && a.FlipLeft == b.FlipLeft && a.UpDir == b.UpDir && a.UpTaps == b.UpTaps && a.UpStick == b.UpStick
                && a.DodgeCd == b.DodgeCd && a.InvulnLeft == b.InvulnLeft && a.DashLeft == b.DashLeft && a.AttackCd == b.AttackCd && a.SafeLeft == b.SafeLeft
                && a.StallLeft == b.StallLeft && a.LungeCd == b.LungeCd
                && a.DashDir.X == b.DashDir.X && a.DashDir.Z == b.DashDir.Z && a.DashSpeed == b.DashSpeed
                && a.Heat == b.Heat && a.Ammo == b.Ammo && a.CommandOut == b.CommandOut && a.CommandSmall == b.CommandSmall
                && a.VelY == b.VelY && a.PeakY == b.PeakY && a.Flight == b.Flight && a.Hover == b.Hover && a.Chute == b.Chute && a.NoPower == b.NoPower && a.RocketJump == b.RocketJump && a.FromFort == b.FromFort && a.DashVelY == b.DashVelY
                && a.StaggerLeft == b.StaggerLeft && a.PendStagger == b.PendStagger && a.PendStaggerSeq == b.PendStaggerSeq
                && a.StopLeft == b.StopLeft && a.PendStop == b.PendStop && a.PendStopSeq == b.PendStopSeq
                && a.GlideLeft == b.GlideLeft
                && a.WindLeft == b.WindLeft && a.WindHeavy == b.WindHeavy
                && a.WindLunge == b.WindLunge && a.WindLungePitch == b.WindLungePitch && a.WindLungeTarget == b.WindLungeTarget
                && a.BurstLeft == b.BurstLeft && a.Bursting == b.Bursting
                && a.Momentum == b.Momentum && a.LastAct == b.LastAct && a.ChainLeft == b.ChainLeft && a.ChargeTicks == b.ChargeTicks
                && a.FlipInvert == b.FlipInvert && a.HangLeft == b.HangLeft && a.DashFloat == b.DashFloat && a.RogSpeed == b.RogSpeed && a.AttrSpeed == b.AttrSpeed && a.SpinLeft == b.SpinLeft && a.Slow == b.Slow && a.FlaskLeft == b.FlaskLeft && a.FlaskCharges == b.FlaskCharges;
        }
    }

    public struct MotorResult
    {
        public bool Dodged;
        public bool RocketLanded;   // 火箭跳落地了（ARC-R283）：模拟按载具大小砸身边的敌人
        public bool FiredLight, FiredHeavy, Overheated;
        public bool Reloading;
        public float Lunged; // 本次出手横向突进了多远（米）；0 为没有突进
        public float LungedY; // 本次突进的纵向位移（空中突进才有）
        public bool Jumped;
        public bool WindStarted; // 这一 tick 开始了前摇
        public int Finisher;   // 这一击是终结技：消耗了几层势能
        public float Charge01; // 这次重击的蓄力程度 0..1
        public bool Flipped; // 本 tick 越过了壳体的轴心
        public bool Tipped;  // 本 tick 车倒地了（从正着翻倒，坡太陡、台阶太高，STN-R96.2；接着翻的不算，STN-R107.3）：模拟扣车的耐久（Motor.Tip.cs）
        public float Fell;   // 本 tick 落地时的坠落高度（米）；0 为没有落地
        public bool FlaskHeal; // 这一 tick 血瓶回上血了（前摇走完）
        public bool Spin;      // 这次重击是大风车（蓄够了）；否则蓄力武器的重击是一记横挥
        public bool SpinHit;   // 大风车这一 tick 又打了一圈
    }
}
