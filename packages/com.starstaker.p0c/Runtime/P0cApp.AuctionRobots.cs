// 拍卖行里的机器人（V0.27.6 第一百六十五节；TPL-R98“永久机器人和强化机器人……可以放进拍卖行交易”）。一台一笔、一口价（服务器 RobotMarket.cs）。
// 浏览页：分类里多一项“机器人”，清单一行一台，每行一个“购买”。拍卖页：左边可以在“素材 / 机器人”之间换，机器人那一边列出制造箱里能用的各堆，
// 点一堆、定价，“拍卖一台”卖掉那一堆里的一台；右边“我的拍卖”里自己挂着的机器人也能取消。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct AhRobot { public long Order, Price; public int Hours; public bool Mine; public ForgedRobot Robot; }
        readonly List<AhRobot> ahRobots = new List<AhRobot>();
        string ahSellStack; long ahRobotPrice = 100;     // 拍卖页：点中的那一堆、定的价
        int ahRobotPage;                                 // 拍卖页：自己的各堆翻到第几页

        /// <summary>读 /exchange 回的一行 robot-order：挂单号 价钱 mine|other 编号 兵种 主武器 强化词条 肉鸽维度 还剩几小时。</summary>
        void ReadAhRobot(string[] f)
        {
            if (f.Length != 10) return;
            var o = new AhRobot { Mine = f[3] == "mine", Robot = new ForgedRobot { Kind = f[5], Usable = true, Weapon = f[6] == "-" ? "" : f[6], Enhance = f[7] == "-" ? "" : f[7] } };
            if (!long.TryParse(f[1], out o.Order) || !long.TryParse(f[2], out o.Price) || !long.TryParse(f[4], out o.Robot.Id) || !int.TryParse(f[8], out o.Robot.Rog) || !int.TryParse(f[9], out o.Hours)) return;
            ahRobots.Add(o);
        }

        /// <summary>浏览页的机器人清单：物品、单价、卖家，每行一个“购买”（自己的不给买）；一页放不下翻页。</summary>
        void AhRobotRows(float lx, float lw, Rect body)
        {
            const float rowH = 30f;
            GUI.Label(new Rect(lx, body.y, 330f, 26f), T("item", "物品"), inkBold); GUI.Label(new Rect(lx + 340f, body.y, 100f, 26f), T("price", "价钱"), inkBold); GUI.Label(new Rect(lx + 450f, body.y, 90f, 26f), T("seller", "卖家"), inkBold);
            int maxRows = Mathf.Max(1, (int)((body.height - 26f - 36f) / rowH));
            ahPage = Pager(lx, body.yMax - 36f, 30f, ahPage, (ahRobots.Count + maxRows - 1) / maxRows);
            for (int n = ahPage * maxRows, shown = 0; n < ahRobots.Count && shown < maxRows; n++, shown++)
            {
                var o = ahRobots[n]; float y = body.y + 26f + shown * rowH;
                if (shown % 2 == 1) Fill(new Rect(lx - 4f, y, lw + 4f, rowH), new Color(0f, 0f, 0f, 0.05f));
                GUI.Label(new Rect(lx, y, 330f, rowH), StackText(o.Robot).Replace("\n", "  "), ink);
                GUI.Label(new Rect(lx + 340f, y, 100f, rowH), o.Price.ToString(), ink);
                GUI.Label(new Rect(lx + 450f, y, 90f, rowH), o.Mine ? T("you", "我") : T("someone", "别人"), ink);
                long order = o.Order;
                if (!o.Mine && AhTabButton(new Rect(lx + 545f, y + 2f, 90f, rowH - 4f), T("BUY", "购买"), false)) AhPost("/exchange/buy-robot", "&order=" + order, AhSaid);
            }
            if (ahRobots.Count == 0) GUI.Label(new Rect(lx, body.y + 26f, lw, rowH), T("no robots on sale", "没有在卖的机器人"), ink);
        }

        /// <summary>拍卖页左边选了“机器人”：制造箱里能用的各堆（一页 4 堆，2 列；多了翻页），点一堆、定价、拍卖一台。</summary>
        void AhRobotCreate(Rect body, float top)
        {
            const float tw = 136f, th = 64f; const int perPage = 4;
            var stacks = worksStacks.FindAll(s => s.Sample.Usable);
            if (stacks.Count == 0) { GUI.Label(new Rect(body.x, top, 330f, 26f), T("no robot you can sell (make one at the robot works)", "没有可卖的机器人（到机器人制造中心造）"), ink); return; }
            int pages = (stacks.Count + perPage - 1) / perPage; ahRobotPage = Mathf.Clamp(ahRobotPage, 0, pages - 1);
            for (int i = 0; i < perPage && ahRobotPage * perPage + i < stacks.Count; i++)
            {
                var s = stacks[ahRobotPage * perPage + i];
                if (StackTile(new Rect(body.x + (i % 2) * (tw + 6f), top + (i / 2) * (th + 6f), tw, th), s, s.Ids.Count, ahSellStack == s.Key, false, true)) ahSellStack = ahSellStack == s.Key ? null : s.Key;
            }
            float fy = top + 2f * (th + 6f) + 6f;
            ahRobotPage = Pager(body.x, fy, 24f, ahRobotPage, pages);
            if (pages > 1) fy += 28f;
            var pick = stacks.Find(x => x.Key == ahSellStack);
            if (pick == null) { GUI.Label(new Rect(body.x, fy, 330f, 24f), T("pick a stack above: one robot from it goes on sale", "先在上面点一堆：卖其中一台"), ink); return; }
            ahRobotPrice = AhPieceForm(body.x, fy, ahRobotPrice);
            long id = pick.Ids[pick.Ids.Count - 1];
            if (AhTabButton(new Rect(body.x, fy + 92f, 200f, 32f), T("SELL ONE ROBOT", "拍卖一台"), false))
                AhPost("/exchange/sell-robot", "&id=" + id + "&price=" + ahRobotPrice, text => T("the robot is on sale", "机器人挂上了"));
        }

        /// <summary>一件一笔的定价（机器人、装备同一块）：加减 1、10、100，下面写卖掉到手多少。占 88 高。返回改过以后的价。</summary>
        long AhPieceForm(float x, float y, long price)
        {
            GUI.Label(new Rect(x, y + 4f, 90f, 24f), T("price:", "价钱："), ink);
            price = AhStepper(new Rect(x + 90f, y, 230f, 30f), price, 1);
            if (GUI.Button(new Rect(x + 90f, y + 34f, 110f, 26f), "-100")) price = System.Math.Max(1, price - 100);
            if (GUI.Button(new Rect(x + 210f, y + 34f, 110f, 26f), "+100")) price += 100;
            GUI.Label(new Rect(x, y + 64f, 330f, 24f), T("you get ", "卖掉到手 ") + Market.Proceeds(price), ink);
            return price;
        }

        /// <summary>“我的拍卖”里自己挂着的机器人：各加一行（AhMine 画）。</summary>
        void AhMyRobots(List<AhMineLine> into)
        {
            foreach (var o in ahRobots)
                if (o.Mine) into.Add(new AhMineLine { What = StackText(o.Robot).Split('\n')[0], Price = T("price ", "价钱 ") + o.Price, Hours = o.Hours, Path = "/exchange/cancel-robot", Query = "&order=" + o.Order, Said = T("cancelled: the robot is back in your robot box", "取消了：机器人回到制造箱") });
        }
    }
}
