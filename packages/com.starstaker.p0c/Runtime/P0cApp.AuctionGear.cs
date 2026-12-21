// 拍卖行里的装备（V0.27.6 第一百七十三节；TPL-R149“武器项链装备都可以交易”）。照机器人的做法（P0cApp.AuctionRobots.cs）：一件一笔、一口价（服务器 GearMarket.cs）。
// 浏览页：分类里多一项“装备”，清单一行一件（写出词条），每行一个“购买”。拍卖页：左边可以换到“装备”，列出仓库里自己的装备（身上穿着的、带在背包里的不列），
// 点一件、定价，“拍卖这一件”；右边“我的拍卖”里自己挂着的装备也能取消。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct AhGear { public long Order, Price; public int Hours; public bool Mine; public string Item; }
        readonly List<AhGear> ahGear = new List<AhGear>();
        string ahSellGear; long ahGearPrice = 100;       // 拍卖页：点中的那一件、定的价
        int ahGearPage;                                  // 拍卖页：自己的装备翻到第几页

        /// <summary>读 /exchange 回的一行 gear-order：挂单号 价钱 mine|other 还剩几小时 装备的文本。</summary>
        void ReadAhGear(string[] f)
        {
            if (f.Length != 6) return;
            var o = new AhGear { Mine = f[3] == "mine", Item = f[5] };
            if (!long.TryParse(f[1], out o.Order) || !long.TryParse(f[2], out o.Price) || !int.TryParse(f[4], out o.Hours)) return;
            try { OnlyItem(o.Item); } catch (System.ArgumentException) { return; }   // 认不出来的装备不列
            ahGear.Add(o);
        }

        /// <summary>浏览页的装备清单：物品（词条）、价钱、卖家，每行一个“购买”（自己的不给买）；一页放不下翻页。</summary>
        void AhGearRows(float lx, float lw, Rect body)
        {
            const float rowH = 30f;
            GUI.Label(new Rect(lx, body.y, 430f, 26f), T("item", "物品"), inkBold); GUI.Label(new Rect(lx + 440f, body.y, 70f, 26f), T("price", "价钱"), inkBold); GUI.Label(new Rect(lx + 515f, body.y, 50f, 26f), T("seller", "卖家"), inkBold);
            int maxRows = Mathf.Max(1, (int)((body.height - 26f - 36f) / rowH));
            ahPage = Pager(lx, body.yMax - 36f, 30f, ahPage, (ahGear.Count + maxRows - 1) / maxRows);
            for (int n = ahPage * maxRows, shown = 0; n < ahGear.Count && shown < maxRows; n++, shown++)
            {
                var o = ahGear[n]; float y = body.y + 26f + shown * rowH;
                if (shown % 2 == 1) Fill(new Rect(lx - 4f, y, lw + 4f, rowH), new Color(0f, 0f, 0f, 0.05f));
                GUI.Label(new Rect(lx, y, 430f, rowH), ItemDetail(core.Rules, OnlyItem(o.Item)), ink);
                GUI.Label(new Rect(lx + 440f, y, 70f, rowH), o.Price.ToString(), ink);
                GUI.Label(new Rect(lx + 515f, y, 50f, rowH), o.Mine ? T("you", "我") : T("other", "别人"), ink);
                long order = o.Order;
                if (!o.Mine && AhTabButton(new Rect(lx + 570f, y + 2f, 80f, rowH - 4f), T("BUY", "购买"), false)) AhPost("/exchange/buy-gear", "&order=" + order, AhSaid);
            }
            if (ahGear.Count == 0) GUI.Label(new Rect(lx, body.y + 26f, lw, rowH), T("no gear on sale", "没有在卖的装备"), ink);
        }

        /// <summary>拍卖页左边选了“装备”：仓库里自己的装备（一页 10 件，5 列；身上穿着的、带在背包里的不列），点一件、定价、拍卖这一件。</summary>
        void AhGearCreate(Rect body, float top)
        {
            const float cell = 58f, gap = 4f; bool hover;
            var mine = SpareGear();   // GearUi.cs
            if (mine.Count == 0) { GUI.Label(new Rect(body.x, top, 330f, 26f), T("no gear you can sell (make some at the gear forge)", "没有可卖的装备（到装备制造中心造）"), ink); return; }
            int pages = (mine.Count + 9) / 10; ahGearPage = Mathf.Clamp(ahGearPage, 0, pages - 1);
            for (int i = 0; i < 10 && ahGearPage * 10 + i < mine.Count; i++)
            {
                int k = mine[ahGearPage * 10 + i]; string a1, b1; ItemLabel(core.Rules, invItems[k], out a1, out b1);
                var r = new Rect(body.x + (i % 5) * (cell + gap), top + (i / 5) * (cell + gap), cell, cell);
                if (Cell(r, a1, b1, ahSellGear == invSource[k] ? ClayAmber : new Color(1f, 0.95f, 0.8f), out hover)) ahSellGear = invSource[k];
            }
            float fy = top + 2f * (cell + gap) + 4f;
            ahGearPage = Pager(body.x, fy, 24f, ahGearPage, pages);
            if (pages > 1) fy += 28f;
            if (ahSellGear == null || System.Array.IndexOf(invSource, ahSellGear) < 0) { GUI.Label(new Rect(body.x, fy, 330f, 24f), T("pick a piece above to sell it", "先在上面点一件"), ink); return; }
            bool wrap = ink.wordWrap; ink.wordWrap = true;
            GUI.Label(new Rect(body.x, fy, 330f, 40f), ItemDetail(core.Rules, OnlyItem(ahSellGear)), ink);
            ink.wordWrap = wrap;
            ahGearPrice = AhPieceForm(body.x, fy + 42f, ahGearPrice);
            string item = ahSellGear;
            if (AhTabButton(new Rect(body.x, fy + 134f, 200f, 32f), T("SELL THIS PIECE", "拍卖这一件"), false))
                AhPost("/exchange/sell-gear", "&item=" + System.Uri.EscapeDataString(item) + "&price=" + ahGearPrice, text => { ahSellGear = null; return T("the gear is on sale", "装备挂上了"); });
        }

        /// <summary>“我的拍卖”里自己挂着的装备：各加一行（AhMine 画）。</summary>
        void AhMyGear(List<AhMineLine> into)
        {
            foreach (var o in ahGear)
            {
                if (!o.Mine) continue;
                string a1, b1; var it = OnlyItem(o.Item); ItemLabel(core.Rules, it, out a1, out b1);
                into.Add(new AhMineLine { What = SlotTitles[(int)it.Slot] + " " + a1 + " " + b1, Price = T("price ", "价钱 ") + o.Price, Hours = o.Hours, Path = "/exchange/cancel-gear", Query = "&order=" + o.Order, Said = T("cancelled: the gear is back in your item box", "取消了：装备回到仓库") });
            }
        }
    }
}
