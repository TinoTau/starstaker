// 玩家角色的移动与出手判定。客户端预测和服务器调用的是同一个函数，输入是量化后的 InputCmd，
// 所以在没有别的单位挤占时两边结果逐位相同。计时器按“已处理的输入数”递减，而不是按服务器时钟。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{

    public static partial class PlayerMotor
    {
        /// <summary>秒换算成 tick：唯一的换算处（Simulation.Ticks 也调它）。</summary>
        public static int Ticks(float seconds, int hz) { return (int)Math.Ceiling(seconds * hz - 1e-4f); }

        /// <summary>离地面这么近就算站在地面上（米）。数值容差，不是玩法数值；服务器、客户端预测、客户端的空中判断共用。</summary>
        public const float GroundEps = 0.01f;

        /// <summary>到了约定的输入序号，硬直开始。服务器与客户端在同一个序号上调用，所以两边一致。</summary>
        public static void ApplyPending(ref MotorState s, uint seq)
        {
            if (s.PendStagger > 0 && seq >= s.PendStaggerSeq) { s.StaggerLeft = s.PendStagger; s.PendStagger = 0; }
            if (s.PendStop > 0 && seq >= s.PendStopSeq) { s.StopLeft = s.PendStop; s.PendStop = 0; }   // 卡肉同理（ARC-R458）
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
        public static bool InsideOwnSafeZone(int room, Vec2 p, List<ZoneVolume> zones, int faction, Terrain t) { return InsideOwnSafeZone(room, p, t.FieldHeight(p.X, p.Z), zones, faction, t); }
        public static bool InsideOwnSafeZone(int room, Vec2 p, float y, List<ZoneVolume> zones, int faction, Terrain t)
        {
            // 场地自己带的那几圈：运输船周围（TPL-R23）、产区 PvP 守方的固定复活点（TPL-R80）
            if (room == Terrain.MainRoom)
                for (int k = 0; k < t.SafeRings.Length; k++)
                    if (t.SafeRings[k].Faction == faction && t.SafeRingOn(k) && t.SafeRings[k].Contains(p)) return true;
            for (int i = 0; i < zones.Count; i++)
                if ((zones[i].Flags & ZoneFlags.SafeZone) != 0 && zones[i].Owner == faction && zones[i].Contains(room, p, t)) return true;
            return t.NearCommandRoom(room, p, y);   // 指挥室里和它的门口附近：从里面出来得到的无敌离开这里就没了（ARC-R356）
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
            // 场地自己带的安全区（Terrain.SafeRings）同一条规矩：对方玩家走不进来。它出现时已经站在里面的（刚打毁指挥室的进攻方）只能往外走
            if (room == Terrain.MainRoom)
                for (int k = 0; k < t.SafeRings.Length; k++)
                {
                    var ring = t.SafeRings[k];
                    if (ring.Faction == faction || !t.SafeRingOn(k) || !ring.Overlaps(x, z, r)) continue;
                    if (!ring.Overlaps(from.X, from.Z, r) || Vec2.DistSq(new Vec2(x, z), ring.At) <= Vec2.DistSq(from, ring.At)) return true;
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
            // 在指挥室里（ARC-R370 至 R373）：人变小（半径、速度按 CommandScale），只能走路——不能攻击、闪避、跳、用副武器（屋里完全安全，也不能从屋里往外打）
            int indoors = terrain.FortRoomAt(s.Room, s.Pos, s.Y);   // 在哪一间设施的室内（ARC-R358：别的设施与指挥室一样进得去）
            bool sheltered = indoors >= 0;
            // 到了大门口就已经是小个子（整个门洞的宽度都走得进去）；出了屋要等原样大小的身体放得下才变回去（挨着墙、门边时放不下：碰撞只会挡住不会推开，在那里变大就卡死了。2026-12-14 用户在 Unity 里“门口容易卡住”）
            s.CommandSmall = sheltered || terrain.AtFortRoomDoor(s.Room, s.Pos, s.Y) || (s.CommandSmall && Blocked(s.Room, s.Pos, s.Pos.X, s.Pos.Z, def.Radius, terrain, rules.Zones, faction, s.Y));
            float scale = s.CommandSmall ? terrain.CommandScale : 1f;
            if (sheltered) { c.Buttons = (byte)(c.Buttons & ~(InputCmd.Light | InputCmd.Heavy | InputCmd.Secondary | InputCmd.Dodge | InputCmd.Jump | InputCmd.LungeTarget)); c.Lunge = 0; }
            var res = new MotorResult();
            int hz = rules.TickHz;
            float dt = 1f / hz;
            if (s.DodgeCd > 0) s.DodgeCd--;
            if (s.InvulnLeft > 0) s.InvulnLeft--;
            if (s.DashLeft > 0) s.DashLeft--;
            // 安全区里的无敌：按攻击（轻击、重击、副武器）就解除，这一下照常出手，不必先走出圈（TPL-R83）。所有用到安全区的地方（八角笼等、船边、指挥室门口、产区 PvP 的复活区）都是这一句
            if (s.SafeLeft > 0 && (c.Buttons & (InputCmd.Light | InputCmd.Heavy | InputCmd.Secondary)) != 0) s.SafeLeft = 0;
            // 卡肉（ARC-R458、R489）：打中首领以后的这几个 tick，攻击动作停在半路——出手间隔、出手后的停顿、连段与大风车的计时都不走；别的照常
            bool stop = s.StopLeft > 0; if (stop) s.StopLeft--;
            if (s.AttackCd > 0 && !stop) s.AttackCd--;
            if (s.SafeLeft > 0) s.SafeLeft--;
            if (s.StallLeft > 0 && !stop) s.StallLeft--;
            if (s.LungeCd > 0) s.LungeCd--;
            if (s.HangLeft > 0) s.HangLeft--;
            // 站在会动的方块体上：先被它带着走（位置、高度、起落点一起动，不算坠落也不算起跳）
            if (terrain.Movers.Length > 0) s.PeakY += terrain.Carry(s.Room, ref s.Pos, ref s.Y, def.Radius);   // 球面上的会动的方块体也是这一条（ARC-R166）
            if (around != null && around.Bodies > 0) s.PeakY += around.Carry(s.Room, ref s.Pos, ref s.Y, def.Radius, terrain, rules.Pve.Boss.GripSpeed / rules.TickHz);   // 站在首领的方块上也被带着走（ARC-R514）
            bool onCover = around != null && around.Count > 0 && s.Y <= around.TopUnder(s.Room, s.Pos, s.Y) + GroundEps; // 站在物理掩体的顶面上
            bool grounded = onCover || s.Y <= terrain.Ground(s.Room, s.Pos.X, s.Pos.Z, def.Radius, s.Y) + GroundEps;
            bool onField = grounded && s.Y <= terrain.FieldHeight(s.Pos.X, s.Pos.Z) + GroundEps; // 站在地面（高度场）上，而不是掩体或顶棚上
            bool onFort = grounded && OnOwnAirFort(terrain, rules, faction, s.Room, s.Pos, s.Y);   // 站在自己一方浮着的堡垒上：走到边上停住（ARC-R422，FortEdge.cs）
            bool staggered = s.StaggerLeft > 0;
            if (staggered) { s.StaggerLeft--; s.ChargeTicks = 0; }
            if (s.SpinLeft == 0 && s.ChainLeft > 0 && !stop && --s.ChainLeft == 0) { s.Momentum = 0; s.LastAct = 0; } // 大风车转着的时候连招不计时：转完才接得上下一下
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
            // 空中：人跳起来、掉下去的半路上也能闪避（STN-R46 改掉了 ARN-14 的“没有飞行等级空中不能闪避”）：没有飞行等级时照样受重力（边闪边落），
            // 有飞行等级时闪避期间不受重力，横移一段（ARN-14 的后半句没变）。载具的火箭冲刺照旧要站稳或浮着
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
            if ((c.Buttons & InputCmd.Dodge) != 0 && (s.DodgeCd == 0 || chainDodge) && (!rocket || grounded || s.Flight > 0 || (def.OwnMobility && def.Mobility.Hover && !s.NoPower)) && !staggered)   // 浮空的载具浮着也算站稳（火箭冲刺） // 硬直期间不能主动闪避（GDD-01-R005.3）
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
                    if (!stop) { s.SpinLeft--; if (s.SpinLeft % Math.Max(1, Ticks(w.SpinHitEverySec, hz)) == 0) res.SpinHit = true; }   // 卡肉时大风车停在半圈上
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

            s.Vel = s.DashLeft > 0 ? s.DashDir * s.DashSpeed : mv * (def.Speed * scale * rules.Equip.SpeedMul(s.AttrSpeed) * (s.SpinLeft > 0 ? w.ChargeMoveFactor : s.StallLeft > 0 ? (s.Bursting && w.BurstMoveFactor >= 0f ? w.BurstMoveFactor : w.FireMoveFactor) : s.WindLeft > 0 ? w.WindupMoveFactor : charging ? w.ChargeMoveFactor : 1f));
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
            float r = def.Radius * scale;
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
            if (onFort && s.VelY <= 0f) s.Pos = terrain.StopAtFortEdge(s.Room, prePos, s.Pos, r, s.Y, rules.Pve.Fort.EdgeStep);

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
            else if (ny > Math.Min(terrain.CeilingAt(s.Pos, rules.Ceiling), shape.Top)) { ny = Math.Min(terrain.CeilingAt(s.Pos, rules.Ceiling), shape.Top); if (s.VelY > 0f) s.VelY = 0f; }   // 星球房间有自己的天花板（ARC-R168）
            // 头顶有顶棚：顶到板底为止
            float head = terrain.Headroom(s.Room, s.Pos.X, s.Pos.Z, r, s.Y);
            if (around != null && around.Bodies > 0) head = Math.Min(head, around.Headroom(s.Room, s.Pos, s.Y, rules.HeightOf(def)));   // 首领的方块底下也撞头（ARC-R520）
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
                        if (s.PeakY > ground && !s.RocketJump && !s.FromFort) res.Fell = s.PeakY - ground;   // 火箭跳落地不摔伤（ARC-R283）；半空中被挡过的照常摔（ARC-R294）；从自己的空中堡垒上掉下来的不摔伤（ARC-R422）
                        s.PeakY = ground;
                    }
                    ny = ground; s.Hover = false; s.Chute = false;
                    s.FromFort = OnOwnAirFort(terrain, rules, faction, s.Room, s.Pos, ground);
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

            // 从指挥室的大门走出来（ARC-R356、R369、R373）：出生、复活后第一次出来得到 SafeSec 的无敌，之后再进再出不再给
            if (indoors >= 0 && indoors == terrain.CommandRoom && !s.CommandOut && !terrain.InCommandRoom(s.Room, s.Pos, s.Y)) { s.SafeLeft = Ticks(terrain.CommandSafeSec, hz); s.CommandOut = true; }
            // 离开安全区即失去无敌，回来也不再获得（ARE-19）
            if (s.SafeLeft > 0 && !InsideOwnSafeZone(s.Room, s.Pos, s.Y, rules.Zones, faction, terrain)) s.SafeLeft = 0;

            if (side) { s.Pos = new Vec2(s.Pos.X, course.PlaneZ); s.Vel = new Vec2(s.Vel.X, 0f); }
            return res;
        }
    }

}
