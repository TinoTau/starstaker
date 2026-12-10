// 词条与套装效果在一局里的表现（EQP-26：记进数据收集，用来平衡数值）。
// 模拟核心只负责数：每个席位、每个套装效果各一份（EffectTally），外加属性词条直接对应的几个量。写出去是数据收集一侧的事（MatchRecorder）。
// 四个通用的量由通用规则在各自的那一处记，不问是哪个效果：
//   Uses     带着这个效果的实体放出了几个（AddObject）
//   Dealt    这些实体造成了多少伤害（爆炸，Damage 里按“此刻是谁的实体在结算”记）
//   Blocked  这些实体挡下了多少伤害（ObjectStops）
// 第四个量 Special 每个效果含义不同，由那个效果自己在起作用的地方记；它数的是什么写在套装表那一行的 Measure 里，随记录一起写出去。
using System;

namespace StarStaker.Sim
{
    public sealed class EffectTally
    {
        public int Uses;
        public float Dealt, Blocked, Special;
    }

    public sealed partial class Simulation
    {
        /// <summary>Effects[席位][效果的位]。</summary>
        public EffectTally[][] Effects;
        /// <summary>属性词条直接对应的量：自动恢复了多少护盾（护盾恢复）、副武器用了几次（充能速度、充能次数）。</summary>
        public float[] Regenerated; public int[] SecondaryUses;
        /// <summary>血瓶：喝了几口、一共回了多少护盾（喝的时候已经接近满盾则回得少）。</summary>
        public int[] FlaskUses; public float[] FlaskHealed;
        // 此刻在结算伤害的是谁的、带哪些效果的实体（爆炸期间有效）
        int creditOwner = -1; Trait creditTraits;

        void InitPerf(int slots)
        {
            Effects = new EffectTally[slots][];
            for (int q = 0; q < slots; q++) { Effects[q] = new EffectTally[32]; for (int b = 0; b < 32; b++) Effects[q][b] = new EffectTally(); }
            Regenerated = new float[slots]; SecondaryUses = new int[slots]; FlaskUses = new int[slots]; FlaskHealed = new float[slots];
        }

        static int Bit(Trait one) { int b = 0; uint v = (uint)one; while (v > 1) { v >>= 1; b++; } return b; }

        /// <summary>owner（实体）名下、效果 one 的那一份；owner 不是在席的玩家时为 null。</summary>
        EffectTally TallyOf(int owner, Trait one)
        {
            if (Effects == null || owner < 0 || owner >= SlotOf.Length || SlotOf[owner] < 0) return null;
            return Effects[SlotOf[owner]][Bit(one)];
        }

        void CreditSpecial(int owner, Trait one, float amount) { var t = TallyOf(owner, one); if (t != null) t.Special += amount; }

        /// <summary>traits 里的每个效果各记一笔：kind 0 放出、1 造成伤害、2 挡下伤害。</summary>
        void CreditEach(int owner, Trait traits, int kind, float amount)
        {
            if (traits == Trait.None || Effects == null || owner < 0 || owner >= SlotOf.Length || SlotOf[owner] < 0) return;
            var row = Effects[SlotOf[owner]];
            for (int b = 0; b < 32; b++)
            {
                if (((uint)traits & (1u << b)) == 0) continue;
                if (kind == 0) row[b].Uses++; else if (kind == 1) row[b].Dealt += amount; else row[b].Blocked += amount;
            }
        }
    }
}
