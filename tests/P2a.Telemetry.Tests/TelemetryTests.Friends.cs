// 好友（STN-R63，归档 V0.27.5 STN-R63）：要对方同意、请求 7 天作废、互相发请求就成、一方删两边没、上限、备注只自己看、屏蔽。
using System;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        static long NewPlayer(AccountStore a, string nick)
        {
            string tok;
            Assert.Null(a.Start(nick, null, "src-" + nick, T0, out tok));
            return a.Lookup(tok, T0).Id;
        }

        [Fact]
        public void FriendsNeedTheOtherSideToSayYesAndARequestLastsSevenDays()
        {
            using (var a = new AccountStore(TempFile("f.db")))
            {
                long wang = NewPlayer(a, "wang"), li = NewPlayer(a, "li"), zhao = NewPlayer(a, "zhao");
                long other; bool acc;
                Assert.Contains("no player", a.RequestFriend(wang, "nobody", T0, out other, out acc));
                Assert.Contains("that is you", a.RequestFriend(wang, "WANG", T0, out other, out acc));
                Assert.Null(a.RequestFriend(wang, "li", T0, out other, out acc));
                Assert.Equal(li, other); Assert.False(acc);
                // 发了还不是好友：两边各看到一条请求
                Assert.Empty(a.Friends(wang, T0).Friends);
                Assert.Equal(new[] { "li" }, a.Friends(wang, T0).Outgoing.ToArray());
                Assert.Equal(new[] { "wang" }, a.Friends(li, T0).Incoming.ToArray());
                // 李同意：成了，两边名单上都有，请求没了
                Assert.Null(a.AcceptFriend(li, "wang", T0, out other));
                Assert.Equal(wang, other);
                Assert.Equal("li", a.Friends(wang, T0).Friends[0].Nickname);
                Assert.Equal("wang", a.Friends(li, T0).Friends[0].Nickname);
                Assert.Empty(a.Friends(li, T0).Incoming);
                Assert.Contains("already friends", a.RequestFriend(li, "wang", T0, out other, out acc));
                // 按存家当用的键问是不是好友（地主的产区里好友也能建，STN-R72.1）：两边都是；和第三个人不是；不是账号的不是
                Assert.True(a.AreFriends(a.Info(wang).Identity, a.Info(li).Identity)); Assert.True(a.AreFriends(a.Info(li).Identity, a.Info(wang).Identity));
                Assert.False(a.AreFriends(a.Info(wang).Identity, a.Info(zhao).Identity)); Assert.False(a.AreFriends(a.Info(wang).Identity, "guest:nobody"));
                // 没人发过请求不能同意；请求 7 天没回作废
                Assert.Contains("has not sent", a.AcceptFriend(zhao, "wang", T0, out other));
                Assert.Null(a.RequestFriend(zhao, "wang", T0, out other, out acc));
                Assert.Contains("has not sent", a.AcceptFriend(wang, "zhao", T0 + AccountStore.RequestLife, out other));
                Assert.Empty(a.Friends(wang, T0 + AccountStore.RequestLife).Incoming);
                // 互相发请求：后发的那一下就是同意
                Assert.Null(a.RequestFriend(zhao, "wang", T0, out other, out acc)); Assert.False(acc);
                Assert.Null(a.RequestFriend(wang, "zhao", T0, out other, out acc)); Assert.True(acc); Assert.Equal(zhao, other);
                Assert.Equal(2, a.Friends(wang, T0).Friends.Count);
                // 一方删，两边都不是好友
                Assert.Null(a.RemoveFriend(li, "wang"));
                Assert.Single(a.Friends(wang, T0).Friends);
                Assert.Empty(a.Friends(li, T0).Friends);
                Assert.Contains("not your friend", a.RemoveFriend(li, "wang"));
                // 拒绝、撤回都是把请求删掉
                Assert.Null(a.RequestFriend(li, "wang", T0, out other, out acc));
                Assert.Null(a.DropFriendRequest(wang, "li"));
                Assert.Empty(a.Friends(li, T0).Outgoing);
            }
        }

        [Fact]
        public void ANoteIsYoursAloneAndTheListHasACap()
        {
            using (var a = new AccountStore(TempFile("f.db")))
            {
                long wang = NewPlayer(a, "wang"), li = NewPlayer(a, "li"); long other; bool acc;
                Assert.Null(a.RequestFriend(wang, "li", T0, out other, out acc)); Assert.Null(a.AcceptFriend(li, "wang", T0, out other));
                Assert.Null(a.NoteFriend(wang, "li", "  矿区的邻居 "));
                Assert.Equal("矿区的邻居", a.Friends(wang, T0).Friends[0].Note);
                Assert.Equal("", a.Friends(li, T0).Friends[0].Note);   // 他那边看不到
                Assert.Contains("at most", a.NoteFriend(wang, "li", new string('x', AccountStore.NoteMax + 1)));
                // 上限：满了发不出去，对方满了也加不上
                long full = NewPlayer(a, "full"), zhao = NewPlayer(a, "zhao");
                Assert.Null(a.RequestFriend(full, "zhao", T0, out other, out acc));   // 满之前发出去的请求
                for (int i = 0; i < AccountStore.FriendMax; i++)
                {
                    string n = "p" + i; long id = NewPlayerAt(a, n, i);
                    Assert.Null(a.RequestFriend(full, n, T0, out other, out acc)); Assert.Null(a.AcceptFriend(id, "full", T0, out other));
                }
                Assert.Contains("is full", a.RequestFriend(full, "wang", T0, out other, out acc));
                Assert.Null(a.RequestFriend(wang, "full", T0, out other, out acc));
                Assert.Contains("your friend list is full", a.AcceptFriend(full, "wang", T0, out other));
                Assert.Contains("that player's friend list is full", a.AcceptFriend(zhao, "full", T0, out other));
            }
        }
        /// <summary>同一个来源一天只能起 5 个名字（TPL-R174）：测试里每个人换一个来源。</summary>
        static long NewPlayerAt(AccountStore a, string nick, int i) { string tok; Assert.Null(a.Start(nick, null, "src" + i, T0, out tok)); return a.Lookup(tok, T0).Id; }

        [Fact]
        public void EachPlayerMarksOneBestZone()
        {
            string path = TempFile("f.db");
            using (var a = new AccountStore(path))
            {
                long wang = NewPlayer(a, "wang"), li = NewPlayer(a, "li");
                Assert.Null(a.BestZone(wang));
                a.SetBestZone(wang, "Ganymede:3"); a.SetBestZone(wang, "Ganymede:7");   // 再标一个：换掉
                Assert.Equal("Ganymede:7", a.BestZone(wang));
                Assert.Null(a.BestZone(li));
            }
            using (var a = new AccountStore(path))
            {
                long wang = 0; foreach (var id in new long[] { 1, 2 }) if (a.Info(id).Nickname == "wang") wang = id;
                Assert.Equal("Ganymede:7", a.BestZone(wang));   // 存在库里
                a.SetBestZone(wang, "");
                Assert.Null(a.BestZone(wang));
            }
        }

        [Fact]
        public void BlockingStopsRequestsAndEndsAFriendship()
        {
            // 按存家当用的键问谁屏蔽了谁（被屏蔽的人发不了面对面交易，STN-R72 先定第 7 条）：只有屏蔽的那个方向是；不是账号的不是
            using (var s = new AccountStore(TempFile("blk-id.db")))
            {
                long wang = NewPlayer(s, "wang"), li = NewPlayer(s, "li");
                Assert.False(s.Blocks(s.Info(wang).Identity, s.Info(li).Identity));
                Assert.Null(s.BlockPlayer(wang, "li", true));
                Assert.True(s.Blocks(s.Info(wang).Identity, s.Info(li).Identity)); Assert.False(s.Blocks(s.Info(li).Identity, s.Info(wang).Identity));
                Assert.False(s.Blocks(s.Info(wang).Identity, "guest:nobody"));
            }
            using (var a = new AccountStore(TempFile("f.db")))
            {
                long wang = NewPlayer(a, "wang"), li = NewPlayer(a, "li"); long other; bool acc;
                Assert.Null(a.RequestFriend(wang, "li", T0, out other, out acc)); Assert.Null(a.AcceptFriend(li, "wang", T0, out other));
                Assert.Null(a.BlockPlayer(wang, "li", true));
                Assert.Empty(a.Friends(wang, T0).Friends); Assert.Empty(a.Friends(li, T0).Friends);   // 原来是好友：删掉
                Assert.Equal(new[] { "li" }, a.Friends(wang, T0).Blocked.ToArray());
                Assert.Contains("cannot send", a.RequestFriend(li, "wang", T0, out other, out acc));   // 被屏蔽的人发不了，也不告诉他被屏蔽
                Assert.Contains("unblock first", a.RequestFriend(wang, "li", T0, out other, out acc));
                // 屏蔽时对方发来的请求作废
                long zhao = NewPlayer(a, "zhao");
                Assert.Null(a.RequestFriend(zhao, "wang", T0, out other, out acc));
                Assert.Null(a.BlockPlayer(wang, "zhao", true));
                Assert.Empty(a.Friends(wang, T0).Incoming);
                // 取消屏蔽：又能发了
                Assert.Null(a.BlockPlayer(wang, "li", false));
                Assert.Null(a.RequestFriend(li, "wang", T0, out other, out acc));
            }
        }
    }
}
