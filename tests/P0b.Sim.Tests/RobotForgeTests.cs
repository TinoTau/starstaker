// PvP 机器人的制造规矩（设计文档 V0.27.6 第一百一十四节；TPL-R91、R92、R93、R101）：强化随机出来的词条只有四项、合计 15 点、单项不超过 10，
// 带一个肉鸽维度和一种主武器；每台不同、同一个种子同一个结果；不合规矩的词条读不进来；价目和拆解退回。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class RobotForgeTests
    {
        [Fact]
        public void AnEnhancementRollSpendsFifteenPointsOnTheFourRobotAttributesWithARogDimensionAndAMainWeapon()
        {
            var seen = new HashSet<string>(); var weapons = new HashSet<string>(); var dims = new HashSet<int>(); var used = new int[Attr.All];
            for (int seed = 1; seed <= 300; seed++)
            {
                var r = new ForgedRobot { Kind = "robot-melee" };
                RobotForge.RollEnhance(r, new Rng(seed));
                Assert.True(r.Enhanced);
                int[] row = RobotForge.ParseEnhance(r.Enhance);
                int total = 0;
                for (int a = 0; a < row.Length; a++) { total += row[a]; Assert.InRange(row[a], 0, RobotForge.EnhanceAttrMax); if (row[a] > 0) used[a]++; }
                Assert.Equal(RobotForge.EnhancePoints, total); Assert.Equal(15, total);
                Assert.Equal(0, row[Attr.ChargeSpeed]); Assert.Equal(0, row[Attr.ChargeCount]);   // 机器人用不了副武器（TPL-R91）
                Assert.InRange(r.Rog, 0, Rog.Dims - 1);
                Assert.Contains(r.Weapon, RobotForge.Weapons);
                Assert.Equal(r.Weapon == "sword" || r.Weapon == "hammer" ? "robot-melee" : "robot-ranged", r.Kind);   // 身板跟着武器走（TPL-R104）
                seen.Add(r.Enhance); weapons.Add(r.Weapon); dims.Add(r.Rog);
                // 同一个种子同一个结果
                var again = new ForgedRobot { Kind = "robot-melee" }; RobotForge.RollEnhance(again, new Rng(seed));
                Assert.Equal(r.Enhance, again.Enhance); Assert.Equal(r.Rog, again.Rog); Assert.Equal(r.Weapon, again.Weapon);
            }
            // 单项超过 10 点很少见（一万次里一两次），多掷一些才看得出上限有没有管住：ParseEnhance 读到超过上限的会报错
            for (int seed = 301; seed <= 40000; seed++)
            {
                var r = new ForgedRobot { Kind = "robot-ranged" }; RobotForge.RollEnhance(r, new Rng(seed));
                RobotForge.ParseEnhance(r.Enhance);
            }
            Assert.True(seen.Count > 50, "the rolls hardly differ: " + seen.Count + " different enhancements in 300");   // 每台不同（GDD-06-R003.2）
            Assert.Equal(RobotForge.Weapons.Length, weapons.Count); Assert.Equal(Rog.Dims, dims.Count);
            foreach (int a in RobotForge.Attrs) Assert.True(used[a] > 0, "no roll ever used " + Attr.Names[a]);
            // 五种主武器都是规则集里有的武器
            var rules = MatchRuleSet.Create("pvp-zone");
            foreach (string w in RobotForge.Weapons) Assert.Contains(rules.Weapons, x => x != null && x.Name == w);
            foreach (string k in RobotForge.Kinds) Assert.Contains(rules.Units, x => x != null && x.Name == k);
            foreach (string w in RobotForge.Weapons) Assert.True(rules.UnitNamed(RobotForge.UnitFor(w)) >= 0);
        }

        [Fact]
        public void EnhancementsThatBreakTheRulesAreRefusedAndThePricesAreWhatTheTableSays()
        {
            Assert.Equal(new int[Attr.All], RobotForge.ParseEnhance(""));
            int[] ok = RobotForge.ParseEnhance("speed5+shield10");
            Assert.Equal(5, ok[Attr.Speed]); Assert.Equal(10, ok[Attr.Shield]);
            foreach (string bad in new[] { "speed10+shield5+regen1", "shield11", "speed2+speed3", "chargespeed5", "chargecount2", "speed0", "speed", "wings3" })
                Assert.Throws<ArgumentException>(() => RobotForge.ParseEnhance(bad));
            int n = MatchRuleSet.Create("pve-zone").Materials.Length;
            Assert.Equal(RobotForge.MakeCore, RobotForge.MakeCost(n)[MatchRuleSet.MatCore]);
            Assert.Equal(RobotForge.KitCore, RobotForge.KitCost(n)[MatchRuleSet.MatCore]);
            Assert.Equal(RobotForge.RepairCommon, RobotForge.RepairCost(n)[MatchRuleSet.MatHide]);
            Assert.Equal(1, RobotForge.EnhanceCost(n, MatchRuleSet.MatTail)[MatchRuleSet.MatTail]);
            // 强化只收首领部位破坏后掉的材料（TPL-R91），普通、高级、稀有素材不行
            Assert.Throws<ArgumentException>(() => RobotForge.EnhanceCost(n, MatchRuleSet.MatHide));
            Assert.Throws<ArgumentException>(() => RobotForge.EnhanceCost(n, MatchRuleSet.MatCore));
            for (int m = MatchRuleSet.MatCrest; m <= MatchRuleSet.MatTail; m++) Assert.True(RobotForge.IsPartMaterial(m));
            // 拆解（TPL-R101、R102“拆解是只退boss部位材料”）：退强化时用掉的那一份部位材料；高级素材不退；没强化的什么都不退
            var plain = new ForgedRobot { Kind = "robot-melee" };
            Assert.All(RobotForge.DismantleValue(plain, n), v => Assert.Equal(0, v));
            var strong = new ForgedRobot { Kind = "robot-melee", Enhance = "speed5", Rog = 0, Weapon = "rifle", Part = MatchRuleSet.MatClaw };
            int[] back = RobotForge.DismantleValue(strong, n);
            Assert.Equal(1, back[MatchRuleSet.MatClaw]);
            for (int m = 0; m < n; m++) if (m != MatchRuleSet.MatClaw) Assert.Equal(0, back[m]);
            // r460 那时强化的没记下用的哪种：不退
            Assert.All(RobotForge.DismantleValue(new ForgedRobot { Kind = "robot-melee", Enhance = "speed5", Rog = 0, Weapon = "rifle" }, n), v => Assert.Equal(0, v));
            Assert.Equal(1, RobotForge.MaxKits);   // 一台一局一个修理包（TPL-R102）
        }

        // 造一台随机一种主武器（TPL-R104、R105）；仓库里怎么分堆：没强化的按主武器，强化的按主武器加词条加肉鸽维度，要修的另放
        [Fact]
        public void ANewRobotGetsARandomMainWeaponAndRobotsStackByWeaponAndAffixes()
        {
            var rolled = new HashSet<string>();
            for (int seed = 1; seed <= 200; seed++) { string w = RobotForge.RollWeapon(new Rng(seed)); Assert.Contains(w, RobotForge.Weapons); rolled.Add(w); Assert.Equal(w, RobotForge.RollWeapon(new Rng(seed))); }
            Assert.Equal(RobotForge.Weapons.Length, rolled.Count);
            // 强化不换主武器（TPL-R105：造的时候就定了）
            var keep = new ForgedRobot { Kind = "robot-ranged", Weapon = "grenade" }; RobotForge.RollEnhance(keep, new Rng(9)); Assert.Equal("grenade", keep.Weapon); Assert.Equal("robot-ranged", keep.Kind);
            Assert.Equal("robot-ranged+grenade", RobotForge.UnitName(keep)); Assert.Equal("robot-melee+hammer", RobotForge.UnitName(new ForgedRobot { Kind = "robot-melee", Weapon = "hammer" }));
            Assert.NotEqual(RobotForge.StackKey(new ForgedRobot { Kind = "robot-melee", Weapon = "hammer" }), RobotForge.StackKey(new ForgedRobot { Kind = "robot-melee", Weapon = "sword" }));
            var a = new ForgedRobot { Id = 1, Kind = "robot-melee" }; var b = new ForgedRobot { Id = 2, Kind = "robot-melee" }; var c = new ForgedRobot { Id = 3, Kind = "robot-ranged" };
            Assert.Equal(RobotForge.StackKey(a), RobotForge.StackKey(b)); Assert.NotEqual(RobotForge.StackKey(a), RobotForge.StackKey(c));
            var e1 = new ForgedRobot { Kind = "robot-melee", Enhance = "speed5+shield10", Rog = 1, Weapon = "sword" };
            var e2 = new ForgedRobot { Kind = "robot-melee", Enhance = "speed5+shield10", Rog = 1, Weapon = "sword" };
            Assert.Equal(RobotForge.StackKey(e1), RobotForge.StackKey(e2)); Assert.NotEqual(RobotForge.StackKey(a), RobotForge.StackKey(e1));
            e2.Weapon = "hammer"; Assert.NotEqual(RobotForge.StackKey(e1), RobotForge.StackKey(e2));
            e2.Weapon = "sword"; e2.Enhance = "speed6+shield9"; Assert.NotEqual(RobotForge.StackKey(e1), RobotForge.StackKey(e2));
            e2.Enhance = e1.Enhance; e2.Rog = 2; Assert.NotEqual(RobotForge.StackKey(e1), RobotForge.StackKey(e2));
            b.Usable = false; Assert.NotEqual(RobotForge.StackKey(a), RobotForge.StackKey(b));
            Assert.Equal(100, RobotForge.StackMax);
        }
    }
}
