// 装备属性的规则数值（V0.27.2，GDD-05-R002、R006、R007）。六种属性各 0 到 10 级；逻辑在 Simulation（MaxShieldOf、Regen、充能）与 PlayerMotor（移动速度）。
// 属性等级只来自穿在身上的装备（Simulation.Wear；EQP-60：不再有开局的数值覆盖）。
using System;

namespace StarStaker.Sim
{
    /// <summary>
    /// 属性的次序。前五种是每个席位属性数组的下标（Count）；第六种滞空也是词条能给的属性（All 把它算上），但它的等级存在运动状态里（MotorState.Flight）。
    /// </summary>
    public static class Attr
    {
        public const int Speed = 0, Shield = 1, Regen = 2, ChargeSpeed = 3, ChargeCount = 4, Count = 5, Flight = 5, All = 6;
        public static readonly string[] Names = { "move speed", "shield", "shield regen", "charge speed", "charge count", "flight" };
    }

    public sealed class EquipRules
    {
        public int AttrMax = 10;                    // 单项属性合计最高 10 级（GDD-05-R002.3）
        public float SpeedPerLevel = 0.05f;         // 移动速度每级 +5%（10 级 150%）
        public float ShieldPerLevel = 0.10f;        // 护盾上限每级 +10%（10 级 200%）
        public float RegenBaseFraction = 0.01f;     // 护盾恢复：基础每秒 1% 最大护盾
        public float RegenPerLevel = 0.01f;         // 每级 +1 个百分点（10 级每秒 11%）
        public float ChargeSpeedPerLevel = 0.05f;   // 充能速度每级 +5%（GDD-03-R002.2 的“速度等级”）
        public float ChargeCountPerLevel = 0.10f;   // 充能次数每级 +10% 基础容量（同上的“次数等级”）
        public float ChargeFractionBonus = 0.25f;   // 容量的小数部分折成充能速度：T = T0 ÷ (1 + 0.05 × 速度等级 + 0.25 × 小数部分)
        // ---- 装备与词条（GDD-05-R002 至 R005；数据结构在 Loadout.cs）----
        public int[] GradePoints = { 5, 4, 3 };     // 五件防具按 A、B、C 三档各有 5、4、3 点（R002.1）
        public int AffixMax = 4;                    // 单个词条最高 4 级（R002.2）
        public int NecklaceLow = 1, NecklaceHigh = 2; // 特性项链：两个不同属性，分别 1 级和 2 级（R003.1）
        public int WeaponRogMin = 1, WeaponRogMax = 3; // 主武器制造时自带的肉鸽等级合计 1 到 3（R005；“合计”是 Claude 的读法）
        public float SwitchCooldownSec = 60f;       // PvP：主副武器及全部装备共享 60 秒切换冷却（GDD-05-R008.2）
        public float SwitchCooldownPveSec = 0f;     // PvE：在堡垒里随时切换（EQP-58）
        /// <summary>装备清单：对局里存在的每一件装备（文本写法见 Loadout.cs）。背包、地上的装备都用它里面的序号指代。仓库与制造做出来之前是测试清单（EQP-27）。</summary>
        public string[] Catalogue = TestCatalogue();
        /// <summary>
        /// 背包固定这么多格（EQP-65：“每个人背包固定大小，拿不下了就捡不起来”）。占位：28 格（装备界面的背包是 4×7）。
        /// 占格子的（EQP-67：“每种素材最大堆叠数量99，超过了就另占一格，肉鸽元素和放在包里的装备也占用格子”）：这一局捡到、放在包里的每件装备一格；
        /// 每种素材每 MaterialStack 份一格；带着的每个肉鸽元素一格。
        /// </summary>
        public int PackSlots = 28;
        public int MaterialStack = 99;
        /// <summary>
        /// 第一次进游戏的玩家身上的装备（EQP-69：“用户第一次进游戏默认给实物单手剑作为占位武器”）：一把实物单手剑，别的什么都没有。
        /// 之后每名玩家用的是他上一次对局结束时身上的那一身（服务器按玩家存着），直到他自己回堡垒换。
        /// </summary>
        public bool StandardValues;   // 内部世界：装备的词条、武器自带的肉鸽等级、交叉特性不起作用，数值全用标准值（ARC-R62）；套装效果与副武器照常（ARC-R104）
        public string FirstLoadout = "weapon:sword:1-0-0";
        /// <summary>装备清单里第一把这种主武器的文本写法（自动对局、测试给玩家指定主武器时用：指定的也是一件实物）。清单里没有这种武器就报错。</summary>
        public string WeaponItem(int unit)
        {
            foreach (string text in Catalogue)
            {
                var it = Loadout.Parse(text).Items[(int)Slot.Weapon];
                if (it != null && it.Unit == unit) return text;
            }
            throw new ArgumentException("the equipment catalogue has no main weapon for unit " + unit);
        }
        public int StartBagCount = 1;               // 占位：开局时背包里清单上的每件各有这么多（仓库做出来之后改成从仓库带进来的）
        System.Collections.Generic.Dictionary<string, int> catalogueIndex;
        /// <summary>这段装备文本在清单里的序号；不在清单里返回 -1。</summary>
        public int CatalogueIndex(string itemText)
        {
            if (catalogueIndex == null)
            {
                catalogueIndex = new System.Collections.Generic.Dictionary<string, int>();
                for (int k = 0; k < Catalogue.Length; k++) catalogueIndex[Catalogue[k]] = k;
            }
            int at;
            return catalogueIndex.TryGetValue(itemText, out at) ? at : -1;
        }
        /// <summary>
        /// 一件装备的稀有程度（0 到 3，地上的光柱按它分颜色；占位）：C、B、A 档防具是 0、1、2；属于套装的再加 1；主武器按自带的肉鸽等级之和（1 到 3）减 1；项链 2。
        /// </summary>
        public int GearRarity(int item)
        {
            Item it = null;
            foreach (var one in Loadout.Parse(Catalogue[item]).Items) if (one != null) it = one;
            if (it.Slot == Slot.Weapon) return Math.Max(0, Math.Min(3, it.RogRange + it.RogSpeed + it.RogTrack - 1));
            if (it.Slot == Slot.Necklace) return 2;
            return Math.Min(3, (2 - it.Grade) + (it.SetSecondary >= 0 ? 1 : 0));
        }
        /// <summary>
        /// 代打队友的一身（EQP-67、EQP-68：“代打队友随机穿一套与主武器和副武器相符的套装”，“与主武器相符是指特性项链，其他防具只有与副武器相符”）：
        /// 防具是他那种副武器的一套（side：A 套 0、B 套 1）里的 SetPiecesMax 件，从这一套的第 first 件起转着取；
        /// 项链是一条指定他这种主武器的特性项链（清单里合适的那些里的第 trait 条，转着取；没有合适的就不戴）。全部取自装备清单，随机数由调用的一方给。
        /// </summary>
        public Loadout BotOutfit(int unit, int secondary, int side, int first, int trait, int setPieces = -1, bool necklace = true)
        {
            var pieces = new System.Collections.Generic.List<Item>(); var necklaces = new System.Collections.Generic.List<Item>();
            MainWeapon mine = CrossRules.OfUnit(unit);
            foreach (string text in Catalogue)
            {
                Item it = null;
                foreach (var one in Loadout.Parse(text).Items) if (one != null) it = one;
                if (it.Slot == Slot.Necklace)
                {
                    MainWeapon host, donor;
                    if (it.SetNecklace || it.CrossTrait < 0) continue;
                    CrossRules.Decode(it.CrossTrait, out host, out donor);
                    if (host == mine) necklaces.Add(it);
                }
                else if (it.Slot != Slot.Weapon && it.SetSecondary == secondary && it.SetSide == side) pieces.Add(it);
            }
            var lo = new Loadout { Secondary = secondary };
            lo.Items[(int)Slot.Weapon] = Loadout.Parse(WeaponItem(unit)).Items[(int)Slot.Weapon]; // 手上的主武器也是清单里的一件实物
            int wear = setPieces < 0 ? SetPiecesMax : Math.Min(setPieces, SetPiecesMax);   // 对手档案：套装只穿几件（不给是穿满）、不戴项链
            for (int k = 0; k < pieces.Count && k < wear; k++) { var it = pieces[(first + k) % pieces.Count]; lo.Items[(int)it.Slot] = it; }
            if (necklace && necklaces.Count > 0) lo.Items[(int)Slot.Necklace] = necklaces[trait % necklaces.Count];
            return lo;
        }
        public int SetPiecesMax = 4;                // 一套最多算 4 件（最高的效果是 4 件；第 5 件不再有别的效果）

