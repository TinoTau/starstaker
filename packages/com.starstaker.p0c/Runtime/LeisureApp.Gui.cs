// 休闲场所原型：界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WorldLabel、OnGUI、VenueGui、PanelLine、Line
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp
    {
        // ------------------------------------------------------------------ 界面
        void WorldLabel(Vector3 world, string text, GUIStyle style, float s)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return;
            GUI.Label(new Rect(sp.x / s - 150f, (Screen.height - sp.y) / s - 12f, 300f, 24f), text, style);
        }

        void OnGUI()
        {
            float s = P0cApp.GuiScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true, wordWrap = true, clipping = TextClipping.Overflow };   // 不裁剪：中文字体的行高比一行的框高
                big = new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
                bubble = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
                if (font != null) { label.font = font; big.font = font; bubble.font = font; }
            }
            PadGui(w, h);   // 屏幕上的方向键和功能键：最先画，点到它们的那一下不再算别的（电影院的锤子）
            // 由游戏挂起来时：在街上（不在场所里）左下角一个按钮回空间站（左上角是街上的说明框，r509）。鼠标被锁着的时候先按 Esc 放开再点
            if (Hosted && inside < 0 && entering < 0 && GUI.Button(new Rect(12f, h - 56f, 220f, 40f), "回空间站 / back to the station")) { SaveRecords(); if (OnLeave != null) OnLeave(); return; }
            if (entering >= 0)
            {
                // 转场的遮罩，三种视角各不相同：第一人称是眨眼式的上下合拢，第三人称是横向拉幕，俯视是向屋里收拢的方框
                float k = Mathf.Clamp01((enterT - 0.45f) / 0.55f);
                GUI.color = Color.black;
                if (view == 1) { GUI.DrawTexture(new Rect(0f, 0f, w, h * 0.5f * k), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0f, h - h * 0.5f * k, w, h * 0.5f * k), Texture2D.whiteTexture); }
                else if (view == 0) GUI.DrawTexture(new Rect(0f, 0f, w * k, h), Texture2D.whiteTexture);
                else
                {
                    float bw = w * 0.5f * k, bh = h * 0.5f * k;
                    GUI.DrawTexture(new Rect(0f, 0f, bw, h), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(w - bw, 0f, bw, h), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(0f, 0f, w, bh), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(0f, h - bh, w, bh), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
                GUI.Label(new Rect(w * 0.5f - 300f, h - 120f, 600f, 34f), Venue[entering], big);
                return;
            }
            if (inside < 0)
            {
                for (int i = 0; i < Count; i++)
                {
                    string t = Title(i);
                    WorldLabel(VenuePos(i) + new Vector3(0f, 7f, 0f), "<b>" + Venue[i] + "</b>  " + Game[i] + (t != null ? "  ·  " + t : ""), bubble, s);
                    if ((DoorPos(i) - pos).magnitude < 4.5f) WorldLabel(DoorPos(i) + new Vector3(0f, 3.2f, 0f), "<b>按“确定”进入</b>", bubble, s);
                }
                if (aceShown) { GUI.color = Color.black; for (int k = 0; k < 3; k++) WorldLabel(aceAt[k], "<b>A</b>", bubble, s); GUI.color = Color.white; }
                for (int i = 0; i < walkers.Count; i++)
                    if (walkers[i].Line.Length > 0 && now - walkers[i].SaidAt < 4f) WorldLabel(new Vector3(walkers[i].X, 2.5f, walkers[i].Z), walkers[i].Line, bubble, s);
                GUI.Box(new Rect(8f, 8f, 860f, 96f), "");
                float y = 12f;
                Line(ref y, "<b>休闲街</b>   方向键（或左下的键、手柄摇杆）走，按住鼠标右键转视角，门口按“确定”进去   视角：" + ViewName[view]);
                string state = hasFortune ? "签运：" + Fortune[luck + 2] : "还没抽签";
                if (now < soreUntil) state += "   两腿酸软 " + (soreUntil - now).ToString("0") + " 秒";
                if (bikeUntil > 0f) state += "   骑着单车 " + (bikeUntil - now).ToString("0") + " 秒";
                Line(ref y, state);
                string carried = "";
                for (int i = 0; i < fx.Count; i++) carried += fx[i].Name + " " + (fx[i].Until - now).ToString("0") + " 秒   ";
                for (int g = 0; g < Count; g++)
                    if (winStreak[g] > 0 && now < winUntil[g]) carried += WinFxName[g] + " " + winStreak[g] + " 层 " + ((winUntil[g] - now) / 60f).ToString("0.0") + " 分钟   ";
                Line(ref y, carried.Length > 0 ? carried : "身上没有带出来的效果");
                Line(ref y, "筹码（存在赌场里）：" + (chips < 0 ? "还没进过赌场" : chips.ToString()));
            }
            else if (inside == Cinema) CinemaHud(w, h, s);
            else VenueGui(w, h);
            if (note.Length > 0) { GUI.color = new Color(1f, 0.9f, 0.3f); GUI.Label(new Rect(w * 0.5f - 400f, h - 86f, 800f, 48f), "<b>" + note + "</b>", bubble); GUI.color = Color.white; }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "时间限制、概率、称号门槛等数值都是占位；台词与称号是提案", label);
        }

        void VenueGui(float w, float h)
        {
            int g = inside;
            float px = w * 0.5f - 330f, py = 70f;
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.94f); GUI.DrawTexture(new Rect(px, py, 660f, 440f), Texture2D.whiteTexture); GUI.color = Color.white; // 屋里：不透出街景
            GUI.Label(new Rect(px, py + 8f, 660f, 34f), "<b>" + Venue[g] + "：" + Game[g] + "</b>", big);
            float y = py + 50f;
            string rec = "战绩 " + wins[g] + " 胜 " + losses[g] + " 负" + (Title(g) != null ? "   称号：" + Title(g) : "");
            PanelLine(px, ref y, rec + "      “返回”离开");
            if (staffLine.Length > 0) { GUI.color = new Color(0.75f, 0.95f, 1f); PanelLine(px, ref y, staffLine); GUI.color = Color.white; }
            if (hasFortune && g != Shrine)
            {
                // 签运对这个小游戏的实际影响（NPC-56；幅度为占位），写出来方便对照
                string eff;
                if (luck == 0) eff = "没有影响";
                else if (g == Bar) eff = (luck > 0 ? "猜错时有 " : "猜对时有 ") + Mathf.Abs(luck) * 10 + "% 的机会被改成" + (luck > 0 ? "猜对" : "猜错");
                else if (g == Casino) eff = "不影响 21 点（按真实规则）";
                else if (g == Gym) eff = "节拍的判定范围" + (luck > 0 ? "放宽到" : "收紧到") + " ±" + GymWindow.ToString("0.00") + " 秒（原本 ±0.22）";
                else if (g == Garden) eff = "猫龇牙的概率变为 " + (40 - 5 * luck) + "%（原本 40%）";
                else if (g == Market) eff = "鉴定时间变为 " + (AppraiseTime + 2f * luck).ToString("0") + " 秒（原本 " + AppraiseTime.ToString("0") + "）";
                else eff = "扰民的人露头时间" + (luck > 0 ? "延长 " : "缩短 ") + (Mathf.Abs(luck) * 0.2f).ToString("0.0") + " 秒";
                GUI.color = luck > 0 ? new Color(1f, 0.6f, 0.5f) : luck < 0 ? new Color(0.7f, 0.7f, 0.8f) : Color.white;
                PanelLine(px, ref y, "签运 " + Fortune[luck + 2] + "：" + eff);
                GUI.color = Color.white;
            }
            y += 8f;
            switch (g)
            {
                case Bar:
                    PanelLine(px, ref y, "按 ← 猜正面，按 → 猜反面。");
                    PanelLine(px, ref y, "猜错你喝一杯，满 5 杯吐一次；猜对" + Staff[Bar] + "喝一杯，满 5 杯脱一件衣服。");
                    PanelLine(px, ref y, "你：" + cupsMe + " / 5 杯      " + Staff[Bar] + "：" + cupsNpc + " / 5 杯，已脱 " + npcLayers + " 件");
                    BarGui(px, py);
                    break;
                case Casino:
                    PanelLine(px, ref y, "筹码 " + chips + "   下注 " + bet + "（← 减 100，→ 加 100）");
                    if (cstate == 0) PanelLine(px, ref y, "“确定”发牌。筹码不能带走，下次接着玩；输光会被请出去，1 个游戏日后才能再进。");
                    else
                    {
                        string ph = "", dh = "";
                        for (int i = 0; i < hand.Count; i++) ph += CardName(hand[i]) + "  ";
                        for (int i = 0; i < dealer.Count; i++) dh += (cstate == 1 && i == 1 ? "▮▮" : CardName(dealer[i])) + "  ";
                        PanelLine(px, ref y, "你：" + ph + "  共 " + Total(hand) + " 点");
                        PanelLine(px, ref y, "庄家：" + dh + (cstate == 2 ? "  共 " + Total(dealer) + " 点" : ""));
                        PanelLine(px, ref y, cstate == 1 ? "↑ 要牌   ↓ 停牌   → 加倍（只能在头两张牌时）" : "“确定”再来一局");
                    }
                    PanelLine(px, ref y, "规则：庄家不到 17 点必须要牌；黑杰克赔 3:2。本版没有分牌和保险。");
                    break;
                case Gym:
                    PanelLine(px, ref y, "跟着节奏交替按 ← 和 → 蹬车。节奏忽快忽慢，每 10 秒加快一次，踩错为止。");
                    PanelLine(px, ref y, "坚持 30 秒以上：把单车骑上街 3 分钟。不到 30 秒：两腿酸软，移速减半 30 秒。");
                    if (!riding) PanelLine(px, ref y, "“确定”开始。");
                    else
                    {
                        PanelLine(px, ref y, "已坚持 " + gymT.ToString("0.0") + " 秒      下一脚：<b>" + (expectLeft ? "←（左）" : "→（右）") + "</b>");
                        // 节拍条：方块从右向左移动，到中间的框里时按键
                        float bx = px + 30f, bw = 600f, by = y + 10f;
                        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bx, by, bw, 26f), Texture2D.whiteTexture);
                        float win = GymWindow * 200f;
                        GUI.color = new Color(0.3f, 0.9f, 0.4f, 0.5f); GUI.DrawTexture(new Rect(bx + 120f - win, by, win * 2f, 26f), Texture2D.whiteTexture);
                        float mx = bx + 120f + (beatAt - gymT) * 200f;
                        if (mx < bx + bw) { GUI.color = expectLeft ? new Color(1f, 0.8f, 0.2f) : new Color(0.4f, 0.7f, 1f); GUI.DrawTexture(new Rect(Mathf.Max(bx, mx - 6f), by, 12f, 26f), Texture2D.whiteTexture); }
                        GUI.color = Color.white;
                    }
                    break;
                case Garden:
                    PanelLine(px, ref y, "只有两个方向：← 向前撸，→ 向后撸。");
                    PanelLine(px, ref y, "猫眯眼是舒服，继续同一个方向；猫龇牙是不舒服，要换方向。撸满 10 下成功。");
                    if (!petting) PanelLine(px, ref y, "“确定”开始。");
                    else
                    {
                        GUI.Label(new Rect(px, y + 6f, 660f, 60f), strokes == 0 ? "猫看着你（第一下随便哪个方向）" : catMood == 0 ? "<b>猫眯起了眼</b>（＝ω＝）" : "<b>猫龇牙了</b>（｀皿´）", big);
                        y += 72f;
                        PanelLine(px, ref y, "已撸 " + strokes + " / 10 下      上一下：" + (lastDir == 0 ? "—" : lastDir == 1 ? "向前" : "向后") + "      剩 " + Mathf.Max(0f, strokeLeft).ToString("0.0") + " 秒");
                    }
                    CatGui(px, py);
                    break;
                case Shrine:
                    PanelLine(px, ref y, "“确定”抽签：上上签、上签、中签、下签、下下签。");
                    PanelLine(px, ref y, "签插在你头顶，让其他小游戏变容易或变难。");
                    PanelLine(px, ref y, hasFortune ? "现在的签：<b>" + Fortune[luck + 2] + "</b>" : "你还没有签。");
                    break;
                case Market:
                    PanelLine(px, ref y, "对照图鉴找出物品上不一样的那一处：← → 挑出那一处，“确定”；找不到就挑最后一格“真品”。");
                    if (!appraising) PanelLine(px, ref y, "“确定”开始。对了头顶发光钞票 3 分钟，错了赝品倒扣在头上 3 分钟。");
                    else
                    {
                        PanelLine(px, ref y, "剩 " + Mathf.Max(0f, appraiseLeft).ToString("0.0") + " 秒（时间到按“真品”算）");
                        for (int row = 0; row < 2; row++)
                        {
                            GUI.Label(new Rect(px + 20f, y + 12f, 80f, 30f), row == 0 ? "图鉴" : "物品", label);
                            for (int i = 0; i < 6; i++)
                            {
                                var r = new Rect(px + 100f + i * 90f, y, 80f, 52f);
                                GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white;
                                GUI.Label(r, (row == 0 ? catalog[i] : item[i]), big);
                            }
                            y += 60f;
                        }
                        // 挑的那一格：6 处下面一排框，最后一格是“真品”
                        for (int i = 0; i < MarketChoices; i++)
                        {
                            var r = new Rect(px + 100f + i * 90f, y, 80f, 26f);
                            GUI.color = i == marketSel ? new Color(1f, 0.85f, 0.2f, 0.9f) : new Color(0f, 0f, 0f, 0.4f); GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = Color.white;
                            GUI.Label(r, i < 6 ? (i + 1).ToString() : "真品", bubble);
                        }
                    }
                    break;
            }
        }

        void PanelLine(float px, ref float y, string text)
        {
            GUI.Label(new Rect(px + 20f, y, 620f, 44f), text, label);
            y += label.CalcHeight(new GUIContent(text), 620f) + 4f;
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 900f, 22f), text, label);
            y += 21f;
        }
    }
}
