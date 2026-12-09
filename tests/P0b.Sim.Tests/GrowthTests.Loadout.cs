using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>装备与词条（V0.27.2，GDD-05）：合不合规、合起来是多少、穿上之后生效，以及词条与套装效果的表现有没有数对（EQP-26）。</summary>
    public partial class GrowthTests
    {
        // 五件防具：A 档 5 点两件、B 档 4 点两件、C 档 3 点一件，共 21 点；三角雷 A 套四件、B 套一件，加一条 B 套的套装项链 → 4+2
        const string Full = "helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;gloves:B:regen4:mine-A;legs:B:chargecount4:mine-A;shoes:C:speed3:mine-B;weapon:rifle:1-1-0;sec:mine";

        [Fact]
        public void ALoadoutIsCheckedAgainstTheEquipmentRulesAndReadsBackAsItWasWritten()
        {
            var e = new EquipRules(); var g = new GrowthRules();
            var lo = Loadout.Parse(Full);
            Assert.Equal(Full, lo.ToString());
            Assert.Null(e.Check(lo, Rifle, g));
            Assert.Equal(new[] { 5, 7, 5, 0, 4, 0 }, e.Totals(lo));                                   // 移速、护盾、恢复、充能速度、充能次数、滞空
            int a, b;
            e.SetPieces(lo, (int)SecondaryKind.Mine, out a, out b); Assert.Equal(4, a); Assert.Equal(2, b);   // 套装项链算一件（R004.3）
            e.SetPieces(lo, (int)SecondaryKind.Smoke, out a, out b); Assert.Equal(0, a + b);                  // 只对当前副武器的套装计件（R010.1）
            Func<string, string> why = text => e.Check(Loadout.Parse(text), Rifle, g);
            Assert.Contains("exactly 5", why("helmet:A:speed2+shield2:-"));                          // A 档必须正好 5 点（R002.1）
            Assert.Contains("1 to 4", why("helmet:A:speed5:-"));                                     // 单个词条最高 4 级（R002.2）
            Assert.Contains("at most 10", why("helmet:A:shield4+speed1:-;armor:A:shield4+speed1:-;gloves:C:shield3:-")); // 单项合计最高 10 级（R002.3）
            Assert.Contains("two different attributes", why("necklace:trait:speed2+regen2:3"));      // 特性项链：1 级加 2 级（R003.1）
            Assert.Null(why("necklace:trait:speed1+regen2:3"));
            Assert.Contains("1 to 3", why("weapon:rifle:2-2-0"));                                    // 主武器自带 1 到 3 级（R005）
            Assert.Contains("not the weapon", why("weapon:sword:1-0-0"));
            Assert.Contains("two shield", why("helmet:A:shield2+shield3:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("hat:A:speed5:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("helmet:A:luck5:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("necklace:set:mine-C"));
        }

        [Fact]
        public void WearingALoadoutAppliesItsAffixesSetPiecesAndWeaponLevels()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 0, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            float baseShield = r.Units[Rifle].MaxShield;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 1); Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);       // 先扔两只真眼
            Assert.Equal(2, s.ObjectCount);
            s.E[p].Shield = 10f;
            Assert.Throws<ArgumentException>(() => s.Wear(p, Loadout.Parse("helmet:A:speed5:-")));                  // 不合规的穿不上，什么都不变
            Assert.Equal(10f, s.E[p].Shield); Assert.Null(s.Worn[q]);
            s.Wear(p, Loadout.Parse(Full));
            Assert.Equal(5, s.Attrs[q][Attr.Speed]); Assert.Equal(7, s.Attrs[q][Attr.Shield]); Assert.Equal(5, s.Attrs[q][Attr.Regen]); Assert.Equal(4, s.Attrs[q][Attr.ChargeCount]);
            Assert.Equal(baseShield * 1.7f, s.MaxShieldOf(p), 2); Assert.Equal(s.MaxShieldOf(p), s.E[p].Shield);   // 护盾上限 +70%，合法切换后全满（R008.3）
            Assert.Equal((int)SecondaryKind.Mine, s.SecKind[q]);
            Assert.Equal(Trait.MineGiant | Trait.MineSplit | Trait.MineStealth, s.SecTraits[q]);                    // 4+2
            Assert.Equal(0, s.ObjectCount);                                                                          // 换了副武器：原来的真眼全部销毁（GDD-04-R015.3）
            Assert.Equal(s.SecCapacity(q), s.SecCharges[q]);                                                         // 新副武器满充能（R009.1）
            Assert.Equal(1, s.RogMain[q][Rog.Range]); Assert.Equal(1, s.RogMain[q][Rog.Speed]); Assert.Equal(0, s.RogMain[q][Rog.Track]); // 主武器自带的肉鸽等级（R005）
            // 只换别的装备：副武器的充能与场上的实体不动（R009.4）；属性随之变
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            Wait(s, p, 1);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            int charges = s.SecCharges[q];
            Assert.Equal(1, s.ObjectCount);
            s.Wear(p, Loadout.Parse(Full.Replace("shoes:C:speed3:mine-B", "shoes:C:flight3:-")));
            Assert.Equal(charges, s.SecCharges[q]); Assert.Equal(1, s.ObjectCount);
            Assert.Equal(2, s.Attrs[q][Attr.Speed]); Assert.Equal(3, s.E[p].M.Flight);
            Assert.Equal(Trait.MineGiant | Trait.MineSplit, s.SecTraits[q]);                                         // B 套只剩项链一件：B2 没了
        }

        [Fact]
        public void TheSimulationCountsWhatEachSetEffectAndAffixDid()
        {
            Log log; int p;
            // 分裂雷：放出一颗（带巨大化与分裂两个效果），母雷和六颗子雷的爆炸伤害都记在“分裂”名下，special 是子雷数
            var r = WithSet(SecondaryKind.Mine, 4, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            int near = Native(s, p, Grunt, r.Growth.Mine.ThrowDist + 1f);
            Press(s, p, InputCmd.Secondary);
            Wait(s, p, r.Growth.SetNumbers.GiantSec + r.Growth.Mine.FlightSec + r.Growth.Mine.FuseSec + 0.5);
            var split = s.Effects[q][1]; var giant = s.Effects[q][0];                                                // 位 0 巨大化，位 1 分裂
            Assert.Equal(1, split.Uses); Assert.Equal(1, giant.Uses); Assert.Equal(6f, split.Special);
            Assert.True(split.Dealt > 0f, "the blasts of the split mine were not credited");
            Assert.Equal(1, s.SecondaryUses[q]);
            Assert.False(s.E[near].Alive);
            // 毒素：中毒的怪物本该恢复的护盾记在放毒的人名下；护盾恢复词条恢复了多少也在数
            r = WithSet(SecondaryKind.Smoke, 2, 0);
            s = Start(r, out log, out p);
            q = s.SlotOf[p];
            int m = Native(s, p, Monster, r.Growth.Smoke.ThrowDist);
            s.E[m].Shield = 20f; s.E[p].Shield = 100f;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 5);
            Assert.InRange(s.Effects[q][4].Special, 2f * 3f, 2f * 5.2f);                                             // 位 4 毒素：怪物每秒恢复 2，约 4 秒被禁
            Assert.InRange(s.Regenerated[q], 14f, 16.5f);                                                            // 玩家 300 盾、每秒 1%：5 秒约 15
            // 屏障分发：给出去多少护盾
            r = WithSet(SecondaryKind.Barrier, 4, 0);
            s = Start(r, out log, out p);
            q = s.SlotOf[p];
            s.E[p].Shield = 100f;
            Press(s, p, InputCmd.Secondary);
            Assert.InRange(s.Effects[q][13].Special, 199f, 201f);                                                    // 位 13 分发：玩家从 100 回到 300
            float before = s.Effects[q][13].Blocked;
            Assert.True(s.ObjectStops(r.WildFaction, s.Objects[0].Pos + new Vec2(1.5f, 0f), s.Objects[0].Pos - new Vec2(1.5f, 0f), 40f));
            Assert.Equal(before + 40f, s.Effects[q][13].Blocked);                                                    // 带着它的屏障挡下的伤害
        }
    }
}
