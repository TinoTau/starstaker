// 拍卖行（V0.27.6 第一百六十四节；STN-R08“拍卖行用来下单和交易”；ARC-R339、R340“拍卖行（交易所）的设定都按魔兽世界的来”；
// TPL-R143“银行和拍卖行的功能参考魔兽世界就好，UI也尽可能接近”）。走到拍卖师（占位方块）跟前用交互键打开。
// 样子照魔兽世界的拍卖行：底下两个页签——“浏览”和“拍卖”。
//   浏览：左边一列分类（这里是各种素材），右边是在卖的清单（物品、数量、单价、卖家），从便宜的排起；下面选买几份，点“一口价购买”——从最低价的买起（ARC-R339）。
//   拍卖：左边创建拍卖（从仓库里挑一种素材、几份、单价多少），右边是自己正挂着的，可以取消。
//   机器人、装备也能卖（P0cApp.AuctionRobots.cs、P0cApp.AuctionGear.cs）：浏览页的分类里有“机器人”“装备”，拍卖页左边能换到“机器人”“装备”。
// 底下一直写着自己有多少钱。成交抽税 15%，从卖家所得里扣。买卖的规矩全在服务器（/exchange；Exchange.cs、Market.cs），这里只是界面。
// 数量、价钱用加减按钮，不用键盘打（考虑手机；也免得打字的时候人跟着走）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct AhOrder { public long Id; public int Material, Count, Hours; public long Price; public bool Mine; }

        int ahTab;                 // 0 浏览、1 拍卖
        string ahMsg = "";
        readonly List<AhOrder> ahOrders = new List<AhOrder>();
        int[] ahStock = new int[0]; long ahCoins;
        enum AhCat { Materials, Robots, Gear, Animals, Looks }
        AhCat ahCat; int ahPick = -1;                // 浏览：看哪一类；素材这一类里看哪一种（-1 全部）
        int ahMinePage;                              // “我的拍卖”翻到第几页
        /// <summary>“我的拍卖”里的一行：是什么、价钱、还剩几小时；取消它发哪个请求、成了以后说什么。</summary>
        struct AhMineLine { public string What, Price, Path, Query, Said; public int Hours; }
        int ahBuy = 1;                               // 浏览：买几份
        int ahPage;                                  // 浏览：清单翻到第几页（一页放不下才翻）
        int ahSell = -1, ahSellCount = 1; long ahSellPrice = 10;   // 拍卖：卖哪一种、几份、单价
        int ahSellKind;                              // 拍卖页左边卖的是：0 素材、1 机器人、2 装备

        void AuctionOpened() { RemindPassword("auction"); ahMsg = ""; StartCoroutine(LoadAuction(null)); }   // 拍卖行的面板刚打开

        /// <summary>取一遍在卖的清单和自己的仓库、钱。said 不是 null：取完以后把这句话写在面板上（上一步买卖的结果）。</summary>
        System.Collections.IEnumerator LoadAuction(string said)
        {
            yield return Http("GET", "/exchange?", text =>
            {
                ahOrders.Clear(); ahRobots.Clear(); ahGear.Clear();
                foreach (string line in text.Split('\n'))
                {
                    string[] f = line.Split(' ');
                    if (f[0] == "robot-order") { ReadAhRobot(f); continue; }
                    if (f[0] == "gear-order") { ReadAhGear(f); continue; }
                    if (f.Length != 7 || f[0] != "order") continue;   // order 挂单号 素材 数量 单价 mine|other 还剩几小时
                    var o = new AhOrder { Material = System.Array.IndexOf(MaterialNames, f[2]), Mine = f[5] == "mine" };
                    if (o.Material < 0 || !long.TryParse(f[1], out o.Id) || !int.TryParse(f[3], out o.Count) || !long.TryParse(f[4], out o.Price) || !int.TryParse(f[6], out o.Hours)) continue;
                    ahOrders.Add(o);
                }
                ahOrders.Sort((a, b) => a.Material != b.Material ? a.Material.CompareTo(b.Material) : a.Price != b.Price ? a.Price.CompareTo(b.Price) : a.Id.CompareTo(b.Id));
            }, why => ahMsg = why);
            yield return Http("GET", "/zone?", text => { var z = ZoneState.Parse(text); ahStock = z.Materials; ahCoins = z.Coins; }, why => ahMsg = why);
            WorksAsk("GET", "/robots", "", null);   // 自己制造箱里的各堆（拍卖页卖机器人用）
            if (said != null) ahMsg = said;
        }

        /// <summary>向拍卖行发一个买卖的请求；成了就把服务器回的话写出来、再取一遍清单，不成就写它说的原因。</summary>
        void AhPost(string path, string query, System.Func<string, string> said)
        {
            StartCoroutine(Http("POST", path + "?" + query, text => StartCoroutine(LoadAuction(said(text))), why => ahMsg = why));
        }

        /// <summary>服务器回的那句话写成界面上的话（r513：原来照抄英文）：“bought 2 for 20”“bought a robot for 100”“bought gear for 100”。认不出来的照抄。</summary>
        string AhSaid(string text)
        {
            string[] f = text.Trim().Split(' ');
            if (f.Length == 4 && f[0] == "bought" && f[1] == "gear") return T("bought the gear for ", "买下了这件装备，花了 ") + f[3] + T(": it is in your item box", "：在仓库里");
            if (f.Length == 4 && f[0] == "bought" && f[2] == "for") return f[1] == "0" ? T("bought nothing: not enough coins, or nothing on sale", "一份也没买到：钱不够，或者没有在卖的") : T("bought ", "买到 ") + f[1] + T(" for ", " 份，花了 ") + f[3];
            if (f.Length == 5 && f[0] == "bought" && f[2] == "robot") return T("bought the robot for ", "买下了这台机器人，花了 ") + f[4] + T(": it is in your robot box", "：在制造箱里");
            return T("the auction house says: ", "拍卖行：") + text;
        }

        /// <summary>一排加减：−10 −1 数 +1 +10。返回改过以后的数（不小于 min）。</summary>
        long AhStepper(Rect r, long value, long min)
        {
            float bw = 38f;
            if (GUI.Button(new Rect(r.x, r.y, bw, r.height), "-10")) value -= 10;
            if (GUI.Button(new Rect(r.x + bw + 2f, r.y, bw, r.height), "-1")) value -= 1;
            GUI.Label(new Rect(r.x + 2f * bw + 4f, r.y, r.width - 4f * bw - 8f, r.height), value.ToString(), inkCentre);
            if (GUI.Button(new Rect(r.xMax - 2f * bw - 2f, r.y, bw, r.height), "+1")) value += 1;
            if (GUI.Button(new Rect(r.xMax - bw, r.y, bw, r.height), "+10")) value += 10;
            return value < min ? min : value;
        }

        bool AhTabButton(Rect r, string text, bool on)
        {
            Panel(r, on ? ClayAmber : Color.white); GUI.Label(r, text, inkCentre);
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        void AuctionPanel(float w, float h)
        {
            var box = new Rect(w * 0.5f - 430f, 60f, 860f, Mathf.Min(h - 110f, 540f));
            Panel(box);
            GUI.Label(new Rect(box.x + 16f, box.y + 10f, 300f, 28f), T("AUCTION HOUSE", "拍卖行"), inkBig);
            var close = new Rect(box.xMax - 96f, box.y + 10f, 80f, 30f);
            if (AhTabButton(close, T("close", "关上"), false)) { CloseStationPanel(); return; }
            var body = new Rect(box.x + 16f, box.y + 48f, box.width - 32f, box.height - 48f - 84f);
            if (ahTab == 0) AhBrowse(body); else AhAuctions(body);
            // 底下：页签（魔兽世界的拍卖行页签在窗口底下）、钱、上一步的结果
            float yb = box.yMax - 78f;
            if (AhTabButton(new Rect(box.x + 16f, yb + 40f, 120f, 30f), T("Browse", "浏览"), ahTab == 0)) { ahTab = 0; ahMsg = ""; }
            if (AhTabButton(new Rect(box.x + 142f, yb + 40f, 120f, 30f), T("Auctions", "拍卖"), ahTab == 1)) { ahTab = 1; ahMsg = ""; }
            // 测试用（服务器带 --test-data 才有；开服前关掉）：给自己加钱，再让一个测试卖家每种素材挂几笔
            if (AhTabButton(new Rect(box.x + 276f, yb + 40f, 190f, 30f), T("test: coins + sell orders", "测试：加钱和卖单"), false)) AhPost("/exchange/test-data", "", text => T("test data added", "测试数据加好了"));
            GUI.Label(new Rect(box.xMax - 386f, yb + 44f, 370f, 22f), T("coins: ", "钱：") + ahCoins + T("   (15% cut; listings last ", "   （成交抽税 15%；挂 ") + Market.ListingHours + T(" h)", " 小时）"), inkBold);
            if (ahMsg.Length > 0) GUI.Label(new Rect(box.x + 16f, yb + 8f, box.width - 32f, 24f), ahMsg, inkBold);
        }

        /// <summary>浏览：左边分类，右边清单，下面买。</summary>
        void AhBrowse(Rect body)
        {
            const float catW = 150f, rowH = 26f;
            // 分类：全部素材、每种素材，再是机器人、装备；能源动物（SPC：可以放进交易所用普通货币交易）、外观（玩家上传、AI 识别出来的模型外观）
            // 分类先有（TPL-R146），东西还没有——捕获到的能源动物还不会存下来，外观的上传还没做
            int row = 0;
            System.Func<string, AhCat, int, bool> cat = (title, kind, pick) => AhTabButton(new Rect(body.x, body.y + row++ * (rowH + 2f), catW, rowH), title, ahCat == kind && ahPick == pick);
            System.Action<AhCat, int> choose = (kind, pick) => { ahCat = kind; ahPick = pick; ahBuy = 1; ahPage = 0; };
            if (cat(T("all", "全部"), AhCat.Materials, -1)) choose(AhCat.Materials, -1);
            for (int m = 0; m < MaterialNames.Length; m++) if (cat(ShortMaterial(m), AhCat.Materials, m)) choose(AhCat.Materials, m);
            string[] others = { T("robots", "机器人"), T("gear", "装备"), T("energy animals", "能源动物"), T("model looks", "外观") };
            for (int k = 0; k < others.Length; k++) if (cat(others[k], AhCat.Robots + k, -1)) choose(AhCat.Robots + k, -1);
            float lx = body.x + catW + 12f, lw = body.width - catW - 12f;
            switch (ahCat)
            {
                case AhCat.Robots: AhRobotRows(lx, lw, body); return;
                case AhCat.Gear: AhGearRows(lx, lw, body); return;
                case AhCat.Animals: GUI.Label(new Rect(lx, body.y, lw, 26f), T("no energy animals on sale: caught ones are not stored yet", "没有在卖的能源动物：捕获到的还不会存下来"), ink); return;
                case AhCat.Looks: GUI.Label(new Rect(lx, body.y, lw, 26f), T("no looks on sale: uploading them is not in the game yet", "没有在卖的外观：上传外观还没做"), ink); return;
            }
            // 清单的表头
            // 清单的表头
            GUI.Label(new Rect(lx, body.y, 220f, rowH), T("item", "物品"), inkBold); GUI.Label(new Rect(lx + 230f, body.y, 90f, rowH), T("count", "数量"), inkBold);
            GUI.Label(new Rect(lx + 330f, body.y, 110f, rowH), T("price each", "单价"), inkBold); GUI.Label(new Rect(lx + 450f, body.y, 120f, rowH), T("seller", "卖家"), inkBold);
            int maxRows = Mathf.Max(1, (int)((body.height - rowH - 44f - 32f) / rowH)), shown = 0, seen = 0, onSale = 0; long cheapest = 0;   // 下面留一行给翻页
            foreach (var o in ahOrders)
            {
                if (ahPick >= 0 && o.Material != ahPick) continue;
                if (ahPick >= 0 && !o.Mine) { if (onSale == 0) cheapest = o.Price; onSale += o.Count; }
                int n = seen++;
                if (n < ahPage * maxRows || shown >= maxRows) continue;
                float y = body.y + (shown + 1) * rowH; shown++;
                if (shown % 2 == 0) Fill(new Rect(lx - 4f, y, lw + 4f, rowH), new Color(0f, 0f, 0f, 0.05f));
                GUI.Label(new Rect(lx, y, 220f, rowH), ShortMaterial(o.Material), ink); GUI.Label(new Rect(lx + 230f, y, 90f, rowH), o.Count.ToString(), ink);
                GUI.Label(new Rect(lx + 330f, y, 110f, rowH), o.Price.ToString(), ink); GUI.Label(new Rect(lx + 450f, y, 120f, rowH), o.Mine ? T("you", "我") : T("someone", "别人"), ink);
            }
            if (seen == 0) GUI.Label(new Rect(lx, body.y + rowH, lw, rowH), T("nothing on sale", "没有在卖的"), ink);
            // 一页放不下：清单下面翻页（r513：原来只在表头写“+N”，后面的看不到）
            ahPage = Pager(lx, body.yMax - 92f, 28f, ahPage, (seen + maxRows - 1) / maxRows);   // 清单左边：画面右边那一块点不到（TPL-R142）
            // 买：选了一种才能买，从最低价的买起
            float by = body.yMax - 36f;
            if (ahPick < 0) { GUI.Label(new Rect(lx, by, lw, 30f), T("pick an item on the left to buy it", "在左边挑一种，才能买"), ink); return; }
            GUI.Label(new Rect(lx, by + 4f, 150f, 24f), T("buy how many:", "买几份：") , ink);
            ahBuy = (int)AhStepper(new Rect(lx + 100f, by, 230f, 30f), ahBuy, 1);
            if (AhTabButton(new Rect(lx + 344f, by, 200f, 30f), T("BUYOUT (cheapest first)", "一口价购买（从最便宜的）"), false))
            {
                if (onSale == 0) ahMsg = T("nobody else is selling this", "没有别人在卖这一种");
                else AhPost("/exchange/buy", "&material=" + MaterialNames[ahPick] + "&count=" + ahBuy, AhSaid);
            }
            if (onSale > 0) GUI.Label(new Rect(lx, by - 24f, 400f, 22f), T("cheapest ", "最低 ") + cheapest + T(", on sale ", "，在卖 ") + onSale, ink);
        }

        /// <summary>拍卖：左边创建拍卖，右边自己正挂着的。</summary>
        void AhAuctions(Rect body)
        {
            const float leftW = 330f, rowH = 26f;
            GUI.Label(new Rect(body.x, body.y, 130f, rowH), T("CREATE AUCTION", "创建拍卖"), inkBold);
            string[] kinds = { T("materials", "素材"), T("robots", "机器人"), T("gear", "装备") };
            for (int k = 0; k < kinds.Length; k++) if (AhTabButton(new Rect(body.x + 134f + k * 64f, body.y, 60f, rowH - 2f), kinds[k], ahSellKind == k)) ahSellKind = k;
            if (ahSellKind == 1) AhRobotCreate(body, body.y + rowH + 4f); else if (ahSellKind == 2) AhGearCreate(body, body.y + rowH + 4f); else AhMaterialCreate(body, rowH);
            AhMine(body, leftW, rowH);
        }

        /// <summary>拍卖页左边选了“素材”：从银行里的素材挑一种，定数量、单价。</summary>
        void AhMaterialCreate(Rect body, float rowH)
        {
            const float leftW = 330f, cell = 58f, gap = 4f; bool hover;
            int at = 0;
            for (int m = 0; m < ahStock.Length && at < 10; m++)
            {
                if (ahStock[m] <= 0) continue;
                var r = new Rect(body.x + (at % 5) * (cell + gap), body.y + rowH + 4f + (at / 5) * (cell + gap), cell, cell); at++;
                if (Cell(r, ShortMaterial(m), "x" + ahStock[m], ahSell == m ? ClayAmber : new Color(1f, 0.95f, 0.8f), out hover)) { ahSell = m; ahSellCount = 1; }
            }
            if (at == 0) GUI.Label(new Rect(body.x, body.y + rowH + 4f, leftW, rowH), T("your bank holds nothing to sell", "银行里没有可卖的素材"), ink);
            float fy = body.y + rowH + 4f + 2f * (cell + gap) + 8f;
            if (ahSell >= 0 && ahSell < ahStock.Length && ahStock[ahSell] > 0)
            {
                if (ahSellCount > ahStock[ahSell]) ahSellCount = ahStock[ahSell];
                GUI.Label(new Rect(body.x, fy + 4f, 90f, 24f), T("count:", "数量："), ink);
                ahSellCount = Mathf.Min(ahStock[ahSell], (int)AhStepper(new Rect(body.x + 90f, fy, 230f, 30f), ahSellCount, 1));
                GUI.Label(new Rect(body.x, fy + 40f, 90f, 24f), T("price each:", "单价："), ink);
                ahSellPrice = AhStepper(new Rect(body.x + 90f, fy + 36f, 230f, 30f), ahSellPrice, 1);
                GUI.Label(new Rect(body.x, fy + 72f, leftW, 24f), ShortMaterial(ahSell) + " x" + ahSellCount + T("  total ", "  一共 ") + (ahSellPrice * ahSellCount) + T(", you get ", "，到手 ") + Market.Proceeds(ahSellPrice * ahSellCount), ink);
                if (AhTabButton(new Rect(body.x, fy + 100f, 200f, 32f), T("CREATE AUCTION", "创建拍卖"), false))
                    AhPost("/exchange/sell", "&material=" + MaterialNames[ahSell] + "&count=" + ahSellCount + "&price=" + ahSellPrice, text => T("listed", "挂上了"));
            }
            else GUI.Label(new Rect(body.x, fy, leftW, 24f), T("pick what to sell above", "先在上面挑一种"), ink);
        }

        /// <summary>
        /// “我的拍卖”里的一行（素材、机器人、装备同一个样子）：行首一个“取消”（撤单：这一笔撤下来，东西回到自己手里），后面是什么东西、价钱、还剩几小时。返回是不是点了“取消”。
        /// “取消”放在行首（TPL-R164）：原来在行尾，头几行落在画面右上角点不到的那一块里。
        /// </summary>
        bool AhMineRow(float lx, float y, float rowH, string what, string price, int hours)
        {
            bool hit = AhTabButton(new Rect(lx, y, 70f, rowH - 2f), T("cancel", "取消"), false);
            GUI.Label(new Rect(lx + 78f, y, 150f, rowH), what, ink);
            GUI.Label(new Rect(lx + 228f, y, 220f, rowH), price + T("  ", "  还剩 ") + hours + T(" h left", " 小时"), ink);
            return hit;
        }

        /// <summary>拍卖页右边：自己正挂着的（素材在前，再是机器人、装备），每一笔可以取消；一屏放不下翻页。</summary>
        void AhMine(Rect body, float leftW, float rowH)
        {
            float lx = body.x + leftW + 20f, lw = body.width - leftW - 20f;
            GUI.Label(new Rect(lx, body.y, lw, rowH), T("MY AUCTIONS", "我的拍卖"), inkBold);
            var lines = new List<AhMineLine>();
            foreach (var o in ahOrders)
                if (o.Mine) lines.Add(new AhMineLine { What = ShortMaterial(o.Material) + " x" + o.Count, Price = T("each ", "单价 ") + o.Price, Hours = o.Hours, Path = "/exchange/cancel", Query = "&id=" + o.Id, Said = T("cancelled: the materials are back in your bank", "取消了：素材回到银行") });
            AhMyRobots(lines); AhMyGear(lines);   // P0cApp.AuctionRobots.cs、P0cApp.AuctionGear.cs
            if (lines.Count == 0) { GUI.Label(new Rect(lx, body.y + rowH, lw, rowH), T("you have nothing on sale", "你没有在卖的"), ink); return; }
            int maxRows = Mathf.Max(1, (int)((body.height - rowH - 34f) / (rowH + 2f)));
            ahMinePage = Pager(lx, body.yMax - 30f, 28f, ahMinePage, (lines.Count + maxRows - 1) / maxRows);
            for (int n = ahMinePage * maxRows, shown = 0; n < lines.Count && shown < maxRows; n++, shown++)
            {
                var line = lines[n];
                if (AhMineRow(lx, body.y + rowH + shown * (rowH + 2f), rowH, line.What, line.Price, line.Hours)) AhPost(line.Path, line.Query, text => line.Said);
            }
        }
    }
}
