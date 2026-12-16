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
            if (kept.RobotShown != null)
            {
                int u = Array.FindIndex(Rules.Units, d => d.Name == kept.RobotShown);
                if (u >= 0) Sim.ShowcaseUnit = u; else skipped.Add("showcase robot '" + kept.RobotShown + "' is not a unit of this match");
            }
            var vehicleUnits = new List<int>(); int shownAt = -1;
            var vehicles = kept.Vehicles ?? new string[0];
            for (int k = 0; k < vehicles.Length; k++)
            {
                try { vehicleUnits.Add(Rules.AddVehicleUnit(Blueprint.Parse(vehicles[k]))); if (k == kept.Shown) shownAt = vehicleUnits.Count - 1; }
                catch (Exception e) when (e is FormatException || e is ArgumentException || e is InvalidOperationException) { skipped.Add("a vehicle could not be used: " + e.Message); }
            }
            Sim.PlaceKept(robotUnits.ToArray());
            if (Simulation.VehicleSlotCount(Rules) > 0) Sim.ParkKept(vehicleUnits.ToArray(), shownAt, kept.ShownByLandlord);
            return skipped;
        }

        /// <summary>这一号产区主人的身份（服务器开房间时给；不是谁的产区是 null）：他进场时告诉模拟他是哪个席位（停车场记“地主最后开过的一台”，TPL-R44）。</summary>
        public string LandlordKey;

        string[] UnitNames(int[] units) { var names = new string[units.Length]; for (int k = 0; k < units.Length; k++) names[k] = Rules.Units[units[k]].Name; return names; }

        string[] VehicleTexts(int[] units) { var texts = new string[units.Length]; for (int k = 0; k < units.Length; k++) texts[k] = Rules.Units[units[k]].Vehicle.ToText(); return texts; }
    }
}
