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
        public int CrossTrait = -1;           // 特性项链附带的交叉特性编号：规则库的编号减 9（0 是 R009，19 是 R028；见 CrossRules.Decode）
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

        /// <summary>“speed4+shield6”这种写法的属性等级表（装备的词条、机器人的强化都用它）。part 只用在报错里。</summary>
        public static Affix[] ParseAffixes(string text, string part)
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

        /// <summary>这身装备里的每一件各自的文本（不含副武器那一项）：与仓库清单逐件比对用。</summary>
        public List<string> ItemTexts()
        {
            var parts = new List<string>();
            foreach (string part in ToString().Split(';')) if (!part.StartsWith("sec:", StringComparison.Ordinal)) parts.Add(part);
            return parts;
        }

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

    /// <summary>在对局里换装的结果（Simulation.TryWear）。</summary>
    public enum WearResult { Ok = 0, NotInFort = 1, Cooldown = 2, NotOwned = 3, Invalid = 4, NotInMatch = 5 }

    public sealed partial class Simulation
    {
        /// <summary>每个席位此刻穿着的一身装备；没有穿过（属性取规则集里的测试值）为 null。数据收集读它。</summary>
        public Loadout[] Worn;
        /// <summary>每个席位下一次可以换装的 tick（60 秒共享冷却，GDD-05-R008.2）。</summary>
        public int[] SwitchReadyTick;

        /// <summary>这名玩家此刻站的地方能不能换装：自己的堡垒里（PvE），或自己一方的安全区里（PvP 的出生区，相当于飞船）。GDD-05-R008.1。</summary>
        public bool CanSwitchHere(int player)
        {
            if (!E[player].Alive || !E[player].Deployed) return false;
            Vec2 at = E[player].M.Pos;
            if (Rules.Inner.Enabled)
            {
                // 内部世界（ARC-R89，用户 2026-12-12：“只在起点和检查点”）：起点，或者全队开启过的检查点跟前（ARC-R190）
                var course = Terrain.Course; float rr = Rules.Inner.SwitchRadius;
                if (AtMark(player, course.Start, rr)) return true;
                int reached = InnerCheckpoint;
                for (int c = 0; c <= reached && c < course.Checkpoints.Length; c++) if (AtMark(player, course.Checkpoints[c], rr)) return true;
                return false;
            }
            if (Rules.StationCage) return CageBystander(player) && StationProps.NearGearSpot(at);   // 空间站：在笼子外面、站在公共大厅的储物箱跟前才能换，装备制造中心的三张台子跟前也算（TPL-R147）；笼子里不能换（ARE-12、STN-R25）
            if (Rules.Pve.Active && Terrain.HasCommandRoom) return AtCommandBox(player);   // 有指挥室的堡垒：站在储物箱旁才能换（EQP-31、EQP-58“后期会改成在指挥室切换”，ARC-R353）
            if (Rules.Pve.Active)
            {
                Vec2 c = Terrain.FortCentre; float h = Terrain.FortHalf;   // 内置的、编辑器里的那一座就是 HalfSize；产区里落的那一座是它的外包范围（ARC-R316）
                return Math.Abs(at.X - c.X) <= h && Math.Abs(at.Z - c.Z) <= h;
            }
            return PlayerMotor.InsideOwnSafeZone(E[player].M.Room, at, E[player].M.Y, Rules.Zones, E[player].Faction, Terrain);
        }

        /// <summary>这名玩家此刻能不能存取仓库（把装备拿进背包、放回仓库）：能换装的地方；空间站里只认储物箱——制作台跟前只管造和穿（TPL-R158“存取只在储物箱”）。</summary>
        public bool CanStoreHere(int player) { return CanSwitchHere(player) && (!Rules.StationCage || StationProps.Near(E[player].M.Pos, StationUse.Storage)); }

        /// <summary>
        /// 对局里的换装（玩家的操作走这里）：主武器、副武器、防具、项链都只能在堡垒或安全区里换（R008.1；后期改成在指挥室里换。EQP-68：带出堡垒的武器和防具“未充能激活”，在野外只能放在背包里、扔在地上给别人，“必须回堡垒才能装备”），PvP 里主副武器与全部装备共享 60 秒冷却（R008.2），
        /// PvE 里没有冷却（EQP-58：“在PVE中是随时切换，PVP中是60秒冷却”），其余同 Wear。
        /// 不成时什么都不变，why 说明原因。
        /// </summary>
        public WearResult TryWear(int player, Loadout lo, out string why)
        {
            why = "";
            int q = player >= 0 && player < SlotOf.Length ? SlotOf[player] : -1;
            if (RogMain == null || q < 0) { why = "not in a match with equipment"; return WearResult.NotInMatch; }
            if (IsDriving(player)) { why = "leave the vehicle before changing equipment"; return WearResult.NotInFort; }
            if (!CanSwitchHere(player)) { why = Rules.StationCage ? "equipment can only be changed at the storage box in the public hall (outside the cage) or at a bench in the gear forge" : Rules.Inner.Enabled ? "equipment can only be changed at the start or at a checkpoint you have reached" : "equipment can only be changed inside your fortress"; return WearResult.NotInFort; }
            if (Tick < SwitchReadyTick[q]) { why = "equipment was changed a moment ago; wait " + ((SwitchReadyTick[q] - Tick + Rules.TickHz - 1) / Rules.TickHz) + " s"; return WearResult.Cooldown; }
            if (lo.Items[(int)Slot.Weapon] == null) { why = "you need a main weapon: pick one before taking this one off"; return WearResult.Invalid; } // 手上的主武器就是武器格里的那一件实物（EQP-69）
            why = CheckWorn(player, lo);
            if (why != null) return WearResult.Invalid;
            why = "";
            Wear(player, lo);
            // PvE 里在堡垒中随时切换，PvP 里共享 60 秒冷却（EQP-58）
            SwitchReadyTick[q] = Tick + Ticks(Rules.Pve.Active || Rules.Inner.Enabled || Rules.StationCage ? Rules.Equip.SwitchCooldownPveSec : Rules.Equip.SwitchCooldownSec);
            return WearResult.Ok;
        }

        /// <summary>
        /// 给一名玩家穿上一身装备：不合规则的报错（GDD-05-R002 至 R005）；属性、滞空、套装件数、主武器（哪一种、自带的肉鸽等级）随之生效；副武器的更换走 Equip；
        /// 合法切换后护盾全恢复（R008.3）。位置与冷却的限制在 TryWear；这个入口不管它们，供测试与自动对局在开局时用。
        /// </summary>
        public void Wear(int player, Loadout lo)
        {
            int q = SlotOf[player];
            if (RogMain == null || q < 0) throw new InvalidOperationException("Wear needs a player in a match with the growth line on");
            string problem = CheckWorn(player, lo);
            if (problem != null) throw new ArgumentException("this loadout is not allowed: " + problem);
            // 内部世界：数值用标准值（ARC-R62、IW-010）——词条、武器自带的肉鸽等级、交叉特性都不带进来；带进来的是主武器的种类、副武器和套装效果（ARC-R104）
            bool standard = Rules.Equip.StandardValues;
            int[] total = standard ? new int[Attr.All] : Rules.Equip.Totals(lo);
            for (int a = 0; a < Attr.Count; a++) Attrs[q][a] = (byte)Rules.Equip.Capped(total[a]);   // 超过上限的按上限算（带着试验箱临时装备的一身可以超，TPL-R166）
            E[player].M.Flight = (byte)Rules.Equip.Capped(total[Attr.Flight]);
            var weapon = lo.Items[(int)Slot.Weapon];
            if (weapon != null)
            {
                if (weapon.Unit != E[player].Unit)
                {
                    // 换了主武器：出手相关的运动状态清零（弹匣、热量、前摇、连发、势能、连招、蓄力），位置与移动不动
                    ChangeUnit(player, weapon.Unit);
                }
                // 这把武器自带的肉鸽等级（R005）；开局等级（整局的 Growth.Start…、这个席位自己的 SetSeatLevels）比它高时取高的，和开局时一样
                RogMain[q][Rog.Range] = (byte)Math.Max(standard ? 0 : weapon.RogRange, SeatStartMain(q, Rog.Range));
                RogMain[q][Rog.Speed] = (byte)Math.Max(standard ? 0 : weapon.RogSpeed, SeatStartMain(q, Rog.Speed));
                RogMain[q][Rog.Track] = (byte)Math.Max(standard ? 0 : weapon.RogTrack, SeatStartMain(q, Rog.Track));
            }
            var necklace = lo.Items[(int)Slot.Necklace];
            SetCross(player, !standard && necklace != null && !necklace.SetNecklace ? necklace.CrossTrait : -1); // 特性项链的交叉特性：手上的主武器正是它指定的那种才生效
            int setA, setB;
            Rules.Equip.SetPieces(lo, lo.Secondary, out setA, out setB);
            if (SecKind[q] != lo.Secondary) Equip(player, lo.Secondary, setA, setB);
            else if (lo.Secondary >= 0)
            {
                // 副武器没换：充能留着（R009.4），套装件数可能变了。场上的实体与套装带来的增益照样随这次切换消失（EQP-58）
                Trait traits = Rules.Growth.TraitsFor((SecondaryKind)lo.Secondary, setA, setB);
                RequireImplemented(traits);
                DropSecondaryEffects(player);
                SecTraits[q] = traits;
                SecCharges[q] = Math.Min(SecCharges[q], SecCapacity(q));
            }
            E[player].Shield = MaxShieldOf(player);
            Worn[q] = lo;
            NoteOwnWorn(player);   // 试验箱：身上没有临时装备时，记下这是自己的那一身（Simulation.TrialKit.cs）
        }
    }
}
