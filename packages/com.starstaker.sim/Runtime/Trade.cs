// 面对面交易（STN-R72.4“面对面交易窗口，不抽税”——照魔兽世界：双方各放东西和钱、都点确认才成交；素材、装备、普通货币）。
// 先定第 6、7 条（STN-R73.3 确认）：双方要在 5 米以内，走远了取消；素材和钱直接从各自的仓库、钱包出入；装备只能放背包里的（TPL-R151）；
// 对局里（PvE、PvP、八角笼里）不能交易，空间站和游历里可以；任何一方改了内容，双方的确认都取消；不限好友，对方点同意才开窗口。
// 这里是模拟这一边的：一份出价的写法，和背包里的装备换手（素材和钱不在对局里，由服务器办；ArenaHost.Trade.cs 管窗口的来回）。
using System;

namespace StarStaker.Sim
{
    /// <summary>一方放进交易窗口的东西。</summary>
    public sealed class TradeOffer
    {
        /// <summary>每种素材几份（按素材序号；从仓库出）。</summary>
        public int[] Materials = new int[0];
        /// <summary>多少钱（从钱包出）。</summary>
        public long Coins;
        /// <summary>背包里的哪几件装备（这一局装备表里的序号；同一种放两件就写两遍）。</summary>
        public int[] Gear = new int[0];
        /// <summary>占几个格子（STN-R78）：每种素材每 stack 个一格（不满一堆的也占一格），每件装备一格；钱不占。</summary>
        public int Slots(int stack)
        {
            int n = Gear.Length;
            foreach (int m in Materials) n += (m + stack - 1) / stack;
            return n;
        }
        /// <summary>什么都没放的一份：每种素材 0 份（一样都没放就点确认，交给服务器的也是完整的一份）。</summary>
        public static TradeOffer Nothing() { return new TradeOffer { Materials = new int[MatchRuleSet.AllMaterials.Length] }; }
        public bool Empty { get { if (Coins > 0 || Gear.Length > 0) return false; foreach (int m in Materials) if (m > 0) return false; return true; } }
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// a、b 两名玩家按各自的出价换背包里的装备，行不行：每一件都得是给的人背包里带着的、不是试验箱领的临时装备（TPL-R165）；
        /// 收的人背包放得下、拥有的总数不超过上限。行返回 null，不行返回原因。
        /// </summary>
        public string TradeGearProblem(int a, TradeOffer give, int b, TradeOffer take)
        {
            return GearHandProblem(a, give.Gear) ?? GearHandProblem(b, take.Gear) ?? GearRoomProblem(b, give.Gear.Length - take.Gear.Length) ?? GearRoomProblem(a, take.Gear.Length - give.Gear.Length);
        }

        string GearHandProblem(int player, int[] gear)
        {
            int q = SlotOf[player]; var want = new GearCount();
            foreach (int item in gear)
            {
                if ((uint)item >= (uint)Rules.Equip.Catalogue.Length) return "that piece of gear does not exist";
                want[item]++;
                if (want[item] > Pack[q][item] - TrialTemp(q, item)) return "only gear carried in the pack can be traded (take it out at a storage box first); temporary gear cannot";
            }
            return null;
        }

        string GearRoomProblem(int player, int more)
        {
            if (more <= 0) return null;
            int q = SlotOf[player];
            if (PackUsed(q) + more > Rules.Equip.PackSlots) return "a pack is full: it cannot take " + more + " more piece" + (more == 1 ? "" : "s");
            if (Bag[q].Total + Pack[q].Total + more > EquipRules.OwnedMax) return "a player can own at most " + EquipRules.OwnedMax + " pieces of gear";
            return null;
        }

        /// <summary>换手（先问过 TradeGearProblem）：a 给出的进 b 的背包，b 给出的进 a 的背包。</summary>
        public void TradeGear(int a, TradeOffer give, int b, TradeOffer take)
        {
            string why = TradeGearProblem(a, give, b, take);
            if (why != null) throw new InvalidOperationException(why);
            int qa = SlotOf[a], qb = SlotOf[b];
            foreach (int item in give.Gear) { Pack[qa][item]--; Pack[qb][item]++; }
            foreach (int item in take.Gear) { Pack[qb][item]--; Pack[qa][item]++; }
            if (give.Gear.Length + take.Gear.Length > 0) { BagSerial[qa]++; BagSerial[qb]++; }
        }
    }
}
