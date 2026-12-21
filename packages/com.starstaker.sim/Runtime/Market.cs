// 交易所的买卖规则（ARC-R339、R340，用户 2026-12-14：全服共用一个交易所，卖素材换货币、用货币买素材，抽税 15%；设定按魔兽世界拍卖行，从最低价的开始买）。
// 这里只有算法：哪几笔挂单成交、各成交多少、花多少、卖家到手多少。挂单和钱包存在服务器上（ZoneStore 的交易所部分），它调这里算。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一笔挂单：谁挂的、哪种素材（MatchRuleSet.Materials 的序号）、还剩几份、每份多少钱。Id 越小挂得越早。</summary>
    public struct MarketOrder { public long Id; public string Seller; public int Material, Count; public long Price;
        /// <summary>还剩几小时到期（Market.ListingHours；存档那一层填，0 是到期了）。</summary>
        public int HoursLeft;
    }

    /// <summary>从哪一笔挂单（Id）买走几份。</summary>
    public struct MarketFill { public long Order; public string Seller; public int Count; public long Price; }

    public static class Market
    {
        /// <summary>成交抽税的百分比（ARC-R339）：从卖家的所得里扣，买家按挂单价付（ARC-R340 按魔兽世界的做法）。</summary>
        public const int TaxPercent = 15;
        /// <summary>挂单挂多久（TPL-R145“需要时限48小时”）：到时候没卖掉的退回卖家——素材回仓库，机器人回制造箱。</summary>
        public const int ListingHours = 48;
        /// <summary>一笔挂单的份数、单价的上限（占位）。</summary>
        public const int MaxCount = 9999; public const long MaxPrice = 1000000;

        /// <summary>卖家到手多少：成交额扣掉税，不满一个货币的零头归税（占位：魔兽世界也是往下取整）。</summary>
        public static long Proceeds(long gross)
        {
            if (gross < 0) throw new ArgumentException("a sale cannot be negative");
            return gross * (100 - TaxPercent) / 100;
        }

        /// <summary>
        /// 买 want 份 material，手里有 coins：从最低价的开始买，同价先买挂得早的；自己的挂单不买（魔兽世界不能买自己的）。
        /// 钱不够买齐就能买多少买多少（Claude 先定）。book 不用排好序。返回成交的各笔，cost 是一共花的。
        /// </summary>
        public static List<MarketFill> Fill(IEnumerable<MarketOrder> book, string buyer, int material, int want, long coins, out long cost)
        {
            if (want < 0 || coins < 0) throw new ArgumentException("cannot buy a negative amount or with negative coins");
            var offers = new List<MarketOrder>();
            foreach (var o in book)
            {
                if (o.Count <= 0 || o.Price <= 0) throw new ArgumentException("order " + o.Id + " has no stock or no price");
                if (o.Material == material && o.Seller != buyer) offers.Add(o);
            }
            offers.Sort((a, b) => a.Price != b.Price ? a.Price.CompareTo(b.Price) : a.Id.CompareTo(b.Id));
            var fills = new List<MarketFill>(); cost = 0;
            foreach (var o in offers)
            {
                if (want <= 0) break;
                long afford = (coins - cost) / o.Price;
                if (afford <= 0) break;   // 已经按价钱排好：后面的只会更贵
                int n = (int)Math.Min(Math.Min(o.Count, want), afford);
                fills.Add(new MarketFill { Order = o.Id, Seller = o.Seller, Count = n, Price = o.Price });
                cost += n * o.Price; want -= n;
            }
            return fills;
        }
    }
}
