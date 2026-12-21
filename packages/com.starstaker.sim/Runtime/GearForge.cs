// 装备的制造和拆解（设计文档 V0.27.6 第一百七十一节；TPL-R147 至 R150、R152；归档 GDD-05）：规矩和价目都在这里，服务器的装备库（EstateStore 的 Gear.cs）、
// 空间站装备制造中心的三张台子都问这一处。照 RobotForge 的分法：这里不存东西、不扣素材。
// 造什么大类玩家挑（哪种主武器、哪个部位、哪一套、项链给哪种主武器用），档次和词条全随机（TPL-R149“制作出来的全随机”）；不能重来；能拆，退首领部位材料。
// 配方（TPL-R150“装备都需要首领部位，根据不同的部位制造不同部位的装备，套装需要的是远征和远征团本材料”；数都是占位，TPL-R152）：
//   头盔、护甲、手套、护腿、鞋、主武器：对应的首领部位材料 1 份（冠、壳、爪、胫甲、尾鳞、尾）；属于某一套的防具再加远征材料 1 份
//   特性项链：首领倒下掉的稀有素材 1 份；套装项链：稀有素材 1 份加远征团本材料 1 份
// 订单的写法（接口、界面、测试都用这一种）：
//   weapon:rifle            一把步枪（种类同 Loadout：rifle、sword、laser、grenade、hammer）
//   helmet:-                一件散件头盔（部位：helmet、armor、gloves、legs、shoes）
//   helmet:mine-A           三角雷 A 套的头盔
//   necklace:trait:sword    给单手剑用的特性项链
//   necklace:set:mine-B     三角雷 B 套的套装项链
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public static class GearForge
    {
        /// <summary>远征材料、远征团本材料（TPL-R150）：远征和团队副本还没做，先只是仓库里的两种物品（像修理包，不进对局的素材表），测试入口发。</summary>
        public const string ExpeditionItem = "expedition-material", RaidItem = "raid-material";

        /// <summary>试验箱的收藏一共这么多个编号（1 到 20，TPL-R166“一共只有20个编号”）：服务器存、客户端画都用这一个数。</summary>
        public const int FavoriteSlots = 20;

        static readonly int[] partOf = { MatchRuleSet.MatCrest, -1, MatchRuleSet.MatShell, MatchRuleSet.MatClaw, MatchRuleSet.MatGreave, MatchRuleSet.MatTailScale, MatchRuleSet.MatTail };
        /// <summary>造这个部位的装备用哪种首领部位材料（素材的序号）；项链没有对应的部位，返回 -1。</summary>
        public static int PartFor(Slot slot) { return partOf[(int)slot]; }

        static Item One(string text) { foreach (var it in Loadout.Parse(text).Items) if (it != null) return it; throw new ArgumentException("no item"); }

        /// <summary>订单要的是什么样的一件（部位、哪一套、哪种武器都填好了，随机的那些还空着）。特性项链：Unit 里先记着它给哪种主武器用。订单写得不对就报错。</summary>
        static Item Shape(string order)
        {
            string[] f = (order ?? "").Split(':');
            try
            {
                if (f.Length == 2 && f[0] == "weapon") return One("weapon:" + f[1] + ":1-0-0");
                if (f.Length == 3 && f[0] == "necklace" && f[1] == "trait") return new Item { Slot = Slot.Necklace, Unit = One("weapon:" + f[2] + ":1-0-0").Unit };
                if (f.Length == 3 && f[0] == "necklace" && f[1] == "set") { var n = One("necklace:set:" + f[2]); if (n.SetSecondary >= 0) return n; }
                if (f.Length == 2 && f[0] != "weapon" && f[0] != "necklace") return One(f[0] + ":A:-:" + f[1]);
            }
            catch (ArgumentException) { }
            throw new ArgumentException("'" + order + "' is not something the forge makes: write weapon:<kind>, <helmet|armor|gloves|legs|shoes>:<set or ->, necklace:trait:<weapon kind> or necklace:set:<set>");
        }

        /// <summary>造这一件要什么：materials 种对局素材各几份，加上仓库里的哪一种物品 1 份（extra；不要是 null）。</summary>
        public static int[] Cost(string order, int materials, out string extra)
        {
            var it = Shape(order);
            var cost = new int[materials];
            int part = PartFor(it.Slot);
            cost[part >= 0 ? part : MatchRuleSet.MatHeart] = 1;
            extra = it.SetSecondary < 0 ? null : it.Slot == Slot.Necklace ? RaidItem : ExpeditionItem;
            return cost;
        }

        /// <summary>拆一件退什么（TPL-R149“能拆，返回首领部位材料”）：造它用的那一份首领部位材料；项链的配方里没有部位材料，不退。远征、团本材料不退。</summary>
        public static int[] DismantleValue(string itemText, int materials)
        {
            var back = new int[materials];
            int part = PartFor(EquipRules.OneItem(itemText).Slot);
            if (part >= 0) back[part] = 1;
            return back;
        }

        /// <summary>points 点一点一点随机落到 into 的各项里，单项不超过 cap（装备的词条、主武器自带的肉鸽等级、机器人的强化都是这一个落法）。</summary>
        public static void Scatter(int points, int[] into, int cap, Rng rng)
        {
            while (points > 0)
            {
                int k = rng.Range(0, into.Length);
                if (into[k] >= cap) continue;
                into[k]++; points--;
            }
        }

        /// <summary>
        /// 照订单造一件，随机的都在这里定（TPL-R148“词条随机出”、R149“全随机”），返回它的文本。
        /// 主武器：自带的肉鸽等级合计随机 1 到 3，再随机落到范围、速度、追踪上（GDD-05-R005）。
        /// 防具：档次随机（A、B、C），那一档的点数随机落到六种属性上，单条不超过 4。
        /// 特性项链：交叉特性在指定的那种主武器能用的那几条里随机；两条词条是随机的两种属性，一条 1 级一条 2 级。套装项链没有随机的东西。
        /// </summary>
        public static string Roll(string order, EquipRules e, GrowthRules g, Rng rng) { return Roll(order, e, g, rng, -1); }

        /// <summary>试验箱的一件临时装备（TPL-R149“装备上的词条都是A档随机出”；TPL-R165：一件一件领、每个部位自己挑）：订单的写法和造装备一样，防具定成 A 档，别的照旧随机。</summary>
        public static string RollTrial(string order, EquipRules e, GrowthRules g, Rng rng) { return Roll(order, e, g, rng, 0); }

        // 服务器造装备、发临时装备用的那一份规则（装备的规矩不随房间变）：只有这一份，不各自 new（代码审查 2026-12-20 B3）。只读着用
        static readonly EquipRules stockEquip = new EquipRules(); static readonly GrowthRules stockGrowth = new GrowthRules();
        /// <summary>照默认的装备规则造一件（服务器的装备库用）。</summary>
        public static string Roll(string order, Rng rng) { return Roll(order, stockEquip, stockGrowth, rng, -1); }
        /// <summary>照默认的装备规则掷一件试验箱的临时装备（服务器的 /trial 用）。</summary>
        public static string RollTrial(string order, Rng rng) { return Roll(order, stockEquip, stockGrowth, rng, 0); }

        /// <summary>grade 不是 -1 时防具的档次定成它（试验箱的临时装备都是 A 档，RollTrial），别的照旧随机。</summary>
        static string Roll(string order, EquipRules e, GrowthRules g, Rng rng, int grade)
        {
            var it = Shape(order);
            if (it.Slot == Slot.Weapon)
            {
                var rog = new int[Rog.Dims];
                Scatter(rng.Range(e.WeaponRogMin, e.WeaponRogMax + 1), rog, g.MainMax, rng);
                it.RogRange = rog[Rog.Range]; it.RogSpeed = rog[Rog.Speed]; it.RogTrack = rog[Rog.Track];
            }
            else if (it.Slot == Slot.Necklace && !it.SetNecklace)
            {
                var traits = new List<int>(); MainWeapon mine = CrossRules.OfUnit(it.Unit), host, donor;
                for (int t = 0; t < 20; t++) { CrossRules.Decode(t, out host, out donor); if (host == mine) traits.Add(t); }
                it.Unit = -1; it.CrossTrait = traits[rng.Range(0, traits.Count)];
                int low = rng.Range(0, Attr.All), high = rng.Range(0, Attr.All - 1);
                if (high >= low) high++;
                it.Affixes = new[] { new Affix(low, e.NecklaceLow), new Affix(high, e.NecklaceHigh) };
            }
            else if (it.Slot != Slot.Necklace)
            {
                it.Grade = grade >= 0 ? grade : rng.Range(0, e.GradePoints.Length);
                var points = new int[Attr.All];
                Scatter(e.GradePoints[it.Grade], points, e.AffixMax, rng);
                var affixes = new List<Affix>();
                for (int a = 0; a < points.Length; a++) if (points[a] > 0) affixes.Add(new Affix(a, points[a]));
                it.Affixes = affixes.ToArray();
            }
            var lo = new Loadout(); lo.Items[(int)it.Slot] = it;
            string problem = e.Check(lo, g);
            if (problem != null) throw new InvalidOperationException("the forge rolled an item the rules do not allow (" + problem + "): " + EquipRules.TextOf(it));
            return EquipRules.TextOf(it);
        }
    }
}
