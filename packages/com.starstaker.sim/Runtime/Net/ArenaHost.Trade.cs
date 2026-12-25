// 对局宿主：面对面交易的窗口（STN-R72.4；规矩见 Trade.cs 开头）。
// 一个人向跟前的另一个人发起（CTrade TradeAsk）→ 对方同意（TradeAnswer）→ 两边各自往窗口里放素材、钱、背包里的装备（TradeOffer；谁改了内容，双方的确认都取消）
// → 两边都确认（TradeConfirm）就成交：背包里的装备在模拟里换手（Simulation.TradeGear），素材和钱交给服务器一次办完（TradeCommit：两个人的仓库和钱包在同一笔里动，不会只成一半）。
// 走远了、有人离开、进了笼子：窗口关掉。每次状态变了把窗口此刻的样子发给两边（STrade）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public static partial class Proto
    {
        /// <summary>一份出价在线上的写法：u8 素材种数、各 u32 份数；钱（两个 u32：低 32 位、高 32 位——钱没有上限，STN-R78）；u8 装备件数、各一段装备文本。</summary>
        public static void WriteOffer(ref W w, TradeOffer o, string[] catalogue)
        {
            w.U8(o.Materials.Length); foreach (int m in o.Materials) w.U32((uint)m);
            w.U32((uint)(o.Coins & 0xFFFFFFFFL)); w.U32((uint)(o.Coins >> 32));
            w.U8(o.Gear.Length); foreach (int item in o.Gear) w.Str(catalogue[item]);
        }
        /// <summary>读一份出价；装备按文本在这一局的装备表里找（find），找不到的那一件不算。</summary>
        public static TradeOffer ReadOffer(ref R r, Func<string, int> find)
        {
            var o = new TradeOffer { Materials = new int[r.U8()] };
            for (int m = 0; m < o.Materials.Length; m++) { uint v = r.U32(); if (v > 1000000000u) throw new ProtocolException("a trade offers " + v + " of a material"); o.Materials[m] = (int)v; }
            long low = r.U32(), high = r.U32();
            if (high > int.MaxValue) throw new ProtocolException("a trade offers a negative amount of coins");
            o.Coins = low | (high << 32);
            int n = r.U8(); var gear = new List<int>();
            for (int k = 0; k < n; k++) { int item = find(r.Str()); if (item >= 0) gear.Add(item); }
            o.Gear = gear.ToArray();
            return o;
        }
    }

    public sealed partial class ArenaHost
    {
        /// <summary>
        /// 成交时素材和钱由服务器办（按两个人的身份）：a 给出 giveA、b 给出 giveB，两个仓库和钱包在同一笔里动。成了返回 null，不成返回原因（谁的什么不够）——什么都不变。
        /// 不给（测试、单机）：只能换背包里的装备。
        /// </summary>
        public Func<string, TradeOffer, string, TradeOffer, string> TradeCommit;
        /// <summary>第二个人是不是屏蔽了第一个人（按身份；服务器给）：被屏蔽的人发不了交易（先定第 7 条）。</summary>
        public Func<string, string, bool> TradeBlocked;
        /// <summary>成交了几笔（测试、日志看）。</summary>
        public int TradesDone;

        void ReceiveTrade(Session s, ref R r, double nowMs)
        {
            int action = r.U8();
            if (action == Proto.TradeAsk)
            {
                int target = r.U16(); r.Done();
                Session t = null;
                for (int k = 0; k < sessionList.Count; k++) if (sessionList[k].Entity == target && target >= 0) t = sessionList[k];
                string why = t == null ? "that player is not here" : TradeProblem(s, t) ?? (s.TradeWith >= 0 || s.TradeAsk >= 0 ? "you are already trading" : t.TradeWith >= 0 || t.TradeAsk >= 0 || t.TradeAskedBy >= 0 ? "that player is busy" : null);
                if (why == null && TradeBlocked != null && AskYes("asking about blocks", () => TradeBlocked(s.Key, t.Key))) why = "that player is not taking trade requests from you";
                if (why != null) { SendTrade(s, nowMs, why); return; }
                s.TradeAsk = t.Id; t.TradeAskedBy = s.Id;
                SendTrade(s, nowMs, ""); SendTrade(t, nowMs, "");
            }
            else if (action == Proto.TradeAnswer)
            {
                bool yes = r.U8() != 0; r.Done();
                var asker = s.TradeAskedBy >= 0 ? GetSession(s.TradeAskedBy) : null;
                s.TradeAskedBy = -1;
                if (asker == null || asker.TradeAsk != s.Id) { SendTrade(s, nowMs, ""); return; }
                asker.TradeAsk = -1;
                string why = yes ? TradeProblem(asker, s) : "the other player declined";
                if (why == null) { asker.TradeWith = s.Id; s.TradeWith = asker.Id; asker.TradeGive = TradeOffer.Nothing(); s.TradeGive = TradeOffer.Nothing(); asker.TradeOk = s.TradeOk = false; why = ""; }
                SendTrade(asker, nowMs, why); SendTrade(s, nowMs, yes ? why : "");
            }
            else if (action == Proto.TradeOffer)
            {
                var offer = Proto.ReadOffer(ref r, Rules.Equip.CatalogueIndex); r.Done();
                if (offer.Materials.Length != MatchRuleSet.AllMaterials.Length) throw new ProtocolException("a trade offer lists " + offer.Materials.Length + " materials; there are " + MatchRuleSet.AllMaterials.Length);
                var other = s.TradeWith >= 0 ? GetSession(s.TradeWith) : null;
                if (other == null) return;
                // 一方只有 TradeSlots 个格子（STN-R78）：放不下的这一次不算，窗口里还是原来的
                if (offer.Slots(Rules.TradeStack) > Rules.TradeSlots) { SendTrade(s, nowMs, "a trade has " + Rules.TradeSlots + " slots: a stack of up to " + Rules.TradeStack + " of one material or one piece of gear in each"); return; }
                s.TradeGive = offer; s.TradeOk = other.TradeOk = false;   // 任何一方改了内容，双方的确认都取消
                SendTrade(s, nowMs, ""); SendTrade(other, nowMs, "");
            }
            else if (action == Proto.TradeConfirm)
            {
                bool on = r.U8() != 0; r.Done();
                var other = s.TradeWith >= 0 ? GetSession(s.TradeWith) : null;
                if (other == null) return;
                s.TradeOk = on;
                if (s.TradeOk && other.TradeOk) { CommitTrade(s, other, nowMs); return; }
                SendTrade(s, nowMs, ""); SendTrade(other, nowMs, "");
            }
            else if (action == Proto.TradeCancel) { r.Done(); CloseTrade(s, nowMs, "you closed the trade", "the other player closed the trade"); }
            else throw new ProtocolException("trade message names action " + action);
        }

        /// <summary>这两个人此刻能不能交易：这一局让不让、都在场而且活着、都有身份（仓库和钱包按身份存）、在 TradeReach 米以内、都不在笼子里。行返回 null。</summary>
        string TradeProblem(Session a, Session b)
        {
            if (!Rules.Trade) return "there is no trading during a match: trade in the station or while visiting a zone";
            if (a == b) return "that is you";
            if (a.Entity < 0 || b.Entity < 0 || !Sim.E[a.Entity].Alive || !Sim.E[b.Entity].Alive) return "that player is not here";
            if (a.Key == null || b.Key == null) return "both players have to be logged in to trade";
            Vec2 pa = Sim.E[a.Entity].M.Pos, pb = Sim.E[b.Entity].M.Pos; float dx = pa.X - pb.X, dz = pa.Z - pb.Z;
            if (dx * dx + dz * dz > Rules.TradeReach * Rules.TradeReach) return "too far apart: stand within " + Rules.TradeReach.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m of each other";
            if (Rules.StationCage && (StationLayout.InCage(pa) || StationLayout.InCage(pb))) return "there is no trading inside the cage";
            return null;
        }

        void CommitTrade(Session a, Session b, double nowMs)
        {
            if (a.Id > b.Id) { var t = a; a = b; b = t; }   // 先后固定（先连进来的在前）：谁最后点的确认不影响交给服务器的写法
            string why = TradeProblem(a, b) ?? Sim.TradeGearProblem(a.Entity, a.TradeGive, b.Entity, b.TradeGive);
            bool goods = a.TradeGive.Coins > 0 || b.TradeGive.Coins > 0;
            foreach (int m in a.TradeGive.Materials) goods |= m > 0;
            foreach (int m in b.TradeGive.Materials) goods |= m > 0;
            if (why == null && a.TradeGive.Empty && b.TradeGive.Empty) why = "nothing was offered";
            if (why == null && goods) why = TradeCommit == null ? "materials and coins cannot be traded here" : Ask("the trade", () => TradeCommit(a.Key, a.TradeGive, b.Key, b.TradeGive));
            if (why != null)
            {
                a.TradeOk = b.TradeOk = false;   // 没成：窗口留着，确认都取消，告诉两边为什么
                SendTrade(a, nowMs, why); SendTrade(b, nowMs, why);
                return;
            }
            Sim.TradeGear(a.Entity, a.TradeGive, b.Entity, b.TradeGive);   // 背包里的装备换手；记到各人名下由 TrackGear 接着办（和捡、扔一样）
            TradesDone++;
            a.TradeWith = b.TradeWith = -1;
            SendTrade(a, nowMs, "traded"); SendTrade(b, nowMs, "traded");
        }

        /// <summary>关掉 s 的交易（窗口、发出去还没回的、别人发来的）：对方也关。</summary>
        void CloseTrade(Session s, double nowMs, string mine, string theirs)
        {
            foreach (int id in new[] { s.TradeWith, s.TradeAsk, s.TradeAskedBy })
            {
                var o = id >= 0 ? GetSession(id) : null;
                if (o == null) continue;
                if (o.TradeWith == s.Id) o.TradeWith = -1;
                if (o.TradeAsk == s.Id) o.TradeAsk = -1;
                if (o.TradeAskedBy == s.Id) o.TradeAskedBy = -1;
                SendTrade(o, nowMs, theirs);
            }
            bool any = s.TradeWith >= 0 || s.TradeAsk >= 0 || s.TradeAskedBy >= 0;
            s.TradeWith = s.TradeAsk = s.TradeAskedBy = -1;
            if (any) SendTrade(s, nowMs, mine);
        }

        /// <summary>每一步：走远了、对方不在了、进了笼子——关掉（先定第 6 条“走远了交易取消”）。</summary>
        void StepTrades(double nowMs)
        {
            if (!Rules.Trade) return;
            for (int k = 0; k < sessionList.Count; k++)
            {
                var s = sessionList[k];
                int id = s.TradeWith >= 0 ? s.TradeWith : s.TradeAsk;
                if (id < 0) continue;
                var o = GetSession(id);
                string why = o == null ? "the other player left" : TradeProblem(s, o);
                if (why != null) CloseTrade(s, nowMs, why, why);
            }
        }

        /// <summary>把 s 的交易此刻的样子发给他：状态、对方是谁、一句话（为什么关了、为什么没成）；窗口开着时带上两边的出价和确认。</summary>
        void SendTrade(Session s, double nowMs, string note)
        {
            if (!s.Hello) return;
            int id = s.TradeWith >= 0 ? s.TradeWith : s.TradeAsk >= 0 ? s.TradeAsk : s.TradeAskedBy;
            var o = id >= 0 ? GetSession(id) : null;
            int state = o == null ? Proto.TradeNone : s.TradeWith >= 0 ? Proto.TradeOpen : s.TradeAsk >= 0 ? Proto.TradeAsking : Proto.TradeAsked;
            var w = new W(buf);
            w.U8(Proto.STrade); w.U8(state); w.U16(o != null && o.Entity >= 0 ? o.Entity : Proto.NoEntity); w.Str(note ?? "");
            if (state == Proto.TradeOpen)
            {
                Proto.WriteOffer(ref w, s.TradeGive, Rules.Equip.Catalogue); w.U8(s.TradeOk ? 1 : 0);
                Proto.WriteOffer(ref w, o.TradeGive, Rules.Equip.Catalogue); w.U8(o.TradeOk ? 1 : 0);
            }
            SendTo(s, w.N, nowMs);
        }
    }
}
