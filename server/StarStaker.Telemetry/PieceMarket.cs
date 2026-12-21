// 拍卖行里一件一笔的东西：机器人、装备（V0.27.6 第一百六十五、一百七十三节；TPL-R98“永久机器人和强化机器人……可以放进拍卖行交易”、
// TPL-R149“武器项链装备都可以交易”；ARC-R339、R340）。素材是一堆一堆按份卖的，在 Exchange.cs。
// 一件一笔、一口价。挂上去的那一件从卖家手里拿走、由挂单记着；撤单、到期（Market.ListingHours 小时，TPL-R145；和素材一起在 ExpireListings 里收）还给卖家，成交交给买家。
// 买家按挂单价付，卖家到手扣 15% 的税（Market.Proceeds，和素材同一个算法）。钱包、东西、挂单在同一个事务里改。
// 机器人和装备只有三处不一样，都在 pieceKinds 这张表里：挂单里记什么（机器人的编号、装备的文本）、怎么从卖家手里拿走、怎么交到一个人手里。
// 再加一类（能源动物、外观，TPL-R146）就是往表里加一行。原来是 RobotMarket.cs、GearMarket.cs 各写一遍（代码审查 2026-12-20 B8）。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    /// <summary>拍卖行里挂着的一台机器人。</summary>
    public sealed class RobotOrder { public long Id; public string Seller; public long Price; public ForgedRobot Robot; public int HoursLeft; }
    /// <summary>拍卖行里挂着的一件装备。</summary>
    public sealed class GearOrder { public long Id; public string Seller; public long Price; public string Item; public int HoursLeft; }

    public sealed partial class EstateStore
    {
        /// <summary>拍卖行押着的机器人记在这个名下（不是哪个玩家：玩家的身份里没有 @ 开头的）。</summary>
        public const string RobotEscrow = "@auction";
        const string PieceRobot = "robot", PieceGear = "gear";

        /// <summary>一类一件一笔的东西：What 是报错时怎么叫它；Take 把它从卖家手里拿走（不是他的、不能卖就报错）；Give 把它交到一个人手里（撤单、到期是卖家，成交是买家；bought：是买来的）。</summary>
        sealed class PieceKind { public string What; public Action<string, string> Take; public Action<string, string, bool> Give; }
        Dictionary<string, PieceKind> pieceKinds;

        /// <summary>一笔挂单：Payload 是机器人的编号或装备的文本。</summary>
        sealed class PieceOrder { public long Id; public string Seller, Payload; public long Price; public int HoursLeft; }

        void CreatePieceMarket()
        {
            pieceKinds = new Dictionary<string, PieceKind>
            {
                { PieceRobot, new PieceKind { What = "robot",
                    Take = (seller, id) =>
                    {
                        var r = OwnRobot(seller, long.Parse(id, CultureInfo.InvariantCulture));
                        if (!r.Usable) throw new InvalidOperationException("robot " + id + " needs a repair before it can be sold");
                        SetRobotOwner(r.Id, RobotEscrow);   // 押在拍卖行名下：卖家的制造箱、编队里都没有它了
                    },
                    Give = (to, id, bought) => SetRobotOwner(long.Parse(id, CultureInfo.InvariantCulture), to) } },
                { PieceGear, new PieceKind { What = "piece of gear",
                    Take = (seller, item) => { if (!RemoveGear(seller, item)) throw new InvalidOperationException("you do not own " + item); },
                    Give = (to, item, bought) => { if (bought) CheckGearRoom(to); AddGear(to, item); } } },
            };
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS piece_orders (id INTEGER PRIMARY KEY AUTOINCREMENT, kind TEXT NOT NULL, seller TEXT NOT NULL, payload TEXT NOT NULL, price INTEGER NOT NULL, listed TEXT NOT NULL)";
                c.ExecuteNonQuery();
            }
            // r511、r522 那两版是一类一张表（robot_orders、gear_orders）：挂着的单搬过来，老表删掉
            MoveOldOrders("robot_orders", PieceRobot, "robot"); MoveOldOrders("gear_orders", PieceGear, "item");
        }

        void MoveOldOrders(string table, string kind, string column)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $t";
                c.Parameters.AddWithValue("$t", table);
                if ((long)c.ExecuteScalar() == 0) return;
            }
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO piece_orders (kind, seller, payload, price, listed) SELECT $k, seller, CAST(" + column + " AS TEXT), price, listed FROM " + table + " ORDER BY id; DROP TABLE " + table;
                c.Parameters.AddWithValue("$k", kind);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这一类挂着的单里合条件的（where 里用 $v 代一个值；null 是全部），从便宜的排起。</summary>
        List<PieceOrder> PieceOrders(string kind, string where, object value)
        {
            var list = new List<PieceOrder>();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT id, seller, payload, price, listed FROM piece_orders WHERE kind = $k" + (where == null ? "" : " AND " + where) + " ORDER BY price, id";
                c.Parameters.AddWithValue("$k", kind);
                if (where != null) c.Parameters.AddWithValue("$v", value);
                using (var r = c.ExecuteReader())
                    while (r.Read()) list.Add(new PieceOrder { Id = r.GetInt64(0), Seller = r.GetString(1), Payload = r.GetString(2), Price = r.GetInt64(3), HoursLeft = HoursLeft(r.GetString(4)) });
            }
            return list;
        }

        void DeletePieceOrder(long id)
        {
            using (var c = db.CreateCommand()) { c.CommandText = "DELETE FROM piece_orders WHERE id = $i"; c.Parameters.AddWithValue("$i", id); c.ExecuteNonQuery(); }
        }

        void SetRobotOwner(long robot, string owner)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "UPDATE robots SET owner = $o WHERE id = $i";
                c.Parameters.AddWithValue("$o", owner); c.Parameters.AddWithValue("$i", robot);
                c.ExecuteNonQuery();
            }
        }

        /// <summary>到期的一件一笔的挂单：东西还给卖家（ExpireListings 调，在事务里）。</summary>
        void ExpirePieceListings(string cutoff)
        {
            foreach (var kv in pieceKinds)
                foreach (var o in PieceOrders(kv.Key, "listed <= $v", cutoff)) { kv.Value.Give(o.Seller, o.Payload, false); DeletePieceOrder(o.Id); }
        }

        /// <summary>把自己的一件挂上拍卖行。返回挂单的编号。不是他的、价钱出界、挂满了、家当押在对局里都报错，什么都不变。</summary>
        long SellPiece(string player, string kind, string payload, long price)
        {
            CheckKey(player);
            if (price < 1 || price > Market.MaxPrice) throw new ArgumentException("the price is 1 to " + Market.MaxPrice);
            var k = pieceKinds[kind];
            return Atomic(() =>
            {
                WarehouseLocks.CheckFree(player);   // 家当押在对局里的时候不能挂（和卖素材同一条，TPL-R59）
                ExpireListings();
                if (PieceOrders(kind, "seller = $v", player).Count >= MaxOrdersEach) throw new InvalidOperationException("you already have " + MaxOrdersEach + " of these up; cancel one first");
                k.Take(player, payload);
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO piece_orders (kind, seller, payload, price, listed) VALUES ($k, $s, $l, $p, $t); SELECT last_insert_rowid()";
                    c.Parameters.AddWithValue("$k", kind); c.Parameters.AddWithValue("$s", player); c.Parameters.AddWithValue("$l", payload); c.Parameters.AddWithValue("$p", price); c.Parameters.AddWithValue("$t", NowText());
                    return (long)c.ExecuteScalar();
                }
            });
        }

        /// <summary>撤单：东西还给卖家。不是自己的单、已经卖掉的报错。返回撤下来的那一笔。</summary>
        PieceOrder CancelPiece(string player, string kind, long order)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                var rows = PieceOrders(kind, "id = $v", order);
                if (rows.Count == 0 || rows[0].Seller != player) throw new InvalidOperationException("you have no " + pieceKinds[kind].What + " order " + order);
                pieceKinds[kind].Give(player, rows[0].Payload, false);
                DeletePieceOrder(order);
                return rows[0];
            });
        }

        /// <summary>买下一件：买家付挂单价，卖家到手扣税以后的，东西归买家。自己的不能买，钱不够报错，什么都不变。返回买下的那一笔。</summary>
        PieceOrder BuyPiece(string player, string kind, long order)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                ExpireListings();
                var rows = PieceOrders(kind, "id = $v", order);
                string what = pieceKinds[kind].What;
                if (rows.Count == 0) throw new InvalidOperationException("that " + what + " is no longer for sale");
                var o = rows[0];
                if (o.Seller == player) throw new InvalidOperationException("that is your own " + what + ": cancel the auction to take it back");
                long have = CoinsOf(player);
                if (have < o.Price) throw new InvalidOperationException("it costs " + o.Price + " and you have " + have);
                pieceKinds[kind].Give(player, o.Payload, true);
                SetCoins(player, have - o.Price);
                SetCoins(o.Seller, CoinsOf(o.Seller) + Market.Proceeds(o.Price));
                DeletePieceOrder(order);
                return o;
            });
        }

        // ---- 机器人 ----
        /// <summary>拍卖行里挂着的机器人，从便宜的排起。</summary>
        public List<RobotOrder> RobotBook()
        {
            return Atomic(() =>
            {
                ExpireListings();
                var list = new List<RobotOrder>();
                foreach (var o in PieceOrders(PieceRobot, null, null))
                {
                    var rows = ReadRobots("id = $v", long.Parse(o.Payload, CultureInfo.InvariantCulture));
                    if (rows.Count > 0) list.Add(new RobotOrder { Id = o.Id, Seller = o.Seller, Price = o.Price, Robot = rows[0], HoursLeft = o.HoursLeft });
                }
                return list;
            });
        }
        /// <summary>把自己的一台机器人挂上拍卖行（要修的不能挂）。返回挂单的编号。</summary>
        public long SellRobot(string player, long robot, long price) { return SellPiece(player, PieceRobot, robot.ToString(CultureInfo.InvariantCulture), price); }
        /// <summary>撤单：那一台还给卖家。</summary>
        public void CancelRobot(string player, long order) { CancelPiece(player, PieceRobot, order); }
        /// <summary>买下一台。返回花了多少。</summary>
        public long BuyRobot(string player, long order) { return BuyPiece(player, PieceRobot, order).Price; }

        // ---- 装备 ----
        /// <summary>拍卖行里挂着的装备，从便宜的排起。</summary>
        public List<GearOrder> GearBook()
        {
            return Atomic(() =>
            {
                ExpireListings();
                var list = new List<GearOrder>();
                foreach (var o in PieceOrders(PieceGear, null, null)) list.Add(new GearOrder { Id = o.Id, Seller = o.Seller, Price = o.Price, Item = o.Payload, HoursLeft = o.HoursLeft });
                return list;
            });
        }
        /// <summary>把自己的一件装备挂上拍卖行。返回挂单的编号。合不合规、是不是身上穿着的那一件由接口那一层查（GearApi.cs）。</summary>
        public long SellGear(string player, string item, long price) { return SellPiece(player, PieceGear, item, price); }
        /// <summary>撤单：那一件还给卖家。返回还回来的那一件。</summary>
        public string CancelGear(string player, long order) { return CancelPiece(player, PieceGear, order).Payload; }
        /// <summary>买下一件。返回买下的那一笔（价钱、是哪一件）。</summary>
        public GearOrder BuyGear(string player, long order) { var o = BuyPiece(player, PieceGear, order); return new GearOrder { Id = o.Id, Seller = o.Seller, Price = o.Price, Item = o.Payload, HoursLeft = o.HoursLeft }; }
    }
}