        /// <summary>这身装备合不合规则。合规返回 null，否则返回原因。主武器那一件决定玩家用哪种主武器，必须是玩家能用的一种。</summary>
        public string Check(Loadout lo, GrowthRules growth)
        {
            int[] total = new int[Attr.All];
            for (int s = 0; s < lo.Items.Length; s++)
            {
                var it = lo.Items[s];
                if (it == null) continue;
                string name = ((Slot)s).ToString().ToLowerInvariant();
                if ((int)it.Slot != s) return "the item in the " + name + " slot is a " + it.Slot.ToString().ToLowerInvariant();
                int points = 0;
                for (int k = 0; k < it.Affixes.Length; k++)
                {
                    var a = it.Affixes[k];
                    if (a.Attr < 0 || a.Attr >= Attr.All) return name + " has an affix for an unknown attribute";
                    if (a.Level < 1 || a.Level > AffixMax) return name + " has a level " + a.Level + " " + Attr.Names[a.Attr] + " affix; one affix is 1 to " + AffixMax;
                    for (int j = 0; j < k; j++) if (it.Affixes[j].Attr == a.Attr) return name + " has two " + Attr.Names[a.Attr] + " affixes";
                    points += a.Level; total[a.Attr] += a.Level;
                }
                if (it.SetSecondary < -1 || it.SetSecondary > (int)SecondaryKind.Station || (it.SetSide != 0 && it.SetSide != 1)) return name + " names a set that does not exist";
                if (s == (int)Slot.Weapon)
                {
                    if (it.Affixes.Length > 0 || it.SetSecondary >= 0) return "a weapon has no affixes and belongs to no set";
                    if (Array.IndexOf(MatchRuleSet.PlayerUnits, it.Unit) < 0) return "the weapon item is not a weapon a player can fight with";
                    int rog = it.RogRange + it.RogSpeed + it.RogTrack;
                    if (it.RogRange < 0 || it.RogSpeed < 0 || it.RogTrack < 0 || rog < WeaponRogMin || rog > WeaponRogMax) return "a weapon comes with " + WeaponRogMin + " to " + WeaponRogMax + " roguelike levels in total, this one has " + rog;
                    if (it.RogRange > growth.MainMax || it.RogSpeed > growth.MainMax || it.RogTrack > growth.MainMax) return "a weapon's roguelike level is above the maximum";
                }
                else if (s == (int)Slot.Necklace)
                {
                    if (it.SetNecklace)
                    {
                        if (it.Affixes.Length > 0) return "a set necklace has no affixes";            // R004.1
                        if (it.SetSecondary < 0) return "a set necklace must name its set";             // R004.3
                    }
                    else
                    {
                        if (it.SetSecondary >= 0) return "a trait necklace belongs to no set";
                        if (it.CrossTrait < 0 || it.CrossTrait >= 20) return "a trait necklace carries one of the 20 cross traits (0 to 19)";
                        if (it.Affixes.Length != 2 || Math.Min(it.Affixes[0].Level, it.Affixes[1].Level) != NecklaceLow || Math.Max(it.Affixes[0].Level, it.Affixes[1].Level) != NecklaceHigh)
                            return "a trait necklace has two different attributes at level " + NecklaceLow + " and level " + NecklaceHigh;
                    }
                }
                else
                {
                    if (it.Grade < 0 || it.Grade >= GradePoints.Length) return name + " has an unknown grade";
                    if (points != GradePoints[it.Grade]) return name + " is grade " + "ABC"[it.Grade] + " and must carry exactly " + GradePoints[it.Grade] + " attribute points, it carries " + points;
                }
            }
            for (int a = 0; a < Attr.All; a++) if (total[a] > AttrMax) return Attr.Names[a] + " adds up to " + total[a] + "; one attribute is at most " + AttrMax; // R002.3
            if (lo.Secondary < -1 || lo.Secondary > (int)SecondaryKind.Station) return "unknown secondary weapon";
            return null;
        }

