// 面对面交易的界面（STN-R72.4“面对面交易窗口，不抽税”——照魔兽世界：双方各放东西和钱、都点确认才成交）。规矩在模拟的 Trade.cs、ArenaHost.Trade.cs。
// 站在另一名玩家 5 米以内（空间站、游历；笼子里和对局里没有）：屏幕左边出现“和某某交易”的按钮（不靠快捷键）→ 对方屏幕上出现“某某想和你交易：同意 / 拒绝”
// → 窗口：左边是我给的（素材从仓库出、钱从钱包出、装备只能是背包里带着的），右边是对方给的；谁改了内容两边的确认都取消；两边都确认就成交。走远了窗口自己关。
// 一方 6 个格子（STN-R78“素材按堆，每堆100个，每次交易只有6个格子，和魔兽世界一样”）：一格放一堆素材（最多 100 个）或一件装备；钱不占格子、没有上限。
// 占位画法：素材一行一种、加减按钮；装备一件一个按钮，点一下放进去、再点拿出来；还没画成一格一格的样子。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        int tradeSeqSeen = -1, tradeStateWas; float tradeNoteUntil;
        TradeOffer tradeDraft = new TradeOffer(); readonly List<string> tradeGear = new List<string>();   // 我正要放进去的（装备按文本记）
        int[] tradeHave; long tradeCoins;   // 开窗口时仓库和钱包里有多少（加到头就不让再加）
        readonly byte[] tradeBuf = new byte[4096];

        /// <summary>交易窗口开着：跟前物件的提示条、功能键不画，免得压在窗口上。</summary>
        bool Trading { get { return core != null && core.TradeState == Proto.TradeOpen; } }

        string TradeName(int entity) { return core.NameOf(entity) ?? T("that player", "那名玩家"); }
        string TradeGearLabel(string item) { string top, bottom; ItemLabel(core.Rules, OnlyItem(item), out top, out bottom); return top + " " + bottom; }
        string TradeSaid(string note) { return note == "traded" ? T("traded", "成交了") : ServerSays(note); }

        /// <summary>离我最近、在交易距离以内的另一名玩家（没有是 -1）。</summary>
        int TradeNearest()
        {
            int best = -1; float reach = core.Rules.TradeReach, bestD = reach * reach; Vec2 me = core.Predicted.Pos;
            foreach (var kv in core.Names)
            {
                RemoteEntity e;
                if (kv.Key == core.Entity || !core.GetRemote(kv.Key, clockMs, out e) || !e.Alive || e.Kind != EntityKind.Player) continue;
                float dx = e.Pos.X - me.X, dz = e.Pos.Z - me.Z, d = dx * dx + dz * dz;
                if (d <= bestD) { bestD = d; best = kv.Key; }
            }
            return best;
        }

        void TradeSendOffer()
        {
            var gear = new List<int>();
            foreach (string item in tradeGear) { int k = core.Rules.Equip.CatalogueIndex(item); if (k >= 0) gear.Add(k); }
            tradeDraft.Gear = gear.ToArray();
            NetSend(tradeBuf, core.WriteTradeOffer(tradeBuf, tradeDraft));
        }

        void TradeHud(float w, float h)
        {
            if (core.Rules == null || !core.Rules.Trade || core.Entity < 0 || phase != Phase.Playing) return;
            ClayStyles();
            if (core.TradeSeq != tradeSeqSeen)
            {
                tradeSeqSeen = core.TradeSeq;
                if (core.TradeNote.Length > 0) tradeNoteUntil = Time.unscaledTime + 6f;
                if (core.TradeState == Proto.TradeOpen && tradeStateWas != Proto.TradeOpen)
                {
                    // 窗口刚开：我这边从空的开始；问一次仓库和钱包里有多少
                    tradeDraft = TradeOffer.Nothing(); tradeGear.Clear(); tradeHave = null;
                    StartCoroutine(Http("GET", "/zone?", text => { try { var z = ZoneState.Parse(text); tradeHave = z.Materials; tradeCoins = z.Coins; } catch (System.Exception) { } }, why => { }));
                }
                tradeStateWas = core.TradeState;
            }
            bool said = core.TradeNote.Length > 0 && Time.unscaledTime < tradeNoteUntil;
            if (core.TradeState == Proto.TradeNone)
            {
                if (said) { var note = new Rect(16f, (ChatShown ? Mathf.Min(h - 266f, chatRect.y - 46f) : h - 266f) - 40f, 420f, 34f); Panel(note); GUI.Label(new Rect(note.x + 8f, note.y + 6f, note.width - 16f, 22f), T("trade: ", "交易：") + TradeSaid(core.TradeNote), ink); }
                if (InStationCage || Assembling) return;
                float ty = ChatShown ? Mathf.Min(h - 266f, chatRect.y - 46f) : h - 266f;   // 窗口窄时聊天框往上挪了：按钮放到它上面   // 在拼装台上拼着：那个位置是拼装的按钮
                int near = TradeNearest();
                if (near >= 0 && ClayButton(new Rect(16f, ty, 220f, 40f), T("TRADE with ", "和 ") + TradeName(near) + T("", " 交易"), ClayCool)) NetSend(tradeBuf, core.WriteTradeAsk(tradeBuf, near));
                return;
            }
            if (core.TradeState == Proto.TradeAsked || core.TradeState == Proto.TradeAsking)
            {
                var box = new Rect(w * 0.5f - 200f, 120f, 400f, 96f);
                Panel(box);
                bool asked = core.TradeState == Proto.TradeAsked;
                GUI.Label(new Rect(box.x, box.y + 10f, box.width, 24f), asked ? TradeName(core.TradePartner) + T(" wants to trade with you", " 想和你交易") : T("waiting for ", "等 ") + TradeName(core.TradePartner) + T(" to answer", " 回答……"), inkCentre);
                if (asked)
                {
                    if (ClayButton(new Rect(box.x + 40f, box.y + 46f, 150f, 36f), T("ACCEPT", "同意"), ClayGo)) NetSend(tradeBuf, core.WriteTradeAnswer(tradeBuf, true));
                    if (ClayButton(new Rect(box.x + 210f, box.y + 46f, 150f, 36f), T("decline", "拒绝"))) NetSend(tradeBuf, core.WriteTradeAnswer(tradeBuf, false));
                }
                else if (ClayButton(new Rect(box.x + 125f, box.y + 46f, 150f, 36f), T("cancel", "取消"))) NetSend(tradeBuf, core.WriteTradeCancel(tradeBuf));
                return;
            }
            TradeWindow(w, h, said);
        }

        void TradeWindow(float w, float h, bool said)
        {
            int rows = tradeDraft.Materials.Length;
            var box = new Rect(w * 0.5f - 350f, Mathf.Max(44f, h * 0.5f - 340f), 700f, 540f);   // 九种素材加六件装备要这么高；靠上，不压到护盾条
            Panel(box);
            GUI.Label(new Rect(box.x, box.y + 8f, box.width, 24f), T("trade with ", "和 ") + TradeName(core.TradePartner) + T("", " 交易") + T("   (no tax)", "（不抽税）"), inkCentre);
            float lx = box.x + 14f, rx = box.x + 364f, y = box.y + 40f, half = 322f;
            GUI.Label(new Rect(lx, y, half, 22f), T("you give (from your warehouse)", "我给（从仓库、钱包出）"), inkBold);
            GUI.Label(new Rect(rx, y, half, 22f), T("they give", "对方给") + (core.TradeTheirsOk ? T("   [confirmed]", "   【已确认】") : ""), inkBold);
            y += 26f;
            bool changed = false;
            // 一方 6 个格子（STN-R78，和魔兽世界一样）：一格放一堆素材（最多 100 个）或一件装备；钱不占格子、没有上限
            int stack = core.Rules.TradeStack, slots = core.Rules.TradeSlots;
            var trial = new TradeOffer { Materials = tradeDraft.Materials, Gear = new int[tradeGear.Count] };
            int used = trial.Slots(stack);
            GUI.Label(new Rect(lx + 236f, box.y + 40f, 86f, 22f), T("slots ", "格子 ") + used + "/" + slots, ink);
            for (int m = 0; m < rows; m++)
            {
                int have = tradeHave != null && m < tradeHave.Length ? tradeHave[m] : 0, give = tradeDraft.Materials[m];
                GUI.Label(new Rect(lx, y, 150f, 22f), ShortMaterial(m) + T("  (have ", "（有 ") + have + T(")", "）"), ink);
                if (ClayButton(new Rect(lx + 156f, y, 30f, 22f), "-") && give > 0) { tradeDraft.Materials[m]--; changed = true; }
                GUI.Label(new Rect(lx + 192f, y, 40f, 22f), give.ToString(), inkCentre);
                // 这一种还能加到多少：不超过仓库里有的；格子满了就只能把最后那一堆填满
                int room = used < slots ? ((give + stack - 1) / stack + (slots - used)) * stack : (give + stack - 1) / stack * stack, top = Mathf.Min(have, room);
                if (ClayButton(new Rect(lx + 236f, y, 30f, 22f), "+") && give < top) { tradeDraft.Materials[m]++; changed = true; }
                if (ClayFit(new Rect(lx + 270f, y, 42f, 22f), "+10", Color.white) && give < top) { tradeDraft.Materials[m] = Mathf.Min(top, give + 10); changed = true; }
                int theirs = m < core.TradeTheirs.Materials.Length ? core.TradeTheirs.Materials[m] : 0;
                if (theirs > 0) GUI.Label(new Rect(rx, y, half, 22f), ShortMaterial(m) + " × " + theirs, ink);
                y += 24f;
            }
            GUI.Label(new Rect(lx, y, 150f, 22f), T("coins  (have ", "钱（有 ") + tradeCoins + T(")", "）"), ink);
            if (ClayButton(new Rect(lx + 156f, y, 30f, 22f), "-") && tradeDraft.Coins > 0) { tradeDraft.Coins = System.Math.Max(0, tradeDraft.Coins - 10); changed = true; }
            GUI.Label(new Rect(lx + 188f, y, 46f, 22f), tradeDraft.Coins.ToString(), inkCentre);
            if (ClayFit(new Rect(lx + 236f, y, 30f, 22f), "+10", Color.white) && tradeDraft.Coins < tradeCoins) { tradeDraft.Coins = System.Math.Min(tradeCoins, tradeDraft.Coins + 10); changed = true; }
            if (ClayFit(new Rect(lx + 268f, y, 26f, 22f), "×10", Color.white) && tradeDraft.Coins > 0 && tradeDraft.Coins < tradeCoins) { tradeDraft.Coins = System.Math.Min(tradeCoins, tradeDraft.Coins * 10); changed = true; }
            if (ClayFit(new Rect(lx + 296f, y, 24f, 22f), T("all", "全"), Color.white) && tradeDraft.Coins < tradeCoins) { tradeDraft.Coins = tradeCoins; changed = true; }
            if (core.TradeTheirs.Coins > 0) GUI.Label(new Rect(rx, y, half, 22f), T("coins × ", "钱 × ") + core.TradeTheirs.Coins, ink);
            y += 28f;
            // 装备：只能是背包里带着的（TPL-R151：要给人的先在储物箱取进背包）；试验箱领的临时装备不行
            GUI.Label(new Rect(lx, y, half, 22f), T("gear carried in your pack (tap to add or take back)", "背包里带着的装备（点一下放进去，再点拿出来）"), ink);
            float gy = y + 24f; var left = new List<string>(tradeGear);
            for (int k = 0, shown = 0; k < core.PackGear.Length && shown < slots; k++)
            {
                if (k < core.PackTemp.Length && core.PackTemp[k]) continue;
                string item = core.PackGear[k]; bool inOffer = left.Remove(item);
                if (ClayButton(new Rect(lx, gy + shown * 26f, half - 10f, 24f), TradeGearLabel(item), inOffer) && (inOffer || used < slots)) { if (inOffer) tradeGear.Remove(item); else tradeGear.Add(item); changed = true; }
                shown++;
            }
            for (int k = 0; k < core.TradeTheirs.Gear.Length && k < slots; k++) GUI.Label(new Rect(rx, gy + k * 26f, half, 24f), TradeGearLabel(core.Rules.Equip.Catalogue[core.TradeTheirs.Gear[k]]), ink);
            if (changed) TradeSendOffer();
            float by = box.yMax - 50f;
            if (ClayButton(new Rect(box.x + 14f, by, 200f, 38f), core.TradeMineOk ? T("confirmed: take it back", "已确认：点一下取消确认") : T("CONFIRM", "确认"), core.TradeMineOk ? ClayAmber : ClayGo)) NetSend(tradeBuf, core.WriteTradeConfirm(tradeBuf, !core.TradeMineOk));
            if (ClayButton(new Rect(box.x + 224f, by, 120f, 38f), T("close", "关掉"))) NetSend(tradeBuf, core.WriteTradeCancel(tradeBuf));
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(box.x + 354f, by - 4f, 332f, 46f), said ? TradeSaid(core.TradeNote) : T("it happens when both sides confirm; changing anything clears both confirmations", "两边都确认才成交；谁改了内容，两边的确认都取消"), ink);
            ink.wordWrap = wrap;
        }
    }
}
