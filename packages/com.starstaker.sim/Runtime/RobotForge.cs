// PvP 机器人的制造（设计文档 V0.27.6 第一百一十四节；TPL-R85、R88 至 R93、R98、R101；归档 GDD-06）：永久机器人和强化机器人是玩家在空间站里造的资产。
// 这里是规矩和价目（服务器的存档、空间站的面板、对局开始前的编组都问这一处）：造一台、强化一台、加修理包、局外维修、拆解各要什么、退什么，
// 强化怎么随机（四项词条合计 15 点、单项不超过 10；随机一个肉鸽维度；随机一种主武器）。数都是占位。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一台 PvP 机器人（玩家名下的资产）。</summary>
    public sealed class ForgedRobot
    {
        public long Id; public string Owner;
        /// <summary>哪一种兵：robot-melee、robot-ranged（规则集里单位的名字）。</summary>
        public string Kind;
        /// <summary>强化的词条，写法同运兵舱的强化（如 "speed4+shield6+regen5"）；空是没有强化的永久机器人。</summary>
        public string Enhance = "";
        /// <summary>强化机器人的肉鸽维度（0 范围、1 速度、2 追踪；没有强化是 -1）和随机到的主武器（武器的名字；没有强化是空）。</summary>
        public int Rog = -1; public string Weapon = "";
        /// <summary>这一局带没带修理包（0 或 1）：修理包平时放在仓库里，开局前的准备阶段装到机器人身上（TPL-R102）；不存在机器人这一行里。</summary>
        public int Kits;
        /// <summary>还有没有使用资格（没带修理包、或者修过一次又被打掉的要局外维修）。</summary>
        public bool Usable = true;
        /// <summary>强化时用掉的是哪种首领部位材料（素材的序号；没强化是 -1）：拆解时退的就是它（TPL-R102）。</summary>
        public int Part = -1;
        public bool Enhanced { get { return Enhance.Length > 0; } }
    }

    public static class RobotForge
    {
        public static readonly string[] Kinds = { "robot-melee", "robot-ranged" };
        /// <summary>强化机器人随机的主武器：玩家的五种主武器（TPL-R101“强化机器人还需要随机主武器”）。</summary>
        public static readonly string[] Weapons = { "rifle", "sword", "laser", "grenade", "hammer" };
        /// <summary>强化用的四项词条（TPL-R91：机器人用不了副武器，没有充能速度、充能次数）。</summary>
        public static readonly int[] Attrs = { Attr.Speed, Attr.Flight, Attr.Shield, Attr.Regen };
        static readonly string[] attrKeys = { "speed", "flight", "shield", "regen" };

        // ---- 占位的数（第一百一十四节）
        public const int MakeCore = 3;          // 造一台永久机器人：高级素材几份
        public const int KitCore = 2;           // 一个修理包：高级素材几份
        public const int MaxKits = 1;           // 一台一局最多带几个修理包（TPL-R102“每个机器人每局只能带一个修理包”）
        public const string KitItem = "repair-kit";   // 修理包在仓库那张表里叫什么（不是对局里的素材）
        public const int RepairCommon = 2;      // 局外维修一台：普通素材几份
        public const int StackMax = 100;         // 仓库里一堆最多几台（TPL-R104“最高堆叠100个”）
        public const int EnhancePoints = 15;    // 强化的点数（TPL-R92）
        public const int EnhanceAttrMax = 10;   // 单项上限
        public const float ReviveSec = 10f;      // 用一个修理包原地修多久（这段时间是掩体）

        /// <summary>首领部位破坏后掉的材料（强化素材，TPL-R91）：六种里任意一种都行。</summary>
        public static bool IsPartMaterial(int material) { return material >= MatchRuleSet.MatCrest && material <= MatchRuleSet.MatTail; }

        static int[] Of(int materials, int index, int count) { var c = new int[materials]; c[index] = count; return c; }
        public static int[] MakeCost(int materials) { return Of(materials, MatchRuleSet.MatCore, MakeCore); }
        public static int[] KitCost(int materials) { return Of(materials, MatchRuleSet.MatCore, KitCore); }
        public static int[] RepairCost(int materials) { return Of(materials, MatchRuleSet.MatHide, RepairCommon); }
        public static int[] EnhanceCost(int materials, int partMaterial)
        {
            if (!IsPartMaterial(partMaterial)) throw new ArgumentException("a robot is enhanced with a material from a chief's broken part");
            return Of(materials, partMaterial, 1);
        }

        /// <summary>
        /// 拆解退回的（TPL-R101“部分素材返还”、TPL-R102“拆解是只退boss部位材料”）：强化时用掉的那一份首领部位材料；造它的高级素材不退。没强化的什么都不退。
        /// </summary>
        public static int[] DismantleValue(ForgedRobot r, int materials)
        {
            return r.Enhanced && IsPartMaterial(r.Part) ? Of(materials, r.Part, 1) : new int[materials];
        }

        /// <summary>
        /// 随机出一份强化（GDD-06-R003.2“随机生成、每个机器人不同”，按 TPL-R91、R92 改成四项 15 点）：15 点一点一点随机落到四项里，哪一项到了 10 就不再落。
        /// 写到 r 上：词条、肉鸽维度、主武器。
        /// </summary>
        public static void RollEnhance(ForgedRobot r, Rng rng)
        {
            var points = new int[Attrs.Length];
            GearForge.Scatter(EnhancePoints, points, EnhanceAttrMax, rng);
            var parts = new List<string>();
            for (int k = 0; k < points.Length; k++) if (points[k] > 0) parts.Add(attrKeys[k] + points[k]);
            r.Enhance = string.Join("+", parts.ToArray());
            r.Rog = rng.Range(0, Rog.Dims);
            if (r.Weapon.Length == 0) r.Weapon = RollWeapon(rng);   // 造的时候就定了主武器（TPL-R105），强化不换；没有的（代打的名单、老数据）这时候随机一种
            r.Kind = KindFor(r.Weapon);   // 身板跟着武器走：近战武器是近战身板，别的是远程身板（TPL-R104：不分兵种制造）
        }

        /// <summary>拿这种主武器的机器人是哪种身板。</summary>
        public static string KindFor(string weapon) { return MatchRuleSet.WeaponIsMelee(weapon) ? Kinds[0] : Kinds[1]; }

        /// <summary>随机一种主武器（TPL-R104、R105：造一台时随机；临时机器人每台随机）。</summary>
        public static string RollWeapon(Rng rng) { return Weapons[rng.Range(0, Weapons.Length)]; }

        /// <summary>一份强化的词条合不合规矩（存档读回来、别处写进来的都查一遍）：只有四项、单项 1 到 10、合计不超过 15、不重复。返回每项几点（按 Attr 的序号）。</summary>
        public static int[] ParseEnhance(string text)
        {
            var row = new int[Attr.All]; int total = 0;
            if (string.IsNullOrEmpty(text)) return row;
            foreach (string part in text.Split('+'))
            {
                int k = -1;
                for (int a = 0; a < attrKeys.Length; a++) if (part.StartsWith(attrKeys[a], StringComparison.Ordinal) && part.Length > attrKeys[a].Length && char.IsDigit(part[attrKeys[a].Length])) k = a;
                int level;
                if (k < 0 || !int.TryParse(part.Substring(attrKeys[k].Length), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out level))
                    throw new ArgumentException("robot enhancement '" + part + "' is not one of speed, flight, shield, regen followed by a level");
                if (level < 1 || level > EnhanceAttrMax) throw new ArgumentException("robot enhancement '" + part + "' is outside 1 to " + EnhanceAttrMax);
                if (row[Attrs[k]] != 0) throw new ArgumentException("robot enhancement names " + attrKeys[k] + " twice");
                row[Attrs[k]] = level; total += level;
            }
            if (total > EnhancePoints) throw new ArgumentException("robot enhancement spends " + total + " points; the most is " + EnhancePoints);
            return row;
        }

        // ---- 编队（TPL-R138“记在服务器，玩家的常用编队，允许记录10套编队，允许改编队名字”）：一套编队是排进运兵舱的名单加上哪几台装修理包
        public const int FormationCount = 10;      // 一个人存几套
        public const int FormationRobots = 100;    // 一套最多几个位置：10 个运兵舱、每舱 10 台（PodRules 的 TotalUnits）
        public const int FormationNameMax = 16;    // 名字最多几个字（占位）
        /// <summary>编队的名字合不合规：可以空着（界面上写“编队 N”），最多 FormationNameMax 个字，不能有换行之类的控制字符。不合规报错。</summary>
        public static void CheckFormationName(string name)
        {
            if (name == null) throw new ArgumentException("a formation needs a name (it may be empty)");
            if (name.Length > FormationNameMax) throw new ArgumentException("a formation name has at most " + FormationNameMax + " characters");
            foreach (char ch in name) if (char.IsControl(ch)) throw new ArgumentException("a formation name cannot hold line breaks or other control characters");
        }

        /// <summary>这台机器人在对局里是哪个单位：没强化的就是它的兵种；强化的是“兵种+主武器”（AddWeaponUnits 加的）。</summary>
        public static string UnitName(ForgedRobot r) { return r.Weapon.Length > 0 ? UnitFor(r.Weapon) : r.Kind; }
        /// <summary>拿这种主武器的机器人的单位名（AddWeaponUnits 加的）：身板跟着武器走。</summary>
        public static string UnitFor(string weapon) { return KindFor(weapon) + "+" + weapon; }

        /// <summary>给规则集加上强化机器人的单位（TPL-R101“强化机器人还需要随机主武器”）：每种玩家的主武器一个单位：近战武器用近战身板、别的用远程身板，武器换成那一种（TPL-R105：临时的、造出来的、强化的都拿主武器）。加在单位表的末尾，原来的编号不动。</summary>
        public static void AddWeaponUnits(MatchRuleSet r)
        {
            int at = r.Units.Length;
            Array.Resize(ref r.Units, at + Weapons.Length);
            foreach (string weapon in Weapons)
            {
                var u = r.Units[r.UnitNamed(KindFor(weapon))].Clone();
                u.Name = UnitFor(weapon); u.Weapon = MatchRuleSet.WeaponNamed(weapon);
                r.Units[at++] = u;
            }
        }

        /// <summary>
        /// 仓库里这台机器人归哪一堆（TPL-R104、R105）：没强化的按主武器分（五种，造的时候随机到的）；强化过的按主武器加词条加肉鸽维度分；
        /// 要修的另放一堆。同一个钥匙的堆在一起，一堆最多 StackMax 台。
        /// </summary>
        public static string StackKey(ForgedRobot r) { return (r.Usable ? "" : "broken|") + (r.Weapon.Length > 0 ? r.Weapon : r.Kind) + (r.Enhanced ? "|" + r.Enhance + "|" + r.Rog : ""); }
    }
}
