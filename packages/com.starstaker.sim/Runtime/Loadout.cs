// 装备与词条（V0.27.2，GDD-05）：一名玩家穿了哪七件，每件上有哪些词条、属于哪一套；合不合规；合起来是多少属性、几件套。
//
// 数据在这里，效果不在这里：属性的效果在 EquipRules 与读它的那几处（MaxShieldOf、Regen、充能、移速），套装的效果在 Secondary.cs。
// 这一层只回答三个问题：这身装备合法吗（EquipRules.Check）；六种属性各几级（EquipRules.Totals）；当前副武器的 A 套、B 套各算几件（EquipRules.SetPieces）。
// 穿上去只有一个入口：Simulation.Wear。
// 文本写法（工具、测试、数据收集都用这一种，Loadout.Parse 与 ToString 互为逆运算），各件之间用分号：
//   helmet:A:speed2+shield3:mine-A      防具：部位、档次、词条（属性名加等级，用 + 连接）、所属套装（副武器名-A 或 -B；不属于任何套装写 -）
//   necklace:trait:regen1+speed2:7      特性项链：两条词条（1 级与 2 级），交叉特性的编号
//   necklace:set:mine-B                 套装项链：没有词条，算指定套装的一件
//   weapon:rifle:1-1-0                  主武器：种类，自带的肉鸽等级（范围-速度-追踪）
//   sec:mine                            带的副武器（none 为不带）
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim
{
    public enum Slot { Helmet = 0, Necklace = 1, Armor = 2, Gloves = 3, Legs = 4, Shoes = 5, Weapon = 6, Count = 7 }

    /// <summary>一条词条：哪种属性、几级。</summary>
    public struct Affix
    {
        public int Attr, Level;
        public Affix(int attr, int level) { Attr = attr; Level = level; }
    }

    /// <summary>一件装备。</summary>
    public sealed class Item
    {
        public Slot Slot;
        public int Grade;                     // 防具的档次：0 = A，1 = B，2 = C（GDD-05-R002.1）
        public Affix[] Affixes = new Affix[0];
        public int SetSecondary = -1;         // 防具、套装项链：属于哪种副武器的套装（SecondaryKind）；-1 不属于任何套装
        public int SetSide;                   // 0 = A 套，1 = B 套
        public bool SetNecklace;              // 项链：套装项链（零词条，算一件套装）还是特性项链
        public int CrossTrait = -1;           // 特性项链附带的交叉特性编号（GDD-02-R009 至 R028）。只记录，效果还没有实现
        public int Unit = -1;                 // 主武器：哪种（玩家的单位编号）
        public int RogRange, RogSpeed, RogTrack; // 主武器制造时自带的肉鸽等级（GDD-05-R005）
    }

    /// <summary>一名玩家的一身装备：七个槽位（可以空着）加副武器（副武器另行选择，不占七槽，GDD-05-R001.2）。</summary>
    public sealed class Loadout
    {
        public readonly Item[] Items = new Item[(int)Slot.Count];
        public int Secondary = -1;

        static readonly string[] SlotNames = { "helmet", "necklace", "armor", "gloves", "legs", "shoes", "weapon" };
        static readonly string[] AttrKeys = { "speed", "shield", "regen", "chargespeed", "chargecount", "flight" };
        static readonly string[] SecNames = { "mine", "smoke", "eye", "barrier", "station" };
        static readonly string[] UnitKeys = { "rifle", "sword", "laser", "grenade", "hammer" };
        static readonly int[] UnitIds = { MatchRuleSet.UnitRifle, MatchRuleSet.UnitSword, MatchRuleSet.UnitLaser, MatchRuleSet.UnitGrenade, MatchRuleSet.UnitHammer };

        static ArgumentException Bad(string part, string why) { return new ArgumentException("loadout entry '" + part + "': " + why); }

        static Affix[] ParseAffixes(string text, string part)
        {
            if (text == "" || text == "-") return new Affix[0];
            var list = new List<Affix>();
            foreach (string one in text.Split('+'))
            {
                int digits = 0;
                while (digits < one.Length && char.IsDigit(one[one.Length - 1 - digits])) digits++;
                int attr = Array.IndexOf(AttrKeys, one.Substring(0, one.Length - digits));
                if (attr < 0 || digits == 0) throw Bad(part, "'" + one + "' is not an attribute name followed by a level (attributes: " + string.Join(", ", AttrKeys) + ")");
                list.Add(new Affix(attr, int.Parse(one.Substring(one.Length - digits))));
            }
            return list.ToArray();
        }

        static void ParseSet(string text, string part, Item item)
        {
            if (text == "-" || text == "") return;
            int dash = text.LastIndexOf('-');
            int sec = dash > 0 ? Array.IndexOf(SecNames, text.Substring(0, dash)) : -1;
            string side = dash > 0 ? text.Substring(dash + 1) : "";
            if (sec < 0 || (side != "A" && side != "B")) throw Bad(part, "'" + text + "' is not a set: write a secondary (" + string.Join(", ", SecNames) + ") then -A or -B, or - for no set");
            item.SetSecondary = sec; item.SetSide = side == "A" ? 0 : 1;
        }

        public static Loadout Parse(string text)
        {
            var lo = new Loadout();
            foreach (string raw in text.Split(';'))
            {
                string part = raw.Trim();
                if (part == "") continue;
                string[] f = part.Split(':');
                if (f[0] == "sec")
                {
                    if (f.Length != 2) throw Bad(part, "write sec:<secondary> or sec:none");
                    lo.Secondary = f[1] == "none" ? -1 : Array.IndexOf(SecNames, f[1]);
                    if (lo.Secondary < 0 && f[1] != "none") throw Bad(part, "unknown secondary (secondaries: none, " + string.Join(", ", SecNames) + ")");
                    continue;
                }
                int slot = Array.IndexOf(SlotNames, f[0]);
                if (slot < 0) throw Bad(part, "unknown slot (slots: " + string.Join(", ", SlotNames) + ", and sec)");
                if (lo.Items[slot] != null) throw Bad(part, "the " + f[0] + " slot is filled twice");
                var item = new Item { Slot = (Slot)slot };
                if (slot == (int)Slot.Weapon)
                {
                    string[] rog = f.Length == 3 ? f[2].Split('-') : new string[0];
                    int u = f.Length == 3 ? Array.IndexOf(UnitKeys, f[1]) : -1;
                    if (u < 0 || rog.Length != 3 || !int.TryParse(rog[0], out item.RogRange) || !int.TryParse(rog[1], out item.RogSpeed) || !int.TryParse(rog[2], out item.RogTrack))
                        throw Bad(part, "write weapon:<kind>:<range>-<speed>-<track> (kinds: " + string.Join(", ", UnitKeys) + ")");
                    item.Unit = UnitIds[u];
                }
                else if (slot == (int)Slot.Necklace)
                {
                    if (f.Length == 3 && f[1] == "set") { item.SetNecklace = true; ParseSet(f[2], part, item); }
                    else if (f.Length == 4 && f[1] == "trait" && int.TryParse(f[3], out item.CrossTrait)) item.Affixes = ParseAffixes(f[2], part);
                    else throw Bad(part, "write necklace:set:<set> or necklace:trait:<two affixes>:<cross trait number>");
                }
                else
                {
                    int grade = f.Length == 4 ? "ABC".IndexOf(f[1], StringComparison.Ordinal) : -1;
                    if (grade < 0 || f[1].Length != 1) throw Bad(part, "write <slot>:<grade A, B or C>:<affixes>:<set>");
                    item.Grade = grade; item.Affixes = ParseAffixes(f[2], part); ParseSet(f[3], part, item);
                }
                lo.Items[slot] = item;
            }
            return lo;
        }

        static string AffixText(Affix[] a)
        {
            if (a.Length == 0) return "-";
            var sb = new StringBuilder();
            for (int k = 0; k < a.Length; k++) { if (k > 0) sb.Append('+'); sb.Append(AttrKeys[a[k].Attr]).Append(a[k].Level); }
            return sb.ToString();
        }
        static string SetText(Item it) { return it.SetSecondary < 0 ? "-" : SecNames[it.SetSecondary] + (it.SetSide == 0 ? "-A" : "-B"); }

        public override string ToString()
        {
            var parts = new List<string>();
            for (int s = 0; s < Items.Length; s++)
            {
                var it = Items[s];
                if (it == null) continue;
                if (s == (int)Slot.Weapon) parts.Add("weapon:" + UnitKeys[Array.IndexOf(UnitIds, it.Unit)] + ":" + it.RogRange + "-" + it.RogSpeed + "-" + it.RogTrack);
                else if (s == (int)Slot.Necklace) parts.Add(it.SetNecklace ? "necklace:set:" + SetText(it) : "necklace:trait:" + AffixText(it.Affixes) + ":" + it.CrossTrait);
                else parts.Add(SlotNames[s] + ":" + "ABC"[it.Grade] + ":" + AffixText(it.Affixes) + ":" + SetText(it));
            }
            parts.Add("sec:" + (Secondary < 0 ? "none" : SecNames[Secondary]));
            return string.Join(";", parts);
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>每个席位此刻穿着的一身装备；没有穿过（属性取规则集里的测试值）为 null。数据收集读它。</summary>
        public Loadout[] Worn;

        /// <summary>
        /// 给一名玩家穿上一身装备：不合规则的报错（GDD-05-R002 至 R005）；属性、滞空、套装件数、主武器自带的肉鸽等级随之生效；副武器的更换走 Equip；
        /// 合法切换后护盾全恢复（R008.3）。“只能在堡垒或飞船里换”“60 秒切换冷却”（R008.1、R008.2）由调用它的一层管，这里不管；
        /// 目前只有测试与自动对局在开局时调它，客户端还没有穿装备的操作。
        /// </summary>
        public void Wear(int player, Loadout lo)
        {
            int q = SlotOf[player];
            if (RogMain == null || q < 0) throw new InvalidOperationException("Wear needs a player in a match with the growth line on");
            string problem = Rules.Equip.Check(lo, E[player].Unit, Rules.Growth);
            if (problem != null) throw new ArgumentException("this loadout is not allowed: " + problem);
            int[] total = Rules.Equip.Totals(lo);
            for (int a = 0; a < Attr.Count; a++) Attrs[q][a] = (byte)total[a];
            E[player].M.Flight = (byte)total[Attr.Flight];
            var weapon = lo.Items[(int)Slot.Weapon];
            if (weapon != null) { RogMain[q][Rog.Range] = (byte)weapon.RogRange; RogMain[q][Rog.Speed] = (byte)weapon.RogSpeed; RogMain[q][Rog.Track] = (byte)weapon.RogTrack; }
            int setA, setB;
            Rules.Equip.SetPieces(lo, lo.Secondary, out setA, out setB);
            if (SecKind[q] != lo.Secondary) Equip(player, lo.Secondary, setA, setB);
            else if (lo.Secondary >= 0)
            {
                // 副武器没换：场上的实体与充能都留着（R009.4），只是套装件数可能变了
                Trait traits = Rules.Growth.TraitsFor((SecondaryKind)lo.Secondary, setA, setB);
                RequireImplemented(traits);
                SecTraits[q] = traits;
                SecCharges[q] = Math.Min(SecCharges[q], SecCapacity(q));
            }
            E[player].Shield = MaxShieldOf(player);
            Worn[q] = lo;
        }
    }
}
