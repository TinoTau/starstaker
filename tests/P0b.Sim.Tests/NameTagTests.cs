// 玩家头顶的昵称（TPL-R177）：服务器按登录给的昵称（SetSessionName）发给在场所有人（SNames）；后进来的人也拿到；有人走了表里就没有他；没登录的（代打）不在表里。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class NameTagTests
    {
        sealed class Pipe : IOutbox { public ClientCore Core = new ClientCore(); public void Send(byte[] data, int len) { Core.OnMessage(data, len, 0); } }

        [Fact]
        public void EveryoneInTheRoomGetsTheNicknamesOfThePlayersThere()
        {
            var host = new ArenaHost(MatchRuleSet.Create(StationLayout.Name), 0);
            var buf = new byte[4096]; double now = 0;
            var a = new Pipe(); int ia = host.Connect(a);
            host.SetSessionName(ia, "地主小王");
            host.Receive(ia, buf, a.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a"), now);
            now += 33; host.Tick(now);
            int ea = host.GetSession(ia).Entity;
            Assert.Equal("地主小王", a.Core.NameOf(ea));   // 自己也拿到（俯视、第三人称画自己的）

            var b = new Pipe(); int ib = host.Connect(b);   // 后进来的、没登录的（代打、测试）
            host.Receive(ib, buf, b.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "b"), now);
            now += 33; host.Tick(now);
            int eb = host.GetSession(ib).Entity;
            Assert.Equal("地主小王", b.Core.NameOf(ea));
            Assert.Null(a.Core.NameOf(eb)); Assert.Single(b.Core.Names);

            host.Disconnect(ia);
            now += 33; host.Tick(now);
            Assert.Null(b.Core.NameOf(ea));   // 走了：表里没有他
        }

        /// <summary>聊天（STN-R170）：服务器放给一条连接的话，下一个 tick 只发给它，次序不变，长句也装得下；连接走了就不发。</summary>
        [Fact]
        public void AChatLineGoesToThatConnectionOnly()
        {
            var host = new ArenaHost(MatchRuleSet.Create(StationLayout.Name), 0);
            var buf = new byte[4096]; double now = 0;
            var a = new Pipe(); int ia = host.Connect(a); var b = new Pipe(); int ib = host.Connect(b);
            host.Receive(ia, buf, a.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a"), now);
            host.Receive(ib, buf, b.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "b"), now);
            now += 33; host.Tick(now);
            string text = new string('字', 120);
            host.Chat(ia, new ChatWords { Id = 7, Channel = "world", Nickname = "地主小李", Text = text }); host.Chat(ia, new ChatWords { Id = 8, Channel = "own:3", Nickname = "b", Text = "2\uFFFC\uFFFC", Items = new[] { "weapon:sword:1-1-0", "material:native-hide" } });
            now += 33; host.Tick(now); now += 33; host.Tick(now);
            Assert.Equal(2, a.Core.Chats.Count); Assert.Empty(b.Core.Chats);
            var c = a.Core.Chats[0]; Assert.Equal(7, c.Id); Assert.Equal("world", c.Channel); Assert.Equal("地主小李", c.Nickname); Assert.Equal(text, c.Text);
            Assert.Empty(c.Items); Assert.Equal("own:3", a.Core.Chats[1].Channel); Assert.Equal(new[] { "weapon:sword:1-1-0", "material:native-hide" }, a.Core.Chats[1].Items);
            host.Chat(ib, c); host.Disconnect(ib); host.Chat(ib, c); now += 33; host.Tick(now);
            Assert.Empty(b.Core.Chats);
        }

        /// <summary>好友的提示（STN-R63）：服务器放给一条连接的提示，下一个 tick 只发给它；客户端记下种类和说的是谁。还有他此刻站在空间站哪一间。</summary>
        [Fact]
        public void AFriendNoticeGoesToThatConnectionOnly()
        {
            var host = new ArenaHost(MatchRuleSet.Create(StationLayout.Name), 0);
            var buf = new byte[4096]; double now = 0;
            var a = new Pipe(); int ia = host.Connect(a); var b = new Pipe(); int ib = host.Connect(b);
            host.Receive(ia, buf, a.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a"), now);
            host.Receive(ib, buf, b.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "b"), now);
            now += 33; host.Tick(now);
            host.Notice(ia, Proto.NoticeOnline, "地主小李");
            Assert.Empty(a.Core.Notices);   // 下一个 tick 才发
            now += 33; host.Tick(now);
            Assert.Single(a.Core.Notices);
            Assert.Equal(Proto.NoticeOnline, a.Core.Notices[0].Key); Assert.Equal("地主小李", a.Core.Notices[0].Value);
            Assert.Empty(b.Core.Notices);
            now += 33; host.Tick(now);
            Assert.Single(a.Core.Notices);   // 只发一次
            Vec2 at; int ring, k;
            Assert.True(host.PlaceOf(ia, out at));
            Assert.True(StationLayout.RoomAt(at, out ring, out k));   // 进空间站就站在某一间里
            Assert.False(host.PlaceOf(999, out at));
        }
    }
}
