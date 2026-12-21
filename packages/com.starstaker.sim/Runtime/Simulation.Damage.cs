// 伤害管线与死亡。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 伤害管线（TDD-05 A4）
        public void Damage(int source, int sourceFaction, int target, WeaponDef w) { Damage(source, sourceFaction, target, w, w.Damage, 0, 0); }

        /// <summary>出手即结算的攻击（近战、激光、机器人与怪物的近战）：出手者的高度分带取此刻的。</summary>
        public void Damage(int source, int sourceFaction, int target, WeaponDef w, float amount, uint shotSeq, int projId)
        {
            Damage(source, sourceFaction, BandOf(source), target, w, amount, shotSeq, projId, -1);
        }

        /// <summary>活着、在场、有身体的实体：瞄准、近战、横扫、爆炸只对它们判定。建筑没有身体（它的墙在地形里），打它走 Terrain.FortBuildingHit、NearestSiegeBuilding。</summary>
        /// 人在内部世界里时留在外面的身体不算（ARC-R214：半透明，无法被攻击）。
        bool Body(int j) { return E[j].Alive && E[j].Deployed && E[j].Kind != EntityKind.Structure && !Untouchable(j); }
        /// <summary>room 里与 faction 敌对的、有身体的实体：范围伤害（锯齿、火箭撞人、落地砸、风扇……）找目标都先问这一句。</summary>
        bool HostileBody(int j, int room, int faction) { return Body(j) && E[j].M.Room == room && Rules.IsHostile(faction, E[j].Faction); }
        /// <summary>活着、在场、在 room 里：“附近有没有某类单位”的那些查询（门、感应器、磁铁……）都先问这一句，再各看各的条件。</summary>
        bool Present(int j, int room) { return E[j].Alive && E[j].Deployed && E[j].M.Room == room; }

        /// <summary>范围攻击与机器人、怪物的近战记到目标的哪个部位（HitGeometry.NearestPart）；目标没有部位返回 -1。</summary>
        int PartNear(int target, Vec2 p, float y)
        {
            if (Parts[target] == null) return -1;
            return HitGeometry.NearestPart(VolumesOf(target), E[target].M.Pos, E[target].M.Y, E[target].M.Facing, p, y, Rules.Pve.PartHitSlack);
        }

        /// <summary>实体 i 身上所有已经生效的部位效果里，种类为 effect 的倍率连乘；没有部位的单位是 1。</summary>
        float PartMul(int i, PartEffect effect)
        {
            var st = Parts[i];
            if (st == null) return effect == PartEffect.SpeedMul ? StatusSpeedMul(i) : 1f;
            var defs = Rules.Units[E[i].Unit].Parts;
            float m = 1f;
            for (int k = 0; k < st.Length; k++)
            {
                if (st[k].Stage >= PartState.Broken && defs[k].BreakEffect == effect) m *= defs[k].BreakValue;
            }
            return effect == PartEffect.SpeedMul ? m * StatusSpeedMul(i) : m;
        }

        /// <summary>
        /// 一笔已经结算的伤害记到部位上（PVE-17 至 20、26）：完好的部位累计“破坏”，任何武器都算；已破坏、可断裂的部位累计“断裂”，只有能断裂的武器算（WeaponDef.Severs）。
        /// 部位的累计与总血量分开；跨过门槛时发事件、掉材料、让部位效果生效。
        /// </summary>
        void HitPart(int source, int target, int part, float amount, WeaponDef w)
        {
            var def = Rules.Units[E[target].Unit];
            var pd = def.Parts[part];
            bool severed;
            if (pd.TripFraction > 0f) TripLeg(source, target, part, amount, pd);   // 腿：累计到门槛就倒地（ARC-R473），与破坏是两本账
            if (Parts[target][part].Stage == PartState.Intact)
            {
                Parts[target][part].BreakDamage += amount;
                if (Parts[target][part].BreakDamage < PartBreakAt(target, part)) return;
                Parts[target][part].Stage = PartState.Broken; severed = false;
            }
            else if (Parts[target][part].Stage == PartState.Broken && pd.SeverFraction > 0f && w.Severs)
            {
                Parts[target][part].SeverDamage += amount * w.SeverMul;
                if (Parts[target][part].SeverDamage < PartSeverAt(target, part)) return;
                Parts[target][part].Stage = PartState.Severed; severed = true;
            }
            else return;
            int material = severed ? pd.SeverMaterial : pd.BreakMaterial;
            if (severed) PartsSevered++; else PartsBroken++;
            if (Events != null)
            {
                Vec2 c; float cy, cr;
                PartCentreOf(target, part, out c, out cy, out cr);
                var e = new MatchEvent { Tick = Tick, Type = severed ? MatchEventType.PartSevered : MatchEventType.PartBroken, A = source, B = target, C = part, D = material < 0 ? 255 : material, X = c.X, Z = c.Z };
                Events.OnEvent(in e);
                if (material >= 0) { e.Type = MatchEventType.MaterialDrop; e.C = material; e.D = part; Events.OnEvent(in e); }
            }
            if (material >= 0 && Pickups != null)
            {
                // 部位掉的素材也是落在地上的实物（PVE-128），落在那个部位的位置
                Vec2 pc; float pcy, pcr;
                PartCentreOf(target, part, out pc, out pcy, out pcr);
                DropMaterialAt(E[target].M.Room, pc, material);
            }
            if (!severed && pd.BreakEffect == PartEffect.Stagger) Stagger(source, target, pd.BreakValue);
        }
        public int PartsBroken, PartsSevered; // 开局以来破坏、断裂了多少个部位（结算与测试读）

        /// <summary>
        /// 实体此刻在哪个高度分带（Terrain.Band：0 不在任何一带，1 低处，2 高处）。飞行中的玩家、会飞的机器人与怪物不在任何一带（WLD-80：飞行单位不受限）。
        /// </summary>
        public int BandOf(int e)
        {
            if (e < 0) return 0;
            if (E[e].Kind == EntityKind.Player ? E[e].M.Hover : Rules.Units[E[e].Unit].FlyHeight > 0f) return 0;
            return Terrain.Band(E[e].M.Y);
        }

        /// <summary>所有伤害的唯一入口。sourceBand：出手那一刻出手者的高度分带（弹道把它带在身上）。</summary>
        public void Damage(int source, int sourceFaction, int sourceBand, int target, WeaponDef w, float amount, uint shotSeq, int projId)
        {
            Damage(source, sourceFaction, sourceBand, target, w, amount, shotSeq, projId, -1);
        }

        /// <summary>同上，part 是这一击打中的部位（目标单位定义里的序号；-1 为没有打在部位上，只扣总血量）。</summary>
        public void Damage(int source, int sourceFaction, int sourceBand, int target, WeaponDef w, float amount, uint shotSeq, int projId, int part)
        {
            lastDamageHit = false;
            if (!E[target].Alive) return;
            if (Covering(target)) return;      // 用修理包原地修理中、决战里当掩体的自有机器人：不受伤害（Pve.Roster.cs）
            if (Untouchable(target)) return;   // 人在内部世界里（外面的身体，ARC-R214）、躲在指挥室里（ARC-R372）：什么伤害都不算
            if (MatchOver) return;   // 分出胜负之后不再有伤害（SQD-12）：结算画面出来以后场上不再死人
            if (TrialFirst >= 0 && TrialBlocks(source, target)) return;   // 空间站试验区：只有站在试验区里的人和里面的对手互相打得到
            if (Rules.PlayersUnhurtForTest && E[target].Kind == EntityKind.Player) { EmitHit(source, target, shotSeq, projId, HitVerdict.SafeZone, 0f); return; }   // 测试开关：玩家不受伤害、照样能出手
            if (E[target].GrowTick > 0) { GrowHit(source, target); EmitHit(source, target, shotSeq, projId, HitVerdict.SafeZone, 0f); return; }   // 变身读条：无敌，玩家的命中只算次数（ARC-R475）
            // 机器人出手：按打的是建筑还是别的乘一个倍率（Pve.RobotVsBuildingMul、RobotVsUnitMul；所有机器人、所有武器同一个数）
            if (source >= 0 && E[source].Kind == EntityKind.Robot) amount *= E[target].Kind == EntityKind.Structure ? Rules.Pve.RobotVsBuildingMul : Rules.Pve.RobotVsUnitMul;
            var c = new DamageCtx { Source = source, SourceFaction = sourceFaction, SourceBand = sourceBand, Target = target, Amount = amount, Class = w.Class, Flags = w.Flags, Part = part };
            for (int s = 0; s < DamageStages.Length; s++)
            {
                DamageStages[s].Apply(this, ref c);
                if (c.Cancelled)
                {
                    if (s > 0) EmitHit(source, target, shotSeq, projId, c.Verdict, 0f); // 被无敌挡下的攻击也要通知（用于判定一致率）
                    return;
                }
            }
            if (c.Amount <= 0f) return;
            if (RogMain != null && source >= 0 && SlotOf[source] >= 0) c.Amount = CrossRamp(source, target, c.Amount, w);
            E[target].Shield -= c.Amount;
            // 守方的建筑挨了对方玩家一方的打（产区 PvP）：记下哪一栋、从哪打来的——守方没有目标时往那里去（WorldView.WallAlarm；土著拆墙在 NativeAdvance 里记）
            if (E[target].Kind == EntityKind.Structure && sourceFaction >= 0 && sourceFaction < Rules.Factions.Length && E[target].Faction == Rules.Pve.Defenders && Rules.IsHostile(sourceFaction, E[target].Faction))
            { int b = target - octFirst; BuildingHitTick[b] = Tick; BuildingHitAt[b] = source >= 0 ? E[source].M.Pos : E[target].M.Pos; }
            if (tallyOn) dmgTally += c.Amount;
            lastDamageHit = true;
            if (IsTrialDummy(target)) TrialProvoke(target, source);   // 被打到的那一台才开始追打（TPL-R160）
            if (RogMain != null && source >= 0)
            {
                if (statusActive[(int)StatusKind.Duel] > 0) DuelRefresh(source);
                if (SlotOf[source] >= 0) SixHit(source, target, c.Amount, w);
            }
            if (creditTraits != Trait.None) CreditEach(creditOwner, creditTraits, 1, c.Amount);
            StatusOnHit(target);
            if (RogMain != null && source >= 0 && E[source].Kind == EntityKind.Player)
            {
                if (w.Class == DamageClass.Melee) Lifesteal(source, c.Amount);
                BuffOnHit(source);
            }
            else if (RogMain != null && source >= 0 && w.Class == DamageClass.Melee && E[source].Kind == EntityKind.Monster) Lifesteal(source, c.Amount); // 土著近战的追踪同样是吸能（PVE-110）
            EmitHit(source, target, shotSeq, projId, HitVerdict.Hit, c.Amount);
            HitStop(source, target, w, c.Amount, part);   // 卡肉（ARC-R458）：先看这一下打的部位护甲还在不在，再记到部位上
            if (part >= 0 && source >= 0 && E[source].Kind == EntityKind.Player) HitPart(source, target, part, c.Amount, w); // 只有玩家的攻击计入部位（PVE-62）
            if (source >= 0) GrowCheck(target);   // 没巨大化的首领到了濒死线：开始读条，这一下打不死它（ARC-R474）。环境的伤害（沙虫，PVE-58 咬死首领就结束）不触发
            if (E[target].Shield > 0f) return;
            Die(source, sourceFaction, target);
        }

        bool lastDamageHit;

        /// <summary>单位 target 的部位 part 累计到多少被破坏、破坏以后再累计到多少断裂：它满血的一个比例（PVE-22），再乘 Pve.Boss.PartScale。界面上的进度条也按这两个数。</summary>
        public float PartBreakAt(int target, int part) { return Rules.Units[E[target].Unit].Parts[part].BreakFraction * MaxShieldOf(target) * Rules.Pve.Boss.PartScale; }
        public float PartSeverAt(int target, int part) { return Rules.Units[E[target].Unit].Parts[part].SeverFraction * MaxShieldOf(target) * Rules.Pve.Boss.PartScale; }

        /// <summary>坠落伤害：不经过伤害管线（无敌挡不住摔），没有来源。</summary>
        void FallDamage(int target, float amount)
        {
            E[target].Shield -= amount;
            EmitHit(-1, target, 0, 0, HitVerdict.Hit, amount);
            if (E[target].Shield <= 0f) Die(-1, -1, target);
        }

        void Die(int source, int sourceFaction, int target)
        {
            // 开着车的人护盾归零：坏的是车，人被弹出来、不算被打倒（ARC-R95“有血量……最后被破坏”）
            if (Driving != null && SlotOf[target] >= 0 && Driving[SlotOf[target]] >= 0) { LeaveCar(target, true); return; }
            if (KitRevive(target)) return;   // 带着修理包的自有机器人：原地修起来，不算被打掉（TPL-R88）
            if (IsTrialDummy(target)) { TrialDown(target); return; }   // 试验区的对手：归位，10 秒后满血再激活，不算被打掉（TPL-R148）
            // 护盾归零即死亡（GDD-01-R003.2）
            E[target].Shield = 0f; E[target].Alive = false; E[target].M.Vel = new Vec2(0, 0);
            E[target].M.Y = Terrain.Ground(E[target].M.Room, E[target].M.Pos.X, E[target].M.Pos.Z, 0.1f); E[target].M.VelY = 0f; E[target].M.HangLeft = 0; E[target].M.Hover = false; E[target].M.DashVelY = 0f;
            E[target].Deaths++; E[target].RoundDeaths++;
            if (Rules.Inner.Enabled && E[target].Kind == EntityKind.Player) InnerFails[SlotOf[target]]++;
            E[target].RespawnTick = Tick + Ticks(E[target].Kind == EntityKind.Player ? Rules.RespawnSec : Rules.StressReviveSec);
            if (source >= 0) { E[source].Kills++; E[source].RoundKills++; }
            if (sourceFaction >= 0) FactionKills[sourceFaction]++;
            Emit(MatchEventType.Kill, source, target, E[target].M.Pos);
            if (RogMain != null) GrowthDeath(source, sourceFaction, target);   // 先掉东西：打死首领对局当场结束（PveDeath），它掉的那堆钱要赶在结算地上没捡的之前落地（ARC-R345）
            if (Rules.Pve.Active) PveDeath(source, target);
            if (Rules.RoundSec > 0f) UpdateGolden();
        }

        void EmitHit(int source, int target, uint shotSeq, int projId, HitVerdict v, float amount)
        {
            if (Events == null) return;
            // 只为有玩家参与的命中发事件，避免机器人混战时事件泛滥
            if (E[target].Kind != EntityKind.Player && (source < 0 || E[source].Kind != EntityKind.Player)) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Hit, A = source, B = target, C = (int)shotSeq, D = (int)v, P = projId, X = E[target].M.Pos.X, Z = E[target].M.Pos.Z, V = amount };
            Events.OnEvent(in e);
        }
    }
}
