// 聊天，客户端“知道什么、告诉服务器什么”的这一半（STN-R170，归档 V0.27.5；服务器那一半在 server/StarStaker.Server/ChatApi.cs，手上存着的话在 StarStaker.Sim/ChatLog.cs）：
//   连着对局时服务器当场推（core.Chats）；每连上一局取一次（GET /chat），补上断开期间漏掉的。没连着的（宇宙里、休闲街、本机玩关卡）和队伍一样每 AwayEverySec 取一次。
//   画面、点击、打字在 P0cApp.ChatGui.cs。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        [Serializable] sealed class ChatChannelJson { public string key = "", name = ""; }
        [Serializable] sealed class ChatLineJson { public long id = 0; public string channel = "", from = "", text = ""; public string[] items = new string[0]; }
        [Serializable] sealed class ChatReply { public ChatChannelJson[] channels = new ChatChannelJson[0]; public ChatLineJson[] lines = new ChatLineJson[0]; }
        [Serializable] sealed class ChatDone { public string channel = ""; }

        readonly ChatLog chatLog = new ChatLog();
        readonly Poll chatPoll = new Poll();   // P0cApp.Http.cs
        bool chatBusy;                         // 说的话、进出频道还没回来
        string chatOpenNext;                   // 刚加入的频道，标签一到就打开它

        /// <summary>每帧一次（Update 开头，在宇宙里、休闲街里也走）：收下推来的话，到时候了就取一次。</summary>
        void ChatStep()
        {
            if (me == null) return;
            if (core != null && core.Chats.Count > 0)
            {
                bool lost = false;
                foreach (var w in core.Chats) lost |= !chatLog.Add(w, true, me.nickname);
                core.Chats.Clear();
                if (lost) LoadChat();   // 没见过的频道（刚进队）：重取标签
            }
            if (PollDue(chatPoll)) LoadChat();
        }

        void LoadChat()
        {
            if (me == null) return;
            if (chatPoll.Loading) { chatPoll.Again = true; return; }
            long after = chatLog.Fetched;
            PollLoad(chatPoll, "/chat?after=" + after, AwayAt != null ? AwayEverySec : float.PositiveInfinity /* 连着对局：等推来的 */, text => TakeChat(JsonUtility.FromJson<ChatReply>(text) ?? new ChatReply(), after > 0), LoadChat);
        }

        void TakeChat(ChatReply r, bool fresh)
        {
            var keys = new List<string>(); var names = new List<string>();
            foreach (var c in r.channels) { keys.Add(c.key); names.Add(c.name); }
            bool added = chatLog.SetTabs(keys, names);
            foreach (var l in r.lines)
            {
                chatLog.Add(new ChatWords { Id = l.id, Channel = l.channel, Nickname = l.from, Text = l.text, Items = l.items ?? new string[0] }, fresh, me.nickname);
                if (!added && l.id > chatLog.Fetched) chatLog.Fetched = l.id;
            }
            if (chatOpenNext != null && chatLog.Find(chatOpenNext) != null) { ChatShow(chatOpenNext); chatOpenNext = null; }
            if (added) chatPoll.Again = true;   // 多了个频道：从头再取一遍，拿到它以前的话
        }

        /// <summary>队伍变了（P0cApp.Party.cs 取到新的队伍）：有没有“小队”这个标签和有没有队伍对不上，就重取。</summary>
        void ChatAfterParty() { if (chatLog.Tabs.Count > 0 && (partyNames.Count > 0) != chatLog.Tabs.Exists(t => ChatLog.IsParty(t.Key))) LoadChat(); }

        /// <summary>换号、退出登录：不留上一个号的话。</summary>
        void ForgetChat() { chatLog.Clear(); chatPoll.NextAt = 0f; chatText = chatName = chatSaid = ""; chatAsk = false; chatBack = 0; chatOpenNext = null; chatCard = null; chatPickNames.Clear(); chatPickItems.Clear(); }

        void ChatPost(string action, string body, Action<string> done)
        {
            if (chatBusy) return;
            chatBusy = true;
            StartCoroutine(Http("POST", "/chat/" + action, text => { chatBusy = false; ChatSay(""); done(text); }, why => { chatBusy = false; ChatSay(Reason(why)); }, body));
        }

        /// <summary>把输入框里的话说出去；没成的留在框里，写上原因。</summary>
        void ChatSend()
        {
            string said = chatText.Trim();
            if (said.Length == 0 || chatLog.OpenTab == null) return;
            chatBack = 0;
            var items = new List<string>(); string text = ChatItems.Pack(said, chatPickNames, chatPickItems, items);
            ChatPost("say", "{\"channel\":" + J(chatLog.Open) + ",\"text\":" + J(text) + ",\"items\":[" + string.Join(",", items.ConvertAll(J)) + "]}", _ => { if (chatText.Trim() == said) { chatText = ""; chatPickNames.Clear(); chatPickItems.Clear(); } if (AwayAt != null) LoadChat(); });
        }

        /// <summary>加入一个自建频道；没有这个名字就建一个。</summary>
        void ChatJoin()
        {
            string name = chatName.Trim();
            if (name.Length == 0) return;
            ChatPost("join", "{\"name\":" + J(name) + "}", text => { chatOpenNext = (JsonUtility.FromJson<ChatDone>(text) ?? new ChatDone()).channel; chatAsk = false; chatName = ""; LoadChat(); });
        }

        void ChatLeave(string key) { ChatPost("leave", "{\"channel\":" + J(key) + "}", _ => LoadChat()); }
    }
}
