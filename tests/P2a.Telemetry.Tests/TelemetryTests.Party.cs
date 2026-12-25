// 队伍（STN-R159、R160，照魔兽世界；规矩在 server/StarStaker.Telemetry/Parties.cs）：
// 接受的那一下成立、邀请的人是队长、最多 4 人；谁能被邀请；拒绝和过期；请出、移交、队长自动交接、剩一个人解散；掉线留队。
using System;
using System.Collections.Generic;
using System.Linq;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        sealed class PartyWorld
        {
            public readonly HashSet<string> Offline = new HashSet<string>(), Blocks = new HashSet<string>();   // Blocks："a>b" 是 a 屏蔽了 b
            public readonly Parties P;
            public PartyWorld() { P = new Parties((a, b) => Blocks.Contains(a + ">" + b), who => !Offline.Contains(who)); }
            /// <summary>攒下的事，写成“给谁:什么:说的谁”。</summary>
            public string[] News() { return P.TakeNews().Select(e => e.To + ":" + e.What + ":" + e.About).ToArray(); }
            public string Members(string who) { var m = P.MembersOf(who); return m == null ? null : string.Join(",", m); }
            /// <summary>from 邀请、to 接受。</summary>
            public void Join(string from, string to) { Assert.Null(P.InvitePlayer(from, to, T0)); Assert.Null(P.Answer(to, true, T0)); }
        }

        [Fact]
        public void APartyFormsWhenTheInvitationIsAcceptedAndHoldsFour()
        {
            var w = new PartyWorld();
            Assert.Null(w.P.InvitePlayer("a", "b", T0));
            Assert.Equal(new[] { "b:Invited:a" }, w.News());
            // 发了还没有队伍：b 手上有一份邀请，a 那边记着发给了谁
            Assert.Null(w.Members("a")); Assert.Equal(0, w.P.PartyCount);
            Assert.Equal("a", w.P.ViewOf("b", T0).InviteFrom); Assert.Equal(Parties.InviteLife.TotalSeconds, w.P.ViewOf("b", T0).InviteLeftSec);
            Assert.Equal(new[] { "b" }, w.P.ViewOf("a", T0).Outgoing.ToArray());
            // b 接受：队伍成立，邀请的人是队长，两个人都知道
            Assert.Null(w.P.Answer("b", true, T0));
            Assert.Equal("a,b", w.Members("a")); Assert.Equal("a,b", w.Members("b")); Assert.Equal("a", w.P.LeaderOf("b")); Assert.Equal(1, w.P.PartyCount);
            Assert.Equal(new[] { "a:Joined:b", "b:Joined:b" }, w.News());
            Assert.Null(w.P.ViewOf("b", T0).InviteFrom); Assert.Empty(w.P.ViewOf("a", T0).Outgoing);
            Assert.Equal("a", w.P.ViewOf("b", T0).Leader); Assert.Equal(new[] { "a", "b" }, w.P.ViewOf("b", T0).Members.ToArray());
            // 最多 4 人：三个人时同时请了两个，先接受的进，后接受的进不来；满了不能再请
            w.Join("a", "c");
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); Assert.Null(w.P.InvitePlayer("a", "e", T0));
            Assert.Equal(new[] { "d", "e" }, w.P.ViewOf("b", T0).Outgoing.ToArray());   // 队友也看得到队伍请了谁
            Assert.Null(w.P.Answer("d", true, T0));
            Assert.Equal("a,b,c,d", w.Members("d"));   // 按进队先后
            Assert.Contains("party is full", w.P.Answer("e", true, T0));
            Assert.Null(w.Members("e"));
            Assert.Contains("your party is full", w.P.InvitePlayer("a", "f", T0));
        }

        [Fact]
        public void WhoCanInviteAndWhoCanBeInvited()
        {
            var w = new PartyWorld();
            Assert.Contains("that is you", w.P.InvitePlayer("a", "a", T0));
            // 屏蔽：被对方屏蔽的只看到“发不了”；自己屏蔽了对方的要先取消
            w.Blocks.Add("b>a");
            Assert.Equal("you cannot invite that player", w.P.InvitePlayer("a", "b", T0));
            Assert.Contains("you blocked", w.P.InvitePlayer("b", "a", T0));
            w.Blocks.Clear();
            // 不在线的请不了
            w.Offline.Add("b");
            Assert.Contains("not online", w.P.InvitePlayer("a", "b", T0));
            w.Offline.Clear();
            Assert.Empty(w.News());
            // 手上有一份邀请的人：同一个人不用再发，别人要等他答完
            Assert.Null(w.P.InvitePlayer("a", "b", T0));
            Assert.Contains("already invited", w.P.InvitePlayer("a", "b", T0));
            Assert.Contains("answering another invitation", w.P.InvitePlayer("c", "b", T0));
            Assert.Null(w.P.Answer("b", true, T0));
            // 已经有队伍的请不了（PVE-63）；自己队里的另说一句
            Assert.Contains("already in a party", w.P.InvitePlayer("c", "b", T0));
            Assert.Contains("already in your party", w.P.InvitePlayer("a", "b", T0));
            // 只有队长能请人
            Assert.Contains("only the party leader", w.P.InvitePlayer("b", "c", T0));
            Assert.Null(w.P.InvitePlayer("a", "c", T0));
            // 有队伍的人接受不了别人的邀请（先退队）——这种邀请本来就发不出来，直接答也不行
            Assert.Contains("no invitation", w.P.Answer("b", true, T0));
        }

        [Fact]
        public void AnInvitationCanBeDeclinedAndLapsesAfterAMinute()
        {
            var w = new PartyWorld();
            Assert.Null(w.P.InvitePlayer("a", "b", T0)); w.News();
            Assert.Null(w.P.Answer("b", false, T0));
            Assert.Equal(new[] { "a:Declined:b" }, w.News());
            Assert.Null(w.Members("a")); Assert.Null(w.P.ViewOf("b", T0).InviteFrom);
            Assert.Contains("no invitation", w.P.Answer("b", true, T0));
            // 差一点到期还能接；到期就不能了，两边都告诉；之后别人可以再请他
            Assert.Null(w.P.InvitePlayer("a", "b", T0)); w.News();
            var late = T0 + Parties.InviteLife;
            Assert.Equal("a", w.P.ViewOf("b", late - TimeSpan.FromSeconds(1)).InviteFrom);
            w.P.Expire(late - TimeSpan.FromSeconds(1)); Assert.Empty(w.News());
            Assert.Contains("no invitation", w.P.Answer("b", true, late));
            Assert.Null(w.P.ViewOf("b", late).InviteFrom); Assert.Empty(w.P.ViewOf("a", late).Outgoing);
            w.P.Expire(late);
            Assert.Equal(new[] { "b:Withdrawn:a", "a:Expired:b" }, w.News());
            Assert.Null(w.P.InvitePlayer("c", "b", late));
            // 过了期还没来得及收走的那一份，被新的邀请顶掉时照样告诉原来的人
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); w.News();
            Assert.Null(w.P.InvitePlayer("c", "d", late));
            Assert.Equal(new[] { "d:Withdrawn:a", "a:Expired:d", "d:Invited:c" }, w.News());
        }

        [Fact]
        public void InvitationsFollowTheInvitersParty()
        {
            var w = new PartyWorld();
            // 没有队伍时请了两个人：头一个接受时队伍成立，第二个接受进的是同一支
            Assert.Null(w.P.InvitePlayer("a", "b", T0)); Assert.Null(w.P.InvitePlayer("a", "c", T0));
            Assert.Null(w.P.Answer("b", true, T0)); Assert.Null(w.P.Answer("c", true, T0));
            Assert.Equal("a,b,c", w.Members("c")); Assert.Equal(1, w.P.PartyCount);
            // 队长移交以后，原来发出去的邀请还算数（请的是进这支队伍）
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); Assert.Null(w.P.Promote("a", "b")); w.News();
            Assert.Null(w.P.Answer("d", true, T0));
            Assert.Equal("a,b,c,d", w.Members("d")); Assert.Equal("b", w.P.LeaderOf("d"));

            // 请了别人以后自己进了别人的队：发出去的那份作废，对方知道
            w = new PartyWorld();
            Assert.Null(w.P.InvitePlayer("a", "b", T0)); Assert.Null(w.P.InvitePlayer("x", "a", T0)); w.News();
            Assert.Null(w.P.Answer("a", true, T0));
            Assert.Equal(new[] { "b:Withdrawn:a", "x:Joined:a", "a:Joined:a" }, w.News());
            Assert.Contains("no invitation", w.P.Answer("b", true, T0));
            Assert.Equal("x,a", w.Members("a"));

            // 手上有别人的邀请，自己请的人先接受了：自己成了队长，手上那份不算了，发的人知道
            w = new PartyWorld();
            Assert.Null(w.P.InvitePlayer("x", "a", T0)); Assert.Null(w.P.InvitePlayer("a", "b", T0)); w.News();
            Assert.Null(w.P.Answer("b", true, T0));
            Assert.Equal(new[] { "a:Withdrawn:x", "x:Expired:a", "a:Joined:b", "b:Joined:b" }, w.News());
            Assert.Contains("no invitation", w.P.Answer("a", true, T0));
            Assert.Equal("a,b", w.Members("a"));

            // 队长请了人以后退队：那份邀请作废
            w = new PartyWorld();
            w.Join("a", "b"); w.Join("a", "c");
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); w.News();
            Assert.Null(w.P.Leave("a"));
            Assert.Equal(new[] { "d:Withdrawn:a", "b:Left:a", "c:Left:a", "b:Leader:b", "c:Leader:b" }, w.News());
            Assert.Contains("no invitation", w.P.Answer("d", true, T0));

            // 请了人、交出队长以后被请出去：他发的那份也作废（不然对方一接受，会和已经不在队里的人另成一队）
            w = new PartyWorld();
            w.Join("a", "b"); w.Join("a", "c");
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); Assert.Null(w.P.Promote("a", "b")); w.News();
            Assert.Null(w.P.Kick("b", "a"));
            Assert.Equal(new[] { "d:Withdrawn:a", "a:Kicked:a", "b:Kicked:a", "c:Kicked:a" }, w.News());
            Assert.Contains("no invitation", w.P.Answer("d", true, T0));
            Assert.Null(w.Members("a")); Assert.Equal(1, w.P.PartyCount);
        }

        [Fact]
        public void TheLeaderRemovesAndHandsOverAndAPartyOfOneDisbands()
        {
            var w = new PartyWorld();
            w.Join("a", "b"); w.Join("a", "c"); w.News();
            // 请出：只有队长；不能请出自己；请出不在队里的
            Assert.Contains("only the party leader", w.P.Kick("b", "c"));
            Assert.Contains("leave the party instead", w.P.Kick("a", "a"));
            Assert.Contains("not in your party", w.P.Kick("a", "z"));
            Assert.Contains("not in a party", w.P.Kick("z", "a"));
            Assert.Null(w.P.Kick("a", "c"));
            Assert.Equal(new[] { "c:Kicked:c", "a:Kicked:c", "b:Kicked:c" }, w.News());
            Assert.Null(w.Members("c")); Assert.Equal("a,b", w.Members("a"));
            // 移交：只有队长；交了以后原队长不能再请人，新队长能
            Assert.Contains("only the party leader", w.P.Promote("b", "a"));
            Assert.Contains("already the leader", w.P.Promote("a", "a"));
            Assert.Contains("not in your party", w.P.Promote("a", "c"));
            Assert.Null(w.P.Promote("a", "b"));
            Assert.Equal(new[] { "a:Leader:b", "b:Leader:b" }, w.News());
            Assert.Equal("b", w.P.LeaderOf("a")); Assert.Equal("a,b", w.Members("a"));   // 先后不变
            Assert.Contains("only the party leader", w.P.InvitePlayer("a", "c", T0));
            w.Join("b", "c"); w.News();
            // 队长退队：交给最早进队的人
            Assert.Null(w.P.Leave("b"));
            Assert.Equal(new[] { "a:Left:b", "c:Left:b", "a:Leader:a", "c:Leader:a" }, w.News());
            Assert.Equal("a", w.P.LeaderOf("c")); Assert.Null(w.Members("b"));
            // 队员退队不换队长；只剩一个人：解散，发出去的邀请一并作废
            Assert.Null(w.P.InvitePlayer("a", "d", T0)); w.News();
            Assert.Null(w.P.Leave("c"));
            Assert.Equal(new[] { "a:Left:c", "d:Withdrawn:a", "a:Disbanded:" }, w.News());
            Assert.Null(w.Members("a")); Assert.Equal(0, w.P.PartyCount);
            Assert.Contains("no invitation", w.P.Answer("d", true, T0));
            Assert.Contains("not in a party", w.P.Leave("a"));
            // 请出以后只剩队长一个人：也解散
            w.Join("a", "b"); w.News();
            Assert.Null(w.P.Kick("a", "b"));
            Assert.Equal(new[] { "b:Kicked:b", "a:Kicked:b", "a:Disbanded:" }, w.News());
            Assert.Equal(0, w.P.PartyCount);
        }

        [Fact]
        public void MembersWhoGoOfflineStayAndAPartyNobodyComesBackToIsPutAway()
        {
            var w = new PartyWorld();
            w.Join("a", "b"); w.News();
            // 掉线的人留在队里；队长掉线也不换队长
            w.Offline.Add("a");
            w.P.Expire(T0 + TimeSpan.FromMinutes(20));
            Assert.Equal("a,b", w.Members("b")); Assert.Equal("a", w.P.LeaderOf("b"));
            // 全队都不在线：从最后有人在线那一刻算，满 EmptyLife 才收掉
            w.Offline.Add("b");
            var gone = T0 + TimeSpan.FromMinutes(20) + Parties.EmptyLife;
            w.P.Expire(gone - TimeSpan.FromSeconds(1));
            Assert.Equal("a,b", w.Members("a"));
            w.P.Expire(gone);
            Assert.Null(w.Members("a")); Assert.Null(w.Members("b")); Assert.Equal(0, w.P.PartyCount);
            Assert.Empty(w.News());   // 没人在线，不用告诉谁
            // 有人回来过就重新算
            w.Offline.Clear(); w.Join("a", "b"); w.News();
            w.Offline.Add("a"); w.Offline.Add("b");
            w.P.Expire(T0 + Parties.EmptyLife - TimeSpan.FromSeconds(1));
            w.Offline.Remove("b"); w.P.Expire(T0 + Parties.EmptyLife); w.Offline.Add("b");
            w.P.Expire(T0 + Parties.EmptyLife + Parties.EmptyLife - TimeSpan.FromSeconds(1));
            Assert.Equal("a,b", w.Members("a"));
        }
    }
}
