// 打在有方块体的首领身上以后发生的两件事：卡肉（出手的人攻击动作停一小段）与腿部倒地。部位的破坏与切断在 Simulation.Damage.cs（HitPart），这两件由它和 Damage 调。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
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

        /// <summary>
        /// 攻击腿部造成倒地（ARC-R473）：每条腿有自己的累计；到了“总血量 × TripFraction × PartScale × TripGrow^已经倒过几次”就倒地 TripSec 秒，
        /// 累计清零、这条腿的门槛升高，可以再倒。已经倒着的时候照样累计，等它起来以后的下一下才触发。只有玩家（含玩家开的载具）的攻击算（HitPart 的入口已经筛过）。
        /// </summary>
        void TripLeg(int source, int target, int part, float amount, PartDef pd)
        {
            var b = Rules.Pve.Boss;
            Parts[target][part].TripDamage += amount;
            float need = pd.TripFraction * MaxShieldOf(target) * b.PartScale * (float)Math.Pow(b.TripGrow, Parts[target][part].TripCount);
            if (Parts[target][part].TripDamage < need || E[target].M.StaggerLeft > 0 || E[target].M.PendStagger > 0) return;
            Parts[target][part].TripDamage = 0f; Parts[target][part].TripCount++;
            // 倒地用现有的硬直那一套（首领硬直就是倒地的姿势），不受硬直递减与免疫的限制
            E[target].M.PendStagger = Math.Max(1, Ticks(b.TripSec));
            E[target].M.PendStaggerSeq = ActionSeq(target) + 1u;
            EmitStagger(source, target, b.TripSec);
        }
    }
}
