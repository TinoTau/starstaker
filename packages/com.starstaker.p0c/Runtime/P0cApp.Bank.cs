// 银行（V0.27.6 第一百六十四节；STN-R07“在银行里可以打开仓库，看到自己所有产区的经营状态和仓库”；
// TPL-R143“银行和拍卖行的功能参考魔兽世界就好，UI也尽可能接近”）。走到银行职员（占位方块）跟前用交互键打开。
// 样子照魔兽世界的银行：一块面板，上面写“银行”，中间是一格一格的栏位，底下是钱。
// 仓库是无底的，不用买栏位；不同类型的东西分页放，和怪物猎人的道具箱一样（TPL-R144）：素材、机器人、道具（修理包）、装备、能源动物、外观，一类一个页签，一页放不下就翻页。
// 能源动物（SPC-25：捕获的可以存在仓库里）和外观（玩家上传、AI 识别出来的模型外观）这两类先有页签（TPL-R146）；对局里捕获能源动物是有的，但捕获到的还不会存下来；外观的上传还没做——所以现在这两页是空的。
// 名下各个产区原来在右边一栏（STN-R07）：并到银行里单独的产区管理柜台了（STN-R67.2、STN-R68；P0cApp.ZoneDesk.cs）。
// 道具页除了修理包，还有远征材料、远征团本材料（造套装用，TPL-R150；数目是 GET /gear 的第一行，P0cApp.GearForge.cs 读）。
// 数据都是服务器现成的（/zone、/robots、/gear、/colony；装备是进站时服务器发来的那份清单）；仓库只看、不存取（局外没有背包）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        string bankMsg = "";
        int[] bankStock = new int[0]; long bankCoins;
        int bankTab, bankPage;   // 哪一类（0 素材、1 机器人、2 道具、3 装备、4 能源动物、5 外观）、第几页
        void BankOpened() { bankPage = 0; StartCoroutine(LoadBank()); }   // 银行的面板刚打开

        /// <summary>仓库里的素材和钱（/zone）：银行、装备制作台都看这一份。</summary>
        System.Collections.IEnumerator LoadStock(System.Action<string> fail)
        {
            return Http("GET", "/zone?", text =>
            {
                var z = ZoneState.Parse(text); bankStock = z.Materials; bankCoins = z.Coins;
                for (int m = 0; m < bankStock.Length; m++) if (RobotForge.IsPartMaterial(m) && bankStock[m] > 0) { RemindPassword("parts"); break; }   // 仓库里有了首领部位材料：没设密码的提醒一次（TPL-R176）
            }, fail);
        }

        /// <summary>取一遍：仓库和钱（/zone）、修理包（/robots）、远征材料和团本材料（/gear）。</summary>
        System.Collections.IEnumerator LoadBank()
        {
            bankMsg = T("asking the bank...", "正在向银行查询……");
            bool failed = false;
            yield return LoadStock(why => { bankMsg = why; failed = true; });
            if (!failed) bankMsg = "";
            yield return LoadGearStock(why => bankMsg = why);
            WorksAsk("GET", "/robots", "", null);   // 机器人各堆、修理包数（P0cApp.RobotWorks.cs 的那一份）
        }

        /// <summary>面板底下那一行：说这一页的东西从哪来、到哪买卖（Unity 第二十一次查看：每一页都写着素材那句）。</summary>
        string BankTabHint()
        {
            switch (bankTab)
            {
                case 0: return T("materials come from matches; sell and buy them at the auction house", "素材是对局里打来的；买卖到拍卖行");
                case 1: return T("robots are made at the robot works; sell and buy them at the auction house", "机器人在机器人制造中心造；买卖到拍卖行");
                case 3: return T("gear is made at the gear works; sell and buy it at the auction house", "装备在装备制造中心造；买卖到拍卖行");
                default: return "";
            }
        }

        void BankPanel(float w, float h)
        {
            const float cell = 58f, gap = 4f, BankWidth = 740f; const int cols = 7, rows = 4;   // 740：顶上一排页签和“关上”放得下（右边原来的“我的产区”一栏并到产区管理柜台了）
            float gridW = cols * cell + (cols - 1) * gap;
            var box = new Rect(w * 0.5f - BankWidth * 0.5f, 70f, BankWidth, 60f + rows * (cell + gap) + 70f);
            Panel(box);
            GUI.Label(new Rect(box.x + 16f, box.y + 10f, 300f, 28f), T("BANK", "银行"), inkBig);
            var close = new Rect(box.xMax - 96f, box.y + 10f, 80f, 30f);
            if (ClayButton(close, T("close", "关上"))) { CloseStationPanel(); return; }
            // 页签：一类一个（怪物猎人的道具箱那样分页）
            string[] tabs = { T("materials", "素材"), T("robots", "机器人"), T("items", "道具"), T("gear", "装备"), T("animals", "能源动物"), T("looks", "外观") };
            for (int t = 0; t < tabs.Length; t++)
            {
                var tr = new Rect(box.x + 110f + t * 84f, box.y + 12f, 80f, 26f);
                if (ClayButton(tr, tabs[t], bankTab == t)) { bankTab = t; bankPage = 0; }
            }
            float x0 = box.x + 16f, y0 = box.y + 48f; bool hover; string detail = "";
            int perPage = cols * rows, total = 0;
            if (bankTab == 1)
            {
                // 机器人：一堆一格（格子大，一页 3 列 3 行）
                float tw = (box.width - 32f - 12f) / 3f; const float th = 64f; perPage = 9; total = worksStacks.Count;   // 三格占满面板宽：两行词条放得下、不压右上角的数量（Unity 第二十一次查看：136 宽时字被切掉）
                bankPage = Mathf.Clamp(bankPage, 0, Mathf.Max(0, (total - 1) / perPage));
                for (int i = 0; i < perPage && bankPage * perPage + i < total; i++)
                {
                    var st = worksStacks[bankPage * perPage + i];
                    StackTile(new Rect(x0 + (i % 3) * (tw + 6f), y0 + (i / 3) * (th + 6f), tw, th), st, st.Ids.Count, false, false, false);
                }
                if (total == 0) GUI.Label(new Rect(x0, y0, gridW, 24f), T("no robots: make them at the robot works", "没有机器人：到机器人制造中心造"), ink);
            }
            else
            {
                // 这一类里的每一样：上面一行字、下面一行字、鼠标指着时的说明
                var top = new List<string>(); var bottom = new List<string>(); var say = new List<string>(); var item = new List<string>();   // item：正在聊天时点一下写进话里的那一件；null 发不了
                if (bankTab == 0)
                {
                    for (int m = 0; m < bankStock.Length; m++)
                        if (bankStock[m] > 0) { top.Add(ShortMaterial(m)); bottom.Add("x" + bankStock[m]); say.Add(T("material: ", "素材：") + ShortMaterial(m) + " x" + bankStock[m]); item.Add(ChatItems.OfMaterial(MaterialNames[m])); }
                }
                else if (bankTab == 2)
                {
                    if (worksKits > 0) { top.Add(T("kit", "修理包")); bottom.Add("x" + worksKits); item.Add(null); say.Add(T("repair kits: put them on robots when you load the pods", "修理包：编组运兵舱时装到机器人身上")); }
                    if (gearExpedition > 0) { top.Add(T("exped.", "远征材料")); bottom.Add("x" + gearExpedition); item.Add(ChatItems.OfMaterial(GearForge.ExpeditionItem)); say.Add(T("expedition material: set armor needs it, at the gear bench in the gear forge", "远征材料：造套装的防具要用，到装备制造中心的装备台")); }
                    if (gearRaid > 0) { top.Add(T("raid", "团本材料")); bottom.Add("x" + gearRaid); item.Add(ChatItems.OfMaterial(GearForge.RaidItem)); say.Add(T("raid material: set necklaces need it, at the necklace bench in the gear forge", "远征团本材料：造套装项链要用，到装备制造中心的项链台")); }
                }
                else if (bankTab == 3 && core.Rules != null && core.Inventory != null)
                {
                    SyncGear();
                    foreach (var it in invItems) { item.Add(EquipRules.TextOf(it)); string a1, b1; ItemLabel(core.Rules, it, out a1, out b1); top.Add(a1); bottom.Add(b1); say.Add(ItemDetail(core.Rules, it) + T("   (change gear at the storage box)", "   （换装备到储物箱）")); }
                }
                total = top.Count;
                bankPage = Mathf.Clamp(bankPage, 0, Mathf.Max(0, (total - 1) / perPage));
                if (bankTab == 4) detail = T("energy animals you catch in PvE will be kept here (caught ones are not stored yet)", "能源动物：主动 PvE 里捕获的以后存在这里（现在捕获到的还不会存下来）");
                if (bankTab == 5) detail = T("model looks you upload are kept here (uploading is not in the game yet)", "外观：自己上传、AI 识别出来的模型外观存在这里（上传还没做）");
                for (int i = 0; i < perPage; i++)
                {
                    var r = new Rect(x0 + (i % cols) * (cell + gap), y0 + (i / cols) * (cell + gap), cell, cell);
                    int n = bankPage * perPage + i;
                    if (n >= total) { Panel(r, new Color(0.9f, 0.9f, 0.9f)); continue; }
                    if (Cell(r, top[n], bottom[n], bankTab == 2 ? ClayCool : new Color(1f, 0.95f, 0.8f), out hover) && item[n] != null) ChatTook(item[n]);
                    if (hover) detail = item[n] != null ? ChatTip(say[n]) : say[n];
                }
            }
            // 翻页（一页放不下才有）
            int pages = Mathf.Max(1, (total + perPage - 1) / perPage);
            bankPage = Pager(x0 + gridW - 150f, y0 + rows * (cell + gap) + 4f, 24f, bankPage, pages);
            float yb = y0 + rows * (cell + gap) + 6f;
            GUI.Label(new Rect(x0, yb, gridW, 22f), T("coins: ", "钱：") + bankCoins, inkBold);
            // 测试用（服务器带 --test-data 才有；开服前关掉）：装备页上领一小份测试装备（五种主武器各一把、一套三角雷 A 套；领过的不再给，TPL-R153）——真玩家的装备库里只有自己的装备（TPL-R150）
            var tg = new Rect(x0 + 150f, yb, 200f, 22f);
            if (bankTab == 0)
            {
                // 测试用：每种素材 +50（/zone/test-materials，原来只在产区面板里有）：空间站打不到首领，用它看“有了首领部位材料”时的提醒设密码（TPL-R176）
                if (ClayButton(tg, T("test: +50 of each material", "测试：每种素材 +50"))) StartCoroutine(Http("POST", "/zone/test-materials?", text => StartCoroutine(LoadBank()), why => bankMsg = why));
            }
            if (bankTab == 3)
            {
                if (ClayButton(tg, T("test: grant the test gear", "测试：领测试装备")))
                    StartCoroutine(Http("POST", "/gear/test-grant?", text => { bankMsg = T("test gear granted: ", "测试装备领到了：") + text + T(" items", " 件"); StartCoroutine(LoadGearStock(why => bankMsg = why)); }, why => bankMsg = why));   // 这个入口还补远征材料、团本材料：领完重读一遍，道具页当场看得到
            }
            GUI.Label(new Rect(x0, yb + 24f, box.width - 32f, 22f), detail.Length > 0 ? detail : bankMsg.Length > 0 ? bankMsg : bankTab == 1 || bankTab > 3 ? BankTabHint() : chatFocused ? ChatTip("") : BankTabHint(), ink);
        }
    }
}
