// 谁在线（server/StarStaker.Telemetry/Presence.cs；STN-R63、R160）：连着对局或者隔几秒来问一次都算在线；
// 换房间断的那一下不算下线也不算上线；没连着对局的人，提示先替他收着。
using System;
using System.Linq;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        static string[] Changes(Presence p) { return p.TakeChanges().Select(c => c.Key + (c.Value ? ":on" : ":off")).ToArray(); }
        static DateTime Sec(double s) { return T0 + TimeSpan.FromSeconds(s); }

        [Fact]
        public void SwitchingRoomsIsNeitherGoingOfflineNorComingOnline()
        {
            var p = new Presence();
            Assert.False(p.Online("a")); Assert.False(p.Reachable("a")); Assert.False(p.Online(null)); Assert.False(p.Reachable(null));
            p.Connected("a");
            Assert.True(p.Online("a")); Assert.Equal(new[] { "a:on" }, Changes(p));
            p.Connected("a"); Assert.Empty(Changes(p));   // 已经在线：不再说一遍
            // 断开又连上（换房间）：中间收得到提示，但不算在线；好友那边什么都不说
            p.Disconnected("a", Sec(0));
            Assert.False(p.Online("a")); Assert.True(p.Reachable("a"));
            p.Sweep(Sec(19)); Assert.Empty(Changes(p)); Assert.True(p.Reachable("a"));
            p.Connected("a"); Assert.Empty(Changes(p));
            p.Sweep(Sec(100)); Assert.Empty(Changes(p)); Assert.True(p.Online("a"));
            // 断开满 20 秒没回来：下线；之后再连是上线
            p.Disconnected("a", Sec(100));
            p.Sweep(Sec(100 + Presence.OfflineGrace.TotalSeconds - 1)); Assert.Empty(Changes(p));
            p.Sweep(Sec(100 + Presence.OfflineGrace.TotalSeconds)); Assert.Equal(new[] { "a:off" }, Changes(p));
            Assert.False(p.Reachable("a"));
            p.Sweep(Sec(200)); Assert.Empty(Changes(p));   // 只说一次
            p.Connected("a"); Assert.Equal(new[] { "a:on" }, Changes(p));
            p.Disconnected("b", Sec(200)); p.Sweep(Sec(300)); Assert.Empty(Changes(p));   // 本来就没连着的人断开：没有这回事
        }

        [Fact]
        public void APlayerWithoutAMatchConnectionIsOnlineWhileTheyKeepAsking()
        {
            var p = new Presence();
            // 没连着对局、来问了一次：上线；在哪照他说的（不认得的词当 away）
            p.Ping("a", "space", Sec(0));
            Assert.True(p.Online("a")); Assert.Equal("space", p.AwayWhere("a")); Assert.Equal(new[] { "a:on" }, Changes(p));
            p.Ping("a", "the moon", Sec(5)); Assert.Equal("away", p.AwayWhere("a")); Assert.Empty(Changes(p));
            Assert.Null(p.AwayWhere("b")); Assert.Null(p.AwayWhere(null));
            // 一直问着就一直在线；超过 15 秒没问：不算在线了，再过 20 秒才算下线
            p.Sweep(Sec(5 + Presence.AwayGrace.TotalSeconds)); Assert.True(p.Online("a"));
            p.Sweep(Sec(6 + Presence.AwayGrace.TotalSeconds)); Assert.False(p.Online("a")); Assert.True(p.Reachable("a")); Assert.Null(p.AwayWhere("a")); Assert.Empty(Changes(p));
            p.Sweep(Sec(6 + Presence.AwayGrace.TotalSeconds + Presence.OfflineGrace.TotalSeconds)); Assert.Equal(new[] { "a:off" }, Changes(p));
            // 从空间站去宇宙：连接断了，几秒后开始问——好友那边什么都不说，一直问着就不下线
            p.Connected("a"); Changes(p);
            p.Disconnected("a", Sec(100)); p.Ping("a", "space", Sec(103)); p.Ping("a", "space", Sec(115));
            p.Sweep(Sec(125)); Assert.Empty(Changes(p)); Assert.True(p.Online("a"));
            // 从宇宙回空间站：连上了，不再是“没连着”；之后断开照常算
            p.Connected("a"); Assert.Null(p.AwayWhere("a")); Assert.Empty(Changes(p));
            p.Sweep(Sec(200)); Assert.True(p.Online("a")); Assert.Empty(Changes(p));
            // 连着的时候也来问过（刚要离开）：断开那一下还在问，不算不在线
            p.Ping("a", "leisure", Sec(200)); p.Disconnected("a", Sec(201));
            Assert.True(p.Online("a")); Assert.Equal("leisure", p.AwayWhere("a"));
            p.Sweep(Sec(210)); Assert.Empty(Changes(p));
            p.Ping("a", "leisure", Sec(215)); p.Sweep(Sec(225)); Assert.Empty(Changes(p)); Assert.True(p.Online("a"));   // 断开已经过了 20 秒，一直问着：没下线
            // 连着对局的人以前来问过、后来不问了：照样在线，不会被算成下线
            p.Connected("a"); p.Ping("a", "space", Sec(300));
            p.Sweep(Sec(320)); Assert.Null(p.AwayWhere("a")); p.Sweep(Sec(350));
            Assert.Empty(Changes(p)); Assert.True(p.Online("a"));
        }

        [Fact]
        public void NoticesForAPlayerWithoutAMatchConnectionAreHeldUntilTheyAsk()
        {
            var p = new Presence();
            Assert.False(p.Hold("a", 6, "x", Sec(0)));   // 不在线的人：不收
            Assert.Empty(p.TakeHeld("a", Sec(0)));
            p.Ping("a", "space", Sec(0));
            Assert.True(p.Hold("a", 6, "x", Sec(1))); Assert.True(p.Hold("a", 10, null, Sec(2)));
            var first = p.TakeHeld("a", Sec(3));
            Assert.Equal(new[] { "6:x", "10:" }, first.Select(h => h.Key + ":" + h.Value).ToArray()); Assert.Equal("", first[1].Value);   // 没说是谁的：空字，不是 null
            Assert.Empty(p.TakeHeld("a", Sec(3)));   // 取走就没了
            // 留 60 秒；最多 16 条，多了丢最早的
            p.Ping("a", "space", Sec(50)); Assert.True(p.Hold("a", 6, "old", Sec(3))); Assert.True(p.Hold("a", 7, "new", Sec(40)));
            Assert.Equal(new[] { "7:new" }, p.TakeHeld("a", Sec(3 + Presence.HeldLife.TotalSeconds)).Select(h => h.Key + ":" + h.Value).ToArray());
            for (int k = 0; k < Presence.HeldMax + 2; k++) p.Hold("a", 6, "n" + k, Sec(50));
            var kept = p.TakeHeld("a", Sec(51));
            Assert.Equal(Presence.HeldMax, kept.Count); Assert.Equal("n2", kept[0].Value); Assert.Equal("n" + (Presence.HeldMax + 1), kept[kept.Count - 1].Value);
            // 刚断开还没算下线的人也收（换房间的那一下）；下线了，收着的丢掉
            var q = new Presence();
            q.Connected("b"); q.Disconnected("b", Sec(0));
            Assert.True(q.Hold("b", 6, "x", Sec(1)));
            q.Sweep(Sec(Presence.OfflineGrace.TotalSeconds));
            Assert.False(q.Reachable("b")); q.Connected("b");
            Assert.Empty(q.TakeHeld("b", Sec(21)));
            // 过期的在清理时丢掉，没过期的留着
            q.Disconnected("b", Sec(30)); q.Ping("b", "level", Sec(31));
            q.Hold("b", 6, "stale", Sec(31)); q.Ping("b", "level", Sec(80)); q.Hold("b", 7, "fresh", Sec(80));
            q.Sweep(Sec(31 + Presence.HeldLife.TotalSeconds));
            Assert.Equal(new[] { "7:fresh" }, q.TakeHeld("b", Sec(31 + Presence.HeldLife.TotalSeconds)).Select(h => h.Key + ":" + h.Value).ToArray());
        }

        [Fact]
        public void AnAccountIsFoundByNicknameWhateverTheCase()
        {
            using (var a = new AccountStore(TempFile("n.db")))
            {
                long wang = NewPlayer(a, "wang");
                Assert.Equal(wang, a.ByNickname("WANG").Id); Assert.Equal(a.Info(wang).Identity, a.ByNickname("wang").Identity);
                Assert.Null(a.ByNickname("nobody")); Assert.Null(a.ByNickname("")); Assert.Null(a.ByNickname(null));
            }
        }
    }
}
