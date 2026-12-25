// 装备制造中心制作区的界面（V0.27.6 第一百七十二节；TPL-R147“装备制作界面也是尽可能简洁，直接与玩家仓库打通，可以直接调取素材进行制作，做完以后选择直接穿上还是放进仓库”）。
// 规矩、配方、随机在模拟包的 GearForge，存档和扣素材在服务器（/gear），这里只是界面。
//   三张台子（主武器台、项链台、装备台，StationProps）：走到跟前用交互键 G 打开，造的是那张台子的那一类。
//   制作：几排按钮选要造什么（哪种主武器、哪个部位、哪一套、项链给哪种主武器用；档次和词条全随机，TPL-R149），一行写要哪些素材、仓库里有多少，一个“制作”按钮；
//         造出来的已经在仓库里了，写出它的词条，两个按钮：“直接穿上”（再发一次换装——台子跟前也算能换装的地方）、“放进仓库”。
//   拆解：列出仓库里这一类的装备（身上穿着的、带在背包里的不列），点一件、再按“拆掉”，写出退了什么。
//   全是按钮，没有快捷键（TPL-R53、R136）。远征材料、团本材料的数目（GET /gear 的第一行）银行的道具页也用这里读的。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using GearSlot = StarStaker.Sim.Slot;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        StationUse forgeBench { get { return stationPanel; } }   // 开着的是哪一张台子的面板
        bool forgeDismantle;              // 开着的是拆解那一页
        /// <summary>“要哪一样”选的是什么：Kind 是哪种主武器或哪个部位（ForgeSlots 的序号）；Set 是哪一套（-1：散件、特性项链；否则 副武器×2+A/B）。</summary>
        sealed class ForgeSel { public int Kind, Set = -1; }
        readonly ForgeSel forgeSel = new ForgeSel(), trialSel = new ForgeSel();   // 制作台选的、试验箱选的：各记各的
        string forgeMade, forgePick;      // 刚造出来、还没选“穿上”还是“放进仓库”的那一件；拆解页点中的那一件
        string forgeMsg = ""; int forgeWearSeq = -1, forgePage;
        int gearExpedition, gearRaid;     // 仓库里的远征材料、远征团本材料
        Action panelDo;                   // 这一帧点的那一下要做的事：等整块面板画完再做（画到一半改了状态，后面的控件数目就和排版那一遍对不上）。制作台、试验箱的面板共用（PanelDone）

        static readonly GearSlot[] ForgeSlots = { GearSlot.Helmet, GearSlot.Armor, GearSlot.Gloves, GearSlot.Legs, GearSlot.Shoes };
        static readonly string[] ForgeSlotKeys = { "helmet", "armor", "gloves", "legs", "shoes" };

        /// <summary>制作台的面板刚打开（P0cApp.Station.cs 的 StationThings）。</summary>
        void ForgeOpened() { forgeMsg = ""; forgeMade = forgePick = null; forgeWearSeq = -1; forgePage = 0; forgeSel.Kind = 0; forgeSel.Set = -1; ForgeLoad(); }

        /// <summary>取一遍仓库：素材（/zone）和远征材料、团本材料（/gear 的第一行）。装备本身不用取——人在站里，仓库清单是服务器当场发来的（core.Inventory）。</summary>
        void ForgeLoad() { StartCoroutine(LoadStock(why => forgeMsg = why)); StartCoroutine(LoadGearStock(why => forgeMsg = why)); }

        /// <summary>GET /gear：第一行“stock expedition-material=几 raid-material=几”，后面一行一件自己的装备（gearOwned：身上、背包、仓库里的都在）。</summary>
        List<string> gearOwned = new List<string>();
        System.Collections.IEnumerator LoadGearStock(Action<string> fail)
        {
            return Http("GET", "/gear?", text =>
            {
                var lines = new List<string>(text.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)); string first = lines[0];
                lines.RemoveAt(0); gearOwned = lines;
                foreach (string f in first.Split(' '))
                {
                    int eq = f.IndexOf('='); int n;
                    if (eq < 0 || !int.TryParse(f.Substring(eq + 1), out n)) continue;
                    if (f.Substring(0, eq) == GearForge.ExpeditionItem) gearExpedition = n; else if (f.Substring(0, eq) == GearForge.RaidItem) gearRaid = n;
                }
            }, fail);
        }

        string ForgeSetKey(int set) { return SetKeys[set / 2] + (set % 2 == 0 ? "-A" : "-B"); }
        string ForgeSetTitle(int set) { return (Cn ? SecondaryZh[set / 2] : SetKeys[set / 2]) + (set % 2 == 0 ? " A" : " B"); }

        /// <summary>选的这一样写成订单（写法见 GearForge.cs 的文件头）。bench：哪一类（主武器、项链、防具）——制作台是它自己那一张，试验箱是选的那个部位所属的那一类。</summary>
        string ForgeOrder(StationUse bench, ForgeSel sel)
        {
            if (bench == StationUse.WeaponBench) return "weapon:" + UnitEn[sel.Kind];
            if (bench == StationUse.NecklaceBench) return sel.Set < 0 ? "necklace:trait:" + UnitEn[sel.Kind] : "necklace:set:" + ForgeSetKey(sel.Set);
            return ForgeSlotKeys[sel.Kind] + ":" + (sel.Set < 0 ? "-" : ForgeSetKey(sel.Set));
        }

        /// <summary>这件装备归不归这张台子管（拆解页只列这一类）。</summary>
        bool ForgeHandles(Item it) { return forgeBench == StationUse.WeaponBench ? it.Slot == GearSlot.Weapon : forgeBench == StationUse.NecklaceBench ? it.Slot == GearSlot.Necklace : it.Slot != GearSlot.Weapon && it.Slot != GearSlot.Necklace; }

        /// <summary>面板画完了：这一帧点的那一下现在做。</summary>
        void PanelDone() { if (panelDo != null) { var act = panelDo; panelDo = null; act(); } }

        /// <summary>一个可以选中的按钮：选中的涂黄。返回这一下是不是点了它。</summary>
        bool ForgeChoice(string text, bool on, float height = 40f)
        {
            var old = GUI.color; if (on) GUI.color = new Color(1f, 0.9f, 0.5f);
            bool hit = GUILayout.Button(text, GUILayout.Height(height));
            GUI.color = old;
            return hit;
        }

        void GearForgePanel(float w, float h)
        {
            // “直接穿上”的回执到了：写出结果
            if (forgeWearSeq >= 0 && core.GearSeq != forgeWearSeq) { forgeWearSeq = -1; forgeMsg = core.GearResult == WearResult.Ok ? T("it is on you now", "穿上了") : T("could not put it on (it is in your item box): ", "没穿上（放在仓库里了）：") + ServerSays(core.GearReason); }
            var box = new Rect(24f, 70f, 660f, Mathf.Min(h - 120f, 560f));   // 靠画面左边：躲开画面右上点不到的那一块（和试验箱的面板一样）
            Panel(box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(forgeBench == StationUse.WeaponBench ? T("MAIN WEAPON BENCH", "主武器台") : forgeBench == StationUse.NecklaceBench ? T("NECKLACE BENCH", "项链台") : T("GEAR BENCH", "装备台"), inkBig);
            if (ForgeChoice(T("make", "制作"), !forgeDismantle, 32f)) panelDo = () => { forgeDismantle = false; forgeMsg = ""; };
            if (ForgeChoice(T("dismantle", "拆解"), forgeDismantle, 32f)) panelDo = () => { forgeDismantle = true; forgeMsg = ""; forgePick = null; };
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) panelDo = CloseStationPanel;
            GUILayout.EndHorizontal();
            GUILayout.Space(6);
            bool wrap = ink.wordWrap, wrapBold = inkBold.wordWrap; ink.wordWrap = inkBold.wordWrap = true;
            if (forgeDismantle) ForgeDismantleView(); else ForgeMakeView();
            if (forgeMsg.Length > 0) GUILayout.Label(forgeMsg, inkBold);
            ink.wordWrap = wrap; inkBold.wordWrap = wrapBold;
            GUILayout.EndArea();
            PanelDone();
        }

        /// <summary>一排五个：哪种主武器，或者哪个部位。</summary>
        void ForgeKindRow(bool slots, bool on, ForgeSel sel)
        {
            GUILayout.BeginHorizontal();
            for (int k = 0; k < 5; k++)
                if (ForgeChoice(slots ? SlotTitles[(int)ForgeSlots[k]] : Cn ? UnitZh[k] : UnitEn[k], on && sel.Kind == k)) { int pick = k; panelDo = () => { sel.Kind = pick; if (!slots) sel.Set = -1; }; }
            GUILayout.EndHorizontal();
        }

        /// <summary>两排各五个：十套里的哪一套（A 一排、B 一排）。</summary>
        void ForgeSetRows(ForgeSel sel)
        {
            for (int side = 0; side < 2; side++)
            {
                GUILayout.BeginHorizontal();
                for (int k = 0; k < SetKeys.Length; k++) if (ForgeChoice(ForgeSetTitle(k * 2 + side), sel.Set == k * 2 + side)) { int pick = k * 2 + side; panelDo = () => sel.Set = pick; }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>
        /// “要哪一样”的那几排按钮（制作台、试验箱共用，选的记在 sel 里）：主武器——五种；项链——特性项链给哪种主武器用、套装项链哪一套；防具——（pickSlot 时先一排五个部位）散件或十套里的哪一套。
        /// </summary>
        void ForgeChoices(StationUse bench, bool pickSlot, ForgeSel sel)
        {
            if (bench == StationUse.WeaponBench) ForgeKindRow(false, true, sel);
            else if (bench == StationUse.NecklaceBench)
            {
                GUILayout.Label(T("trait necklace, for which main weapon:", "特性项链，给哪种主武器用："), ink);
                ForgeKindRow(false, sel.Set < 0, sel);
                GUILayout.Label(T("set necklace, of which set:", "套装项链，哪一套的："), ink);
                ForgeSetRows(sel);
            }
            else
            {
                if (pickSlot) ForgeKindRow(true, true, sel);
                if (ForgeChoice(T("plain piece (no set)", "散件（不属于哪一套）"), sel.Set < 0)) panelDo = () => sel.Set = -1;
                ForgeSetRows(sel);
            }
        }

        /// <summary>翻页的三样“&lt;  1 / 3  &gt;”，GUILayout 排的面板用：点了以后等面板画完再翻（panelDo）。只有一页不画。</summary>
        void PagerRow(int page, int pages, Action<int> turn)
        {
            if (pages <= 1) return;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.Width(60f), GUILayout.Height(32)) && page > 0) panelDo = () => turn(page - 1);
            GUILayout.Label((page + 1) + " / " + pages, inkCentre, GUILayout.Width(80f));
            if (GUILayout.Button(">", GUILayout.Width(60f), GUILayout.Height(32)) && page < pages - 1) panelDo = () => turn(page + 1);
            GUILayout.EndHorizontal();
        }

        /// <summary>同上，按坐标摆的面板用（拍卖行、银行、装备界面）：左上角在 (x, y)，高 height，宽 150。返回翻过以后的页码（夹在 0 到 pages-1）。只有一页不画。别摆在面板右边：画面右边那一块点不到（TPL-R142）。</summary>
        int Pager(float x, float y, float height, int page, int pages)
        {
            page = Mathf.Clamp(page, 0, Mathf.Max(0, pages - 1));
            if (pages <= 1) return page;
            if (ClayButton(new Rect(x, y, 40f, height), "<", page > 0 ? Color.white : ClayOff) && page > 0) page--;
            GUI.Label(new Rect(x + 40f, y, 70f, height), (page + 1) + " / " + pages, inkCentre);
            if (ClayButton(new Rect(x + 110f, y, 40f, height), ">", page < pages - 1 ? Color.white : ClayOff) && page < pages - 1) page++;
            return page;
        }

        void ForgeMakeView()
        {
            ForgeChoices(forgeBench, true, forgeSel);
            // 要哪些素材、仓库里有多少
            string order = ForgeOrder(forgeBench, forgeSel), extra;
            int[] cost = GearForge.Cost(order, MaterialNames.Length, out extra);
            bool enough = true; string needs = "";
            for (int m = 0; m < cost.Length; m++)
            {
                if (cost[m] <= 0) continue;
                int have = m < bankStock.Length ? bankStock[m] : 0; enough &= have >= cost[m];
                needs += (needs.Length > 0 ? T(", ", "、") : "") + ShortMaterial(m) + " x" + cost[m] + T(" (you have ", "（仓库里 ") + have + T(")", "）");
            }
            if (extra != null)
            {
                int have = extra == GearForge.RaidItem ? gearRaid : gearExpedition; enough &= have >= 1;
                needs += T(", ", "、") + (extra == GearForge.RaidItem ? T("raid material", "团本材料") : T("expedition material", "远征材料")) + " x1" + T(" (you have ", "（仓库里 ") + have + T(")", "）");
            }
            GUILayout.Space(6);
            GUILayout.Label(T("needs: ", "要：") + needs + T("   grade and affixes are random", "   档次和词条随机"), ink);
            GUI.enabled = enough;
            if (GUILayout.Button(enough ? T("MAKE", "制作") : T("not enough materials", "素材不够"), GUILayout.Height(48)))
                panelDo = () =>
                {
                    forgeMsg = ""; forgeMade = null;
                    StartCoroutine(Http("POST", "/gear/make?" + "&order=" + Uri.EscapeDataString(order), text => { forgeMade = text.Trim(); ForgeLoad(); }, why => forgeMsg = why));
                };
            GUI.enabled = true;
            if (forgeMade == null) return;
            // 做完：这一件的词条，穿上还是放进仓库（它已经在仓库里了）
            GUILayout.Space(6);
            GUILayout.Label(T("made: ", "造出来了：") + ItemDetail(core.Rules, OnlyItem(forgeMade)), inkBold);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(T("PUT IT ON", "直接穿上"), GUILayout.Height(48))) panelDo = ForgeWear;
            if (GUILayout.Button(T("KEEP IT IN THE ITEM BOX", "放进仓库"), GUILayout.Height(48))) panelDo = () => { forgeMade = null; forgeMsg = T("it is in your item box", "放进仓库了"); };
            GUILayout.EndHorizontal();
        }

        /// <summary>“直接穿上”：现在这一身换上刚造的那一件，发一次换装（和装备界面的“换上”是同一条消息）。</summary>
        void ForgeWear()
        {
            var it = OnlyItem(forgeMade); var lo = WornNow();
            lo.Items[(int)it.Slot] = it; forgeMade = null;
            string problem = core.Rules.Equip.Check(lo, core.Rules.Growth);
            if (problem != null) { forgeMsg = T("could not put it on (it is in your item box): ", "没穿上（放在仓库里了）：") + problem; return; }
            int n = core.WriteWear(gearBuf, lo.ToString()); sock.Send(gearBuf, n);
            forgeWearSeq = core.GearSeq;
        }

        void ForgeDismantleView()
        {
            var mine = SpareGear();   // 身上穿着的、带在背包里的不列（GearUi.cs；Unity 查看 r522：原来把穿着的那一件也列了出来）
            mine.RemoveAll(k => !ForgeHandles(invItems[k]));
            const int cols = 5, perPage = 15;
            int pages = Mathf.Max(1, (mine.Count + perPage - 1) / perPage); forgePage = Mathf.Clamp(forgePage, 0, pages - 1);
            if (mine.Count == 0) GUILayout.Label(T("nothing of this kind in your item box", "仓库里没有这一类的装备"), ink);
            for (int i = forgePage * perPage; i < mine.Count && i < (forgePage + 1) * perPage; i++)
            {
                if (i % cols == 0) GUILayout.BeginHorizontal();
                string top, bottom; ItemLabel(core.Rules, invItems[mine[i]], out top, out bottom);
                if (forgeBench == StationUse.GearBench) top = SlotTitles[(int)invItems[mine[i]].Slot] + " " + top;
                if (ForgeChoice(top + "\n" + bottom, invSource[mine[i]] == forgePick, 48f)) { string pick = invSource[mine[i]]; panelDo = () => { forgePick = pick; forgeMsg = ""; }; }
                if (i % cols == cols - 1 || i == mine.Count - 1 || i == (forgePage + 1) * perPage - 1) { GUILayout.FlexibleSpace(); GUILayout.EndHorizontal(); }
            }
            PagerRow(forgePage, pages, to => forgePage = to);
            if (forgePick == null || Array.IndexOf(invSource, forgePick) < 0) return;   // 没点中，或者点中的那一件已经不在仓库里了
            string item = forgePick;
            GUILayout.Space(6);
            GUILayout.Label(ItemDetail(core.Rules, OnlyItem(item)), ink);
            string back = ForgeBackText(GearForge.DismantleValue(item, MaterialNames.Length));
            if (GUILayout.Button(T("DISMANTLE IT: ", "拆掉这一件：") + (back.Length > 0 ? T("gives back ", "退 ") + back : T("gives nothing back", "不退素材")), GUILayout.Height(48)))
                panelDo = () => StartCoroutine(Http("POST", "/gear/dismantle?" + "&item=" + Uri.EscapeDataString(item),   // 装备文本里的加号在这里写成 %2B
                    text => { forgePick = null; forgeMsg = T("dismantled: ", "拆掉了：") + (back.Length > 0 ? T("got back ", "退了 ") + back : T("nothing came back", "没有退素材")); ForgeLoad(); }, why => forgeMsg = why));
        }

        /// <summary>退的素材写成“名字 x几”。</summary>
        string ForgeBackText(int[] back)
        {
            string s = "";
            for (int m = 0; m < back.Length; m++) if (back[m] > 0) s += (s.Length > 0 ? ", " : "") + ShortMaterial(m) + " x" + back[m];
            return s;
        }
    }
}
