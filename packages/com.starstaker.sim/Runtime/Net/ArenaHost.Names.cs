// 在场玩家的昵称（TPL-R177“游戏里应该在玩家角色头顶显示昵称，三种视角都需要”）：服务器按登录给每条连接一个昵称（SetSessionName），
// 这里把“实体编号 → 昵称”整张表发给所有人（SNames，可靠通道）；有人进出、换了实体时重发。表很小（一局最多几十个人），不做增量。
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        string namesSent = "";   // 上一次发出去的那张表（拼成一段文字，用来比有没有变）
        readonly List<KeyValuePair<int, string>> namesNow = new List<KeyValuePair<int, string>>();

        /// <summary>此刻在场、有昵称的人（按实体编号排）；返回拼成的一段文字。</summary>
        string CollectNames()
        {
            namesNow.Clear();
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0 && sessionList[i].Nickname != null) namesNow.Add(new KeyValuePair<int, string>(sessionList[i].Entity, sessionList[i].Nickname));
            namesNow.Sort((a, b) => a.Key.CompareTo(b.Key));
            var sb = new StringBuilder();
            foreach (var kv in namesNow) sb.Append(kv.Key).Append('=').Append(kv.Value).Append('\n');
            return sb.ToString();
        }

        void SendNamesIfChanged(double nowMs)
        {
            string now = CollectNames();
            if (now == namesSent) return;
            namesSent = now;
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Hello) SendNames(sessionList[i], nowMs);
        }

        // ---- 好友的提示（STN-R63：上线、下线、收到请求、成为好友；服务器的 FriendsApi.cs 放进来，下一个 tick 发） ----
        readonly List<KeyValuePair<int, string>> notices = new List<KeyValuePair<int, string>>();
        readonly List<byte> noticeKinds = new List<byte>();

        /// <summary>给这条连接发一条提示（Proto.Notice*，about：说的是谁的昵称）。连接不在了就丢掉。</summary>
        public void Notice(int id, byte kind, string about)
        {
            if (GetSession(id) == null) return;
            notices.Add(new KeyValuePair<int, string>(id, about ?? "")); noticeKinds.Add(kind);
        }

        void SendNotices(double nowMs)
        {
            for (int i = 0; i < notices.Count; i++)
            {
                var s = GetSession(notices[i].Key);
                if (s == null || !s.Hello) continue;
                var w = new W(buf);
                w.U8(Proto.SNotice); w.U8(noticeKinds[i]); w.Str(notices[i].Value);
                SendTo(s, w.N, nowMs);
            }
            notices.Clear(); noticeKinds.Clear();
            foreach (var c in chats)
            {
                var s = GetSession(c.Key);
                if (s == null || !s.Hello) continue;
                var w = new W(buf);
                w.U8(Proto.SChat); w.U32((uint)c.Value.Id); w.Str(c.Value.Channel); w.Str(c.Value.Nickname); w.Text(c.Value.Text);
                w.U8(c.Value.Items.Length); foreach (string item in c.Value.Items) w.Str(item);
                SendTo(s, w.N, nowMs);
            }
            chats.Clear();
        }

        // ---- 聊天（STN-R170；谁听得到由服务器的 ChatApi.cs 定，下一个 tick 发） ----
        readonly List<KeyValuePair<int, ChatWords>> chats = new List<KeyValuePair<int, ChatWords>>();
        /// <summary>给这条连接发一句聊天。连接不在了就丢掉：他再连上时自己取一遍（GET /chat）。</summary>
        public void Chat(int id, ChatWords words) { chats.Add(new KeyValuePair<int, ChatWords>(id, words)); }

        /// <summary>这条连接的玩家此刻站在哪（好友名单上的“在哪儿”：空间站的哪一间）。没入场、死了返回 false。</summary>
        public bool PlaceOf(int id, out Vec2 at)
        {
            var s = GetSession(id); at = default(Vec2);
            if (s == null || s.Entity < 0 || s.Entity >= Sim.E.Length || !Sim.E[s.Entity].Alive) return false;
            at = Sim.E[s.Entity].M.Pos; return true;
        }

        void SendNames(Session s, double nowMs)
        {
            CollectNames();
            var w = new W(buf);
            w.U8(Proto.SNames); w.U8(namesNow.Count);
            foreach (var kv in namesNow) { w.U16(kv.Key); w.Str(kv.Value); }
            SendTo(s, w.N, nowMs);
        }
    }
}
