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

        [Fact]
        public void ASquadMatchLeavesItsOutcomeTheShipCurvesAndARecordPerPlayerAndTheNextMatchIsRecordedSeparately()
        {
            // 船很脆、结束后 3 秒再来一局：几十秒里打完不止一局
            var rules = MatchRuleSet.Create("squad-4v4", new MatchParams { Seed = 3, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Units.transport-ship.MaxShield=1500", "Squad.RematchAfterSec=3" } });
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 8);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0) { ShipSampleSec = 5f };
                host.Tap = mr;
                double now = 0;
                for (int k = 0; k < 600 * rules.TickHz && host.Rematches < 2; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Rematches >= 2, "two squad matches did not finish in ten minutes");
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(2L, Count(store, "kind='squad.match'"));
                Assert.Equal(2L, Count(store, "kind='squad.match' AND json_extract(data,'$.reason')='ShipDestroyed' AND json_extract(data,'$.seconds')>0 AND json_extract(data,'$.winner') IN (0,1)"));
                // 输的一方的船是 0，赢的一方的船还在
                Assert.Equal(2L, Count(store, "kind='squad.match' AND ((json_extract(data,'$.winner')=0 AND json_extract(data,'$.ship_left_01_1')=0 AND json_extract(data,'$.ship_left_01_0')>0) OR (json_extract(data,'$.winner')=1 AND json_extract(data,'$.ship_left_01_0')=0 AND json_extract(data,'$.ship_left_01_1')>0))"));
                Assert.True(Count(store, "kind='squad.ship_health' AND json_extract(data,'$.side')=0") >= 2);
                Assert.Equal(Count(store, "kind='squad.ship_health' AND json_extract(data,'$.side')=0"), Count(store, "kind='squad.ship_health' AND json_extract(data,'$.side')=1"));
                // 每局 8 名玩家各一条，赢的 4 条
                Assert.Equal(16L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='squad'"));
                Assert.Equal(8L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='squad' AND json_extract(data,'$.won')=1"));
                // 两局是两个对局编号
                Assert.Equal(2L, (long)store.Scalar("SELECT COUNT(DISTINCT match_id) FROM records WHERE kind='squad.match'"));
            }
        }

        [Fact]
        public void ADualShipMatchRecordsRobotLossesAndTheItemsEarnedFromThem()
        {
            // 4 分钟就进决战：机器人全部报废，然后全灭一方
            var rules = MatchRuleSet.Create("dualship-4v4", new MatchParams { Seed = 5, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.ShowdownAtSec=240", "Squad.RematchAfterSec=0" } });
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 8);
                var mr = new MatchRecorder(host, rec, "test-build", "default", entity => 0);
                host.Tap = mr;
                double now = 0;
                for (int k = 0; k < 1500 * rules.TickHz && !host.Sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended, "the dual-ship match did not finish in 25 minutes");
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(1L, Count(store, "kind='squad.match'"));
                // 双方都投过运兵舱、都损失过机器人（进决战时在场的全部报废也算损失）
                Assert.Equal(1L, Count(store, "kind='squad.match' AND json_extract(data,'$.robots_lost_0')>0 AND json_extract(data,'$.robots_lost_1')>0"));
                Assert.Equal(1L, Count(store, "kind='squad.match' AND json_extract(data,'$.items_earned_0')<=json_extract(data,'$.robots_lost_1') AND json_extract(data,'$.items_earned_1')<=json_extract(data,'$.robots_lost_0')"));
                Assert.Equal(8L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='dualship'"));
                Assert.Equal(1L, (long)store.Scalar("SELECT COUNT(*) FROM records WHERE kind='squad.match' AND rule_set='dualship-4v4'"));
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

        [Fact]
        public void AccountsKeepNoPlainPasswordAndOnlyTheRightPasswordLogsIn()
        {
            string path = TempFile("a.db");
            var now = DateTime.UtcNow;
            using (var a = new AccountStore(path))
            {
                long id, id2;
                Assert.Null(a.Register("Landlord_1", "correct horse battery", out id));
                Assert.True(id > 0);
                Assert.Contains("taken", a.Register("landlord_1", "another password", out id2));      // 名字不分大小写
                Assert.Contains("3 to 24", a.Register("ab", "long enough password", out id2));
                Assert.Contains("letters, digits", a.Register("bad name!", "long enough password", out id2));
                Assert.Contains("8 to 128", a.Register("someone", "short", out id2));
                Assert.Null(a.Login("Landlord_1", "wrong password", now));
                Assert.Null(a.Login("nobody", "correct horse battery", now));
                string token = a.Login("Landlord_1", "correct horse battery", now);
                Assert.NotNull(token);
                Assert.Equal(id, a.AccountOf(token, now));
                Assert.Equal(0, a.AccountOf(token, now + AccountStore.TokenLife + TimeSpan.FromSeconds(1)));   // 令牌过期
                Assert.Equal(0, a.AccountOf("not-a-token", now));
                // 同一来源一分钟里的尝试次数有上限
                for (int k = 0; k < AccountStore.AttemptsPerMinute; k++) Assert.True(a.Allow("1.2.3.4", now));
                Assert.False(a.Allow("1.2.3.4", now));
                Assert.True(a.Allow("5.6.7.8", now));
                Assert.True(a.Allow("1.2.3.4", now + TimeSpan.FromSeconds(61)));
            }
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            // 库文件里找不到密码原文
            byte[] file = File.ReadAllBytes(path);
            Assert.True(Encoding.UTF8.GetString(file).IndexOf("correct horse battery", StringComparison.Ordinal) < 0);
        }
    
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
                Assert.Null(store.Like(id, "guest:a"));
                Assert.Equal("you already liked this level", store.Like(id, "guest:a"));
                Assert.Null(store.Like(id, "guest:c"));
                Assert.Equal("there is no such level", store.Like("00000000000000bb", "guest:a"));
                store.AddPlay("00000000000000bb");                                                // 没有的关：不记
                var e = store.List()[0];
                Assert.Equal(3, e.Plays); Assert.Equal(5, e.Clears); Assert.Equal(2, e.Likes);
                Assert.Equal(8.25, e.BestSec, 3); Assert.Equal("guest:c", e.BestWho);
            }
            using (var store = new LevelStore(file))                                             // 重启之后还在；只有上传者能删，数据一起删
            {
                Assert.Equal(2, store.List()[0].Likes);
                Assert.Equal("only the player who uploaded a level can delete it", store.Delete(id, "guest:a"));
                Assert.Null(store.Delete(id, "guest:author"));
                Assert.Empty(store.List());
                Assert.Equal("there is no such level", store.Delete(id, "guest:author"));
                bool added;
                Assert.Null(store.Add(id, "speedy", "side", "guest:author", "level", "proof", now, out added));   // 再传一次：数据从零开始
                var e = store.List()[0];
                Assert.Equal(0, e.Plays); Assert.Equal(0, e.Clears); Assert.Equal(0, e.Likes); Assert.True(e.BestSec < 0);
            }
        }
    
        // STN-R51：殖民星球上哪个产区（星球 + 编号，TPL-R06）归谁——没有主人是 null；占下来以后归他；已经有主人的不换主人；一个人可以有好几个
        [Fact]
        public void ColonySlotsBelongToWhoeverTookThemFirst()
        {
            using (var zones = new EstateStore(TempFile("zones-colony.db"), 3))
            {
                Assert.Null(zones.ColonyOwner("Ganymede", 5));
                zones.SetColonyOwner("Ganymede", 5, "guest:a"); zones.SetColonyOwner("Ganymede", 9, "guest:a"); zones.SetColonyOwner("Ganymede", 12, "guest:b");
                zones.SetColonyOwner("Enceladus", 5, "guest:b");   // 另一颗星球上的同一个编号是另一个产区
                Assert.Equal("guest:a", zones.ColonyOwner("Ganymede", 5)); Assert.Equal("guest:b", zones.ColonyOwner("Ganymede", 12)); Assert.Equal("guest:b", zones.ColonyOwner("Enceladus", 5));
                Assert.Throws<InvalidOperationException>(() => zones.SetColonyOwner("Ganymede", 5, "guest:b"));
                Assert.Equal("guest:a", zones.ColonyOwner("Ganymede", 5));
                var all = zones.ColonyOwners();
                Assert.Equal(4, all.Count); Assert.Equal("Enceladus", all[0].Planet); Assert.Equal(5, all[1].Number); Assert.Equal("guest:a", all[2].Owner);
            }
        }
    }
}
