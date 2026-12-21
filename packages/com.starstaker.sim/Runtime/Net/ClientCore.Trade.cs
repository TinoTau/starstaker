// 客户端：面对面交易（STN-R72.4）。发：向一个人发起、回答、换出价、确认、关掉（CTrade）；收：窗口此刻的样子（STrade）。规矩在 Trade.cs、ArenaHost.Trade.cs。
namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        /// <summary>交易的状态（Proto.TradeNone、TradeAsked、TradeAsking、TradeOpen）、对方的实体、服务器说的一句话（为什么关了、为什么没成、“traded”）；每收到一次 TradeSeq 加一。</summary>
        public int TradeState = Proto.TradeNone, TradePartner = -1, TradeSeq; public string TradeNote = "";
        /// <summary>窗口开着时：我放进去的、对方放进去的（装备是这一局装备表里的序号），和两边确认了没有。</summary>
        public TradeOffer TradeMine = new TradeOffer(), TradeTheirs = new TradeOffer(); public bool TradeMineOk, TradeTheirsOk;

        public int WriteTradeAsk(byte[] dst, int entity) { var w = new W(dst); w.U8(Proto.CTrade); w.U8(Proto.TradeAsk); w.U16(entity); return w.N; }
        public int WriteTradeAnswer(byte[] dst, bool yes) { var w = new W(dst); w.U8(Proto.CTrade); w.U8(Proto.TradeAnswer); w.U8(yes ? 1 : 0); return w.N; }
        public int WriteTradeOffer(byte[] dst, TradeOffer offer) { var w = new W(dst); w.U8(Proto.CTrade); w.U8(Proto.TradeOffer); Proto.WriteOffer(ref w, offer, Rules.Equip.Catalogue); return w.N; }
        public int WriteTradeConfirm(byte[] dst, bool on) { var w = new W(dst); w.U8(Proto.CTrade); w.U8(Proto.TradeConfirm); w.U8(on ? 1 : 0); return w.N; }
        public int WriteTradeCancel(byte[] dst) { var w = new W(dst); w.U8(Proto.CTrade); w.U8(Proto.TradeCancel); return w.N; }

        void ReadTrade(ref R r)
        {
            int state = r.U8(), partner = r.U16(); string note = r.Str();
            if (state > Proto.TradeOpen) throw new ProtocolException("a trade message names state " + state);
            if (!Welcomed) throw new ProtocolException("a trade message arrived before the welcome");
            var mine = new TradeOffer(); var theirs = new TradeOffer(); bool mineOk = false, theirsOk = false;
            if (state == Proto.TradeOpen)
            {
                mine = Proto.ReadOffer(ref r, Rules.Equip.CatalogueIndex); mineOk = r.U8() != 0;
                theirs = Proto.ReadOffer(ref r, Rules.Equip.CatalogueIndex); theirsOk = r.U8() != 0;
            }
            r.Done();
            TradeState = state; TradePartner = partner == Proto.NoEntity ? -1 : partner; TradeNote = note;
            TradeMine = mine; TradeTheirs = theirs; TradeMineOk = mineOk; TradeTheirsOk = theirsOk; TradeSeq++;
        }
    }
}
