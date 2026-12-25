// TelemetryTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：APvpPlayerWhoLeavesMidRoundStillGetsThatRoundsRecord、ASquadMatchLeavesItsOutcomeTheShipCurvesAndARecordPerPlayerAndTheNextMatchIsRecordedSeparately、ADualShipMatchRecordsRobotLossesAndTheItemsEarnedFromThem、PvpRoundsLeaveOneRecordPerRoundAndPerPlayer、AccountsKeepNoPlainPasswordAndOnlyTheRightPasswordLogsIn、UploadedLevelsAreStoredOncePerBlueprintAndCountedPerOwner、LevelStatsCountPlaysClearsLikesAndTheFastestSoloRun
using System;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        [Fact]
        public void APvpPlayerWhoLeavesMidRoundStillGetsThatRoundsRecord()
        {
            // 中途离开的人（自己退出，或连续两回合第一名在回合结束时被请出场，ARE-29 至 31）当场写下这一回合的记录。
            // 以前记录是回合结束时只给还在场的人写，被请出场的那个人——恰好是打得最好的——这一回合的数据就丢了
            var p = MatchRuleSet.Create("station").Params;
            p.RoundSec = 20f; p.Seed = 3;
            var rules = MatchRuleSet.Create("station", p);
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 4);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                double now = 0;
                for (int k = 0; k < 12 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                // 这时候击杀最多的那个人离开
                int top = -1;
                for (int i = 0; i < host.Sim.E.Length; i++)
                    if (host.Sim.E[i].Kind == EntityKind.Player && host.Sim.E[i].Deployed && (top < 0 || host.Sim.E[i].RoundKills > host.Sim.E[top].RoundKills)) top = i;
                int kills = host.Sim.E[top].RoundKills;
                Assert.True(kills > 0, "nobody had a kill after 12 seconds; the scenario needs one");
                string unit = rules.Units[host.Sim.E[top].Unit].Name;
                host.Sim.LeavePlayer(top);
                for (int k = 0; k < 10 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(1L, Count(store, "kind='match.player' AND json_extract(data,'$.left')=1"));
                Assert.Equal(1L, Count(store, "kind='match.player' AND json_extract(data,'$.left')=1 AND json_extract(data,'$.kills')=" + kills + " AND json_extract(data,'$.unit')='" + unit + "' AND json_extract(data,'$.seconds')<13"));
                // 回合结束时在场的人照常各一条，不标 left
                Assert.True(Count(store, "kind='match.player' AND json_extract(data,'$.left')=0") >= 3);
            }
        }

        // 战术小队（r503：老写法删了，现在是产区对局那一套上的 pvp-squad）：和双船一样走那一套的结束出口——一条 pve.match、规则集是 pvp-squad；
        // 每个玩家一条记录，标 squad。老的 squad.match、squad.ship_health 两种记录不再写
        [Fact]
        public void ASquadMatchIsRecordedThroughTheZoneMatchExitWithItsPlayersMarkedSquad()
        {
            var rules = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 5, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" } });
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 0);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                for (int k = 0; k < 2; k++) for (int f = 0; f < 2; f++) Assert.True(host.Sim.JoinPlayer(f, MatchRuleSet.UnitRifle) >= 0);
                double now = 0;
                for (int k = 0; k < 5 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.MatchRunning);
                host.Sim.Damage(-1, -1, 0, host.Sim.PveShipOf(0), rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);   // 0 方的船被打掉：1 方赢
                for (int k = 0; k < rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended); Assert.Equal(1, host.Sim.Winner);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(0L, Count(store, "kind='squad.match'")); Assert.Equal(0L, Count(store, "kind='squad.ship_health'"));
                Assert.Equal(1L, (long)store.Scalar("SELECT COUNT(*) FROM records WHERE kind='pve.match' AND rule_set='pvp-squad'"));
                Assert.Equal(4L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='squad'"));
                Assert.Equal(0L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='dualship'"));
                Assert.Equal(2L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='squad' AND json_extract(data,'$.won')=1"));
            }
        }

        // 双船（r498：老写法删了，现在是产区对局那一套上的 pvp-dualship）：打完走的是那一套的结束出口——一条 pve.match、规则集是 pvp-dualship；
        // 每个玩家一条记录，照旧标 dualship，赢的是哪一方写在里面
        [Fact]
        public void ADualShipMatchIsRecordedThroughTheZoneMatchExitWithItsPlayersMarkedDualship()
        {
            var rules = MatchRuleSet.Create("pvp-dualship", new MatchParams { Seed = 5, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" } });
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 0);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                for (int k = 0; k < 2; k++) for (int f = 0; f < 2; f++) Assert.True(host.Sim.JoinPlayer(f, MatchRuleSet.UnitRifle) >= 0);
                double now = 0;
                for (int k = 0; k < 5 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.MatchRunning);
                host.Sim.Damage(-1, -1, 0, host.Sim.PveShipOf(1), rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);   // 1 方的船被打掉：0 方赢
                for (int k = 0; k < rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended); Assert.Equal(0, host.Sim.Winner);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(0L, Count(store, "kind='squad.match'"));
                Assert.Equal(1L, (long)store.Scalar("SELECT COUNT(*) FROM records WHERE kind='pve.match' AND rule_set='pvp-dualship'"));
                Assert.Equal(4L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='dualship'"));
            }
        }

        [Fact]
        public void PvpRoundsLeaveOneRecordPerRoundAndPerPlayer()
        {
            var p = MatchRuleSet.Create("station").Params;
            p.RoundSec = 10f; p.Seed = 3;
            var rules = MatchRuleSet.Create("station", p);
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 4);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                double now = 0;
                for (int k = 0; k < 35 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                rec.Flush();
                long rounds = Count(store, "kind='pvp.round'");
                Assert.InRange(rounds, 2, 3);
                Assert.Equal(rounds * 4, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='pvp'"));

                Assert.Equal(rounds, (long)store.Scalar("SELECT COUNT(DISTINCT match_id) FROM records"));
                Assert.Equal(0L, Count(store, "kind LIKE 'pve.%'"));
            }
        }

        // 账号的测试在 TelemetryTests.Accounts.cs（登录方案 TPL-R173 起换了一套：起昵称就是账号、密码可选）
    
        // ARC-R186：玩家传上来的关卡存在服务器上：同一份蓝图只存一次；按上传者认“自己的”；数量有上限；取得回蓝图
        [Fact]
        public void UploadedLevelsAreStoredOncePerBlueprintAndCountedPerOwner()
        {
            string file = TempFile("levels.db");
            var now = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc);
            using (var store = new LevelStore(file))
            {
                Assert.True(LevelStore.IdOk("0123456789abcdef")); Assert.False(LevelStore.IdOk("0123")); Assert.False(LevelStore.IdOk("0123456789ABCDEF"));
                bool added;
                Assert.Throws<ArgumentException>(() => store.Add("bad", "x", "side", "guest:a", "b", "p", now, out added));
                Assert.Throws<ArgumentException>(() => store.Add("0000000000000001", "x", "side", "", "b", "p", now, out added));
                Assert.Null(store.Add("0000000000000001", "first", "side", "guest:a", "level first", "proof 1", now, out added)); Assert.True(added);
                Assert.Null(store.Add("0000000000000002", "second", "box", "account:7", "level second", "proof 2", now.AddMinutes(1), out added)); Assert.True(added);
                Assert.Null(store.Add("0000000000000001", "first", "side", "guest:b", "level first", "proof 1", now.AddMinutes(2), out added)); Assert.False(added);   // 同一份蓝图：不重复存，仍是 a 的
                var list = store.List();
                Assert.Equal(2, list.Count);
                Assert.Equal("0000000000000002", list[0].Id);                      // 新传的在前
                Assert.Equal("guest:a", list[1].Owner); Assert.Equal("side", list[1].Kind); Assert.Equal("first", list[1].Name);
                Assert.Equal("level second", store.Blueprint("0000000000000002"));
                Assert.Null(store.Blueprint("0000000000000009")); Assert.Null(store.Blueprint("../etc"));
            }
            using (var store = new LevelStore(file))                                 // 服务器重启之后还在
            {
                Assert.Equal(2, store.List().Count);
                bool added;
                for (int k = 0; k < LevelStore.MaxPerOwner - 1; k++) Assert.Null(store.Add((100 + k).ToString("x16"), "n", "side", "guest:a", "b" + k, "p", now, out added));
                Assert.Contains("already uploaded", store.Add("00000000000fffff", "one more", "side", "guest:a", "b", "p", now, out added)); Assert.False(added);   // 一个人最多 MaxPerOwner 关
                Assert.Null(store.Add("00000000000ffffe", "someone else", "side", "guest:c", "b", "p", now, out added)); Assert.True(added);
            }
        }
    
        // ARC-R192、R16a、R195、R194：游玩、通关、点赞、单人速通、删关
        [Fact]
        public void LevelStatsCountPlaysClearsLikesAndTheFastestSoloRun()
        {
            string file = TempFile("levels.db");
            var now = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc);
            const string id = "00000000000000aa";
            using (var store = new LevelStore(file))
            {
                bool added;
                Assert.Null(store.Add(id, "speedy", "side", "guest:author", "level", "proof", now, out added));
                store.AddPlay(id); store.AddPlay(id); store.AddPlay(id);
                Assert.Equal("reach the goal of this level first", store.Like(id, "guest:a"));   // 没通关不能点赞
                Assert.False(store.AddClear(id, "guest:a", 9.5, false));                         // 多人一起的：算通关，不算速通
                Assert.True(store.AddClear(id, "guest:b", 12.0, true));                          // 单人：第一份速通记录
                Assert.True(store.AddClear(id, "guest:c", 8.25, true));                          // 更快：刷新
                Assert.False(store.AddClear(id, "guest:b", 10.0, true));                         // 没更快：不变
                Assert.False(store.AddClear(id, null, 1.0, true));                               // 没带身份：只记次数
                Assert.True(store.AddRun(id, "guest:d", "run1", 8.0)); Assert.False(store.AddRun(id, "guest:d", "run1", 1.0));   // 本机单人玩的（STN-R157）：和单人的一样记；同一份录像再交一次不算
                Assert.False(store.AddRun(id, "guest:e", "run2", 9.0)); Assert.False(store.AddRun("00000000000000bb", "guest:e", "run3", 1.0)); Assert.Throws<ArgumentException>(() => store.AddRun(id, null, "run4", 1.0));
                Assert.Null(store.Like(id, "guest:e"));
                Assert.Null(store.Like(id, "guest:a"));
                Assert.Equal("you already liked this level", store.Like(id, "guest:a"));
                Assert.Null(store.Like(id, "guest:c"));
                Assert.Equal("there is no such level", store.Like("00000000000000bb", "guest:a"));
                store.AddPlay("00000000000000bb");                                                // 没有的关：不记
                var e = store.List()[0];
                Assert.Equal(3, e.Plays); Assert.Equal(7, e.Clears); Assert.Equal(3, e.Likes);
                Assert.Equal(8.0, e.BestSec, 3); Assert.Equal("guest:d", e.BestWho);
            }
            using (var store = new LevelStore(file))                                             // 重启之后还在；只有上传者能删，数据一起删
            {
                Assert.Equal(3, store.List()[0].Likes);
                Assert.Equal("only the player who uploaded a level can delete it", store.Delete(id, "guest:a"));
                Assert.Null(store.Delete(id, "guest:author"));
                Assert.Empty(store.List());
                Assert.Equal("there is no such level", store.Delete(id, "guest:author"));
                Assert.False(store.AddRun(id, "guest:d", "run1", 8.0));   // 关卡已经删了：不记，也不占着这份录像
                bool added;
                Assert.Null(store.Add(id, "speedy", "side", "guest:author", "level", "proof", now, out added));   // 再传一次：数据从零开始
                var e = store.List()[0];
                Assert.Equal(0, e.Plays); Assert.Equal(0, e.Clears); Assert.Equal(0, e.Likes); Assert.True(e.BestSec < 0);
                Assert.True(store.AddRun(id, "guest:d", "run1", 8.0));   // 交过的录像也从头记
            }
        }
    
        // STN-R149：自己传的关卡给土著堡垒用、收回；只有上传者能标；以前的库（没有这一列）打开就补上，原来的关卡都不给
        [Fact]
        public void AnUploaderCanGiveALevelToTheNativesAndTakeItBackAndOldFilesGetTheColumn()
        {
            string file = TempFile("levels.db"); var now = new DateTime(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc); bool added; const string side = "00000000000000aa", box = "00000000000000bb";
            using (var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + file))
            {
                db.Open();
                using (var c = db.CreateCommand()) { c.CommandText = "CREATE TABLE levels (id TEXT PRIMARY KEY, name TEXT NOT NULL, kind TEXT NOT NULL, owner TEXT NOT NULL, blueprint TEXT NOT NULL, proof TEXT NOT NULL, uploaded TEXT NOT NULL); INSERT INTO levels VALUES ('" + side + "', 'old', 'side', 'guest:a', 'text', 'proof', '2026-12-13T00:00:00.0000000Z')"; c.ExecuteNonQuery(); }
            }
            for (int open = 0; open < 2; open++)
                using (var store = new LevelStore(file))
                {
                    if (open == 0)
                    {
                        Assert.False(store.List()[0].Native); Assert.Empty(store.NativePool("side")); Assert.Null(store.Add(box, "new", "box", "guest:a", "text 2", "proof", now, out added));
                        Assert.Equal("there is no such level", store.SetNative("00000000000000cc", "guest:a", true)); Assert.StartsWith("only the player who uploaded", store.SetNative(side, "guest:b", true)); Assert.Empty(store.NativePool("side"));
                        Assert.Null(store.SetNative(side, "guest:a", true)); Assert.Null(store.SetNative(box, "guest:a", true));
                    }
                    Assert.Equal(new[] { side }, store.NativePool("side")); Assert.Equal(new[] { box }, store.NativePool("box"));   // 重启以后还在
                    if (open == 1) { Assert.Null(store.SetNative(side, "guest:a", false)); Assert.Empty(store.NativePool("side")); Assert.Null(store.Delete(box, "guest:a")); Assert.Empty(store.NativePool("box")); }
                }
        }

        // STN-R51：殖民星球上哪个产区（星球 + 编号，TPL-R06）归谁——没有主人是 null；占下来以后归他；已经有主人的不换主人；一个人可以有好几个
        [Fact]
        public void ColonySlotsBelongToWhoeverTookThemFirst()
        {
            using (var zones = new EstateStore(TempFile("zones-colony.db"), new[] { "m0", "m1", "m2" }))
            {
                ZoneId g5 = ColonyWorld.Of("Ganymede", 5), g9 = ColonyWorld.Of("Ganymede", 9), g12 = ColonyWorld.Of("Ganymede", 12), e5 = ColonyWorld.Of("Enceladus", 5);
                Assert.Null(zones.ColonyOwner(g5));
                zones.Claim(g5, "guest:a"); zones.Claim(g9, "guest:a"); zones.Claim(g12, "guest:b");
                zones.Claim(e5, "guest:b");   // 另一颗星球上的同一个编号是另一个产区
                Assert.Equal("guest:a", zones.ColonyOwner(g5)); Assert.Equal("guest:b", zones.ColonyOwner(g12)); Assert.Equal("guest:b", zones.ColonyOwner(e5));
                Assert.Throws<InvalidOperationException>(() => zones.Claim(g5, "guest:b"));
                Assert.Equal("guest:a", zones.ColonyOwner(g5));
                var all = zones.ColonyOwners();   // 按得到的先后排（TPL-R37：自己的第一个是默认的那一个）
                Assert.Equal(4, all.Count); Assert.Equal(5, all[0].Number); Assert.Equal("guest:a", all[1].Owner); Assert.Equal(12, all[2].Number); Assert.Equal("Enceladus", all[3].Planet);
            }
        }

        // TPL-R37：产区的内容按“星球 + 编号”存——地貌、种子、立着的那一座、损伤各存各的；仓库和钱包跟人走，一个人不管有几个产区只有一份；别人的产区动不了
        [Fact]
        public void EachZoneKeepsItsOwnFortressAndTheWarehouseFollowsThePlayer()
        {
            using (var zones = new EstateStore(TempFile("zones-many.db"), new[] { "m0", "m1", "m2" }))
            {
                ZoneId g5 = ColonyWorld.Of("Ganymede", 5), g9 = ColonyWorld.Of("Ganymede", 9), g12 = ColonyWorld.Of("Ganymede", 12);
                zones.AddMaterials("guest:a", new[] { 7, 0, 0 });   // 还没有产区的人也有仓库
                Assert.False(zones.Get("guest:a").Slot.Valid); Assert.Equal(7, zones.Get("guest:a").Materials[0]);
                zones.Claim(g9, "guest:a", "fort-nine", "0.5"); zones.Claim(g5, "guest:a"); zones.Claim(g12, "guest:b");
                // 不说哪一号：最早得到的那一个
                Assert.Equal(g9, zones.Get("guest:a").Slot); Assert.Equal("fort-nine", zones.Get("guest:a").Layout); Assert.Equal("0.5", zones.Get("guest:a").Health);
                Assert.Equal(new[] { g9, g5 }, zones.ZonesOf("guest:a").ConvertAll(z => z.Slot).ToArray());
                // 占下来的产区用这一号本来的地貌和种子
                Assert.Equal(ColonyWorld.LandformOf(g5).ToString().ToLowerInvariant(), zones.Get("guest:a", g5).Landform); Assert.Equal(ColonyWorld.SeedOf(g5), zones.Get("guest:a", g5).Seed);
                // 各存各的：改 5 号不动 9 号；仓库是同一份
                zones.Change("guest:a", z => { z.Layout = "fort-five"; z.Materials[0] -= 2; return true; }, g5);
                Assert.Equal("fort-five", zones.Get("guest:a", g5).Layout); Assert.Equal("fort-nine", zones.Get("guest:a", g9).Layout);
                Assert.Equal(5, zones.Get("guest:a", g5).Materials[0]); Assert.Equal(5, zones.Get("guest:a", g9).Materials[0]);
                Assert.Null(zones.Spend("guest:a", new[] { 1, 0, 0 }, "fort-five", "fort-five-b", "", g5));
                Assert.Equal("fort-five-b", zones.Zone(g5).Layout); Assert.Equal("fort-nine", zones.Zone(g9).Layout); Assert.Equal(4, zones.Get("guest:a").Materials[0]);
                // 别人的产区：读不成自己的，也改不了
                Assert.Throws<InvalidOperationException>(() => zones.Get("guest:a", g12));
                Assert.Throws<InvalidOperationException>(() => zones.Change("guest:a", z => { z.Layout = "mine now"; return true; }, g12));
                Assert.Equal("guest:b", zones.Zone(g12).Owner); Assert.Null(zones.Zone(ColonyWorld.Of("Ganymede", 30)));
                // 没有产区的人存不了堡垒
                Assert.Throws<InvalidOperationException>(() => zones.Change("guest:c", z => { z.Layout = "nowhere"; return true; }));
            }
        }

        // TPL-R40“原来的产区数据都是用来测试的，直接删除即可”、TPL-R41 仓库和钱包也清掉：存档里还有 r404 以前的 zones 表，打开时产区、仓库、钱包、挂单都清掉；
        // 谁都不搬，所有人都还没有产区；只清这一次（再打开、再存进去的不会再被清）
        [Fact]
        public void OldTestSavesAreClearedOnceWhenOpened()
        {
            string path = TempFile("zones-clear.db");
            string built = Blueprints.Fort(MatchRuleSet.Create("pve-zone").Pve.Fort).ToText();
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
            {
                raw.Open();
                using (var c = raw.CreateCommand())
                {
                    // r404 以前的样子：一人一行的 zones，只记“归谁”的 colony_zones，仓库、钱包、挂单
                    c.CommandText = "CREATE TABLE zones (player TEXT PRIMARY KEY, landform TEXT NOT NULL, seed INTEGER NOT NULL, layout TEXT NOT NULL, materials TEXT NOT NULL, updated TEXT NOT NULL, health TEXT NOT NULL DEFAULT '', autorepair INTEGER NOT NULL DEFAULT 0, owed TEXT NOT NULL DEFAULT '');"
                        + "CREATE TABLE colony_zones (planet TEXT NOT NULL, number INTEGER NOT NULL, owner TEXT NOT NULL, since TEXT NOT NULL, PRIMARY KEY (planet, number));"
                        + "CREATE TABLE colony_slots (planet TEXT NOT NULL, number INTEGER NOT NULL, owner TEXT NOT NULL);"
                        + "CREATE TABLE warehouse (player TEXT NOT NULL, material TEXT NOT NULL, amount INTEGER NOT NULL, owed REAL NOT NULL DEFAULT 0, PRIMARY KEY (player, material));"
                        + "CREATE TABLE wallets (player TEXT PRIMARY KEY, coins INTEGER NOT NULL);"
                        + "CREATE TABLE orders (id INTEGER PRIMARY KEY AUTOINCREMENT, seller TEXT NOT NULL, material INTEGER NOT NULL, count INTEGER NOT NULL, price INTEGER NOT NULL, listed TEXT NOT NULL);"
                        + "INSERT INTO zones (player, landform, seed, layout, materials, updated) VALUES ('guest:a', 'plain', 7, $y, '', 't');"
                        + "INSERT INTO colony_zones VALUES ('Ganymede', 2, 'guest:b', 't');"
                        + "INSERT INTO warehouse VALUES ('guest:a', 'm0', 39, 0.25);"
                        + "INSERT INTO wallets VALUES ('guest:a', 1000);"
                        + "INSERT INTO orders (seller, material, count, price, listed) VALUES ('guest:a', 0, 5, 10, 't')";
                    c.Parameters.AddWithValue("$y", built);
                    c.ExecuteNonQuery();
                }
            }
            using (var zones = new EstateStore(path, new[] { "m0" }))
            {
                var a = zones.Get("guest:a");
                Assert.False(a.Slot.Valid); Assert.Equal(new[] { 0 }, a.Materials); Assert.Equal(new[] { 0f }, a.RepairOwed); Assert.Equal(0, a.Coins);
                Assert.Empty(zones.ColonyOwners()); Assert.Empty(zones.Book());
                zones.Claim(ColonyWorld.Of("Ganymede", 1), "guest:a", built); zones.AddMaterials("guest:a", new[] { 4 }); zones.AddCoins("guest:a", 3);
            }
            using (var zones = new EstateStore(path, new[] { "m0" }))   // 再打开一次：新存的都还在
            {
                var a = zones.Get("guest:a");
                Assert.Equal(ColonyWorld.Of("Ganymede", 1), a.Slot); Assert.Equal(built, a.Layout); Assert.Equal(new[] { 4 }, a.Materials); Assert.Equal(3, a.Coins);
            }
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
            {
                raw.Open();
                using (var c = raw.CreateCommand()) { c.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('zones', 'colony_slots', 'moved_zones')"; Assert.Equal(0L, (long)c.ExecuteScalar()); }
            }
        }

        // 仓库按“谁、哪种素材、多少”一行一行存（TPL-R19：“难道不应该用关系表吗？以后还有更多新素材”）：
        // 按名字认，游戏里加了新素材不用动已有的行；游戏里现在没有的名字留着不丢。
        [Fact]
        public void TheWarehouseIsStoredOneRowPerMaterialByName()
        {
            string path = TempFile("zones-warehouse.db");
            string[] eight = { "native-crest", "native-shell", "native-claw", "native-greave", "native-tail-scale", "native-tail", "native-hide", "native-core" };
            using (var zones = new EstateStore(path, eight))
            {
                zones.AddMaterials("guest:a", new[] { 50, 46, 50, 50, 50, 50, 39, 46 });
                zones.Change("guest:a", z => { z.RepairOwed[6] = 0.25f; return true; });
                var z = zones.Get("guest:a");
                Assert.Equal(new[] { 50, 46, 50, 50, 50, 50, 39, 46 }, z.Materials); Assert.Equal(0.25f, z.RepairOwed[6]);
                zones.AddMaterials("guest:a", new[] { 0, 0, 0, 0, 0, 0, 1, 0 });
                Assert.Equal(40, zones.Get("guest:a").Materials[6]);
            }
            // 游戏里多了一种新素材、顺序也变了：老的存货按名字各归各位，新的是 0
            string[] more = { "native-hide", "native-core", "native-heart", "native-crest", "native-shell", "native-claw", "native-greave", "native-tail-scale", "native-tail" };
            using (var zones = new EstateStore(path, more))
            {
                var z = zones.Get("guest:a");
                Assert.Equal(new[] { 40, 46, 0, 50, 46, 50, 50, 50, 50 }, z.Materials); Assert.Equal(0.25f, z.RepairOwed[0]);
                zones.AddMaterials("guest:a", new[] { 0, 0, 3, 0, 0, 0, 0, 0, 0 });
            }
            // 游戏里少了几种：没有的名字留在表里不丢，回来还在
            using (var zones = new EstateStore(path, new[] { "native-hide" })) { Assert.Equal(new[] { 40 }, zones.Get("guest:a").Materials); zones.AddMaterials("guest:a", new[] { 2 }); }
            using (var zones = new EstateStore(path, more)) Assert.Equal(new[] { 42, 46, 3, 50, 46, 50, 50, 50, 50 }, zones.Get("guest:a").Materials);
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
            {
                raw.Open();
                using (var c = raw.CreateCommand()) { c.CommandText = "SELECT COUNT(*) FROM warehouse WHERE player = 'guest:a'"; Assert.Equal(9L, (long)c.ExecuteScalar()); }
            }
            Assert.Throws<ArgumentException>(() => new EstateStore(TempFile("zones-bad.db"), new[] { "a", "a" }));
        }

        // 占领无主产区的那一局没有堡垒：对局结束（这里是运输船被打掉）时照样写得下这一局的记录。
        // r391 在 Unity 里看到：船被打掉的那一下服务器报错把房间关了——“堡垒还剩几成”是 0 除以 0，不是数，记录不收
        [Fact]
        public void AClaimMatchWithNoFortressEndsWithItsRecordWritten()
        {
            var zone = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(zone);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(zone); p.Party = 1;
            var rules = MatchRuleSet.Create(name, p);
            using (var store = new SqliteRecordStore(TempFile("claim.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 0);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                double now = 0;
                int a = host.Sim.JoinPlayer(-1, MatchRuleSet.UnitRifle);
                Assert.True(a >= 0);
                for (int k = 0; k < 5 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.MatchRunning);
                host.Sim.Damage(-1, -1, 0, host.Sim.PveShipEntity, rules.Weapons[MatchRuleSet.WeaponEnvironment], 100000f, 0, 0, -1);
                for (int k = 0; k < 2 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                rec.Flush();
                Assert.Equal(PvePhase.Lost, host.Sim.Phase);
                Assert.Equal(0, rec.Failed);
                Assert.Equal(1L, Count(store, "kind='pve.match' AND json_extract(data,'$.outcome')='Lost' AND json_extract(data,'$.fort_left_01')=0"));
            }
        }

        // 对局里当场建造净花掉的从这个人的仓库扣（TPL-R21）；负的是退给他的；仓库不够扣的扣到 0；自己存的堡垒只有自己取得到（TPL-R24）
        [Fact]
        public void BuildingSpentInAMatchComesOutOfThePlayersWarehouseAndOnlyTheirOwnFortressesCanBeUsed()
        {
            using (var zones = new EstateStore(TempFile("zones-build.db"), new[] { "m0", "m1", "m2" }))
            {
                zones.AddMaterials("guest:a", new[] { 10, 4, 0 });
                var before = zones.Get("guest:a").Materials;
                zones.TakeHome(new PveCarry { Player = "guest:a", Materials = new[] { 1, 0, 0 }, Coins = 0, Spent = new[] { 3, 9, -2 } });
                var after = zones.Get("guest:a").Materials;
                Assert.Equal(before[0] + 1 - 3, after[0]); Assert.Equal(Math.Max(0, before[1] - 9), after[1]); Assert.Equal(before[2] + 2, after[2]);
                zones.TakeHome(new PveCarry { Player = "guest:a", Materials = new[] { 0, 0, 0 }, Coins = 0 });   // 没有花的：不动
                Assert.Equal(after, zones.Get("guest:a").Materials);
            }
            using (var forts = new BlueprintStore(TempFile("forts-build.db"), "fortress"))
            {
                bool added; string text = Blueprints.PveFort(MatchRuleSet.Create("pve-zone").Pve.Fort).ToText();
                string id = Blueprint.Parse(text).ContentId();
                Assert.Null(forts.Add(id, "mine", "guest:a", text, DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Equal(text, forts.BlueprintOf(id, "guest:a"));
                Assert.Null(forts.BlueprintOf(id, "guest:b")); Assert.Null(forts.BlueprintOf(id, null)); Assert.Null(forts.BlueprintOf("0123456789abcdef", "guest:a"));
            }
        }

        // 载具和机器人留在产区上（5f-3，TPL-R17、R37、R41）：占领成功时连同占下来的那一座一起存；在自己产区开的 PvE 打完，不论输赢都换成这一局留下的；
        // 游历（没有开局时的那一座）不动它；别的产区各存各的；车位上该停的（TPL-R44）、展示位上的模特（TPL-R50）跟着存
        [Fact]
        public void KeptRobotsAndVehiclesAreStoredPerZone()
        {
            var g5 = ColonyWorld.Of("Ganymede", 5); var g6 = ColonyWorld.Of("Ganymede", 6);
            using (var zones = new EstateStore(TempFile("zones-keep.db"), new[] { "m0" }))
            {
                var k = zones.Kept(g5); Assert.Empty(k.Robots); Assert.Empty(k.Vehicles); Assert.Null(k.RobotShown);
                zones.Claim(g5, "guest:a", "fort-five", "", new ZoneKeeps { Robots = new[] { "robot-melee", "robot-ranged" }, Vehicles = new[] { "car-a" }, Shown = 0, RobotShown = "robot-ranged" });
                zones.Claim(g6, "guest:a");
                k = zones.Kept(g5);
                Assert.Equal(new[] { "robot-melee", "robot-ranged" }, k.Robots); Assert.Equal(new[] { "car-a" }, k.Vehicles); Assert.Equal(0, k.Shown); Assert.False(k.ShownByLandlord);   // 车位上停最后造的那台（TPL-R44）
                Assert.Equal("robot-ranged", k.RobotShown);   // 展示位上的模特（TPL-R50）
                k = zones.Kept(g6); Assert.Empty(k.Robots); Assert.Empty(k.Vehicles);
                var settled = new PveSettlement { DefendersWon = true, Landlord = new int[1], BuildingHealth = new float[0], LandlordRefund = new[] { 4 },
                    Kept = new ZoneKeeps { Robots = new[] { "robot-ranged" }, Vehicles = new[] { "car-b", "car-a" }, Shown = 1, ShownByLandlord = true, RobotShown = "robot-melee" } };
                zones.Settle("guest:a", null, new PveSettlement { Landlord = new int[1], BuildingHealth = new float[0] }, g5);   // 游历：不动
                Assert.Equal(2, zones.Kept(g5).Robots.Length);
                zones.Settle("guest:a", "fort-five", settled, g5);   // 在自己产区开的 PvE：换成这一局留下的
                k = zones.Kept(g5);
                Assert.Equal(new[] { "robot-ranged" }, k.Robots); Assert.Equal(new[] { "car-b", "car-a" }, k.Vehicles); Assert.Equal(1, k.Shown); Assert.True(k.ShownByLandlord);   // 地主最后开过的那台
                Assert.Equal("robot-melee", k.RobotShown);
                Assert.Equal(4, zones.Get("guest:a", g5).Materials[0]);   // 满 16 台时拆掉的上一局的车退的素材进主人的仓库（TPL-R47）
                zones.SetShown(g5, 0);   // 游历里地主开了第 1 台（TPL-R44）：车位上下次停它，留着的车不动
                k = zones.Kept(g5);
                Assert.Equal(new[] { "car-b", "car-a" }, k.Vehicles); Assert.Equal(0, k.Shown); Assert.True(k.ShownByLandlord); Assert.Equal("robot-melee", k.RobotShown);
                zones.SetShown(g5, 9);   // 没有这一台：不改
                Assert.Equal(0, zones.Kept(g5).Shown);
                settled.DefendersWon = false; settled.Kept = new ZoneKeeps(); settled.LandlordRefund = new int[1];
                zones.Settle("guest:a", "fort-five", settled, g5);   // 输了也换（全被打掉了就什么都不留）
                k = zones.Kept(g5); Assert.Empty(k.Robots); Assert.Empty(k.Vehicles); Assert.Equal(-1, k.Shown); Assert.Null(k.RobotShown);
                Assert.Empty(zones.Kept(g6).Robots);
            }
        }

        // TPL-R53：“编辑器里存的蓝图必须合规，不合规的可以保存但不能分享”——不合规的存得进去，存的人自己拿得到、用得了，别人拿不到；列表里标着
        [Fact]
        public void AnIncompleteBlueprintIsSavedButOnlyItsOwnerCanUseIt()
        {
            string path = TempFile("forts-incomplete.db");
            using (var forts = new BlueprintStore(path, "fortress"))
            {
                bool added;
                Assert.Null(forts.Add("00000000000000a1", "half", "guest:a", "half fort", DateTime.UtcNow, out added, false));
                Assert.Null(forts.Add("00000000000000a2", "whole", "guest:a", "whole fort", DateTime.UtcNow, out added));
                Assert.Null(forts.Blueprint("00000000000000a1"));                              // 分享出去的里没有它
                Assert.Equal("half fort", forts.BlueprintOf("00000000000000a1", "guest:a"));   // 存的人自己拿得到
                Assert.Equal("half fort", forts.Usable("00000000000000a1", "guest:a"));
                Assert.Null(forts.Usable("00000000000000a1", "guest:b"));                      // 别人拿不到
                Assert.Equal("whole fort", forts.Usable("00000000000000a2", "guest:b"));       // 合规的分享出去了
                var list = forts.ListOf("guest:a");
                Assert.False(list.Find(e => e.Id == "00000000000000a1").Complete); Assert.True(list.Find(e => e.Id == "00000000000000a2").Complete);
            }
            // 老库（没有 complete 这一列）：打开时补上，原来的都算合规的
            string old = TempFile("forts-old.db");
            using (var raw = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + old))
            {
                raw.Open();
                using (var c = raw.CreateCommand()) { c.CommandText = "CREATE TABLE vehicles (id TEXT PRIMARY KEY, name TEXT NOT NULL, owner TEXT NOT NULL, blueprint TEXT NOT NULL, uploaded TEXT NOT NULL); INSERT INTO vehicles VALUES ('00000000000000b1', 'my-fortress', 'guest:a', 'old fort', '2026-12-13T11:30:57.0000000Z')"; c.ExecuteNonQuery(); }
            }
            using (var forts = new BlueprintStore(old, "fortress")) Assert.Equal("old fort", forts.Blueprint("00000000000000b1"));
        }

        // TPL-R59“进局时冻结仓库”：一局押着的，别的对局押不上、局外动不了；放开以后才行。只有押着它的那一局放得开
        [Fact]
        public void AWarehouseHeldByOneMatchCannotBeUsedElsewhereUntilReleased()
        {
            object a = new object(), b = new object(); string who = "guest:locktest-" + Guid.NewGuid().ToString("N");
            Assert.False(WarehouseLocks.Held(who));
            Assert.True(WarehouseLocks.Hold(who, a)); Assert.True(WarehouseLocks.Hold(who, a));   // 同一局再进：照样带
            Assert.False(WarehouseLocks.Hold(who, b));                                             // 别的对局：带不进
            Assert.Throws<InvalidOperationException>(() => WarehouseLocks.CheckFree(who));       // 交易所卖、局外修建：不行
            WarehouseLocks.Release(who, b); Assert.True(WarehouseLocks.Held(who));                 // 不是押着它的那一局：放不开
            WarehouseLocks.Release(who, a); Assert.False(WarehouseLocks.Held(who));
            WarehouseLocks.CheckFree(who);
            Assert.True(WarehouseLocks.Hold(who, b));
            WarehouseLocks.Release(who, b);
        }
    }
}
