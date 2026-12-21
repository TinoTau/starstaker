// 休闲场所原型：各个场所的小游戏（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：GardenStep、ShrineStep、MarketStep、CinemaStep、SeatBoxes、RayBox、FirstSeat、CinemaCamera、DrawCinema、CinemaHud……
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp
    {
        // ---- 庭院：撸猫（NPC-55）
        void GardenStep(float dt)
        {
            if (!petting)
            {
                if (pad.Ok) { petting = true; strokes = 0; lastDir = 0; catMood = 0; strokeLeft = StrokeTime; note = ""; staffLine = ""; }
                return;
            }
            strokeLeft -= dt;
            int dir = pad.Left ? 1 : pad.Right ? 2 : 0;   // ← 向前撸，→ 向后撸
            bool fail = strokeLeft <= 0f;
            if (dir != 0)
            {
                // 眯眼是舒服：继续同一个方向；龇牙是不舒服：要换方向
                bool ok = lastDir == 0 || (catMood == 0 ? dir == lastDir : dir != lastDir);
                if (!ok) fail = true;
                else
                {
                    strokes++; lastDir = dir; strokeLeft = StrokeTime;
                    catMood = rng.NextDouble() < 0.4 - 0.05 * luck ? 1 : 0;
                    if (strokes >= 10)
                    {
                        petting = false;
                        Win(Garden, "撸满 10 下：猫跳到你头上趴着，可以带出门逛"); inside = -1; return;
                    }
                }
            }
            if (fail)
            {
                petting = false; AddFx("脸上挂着一只猫", new Color(0.95f, 0.65f, 0.25f), true);
                Lose(Garden, "猫爪抓住了你的脸，像抱脸虫一样挂着，3 分钟后才会松开"); inside = -1;
            }
        }

        // ---- 神龛：抽签（NPC-56）
        void ShrineStep()
        {
            if (!pad.Ok) return;
            if (now < fortuneNextAt) { note = "刚抽过，再等 " + (fortuneNextAt - now).ToString("0") + " 秒"; return; }
            double r = rng.NextDouble();
            luck = r < 0.10 ? -2 : r < 0.35 ? -1 : r < 0.65 ? 0 : r < 0.90 ? 1 : 2; // 概率为占位
            hasFortune = true; fortuneNextAt = now + ShrineCooldown;
            string what = "抽到 " + Fortune[luck + 2] + "：签插在你头顶，" + (luck > 0 ? "其他小游戏变容易" : luck < 0 ? "其他小游戏变难" : "不好不坏");
            if (luck > 0) Win(Shrine, what); else if (luck < 0) Lose(Shrine, what); else { note = what; staffLine = Staff[Shrine] + "：“中签，平平安安。”"; }
        }

        // ---- 黑市：鉴宝（NPC-57）
        void MarketStep(float dt)
        {
            if (!appraising)
            {
                if (!pad.Ok) return;
                string[] sym = { "龙", "凤", "云", "莲", "山", "月", "鹤", "鱼" };
                for (int i = 0; i < 6; i++) { catalog[i] = sym[rng.Next(sym.Length)] + (1 + rng.Next(9)); item[i] = catalog[i]; }
                diff = -1;
                if (rng.Next(2) == 0)
                {
                    // 赝品：有一处与图鉴不同
                    diff = rng.Next(6);
                    string other;
                    do { other = sym[rng.Next(sym.Length)] + (1 + rng.Next(9)); } while (other == catalog[diff]);
                    item[diff] = other;
                }
                appraising = true; appraiseLeft = AppraiseTime + 2f * luck; note = ""; staffLine = ""; marketSel = 0;
                return;
            }
            appraiseLeft -= dt;
            // ←、→ 在 6 处和最后一格“真品”之间挑，“确定”定下来（原来是 1 到 6 和 G）
            if (pad.Left) marketSel = (marketSel + MarketChoices - 1) % MarketChoices;
            if (pad.Right) marketSel = (marketSel + 1) % MarketChoices;
            int pick = -2;
            if (pad.Ok) pick = marketSel == MarketChoices - 1 ? -1 : marketSel;
            if (appraiseLeft <= 0f) pick = -1; // 时间到，就鉴定为真
            if (pick == -2) return;
            appraising = false;
            bool right = pick == diff;
            string truth = diff < 0 ? "这件是真品" : "这件是赝品，第 " + (diff + 1) + " 处与图鉴不同";
            if (right) Win(Market, "鉴定正确（" + truth + "）：头顶一沓发光钞票");
            else { AddFx("头上倒扣着一件赝品", new Color(0.55f, 0.45f, 0.35f), false); Lose(Market, "鉴定错了（" + truth + "）：赝品倒扣在你头上 3 分钟"); }
            inside = -1;
        }

        // ---- 电影院：敲扰民观众（NPC-61）。玩家坐最后一排，前排有人扰民时头上出现标志，用锤子敲他
        void CinemaStep(float dt)
        {
            if (!showing)
            {
                if (!pad.Ok) return;
                showing = true; showT = 0f; nextNuisance = 1f; nextNormal = 2.5f; hammerBanUntil = 0f; hits = 0; wrong = 0; missed = 0; note = ""; staffLine = "";
                for (int i = 0; i < seatKind.Length; i++) { seatKind[i] = -1; seatBonk[i] = -100f; seatNormal[i] = -1; }
                return;
            }
            showT += dt;
            // 方向键挪框、“确定”敲框里那位（手柄、键盘、触屏都能玩；鼠标照旧直接点）
            int row = cineSel / Cols, col = cineSel % Cols;
            if (pad.Left) col = (col + Cols - 1) % Cols; if (pad.Right) col = (col + 1) % Cols;
            if (pad.Up) row = (row + 1) % Rows; if (pad.Down) row = (row + Rows - 1) % Rows;
            cineSel = row * Cols + col;
            if (pad.Ok && showT >= hammerBanUntil) Bonk(cineSel);
            for (int i = 0; i < seatNormal.Length; i++) if (seatNormal[i] >= 0 && showT > normalUntil[i]) seatNormal[i] = -1;
            if (showT >= nextNormal)
            {
                // 正常行为：一半的时候是好几个人一起笑，其余是某一个人咳嗽或挪一下身子（频率与时长为占位）
                double pick = rng.NextDouble();
                int nk = pick < 0.5 ? 0 : pick < 0.75 ? 1 : 2, nn = nk == 0 ? 3 + rng.Next(4) : 1;
                for (int q = 0; q < nn; q++)
                {
                    int ns = rng.Next(seatNormal.Length);
                    if (seatKind[ns] >= 0) continue; // 正在扰民的人不算
                    seatNormal[ns] = nk; normalUntil[ns] = showT + (nk == 0 ? 1.4f : nk == 1 ? 0.7f : 0.9f);
                }
                nextNormal = showT + 2.2f + (float)rng.NextDouble() * 2.5f;
            }
            for (int i = 0; i < seatKind.Length; i++)
                if (seatKind[i] >= 0 && showT > seatUntil[i]) { seatKind[i] = -1; missed++; } // 没来得及敲，他自己消停了
            if (showT >= nextNuisance)
            {
                int seat = rng.Next(seatKind.Length);
                if (seatKind[seat] < 0)
                {
                    seatNormal[seat] = -1;
                    seatKind[seat] = rng.Next(Nuisance.Length);
                    seatUntil[seat] = showT + 1.9f + 0.2f * luck + (float)rng.NextDouble() * 0.6f; // 签运好，扰民的人露头更久（占位）
                }
                nextNuisance = showT + Mathf.Lerp(1.1f, 0.55f, showT / ShowTime) * (0.7f + (float)rng.NextDouble() * 0.6f);
            }
            if (showT < ShowTime) return;
            showing = false;
            string sum = "敲中 " + hits + " 个，误伤 " + wrong + " 个，漏掉 " + missed + " 个";
            // 胜利条件（NPC-64）：45 秒内敲中 15 个
            Color steel = new Color(0.80f, 0.82f, 0.86f);
            if (hits >= WinHits) Win(Cinema, sum + "：头顶多了一把旋转发光的锤子");
            else { AddFx("一把锤子不停敲你的头", steel, false); Lose(Cinema, sum + "（要敲中 " + WinHits + " 个）：这把锤子要敲你的头 3 分钟"); }
            inside = -1;
        }

        // ---- 电影院是一个真正的三维影厅（NPC-68）：镜头在玩家的座位上，前面的人会挡住更前面的人，站起来的人挡得更多
        static readonly Vector3 Hall = new Vector3(56f, -60f, 0f); // 影厅放在地面以下，街上看不到
        // 阶梯式座位（NPC-74）：每排比前一排高 0.6 米，玩家坐的最后一排再高 0.6 米；前后排座位错开半个身位。数值为占位
        const float Rake = 0.6f, PlayerRowX = -5.6f, PlayerFloor = 0.75f + Rake + 0.6f;

        /// <summary>某个座位上那位观众的身体和脑袋（影厅坐标）。row 0 是最前排；地面一排比一排低一点。</summary>
        void SeatBoxes(int seat, out Vector3 bodyC, out Vector3 bodyS, out Vector3 headC, out Vector3 headS)
        {
            int row = seat / Cols, col = seat % Cols;
            float x = -3.2f + (Rows - 1 - row) * 2.3f, floor = 0.75f - (Rows - 1 - row) * Rake, z = (col - (Cols - 1) * 0.5f) * 1.15f + ((Rows - 1 - row) % 2 == 1 ? 0.575f : 0f);
            int kind = seatKind[seat];
            bool bonked = now - seatBonk[seat] < 0.35f;
            if (kind < 0 && seatNormal[seat] == 2) z += Mathf.Sin(now * 22f) * 0.06f; // 调整坐姿：身子晃一下
            float bodyH = kind == 2 ? 1.45f : kind == 3 ? 0.42f : 0.7f, headSz = kind == 3 ? 0.26f : 0.34f; // 站起来的人高；小孩个头小
            float seatTop = floor + 0.45f, squash = bonked ? 0.15f : 0f;
            bodyC = Hall + new Vector3(x, (kind == 2 ? floor : seatTop) + bodyH * 0.5f, z); bodyS = new Vector3(0.4f, bodyH, 0.52f);
            headC = Hall + new Vector3(x, (kind == 2 ? floor : seatTop) + bodyH + headSz * 0.5f - squash, z); headS = Vector3.one * headSz;
        }

        static bool RayBox(Vector3 o, Vector3 d, Vector3 c, Vector3 size, out float t)
        {
            Vector3 mn = c - size * 0.5f, mx = c + size * 0.5f;
            float t0 = 0f, t1 = 1e9f; t = 0f;
            for (int a = 0; a < 3; a++)
            {
                float od = o[a], dd = d[a];
                if (Mathf.Abs(dd) < 1e-6f) { if (od < mn[a] || od > mx[a]) return false; continue; }
                float ta = (mn[a] - od) / dd, tb = (mx[a] - od) / dd;
                if (ta > tb) { float tmp = ta; ta = tb; tb = tmp; }
                if (ta > t0) t0 = ta; if (tb < t1) t1 = tb;
                if (t0 > t1) return false;
            }
            t = t0; return true;
        }

        /// <summary>沿这条视线最先碰到的观众；没有则为 -1。except 是不参与遮挡的那个座位。</summary>
        int FirstSeat(Vector3 o, Vector3 d, float maxT, int except)
        {
            int best = -1; float bt = maxT;
            for (int seat = 0; seat < seatKind.Length; seat++)
            {
                if (seat == except) continue;
                Vector3 bc, bs, hc, hs; float t;
                SeatBoxes(seat, out bc, out bs, out hc, out hs);
                if (RayBox(o, d, bc, bs, out t) && t < bt) { bt = t; best = seat; }
                if (RayBox(o, d, hc, hs, out t) && t < bt) { bt = t; best = seat; }
            }
            return best;
        }

        void CinemaCamera(out Vector3 p, out Quaternion r)
        {
            // 三种视角都从玩家的座位出发，都不是俯视：第一人称在眼睛的位置；第三人称在肩膀后上方；俯视视角在座位后方稍高处斜着看
            if (view == 1) { p = Hall + new Vector3(PlayerRowX, PlayerFloor + 1.2f, 0f); r = Quaternion.Euler(16f, 90f, 0f); }
            else if (view == 0) { p = Hall + new Vector3(PlayerRowX - 1.5f, PlayerFloor + 1.75f, 0.45f); r = Quaternion.Euler(19f, 88f, 0f); }
            else { p = Hall + new Vector3(PlayerRowX - 2.6f, PlayerFloor + 3.1f, 0f); r = Quaternion.Euler(30f, 90f, 0f); }
        }

        void DrawCinema()
        {
            Color wall = new Color(0.10f, 0.10f, 0.14f), seatCol = new Color(0.42f, 0.10f, 0.12f), person = new Color(0.22f, 0.20f, 0.22f);
            Box(Hall + new Vector3(2f, -1.6f, 0f), new Vector3(22f, 1f, 12f), new Color(0.16f, 0.14f, 0.16f));   // 地面
            Box(Hall + new Vector3(12.9f, 3f, 0f), new Vector3(0.3f, 9f, 12f), wall);
            Box(Hall + new Vector3(2f, 7.6f, 0f), new Vector3(30f, 0.3f, 12f), wall); // 天花板
            Box(Hall + new Vector3(2f, 3f, 6f), new Vector3(22f, 9f, 0.3f), wall); Box(Hall + new Vector3(2f, 3f, -6f), new Vector3(22f, 9f, 0.3f), wall);
            // 银幕：放映时亮，并随时间变色
            float flick = 0.75f + 0.2f * Mathf.Sin(now * 3.1f) + 0.05f * Mathf.Sin(now * 17f);
            Box(Hall + new Vector3(12.6f, 3.4f, 0f), new Vector3(0.1f, 4.2f, 9.5f), showing ? new Color(0.75f * flick, 0.80f * flick, 0.95f * flick) : new Color(0.30f, 0.30f, 0.34f));
            for (int seat = 0; seat < seatKind.Length; seat++)
            {
                Vector3 bc, bs, hc, hs;
                SeatBoxes(seat, out bc, out bs, out hc, out hs);
                int row = seat / Cols; float floor = 0.75f - (Rows - 1 - row) * Rake;
                Vector3 seatBase = new Vector3(bc.x, Hall.y + floor, bc.z);
                Box(new Vector3(bc.x, Hall.y + (floor - 1.1f) * 0.5f, Hall.z + 0f), new Vector3(2.3f, floor + 1.1f, 12f), new Color(0.18f, 0.16f, 0.18f)); // 这一排的台阶，整排一级
                Box(seatBase + new Vector3(-0.32f, 0.45f, 0f), new Vector3(0.12f, 0.9f, 0.6f), seatCol);                  // 椅背
                Box(seatBase + new Vector3(0f, 0.38f, 0f), new Vector3(0.5f, 0.14f, 0.6f), seatCol);
                bool bonked = now - seatBonk[seat] < 0.35f;
                Color pc = bonked ? new Color(0.9f, 0.4f, 0.3f) : person;
                Box(bc, bs, pc); Box(hc, hs, pc);
                if (seatKind[seat] == 1)
                {
                    // 看手机：脸前面一块亮屏，光从脑袋四周漏出来，照到后排
                    Box(hc + new Vector3(0.35f, -0.12f, 0f), new Vector3(0.03f, 0.3f, 0.2f), new Color(0.85f, 0.95f, 1f));
                    Box(hc + new Vector3(0.30f, -0.05f, 0f), new Vector3(0.02f, 0.62f, 0.7f), new Color(0.55f, 0.70f, 0.85f));
                }
            }
            // 玩家自己这一排：座位和玩家（第一人称不画自己）
            Vector3 mySeat = Hall + new Vector3(PlayerRowX, PlayerFloor, 0f);
            Box(new Vector3(mySeat.x - 0.9f, Hall.y + (PlayerFloor - 1.1f) * 0.5f, Hall.z), new Vector3(3.6f, PlayerFloor + 1.1f, 12f), new Color(0.18f, 0.16f, 0.18f));
            Box(mySeat + new Vector3(-0.32f, 0.55f, 0f), new Vector3(0.12f, 1.1f, 0.6f), seatCol);
            if (view != 1) { Box(mySeat + new Vector3(0f, 0.8f, 0f), new Vector3(0.4f, 0.7f, 0.52f), new Color(0.90f, 0.25f, 0.22f)); Box(mySeat + new Vector3(0f, 1.32f, 0f), Vector3.one * 0.34f, new Color(0.90f, 0.25f, 0.22f)); }
        }

        void CinemaHud(float w, float h, float s)
        {
            int g = Cinema;
            GUI.color = new Color(0f, 0f, 0f, 0.55f); GUI.DrawTexture(new Rect(8f, 8f, 760f, showing ? 56f : 122f), Texture2D.whiteTexture); GUI.color = Color.white;
            float y = 12f;
            Line(ref y, "<b>" + Venue[g] + "：" + Game[g] + "</b>   战绩 " + wins[g] + " 胜 " + losses[g] + " 负" + (Title(g) != null ? "   称号：" + Title(g) : "") + "      “返回”离开");
            if (!showing)
            {
                if (staffLine.Length > 0) { GUI.color = new Color(0.75f, 0.95f, 1f); Line(ref y, staffLine); GUI.color = Color.white; }
                Line(ref y, "你坐在最后一排。前排有人扰民就用鼠标点他（或者方向键挪黄框、按“确定”），一锤子敲下去；被前面的人挡住的，你看不见也敲不到。");
                Line(ref y, "扰民：喧哗 ♪!!、看手机（亮光）、站起来挡人、小孩哭闹、打呼噜 Zzz。哈哈笑、咳嗽、挪身子是正常的，敲错禁敲 3 秒。");
                Line(ref y, "“确定”开场，" + ShowTime.ToString("0") + " 秒内敲中 " + WinHits + " 个算赢。" + (hasFortune ? "   签运 " + Fortune[luck + 2] + "：扰民的人露头时间" + (luck > 0 ? "延长 " : luck < 0 ? "缩短 " : "不变 ") + (Mathf.Abs(luck) * 0.2f).ToString("0.0") + " 秒" : ""));
                return;
            }
            Line(ref y, "剩 " + Mathf.Max(0f, ShowTime - showT).ToString("0") + " 秒      敲中 " + hits + " / " + WinHits + "   敲错 " + wrong + "   漏掉 " + missed);
            Vector3 eye = cam.transform.position;
            // 头上的标志：只有从座位上看得见那个人的头顶时才显示
            for (int seat = 0; seat < seatKind.Length; seat++)
            {
                int kind = seatKind[seat], normal = kind < 0 ? seatNormal[seat] : -1;
                if (kind < 0 && normal < 0) continue;
                string mark = kind == 0 ? "♪!!" : kind == 1 ? "" : kind == 2 ? "" : kind == 3 ? "哇！" : kind == 4 ? "Zzz" : normal == 0 ? "哈哈" : normal == 1 ? "咳" : "";
                if (mark.Length == 0) continue; // 看手机、站起来、挪身子不靠文字，靠看
                Vector3 bc, bs, hc, hs;
                SeatBoxes(seat, out bc, out bs, out hc, out hs);
                Vector3 at = hc + new Vector3(0f, hs.y * 0.5f + 0.22f, 0f), dir = at - eye;
                if (FirstSeat(eye, dir.normalized, dir.magnitude, seat) >= 0) continue; // 被别人挡住了
                Vector3 sp = cam.WorldToScreenPoint(at + new Vector3(0f, Mathf.Sin(now * 14f) * 0.03f, 0f));
                if (sp.z <= 0f) continue;
                GUI.color = kind < 0 ? Color.white : kind == 3 ? new Color(0.5f, 0.8f, 1f) : kind == 4 ? new Color(0.8f, 0.8f, 1f) : new Color(1f, 0.85f, 0.2f);
                GUI.Label(new Rect(sp.x / s - 60f, (Screen.height - sp.y) / s - 14f, 120f, 26f), "<b>" + mark + "</b>", bubble);
            }
            GUI.color = Color.white;
            // 方向键框住的那个座位：头上画一个框（敲的时候锤子落在这里）
            {
                Vector3 bc, bs, hc, hs;
                SeatBoxes(cineSel, out bc, out bs, out hc, out hs);
                Vector3 sp = cam.WorldToScreenPoint(hc);
                if (sp.z > 0f)
                {
                    var r = new Rect(sp.x / s - 22f, (Screen.height - sp.y) / s - 22f, 44f, 44f);
                    GUI.color = new Color(1f, 0.85f, 0.2f, 0.9f);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, 3f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(r.x, r.yMax - 3f, r.width, 3f), Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(r.x, r.y, 3f, r.height), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(r.xMax - 3f, r.y, 3f, r.height), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    if (pad.Ok) hammerPos = r.center;   // 这一帧用“确定”敲的：锤子落在框上
                }
            }
            var ev = Event.current;
            Vector2 mp = ev.mousePosition;
            bool banned = showT < hammerBanUntil;
            if (!banned && ev.type == EventType.MouseDown && ev.button == 0)
            {
                hammerAt = now; hammerPos = mp;
                // 锤子敲到的是这条视线上最靠近你的那个人：前面的人挡着，就敲不到更前面的
                Ray ray = cam.ScreenPointToRay(new Vector3(mp.x * s, Screen.height - mp.y * s, 0f));
                int seat = FirstSeat(ray.origin, ray.direction, 60f, -1);
                if (seat >= 0) Bonk(seat);
            }
            // 虚拟锤子：跟着鼠标，点一下砸下去
            bool swinging = now - hammerAt < 0.18f;
            Vector2 hp = swinging ? hammerPos : mp;
            float lift = swinging ? 0f : 22f, fade = banned ? 0.3f : 1f;
            GUI.color = new Color(0.55f, 0.38f, 0.22f, fade); GUI.DrawTexture(new Rect(hp.x + 6f, hp.y - 8f - lift, 8f, 54f), Texture2D.whiteTexture);
            GUI.color = new Color(0.80f, 0.82f, 0.86f, fade); GUI.DrawTexture(new Rect(hp.x - 14f, hp.y - 20f - lift, 48f, 26f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            if (banned) { GUI.color = new Color(1f, 0.4f, 0.35f); GUI.Label(new Rect(w * 0.5f - 330f, h - 150f, 660f, 30f), "<b>禁敲 " + (hammerBanUntil - showT).ToString("0.0") + " 秒</b>", big); GUI.color = Color.white; }
        }

        /// <summary>锤子敲在这个座位上（鼠标点的、方向键挪框后“确定”的）：扰民的算敲中；安静的人是误伤，禁敲 3 秒（NPC-66）。</summary>
        void Bonk(int seat)
        {
            hammerAt = now;
            int kind = seatKind[seat], normal = kind < 0 ? seatNormal[seat] : -1;
            seatBonk[seat] = now;
            if (kind >= 0) { hits++; seatKind[seat] = -1; note = "敲中：" + Nuisance[kind]; return; }
            wrong++; hammerBanUntil = showT + BanTime;
            note = (normal == 0 ? "人家只是笑了一下" : normal == 1 ? "人家只是咳嗽了一声" : normal == 2 ? "人家只是挪了挪身子" : "误伤了一位安静看电影的观众") + "：禁敲 3 秒";
        }

        // ---- 酒吧的画面：酒保、硬币、酒杯、呕吐
        void BarGui(float px, float py)
        {
            float cx = px + 520f, top = py + 150f;
            float since = now - stripAt; bool posing = since < 3f;
            Color skin = new Color(0.93f, 0.76f, 0.62f), hair = barFemale ? new Color(0.55f, 0.25f, 0.20f) : new Color(0.20f, 0.16f, 0.14f);
            // 头
            GUI.color = hair; GUI.DrawTexture(new Rect(cx - 30f, top - 8f, 60f, barFemale ? 74f : 24f), Texture2D.whiteTexture);
            GUI.color = skin; GUI.DrawTexture(new Rect(cx - 24f, top, 48f, 52f), Texture2D.whiteTexture);
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(cx - 14f, top + 20f, 8f, 6f), Texture2D.whiteTexture);
            if (barFemale && posing) GUI.DrawTexture(new Rect(cx + 5f, top + 23f, 10f, 2f), Texture2D.whiteTexture); // 抛媚眼：一只眼闭上
            else GUI.DrawTexture(new Rect(cx + 6f, top + 20f, 8f, 6f), Texture2D.whiteTexture);
            GUI.color = new Color(0.80f, 0.25f, 0.30f); GUI.DrawTexture(new Rect(cx - 8f, top + 38f, 16f, posing ? 8f : 4f), Texture2D.whiteTexture);
            // 身体：没脱时穿着外套；脱了之后男酒保露出胸肌腹肌，女酒保换成低领露出乳沟（NPC-52）
            Rect body = new Rect(cx - 44f, top + 56f, 88f, 110f);
            if (npcLayers == 0) { GUI.color = new Color(0.16f, 0.16f, 0.20f); GUI.DrawTexture(body, Texture2D.whiteTexture); GUI.color = Color.white; GUI.DrawTexture(new Rect(cx - 6f, top + 56f, 12f, 60f), Texture2D.whiteTexture); }
            else if (!barFemale)
            {
                GUI.color = skin; GUI.DrawTexture(body, Texture2D.whiteTexture);
                GUI.color = new Color(0.72f, 0.55f, 0.44f);
                GUI.DrawTexture(new Rect(cx - 38f, top + 84f, 34f, 3f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 4f, top + 84f, 34f, 3f), Texture2D.whiteTexture); // 胸肌
                GUI.DrawTexture(new Rect(cx - 1f, top + 62f, 2f, 100f), Texture2D.whiteTexture);
                for (int i = 0; i < 3; i++) GUI.DrawTexture(new Rect(cx - 22f, top + 104f + i * 18f, 44f, 2f), Texture2D.whiteTexture); // 腹肌
            }
            else
            {
                GUI.color = new Color(0.75f, 0.15f, 0.25f); GUI.DrawTexture(body, Texture2D.whiteTexture);
                GUI.color = skin; GUI.DrawTexture(new Rect(cx - 26f, top + 56f, 52f, 34f), Texture2D.whiteTexture); // 低领
                GUI.color = new Color(0.72f, 0.55f, 0.44f); GUI.DrawTexture(new Rect(cx - 1f, top + 70f, 2f, 20f), Texture2D.whiteTexture); // 乳沟
            }
            // 手臂：男酒保脱衣后举臂摆健美姿势
            GUI.color = npcLayers == 0 ? new Color(0.16f, 0.16f, 0.20f) : skin;
            if (!barFemale && posing)
            {
                GUI.DrawTexture(new Rect(cx - 84f, top + 56f, 40f, 20f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx - 84f, top + 16f, 22f, 44f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx + 44f, top + 56f, 40f, 20f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 62f, top + 16f, 22f, 44f), Texture2D.whiteTexture);
            }
            else { GUI.DrawTexture(new Rect(cx - 64f, top + 60f, 20f, 80f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 44f, top + 60f, 20f, 80f), Texture2D.whiteTexture); }
            // 飞吻：一颗心从酒保飞向玩家，越飞越大
            if (posing && since > 0.8f)
            {
                float k = Mathf.Clamp01((since - 0.8f) / 1.6f), hs = 14f + k * 60f, hx = Mathf.Lerp(cx, px + 300f, k), hy = Mathf.Lerp(top + 40f, py + 300f, k);
                GUI.color = new Color(1f, 0.30f, 0.45f, 1f - k * 0.3f);
                GUI.DrawTexture(new Rect(hx - hs * 0.5f, hy - hs * 0.3f, hs * 0.5f, hs * 0.5f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(hx, hy - hs * 0.3f, hs * 0.5f, hs * 0.5f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(hx - hs * 0.3f, hy, hs * 0.6f, hs * 0.4f), Texture2D.whiteTexture);
            }
            // 吧台与酒杯
            GUI.color = new Color(0.40f, 0.26f, 0.16f); GUI.DrawTexture(new Rect(px + 30f, top + 170f, 600f, 22f), Texture2D.whiteTexture);
            for (int i = 0; i < 5; i++)
            {
                GUI.color = i < cupsMe ? new Color(0.95f, 0.75f, 0.25f) : new Color(1f, 1f, 1f, 0.25f); GUI.DrawTexture(new Rect(px + 50f + i * 26f, top + 140f, 18f, 30f), Texture2D.whiteTexture);
                GUI.color = i < cupsNpc ? new Color(0.95f, 0.75f, 0.25f) : new Color(1f, 1f, 1f, 0.25f); GUI.DrawTexture(new Rect(cx - 62f + i * 26f, top + 198f, 18f, 30f), Texture2D.whiteTexture);
            }
            // 硬币：抛起来再落下，落下后显示正反
            float ft = now - flipAt;
            if (ft < 2f)
            {
                float up = ft < 0.6f ? Mathf.Sin(ft / 0.6f * Mathf.PI) * 70f : 0f, wdt = ft < 0.6f ? Mathf.Abs(Mathf.Cos(ft * 30f)) * 36f + 4f : 40f;
                GUI.color = new Color(1f, 0.85f, 0.25f); GUI.DrawTexture(new Rect(px + 300f - wdt * 0.5f, top + 120f - up, wdt, 40f), Texture2D.whiteTexture);
                if (ft >= 0.6f) { GUI.color = Color.black; GUI.Label(new Rect(px + 270f, top + 126f, 60f, 28f), flipHeads ? "正" : "反", bubble); }
            }
            // 呕吐
            float vt = now - vomitAt;
            if (vt < 1.6f)
            {
                var vr = new System.Random(5);
                GUI.color = new Color(0.55f, 0.75f, 0.25f, 0.95f);
                for (int i = 0; i < 40; i++)
                {
                    float a = (float)vr.NextDouble(), b = (float)vr.NextDouble(), t0 = a * 0.6f, tt = Mathf.Max(0f, vt - t0);
                    GUI.DrawTexture(new Rect(px + 120f + b * 90f + tt * 60f, top + 60f + tt * tt * 220f, 10f + a * 10f, 10f + b * 10f), Texture2D.whiteTexture);
                }
            }
            GUI.color = Color.white;
        }

        // ---- 庭院的画面：猫的表情
        void CatGui(float px, float py)
        {
            float cx = px + 330f, cy = py + 300f;
            Color fur = new Color(0.95f, 0.65f, 0.25f);
            GUI.color = fur;
            GUI.DrawTexture(new Rect(cx - 60f, cy - 40f, 120f, 90f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 60f, cy - 66f, 30f, 30f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 30f, cy - 66f, 30f, 30f), Texture2D.whiteTexture); // 耳朵
            GUI.color = Color.black;
            if (petting && strokes > 0 && catMood == 0)
            {
                // 眯眼：两条线
                GUI.DrawTexture(new Rect(cx - 38f, cy - 8f, 26f, 4f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 12f, cy - 8f, 26f, 4f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 8f, cy + 18f, 16f, 4f), Texture2D.whiteTexture);
            }
            else if (petting && strokes > 0)
            {
                // 龇牙：瞪眼，露出一排牙
                GUI.DrawTexture(new Rect(cx - 36f, cy - 16f, 18f, 18f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 18f, cy - 16f, 18f, 18f), Texture2D.whiteTexture);
                GUI.color = Color.white; GUI.DrawTexture(new Rect(cx - 30f, cy + 14f, 60f, 18f), Texture2D.whiteTexture);
                GUI.color = Color.black; for (int i = 1; i < 6; i++) GUI.DrawTexture(new Rect(cx - 30f + i * 10f, cy + 14f, 2f, 18f), Texture2D.whiteTexture);
            }
            else { GUI.DrawTexture(new Rect(cx - 34f, cy - 12f, 14f, 14f), Texture2D.whiteTexture); GUI.DrawTexture(new Rect(cx + 20f, cy - 12f, 14f, 14f), Texture2D.whiteTexture); }
            // 手：按上一下的方向前后移动
            GUI.color = new Color(0.93f, 0.76f, 0.62f);
            float hx = cx + (lastDir == 1 ? 50f : lastDir == 2 ? -50f : 0f) * Mathf.Clamp01(strokeLeft / StrokeTime);
            if (petting) GUI.DrawTexture(new Rect(hx - 22f, cy - 96f, 44f, 26f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }
}
