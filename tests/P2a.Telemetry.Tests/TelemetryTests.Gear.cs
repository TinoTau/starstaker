// TelemetryTests 的装备库部分（V0.27.6 第一百七十节；TPL-R148、R150）：每个人有哪些装备一件一行地存着；对局里扔了、捡了当场改；
// 第一次来的那把剑记进库里；守方胜时地上没捡的进地主的装备库；人在房间里时发给他的装备当场进他的仓库。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        const string GearA = "helmet:B:regen1+flight3:-", GearB = "weapon:laser:0-2-0";

        [Fact]
        public void TheGearStorageKeepsEachPlayersItemsAndTheLandlordReceivesWhatWasLeftOnTheGround()
        {
            string path = TempFile("gear.db");
            using (var zones = new EstateStore(path, new[] { "m0" }))
            {
                Assert.Empty(zones.GearOf("guest:aaaaaaaa"));
                zones.AddGear("guest:aaaaaaaa", GearA); zones.AddGear("guest:aaaaaaaa", GearB); zones.AddGear("guest:aaaaaaaa", GearA); zones.AddGear("guest:bbbbbbbb", GearB);
                Assert.Equal(new[] { GearA, GearB, GearA }, zones.GearOf("guest:aaaaaaaa").ToArray());   // 同样的两件是两行
                Assert.True(zones.RemoveGear("guest:aaaaaaaa", GearA));
                Assert.Equal(new[] { GearB, GearA }, zones.GearOf("guest:aaaaaaaa").ToArray());          // 只拿掉一件
                Assert.False(zones.RemoveGear("guest:aaaaaaaa", "weapon:sword:1-0-0")); Assert.False(zones.RemoveGear("guest:cccccccc", GearA));
                Assert.Equal(new[] { GearB }, zones.GearOf("guest:bbbbbbbb").ToArray());                 // 各是各的
                Assert.Throws<ArgumentException>(() => zones.AddGear("guest:aaaaaaaa", ""));
                Assert.Throws<ArgumentException>(() => zones.AddGear("guest:aaaaaaaa", new string('x', EstateStore.GearTextMax + 1)));
                // 测试入口发的那一小份（TPL-R153）：没有的各补一件，有了的不再给——点几次都只有一份
                string[] kit = EquipRules.TestKit();
                Assert.Equal(11, kit.Length);
                zones.AddGear("guest:dddddddd", kit[0]);
                Assert.Equal(10, zones.AddMissingGear("guest:dddddddd", kit).Count);
                Assert.Empty(zones.AddMissingGear("guest:dddddddd", kit)); Assert.Equal(11, zones.GearOf("guest:dddddddd").Count);
                // 守方胜时地上没捡的装备：进地主的装备库（EQP-65）；产区没有主人就谁也不给
                var settled = new PveSettlement { Landlord = new int[1], BuildingHealth = new float[0], LandlordGear = new[] { GearA, GearA } };
                zones.Settle("guest:bbbbbbbb", null, settled);
                Assert.Equal(new[] { GearB, GearA, GearA }, zones.GearOf("guest:bbbbbbbb").ToArray());
                zones.Settle(null, null, settled);
                Assert.Equal(2, zones.GearOf("guest:aaaaaaaa").Count); Assert.Equal(3, zones.GearOf("guest:bbbbbbbb").Count);
            }
            using (var zones = new EstateStore(path, new[] { "m0" }))
                Assert.Equal(new[] { GearB, GearA }, zones.GearOf("guest:aaaaaaaa").ToArray());          // 存下来了
        }

        // 机器人、装备的挂单原来一类一张表（robot_orders、gear_orders），现在并成一张（PieceMarket.cs，审查 2026-12-20 B8）：老表里挂着的单搬过来，老表删掉
        [Fact]
        public void OrdersInTheOldPerKindTablesMoveIntoTheOneTable()
        {
            const string a = "guest:aaaaaaaa", b = "guest:bbbbbbbb";
            string path = TempFile("gear-old-orders.db"); long robot;
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = 20;
                zones.AddMaterials(a, stock); robot = zones.MakeRobot(a, "sword").Id;
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
            {
                raw.Open();
                using (var c = raw.CreateCommand())
                {
                    c.CommandText = "CREATE TABLE gear_orders (id INTEGER PRIMARY KEY AUTOINCREMENT, seller TEXT NOT NULL, item TEXT NOT NULL, price INTEGER NOT NULL, listed TEXT NOT NULL);"
                        + "CREATE TABLE robot_orders (id INTEGER PRIMARY KEY AUTOINCREMENT, seller TEXT NOT NULL, robot INTEGER NOT NULL UNIQUE, price INTEGER NOT NULL, listed TEXT NOT NULL);"
                        + "INSERT INTO gear_orders (seller, item, price, listed) VALUES ('" + a + "', '" + GearB + "', 70, '" + DateTime.UtcNow.ToString("o") + "');"
                        + "INSERT INTO robot_orders (seller, robot, price, listed) VALUES ('" + a + "', " + robot + ", 90, '" + DateTime.UtcNow.ToString("o") + "');"
                        + "UPDATE robots SET owner = '" + EstateStore.RobotEscrow + "' WHERE id = " + robot;
                    c.ExecuteNonQuery();
                }
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            using (var zones = new EstateStore(path, MatchRuleSet.Create("pve-zone").Materials))
            {
                var gear = zones.GearBook(); var robots = zones.RobotBook();
                Assert.Single(gear); Assert.Equal(GearB, gear[0].Item); Assert.Equal(70, gear[0].Price); Assert.Equal(a, gear[0].Seller); Assert.Equal(Market.ListingHours, gear[0].HoursLeft);
                Assert.Single(robots); Assert.Equal(robot, robots[0].Robot.Id); Assert.Equal(90, robots[0].Price);
                zones.AddCoins(b, 200);
                Assert.Equal(90, zones.BuyRobot(b, robots[0].Id)); Assert.Single(zones.RobotsOf(b));
                Assert.Equal(GearB, zones.CancelGear(a, gear[0].Id)); Assert.Equal(new[] { GearB }, zones.GearOf(a).ToArray());
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
            {
                raw.Open();
                using (var c = raw.CreateCommand()) { c.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('gear_orders', 'robot_orders')"; Assert.Equal(0L, (long)c.ExecuteScalar()); }
            }
        }

        // 装备库到了上限（EquipRules.OwnedMax，审查 2026-12-20 X3）：造不了、买不了；撤单拿回自己的那一件不受限
        [Fact]
        public void AFullGearStorageTakesNoMoreForgedOrBoughtGear()
        {
            const string full = "guest:ffffffff", a = "guest:aaaaaaaa";
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            using (var zones = new EstateStore(TempFile("gear-full.db"), names))
            {
                for (int k = 0; k < EquipRules.OwnedMax; k++) zones.AddGear(full, GearA);
                var give = new int[names.Length]; for (int m = 0; m < give.Length; m++) give[m] = 5;
                zones.AddMaterials(full, give); zones.AddCoins(full, 1000); zones.AddGear(a, GearB);
                var no = Assert.Throws<InvalidOperationException>(() => zones.MakeGear(full, "helmet:-", 1)); Assert.Contains("full", no.Message);
                Assert.Equal(5, zones.Get(full).Materials[MatchRuleSet.MatCrest]);          // 素材没扣
                long up = zones.SellGear(a, GearB, 10);
                no = Assert.Throws<InvalidOperationException>(() => zones.BuyGear(full, up)); Assert.Contains("full", no.Message);
                Assert.Equal(1000, zones.Coins(full)); Assert.Equal(EquipRules.OwnedMax, zones.GearOf(full).Count); Assert.Single(zones.GearBook());
                long mine = zones.SellGear(full, GearA, 10);
                zones.MakeGear(full, "helmet:-", 1);                       // 挂出去一件，空出一个位置：造得了
                Assert.Equal(GearA, zones.CancelGear(full, mine));        // 撤单：拿回来，比上限多一件也收
                Assert.Equal(EquipRules.OwnedMax + 1, zones.GearOf(full).Count);
            }
        }

        [Fact]
        public void GearIsForgedOutOfTheWarehouseAndDismantledBackIntoItsBossPart()
        {
            const string who = "guest:aaaaaaaa";
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            using (var zones = new EstateStore(TempFile("gear-forge.db"), names))
            {
                Func<int, int> stock = m => zones.Get(who).Materials[m];
                // 素材不够：造不了，什么都不变
                var no = Assert.Throws<InvalidOperationException>(() => zones.MakeGear(who, "helmet:-", 1));
                Assert.Contains(names[MatchRuleSet.MatCrest], no.Message); Assert.Empty(zones.GearOf(who));
                var give = new int[names.Length]; give[MatchRuleSet.MatCrest] = 3; give[MatchRuleSet.MatTail] = 1; give[MatchRuleSet.MatHeart] = 2;
                zones.AddMaterials(who, give);
                // 散件头盔：一份冠
                string helmet = zones.MakeGear(who, "helmet:-", 7);
                Assert.StartsWith("helmet:", helmet); Assert.EndsWith(":-", helmet);
                Assert.Equal(new[] { helmet }, zones.GearOf(who).ToArray()); Assert.Equal(2, stock(MatchRuleSet.MatCrest));
                Assert.Equal(helmet, GearForge.Roll("helmet:-", new EquipRules(), new GrowthRules(), new Rng(7)));   // 同一个种子同一件：随机在 GearForge 里
                // 套装的头盔：还要一份远征材料；没有就造不了，冠也不扣
                no = Assert.Throws<InvalidOperationException>(() => zones.MakeGear(who, "helmet:mine-A", 8));
                Assert.Contains(GearForge.ExpeditionItem, no.Message); Assert.Equal(2, stock(MatchRuleSet.MatCrest)); Assert.Single(zones.GearOf(who));
                zones.TopUpGearItem(who, GearForge.ExpeditionItem, 2); zones.TopUpGearItem(who, GearForge.ExpeditionItem, 1);   // 够了的不动
                Assert.Equal(2, zones.GearItemStock(who, GearForge.ExpeditionItem));
                string setHelmet = zones.MakeGear(who, "helmet:mine-A", 8);
                Assert.EndsWith(":mine-A", setHelmet); Assert.Equal(1, stock(MatchRuleSet.MatCrest)); Assert.Equal(1, zones.GearItemStock(who, GearForge.ExpeditionItem));
                // 套装项链：稀有素材加团本材料；主武器：一份尾
                Assert.Throws<InvalidOperationException>(() => zones.MakeGear(who, "necklace:set:mine-A", 9));
                zones.TopUpGearItem(who, GearForge.RaidItem, 1);
                Assert.Equal("necklace:set:mine-A", zones.MakeGear(who, "necklace:set:mine-A", 9));
                Assert.Equal(1, stock(MatchRuleSet.MatHeart)); Assert.Equal(0, zones.GearItemStock(who, GearForge.RaidItem));
                string sword = zones.MakeGear(who, "weapon:sword", 10);
                Assert.StartsWith("weapon:sword:", sword); Assert.Equal(0, stock(MatchRuleSet.MatTail));
                Assert.Equal(4, zones.GearOf(who).Count);
                Assert.Throws<ArgumentException>(() => zones.MakeGear(who, "weapon:bow", 1));
                // 拆：退那一份部位材料；远征材料、项链的稀有素材不退；没有的拆不了
                int[] back = zones.DismantleGear(who, setHelmet);
                Assert.Equal(1, back[MatchRuleSet.MatCrest]); Assert.Equal(2, stock(MatchRuleSet.MatCrest)); Assert.Equal(1, zones.GearItemStock(who, GearForge.ExpeditionItem));
                zones.DismantleGear(who, "necklace:set:mine-A"); Assert.Equal(1, stock(MatchRuleSet.MatHeart));
                Assert.Equal(new[] { helmet, sword }, zones.GearOf(who).ToArray());
                Assert.Throws<InvalidOperationException>(() => zones.DismantleGear(who, setHelmet));
                Assert.Equal(2, stock(MatchRuleSet.MatCrest));
                // 修理包还是修理包（和远征材料用的是同一处存取）
                Assert.Equal(0, zones.RepairKits(who));
            }
        }

        sealed class GearClient : IOutbox { public ClientCore Core = new ClientCore(); public void Send(byte[] data, int len) { Core.OnMessage(data, len, 0); } }

        [Fact]
        public void APlayerEntersWithTheirStoredGearAndWhatTheyGainOrDropIsWrittenThroughAtOnce()
        {
            const string who = "guest:aaaaaaaa", sword = "weapon:sword:1-0-0";
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            using (var zones = new EstateStore(TempFile("gear-live.db"), new[] { "m0" }))
            {
                // 服务器接的那两头（Rooms.cs、Serving.cs 里就是这两句）
                Func<GearClient, ArenaHost, int> enter = (client, host) =>
                {
                    int id = host.Connect(client);
                    host.GearChanged = (session, text, delta) => { if (delta > 0) zones.AddGear(who, text); else Assert.True(zones.RemoveGear(who, text)); };
                    host.SetOwnedGear(id, zones.GearOf(who));
                    var buf = new byte[64];
                    host.Receive(id, buf, client.Core.WriteHello(buf, host.Rules.Pve.Defenders, Proto.TierNone, "p"), 0);
                    return id;
                };
                // 第一次来：装备库是空的，身上那把单手剑记进库里；仓库里只有它（不再是整张测试清单）
                var first = new GearClient(); var host1 = new ArenaHost(MatchRuleSet.Create("pve-zone", p), 0);
                int id1 = enter(first, host1);
                Assert.Equal(new[] { sword }, zones.GearOf(who).ToArray()); Assert.Equal(new[] { sword }, first.Core.Inventory);
                // 人在房间里时发给他一件（造出来的、测试入口发的）：当场进他的仓库
                zones.AddGear(who, GearA); host1.GiveGear(id1, GearA);
                host1.Tick(1000.0 / host1.Rules.TickHz);
                Assert.Equal(new[] { sword, GearA }, first.Core.Inventory);
                Assert.Throws<ArgumentException>(() => host1.GiveGear(id1, "helmet:A:speed4+shield4:-"));   // 不合规的发不了
                host1.GiveGear(12345, GearA);                                                                 // 连接已经不在了：不理
                // 人在房间里时拆一件：仓库里有多余的才拿得掉（穿着的那把剑拿不掉）；拿掉以后他的清单里当场没有
                Assert.False(host1.TakeGear(id1, sword)); Assert.True(host1.TakeGear(12345, sword));
                zones.AddGear(who, GearB); host1.GiveGear(id1, GearB);
                Assert.True(host1.TakeGear(id1, GearB)); Assert.True(zones.RemoveGear(who, GearB));
                host1.Tick(1500.0 / host1.Rules.TickHz);
                Assert.Equal(new[] { sword, GearA }, first.Core.Inventory); Assert.DoesNotContain(GearB, host1.GetSession(id1).Owned);
                // 在储物箱跟前拿进背包、扔下：库里当场少一件
                int me = host1.GetSession(id1).Entity; var buf2 = new byte[64];
                host1.Sim.E[me].M.Pos = host1.Sim.Terrain.CommandBox(0);
                host1.Receive(id1, buf2, first.Core.WriteMoveGear(buf2, GearA, true), 0);
                host1.Receive(id1, buf2, first.Core.WriteDropGear(buf2, GearA), 0);
                for (int k = 2; k <= 6; k++) host1.Tick(k * 1000.0 / host1.Rules.TickHz);
                Assert.Equal(new[] { sword }, zones.GearOf(who).ToArray()); Assert.Equal(new[] { sword }, first.Core.Inventory);
                // 下一局再来：带着的还是库里的那些，剑不会再记一遍
                zones.AddGear(who, GearB);
                var again = new GearClient(); var host2 = new ArenaHost(MatchRuleSet.Create("pve-zone", p), 0);
                enter(again, host2);
                Assert.Equal(new[] { sword, GearB }, again.Core.Inventory); Assert.Equal(new[] { sword, GearB }, zones.GearOf(who).ToArray());
            }
        }
        // TPL-R149“武器项链装备都可以交易”：装备进拍卖行——一件一笔、一口价（照机器人）。挂上去以后不在卖家的装备库里，撤单还回来；
        // 别人买下：买家付挂单价、卖家到手扣 15%、装备进买家的装备库；自己的买不了、钱不够买不了、没有的挂不了、价钱出界不收；同样的两件各挂各的
        [Fact]
        public void GearIsSoldOnTheAuctionHouseOnePieceAtATimeAtAFixedPrice()
        {
            string path = TempFile("gear-market.db");
            using (var zones = new EstateStore(path, new[] { "m0" }))
            {
                const string a = "guest:aaaaaaaa", b = "guest:bbbbbbbb";
                zones.AddGear(a, GearA); zones.AddGear(a, GearB); zones.AddGear(a, GearA);
                Assert.Empty(zones.GearBook());
                // 不收的：没有的、价钱出界
                Assert.Throws<InvalidOperationException>(() => zones.SellGear(a, "weapon:sword:1-0-0", 100));
                Assert.Throws<InvalidOperationException>(() => zones.SellGear(b, GearA, 100));
                Assert.Throws<ArgumentException>(() => zones.SellGear(a, GearA, 0));
                Assert.Throws<ArgumentException>(() => zones.SellGear(a, GearA, Market.MaxPrice + 1));
                Assert.Empty(zones.GearBook()); Assert.Equal(3, zones.GearOf(a).Count);
                // 挂两件：不在卖家的装备库里了；清单从便宜的排起；同样的头盔还剩一件
                long dear = zones.SellGear(a, GearA, 300), cheap = zones.SellGear(a, GearB, 100);
                Assert.Equal(new[] { GearA }, zones.GearOf(a).ToArray());
                var book = zones.GearBook();
                Assert.Equal(2, book.Count); Assert.Equal(cheap, book[0].Id); Assert.Equal(GearB, book[0].Item); Assert.Equal(a, book[0].Seller); Assert.Equal(100, book[0].Price); Assert.Equal(Market.ListingHours, book[0].HoursLeft);
                Assert.Throws<InvalidOperationException>(() => zones.SellGear(a, GearB, 100));   // 已经挂着的那一把不在他库里了
                // 买：自己的不能买；钱不够不能买，什么都不变
                Assert.Throws<InvalidOperationException>(() => zones.BuyGear(a, cheap));
                Assert.Throws<InvalidOperationException>(() => zones.BuyGear(b, cheap));
                Assert.Equal(2, zones.GearBook().Count); Assert.Equal(0, zones.Coins(b)); Assert.Empty(zones.GearOf(b));
                zones.AddCoins(b, 150);
                var bought = zones.BuyGear(b, cheap);
                Assert.Equal(100, bought.Price); Assert.Equal(GearB, bought.Item);
                Assert.Equal(50, zones.Coins(b)); Assert.Equal(Market.Proceeds(100), zones.Coins(a)); Assert.Equal(85, zones.Coins(a));
                Assert.Equal(new[] { GearB }, zones.GearOf(b).ToArray()); Assert.Single(zones.GearBook());
                Assert.Throws<InvalidOperationException>(() => zones.BuyGear(b, cheap));   // 卖掉了
                // 撤单：别人的撤不了；自己的撤了，那一件回到装备库
                Assert.Throws<InvalidOperationException>(() => zones.CancelGear(b, dear));
                Assert.Equal(GearA, zones.CancelGear(a, dear));
                Assert.Empty(zones.GearBook()); Assert.Equal(new[] { GearA, GearA }, zones.GearOf(a).ToArray());
            }
        }

        // TPL-R145：装备的挂单也挂 48 小时，到期没卖掉的回到卖家的装备库，清单里没有了、也买不到
        [Fact]
        public void GearListingsExpireAfterFortyEightHoursAndGoBackToTheSeller()
        {
            string path = TempFile("gear-market-expiry.db");
            using (var zones = new EstateStore(path, new[] { "m0" }))
            {
                const string a = "guest:aaaaaaaa", b = "guest:bbbbbbbb";
                var now = new DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc); zones.Clock = () => now;
                zones.AddGear(a, GearA); zones.AddGear(a, GearB); zones.AddCoins(b, 1000);
                long first = zones.SellGear(a, GearA, 100);
                Assert.Equal(48, zones.GearBook()[0].HoursLeft);
                now = now.AddHours(47.5);
                Assert.Equal(1, zones.GearBook()[0].HoursLeft);
                long second = zones.SellGear(a, GearB, 200);   // 晚挂 47.5 小时：第一笔到期时它还在
                now = now.AddHours(1);
                var book = zones.GearBook();
                Assert.Single(book); Assert.Equal(second, book[0].Id);
                Assert.Equal(new[] { GearA }, zones.GearOf(a).ToArray());   // 到期的那一件回来了
                Assert.Throws<InvalidOperationException>(() => zones.BuyGear(b, first));
                Assert.Equal(1000, zones.Coins(b)); Assert.Equal(0, zones.Coins(a));
            }
        }
        // TPL-R156、R166：试验箱的收藏——每个玩家 20 个编号，一个编号下挂一身装备的文本；再挂一身就换掉；各是各的；编号出界、文本空或太长不收
        [Fact]
        public void TrialBoxFavouritesAreTwentyNumberedSlotsPerPlayer()
        {
            string path = TempFile("gear-favorites.db");
            const string a = "guest:aaaaaaaa", b = "guest:bbbbbbbb", one = "weapon:rifle:1-0-0;sec:mine", two = "weapon:sword:1-0-0;helmet:A:shield4+speed1:-;sec:smoke";
            using (var zones = new EstateStore(path, new[] { "m0" }))
            {
                Assert.Equal(20, EstateStore.FavoriteSlots);
                var none = zones.FavoritesOf(a);
                Assert.Equal(20, none.Length); foreach (string f in none) Assert.Null(f);
                zones.SetFavorite(a, 1, one); zones.SetFavorite(a, 20, two); zones.SetFavorite(b, 1, two);
                var mine = zones.FavoritesOf(a);
                Assert.Equal(one, mine[0]); Assert.Equal(two, mine[19]); Assert.Null(mine[1]);
                Assert.Equal(two, zones.FavoritesOf(b)[0]);        // 各是各的
                zones.SetFavorite(a, 1, two);                       // 同一个编号再挂一身：换掉
                Assert.Equal(two, zones.FavoritesOf(a)[0]); Assert.Equal(two, zones.FavoritesOf(b)[0]);
                foreach (int bad in new[] { 0, 21, -1 })
                {
                    Assert.Throws<ArgumentException>(() => zones.SetFavorite(a, bad, one));
                    Assert.Throws<ArgumentException>(() => zones.ClearFavorite(a, bad));
                }
                Assert.Throws<ArgumentException>(() => zones.SetFavorite(a, 2, ""));
                Assert.Throws<ArgumentException>(() => zones.SetFavorite(a, 2, new string('x', EstateStore.FavoriteTextMax + 1)));
                Assert.True(zones.ClearFavorite(a, 20)); Assert.False(zones.ClearFavorite(a, 20)); Assert.Null(zones.FavoritesOf(a)[19]);
                Assert.Equal(two, zones.FavoritesOf(b)[0]);        // 清自己的不动别人的
            }
            using (var zones = new EstateStore(path, new[] { "m0" })) Assert.Equal(two, zones.FavoritesOf(a)[0]);   // 重开还在
        }
    }
}
