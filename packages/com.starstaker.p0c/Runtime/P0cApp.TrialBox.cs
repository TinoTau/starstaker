// 试验箱的界面（V0.27.6 第一百七十五、一百七十六节；TPL-R149“装备上的词条都是A档随机出，允许玩家重新随机，肉鸽等级由玩家手动点选”、R156 收藏（愿望单）、R158“试验箱也应该能连接仓库”、
// R165“每个部位独立选择装备，让玩家自己选择哪个部位穿套装……临时装备应该可以放进背包，也就是允许玩家领取多个同部位的，测试属性搭配”）。
// 规矩在模拟的 Simulation.TrialKit.cs，接口是服务器的 /trial，这里只是界面。
//   走到装备制造中心试验区边上的试验箱跟前按 G 打开。两页：
//   领装备：一排副武器（换副武器）；一排七个部位，选一个部位，下面是这个部位能领的（和制作台同一套按钮：主武器五种；防具散件或十套里的哪一套；项链特性或套装），
//           “领一件”——进背包、当场换上（超了属性上限也照换，TPL-R166）；同一个部位可以领好几件，在装备界面里换着穿比属性。主武器、副武器三个方向的肉鸽等级各一排加减，“点上”；
//           “打开背包和仓库”（就是装备界面：试验箱跟前能换装）；“收藏身上这一身”。
//   收藏：一共 20 个编号（TPL-R166“一共只有20个编号，玩家可以把自己选定的一身装备挂在某个编号下”），一个编号一行：“挂上身上这一身”“领取”“清空”。
//   临时装备在背包里，放不进仓库，走出装备制造中心这间房就没了。全是按钮，没有快捷键。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool trialFavPage;                            // 开着的是收藏那一页
        int trialSlot = (int)StarStaker.Sim.Slot.Weapon;   // 领装备页：选的哪个部位（Slot 的序号）
        readonly int[] trialMain = new int[Rog.Dims], trialSecLv = new int[Rog.Dims];
        readonly string[] trialFavs = new string[GearForge.FavoriteSlots];   // 收藏的 20 个编号下各挂着哪一身（下标 0 是 1 号；空着是 null）
        string trialMsg = ""; int trialFavAt;
        string trialWeaponSeen; bool trialMainEdited;   // 主武器那一排跟着身上的武器：换了一把就回到它自带的等级，直到玩家自己加减（STN-R60）

        /// <summary>试验箱的面板刚打开（P0cApp.Station.cs 的 StationThings）。</summary>
        void TrialOpened()
        {
            trialMsg = "";
            trialMainEdited = false; trialWeaponSeen = null;   // 主武器那一排先跟着身上的（TrialKitView）
            for (int d = 0; d < Rog.Dims; d++) { trialMain[d] = core.Growth.Main != null ? core.Growth.Main[d] : 0; trialSecLv[d] = core.Growth.Sec != null ? core.Growth.Sec[d] : 0; }   // 加减从现在身上的等级起
            TrialLoadFavs();
        }

        void TrialPost(string path, string query, Func<string, string> said)
        {
            StartCoroutine(Http("POST", path + "?" + query, text => { trialMsg = said(text); TrialLoadFavs(); },
                why => trialMsg = why));   // 英文原因已经在 Http 里换成中文（ServerSays）
        }

        /// <summary>取一遍收藏（GET /trial/favorites：一行一条“fav 编号 这一身的文本”）。</summary>
        void TrialLoadFavs()
        {
            StartCoroutine(Http("GET", "/trial/favorites?", text =>
            {
                System.Array.Clear(trialFavs, 0, trialFavs.Length);
                foreach (string line in text.Split('\n'))
                {
                    string[] f = line.Split(' '); int slot;
                    if (f.Length == 3 && f[0] == "fav" && int.TryParse(f[1], out slot) && slot >= 1 && slot <= trialFavs.Length) trialFavs[slot - 1] = f[2];
                }
            }, why => trialMsg = why));
        }

        /// <summary>一身写成一行：主武器、副武器、套装几件。读不出来的照抄。</summary>
        string TrialSummary(string loadout)
        {
            try
            {
                var lo = Loadout.Parse(loadout); var weapon = lo.Items[(int)StarStaker.Sim.Slot.Weapon]; int a, b;
                core.Rules.Equip.SetPieces(lo, lo.Secondary, out a, out b);
                return (weapon != null ? UnitTitle(core.Rules, weapon.Unit) : T("no weapon", "没有主武器")) + " · " + (lo.Secondary < 0 ? T("no secondary", "不带副武器") : SecondaryTitle(lo.Secondary))
                    + (a + b > 0 ? " · " + (a > 0 ? "A" + a : "") + (a > 0 && b > 0 ? " + " : "") + (b > 0 ? "B" + b : "") : T(" · no set", " · 没有套装"));
            }
            catch (ArgumentException) { return loadout; }
        }

        void TrialBoxPanel(float w, float h)
        {
            var box = new Rect(24f, 50f, 680f, Mathf.Min(h - 90f, 640f));   // 靠画面左边：画面右上那一大块点不到（TPL-R142），放中间时“关上”“全满”和每排最右边的按钮都落在里面（Unity 查看 r526）
            Panel(box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("TRIAL BOX", "试验箱"), inkBig);
            if (ForgeChoice(T("gear", "领装备"), !trialFavPage, 32f)) panelDo = () => { trialFavPage = false; trialMsg = ""; };
            int kept = 0; foreach (string f in trialFavs) if (f != null) kept++;
            if (ForgeChoice(T("favourites", "收藏") + "（" + kept + " / " + trialFavs.Length + "）", trialFavPage, 32f)) panelDo = () => { trialFavPage = true; trialMsg = ""; };
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) panelDo = CloseStationPanel;
            GUILayout.EndHorizontal();
            GUILayout.Space(4);
            bool wrap = ink.wordWrap, wrapBold = inkBold.wordWrap; ink.wordWrap = inkBold.wordWrap = true;
            if (trialFavPage) TrialFavView(); else TrialKitView();
            if (trialMsg.Length > 0) GUILayout.Label(trialMsg, inkBold);
            ink.wordWrap = wrap; inkBold.wordWrap = wrapBold;
            GUILayout.EndArea();
            PanelDone();
        }

        /// <summary>一排加减：三个方向各一个“− 数 +”，不超过 max。</summary>
        void TrialLevelRow(string title, int[] lv, int max)
        {
            Action edited = () => { if (lv == trialMain) trialMainEdited = true; };
            GUILayout.BeginHorizontal();
            GUILayout.Label(title, ink, GUILayout.Width(70f));
            for (int d = 0; d < Rog.Dims; d++)
            {
                int dim = d;
                GUILayout.Label(RogTitle(d), ink, GUILayout.Width(40f));
                if (GUILayout.Button("-", GUILayout.Width(36f), GUILayout.Height(32))) panelDo = () => { lv[dim] = Mathf.Max(0, lv[dim] - 1); edited(); };
                GUILayout.Label(lv[d].ToString(), inkCentre, GUILayout.Width(28f), GUILayout.Height(32));
                if (GUILayout.Button("+", GUILayout.Width(36f), GUILayout.Height(32))) panelDo = () => { lv[dim] = Mathf.Min(max, lv[dim] + 1); edited(); };
            }
            if (GUILayout.Button(T("max", "全满"), GUILayout.Width(56f), GUILayout.Height(32))) panelDo = () => { for (int d = 0; d < Rog.Dims; d++) lv[d] = max; edited(); };
            GUILayout.EndHorizontal();
        }

        // 领装备页的七个部位（Slot 的序号）
        static readonly int[] TrialSlots = { (int)StarStaker.Sim.Slot.Weapon, (int)StarStaker.Sim.Slot.Helmet, (int)StarStaker.Sim.Slot.Armor, (int)StarStaker.Sim.Slot.Gloves, (int)StarStaker.Sim.Slot.Legs, (int)StarStaker.Sim.Slot.Shoes, (int)StarStaker.Sim.Slot.Necklace };

        /// <summary>这个部位归哪一类（和制作台的三张台子是同一个分法）。</summary>
        static StationUse TrialBench(int slot)
        {
            return slot == (int)StarStaker.Sim.Slot.Weapon ? StationUse.WeaponBench : slot == (int)StarStaker.Sim.Slot.Necklace ? StationUse.NecklaceBench : StationUse.GearBench;
        }

        void TrialKitView()
        {
            // 副武器：不是一件装备，换它就是换装（试验箱跟前能换）
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("secondary", "副武器"), ink, GUILayout.Width(70f));
            int secNow = core.Growth.Own ? core.Growth.SecKind : -1;
            for (int k = -1; k < SetKeys.Length; k++)
                if (ForgeChoice(k < 0 ? T("none", "不带") : SecondaryTitle(k), secNow == k, 34f)) { int pick = k; panelDo = () => { var lo = WornNow(); lo.Secondary = pick; int n = core.WriteWear(gearBuf, lo.ToString()); sock.Send(gearBuf, n); }; }
            GUILayout.EndHorizontal();
            // 部位
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("slot", "部位"), ink, GUILayout.Width(70f));
            foreach (int slot in TrialSlots)
                if (ForgeChoice(SlotTitles[slot], trialSlot == slot, 34f)) { int pick = slot; panelDo = () => { trialSlot = pick; trialSel.Set = -1; trialSel.Kind = Mathf.Max(0, Array.IndexOf(ForgeSlots, (StarStaker.Sim.Slot)pick)); }; }   // 防具：Kind 就是这个部位；主武器、项链：从第一种主武器起
            GUILayout.EndHorizontal();
            var bench = TrialBench(trialSlot);
            ForgeChoices(bench, false, trialSel);
            if (GUILayout.Button(T("TAKE ONE (grade A, random affixes; press again for another)", "领一件（防具 A 档、词条随机；再点一次再领一件）"), GUILayout.Height(40)))
            {
                string order = ForgeOrder(bench, trialSel);
                panelDo = () => TrialPost("/trial/piece", "&order=" + Uri.EscapeDataString(order), text =>
                {
                    string what; try { what = ItemDetail(core.Rules, OnlyItem(text.Trim())); } catch (ArgumentException) { what = text.Trim(); }
                    return T("you are wearing it: ", "领到了，换上了：") + what;
                });
            }
            GUILayout.Label(T("temporary gear sits in your pack (", "临时装备在背包里（已用 ") + core.PackUsed + " / " + core.PackSlots + T(" slots used); it cannot go into the item box and is gone when you leave this room", " 格），放不进仓库，走出这间房就没了"), ink);
            GUILayout.Space(4);
            GUILayout.Label(T("roguelike levels", "肉鸽等级"), ink);
            var weapon = WornNow().Items[(int)StarStaker.Sim.Slot.Weapon]; string weaponText = weapon != null ? EquipRules.TextOf(weapon) : null;
            if (weaponText != trialWeaponSeen) { trialWeaponSeen = weaponText; trialMainEdited = false; }   // 换了一把主武器：等级不继承（STN-R60）
            if (!trialMainEdited && core.Growth.Main != null) for (int d = 0; d < Rog.Dims; d++) trialMain[d] = core.Growth.Main[d];
            TrialLevelRow(T("main", "主武器"), trialMain, core.Rules.Growth.MainMax);
            TrialLevelRow(T("secondary", "副武器"), trialSecLv, core.Rules.Growth.SecMax);
            if (GUILayout.Button(T("SET THESE LEVELS", "点上这些等级"), GUILayout.Height(34)))
            {
                string query = "&main=" + string.Join("-", trialMain) + "&sec=" + string.Join("-", trialSecLv);
                panelDo = () => TrialPost("/trial/rogue", query, text => T("levels set: they go back when you leave this room", "等级点上了：走出这间房就回到装备自带的"));
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(T("OPEN MY PACK AND ITEM BOX", "打开背包和仓库（换着穿、用自己的装备）"), GUILayout.Height(38))) panelDo = () => { CloseStationPanel(); gearOpen = true; };
            if (GUILayout.Button(T("FAVOURITES: SAVE WHAT I WEAR", "收藏身上这一身（到“收藏”页挑编号）"), GUILayout.Height(38))) panelDo = () => { trialFavPage = true; trialMsg = ""; };
            GUILayout.EndHorizontal();
        }

        /// <summary>收藏页：一共 20 个编号（TPL-R166），一页 5 个。每个编号一行：挂着的那一身（空着写“空”），“挂上身上这一身”（原来挂着的换掉）、“领取”、“清空”。</summary>
        void TrialFavView()
        {
            const int perPage = 5;
            int pages = (trialFavs.Length + perPage - 1) / perPage; trialFavAt = Mathf.Clamp(trialFavAt, 0, pages - 1);
            GUILayout.Label(T("20 numbered favourites: hang what you are wearing on a number, take it again later", "一共 20 个编号：把身上这一身挂在某个编号下，以后直接领取"), ink);
            for (int i = trialFavAt * perPage; i < trialFavs.Length && i < (trialFavAt + 1) * perPage; i++)
            {
                int slot = i + 1; string kept = trialFavs[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(slot + T("", " 号"), inkBold, GUILayout.Width(44f), GUILayout.Height(40));
                if (GUILayout.Button(T("SAVE HERE", "挂上身上这一身"), GUILayout.Width(130f), GUILayout.Height(40))) panelDo = () => TrialPost("/trial/favorite", "&slot=" + slot, text => slot + T(": saved", " 号：挂上了"));
                GUI.enabled = kept != null;
                if (GUILayout.Button(T("TAKE", "领取"), GUILayout.Width(64f), GUILayout.Height(40)))
                    panelDo = () => TrialPost("/trial/claim", "&slot=" + slot, text => T("you are wearing it: pieces you do not own are temporary", "穿上了：自己没有的那几件是临时的，走出这间房就没了"));
                if (GUILayout.Button(T("clear", "清空"), GUILayout.Width(56f), GUILayout.Height(40))) panelDo = () => TrialPost("/trial/unfavorite", "&slot=" + slot, text => slot + T(": cleared", " 号：清空了"));
                GUI.enabled = true;
                GUILayout.Label(kept != null ? TrialSummary(kept) : T("(empty)", "（空）"), ink, GUILayout.Height(40));
                GUILayout.EndHorizontal();
            }
            PagerRow(trialFavAt, pages, to => trialFavAt = to);
        }
    }
}
