// 局内成长：副武器放出来的东西、每个 tick（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ThrowPoint、RemoveObject、CountObjects、TargetObject、HitObject、SmokeRadius、SegCircle、InSmoke、SmokeCuts、SmokeBlocksSight……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 副武器（GDD-03）
        /// <summary>
        /// 从 from（扔的人脚底在 fromY）朝 dir 扔出 dist 远：落在路上最后一处没被挡住的地方。
        /// 方块体按扔的人所在的那一层来看（离地面多高就按多高）：站在方块体搭的地板上扔，不会因为“地面那一层是地板的内部”而扔不出去。
        /// </summary>
        Vec2 ThrowPoint(int room, Vec2 from, float fromY, Vec2 dir, float dist)
        {
            const float step = 0.5f, clear = 0.3f;
            float above = fromY - Terrain.FieldHeight(from.X, from.Z);
            Vec2 at = from;
            for (float d = step; d <= dist + 1e-3f; d += step)
            {
                var p = from + dir * d;
                if (p.X < clear || p.Z < clear || p.X > Rules.ArenaSize - clear || p.Z > Rules.ArenaSize - clear || Terrain.CircleBlocked(room, p.X, p.Z, clear, Terrain.FieldHeight(p.X, p.Z) + above)) break;
                at = p;
            }
            return at;
        }

        public void RemoveObject(int k)
        {
            if (k < 0 || k >= ObjectCount) throw new InvalidOperationException("RemoveObject(" + k + ") with " + ObjectCount + " objects on the field");
            for (int j = k; j < ObjectCount - 1; j++) Objects[j] = Objects[j + 1];
            ObjectCount--;
            CountObjects();
        }

        void CountObjects()
        {
            smokeCount = barrierCount = eyeCount = blockerCount = solidCount = 0;
            for (int k = 0; k < ObjectCount; k++)
            {
                bool solid = (Objects[k].Flags & ObjFlags.Solid) != 0;
                if (solid) solidCount++;
                if (solid || Objects[k].Kind == SecondaryKind.Barrier || (Objects[k].Flags & ObjFlags.Hittable) != 0) blockerCount++;
                if (Objects[k].Kind == SecondaryKind.Smoke) smokeCount++;
                else if (Objects[k].Kind == SecondaryKind.Barrier) barrierCount++;
                else if (Objects[k].Kind == SecondaryKind.Eye) eyeCount++;
            }
        }

        /// <summary>
        /// 实体 i 该打哪个副武器实体：敌方的、有护盾的（屏障、能量站；真眼隐形，没有敌方真眼发现它就看不见，GDD-03-R012.2；三角雷没有护盾）、
        /// 在它的索敌范围里、没被烟挡住的里面最近的一个，并且要比它手上的单位目标 unitTarget 近。没有返回 -1，并清掉它记着的那一个。
        /// </summary>
        int TargetObject(int i, UnitDef def, int unitTarget)
        {
            Vec2 p = E[i].M.Pos;
            float best = def.AggroRange * def.AggroRange;
            if (unitTarget >= 0) best = Math.Min(best, Vec2.DistSq(p, E[unitTarget].M.Pos));
            int found = -1;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Room != E[i].M.Room || (Objects[k].Kind != SecondaryKind.Barrier && Objects[k].Kind != SecondaryKind.Station)) continue;
                if ((Objects[k].Flags & ObjFlags.Indestructible) != 0) continue; // 打不坏的不去打（假设：规则库没有写土著对不可破坏屏障的反应）
                if (!Rules.IsHostile(E[i].Faction, Objects[k].Faction)) continue;
                if (E[i].Posted && (E[i].Homing || PostDistSq(i, Objects[k].Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist || PostDistSq(i, p) > Rules.RobotLeashDist * Rules.RobotLeashDist)) continue; // 守卫：追踪距离之外的实体不去打
                float d = Vec2.DistSq(p, Objects[k].Pos);
                if (d >= best || (smokeCount > 0 && SmokeHides(E[i].Faction, E[i].M.Room, p, Objects[k].Pos))) continue;
                best = d; found = k;
            }
            E[i].ObjTarget = found >= 0 ? Objects[found].Id : 0;
            return found;
        }

        /// <summary>副武器实体挨了一下：护盾打空就消失。</summary>
        void HitObject(int k, float damage)
        {
            if ((Objects[k].Flags & ObjFlags.Indestructible) != 0) return;
            Objects[k].Hp -= damage;
            if (Objects[k].Hp > 0f) return;
            var o = Objects[k];
            RemoveObject(k);
            foreach (var a in aspectSets[o.AspectSet]) a.Destroyed(this, in o);
        }

        /// <summary>一团烟此刻散到多大。</summary>
        public float SmokeRadius(in FieldObject o)
        {
            if (Tick >= o.ArmTick) return o.Radius;
            return o.Radius * (Tick - o.BornTick + 1) / (float)(o.ArmTick - o.BornTick + 1);
        }

        static bool SegCircle(Vec2 a, Vec2 b, Vec2 c, float r)
        {
            Vec2 ab = b - a, ac = c - a;
            float l2 = ab.LenSq, t = l2 > 1e-8f ? Vec2.Dot(ac, ab) / l2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Vec2.DistSq(a + ab * t, c) <= r * r;
        }

        /// <summary>
        /// 烟挡不挡得住 faction 一方从 from 看 to（GDD-03-R009.1：遮挡普通视野，不分敌我）：视线穿过一团烟就看不见；
        /// 贴到 SeeDist 以内看得见；to 在 faction 一方的真眼侦测范围里也看得见（R009.3）。机器人、怪物、外墙武器索敌时用它。
        /// </summary>
        /// <summary>有没有需要让攻击停下来看一看的东西：挡攻击的实体、打得中的实体，或者附着在谁身上的真眼。没有的时候弹道不必逐个去查。</summary>
        bool AnyStoppers { get { return blockerCount > 0 || statusActive[(int)StatusKind.EyeTag] > 0; } }

        /// <summary>
        /// 位置 p 在不在这团烟里：在它此刻散到的范围内，而且从烟的中心到 p 没有被屏障隔开（屏障阻挡烟雾扩散，GDD-03-R016.3；谁的屏障都挡）。
        /// 凡是问“在不在烟里”的地方都用它。
        /// </summary>
        public bool InSmoke(in FieldObject smoke, Vec2 p)
        {
            float r = SmokeRadius(in smoke);
            if (Vec2.DistSq(p, smoke.Pos) > r * r) return false;
            if (barrierCount == 0) return true;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == smoke.Room && Objects[k].Kind == SecondaryKind.Barrier && BarrierShape.Crossed(Objects[k].Pos, Objects[k].Facing, Objects[k].Width, Objects[k].Arc, Rules.Growth.Barrier, smoke.Pos, p)) return false;
            return true;
        }

        /// <summary>视线 from→to 有没有穿过这团烟：线段上离烟的中心最近的那一点在烟里（被屏障隔开、烟没有散到的那一边不算）。</summary>
        bool SmokeCuts(in FieldObject smoke, Vec2 from, Vec2 to)
        {
            Vec2 d = to - from;
            float len2 = d.LenSq, t = len2 > 1e-6f ? ((smoke.Pos.X - from.X) * d.X + (smoke.Pos.Z - from.Z) * d.Z) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return InSmoke(in smoke, from + d * t);
        }

        /// <summary>room 号房间里 from 看 to 是不是被烟挡着（faction 一方的眼光）。烟只挡视线，不挡子弹和刀：看不见的地方照样打得到。</summary>
        public bool SmokeBlocksSight(int faction, int room, Vec2 from, Vec2 to) { return smokeCount > 0 && SmokeHides(faction, room, from, to); }

        bool SmokeHides(int faction, int room, Vec2 from, Vec2 to)
        {
            var sm = Rules.Growth.Smoke;
            if (Vec2.DistSq(from, to) <= sm.SeeDist * sm.SeeDist) return false;
            bool hidden = false;
            for (int k = 0; k < ObjectCount && !hidden; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Smoke && SmokeCuts(in Objects[k], from, to)) hidden = true;
            if (!hidden) return false;
            for (int k = 0; k < ObjectCount; k++)
                if (Objects[k].Room == room && Objects[k].Kind == SecondaryKind.Eye && faction >= 0 && !Rules.IsHostile(faction, Objects[k].Faction) && Vec2.DistSq(Objects[k].Pos, to) <= Objects[k].Radius * Objects[k].Radius) return false;
            return true;
        }

        /// <summary>真眼给它那一方提供视野（GDD-03-R012）；带追踪等级的真眼给范围内的敌人打上标记，离开范围后一段时间内仍看得见（R012.3）。在 UpdateVisibility 的末尾调。</summary>
        void EyeVisibility()
        {
            if (eyeCount == 0 && !anyMarks) return;
            var eye = Rules.Growth.Eye;
            int f = Rules.Pve.Defenders;
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Kind != SecondaryKind.Eye) continue;
                float r2 = Objects[k].Radius * Objects[k].Radius;
                var vis = Vis[Objects[k].Faction];
                int mark = Objects[k].LvTrack > 0 ? Tick + Ticks(GrowthRules.Stepped(Objects[k].LvTrack, Rules.Growth.SecMax, 0f, eye.MarkMinSec, eye.MarkMaxSec)) : 0;
                for (int t = 0; t < Count; t++)
                {
                    if (cellOf[t] < 0 || E[t].M.Room != Objects[k].Room || Vec2.DistSq(Objects[k].Pos, E[t].M.Pos) > r2) continue;
                    vis[t] = true;
                    if (mark > 0 && Objects[k].Faction == f && Rules.IsHostile(f, E[t].Faction)) { markUntil[t] = mark; anyMarks = true; }
                }
            }
            if (!anyMarks) return;
            anyMarks = false; // （下面重新数）
            for (int t = 0; t < Count; t++)
            {
                if (markUntil[t] <= Tick) continue;
                if (cellOf[t] < 0) { markUntil[t] = 0; continue; }
                Vis[f][t] = true; anyMarks = true;
            }
        }

        // ------------------------------------------------------------------ 每个 tick
        void StepGrowth()
        {
            var g = Rules.Growth;
            if (lateBlasts.Count > 0) StepCross();
            // 充能
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                if (SecKind[q] < 0 || SecReadyTick[q] == 0 || Tick < SecReadyTick[q]) continue;
                var kind = (SecondaryKind)SecKind[q];
                SecCharges[q]++;
                SecReadyTick[q] = SecCharges[q] < SecCapacity(q) ? Tick + Ticks(SecChargeSec(q)) : 0;
            }
            StepBuffs();
            StepWearers();
            StepObjects();
            StepStatuses();
            // 地上的元素：过期的消失；走到跟前、那一种还没带着的玩家捡起来
            float pr2 = g.PickupRadius * g.PickupRadius;
            for (int k = PickupCount - 1; k >= 0; k--)
            {
                bool gone = Tick >= Pickups[k].DieTick;
                int holder = Pickups[k].HolderPlus1 - 1;
                if (holder >= 0 && (!E[SlotEntity[holder]].Alive || E[SlotEntity[holder]].M.Room != Pickups[k].Room || Vec2.DistSq(E[SlotEntity[holder]].M.Pos, Pickups[k].Pos) > pr2)) Pickups[k].HolderPlus1 = 0; // 扔的人走开了：之后他也可以再捡
                for (int q = 0; q < SlotEntity.Length && !gone; q++)
                {
                    int p = SlotEntity[q];
                    if (q == Pickups[k].HolderPlus1 - 1 || !PickupOpenTo(k, q)) continue;
                    if (!E[p].Alive || !E[p].Deployed || E[p].M.Room != Pickups[k].Room || Vec2.DistSq(E[p].M.Pos, Pickups[k].Pos) > pr2) continue;
                    if (Pickups[k].IsMaterial)
                    {
                        // 素材：归捡的人（EQP-65）；背包放不下的留在地上
                        // 每种每 99 份占一格（EQP-67）：放得下多少捡多少，剩下的留在地上
                        int m = Pickups[k].Material;
                        int take = Math.Min(Pickups[k].Count, MaterialRoom(q, m));
                        if (take <= 0) { RefusePickup(q, p, Pickups[k].Dim); continue; }
                        MaterialsOf[q][m] += take; BagSerial[q]++;
                        Emit(MatchEventType.LootTaken, p, Pickups[k].Dim, Pickups[k].Pos, take);
                        if (take < Pickups[k].Count) { Pickups[k].Count -= (byte)take; RefusePickup(q, p, Pickups[k].Dim); continue; }
                        gone = true;
                        break;
                    }
                    if (Pickups[k].Dim == Pickup.Coins)
                    {
                        // 一堆钱（ARC-R345）：经过就捡，不占背包
                        CoinsOf[q] += Pickups[k].Item; gone = true;
                        Emit(MatchEventType.LootTaken, p, Pickup.Coins, Pickups[k].Pos, Pickups[k].Item);
                        break;
                    }
                    if (Pickups[k].Dim == Pickup.Gear)
                    {
                        if (PackUsed(q) >= Rules.Equip.PackSlots || Bag[q].Total + Pack[q].Total >= EquipRules.OwnedMax) { RefusePickup(q, p, Pickup.Gear); continue; }   // 背包满了，或者装备库到了上限
                        Pack[q][Pickups[k].Item]++; BagSerial[q]++; gone = true;
                        Emit(MatchEventType.LootTaken, p, Pickup.Gear, Pickups[k].Pos, Pickups[k].Item);
                        break;
                    }
                    if (Pickups[k].Dim == Pickup.FlaskCharge)
                    {
                        // 血瓶的充能：走过去就加一次；满了的人捡不起来，留给别人
                        if (E[p].M.FlaskCharges >= g.Flask.Charges) continue;
                        E[p].M.FlaskCharges++; gone = true;
                        Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                        continue;
                    }
                    if (Carry[q][Pickups[k].Dim]) continue;
                    if (PackUsed(q) >= Rules.Equip.PackSlots) { RefusePickup(q, p, Pickups[k].Dim); continue; } // 元素也占背包的一格（EQP-67）
                    Carry[q][Pickups[k].Dim] = true; BagSerial[q]++; gone = true;
                    Emit(MatchEventType.ElementTaken, p, Pickups[k].Dim, Pickups[k].Pos);
                    if (Pickups[k].SidePlus1 != 0)
                    {
                        // 只归一方的元素（TPL-R85）：这个人捡过了；这一方在场的人都捡过了才消失
                        Pickups[k].Taken |= 1u << q;
                        for (int o = 0; o < SlotEntity.Length && gone; o++) if (E[SlotEntity[o]].Deployed && PickupOpenTo(k, o)) gone = false;
                    }
                }
                if (gone) Pickups[k] = Pickups[--PickupCount];
            }
        }
    }
}
