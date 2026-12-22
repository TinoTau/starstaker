// 产区管理面板上的数（STN-R67 第 1 步）：一个产区存着的内容（ZoneState）算成面板要写的那几样——
// 文明等级、外墙几段、设施几座、耐久几成、全修好要多少、哪种素材不够、发电和用电、还缺什么。
// 空间站银行里的产区管理柜台和产区指挥室里的管理面板读的是同一份（客户端只管画）；发电用电、价钱都来自现成的 FortSpec、ZoneRepair，不另算一遍。
using System;

namespace StarStaker.Sim
{
    public sealed class ZoneSummary
    {
        /// <summary>这颗星球的文明等级（STN-R54：星球定的）；还没有产区（Slot 无效）是 0。</summary>
        public int Civ;
        /// <summary>产区里有没有立着东西（ARC-R320：新产区没有初始堡垒）。没有时下面几样都是 0。</summary>
        public bool Built;
        public int Parts, Walls, Facilities;
        /// <summary>全部零件耐久的平均（0 到 1；没受过损伤是 1）。</summary>
        public float Health01 = 1f;
        /// <summary>全修好要多少（按素材序号，带小数；ARC-R333）。</summary>
        public float[] Need;
        /// <summary>哪种素材仓库里不够修（扣掉维修账上还没结的零头，ARC-R335）。</summary>
        public bool[] Short;
        /// <summary>
        /// 全部完好时的发电和用电（FortSpec）；有供电计划时关着的不算（ZonePower.Totals）。
        /// 用电里算上传送门（STN-R122.3“直接算成一个数”）：产区收着车、有载具车间（车位）时，开局停到车位上的那一台绑在每间开着的指挥室的传送门上，
        /// 每间多耗 PortalPower——和游历、对局开局时模拟算的一样（FortPower.PowerWanted）。之后再开出去的车另算（那是局里的事）。
        /// </summary>
        public float Supply, Demand;
        /// <summary>还缺什么才能开局（没有能源设施、没有指挥室、电不够；FortSpec.Missing）。</summary>
        public string[] Missing = new string[0];
        /// <summary>
        /// 还在建的零件有几块、最慢的一块还要多少秒（STN-R72.2；没有在建的都是 0）。还在建的不算数：外墙几段、设施几座、发电用电、还缺什么都只看建好的零件。
        /// </summary>
        public int BuildingParts; public float BuildLeftSec;
        public bool Damaged { get { return Health01 < 1f; } }

        public static ZoneSummary Of(ZoneState z, MatchRuleSet rules)
        {
            if (z == null) throw new ArgumentNullException("z");
            var s = new ZoneSummary { Civ = z.Slot.Valid ? ColonyWorld.CivLevelOf(z.Slot) : 0, Parts = z.Layout.Parts.Length, Need = new float[rules.Materials.Length], Short = new bool[rules.Materials.Length] };
            s.Built = s.Parts > 0;
            if (!s.Built) return s;
            var done = z.Layout;
            if (z.BuildLeft != null)
            {
                var keep = new System.Collections.Generic.List<int>();
                for (int i = 0; i < z.BuildLeft.Length; i++) { if (z.BuildLeft[i] > 0f) { s.BuildingParts++; s.BuildLeftSec = Math.Max(s.BuildLeftSec, z.BuildLeft[i]); } else keep.Add(i); }
                done = keep.Count == 0 ? null : BuildPiece.Keep(z.Layout, keep);
            }
            if (done != null)
            {
                var spec = FortSpec.Of(done, rules, null, true);
                s.Walls = spec.Walls; s.Facilities = spec.Facilities; s.Supply = spec.Supply; s.Demand = spec.Demand; s.Missing = spec.Missing.ToArray();
                if (!string.IsNullOrEmpty(z.Power)) ZonePower.Totals(done, z.Power, rules, out s.Supply, out s.Demand);
                if (z.Cars > 0 && spec.VehicleWorkshops > 0)
                {
                    int rooms = 0;
                    foreach (var r in ZonePower.Rows(done, z.Power ?? "", rules)) if (r.Portals && !r.Off) rooms++;
                    s.Demand += rooms * rules.Pve.Fort.Command.PortalPower;
                }
                if (z.Live) { s.Supply = z.LiveSupply; s.Demand = z.LiveDemand; }   // 有房间开着：用那里此刻的数（STN-R123.1 实时更新）
            }
            if (z.Health == null) return s;
            float sum = 0f; foreach (float h in z.Health) sum += h;
            s.Health01 = sum / z.Health.Length;
            s.Need = ZoneRepair.Need(z.Layout, z.Health, rules);
            for (int m = 0; m < s.Need.Length; m++) s.Short[m] = s.Need[m] > z.Materials[m] - (z.RepairOwed == null ? 0f : z.RepairOwed[m]);
            return s;
        }
    }

    /// <summary>
    /// 玩家给自己的产区起名字的规矩（STN-R70）。占位（Claude 先定）：去掉两头的空白以后 1 到 MaxLength 个字，不能有换行之类的控制字符；空的是不起名（用回标准名字）。
    /// 名字可以和别人的重复（哪一个产区始终由“星球 + 编号”定）。服务器存之前、客户端发之前都过这一处。
    /// </summary>
    public static class ZoneNaming
    {
        public const int MaxLength = 12;
        public static string Clean(string name)
        {
            string n = (name ?? "").Trim();
            if (n.Length > MaxLength) throw new ArgumentException("a zone name is at most " + MaxLength + " characters; got " + n.Length);
            foreach (char c in n) if (char.IsControl(c)) throw new ArgumentException("a zone name cannot hold line breaks or other control characters");
            return n;
        }
        /// <summary>界面上写的名字：起了名字的写“名字（标准名字）”，没起的只写标准名字。</summary>
        public static string Shown(ZoneId z, string name, bool zh) { string std = ColonyWorld.NameOf(z, zh); return string.IsNullOrEmpty(name) ? std : name + (zh ? "（" + std + "）" : " (" + std + ")"); }
    }
}
