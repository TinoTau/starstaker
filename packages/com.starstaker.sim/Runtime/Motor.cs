// 玩家角色的移动与出手判定。客户端预测和服务器调用的是同一个函数，输入是量化后的 InputCmd，
// 所以在没有别的单位挤占时两边结果逐位相同。计时器按“已处理的输入数”递减，而不是按服务器时钟。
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
        public float Facing;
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
        public bool NoPower;           // 开着的载具断了电（ARC-R274、R277：堡垒的电先给堡垒，剩下的才给载具）：开不动，浮空的慢慢落地（同降落伞的下落，不摔伤）。服务器每 tick 定，跟着运动状态发给客户端
        public float DashVelY;         // 空中突进的纵向速度（ARN-28）；闪避为 0
        public int StaggerLeft;        // 硬直：不能移动、出手、闪避（GDD-01-R005.3、R007）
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
                && a.Vel.X == b.Vel.X && a.Vel.Z == b.Vel.Z && a.Facing == b.Facing
                && a.DodgeCd == b.DodgeCd && a.InvulnLeft == b.InvulnLeft && a.DashLeft == b.DashLeft && a.AttackCd == b.AttackCd && a.SafeLeft == b.SafeLeft
                && a.StallLeft == b.StallLeft && a.LungeCd == b.LungeCd
                && a.DashDir.X == b.DashDir.X && a.DashDir.Z == b.DashDir.Z && a.DashSpeed == b.DashSpeed
                && a.Heat == b.Heat && a.Ammo == b.Ammo
                && a.VelY == b.VelY && a.PeakY == b.PeakY && a.Flight == b.Flight && a.Hover == b.Hover && a.Chute == b.Chute && a.NoPower == b.NoPower && a.RocketJump == b.RocketJump && a.DashVelY == b.DashVelY
                && a.StaggerLeft == b.StaggerLeft && a.PendStagger == b.PendStagger && a.PendStaggerSeq == b.PendStaggerSeq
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
        public float Fell;   // 本 tick 落地时的坠落高度（米）；0 为没有落地
        public bool FlaskHeal; // 这一 tick 血瓶回上血了（前摇走完）
        public bool Spin;      // 这次重击是大风车（蓄够了）；否则蓄力武器的重击是一记横挥
        public bool SpinHit;   // 大风车这一 tick 又打了一圈
    }

    public static class PlayerMotor
    {
        /// <summary>秒换算成 tick：唯一的换算处（Simulation.Ticks 也调它）。</summary>
        public static int Ticks(float seconds, int hz) { return (int)Math.Ceiling(seconds * hz - 1e-4f); }

        /// <summary>离地面这么近就算站在地面上（米）。数值容差，不是玩法数值；服务器、客户端预测、客户端的空中判断共用。</summary>
        public const float GroundEps = 0.01f;

        /// <summary>到了约定的输入序号，硬直开始。服务器与客户端在同一个序号上调用，所以两边一致。</summary>
        public static void ApplyPending(ref MotorState s, uint seq)
        {
            if (s.PendStagger > 0 && seq >= s.PendStaggerSeq) { s.StaggerLeft = s.PendStagger; s.PendStagger = 0; }
        }

        public const byte ActDodge = 1, ActLight = 2, ActHeavy = 3;

        /// <summary>
        /// 连招（GDD-02-R002）：闪避→轻击→重击→闪避 是正向，每接上一步加一层势能，最多 3 层。
        /// 反向衔接的攻击（闪避后直接重击、重击后接轻击）是终结技，消耗全部势能。返回消耗的层数。
        /// </summary>
        static int Chain(ref MotorState s, byte act, MatchRuleSet rules, int hz)
        {
            int spent = 0;
            byte prev = s.LastAct;
            bool forward = (prev == ActDodge && act == ActLight) || (prev == ActLight && act == ActHeavy) || (prev == ActHeavy && act == ActDodge);
            bool reverse = (prev == ActDodge && act == ActHeavy) || (prev == ActHeavy && act == ActLight);
            if (forward) { if (s.Momentum < rules.MomentumMax) s.Momentum++; }
            else if (reverse && s.Momentum > 0) { spent = s.Momentum; s.Momentum = 0; }
            s.LastAct = act;
            s.ChainLeft = Ticks(rules.MomentumHoldSec, hz);
            return spent;
        }

        /// <summary>room 号房间里的位置 p 在不在 faction 一方自己的安全区里。</summary>
        public static bool InsideOwnSafeZone(int room, Vec2 p, List<ZoneVolume> zones, int faction, Terrain t)
        {
            for (int i = 0; i < zones.Count; i++)
                if ((zones[i].Flags & ZoneFlags.SafeZone) != 0 && zones[i].Owner == faction && zones[i].Contains(room, p, t)) return true;
            return false;
        }

        /// <summary>从 from 走到 (x,z) 会不会被挡住：地形（掩体、陡坡、深水，Terrain.MoveBlocked），或对方的安全区（ARE-26：敌方玩家本人不能进入对方安全区）。</summary>
        public static bool Blocked(int room, Vec2 from, float x, float z, float r, Terrain t, List<ZoneVolume> zones, int faction, float y)
        {
            if (t.MoveBlocked(room, from.X, from.Z, x, z, r, y)) return true;
            if (t.EdgeBuffer > 0f) { float d = t.EdgeDistance(x, z); if (d < t.EdgeBuffer && d < t.EdgeDistance(from.X, from.Z)) return true; } // 边缘缓冲带：不能主动往里走得更深（PVE-53）
            for (int i = 0; i < zones.Count; i++)
            {
                var zv = zones[i];
                if ((zv.Flags & ZoneFlags.SafeZone) == 0 || zv.Owner == faction) continue;
                if (zv.Overlaps(room, x, z, r, t)) return true;
            }
            return false;
        }

        /// <summary>满护盾时按血瓶不算数（EQP-51，用户 2026-12-10：“满护甲时阻止消耗血瓶”）。运动状态里没有护盾，所以由调用方在走这一步之前过一遍：服务器（Simulation.StepPlayer）与客户端预测（ClientCore）用的是同一个函数。</summary>
        public static InputCmd GateFlask(InputCmd c, float shield, float maxShield)
        {
            if (shield >= maxShield) c.Buttons &= unchecked((byte)~InputCmd.Flask);
            return c;
        }

        public static MotorResult Step(ref MotorState s, InputCmd c, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction) { return Step(ref s, c, terrain, rules, def, faction, null); }

        /// <summary>
        /// around：场上会挡住或拉动玩家的副武器实体（物理掩体、引力雷）。服务器从模拟里取，客户端从快照里取，两边走同一段代码，所以预测一致；
        /// 为 null 或空时与没有这个参数逐位相同。
        /// </summary>
        public static MotorResult Step(ref MotorState s, InputCmd c, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction, MotorField around)
        {
            // 蓝图搭的载具不用驾驶员手里的武器：攻击键开的是车上的攻击组件（ARC-R269，Simulation.StepArms 读原来的按键）
            if (def.Vehicle != null) c.Buttons = (byte)(c.Buttons & ~(InputCmd.Light | InputCmd.Heavy));
            // 断了电的载具开不动（ARC-R278，用户 2026-12-13 21:23：“断电时开不动，浮空载具会落地”）：移动、跳、闪避都不算；下车照常（模拟读原来的按键）
            if (def.Vehicle != null && s.NoPower) { c.MoveX = 0; c.MoveZ = 0; c.MoveY = 0; c.Buttons = (byte)(c.Buttons & ~(InputCmd.Jump | InputCmd.Dodge)); }
            // 自带走法的单位（载具，ARC-R229；BLD-08 由零件算出来的坡度、水、台阶、浮空）：这一步按它的走法，走完换回走路的规矩
            if (!def.OwnMobility) return StepAs(ref s, c, terrain, rules, def, faction, around);
            var walk = terrain.BeginMove(def.Mobility);
            try { return StepAs(ref s, c, terrain, rules, def, faction, around); }
            finally { terrain.EndMove(walk); }
        }

        static MotorResult StepAs(ref MotorState s, InputCmd c, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction, MotorField around)
        {
            // 横版的内部关卡（ARC-R60）：人完全锁在一个竖直的平面上——纵深方向的输入不算数，位置与速度的纵深分量每步清掉
            // 关卡里的东西（方块体、会动的方块体、机关、箱子）都写在关卡坐标里：人在球面的房间里时一样都不碰（ARC-R155 第 2 步）
            bool level = terrain.LevelSpace(s.Room);
            var course = terrain.Course;
            bool side = course != null && course.Side;
            float upDown = side ? c.MoveZ / 127f : 0f;   // 横版里“上、下”键不走路：留给贴着磁性表面爬（ARC-R94）、离开载具（ARC-R95）用
            if (side) { c.MoveZ = 0; s.Pos = new Vec2(s.Pos.X, course.PlaneZ); s.Vel = new Vec2(s.Vel.X, 0f); }
            Vec2 startPos = s.Pos;
            var res = new MotorResult();
            int hz = rules.TickHz;
            float dt = 1f / hz;
            if (s.DodgeCd > 0) s.DodgeCd--;
            if (s.InvulnLeft > 0) s.InvulnLeft--;
            if (s.DashLeft > 0) s.DashLeft--;
            if (s.AttackCd > 0) s.AttackCd--;
            if (s.SafeLeft > 0) s.SafeLeft--;
            if (s.StallLeft > 0) s.StallLeft--;
            if (s.LungeCd > 0) s.LungeCd--;
            if (s.HangLeft > 0) s.HangLeft--;
            // 站在会动的方块体上：先被它带着走（位置、高度、起落点一起动，不算坠落也不算起跳）
            if (terrain.Movers.Length > 0) s.PeakY += terrain.Carry(s.Room, ref s.Pos, ref s.Y, def.Radius);   // 球面上的会动的方块体也是这一条（ARC-R166）
            bool onCover = around != null && around.Count > 0 && s.Y <= around.TopUnder(s.Room, s.Pos, s.Y) + GroundEps; // 站在物理掩体的顶面上
            bool grounded = onCover || s.Y <= terrain.Ground(s.Room, s.Pos.X, s.Pos.Z, def.Radius, s.Y) + GroundEps;
            bool onField = grounded && s.Y <= terrain.FieldHeight(s.Pos.X, s.Pos.Z) + GroundEps; // 站在地面（高度场）上，而不是掩体或顶棚上
            bool staggered = s.StaggerLeft > 0;
            if (staggered) { s.StaggerLeft--; s.ChargeTicks = 0; }
            if (s.SpinLeft == 0 && s.ChainLeft > 0 && --s.ChainLeft == 0) { s.Momentum = 0; s.LastAct = 0; } // 大风车转着的时候连招不计时：转完才接得上下一下
            bool combo = rules.Weapons[def.Weapon].Momentum;

            // 血瓶（EQP-33）：没有冷却，按下就喝；喝的全程不能出手、闪避、起跳、用副武器，只能慢慢走；前摇走完的那一刻回血，再过后摇才能做别的。
            // 挨打不打断这个动作，照常扣血（用户 2026-12-10：“和魂系游戏一样”）；硬直期间动作照样走完。
            if (rules.Growth.Enabled)
            {
                var fl = rules.Growth.Flask;
                int heal = Math.Max(1, (int)Math.Round(fl.RecoverSec * hz)), whole = Math.Max(1, (int)Math.Round(fl.WindupSec * hz)) + heal;
                if (s.FlaskLeft > 0) { s.FlaskLeft--; if (s.FlaskLeft == heal) res.FlaskHeal = true; }
                else if (!staggered && (c.Buttons & InputCmd.Flask) != 0 && s.FlaskCharges > 0 && s.DashLeft == 0 && s.WindLeft == 0 && s.StallLeft == 0 && s.ChargeTicks == 0)
                { s.FlaskCharges--; s.FlaskLeft = (byte)Math.Min(255, whole); }
                if (s.FlaskLeft > 0) c.Buttons &= unchecked((byte)~(InputCmd.Light | InputCmd.Heavy | InputCmd.Dodge | InputCmd.Jump | InputCmd.Secondary));
            }

            Vec2 mv = staggered ? new Vec2(0f, 0f) : c.Move;
            if (s.FlaskLeft > 0) mv = mv * rules.Growth.Flask.MoveMul;
            if (s.Slow > 0) mv = mv * (1f - s.Slow / 100f);
            float aim = c.AimRad;
            s.Facing = aim;

            // 闪避：冷却 6 秒，无敌 0.3 秒（GDD-01-R005.1、R005.2）
            // 空中：没有飞行等级不能闪避；有则可以，并且闪避期间不受重力，横移一段（ARN-14）
            // 连段里的闪避：剑与锤在重击之后接闪避（正向衔接）不用等冷却（CMB-21）
            bool chainDodge = rules.ChainDodgeIgnoresCooldown && rules.Weapons[def.Weapon].Momentum && s.LastAct == ActHeavy && s.ChainLeft > 0 && s.WindLeft == 0;
            // 蓝图搭的载具：跳跃、闪避都靠火箭（ARC-R266、R281 至 R283）。火箭能转向，不看装在哪、朝哪（R282）；支数决定多快多远多高，三支到顶（R281）。
            // 地面载具没变形（形态 0）：跳跃键是火箭跳；变形以后（形态 1）：闪避键是火箭冲刺，朝推的方向。浮空载具（这一种形态浮空）：闪避键是空中冲刺（ARC-R284）。
            // 两样共用火箭的冷却。没有火箭的车不跳也不闪避
            bool rocket = def.Vehicle != null;
            int rockets = rocket ? Math.Min(def.RocketCount, rules.Vehicles.RocketDashSpeed.Length) : 0;
            if (rocket)
            {
                chainDodge = false;
                bool wantJump = (c.Buttons & InputCmd.Jump) != 0;
                c.Buttons = (byte)(c.Buttons & ~InputCmd.Jump);
                bool hoverForm = def.OwnMobility && def.Mobility.Hover;
                if (rockets == 0 || (def.Form == 0 && !hoverForm)) c.Buttons = (byte)(c.Buttons & ~InputCmd.Dodge);
                bool onFloor = grounded || (def.OwnMobility && def.Mobility.Hover && s.Y <= Math.Max(terrain.Ground(s.Room, s.Pos.X, s.Pos.Z, def.Radius, s.Y), terrain.WaterLevel) + def.HoverHeight + GroundEps);
                if (wantJump && rockets > 0 && def.Form == 0 && !hoverForm && s.DodgeCd == 0 && onFloor && !staggered && !s.NoPower)
                {
                    s.VelY = rules.Vehicles.RocketJumpSpeed[rockets - 1]; s.RocketJump = true; s.PeakY = s.Y;
                    s.DodgeCd = Ticks(rules.Vehicles.RocketCooldownSec, hz);
                    res.Jumped = true;
                }
            }
            if ((c.Buttons & InputCmd.Dodge) != 0 && (s.DodgeCd == 0 || chainDodge) && (grounded || s.Flight > 0 || (rocket && def.OwnMobility && def.Mobility.Hover && !s.NoPower)) && !staggered)   // 浮空的载具浮着也算站稳（火箭冲刺） // 硬直期间不能主动闪避（GDD-01-R005.3）
            {
                s.DashFloat = s.Flight > 0; s.DashVelY = 0f;
                int inv = Ticks(rules.DodgeInvulnSec, hz);
                s.DodgeCd = Ticks(rocket ? rules.Vehicles.RocketCooldownSec : rules.DodgeCooldownSec, hz);
                s.InvulnLeft = inv;
                s.DashLeft = rocket ? Ticks(rules.Vehicles.RocketDashSec[rockets - 1], hz) : inv;
                s.DashSpeed = rocket ? rules.Vehicles.RocketDashSpeed[rockets - 1] : rules.DodgeSpeed * rules.Weapons[def.Weapon].DodgeDistanceMul;
                s.StallLeft = 0;
                s.DashDir = mv.LenSq > 0.01f ? mv.Normalized : new Vec2((float)Math.Cos(aim), (float)Math.Sin(aim));   // 火箭冲刺同样朝推的方向（R282）
                res.Dodged = true;
                s.WindLeft = 0; s.ChargeTicks = 0; s.SpinLeft = 0; // 闪避取消前摇、蓄力与大风车
                // 主动闪避收尾不骤停：速度平滑降回走路速度；连段闪避（重击后接的那一下）保留原来的收招停顿（CMB-28）
                s.GlideLeft = chainDodge ? 0 : inv + Ticks(rules.DodgeGlideSec, hz);
                if (combo) Chain(ref s, ActDodge, rules, hz);
            }

            // 出手。安全区无敌期间不能攻击（ARE-25）。出手放在移动之前：突进与减速从这一 tick 就生效
            var w = rules.Weapons[def.Weapon];
            // 大风车（EQP-46）：转的时候可以走、可以跳、可以闪避（闪避就停）；不能另外出手、用副武器。硬直打断
            if (s.SpinLeft > 0)
            {
                if (staggered) s.SpinLeft = 0;
                else
                {
                    s.SpinLeft--;
                    if (s.SpinLeft % Math.Max(1, Ticks(w.SpinHitEverySec, hz)) == 0) res.SpinHit = true;
                    c.Buttons &= unchecked((byte)~(InputCmd.Light | InputCmd.Heavy | InputCmd.Secondary));
                }
            }
            bool charging = false;
            bool heavy = false, light = false;
            int lungeRaw = c.Lunge; float lungePitch = c.LungePitchRad; bool lungeTarget = (c.Buttons & InputCmd.LungeTarget) != 0;
            if (s.BurstLeft > 0 && --s.BurstLeft == 0) s.Bursting = false;
            if (staggered || s.SafeLeft > 0) s.WindLeft = 0; // 硬直打断前摇
            if (s.WindLeft > 0)
            {
                // 前摇结束：出手。突进用按下时请求的距离，方向用此刻的瞄准
                if (--s.WindLeft == 0)
                {
                    heavy = s.WindHeavy; light = !heavy;
                    lungeRaw = s.WindLunge; lungePitch = s.WindLungePitch; lungeTarget = s.WindLungeTarget;
                }
            }
            else if (s.AttackCd == 0 && s.SafeLeft == 0 && !staggered)
            {
                bool heavyHeld = (c.Buttons & InputCmd.Heavy) != 0 && w.HeavyDamage > 0f;
                heavy = heavyHeld;
                bool released = false;
                if (w.ChargeMaxSec > 0f)
                {
                    // 长按蓄力，松开出手（GDD-02-R004.2）
                    int maxT = Ticks(w.ChargeMaxSec, hz);
                    heavy = false;
                    if (heavyHeld) { if (s.ChargeTicks < maxT) s.ChargeTicks++; charging = true; }
                    else if (s.ChargeTicks > 0)
                    {
                        heavy = true; released = true; res.Charge01 = s.ChargeTicks / (float)maxT;
                        int from = Ticks(w.SpinFromSec, hz);
                        if (w.SpinFromSec > 0f && s.ChargeTicks >= from)
                        {
                            float k = maxT > from ? (s.ChargeTicks - from) / (float)(maxT - from) : 1f;
                            s.SpinLeft = (byte)Math.Min(255, Ticks(w.SpinMinSec + (w.SpinMaxSec - w.SpinMinSec) * k, hz));
                            res.Spin = true;
                        }
                        s.ChargeTicks = 0;
                    }
                }
                light = !heavy && !charging && (c.Buttons & InputCmd.Light) != 0;
                // 前摇（CMB-21）：按下后过一小段时间才出手。蓄力松手不再另加；远程按住连发时第二发起没有前摇
                if (heavy || light)
                {
                    bool burst = light && w.BurstSkipsWindup && s.BurstLeft > 0;
                    int wind = released || burst ? 0 : Ticks(heavy ? w.HeavyWindupSec : w.WindupSec, hz);
                    if (wind > 0)
                    {
                        s.WindLeft = wind; s.WindHeavy = heavy;
                        s.WindLunge = (byte)lungeRaw; s.WindLungePitch = lungePitch; s.WindLungeTarget = lungeTarget;
                        res.WindStarted = true;
                        heavy = false; light = false;
                    }
                }
            }
            {
                if (heavy)
                {
                    s.AttackCd = Ticks(rules.Growth.Cooldown(w.HeavyCooldownSec, s.RogSpeed), hz) + s.SpinLeft; // 大风车转完之后才开始算重击的间隔
                    res.FiredHeavy = true;
                    // 电磁步枪 5 次轻击积热后，过热重击伤害 2 倍（GDD-02-R005.1）
                    if (w.HeatMax > 0 && s.Heat >= w.HeatMax) res.Overheated = true;
                    s.Heat = 0;
                }
                else if (light)
                {
                    s.AttackCd = Ticks(rules.Growth.Cooldown(w.CooldownSec, s.RogSpeed), hz);
                    res.FiredLight = true;
                    if (w.HeatMax > 0 && s.Heat < w.HeatMax) s.Heat++;
                }
                if ((heavy || light) && combo)
                {
                    res.Finisher = Chain(ref s, heavy ? ActHeavy : ActLight, rules, hz);
                    // 单手剑终结技使闪避快速冷却（GDD-02-R003）
                    if (res.Finisher > 0 && w.FinisherDodgeCdSec >= 0f) s.DodgeCd = Math.Min(s.DodgeCd, Ticks(w.FinisherDodgeCdSec, hz));
                }
                if (heavy || light)
                {
                    // 弹匣：轻击耗一发，重击打空；打空后换弹，期间不能出手
                    if (w.MagSize > 0)
                    {
                        if (s.Ammo == 0) s.Ammo = (byte)w.MagSize;
                        if (heavy) s.Ammo = 0; else s.Ammo--;
                        if (s.Ammo == 0) { s.Ammo = (byte)w.MagSize; s.AttackCd = Ticks(rules.Growth.Cooldown((heavy ? w.HeavyCooldownSec : 0f) + w.ReloadSec, s.RogSpeed), hz); res.Reloading = true; }
                    }
                    // 出手后移动受限：远程是减速，近战挥砍期间不能另外走动
                    s.StallLeft = res.Spin ? 0 : Ticks(rules.Growth.Cooldown(heavy ? w.HeavyStallSec : w.FireStallSec, s.RogSpeed), hz); // 速度维度同样缩短出手后的停顿与换弹，否则出手间隔缩短了也被它们卡住（PVE-81）
                    // 连发（CMB-22）：上一发之后不久又出手，算连发，移速更慢
                    if (light && w.BurstMoveFactor >= 0f) { if (s.BurstLeft > 0) s.Bursting = true; s.BurstLeft = Ticks(rules.Growth.Cooldown(w.CooldownSec, s.RogSpeed), hz) + Ticks(w.BurstGraceSec, hz); }
                    // 近战轻击带突进：朝瞄准方向冲出客户端请求的距离，不超过武器上限
                    if (light && w.LungeMax > 0f && lungeRaw > 0 && s.LungeCd == 0 && s.DashLeft == 0)
                    {
                        float dist = Math.Min(lungeRaw * InputCmd.LungeUnit, w.LungeMax);
                        int lt = Math.Max(1, Ticks(w.LungeSec, hz));
                        // 空中突进直接允许纵向移动（ARN-28）；在地面上只做横向
                        float lp = grounded ? 0f : lungePitch;
                        float lh = dist * (float)Math.Cos(lp), lv = dist * (float)Math.Sin(lp);
                        s.DashLeft = lt; s.GlideLeft = 0;
                        s.DashDir = new Vec2((float)Math.Cos(aim), (float)Math.Sin(aim));
                        s.DashSpeed = lh / (lt * dt);
                        s.DashVelY = lv / (lt * dt);
                        s.LungeCd = Ticks(w.LungeCooldownSec, hz);
                        s.StallLeft += lt;
                        res.Lunged = lh; res.LungedY = lv;
                        // 突进期间不受重力；空中突进且画面上有目标时进入滞留（ARN-19），没打中由服务器取消
                        s.DashFloat = true;
                        if (!grounded && lungeTarget) s.HangLeft = lt + Ticks(rules.LungeHangSec, hz);
                    }
                }
            }

            s.Vel = s.DashLeft > 0 ? s.DashDir * s.DashSpeed : mv * (def.Speed * rules.Equip.SpeedMul(s.AttrSpeed) * (s.SpinLeft > 0 ? w.ChargeMoveFactor : s.StallLeft > 0 ? (s.Bursting && w.BurstMoveFactor >= 0f ? w.BurstMoveFactor : w.FireMoveFactor) : s.WindLeft > 0 ? w.WindupMoveFactor : charging ? w.ChargeMoveFactor : 1f));
            if (s.GlideLeft > 0)
            {
                s.GlideLeft--;
                if (staggered) s.GlideLeft = 0;
                int gt = Ticks(rules.DodgeGlideSec, hz);
                if (s.DashLeft == 0 && s.GlideLeft > 0 && s.GlideLeft <= gt)
                    s.Vel = s.Vel + s.DashDir * (Math.Max(0f, s.DashSpeed - def.Speed) * (s.GlideLeft / (float)gt));
            }
            // 涉水（WLD-87）：脚底在水面以下超过浅水深度就减速。飞在水面上不受影响
            if (terrain.WaterLevel - s.Y > rules.ShallowWaterDepth) s.Vel = s.Vel * rules.ShallowWaterSpeedFactor;
            float r = def.Radius;
            var shape = terrain.ShapeOf(s.Room);
            // 沿地面走：高度不变，平行于内壁；壳体里离内壁越高，同样的速度扫过的内壁越长（ARN-10）。两个方向分开试，贴着障碍物可以滑过去。
            // 上坡时每走成一步，脚底就按新位置的地面抬高，第二个方向的坡度从那里量起
            Vec2 prePos = s.Pos; float walkY = s.Y;
            // 推箱子（ARC-R73）：这一步会顶上的箱子先被推着走一点，然后人照常移动（服务器与客户端预测是这同一段）
            if (terrain.FreeCount > 0 && s.Vel.LenSq > 0f) terrain.PushFree(s.Room, s.Pos, r, s.Y, rules.BodyHeight, s.Vel * dt, rules.Inner.CratePushSpeed * dt);   // 球面房间里的箱子也推得动（ARC-R169）
            // 顶着墙走（方块体，或球面房间里的弯方块，ARC-R164；墙可以是任意朝向的，两个方向分开试会在斜墙上卡死）：去掉朝墙里的那一部分速度，沿着墙面走。
            // 没有这种墙的场地不走这一段；这一步走不成（墙角、别的东西挡着）就退回下面两个方向分开试
            bool alongWall = false;
            Vec2 slid;
            if (terrain.HasWalls(s.Room) && s.Vel.LenSq > 0f && terrain.SlideAlongWall(s.Room, s.Pos, s.Y, walkY, s.Vel, dt, r, out slid)
                && !Blocked(s.Room, s.Pos, slid.X, slid.Z, r, terrain, rules.Zones, faction, walkY)) { s.Pos = slid; alongWall = true; }
            if (!alongWall)
            {
                Vec2 n1 = shape.Step(s.Pos, s.Y, new Vec2(s.Vel.X * dt, 0f));
                if (!Blocked(s.Room, s.Pos, n1.X, n1.Z, r, terrain, rules.Zones, faction, walkY))
                {
                    s.Pos = n1;
                    float f1 = terrain.FieldHeight(n1.X, n1.Z);
                    if (f1 > walkY) walkY = f1;
                }
                Vec2 n2 = shape.Step(s.Pos, s.Y, new Vec2(0f, s.Vel.Z * dt));
                if (!Blocked(s.Room, s.Pos, n2.X, n2.Z, r, terrain, rules.Zones, faction, walkY)) s.Pos = n2;
            }

            // 火箭跳在空中被挡了一下（撞到外墙之类，这一步横着走成的不到想走的六成）：火箭跳自己的“落地不摔”到此为止，落地照常按最高点算摔落（ARC-R294，
            // 用户 2026-12-13 23:41：“火箭跳本身没伤害，如果被外墙挡了一下就应该解除火箭跳本身的无摔落伤害”）。也就不再算火箭跳落地砸人
            if (s.RocketJump && s.Vel.LenSq * dt * dt > 1e-4f && (s.Pos - prePos).LenSq < s.Vel.LenSq * dt * dt * 0.36f) s.RocketJump = false;

            // ---- 纵向 ----
            float vert = c.Vert;
            if (staggered) vert = 0f;
            if (vert == 0f) s.FlipInvert = false; else if (s.FlipInvert) vert = -vert;
            float gscale = shape.GravityScale(s.Y); // 壳体里越靠近轴心重力越弱（ARN-12）
            bool jump = (c.Buttons & InputCmd.Jump) != 0;
            // 满级飞行：按住跳跃键就是升空。俯冲不是一路落到地面为止，途中按跳跃键可以重新飞起来（ARN-40）
            if (staggered) jump = false;
            if (jump && rules.CanFly(s.Flight)) vert = 1f;
            // 颠倒重力的范围（ARC-R90）：头顶到板底就算站着
            bool onCeiling = terrain.HasZones && terrain.ZonesOn != 0 && terrain.InvertedAt(s.Room, s.Pos, s.Y, rules.BodyHeight) && s.Y >= terrain.Headroom(s.Room, s.Pos.X, s.Pos.Z, r, s.Y) - GroundEps;
            if (s.DashLeft > 0 && s.DashFloat) s.VelY = s.DashVelY; // 闪避：横移，不升不降（ARN-14）；空中突进：按突进方向升降（ARN-28）
            else if (s.HangLeft > 0) s.VelY = 0f;
            else if (rules.CanFly(s.Flight) && (vert > 0f || (s.Hover && !grounded)))
            {
                // 飞行（满级才有，ARN-25）：升空后停在空中，最高到天花板；下降比上升快，就是俯冲（ARN-12、ARN-20）
                s.Hover = true;
                s.VelY = vert > 0f ? rules.FlySpeed * vert : vert * rules.DiveSpeed;
            }
            else if (onCeiling)
            {
                // 颠倒重力里顶着天花板：这就是“站着”。起跳是朝下蹬（下面范围的那一步会把朝上的重力加回来，所以这里多减一份半）
                if (jump && s.DashLeft == 0) { s.VelY = -rules.JumpSpeed - 1.5f * rules.Gravity * rules.GravityScale(s.Flight) * gscale * dt; res.Jumped = true; }
                else if (s.VelY > 0f) s.VelY = 0f;
            }
            else if (grounded)
            {
                if (jump && s.DashLeft == 0) { s.VelY = rules.JumpSpeed - 0.5f * rules.Gravity * rules.GravityScale(s.Flight) * gscale * dt; res.Jumped = true; }
                else if (s.VelY < 0f) s.VelY = 0f;
            }
            else
            {
                s.VelY -= rules.Gravity * rules.GravityScale(s.Flight) * gscale * dt;
                if (s.Flight > 0 && vert < 0f) s.VelY += vert * rules.DiveAccel * dt;
            }
            // 弹跳垫、气流（ARC-R86）：改纵向速度；横着的气流把人推着走（前面有东西挡着就推不动）
            if (terrain.HasZones && terrain.ZonesOn != 0)
            {
                Vec2 blown = terrain.ApplyZones(s.Room, s.Pos, s.Y, rules.BodyHeight, grounded, dt, rules.Inner, ref s.VelY, rules.Gravity * rules.GravityScale(s.Flight) * gscale);
                if (blown.LenSq > 0f)
                {
                    Vec2 to = shape.Step(s.Pos, s.Y, blown);   // 平地上就是加上位移；球面上按房间的形状走（ARC-R167 之后）
                    if (!terrain.BlocksBodyAt(s.Room, to.X, to.Z, r, s.Y, rules.BodyHeight)) s.Pos = to;
                }
            }
            // 滑轨（ARC-R93）：踩上去就被带着滑到头
            if (terrain.HasRails && terrain.ZonesOn != 0 && terrain.RideRail(s.Room, prePos, ref s.Pos, ref s.Y, ref s.VelY, jump, rules.JumpSpeed, dt, rules.Inner)) s.PeakY = s.Y;
            // 磁性表面（ARC-R94、R98）：带近战武器的人被吸住
            if (terrain.HasMagnets && terrain.ZonesOn != 0 && rules.Weapons[def.Weapon].Class == DamageClass.Melee
                && terrain.StickToMagnet(s.Room, ref s.Pos, ref s.Y, ref s.VelY, rules.BodyHeight, r, upDown, jump, def.Speed, rules.JumpSpeed, dt, rules.Inner)) s.PeakY = s.Y;
            // 降落伞（ARC-R245）：往下最快这么快；一路把起落点跟着往下挪，落地不算坠落
            bool landing = s.NoPower && def.OwnMobility && def.Mobility.Hover;   // 断了电的浮空载具：像打着降落伞一样慢慢落地（ARC-R278）
            if ((s.Chute || landing) && s.VelY < -rules.ChuteFallSpeed) s.VelY = -rules.ChuteFallSpeed;
            float ny = s.Y + s.VelY * dt;
            if (s.Chute || landing) s.PeakY = Math.Min(s.PeakY, ny);
            // 抓钩摆荡点（ARC-R92）：按住跳跃键、够得着就被绳子拴住，离点不超过绳长
            if (terrain.HasSwings && jump && !grounded && terrain.ZonesOn != 0 && terrain.HangOnSwing(s.Room, ref s.Pos, ref ny, ref s.VelY, rules.Inner)) s.PeakY = ny;
            if (shape.Inner && ny > shape.Radius)
            {
                // 越过中心：到了对面的内壁上方，原来的“上”变成“下”（ARN-02）。速度方向在真实空间里不变，换到对面的坐标系里
                Vec2 np; float nyy;
                shape.Through(s.Pos, ny, out np, out nyy);
                shape.Carry(s.Pos, np, ref s.Vel, ref s.VelY);
                shape.Carry(s.Pos, np, ref s.DashDir, ref s.DashVelY);
                s.Pos = np; ny = nyy;
                s.PeakY = ny; s.FlipInvert = c.MoveY != 0;
                res.Flipped = true;
            }
            else if (ny > Math.Min(rules.Ceiling, shape.Top)) { ny = Math.Min(rules.Ceiling, shape.Top); if (s.VelY > 0f) s.VelY = 0f; }   // 星球房间有自己的天花板（ARC-R168）
            // 头顶有顶棚：顶到板底为止
            float head = terrain.Headroom(s.Room, s.Pos.X, s.Pos.Z, r, s.Y);
            if (ny > head) { ny = head; if (s.VelY > 0f) s.VelY = 0f; }
            float ground = terrain.Ground(s.Room, s.Pos.X, s.Pos.Z, r, s.Y);
            if (around != null && around.Count > 0) { float coverTop = around.TopUnder(s.Room, s.Pos, s.Y); if (coverTop > ground) ground = coverTop; }
            float field = terrain.FieldHeight(s.Pos.X, s.Pos.Z);
            if (ny < field && s.VelY > 0f) ny = field; // 起跳时迎着上坡走：不钻进地面
            // 陡坡（崖壁）不是能站稳的地面：落在上面不结算坠落，也不重置起落点，落差一直累计到踩上可行走的地面为止（顺着崖壁蹭下去一样会摔伤）
            bool steep = ground == field && terrain.Steep(s.Pos.X, s.Pos.Z);
            // 下坡：原来站在地面上，新位置的地面低了，但坡度可行走、落差也在这一步之内，就贴着地面走下去，不算离地。走出崖边则照常坠落
            if (onField && s.VelY <= 0f && ny > ground + GroundEps && ground == field && !steep
                && ny - ground <= terrain.MaxWalkSlope * (s.Pos - prePos).Len + Terrain.StepEps) { ny = ground; s.PeakY = ground; }   // 地形的坡度上限就是规则集的（Terrain.ApplyRules），载具这一步换成它自己的
            if (def.OwnMobility && def.Mobility.Hover && !s.NoPower)
            {
                // 浮空的载具（ARC-R232 浮空优先）：托在地面或水面以上 HoverHeight，坡度、水都不管；不会掉下去，也不结算坠落
                // 升到浮空高度不是一下子跳上去：最快按飞行的上升速度升（大的离地十几米，ARC-R244）；但不会低于脚下的地面
                float floor = Math.Max(ground, terrain.WaterLevel) + def.HoverHeight;
                if (ny <= floor) { ny = Math.Max(ground, Math.Min(floor, Math.Max(ny, s.Y + rules.FlySpeed * dt))); s.PeakY = ny; s.Hover = false; if (s.VelY < 0f) s.VelY = 0f; if (s.RocketJump) { s.RocketJump = false; res.RocketLanded = true; } }
                else if (ny > s.PeakY) s.PeakY = ny;
                s.Y = ny;
            }
            else
            {
                if (ny <= ground + GroundEps && s.VelY <= 0f)
                {
                    if (!steep)
                    {
                        if (s.PeakY > ground && !s.RocketJump) res.Fell = s.PeakY - ground;   // 火箭跳落地不摔伤（ARC-R283）；半空中被挡过的照常摔（ARC-R294）
                        s.PeakY = ground;
                    }
                    ny = ground; s.Hover = false; s.Chute = false;
                    if (s.RocketJump) { s.RocketJump = false; res.RocketLanded = true; }
                    if (s.VelY < 0f) s.VelY = 0f;
                }
                else if (ny > s.PeakY) s.PeakY = ny;
                s.Y = ny;

                // 踩在站不住的方块体表面上（太陡，或者容不下身体）：从一边滑下去（ARC-R17、R22）。滑出去之后脚下空了，下一个 tick 起照常下落
                Vec2 slide;
                if (terrain.SlidesOffSolid(s.Room, s.Pos.X, s.Pos.Z, r, s.Y, out slide))
                {
                    Vec2 to = s.Pos + slide * (rules.SolidSlideSpeed / rules.TickHz);
                    if (!Blocked(s.Room, s.Pos, to.X, to.Z, r, terrain, rules.Zones, faction, s.Y)) s.Pos = to;
                }
            }

            if (around != null && around.Count > 0) around.Apply(ref s, startPos, terrain, rules, def, faction);

            // 离开安全区即失去无敌，回来也不再获得（ARE-19）
            if (s.SafeLeft > 0 && !InsideOwnSafeZone(s.Room, s.Pos, rules.Zones, faction, terrain)) s.SafeLeft = 0;

            if (side) { s.Pos = new Vec2(s.Pos.X, course.PlaneZ); s.Vel = new Vec2(s.Vel.X, 0f); }
            return res;
        }
    }

    /// <summary>一个会影响玩家移动的副武器实体，只带移动要用到的那几项（服务器取自 FieldObject，客户端取自快照里的 ObjectView）。</summary>
    public struct Obstacle
    {
        public SecondaryKind Kind; public ObjFlags Flags; public int Faction;
        public int Room;        // 在哪个房间：只挡同一个房间里的人
        public Vec2 Pos; public float Facing, Width, Arc;
        public float Body;      // 实体半径（巨大化的三角雷）；0 为没有
        public float Gravity;   // 引力范围（三角雷 B2）；0 为没有
        public float Y;         // 它立在多高的地面上
        public float Lift;      // 打得中的实体（能量站、真眼）：身体中心离它立的地面多高
        public float Top;       // 顶面的高度；0 为没有顶面（无限高，外面的对战场地一直是这样）。有顶面的：脚底高过它就不挡，还能站在上面（ARC-R104）
    }

    /// <summary>
    /// 挡不挡、穿没穿过：模拟里对机器人与怪物（Simulation.SolidBlocksMove）、对攻击（ObjectStops），和这里对玩家，用的是同一组判断。
    /// </summary>
    public static class ObjectShape
    {
        /// <summary>flags、objFaction 的实体挡不挡 faction 一方：敌方一律挡；物理掩体连友方也挡，除非它对友方放行（GDD-03-R018.1、R018.2）。</summary>
        /// <summary>立在 y 高度、实体半径为 body 的物理掩体的顶面在多高；没有顶面返回 0。服务器与客户端预测用同一条。</summary>
        public static float TopOf(MatchRuleSet rules, float y, float body)
        {
            float h = rules.Growth.SetNumbers.CoverTopHeight;
            return h > 0f && body > 0f ? y + h : 0f;
        }

        /// <summary>同上，按实体的种类：屏障的顶面是它立的地面加上屏障的高度（Barrier.Height；0 为没有顶面）；别的按实体半径（物理掩体）。</summary>
        public static float TopOf(MatchRuleSet rules, SecondaryKind kind, float y, float body)
        {
            if (kind == SecondaryKind.Barrier) { float h = rules.Growth.Barrier.Height; return h > 0f ? y + h : 0f; }
            return TopOf(rules, y, body);
        }

        /// <summary>
        /// 从高度 ya 到 yb 的一击，在高度上碰不碰得到立在 y、顶面在 top 的实体（ARC-R116，用户 2026-12-12 15:43：屏障和掩体不该是无限高）：
        /// 整段都在顶面之上、或者整段都在它脚下，就碰不到。top 为 0（没有顶面）或者不知道高度（NaN）时一律算碰得到。
        /// </summary>
        public static bool HeightReaches(float y, float top, float ya, float yb)
        {
            if (top <= 0f || float.IsNaN(ya) || float.IsNaN(yb)) return true;
            return Math.Max(ya, yb) >= y && Math.Min(ya, yb) <= top;
        }

        /// <summary>线段 a→b（带两端的高度）到球心 c、高度 yc 的最近距离在不在半径 r 之内。</summary>
        public static bool SegSphere(Vec2 a, float ya, Vec2 b, float yb, Vec2 c, float yc, float r)
        {
            float dx = b.X - a.X, dy = yb - ya, dz = b.Z - a.Z;
            float len2 = dx * dx + dy * dy + dz * dz;
            float t = len2 > 1e-9f ? ((c.X - a.X) * dx + (yc - ya) * dy + (c.Z - a.Z) * dz) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float px = a.X + dx * t - c.X, py = ya + dy * t - yc, pz = a.Z + dz * t - c.Z;
            return px * px + py * py + pz * pz <= r * r;
        }

        public static bool Stops(MatchRuleSet rules, int faction, int objFaction, ObjFlags flags)
        {
            if (rules.IsHostile(faction, objFaction)) return true;
            return (flags & ObjFlags.Solid) != 0 && (flags & ObjFlags.FriendPass) == 0;
        }

        /// <summary>线段 a→b 有没有穿过实体的形状：屏障是它的折线；有实体半径的是一个圆；别的没有形状。</summary>
        public static bool Crosses(MatchRuleSet rules, SecondaryKind kind, Vec2 pos, float facing, float width, float arc, float body, Vec2 a, Vec2 b)
        {
            if (kind == SecondaryKind.Barrier) return BarrierShape.Crossed(pos, facing, width, arc, rules.Growth.Barrier, a, b);
            return body > 0f && SegCircle(a, b, pos, body);
        }

        public static bool SegCircle(Vec2 a, Vec2 b, Vec2 c, float r)
        {
            Vec2 d = b - a;
            float len2 = d.LenSq, t = len2 > 1e-9f ? ((c.X - a.X) * d.X + (c.Z - a.Z) * d.Z) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Vec2.DistSq(a + d * t, c) <= r * r;
        }
    }

    /// <summary>这一刻场上会影响玩家移动的实体。</summary>
    /// <remarks>一局里所有房间的实体放在同一张表里，每一项记着自己的房间；每个查询都带着“在哪个房间问”，只看那个房间里的（ARC-R155：不同房间的东西互相不算）。</remarks>
    public sealed class MotorField
    {
        public Obstacle[] Items = new Obstacle[32];
        public int Count;

        public void Clear() { Count = 0; }

        /// <summary>
        /// faction 一方从 a 到 b 的一击会不会被场上的实体挡下（屏障的折线、物理掩体的圆）。只问不记：不扣实体的护盾。
        /// 服务器判定陷阱的伤害、客户端画射击装置的弹丸，用的是这同一条。
        /// </summary>
        public bool StopsAttack(MatchRuleSet rules, int room, int faction, Vec2 a, Vec2 b) { return StopsAttack(rules, room, faction, a, float.NaN, b, float.NaN); }

        /// <summary>
        /// 同上，带这一击两端的高度：打得中的敌方实体（能量站；真眼是隐形的，不算）是空间里的一个球，这一击穿过它也算被它挡下（打在它身上）。
        /// 高度是 NaN 时不看这一类。
        /// </summary>
        public bool StopsAttack(MatchRuleSet rules, int room, int faction, Vec2 a, float ya, Vec2 b, float yb)
        {
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != room) continue;
                if (!float.IsNaN(ya) && (Items[k].Flags & ObjFlags.Hittable) != 0 && (Items[k].Flags & ObjFlags.Hidden) == 0 && Items[k].Kind != SecondaryKind.Barrier
                    && rules.IsHostile(faction, Items[k].Faction) && ObjectShape.SegSphere(a, ya, b, yb, Items[k].Pos, Items[k].Y + Items[k].Lift, rules.Growth.ObjectBodyRadius)) return true;
                if (ObjectShape.Crosses(rules, Items[k].Kind, Items[k].Pos, Items[k].Facing, Items[k].Width, Items[k].Arc, Items[k].Body, a, b)
                    && ObjectShape.HeightReaches(Items[k].Y, Items[k].Top, ya, yb)
                    && ObjectShape.Stops(rules, faction, Items[k].Faction, Items[k].Flags)) return true;
            }
            return false;
        }

        /// <summary>
        /// 脚底在 y 高度、站在 pos 的人，脚下有没有物理掩体的顶面可以站（ARC-R104，用户 2026-12-12 13:01：“三角类掩体能够作为高台使用”）：
        /// 有就返回最高的那个顶面，没有返回负无穷。只有有顶面（Top 大于 0）、有实体半径的掩体算；谁放的都能站。
        /// </summary>
        public float TopUnder(int room, Vec2 pos, float y)
        {
            float best = float.NegativeInfinity;
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != room || Items[k].Top <= 0f || Items[k].Body <= 0f || (Items[k].Flags & ObjFlags.Solid) == 0) continue;
                if (y < Items[k].Top - Terrain.StepEps || Vec2.DistSq(pos, Items[k].Pos) >= Items[k].Body * Items[k].Body) continue;
                if (Items[k].Top > best) best = Items[k].Top;
            }
            return best;
        }
        public void Add(in Obstacle o)
        {
            if ((o.Flags & (ObjFlags.Solid | ObjFlags.Hittable)) == 0 && o.Gravity <= 0f && o.Kind != SecondaryKind.Barrier) return; // 既不挡路、不拉人，也不挡攻击（屏障）、打不中的不用记
            if (Count == Items.Length) Array.Resize(ref Items, Items.Length * 2);
            Items[Count++] = o;
        }

        /// <summary>
        /// 这一步走完之后：先受引力（敌方的引力雷把人往它那边拉一点，GDD-03-R006.2“包括玩家”），再看有没有撞上物理掩体——
        /// 穿过了它的形状或走进了它的身体，就退回这一步开始的位置（与机器人、怪物同一条规则；掩体不推人，GDD-03-R018.3）。
        /// </summary>
        public void Apply(ref MotorState s, Vec2 from, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction)
        {
            float dt = 1f / rules.TickHz;
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != s.Room || Items[k].Gravity <= 0f || !rules.IsHostile(faction, Items[k].Faction) || s.InvulnLeft > 0) continue;
                Vec2 d = Items[k].Pos - s.Pos;
                float d2 = d.LenSq;
                if (d2 > Items[k].Gravity * Items[k].Gravity || d2 < 0.25f) continue;
                Vec2 to = s.Pos + d * (rules.Growth.SetNumbers.GravityPull * dt / (float)Math.Sqrt(d2));
                if (!terrain.MoveBlocked(s.Room, s.Pos.X, s.Pos.Z, to.X, to.Z, def.Radius, s.Y)) s.Pos = to;
            }
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != s.Room || (Items[k].Flags & ObjFlags.Solid) == 0 || !ObjectShape.Stops(rules, faction, Items[k].Faction, Items[k].Flags)) continue;
                if (Items[k].Top > 0f && s.Y >= Items[k].Top - Terrain.StepEps) continue; // 有顶面的掩体：人在它上面，不挡
                bool inside = Items[k].Body > 0f && Vec2.DistSq(s.Pos, Items[k].Pos) < Items[k].Body * Items[k].Body;
                bool wasInside = Items[k].Body > 0f && Vec2.DistSq(from, Items[k].Pos) < Items[k].Body * Items[k].Body;
                if (wasInside) continue; // 掩体放出来的时候人已经在里面（或它跟着主人挪了过来）：让他走出去，不把他钉在原地
                if (inside || ObjectShape.Crosses(rules, Items[k].Kind, Items[k].Pos, Items[k].Facing, Items[k].Width, Items[k].Arc, Items[k].Body, from, s.Pos))
                {
                    s.Pos = from; s.Vel = new Vec2(0f, 0f);
                    return;
                }
            }
        }
    }
}
