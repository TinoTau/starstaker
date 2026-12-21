// 对局宿主：载具和机器人留在产区上（对局模版 5f-3，TPL-R17、R37、R41；模拟那一段在 ZoneKeep.cs、ZoneGarage.cs）。
// 存的时候机器人记兵种的名字、载具记蓝图文字（规则集里的单位编号每局不一样）；开局时换回这一局的单位：载具按蓝图加成这一局的单位（和对局里造车同一个 AddVehicleUnit），
// 中途进来的人在欢迎消息之后照样收到这些载具单位（SendVehicleDef）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>
        /// 开局时把这一号产区上留着的摆回来（服务器开房间后、有人进来之前调）：机器人摆到机器人车间旁边（只在 PvE 对局里；对局之外机器人收着，TPL-R49）；
        /// 载具收进停车场，车位上停该停的那一台（TPL-R44）；展示位上站最后造或摆的那一种机器人（TPL-R50）。
        /// 这一局没有的兵种、读不了或不合规矩的载具跳过，不让整局开不起来：返回跳过了哪些（给服务器写日志；都摆了是空的）。
        /// </summary>
        public List<string> PlaceKept(ZoneKeeps kept)
        {
            if (sessionList.Count > 0) throw new InvalidOperationException("kept robots and vehicles go in before anyone joins");
            var skipped = new List<string>();
            var robotUnits = new List<int>();
            foreach (string name in kept.Robots ?? new string[0])
            {
                int u = Array.FindIndex(Rules.Units, d => d.Name == name);
                if (u < 0) { skipped.Add("robot '" + name + "' is not a unit of this match"); continue; }
                robotUnits.Add(u);
            }
            if (kept.RobotShown != null && !Rules.Pve.Pvp)   // 产区 PvP 里模特收着（TPL-R79）
            {
                int u = Array.FindIndex(Rules.Units, d => d.Name == kept.RobotShown);
                if (u >= 0) Sim.ShowcaseUnit = u; else skipped.Add("showcase robot '" + kept.RobotShown + "' is not a unit of this match");
            }
            var vehicleUnits = new List<int>(); var stored = new List<int>(); int shownAt = -1;
            keptStored.Clear();
            var vehicles = kept.Vehicles ?? new string[0];
            for (int k = 0; k < vehicles.Length; k++)
            {
                try { vehicleUnits.Add(Rules.AddVehicleUnit(Blueprint.Parse(vehicles[k]))); stored.Add(k); if (k == kept.Shown) shownAt = vehicleUnits.Count - 1; }
                catch (Exception e) when (Unreadable(e)) { skipped.Add("a vehicle could not be used: " + e.Message); }
            }
            Sim.PlaceKept(robotUnits.ToArray());
            if (Simulation.VehicleSlotCount(Rules) > 0)
            {
                var seqs = Sim.ParkKept(vehicleUnits.ToArray(), shownAt, kept.ShownByLandlord);
                for (int k = 0; k < seqs.Length; k++) if (seqs[k] > 0) keptStored[seqs[k]] = stored[k];
            }
            landlordShownSeen = Sim.ShownByLandlord ? Sim.ShownSeq : -1;
            return skipped;
        }

        /// <summary>开局收进停车场的、上一局留下来的车：模拟里的第几台（ShownSeq）→ 存着的第几台（读不了的蓝图跳过以后，两边的下标对不上）。</summary>
        readonly Dictionary<int, int> keptStored = new Dictionary<int, int>();
        int landlordShownSeen = -1;
        /// <summary>
        /// 地主坐进了上一局留下来的哪一台（存着的第几台）：一坐进去就告诉服务器（游历没有结算，TPL-R44）。原来等房间关掉时按模拟里的下标存：
        /// 读不了的蓝图跳过以后会对错车，房间异常关闭、服务器重启时就丢了（代码审查 12-17 第三节）。这一局新造的车不在存着的里面，不报。
        /// </summary>
        public Action<int> LandlordDroveKept;

        void CheckLandlordDrove()
        {
            if (LandlordDroveKept == null || !Sim.ShownByLandlord || Sim.ShownSeq == landlordShownSeen) return;
            landlordShownSeen = Sim.ShownSeq;
            int k; if (keptStored.TryGetValue(Sim.ShownSeq, out k)) LandlordDroveKept(k);
        }

        /// <summary>这一号产区主人的身份（服务器开房间时给；不是谁的产区是 null）：他进场时告诉模拟他是哪个席位（停车场记“地主最后开过的一台”，TPL-R44）。</summary>
        public string LandlordKey;
        /// <summary>占领无主产区的那一局是谁登记占领的（服务器开房间时给；别的房间是 null）。这一局里他就是“地主”：当场建造花的是他的仓库。</summary>
        public string ClaimerKey;
        /// <summary>这个人的仓库押到这一局打完（地主、登记占领的人）；别人只在局里的时候押着（TPL-R75）。</summary>
        bool HeldToTheEnd(string key) { return key != null && (key == LandlordKey || key == ClaimerKey); }

        /// <summary>读不了的蓝图抛的那几种异常（存的时候的格式后来改了等）：留下来的车、当场建造取蓝图都按这一条接住，不让它关掉整个房间。</summary>
        public static bool Unreadable(Exception e) { return e is FormatException || e is ArgumentException || e is InvalidOperationException || e is OverflowException; }

        string[] UnitNames(int[] units) { var names = new string[units.Length]; for (int k = 0; k < units.Length; k++) names[k] = Rules.Units[units[k]].Name; return names; }

        string[] VehicleTexts(int[] units) { var texts = new string[units.Length]; for (int k = 0; k < units.Length; k++) texts[k] = Rules.Units[units[k]].Vehicle.ToText(); return texts; }
    }
}