        /// <summary>
        /// 测试用的装备清单（装备库、制造做出来之前，每名玩家的仓库里就是这些；EQP-27）：五种主武器各三把；十套套装（五种副武器 × A、B）的五件防具各一件、套装项链各一条；
        /// 不属于任何套装的防具每个部位三件；特性项链三条。防具上的词条是按部位轮着填的，只为凑出各种属性，不代表设计。
        /// </summary>
        public static string[] TestCatalogue()
        {
            var items = new System.Collections.Generic.List<string>();
            // 主武器是实物装备（EQP-68：“把主武器变为实体，能放进背包，能扔在地上，但是不能在野外切换”）
            string[] units = { "rifle", "sword", "laser", "grenade", "hammer" }, rogs = { "1-0-0", "0-1-0", "1-1-1" };
            foreach (string u in units) foreach (string r in rogs) items.Add("weapon:" + u + ":" + r);
            string[] secs = { "mine", "smoke", "eye", "barrier", "station" }, slots = { "helmet", "armor", "gloves", "legs", "shoes" };
            string[] five = { "speed2+shield3", "shield4+regen1", "regen3+chargespeed2", "chargecount4+speed1", "chargespeed3+flight2" };
            string[] loose = { "A:shield4+speed1", "B:regen4", "C:flight3" };
            for (int s = 0; s < secs.Length; s++)
                foreach (string side in new[] { "A", "B" })
                {
                    for (int k = 0; k < slots.Length; k++) items.Add(slots[k] + ":A:" + five[(k + s + (side == "A" ? 0 : 2)) % five.Length] + ":" + secs[s] + "-" + side);
                    items.Add("necklace:set:" + secs[s] + "-" + side);
                }
            foreach (string slot in slots) foreach (string l in loose) items.Add(slot + ":" + l + ":-");
            // 特性项链：20 条交叉特性各一条（编号 0 至 19 对应 GDD-02-R009 至 R028）；词条轮着配
            string[] pairs = { "speed1+shield2", "regen1+chargecount2", "flight1+speed2", "shield1+regen2", "chargespeed1+speed2" };
            for (int t = 0; t < 20; t++) items.Add("necklace:trait:" + pairs[t % pairs.Length] + ":" + t);
            return items.ToArray();
        }

