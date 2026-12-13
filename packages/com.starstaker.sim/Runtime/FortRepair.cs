// 堡垒的损伤与维修（ARC-R323 至 R331，用户 2026-12-14 09:28、09:41）：
//   R324 打坏多少留多少（结算后存在产区里，下一局按存着的开局：Pve.Fort.StartHealth）；
//   R325 按零件价钱的比例修：修回一栋的 x 成，花这一栋零件价钱的 x 成（FortCost；倍数 RepairPriceScale 占位为 1）；
//   R328 局内不会自动修：只有己方玩家在建筑附近才修，头上出现维修标志，每秒恢复 4%（RepairNearPerSec）；
//   R329 局内修花的是地主仓库的素材：开局时带进对局（Pve.Fort.RepairStock），局内修了多少（RepairSpent）结算时从仓库扣；仓库带进来的用完了就不修。
// 被打成废墟的建筑局内修不回来（Claude 先定：废墟复活会让刚冲进去的人卡在墙里；局外修，见 ZoneRepair）。
using System;
using System.Globalization;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>局内维修花掉的素材（按序号，带小数；结算时向上取整从地主仓库扣，R329）。</summary>
        public float[] RepairSpent = new float[0];
        /// <summary>这一 tick 正在修的建筑（位掩码）：头上画维修标志（R328），随 PvE 快照发给客户端。</summary>
        public int FortRepairMask;
        float[] repairStock = new float[0];     // 开局时从地主仓库带进来的素材（R329）
        float[][] buildingPrice;                // 每栋零件价钱合计，按素材序号（R325）

        /// <summary>开局：按存着的损伤给每栋设耐久（R324），读进带来的维修素材（R329），算每栋的价钱。建筑实体刚生成之后调。</summary>
        void InitFortRepair()
        {
            var f = Rules.Pve.Fort; int n = Terrain.FortBuildings, mats = Rules.Materials.Length;
            RepairSpent = new float[mats]; repairStock = new float[mats]; FortRepairMask = 0;
            buildingPrice = new float[n][];
            for (int k = 0; k < n; k++) buildingPrice[k] = new float[mats];
            for (int i = 0; i < Terrain.Fort.Parts.Length; i++)
            {
                int m, c; FortCost.Of(Terrain.Fort.Parts[i], Rules, out m, out c);
                buildingPrice[Terrain.Fort.UnitOfSolid[i]][m] += c * f.RepairPriceScale;
            }
            float[] stock = ParseList(f.RepairStock, "Pve.Fort.RepairStock");
            if (stock.Length != 0 && stock.Length != mats) throw new ArgumentException("Pve.Fort.RepairStock lists " + stock.Length + " materials; the game has " + mats);
            for (int m = 0; m < stock.Length; m++) repairStock[m] = stock[m];
            float[] health = ParseList(f.StartHealth, "Pve.Fort.StartHealth");
            if (health.Length == 0) return;
            if (health.Length != n) throw new ArgumentException("Pve.Fort.StartHealth lists " + health.Length + " buildings; the fortress has " + n);
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield; int mask = Terrain.FortBuildingMask;
            for (int k = 0; k < n; k++)
            {
                if (health[k] < 0f || health[k] > 1f) throw new ArgumentException("Pve.Fort.StartHealth: building " + k + " is at " + health[k] + "; health is 0 to 1");
                int e = octFirst + k;
                E[e].Shield = full * health[k];
                // 上一局打成废墟、还没修的：开局就是废墟（不发“被毁”事件，不算这一局毁的；全是废墟时时间到算失败，见 TimeUp）
                if (health[k] <= 0f) { E[e].Alive = false; FortDown[k] |= BuildingDown.Destroyed; mask &= ~(1 << k); }
            }
            Terrain.SetFortBuildings(mask);
            StepFortPower();   // 废墟不工作、不用电
        }

        static float[] ParseList(string text, string what)
        {
            if (string.IsNullOrEmpty(text)) return new float[0];
            string[] parts = text.Split(',');
            var v = new float[parts.Length];
            for (int k = 0; k < parts.Length; k++)
                if (!float.TryParse(parts[k], NumberStyles.Float, CultureInfo.InvariantCulture, out v[k])) throw new ArgumentException(what + ": '" + parts[k] + "' is not a number");
            return v;
        }

        /// <summary>局内维修（R328）：每栋受损、没被毁的建筑，附近有活着的己方玩家就按 RepairNearPerSec 回耐久，花带进来的素材（R325、R329）；素材不够就修到够为止。</summary>
        void StepFortRepair()
        {
            FortRepairMask = 0;
            var f = Rules.Pve.Fort; int n = Terrain.FortBuildings;
            if (n == 0 || f.RepairNearPerSec <= 0f) return;
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield, dt = 1f / Rules.TickHz, reach = f.RepairReach;
            for (int k = 0; k < n; k++)
            {
                int e = octFirst + k;
                if (!E[e].Alive || E[e].Shield >= full) continue;
                var u = Terrain.Fort.Units[k];
                bool near = false;
                for (int q = 0; q < SlotEntity.Length && !near; q++)
                {
                    int p = SlotEntity[q];
                    if (!E[p].Alive || !E[p].Deployed || E[p].Kind != EntityKind.Player || E[p].Faction != Rules.Pve.Defenders) continue;
                    float dx = Math.Max(0f, Math.Max(u.Min.X - E[p].M.Pos.X, E[p].M.Pos.X - u.Max.X));
                    float dz = Math.Max(0f, Math.Max(u.Min.Z - E[p].M.Pos.Z, E[p].M.Pos.Z - u.Max.Z));
                    near = dx * dx + dz * dz <= reach * reach;
                }
                if (!near) continue;
                float frac = Math.Min(f.RepairNearPerSec * dt, 1f - E[e].Shield / full);
                var price = buildingPrice[k];
                for (int m = 0; m < price.Length; m++)
                    if (price[m] > 0f) frac = Math.Min(frac, Math.Max(0f, repairStock[m] - RepairSpent[m]) / price[m]);
                if (frac <= 0f) continue;   // 带进来的素材用完了：不修，也不亮标志
                for (int m = 0; m < price.Length; m++) RepairSpent[m] += price[m] * frac;
                E[e].Shield = Math.Min(full, E[e].Shield + frac * full);
                FortRepairMask |= 1 << k;
            }
        }

        /// <summary>每栋此刻的耐久（0 到 1）：结算时存进产区（R324）。</summary>
        public float[] FortBuildingHealth()
        {
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
            var h = new float[Terrain.FortBuildings];
            for (int k = 0; k < h.Length; k++) { int e = octFirst + k; h[k] = E[e].Alive ? Math.Max(0f, Math.Min(1f, E[e].Shield / full)) : 0f; }
            return h;
        }
    }

    /// <summary>
    /// 局外维修（R325、R326 局外不用等、R330 大厅里点“维修”，也可以切成自动）：按零件存着的耐久（产区里每块零件一个 0 到 1 的数）算要花多少、修多少。
    /// 服务器修、客户端显示价钱走同一段。素材不够时所有零件修回同样的比例（够多少修多少，R327 没修好只出现在仓库没素材的时候）。
    /// </summary>
    public static class ZoneRepair
    {
        /// <summary>全修好要多少（按素材序号，带小数）：每块零件 价钱 × (1 − 耐久) × RepairPriceScale。</summary>
        public static float[] Need(Blueprint layout, float[] health, MatchRuleSet rules)
        {
            var need = new float[rules.Materials.Length];
            if (health == null) return need;
            if (health.Length != layout.Parts.Length) throw new ArgumentException("the zone stores health for " + health.Length + " parts; its fortress has " + layout.Parts.Length);
            for (int i = 0; i < health.Length; i++) { int m, c; FortCost.Of(layout.Parts[i], rules, out m, out c); need[m] += c * (1f - health[i]) * rules.Pve.Fort.RepairPriceScale; }
            return need;
        }

        /// <summary>
        /// 用仓库里的 have 修：都够就全修好；不够就按最紧的那种素材算出能修回缺口的几成，所有零件修回同样的几成。
        /// 返回扣多少（按序号，整数：缺口 × 比例向上取整，不超过仓库里有的），health 原地改。
        /// </summary>
        public static int[] Apply(Blueprint layout, float[] health, int[] have, MatchRuleSet rules)
        {
            var need = Need(layout, health, rules);
            var pay = new int[need.Length];
            float t = 1f;
            for (int m = 0; m < need.Length; m++) { int whole = (int)Math.Ceiling(need[m] - 1e-4f); if (whole > 0) t = Math.Min(t, (float)have[m] / whole); }
            if (t <= 0f) return pay;
            for (int m = 0; m < need.Length; m++) { int whole = (int)Math.Ceiling(need[m] - 1e-4f); pay[m] = Math.Min(have[m], (int)Math.Ceiling(whole * t - 1e-4f)); }
            for (int i = 0; i < health.Length; i++) health[i] = t >= 1f ? 1f : health[i] + (1f - health[i]) * t;
            return pay;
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
            for (int k = 0; k < v.Length; k++) s[k] = v[k].ToString("0.####", CultureInfo.InvariantCulture);
            return string.Join(",", s);
        }

        public static float[] ParseHealth(string text, int parts)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] p = text.Split(',');
            if (p.Length != parts) throw new FormatException("stored health lists " + p.Length + " parts; the fortress has " + parts);
            var h = new float[p.Length];
            for (int k = 0; k < p.Length; k++) h[k] = float.Parse(p[k], NumberStyles.Float, CultureInfo.InvariantCulture);
            return h;
        }
    }
}
