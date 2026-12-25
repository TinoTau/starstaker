// 聊天（STN-R170，规矩在 server/StarStaker.Telemetry/Chat.cs）：自建频道的进、退、三个上限、同名；说话的收拾、长度、限速、留最近几句；
// 屏蔽的人的话不给看；重开以后还在（小队的除外）；屏蔽名单取法。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        static readonly string[] Nobody = new string[0];
        static ChatChannel[] Ch(params string[] keys) { return keys.Select(k => new ChatChannel { Key = k }).ToArray(); }
        static string[] Heard(ChatStore s, string key, long after = 0) { return s.Lines(Ch(key), after, Nobody).Select(l => l.Nickname + ":" + l.Text).ToArray(); }
        static void WithChat(Action<ChatStore, Func<ChatStore>> body)
        {
            string path = Path.Combine(Path.GetTempPath(), "chat-" + Guid.NewGuid().ToString("N") + ".db"); ChatStore s = new ChatStore(path);
            try { body(s, () => { s.Dispose(); return s = new ChatStore(path); }); }
            finally { s.Dispose(); Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(path); }
        }

        [Fact]
        public void ANameOpensAChannelAndTheSameNameJoinsItUpToThreeEach()
        {
            WithChat((s, reopen) =>
            {
                string a, b, other;
                Assert.Null(s.Join("ann", "Miners", out a)); Assert.Null(s.Join("bob", "MINERS", out b)); Assert.Equal(a, b);
                Assert.Equal(new[] { "ann", "bob" }, s.MembersOf(a).OrderBy(x => x)); Assert.Equal("Miners", s.OwnOf("bob").Single().Name);
                Assert.Null(s.Join("ann", "miners", out b)); Assert.Equal(a, b); Assert.Single(s.OwnOf("ann"));   // 已经在里面：不多一个
                Assert.Null(s.Join("ann", "挖矿队", out other)); Assert.NotEqual(a, other); Assert.Null(s.Join("ann", "third", out other));
                Assert.Equal(new[] { "Miners", "挖矿队", "third" }, s.OwnOf("ann").Select(c => c.Name));
                Assert.Contains("already in 3", s.Join("ann", "fourth", out other)); Assert.Null(other); Assert.Null(s.Join("ann", "THIRD", out other));   // 满了也还能“进”已经在的
                Assert.Null(s.Join("bob", "fourth", out other)); Assert.Equal(new[] { "bob" }, s.MembersOf(other));   // 没建成的不留空频道
                Assert.Null(s.Leave("ann", a)); Assert.Equal(new[] { "挖矿队", "third" }, s.OwnOf("ann").Select(c => c.Name)); Assert.Null(s.Join("ann", "fourth", out other));
                foreach (string bad in new[] { null, "", "x", "a b", "1234567890123", "a-b" }) Assert.Contains("a channel name", s.Join("cat", bad, out other));
                Assert.Contains("not in that channel", s.Leave("ann", a)); Assert.Contains("not in that channel", s.Leave("ann", "world")); Assert.Contains("not in that channel", s.Leave("ann", "own:x"));
                for (int k = 1; k < ChatStore.MembersMax; k++) Assert.Null(s.Join("p" + k, "Miners", out b));
                Assert.Contains("full", s.Join("late", "Miners", out b));
            });
        }

        [Fact]
        public void TheLastOneOutTakesTheChannelAndItsWordsWithThem()
        {
            WithChat((s, reopen) =>
            {
                string a, again;
                s.Join("ann", "Miners", out a); s.Join("bob", "Miners", out a);
                Assert.Null(s.Say("ann", "Ann", a, "hello", T0)); Assert.Contains("not in that channel", s.Say("cat", "Cat", a, "hi", T0)); Assert.Contains("not in that channel", s.Say("cat", "Cat", "own:999", "hi", T0));
                Assert.Null(s.Leave("ann", a)); Assert.Equal(new[] { "Ann:hello" }, Heard(s, a)); Assert.Contains("not in that channel", s.Say("ann", "Ann", a, "still?", T0));
                Assert.Null(s.Leave("bob", a)); Assert.Empty(Heard(s, a));
                Assert.Null(s.Join("cat", "miners", out again)); Assert.NotEqual(a, again); Assert.Equal("miners", s.OwnOf("cat").Single().Name);   // 同名再建是新的一个
            });
        }

        [Fact]
        public void WordsAreTidiedCappedAndSlowedDown()
        {
            WithChat((s, reopen) =>
            {
                Assert.Equal("a b c", ChatStore.Clean("  a \n\t b\u0007c  ")); Assert.Equal("", ChatStore.Clean(null));
                Assert.Contains("nothing to say", s.Say("ann", "Ann", "world", " \n ", T0));
                Assert.Contains("at most 120", s.Say("ann", "Ann", "world", new string('字', 121), T0)); Assert.Null(s.Say("ann", "Ann", "world", new string('字', 120), T0));
                // 世界频道 10 秒 3 句；别的频道一起算 5 句；别人不受影响；过了 10 秒又能说
                Assert.Null(s.Say("ann", "Ann", "world", "2", T0)); Assert.Null(s.Say("ann", "Ann", "world", "3", T0));
                Assert.Contains("too fast", s.Say("ann", "Ann", "world", "4", T0)); Assert.Null(s.Say("bob", "Bob", "world", "me", T0));
                Assert.Null(s.Say("ann", "Ann", "galaxy:Sol", "4", T0)); Assert.Null(s.Say("ann", "Ann", "party:1", "5", T0)); Assert.Contains("too fast", s.Say("ann", "Ann", "party:1", "6", T0));
                Assert.Contains("too fast", s.Say("ann", "Ann", "party:1", "6", T0 + ChatStore.BurstTime - TimeSpan.FromSeconds(1)));
                Assert.Null(s.Say("ann", "Ann", "world", "later", T0 + ChatStore.BurstTime));
                // 各频道各是各的
                Assert.Equal(new[] { "Ann:4" }, Heard(s, "galaxy:Sol")); Assert.Equal(new[] { "Ann:5" }, Heard(s, "party:1")); Assert.Equal("Ann:later", Heard(s, "world").Last());
            });
        }

        [Fact]
        public void OnlyTheLatestHundredStayAndNewOnesAreAskedForByNumber()
        {
            WithChat((s, reopen) =>
            {
                Assert.Equal(0, s.LastId);
                for (int k = 0; k < 130; k++) Assert.Null(s.Say("p", "P", "world", "w" + k, T0 + TimeSpan.FromSeconds(4 * k)));
                Assert.Null(s.Say("g", "G", "galaxy:Sol", "g", T0));   // 别的频道说得少的不受影响
                var w = Heard(s, "world"); Assert.Equal(100, w.Length); Assert.Equal("P:w30", w[0]); Assert.Equal("P:w129", w[99]);
                Assert.InRange(s.After(0, 1000).Count, 101, 104);   // 库里也真的删了（刚说的几句先留着数限速）
                var both = s.Lines(Ch("world", "galaxy:Sol"), 0, Nobody); Assert.Equal(101, both.Count); Assert.Equal("g", both[100].Text);   // 混在一起按先后
                long last = s.LastId; Assert.Equal(both[100].Id, last); Assert.Empty(s.After(last, 10));
                Assert.Null(s.Say("q", "Q", "world", "new", T0)); Assert.Equal(new[] { "Q:new" }, Heard(s, "world", last)); Assert.Equal("new", s.After(last, 10).Single().Text);
                Assert.Equal(2, s.After(0, 2).Count); Assert.Empty(Heard(s, "world", s.LastId));
                // 一下子很多人说：库里先都留着（限速要数），给出去的仍是最近 100 句
                for (int k = 0; k < 105; k++) Assert.Null(s.Say("m" + k, "M", "galaxy:Sol", "m" + k, T0 + TimeSpan.FromHours(1)));
                Assert.Equal(100, Heard(s, "galaxy:Sol").Length); Assert.Equal("M:m104", Heard(s, "galaxy:Sol").Last());
                // 屏蔽了的人说的不给看
                Assert.DoesNotContain(s.Lines(Ch("world"), 0, new[] { "p" }), l => l.From == "p"); Assert.Single(s.Lines(Ch("world"), 0, new[] { "p" }));
            });
        }

        [Fact]
        public void TheBlockListsAreReadFromBothSides()
        {
            using (var a = new AccountStore(TempFile("cb.db")))
            {
                long ann = NewPlayer(a, "ann"), bob = NewPlayer(a, "bob"), cat = NewPlayer(a, "cat"); string A = a.Info(ann).Identity, B = a.Info(bob).Identity, C = a.Info(cat).Identity;
                Assert.Empty(a.BlockersOf(B)); Assert.Empty(a.BlockedBy(A));
                Assert.Null(a.BlockPlayer(ann, "bob", true)); Assert.Null(a.BlockPlayer(cat, "bob", true)); Assert.Null(a.BlockPlayer(ann, "cat", true));
                Assert.True(a.BlockersOf(B).SetEquals(new[] { A, C })); Assert.True(a.BlockedBy(A).SetEquals(new[] { B, C })); Assert.Empty(a.BlockersOf(A)); Assert.Empty(a.BlockedBy(B));
            }
        }

        /// <summary>话里夹着的物品（STN-R171.3）：几个记号就要几件，最多 10 件（STN-R176）；重开以后还在；r654 建的库（没有那一列）也打得开。</summary>
        [Fact]
        public void ItemsGoWithTheMessageAndAnOldFileGetsTheColumn()
        {
            string path = Path.Combine(Path.GetTempPath(), "chat-" + Guid.NewGuid().ToString("N") + ".db");
            try
            {
                using (var db = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + path))
                {
                    db.Open(); var c = db.CreateCommand();
                    c.CommandText = "CREATE TABLE lines (id INTEGER PRIMARY KEY AUTOINCREMENT, channel TEXT NOT NULL, who TEXT NOT NULL, nickname TEXT NOT NULL, text TEXT NOT NULL, at INTEGER NOT NULL); INSERT INTO lines (channel, who, nickname, text, at) VALUES ('world', 'old', 'Old', 'before', 1)";
                    c.ExecuteNonQuery();
                }
                using (var s = new ChatStore(path))
                {
                    Assert.Empty(s.Lines(Ch("world"), 0, Nobody).Single().Items);
                    Assert.Null(s.Say("ann", "Ann", "world", "sell \uFFFC for \uFFFC", T0, "weapon:sword:1-1-0", "material:native-hide"));
                    Assert.Contains("do not match", s.Say("ann", "Ann", "world", "\uFFFC", T0)); Assert.Contains("do not match", s.Say("ann", "Ann", "world", "none", T0, "a"));
                    string[] ten = "a b c d e f g h i j".Split(' ');
                    Assert.Contains("at most 10", s.Say("ann", "Ann", "world", new string('\uFFFC', 11), T0, ten.Append("k").ToArray())); Assert.Null(s.Say("ann", "Ann", "world", new string('\uFFFC', 10), T0, ten));
                }
                using (var s = new ChatStore(path))
                    Assert.Equal(new[] { "", "weapon:sword:1-1-0 material:native-hide", "a b c d e f g h i j" }, s.Lines(Ch("world"), 0, Nobody).Select(l => string.Join(" ", l.Items)));
            }
            finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(path); }
        }

        [Fact]
        public void ChannelsAndWordsSurviveARestartButNotTheParties()
        {
            WithChat((s, reopen) =>
            {
                string a; s.Join("ann", "Miners", out a);
                s.Say("ann", "Ann", a, "own", T0); s.Say("ann", "Ann", "world", "all", T0); s.Say("ann", "Ann", "party:1", "secret", T0); long last = s.LastId;
                s = reopen();
                Assert.Equal(new[] { "Ann:own" }, Heard(s, a)); Assert.Equal(new[] { "Ann:all" }, Heard(s, "world")); Assert.Empty(Heard(s, "party:1")); Assert.Equal(a, s.OwnOf("ann").Single().Key);
                Assert.Equal(T0, s.Lines(Ch("world"), 0, Nobody).Single().AtUtc);
                Assert.Null(s.Say("bob", "Bob", "world", "again", T0)); Assert.True(s.LastId > last);   // 编号不倒退：客户端按编号要新的
            });
        }
    }
}
