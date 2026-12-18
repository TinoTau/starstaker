// 对局里花的素材：仓库带进对局（TPL-R34“所有pve对局都需要把仓库带进对局，PvP 是禁用仓库的”）。建筑、载具、机器人都从这一本账上扣
//（TPL-R21“兑换时从自己的仓库扣”，TPL-R17 第 5 条“兑换建造材料是直接从仓库扣”）。
// 一个人能花的 = 他进场时仓库里的（服务器给，SetWarehouse）+ 这一局投进运输船的（StoredOf，TPL-R20）− 这一局已经花掉的（BuildSpentOf；拆了退回来的记成负的）。
// 对局里只记账，不动服务器上的仓库：打完时一起结（ArenaHost 的 PveCarry.Spent）；没打完都退出就不结（ARC-R332 回滚）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>每个席位进场时仓库里的素材（按素材序号）。</summary>
        public int[][] WarehouseOf = new int[0][];
        /// <summary>每个席位这一局建造净花掉的（放的减去拆了退的；别人放的自己拆，会是负的）。</summary>
        public int[][] BuildSpentOf = new int[0][];
        /// <summary>
        /// 每个席位这一局修堡垒花掉的（带小数：每 tick 修一点点；ARC-R328、R329）。和建造是同一本账（TPL-R35“合并起来”）：
        /// 能花的数里把它（向上取整）扣掉，所以同一份素材修了墙就不能再拿去造机器人。打完时按 ARC-R333 的办法结（整份从仓库扣，零头记着）。
        /// </summary>
        public float[][] RepairSpentOf = new float[0][];

        void InitBuildFunds()
        {
            int slots = SlotEntity.Length, mats = Rules.Materials.Length;
            WarehouseOf = new int[slots][]; BuildSpentOf = new int[slots][]; RepairSpentOf = new float[slots][];
            for (int q = 0; q < slots; q++) { WarehouseOf[q] = new int[mats]; BuildSpentOf[q] = new int[mats]; RepairSpentOf[q] = new float[mats]; }
        }

        /// <summary>这名玩家进场时仓库里有什么（服务器在他入场时给；没有仓库的人给全 0）。席位换了人：上一个人花的账清掉。</summary>
        public void SetWarehouse(int player, int[] materials)
        {
            if (!Rules.Pve.Warehouse) throw new InvalidOperationException("rule set '" + Rules.Name + "' is not a PvE match: only PvE matches bring the warehouse in (PvP has none)");
            if (materials.Length != Rules.Materials.Length) throw new ArgumentException("a warehouse lists " + Rules.Materials.Length + " materials; got " + materials.Length);
            int q = SlotOf[player];
            for (int m = 0; m < materials.Length; m++)
            {
                if (materials[m] < 0) throw new ArgumentException("a warehouse cannot hold a negative amount");
                WarehouseOf[q][m] = materials[m]; BuildSpentOf[q][m] = 0; RepairSpentOf[q][m] = 0f;
            }
        }

        /// <summary>这个席位此刻能拿来建造的素材。</summary>
        public int[] BuildFundsOf(int q)
        {
            var have = new int[Rules.Materials.Length];
            if (WarehouseOf.Length == 0) return have;
            for (int m = 0; m < have.Length; m++) have[m] = NotBuiltWith(q, m) - (int)Math.Ceiling(RepairSpentOf[q][m] - 1e-4f);
            return have;
        }

        /// <summary>这个席位还能拿多少第 m 种素材去修堡垒（带小数）：进场时仓库里的 + 投进去的 − 建造花的 − 已经修掉的。</summary>
        float RepairFundsOf(int q, int m)
        {
            if (WarehouseOf.Length == 0) return 0f;
            return NotBuiltWith(q, m) - RepairSpentOf[q][m];
        }

        /// <summary>进场时仓库里的 + 这一局投进运输船的 − 建造净花掉的（建造、维修能花的都从它算起）。</summary>
        int NotBuiltWith(int q, int m) { return WarehouseOf[q][m] + (StoredOf != null ? StoredOf[q][m] : 0) - BuildSpentOf[q][m]; }

        void ChargeBuild(int q, int[] amount, int sign) { for (int m = 0; m < amount.Length; m++) BuildSpentOf[q][m] += sign * amount[m]; }
    }
}
