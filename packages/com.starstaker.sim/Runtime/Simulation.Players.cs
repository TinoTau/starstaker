// 玩家的动作：按输入走一步、出手。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 玩家动作
        void PlayerActions()
        {
            BuildField();
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed) { inCount[q] = 0; continue; }
                if (!E[i].Alive)
                {
                    // 死亡期间照常确认输入，但不执行
                    while (inCount[q] > 0) Dequeue(q);
                    continue;
                }
                // 服务器只执行客户端真正发来的输入，一条不多一条不少，这样客户端的预测才不会被推翻。
                // 输入没到时角色原地等待；到得多了（网络卡顿后一次涌来）就加快处理追上。
                if (inCount[q] == 0)
                {
                    InputUnderruns[q]++;
                    // 无敌类计时按服务器时间走，卡顿不能延长无敌
                    if (E[i].M.InvulnLeft > 0) E[i].M.InvulnLeft--;
                    if (E[i].M.SafeLeft > 0) E[i].M.SafeLeft--;
                    E[i].M.Vel = new Vec2(0, 0);
                    continue;
                }
                int steps = inCount[q] > Rules.InputCatchupFastAbove ? 3 : (inCount[q] > Rules.InputCatchupAbove ? 2 : 1);
                if (steps > 1) InputCatchups[q]++;
                for (int s = 0; s < steps && E[i].Alive && inCount[q] > 0; s++)
                {
                    Dequeue(q);
                    // 对局分出胜负之后玩家不能再操作人物（SQD-12）：输入照常确认，但只留朝向
                    // 人在内部世界里（ARC-R212）：外面的身体不动、不能攻击，输入照常确认、只留朝向
                    StepPlayer(i, MatchOver || IsAway(i) ? LastInput[q].Idle() : LastInput[q], LastSeq[q], lastView[q]);
                }
            }
        }

        void Dequeue(int q)
        {
            int h = inHead[q];
            LastInput[q] = inQ[q][h]; LastSeq[q] = inSeq[q][h]; LastClientTime[q] = inTime[q][h]; lastView[q] = inView[q][h];
            inHead[q] = (h + 1) % InputQueueSize; inCount[q]--;
        }

        void StepPlayer(int i, InputCmd c, uint seq, float viewTick)
        {
            var def = Rules.Units[E[i].Unit];
            Vec2 prePos = E[i].M.Pos; float preY = E[i].M.Y;
            int wasIndoors = Terrain.FortRoomAt(E[i].M.Room, prePos, E[i].M.Y);
            bool growth = RogMain != null;
            if (growth) { E[i].M.RogSpeed = (byte)MainLevel(i, Rog.Speed); E[i].M.Slow = (byte)Math.Round(100f * (1f - StatusSpeedMul(i))); }
            E[i].M.AttrSpeed = AttrOf(i, Attr.Speed);
            PlayerMotor.ApplyPending(ref E[i].M, seq);
            c = PlayerMotor.GateFlask(c, E[i].Shield, MaxShieldOf(i));
            var res = PlayerMotor.Step(ref E[i].M, c, Terrain, Rules, def, E[i].Faction, Field);
            if (Terrain.FortRooms.Length > 0) StepFortRooms(i, prePos, wasIndoors);   // 指挥室：只有己方玩家本人进得去（ARC-R354）
            if (IsDriving(i)) RocketHits(i, res);   // 火箭跳落下来砸人（ARC-R283）；火箭跳、空中冲刺撞空中的单位（ARC-R284）
            if (growth) CrossAfterMotor(i, res, Rules.Weapons[def.Weapon]);
            if (res.Dodged) { var bw = DodgeBuffSource(i, Rules.Weapons[def.Weapon]); if (bw != null) E[i].DodgeBuffUntil = Tick + Ticks(bw.DodgeBuffSec); }
            // 大风车转着的每一下：打周围一圈（不回退到出手者看到的画面：转起来之后的命中按服务器此刻的位置算）
            if (res.SpinHit && !res.FiredHeavy && E[i].M.SpinLeft >= 0)
            {
                var sw = Rules.Weapons[def.Weapon];
                MeleeArea(i, E[i].M.Pos, E[i].M.Y, new Vec2(1, 0), sw.Range * (growth ? Rules.Growth.RangeMul(MainLevel(i, Rog.Range)) : 1f), -2f, E[i].SpinAmount, sw, seq, 0f, E[i].SpinStaggers, -1f, 0, -1);
            }
            E[i].ViewLag = viewTick >= 0f ? Math.Max(0f, Tick - viewTick) : -1f;
            // 突进结束：结算出手时锁定的那一击。闪避优先；被掩体挡住或目标已不在则作废
            if (E[i].PendLeft > 0 && --E[i].PendLeft == 0)
            {
                int pt = E[i].PendTarget;
                var pw = Rules.Weapons[def.Weapon];
                bool landed = false;
                if (pt >= 0)
                {
                    lastDamageHit = false;
                    if (!E[pt].Alive || !E[pt].Deployed || E[pt].M.Room != E[i].M.Room) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.TargetGone, 0f);
                    else if (!Terrain.Los(E[i].M.Room, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[pt].M.Pos, E[pt].M.Y + Rules.SightHeight)) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.Blocked, 0f);
                    else Damage(i, E[i].Faction, BandOf(i), pt, pw, E[i].PendAmount, E[i].PendSeq, 0, E[i].PendPart);
                    landed = lastDamageHit;
                    if (landed && E[i].PendFinisher) Stagger(i, pt, StaggerSecFor(pw));
                    if (landed && growth) CrossMeleeHit(i, pt, E[i].PendAmount, E[i].PendLayers, E[i].PendCharge);
                }
                // 形状里的其余人（EQP-50）：按突进结束这一刻的位置与朝向算；瞄中的那个人上面已经结算过
                var face = new Vec2((float)Math.Cos(E[i].M.Facing), (float)Math.Sin(E[i].M.Facing));
                if (MeleeArea(i, E[i].M.Pos, E[i].M.Y, face, E[i].PendReach, E[i].PendArcCos, E[i].PendAmount, pw, E[i].PendSeq, 0f, E[i].PendFinisher, landed ? -1f : E[i].PendCharge, landed ? 0 : E[i].PendLayers, pt) > 0) landed = true;
                if (!landed) E[i].M.HangLeft = 0; // 没打中：不滞留（ARN-19）
            }
            // 坠落伤害：满级之前都有，落差超过自己的跳跃高度才受伤（ARN-26）
            float safeFall = Rules.FallSafeHeight(E[i].M.Flight);
            if (res.Fell > safeFall && E[i].Alive) FallDamage(i, (res.Fell - safeFall) * Rules.FallDamagePerM);
            if (res.Tipped) Tipped(i);   // 车翻了（坡太陡、台阶太高，STN-R96.2；Simulation.Tip.cs）
            if (!E[i].Alive) return;
            if (growth && res.FlaskHeal) FlaskHeal(i);
            if (growth && E[i].M.FlaskLeft == 0 && (c.Buttons & InputCmd.Secondary) != 0) UseSecondary(i);
            if (!res.FiredLight && !res.FiredHeavy) return;
            StatusOnAttack(i);

            var w = Rules.Weapons[def.Weapon];
            // 肉鸽（GDD-04）：范围维度放大射程与爆炸半径；远程的追踪维度放宽瞄准的容许范围。没有成长的规则集里两个倍率都是 1
            float rmul = growth ? Rules.Growth.RangeMul(MainLevel(i, Rog.Range)) : 1f;
            float tolMul = growth && w.Class == DamageClass.Ranged ? 1f + Rules.Growth.AimAssistPerLevel * MainLevel(i, Rog.Track) : 1f;
            float amount = res.FiredHeavy ? w.HeavyDamage * (res.Overheated ? w.OverheatMultiplier : 1f) : w.Damage;
            if (res.FiredHeavy && w.ChargeMaxSec > 0f) amount *= w.ChargeMinMul + (1f - w.ChargeMinMul) * res.Charge01; // 蓄得越久越重
            // 终结技：伤害按消耗的势能层数放大；双手锤的终结技造成硬直（GDD-02-R002、R004.1）。蓄力本身只加伤害，不造成硬直
            if (res.Finisher > 0)
            {
                amount *= 1f + Rules.FinisherMulPerLayer * res.Finisher;
                Emit(MatchEventType.Finisher, i, res.Finisher, E[i].M.Pos, 0, amount);
            }
            bool staggers = res.Finisher > 0 && w.Momentum && w.StaggerSec > 0f;
            if (Tick < E[i].DodgeBuffUntil) { var bw = DodgeBuffSource(i, w); if (bw != null) { if (bw != w) CrossUsed(i, amount * (bw.DodgeBuffMul - 1f)); amount *= bw.DodgeBuffMul; } } // 闪避后伤害提高（GDD-02-R005.2）
            if (growth && CrossOnFire(i, res, w, ref amount)) staggers = true; // 交叉特性：闪避后翻倍、闪避快速冷却、终结技带冲击
            float chargeForCross = res.FiredHeavy && w.ChargeMaxSec > 0f ? res.Charge01 : -1f;
            if (growth) SixFire(i, res, w, def.Weapon, amount);
            var dir = new Vec2((float)Math.Cos(E[i].M.Facing), (float)Math.Sin(E[i].M.Facing));
            if (w.ProjectileSpeed <= 0f && !w.Hitscan)
            {
                float reach = w.Range * rmul + res.Lunged, hy = preY + Rules.SightHeight;
                if (Terrain.Mech != null) MechMelee(E[i].M.Room, prePos, preY, dir, reach);   // 近战打开关（ARC-R65）
                HitFortAlong(i, E[i].Faction, BandOf(i), w, amount, seq, 0, prePos, hy, prePos + dir * reach, hy);   // 近战拆建筑（TPL-R71）
            }
            if (w.Hitscan)
            {
                // 激光这类出手即到的：沿枪口的方向（含俯仰）照出去的那一段经过开关就算（照射与横扫都按正中的这一条线）。
                // 拆建筑（TPL-R71）：横扫按这一条线；照射在 FireBeam 里，照到人就停在人身上（和子弹一样不穿过去）
                float bp = c.AutoPitch ? 0f : c.PitchRad, flat = (float)Math.Cos(bp) * w.Range * rmul, by0 = E[i].M.Y + Rules.SightHeight;
                Vec2 end = E[i].M.Pos + dir * flat; float endY = by0 + (float)Math.Sin(bp) * w.Range * rmul;
                if (Terrain.Mech != null) MechShot(E[i].M.Room, E[i].M.Pos, by0, end, endY);
                if (res.FiredHeavy) HitFortAlong(i, E[i].Faction, BandOf(i), w, amount, seq, 0, E[i].M.Pos, by0, end, endY);
            }
            // 延迟补偿：出手者当时看到的画面比服务器现在晚多少个 tick（有上限）
            // 出手没带画面时间（服务器上的机器人玩家）或上限为 0：回退量为 0，按上一个 tick 结束时的位置判定
            float rewind = 0f;
            if (viewTick >= 0f)
            {
                rewind = Tick - viewTick;
                float cap = Rules.LagCompMaxMs * Rules.TickHz / 1000f;
                if (rewind < 0f) rewind = 0f; else if (rewind > cap) rewind = cap;
                if (rewind > PosHist - 2) rewind = PosHist - 2;
            }
            if (w.Hitscan && res.FiredHeavy) FireSweep(i, dir, w, amount, seq, rewind, rmul, c.AutoPitch ? 0f : c.PitchRad);
            else if (w.ChargeMaxSec > 0f && res.FiredHeavy && w.ProjectileSpeed <= 0f)
            {
                // 蓄力武器的重击（双手锤，EQP-46）：蓄够了是大风车，打周围一圈，之后每隔一阵再打一圈；没蓄够是一记横挥，打正面扇形里的所有敌人
                float each = res.Spin ? amount * w.SpinHitFraction : amount;
                if (res.Spin) { E[i].SpinAmount = each; E[i].SpinStaggers = staggers; }
                MeleeArea(i, prePos, preY, dir, w.Range * rmul, res.Spin ? -2f : w.ArcCos(true, Rules.MeleeArcCos), each, w, seq, rewind, staggers, chargeForCross, res.Finisher, -1);
            }
            else if (w.Hitscan) FireBeam(i, dir, w, amount, seq, rewind, c, rmul, tolMul);
            else if (w.ArcGravity > 0f) FireArc(i, dir, w, def.Weapon, amount, seq, rewind, c, rmul, tolMul);
            else if (w.ProjectileSpeed <= 0f)
            {
                // 近战都是范围攻击（EQP-50）：动作决定形状（横扫宽、劈砍窄），范围等级决定够多远；形状里够得着的敌人都挨这一下。
                // 判定用的是出手前的位置加上突进距离：突进够得着的目标也算瞄中
                Vec2 from = prePos;
                float reach = w.Range * rmul + res.Lunged;
                float hitY = preY + res.LungedY; // 突进结束时所在的高度
                float arcCos = w.ArcCos(res.FiredHeavy, Rules.MeleeArcCos);
                if (res.Lunged > 0f)
                {
                    // 带突进的一击在突进结束时结算：出手时瞄中的那个人一定挨上（与原来相同），形状里的其余人按那时的位置算
                    int part;
                    int t = MeleeTarget(i, from, hitY, dir, reach, rewind, out part);
                    if (t < 0) E[i].M.HangLeft = Math.Min(E[i].M.HangLeft, Math.Max(1, Ticks(w.LungeSec)));
                    E[i].PendTarget = t; E[i].PendPart = part; E[i].PendLeft = Math.Max(1, Ticks(w.LungeSec)); E[i].PendAmount = amount; E[i].PendSeq = seq; E[i].PendFinisher = staggers;
                    E[i].PendLayers = res.Finisher; E[i].PendCharge = chargeForCross; E[i].PendArcCos = arcCos; E[i].PendReach = w.Range * rmul;
                }
                else MeleeArea(i, from, hitY, dir, reach, arcCos, amount, w, seq, rewind, staggers, chargeForCross, res.Finisher, -1);
            }
            else
            {
                float pitch = c.AutoPitch ? 0f : c.PitchRad;
                float cp = (float)Math.Cos(pitch);
                SpawnProjectile(i, dir * cp, (float)Math.Sin(pitch), w, def.Weapon, amount, seq);
                float range = w.Range * rmul;
                if (rmul != 1f) Proj[ProjCount - 1].DieTick = Tick + Ticks(range / w.ProjectileSpeed);
                // 出手那一刻就决定是否瞄中；瞄中则锁定，弹道会追到目标身上
                int lockPart;
                int lockOn = AimTarget(i, dir, range, rewind, c.AutoPitch, pitch, tolMul, out lockPart);
                if (lockOn >= 0 && !c.AutoPitch && AimsAtObject(i, dir, pitch, range)) lockOn = -1; // 自己抬枪瞄着真眼：不吸附到人身上
                if (lockOn >= 0) { Proj[ProjCount - 1].Lock = lockOn; Proj[ProjCount - 1].Part = (sbyte)lockPart; Proj[ProjCount - 1].DieTick = Tick + Ticks(Rules.LockedShotLifeMul * range / w.ProjectileSpeed) + Ticks(Rules.LockedShotGraceSec); }
                if (lockOn >= 0 && HeadAim(i, lockOn, c.AutoPitch, pitch)) Proj[ProjCount - 1].Head = true;
                Proj[ProjCount - 1].Manual = !c.AutoPitch;   // 自己抬枪瞄的：打在首领的头上算爆头（ARC-R487）
                if (growth) CrossOnProjectile(i, res, w, 0f);
            }
        }
    }
}
