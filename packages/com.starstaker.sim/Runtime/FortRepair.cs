// 堡垒的损伤与维修（ARC-R323 至 R331，用户 2026-12-14 09:28、09:41）：
//   R324 打坏多少留多少（结算后存在产区里，下一局按存着的开局：Pve.Fort.StartHealth）；
//   R325 按零件价钱的比例修：修回一栋的 x 成，花这一栋零件价钱的 x 成（FortCost；倍数 RepairPriceScale 占位为 1）；
//   R328 局内不会自动修：只有己方玩家在建筑附近才修，头上出现维修标志，每秒恢复 4%（RepairNearPerSec）；
//   R329 局内修花的是地主仓库的素材：开局时带进对局（Pve.Fort.RepairStock），局内修了多少（RepairSpent）结算时从仓库扣；仓库带进来的用完了就不修。
//   TPL-R35（2026-12-17）：上面 R329 的“另带一份（Pve.Fort.RepairStock）”取消了——修堡垒花的是站在旁边的那个人带进对局的仓库，和建造同一本账（FortBuild.Funds.cs）
// 被打成废墟的建筑局内修不回来（Claude 先定：废墟复活会让刚冲进去的人卡在墙里；局外修，见 ZoneRepair）。
using System;
using System.Globalization;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>这一 tick 正在修的建筑（位掩码）：头上画维修标志（R328），随 PvE 快照发给客户端。</summary>
        public BuildingSet FortRepairMask;
        float[][] buildingPrice;                // 每栋零件价钱合计，按素材序号（R325）

        /// <summary>开局：按存着的损伤给每栋设耐久（R324），算每栋的价钱。建筑实体刚生成之后调。维修花的素材在带进对局的仓库那本账上（FortBuild.Funds.cs，TPL-R35）。</summary>
        void InitFortRepair()
        {
            var f = Rules.Pve.Fort; int n = Terrain.FortBuildings, mats = Rules.Materials.Length;
            FortRepairMask = BuildingSet.None;
            buildingPrice = new float[n][];
            for (int k = 0; k < n; k++) buildingPrice[k] = new float[mats];
            for (int i = 0; i < Terrain.Fort.Parts.Length; i++)
            {
                int m, c; PartCost.Of(Terrain.Fort.Parts[i], Rules, out m, out c);
                buildingPrice[Terrain.Fort.UnitOfSolid[i]][m] += c * f.RepairPriceScale;
            }
            float[] health = Terrain.FortStartHealth;   // 条数、取值在场地那里查过；废墟的那几栋场地已经按废墟放了（Fortress.cs AdoptFort）
            if (health == null) return;
            for (int k = 0; k < n; k++)
            {
                int e = octFirst + k;
                E[e].Shield = FortBuildingFull(k) * health[k];
                // 上一局打成废墟、还没修的：开局就是废墟（不发“被毁”事件，不算这一局毁的；全是废墟时时间到算失败，见 TimeUp）
                if (health[k] <= 0f) { E[e].Alive = false; FortDown[k] |= BuildingDown.Destroyed; }
            }
            StepFortPower();   // 废墟不工作、不用电
        }

        /// <summary>守方的堡垒还剩几成（0 到 1）：只算守方玩家的建筑（土著的另算，TPL-R58），废墟算 0；守方一栋都没有是 0。自动对局和对局记录用的是这同一段。</summary>
        public float DefenderFortLeft01()
        {
            float left = 0f, full = 0f;
            for (int k = 0; k < Terrain.FortBuildings; k++)
            {
                if (Terrain.FortBuildingIsNative(k)) continue;
                full += FortBuildingFull(k);
                if (E[octFirst + k].Alive) left += E[octFirst + k].Shield;
            }
            return full > 0f ? left / full : 0f;
        }

        /// <summary>规则集里的一串数（调参写错了是 ArgumentException，与别的调参错误一样）。</summary>
        internal static float[] ParseFloats(string text, string what)
        {
            try { return FloatText.ParseList(text, what); }
            catch (FormatException e) { throw new ArgumentException(e.Message); }
        }

        /// <summary>点 p 到一栋建筑占地（俯视的长方形 min 到 max）的距离的平方；在里面是 0。</summary>
        static float FootprintDistSq(Vec3 min, Vec3 max, Vec2 p)
        {
            float dx = Math.Max(0f, Math.Max(min.X - p.X, p.X - max.X)), dz = Math.Max(0f, Math.Max(min.Z - p.Z, p.Z - max.Z));
            return dx * dx + dz * dz;
        }

        /// <summary>
        /// 局内维修（R328）：每栋受损、没被毁的建筑，附近有活着的己方玩家就按 RepairNearPerSec 回耐久，花的是站在旁边的那个人带进对局的仓库（R325、R329；TPL-R35：和建造同一本账）；
        /// 旁边有几个人：按席位先后第一个还付得起的人付。素材不够就修到够为止。
        /// </summary>
        void StepFortRepair()
        {
            FortRepairMask = BuildingSet.None;
            var f = Rules.Pve.Fort; int n = Terrain.FortBuildings;
            if (n == 0 || (Rules.Pve.Warehouse ? f.RepairNearPerSec : f.PvpRepairSec) <= 0f) return;
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield, dt = 1f / Rules.TickHz, reach = f.RepairReach;
            for (int k = 0; k < n; k++)
            {
                int e = octFirst + k;
                if (!E[e].Alive || E[e].Shield >= full) continue;
                if (Terrain.FortBuildingIsNative(k)) continue;   // 土著的建筑玩家不修（TPL-R55）
                if ((FortDown[k] & BuildingDown.Constructing) != 0) continue;   // 还在建的不修：它的血跟着建造进度涨，挨打直接扣（TPL-R15）
                var u = Terrain.Fort.Units[k];
                bool free = !Rules.Pve.Warehouse;   // 产区 PvP：不花素材、按固定时间（D-G09，TPL-R79）；修多快是 PvpRepairSec
                float want = Math.Min((free ? 1f / f.PvpRepairSec : f.RepairNearPerSec) * dt, 1f - E[e].Shield / full), frac = 0f;
                var price = buildingPrice[k];
                int payer = -1;
                for (int q = 0; q < SlotEntity.Length && payer < 0; q++)
                {
                    int p = SlotEntity[q];
                    if (p < 0 || !E[p].Alive || !E[p].Deployed || E[p].Kind != EntityKind.Player || E[p].Faction != Rules.Pve.Defenders || Sheltered(p)) continue;   // 躲在指挥室里的人不算在建筑旁边
                    if (FootprintDistSq(u.Min, u.Max, E[p].M.Pos) > reach * reach) continue;
                    float can = want;
                    for (int m = 0; m < price.Length && !free; m++)
                        if (price[m] > 0f) can = Math.Min(can, Math.Max(0f, RepairFundsOf(q, m)) / price[m]);
                    if (can > 0f) { payer = q; frac = can; }
                }
                if (payer < 0) continue;   // 旁边没人，或者旁边的人带进来的素材都用完了：不修，也不亮标志
                for (int m = 0; m < price.Length && !free; m++) RepairSpentOf[payer][m] += price[m] * frac;
                E[e].Shield = Math.Min(full, E[e].Shield + frac * full);
                FortRepairMask = FortRepairMask.With(k);
            }
        }

        /// <summary>每栋此刻的耐久（0 到 1）：结算时存进产区（R324）。</summary>
        public float[] FortBuildingHealth()
        {
            var h = new float[Terrain.FortBuildings];
            for (int k = 0; k < h.Length; k++) { int e = octFirst + k; h[k] = E[e].Alive ? Math.Max(0f, Math.Min(1f, E[e].Shield / FortBuildingFull(k))) : 0f; }
            return h;
        }
    }

    /// <summary>
    /// 局外维修（R325、R326 局外不用等、R330 大厅里点“维修”，也可以切成自动）：按零件存着的耐久（产区里每块零件一个 0 到 1 的数）算要花多少、修多少。
    /// 服务器修、客户端显示价钱走同一段。素材不够时每种素材各修各的（R335；R327 没修好只出现在仓库没素材的时候）。
    /// </summary>
    public static class ZoneRepair
    {
        /// <summary>全修好要多少（按素材序号，带小数）：每块零件 价钱 × (1 − 耐久) × RepairPriceScale。</summary>
        public static float[] Need(Blueprint layout, float[] health, MatchRuleSet rules)
        {
            var need = new float[rules.Materials.Length];
            if (health == null) return need;
            if (health.Length != layout.Parts.Length) throw new ArgumentException("the zone stores health for " + health.Length + " parts; its fortress has " + layout.Parts.Length);
            for (int i = 0; i < health.Length; i++) { int m, c; PartCost.Of(layout.Parts[i], rules, out m, out c); need[m] += c * (1f - health[i]) * rules.Pve.Fort.RepairPriceScale; }
            return need;
        }

        /// <summary>
        /// 用仓库修（ARC-R335，用户 2026-12-14：缺素材时每种素材各修各的）：每块零件看它自己那种素材——够就修好，不够就修回缺口里付得起的那几成。
        /// 花的记进同一本账（Charge）。health 原地改；返回有没有修动。
        /// </summary>
        public static bool Apply(Blueprint layout, float[] health, int[] have, float[] owed, MatchRuleSet rules)
        {
            var need = Need(layout, health, rules);
            var share = new float[need.Length]; var spent = new float[need.Length]; bool any = false;
            for (int m = 0; m < need.Length; m++)
            {
                if (need[m] <= 0f) continue;
                share[m] = Math.Min(1f, Math.Max(0f, have[m] - owed[m]) / need[m]);
                spent[m] = need[m] * share[m];
                if (share[m] > 0f) any = true;
            }
            if (!any) return false;
            for (int i = 0; i < health.Length; i++)
            {
                int m, c; PartCost.Of(layout.Parts[i], rules, out m, out c);
                health[i] = share[m] >= 1f ? 1f : health[i] + (1f - health[i]) * share[m];
            }
            Charge(have, owed, spent);
            return true;
        }

        /// <summary>
        /// 维修的账（ARC-R333 按一份的比例扣；局内、局外同一本）：花掉的 spent（带小数）记进 owed，攒满一份就从仓库 have 里少一份，零头留在 owed 里。
        /// 仓库里不够扣的那部分留在 owed 里欠着。
        /// </summary>
        public static void Charge(int[] have, float[] owed, float[] spent)
        {
            for (int m = 0; m < have.Length; m++)
            {
                float total = owed[m] + spent[m];
                int whole = Math.Min(have[m], (int)Math.Floor(total + 1e-4f));
                have[m] -= whole; owed[m] = Math.Max(0f, total - whole);
            }
        }

        /// <summary>每栋开局的耐久（R324）：一栋里各块零件存着的耐久取平均（Claude 先定：加建以后一栋里可能混着新旧零件）。全满时返回 null（不用传）。</summary>
        public static float[] PerBuilding(Blueprint layout, float[] health)
        {
            if (health == null) return null;
            var baked = Bake.Run(layout, new Vec3(0f, 0f, 0f));
            var sum = new float[baked.Units.Length]; var count = new int[baked.Units.Length]; bool damaged = false;
            for (int i = 0; i < health.Length; i++) { sum[baked.UnitOfSolid[i]] += health[i]; count[baked.UnitOfSolid[i]]++; if (health[i] < 1f) damaged = true; }
            if (!damaged) return null;
            for (int u = 0; u < sum.Length; u++) sum[u] /= count[u];
            return sum;
        }

        /// <summary>对局结束：每栋的耐久写回它的每块零件（R324）。</summary>
        public static float[] PerPart(Blueprint layout, float[] buildingHealth)
        {
            var baked = Bake.Run(layout, new Vec3(0f, 0f, 0f));
            if (buildingHealth.Length != baked.Units.Length) throw new ArgumentException("the match reported " + buildingHealth.Length + " buildings; the zone's fortress has " + baked.Units.Length);
            var h = new float[layout.Parts.Length];
            for (int i = 0; i < h.Length; i++) h[i] = buildingHealth[baked.UnitOfSolid[i]];
            return h;
        }

        public static string ListText(float[] v)
        {
            if (v == null) return "";
            var s = new string[v.Length];
            for (int k = 0; k < v.Length; k++) s[k] = FloatText.Of(v[k]);   // 读回来是同一个数：很小的耐久不会被写成 0（废墟）
            return string.Join(",", s);
        }

        public static float[] ParseHealth(string text, int parts)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var h = FloatText.ParseList(text, "stored health");
            if (h.Length != parts) throw new FormatException("stored health lists " + h.Length + " parts; the fortress has " + parts);
            return h;
        }
    }
}
