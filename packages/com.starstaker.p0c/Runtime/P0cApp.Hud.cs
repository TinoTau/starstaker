// 对局里的信息界面（代码审查 2026-12-14：从 P0cApp.cs 里拆出来，原样搬过来）：粘土风格的面板与样式、底部的技能栏、PvE 的对局状态与战果、
// 头顶数字、屏幕边缘的方向标、小地图。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ------------------------------------------------------------------ 对局信息界面（粘土风格的占位，UI-01）
        // 布局参照用户给的截图：左上对局状态，顶部居中堡垒与首领，右上战果，屏幕边缘精英与首领的方向，底部居中护盾与带按键的格子，右下按键提示与小地图，左下消息。
        static readonly Color Cream = new Color(0.957f, 0.937f, 0.902f), Ink = new Color(0.141f, 0.137f, 0.169f), InkSoft = new Color(0.333f, 0.325f, 0.373f);
        static readonly Color ClayGreen = new Color(0.184f, 0.561f, 0.357f), ClayAmber = new Color(0.851f, 0.651f, 0.169f), ClayRed = new Color(0.788f, 0.282f, 0.231f), ClayBlue = new Color(0.239f, 0.435f, 0.839f), ClayGrey = new Color(0.725f, 0.702f, 0.651f);
        GUIStyle ink, inkBold, inkBig, inkCentre, panelStyle;
        Texture2D panelTex;

        /// <summary>圆角、深色描边的浅色面板贴图（九宫格拉伸）。</summary>
        static Texture2D RoundedTex(int size, float radius, float edge)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Max(0f, Mathf.Abs(x - half) - (half - radius)), qy = Mathf.Max(0f, Mathf.Abs(y - half) - (half - radius));
                    float d = Mathf.Sqrt(qx * qx + qy * qy) - radius; // 到圆角矩形边界的距离：负的在里面
                    float a = Mathf.Clamp01(0.5f - d);
                    Color c = d > -edge ? Ink : Cream;
                    t.SetPixel(x, y, new Color(c.r, c.g, c.b, a));
                }
            t.Apply();
            return t;
        }

        void ClayStyles()
        {
            if (panelStyle != null && panelTex != null) return;
            panelTex = RoundedTex(40, 12f, 2f);
            panelStyle = new GUIStyle { border = new RectOffset(14, 14, 14, 14) };
            panelStyle.normal.background = panelTex;
            // 字不裁剪（中文字体的行高比框高，原来上下被切掉）；鼠标移上去、按住时字的颜色不变（默认会变成白色，在浅色底上看不见）
            ink = new GUIStyle(GUI.skin.label) { fontSize = 13, clipping = TextClipping.Overflow }; ink.normal.textColor = Ink;
            ink.hover.textColor = ink.active.textColor = ink.focused.textColor = Ink;
            inkBold = new GUIStyle(ink) { fontStyle = FontStyle.Bold };
            inkBig = new GUIStyle(inkBold) { fontSize = 18 };
            inkCentre = new GUIStyle(inkBold) { alignment = TextAnchor.MiddleCenter };
            ApplyCjkFont();
        }

        void Panel(Rect r) { Panel(r, Color.white); }
        void Panel(Rect r, Color tint)
        {
            var c = GUI.color; GUI.color = tint;
            GUI.Box(r, GUIContent.none, panelStyle);
            GUI.color = c;
        }

        void Fill(Rect r, Color col)
        {
            var c = GUI.color; GUI.color = col;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = c;
        }

        /// <summary>一行“名称 数值”。</summary>
        void Row(float x, ref float y, float w, string label, string value)
        {
            var c = ink.normal.textColor; ink.normal.textColor = InkSoft;
            GUI.Label(new Rect(x, y, 80f, 20f), label, ink);
            ink.normal.textColor = c;
            GUI.Label(new Rect(x + 78f, y, w - 78f, 20f), value, inkBold);
            y += 20f;
        }

        /// <summary>底部的一格：上面是名字，中间是数值，下面是按键。</summary>
        void Slot(Rect r, string title, string value, string key, Color tint)
        {
            Panel(r, tint);
            GUI.Label(new Rect(r.x, r.y + 4f, r.width, 18f), title, inkCentre);
            var big2 = inkBig.alignment; inkBig.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(r.x, r.y + 22f, r.width, 26f), value, inkBig);
            inkBig.alignment = big2;
            if (key.Length > 0)
            {
                var kr = new Rect(r.x + r.width * 0.5f - 22f, r.y + r.height - 24f, 44f, 18f);
                Fill(kr, Ink); Fill(new Rect(kr.x + 2f, kr.y + 2f, kr.width - 4f, kr.height - 4f), Color.white);
                GUI.Label(kr, key, inkCentre);
            }
        }



        /// <summary>底部居中的护盾条与带按键的格子（闪避、副武器、肉鸽三维、主武器、血瓶）。开了局内成长的对局都画：PvE，以及开了成长的 PvP。</summary>
        void HudBar(float w, float h)
        {
            var rules = core.Rules; var g = core.Growth; int hz = rules.TickHz;
            if (core.Entity >= 0)
            {
                var def = rules.Units[core.Unit];
                var wpn = rules.Weapons[def.Weapon];
                float bx = w * 0.5f - 300f;
                Panel(new Rect(bx, h - 126f, 600f, 30f));
                GUI.Label(new Rect(bx + 12f, h - 121f, 60f, 20f), T("shield", "护盾"), inkBold);
                Fill(new Rect(bx + 66f, h - 117f, 440f, 12f), ClayGrey);
                float maxShield = core.OwnMaxShield; // 自己的属性等级随快照下发；别人头顶的护盾条用服务器算好的比例（Shield01 = 护盾 ÷ 那个人的上限）
                Fill(new Rect(bx + 66f, h - 117f, 440f * Mathf.Clamp01(core.Shield / maxShield), 12f), ClayBlue);
                GUI.Label(new Rect(bx + 512f, h - 121f, 84f, 20f), Mathf.CeilToInt(core.Shield) + " / " + Mathf.RoundToInt(maxShield), inkBold);

                float sx = bx + 14f, sy = h - 88f;
                const float sw = 76f, gap = 8f;
                if (Driving && def.Vehicle != null) { VehicleSlots(sx, sy, sw, gap); return; }   // 开着车：载具自己的格子（ARC-R291）
                int dodge = core.Predicted.DodgeCd;
                Slot(new Rect(sx, sy, sw, sw), T("dodge", "闪避"), dodge > 0 ? (dodge / (float)hz).ToString("F1") : T("ready", "就绪"), "Shift", dodge > 0 ? new Color(0.85f, 0.85f, 0.85f) : Color.white);
                sx += sw + gap;
                if (g.Seen && g.Own)
                {
                    string sec = g.SecKind < 0 ? T("none", "无") : g.Charges + " / " + rules.Equip.Capacity(rules.Growth.Capacity((SecondaryKind)g.SecKind), g.Attrs != null ? g.Attrs[Attr.ChargeCount] : 0);
                    if (g.SecKind >= 0 && g.Charges == 0 && g.ReadyTicks > 0) sec = Mathf.CeilToInt(g.ReadyTicks / (float)hz) + " s";
                    Slot(new Rect(sx, sy, sw, sw), g.SecKind < 0 ? T("secondary", "副武器") : SecondaryTitle(g.SecKind), sec, "F", g.SecKind >= 0 && g.Charges > 0 ? new Color(1f, 0.93f, 0.75f) : Color.white);
                    sx += sw + gap + 10f;
                    for (int d = 0; d < Rog.Dims; d++)
                    {
                        // 带着元素的那一格用那个维度的颜色提示：按键即用
                        Color tint = g.Carry[d] ? Color.Lerp(Color.white, RogColors[d], 0.45f) : Color.white;
                        Slot(new Rect(sx, sy, sw, sw), RogTitle(d), "Lv " + g.Main[d] + (g.BuffTicks > 0 ? "+" : ""), (d + 1).ToString(), tint);
                        if (g.Carry[d]) Fill(new Rect(sx + sw - 16f, sy + 6f, 10f, 10f), RogColors[d]);
                        sx += sw + gap;
                    }
                    sx += 10f;
                }
                // 换弹中（原来八角笼左下角的 RELOADING）写在主武器那一格里
                bool reloading = wpn.MagSize > 0 && core.Predicted.AttackCd > wpn.CooldownSec * hz + 1 && wpn.ReloadSec > 0f && core.Predicted.AttackCd > wpn.HeavyCooldownSec * hz + 1;
                string ammo = reloading ? T("reloading", "换弹中") : wpn.MagSize > 0 ? (core.Predicted.Ammo == 0 ? wpn.MagSize : core.Predicted.Ammo) + " / " + wpn.MagSize : wpn.HeatMax > 0 ? "heat " + core.Predicted.Heat : "-";
                Slot(new Rect(sx, sy, sw, sw), wpn.Name, ammo, "", Color.white);
                if (rules.Growth.Enabled)
                {
                    // 血瓶（EQP-33）：剩几次；正在喝的时候变色
                    sx += sw + gap;
                    bool drinking = core.Predicted.FlaskLeft > 0;
                    Slot(new Rect(sx, sy, sw, sw), T("flask", "血瓶"), core.Predicted.FlaskCharges + " / " + rules.Growth.Flask.Charges, "R", drinking ? new Color(1f, 0.75f, 0.75f) : core.Predicted.FlaskCharges > 0 ? new Color(1f, 0.9f, 0.9f) : new Color(0.85f, 0.85f, 0.85f));
                }
            }
        }

        /// <summary>PvE 对局的信息界面。</summary>
        bool depositTap;   // 这一帧要按一下交互（投入素材）：G 键或屏幕上的按钮（下一帧 ReadInput 里发出去）
        void HudPve(float w, float h)
        {
            ClayStyles();
            var pv = core.Pve;
            var rules = core.Rules;
            var g = core.Growth;
            int hz = rules.TickHz, left = pv.TicksLeft / hz;
            bool over = pv.Phase == PvePhase.Won || pv.Phase == PvePhase.Lost || pv.Phase == PvePhase.TimeUp || pv.Phase == PvePhase.Draw;
            if (Event.current.type == EventType.Repaint) ChiefNames(w, h);   // 先画：首领走到面板后面时，头顶的名字被面板盖住，不压在面板的字上（r345）

            // ---- 左上：对局状态 ----
            Panel(new Rect(12f, 12f, 244f, 124f));
            float y = 22f;
            int bars = pv.BarId == null ? 0 : pv.Bars;   // 在场的首领几只（每只一条血条）
            bool natives = rules.Pve.HasNativeFort;   // 进攻占领有土著堡垒的产区（TPL-R55）：首领是驻军，守在指挥室旁，不是倒计时登场
            if (rules.Pve.Pvp) ZonePvpRows(ref y, left);   // 产区 PvP：攻守、决战、外墙、船（P0cApp.ZonePvp.cs）
            else
            {
                Row(24f, ref y, 220f, T("civ", "文明"), rules.Pve.CivLevel + "  " + rules.Landform);
                Row(24f, ref y, 220f, T("time left", "剩余时间"), rules.Pve.Timed ? (left / 60).ToString("00") + ":" + (left % 60).ToString("00") : T("no limit", "不限时"));   // 有土著堡垒的占领局不限时（TPL-R55）
                Row(24f, ref y, 220f, T("chief", "首领"), natives ? (pv.Phase == PvePhase.None ? "waiting" : bars > 0 ? T("guarding", "守着指挥室") : T("defeated", "打死了"))
                    : pv.Phase == PvePhase.Swarm ? "in " + Clock(Mathf.Max(0, left - (int)rules.Pve.BossLastSec)) : pv.Phase == PvePhase.Boss ? "ON THE FIELD" : pv.Phase == PvePhase.None ? "waiting" : "-");
                Row(24f, ref y, 220f, T("monsters", "怪物"), pv.Monsters.ToString());
            }
            if (!SquadMatch) Row(24f, ref y, 220f, T("robots", "机器人"), pv.Robots + " / " + rules.Pods.TotalUnits + (rules.Pve.Pvp ? T("   pods ", "   可投 ") : "   pod ") + pv.PodWaiting);   // 小队没有机器人：这一行是旗（ZonePvpRows）

            // ---- 顶部居中：堡垒的八个象限；首领在场时每只一条血条 ----
            const float BossBarStep = 40f;   // 每条首领血条（名字一行、条一行）占多高
            float colW = TopColumnW(w), cx = w * 0.5f - colW * 0.5f, inner = colW - 28f;   // 夹在左上、右上两块面板中间，窄的时候跟着变窄（Unity 查看 r564）
            if (!(rules.Pve.Pvp && !PvpHoldsFort))   // 产区 PvP 的进攻方不看这一条（TPL-R89“3不留”）：左上角的“外墙 N / M”够了；双船两边都没有堡垒，也不看
            {
            const float CellTagRow = 16f;   // 格子下面一行字：每座设施的种类（Unity 查看 r568：格子窄时一个字都没有）
            Panel(new Rect(cx, 12f, colW, 54f + CellTagRow + bars * BossBarStep));
            topColumnBottom = 12f + 54f + CellTagRow + bars * BossBarStep;
            bool narrow = colW < 460f;   // 窄的时候标题、电力都写短的（Unity 查看 r568：“堡垒建筑 31 / 31”和“电力 1000 / 需要 144”叠在一起）
            // 每栋数一遍：自己这边立着几栋、共几栋（土著的不算）；土著的外墙、设施各还有几栋没拿下（Simulation.NativeBuildingTaken，和胜负同一条）
            int standing = 0, mine = 0, wallsLeft = 0, facilitiesLeft = 0;
            var terrain = core.Terrain;
            for (int k = 0; k < pv.FortBuilding01.Length; k++)
            {
                bool native = terrain != null && terrain.HasFort && k < terrain.FortBuildings && terrain.FortBuildingIsNative(k);
                var down = pv.FortDown != null && k < pv.FortDown.Length ? pv.FortDown[k] : StarStaker.Sim.BuildingDown.None;
                if (native) { var u = terrain.Fort.Units[k]; if (!Simulation.NativeBuildingTaken(u, pv.FortBuilding01[k] > 0f, down)) { if (u.Class == StarStaker.Sim.PartClass.Wall) wallsLeft++; else facilitiesLeft++; } continue; }
                mine++;
                if (pv.FortBuilding01[k] > 0f) standing++;
            }
            // 占领无主产区（TPL-R16）：没有堡垒，要守的是那艘运输船
            // 船边投入素材也给一个按钮（TPL-R20 的投入键；TPL-R30、R53 考虑手机）：和停车场的提示按钮同一个位置的画法
            if (core.Rules.Pve.Ship && AtClaimShip && GUI.Button(new Rect(w * 0.5f - 200f, h - 230f, 400f, 34f), T("put your materials into the ship (G)", "把背包里的素材投进运输船（G）"))) depositTap = true;
            if (core.Rules.Pve.Ship && pv.FortBuilding01.Length == 0) GUI.Label(new Rect(cx + 14f, 18f, 220f, 20f), (AtClaimShip ? T("G: put your materials into the ship", "G：把背包里的素材投进运输船") : T("keep your ship alive", "守住运输船：被打掉算失败")), inkBold);
            else if (natives) GUI.Label(new Rect(cx + 14f, 18f, 340f, 20f), T("to take: walls ", "还没拿下：外墙 ") + wallsLeft + T(", facilities ", " 段、设施 ") + facilitiesLeft + T("", " 座") + T("   yours ", "   你的 ") + standing + "/" + mine, inkBold);   // 拿下土著堡垒就赢（TPL-R04、R55）
            else GUI.Label(new Rect(cx + 14f, 18f, 220f, 20f), (narrow ? T("buildings ", "建筑 ") : T("fortress buildings  ", "堡垒建筑  ")) + standing + " / " + mine, inkBold);
            // 供电与耗电（统一架构 A3）：耗电超过供电时有建筑被断电。靠右写，窄的时候不压左边那一句
            float pw = natives || narrow ? 120f : 200f;
            GUI.Label(new Rect(cx + colW - 14f - pw, 18f, pw, 20f), narrow ? T("power ", "电 ") + pv.PowerSupply + "/" + pv.PowerDemand : T("power  ", "电力  ") + pv.PowerSupply + " / " + T("needed ", "需要 ") + pv.PowerDemand, inkBold);
            // 一格一格：外墙合成一格（自己的一格、土著的一格：写着立着几段、有几段在建、断电、被渗透），每座设施一格（写着种类和状态）。
            // 原来每栋一格：加建过的堡垒三十多栋，一格十几个像素，写不下字，看不出哪格是哪栋（Unity 查看 r564）
            var cells = FortCells(pv);
            int spans = 0; foreach (var c0 in cells) spans += c0.Span;
            float slot = Mathf.Min(62f, inner / Mathf.Max(1, spans)), tagFree = 0f, cellX = cx + 14f;
            for (int k = 0; k < cells.Count; k++)
            {
                var cell = cells[k];
                var r = new Rect(cellX, 42f, slot * cell.Span - 4f, 12f); cellX += slot * cell.Span;
                Fill(r, ClayGrey);
                if (cell.Fill > 0f) Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(cell.Fill), r.height), cell.Colour);
                bool roomy = slot >= 40f;
                if (cell.Tag.Length > 0 && (roomy || cell.Span > 1 || (cell.Urgent && r.x >= tagFree))) { GUI.Label(new Rect(r.x + 2f, 38f, Mathf.Max(r.width + 30f, 96f), 18f), cell.Tag, ink); tagFree = r.x + Mathf.Max(r.width + 4f, roomy ? 0f : 96f); }
                if (cell.Span == 1 && !roomy && cell.Short.Length > 0) GUI.Label(new Rect(r.x, 56f, Mathf.Max(r.width + 4f, 16f), 18f), cell.Short, ink);   // 格子窄：下面写一个字的种类
            }
            // 在场的每一只首领一条血条，标着它的名字（ARC-R508；名字见 ChiefName）。不显示部位的进度（ARC-R507：按怪物猎人的来，看护甲掉没掉、尾巴断没断）
            for (int k = 0; k < bars; k++)
            {
                float by = 58f + CellTagRow + k * BossBarStep;
                GUI.Label(new Rect(cx + 14f, by, 300f, 20f), ChiefName(pv.BarIndex[k]) + "   " + Mathf.RoundToInt(pv.Bar01[k] * 100f) + "%", inkBold);
                Fill(new Rect(cx + 14f, by + 22f, inner, 12f), ClayGrey);
                Fill(new Rect(cx + 14f, by + 22f, inner * Mathf.Clamp01(pv.Bar01[k]), 12f), ClayRed);
            }
            }

            // ---- 右上：战果 ----
            int mats = 0;
            if (g.Seen && g.Materials != null) for (int k = 0; k < g.Materials.Length; k++) mats += g.Materials[k];
            int stored = 0;   // 存进指挥室储物箱的（ARC-R363）
            if (g.Seen && g.Stored != null) for (int k = 0; k < g.Stored.Length; k++) stored += g.Stored[k];
            Panel(new Rect(w - 256f, 12f, 244f, 84f));
            y = 22f;
            Row(w - 244f, ref y, 220f, T("kills", "击杀"), core.M.Kills + "  (team " + pv.Kills + ")");
            Row(w - 244f, ref y, 220f, T("materials", "材料"), mats.ToString() + (stored > 0 ? T("  (+" + stored + " stored)", "（箱里 " + stored + "）") : "") + (g.Seen && g.Coins > 0 ? T("   coins ", "   货币 ") + g.Coins : ""));
            Row(w - 244f, ref y, 220f, T("animals", "能源动物"), pv.Captured.ToString());

            // ---- 屏幕边缘：画面外的精英、首领、能源动物 ----
            if (Event.current.type == EventType.Repaint) EdgeMarks(w, h);

            // ---- 底部居中：护盾与带按键的格子 ----
            HudBar(w, h);

            // ---- 左下：消息 ----
            if (feed.Count > 0)
            {
                float fh = feed.Count * 22f + 16f;   // 一行 22：中文字 18 一行会被上一行、框边切掉一点（r471 在 Unity 里看到）
                // 放在底部那排槽位的上方，一行一条不折行（试玩时发现原来压在槽位上，长句折成两行叠在一起）
                float fy = h - 150f - fh;
                Panel(new Rect(12f, fy, 470f, fh));
                var keepWrap = ink.wordWrap; ink.wordWrap = false;
                for (int i = 0; i < feed.Count; i++) GUI.Label(new Rect(24f, fy + 8f + i * 22f, 450f, 24f), feed[i], ink);
                ink.wordWrap = keepWrap;
            }

            // ---- 右下：按键提示与小地图 ----
            // 右边那一列功能键（账号、背包、好友）不压这一块（Unity 查看 r563：好友键压住了一半）：放不下就往左挪
            float hintX = Mathf.Min(w - 196f, KeysLeft(w) - 184f);
            Panel(new Rect(hintX, h - 300f, 184f, 92f));
            GUI.Label(new Rect(hintX + 12f, h - 294f, 170f, 20f), T("Tab  hold: free mouse, stats", "Tab  按住：松开鼠标、计分"), ink);
            if (!SquadMatch) GUI.Label(new Rect(hintX + 12f, h - 276f, 170f, 20f), rules.Pve.Pvp ? T("B  drop a pod here", "B  运兵舱投到脚下") : T("B  beacon here", "B  在此放信标"), ink);
            ZonePvpButtons(w, h);
            GUI.Label(new Rect(hintX + 12f, h - 258f, 170f, 20f), T("4 5 6  level secondary", "4 5 6  升级副武器"), ink);
            GUI.Label(new Rect(hintX + 12f, h - 240f, 170f, 20f), T("7 8 9  drop element   V view", "7 8 9  丢下元素   V 视角"), ink);
            // 小地图：不压底部正中的护盾条和格子（Unity 查看 r564：Game 视图没放大时压住了“390/390”和血瓶格）——右下放不下就缩小（最小 90）
            float barRight = w * 0.5f + 300f + 8f, mm = Mathf.Clamp(w - 12f - barRight, 90f, 184f);
            if (Event.current.type == EventType.Repaint) MiniMap(new Rect(w - 12f - mm, h - 12f - mm, mm, mm));

            // ---- 能源动物的捕获进度 ----
            for (int k = 0; k < pv.Animals; k++)
            {
                RemoteEntity a;
                if (!core.GetRemote(pv.AnimalId[k], clockMs, out a) || pv.Animal01[k] <= 0f) continue;
                Panel(new Rect(w * 0.5f - 130f, h * 0.5f + 70f + k * 30f, 260f, 26f), new Color(1f, 0.93f, 0.75f));
                GUI.Label(new Rect(w * 0.5f - 130f, h * 0.5f + 70f + k * 30f, 260f, 26f), T("energy animal  ", "能源动物  ") + Mathf.RoundToInt(pv.Animal01[k] * 100f) + "%  (stay within " + rules.Pve.Animals.FollowRange + " m)", inkCentre);
            }

            // ---- 结局与本局素材（PVE-75：只显示，不入库）----
            if (over)
            {
                string text = rules.Pve.Pvp ? ZonePvpResult() : pv.Phase == PvePhase.Won ? (core.Rules.Pve.HasNativeFort ? T("VICTORY: the natives' fortress is taken", "胜利：土著堡垒拿下了") : T("VICTORY: the chief is dead", "胜利：首领被击杀"))
                    : pv.Phase == PvePhase.Lost ? (core.Rules.Pve.Ship && (pv.TicksLeft > 0 || !core.Rules.Pve.Timed) ? T("DEFEAT: the transport ship was destroyed", "失败：运输船被打掉了")   // 占领时船被打掉就输（TPL-R16）；原来不分原因都写“时间到”
                    : core.Terrain != null && !core.Terrain.HasFort ? T("DEFEAT: time is up and there is no fortress to hold", "失败：时间到，没有堡垒可守") : T("DEFEAT: the fortress has fallen", "失败：堡垒被毁")) : T("HELD: time is up, the chief retreats", "守住了：时间到，首领撤退");
                string list = "";
                if (g.Seen && g.Materials != null)
                    for (int k = 0; k < g.Materials.Length && k < rules.Materials.Length; k++) if (g.Materials[k] > 0) list += (list.Length > 0 ? "    " : "") + rules.Materials[k] + " x" + g.Materials[k];
                if (g.Seen && g.Coins > 0) list += (list.Length > 0 ? "    " : "") + T("coins x", "货币 x") + g.Coins;
                Panel(new Rect(w * 0.5f - 300f, h * ResultTop, 600f, 124f));
                var a0 = inkBig.alignment; inkBig.alignment = TextAnchor.MiddleCenter;
                GUI.Label(new Rect(w * 0.5f - 290f, h * ResultTop + 10f, 580f, 30f), text, inkBig);
                inkBig.alignment = a0;
                GUI.Label(new Rect(w * 0.5f - 290f, h * ResultTop + 42f, 580f, 20f), T("kills ", "击杀 ") + pv.Kills + T("    energy animals ", "    能源动物 ") + pv.Captured + (rules.Pve.RematchAfterSec > 0f ? T("    next match in about ", "    下一局约 ") + rules.Pve.RematchAfterSec + " s" : ""), inkCentre);
                if (rules.Pve.Pvp) ZonePvpAfter(w, h);
                else GUI.Label(new Rect(w * 0.5f - 290f, h * ResultTop + 66f, 580f, 50f), T("materials in your pack (they go to your warehouse when the match ends): ", "背包里的素材（结算时带回你的仓库）：") + (list.Length > 0 ? list : T("none", "无")), ink);
            }
        }

        /// <summary>要几个人同时踩的压力板：板上方写出数字（ARC-R199）。写的是板上设的人数；这一局人少时实际按在场的人数开。</summary>
        void PlateNumbers(float w, float h)
        {
            var mech = core.Terrain != null ? core.Terrain.Mech : null;
            if (cam == null || view == null || mech == null) return;
            float scale = Mathf.Max(1f, Screen.height / 720f);
            ClayStyles();
            for (int k = 0; k < mech.Length; k++)
            {
                if (mech[k].Kind != MechKind.Plate || mech[k].People <= 1) continue;
                var spot = core.Terrain.Rooms.ToRoom(mech[k].Pos);
                if (spot.Room != view.Room) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(spot.Room, new Vector3(spot.Pos.X, spot.Y + 0.9f, spot.Pos.Z)));
                if (sp.z <= 0f) continue;
                var r = new Rect(sp.x / scale - 16f, h - sp.y / scale - 14f, 32f, 28f);
                Panel(r); GUI.Label(r, mech[k].People.ToString(), inkCentre);
            }
        }

        /// <summary>画面外的精英、首领、能源动物：屏幕边缘一个带距离的标记，指它的方向。同一类太多时只标最近的几个。</summary>
        void EdgeMarks(float w, float h)
        {
            if (cam == null || view == null || core.Entity < 0) return;
            var rules = core.Rules;
            float scale = Mathf.Max(1f, Screen.height / 720f);
            const float m = 46f;
            int shown = 0;
            for (int id = 0; id < core.EntityCount && shown < 8; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || view.OtherRoom(e.Room)) continue;   // 别的房间里的不标（人在指挥室的室内时看不到外面）
                bool chief = rules.Pve.IsBoss(e.Unit), elite = e.Unit == rules.Pve.NativeElite, animal = e.Unit == MatchRuleSet.UnitAnimalLow || e.Unit == MatchRuleSet.UnitAnimalHigh;
                if (!chief && !elite && !animal) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + 1f, e.Pos.Z)));
                float gx = sp.x / scale, gy = h - sp.y / scale;
                bool behind = sp.z <= 0f;
                if (!behind && gx > m && gx < w - m && gy > m && gy < h - m) continue;
                var d = new Vector2(gx - w * 0.5f, gy - h * 0.5f);
                if (behind) d = -d;
                if (d.sqrMagnitude < 1e-4f) d = new Vector2(0f, 1f);
                float k = Mathf.Min((w * 0.5f - m - 30f) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (h * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
                Vector2 bp = new Vector2(w * 0.5f, h * 0.5f) + d * k;
                float dist = Mathf.Sqrt(Vec2.DistSq(e.Pos, core.Predicted.Pos));
                var r = new Rect(bp.x - 52f, bp.y - 13f, 104f, 26f);
                Panel(r, animal ? new Color(1f, 0.93f, 0.75f) : new Color(1f, 0.85f, 0.83f));
                GUI.Label(r, (chief ? "CHIEF " : elite ? "elite " : "animal ") + Mathf.RoundToInt(dist) + " m", inkCentre);
                shown++;
            }
        }

        /// <summary>小地图：以堡垒为中心、上北（Z 正向）。堡垒四角按那一角上下两层里较差的一层上色；点是自己（蓝）、队友（浅蓝）、怪（红）、精英与首领（大红）、能源动物（黄）、信标（白）。</summary>
        const float ResultTop = 0.2f;   // 结算框的上沿在屏幕高度的几成处（原来 0.3，盖住屏幕中间的人和机器人）

        void MiniMap(Rect r)
        {
            var t = core.Terrain;
            Panel(r, new Color(0.35f, 0.34f, 0.4f));
            if (t == null || !t.HasFort) return;
            var rules = core.Rules;
            var pv = core.Pve;
            float range = t.FortHalf * 5f; // 地图边到堡垒中心的距离
            Vector2 mid = new Vector2(r.x + r.width * 0.5f, r.y + r.height * 0.5f);
            float px = (r.width * 0.5f - 8f) / range;
            float fh = t.FortHalf * px;
            // 四角：东西 × 南北，各取上下两层里耐久较少的
            for (int qx = 0; qx < 2; qx++)
                for (int qz = 0; qz < 2; qz++)
                {
                    float worst = 1f;
                    for (int k = 0; k < pv.FortBuilding01.Length && k < t.FortBuildings; k++)   // 当场建造拆掉一栋的那一下，快照里的栋数可能比场地多一栋（场地先换）
                    {
                        Vec2 corner = t.FortBuildingCorner(k, 0f);
                        if ((corner.X > t.FortCentre.X) != (qx == 1) || (corner.Z > t.FortCentre.Z) != (qz == 1)) continue;
                        worst = Mathf.Min(worst, pv.FortBuilding01[k]);
                    }
                    Fill(new Rect(mid.x + (qx == 1 ? 0f : -fh), mid.y + (qz == 1 ? -fh : 0f), fh, fh), worst <= 0f ? ClayRed : worst > 0.5f ? ClayGreen : ClayAmber);
                }
            Fill(new Rect(mid.x - fh + 4f, mid.y - fh + 4f, fh * 2f - 8f, fh * 2f - 8f), new Color(0.35f, 0.34f, 0.4f));
            Dot(r, mid, px, t.FortCentre, pv.Beacon, 5f, Color.white);
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden) continue;
                bool chief = rules.Pve.IsBoss(e.Unit), elite = e.Unit == rules.Pve.NativeElite, animal = e.Unit == MatchRuleSet.UnitAnimalLow || e.Unit == MatchRuleSet.UnitAnimalHigh;
                if (animal) Dot(r, mid, px, t.FortCentre, e.Pos, 6f, new Color(1f, 0.81f, 0.29f));
                else if (e.Faction == core.Faction) { if (e.Kind == EntityKind.Player || e.Kind == EntityKind.Robot) Dot(r, mid, px, t.FortCentre, e.Pos, e.Kind == EntityKind.Player ? 6f : 3f, new Color(0.6f, 0.8f, 1f)); }   // 己方的人大点、己方的机器人小点（2026-12-19：小地图上找不到自己的机器人）
                else Dot(r, mid, px, t.FortCentre, e.Pos, chief ? 10f : elite ? 7f : 3f, new Color(1f, 0.42f, 0.36f));
            }
            if (core.Entity >= 0) Dot(r, mid, px, t.FortCentre, core.Predicted.Pos, 8f, ClayBlue);
        }

        void Dot(Rect r, Vector2 mid, float px, Vec2 centre, Vec2 p, float size, Color col)
        {
            float x = mid.x + (p.X - centre.X) * px, y = mid.y - (p.Z - centre.Z) * px;
            x = Mathf.Clamp(x, r.x + 6f, r.xMax - 6f); y = Mathf.Clamp(y, r.y + 6f, r.yMax - 6f); // 地图外的贴在边上
            var c = GUI.color; GUI.color = col;
            if (bubbleTex != null) GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), bubbleTex);
            else GUI.DrawTexture(new Rect(x - size * 0.5f, y - size * 0.5f, size, size), Texture2D.whiteTexture);
            GUI.color = c;
        }
    }
}
