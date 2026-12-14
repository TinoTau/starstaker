// 交易所的买卖规则（ARC-R339、R340）：从最低价的开始买、同价先买挂得早的、不买自己的、钱不够买齐就能买多少买多少、卖家所得扣税 15%。
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class MarketTests
    {
        static MarketOrder O(long id, string seller, int material, int count, long price) { return new MarketOrder { Id = id, Seller = seller, Material = material, Count = count, Price = price }; }

        [Fact]
        public void BuyingStartsFromTheLowestPriceAndTheOldestOrderAtThatPrice()
        {
            var book = new List<MarketOrder> { O(1, "a", 0, 5, 20), O(2, "b", 0, 5, 10), O(3, "c", 0, 5, 10), O(4, "d", 1, 5, 1), O(5, "me", 0, 5, 1) };
            long cost;
            var fills = Market.Fill(book, "me", 0, 12, 1000, out cost);
            // 自己挂的 1 块那笔不买；别的素材不买；先 10 块的两笔（先挂的在前），再 20 块的
            Assert.Equal(3, fills.Count);
            Assert.Equal(2, fills[0].Order); Assert.Equal(5, fills[0].Count);
            Assert.Equal(3, fills[1].Order); Assert.Equal(5, fills[1].Count);
            Assert.Equal(1, fills[2].Order); Assert.Equal(2, fills[2].Count);
            Assert.Equal(5 * 10 + 5 * 10 + 2 * 20, cost);
        }

        [Fact]
        public void WithTooFewCoinsItBuysWhatItCanAfford()
        {
            var book = new List<MarketOrder> { O(1, "a", 0, 5, 10), O(2, "b", 0, 5, 20) };
            long cost;
            var fills = Market.Fill(book, "me", 0, 10, 75, out cost);
            Assert.Equal(2, fills.Count); Assert.Equal(5, fills[0].Count); Assert.Equal(1, fills[1].Count);   // 50 买完便宜的，剩 25 只够一份 20 的
            Assert.Equal(70, cost);
            Assert.Empty(Market.Fill(book, "me", 0, 10, 9, out cost)); Assert.Equal(0, cost);
            Assert.Empty(Market.Fill(book, "me", 3, 10, 1000, out cost));   // 没人卖这种
        }

        [Fact]
        public void TheSellerKeepsWhatIsLeftAfterTheFifteenPercentTax()
        {
            Assert.Equal(15, Market.TaxPercent);
            Assert.Equal(85, Market.Proceeds(100));
            Assert.Equal(8, Market.Proceeds(10));    // 8.5：零头归税
            Assert.Equal(0, Market.Proceeds(1));
        }

        [Fact]
        public void TheZoneTextCarriesTheCoins()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            var z = new ZoneState { Landform = Landform.Plain, Seed = 5, Materials = new int[rules.Materials.Length], Layout = new Blueprint { Name = "zone" }, RepairOwed = new float[rules.Materials.Length], Coins = 1234567890123L };
            Assert.Equal(1234567890123L, ZoneState.Parse(z.ToText()).Coins);
            Assert.Throws<System.FormatException>(() => ZoneState.Parse(z.ToText().Replace("coins 1234567890123", "coins -5")));
        }
    }
}
