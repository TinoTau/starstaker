// 装备库和对局里的仓库对得上（代码审查 2026-12-20 的 X1、X2、X3）：
//   X1 穿着试验箱的临时装备时，被换下来的那一件不能拆、不能卖、不能拿走；进场时身上穿着而他没有的脱掉，不补。
//   X2 空间站的装备表：没人用的条目回收，表不会越长越大。
//   X3 装备库有上限：到了地上的捡不起来。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class GearLedgerTests
    {
        static Vec2 AtBox { get { int i = Array.FindIndex(StationProps.All, p => p.Use == StationUse.TrialBox); var c = StationProps.All[i].Centre; return new Vec2(c.X, c.Z + StationProps.All[i].HalfBack + 1.5f); } }
        static Vec2 InHall { get { return StationLayout.Centre(0, 1) + new Vec2(0f, -35f); } }
        static void Put(Simulation s, int e, Vec2 at) { s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f); }
        const string Rifle = "weapon:rifle:2-1-0", Hammer = "weapon:hammer:0-2-1", Helmet = "helmet:A:shield4+speed1:mine-A", Armor = "armor:A:regen3+flight2:-";

        static Simulation Station(out int a)
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            a = s.JoinPlayer(0, 0); s.Step(); s.Step();
            return s;
        }

        [Fact]
        public void TheGearSetAsideForTrialGearCannotBeTakenAwayWhileItWaitsToGoBackOn()
        {
            int a; var s = Station(out a); int q = s.SlotOf[a]; string why;
            s.SetOwned(a, new[] { Rifle, Helmet });
            s.Wear(a, Loadout.Parse(Rifle + ";" + Helmet + ";sec:mine"));
            Put(s, a, AtBox); s.Step();
            Assert.False(s.TakeGear(a, Rifle));                                    // 穿着的唯一一件：本来就拿不走
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, Hammer, out why));      // 领一把临时主武器：步枪被换下来
            Assert.Equal(Hammer, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon]));
            Assert.False(s.TakeGear(a, Rifle));                                    // 换下来的还是拿不走（拆、卖都走这里）
            Assert.False(s.TakeGear(a, Helmet));                                   // 还穿着的那一件也一样
            Assert.Equal(1, s.Bag[q][s.Rules.Equip.CatalogueIndex(Rifle)]);
            Put(s, a, InHall); s.Step(); s.Step();                                 // 走出装备制造中心：换回自己的那一身，那一件还是他的
            Assert.Equal(Rifle, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon]));
            Assert.True(s.Owns(a, Rifle)); Assert.Empty(s.FitWornToOwned(a));
            // 多一把一样的：只扣一件，多出来的拿得走
            s.GiveGear(a, Rifle);
            Assert.True(s.TakeGear(a, Rifle)); Assert.False(s.TakeGear(a, Rifle));
        }

        [Fact]
        public void EnteringInGearYouNoLongerOwnTakesItOffInsteadOfHandingItOut()
        {
            int a; var s = Station(out a); int q = s.SlotOf[a];
            // 存着的那一身里有他已经没有的头盔：脱掉，不补
            s.SetOwned(a, new[] { Rifle, Armor });
            s.Wear(a, Loadout.Parse(Rifle + ";" + Helmet + ";" + Armor));
            Assert.Empty(s.FitWornToOwned(a));
            Assert.Null(s.Worn[q].Items[(int)Slot.Helmet]); Assert.NotNull(s.Worn[q].Items[(int)Slot.Armor]);
            Assert.False(s.Owns(a, Helmet)); Assert.Equal(2, s.Bag[q].Total);
            // 存着的主武器已经不是他的，但他有别的一把：换成那一把，不发新的
            s.SetOwned(a, new[] { Hammer });
            s.Wear(a, Loadout.Parse(Rifle));
            Assert.Empty(s.FitWornToOwned(a));
            Assert.Equal(Hammer, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon])); Assert.Equal(1, s.Bag[q].Total);
            // 一把主武器都没有（第一次来）：发第一次来的那一把，只发一次
            s.SetOwned(a, new string[0]);
            s.Wear(a, Loadout.Parse(Rifle));
            string first = s.Rules.Equip.FirstLoadout;
            Assert.Equal(new[] { first }, s.FitWornToOwned(a).ToArray());
            Assert.Equal(first, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon])); Assert.Equal(1, s.Bag[q].Total);
            Assert.Empty(s.FitWornToOwned(a));
        }

        [Fact]
        public void TheStationGearTableGivesBackEntriesNobodyUses()
        {
            int a; var s = Station(out a); var e = s.Rules.Equip; int list = e.ListCount; string why;
            s.SetOwned(a, new[] { Rifle });
            s.Wear(a, Loadout.Parse(Rifle));
            var rng = new Rng(3); int sweep = (int)(11f * s.Rules.TickHz);
            for (int round = 0; round < 6; round++)
            {
                Put(s, a, AtBox); s.Step();
                for (int k = 0; k < 20; k++) Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, GearForge.RollTrial("helmet:-", e, s.Rules.Growth, rng), out why));
                Put(s, a, InHall); for (int t = 0; t < sweep; t++) s.Step();   // 走出去：临时的没了；过一次回收
                Assert.Equal(0, s.TrialGearCount(a));
            }
            Assert.True(e.Catalogue.Length <= list + 1 + 20, "the table grew to " + e.Catalogue.Length + " though only one crafted item and at most 20 temporary pieces were ever in use at once");
            Assert.Equal(list, e.CatalogueIndex(Rifle) >= list ? list : -1);         // 他自己的那一件一直在、序号没变
            Assert.True(s.Owns(a, Rifle));
            // 人走了：他带进来的那一条也空出来，下一个人的装备用它
            s.LeavePlayer(a); for (int t = 0; t < sweep; t++) s.Step();
            Assert.Equal(-1, e.CatalogueIndex(Rifle));
            int b = s.JoinPlayer(0, 0); s.SetOwned(b, new[] { Hammer });
            Assert.True(e.CatalogueIndex(Hammer) >= list && e.CatalogueIndex(Hammer) < list + 21);
            Assert.Equal(1, s.Bag[s.SlotOf[b]].Total);
        }

        // 在试验箱跟前点过的肉鸽等级：再领一件别的部位不冲掉（Unity 查看 r528 看到再领一件就没了）；
        // 换了一把主武器，主武器那三级不继承、回到新武器自带的，副武器的照旧（STN-R60）；走出装备制造中心才都回去
        [Fact]
        public void LevelsSetAtTheTrialBoxSurviveTakingAnotherPieceButNotAnotherWeaponAndGoWhenYouLeave()
        {
            int a; var s = Station(out a); int q = s.SlotOf[a]; string why;
            s.SetOwned(a, new[] { Rifle });
            s.Wear(a, Loadout.Parse(Rifle + ";sec:mine"));
            Put(s, a, AtBox); s.Step();
            Assert.True(s.SetTrialRogue(a, new[] { 6, 5, 4 }, new[] { 3, 2, 1 }));
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, Helmet, out why));
            Assert.Equal(new byte[] { 6, 5, 4 }, s.RogMain[q]); Assert.Equal(new byte[] { 3, 2, 1 }, s.RogSec[q]);
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, Hammer, out why));   // 换了一把主武器：主武器回到锤子自带的 0-2-1，副武器还是手动点的
            Assert.Equal(new byte[] { 0, 2, 1 }, s.RogMain[q]); Assert.Equal(new byte[] { 3, 2, 1 }, s.RogSec[q]);
            Assert.True(s.SetTrialRogue(a, new[] { 5, 5, 5 }, new[] { 3, 2, 1 }));   // 给锤子重新点
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, Armor, out why));
            Assert.Equal(new byte[] { 5, 5, 5 }, s.RogMain[q]);
            Put(s, a, InHall); s.Step(); s.Step();
            Assert.Equal(2, s.RogMain[q][Rog.Range]); Assert.Equal(1, s.RogMain[q][Rog.Speed]);   // 回到自己那把步枪自带的 2-1-0
            Assert.Equal(s.Rules.Growth.StartSecLevel, s.RogSec[q][0]);
        }
    }
}
