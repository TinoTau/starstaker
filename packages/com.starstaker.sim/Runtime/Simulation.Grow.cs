using System;

namespace StarStaker.Sim
{
    // 首领的巨大化（ARC-R461、R472、R474 至 R479）：没巨大化的首领血量降到 GrowAt 时开始读条——读条期间谁的攻击都不扣血，
    // 玩家的每次命中算一次；累计到要的次数就打断（这一局它不再变身，照小首领打死）；读条走完没被打断就巨大化：
    // 换成巨大化以后的那个单位（方块体、部位）、血量回满、不再用肉鸽与副武器套装，剩余时间补足到 GrowMatchSec。
    public sealed partial class Simulation
    {
        int matchExtraTicks;      // 巨大化时补出来的时间（ARC-R472）
        bool anyGrown;            // 这一局有首领巨大化过：时间到是首领逃跑、玩家胜利（ARC-R472）

        /// <summary>对局一共多少个 tick（含巨大化时补的）。</summary>
        public int MatchTotalTicks { get { return Ticks(Rules.Pve.MatchSec) + matchExtraTicks; } }
        /// <summary>这只首领正在读条变身。</summary>
        public bool Growing(int i) { return E[i].GrowTick > 0; }
        /// <summary>读条走了几成（0 到 1）；没在读条为 0。</summary>
        public float Grow01(int i) { return Growing(i) ? Math.Min(1f, (Tick - E[i].GrowTick) / (float)Math.Max(1, Ticks(Rules.Pve.Boss.GrowCastSec))) : 0f; }
        /// <summary>打断要的次数（ARC-R477）：1、2、3、4 个玩家是 4、6、8、10。</summary>
        public int GrowHitsNeeded
        {
            get
            {
                int n = 0;   // 在场的玩家；代打队友不算（ARC-R486：“代打队友不算玩家，算机器人”）
                for (int q = 0; q < SlotEntity.Length; q++) { int e = SlotEntity[q]; if (e >= 0 && E[e].Kind == EntityKind.Player && E[e].Deployed && !E[e].Bot) n++; }
                var b = Rules.Pve.Boss; return b.GrowHitsBase + b.GrowHitsPerPlayer * Math.Max(1, Math.Min(4, n));
            }
        }
        /// <summary>服务器给这个玩家角色接了机器人玩家（代打队友）。</summary>
        public void MarkBot(int e) { E[e].Bot = true; }

        bool CanGrow(int i)
        {
            var p = Rules.Pve;
            if (!(p.Active && p.Boss.GrowAt > 0f && E[i].Unit == p.NativeBoss && p.NativeBossGiant != p.NativeBoss && E[i].Kind == EntityKind.Monster && !E[i].GrowDone && !Growing(i))) return false;
            // 首领小队（5 级文明）：只有最后 GrowMax 只有巨大化的能力，多出来的直接被打死（ARC-R498）
            int alive = 0;
            for (int k = 0; k < BossCount; k++) { int b = BossAt(k); if (b >= 0 && E[b].Alive) alive++; }
            return alive <= p.Boss.GrowMax;
        }

        /// <summary>伤害结算以后：没巨大化的首领血量到了濒死线（ARC-R474）就开始读条；这一下不会把它打死。</summary>
        void GrowCheck(int target)
        {
            if (!CanGrow(target)) return;
            float line = MaxShieldOf(target) * Rules.Pve.Boss.GrowAt;
            if (E[target].Shield > line) return;
            E[target].Shield = Math.Max(1f, line);
            E[target].GrowTick = Math.Max(1, Tick); E[target].GrowHits = 0; E[target].GrowNeed = (byte)GrowHitsNeeded;
            E[target].M.WindLeft = 0; E[target].WindTargetPlus1 = 0; E[target].M.Vel = new Vec2(0, 0);
            Emit(MatchEventType.BossGrow, target, 0, E[target].M.Pos, E[target].GrowNeed);
        }

        /// <summary>读条期间挨的一下（ARC-R475、R479）：不扣血；玩家（含玩家开的载具）的命中算一次，同一个人两次之间至少隔 GrowHitGapSec。</summary>
        void GrowHit(int source, int target)
        {
            if (source < 0 || E[source].Kind != EntityKind.Player || E[source].Bot) return;   // 堡垒、机器人、代打队友的攻击无效（ARC-R475、R486）
            if (E[source].GrowHitTick > 0 && Tick + 1 - E[source].GrowHitTick < Ticks(Rules.Pve.Boss.GrowHitGapSec)) return;
            E[source].GrowHitTick = Tick + 1;
            E[target].GrowHits++;
            // 读条被命中时回退一些（ARC-R484）：开始的时刻往后推，最多推到现在（读条回到 0）
            E[target].GrowTick = Math.Max(1, Math.Min(Tick, E[target].GrowTick + Ticks(Rules.Pve.Boss.GrowPushbackSec)));
            if (E[target].GrowHits < E[target].GrowNeed) return;
            // 打断（ARC-R478）：这一局它不再变身，无敌解除，剩下的血量照常打
            E[target].GrowTick = 0; E[target].GrowDone = true;
            Emit(MatchEventType.BossGrow, target, 2, E[target].M.Pos, source);
        }

        /// <summary>每个 tick：读条走完、没被打断的首领巨大化。</summary>
        void StepBossGrow()
        {
            for (int k = 0; k < BossCount; k++)
            {
                int b = BossAt(k);
                if (b < 0 || !E[b].Alive || !Growing(b)) continue;
                if (Tick - E[b].GrowTick >= Ticks(Rules.Pve.Boss.GrowCastSec)) Grow(b);
            }
        }

