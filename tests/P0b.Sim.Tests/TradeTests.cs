// 面对面交易（STN-R72.4“面对面交易窗口，不抽税”；先定第 6、7 条）：5 米以内才能发起、对方同意才开窗口；两边各放素材、钱、背包里的装备；
// 谁改了内容双方的确认都取消；都确认才成交——装备在模拟里换手，素材和钱交给服务器一次办完，服务器说不行就什么都不变；走远了取消；被屏蔽的人发不了；对局里不能交易。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using Room = P0b.Sim.Tests.FortBuildNetTests.Room;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using Pipe = StarStaker.Sim.Tests.InnerTests.NetPipe;

namespace StarStaker.Sim.Tests
{
    public class TradeTests
    {
        static Room Open(string rules = "zone-visit")
        {
            var p = new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create(rules, p), 0) };
        }

        /// <summary>两个人进场，站到相隔 apart 米的地方。</summary>
        static void Two(Room room, float apart, out Pipe a, out int ida, out Pipe b, out int idb)
        {
            a = room.Connect(NetT.Me, out ida); b = room.Connect(NetT.Other, out idb); room.Run(0.3);
            Place(room, a, b, apart);
        }
        static void Place(Room room, Pipe a, Pipe b, float apart)
        {
            var sim = room.Host.Sim; var at = sim.E[a.Core.Entity].M.Pos;
            sim.E[b.Core.Entity].M.Pos = new Vec2(at.X + apart, at.Z); sim.E[b.Core.Entity].M.Vel = new Vec2(0f, 0f); sim.E[a.Core.Entity].M.Vel = new Vec2(0f, 0f);
        }
        static void Send(Room room, int id, int n) { room.Host.Receive(id, room.Buf, n, room.Now); room.Run(0.1); }

        static void OpenWindow(Room room, Pipe a, int ida, Pipe b, int idb)
        {
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Assert.Equal(Proto.TradeAsking, a.Core.TradeState); Assert.Equal(Proto.TradeAsked, b.Core.TradeState);
            Assert.Equal(a.Core.Entity, b.Core.TradePartner); Assert.Equal(b.Core.Entity, a.Core.TradePartner);
            Send(room, idb, b.Core.WriteTradeAnswer(room.Buf, true));
            Assert.Equal(Proto.TradeOpen, a.Core.TradeState); Assert.Equal(Proto.TradeOpen, b.Core.TradeState);
        }

        static TradeOffer Offer(MatchRuleSet rules, int hide = 0, long coins = 0, params int[] gear)
        {
            var o = new TradeOffer { Materials = new int[rules.Materials.Length], Coins = coins, Gear = gear };
            o.Materials[MatchRuleSet.MatHide] = hide;
            return o;
        }

        [Fact]
        public void TwoPlayersStandingTogetherTradeMaterialsCoinsAndPackGearOnceBothConfirm()
        {
            var room = Open(); Two(room, 12f, out var a, out int ida, out var b, out int idb);
            var sim = room.Host.Sim; var rules = sim.Rules; int qa = sim.SlotOf[a.Core.Entity], qb = sim.SlotOf[b.Core.Entity];
            Assert.True(rules.Trade);
            const int sword = 0;
            sim.Pack[qa][sword]++; sim.BagSerial[qa]++;
            string commit = null; int commits = 0;
            room.Host.TradeCommit = (ka, ga, kb, gb) => { commits++; commit = ka + " gives " + ga.Materials[MatchRuleSet.MatHide] + " hide " + ga.Coins + " coins; " + kb + " gives " + gb.Materials[MatchRuleSet.MatHide] + " hide " + gb.Coins + " coins"; return null; };
            // 隔着 12 米：发起不了
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Contains("too far apart", a.Core.TradeNote); Assert.Equal(Proto.TradeNone, b.Core.TradeState);
            Place(room, a, b, 3f);
            OpenWindow(room, a, ida, b, idb);
            // 甲放 3 份 hide、10 块钱、背包里的那件装备；乙放 5 块钱。两边看到的一样
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 3, 10, sword)));
            Send(room, idb, b.Core.WriteTradeOffer(room.Buf, Offer(rules, 0, 5)));
            Assert.Equal(3, b.Core.TradeTheirs.Materials[MatchRuleSet.MatHide]); Assert.Equal(10, b.Core.TradeTheirs.Coins); Assert.Equal(new[] { sword }, b.Core.TradeTheirs.Gear);
            Assert.Equal(5, a.Core.TradeTheirs.Coins); Assert.Equal(10, a.Core.TradeMine.Coins);
            // 钱没有上限（STN-R78）：比 32 位装得下的还多也照样传得过去
            Send(room, idb, b.Core.WriteTradeOffer(room.Buf, Offer(rules, 0, 9000000000L)));
            Assert.Equal(9000000000L, a.Core.TradeTheirs.Coins); Assert.Equal(9000000000L, b.Core.TradeMine.Coins);
            Send(room, idb, b.Core.WriteTradeOffer(room.Buf, Offer(rules, 0, 5)));
            // 一方只有 6 个格子（STN-R78）：一堆素材最多 100 个占一格、一件装备占一格。501 个 hide 是 6 堆，再加一件装备放不下——这一次不算，窗口里还是原来的
            Assert.Equal(6, rules.TradeSlots); Assert.Equal(100, rules.TradeStack);
            Assert.Equal(6, Offer(rules, 501).Slots(100)); Assert.Equal(1, Offer(rules, 100).Slots(100)); Assert.Equal(2, Offer(rules, 101).Slots(100)); Assert.Equal(3, Offer(rules, 150, 99999, sword).Slots(100));
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 501, 10, sword)));
            Assert.Contains("6 slots", a.Core.TradeNote); Assert.Equal(3, a.Core.TradeMine.Materials[MatchRuleSet.MatHide]); Assert.Equal(3, b.Core.TradeTheirs.Materials[MatchRuleSet.MatHide]);
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 500, 10, sword)));   // 5 堆加一件装备：正好 6 格
            Assert.Equal(500, b.Core.TradeTheirs.Materials[MatchRuleSet.MatHide]);
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 3, 10, sword)));
            // 甲确认了，乙改了内容：双方的确认都取消
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true));
            Assert.True(a.Core.TradeMineOk); Assert.True(b.Core.TradeTheirsOk); Assert.False(b.Core.TradeMineOk);
            Send(room, idb, b.Core.WriteTradeOffer(room.Buf, Offer(rules, 0, 7)));
            Assert.False(a.Core.TradeMineOk); Assert.False(b.Core.TradeTheirsOk); Assert.Equal(7, a.Core.TradeTheirs.Coins);
            Assert.Equal(0, commits);
            // 都确认：成交。装备到了乙的背包里；素材和钱交给服务器，一次
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(0, commits); Assert.Equal(1, sim.Pack[qa][sword]);
            Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(1, commits); Assert.Equal(1, room.Host.TradesDone);
            Assert.Equal(NetT.Me + " gives 3 hide 10 coins; " + NetT.Other + " gives 0 hide 7 coins", commit);
            Assert.Equal(0, sim.Pack[qa][sword]); Assert.Equal(1, sim.Pack[qb][sword]);
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Equal("traded", a.Core.TradeNote); Assert.Equal("traded", b.Core.TradeNote);
            room.Run(0.3);
            Assert.Contains(rules.Equip.Catalogue[sword], b.Core.PackGear); Assert.DoesNotContain(rules.Equip.Catalogue[sword], a.Core.PackGear);
        }

        [Fact]
        public void WhenTheServerSaysNoNothingMovesAndTheWindowStaysOpen()
        {
            var room = Open(); Two(room, 2f, out var a, out int ida, out var b, out int idb);
            var sim = room.Host.Sim; var rules = sim.Rules; int qa = sim.SlotOf[a.Core.Entity], qb = sim.SlotOf[b.Core.Entity];
            sim.Pack[qa][0]++; sim.BagSerial[qa]++;
            room.Host.TradeCommit = (ka, ga, kb, gb) => "one side offers 3 hide but has 1";
            OpenWindow(room, a, ida, b, idb);
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 3, 0, 0)));
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true)); Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(0, room.Host.TradesDone);
            Assert.Equal(1, sim.Pack[qa][0]); Assert.Equal(0, sim.Pack[qb][0]);   // 装备没动
            Assert.Equal(Proto.TradeOpen, a.Core.TradeState); Assert.Equal("one side offers 3 hide but has 1", a.Core.TradeNote); Assert.Equal("one side offers 3 hide but has 1", b.Core.TradeNote);
            Assert.False(a.Core.TradeMineOk); Assert.False(b.Core.TradeMineOk);
            // 服务器那边出错（数据库被占用之类）：房间照常跑，什么都没动，两边都知道没成、可以再试（审查 12-22 B1、STN-R118.1）
            string logged = null; room.Host.OnCallFailed = (what, e) => logged = what + ": " + e.Message;
            room.Host.TradeCommit = (ka, ga, kb, gb) => { throw new InvalidOperationException("database is locked"); };
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true)); Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(0, room.Host.TradesDone); Assert.Equal(1, room.Host.CallsFailed); Assert.Equal("the trade: database is locked", logged);
            Assert.Equal(1, sim.Pack[qa][0]); Assert.Equal(0, sim.Pack[qb][0]);
            Assert.Equal(Proto.TradeOpen, a.Core.TradeState); Assert.Contains("try again", a.Core.TradeNote); Assert.Contains("try again", b.Core.TradeNote);
            // 放的装备不在背包里（这里：放了两件，只带着一件）：成交不了，服务器都不问
            int asked = 0; room.Host.TradeCommit = (ka, ga, kb, gb) => { asked++; return null; };
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules, 0, 0, 0, 0)));
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true)); Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(0, asked); Assert.Contains("carried in the pack", a.Core.TradeNote); Assert.Equal(1, sim.Pack[qa][0]);
            // 两边什么都没放：不成交
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, Offer(rules)));
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true)); Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal("nothing was offered", a.Core.TradeNote); Assert.Equal(0, room.Host.TradesDone);
        }

        [Fact]
        public void WalkingAwayDecliningAndBeingBlockedAllStopATrade()
        {
            var room = Open(); Two(room, 2f, out var a, out int ida, out var b, out int idb);
            // 对方拒绝
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Send(room, idb, b.Core.WriteTradeAnswer(room.Buf, false));
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Equal("the other player declined", a.Core.TradeNote); Assert.Equal(Proto.TradeNone, b.Core.TradeState);
            // 开着窗口走远了：关掉
            OpenWindow(room, a, ida, b, idb);
            Place(room, a, b, 9f); room.Run(0.2);
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Equal(Proto.TradeNone, b.Core.TradeState); Assert.Contains("too far apart", b.Core.TradeNote);
            // 自己关
            Place(room, a, b, 2f); OpenWindow(room, a, ida, b, idb);
            Send(room, idb, b.Core.WriteTradeCancel(room.Buf));
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Equal("the other player closed the trade", a.Core.TradeNote); Assert.Equal("you closed the trade", b.Core.TradeNote);
            // 乙屏蔽了甲：甲发不了，乙什么都没收到；乙向甲发起可以
            room.Host.TradeBlocked = (from, to) => from == NetT.Me && to == NetT.Other;
            int seen = b.Core.TradeSeq;
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Contains("not taking trade requests", a.Core.TradeNote); Assert.Equal(seen, b.Core.TradeSeq);
            Send(room, idb, b.Core.WriteTradeAsk(room.Buf, a.Core.Entity));
            Assert.Equal(Proto.TradeAsked, a.Core.TradeState);
            // 有一个人没登录身份：不行
            Send(room, ida, a.Core.WriteTradeAnswer(room.Buf, false));
            room.Host.SetSessionKey(idb, null);
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Assert.Contains("logged in", a.Core.TradeNote);
        }

        // 空间站里不掉素材、规则里的素材表是空的，但仓库里的素材和钱照样能交易；一边什么都没放就确认，交给服务器的也是完整的一份（第五十次查看：站里的窗口没有素材）
        [Fact]
        public void InTheStationMaterialsAndCoinsTradeTooAndTheSideThatGivesNothingStillListsEveryMaterial()
        {
            int every = MatchRuleSet.AllMaterials.Length;
            Assert.Equal(MatchRuleSet.AllMaterials, MatchRuleSet.Create("pve-zone").Materials);   // 仓库按 pve-zone 的素材表存
            Assert.Empty(MatchRuleSet.Create("station").Materials);
            var room = Open("station"); Two(room, 2f, out var a, out int ida, out var b, out int idb);
            TradeOffer fromA = null, fromB = null; room.Host.TradeCommit = (ka, ga, kb, gb) => { fromA = ga; fromB = gb; return null; };
            OpenWindow(room, a, ida, b, idb);
            Assert.Equal(every, a.Core.TradeTheirs.Materials.Length);
            var give = TradeOffer.Nothing(); give.Materials[MatchRuleSet.MatHide] = 3; give.Coins = 40;
            Send(room, ida, a.Core.WriteTradeOffer(room.Buf, give));
            Assert.Equal(3, b.Core.TradeTheirs.Materials[MatchRuleSet.MatHide]); Assert.Equal(40, b.Core.TradeTheirs.Coins);
            Send(room, ida, a.Core.WriteTradeConfirm(room.Buf, true)); Send(room, idb, b.Core.WriteTradeConfirm(room.Buf, true));
            Assert.Equal(1, room.Host.TradesDone);
            Assert.Equal(3, fromA.Materials[MatchRuleSet.MatHide]); Assert.Equal(40, fromA.Coins);
            Assert.Equal(every, fromB.Materials.Length); Assert.True(fromB.Empty);
        }

        // 对局里不能交易（空间站和游历里可以）
        [Fact]
        public void ThereIsNoTradingDuringAMatch()
        {
            Assert.True(MatchRuleSet.Create("zone-visit").Trade); Assert.True(MatchRuleSet.Create("station").Trade);
            foreach (string name in new[] { "pve-zone", "arena-4v4", "shell-arena", "pvp-zone", "pvp-dualship", "pvp-squad" }) Assert.False(MatchRuleSet.Create(name).Trade, name);
            var room = Open("pve-zone"); Two(room, 2f, out var a, out int ida, out var b, out int idb);
            Send(room, ida, a.Core.WriteTradeAsk(room.Buf, b.Core.Entity));
            Assert.Equal(Proto.TradeNone, a.Core.TradeState); Assert.Contains("no trading during a match", a.Core.TradeNote);
            // 空间站的八角笼里是对局：站在笼子里的人不能交易（出了笼子可以）
            var station = Open("station"); Two(station, 2f, out var c, out int idc, out var d, out int idd);
            OpenWindow(station, c, idc, d, idd); Send(station, idc, c.Core.WriteTradeCancel(station.Buf));
            var sim = station.Host.Sim; var mid = new Vec2(StationLayout.CageMin.X + StationLayout.CageSize * 0.5f, StationLayout.CageMin.Z + StationLayout.CageSize * 0.5f);
            Assert.True(StationLayout.InCage(mid));
            sim.E[c.Core.Entity].M.Pos = mid; sim.E[d.Core.Entity].M.Pos = new Vec2(mid.X + 2f, mid.Z);
            Send(station, idc, c.Core.WriteTradeAsk(station.Buf, d.Core.Entity));
            Assert.Equal(Proto.TradeNone, c.Core.TradeState); Assert.Contains("inside the cage", c.Core.TradeNote);
        }
    }
}
