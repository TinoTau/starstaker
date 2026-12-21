// 产区的供电计划（STN-R67 第 3 步“供电分配”，NPC-03“玩家决定……供电分配”；用户 2026-12-20：每座设施一行、能关、排断电先后）。
//   关：这一栋不用电、不工作（能源设施关了就不发电）。
//   先后：排过的建筑照玩家排的一栋一栋给电，排在前面的先保；没排过的接在后面，照原来的规矩（按级别：传送门 > 悬浮 > 移动 > 外墙武器 > 车间 > 其他，同一级按建筑编号，ARC-R54）。
//   没有计划（一栋都没关、没排）时和以前逐项相同。
// 计划按“这栋建筑里序号最小的那块零件的位置”认建筑，不按建筑编号：加建、拆掉别的建筑以后编号会变，位置不变，计划不用跟着改；
// 对不上任何一栋的条目（那一栋拆了）不起作用。几间指挥室各是各的一行（STN-R83“指挥室传送门能源各算各的”）。
// 写法（存在产区里、带进对局 Pve.Fort.PowerPlan）：逗号分隔，每条 “x:z:先后:关”——位置两位小数；先后 0 是没排、1 起是第几个；关 1 是关着。空的是没有计划。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace StarStaker.Sim
{
    public struct PowerEntry { public float X, Z; public int Rank; public bool Off; }

    /// <summary>面板上的一行：一栋发电或用电的建筑。</summary>
    public sealed class PowerRow
    {
        public int Building; public float X, Z;
        public PartClass Class; public FacilityKind Kind;
        /// <summary>完好时发多少、用多少（用电含粘在它上面的武器、门、机关和浮空组件）。指挥室另按绑了载具的传送门扇数耗电（Portals 为 true；对局里才知道几扇）。</summary>
        public float Makes, Uses; public bool Portals;
        public PowerClass Level;
        public int Rank; public bool Off;
    }

    public static class ZonePower
    {
        const float Match = 0.05f;   // 位置差这么多以内算同一栋（写出来是两位小数）

        /// <summary>第 b 栋建筑拿什么认：它里面序号最小的那块零件的位置。</summary>
        public static Vec2 KeyOf(Baked fort, int b)
        {
            for (int i = 0; i < fort.UnitOfSolid.Length; i++) if (fort.UnitOfSolid[i] == b) return new Vec2(fort.Parts[i].Pos.X + fort.Origin.X, fort.Parts[i].Pos.Z + fort.Origin.Z);
            throw new ArgumentOutOfRangeException("b", "the fortress has " + fort.Units.Length + " buildings, got " + b);
        }

        public static PowerEntry[] Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return new PowerEntry[0];
            string[] items = text.Split(','); var list = new PowerEntry[items.Length]; var inv = CultureInfo.InvariantCulture;
            for (int k = 0; k < items.Length; k++)
            {
                string[] w = items[k].Split(':'); float x, z; int rank;
                if (w.Length != 4 || !float.TryParse(w[0], NumberStyles.Float, inv, out x) || !float.TryParse(w[1], NumberStyles.Float, inv, out z) || !int.TryParse(w[2], NumberStyles.None, inv, out rank) || (w[3] != "0" && w[3] != "1"))
                    throw new FormatException("a power plan entry is x:z:rank:off (off is 0 or 1), got '" + items[k] + "'");
                list[k] = new PowerEntry { X = x, Z = z, Rank = rank, Off = w[3] == "1" };
            }
            return list;
        }

        public static string ToText(IList<PowerEntry> plan)
        {
            var sb = new System.Text.StringBuilder(); var inv = CultureInfo.InvariantCulture;
            for (int k = 0; k < plan.Count; k++)
                sb.Append(k > 0 ? "," : "").Append(plan[k].X.ToString("0.##", inv)).Append(':').Append(plan[k].Z.ToString("0.##", inv)).Append(':').Append(plan[k].Rank.ToString(inv)).Append(':').Append(plan[k].Off ? '1' : '0');
            return sb.ToString();
        }

        /// <summary>计划对到每栋建筑上：rank[b]（0 是没排）、off[b]。对不上的条目不管；同一栋对上几条取第一条。</summary>
        public static void Resolve(Baked fort, PowerEntry[] plan, int[] rank, bool[] off)
        {
            int n = fort.Units.Length;
            for (int b = 0; b < n; b++) { rank[b] = 0; off[b] = false; }
            if (plan.Length == 0) return;
            for (int b = 0; b < n; b++)
            {
                Vec2 key = KeyOf(fort, b);
                for (int k = 0; k < plan.Length; k++)
                    if (Math.Abs(plan[k].X - key.X) < Match && Math.Abs(plan[k].Z - key.Z) < Match) { rank[b] = plan[k].Rank; off[b] = plan[k].Off; break; }
            }
        }

        /// <summary>排过先后的建筑，按先后（先后一样的按建筑编号）。</summary>
        public static int[] Ranked(int[] rank)
        {
            var list = new List<int>();
            for (int b = 0; b < rank.Length; b++) if (rank[b] > 0) list.Add(b);
            list.Sort((a, b) => rank[a] != rank[b] ? rank[a].CompareTo(rank[b]) : a.CompareTo(b));
            return list.ToArray();
        }

        /// <summary>
        /// 面板上的行：每栋发电或用电的建筑一行（指挥室也算：它按传送门耗电），按此刻生效的先后——排过的在前（照排的），没排过的在后（照级别、编号）。
        /// 对局里给电走的是同一个先后（Simulation.StepFortPower）。
        /// </summary>
        public static PowerRow[] Rows(Blueprint layout, string plan, MatchRuleSet rules)
        {
            if (layout.Parts.Length == 0) return new PowerRow[0];
            var fort = Bake.Run(layout, new Vec3(0f, 0f, 0f)); int n = fort.Units.Length;
            var rank = new int[n]; var off = new bool[n];
            Resolve(fort, Parse(plan), rank, off);
            var rows = new List<PowerRow>();
            for (int b = 0; b < n; b++)
            {
                var u = fort.Units[b]; PowerClass cls; Vec2 key = KeyOf(fort, b);
                float uses = Simulation.BuildingPower(fort, b, rules, out cls), hover = Simulation.FloatPower(fort, b, rules);
                var row = new PowerRow { Building = b, X = key.X, Z = key.Z, Class = u.Class, Kind = u.Kind, Uses = uses + hover, Level = hover > 0f ? PowerClass.Hover : cls,
                    Makes = u.Kind == FacilityKind.Energy ? rules.Pve.Fort.EnergyOutput : 0f, Portals = u.Class == PartClass.Facility && u.Kind == FacilityKind.Command, Rank = rank[b], Off = off[b] };
                if (row.Portals) row.Level = PowerClass.Portal;
                if (row.Makes > 0f || row.Uses > 0f || row.Portals) rows.Add(row);
            }
            rows.Sort((a, b) =>
            {
                if ((a.Rank > 0) != (b.Rank > 0)) return a.Rank > 0 ? -1 : 1;
                if (a.Rank != b.Rank) return a.Rank.CompareTo(b.Rank);
                if (a.Level != b.Level) return ((int)a.Level).CompareTo((int)b.Level);
                return a.Building.CompareTo(b.Building);
            });
            return rows.ToArray();
        }

        /// <summary>行写回计划：只留关着的、排过的；排过的重新编成 1、2、3……（照行里的先后）。</summary>
        public static string ToPlan(IList<PowerRow> rows)
        {
            var ranked = new List<PowerRow>();
            foreach (var r in rows) if (r.Rank > 0) ranked.Add(r);
            ranked.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Building.CompareTo(b.Building));
            var plan = new List<PowerEntry>(); var byBuilding = new List<PowerRow>(rows);
            byBuilding.Sort((a, b) => a.Building.CompareTo(b.Building));   // 写出来按建筑编号：同一份计划不管行怎么排，写法一样
            foreach (var r in byBuilding)
            {
                int place = ranked.IndexOf(r) + 1;
                if (place > 0 || r.Off) plan.Add(new PowerEntry { X = r.X, Z = r.Z, Rank = place, Off = r.Off });
            }
            return ToText(plan);
        }

        /// <summary>存之前过一遍（服务器收到客户端发来的计划）：写法不对抛 FormatException；对不上任何一栋的条目丢掉；先后重新编号。返回规整以后的写法。</summary>
        public static string Clean(Blueprint layout, string plan, MatchRuleSet rules) { Parse(plan); return ToPlan(Rows(layout, plan, rules)); }

        /// <summary>照计划算全部完好时的发电和用电：关着的不发、不用（面板上那两个数；传送门的电对局里才有，不在里面）。</summary>
        public static void Totals(Blueprint layout, string plan, MatchRuleSet rules, out float supply, out float demand)
        {
            supply = 0f; demand = 0f;
            foreach (var r in Rows(layout, plan, rules)) if (!r.Off) { supply += r.Makes; demand += r.Uses; }
        }
    }
}
