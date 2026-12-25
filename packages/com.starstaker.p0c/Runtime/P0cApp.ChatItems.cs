// 聊天里发物品（STN-R171.3；STN-R174“物品应该是放在背包里的，打开背包点击物品才会进入聊天框”）：正在聊天框里打字时，点背包、身上、仓库、银行里的东西，
//   名字写进输入框（“[名字]”）；没在打字时，点一下照旧是选中、穿上、脱下。聊天框里没有物品清单。收到的话里物品的名字有底色，点一下看说明。
//   真有没有那件装备由服务器查（ChatApi.cs）。话和物品怎么记在 StarStaker.Sim/ChatItems.cs；说明画在聊天框上面，和聊天框一起在 ChatPane 里先接点击。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using GearSlot = StarStaker.Sim.Slot;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float ChatOverTall = 236f;
        string chatCard;   // 正在看说明的那一件（ChatItems 的写法），null 没开
        Rect chatOver;     // 说明这一次画在哪；没开着是空的
        readonly List<string> chatPickNames = new List<string>(), chatPickItems = new List<string>();   // 点进输入框的几件：框里的写法、是哪一件
        MatchRuleSet chatRules;                                                   // 写物品名字用的规则（宇宙里、休闲街里没有连着的对局）

        string ChatItemName(string item)
        {
            string m = ChatItems.MaterialOf(item);
            if (m != null) return "[" + ChatMaterialTitle(m) + "]";
            try
            {
                var it = OnlyItem(item); string top, bottom; ItemLabel(ChatRules, it, out top, out bottom);
                return "[" + (it.Slot == GearSlot.Weapon ? "" : SlotTitles[(int)it.Slot] + " ") + top + " " + bottom + "]";
            }
            catch (ArgumentException) { return "[?]"; }   // 比我新的客户端才有的装备
        }
        MatchRuleSet ChatRules { get { return chatRules ?? (chatRules = MatchRuleSet.Create("pve-zone")); } }
        string ChatMaterialTitle(string name)
        {
            if (name == GearForge.ExpeditionItem) return T("expedition material", "远征材料");
            if (name == GearForge.RaidItem) return T("raid material", "团本材料");
            int k = Array.IndexOf(MaterialNames, name);
            return k >= 0 ? ShortMaterial(k) : name;
        }
        /// <summary>开着放东西的面板（装备和背包、银行）：聊天框留着，点里面的东西能写进话里。别的面板开着时聊天框照旧不画。</summary>
        bool ChatBagOpen { get { return !InSpace && !InLeisure && !accountPanel && !friendsPanel && core.TradeState != Proto.TradeOpen && (gearOpen || (InStation && stationPanel == StationUse.Bank)); } }

        /// <summary>正在聊天框里打字：这时点面板里的东西是写进话里。</summary>
        bool ChatPicking { get { return chatFocused && !chatAsk && ChatShown; } }
        /// <summary>面板里的一件东西被点了：正在聊天框里打字就写进话里、返回 true（这一下不再是选中、穿上）；没在打字返回 false。temp：试验箱领的临时装备，发不了，说一声。</summary>
        bool ChatTook(string item, bool temp = false)
        {
            if (!ChatPicking) return false;
            if (temp) ChatSay(T("temporary gear cannot be shown in chat", "临时装备不能发到聊天里")); else ChatPick(item);
            return true;
        }
        /// <summary>面板底下那一行说明：正在打字时，“点一下”是写进话里，原来的“（点一下穿上）”换掉。</summary>
        string ChatTip(string detail)
        {
            if (!ChatPicking) return detail;
            if (detail.Length == 0) return T("talking: click an item to put it in your message; Esc: stop talking", "正在聊天：点一件东西就写进话里；按 Esc 不打了");
            int cut = detail.LastIndexOf(T("   (", "   （"), StringComparison.Ordinal);
            return (cut > 0 ? detail.Substring(0, cut) : detail) + T("   (click to put it in your message)", "   （点一下写进话里）");
        }

        /// <summary>名字写到输入框最后。</summary>
        void ChatPick(string item)
        {
            var used = new List<string>(); ChatItems.Pack(chatText, chatPickNames, chatPickItems, used);
            string name = ChatItemName(item);
            if (used.Count >= ChatItems.Max) return;   // 放满了：再点没反应，也不穿上（STN-R176）
            if (ChatItems.Room(chatText, chatPickNames, chatPickItems) < 1) { ChatSay(T("no room left in this message", "这句话写不下了")); return; }
            chatText += name; chatPickNames.Add(name); chatPickItems.Add(item);
            if (!touchUi) { chatWantFocus = true; chatCaret = int.MaxValue; }   // 接着就能打字；触屏不自己弹键盘
        }

        /// <summary>聊天框上面的说明。chatOver 记下位置：点在上面不算点场地。</summary>
        void ChatOverGui(Rect box)
        {
            chatOver = chatOpen && chatCard != null ? new Rect(box.x, Mathf.Max(4f, box.y - ChatOverTall - 4f), box.width, ChatOverTall) : default(Rect);
            if (chatOver.width == 0f) return;
            Panel(chatOver);
            var r = new Rect(chatOver.x + 8f, chatOver.y + 8f, chatOver.width - 16f, chatOver.height - 16f);
            if (ChatKey(new Rect(r.xMax - 50f, r.y, 50f, 24f), T("close", "关上"), ClayOff)) { chatCard = null; return; }
            ChatCardGui(r);
        }

        void ChatCardGui(Rect r)
        {
            FitLabel(new Rect(r.x, r.y, r.width - 56f, 24f), ChatItemName(chatCard), inkBold);
            string m = ChatItems.MaterialOf(chatCard), say;
            if (m != null) say = T("material: from matches, bought and sold at the auction house", "素材：对局里打来的，拍卖行能买卖");
            else try { say = ItemDetail(ChatRules, OnlyItem(chatCard)).Replace("   ", "\n"); } catch (ArgumentException) { say = T("this game client does not know that item", "这个版本的游戏认不出这件东西"); }
            GUI.Label(new Rect(r.x, r.y + 32f, r.width, r.height - 32f), say, chatInk);
        }

        /// <summary>一句话里物品的名字：铺底色，点一下看说明。at 是这句话整段字的框，lead 是前面“昵称：”有几个字。要在写字之前调，底色才在字下面。</summary>
        void ChatItemHits(GUIStyle style, Rect at, GUIContent whole, int lead, List<ChatSpan> spans, string[] items)
        {
            foreach (var s in spans)
            {
                string item = items[s.Item]; Color back = ChatItems.MaterialOf(item) != null ? ClayCool : ClayAmber;
                int from = lead + s.From, end = from + s.Length;
                Rect run = default(Rect);
                for (int c = from; c <= end; c++)
                {
                    Vector2 p = style.GetCursorPixelPosition(at, whole, c);
                    if (run.width > 0f && p.y > run.y + 2f)   // 折到下一行：上一行的先画，补上行末那个字的宽（它右边的位置已经算到下一行去了）
                    {
                        string last = whole.text.Substring(c - 1, 1);
                        run.width = Mathf.Min(at.xMax - run.x, run.width + style.CalcSize(new GUIContent(last + last)).x - style.CalcSize(new GUIContent(last)).x);
                        ChatItemHit(run, back, item); run = default(Rect);
                        if (c == end) break;
                    }
                    if (run.width == 0f) run = new Rect(p.x, p.y, 0.01f, style.lineHeight); else run.width = Mathf.Max(run.width, p.x - run.x);
                }
                if (run.width > 0f) ChatItemHit(run, back, item);
            }
        }
        void ChatItemHit(Rect r, Color back, string item)
        {
            if (r.width < 1f) r.width = 1f;
            if (Event.current.type == EventType.Repaint) Fill(r, back);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) chatCard = item;
        }
    }
}
