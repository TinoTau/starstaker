// 副武器：换装、精英与首领的副武器、使用、每个 tick 场上的东西（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Equip、DropSecondaryEffects、GiveNpcSecondary、NpcSecondary、UseSecondary、StepWearers、StepObjects、PullHostiles
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 换装
        /// <summary>
        /// 给一名玩家换上副武器 secondary（-1 为不带）与它的 A 套 setA 件、B 套 setB 件。切换之前的套装增益随切换消失，副武器的实体也直接消失
        /// （EQP-58，用户 2026-12-10：“切换之前的套装增益随着切换消失，副武器实体也直接消失”；取代 GDD-05-R009.2、R009.3 的“增益与毒素保留”）；
        /// 新的副武器充能是满的（假设：规则库没写换上之后的充能）。
        /// “只能在堡垒里换”（GDD-05-R008）由调用它的一层管，这里不管；目前只有测试与自动对局在开局时调它，客户端还没有换装的操作。
        /// </summary>
        public void Equip(int player, int secondary, int setA, int setB)
        {
            int q = SlotOf[player];
            if (RogMain == null || q < 0) throw new InvalidOperationException("Equip needs a player in a match with the growth line on");
            if (secondary < -1 || secondary > (int)SecondaryKind.Station) throw new ArgumentException("secondary " + secondary + " is not -1 (none) or one of 0 to " + (int)SecondaryKind.Station);
            Trait traits = secondary >= 0 ? Rules.Growth.TraitsFor((SecondaryKind)secondary, setA, setB) : Trait.None;
            RequireImplemented(traits);
            DropSecondaryEffects(player);
            SecKind[q] = secondary; SecTraits[q] = traits;
            SecCharges[q] = secondary >= 0 ? SecCapacity(q) : 0; SecReadyTick[q] = 0;
        }

        /// <summary>
        /// 这名玩家的副武器与套装留在场上的东西全部消失（EQP-58）：他放的实体（雷、烟、眼、屏障、能量站），和由他而起、还挂在任何单位身上的状态
        /// （毒素、附着的子眼、迷彩：`StatusDef.FromSecondary`，且记着“释放者是他”的）。主武器肉鸽效果留下的状态（缩小、死斗、标靶）不动。
        /// </summary>
        void DropSecondaryEffects(int player)
        {
            for (int k = ObjectCount - 1; k >= 0; k--)
                if (k < ObjectCount && Objects[k].Owner == player) RemoveObject(k);
            if (Status == null) return;
            for (int kind = 0; kind < Status.Length; kind++)
            {
                if (statusActive[kind] == 0 || !Rules.Growth.Statuses[kind].FromSecondary) continue;
                for (int e = 0; e < Count; e++) if (Status[kind][e].UntilTick != 0 && Status[kind][e].Owner == player) ClearStatus(e, (StatusKind)kind);
            }
        }

        // ------------------------------------------------------------------ 精英与首领的副武器（PVE-107、EQP-09）
        static readonly int[][] NpcSetChoices = { new[] { 0, 0 }, new[] { 2, 0 }, new[] { 4, 0 }, new[] { 0, 2 }, new[] { 0, 4 }, new[] { 2, 2 }, new[] { 2, 4 }, new[] { 4, 2 } };
        static readonly SecondaryKind[] NpcSecChoices = { SecondaryKind.Mine, SecondaryKind.Smoke, SecondaryKind.Eye, SecondaryKind.Barrier }; // 真眼加回来了（用户 2026-12-11“精英真眼加回去”，取代 PVE-112 的“先移除”）；能量站的增益是给玩家席位的，土著还用不了

        /// <summary>
        /// 精英或首领登场时：到了带副武器的文明等级，就随机带一种副武器和一组随机的套装件数（搭配这种副武器）。小怪不带。
        /// </summary>
        void GiveNpcSecondary(int e)
        {
            NpcSecKind[e] = -1; NpcSecTraits[e] = Trait.None; NpcSecReadyTick[e] = 0;
            OverheadReadyTick[e][0] = OverheadReadyTick[e][1] = 0;
            var p = Rules.Pve;
            if (RogMain == null || p.CivLevel < p.NpcSecondaryFromCiv) return;
            if (E[e].Unit != p.NativeElite && !p.IsBoss(E[e].Unit)) return;
            var kind = NpcSecChoices[growthRng.Range(0, NpcSecChoices.Length)];
            var set = NpcSetChoices[growthRng.Range(0, NpcSetChoices.Length)];
            NpcSecKind[e] = (sbyte)kind; NpcSecTraits[e] = Rules.Growth.TraitsFor(kind, set[0], set[1]);
            npcSecCount++;
        }

        /// <summary>带副武器的精英、首领：手上有目标、副武器充好了、时机合适就用（时机与代打玩家相同）；有等着遥控的雷、炸得到人就引爆。</summary>
        void NpcSecondary(int i, int target)
        {
            var g = Rules.Growth; var p = Rules.Pve;
            var kind = (SecondaryKind)NpcSecKind[i];
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Owner != i || (Objects[k].Flags & ObjFlags.Remote) == 0) continue;
                if ((Objects[k].Flags & ObjFlags.NoBlast) == 0 && NearestHostile(Objects[k].Room, Objects[k].Pos, Objects[k].Radius, E[i].Faction, -1) >= 0) Objects[k].DieTick = Tick;
                return; // 遥控的还在场：不扔新的
            }
            if (Tick < NpcSecReadyTick[i] || E[i].M.StaggerLeft > 0) return;
            Vec2 to = E[target].M.Pos - E[i].M.Pos;
            float dist = to.Len;
            bool use;
            switch (kind)
            {
                case SecondaryKind.Mine: use = dist <= g.Mine.ThrowDist + Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius; break;
                case SecondaryKind.Smoke: use = dist <= g.Smoke.ThrowDist + g.Smoke.Radius; break;
                case SecondaryKind.Barrier: use = dist <= p.NpcBarrierWithin; break;
                default: use = true; break;
            }
            if (!use) return;
            int lv = Math.Min(g.SecMax, p.NativeRog);
            var o = new FieldObject { Kind = kind, Owner = i, Faction = E[i].Faction, Room = E[i].M.Room, Facing = dist > 0.01f ? (float)Math.Atan2(to.Z, to.X) : E[i].M.Facing, BornTick = Tick, DieTick = int.MaxValue, LvRange = (byte)lv, LvSpeed = (byte)lv, LvTrack = (byte)lv };
            AddObject(o, Thrown(NpcSecTraits[i]), true);
            NpcSecReadyTick[i] = Tick + Ticks(g.ChargeSec(kind)); // 一次充能，用了就重新充
            Emit(MatchEventType.SecondaryUsed, i, (int)kind, Objects[ObjectCount - 1].Pos);
        }

        // ------------------------------------------------------------------ 使用副武器
        void UseSecondary(int i)
        {
            int q = SlotOf[i];
            var g = Rules.Growth;
            if (Ended || SecKind[q] < 0 || Tick < secLockTick[q] || E[i].M.StaggerLeft > 0 || E[i].M.SafeLeft > 0 || Sheltered(i) || (CageBystander(i) && !InTrial(i))) return;   // 空间站：笼子外面不能用副武器（全站是安全区，STN-R16）；试验区里能用（TPL-R147：在里面试毕业装的战术）
            // 场上有自己的、等着遥控的实体：这一下是引爆它（GDD-03-R006.4），不扔新的
            for (int k = 0; k < ObjectCount; k++)
            {
                if (Objects[k].Owner != i || (Objects[k].Flags & ObjFlags.Remote) == 0) continue;
                Objects[k].DieTick = Tick;
                secLockTick[q] = Tick + Ticks(g.SecondaryLockSec);
                CreditSpecial(i, Trait.MineRemote, 1f);
                return;
            }
            if (SecCharges[q] <= 0) return;
            var kind = (SecondaryKind)SecKind[q];
            var o = new FieldObject
            {
                Kind = kind, Owner = i, Faction = E[i].Faction, Room = E[i].M.Room, Facing = E[i].M.Facing, BornTick = Tick, DieTick = int.MaxValue,
                LvRange = (byte)SecLevel(i, Rog.Range), LvSpeed = (byte)SecLevel(i, Rog.Speed), LvTrack = (byte)SecLevel(i, Rog.Track),
            };
            AddObject(o, Thrown(SecTraits[q]), true);
            SecCharges[q]--; SecondaryUses[q]++;
            if (SecReadyTick[q] == 0) SecReadyTick[q] = Tick + Ticks(SecChargeSec(q)); // 串行充能，释放即开始恢复（GDD-03-R002.1）
            secLockTick[q] = Tick + Ticks(g.SecondaryLockSec);
            Emit(MatchEventType.SecondaryUsed, i, (int)kind, Objects[ObjectCount - 1].Pos);
        }

        // ------------------------------------------------------------------ 每个 tick：场上的实体
        /// <summary>每个 tick：穿着套装、在场的玩家，他身上各个效果的 Wearer。</summary>
        void StepWearers()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int p = SlotEntity[q];
                if (SecKind[q] < 0 || SecTraits[q] == Trait.None || !E[p].Alive || !E[p].Deployed) continue;
                var aspects = aspectSets[AspectSetOf((SecondaryKind)SecKind[q], SecTraits[q])];
                for (int a = 1; a < aspects.Length; a++) aspects[a].Wearer(this, p);
            }
            if (npcSecCount == 0) return;
            for (int e = 0; e < Count; e++)
            {
                if (NpcSecKind[e] < 0 || NpcSecTraits[e] == Trait.None || !E[e].Alive || !E[e].Deployed) continue;
                var aspects = aspectSets[AspectSetOf((SecondaryKind)NpcSecKind[e], NpcSecTraits[e])];
                for (int a = 1; a < aspects.Length; a++) aspects[a].Wearer(this, e);
            }
        }

        void StepObjects()
        {
            for (int k = ObjectCount - 1; k >= 0; k--)
            {
                // 上一个实体结束时（三角雷爆炸）可能连带打掉了别的实体，场上的个数变少了：越过去，不去碰已经不在的位置
                if (k >= ObjectCount) continue;
                var aspects = aspectSets[Objects[k].AspectSet];
                bool removed = false;
                if (Objects[k].CarrierPlus1 > 0)
                {
                    // 跟着一个实体走的（跟随的屏障、头顶的真眼）：挪到它身前；它不在了，标了 WithCarrier 的跟着消失，别的留在原地
                    int c = Objects[k].CarrierPlus1 - 1;
                    if (E[c].Alive && E[c].Deployed)
                    {
                        Objects[k].Room = E[c].M.Room; Objects[k].Facing = E[c].M.Facing;
                        Objects[k].Pos = E[c].M.Pos + Dir(Objects[k].Facing) * Objects[k].Ahead;
                        Objects[k].Y = Objects[k].Lift > 0f && Objects[k].Ahead == 0f ? E[c].M.Y : Terrain.FieldHeight(Objects[k].Pos.X, Objects[k].Pos.Z); // 浮在头顶的跟着主人的高度（跳、飞）
                    }
                    else if ((Objects[k].Flags & ObjFlags.WithCarrier) != 0) { RemoveObject(k); continue; }
                }
                for (int a = 0; a < aspects.Length && !removed; a++) removed = aspects[a].Tick(this, k);
                if (removed || Tick < Objects[k].DieTick) continue;
                var o = Objects[k];
                RemoveObject(k);
                for (int a = 0; a < aspects.Length; a++) aspects[a].End(this, in o);
            }
        }

        /// <summary>引力（三角雷 B2）：范围内的敌对机器人、怪物每个 tick 被拉近一点；挤不动的（首领）不受影响。玩家被吸引走 MotorField.Apply（客户端预测用同一段）。</summary>
        void PullHostiles(in FieldObject o)
        {
            float pull = Rules.Growth.SetNumbers.GravityPull * Dt, r2 = o.Gravity * o.Gravity;
            for (int j = 0; j < Count; j++)
            {
                // 守卫（ARC-R118，用户 2026-12-12 15:43：“小怪精英守卫被拉得最远，首领守卫拉得近”）：挤不动的首领当守卫时也拉得动，只是拉不远
                if (!Body(j) || E[j].M.Room != o.Room || E[j].Kind == EntityKind.Player || !Rules.IsHostile(o.Faction, E[j].Faction) || (Rules.Units[E[j].Unit].Immovable && !E[j].Posted)) continue;
                Vec2 d = o.Pos - E[j].M.Pos;
                float d2 = d.LenSq;
                if (d2 > r2 || d2 < 0.25f) continue;
                if (E[j].Posted)
                {
                    E[j].PulledTick = Tick;
                    // 拉到离岗位最远多远：这一步会让它超出去，就不拉了
                    float limit = Rules.Units[E[j].Unit].Immovable ? Rules.Inner.GuardPullNear : Rules.Inner.GuardPullFar;
                    Vec2 next = E[j].M.Pos + d * (pull / (float)Math.Sqrt(d2));
                    if (PostDistSq(j, next) > limit * limit && PostDistSq(j, next) > PostDistSq(j, E[j].M.Pos)) continue;
                }
                TryNudge(j, d * (pull / (float)Math.Sqrt(d2)), Rules.Units[E[j].Unit].Radius);
                CreditSpecial(o.Owner, Trait.MineStealth, Dt);
            }
        }
    }
}
