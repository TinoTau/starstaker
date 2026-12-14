// 休闲场所原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、Street、BarStep、CardValue、CardName、Total、Draw1、CasinoStep、Settle、GymStep
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp
    {
        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            now += dt;
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || mouse == null) return;
            for (int i = fx.Count - 1; i >= 0; i--) if (now > fx[i].Until) { note = fx[i].Name + " 的时间到了"; fx.RemoveAt(i); }
            if (bikeUntil > 0f && now > bikeUntil) { bikeUntil = 0f; note = "时间到：你从单车上摔了下来，车不见了"; }
            for (int g = 0; g < Count; g++) if (winStreak[g] > 0 && now > winUntil[g]) winStreak[g] = 0; // 特效消失，连赢层数清零

            if (entering >= 0)
            {
                // 进门转场播完才进入小游戏
                enterT += dt / EnterTime;
                if (enterT >= 1f) { int g = entering; entering = -1; EnterVenue(g); }
            }
            else if (inside < 0) Street(kb, mouse, dt);
            else
            {
                if (kb.qKey.wasPressedThisFrame && !riding) { inside = -1; note = ""; return; }
                switch (inside)
                {
                    case Bar: BarStep(kb); break;
                    case Casino: CasinoStep(kb); break;
                    case Gym: GymStep(kb, dt); break;
                    case Garden: GardenStep(kb, dt); break;
                    case Shrine: ShrineStep(kb); break;
                    case Market: MarketStep(kb, dt); break;
                    case Cinema: CinemaStep(kb, dt); break;
                }
            }
            for (int i = 0; i < walkers.Count; i++)
            {
                var wk = walkers[i];
                wk.X += wk.Dir * 1.4f * dt;
                if (wk.X > 44f) wk.Dir = -1f; if (wk.X < -44f) wk.Dir = 1f;
                // 路过的居民认出玩家，用他成绩最多的那个称号打招呼
                if (inside < 0 && new Vector2(wk.X - pos.x, wk.Z - pos.z).magnitude < 5f && now - wk.SaidAt > 12f)
                {
                    int best = -1, bestN = 0;
                    for (int g = 0; g < Count; g++) { int n = wins[g] + losses[g]; if (Title(g) != null && n > bestN) { bestN = n; best = g; } }
                    wk.Line = best >= 0 ? "哎，" + Title(best) + "！" : "哎，你也在这儿！";
                    wk.SaidAt = now;
                }
                walkers[i] = wk;
            }
            PlaceCamera();
            Draw();
        }

        void Street(Keyboard kb, Mouse mouse, float dt)
        {
            if (Cursor.lockState != CursorLockMode.Locked) { if (mouse.leftButton.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; } }
            else { Vector2 d = mouse.delta.ReadValue(); yaw += d.x * 0.12f; pitch = Mathf.Clamp(pitch - d.y * 0.12f, -30f, 70f); }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            float f = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f), r = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            if (kb.vKey.wasPressedThisFrame) { view = (view + 1) % 3; note = "视角：" + ViewName[view]; }
            Vector3 dir = Quaternion.Euler(0f, view == 2 ? 0f : yaw, 0f) * new Vector3(r, 0f, f);
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            float speed = 6f;
            if (now < soreUntil) speed *= 0.5f;   // 两腿酸软：移速降低 50%（NPC-54）
            if (bikeUntil > 0f) speed *= 2f;      // 骑着单车（倍率为占位）
            pos += dir * (speed * dt);
            pos.x = Mathf.Clamp(pos.x, -46f, 46f); pos.z = Mathf.Clamp(pos.z, -7f, 7f);
            if (kb.eKey.wasPressedThisFrame)
                for (int i = 0; i < Count; i++)
                    if ((DoorPos(i) - pos).magnitude < 4.5f)
                    {
                        if (CanEnter(i)) { entering = i; enterT = 0f; note = ""; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                        break;
                    }
        }

        // ---- 酒吧：猜硬币（NPC-52）
        void BarStep(Keyboard kb)
        {
            int guess = kb.aKey.wasPressedThisFrame ? 0 : kb.dKey.wasPressedThisFrame ? 1 : -1;
            if (guess < 0) return;
            if (now - flipAt < 0.6f) return; // 硬币还在空中
            bool right = rng.Next(2) == guess;
            // 签运：上签把一部分猜错改成猜对，下签反过来（每级一成，占位）
            if (!right && luck > 0 && rng.NextDouble() < 0.1 * luck) right = true;
            else if (right && luck < 0 && rng.NextDouble() < -0.1 * luck) right = false;
            flipAt = now; flipHeads = right ? guess == 0 : guess != 0;
            if (right)
            {
                cupsNpc++; note = "猜对了，" + Staff[Bar] + "喝一杯";
                if (cupsNpc >= 5)
                {
                    cupsNpc = 0; npcLayers++; stripAt = now;
                    Win(Bar, Staff[Bar] + "喝满 5 杯，脱掉一件衣服，" + (barFemale ? "抛了个媚眼" : "摆了个健美姿势") + "，还亲了你一下");
                }
            }
            else
            {
                cupsMe++; note = "猜错了，你喝一杯";
                if (cupsMe >= 5) { cupsMe = 0; vomitAt = now; AddFx("一脸想吐的表情", new Color(0.60f, 0.78f, 0.35f), true); Lose(Bar, "你喝满 5 杯，吐了一次：带着想吐的表情出门 3 分钟"); }
            }
        }

        // ---- 赌场：21 点，按真实规则（NPC-53）
        static int CardValue(int c) { int r = c % 13; return r == 0 ? 11 : r >= 9 ? 10 : r + 1; }
        static string CardName(int c) { string[] s = { "♠", "♥", "♦", "♣" }; string[] n = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" }; return s[c / 13] + n[c % 13]; }
        static int Total(List<int> h)
        {
            int t = 0, aces = 0;
            for (int i = 0; i < h.Count; i++) { int v = CardValue(h[i]); t += v; if (v == 11) aces++; }
            while (t > 21 && aces > 0) { t -= 10; aces--; }
            return t;
        }
        int Draw1() { if (deck.Count == 0) { for (int i = 0; i < 52; i++) deck.Add(i); } int k = rng.Next(deck.Count); int c = deck[k]; deck.RemoveAt(k); return c; }

        void CasinoStep(Keyboard kb)
        {
            if (cstate == 0 || cstate == 2)
            {
                if (kb.aKey.wasPressedThisFrame) bet = Mathf.Max(100, bet - 100);
                if (kb.dKey.wasPressedThisFrame) bet = Mathf.Min(chips, bet + 100);
                if (kb.spaceKey.wasPressedThisFrame && chips >= 100)
                {
                    bet = Mathf.Clamp(bet, 100, chips);
                    deck.Clear(); hand.Clear(); dealer.Clear();
                    hand.Add(Draw1()); dealer.Add(Draw1()); hand.Add(Draw1()); dealer.Add(Draw1());
                    cstate = 1; note = ""; staffLine = "";
                    if (Total(hand) == 21) Settle(false);
                }
                return;
            }
            if (kb.hKey.wasPressedThisFrame) { hand.Add(Draw1()); if (Total(hand) >= 21) Settle(false); }
            else if (kb.sKey.wasPressedThisFrame) Settle(false);
            else if (kb.xKey.wasPressedThisFrame && hand.Count == 2 && chips >= bet * 2) { hand.Add(Draw1()); Settle(true); }
        }

        void Settle(bool doubled)
        {
            int stake = doubled ? bet * 2 : bet, p = Total(hand);
            bool natural = p == 21 && hand.Count == 2 && !doubled;
            if (p <= 21) while (Total(dealer) < 17) dealer.Add(Draw1()); // 庄家不到 17 点必须要牌
            int d = Total(dealer);
            bool dealerNatural = d == 21 && dealer.Count == 2;
            cstate = 2;
            Color back = new Color(0.20f, 0.30f, 0.65f);
            if (p > 21) { chips -= stake; AddFx("头顶三张牌背", back, false); Lose(Casino, "爆牌，输 " + stake); }
            else if (natural && !dealerNatural) { int gain = stake * 3 / 2; chips += gain; Win(Casino, "黑杰克，赢 " + gain + "（赔 3:2）"); }
            else if (dealerNatural && !natural) { chips -= stake; AddFx("头顶三张牌背", back, false); Lose(Casino, "庄家黑杰克，输 " + stake); }
            else if (d > 21 || p > d) { chips += stake; Win(Casino, "赢 " + stake); }
            else if (p < d) { chips -= stake; AddFx("头顶三张牌背", back, false); Lose(Casino, "输 " + stake); }
            else { note = "平局，筹码退回"; staffLine = ""; }
            if (chips < 100)
            {
                // 输光：踢出赌场，1 个游戏日后才能再进
                chips = 0; banUntil = UtcNow() + GameDay; SaveRecords();
                inside = -1; note = "筹码输光，被请出赌场；1 个游戏日（2 小时）后才能再进";
            }
            else SaveRecords();
        }

        // ---- 健身房：骑单车（NPC-54）
        float GymWindow { get { return 0.22f + 0.03f * luck; } }
        void GymStep(Keyboard kb, float dt)
        {
            if (!riding)
            {
                if (kb.spaceKey.wasPressedThisFrame) { riding = true; gymT = 0f; beatGap = 0.75f; beatAt = 1.2f; expectLeft = true; note = ""; staffLine = ""; }
                return;
            }
            gymT += dt;
            bool a = kb.aKey.wasPressedThisFrame, d = kb.dKey.wasPressedThisFrame;
            bool fail = false;
            if (a || d)
            {
                if ((a && !expectLeft) || (d && expectLeft) || Mathf.Abs(gymT - beatAt) > GymWindow) fail = true;
                else
                {
                    expectLeft = !expectLeft;
                    // 节奏忽快忽慢，每 10 秒整体加快一次
                    float baseGap = 0.75f * Mathf.Pow(0.88f, Mathf.Floor(gymT / 10f));
                    beatGap = baseGap * (0.8f + (float)rng.NextDouble() * 0.45f);
                    beatAt += beatGap;
                }
            }
            else if (gymT > beatAt + GymWindow) fail = true;
            if (!fail) return;
            riding = false;
            if (gymT >= 30f)
            {
                Win(Gym, "坚持了 " + gymT.ToString("0.0") + " 秒：单车被你从车架上晃了下来，骑出去吧");
                bikeUntil = winUntil[Gym];
                inside = -1;
            }
            else
            {
                soreUntil = now + SoreTime;
                Lose(Gym, "只坚持了 " + gymT.ToString("0.0") + " 秒：两腿酸软，移速减半 30 秒");
                inside = -1;
            }
        }
    }
}