        /// <summary>
        /// 原地变大（ARC-R486）以后身体比原来宽得多：站在墙边、屋角时会卡进墙里。变大的那一刻如果放不下，就挪到最近一处放得下的地方——
        /// 从背离堡垒的方向找起，一圈一圈往外（每圈 1 米、16 个方向），最多 16 米；都放不下就留在原地。
        /// </summary>
        void GrowIntoTheOpen(int b)
        {
            var def = Rules.Units[E[b].Unit];
            int room = E[b].M.Room; Vec2 at = E[b].M.Pos; float y = E[b].M.Y, h = Rules.HeightOf(def);
            if (!Terrain.BlocksBodyAt(room, at.X, at.Z, def.Radius, y, h)) return;
            Vec2 away = Terrain.HasFort ? at - Terrain.FortCentre : new Vec2(1f, 0f);
            double a0 = Math.Atan2(away.Z, away.X);
            for (int ring = 1; ring <= 16; ring++)
                for (int k = 0; k < 16; k++)
                {
                    // 先试正对着背离堡垒的方向，再左右交替着偏开
                    double a = a0 + ((k + 1) / 2) * (Math.PI / 8.0) * ((k & 1) == 0 ? 1 : -1);
                    var p = new Vec2(at.X + (float)Math.Cos(a) * ring, at.Z + (float)Math.Sin(a) * ring);
                    float m = Rules.SpawnEdgeMargin;
                    if (p.X < m || p.Z < m || p.X > Rules.ArenaSize - m || p.Z > Rules.ArenaSize - m) continue;
                    if (Terrain.BlocksBodyAt(room, p.X, p.Z, def.Radius, y, h)) continue;
                    E[b].M = OnGround(E[b].M, room, p);
                    return;
                }
        }

        void Grow(int b)
        {
            var p = Rules.Pve;
            E[b].GrowTick = 0; E[b].GrowDone = true;
            E[b].Unit = (short)p.NativeBossGiant;
            int parts = Rules.Units[E[b].Unit].Parts.Length;
            Parts[b] = parts == 0 ? null : new PartState[parts];
            E[b].Shield = MaxShieldOf(b);                                        // 血量回满（ARC-R461）
            GrowIntoTheOpen(b);
            // 不再用肉鸽与装备词条（ARC-R461）：肉鸽等级见 NativeRog；副武器与套装在这里摘掉；身上的状态清掉
            if (RogMain != null)
            {
                StatusDeath(b);
                if (NpcSecKind[b] >= 0) { NpcSecKind[b] = -1; NpcSecTraits[b] = Trait.None; npcSecCount--; }
            }
            E[b].BossMove = 0; E[b].BossMoveTick = 0; E[b].BossNextMoveTick = Tick + Ticks(1f); E[b].BossDownTick = 0; E[b].BossDownSeen = 0;
            E[b].M.StaggerLeft = 0; E[b].M.WindLeft = 0; E[b].WindTargetPlus1 = 0;
            // 剩余时间不足 GrowMatchSec 就补足（ARC-R472）
            int want = Ticks(p.Boss.GrowMatchSec);
            if (MatchTicksLeft < want) matchExtraTicks += want - MatchTicksLeft;
            anyGrown = true;
            Emit(MatchEventType.BossGrow, b, 1, E[b].M.Pos, 0);
        }
    
        /// <summary>
        /// 卡肉（ARC-R456、R458、R471、R489）：玩家的近战、玩家开的载具的锯齿打中有方块体的首领（巨大化以后的），这一下的攻击动作在半路停一小段——
        /// 出手间隔、出手后的停顿、连段与大风车的计时不走（PlayerMotor 里现有的那几个计时，没有另一套动作），所以每一下都跟着一次停顿；首领不停。
        /// 时长按这一下的伤害：HitStopBaseSec + 每点 HitStopPerDamage 秒，夹在 Min 与 Max 之间；打在护甲还在的部位上再乘 HitStopArmourMul；开车最多 HitStopVehicleMaxSec。
        /// 正停着、或已经约好要停的时候不再叠。载具的碾压不算（ARC-R492）。和硬直一样约定从哪个输入序号起生效（PendLead），客户端在同一个序号上停，预测不被拉回。
        /// </summary>
        void HitStop(int source, int target, WeaponDef w, float amount, int part)
        {
            var b = Rules.Pve.Boss;
            if (b.HitStopMaxSec <= 0f || source < 0 || E[source].Kind != EntityKind.Player || w.Class != DamageClass.Melee) return;
            if (Rules.Units[E[target].Unit].Body == null) return;
            if (E[source].M.StopLeft > 0 || E[source].M.PendStop > 0) return;
            float sec = Math.Max(b.HitStopMinSec, Math.Min(b.HitStopMaxSec, b.HitStopBaseSec + b.HitStopPerDamage * amount));
            if (part >= 0 && Parts[target] != null && Parts[target][part].Stage == PartState.Intact) sec *= b.HitStopArmourMul;
            if (Rules.Units[E[source].Unit].Vehicle != null) sec = Math.Min(sec, b.HitStopVehicleMaxSec);
            E[source].M.PendStop = Math.Max(1, Ticks(sec));
            E[source].M.PendStopSeq = ActionSeq(source) + (uint)PendLead(source) + 1u;
            if (Events == null) return;
            Vec2 at = E[target].M.Pos; float aty = E[target].M.Y + Rules.SightHeight, r;
            if (part >= 0 && Parts[target] != null) PartCentreOf(target, part, out at, out aty, out r);
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.BossHit, A = source, B = target, C = part + 1, D = E[source].M.PendStop, P = (int)Math.Max(0f, Math.Min(65535f, aty * 100f)), V = amount, X = at.X, Z = at.Z };
            Events.OnEvent(in e);
        }
}
}
