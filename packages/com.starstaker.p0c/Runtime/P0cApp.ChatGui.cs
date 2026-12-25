// 聊天框（STN-R170“频道直接用标签切换，不需要额外勾选或者屏蔽”）：屏幕左下，上面一排标签（世界、星系、小队、自建的、＋），中间是话，下面是输入框。
//   对局里、空间站里、宇宙里、休闲街里都画；开着弹出的面板、正在拼装时不画。“－”收成一条，触屏一开始就是收着的（左下是摇杆）。
//   按回车打字、再按回车说出去，Esc 不打了；每一样都有屏幕上的键。打字时键盘不管人物（ChatTyping）。点说话的人的名字：和点头顶的名字一样的菜单。
//   画在自己的 ChatPane 里（单独一个 OnGUI）：输入框的控件编号不跟着 HUD 上按钮的多少变，打字时不会突然没了光标；点击也先于别的界面接。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    sealed class ChatPane : MonoBehaviour { public Action Draw; void OnGUI() { if (Draw != null) Draw(); } }

    public sealed partial class P0cApp
    {
        const string ChatField = "chat";
        const float ChatTall = 164f, ChatRow = 24f, ChatInput = 28f, ChatKeySec = 0.25f;   // ChatKeySec：打完字的那一下回车、Esc，新输入系统可能晚一两帧才看到，这段时间里不归游戏
        ChatPane chatPane; bool chatOpen, chatOpenSet;   // chatOpenSet：开着还是收着定过了没有
        string chatText = "", chatName = "", chatSaid = ""; float chatSaidUntil;   // chatSaid：没成的原因
        bool chatAsk, chatWantFocus, chatFocused; float chatKeysUntil; int chatComposing = -10; int chatBack;   // chatAsk：正在填要加入的频道名；chatBack：往上翻了几句
        TwoTap chatArmed; Rect chatRect;
        GUIStyle chatInk, chatTyped;   // chatTyped：输入框里的字
        int chatCaret = -1;            // 光标该在第几个字后面（写进了物品名字、按回车接着打：最后；按了 Tab：原来的地方）；-1 不用挪

        /// <summary>正在聊天框里打字（或者刚打完）：键盘不归人物、不归宇宙和休闲街。</summary>
        bool ChatTyping { get { return chatFocused || Time.unscaledTime < chatKeysUntil; } }
        bool ChatShown { get { return PartyUiShown && (!PopupOver || ChatBagOpen) && !Assembling && (InSpace || InLeisure || !ShipBoardOpen) && chatLog.Tabs.Count > 0; } }
        void ChatSay(string text) { chatSaid = text; chatSaidUntil = Time.unscaledTime + 5f; }
        void ChatShow(string key) { chatLog.Show(key); chatBack = 0; chatAsk = false; chatArmed.Reset(); }
        void ChatFold(bool open) { chatOpen = open; chatLog.Watch(open); chatBack = 0; if (!open) { ChatBlur(); chatCard = null; } }
        void ChatBlur() { if (chatFocused) chatKeysUntil = Time.unscaledTime + ChatKeySec; chatFocused = chatWantFocus = false; chatCaret = -1; GUI.FocusControl(null); }

        /// <summary>开始界面起来时挂上（Setup）。</summary>
        void ChatHang() { chatPane = gameObject.AddComponent<ChatPane>(); chatPane.Draw = ChatGui; }

        /// <summary>聊天框在哪：左下。休闲街里在方向键上面；对局里窗口窄、会压住护盾条时放到它上面；观战时让开“进场”那一块。</summary>
        Rect ChatBox(float w, float h)
        {
            float tall = chatOpen ? ChatTall : 28f;
            if (InLeisure) return new Rect(PartyX, h - 256f - tall, 320f, tall);   // 方向键上面：放底下中间会盖住自己的人（Unity 第四十八次查看）
            if (InSpace) return new Rect(PartyX, h - 30f - tall, Mathf.Clamp(w * 0.5f - 300f, 240f, 320f), tall);
            // 装备界面几乎占满高：聊天框缩在它下面，标签、最新一句、输入框各一行
            if (gearOpen) { tall = Mathf.Min(tall, 88f); return new Rect(PartyX, h - 4f - tall, Mathf.Clamp(w * 0.5f - 312f - PartyX, 240f, 320f), tall); }
            float room = w * 0.5f - 312f - PartyX, bottom = core.Entity < 0 ? 82f : room < 240f ? 132f : 4f;
            return new Rect(PartyX, h - bottom - tall, bottom == 4f ? Mathf.Min(320f, room) : 320f, tall);
        }

        /// <summary>屏幕上这一点（像素，原点左下）在不在聊天框上：触屏那一下不当摇杆，宇宙里不锁鼠标。</summary>
        bool OnChat(Vector2 screen) { return ChatShown && OnChatGui(new Vector2(screen.x, Screen.height - screen.y) / GuiScale); }
        bool OnChatGui(Vector2 p) { return chatRect.Contains(p) || chatOver.Contains(p); }   // 清单、说明画在聊天框上面（P0cApp.ChatItems.cs）

        void ChatGui()
        {
            var e = Event.current;
            if (!ChatShown) { if (chatFocused) ChatBlur(); return; }
            if (!chatOpenSet) { chatOpenSet = true; ChatFold(!touchUi); }
            GUI.depth = partyMenu != null ? -9 : -11;   // 平时比 HUD 先接点击；菜单开着时让菜单在上面
            ClayStyles();
            if (chatInk == null || chatInk.font != ink.font)
            {
                chatInk = new GUIStyle(ink) { richText = false, wordWrap = true };   // 玩家打的字照原样写，不认 <b> 这类记号
                chatTyped = new GUIStyle(GUI.skin.textField);
                chatTyped.normal.textColor = chatTyped.hover.textColor = chatTyped.focused.textColor = chatTyped.active.textColor = Color.white;   // 自带的没在打字时是灰底灰字（第四十九次查看）
            }
            float s = GuiScale; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            var box = chatRect = ChatBox(Screen.width / s, Screen.height / s);
            if (e.type == EventType.Repaint && Input.compositionString.Length > 0) chatComposing = Time.frameCount;
            ChatKeys(e);
            bool press = e.type == EventType.MouseDown && e.button == 0, mine = press && OnChatGui(e.mousePosition);
            if (press && Cursor.lockState == CursorLockMode.Locked) return;   // 指针藏着：这一下不是点界面
            if (mine) guiPressAt = Time.unscaledTime;   // 点在聊天框上：不出手（P0cApp.Input.cs MouseFires）
            else if (press && chatFocused)
            {
                // 开着背包、银行时点别处，或者点背包键（正要去里面挑东西）：还在打字（点里面的东西是写进话里，ChatTook）。点到空格子、面板空白时 Unity 会把光标收走，记下来放回去（第五十一次查看）
                if (ChatBagOpen || (BagKeyDrawn && GearRect.Contains(new Vector2(e.mousePosition.x * s, Screen.height - e.mousePosition.y * s)))) ChatKeepCaret();
                else ChatBlur();   // 点场地：不打字了
            }
            if (chatOpen) ChatOpenGui(box); else ChatFoldedGui(box);
            ChatOverGui(box);
            if (e.type == EventType.Repaint) chatFocused = chatOpen && (chatCaret >= 0 || (GUIUtility.keyboardControl != 0 && GUI.GetNameOfFocusedControl() == ChatField));   // chatCaret：正要把光标放回去，还算在打字
            if (mine && e.type == EventType.MouseDown) e.Use();   // 空着的地方也不漏给底下
        }

        /// <summary>回车：没在打字就开始打字（宇宙、休闲街里回车另有用处，点输入框）；在打字就说出去、收起光标。Esc：不打了，写了的留着。</summary>
        void ChatKeys(Event e)
        {
            if (e.type != EventType.KeyDown) return;
            if (e.keyCode == KeyCode.Tab || e.character == '\t' || e.character == '\x19') 
            {
                if (chatFocused && Input.compositionString.Length == 0) ChatKeepCaret();   // 正在打字：编辑器里 Tab 会挪动光标，记下来放回去（第五十次查看）
                e.Use(); return;
            }   // Tab 是看计分的：不吃掉的话，Unity 自带的“Tab 换输入框”会把光标放进来，后面按的键全变成打字（第四十九次查看）
            bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
            if (chatFocused)
            {
                if (Input.compositionString.Length > 0 || Time.frameCount - chatComposing <= 1) return;   // 输入法选字用的回车、Esc
                if (enter) { if (chatAsk) ChatJoin(); else ChatSend(); ChatBlur(); e.Use(); }
                else if (e.keyCode == KeyCode.Escape) { ChatBlur(); chatAsk = false; e.Use(); }
            }
            else if (enter && !Typing && !InSpace && !InLeisure && Time.unscaledTime >= chatKeysUntil)
            {
                if (!chatOpen) ChatFold(true);
                chatWantFocus = true; chatCaret = int.MaxValue; e.Use();   // 框里有上次没说完的话：接着打，不要全选上一打就冲掉（第五十次查看）
            }
        }

        bool ChatKey(Rect r, string label, Color tint) { Panel(r, tint); FitLabel(r, label, inkCentre); return GUI.Button(r, GUIContent.none, GUIStyle.none); }
        /// <summary>写不下的名字切短，末尾加“…”（按 FitLabel 最小的 9 号字算）。</summary>
        string ChatCut(string name, float wide)
        {
            float per = 9f / inkCentre.fontSize; string cut = name;
            while (cut.Length > 1 && inkCentre.CalcSize(new GUIContent(cut)).x * per > wide) cut = cut.Substring(0, cut.Length - (cut == name ? 1 : 2)) + "…";
            return cut;
        }
        void ChatDot(Rect r) { Fill(new Rect(r.xMax - 11f, r.y + 2f, 9f, 9f), new Color(0.85f, 0.15f, 0.1f)); }   // 深红：ClayWarn 太淡，白标签上看不见（Unity 第四十八次查看）

        string ChatTitle(ChatTab t)
        {
            if (t.Name.Length > 0) return t.Name;
            return t.Key == ChatLog.World ? T("World", "世界") : t.Key.StartsWith(ChatLog.PartyPrefix, StringComparison.Ordinal) ? T("Party", "小队") : T("Galaxy", "星系");
        }

        /// <summary>收着：一条，写最近的一句；有没看过的话亮一个点。点一下打开。</summary>
        void ChatFoldedGui(Rect box)
        {
            var end = chatLog.Latest();   // 哪个频道来的都写，前面标上频道（Unity 第四十八次查看：原来只写打开着的那个频道）
            string last = end != null ? "[" + ChatTitle(chatLog.Find(end.Channel)) + "] " + end.Nickname + T(": ", "：") + ChatItems.Show(end.Text, end.Items, ChatItemName, new List<ChatSpan>()) : "";
            Panel(box);
            GUI.Label(new Rect(box.x + 8f, box.y + 4f, 44f, 20f), T("CHAT", "聊天"), inkBold);
            bool wrap = chatInk.wordWrap; var clip = chatInk.clipping; chatInk.wordWrap = false; chatInk.clipping = TextClipping.Clip;
            GUI.Label(new Rect(box.x + 54f, box.y + 4f, box.width - 70f, 20f), last, chatInk);
            chatInk.wordWrap = wrap; chatInk.clipping = clip;
            if (chatLog.AnyUnread) ChatDot(box);
            if (GUI.Button(box, GUIContent.none, GUIStyle.none)) ChatFold(true);
        }

        void ChatOpenGui(Rect box)
        {
            Panel(box);
            // 标签；“＋”加入或新建一个自建频道（到了三个就没有）；“－”收起来
            int own = 0; foreach (var t in chatLog.Tabs) if (t.Key.StartsWith(ChatLog.OwnPrefix, StringComparison.Ordinal)) own++;
            bool more = own < ChatLog.OwnMax;
            int n = chatLog.Tabs.Count;
            float x = box.x + 4f, y = box.y + 3f, room = box.width - 8f - (more ? 56f : 28f), tw = Mathf.Min(58f, room / n);
            // 标签多、挤不下时：开着的那个写全名，别的分剩下的（Unity 第四十八次查看：六个标签时七个字母的名字被切掉）
            float mainW = tw < 58f ? Mathf.Clamp(inkCentre.CalcSize(new GUIContent(ChatTitle(chatLog.OpenTab ?? chatLog.Tabs[0]))).x + 12f, tw, 84f) : tw, restW = n > 1 ? Mathf.Min(58f, (room - mainW) / (n - 1)) : tw;
            string pick = null;
            foreach (var t in chatLog.Tabs)
            {
                float wide = t.Key == chatLog.Open ? mainW : restW; var r = new Rect(x, y, wide - 2f, ChatRow); x += wide;
                if (ChatKey(r, ChatCut(ChatTitle(t), wide - 8f), !chatAsk && t.Key == chatLog.Open ? ClayAmber : Color.white)) pick = t.Key;
                if (t.Unread) ChatDot(r);
            }
            if (more && ChatKey(new Rect(x, y, 26f, ChatRow), "+", chatAsk ? ClayAmber : ClayGo)) { chatAsk = !chatAsk; chatWantFocus = chatAsk; }
            if (ChatKey(new Rect(box.xMax - 30f, y, 26f, ChatRow), "-", ClayOff)) ChatFold(false);
            if (pick != null) ChatShow(pick);

            var area = new Rect(box.x + 8f, y + ChatRow + 3f, box.width - 16f, box.height - ChatRow - ChatInput - 12f);
            if (chatAsk) GUI.Label(area, T("type a channel name: you join it, or make it if nobody has. Up to 3 channels of your own.", "写一个频道名：有这个频道就加入，没有就新建。自建频道最多加入 3 个。"), chatInk);
            else ChatLines(area);
            ChatInputRow(new Rect(box.x + 6f, box.yMax - ChatInput - 3f, box.width - 12f, ChatInput));
            // 画在输入框后面：画在前面时，它一出现输入框的控件编号就变了，光标跟着没了（第五十一次查看：第 4 件被拒以后打不了字）
            if (chatSaid.Length > 0 && Time.unscaledTime < chatSaidUntil) { var r = new Rect(area.x, area.yMax - 22f, area.width, 22f); Panel(r, ClayWarn); FitLabel(r, chatSaid, inkCentre); }
        }

        /// <summary>话：最新的在最下面，一句能折几行。右边一窄条是往上翻、往下翻；自建的频道多一个“退出”（点两下）。</summary>
        void ChatLines(Rect area)
        {
            var tab = chatLog.OpenTab; if (tab == null) return;
            const float Side = 26f;
            var lines = tab.Lines; chatBack = Mathf.Clamp(chatBack, 0, Mathf.Max(0, lines.Count - 1));
            float wide = area.width - Side, y = area.height; int k = lines.Count - 1 - chatBack; string asked = null;
            bool one = area.height < 40f, wrap = chatInk.wordWrap; var clip = chatInk.clipping;   // 背包开着、缩小了：只写最新一句的开头一行，看得到是谁说的（第五十一次查看）
            if (one) { chatInk.wordWrap = false; chatInk.clipping = TextClipping.Clip; }
            GUI.BeginGroup(new Rect(area.x, area.y, wide, area.height));
            for (; k >= 0 && y > 0f && !(one && y < area.height); k--)
            {
                var line = lines[k]; string who = line.Nickname + T(": ", "："); var spans = new List<ChatSpan>();
                var whole = new GUIContent(who + ChatItems.Show(line.Text, line.Items, ChatItemName, spans));
                float tall = chatInk.CalcHeight(whole, wide);
                y -= tall;
                ChatItemHits(new Rect(0f, y, wide, tall), whole, who.Length, spans, line.Items);
                GUI.Label(new Rect(0f, y, wide, tall), whole, chatInk);
                var name = new Rect(0f, y, Mathf.Min(wide, chatInk.CalcSize(new GUIContent(who)).x), 18f);
                bool self = PartyRules.Same(line.Nickname, me.nickname);
                var keep = chatInk.normal.textColor; chatInk.normal.textColor = chatInk.hover.textColor = self ? ChatMine : ChatOther;   // 名字用另一种颜色，盖着写一遍；鼠标指着时也是
                GUI.Label(new Rect(0f, y, wide, tall), who, chatInk); chatInk.normal.textColor = chatInk.hover.textColor = keep;
                if (!self && GUI.Button(name, GUIContent.none, GUIStyle.none)) asked = line.Nickname;
            }
            GUI.EndGroup(); chatInk.wordWrap = wrap; chatInk.clipping = clip;
            float bx = area.xMax - Side + 2f;
            if (y < 0f || k >= 0) { if (ChatKey(new Rect(bx, area.y, 24f, 26f), "↑", Color.white)) chatBack++; }
            if (chatBack > 0 && ChatKey(new Rect(bx, area.yMax - 26f, 24f, 26f), "↓", ClayAmber)) chatBack--;
            if (tab.Key.StartsWith(ChatLog.OwnPrefix, StringComparison.Ordinal))
            {
                bool armed = chatArmed.Armed(tab.Key);
                if (ChatKey(new Rect(bx - (armed ? 60f : 16f), area.y + 28f, armed ? 84f : 40f, 22f), armed ? T("sure?", "再点退出") : T("leave", "退出"), armed ? ClayWarn : ClayOff) && chatArmed.Tap(tab.Key)) ChatLeave(tab.Key);
            }
            if (asked != null) OpenPartyMenu(asked, new Vector2(chatRect.xMax + 6f, chatRect.y - 60f));
        }
        static readonly Color ChatOther = new Color(0.1f, 0.35f, 0.65f), ChatMine = new Color(0.15f, 0.45f, 0.2f);

        /// <summary>这一下按键、点击可能把光标弄丢：记下光标在哪，下一次画的时候放回去。</summary>
        void ChatKeepCaret() { if (chatCaret < 0) chatCaret = GUIUtility.keyboardControl != 0 ? ChatEditor().cursorIndex : int.MaxValue; chatWantFocus = true; }
        static TextEditor ChatEditor() { return (TextEditor)GUIUtility.QueryStateObject(typeof(TextEditor), GUIUtility.keyboardControl); }

        /// <summary>
        /// 每次画完输入框：光标该挪就挪，框里的字跟着光标左右移，总看得见正在打的地方（第五十次查看：框满了以后接着打的字看不见）。
        /// 要等输入框拿到光标以后再挪：刚拿到的那一下 Unity 会把字全选上，接着打字就把名字冲掉了。
        /// </summary>
        void ChatCaret(Rect field, string text)
        {
            if (GUIUtility.keyboardControl == 0 || GUI.GetNameOfFocusedControl() != ChatField) return;
            var box = ChatEditor();
            if (chatCaret >= 0) { box.text = text; box.cursorIndex = box.selectIndex = Mathf.Min(chatCaret, text.Length); chatCaret = -1; }
            float pad = chatTyped.padding.horizontal, room = field.width - pad - 4f;
            float at = chatTyped.CalcSize(new GUIContent(text.Substring(0, Mathf.Min(box.cursorIndex, text.Length)) + Input.compositionString)).x - pad, from = box.scrollOffset.x;
            if (at - from > room) from = at - room; else if (at < from) from = at;
            box.scrollOffset = new Vector2(Mathf.Max(0f, from), 0f);
        }

        void ChatInputRow(Rect r)
        {
            var field = new Rect(r.x, r.y + 1f, r.width - 60f, r.height - 2f);
            Fill(field, new Color(0.3f, 0.27f, 0.25f));
            GUI.SetNextControlName(ChatField);
            if (chatAsk) chatName = GUI.TextField(field, chatName, ChatLog.NameMax, chatTyped);
            else chatText = GUI.TextField(field, chatText, chatText.Length + Mathf.Max(0, ChatItems.Room(chatText, chatPickNames, chatPickItems)), chatTyped);
            if (!chatWantFocus && Event.current.type == EventType.Repaint) ChatCaret(field, chatAsk ? chatName : chatText);
            if (!chatFocused && (chatAsk ? chatName : chatText).Length == 0)
                GUI.Label(new Rect(field.x + 6f, field.y + 3f, field.width - 8f, 20f), chatAsk ? T("channel name", "频道名") : ChatBagOpen ? T("tap here, then an item", "点这里，再点物品") : touchUi || InSpace || InLeisure ? T("tap here to talk", "点这里说话") : T("Enter: talk", "回车说话"), small);
            if (chatWantFocus && Event.current.type == EventType.Repaint) { chatWantFocus = false; GUI.FocusControl(ChatField); }
            if (ChatKey(new Rect(r.xMax - 56f, r.y, 56f, r.height), chatAsk ? T("JOIN", "加入") : T("SEND", "发送"), chatBusy ? ClayOff : ClayGo)) { if (chatAsk) ChatJoin(); else ChatSend(); ChatBlur(); }
        }
    }
}
