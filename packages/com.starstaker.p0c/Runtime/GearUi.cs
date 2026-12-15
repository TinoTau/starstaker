// 装备、背包与仓库的界面（V0.27.2，EQP-27；用户 2026-12-10：“装备和背包界面参考暗黑破坏神系列，仓库界面参考怪物猎人”）。
// 布局：左边是角色身上的七个槽位加副武器（暗黑的人形装备栏），中间是背包的格子（暗黑的背包），右边是仓库（怪物猎人的道具箱：按类别分页的格子）。
// 画风是粘土风的浅色面板，沿用信息界面（HudPve）的那一套；图标还没有，格子里先写字。
// 操作：I 键（触屏右上的 GEAR 按钮）开关。点仓库里的一件：换到身上对应的槽位；点身上的一件：脱下。改动先记在“打算穿成的样子”里，
//       按 APPLY 一次发给服务器——换装只能在堡垒里、共享 60 秒冷却（GDD-05-R008），所以是攒好了一次换。
// 这个界面只读写 ClientCore 里的装备数据（Inventory、Worn、Growth），规则判断全部用模拟核心里的同一份（EquipRules.Check、Totals、SetPieces）。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using GearSlot = StarStaker.Sim.Slot; // P0cApp 里有个叫 Slot 的方法（信息界面的一格），装备槽位的枚举在这里另起一个名字

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        bool gearOpen;
        Loadout pending;                 // 打算穿成的样子
        int pendingSeq = -1;             // 它是按第几次装备回执建的
        int gearTab = (int)GearSlot.Weapon, gearPage;
        string[] invSource; Item[] invItems;   // 仓库清单解析出来的每一件（清单变了才重新解析）
        readonly byte[] gearBuf = new byte[4096];

        static readonly string[] SlotTitlesEn = { "helmet", "necklace", "armor", "gloves", "legs", "shoes", "weapon" };
        static readonly string[] SlotTitlesZh = { "头盔", "项链", "护甲", "手套", "护腿", "鞋", "武器" };
        static readonly string[] AttrZh = { "移动速度", "护盾上限", "护盾恢复", "充能速度", "充能次数", "滞空" };
        static readonly string[] SecondaryZh = { "三角雷", "烟雾弹", "真眼", "屏障", "能量站" };
        static readonly string[] RogZh = { "范围", "速度", "追踪" };
        static readonly string[] UnitEn = { "rifle", "sword", "laser", "grenade", "hammer" }, UnitZh = { "步枪", "单手剑", "激光器", "榴弹炮", "双手锤" };

        // ---- 中文：用随包带的字体（Resources/Fonts 里 Noto Sans SC 的子集）；取不到才试系统字体，再没有就显示英文 ----
        Font cjkFont; bool cjkTried;
        bool Cn { get { return cjkFont != null; } }
        string T(string en, string zh) { return cjkFont != null ? zh : en; }
        string[] SlotTitles { get { return Cn ? SlotTitlesZh : SlotTitlesEn; } }
        string AttrTitle(int a) { return Cn ? AttrZh[a] : Attr.Names[a]; }
        string SecondaryTitle(int k) { return Cn ? SecondaryZh[k] : SecondaryNames[k]; }
        string RogTitle(int d) { return Cn ? RogZh[d] : Rog.Names[d]; }

        void ApplyCjkFont()
        {
            if (!cjkTried)
            {
                cjkTried = true;
                // 随包带的字体（Resources/Fonts，网页版也有）；万一没取到，再试系统里的中文字体
                cjkFont = Resources.Load<Font>("Fonts/NotoSansSC-Regular-GB2312");
                if (cjkFont == null)
                {
                    string[] want = { "Microsoft YaHei", "Microsoft YaHei UI", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC", "Source Han Sans SC", "SimHei", "Heiti SC" };
                    var have = new HashSet<string>(Font.GetOSInstalledFontNames());
                    foreach (string name in want) if (have.Contains(name)) { cjkFont = Font.CreateDynamicFontFromOSFont(name, 14); break; }
                }
            }
            if (cjkFont == null) return;
            ink.font = cjkFont; inkBold.font = cjkFont; inkBig.font = cjkFont; inkCentre.font = cjkFont;
        }

        static readonly string[] SetKeys = { "mine", "smoke", "eye", "barrier", "station" };
        static readonly string[] StatusTitles = { "POISONED", "CLOAKED", "TAGGED", "SHRUNK", "DUEL", "MARKED" }, StatusZh = { "中毒", "迷彩", "被真眼附着", "缩小", "死斗", "被标靶" };
        // 每种状态一种底色，次序同 StatusKind。2026-12-10 试玩发现：原来只有前三种的颜色，身上一出现缩小、死斗、被标靶，界面每帧报数组越界
        static readonly Color[] StatusColors = { new Color(0.62f, 0.85f, 0.45f), new Color(0.8f, 0.8f, 0.86f), new Color(0.95f, 0.8f, 0.4f), new Color(0.75f, 0.7f, 0.95f), new Color(0.95f, 0.6f, 0.55f), new Color(0.95f, 0.7f, 0.85f) };

        string UnitTitle(MatchRuleSet rules, int unit)
        {
            string n = rules.Units[unit].Name; n = n.StartsWith("player-", StringComparison.Ordinal) ? n.Substring(7) : n;
            int k = Array.IndexOf(UnitEn, n);
            return Cn && k >= 0 ? UnitZh[k] : n;
        }
        string SetTitle(Item it) { return it.SetSecondary < 0 ? T("plain", "散件") : (Cn ? SecondaryZh[it.SetSecondary] : SetKeys[it.SetSecondary]) + (it.SetSide == 0 ? "-A" : "-B"); }

        /// <summary>格子里的两行字：这是什么。</summary>
        void ItemLabel(MatchRuleSet rules, Item it, out string top, out string bottom)
        {
            if (it.Slot == GearSlot.Weapon) { top = UnitTitle(rules, it.Unit); bottom = T("rog ", "肉鸽 ") + it.RogRange + "/" + it.RogSpeed + "/" + it.RogTrack; }
            else if (it.Slot == GearSlot.Necklace) { top = it.SetNecklace ? T("set", "套装") : T("trait #", "特性 #") + it.CrossTrait; bottom = it.SetNecklace ? SetTitle(it) : T("3 pts", "3 点"); }
            else { top = "ABC"[it.Grade] + T(" grade", " 档"); bottom = SetTitle(it); }
        }

        /// <summary>一件装备的说明：词条与所属套装。</summary>
        string ItemDetail(MatchRuleSet rules, Item it)
        {
            var sb = new System.Text.StringBuilder(SlotTitles[(int)it.Slot]);
            if (it.Slot == GearSlot.Weapon) sb.Append(": ").Append(UnitTitle(rules, it.Unit)).Append(T(", comes with range ", "，自带 范围 ")).Append(it.RogRange).Append(T(", speed ", "、速度 ")).Append(it.RogSpeed).Append(T(", tracking ", "、追踪 ")).Append(it.RogTrack);
            foreach (var a in it.Affixes) sb.Append("   +").Append(a.Level).Append(' ').Append(AttrTitle(a.Attr));
            if (it.SetSecondary >= 0) sb.Append(T("   set: ", "   套装：")).Append(SetTitle(it));
            if (it.Slot == GearSlot.Necklace && !it.SetNecklace) sb.Append(T("   cross trait #", "   交叉特性 #")).Append(it.CrossTrait).Append(T(" (not in the game yet)", "（效果尚未实现）"));
            return sb.ToString();
        }

        static Item OnlyItem(string text)
        {
            var lo = Loadout.Parse(text);
            foreach (var it in lo.Items) if (it != null) return it;
            throw new ArgumentException("inventory entry '" + text + "' holds no item");
        }

        void SyncGear()
        {
            if (invSource != core.Inventory)
            {
                invSource = core.Inventory;
                invItems = new Item[invSource.Length];
                for (int k = 0; k < invSource.Length; k++) invItems[k] = OnlyItem(invSource[k]);
            }
            if (pending == null || pendingSeq != core.GearSeq)
            {
                pendingSeq = core.GearSeq;
                pending = core.Worn.Length > 0 ? Loadout.Parse(core.Worn) : new Loadout { Secondary = core.Growth.Own ? core.Growth.SecKind : -1 };
            }
        }

        /// <summary>一个可以点的格子：浅色面板、两行字。返回这一帧有没有被点；hover 返回鼠标是不是在上面。</summary>
        bool Cell(Rect r, string top, string bottom, Color tint, out bool hover)
        {
            hover = r.Contains(Event.current.mousePosition);
            Panel(r, hover ? Color.Lerp(tint, ClayAmber, 0.25f) : tint);
            GUI.Label(new Rect(r.x, r.y + 5f, r.width, 18f), top, inkCentre);
            var keep = ink.alignment; ink.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(r.x, r.y + r.height - 23f, r.width, 18f), bottom, ink);
            ink.alignment = keep;
            return GUI.Button(r, GUIContent.none, GUIStyle.none);
        }

        /// <summary>自己身上的状态（中毒、迷彩、被真眼附着）与能量站增益各还剩几秒：一排小牌子，画在护盾条上方。</summary>
        void StatusRow(float w, float h)
        {
            var g = core.Growth;
            if (!g.Seen || !g.Own || g.StatusTicks == null) return;
            int hz = core.Rules.TickHz;
            float x = w * 0.5f - 300f, y = h - 158f;
            if (StatusTitles.Length != (int)StatusKind.Count || StatusZh.Length != (int)StatusKind.Count || StatusColors.Length != (int)StatusKind.Count) throw new InvalidOperationException("the status row needs a title and a colour for each of the " + (int)StatusKind.Count + " statuses");
            for (int k = 0; k < g.StatusTicks.Length; k++)
            {
                if (g.StatusTicks[k] <= 0) continue;
                Panel(new Rect(x, y, 132f, 26f), StatusColors[k]);
                GUI.Label(new Rect(x, y + 3f, 132f, 20f), (Cn ? StatusZh[k] : StatusTitles[k]) + "  " + Mathf.CeilToInt(g.StatusTicks[k] / (float)hz) + T(" s", " 秒"), inkCentre);
                x += 138f;
            }
            if (g.BuffTicks > 0)
            {
                Panel(new Rect(x, y, 132f, 26f), new Color(0.7f, 0.9f, 1f));
                GUI.Label(new Rect(x, y + 3f, 132f, 20f), T("BUFF  ", "增益  ") + Mathf.CeilToInt(g.BuffTicks / (float)hz) + T(" s", " 秒"), inkCentre);
            }
        }

        void GearUi(float w, float h)
        {
            ClayStyles();
            var rules = core.Rules; var g = core.Growth;
            if (!gearOpen || core.Entity < 0 || !g.Seen || !g.Own) return;
            SyncGear();
            int hz = rules.TickHz;
            float x0 = w * 0.5f - 490f, y0 = 60f;
            string detail = "";
            bool hover;

            // ---------------- 左：身上（暗黑式的人形装备栏）----------------
            var body = new Rect(x0, y0, 300f, 530f);
            Panel(body);
            GUI.Label(new Rect(body.x + 14f, body.y + 8f, 200f, 24f), T("EQUIPMENT", "装备"), inkBig);
            // 槽位绕着身体摆：武器在左手，副武器在右手，头、项链、护甲、手套、护腿、鞋从上到下
            Rect[] at =
            {
                new Rect(110f, 40f, 80f, 52f),   // helmet
                new Rect(204f, 60f, 80f, 48f),   // necklace
                new Rect(110f, 98f, 80f, 62f),   // armor
                new Rect(16f, 134f, 80f, 52f),   // gloves
                new Rect(110f, 166f, 80f, 56f),  // legs
                new Rect(110f, 228f, 80f, 50f),  // shoes
                new Rect(16f, 60f, 80f, 68f),    // weapon
            };
            for (int s = 0; s < at.Length; s++)
            {
                var r = new Rect(body.x + at[s].x, body.y + at[s].y, at[s].width, at[s].height);
                var it = pending.Items[s];
                string top = SlotTitles[s], bottom = T("empty", "空");
                if (it != null) ItemLabel(rules, it, out top, out bottom);
                if (Cell(r, top, bottom, it != null ? new Color(1f, 0.95f, 0.8f) : new Color(0.88f, 0.88f, 0.88f), out hover) && it != null) pending.Items[s] = null; // 点一下脱下
                if (hover && it != null) detail = ItemDetail(rules, it) + T("   (click to take off)", "   （点一下脱下）");
            }
            // 副武器：不占七槽（GDD-05-R001.2），点一下换下一种
            var sr = new Rect(body.x + 204f, body.y + 114f, 80f, 72f);
            if (Cell(sr, T("secondary", "副武器"), pending.Secondary < 0 ? T("none", "无") : SecondaryTitle(pending.Secondary), new Color(0.82f, 0.9f, 1f), out hover))
                pending.Secondary = pending.Secondary >= (int)SecondaryKind.Station ? -1 : pending.Secondary + 1;
            if (hover) detail = T("secondary weapon: click to pick the next one. Set effects only count for the secondary you carry.", "副武器：点一下换下一种。套装效果只对当前带的副武器生效。");

            // 六种属性合计
            int[] total = rules.Equip.Totals(pending);
            float ay = body.y + 292f;
            for (int a = 0; a < Attr.All; a++)
            {
                GUI.Label(new Rect(body.x + 16f, ay, 100f, 18f), AttrTitle(a), ink);
                Fill(new Rect(body.x + 118f, ay + 4f, 130f, 10f), ClayGrey);
                Fill(new Rect(body.x + 118f, ay + 4f, 130f * Mathf.Clamp01(total[a] / (float)rules.Equip.AttrMax), 10f), total[a] > rules.Equip.AttrMax ? ClayRed : ClayGreen);
                GUI.Label(new Rect(body.x + 254f, ay, 36f, 18f), total[a].ToString(), inkBold);
                ay += 19f;
            }
            // 套装件数与生效的效果
            int setA, setB;
            rules.Equip.SetPieces(pending, pending.Secondary, out setA, out setB);
            string effects = "";
            if (pending.Secondary >= 0)
                foreach (var row in rules.Growth.Sets)
                    if ((int)row.Kind == pending.Secondary && (row.Set == 0 ? setA : setB) >= row.Pieces) effects += (effects.Length > 0 ? ", " : "") + row.Name;
            GUI.Label(new Rect(body.x + 16f, ay + 4f, 270f, 18f), T("set pieces   A ", "套装件数   A ") + setA + "   B " + setB, inkBold);
            GUI.Label(new Rect(body.x + 16f, ay + 22f, 270f, 36f), effects.Length > 0 ? effects : T("no set effect", "没有生效的套装效果"), ink);

            // 应用：合不合规、能不能在这里换、冷却
            string problem = rules.Equip.Check(pending, rules.Growth);
            string text = pending.ToString();
            bool changed = text != core.Worn && !(core.Worn.Length == 0 && text == "sec:" + (g.SecKind < 0 ? "none" : SetKeys[g.SecKind]));
            bool canApply = problem == null && changed && g.CanSwitch && g.SwitchTicks == 0;
            string button = problem != null ? T("not allowed", "不合规") : !changed ? T("nothing to change", "没有改动") : !g.CanSwitch ? (InStation ? T("only at the storage box", "只能在储物箱旁换") : T("only inside the fortress", "只能在堡垒里换")) : g.SwitchTicks > 0 ? T("wait ", "冷却 ") + Mathf.CeilToInt(g.SwitchTicks / (float)hz) + T(" s", " 秒") : T("APPLY", "换上");
            var ar = new Rect(body.x + 16f, body.y + 478f, 268f, 34f);
            Panel(ar, canApply ? new Color(0.75f, 0.95f, 0.78f) : new Color(0.85f, 0.85f, 0.85f));
            GUI.Label(ar, button, inkCentre);
            if (GUI.Button(ar, GUIContent.none, GUIStyle.none) && canApply) { int n = core.WriteWear(gearBuf, text); sock.Send(gearBuf, n); }
            string note = problem != null ? problem : core.GearResult != WearResult.Ok ? core.GearReason : "";
            if (note.Length > 0)
            {
                var keep = ink.normal.textColor; ink.normal.textColor = ClayRed; bool wrap = ink.wordWrap; ink.wordWrap = true;
                GUI.Label(new Rect(body.x + 16f, body.y + 440f, 268f, 36f), note, ink);
                ink.normal.textColor = keep; ink.wordWrap = wrap;
            }

            // ---------------- 中：背包（暗黑式的格子）----------------
            var bag = new Rect(x0 + 310f, y0, 250f, 530f);
            Panel(bag);
            GUI.Label(new Rect(bag.x + 14f, bag.y + 8f, 200f, 24f), T("BACKPACK", "背包"), inkBig);
            const float cw = 54f, ch = 54f, cg = 4f;
            int cellIndex = 0;
            Func<int, Rect> bagCell = i => new Rect(bag.x + 14f + (i % 4) * (cw + cg), bag.y + 42f + (i / 4) * (ch + cg), cw, ch);
            // 带着的肉鸽元素：三种各最多一个（PVE-88）
            for (int d = 0; d < Rog.Dims; d++)
            {
                if (!g.Carry[d]) continue;
                var r = bagCell(cellIndex++);
                Cell(r, RogTitle(d), T("key ", "键 ") + (d + 1), Color.Lerp(Color.white, RogColors[d], 0.5f), out hover);
                if (hover) detail = Cn ? "肉鸽元素（" + RogTitle(d) + "）：按 " + (d + 1) + " 用在主武器上，" + (d + 4) + " 用在副武器上，" + (d + 7) + " 丢在脚下给队友" : "roguelike element (" + Rog.Names[d] + "): key " + (d + 1) + " uses it on the main weapon, " + (d + 4) + " on the secondary, " + (d + 7) + " drops it for a teammate";
            }
            // 背包里的材料：谁捡归谁，每种占一格（EQP-65）。右键：整堆扔在脚下
            if (g.Materials != null)
                for (int k = 0; k < g.Materials.Length && k < rules.Materials.Length && cellIndex < 28; k++)
                {
                    if (g.Materials[k] <= 0) continue;
                    var r = bagCell(cellIndex++);
                    if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && r.Contains(Event.current.mousePosition))
                    {
                        int nb = core.WriteDropMaterial(gearBuf, k); sock.Send(gearBuf, nb);
                        Event.current.Use();
                    }
                    Cell(r, "x" + g.Materials[k], T("mat", "材料"), Color.Lerp(Color.white, P0cApp.LootColor(rules.MaterialRarity[k]), 0.45f), out hover);
                    if (hover) detail = T("material: ", "材料：") + rules.Materials[k] + " x" + g.Materials[k] + T(" (right-click to drop the pile)", "（右键整堆扔在地上）");
                }
            // 这一局捡到的装备：每件占一格；它们也列在右边的清单里可以穿。右键：扔在脚下
            for (int k = 0; k < core.PackGear.Length && cellIndex < 28; k++)
            {
                int item = core.PackGear[k];
                if (item >= rules.Equip.Catalogue.Length) continue;
                var r = bagCell(cellIndex++);
                var it = OnlyItem(rules.Equip.Catalogue[item]);
                string top, bottom;
                ItemLabel(rules, it, out top, out bottom);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && r.Contains(Event.current.mousePosition))
                {
                    int nb = core.WriteDropGear(gearBuf, item); sock.Send(gearBuf, nb);
                    Event.current.Use();
                }
                Cell(r, top, bottom, Color.Lerp(Color.white, P0cApp.LootColor(rules.Equip.GearRarity(item)), 0.45f), out hover);
                if (hover) detail = ItemDetail(rules, it) + T("   (picked up this match; right-click to drop)", "   （本局捡到；右键扔在地上）");
            }
            for (; cellIndex < 28; cellIndex++) Panel(bagCell(cellIndex), new Color(0.9f, 0.9f, 0.9f)); // 空格子：以后的可使用道具放这里
            GUI.Label(new Rect(bag.x + 14f, bag.y + 456f, 222f, 60f), (core.PackSlots > 0 ? T("used ", "已用 ") + core.PackUsed + " / " + core.PackSlots + T(" slots\n", " 格\n") : "") + T("Full: nothing more can be picked up.", "满了就捡不起来。右键扔在地上。"), ink);

            // ---------------- 右：仓库（怪物猎人式的道具箱：类别页签 + 分页的格子）----------------
            var box = new Rect(x0 + 570f, y0, 410f, 530f);
            Panel(box);
            GUI.Label(new Rect(box.x + 14f, box.y + 8f, 200f, 24f), T("ITEM BOX", "仓库"), inkBig);
            GUI.Label(new Rect(box.x + 200f, box.y + 12f, 200f, 20f), InStation ? (g.CanSwitch ? T("at the storage box", "在储物箱旁") : T("change gear at the storage box in the public hall", "到公共大厅的储物箱旁才能换装备")) : g.CanSwitch ? T("in the fortress", "在堡垒里") : T("not activated out here: equip inside the fortress", "野外未充能激活：回堡垒才能装备"), ink);
            int[] tabs = { (int)GearSlot.Weapon, (int)GearSlot.Helmet, (int)GearSlot.Necklace, (int)GearSlot.Armor, (int)GearSlot.Gloves, (int)GearSlot.Legs, (int)GearSlot.Shoes };
            for (int t = 0; t < tabs.Length; t++)
            {
                var tr = new Rect(box.x + 12f + t * 55.5f, box.y + 40f, 53f, 26f);
                Panel(tr, gearTab == tabs[t] ? ClayAmber : Color.white);
                GUI.Label(tr, SlotTitles[tabs[t]].Substring(0, Mathf.Min(Cn ? 2 : 6, SlotTitles[tabs[t]].Length)), inkCentre);
                if (GUI.Button(tr, GUIContent.none, GUIStyle.none)) { gearTab = tabs[t]; gearPage = 0; }
            }
            var shown = new List<int>();
            for (int k = 0; k < invItems.Length; k++) if ((int)invItems[k].Slot == gearTab) shown.Add(k);
            const int cols = 5, rows = 6, perPage = cols * rows;
            int pages = Mathf.Max(1, (shown.Count + perPage - 1) / perPage);
            gearPage = Mathf.Clamp(gearPage, 0, pages - 1);
            var wornNow = pending.Items[gearTab];
            string wornText = wornNow != null ? OneItemText(wornNow) : "";
            for (int i = 0; i < perPage; i++)
            {
                var r = new Rect(box.x + 12f + (i % cols) * 77.5f, box.y + 74f + (i / cols) * 58f, 74f, 54f);
                int n = gearPage * perPage + i;
                if (n >= shown.Count) { Panel(r, new Color(0.9f, 0.9f, 0.9f)); continue; }
                var it = invItems[shown[n]];
                string top, bottom;
                ItemLabel(rules, it, out top, out bottom);
                bool on = invSource[shown[n]] == wornText;
                // 右键：把这一件扔在脚下（EQP-60，像暗黑那样直接丢在地上；触屏的操作以后统一设置）。穿着的那一件要先脱下
                if (Event.current.type == EventType.MouseDown && Event.current.button == 1 && r.Contains(Event.current.mousePosition))
                {
                    int drop = rules.Equip.CatalogueIndex(invSource[shown[n]]);
                    if (drop >= 0 && !on) { int nb = core.WriteDropGear(gearBuf, drop); sock.Send(gearBuf, nb); }
                    Event.current.Use();
                }
                if (Cell(r, top, bottom, on ? new Color(0.75f, 0.95f, 0.78f) : Color.white, out hover)) pending.Items[gearTab] = on ? null : it; // 点一下穿上（已经穿着的再点是脱下）
                if (hover) detail = ItemDetail(rules, it) + (on ? T("   (on you)", "   （已穿上）") : T("   (click to put on; right-click to drop it on the ground)", "   （点一下穿上；右键扔在地上）"));
            }
            var pr = new Rect(box.x + 12f, box.y + 428f, 60f, 26f); var nr = new Rect(box.x + 338f, box.y + 428f, 60f, 26f);
            Panel(pr); GUI.Label(pr, "<", inkCentre); if (GUI.Button(pr, GUIContent.none, GUIStyle.none)) gearPage--;
            Panel(nr); GUI.Label(nr, ">", inkCentre); if (GUI.Button(nr, GUIContent.none, GUIStyle.none)) gearPage++;
            GUI.Label(new Rect(box.x + 80f, box.y + 431f, 250f, 20f), T("page ", "第 ") + (gearPage + 1) + " / " + pages + T("      ", " 页      ") + shown.Count + T(" items", " 件"), inkCentre);

            // 底部一条：鼠标指着的那一件的说明
            var dr = new Rect(x0, y0 + 538f, 980f, 30f);
            Panel(dr);
            GUI.Label(new Rect(dr.x + 12f, dr.y + 5f, dr.width - 24f, 20f), detail.Length > 0 ? detail : T("I closes this.  Click an item in the box to put it on, click a slot to take it off, then APPLY (inside the fortress only). Right-click drops an item on the ground.", "按 I 关闭。点仓库里的一件穿上，点身上的一件脱下，然后按“换上”（要在堡垒里）。右键把东西扔在地上，别人可以捡。"), ink);
        }

        /// <summary>一件装备单独的文本（与仓库清单里的写法相同）。</summary>
        static string OneItemText(Item it)
        {
            var lo = new Loadout();
            lo.Items[(int)it.Slot] = it;
            return lo.ItemTexts()[0];
        }

        // ---- 触屏：副武器按钮与装备按钮（屏幕坐标，原点左下）----
        Rect SecondaryRect { get { float s = Screen.height * 0.16f; return new Rect(Screen.width - s * 3.75f, s * 0.35f, s, s); } }
        Rect GearRect { get { float s = Screen.height * 0.10f; return new Rect(Screen.width - s * 1.3f, Screen.height - s * 3.2f, s, s); } }
        Rect FlaskRect { get { float s = Screen.height * 0.13f; return new Rect(Screen.width - s * 4.6f, s * 1.9f, s, s); } }
        int secondaryTouch = -1; bool secondarySeen;
    }
}
