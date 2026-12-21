// 装备的制造和拆解的规矩（设计文档 V0.27.6 第一百七十一节；TPL-R148 至 R150、R152）：玩家挑大类，档次和词条全随机；随机出来的每一件都合规；
// 配方按部位用对应的首领部位材料，套装再加远征或团本材料；拆了退那一份部位材料。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class GearForgeTests
    {
        static readonly string[] Weapons = { "rifle", "sword", "laser", "grenade", "hammer" };
        static readonly string[] Armour = { "helmet", "armor", "gloves", "legs", "shoes" };
        static readonly int[] Parts = { MatchRuleSet.MatCrest, MatchRuleSet.MatShell, MatchRuleSet.MatClaw, MatchRuleSet.MatGreave, MatchRuleSet.MatTailScale };
        static int Materials { get { return MatchRuleSet.Create("pve-zone").Materials.Length; } }

        static Item Roll(string order, int seed, out string text)
        {
            var e = new EquipRules();
            text = GearForge.Roll(order, e, new GrowthRules(), new Rng(seed));
            var it = EquipRules.OneItem(text);                       // 正好一件、标准写法
            var lo = new Loadout(); lo.Items[(int)it.Slot] = it;
            Assert.Null(e.Check(lo, new GrowthRules()));             // 合规
            return it;
        }

        [Fact]
        public void AForgedWeaponIsTheChosenKindWithOneToThreeRandomRoguelikeLevels()
        {
            var totals = new HashSet<int>(); var texts = new HashSet<string>();
            foreach (string kind in Weapons)
                for (int seed = 0; seed < 200; seed++)
                {
                    string text; var it = Roll("weapon:" + kind, seed, out text);
                    Assert.StartsWith("weapon:" + kind + ":", text);
                    int total = it.RogRange + it.RogSpeed + it.RogTrack;
                    Assert.InRange(total, 1, 3); totals.Add(total); texts.Add(text);
                }
            Assert.Equal(3, totals.Count);                 // 合计 1、2、3 都出得来
            Assert.True(texts.Count > 5 * 10);             // 各种分法都有，不是总出同一把
        }

        [Fact]
        public void ForgedArmourHasARandomGradeAndItsPointsSpreadOverTheAttributes()
        {
            var e = new EquipRules(); var grades = new HashSet<int>(); var attrs = new HashSet<int>();
            for (int k = 0; k < Armour.Length; k++)
                foreach (string set in new[] { "-", "mine-A", "station-B" })
                    for (int seed = 0; seed < 120; seed++)
                    {
                        string text; var it = Roll(Armour[k] + ":" + set, seed, out text);
                        Assert.StartsWith(Armour[k] + ":", text); Assert.EndsWith(":" + set, text);
                        int points = 0;
                        foreach (var a in it.Affixes) { points += a.Level; attrs.Add(a.Attr); Assert.InRange(a.Level, 1, e.AffixMax); }
                        Assert.Equal(e.GradePoints[it.Grade], points);
                        grades.Add(it.Grade);
                    }
            Assert.Equal(3, grades.Count); Assert.Equal(Attr.All, attrs.Count);   // 三档都出、六种属性都出
            // 单条词条的上限真的管用：把上限压到 1，随机出来的每一条都只能是 1 级（点数就得散到那么多种属性上）
            var tight = new EquipRules { AffixMax = 1 };
            for (int seed = 0; seed < 60; seed++)
            {
                var it = EquipRules.OneItem(GearForge.Roll("armor:-", tight, new GrowthRules(), new Rng(seed)));
                Assert.Equal(tight.GradePoints[it.Grade], it.Affixes.Length);
                foreach (var a in it.Affixes) Assert.Equal(1, a.Level);
            }
        }

        [Fact]
        public void AForgedTraitNecklaceSuitsTheChosenWeaponAndASetNecklaceIsFixed()
        {
            var traits = new HashSet<int>();
            foreach (string kind in Weapons)
                for (int seed = 0; seed < 100; seed++)
                {
                    string text; var it = Roll("necklace:trait:" + kind, seed, out text);
                    MainWeapon host, donor; CrossRules.Decode(it.CrossTrait, out host, out donor);
                    Assert.Equal(CrossRules.OfUnit(EquipRules.OneItem("weapon:" + kind + ":1-0-0").Unit), host);
                    Assert.NotEqual(it.Affixes[0].Attr, it.Affixes[1].Attr); Assert.Equal(-1, it.Unit);
                    traits.Add(it.CrossTrait);
                }
            Assert.Equal(20, traits.Count);                // 二十条交叉特性都造得出来
            string a, b; Roll("necklace:set:eye-B", 1, out a); Roll("necklace:set:eye-B", 99, out b);
            Assert.Equal("necklace:set:eye-B", a); Assert.Equal(a, b);
        }

        [Fact]
        public void EachPieceCostsItsBossPartAndSetsAlsoCostExpeditionOrRaidMaterial()
        {
            int n = Materials; string extra;
            Func<string, int, bool> only = (order, material) =>
            {
                string ex; int[] cost = GearForge.Cost(order, n, out ex);
                for (int m = 0; m < n; m++) if (cost[m] != (m == material ? 1 : 0)) return false;
                return true;
            };
            for (int k = 0; k < Armour.Length; k++)
            {
                Assert.True(only(Armour[k] + ":-", Parts[k]), Armour[k]);
                GearForge.Cost(Armour[k] + ":-", n, out extra); Assert.Null(extra);
                Assert.True(only(Armour[k] + ":smoke-A", Parts[k]));
                GearForge.Cost(Armour[k] + ":smoke-A", n, out extra); Assert.Equal(GearForge.ExpeditionItem, extra);
                // 拆了退的就是那一份部位材料（远征材料不退）
                foreach (string item in new[] { Armour[k] + ":C:flight3:-", Armour[k] + ":A:speed2+shield3:smoke-A" })
                {
                    int[] back = GearForge.DismantleValue(item, n);
                    for (int m = 0; m < n; m++) Assert.Equal(m == Parts[k] ? 1 : 0, back[m]);
                }
            }
            foreach (string kind in Weapons) { Assert.True(only("weapon:" + kind, MatchRuleSet.MatTail)); GearForge.Cost("weapon:" + kind, n, out extra); Assert.Null(extra); }
            Assert.Equal(1, GearForge.DismantleValue("weapon:hammer:1-1-1", n)[MatchRuleSet.MatTail]);
            Assert.True(only("necklace:trait:rifle", MatchRuleSet.MatHeart)); GearForge.Cost("necklace:trait:rifle", n, out extra); Assert.Null(extra);
            Assert.True(only("necklace:set:mine-A", MatchRuleSet.MatHeart)); GearForge.Cost("necklace:set:mine-A", n, out extra); Assert.Equal(GearForge.RaidItem, extra);
            foreach (string necklace in new[] { "necklace:set:mine-A", "necklace:trait:speed1+shield2:3" })
                foreach (int back in GearForge.DismantleValue(necklace, n)) Assert.Equal(0, back);     // 项链的配方里没有部位材料：不退
        }

        [Theory]
        [InlineData("")]
        [InlineData("weapon:bow")]
        [InlineData("weapon:rifle:1-0-0")]
        [InlineData("hat:-")]
        [InlineData("helmet:nothing-A")]
        [InlineData("helmet")]
        [InlineData("necklace:-")]
        [InlineData("necklace:set:-")]
        [InlineData("necklace:trait:bow")]
        [InlineData("weapon:-")]
        public void TheForgeRefusesOrdersItDoesNotMake(string order)
        {
            string extra;
            Assert.Throws<ArgumentException>(() => GearForge.Cost(order, Materials, out extra));
            Assert.Throws<ArgumentException>(() => GearForge.Roll(order, new EquipRules(), new GrowthRules(), new Rng(1)));
        }
    }
}
