// 聊天里发物品（STN-R171.3）：输入框旁边的“物品”打开一块清单，点一件就写进输入框（“[名字]”）；收到的话里物品的名字有底色，点一下看说明。
//   清单两页：自己的装备（GET /gear：身上的、背包里的、仓库里的都有）、所有素材（不用自己有，收素材也用得上）。真有没有那件装备由服务器查（ChatApi.cs）。
//   话和物品怎么记在 StarStaker.Sim/ChatItems.cs；清单和说明都画在聊天框上面，和聊天框一起在 ChatPane 里先接点击。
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
        const float ChatOverTall = 236f; const int ChatPickRows = 5;
        bool chatPicking, chatPickMaterials; int chatPickPage; string chatCard;   // chatPicking：清单开着；chatCard：正在看说明的那一件（ChatItems 的写法），null 没开
        Rect chatOver;                                                            // 清单、说明这一次画在哪；没开着是空的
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
        List<string> ChatPickList()
        {
            if (!chatPickMaterials) return gearOwned;
            var all = new List<string>();
            foreach (string n in MaterialNames) all.Add(ChatItems.OfMaterial(n));
            all.Add(ChatItems.OfMaterial(GearForge.ExpeditionItem)); all.Add(ChatItems.OfMaterial(GearForge.RaidItem));
            return all;
        }

        void ChatPickToggle()
        {
            chatCard = null; chatPicking = !chatPicking; chatPickPage = 0;
            if (chatPicking) StartCoroutine(LoadGearStock(why => ChatSay(Reason(why))));
        }
        void ChatOverClose() { chatPicking = false; chatCard = null; }

        /// <summary>点了清单里的一件：名字写到输入框最后。</summary>
        void ChatPick(string item)
        {
            var used = new List<string>(); ChatItems.Pack(chatText, chatPickNames, chatPickItems, used);
            string name = ChatItemName(item);
            if (used.Count >= ChatItems.Max) { ChatSay(T("at most ", "一句话最多放 ") + ChatItems.Max + T(" items in one message", " 件物品")); return; }
            if (chatText.Length + name.Length > ChatLog.TextMax) { ChatSay(T("no room left in this message", "这句话写不下了")); return; }
            chatText += name; chatPickNames.Add(name); chatPickItems.Add(item);
            if (!touchUi) chatWantFocus = chatToEnd = true;   // 接着就能打字；触屏不自己弹键盘
        }

        /// <summary>聊天框上面的清单或说明。chatOver 记下位置：点在上面不算点场地。</summary>
        void ChatOverGui(Rect box)
        {
            chatOver = chatOpen && (chatPicking || chatCard != null) ? new Rect(box.x, Mathf.Max(4f, box.y - ChatOverTall - 4f), box.width, ChatOverTall) : default(Rect);
            if (chatOver.width == 0f) return;
            Panel(chatOver);
            var r = new Rect(chatOver.x + 8f, chatOver.y + 8f, chatOver.width - 16f, chatOver.height - 16f);
            if (ChatKey(new Rect(r.xMax - 50f, r.y, 50f, 24f), T("close", "关上"), ClayOff)) { ChatOverClose(); return; }
            if (chatCard != null) ChatCardGui(r); else ChatPickGui(r);
        }

        void ChatPickGui(Rect r)
        {
            if (ChatKey(new Rect(r.x, r.y, 80f, 24f), T("my gear", "我的装备"), chatPickMaterials ? Color.white : ClayAmber)) { chatPickMaterials = false; chatPickPage = 0; }
            if (ChatKey(new Rect(r.x + 84f, r.y, 80f, 24f), T("materials", "素材"), chatPickMaterials ? ClayAmber : Color.white)) { chatPickMaterials = true; chatPickPage = 0; }
            var list = ChatPickList(); int pages = Mathf.Max(1, (list.Count + ChatPickRows - 1) / ChatPickRows); chatPickPage = Mathf.Clamp(chatPickPage, 0, pages - 1);
            if (list.Count == 0) GUI.Label(new Rect(r.x, r.y + 34f, r.width, 24f), T("no gear", "没有装备"), ink);
            var used = new List<string>(); ChatItems.Pack(chatText, chatPickNames, chatPickItems, used);
            GUI.Label(new Rect(r.x + 170f, r.y, r.xMax - 54f - r.x - 170f, 24f), used.Count + " / " + ChatItems.Max + T("", " 件"), inkCentre);   // 输入框窄，放进去几件看这里
            string pick = null;
            for (int i = 0; i < ChatPickRows && chatPickPage * ChatPickRows + i < list.Count; i++)
                if (ChatKey(new Rect(r.x, r.y + 30f + i * 32f, r.width, 29f), ChatItemName(list[chatPickPage * ChatPickRows + i]), Color.white)) pick = list[chatPickPage * ChatPickRows + i];
            if (pages > 1) chatPickPage = Pager(r.x, r.y + 30f + ChatPickRows * 32f + 2f, 26f, chatPickPage, pages);
            if (pick != null) ChatPick(pick);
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
        void ChatItemHits(Rect at, GUIContent whole, int lead, List<ChatSpan> spans, string[] items)
        {
            foreach (var s in spans)
            {
                string item = items[s.Item]; Color back = ChatItems.MaterialOf(item) != null ? ClayCool : ClayAmber;
                int from = lead + s.From, end = from + s.Length;
                Rect run = default(Rect);
                for (int c = from; c <= end; c++)
                {
                    Vector2 p = chatInk.GetCursorPixelPosition(at, whole, c);
                    if (run.width > 0f && p.y > run.y + 2f)   // 折到下一行：上一行的先画，补上行末那个字的宽（它右边的位置已经算到下一行去了）
                    {
                        string last = whole.text.Substring(c - 1, 1);
                        run.width = Mathf.Min(at.xMax - run.x, run.width + chatInk.CalcSize(new GUIContent(last + last)).x - chatInk.CalcSize(new GUIContent(last)).x);
                        ChatItemHit(run, back, item); run = default(Rect);
                        if (c == end) break;
                    }
                    if (run.width == 0f) run = new Rect(p.x, p.y, 0.01f, chatInk.lineHeight); else run.width = Mathf.Max(run.width, p.x - run.x);
                }
                if (run.width > 0f) ChatItemHit(run, back, item);
            }
        }
        void ChatItemHit(Rect r, Color back, string item)
        {
            if (r.width < 1f) r.width = 1f;
            if (Event.current.type == EventType.Repaint) Fill(r, back);
            if (GUI.Button(r, GUIContent.none, GUIStyle.none)) { chatPicking = false; chatCard = item; }
        }
    }
}
