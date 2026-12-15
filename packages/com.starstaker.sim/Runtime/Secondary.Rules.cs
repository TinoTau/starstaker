// 副武器：通用规则（挡攻击、挡视线……）、能量站的增益（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Stops、Crosses、ObjectStops、SegSphere、AreaObjects、SweepObjects、AimsAtObject、BlastObjects、BuildField、SolidBlocksMove……
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 通用规则：挡攻击、挡移动
        /// <summary>实体 o 挡不挡 faction 一方：敌方一律挡（屏障的本职，GDD-03-R016.2）；物理掩体连友方也挡，除非它对友方放行（R018.1、R018.2）。</summary>
        bool Stops(in FieldObject o, int faction) { return ObjectShape.Stops(Rules, faction, o.Faction, o.Flags); }

        /// <summary>线段 a→b 有没有穿过实体 o 的形状：屏障是它的折线；有实体半径的（巨大化的三角雷）是一个圆。别的没有形状。</summary>
        bool Crosses(in FieldObject o, Vec2 a, Vec2 b)
        {
            return ObjectShape.Crosses(Rules, o.Kind, o.Pos, o.Facing, o.Width, o.Arc, o.Body, a, b);
        }

        /// <summary>
        /// room 号房间里 attackerFaction 一方从 a 到 b 的这一击有没有被场上的实体挡下。挡下的话伤害记在它的护盾上（打不坏的不记），打空了它消失。
        /// </summary>
        /// <summary>同下，没有具体的出手者（陷阱、测试里直接问“这一方的一击会不会被挡”）。</summary>
        public bool ObjectStops(int room, int attackerFaction, Vec2 a, Vec2 b, float damage) { return ObjectStops(room, attackerFaction, -1, a, b, damage); }

        public bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, Vec2 b, float damage)
        {
            // 不知道高度的调用：按“从一个身体中心到另一个身体中心”的高度算（离地 SightHeight），头顶的真眼不会被这样的一击碰到；
            // 屏障、掩体的高度不看（不知道这一击真正的高度）
            float ya = Terrain.FieldHeight(a.X, a.Z) + Rules.SightHeight, yb = Terrain.FieldHeight(b.X, b.Z) + Rules.SightHeight;
            return ObjectStops(room, attackerFaction, shooter, a, ya, b, yb, damage, false);
        }

        /// <summary>同上，带这一击两端的高度：打得中的实体（真眼、能量站）是空间里的一个球，要高度也对上才打得中。</summary>
        public bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, float ya, Vec2 b, float yb, float damage) { return ObjectStops(room, attackerFaction, shooter, a, ya, b, yb, damage, true); }

        bool ObjectStops(int room, int attackerFaction, int shooter, Vec2 a, float ya, Vec2 b, float yb, float damage, bool heights)
        {
            if (attackerFaction < 0 || !AnyStoppers) return false;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != room) continue; // 别的房间里的实体挡不到这一击
                // 打得中的实体（真眼、能量站）：敌方的、这一方看得见的，这一击穿过它的身体就打在它上面
                if ((Objects[k].Flags & ObjFlags.Hittable) != 0 && Objects[k].Kind != SecondaryKind.Barrier && Rules.IsHostile(attackerFaction, Objects[k].Faction)
                    && ObjectVisibleTo(attackerFaction, in Objects[k]) && SegSphere(a, ya, b, yb, Objects[k].Pos, Objects[k].Y + Objects[k].Lift, Rules.Growth.ObjectBodyRadius))
                {
                    HitObject(k, damage);
                    return true;
                }
                if (!Crosses(in Objects[k], a, b)) continue;
                // 屏障、掩体有高度（ARC-R116）：这一击整段从它上面过去，碰不到它
                if (heights && !ObjectShape.HeightReaches(Objects[k].Y, ObjectShape.TopOf(Rules, Objects[k].Kind, Objects[k].Y, Objects[k].Body), ya, yb)) continue;
                if (!Stops(in Objects[k], attackerFaction)) { if ((Objects[k].Flags & ObjFlags.FriendPass) != 0) CreditSpecial(Objects[k].Owner, Trait.BarrierFriendPass, 1f); continue; }
                CreditEach(Objects[k].Owner, Objects[k].Traits, 2, damage);
                HitObject(k, damage);
                return true;
            }
            return HitAttachedEye(room, attackerFaction, shooter, a, b, damage);
        }

        static bool SegSphere(Vec2 a, float ya, Vec2 b, float yb, Vec2 c, float yc, float r) { return ObjectShape.SegSphere(a, ya, b, yb, c, yc, r); }

        /// <summary>近战的范围攻击打敌方实体（真眼、能量站）：只要高度够得着（用户 2026-12-10：“近战横扫只要高度够就可以”），与单体近战同一个纵向范围。</summary>
        void AreaObjects(int attacker, Vec2 from, float fromY, Vec2 dir, float reach, float arcCos, float amount)
        {
            int f = E[attacker].Faction;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (k >= ObjectCount) continue;
                if (Objects[k].Room != E[attacker].M.Room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(f, Objects[k].Faction) || !ObjectVisibleTo(f, in Objects[k])) continue;
                Vec2 d = Objects[k].Pos - from;
                float len = d.Len;
                if (len > reach + Rules.Growth.ObjectBodyRadius) continue;
                if (arcCos > -1f && len > 0.3f && (d.X * dir.X + d.Z * dir.Z) / len < arcCos) continue;
                if (Math.Abs(Objects[k].Y + Objects[k].Lift - (fromY + Rules.SightHeight)) > Rules.Growth.SetNumbers.MeleeVerticalReach) continue;
                HitObject(k, amount);
            }
        }

        /// <summary>激光重击的横扫打敌方实体：按光束实际扫过的高度算（EQP-45：默认的光束没那么粗，头顶的真眼要抬枪瞄准才扫得到）。</summary>
        void SweepObjects(int attacker, Vec2 from, float fromY, Vec2 dir, WeaponDef w, float amount, float rmul, float pitch)
        {
            int f = E[attacker].Faction;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (k >= ObjectCount) continue;
                if (Objects[k].Room != E[attacker].M.Room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(f, Objects[k].Faction) || !ObjectVisibleTo(f, in Objects[k])) continue;
                Vec2 d = Objects[k].Pos - from;
                float len = d.Len;
                // 光束在那个距离上扫过的高度（抬枪就高）与实体差多少：光束的粗细随范围等级放大
                if (len > w.SweepRange * rmul + Rules.Growth.ObjectBodyRadius || Math.Abs(Objects[k].Y + Objects[k].Lift - (fromY + (float)Math.Tan(pitch) * len)) > w.SweepBeamHalf * rmul + Rules.Growth.ObjectBodyRadius * 0.5f) continue;
                if (len > w.SweepPointBlank && (d.X * dir.X + d.Z * dir.Z) / len < w.SweepCos) continue;
                HitObject(k, amount);
            }
        }

        /// <summary>
        /// 玩家自己抬枪瞄准（不是自动俯仰）时，枪口这条线上有没有打得中的敌方实体（真眼、能量站）。有的话这一枪就是冲它去的：
        /// 不再吸附到旁边的身体目标上，让弹道（或光束）照直打过去。
        /// </summary>
        bool AimsAtObject(int attacker, Vec2 dir, float pitch, float range)
        {
            if (blockerCount == 0) return false;
            int f = E[attacker].Faction;
            float cp = (float)Math.Cos(pitch), y0 = E[attacker].M.Y + Rules.SightHeight;
            Vec2 a = E[attacker].M.Pos, b = a + dir * (range * cp);
            float yb = y0 + (float)Math.Sin(pitch) * range;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == E[attacker].M.Room && (Objects[k].Flags & ObjFlags.Hittable) != 0 && Rules.IsHostile(f, Objects[k].Faction) && ObjectVisibleTo(f, in Objects[k])
                    && SegSphere(a, y0, b, yb, Objects[k].Pos, Objects[k].Y + Objects[k].Lift, Rules.Growth.ObjectBodyRadius)) return true;
            return false;
        }

        /// <summary>范围伤害炸到的实体（真眼、能量站；爆炸不问看不看得见）：球心在爆炸半径加它的身体半径以内。比例伤害按它的护盾上限算。</summary>
        void BlastObjects(int room, int faction, WeaponDef w, float amount, float radius, Vec2 at, float y)
        {
            float reach = radius + Rules.Growth.ObjectBodyRadius;
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                if (Objects[k].Room != room || (Objects[k].Flags & ObjFlags.Hittable) == 0 || !Rules.IsHostile(faction, Objects[k].Faction)) continue;
                float dy = Objects[k].Y + Objects[k].Lift - y;
                if (Vec2.DistSq(at, Objects[k].Pos) + dy * dy > reach * reach) continue;
                HitObject(k, w.MaxShieldFraction > 0f ? Objects[k].MaxHp * w.MaxShieldFraction : amount);
            }
        }

        /// <summary>这一刻会影响玩家移动的实体（物理掩体、引力雷），给玩家的运动用；没有时为空。</summary>
        public readonly MotorField Field = new MotorField();
        Vec3[][] bodyLast; int[] bodyLastTick;   // 每只首领身上的柱子上一个 tick 在哪（带着站在上面的走，ARC-R514）
        void BuildField()
        {
            Field.Clear();
            for (int k = 0; k < BossCount; k++)   // 巨大化首领身上的方块（ARC-R497）
            {
                int b = BossAt(k);
                if (b < 0 || !E[b].Alive || !E[b].Deployed || Rules.Units[E[b].Unit].Body == null) continue;
                var vols = VolumesOf(b);
                if (bodyLast == null || bodyLast.Length != Count) { bodyLast = new Vec3[Count][]; bodyLastTick = new int[Count]; }
                bool known = bodyLast[b] != null && bodyLast[b].Length == vols.Length && bodyLastTick[b] == Tick - 1;   // 上一个 tick 也摆过：才算得出这一个 tick 挪了多少
                if (bodyLast[b] == null || bodyLast[b].Length != vols.Length) bodyLast[b] = new Vec3[vols.Length];
                bodyLastTick[b] = Tick;
                Field.AddBody(vols, E[b].M.Pos, E[b].M.Y, E[b].M.Facing, E[b].M.Room, E[b].Faction, b, bodyLast[b], known);
            }
            if (RogMain == null) return;
            for (int k = 0; k < ObjectCount; k++)
                Field.Add(new Obstacle { Kind = Objects[k].Kind, Flags = Objects[k].Flags, Faction = Objects[k].Faction, Room = Objects[k].Room, Pos = Objects[k].Pos, Facing = Objects[k].Facing, Width = Objects[k].Width, Arc = Objects[k].Arc, Body = Objects[k].Body, Gravity = Objects[k].Gravity, Y = Objects[k].Y, Lift = Objects[k].Lift, Top = ObjectShape.TopOf(Rules, Objects[k].Kind, Objects[k].Y, Objects[k].Body) });
        }

        /// <summary>机器人、怪物这一步（from → 现在的位置）有没有撞上物理掩体：撞上就退回原处。玩家的移动走 MotorField.Apply（客户端预测用同一段）。</summary>
        void SolidBlocksMove(int i, Vec2 from)
        {
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != E[i].M.Room || (Objects[k].Flags & ObjFlags.Solid) == 0 || !Stops(in Objects[k], E[i].Faction)) continue;
                if (Crosses(in Objects[k], from, E[i].M.Pos) || (Objects[k].Body > 0f && Vec2.DistSq(E[i].M.Pos, Objects[k].Pos) < Objects[k].Body * Objects[k].Body)) { E[i].M.Pos = from; return; }
            }
        }

        // ------------------------------------------------------------------ 能量站的增益落在玩家身上的那几条规则
        /// <summary>每个 tick：增益刚结束的玩家——带“续杯”（A4）的可以再次领取还在场的站（R021.1）；增益的特性随之清掉。</summary>
        void StepBuffs()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (BuffTraits[q] == Trait.None || Tick < BuffUntilTick[q] || BuffSaved[q] > 0) continue;
                if ((BuffTraits[q] & Trait.StationRefill) != 0)
                    for (int k = 0; k < ObjectCount; k++) if (Objects[k].Kind == SecondaryKind.Station) Objects[k].Touched &= ~(1u << q);
                BuffTraits[q] = Trait.None;
            }
        }

        /// <summary>
        /// 玩家死亡时：增益期间死亡、带“存酒”（A2）的即时复活（R020.1），剩余的增益时间存起来，等下一次有效命中才继续（R020.2）；
        /// 存着还没继续就又死了：丢失（R020.3）。
        /// </summary>
        void BuffDeath(int player)
        {
            int q = SlotOf[player];
            if (BuffSaved[q] > 0) { BuffSaved[q] = 0; BuffTraits[q] = Trait.None; return; }
            if (Tick >= BuffUntilTick[q] || (BuffTraits[q] & Trait.StationRevive) == 0) return;
            BuffSaved[q] = BuffUntilTick[q] - Tick;
            BuffUntilTick[q] = 0;
            E[player].RespawnTick = Tick + 1;
            CreditSpecial(BuffOwner[q], Trait.StationRevive, 1f);
        }

        /// <summary>玩家打中了敌人：存着的增益从这一刻继续（R020.2）。</summary>
        void BuffOnHit(int player)
        {
            int q = SlotOf[player];
            if (q < 0 || BuffSaved[q] <= 0) return;
            BuffUntilTick[q] = Tick + BuffSaved[q];
            BuffSaved[q] = 0;
        }

        /// <summary>实体 e 这一刻本该恢复、却被禁止了的护盾，记在造成它的效果名下：毒素记在放毒的人的“毒素”上，毒酒记在站主的“毒酒”上。</summary>
        void RegenDenied(int e)
        {
            float max = MaxShieldOf(e);
            if (E[e].Shield >= max) return;
            float would = (E[e].Kind == EntityKind.Player ? max * Rules.Equip.RegenFraction(AttrOf(e, Attr.Regen)) : Rules.Units[E[e].Unit].RegenPerSec) * Dt;
            if (HasStatus(e, StatusKind.Poison)) CreditSpecial(Status[(int)StatusKind.Poison][e].Owner, Trait.SmokePoison, would);
            else if (SlotOf[e] >= 0) CreditSpecial(BuffOwner[SlotOf[e]], Trait.StationPoisonWine, would);
        }

        /// <summary>这个实体此刻禁止自动护盾恢复吗：“毒酒”（B2）的增益期间禁止，“永生之酒”（B4）照常恢复（R021.2、R021.3）。以后的毒素状态也加在这里。</summary>
        bool RegenBlocked(int e)
        {
            if (RogMain == null) return false;
            if (IsDriving(e)) return true;   // 开着车：护盾就是车的血量，不会自己回（ARC-R95）
            if (HasEffect(e, StatusEffect.NoRegen)) return true;
            int q = SlotOf[e];
            if (q < 0 || Tick >= BuffUntilTick[q]) return false;
            return (BuffTraits[q] & Trait.StationPoisonWine) != 0 && (BuffTraits[q] & Trait.StationImmortal) == 0;
        }
    }
}
