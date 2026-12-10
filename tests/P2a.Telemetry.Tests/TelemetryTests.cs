using System;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public class TelemetryTests
    {
        sealed class Sink : IOutbox { public void Send(byte[] data, int len) { } }
        static string TempFile(string name) { string dir = Path.Combine(Path.GetTempPath(), "starstaker-tel-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); return Path.Combine(dir, name); }
        static long Count(SqliteRecordStore s, string where) { return (long)s.Scalar("SELECT COUNT(*) FROM records WHERE " + where); }

        [Fact]
        public void RecordsThatDoNotMatchTheSchemaAreRefusedWithAReason()
        {
            Assert.Null(Schema.Check(new Record("activity.zone").Set("landform", "Canyon").Set("seconds", 120.5).Set("falls", 2), Schema.Source.Client));
            Assert.Contains("unknown record kind", Schema.Check(new Record("no.such.kind"), Schema.Source.Client));
            Assert.Contains("no field 'gold'", Schema.Check(new Record("activity.zone").Set("gold", 5), Schema.Source.Client));
            Assert.Contains("written by the server", Schema.Check(new Record("pve.match").Set("civ", 1), Schema.Source.Client)); // 客户端不能冒充服务器的记录
            Assert.Contains("neither a number", Schema.Check(new Record("scene").Set("scene", new object()), Schema.Source.Client));
            Assert.Contains("finite", Schema.Check(new Record("scene").Set("seconds", double.NaN), Schema.Source.Client));
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                Assert.Throws<ArgumentException>(() => rec.Add(new RecordContext(), new Record("no.such.kind"), Schema.Source.Server));
                rec.Enabled = false;                                 // “同意后才收集”的开关关着：什么都不记
                rec.Add(new RecordContext(), new Record("scene").Set("scene", "bar").Set("seconds", 3), Schema.Source.Client);
                rec.Flush();
                Assert.Equal(0L, Count(store, "1=1"));
            }
        }

        [Fact]
        public void APveMatchLeavesASummaryThatCarriesTheParametersItRanWith()
        {
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 2; p.Party = 1; p.Seed = 7;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=30", "Pve.HeavyEntryDist=70", "Pve.Animals.FirstSec=2" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 1);                  // 小队 1 人：真人入场即开战，随后补进一个机器人队友
                var mr = new MatchRecorder(host, rec, "test-build", "group-a", entity => 1000 + entity) { BossSampleSec = 5f };
                host.Tap = mr;
                double now = 0;
                var buf = new byte[64];
                int id = host.Connect(new Sink());
                host.Receive(id, buf, new ClientCore().WriteHello(buf, rules.Pve.Defenders, MatchRuleSet.UnitRifle, Proto.TierNone, "p", 0), now);
                Assert.True(host.GetSession(id).Entity >= 0);
                for (int k = 0; k < 45 * rules.TickHz && !host.Sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(1L, Count(store, "kind='pve.match'"));
                // 公共字段：参数版本、覆盖表原文、分组、协议、同一局的编号
                string tid = MatchRecorder.TuningId(rules);
                Assert.Equal(1L, Count(store, "kind='pve.match' AND tuning_id='" + tid + "' AND tuning LIKE '%Pve.MatchSec=40%' AND grp='group-a' AND game_version='test-build' AND protocol=" + Proto.Version + " AND rule_set='pve-zone' AND schema=" + Schema.Version));
                Assert.Equal(1L, (long)store.Scalar("SELECT COUNT(DISTINCT match_id) FROM records"));
                Assert.NotEqual(tid, MatchRecorder.TuningId(MatchRuleSet.Create("pve-zone")));   // 参数不同，版本不同
                // 汇总的内容与模拟一致
                Assert.Equal(host.Sim.Phase.ToString(), (string)store.Scalar("SELECT json_extract(data,'$.outcome') FROM records WHERE kind='pve.match'"));
                Assert.Equal((long)host.Sim.NativeKills, (long)store.Scalar("SELECT json_extract(data,'$.monsters_killed') FROM records WHERE kind='pve.match'"));
                Assert.Equal(2L, (long)store.Scalar("SELECT json_extract(data,'$.civ') FROM records WHERE kind='pve.match'"));
                Assert.InRange((double)store.Scalar("SELECT json_extract(data,'$.boss_spawn_s') FROM records WHERE kind='pve.match'"), 9.5, 10.5);
                // 每名玩家一条，带账号；首领的血量曲线有若干个点
                Assert.Equal(2L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='pve' AND account >= 1000"));
                Assert.True(Count(store, "kind='pve.boss_health'") >= 2);
                Assert.True(Count(store, "kind='animal'") + (long)store.Scalar("SELECT COALESCE(json_extract(data,'$.animals_appeared'),0) FROM records WHERE kind='pve.match'") >= 1);
                // 清理：只删早于界限的
                Assert.Equal(0, store.Purge(DateTime.UtcNow.AddDays(-1)));
                Assert.True(store.Purge(DateTime.UtcNow.AddDays(1)) > 0);
                Assert.Equal(0L, Count(store, "1=1"));
            }
        }

        [Fact]
        public void AMatchRecordsWhatEachPlayerWoreAndWhatTheirSetEffectsDid()
        {
            // EQP-26：词条与套装效果的表现进数据收集。一名玩家穿一身三角雷 4+2，开局就扔一颗分裂雷
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=10", "Pve.Animals.FirstSec=1000" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            const string worn = "helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;gloves:B:regen4:mine-A;legs:B:chargecount4:mine-A;shoes:C:speed3:mine-B;weapon:rifle:1-1-0;sec:mine";
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 1);
                var mr = new MatchRecorder(host, rec, "test-build", "group-a", entity => 1000 + entity);
                host.Tap = mr;
                double now = 0;
                var buf = new byte[64];
                var client = new ClientCore();
                int id = host.Connect(new Sink());
                host.Receive(id, buf, client.WriteHello(buf, rules.Pve.Defenders, MatchRuleSet.UnitRifle, Proto.TierNone, "p", 0), now);
                int me = host.GetSession(id).Entity;
                host.Sim.Wear(me, Loadout.Parse(worn));
                host.Sim.SubmitInput(me, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), 1, 0, -1f);
                for (int k = 0; k < 45 * rules.TickHz && !host.Sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                string mine = "kind='match.loadout' AND account=" + (1000 + me);
                Assert.Equal(1L, Count(store, mine));
                Assert.Equal(worn, (string)store.Scalar("SELECT json_extract(data,'$.loadout') FROM records WHERE " + mine));
                Assert.Equal(1L, Count(store, mine + " AND json_extract(data,'$.secondary')='mine' AND json_extract(data,'$.set_a')=4 AND json_extract(data,'$.set_b')=2"
                    + " AND json_extract(data,'$.attr_speed')=5 AND json_extract(data,'$.attr_shield')=7 AND json_extract(data,'$.attr_regen')=5 AND json_extract(data,'$.attr_charge_count')=4 AND json_extract(data,'$.attr_flight')=0"
                    + " AND json_extract(data,'$.rog_range')>=1 AND json_extract(data,'$.secondary_uses')>=1 AND json_extract(data,'$.mode')='pve'"));
                // 身上生效的三个效果各一条；分裂的 special 是子雷数，并写明它数的是什么
                Assert.Equal(3L, Count(store, "kind='match.set_effect' AND account=" + (1000 + me)));
                Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-A4' AND json_extract(data,'$.uses')>=1 AND json_extract(data,'$.special')>=6 AND json_extract(data,'$.measure')='child mines spawned'"));
                Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-A2'")); Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-B2'"));
                // 没有穿具体装备的玩家（补进来的机器人队友）也有一条，loadout 为空
                Assert.True(Count(store, "kind='match.loadout' AND json_extract(data,'$.loadout')=''") >= 1);
            }
        }

        [Fact]
        public void APvpPlayerWhoLeavesMidRoundStillGetsThatRoundsRecord()
        {
            // 中途离开的人（自己退出，或连续两回合第一名在回合结束时被请出场，ARE-29 至 31）当场写下这一回合的记录。
            // 以前记录是回合结束时只给还在场的人写，被请出场的那个人——恰好是打得最好的——这一回合的数据就丢了
            var p = MatchRuleSet.Create("public-arena").Params;
            p.RoundSec = 20f; p.Seed = 3;
            var rules = MatchRuleSet.Create("public-arena", p);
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
        public void PvpRoundsLeaveOneRecordPerRoundAndPerPlayer()
        {
            var p = MatchRuleSet.Create("public-arena").Params;
            p.RoundSec = 10f; p.Seed = 3;
            var rules = MatchRuleSet.Create("public-arena", p);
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
    }
}
