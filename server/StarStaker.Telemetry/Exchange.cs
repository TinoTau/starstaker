// 交易所（ARC-R339、R340，用户 2026-12-14）：全服共用一个，玩家挂单卖素材换货币、用货币买素材，成交抽税 15%（从卖家所得里扣），买的时候从最低价的开始买。
// 挂单和钱包与地主仓库存在同一个库里、用同一把锁、同一个事务：卖的时候素材从仓库进挂单、买的时候素材进仓库钱出钱包，中间不会只做一半。
// 哪几笔成交、各多少、卖家到手多少由模拟里的 Market 算（Market.Fill、Market.Proceeds），这里只管存取。
// 挂单挂 Market.ListingHours 小时（TPL-R145“需要时限48小时”）：到时候没卖掉的退回卖家（ExpireListings，素材、机器人、装备一起收）。
// 没做（魔兽世界有、用户确认先不做）：挂单押金、邮箱。
using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        /// <summary>一名玩家同时最多挂几笔（占位）。</summary>
        public const int MaxOrdersEach = 50;

        void CreateExchange()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS wallets (player TEXT PRIMARY KEY, coins INTEGER NOT NULL);"
                    + "CREATE TABLE IF NOT EXISTS orders (id INTEGER PRIMARY KEY AUTOINCREMENT, seller TEXT NOT NULL, material INTEGER NOT NULL, count INTEGER NOT NULL, price INTEGER NOT NULL, listed TEXT NOT NULL);"
                    + "CREATE INDEX IF NOT EXISTS orders_by_price ON orders (material, price, id);"   // 买：按素材从最低价找
                    + "CREATE INDEX IF NOT EXISTS orders_by_seller ON orders (seller)";             // 数自己挂了几笔
                c.ExecuteNonQuery();
            }
        }

        bool inTx;
        /// <summary>一段读改写放在一个事务里（同一把锁）：中途报错就全部不算。已经在事务里的直接接着做。</summary>
        T Atomic<T>(Func<T> work)
        {
            lock (gate)
            {
                if (inTx) return work();
                inTx = true;
                try
                {
                    using (var tx = db.BeginTransaction())
                    {
                        T result = work();
                        tx.Commit();
                        return result;
                    }
                }
                finally { inTx = false; }
            }
        }

        long CoinsOf(string player)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT coins FROM wallets WHERE player = $p";
                c.Parameters.AddWithValue("$p", player);
                object v = c.ExecuteScalar();
                return v == null ? 0L : (long)v;
            }
        }

        void SetCoins(string player, long coins)
        {
            if (coins < 0) throw new InvalidOperationException("a wallet cannot hold a negative amount");
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO wallets (player, coins) VALUES ($p, $c) ON CONFLICT(player) DO UPDATE SET coins = $c";
                c.Parameters.AddWithValue("$p", player); c.Parameters.AddWithValue("$c", coins);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这名玩家的货币。</summary>
        public long Coins(string player) { CheckKey(player); lock (gate) return CoinsOf(player); }

        /// <summary>给这名玩家加货币（现在只有测试数据用：货币的来源还没做）。</summary>
        public void AddCoins(string player, long add)
        {
            CheckKey(player);
            if (add < 0) throw new ArgumentException("cannot add a negative amount");
            Atomic(() => { SetCoins(player, CoinsOf(player) + add); return 0; });
        }

        /// <summary>现在挂着的单（material 为负是全部），按素材、价钱、先后排。</summary>
        public List<MarketOrder> Book(int material = -1)
        {
            return Atomic(() => { ExpireListings(); return material >= 0 ? Orders("material = $v", material) : Orders(null, null); });
        }

        /// <summary>挂单里合条件的那些（where 里用 $v 代一个值；null 是全部），按素材、价钱、先后排。只按条件查，不把整本读出来再挑。</summary>
        List<MarketOrder> Orders(string where, object value)
        {
            var book = new List<MarketOrder>();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT id, seller, material, count, price, listed FROM orders" + (where != null ? " WHERE " + where : "") + " ORDER BY material, price, id";
                if (where != null) c.Parameters.AddWithValue("$v", value);
                using (var r = c.ExecuteReader())
                    while (r.Read()) book.Add(new MarketOrder { Id = r.GetInt64(0), Seller = r.GetString(1), Material = r.GetInt32(2), Count = r.GetInt32(3), Price = r.GetInt64(4), HoursLeft = HoursLeft(r.GetString(5)) });
            }
            return book;
        }

        /// <summary>现在这一刻，写成存进库里的那种字（挂单的 listed）。</summary>
        string NowText() { return Clock().ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture); }
        /// <summary>挂单还剩几小时到期（往上取整；到期的是 0）。</summary>
        int HoursLeft(string listed)
        {
            var at = DateTime.Parse(listed, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);
            double left = (at.AddHours(Market.ListingHours) - Clock().ToUniversalTime()).TotalHours;
            return left <= 0 ? 0 : (int)Math.Ceiling(left);
        }

        /// <summary>
        /// 到期的挂单退回卖家（TPL-R145）：素材回仓库，机器人回到名下。看清单、买、卖之前都先收一遍，所以到期的挂单买不到、也不会一直占着名额。调用的人在事务里。
        /// </summary>
        void ExpireListings()
        {
            string cutoff = Clock().ToUniversalTime().AddHours(-Market.ListingHours).ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            foreach (var o in Orders("listed <= $v", cutoff))
            {
                var z = Read(o.Seller, ZoneId.None); z.Materials[o.Material] += o.Count; Write(z);
                using (var c = db.CreateCommand()) { c.CommandText = "DELETE FROM orders WHERE id = $i"; c.Parameters.AddWithValue("$i", o.Id); c.ExecuteNonQuery(); }
            }
            ExpirePieceListings(cutoff);   // 机器人、装备（PieceMarket.cs）
        }

        long InsertOrder(string seller, int material, int count, long price)
        {
            if ((uint)material >= (uint)materialCount) throw new ArgumentException("there is no material " + material);
            if (count < 1 || count > Market.MaxCount) throw new ArgumentException("an order sells 1 to " + Market.MaxCount + " at a time");
            if (price < 1 || price > Market.MaxPrice) throw new ArgumentException("a price is 1 to " + Market.MaxPrice + " each");
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO orders (seller, material, count, price, listed) VALUES ($s, $m, $n, $p, $t); SELECT last_insert_rowid()";
                c.Parameters.AddWithValue("$s", seller); c.Parameters.AddWithValue("$m", material); c.Parameters.AddWithValue("$n", count); c.Parameters.AddWithValue("$p", price);
                c.Parameters.AddWithValue("$t", NowText());
                return (long)c.ExecuteScalar();
            }
        }

        /// <summary>挂单卖：素材从这名玩家的仓库里拿出来放进挂单（卖掉或撤单之前不在仓库里）。返回挂单的编号。仓库里不够、挂得太多报错。</summary>
        public long Sell(string player, int material, int count, long price)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 仓库押在对局里时不能卖（TPL-R59）；和进局押仓库在同一把锁里（HoldWarehouse）
                ExpireListings();
                var z = Read(player, ZoneId.None);
                if (Orders("seller = $v", player).Count >= MaxOrdersEach) throw new InvalidOperationException("you already have " + MaxOrdersEach + " orders up; cancel one first");
                long id = InsertOrder(player, material, count, price);   // 先查数对不对
                if (z.Materials[material] < count) throw new InvalidOperationException("the warehouse holds " + z.Materials[material] + " of that material, not " + count);
                z.Materials[material] -= count;
                Write(z);
                return id;
            });
        }

        /// <summary>测试数据（ARC-R342）：凭空挂一笔单，不从谁的仓库里拿。卖出的钱记在 seller 的钱包里。</summary>
        public long SeedOrder(string seller, int material, int count, long price)
        {
            CheckKey(seller);
            return Atomic(() => InsertOrder(seller, material, count, price));
        }

        /// <summary>撤单：剩下没卖掉的素材回仓库。不是自己的单、已经卖完的报错。</summary>
        public void Cancel(string player, long id)
        {
            CheckKey(player);
            Atomic(() =>
            {
                var mine = Orders("id = $v", id);
                if (mine.Count != 1 || mine[0].Seller != player) throw new InvalidOperationException("you have no order " + id);
                var found = mine[0];
                var z = Read(player, ZoneId.None);
                TakeFromOrder(id, found.Count, found.Count);
                z.Materials[found.Material] += found.Count;
                Write(z);
                return 0;
            });
        }

        void TakeFromOrder(long id, int take, int had)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = take >= had ? "DELETE FROM orders WHERE id = $i" : "UPDATE orders SET count = count - $n WHERE id = $i";
                c.Parameters.AddWithValue("$i", id); c.Parameters.AddWithValue("$n", take);
                if (c.ExecuteNonQuery() != 1) throw new InvalidOperationException("order " + id + " is gone");
            }
        }

        /// <summary>
        /// 给读出来的这一份产区买 want 份 material（在 Atomic、Change 里调）：从最低价的开始（Market.Fill），钱从它的钱包出、素材进它的仓库（都改在 z 上，由调用方写回），
        /// 卖家到手的是扣过税的（Market.Proceeds）。返回买到几份。
        /// </summary>
        int BuyFor(Estate z, int material, int want)
        {
            var book = Orders("material = $v", material);
            book.RemoveAll(o => o.HoursLeft == 0);   // 到期了、还没来得及退回的不卖（这里不退：调用的人手里拿着读出来的仓库，退回要在读之前，见 Buy、Sell、Book）
            long cost;
            var fills = Market.Fill(book, z.Player, material, want, z.Coins, out cost);
            int got = 0;
            foreach (var f in fills)
            {
                int had = 0; foreach (var o in book) if (o.Id == f.Order) had = o.Count;
                TakeFromOrder(f.Order, f.Count, had);
                SetCoins(f.Seller, CoinsOf(f.Seller) + Market.Proceeds(f.Count * f.Price));
                got += f.Count;
            }
            z.Coins -= cost; z.Materials[material] += got;
            return got;
        }

        /// <summary>买：从最低价的开始买 want 份，钱不够买齐就能买多少买多少。返回买到几份，cost 是花的。</summary>
        public int Buy(string player, int material, int want, out long cost)
        {
            CheckKey(player);
            if ((uint)material >= (uint)materialCount) throw new ArgumentException("there is no material " + material);
            if (want < 1 || want > Market.MaxCount) throw new ArgumentException("buy 1 to " + Market.MaxCount + " at a time");
            long spent = 0;
            int got = Atomic(() =>
            {
                ExpireListings();
                var z = Read(player, ZoneId.None);
                long before = z.Coins;
                int n = BuyFor(z, material, want);
                spent = before - z.Coins;
                Write(z);
                return n;
            });
            cost = spent;
            return got;
        }
    }
}
