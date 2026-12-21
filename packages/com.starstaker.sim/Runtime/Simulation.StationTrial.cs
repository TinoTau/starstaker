// 空间站装备制造中心的试验区（V0.27.6 第一百七十四节；TPL-R147 至 R150、R160、R161）：靠窗一边三分之一的长条（StationLayout.Trial*）。
//   人：站里的访客踩进去就被送到试验区正中；在里面还是访客，同时进去的人互相伤不到（TPL-R148“可以多名玩家同时进入，互相为友军”）。倒下了在试验区外面紧挨着的地方起来。
//   对手：一头 3 台 PvP 临时机器人（剑、步枪、激光枪，不带副武器和套装），另一头 3 只首领（没巨大化的那一种，比机器人大；站里没有巨大化，TPL-R149“快死的时候不变身”）。
//         都守在自己的位置上（Posted：没有目标就跑回去），不主动打人；试验区里的人的攻击对哪一个造成了伤害，那一个才开始追打（TPL-R160、R161），别的不动。
//         打它的人离开了试验区（或倒下了）：换试验区里最近的人；一个都没有就归位、回满。护盾归零：归位，10 秒里打不动，然后满血再激活（TPL-R148）。
//   伤害只在试验区里算数：站在外面打不到里面的对手，对手也伤不到外面的人。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>试验区的第一个对手是第几个实体；不是空间站是 -1。</summary>
        public int TrialFirst = -1;
        const float GearSweepSec = 10f;     // 空间站里每隔这么久回收一次没人用的装备表条目
        const float TrialReviveSec = 10f;   // 护盾归零以后多久再激活（TPL-R148）
        static readonly string[] TrialRobotWeapons = { "sword", "rifle", "laser" };   // TPL-R148“主武器分别是剑，步枪和激光枪”

        bool[] trialInside;   // 按席位：上一个 tick 人在不在试验区里（认出“刚踩进去”的那一下）
        int[] trialFoe;       // 按对手：它在追打谁（实体）；-1 是没人打过它
        int[] trialWake;      // 按对手：归位以后到哪个 tick 再激活；0 是没在等

        public bool IsTrialDummy(int e) { return TrialFirst >= 0 && e >= TrialFirst && e < TrialFirst + StationLayout.TrialDummies; }
        /// <summary>这个对手正在追打人。</summary>
        public bool TrialProvoked(int e) { return IsTrialDummy(e) && trialFoe[e - TrialFirst] >= 0; }
        /// <summary>这个对手护盾归零以后正等着再激活（这期间打不动）。</summary>
        public bool TrialDormant(int e) { return IsTrialDummy(e) && trialWake[e - TrialFirst] > 0; }

        void InitStationTrial()
        {
            InitTrialKit();   // 试验箱的临时装备（Simulation.TrialKit.cs）
            trialInside = new bool[SlotEntity.Length]; trialFoe = new int[StationLayout.TrialDummies]; trialWake = new int[StationLayout.TrialDummies];
            var centre = StationLayout.TrialCentre;
            for (int k = 0; k < StationLayout.TrialDummies; k++)
            {
                bool boss = k >= StationLayout.TrialRobots; int i = TrialFirst + k;
                int unit = boss ? MatchRuleSet.UnitNativeBoss : Rules.UnitNamed(RobotForge.UnitFor(TrialRobotWeapons[k]));
                var post = StationLayout.TrialPost(k);
                Spawn(i, boss ? EntityKind.Monster : EntityKind.Robot, Rules.WildFaction, (short)unit, Terrain.MainRoom, post, true);
                E[i].Posted = true;   // 守在这一点上：没有目标就跑回来（和内部关卡的守卫同一条，ARC-R106）
                E[i].M.Facing = (float)Math.Atan2(centre.Z - post.Z, centre.X - post.X);
                trialFoe[k] = -1;
            }
        }

        /// <summary>这个人此刻在试验区里、能打也能挨打：在场、活着的访客，站在那一条里。</summary>
        bool InTrial(int e) { return e >= 0 && SlotOf[e] >= 0 && E[e].Alive && E[e].Deployed && E[e].Faction == StationLayout.Visitors && StationLayout.InTrial(E[e].M.Pos); }

        /// <summary>每个 tick：刚踩进试验区的人送到正中（TPL-R149）。对手找谁在 TrialTarget（它们动脑子的时候问）。</summary>
        void StepStationTrial()
        {
            StepTrialKit();   // 走出装备制造中心的人：临时装备消失（Simulation.TrialKit.cs）
            if (Tick % Ticks(GearSweepSec) == 0) SweepGearTable();   // 没人用的装备表条目回收（Growth.Loot.cs）
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q]; bool inside = InTrial(e);
                if (inside && !trialInside[q]) { E[e].M = OnGround(E[e].M, E[e].M.Room, FindFree(E[e].M.Room, StationLayout.TrialCentre, 1.5f)); E[e].M.Vel = new Vec2(0f, 0f); }
                trialInside[q] = inside;
            }
            for (int k = 0; k < trialWake.Length; k++)
                if (trialWake[k] > 0 && Tick >= trialWake[k]) { trialWake[k] = 0; E[TrialFirst + k].Shield = MaxShieldOf(TrialFirst + k); }   // 10 秒到了：满血再激活
        }

        /// <summary>
        /// 这个对手现在该打谁（UnitBrains 每个 tick 问）：没人打过它、正等着再激活——谁也不打（-1，守卫的规矩会让它待在自己的位置上）。
        /// 打过它的人还在试验区里就是他；不在了换试验区里最近的人；一个都没有就归位、回满。
        /// </summary>
        int TrialTarget(int i)
        {
            int k = i - TrialFirst;
            if (trialWake[k] > 0 || trialFoe[k] < 0) return -1;
            if (InTrial(trialFoe[k])) return trialFoe[k];
            int best = -1; float bestD = float.MaxValue;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q]; if (!InTrial(e)) continue;
                float d = Toward(i, E[e].M.Pos).LenSq;
                if (d < bestD) { bestD = d; best = e; }
            }
            trialFoe[k] = best;
            if (best < 0) E[i].Shield = MaxShieldOf(i);   // 人都走了：归位（守卫没有目标自己跑回去）、回满
            return best;
        }

        /// <summary>这一下伤害在试验区的规矩里不算数：打对手的不是站在试验区里的人，或者它正等着再激活；对手打的不是站在试验区里的人。</summary>
        bool TrialBlocks(int source, int target)
        {
            if (IsTrialDummy(target)) return trialWake[target - TrialFirst] > 0 || !InTrial(source);
            return IsTrialDummy(source) && !InTrial(target);
        }

        /// <summary>对手挨了一下（已经扣了护盾）：从这一刻起追打打它的人（TPL-R160）。已经在追别人的不换。</summary>
        void TrialProvoke(int dummy, int source)
        {
            int k = dummy - TrialFirst;
            if (trialFoe[k] < 0) trialFoe[k] = source;
        }

        /// <summary>对手的护盾归零（TPL-R148“血量归零归位，10秒后满血激活”）：放回自己的位置，谁也不追了，TrialReviveSec 里打不动，到时候满血再激活。不算被打掉（没有击杀、没有掉落）。</summary>
        void TrialDown(int dummy)
        {
            int k = dummy - TrialFirst;
            trialFoe[k] = -1; trialWake[k] = Tick + Ticks(TrialReviveSec);
            E[dummy].Shield = 1f; E[dummy].Target = -1; E[dummy].ObjTarget = 0;
            E[dummy].M = OnGround(E[dummy].M, E[dummy].M.Room, StationLayout.TrialPost(k)); E[dummy].M.Vel = new Vec2(0f, 0f);
            E[dummy].M.WindLeft = 0; E[dummy].WindTargetPlus1 = 0; E[dummy].M.StaggerLeft = 0;
        }
    }
}
