// 非玩家单位的行为（机器人、怪物）。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 单位行为（机器人、怪物的个体层）
        bool ValidTarget(int t) { return t >= 0 && t < Count && E[t].Alive && E[t].Deployed; }

        void UnitBrains()
        {
            if (carWant.Length != Count) carWant = new Vec2[Count];   // 自己开的车这一步想往哪去（CarBots.cs）
            for (int i = 0; i < Count; i++)
            {
                if (E[i].Kind == EntityKind.Player || E[i].Kind == EntityKind.Structure || !E[i].Alive || !E[i].Deployed) continue;
                // 硬直：与玩家同一份状态（MotorState）、同一个生效函数；期间不移动、不索敌、不出手（PVE-34）
                PlayerMotor.ApplyPending(ref E[i].M, ActionSeq(i));
                // 自己开的车（CarBots.cs）：这一步想往哪去从零算起；硬直由“车走一步”自己数（PlayerMotor.Step），这里不再减一次
                bool selfDriven = SelfDriven(i);
                if (selfDriven) { carWant[i] = new Vec2(0f, 0f); if (E[i].M.StaggerLeft > 0) continue; }
                if (Tick < E[i].CarryEndTick)
                {
                    // 被卷走的途中（PVE-61）：沿直线贴着地面被带到目的地，期间什么也做不了
                    float k = (Tick + 1 - E[i].CarryStartTick) / (float)(E[i].CarryEndTick - E[i].CarryStartTick);
                    E[i].M = OnGround(E[i].M, E[i].M.Room, E[i].CarryFrom + (E[i].CarryTo - E[i].CarryFrom) * k);
                    E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                    continue;
                }
                if (E[i].M.StaggerLeft > 0) { if (Rules.Units[E[i].Unit].Body != null) BossStaggered(i); E[i].M.StaggerLeft--; E[i].M.Vel = new Vec2(0, 0); E[i].M.WindLeft = 0; E[i].WindTargetPlus1 = 0; continue; } // 硬直打断前摇、打断首领的招式
                if (E[i].WindTargetPlus1 > 0)
                {
                    // 近战前摇（PVE-67：看得见、躲得开）：原地站住；前摇走完时目标还在够得着的范围里才打中，走开了就落空
                    E[i].M.Vel = new Vec2(0, 0);
                    if (--E[i].M.WindLeft > 0) continue;
                    int wt = E[i].WindTargetPlus1 - 1; E[i].WindTargetPlus1 = 0;
                    var ww = Rules.Weapons[Rules.Units[E[i].Unit].Weapon];
                    if (Body(wt) && Rules.IsHostile(E[i].Faction, E[wt].Faction) && Toward(i, E[wt].M.Pos).Len <= ww.Range * Rules.Growth.RangeMul(NpcRog(i, Rog.Range)) + Rules.NpcWindupReachSlack
                        && (Parts[wt] != null || Math.Abs(E[wt].M.Y - E[i].M.Y) <= Rules.MeleeVertical) && !Terrain.BandsApart(BandOf(i), BandOf(wt)))
                        Damage(i, E[i].Faction, BandOf(i), wt, ww, ww.Damage * PartMul(i, PartEffect.DamageMul), 0, 0, E[i].WindPart);
                    continue;
                }
                var def = Rules.Units[E[i].Unit];
                if (E[i].GrowTick > 0 || Covering(i) || MatchOver) { E[i].M.Vel = new Vec2(0, 0); continue; }   // 站着不动、不出手：变身读条（ARC-R475）、当掩体的、分出胜负以后（MatchOver：结算画面后面不该看着还在打）
                if (def.Body != null && BossMoveStep(i, def.Body)) continue;   // 首领正在出招（ARC-R452）：原地把这一招走完
                if (def.Brain == UnitBrain.Inert && !selfDriven) continue; // 运输船、没人开的车：不动、不索敌、不出手（自己开的车除外）
                if (E[i].Jumping) { E[i].M.Vel = E[i].JumpVel; continue; } // 跳在空中的机器人：按起跳时定好的水平速度飞，落地之前不索敌、不出手、不转向
                if (def.Brain == UnitBrain.Animal) { AnimalBrain(i, def); continue; }
                int f = E[i].Faction;
                bool robot = E[i].Kind == EntityKind.Robot || E[i].Posted || selfDriven;   // 守卫按机器人的指令规则走（守在一点）；没人开的装了核心的车也听指令
                bool canFight = !(robot && E[i].Order == RobotOrderKind.Repair);
                bool formation = robot && HoldingFormation(i);   // 在阵型里跟着队长（Formations.cs）：够得着就打，不追出去

                if (IsTrialDummy(i)) E[i].Target = TrialTarget(i);   // 试验区的对手：不主动找人，只打打过它的（TPL-R160、R161）
                else if ((Tick + i) % retargetTicks == 0 || (E[i].Target >= 0 && (!ValidTarget(E[i].Target) || E[E[i].Target].M.Room != E[i].M.Room || NativesIgnore(f, E[i].Target))))
                {
                    if (!canFight) E[i].Target = -1;
                    else if (robot && E[i].Order == RobotOrderKind.Attack && ValidTarget(E[i].OrderTarget) && E[E[i].OrderTarget].M.Room == E[i].M.Room && Vis[f][E[i].OrderTarget]
                             && Rules.IsHostile(f, E[E[i].OrderTarget].Faction))
                        E[i].Target = E[i].OrderTarget;
                    else if (def.HuntsPlayers && Terrain.HasFort)
                    {
                        // 先打视野里的玩家；没有玩家就不找单位（下面会去拆墙）；堡垒的墙都没了才打别的（机器人）
                        E[i].Target = NearestHostilePlayer(E[i].M.Room, E[i].M.Pos, def.SightRange, f);
                        // 隔着堡垒的墙够不着的玩家不算（2026-12-15 Unity 里看到：首领盯着墙里的人站着不动、也不拆墙）：当作没看到，去拆墙
                        if (E[i].Target >= 0 && Terrain.FortSolidHit(E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[E[i].Target].M.Pos, E[E[i].Target].M.Y + Rules.SightHeight) >= 0) E[i].Target = -1;
                        // 守岗位的（有土著堡垒时的驻军）不去拆墙：没看到玩家就打岗位附近别的，运输船落在首领够得着的地方它就来打（TPL-R57 第 6 条）
                        if (E[i].Target < 0 && (Terrain.FortSiegeMask.IsEmpty || E[i].Posted)) E[i].Target = NearestHostile(E[i].M.Room, E[i].M.Pos, def.AggroRange, f, f, true);
                    }
                    else
                    {
                        E[i].Target = E[i].Kind == EntityKind.Robot || selfDriven ? NearestHostileForRobot(i, E[i].M.Pos, def.AggroRange) : NearestHostile(E[i].M.Room, E[i].M.Pos, def.AggroRange, f, f, GroundMelee(E[i].Unit));
                    }
                    if (E[i].Squad != 0) SquadChase(i);
                    // 奉命去某处（移动指令）的机器人不追出离那一点 RobotLeashDist 以外：否则会被引得越走越远，丢下要守的地方
                    if (robot && E[i].Order == RobotOrderKind.Move && E[i].Target >= 0 && Terrain.ShapeOf(E[i].M.Room).Delta(E[i].OrderPos, E[E[i].Target].M.Pos).LenSq > Rules.RobotLeashDist * Rules.RobotLeashDist) E[i].Target = -1;
                    // 守卫自己在追踪距离之外（被引力雷吸出去了）：不找目标，先走回去（ARC-R115）
                    if (E[i].Posted && (E[i].Homing || PostDistSq(i, E[i].M.Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist
                        || (E[i].Target >= 0 && PostDistSq(i, E[E[i].Target].M.Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist))) E[i].Target = -1;
                }

                Vec2 desired = new Vec2(0, 0);
                int t = E[i].Target;
                if (npcSecCount > 0 && NpcSecKind[i] >= 0 && t >= 0 && canFight && !selfDriven) NpcSecondary(i, t);
                // 敌方的副武器实体（屏障、能量站）也是目标：比手上的单位目标近就先打它（用户 2026-12-09：“土著应该打副武器实体”）
                if (RogMain != null && canFight && !selfDriven && !def.HuntsPlayers && !(IsTrialDummy(i) && t < 0) && ((Tick + i) % retargetTicks == 0 || E[i].ObjTarget != 0))
                {
                    int oi = TargetObject(i, def, t);
                    if (oi >= 0)
                    {
                        var ow = Rules.Weapons[def.Weapon];
                        Vec2 oto = Toward(i, Objects[oi].Pos);
                        E[i].M.Facing = (float)Math.Atan2(oto.Z, oto.X);
                        if (oto.Len <= ow.Range + Rules.Growth.ObjectBodyRadius)
                        {
                            if (Tick >= E[i].NextAttackTick) { E[i].NextAttackTick = Tick + Ticks(ow.CooldownSec); HitObject(oi, ow.Damage * PartMul(i, PartEffect.DamageMul)); }
                        }
                        else desired = SteerTo(i, Objects[oi].Pos);
                        E[i].M.Vel = desired * (def.Speed * Rules.Equip.SpeedMul(AttrOf(i, Attr.Speed)) * PartMul(i, PartEffect.SpeedMul));
                        continue;
                    }
                }
                // 自己开的车有目标：开到攻击组件够得着的地方停下（只有锯齿的开到跟前），开火由攻击组件自己来（StepSelfDriven）
                if (t >= 0 && selfDriven) { if (formation) desired = FormationDesired(i, def); else if (Toward(i, E[t].M.Pos).Len > StandOff(def)) desired = SteerTo(i, E[t].M.Pos); }
                else if (t >= 0)
                {
                    var w = Rules.Weapons[def.Weapon];
                    Vec2 to = Toward(i, E[t].M.Pos);
                    float d = to.Len;
                    bool los = Terrain.Los(E[i].M.Room, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[t].M.Pos, E[t].M.Y + Rules.SightHeight);
                    if (def.Body != null)
                    {
                        // 首领（ARC-R452）：不是“够得着就打一下”，而是慢慢转身、按目标在身体的哪个方位选一招；没有合适的招就接着靠近
                        BossTurn(i, def.Body, (float)Math.Atan2(to.Z, to.X));
                        if (los && !Terrain.BandsApart(BandOf(i), BandOf(t)) && BossPickMove(i, def.Body, t)) continue;
                        if (d > def.Body.Moves[BossBodies.MoveStomp].MaxDist * 0.8f) desired = SteerTo(i, E[t].M.Pos);
                        E[i].M.Vel = desired * (def.Speed * Rules.Equip.SpeedMul(AttrOf(i, Attr.Speed)) * PartMul(i, PartEffect.SpeedMul));
                        continue;
                    }
                    E[i].M.Facing = (float)Math.Atan2(to.Z, to.X);
                    // 近战还要在纵向够得着（与玩家的近战同一个数 MeleeVertical）：头顶上飞着的目标打不到
                    float range = w.Range * Rules.Growth.RangeMul(NpcRog(i, Rog.Range));
                    int part = -1;
                    bool reach;
                    // 远程：按连高度在内的真实距离算够不够得着——弹丸飞出射程就没了。只量水平距离的话，飞在 10 米高的土著停在水平 11 米处开火，
                    // 真实距离 15 米、射程 12 米，一发都打不到地面上的目标（r388：群岛的无主产区里一百多只飞行土著围着船五分钟没造成伤害）
                    if (w.ProjectileSpeed > 0f) { float dy = E[t].M.Y - E[i].M.Y; reach = d * d + dy * dy <= range * range; }
                    // 守方停在产区里的运输船（占领无主产区，TPL-R16）：它的身体比近战够得着的距离还大，量到中心永远够不着——近战量到它的外沿
                    else if (IsPveShip(t)) reach = d - Rules.Units[E[t].Unit].Radius <= range && Math.Abs(E[t].M.Y - E[i].M.Y) <= Rules.MeleeVertical;
                    else if (Parts[t] == null) reach = d <= range && Math.Abs(E[t].M.Y - E[i].M.Y) <= Rules.MeleeVertical;
                    else
                    {
                        // 有部位的目标：近战够不够得着、打在哪个部位，与玩家的近战同一个函数（HitGeometry.MeleeUnit）
                        float pd2;
                        reach = HitGeometry.MeleeUnit(Rules, Terrain.ShapeOf(E[i].M.Room), E[i].M.Pos, E[i].M.Y, d > 1e-4f ? to * (1f / d) : to, range, Rules.Units[E[t].Unit], SizeOf(t), VolumesOf(t), E[t].M.Pos, E[t].M.Y, E[t].M.Facing, out pd2, out part);
                    }
                    // 隔着高度分带打不到的目标（WLD-80）不出手，继续靠近：找路下到谷底或上到崖顶
                    if (reach && los && !Terrain.BandsApart(BandOf(i), BandOf(t))) Attack(i, t, w, def.Weapon, part);
                    else if (!formation) desired = SteerTo(i, E[t].M.Pos);
                    if (formation) desired = FormationDesired(i, def);
                }
                else if (robot)
                {
                    switch (E[i].Order)
                    {
                        case RobotOrderKind.Move:
                            if (Toward(i, E[i].OrderPos).LenSq > Rules.RobotArriveDist * Rules.RobotArriveDist) desired = SteerTo(i, E[i].OrderPos);
                            break;
                        case RobotOrderKind.Follow:
                            if (formation) { desired = FormationDesired(i, def); break; }
                            // 跟随的对象没了：原地待命、保持警戒（PVE-123 修正，用户 2026-12-10：“玩家不操作，机器人就在原地待命，保持警戒”）。攻击指令的对象没了也一样（没有这一项就是不动）
                            if (ValidTarget(E[i].OrderTarget) && Toward(i, E[E[i].OrderTarget].M.Pos).LenSq > Rules.RobotFollowDist * Rules.RobotFollowDist)
                                desired = SteerTo(i, E[E[i].OrderTarget].M.Pos);
                            break;
                        case RobotOrderKind.Patrol:
                        {
                            Vec2 dest = E[i].PatrolBack ? E[i].OrderPos : E[i].OrderPos2;
                            if (Toward(i, dest).LenSq < Rules.PatrolTurnDist * Rules.PatrolTurnDist) E[i].PatrolBack = !E[i].PatrolBack;
                            else desired = SteerTo(i, dest);
                            break;
                        }
                        case RobotOrderKind.Repair:
                            // 维修（GDD-06-R012.1；用户 2026-12-10：“修复就是移动到鼠标指定位置修复”）：先走到指定位置，途中不作战；到了就原地维修，
                            // 每秒恢复最大护盾的 RobotRepairPerSec，期间不移动、不攻击，仍可被攻击（GDD-06 主动维修的规则）
                            if (Toward(i, E[i].OrderPos).LenSq > Rules.RobotArriveDist * Rules.RobotArriveDist) desired = SteerTo(i, E[i].OrderPos);
                            else { float full = MaxShieldOf(i); if (E[i].Shield < full) E[i].Shield = Math.Min(full, E[i].Shield + full * Rules.RobotRepairPerSec * Dt); }
                            break;
                    }
                    // 产区 PvP 进攻方的机器人（GDD-12“产区攻墙”）：没有可打的单位，守方的建筑就在跟前（SiegeApproach 以内）——拆它，和土著拆堡垒是同一段；玩家亲自下了指令、还在赶路的不管
                    Vec2 wallAt;
                    if (Rules.Pve.Pvp && f == Rules.Pve.Attackers && (desired.LenSq == 0f || !E[i].PlayerOrdered) && Terrain.HasFort && !Terrain.FortSiegeMask.IsEmpty
                        && Terrain.NearestSiegeBuilding(E[i].M.Pos, Rules.Pve.SiegeApproach, -1, out wallAt) >= 0) desired = NativeAdvance(i, def);
                }
                else if (f == Rules.WildFaction && Terrain.HasFort && !Terrain.FortSiegeMask.IsEmpty) desired = NativeAdvance(i, def); // 土著没有可打的单位：去拆堡垒（PVE-08、10）
                // 守方有一艘运输船（占领无主产区，TPL-R16）、要拆的都拆完了（或者还没建）：朝船去，走近了船就是它们的目标（第二十七节第 8 条“建筑都没了又回头去打船”；TPL-R57 第 5 条最后打船）。
                // 没有堡垒时船停在出生点上，就是“堡垒中心”，按那张距离场走；建过东西（废墟也算有堡垒）就直接朝船走——原来朝废墟中心去、停在那里不打船（审查 S6）
                else if (f == Rules.WildFaction && PveShipEntity >= 0 && E[PveShipEntity].Alive) desired = Terrain.HasFort ? SteerTo(i, E[PveShipEntity].M.Pos) : SteerTo(i, Terrain.FortCentre, fortField);   // 船停在产区的出生点（没有堡垒时的“堡垒中心”）：照去堡垒中心的那张寻路场走，绕得过崖和水
                else if (f == Rules.WildFaction && Terrain.HasFort) desired = NativeAdvance(i, def);   // 没有船（守产区的 PvE）：堡垒都拆完了，照旧朝堡垒中心
                float speed = def.Speed * Rules.Equip.SpeedMul(AttrOf(i, Attr.Speed)) * PartMul(i, PartEffect.SpeedMul);
                if (E[i].Posted && t < 0)
                {
                    // 守卫没有目标：被引力雷拉着的时候不往回走；否则是在回岗位——快速跑回去（ARC-R119）
                    if (E[i].PulledTick >= Tick - 1 && !E[i].Homing) desired = new Vec2(0f, 0f);
                    else if (E[i].Homing || PostDistSq(i, E[i].M.Pos) > Rules.RobotArriveDist * Rules.RobotArriveDist) speed *= Rules.Inner.GuardReturnSpeedMul;   // 离了岗位（或巡逻的那段路）：跑回去；在路上巡逻是平常的速度
                }
                if (selfDriven) { carWant[i] = desired; continue; }   // 车按车头开（StepSelfDriven），不按走路的速度
                E[i].M.Vel = desired * speed;
                if (robot && desired.LenSq > 0f && E[i].SteerTick == Tick)
                {
                    Vec2 straight = E[i].SteerGoal - E[i].M.Pos;
                    if (straight.LenSq > 1f) TryRobotJump(i, straight.Normalized, speed);
                }
            }
        }

        /// <summary>
        /// 机器人的跳跃（PVE-132，用户 2026-12-11：“就是玩家的跳跃滞空，也就是失重效果，在群岛里可以利用失重跳到另一个岛，而不是必须飞行”）。
        /// 有滞空强化的机器人朝 dir 走、前面是过不去的深水时：在一次跳跃够得着的范围里，沿这个方向找最近的一块能落脚的地（不是深水、没有东西挡着），
        /// 找到就起跳——起跳速度、重力系数和玩家的跳跃一样；水平速度取“正好在落回原高度时到达”的那个值，不超过它走路的速度。找不到就不跳（留在岸边）。
        /// dir 是朝目的地的直线方向（不是绕路的方向）：直线上隔着一段跳得过去的水就跳，不绕远路；跳不过去的照旧按寻路走（陆路绕得到就绕，绕不到就停在岸边）。
        /// </summary>
        void TryRobotJump(int i, Vec2 dir, float speed)
        {
            int flight = AttrOf(i, Attr.Flight);
            if (flight <= 0 || E[i].Jumping || speed <= 0f || Terrain.WaterLevel == Terrain.NoWater) return;
            var def = Rules.Units[E[i].Unit];
            if (def.FlyHeight > 0f) return;                                      // 本来就会飞的不用跳
            Vec2 p = E[i].M.Pos; float y = E[i].M.Y, r = def.Radius;
            bool wading = y < Terrain.WaterLevel - Rules.ShallowWaterDepth;      // 已经泡在水里了：真的过水跳不起来（原地跳一下表示过不去还是可以的）
            // 前面一步要下水了才考虑跳（岸边通常是缓坡：先是浅水，再是深水；要在还没下水的地方起跳）
            Vec2 ahead = p + dir * (r + Rules.RobotJumpProbe);
            if (Terrain.WaterDepth(ahead.X, ahead.Z) <= Rules.ShallowWaterDepth) return;
            float air = Rules.JumpAirSec(flight), reach = speed * air, size = Rules.ArenaSize;
            float apex = y + Rules.JumpHeight / Math.Max(Rules.RobotMaxFlightScale, Rules.GravityScale(flight));
            bool deep = false, edge = false;
            for (float d = r + Rules.RobotJumpProbe; d <= reach; d += Rules.RobotJumpProbe)
            {
                Vec2 q = p + dir * d;
                if (q.X < r || q.Z < r || q.X > size - r || q.Z > size - r) { edge = true; break; }
                if (Terrain.Blocked3(E[i].M.Room, q.X, q.Z, r, Math.Min(apex, Rules.Ceiling))) return;          // 路上有墙、掩体挡着：这个方向跳不过去
                float depth = Terrain.WaterDepth(q.X, q.Z);
                if (depth > Rules.DeepWaterDepth) deep = true;
                if (depth > Rules.ShallowWaterDepth) continue;                                     // 还在水面上：接着往前找
                if (!deep) return;                                                                  // 前面只是一段蹚得过去的浅水：走过去，不用跳
                if (Terrain.Steep(q.X, q.Z) || Terrain.FieldHeight(q.X, q.Z) > apex) continue;     // 崖壁、比跳得到的最高处还高：落不了脚
                if (wading) return;
                d += r;                                                                             // 往里多落一个身位，免得落在水边上
                E[i].Jumping = true; E[i].JumpVel = dir * Math.Min(speed, d / air);
                E[i].M.Vel = E[i].JumpVel; E[i].M.VelY = Rules.JumpSpeed;
                Emit(MatchEventType.RobotJumped, i, flight, p);
                return;
            }
            // 一跳够得着的范围里没有落脚点：跳不过去（PVE-137，用户 2026-12-11：“机器人涨潮不过海，如果玩家指挥机器人去跳海，就应该让机器人原地起跳落下”；
            // 不出文字提醒：“原地降落本身就很滑稽，提醒反而破坏了这种感觉”）。只有玩家下的指令才这样；每条指令只跳一次，跳完留在起跳的地方等新的指令；
            // 陆路绕得到目的地的不算（它会绕过去）。
            if (!deep && !edge) return;
            if (!E[i].OrderByPlayer || E[i].JumpRefused) return;
            var route = GetField(E[i].SteerGoal);
            if (route == null) { E[i].M.Vel = new Vec2(0f, 0f); return; }   // 寻路场这一 tick 还没算好：先在岸边站住，下一 tick 再看（接着走就泡进水里、跳不起来了）
            if (route.Reached(p)) return;                                   // 陆路走得到：不用跳
            E[i].JumpRefused = true;
            E[i].Order = RobotOrderKind.Move; E[i].OrderPos = p; E[i].OrderPos2 = p; E[i].OrderTarget = -1; // 跳完留在原地等新的指令，不再往海里走
            E[i].Jumping = true; E[i].JumpVel = new Vec2(0f, 0f);
            E[i].M.Vel = E[i].JumpVel; E[i].M.VelY = Rules.JumpSpeed;
            Emit(MatchEventType.RobotJumpTooFar, i, flight, p);
        }

        /// <summary>
        /// 机器人、怪物朝 to 走该往哪个方向（唯一的寻路入口）。会飞的直接飞过去；地面单位能走直线就走直线（Terrain.WalkClear），
        /// 否则沿朝 to 的寻路场绕路（陡坡、深水、墙都绕开）；寻路场这一 tick 来不及算、或者根本走不到时，朝 to 直走。
        /// </summary>
        Vec2 SteerTo(int i, Vec2 to) { return SteerTo(i, to, null); }

        /// <summary>同上；known 不为 null 时用这张已经算好的寻路场（朝堡垒的那张常备），不去共用的几张里找。</summary>
        Vec2 SteerTo(int i, Vec2 to, DistanceField known)
        {
            E[i].SteerGoal = to; E[i].SteerTick = Tick; // 这一步是朝哪里去的：机器人的跳跃要用（朝目的地的直线上隔着水就跳，不绕远路）
            Vec2 from = E[i].M.Pos;
            if (Rules.Units[E[i].Unit].FlyHeight > 0f) return Toward(i, to).Normalized;
            return WalkDir(E[i].M.Room, from, to, known);
        }

        /// <summary>room 号房间里，地面上从 from 去 to 的方向（SteerTo 的地面那一半；机器人玩家经 WorldView.WalkDir 也用它）。</summary>
        public Vec2 WalkDir(int room, Vec2 from, Vec2 to, DistanceField known)
        {
            Vec2 straight = Terrain.ShapeOf(room).Delta(from, to).Normalized;
            if (Terrain.WalkClear(room, from, to, Rules.WalkBodyHalfWidth)) return straight;
            // 球面房间没有寻路场（ARC-R166：守卫直着走，碰到方块顺着墙面滑开，不绕远路）
            var fld = Terrain.LevelSpace(room) ? known ?? GetField(to) : null;
            if (fld != null)
            {
                var d = fld.Direction(from);
                if (d.LenSq > 0) return d;
            }
            return straight;
        }

        /// <summary>
        /// 朝 goal 的寻路场。所有单位共用这几张：终点正好在 goal 那一格的直接用；否则终点离 goal 不超过 NavGoalReuseDist、
        /// 并且算出来还不到 NavRefreshSec 的也可以用（目标在移动，成百个单位追它只需要隔一阵重算一张）。都没有就重算一张，每 tick 最多一张。
        /// </summary>
        DistanceField GetField(Vec2 goal)
        {
            float cellSize = Terrain.NavCell;
            int n = Terrain.NavN, cx = (int)Math.Floor(goal.X / cellSize), cz = (int)Math.Floor(goal.Z / cellSize);
            if ((uint)cx >= (uint)n || (uint)cz >= (uint)n) return null;
            int cell = cz * n + cx;
            DistanceField lru = fields[0], near = null;
            float nearD = Rules.NavGoalReuseDist * Rules.NavGoalReuseDist;
            int fresh = Ticks(Rules.NavRefreshSec);
            for (int i = 0; i < fields.Length; i++)
            {
                var fl = fields[i];
                if (fl.LastUsedTick < lru.LastUsedTick) lru = fl;
                if (fl.TargetCell < 0 || fl.TerrainVersion != Terrain.Version) continue;
                if (fl.TargetCell == cell) { fl.LastUsedTick = Tick; return fl; }
                if (Tick - fl.BuiltTick > fresh) continue;
                float d = Vec2.DistSq(new Vec2((fl.TargetCell % n + 0.5f) * cellSize, (fl.TargetCell / n + 0.5f) * cellSize), goal);
                if (d <= nearD) { nearD = d; near = fl; }
            }
            if (near != null) { near.LastUsedTick = Tick; return near; }
            if (fieldBuildsThisTick >= 1) return null; // 每 tick 最多重建一张，避免尖峰
            fieldBuildsThisTick++; NavFieldBuilds++;
            lru.Build(Terrain, cx, cz);
            lru.LastUsedTick = Tick; lru.BuiltTick = Tick;
            return lru;
        }
    }
}
