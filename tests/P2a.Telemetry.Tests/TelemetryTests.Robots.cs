// TelemetryTests 的 PvP 机器人部分（V0.27.6 第一百一十四、一百一十七节）：每个人名下的机器人——造、强化、局外维修、拆解，都从他的仓库收或者退素材；修理包买了放在仓库里。
using System;
using StarStaker.Sim;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        [Fact]
        public void RobotsAreMadeEnhancedRepairedAndDismantledOutOfTheOwnersWarehouse()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            int core = MatchRuleSet.MatCore, hide = MatchRuleSet.MatHide, tail = MatchRuleSet.MatTail, crest = MatchRuleSet.MatCrest;
            string path = TempFile("zones-robots.db");
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[core] = 20; stock[hide] = 5; stock[tail] = 2;
                zones.AddMaterials("guest:a", stock);
                Assert.Empty(zones.RobotsOf("guest:a"));
                // 造两台：各收 3 份高级素材
                var r1 = zones.MakeRobot("guest:a", "sword"); var r2 = zones.MakeRobot("guest:a", "rifle");
                Assert.NotEqual(r1.Id, r2.Id); Assert.Equal("sword", r1.Weapon); Assert.Equal("robot-melee", r1.Kind); Assert.Equal("robot-ranged", r2.Kind); Assert.False(r1.Enhanced); Assert.True(r1.Usable); Assert.Equal(-1, r1.Rog); Assert.Equal(-1, r1.Part);
                Assert.Equal(20 - 2 * RobotForge.MakeCore, zones.Get("guest:a").Materials[core]);
                Assert.Throws<ArgumentException>(() => zones.MakeRobot("guest:a", "bow"));
                // 没素材的人造不了，什么都不扣、不多出一台
                Assert.Throws<InvalidOperationException>(() => zones.MakeRobot("guest:b", "sword"));
                Assert.Empty(zones.RobotsOf("guest:b"));
                // 强化：收一份部位材料，随机出词条、肉鸽维度、主武器，记下用的是哪种；只能强化一次；别人的机器人动不了
                var e = zones.EnhanceRobot("guest:a", r1.Id, tail, 7);
                Assert.True(e.Enhanced); Assert.InRange(e.Rog, 0, Rog.Dims - 1); Assert.Equal("sword", e.Weapon); Assert.Equal(tail, e.Part);   // 强化不换主武器（TPL-R105）
                Assert.Equal(1, zones.Get("guest:a").Materials[tail]);
                Assert.Throws<InvalidOperationException>(() => zones.EnhanceRobot("guest:a", r1.Id, tail, 8));   // 手里还有一份部位材料，也不能再强化一次
                Assert.Equal(1, zones.Get("guest:a").Materials[tail]);
                Assert.Equal(e.Enhance, zones.RobotsOf("guest:a")[0].Enhance);
                Assert.Throws<InvalidOperationException>(() => zones.EnhanceRobot("guest:a", r2.Id, crest, 8));   // 这种部位材料一份都没有：不强化
                Assert.False(zones.RobotsOf("guest:a")[1].Enhanced);
                Assert.Throws<ArgumentException>(() => zones.EnhanceRobot("guest:b", r2.Id, tail, 8));
                Assert.Throws<ArgumentException>(() => zones.EnhanceRobot("guest:a", r2.Id, hide, 8));
                // 局外维修：有使用资格的不用修
                Assert.Throws<InvalidOperationException>(() => zones.RepairRobot("guest:a", r1.Id));
                // 拆解（TPL-R102“拆解是只退boss部位材料”）：强化过的退那一份部位材料，高级素材不退；没强化的什么都不退
                int coreLeft = zones.Get("guest:a").Materials[core];
                int[] back = zones.DismantleRobot("guest:a", r1.Id);
                Assert.Equal(1, back[tail]); Assert.Equal(0, back[core]);
                Assert.Equal(2, zones.Get("guest:a").Materials[tail]); Assert.Equal(coreLeft, zones.Get("guest:a").Materials[core]);
                var left = zones.RobotsOf("guest:a");
                Assert.Single(left); Assert.Equal(r2.Id, left[0].Id);
                Assert.Throws<ArgumentException>(() => zones.DismantleRobot("guest:a", r1.Id));
                var r3 = zones.MakeRobot("guest:a", "sword");
                var before = (int[])zones.Get("guest:a").Materials.Clone();
                Assert.All(zones.DismantleRobot("guest:a", r3.Id), v => Assert.Equal(0, v));
                Assert.Equal(before, zones.Get("guest:a").Materials);
            }
            using (var zones = new EstateStore(path, names))   // 再打开一次：机器人还在，强化用的哪种材料也还记着
            {
                var left = zones.RobotsOf("guest:a");
                Assert.Single(left); Assert.Equal("robot-ranged", left[0].Kind);
            }
        }

        // 修理包（TPL-R102）：买了放在仓库里（2 份高级素材一个），不是对局里的素材；打完一局用掉几个扣几个，没用上的还在；
        // 退出本局的机器人失去使用资格，修了才能再用；别人的、已经拆掉的跳过
        [Fact]
        public void RepairKitsAreBoughtIntoTheWarehouseAndAMatchTakesTheOnesItUsed()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            int core = MatchRuleSet.MatCore, hide = MatchRuleSet.MatHide;
            string path = TempFile("zones-robots-settle.db");
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[core] = 30; stock[hide] = 5;
                zones.AddMaterials("guest:a", stock); zones.AddMaterials("guest:b", stock);
                Assert.Equal(0, zones.RepairKits("guest:a"));
                for (int k = 1; k <= 4; k++) Assert.Equal(k, zones.BuyRepairKit("guest:a"));
                Assert.Equal(30 - 4 * RobotForge.KitCore, zones.Get("guest:a").Materials[core]);
                Assert.Equal(names.Length, zones.Get("guest:a").Materials.Length);   // 修理包不是素材：仓库的素材表没有多出一栏
                Assert.Equal(1, zones.BuyRepairKit("guest:b"));
                var poor = new int[names.Length]; zones.AddMaterials("guest:c", poor);
                Assert.Throws<InvalidOperationException>(() => zones.BuyRepairKit("guest:c")); Assert.Equal(0, zones.RepairKits("guest:c"));
                var r1 = zones.MakeRobot("guest:a", "sword"); var r2 = zones.MakeRobot("guest:a", "rifle"); var r3 = zones.MakeRobot("guest:a", "sword");
                var other = zones.MakeRobot("guest:b", "sword");
                var gone = zones.MakeRobot("guest:a", "sword"); zones.DismantleRobot("guest:a", gone.Id);
                // r1 用了 1 个还在；r2 用了 1 个又被打掉；r3 没出事；别人的那台、拆掉的那台写在名单里：使用资格不动
                zones.SettleRobots("guest:a", new[] { r1.Id, r2.Id, r3.Id, other.Id, gone.Id }, new[] { 1, 1, 0, 0, 0 }, new[] { false, true, false, true, true });
                Assert.Equal(2, zones.RepairKits("guest:a")); Assert.Equal(1, zones.RepairKits("guest:b"));
                var mine = zones.RobotsOf("guest:a");
                Assert.Equal(3, mine.Count);
                Assert.True(mine[0].Usable); Assert.False(mine[1].Usable); Assert.True(mine[2].Usable);
                Assert.True(zones.RobotsOf("guest:b")[0].Usable);
                // 局外维修：2 份普通素材，修了又能用
                int before = zones.Get("guest:a").Materials[hide];
                Assert.True(zones.RepairRobot("guest:a", r2.Id).Usable);
                Assert.Equal(before - RobotForge.RepairCommon, zones.Get("guest:a").Materials[hide]);
                // 造一台不让挑（TPL-R104、R105）：随机一种主武器，身板跟着武器，同一个种子同一个结果，收的还是 3 份高级素材
                int coreBefore = zones.Get("guest:a").Materials[core];
                var any = zones.MakeRobot("guest:a", 5);
                Assert.Equal(RobotForge.RollWeapon(new Rng(5)), any.Weapon); Assert.Equal(RobotForge.KindFor(any.Weapon), any.Kind);
                Assert.Equal(coreBefore - RobotForge.MakeCore, zones.Get("guest:a").Materials[core]);
            }
            using (var zones = new EstateStore(path, names)) Assert.Equal(2, zones.RepairKits("guest:a"));   // 重开还在
        }

        // TPL-R138、R139：编队记在服务器——一个人 10 套、现在用第几套也记在服务器，各有名字、名单（空位留着）、装修理包的那几台；能只改名字；别人的机器人、重复的、不在名单里的修理包、太长的名字都不收；
        // 名单里的机器人拆掉以后那个位置读成空位；各人的编队互不相干；重开还在
        [Fact]
        public void TenNamedPodFormationsAreKeptOnTheServerForEachPlayer()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            string path = TempFile("zones-formations.db");
            long a1, a2, a3, b1;
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[MatchRuleSet.MatCore] = 40;
                zones.AddMaterials("guest:a", stock); zones.AddMaterials("guest:b", stock);
                a1 = zones.MakeRobot("guest:a", "sword").Id; a2 = zones.MakeRobot("guest:a", "rifle").Id; a3 = zones.MakeRobot("guest:a", "laser").Id; b1 = zones.MakeRobot("guest:b", "hammer").Id;
                var none = zones.FormationsOf("guest:a");
                Assert.Equal(10, RobotForge.FormationCount); Assert.Equal(RobotForge.FormationCount, none.Length);
                foreach (var f in none) { Assert.Equal("", f.Name); Assert.Empty(f.Robots); Assert.Empty(f.Kits); }
                // 存第 4 套：第 1 个位置 a1、第 2 个空着、第 11 个位置（第 2 舱的头一个）a2；a2 装修理包
                var list = new long[11]; list[0] = a1; list[10] = a2;
                zones.SaveFormation("guest:a", 3, "快攻 一队", list, new[] { a2 });
                var got = zones.FormationsOf("guest:a");
                Assert.Equal("快攻 一队", got[3].Name); Assert.Equal(list, got[3].Robots); Assert.Equal(new[] { a2 }, got[3].Kits);
                for (int k = 0; k < got.Length; k++) if (k != 3) Assert.Empty(got[k].Robots);
                Assert.Empty(zones.FormationsOf("guest:b")[3].Robots);   // 各人各的
                // 现在用第几套记在服务器（TPL-R139）：没选过是第 0 套；各人各的；出界的不收
                Assert.Equal(0, zones.FormationPick("guest:a"));
                zones.PickFormation("guest:a", 3);
                Assert.Equal(3, zones.FormationPick("guest:a")); Assert.Equal(0, zones.FormationPick("guest:b"));
                Assert.Throws<ArgumentException>(() => zones.PickFormation("guest:a", 10));
                Assert.Equal(3, zones.FormationPick("guest:a"));
                // 只改名字：名单不动；没存过的那一套也能先起名
                zones.RenameFormation("guest:a", 3, "守家"); zones.RenameFormation("guest:a", 9, "备用");
                got = zones.FormationsOf("guest:a");
                Assert.Equal("守家", got[3].Name); Assert.Equal(list, got[3].Robots); Assert.Equal("备用", got[9].Name); Assert.Empty(got[9].Robots);
                // 不收的
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 10, "x", list, new long[0]));
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", -1, "x", list, new long[0]));
                Assert.Throws<ArgumentException>(() => zones.RenameFormation("guest:a", 0, new string('a', RobotForge.FormationNameMax + 1)));
                Assert.Throws<ArgumentException>(() => zones.RenameFormation("guest:a", 0, "a\nb"));
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "x", new[] { a1, b1 }, new long[0]));      // 别人的
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "x", new[] { a1, a1 }, new long[0]));      // 重复
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "x", new[] { a1 }, new[] { a3 }));         // 修理包给了不在名单里的
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "x", new[] { a1 }, new[] { a1, a1 }));     // 一台两个修理包
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "x", new long[RobotForge.FormationRobots + 1], new long[0]));
                Assert.Empty(zones.FormationsOf("guest:a")[0].Robots);   // 被拒绝的什么都没存
                zones.SaveFormation("guest:a", 0, new string('字', RobotForge.FormationNameMax), new long[RobotForge.FormationRobots], new long[0]);   // 正好到上限的收；全是空位的名单存成空的
                Assert.Empty(zones.FormationsOf("guest:a")[0].Robots);
                // 整套换掉
                zones.SaveFormation("guest:a", 3, "守家", new[] { a3, a2 }, new[] { a3, a2 });
                Assert.Equal(new[] { a3, a2 }, zones.FormationsOf("guest:a")[3].Robots);
                // 拆掉 a2：那个位置读成空位（它在最后，名单变短），它的修理包也不算
                zones.DismantleRobot("guest:a", a2);
                got = zones.FormationsOf("guest:a");
                Assert.Equal(new[] { a3 }, got[3].Robots); Assert.Equal(new[] { a3 }, got[3].Kits);
            }
            using (var zones = new EstateStore(path, names))
            {
                var got = zones.FormationsOf("guest:a");
                Assert.Equal("守家", got[3].Name); Assert.Equal(new[] { a3 }, got[3].Robots); Assert.Equal("备用", got[9].Name);
                Assert.Equal(3, zones.FormationPick("guest:a"));
            }
        }

        // TPL-R98：机器人能进拍卖行——一台一笔、一口价。挂上去以后不在卖家名下（制造箱、编队里都没有它），撤单还回来；
        // 别人买下：买家付挂单价、卖家到手扣 15%、机器人归买家；自己的买不了、钱不够买不了、要修的挂不了、别人的挂不了、价钱出界不收
        [Fact]
        public void RobotsAreSoldOnTheAuctionHouseOneAtATimeAtAFixedPrice()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            string path = TempFile("zones-robot-market.db");
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[MatchRuleSet.MatCore] = 40;
                zones.AddMaterials("guest:a", stock); zones.AddMaterials("guest:b", stock);
                long r1 = zones.MakeRobot("guest:a", "sword").Id, r2 = zones.MakeRobot("guest:a", "rifle").Id, broken = zones.MakeRobot("guest:a", "laser").Id, theirs = zones.MakeRobot("guest:b", "hammer").Id;
                zones.SettleRobots("guest:a", new[] { broken }, new[] { 0 }, new[] { true });   // 这一台退出了一局：要修
                zones.SaveFormation("guest:a", 0, "x", new[] { r1, r2 }, new long[0]);
                Assert.Empty(zones.RobotBook());
                // 不收的
                Assert.Throws<ArgumentException>(() => zones.SellRobot("guest:a", theirs, 100));
                Assert.Throws<InvalidOperationException>(() => zones.SellRobot("guest:a", broken, 100));
                Assert.Throws<ArgumentException>(() => zones.SellRobot("guest:a", r1, 0));
                Assert.Throws<ArgumentException>(() => zones.SellRobot("guest:a", r1, Market.MaxPrice + 1));
                Assert.Empty(zones.RobotBook()); Assert.Equal(3, zones.RobotsOf("guest:a").Count);
                // 挂两台：不在卖家名下了，编队里那两个位置空了；清单从便宜的排起
                long dear = zones.SellRobot("guest:a", r1, 300), cheap = zones.SellRobot("guest:a", r2, 100);
                Assert.Single(zones.RobotsOf("guest:a")); Assert.Empty(zones.FormationsOf("guest:a")[0].Robots);
                var book = zones.RobotBook();
                Assert.Equal(2, book.Count); Assert.Equal(cheap, book[0].Id); Assert.Equal(r2, book[0].Robot.Id); Assert.Equal("rifle", book[0].Robot.Weapon); Assert.Equal("guest:a", book[0].Seller); Assert.Equal(100, book[0].Price);
                Assert.Throws<ArgumentException>(() => zones.SellRobot("guest:a", r2, 100));   // 已经挂着的不再是他名下的
                // 买：自己的不能买；钱不够不能买，什么都不变
                Assert.Throws<InvalidOperationException>(() => zones.BuyRobot("guest:a", cheap));
                Assert.Throws<InvalidOperationException>(() => zones.BuyRobot("guest:b", cheap));
                Assert.Equal(2, zones.RobotBook().Count); Assert.Equal(0, zones.Coins("guest:b"));
                zones.AddCoins("guest:b", 150);
                Assert.Equal(100, zones.BuyRobot("guest:b", cheap));
                Assert.Equal(50, zones.Coins("guest:b")); Assert.Equal(Market.Proceeds(100), zones.Coins("guest:a")); Assert.Equal(85, zones.Coins("guest:a"));
                Assert.Contains(zones.RobotsOf("guest:b"), r => r.Id == r2); Assert.Single(zones.RobotBook());
                Assert.Throws<InvalidOperationException>(() => zones.BuyRobot("guest:b", cheap));   // 卖掉了
                // 撤单：别人的撤不了；自己的撤了，那一台回到名下
                Assert.Throws<InvalidOperationException>(() => zones.CancelRobot("guest:b", dear));
                zones.CancelRobot("guest:a", dear);
                Assert.Empty(zones.RobotBook()); Assert.Contains(zones.RobotsOf("guest:a"), r => r.Id == r1);
                Assert.Equal(new[] { r1 }, zones.FormationsOf("guest:a")[0].Robots);   // 编队存着的名单没丢：r1 回来了又在第 1 个位置，r2 卖掉了读成空位
            }
        }

        // TPL-R145：挂单挂 48 小时。没到期的写着还剩几小时；到期没卖掉的退回卖家——素材回仓库、机器人回到名下，清单里没有了，也买不到
        [Fact]
        public void ListingsExpireAfterFortyEightHoursAndGoBackToTheSeller()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            string path = TempFile("zones-listing-expiry.db");
            using (var zones = new EstateStore(path, names))
            {
                var now = new DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc); zones.Clock = () => now;
                var stock = new int[names.Length]; stock[MatchRuleSet.MatCore] = 20; stock[0] = 10;
                zones.AddMaterials("guest:a", stock); zones.AddCoins("guest:b", 1000);
                long robot = zones.MakeRobot("guest:a", "sword").Id;
                Assert.Equal(48, Market.ListingHours);
                zones.Sell("guest:a", 0, 4, 5); zones.SellRobot("guest:a", robot, 100);
                Assert.Equal(6, zones.Get("guest:a").Materials[0]); Assert.Empty(zones.RobotsOf("guest:a"));
                Assert.Equal(48, zones.Book()[0].HoursLeft); Assert.Equal(48, zones.RobotBook()[0].HoursLeft);
                now = now.AddHours(47.5);
                Assert.Equal(1, zones.Book()[0].HoursLeft); Assert.Single(zones.RobotBook());
                // 第二笔晚挂 47.5 小时：第一笔到期时它还在
                zones.Sell("guest:a", 0, 2, 7);
                now = now.AddHours(1);
                var book = zones.Book();
                Assert.Single(book); Assert.Equal(2, book[0].Count); Assert.Empty(zones.RobotBook());
                Assert.Equal(8, zones.Get("guest:a").Materials[0]);            // 到期的 4 份回了仓库（10 - 4 - 2 + 4）
                Assert.Contains(zones.RobotsOf("guest:a"), r => r.Id == robot);   // 机器人回到名下
                Assert.Equal(0, zones.Coins("guest:a"));
                // 到期的买不到：只买得到还挂着的那 2 份
                long cost; Assert.Equal(2, zones.Buy("guest:b", 0, 5, out cost)); Assert.Equal(14, cost);
            }
        }

        // 开房间带进对局的名单和存编队查的是同一份（EstateStore.PickRobots，审查 2026-12-20）：是他的、不重复、装修理包的在名单里；带进对局再看修理包够不够
        [Fact]
        public void TheRosterForAMatchIsCheckedLikeAFormationAndNeedsTheKitsInTheWarehouse()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            using (var zones = new EstateStore(TempFile("zones-roster.db"), names))
            {
                var stock = new int[names.Length]; stock[MatchRuleSet.MatCore] = 40; zones.AddMaterials("guest:a", stock); zones.AddMaterials("guest:b", stock);
                long a1 = zones.MakeRobot("guest:a", "sword").Id, a2 = zones.MakeRobot("guest:a", "rifle").Id, b1 = zones.MakeRobot("guest:b", "laser").Id;
                Assert.Throws<ArgumentException>(() => zones.RosterFor("guest:a", new[] { a1, b1 }, new long[0]));        // 不是他的
                Assert.Throws<ArgumentException>(() => zones.RosterFor("guest:a", new[] { a1, a1 }, new long[0]));        // 重复
                Assert.Throws<ArgumentException>(() => zones.RosterFor("guest:a", new[] { a1 }, new[] { a2 }));           // 装修理包的不在名单里
                Assert.Throws<ArgumentException>(() => zones.SaveFormation("guest:a", 0, "", new[] { a1 }, new[] { a2 }));   // 存编队同一条
                Assert.Throws<ArgumentException>(() => zones.RosterFor("guest:a", new[] { a1, 0, a2 }, new[] { a1 }));    // 仓库里没有修理包
                zones.BuyRepairKit("guest:a");
                var picked = zones.RosterFor("guest:a", new[] { a1, 0, a2 }, new[] { a1 });
                Assert.Equal(3, picked.Length); Assert.Null(picked[1]);
                Assert.Equal(a1, picked[0].Id); Assert.Equal(1, picked[0].Kits); Assert.Equal(0, picked[2].Kits);
            }
        }
    }
}
