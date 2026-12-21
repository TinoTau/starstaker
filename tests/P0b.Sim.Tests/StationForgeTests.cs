// 装备制造中心制作区的三张台子（V0.27.6 第一百七十二节；TPL-R147“制作区是三个台子，主武器，项链，装备……做完以后选择直接穿上还是放进仓库”）：
// 主武器台、项链台、装备台各一张，都在装备制造中心里，是固定的功能物件、挡人；站在哪一张跟前够着的就是哪一张；熔炉只是摆设；
// 台子跟前也算能换装的地方（造出来的可以直接穿上），走开了就不行。
// TPL-R158“台子只管做和穿，不穿的直接进仓库，存取只在储物箱”：台子跟前不能把装备拿进背包、放回仓库，储物箱跟前才行。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationForgeTests
    {
        static readonly StationUse[] Benches = { StationUse.WeaponBench, StationUse.NecklaceBench, StationUse.GearBench };

        /// <summary>这张台子朝房间正中那一侧、离它的边 away 米的地方。</summary>
        static Vec2 InFrontOf(int prop, float away) { var c = StationProps.All[prop].Centre; return new Vec2(c.X, c.Z - StationProps.All[prop].HalfBack - away); }

        [Fact]
        public void TheGearForgeHoldsThreeBenchesAndTheFurnaceIsOnlyDecoration()
        {
            var terrain = new Simulation(MatchRuleSet.Create(StationLayout.Name)).Terrain;
            foreach (var use in Benches)
            {
                Assert.True(StationProps.IsGearBench(use));
                int n = 0, i = -1;
                for (int k = 0; k < StationProps.All.Length; k++) if (StationProps.All[k].Use == use) { n++; i = k; }
                Assert.Equal(1, n);
                var p = StationProps.All[i];
                Assert.Equal(StationRoomKind.Forge, StationLayout.KindOf(p.Ring, p.Room));
                Assert.True(p.Functional && p.Solid, p.Name);
                Assert.True(p.Back > 0f, p.Name + " stands on the back-wall side of the middle of the room");
                Assert.Equal(i, StationProps.UsableNear(InFrontOf(i, 1f), StationProps.Reach));   // 站在哪一张跟前，按交互键开的就是哪一张
                Assert.True(terrain.CircleBlocked(Terrain.MainRoom, p.Centre.X, p.Centre.Z, 0.4f), p.Name + " should block the way");
            }
            foreach (var use in new[] { StationUse.Storage, StationUse.Bank, StationUse.RobotBox, StationUse.None }) Assert.False(StationProps.IsGearBench(use));
            // 熔炉留作摆设：还在、挡人，但走到跟前没有能用的东西；房间里能用的只有那三张台子
            int furnace = Array.FindIndex(StationProps.All, p => p.Name == "forge furnace");
            Assert.True(furnace >= 0 && StationProps.All[furnace].Solid);
            Assert.Equal(StationUse.None, StationProps.All[furnace].Use);
            foreach (var p in StationProps.All)
                if (StationLayout.KindOf(p.Ring, p.Room) == StationRoomKind.Forge && p.Use != StationUse.None) Assert.True(StationProps.IsGearBench(p.Use) || p.Use == StationUse.TrialBox, p.Name);
        }

        [Fact]
        public void GearCanBeChangedAtAnyOfTheThreeBenchesAndNotOnceYouWalkAway()
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            int a = s.JoinPlayer(0, 0);
            s.Step(); s.Step();
            var mine = Loadout.Parse("weapon:rifle:2-1-0;sec:mine"); var other = Loadout.Parse("weapon:sword:1-0-0;sec:smoke");
            s.Wear(a, mine);
            string why;
            foreach (var use in Benches)
            {
                int i = Array.FindIndex(StationProps.All, p => p.Use == use);
                s.E[a].M.Pos = InFrontOf(i, 1.5f); s.Step();
                Assert.True(StationProps.NearGearSpot(s.E[a].M.Pos));
                Assert.True(s.CanSwitchHere(a), StationProps.All[i].Name);
                Assert.Equal(WearResult.Ok, s.TryWear(a, other, out why));
                Assert.Equal(WearResult.Ok, s.TryWear(a, mine, out why));
                // 走开（离台子的边 6 米，够不着了）：换不了
                s.E[a].M.Pos = InFrontOf(i, 6f); s.Step();
                Assert.False(StationProps.NearGearSpot(s.E[a].M.Pos));
                Assert.False(s.CanSwitchHere(a));
                Assert.Equal(WearResult.NotInFort, s.TryWear(a, other, out why));
                Assert.Contains("gear forge", why);
            }
            // 台子跟前只管造和穿：把仓库里的拿进背包不行；到储物箱跟前才行，带着走回台子跟前也放不回去（TPL-R158）
            int q = s.SlotOf[a], item = Array.FindIndex(s.Rules.Equip.Catalogue, t => t.StartsWith("helmet", StringComparison.Ordinal));
            Assert.True(item >= 0 && s.Bag[q][item] > 0);
            int had = s.Bag[q][item], bench = Array.FindIndex(StationProps.All, p => p.Use == StationUse.GearBench), storage = Array.FindIndex(StationProps.All, p => p.Use == StationUse.Storage);
            s.E[a].M.Pos = InFrontOf(bench, 1.5f); s.Step();
            Assert.True(s.CanSwitchHere(a)); Assert.False(s.CanStoreHere(a));
            s.SubmitMoveGear(a, item, true); s.Step();
            Assert.Equal(had, s.Bag[q][item]); Assert.Equal(0, s.PackUsed(q));
            var sc = StationProps.All[storage].Centre;
            s.E[a].M.Pos = new Vec2(sc.X + StationProps.All[storage].HalfAlong + 1.5f, sc.Z); s.Step();
            Assert.True(s.CanStoreHere(a));
            s.SubmitMoveGear(a, item, true); s.Step();
            Assert.Equal(had - 1, s.Bag[q][item]); Assert.Equal(1, s.PackUsed(q));
            s.E[a].M.Pos = InFrontOf(bench, 1.5f); s.Step();
            s.SubmitMoveGear(a, item, false); s.Step();
            Assert.Equal(had - 1, s.Bag[q][item]); Assert.Equal(1, s.PackUsed(q));
            // 别的功能物件跟前不算（机器人制造中心的制造箱）
            int box = Array.FindIndex(StationProps.All, p => p.Use == StationUse.RobotBox);
            s.E[a].M.Pos = InFrontOf(box, 1.5f); s.Step();
            Assert.False(s.CanSwitchHere(a));
        }
    }
}
