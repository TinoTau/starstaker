// 客户端手上的聊天（STN-R170；ChatLog）：标签换了留不留话、同一句来两次、漏掉的能不能补上、哪个标签亮没看过的点。
using System.Linq;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ChatLogTests
    {
        static ChatWords W(long id, string channel, string who = "Bob") { return new ChatWords { Id = id, Channel = channel, Nickname = who, Text = "t" + id }; }
        static ChatLog Three()
        {
            var log = new ChatLog();
            Assert.False(log.SetTabs(new[] { "world", "galaxy:Sol", "own:1" }, new[] { "", "", "闲聊" }));   // 头一回：不用重取
            return log;
        }
        static string Ids(ChatLog log, string key) { return string.Join(",", log.Find(key).Lines.Select(l => l.Id)); }

        [Fact]
        public void TheFirstTabIsOpenAndTheNamesAreTheServers()
        {
            var log = Three();
            Assert.Equal("world", log.Open);
            Assert.Equal("闲聊", log.Find("own:1").Name);
            Assert.Equal(1, log.OwnCount);   // 够不够再加入一个，数的是自建的
            Assert.True(ChatLog.IsParty("party:3")); Assert.False(ChatLog.IsParty("own:party:3")); Assert.True(ChatLog.IsGalaxy("galaxy:Sol")); Assert.False(ChatLog.IsOwn("world"));
        }

        [Fact]
        public void ALineComesOnceAndInOrder()
        {
            var log = Three();
            foreach (long id in new long[] { 3, 7, 5, 7, 3, 4 }) Assert.True(log.Add(W(id, "world"), true, "Ann"));
            Assert.Equal("3,4,5,7", Ids(log, "world"));
            Assert.Empty(log.Find("own:1").Lines);
            Assert.Equal(0, log.Fetched);   // 推来的不挪“取到了哪一句”
        }

        [Fact]
        public void OnlyTheLatestLinesAreKept()
        {
            var log = Three();
            for (int k = 1; k <= ChatLog.Keep + 2; k++) log.Add(W(k, "world"), true, "Ann");
            Assert.Equal(ChatLog.Keep, log.Find("world").Lines.Count);
            Assert.Equal(3, log.Find("world").Lines[0].Id);
        }

        [Fact]
        public void ALineForAnUnknownTabAsksForAReload() { Assert.False(Three().Add(W(1, "party:9"), true, "Ann")); }

        [Fact]
        public void ANewTabStartsTheFetchOverAndTheOthersKeepTheirLines()
        {
            var log = Three(); log.Add(W(4, "world"), true, "Ann"); log.Fetched = 4;
            Assert.True(log.SetTabs(new[] { "world", "galaxy:Sol", "party:2", "own:1" }, new[] { "", "", "", "闲聊" }));
            Assert.Equal(0, log.Fetched);
            Assert.Equal("4", Ids(log, "world"));
            Assert.Equal(new[] { "world", "galaxy:Sol", "party:2", "own:1" }, log.Tabs.Select(t => t.Key).ToArray());
            log.Fetched = 9;
            Assert.False(log.SetTabs(new[] { "world", "galaxy:Sol", "own:1" }, new[] { "", "", "闲聊" }));   // 少了一个：不用重取
            Assert.Equal(9, log.Fetched);
        }

        [Fact]
        public void LosingTheOpenTabGoesBackToTheFirst()
        {
            var log = Three(); log.Show("own:1"); Assert.Equal("own:1", log.Open);
            log.SetTabs(new[] { "world", "galaxy:Sol" }, new[] { "", "" });
            Assert.Equal("world", log.Open);
            log.Show("own:1"); Assert.Equal("world", log.Open);   // 没有的打不开
        }

        [Fact]
        public void UnreadIsForNewLinesOfOthersInATabNobodyLooksAt()
        {
            var log = Three(); log.Watch(true);
            log.Add(W(1, "world"), true, "Ann"); Assert.False(log.AnyUnread);              // 正看着
            log.Add(W(2, "own:1"), false, "Ann"); Assert.False(log.AnyUnread);             // 补进来的旧话
            log.Add(W(3, "own:1", "ann"), true, "Ann"); Assert.False(log.AnyUnread);       // 自己说的
            log.Add(W(4, "own:1"), true, "Ann"); Assert.True(log.Find("own:1").Unread);
            log.Show("own:1"); Assert.False(log.AnyUnread);                                // 打开就算看过
            log.Watch(false);
            log.Add(W(5, "own:1"), true, "Ann"); Assert.True(log.Find("own:1").Unread);    // 收起来时，开着的那个也亮
            log.Show("own:1"); Assert.True(log.Find("own:1").Unread);
            log.Watch(true); Assert.False(log.AnyUnread);
        }

        [Fact]
        public void TheLatestLineMayBeInAnyTab()
        {
            var log = Three(); Assert.Null(log.Latest());
            log.Add(W(5, "galaxy:Sol"), true, "Ann"); log.Add(W(3, "world"), true, "Ann"); log.Add(W(4, "own:1"), true, "Ann"); log.Add(W(2, "galaxy:Sol"), true, "Ann");
            Assert.Equal(5, log.Latest().Id);
            log.Add(W(6, "own:1"), true, "Ann"); Assert.Equal(6, log.Latest().Id);
        }

        [Fact]
        public void BlockingSomeoneTakesTheirLinesAwayAndClearForgetsAll()
        {
            var log = Three(); log.Add(W(1, "world"), true, "Ann"); log.Add(W(2, "world", "Cat"), true, "Ann"); log.Add(W(3, "own:1", "BOB"), true, "Ann");
            log.Drop("bob");
            Assert.Equal("2", Ids(log, "world")); Assert.Equal("", Ids(log, "own:1"));
            log.Fetched = 5; log.Clear();
            Assert.Empty(log.Tabs); Assert.Equal("", log.Open); Assert.Equal(0, log.Fetched);
        }
    }
}
