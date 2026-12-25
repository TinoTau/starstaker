// 聊天，客户端手上存着的（STN-R170）：有哪几个标签、每个标签里的话、哪个标签有没看过的话。画面和点击在 P0cApp.Chat*.cs，频道和话算数的在服务器（Chat.cs）。
//   话有两个来路：服务器推来的、隔几秒去取的。同一句可能来两次，按编号只留一句，按编号从早到晚排。
//   Fetched：取到了哪一句——只由“取”往前走，推来的不算：断开期间漏掉的几句，编号比刚推来的小，还要去取。
using System;
using System.Collections.Generic;
using StarStaker.Sim.Net;

namespace StarStaker.Sim
{
    public sealed class ChatTab { public string Key = "", Name = ""; public bool Unread; public readonly List<ChatWords> Lines = new List<ChatWords>(); }

    public sealed class ChatLog
    {
        public const int Keep = 100;     // 占位：每个频道留几句，服务器和客户端一样
        public const int OwnMax = 3;     // 一个人最多加入几个自建频道（STN-R170）
        public const int TextMax = 120, NameMin = 2, NameMax = 12;   // 占位：一句话、频道名的长短
        public const string World = "world", GalaxyPrefix = "galaxy:", PartyPrefix = "party:", OwnPrefix = "own:";   // 频道的键怎么写
        public static bool IsGalaxy(string key) { return key.StartsWith(GalaxyPrefix, StringComparison.Ordinal); }
        public static bool IsParty(string key) { return key.StartsWith(PartyPrefix, StringComparison.Ordinal); }
        public static bool IsOwn(string key) { return key.StartsWith(OwnPrefix, StringComparison.Ordinal); }
        public readonly List<ChatTab> Tabs = new List<ChatTab>();
        /// <summary>现在看着哪个频道。</summary>
        public string Open = "";
        /// <summary>聊天框开着没有：收起来时，看着的那个频道来了话也算没看过。</summary>
        public bool Watching;
        public long Fetched;

        public ChatTab Find(string key) { return Tabs.Find(t => t.Key == key); }
        public ChatTab OpenTab { get { return Find(Open); } }
        /// <summary>加入了几个自建频道。</summary>
        public int OwnCount { get { int n = 0; foreach (var t in Tabs) if (IsOwn(t.Key)) n++; return n; } }
        public bool AnyUnread { get { return Tabs.Exists(t => t.Unread); } }

        /// <summary>换成服务器给的这几个标签（按它的次序）：还在的留着话；没了的丢掉，正看着它就回到第一个。
        /// 多出了新标签返回 true：它以前的话编号可能比 Fetched 小，要从头取一遍（Fetched 归零）。头一回不算。</summary>
        public bool SetTabs(IReadOnlyList<string> keys, IReadOnlyList<string> names)
        {
            bool first = Tabs.Count == 0, added = false;
            var old = new List<ChatTab>(Tabs); Tabs.Clear();
            for (int i = 0; i < keys.Count; i++)
            {
                string key = keys[i];
                var t = old.Find(o => o.Key == key);
                if (t == null) { t = new ChatTab { Key = key }; added = !first; }
                t.Name = names[i]; Tabs.Add(t);
            }
            if (OpenTab == null) Open = Tabs.Count > 0 ? Tabs[0].Key : "";
            See();
            if (added) Fetched = 0;
            return added;
        }

        /// <summary>收下一句。fresh：新说的（不是把以前的话补进来）；我自己说的、正看着的不算没看过。没有这个标签返回 false：标签变了，该重取。</summary>
        public bool Add(ChatWords w, bool fresh, string me)
        {
            var t = Find(w.Channel);
            if (t == null) return false;
            int at = t.Lines.Count;
            while (at > 0 && t.Lines[at - 1].Id > w.Id) at--;
            if (at > 0 && t.Lines[at - 1].Id == w.Id) return true;
            t.Lines.Insert(at, w);
            if (t.Lines.Count > Keep) t.Lines.RemoveAt(0);
            if (fresh && !PartyRules.Same(w.Nickname, me) && !(Watching && t.Key == Open)) t.Unread = true;
            return true;
        }

        public void Show(string key) { if (Find(key) != null) Open = key; See(); }
        public void Watch(bool on) { Watching = on; See(); }
        void See() { var t = OpenTab; if (Watching && t != null) t.Unread = false; }

        /// <summary>所有频道里最新的一句（收成一条时写它）；一句都没有是 null。</summary>
        public ChatWords Latest()
        {
            ChatWords best = null;
            foreach (var t in Tabs) if (t.Lines.Count > 0 && (best == null || t.Lines[t.Lines.Count - 1].Id > best.Id)) best = t.Lines[t.Lines.Count - 1];
            return best;
        }

        /// <summary>屏蔽了一个人：他说过的话也收走（以后的服务器不给）。</summary>
        public void Drop(string nickname) { foreach (var t in Tabs) t.Lines.RemoveAll(w => PartyRules.Same(w.Nickname, nickname)); }

        /// <summary>换号：什么都不留。</summary>
        public void Clear() { Tabs.Clear(); Open = ""; Fetched = 0; }
    }
}