        /// <summary>六种属性各几级：所有词条相加（防具的词条始终有效，不受副武器影响，R010.2）。</summary>
        public int[] Totals(Loadout lo)
        {
            int[] total = new int[Attr.All];
            foreach (var it in lo.Items) if (it != null) foreach (var a in it.Affixes) total[a.Attr] += a.Level;
            return total;
        }

        /// <summary>副武器 secondary 的 A 套、B 套各算几件：五件防具与套装项链里属于它的那些（套装只对当前装备的副武器生效，R010.1；每套最多算 SetPiecesMax 件）。</summary>
        public void SetPieces(Loadout lo, int secondary, out int a, out int b)
        {
            a = b = 0;
            if (secondary < 0) return;
            foreach (var it in lo.Items)
                if (it != null && it.SetSecondary == secondary) { if (it.SetSide == 0) a++; else b++; }
            a = Math.Min(a, SetPiecesMax); b = Math.Min(b, SetPiecesMax);
        }

        /// <summary>移速倍率。0 级返回 1（乘 1 逐位不变）。</summary>
        public float SpeedMul(int lv) { return lv <= 0 ? 1f : 1f + SpeedPerLevel * lv; }
        public float ShieldMul(int lv) { return lv <= 0 ? 1f : 1f + ShieldPerLevel * lv; }
        /// <summary>每秒恢复最大护盾的多大比例。</summary>
        public float RegenFraction(int lv) { return RegenBaseFraction + RegenPerLevel * Math.Max(0, lv); }
        /// <summary>实际容量：floor(基础容量 × (1 + 0.1 × 次数等级))（GDD-03-R002.2）。</summary>
        public int Capacity(int baseCapacity, int countLv) { return (int)Math.Floor(baseCapacity * (1f + ChargeCountPerLevel * countLv) + 1e-4f); }
        /// <summary>单次充能时间：T0 ÷ (1 + 0.05 × 速度等级 + 0.25 × 容量的小数部分)（GDD-03-R002.2）。</summary>
        public float ChargeSec(float baseSec, int baseCapacity, int speedLv, int countLv)
        {
            float c = baseCapacity * (1f + ChargeCountPerLevel * countLv);
            float frac = c - (float)Math.Floor(c + 1e-4f);
            if (frac < 0f) frac = 0f;
            return baseSec / (1f + ChargeSpeedPerLevel * speedLv + ChargeFractionBonus * frac);
        }
    }
}
