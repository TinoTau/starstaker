// 蓝图库（TPL-R60：“一模一样的也是两份蓝图，根本不需要去重”）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Telemetry;
using Xunit;

namespace P2a.Telemetry.Tests
{
    public class TelemetryTests3
    {
        static string TempFile(string name) { string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "starstaker-tests-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(dir); return System.IO.Path.Combine(dir, name); }

        // 两个人各存一份一模一样的：各是各的一份，各自的列表里都有、都拿得到；编号每次都是新的
        [Fact]
        public void TwoIdenticalBlueprintsSavedByTwoPeopleAreTwoBlueprints()
        {
            using (var forts = new BlueprintStore(TempFile("forts-copies.db"), "fortress"))
            {
                string a = forts.NewId(), b = forts.NewId();
                Assert.NotEqual(a, b); Assert.Equal(16, a.Length);
                bool added;
                Assert.Null(forts.Add(a, "same", "guest:a", "same fort", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Null(forts.Add(b, "same", "guest:b", "same fort", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Single(forts.ListOf("guest:a")); Assert.Single(forts.ListOf("guest:b"));
                Assert.Equal("same fort", forts.BlueprintOf(a, "guest:a")); Assert.Equal("same fort", forts.BlueprintOf(b, "guest:b"));
                Assert.Null(forts.BlueprintOf(a, "guest:b"));
            }
        }

        // 看别人的产区（审查第三节：服务器原来手拼一份 Estate）：内容是那一号存着的，仓库、钱包是看的这个人的；没有主人的是 null
        [Fact]
        public void SomeoneElsesZoneIsSeenWithItsContentAndTheViewersOwnWarehouse()
        {
            var g5 = ColonyWorld.Of("Ganymede", 5);
            using (var zones = new EstateStore(TempFile("zones-seen.db"), new[] { "m0", "m1" }))
            {
                zones.Claim(g5, "guest:owner-0001", "blueprint seen 1\n", "0.5");
                zones.AddMaterials("guest:viewer-001", new[] { 7, 0 }); zones.AddCoins("guest:viewer-001", 30);
                var z = zones.Seen("guest:viewer-001", g5);
                Assert.Equal(g5, z.Slot); Assert.Equal("blueprint seen 1\n", z.Layout); Assert.Equal("0.5", z.Health);
                Assert.Equal(new[] { 7, 0 }, z.Materials); Assert.Equal(30, z.Coins); Assert.Equal("guest:viewer-001", z.Player);
                Assert.Null(zones.Seen("guest:viewer-001", ColonyWorld.Of("Ganymede", 6)));
            }
        }

        // 审查 r420 至 r440 B5：进局押仓库和读仓库在同一把锁里（HoldWarehouse）；押着的时候卖不了（Sell 自己在那把锁里问），别的对局押不上
        [Fact]
        public void AWarehouseHeldByAMatchCannotBeSoldFromOrTakenIntoAnotherMatch()
        {
            using (var zones = new EstateStore(TempFile("zones-held.db"), new[] { "m0", "m1" }))
            {
                string who = "guest:held-000001"; object a = new object(), b = new object();
                zones.AddMaterials(who, new[] { 9, 0 });
                Assert.Equal(new[] { 9, 0 }, zones.HoldWarehouse(who, a));
                Assert.Null(zones.HoldWarehouse(who, b));
                Assert.Throws<InvalidOperationException>(() => zones.Sell(who, 0, 1, 5));
                WarehouseLocks.Release(who, a);
                Assert.True(zones.Sell(who, 0, 1, 5) > 0);
            }
        }

        // STN-R72.2“都要 20 秒，可加速”（柜台远程落下也一样）：落下时记下每块零件什么时候建成；之后读出来的是“还要多少秒”，没人在场时间也照走；
        // 有人站定帮着建，房间把新的时间存回来——这期间那一座被换过了就不存；重开库还在；老库（没有这一列）补上以后都是建好的
        [Fact]
        public void AZoneRemembersWhenEachPartFinishesBuildingAndTheClockRunsWhileNobodyIsThere()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            string layout = Blueprints.Fort(rules.Pve.Fort).ToText(); int parts = Blueprint.Parse(layout).Parts.Length, mats = rules.Materials.Length;
            string file = TempFile("zones-building.db");
            ZoneId g7 = ColonyWorld.Of("Ganymede", 7);
            var t0 = new DateTime(2026, 12, 21, 0, 0, 0, DateTimeKind.Utc); var clock = t0;
            using (var zones = new EstateStore(file, rules.Materials))
            {
                zones.Clock = () => clock;
                long unix = zones.UnixNow;
                Assert.Equal(new DateTimeOffset(t0).ToUnixTimeSeconds(), unix);
                zones.Claim(g7, "guest:a");
                string empty = zones.Get("guest:a", g7).Layout;
                var oldIndex = new int[parts]; for (int i = 0; i < parts; i++) oldIndex[i] = -1;   // 整座都是新放的
                string builtAt = BuildPace.BuiltAtText(BuildPace.AfterPlacing(oldIndex, null, unix, rules.Pve.Build), unix);
                Assert.Null(zones.Spend("guest:a", new int[mats], empty, layout, "", g7, builtAt));
                var st = EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow);
                Assert.True(st.Building); Assert.All(st.BuildLeft, l => Assert.Equal(20f, l));
                Assert.All(EstateStore.State(zones.Seen("guest:b", g7), zones.UnixNow).BuildLeft, l => Assert.Equal(20f, l));   // 别人来游历看到的也是在建
                clock = t0.AddSeconds(8);
                Assert.All(EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).BuildLeft, l => Assert.Equal(12f, l));    // 没人在场也走了 8 秒
                // 有人站定帮着建：房间把新的时间存回来（这里：第 0 块已经建成，别的还要 3 秒）
                var at = new long[parts]; for (int i = 1; i < parts; i++) at[i] = zones.UnixNow + 3;
                Assert.False(zones.SetBuiltAt(g7, "some other layout", BuildPace.BuiltAtText(at, zones.UnixNow)));   // 那一座被换过了：不存
                Assert.Equal(12f, EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).BuildLeft[0]);
                Assert.True(zones.SetBuiltAt(g7, layout, BuildPace.BuiltAtText(at, zones.UnixNow)));
                var sped = EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow);
                Assert.Equal(0f, sped.BuildLeft[0]); Assert.Equal(3f, sped.BuildLeft[parts - 1]);
                // 改名、修理这些别的改动不动它
                zones.Change("guest:a", z => { z.Name = "工地"; return true; }, g7);
                Assert.Equal(3f, EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).BuildLeft[parts - 1]);
                // 供电计划（STN-R67 第 3 步）存在产区里，别的改动不动它；读成 ZoneState 带着它
                Assert.Equal("", zones.Get("guest:a", g7).Power);
                zones.Change("guest:a", z => { z.Power = "12.5:30:1:0,40:8:0:1"; return true; }, g7);
                zones.Change("guest:a", z => { z.Name = "工地二"; return true; }, g7);
                Assert.Equal("12.5:30:1:0,40:8:0:1", zones.Get("guest:a", g7).Power);
                Assert.Equal("12.5:30:1:0,40:8:0:1", EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).Power);
            }
            using (var zones = new EstateStore(file, rules.Materials))
            {
                zones.Clock = () => clock;
                Assert.Equal("12.5:30:1:0,40:8:0:1", zones.Get("guest:a", g7).Power);   // 重开库还在
                Assert.Equal(3f, EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).BuildLeft[parts - 1]);   // 重开库还在
                clock = clock.AddSeconds(3);
                Assert.False(EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).Building);                   // 到时间了：都建好了
            }
            // 老库没有这一列：补上，里面的产区都是建好的
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + file))
            {
                db.Open();
                using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE colony_zones DROP COLUMN built_at"; c.ExecuteNonQuery(); }
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            using (var zones = new EstateStore(file, rules.Materials))
            {
                zones.Clock = () => t0;
                Assert.False(EstateStore.State(zones.Get("guest:a", g7), zones.UnixNow).Building);
                Assert.Equal(layout, zones.Get("guest:a", g7).Layout);
            }
        }

        // STN-R72.1“好友也能建”（花自己的仓库，建的归地主）：好友在地主的产区里加建——素材从好友自己的仓库扣，地主的仓库不动，落下的那一座存在地主的产区上；
        // 好友的素材不够就什么都不变，说差多少；好友自己的产区不受影响
        [Fact]
        public void AFriendBuildingInTheLandlordsZonePaysFromTheirOwnWarehouseAndTheLandlordKeepsWhatIsBuilt()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            string layout = Blueprints.Fort(rules.Pve.Fort).ToText(); int mats = rules.Materials.Length;
            ZoneId g3 = ColonyWorld.Of("Ganymede", 3), g4 = ColonyWorld.Of("Ganymede", 4);
            using (var zones = new EstateStore(TempFile("zones-friend.db"), rules.Materials))
            {
                zones.Claim(g3, "guest:landlord"); zones.Claim(g4, "guest:friend");
                zones.Change("guest:landlord", z => { for (int m = 0; m < mats; m++) z.Materials[m] = 7; return true; }, g3);
                zones.Change("guest:friend", z => { for (int m = 0; m < mats; m++) z.Materials[m] = 5; z.Name = "朋友的家"; return true; }, g4);
                string empty = zones.Get("guest:landlord", g3).Layout, friendsOwn = zones.Get("guest:friend", g4).Layout;
                var pay = new int[mats]; pay[0] = 6;
                // 好友只有 5 份：不够，什么都不变
                var shortBy = zones.Spend("guest:landlord", pay, empty, layout, "", g3, "", "guest:friend");
                Assert.Equal(1, shortBy[0]);
                Assert.Equal(empty, zones.Get("guest:landlord", g3).Layout); Assert.Equal(5, zones.Get("guest:friend", g4).Materials[0]);
                // 3 份：从好友的仓库扣，地主的不动；那一座在地主的产区上
                pay[0] = 3;
                Assert.Null(zones.Spend("guest:landlord", pay, empty, layout, "", g3, "", "guest:friend"));
                Assert.Equal(layout, zones.Get("guest:landlord", g3).Layout);
                Assert.Equal(7, zones.Get("guest:landlord", g3).Materials[0]);
                var f = zones.Get("guest:friend", g4);
                Assert.Equal(2, f.Materials[0]); Assert.Equal(5, f.Materials[1]);
                Assert.Equal(friendsOwn, f.Layout); Assert.Equal("朋友的家", f.Name);   // 好友自己的产区没被碰
                // 地主自己落（不给 payer，或者 payer 就是地主）：照旧从地主的仓库扣
                Assert.Null(zones.Spend("guest:landlord", pay, layout, empty, "", g3, "", "guest:landlord"));
                Assert.Equal(4, zones.Get("guest:landlord", g3).Materials[0]); Assert.Equal(2, zones.Get("guest:friend", g4).Materials[0]);
            }
        }

        // STN-R72、先定第 5 条：守自己产区的 PvE 里当场建的，打完以后留在产区上、归地主——产区换成打完时立着的那一座，每块零件带着打完时的损伤，
        // 还在建的按建成算；这一局期间产区被换过（开局时的蓝图对不上）就不动
        [Fact]
        public void WhatWasBuiltDuringAMatchInYourOwnZoneStaysOnTheZone()
        {
            var rules = MatchRuleSet.Create("pve-zone"); int mats = rules.Materials.Length;
            var before = Blueprints.Fort(rules.Pve.Fort);
            var keep = new System.Collections.Generic.List<int>(); for (int i = 0; i < before.Parts.Length - 1; i++) keep.Add(i);
            string atStart = BuildPiece.Keep(before, keep).ToText(), atEnd = before.ToText();   // 这一局里多建了最后那一块
            int parts = before.Parts.Length;
            ZoneId g8 = ColonyWorld.Of("Ganymede", 8);
            using (var zones = new EstateStore(TempFile("zones-built.db"), rules.Materials))
            {
                zones.Claim(g8, "guest:landlord");
                zones.Change("guest:landlord", z => { z.Layout = atStart; z.BuiltAt = string.Join(",", System.Linq.Enumerable.Repeat("99999999999", parts - 1)); return true; }, g8);
                var hp = new float[parts]; for (int i = 0; i < parts; i++) hp[i] = i == 0 ? 0.25f : 1f;
                var settled = new StarStaker.Sim.Net.PveSettlement { Landlord = new int[mats], BuildingHealth = new float[0], BuiltLayout = atEnd, BuiltPartHealth = hp };
                // 开局时的蓝图对不上：不动
                zones.Settle("guest:landlord", "some other layout", settled, g8);
                Assert.Equal(atStart, zones.Get("guest:landlord", g8).Layout);
                zones.Settle("guest:landlord", atStart, settled, g8);
                var z1 = zones.Get("guest:landlord", g8);
                Assert.Equal(atEnd, z1.Layout);
                Assert.Equal("", z1.BuiltAt);   // 在建的按建成算
                var st = EstateStore.State(z1);
                Assert.Equal(0.25f, st.Health[0]); Assert.Equal(1f, st.Health[parts - 1]); Assert.False(st.Building);
            }
        }

        // STN-R72.4“面对面交易窗口，不抽税”：两个人的仓库和钱包在同一笔里动——甲给的到乙那里、乙给的到甲那里，一份不少一份不多；
        // 有一边不够就什么都不变，说清楚差什么；仓库押在对局里的不能交易（TPL-R59）
        [Fact]
        public void ATradeMovesMaterialsAndCoinsBothWaysInOneGoOrNotAtAll()
        {
            using (var zones = new EstateStore(TempFile("zones-trade.db"), new[] { "m0", "m1", "m2" }))
            {
                zones.Claim(ColonyWorld.Of("Ganymede", 11), "guest:a");   // 甲有产区，乙没有：没有产区的人也有仓库和钱包
                zones.Change("guest:a", z => { z.Materials[0] = 10; z.Materials[1] = 4; z.Coins = 100; return true; });
                zones.Change("guest:b", z => { z.Materials[2] = 6; z.Coins = 30; return true; });
                Assert.Null(zones.Trade("guest:a", new[] { 3, 0, 0 }, 40, "guest:b", new[] { 0, 0, 5 }, 7));
                var a = zones.Get("guest:a"); var b = zones.Get("guest:b");
                Assert.Equal(new[] { 7, 4, 5 }, a.Materials); Assert.Equal(67, a.Coins);
                Assert.Equal(new[] { 3, 0, 1 }, b.Materials); Assert.Equal(63, b.Coins);
                Assert.Equal(130, a.Coins + b.Coins);   // 不抽税
                // 乙放了 2 份 m2 但只有 1 份：什么都不变
                string why = zones.Trade("guest:a", new[] { 1, 0, 0 }, 0, "guest:b", new[] { 0, 0, 2 }, 0);
                Assert.Equal("one side offers 2 m2 but has 1", why);
                Assert.Equal(new[] { 7, 4, 5 }, zones.Get("guest:a").Materials); Assert.Equal(new[] { 3, 0, 1 }, zones.Get("guest:b").Materials);
                // 钱不够也一样
                Assert.Equal("one side offers 68 coins but has 67", zones.Trade("guest:a", new[] { 1, 0, 0 }, 68, "guest:b", new int[3], 0));
                Assert.Equal(7, zones.Get("guest:a").Materials[0]);
                // 仓库押在对局里：不能交易
                var match = new object();
                Assert.NotNull(zones.HoldWarehouse("guest:b", match));
                Assert.Contains("in a match", zones.Trade("guest:a", new[] { 1, 0, 0 }, 0, "guest:b", new int[3], 0));
                WarehouseLocks.Release("guest:b", match);
                Assert.Null(zones.Trade("guest:a", new[] { 1, 0, 0 }, 0, "guest:b", new int[3], 0));
                Assert.Equal(6, zones.Get("guest:a").Materials[0]); Assert.Equal(4, zones.Get("guest:b").Materials[0]);
                Assert.Throws<ArgumentException>(() => zones.Trade("guest:a", new[] { -1, 0, 0 }, 0, "guest:b", new int[3], 0));
                Assert.Throws<ArgumentException>(() => zones.Trade("guest:a", new int[3], 0, "guest:a", new int[3], 0));
            }
        }

        // 蓝图试验场的拼装台（STN-R86.2“草稿每种一份存服务器”）：每人一份，再存换掉原来的；关了再开还在；别人的不相干
        [Fact]
        public void EachPlayerKeepsOneDraftThatSurvivesReopening()
        {
            string path = TempFile("vehicles-drafts.db");
            using (var v = new BlueprintStore(path, "vehicle"))
            {
                Assert.Null(v.Draft("guest:a"));
                v.SetDraft("guest:a", "blueprint draft 1\n", DateTime.UtcNow);
                v.SetDraft("guest:a", "blueprint draft 1\npart body", DateTime.UtcNow);
                v.SetDraft("guest:b", "blueprint draft 1\n", DateTime.UtcNow);
                Assert.Equal("blueprint draft 1\npart body", v.Draft("guest:a"));
                Assert.Throws<ArgumentException>(() => v.SetDraft("", "x", DateTime.UtcNow));
            }
            using (var v = new BlueprintStore(path, "vehicle")) { Assert.Equal("blueprint draft 1\npart body", v.Draft("guest:a")); Assert.Equal("blueprint draft 1\n", v.Draft("guest:b")); }
        }

        // 游历里随地拼出来的车（STN-R93.2“拼好变成车时一次扣”、R94.1“存进这个产区的停车场”）：仓库够才扣、不够什么都不扣；存进产区留着的车的最后，满了去掉最早的，机器人不动
        [Fact]
        public void AFieldBuiltVehiclePaysFromTheWarehouseOnceAndIsKeptInTheZone()
        {
            using (var zones = new EstateStore(TempFile("zones-fieldcar.db"), new[] { "m0", "m1", "m2" }))
            {
                var g1 = ColonyWorld.Of("Ganymede", 1);
                zones.Claim(g1, "guest:a", null, "", new ZoneKeeps { Robots = new[] { "rifle-bot" }, Vehicles = new[] { "car-1", "car-2" }, Shown = 1 });
                zones.AddMaterials("guest:b", new[] { 5, 2, 0 });
                Assert.Contains("not enough materials", zones.TakeMaterials("guest:b", new[] { 3, 3, 0 }, new[] { "m0", "m1", "m2" }));
                Assert.Equal(new[] { 5, 2, 0 }, zones.Get("guest:b").Materials);   // 不够：什么都不扣
                Assert.Null(zones.TakeMaterials("guest:b", new[] { 3, 2, 0 }, null));
                Assert.Equal(new[] { 2, 0, 0 }, zones.Get("guest:b").Materials);
                zones.KeepVehicle(g1, "car-3", 3);
                var k = zones.Kept(g1);
                Assert.Equal(new[] { "car-1", "car-2", "car-3" }, k.Vehicles); Assert.Equal(new[] { "rifle-bot" }, k.Robots); Assert.Equal(1, k.Shown);
                zones.KeepVehicle(g1, "car-4", 3);   // 满 3 台：最早的那台去掉
                Assert.Equal(new[] { "car-2", "car-3", "car-4" }, zones.Kept(g1).Vehicles);
                Assert.Equal(new[] { "rifle-bot" }, zones.Kept(g1).Robots);
            }
        }

        // 产区里现场拼、没粘地的建筑押着的素材（STN-R126.3 第 10 条）：付、退、粘到地上从账上出、收走退给地主；服务器关了再开，还押着的退给地主
        [Fact]
        public void UnfinishedBuildingsHoldTheirMaterialsUntilGluedTakenOffOrReturnedToTheLandlord()
        {
            string path = TempFile("zones-loose.db"); var names = new[] { "m0", "m1", "m2" }; var none = new Dictionary<string, int[]>();
            var g1 = ColonyWorld.Of("Ganymede", 1); var g2 = ColonyWorld.Of("Ganymede", 2);
            using (var zones = new EstateStore(path, names))
            {
                zones.Claim(g1, "guest:a"); zones.Claim(g2, "guest:b"); zones.AddMaterials("guest:a", new[] { 5, 5, 0 }); zones.AddMaterials("guest:b", new[] { 4, 1, 0 });
                Assert.Null(zones.PayLoose(g1, "guest:b", new[] { 3, 1, 0 }, none));   // 好友在地主的产区里拼：好友付
                Assert.Equal(new[] { 1, 0, 0 }, zones.Get("guest:b").Materials); Assert.Equal(new[] { 3, 1, 0 }, zones.LooseHeld(g1)); Assert.Equal(new[] { 0, 0, 0 }, zones.LooseHeld(g2));
                Assert.Contains("1 more m0", zones.PayLoose(g1, "guest:b", new[] { 2, 0, 0 }, none));   // 不够：什么都不变
                Assert.Equal(new[] { 1, 0, 0 }, zones.Get("guest:b").Materials); Assert.Equal(new[] { 3, 1, 0 }, zones.LooseHeld(g1));
                Assert.Null(zones.PayLoose(g1, "guest:b", new[] { 2, 0, 0 }, new Dictionary<string, int[]> { { "guest:b", new[] { 1, 1, 0 } } }));   // 换一份：退回来的接着用
                Assert.Equal(new[] { 0, 1, 0 }, zones.Get("guest:b").Materials); Assert.Equal(new[] { 4, 0, 0 }, zones.LooseHeld(g1));
                Assert.Null(zones.PayLoose(g1, "guest:a", new[] { 0, 0, 0 }, new Dictionary<string, int[]> { { "guest:b", new[] { 1, 0, 0 } } }));   // 地主拿下好友付的：退给好友
                Assert.Equal(new[] { 1, 1, 0 }, zones.Get("guest:b").Materials);
                Assert.Throws<InvalidOperationException>(() => zones.PayLoose(g1, "guest:a", new[] { 0, 0, 0 }, new Dictionary<string, int[]> { { "guest:b", new[] { 9, 0, 0 } } }));   // 账上没有那么多：整笔不算
                Assert.Equal(new[] { 1, 1, 0 }, zones.Get("guest:b").Materials); Assert.Equal(new[] { 3, 0, 0 }, zones.LooseHeld(g1));
                // 仓库押在对局里：付不了
                object match = new object(); Assert.True(WarehouseLocks.Hold("guest:a", match) && WarehouseLocks.Hold("guest:b", match));
                Assert.Contains("in a match", zones.PayLoose(g1, "guest:a", new[] { 1, 0, 0 }, none));
                // 粘到地上：价钱从账上出，谁的仓库都不动（仓库押着也行）
                string empty = zones.Get("guest:a", g1).Layout;
                Assert.Equal(new[] { 1, 0, 0 }, zones.Spend("guest:a", new[] { 4, 0, 0 }, empty, "blueprint zone 1", "", g1, "", "guest:b", true));
                Assert.Null(zones.Spend("guest:a", new[] { 2, 0, 0 }, empty, "blueprint zone 1", "", g1, "", "guest:b", true));
                WarehouseLocks.Release("guest:a", match); WarehouseLocks.Release("guest:b", match);
                Assert.Equal("blueprint zone 1", zones.Get("guest:a", g1).Layout); Assert.Equal(new[] { 1, 0, 0 }, zones.LooseHeld(g1));
                Assert.Equal(new[] { 5, 5, 0 }, zones.Get("guest:a").Materials); Assert.Equal(new[] { 1, 1, 0 }, zones.Get("guest:b").Materials);
                // 人都走了：退给地主，不是付的人
                Assert.Equal("guest:a", zones.ReturnLoose(g1, new[] { 1, 0, 0 }));
                Assert.Equal(new[] { 6, 5, 0 }, zones.Get("guest:a").Materials); Assert.Equal(new[] { 0, 0, 0 }, zones.LooseHeld(g1));
                Assert.Null(zones.PayLoose(g2, "guest:a", new[] { 2, 2, 0 }, none));   // 还押着，服务器关了
            }
            using (var zones = new EstateStore(path, names))
            {
                Assert.Equal(1, zones.ReturnAllLoose()); Assert.Equal(new[] { 3, 3, 0 }, zones.Get("guest:b").Materials); Assert.Equal(new[] { 0, 0, 0 }, zones.LooseHeld(g2));
                Assert.Equal(0, zones.ReturnAllLoose()); Assert.Equal(new[] { 3, 3, 0 }, zones.Get("guest:b").Materials);   // 只退一次
            }
        }
    }
}
