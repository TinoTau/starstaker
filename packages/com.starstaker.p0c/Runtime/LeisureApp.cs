// P1j 休闲街：六个娱乐场所的小游戏与工作人员（NPC-51 至 NPC-60）。产区里的娱乐设施和空间站的休闲场所用的是同一套（NPC-58）。
// 单机。成绩存在本机，工作人员按成绩称呼玩家（NPC-60）。台词与称号是 Claude 按授权设计的提案（NPC-59），可随意改。
// 时间限制、概率、门槛等数值全是占位，不是规则。
// 街上：WASD 移动，鼠标转视角（点一下画面锁定，Esc 松开）；走到场所门口按 E 进去；在场所里按 Q 离开。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed class LeisureApp : MonoBehaviour
    {
        const int Bar = 0, Casino = 1, Gym = 2, Garden = 3, Shrine = 4, Market = 5, Cinema = 6, Count = 7;
        static readonly string[] Venue = { "酒吧", "赌场", "健身房", "庭院", "神龛", "黑市", "电影院" };
        static readonly string[] Game = { "猜硬币", "21 点", "骑单车", "撸猫", "抽签", "鉴宝", "敲扰民观众" };
        static readonly string[] Staff = { "酒保", "荷官", "教练", "园丁", "庙祝", "拍卖师", "检票员" };
        static readonly string[] GoodTitle = { "猜硬币高手", "牌桌常胜", "单车高手", "猫见了都服", "上上签常客", "火眼金睛", "观影卫士" };
        static readonly string[] BadTitle = { "常吐客", "送筹码的", "软腿", "猫爪靶子", "下下签专业户", "赝品收藏家", "误伤专业户" };
        static readonly string[] Cheer = { "又是你！今天我可不脱了。", "筹码给您码好了，下回接着赢。", "车架都快被你晃散了，骑走吧。", "它可不是谁的头都肯趴。", "上上签！今天去哪儿都顺。", "好眼力，这沓票子您顶好。", "这一场总算清静了，下一场还请您坐最后一排。" };
        static readonly string[] Mock = { "第五杯了，桶在你左手边。", "门在那边，明天这个时候再来。", "腿软了？扶着墙慢慢走。", "别扯，越扯它抓得越紧。", "下下签……要不今天就别去赌场了。", "这顶帽子挺配您，三分钟后还我。", "您敲的那位是来看电影的……吵的那几位都还在呢。" };
        // 接续话题（NPC-12）：提起玩家上一次在这里的结果
        static readonly string[] AfterWin = { "上回把我喝趴下了，今天换个硬币。", "上回您赢走不少，今天手气还在吗？", "上回骑出去的那辆车还没找回来呢。", "它还记得你，尾巴都翘起来了。", "上回那支好签灵不灵？", "上回那件真货卖了个好价钱。", "上回那场安静得能听见爆米花落地。" };
        static readonly string[] AfterLoss = { "上回吐完还认得路吗？今天悠着点。", "上回输光了，今天又来送？", "上回腿软成那样，今天还蹬得动？", "上回那只猫挂了你三分钟，今天还来？", "上回那支签……今天再抽一支压压惊？", "上回那顶帽子戴着还合适吧？", "上回被您敲的那位观众今天又来了，躲着您坐的。" };
        static readonly Color[] VenueCol = { new Color(0.75f, 0.45f, 0.25f), new Color(0.65f, 0.20f, 0.25f), new Color(0.25f, 0.55f, 0.80f), new Color(0.35f, 0.65f, 0.35f), new Color(0.85f, 0.75f, 0.35f), new Color(0.40f, 0.35f, 0.50f), new Color(0.30f, 0.30f, 0.60f) };
        static readonly string[] Fortune = { "下下签", "下签", "中签", "上签", "上上签" };
        // 占位数值
        const float GameDay = 7200f;        // 一个游戏日 = 2 现实小时
        const float CarryTime = 180f;       // 奖励与惩罚效果带出门的时长：3 分钟（规则）
        const float SoreTime = 30f;         // 两腿酸软 30 秒（规则）
        const int StartChips = 5000;        // 入场筹码（规则）
        const float StrokeTime = 2.5f, AppraiseTime = 15f, ShrineCooldown = 180f;
        const int TitleAt = 3;              // 累计 3 次起有称号

        // 胜利特效的叠加与轮换（NPC-69）：连赢同一个小游戏，特效变大，最多 10 层；时间叠加，最多 30 分钟；
        // 赢了不同的小游戏，头顶的特效轮换展示，各 10 秒，大小按各自的连赢次数
        const int MaxLayers = 10; const float MaxCarry = 1800f, RotateEvery = 10f;
        readonly int[] winStreak = new int[Count]; readonly float[] winUntil = new float[Count];
        static readonly string[] WinFxName = { "抛起的硬币", "三张 A", "单车", "头上的猫", "", "发光的钞票", "旋转的锤子" };
        static bool HeadFx(int g) { return g == Bar || g == Casino || g == Garden || g == Market || g == Cinema; }
        readonly Vector3[] aceAt = new Vector3[3]; bool aceShown; // 头顶三张 A 的位置，用来在牌面上写字
        float FxScale(int g) { return 1f + 0.25f * (Mathf.Max(1, winStreak[g]) - 1); } // 每多一层大四分之一（占位）

        struct Fx { public string Name; public float Until; public Color Col; public bool OnFace; }
        struct Walker { public float X, Z, Dir, SaidAt; public string Line; }

        // 玩家
        Vector3 pos = new Vector3(0f, 0f, 0f); float yaw, pitch = 12f;
        readonly List<Fx> fx = new List<Fx>();
        float soreUntil, bikeUntil, fortuneNextAt; int luck; bool hasFortune;
        readonly int[] wins = new int[Count], losses = new int[Count], last = new int[Count];
        int chips; double banUntil;
        // 场所
        int inside = -1; string staffLine = "", note = "";
        // 酒吧
        int cupsMe, cupsNpc, npcLayers;
        // 赌场
        readonly List<int> deck = new List<int>(), hand = new List<int>(), dealer = new List<int>();
        int bet = 500, cstate; // 0 下注 1 玩家回合 2 结算
        // 健身房
        bool riding; float gymT, beatAt, beatGap; bool expectLeft;
        // 庭院
        int strokes, lastDir, catMood; float strokeLeft; bool petting;
        // 黑市
        readonly string[] catalog = new string[6], item = new string[6]; int diff = -1; float appraiseLeft; bool appraising;
        // 视角与进门转场（NPC-62）：第一人称、第三人称、俯视各有各的进门方式
        static readonly string[] ViewName = { "第三人称", "第一人称", "俯视（MOBA）" };
        const float EnterTime = 1.4f;
        int view, entering = -1; float enterT;
        // 酒吧的表现
        bool barFemale; float stripAt = -100f, vomitAt = -100f, flipAt = -100f; bool flipHeads;
        // 电影院：敲扰民观众（NPC-61）
        const int Rows = 3, Cols = 6; const float ShowTime = 45f;
        static readonly string[] Nuisance = { "大声喧哗", "看手机", "站起来挡人", "小孩哭闹", "打呼噜" };
        readonly int[] seatKind = new int[Rows * Cols];       // -1 安静，否则是扰民的种类
        readonly float[] seatUntil = new float[Rows * Cols], seatBonk = new float[Rows * Cols];
        bool showing; float showT, nextNuisance; int hits, wrong, missed; float hammerAt = -100f; Vector2 hammerPos;
        // 正常行为（NPC-65、66）：好几个人同时哈哈笑、有人咳嗽一下、有人调整坐姿。敲错会被禁敲 3 秒
        const int WinHits = 15; const float BanTime = 3f;
        readonly int[] seatNormal = new int[Rows * Cols];     // -1 没有，0 哈哈笑，1 咳嗽，2 调整坐姿
        readonly float[] normalUntil = new float[Rows * Cols];
        float nextNormal, hammerBanUntil;
        // 街上的居民
        readonly List<Walker> walkers = new List<Walker>();

        Camera cam; Mesh cube; Material baseMat;
        readonly Dictionary<int, Material> mats = new Dictionary<int, Material>();
        GUIStyle label, big, bubble; Font font;
        System.Random rng = new System.Random();
        float now;

        Material Mat(Color c)
        {
            int key = ((int)(c.r * 255f) << 16) | ((int)(c.g * 255f) << 8) | (int)(c.b * 255f);
            Material m;
            if (mats.TryGetValue(key, out m)) return m;
            m = new Material(baseMat); m.enableInstancing = true;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            mats[key] = m;
            return m;
        }

        // 六个场所分列街道两侧，电影院在街的东头
        static Vector3 VenuePos(int i) { return i == Cinema ? new Vector3(56f, 0f, 0f) : new Vector3(-30f + (i % 3) * 30f, 0f, i < 3 ? 14f : -14f); }
        static Vector3 DoorPos(int i) { return i == Cinema ? new Vector3(47f, 0f, 0f) : new Vector3(-30f + (i % 3) * 30f, 0f, i < 3 ? 8f : -8f); }
        static Vector3 VenueSize(int i) { return i == Cinema ? new Vector3(14f, 6f, 16f) : new Vector3(16f, 6f, 10f); }
        /// <summary>从门口指向屋里的方向。</summary>
        static Vector3 Inward(int i) { return i == Cinema ? Vector3.right : i < 3 ? Vector3.forward : Vector3.back; }

        void Start()
        {
            Application.targetFrameRate = 60;
            cam = Camera.main;
            if (cam == null) { var go = new GameObject("Camera"); cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.68f, 0.80f);
            cam.fieldOfView = 50f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 500f;
            if (FindAnyObjectByType<Light>() == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional; l.intensity = 1.2f; l.transform.rotation = Quaternion.Euler(55f, 30f, 0f); l.shadows = LightShadows.None;
            }
            RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            baseMat = Resources.Load<Material>("P0c/Lit");
            if (baseMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                baseMat = new Material(sh);
            }
            // 中文字体：用系统里有的。网页版没有系统字体，正式做的时候要随包带一个中文字体
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial Unicode MS" }, 16); } catch { font = null; }
            for (int i = 0; i < Count; i++)
            {
                wins[i] = PlayerPrefs.GetInt("leisure_w" + i, 0); losses[i] = PlayerPrefs.GetInt("leisure_l" + i, 0); last[i] = PlayerPrefs.GetInt("leisure_last" + i, 0);
            }
            chips = PlayerPrefs.GetInt("leisure_chips", -1);
            double.TryParse(PlayerPrefs.GetString("leisure_ban", "0"), out banUntil);
            for (int i = 0; i < 6; i++)
                walkers.Add(new Walker { X = -40f + i * 15f, Z = i % 2 == 0 ? 3f : -3f, Dir = i % 2 == 0 ? 1f : -1f, Line = "" });
        }

        void SaveRecords()
        {
            for (int i = 0; i < Count; i++) { PlayerPrefs.SetInt("leisure_w" + i, wins[i]); PlayerPrefs.SetInt("leisure_l" + i, losses[i]); PlayerPrefs.SetInt("leisure_last" + i, last[i]); }
            PlayerPrefs.SetInt("leisure_chips", chips);
            PlayerPrefs.SetString("leisure_ban", banUntil.ToString("R"));
            PlayerPrefs.Save();
        }

        static double UtcNow() { return (DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        /// <summary>工作人员对玩家的称呼（NPC-60）：按这个小游戏的历史成绩。</summary>
        string Title(int g)
        {
            if (wins[g] >= TitleAt && wins[g] >= losses[g]) return GoodTitle[g];
            if (losses[g] >= TitleAt && losses[g] > wins[g]) return BadTitle[g];
            return null;
        }

        void Win(int g, string what)
        {
            if (WinFxName[g].Length > 0)
            {
                winStreak[g] = Mathf.Min(MaxLayers, (now < winUntil[g] ? winStreak[g] : 0) + 1);
                winUntil[g] = Mathf.Min(Mathf.Max(winUntil[g], now) + CarryTime, now + MaxCarry);
                what += "（第 " + winStreak[g] + " 层，剩 " + ((winUntil[g] - now) / 60f).ToString("0.#") + " 分钟）";
            }
            WinCore(g, what);
        }
        void WinCore(int g, string what) { wins[g]++; last[g] = 1; staffLine = Staff[g] + "：“" + Cheer[g] + "”"; note = what; SaveRecords(); }
        void Lose(int g, string what) { winStreak[g] = 0; winUntil[g] = 0f; if (g == Gym) bikeUntil = 0f; losses[g]++; last[g] = 2; staffLine = Staff[g] + "：“" + Mock[g] + "”"; note = what; SaveRecords(); }
        void AddFx(string name, Color col, bool onFace)
        {
            // 同一种失败效果不重复叠：再来一次只是重新计时
            for (int i = fx.Count - 1; i >= 0; i--) if (fx[i].Name == name) fx.RemoveAt(i);
            fx.Add(new Fx { Name = name, Until = now + CarryTime, Col = col, OnFace = onFace });
        }

        bool CanEnter(int g)
        {
            if (g == Gym && now < soreUntil) { note = "两腿酸软，还要 " + (soreUntil - now).ToString("0") + " 秒才能再挑战"; return false; }
            if (g == Casino)
            {
                double left = banUntil - UtcNow();
                if (left > 0.0) { note = "输光被请出来了，还要 " + (left / 60.0).ToString("0") + " 分钟（1 个游戏日）才能再进赌场"; return false; }
            }
            return true;
        }

        void EnterVenue(int g)
        {
            if (g == Casino)
            {
                if (chips <= 0) chips = StartChips; // 第一次进门，或输光后隔了一个游戏日再来：发 5,000 筹码
                cstate = 0; bet = Mathf.Clamp(bet, 100, Mathf.Max(100, chips));
            }
            inside = g; note = "";
            string t = Title(g);
            string hello = t != null ? (t == GoodTitle[g] ? t + "来了！" : "哟，" + t + "。") : "欢迎光临。";
            string follow = last[g] == 1 ? AfterWin[g] : last[g] == 2 ? AfterLoss[g] : "";
            staffLine = Staff[g] + "：“" + hello + follow + "”";
            if (g == Bar) { cupsMe = 0; cupsNpc = 0; npcLayers = 0; barFemale = rng.Next(2) == 0; stripAt = -100f; vomitAt = -100f; flipAt = -100f; }
            if (g == Cinema) showing = false;
            if (g == Gym) riding = false;
            if (g == Garden) petting = false;
            if (g == Market) appraising = false;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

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

        // ---- 庭院：撸猫（NPC-55）
        void GardenStep(Keyboard kb, float dt)
        {
            if (!petting)
            {
                if (kb.spaceKey.wasPressedThisFrame) { petting = true; strokes = 0; lastDir = 0; catMood = 0; strokeLeft = StrokeTime; note = ""; staffLine = ""; }
                return;
            }
            strokeLeft -= dt;
            int dir = kb.aKey.wasPressedThisFrame ? 1 : kb.dKey.wasPressedThisFrame ? 2 : 0;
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
        void ShrineStep(Keyboard kb)
        {
            if (!kb.spaceKey.wasPressedThisFrame) return;
            if (now < fortuneNextAt) { note = "刚抽过，再等 " + (fortuneNextAt - now).ToString("0") + " 秒"; return; }
            double r = rng.NextDouble();
            luck = r < 0.10 ? -2 : r < 0.35 ? -1 : r < 0.65 ? 0 : r < 0.90 ? 1 : 2; // 概率为占位
            hasFortune = true; fortuneNextAt = now + ShrineCooldown;
            string what = "抽到 " + Fortune[luck + 2] + "：签插在你头顶，" + (luck > 0 ? "其他小游戏变容易" : luck < 0 ? "其他小游戏变难" : "不好不坏");
            if (luck > 0) Win(Shrine, what); else if (luck < 0) Lose(Shrine, what); else { note = what; staffLine = Staff[Shrine] + "：“中签，平平安安。”"; }
        }

        // ---- 黑市：鉴宝（NPC-57）
        void MarketStep(Keyboard kb, float dt)
        {
            if (!appraising)
            {
                if (!kb.spaceKey.wasPressedThisFrame) return;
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
                appraising = true; appraiseLeft = AppraiseTime + 2f * luck; note = ""; staffLine = "";
                return;
            }
            appraiseLeft -= dt;
            int pick = -2;
            if (kb.digit1Key.wasPressedThisFrame) pick = 0; if (kb.digit2Key.wasPressedThisFrame) pick = 1; if (kb.digit3Key.wasPressedThisFrame) pick = 2;
            if (kb.digit4Key.wasPressedThisFrame) pick = 3; if (kb.digit5Key.wasPressedThisFrame) pick = 4; if (kb.digit6Key.wasPressedThisFrame) pick = 5;
            if (kb.gKey.wasPressedThisFrame || appraiseLeft <= 0f) pick = -1; // 找不到不同处，就鉴定为真
            if (pick == -2) return;
            appraising = false;
            bool right = pick == diff;
            string truth = diff < 0 ? "这件是真品" : "这件是赝品，第 " + (diff + 1) + " 处与图鉴不同";
            if (right) Win(Market, "鉴定正确（" + truth + "）：头顶一沓发光钞票");
            else { AddFx("头上倒扣着一件赝品", new Color(0.55f, 0.45f, 0.35f), false); Lose(Market, "鉴定错了（" + truth + "）：赝品倒扣在你头上 3 分钟"); }
            inside = -1;
        }

        // ---- 电影院：敲扰民观众（NPC-61）。玩家坐最后一排，前排有人扰民时头上出现标志，用锤子敲他
        void CinemaStep(Keyboard kb, float dt)
        {
            if (!showing)
            {
                if (!kb.spaceKey.wasPressedThisFrame) return;
                showing = true; showT = 0f; nextNuisance = 1f; nextNormal = 2.5f; hammerBanUntil = 0f; hits = 0; wrong = 0; missed = 0; note = ""; staffLine = "";
                for (int i = 0; i < seatKind.Length; i++) { seatKind[i] = -1; seatBonk[i] = -100f; seatNormal[i] = -1; }
                return;
            }
            showT += dt;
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
            Line(ref y, "<b>" + Venue[g] + "：" + Game[g] + "</b>   战绩 " + wins[g] + " 胜 " + losses[g] + " 负" + (Title(g) != null ? "   称号：" + Title(g) : "") + "      Q 离开");
            if (!showing)
            {
                if (staffLine.Length > 0) { GUI.color = new Color(0.75f, 0.95f, 1f); Line(ref y, staffLine); GUI.color = Color.white; }
                Line(ref y, "你坐在最后一排。前排有人扰民就用鼠标点他，一锤子敲下去；被前面的人挡住的，你看不见也敲不到。");
                Line(ref y, "扰民：喧哗 ♪!!、看手机（亮光）、站起来挡人、小孩哭闹、打呼噜 Zzz。哈哈笑、咳嗽、挪身子是正常的，敲错禁敲 3 秒。");
                Line(ref y, "空格开场，" + ShowTime.ToString("0") + " 秒内敲中 " + WinHits + " 个算赢。" + (hasFortune ? "   签运 " + Fortune[luck + 2] + "：扰民的人露头时间" + (luck > 0 ? "延长 " : luck < 0 ? "缩短 " : "不变 ") + (Mathf.Abs(luck) * 0.2f).ToString("0.0") + " 秒" : ""));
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
            var ev = Event.current;
            Vector2 mp = ev.mousePosition;
            bool banned = showT < hammerBanUntil;
            if (!banned && ev.type == EventType.MouseDown && ev.button == 0)
            {
                hammerAt = now; hammerPos = mp;
                // 锤子敲到的是这条视线上最靠近你的那个人：前面的人挡着，就敲不到更前面的
                Ray ray = cam.ScreenPointToRay(new Vector3(mp.x * s, Screen.height - mp.y * s, 0f));
                int seat = FirstSeat(ray.origin, ray.direction, 60f, -1);
                if (seat >= 0)
                {
                    int kind = seatKind[seat], normal = kind < 0 ? seatNormal[seat] : -1;
                    seatBonk[seat] = now;
                    if (kind >= 0) { hits++; seatKind[seat] = -1; note = "敲中：" + Nuisance[kind]; }
                    else
                    {
                        // 敲错：禁敲 3 秒（NPC-66）
                        wrong++; hammerBanUntil = showT + BanTime;
                        note = (normal == 0 ? "人家只是笑了一下" : normal == 1 ? "人家只是咳嗽了一声" : normal == 2 ? "人家只是挪了挪身子" : "误伤了一位安静看电影的观众") + "：禁敲 3 秒";
                    }
                }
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

        // ------------------------------------------------------------------ 绘制
        void PlaceCamera()
        {
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 camPos; Quaternion camRot;
            if (view == 1) { camPos = pos + new Vector3(0f, 1.65f, 0f); camRot = rot; }
            else if (view == 2) { camRot = Quaternion.Euler(58f, 0f, 0f); camPos = pos + new Vector3(0f, 22f, -14f); }
            else { camPos = pos + new Vector3(0f, 2.8f, 0f) - rot * Vector3.forward * 8f; if (camPos.y < 0.5f) camPos.y = 0.5f; camRot = rot; }
            if (entering >= 0)
            {
                // 进门转场（NPC-62），三种视角各不相同
                float k = Mathf.SmoothStep(0f, 1f, enterT);
                Vector3 door = DoorPos(entering), inw = Inward(entering);
                if (view == 1)
                {
                    // 第一人称：转向门，自己走进去，门在眼前打开
                    Vector3 eye = Vector3.Lerp(camPos, door + inw * 2.5f + Vector3.up * 1.65f, k);
                    camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(inw), Mathf.Clamp01(enterT * 3f)); camPos = eye;
                }
                else if (view == 0)
                {
                    // 第三人称：镜头绕到角色正面，看着他走进门
                    Vector3 walker = Vector3.Lerp(pos, door + inw * 1.5f, k);
                    Vector3 front = walker - inw * 6f + Vector3.up * 2.2f + Vector3.Cross(Vector3.up, inw) * (3f * (1f - k));
                    camPos = Vector3.Lerp(camPos, front, Mathf.Clamp01(enterT * 2.2f)); camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(walker + Vector3.up * 1.2f - camPos), Mathf.Clamp01(enterT * 2.2f));
                }
                else
                {
                    // 俯视：屋顶掀开，镜头从门这一侧斜着扎进屋里。不转成垂直向下，保持从玩家这边看过去的方向
                    Vector3 over = VenuePos(entering) - inw * Mathf.Lerp(18f, 9f, k) + new Vector3(0f, Mathf.Lerp(22f, 8f, k), 0f);
                    camPos = Vector3.Lerp(camPos, over, k); camRot = Quaternion.Slerp(camRot, Quaternion.LookRotation(VenuePos(entering) + Vector3.up - over), k);
                }
            }
            if (inside == Cinema) CinemaCamera(out camPos, out camRot);
            cam.transform.SetPositionAndRotation(camPos, camRot);
        }

        void Box(Vector3 centre, Vector3 size, Color c, float yawDeg = 0f)
        {
            Graphics.DrawMesh(cube, Matrix4x4.TRS(centre, Quaternion.Euler(0f, yawDeg, 0f), size), Mat(c), 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        void Draw()
        {
            if (inside == Cinema) { DrawCinema(); return; }
            Box(new Vector3(0f, -0.25f, 0f), new Vector3(140f, 0.5f, 60f), new Color(0.30f, 0.36f, 0.30f));
            Box(new Vector3(0f, 0.01f, 0f), new Vector3(96f, 0.05f, 14f), new Color(0.42f, 0.42f, 0.44f)); // 街道
            float ek = entering >= 0 ? Mathf.SmoothStep(0f, 1f, enterT) : 0f;
            for (int i = 0; i < Count; i++)
            {
                Vector3 v = VenuePos(i), d = DoorPos(i), size = VenueSize(i), inw = Inward(i), side = Vector3.Cross(Vector3.up, inw);
                bool me = i == entering;
                // 俯视进门时屋顶掀开，能看见屋里；其余时候屋顶盖着
                if (me && view == 2)
                {
                    Box(v + new Vector3(0f, 0.1f, 0f), new Vector3(size.x, 0.2f, size.z), VenueCol[i] * 0.6f);
                    Box(v + new Vector3(0f, 3f, size.z * 0.5f), new Vector3(size.x, 6f, 0.4f), VenueCol[i]); Box(v + new Vector3(0f, 3f, -size.z * 0.5f), new Vector3(size.x, 6f, 0.4f), VenueCol[i]);
                    Box(v + new Vector3(size.x * 0.5f, 3f, 0f), new Vector3(0.4f, 6f, size.z), VenueCol[i]); Box(v + new Vector3(-size.x * 0.5f, 3f, 0f), new Vector3(0.4f, 6f, size.z), VenueCol[i]);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(v + new Vector3(-size.x * 0.5f * ek, 6.2f + ek * 7f, 0f), Quaternion.Euler(0f, 0f, ek * 70f), new Vector3(size.x + 0.6f, 0.4f, size.z + 0.6f)), Mat(VenueCol[i] * 0.75f), 0, null, 0, null, ShadowCastingMode.Off, false);
                    Box(v + new Vector3(0f, 0.6f, 0f), new Vector3(3f, 1.2f, 1.4f), new Color(0.45f, 0.30f, 0.18f)); // 屋里的台子
                }
                else
                {
                    Box(v + new Vector3(0f, 3f, 0f), size, VenueCol[i]);
                    Box(v + new Vector3(0f, 6.2f, 0f), new Vector3(size.x + 0.6f, 0.4f, size.z + 0.6f), VenueCol[i] * 0.75f);
                }
                // 门：第一、第三人称进门时向一侧滑开
                float open = me && view != 2 ? Mathf.Clamp01(enterT * 2.5f) : 0f;
                Vector3 doorC = d + inw * 0.95f + Vector3.up * 1.3f + side * (open * 2.3f);
                Graphics.DrawMesh(cube, Matrix4x4.TRS(doorC, Quaternion.LookRotation(inw), new Vector3(2.4f, 2.6f, 0.3f)), Mat(new Color(0.15f, 0.15f, 0.17f)), 0, null, 0, null, ShadowCastingMode.Off, false);
                Box(d + side * 2.4f + Vector3.up * 0.9f, new Vector3(0.7f, 1.8f, 0.45f), new Color(0.90f, 0.85f, 0.75f)); // 工作人员
            }
            for (int i = 0; i < walkers.Count; i++)
                Box(new Vector3(walkers[i].X, 0.9f, walkers[i].Z), new Vector3(0.7f, 1.8f, 0.45f), new Color(0.55f, 0.70f, 0.85f), walkers[i].Dir > 0f ? 90f : -90f);

            // 玩家：第一人称不画自己；进门时走向门里
            Vector3 pp = pos; float pyaw = yaw;
            if (entering >= 0) { pp = Vector3.Lerp(pos, DoorPos(entering) + Inward(entering) * 1.5f, ek); pyaw = Quaternion.LookRotation(Inward(entering)).eulerAngles.y; }
            if (view == 2 && entering < 0) pyaw = 0f;
            var prot = Quaternion.Euler(0f, pyaw, 0f);
            bool drawBody = !(view == 1 && inside < 0);
            float sway = now < soreUntil ? Mathf.Sin(now * 9f) * 8f : 0f; // 两腿酸软：摇摇晃晃
            float lift = bikeUntil > 0f ? 0.45f * FxScale(Gym) : 0f;
            if (drawBody) Graphics.DrawMesh(cube, Matrix4x4.TRS(pp + new Vector3(0f, 0.9f + lift, 0f), prot * Quaternion.Euler(0f, 0f, sway), new Vector3(0.7f, 1.8f, 0.45f)), Mat(new Color(0.90f, 0.25f, 0.22f)), 0, null, 0, null, ShadowCastingMode.Off, false);
            if (bikeUntil > 0f)
            {
                // 单车：车架、车把、两个轮子
                Color dark = new Color(0.15f, 0.15f, 0.18f);
                float bs = FxScale(Gym); // 连赢越多，车越大
                PartBox(pp, prot, new Vector3(0f, 0.55f, 0f) * bs, new Vector3(0.12f, 0.12f, 1.5f) * bs, new Color(0.85f, 0.2f, 0.2f));
                PartBox(pp, prot, new Vector3(0f, 0.95f, 0.6f) * bs, new Vector3(0.7f, 0.08f, 0.08f) * bs, dark);
                PartBox(pp, prot, new Vector3(0f, 0.35f, 0.75f) * bs, new Vector3(0.1f, 0.7f, 0.7f) * bs, dark);
                PartBox(pp, prot, new Vector3(0f, 0.35f, -0.75f) * bs, new Vector3(0.1f, 0.7f, 0.7f) * bs, dark);
            }
            float top = 1.9f + lift;
            // 胜利特效（NPC-69）：同时带着几种时轮换展示，每种 10 秒；大小按连赢层数
            int headCount = 0, showG = -1;
            for (int g = 0; g < Count; g++) if (HeadFx(g) && now < winUntil[g]) headCount++;
            if (headCount > 0)
            {
                int turn = (int)(now / RotateEvery) % headCount;
                for (int g = 0; g < Count; g++) if (HeadFx(g) && now < winUntil[g]) { if (turn == 0) { showG = g; break; } turn--; }
            }
            aceShown = false;
            if (showG >= 0)
            {
                float sc = FxScale(showG);
                Vector3 b0 = pp + new Vector3(0f, top, 0f);
                if (showG == Bar)
                {
                    // 酒吧赢了：一枚不断被抛起来的硬币，在空中翻转
                    float ph = (now * 1.4f) % 1f, up = Mathf.Sin(ph * Mathf.PI) * 0.9f;
                    var flip = prot * Quaternion.Euler(ph * 1440f, 0f, 0f);
                    PartBox(b0 + new Vector3(0f, (0.25f + up) * sc, 0f), flip, Vector3.zero, new Vector3(0.42f, 0.05f, 0.42f) * sc, new Color(1f, 0.82f, 0.2f));
                    PartBox(b0 + new Vector3(0f, (0.25f + up) * sc, 0f), flip, Vector3.zero, new Vector3(0.26f, 0.07f, 0.26f) * sc, new Color(0.85f, 0.62f, 0.1f));
                    top += 1.3f * sc;
                }
                else if (showG == Casino)
                {
                    // 赌场赢了：头顶三张牌，牌面是三个 A
                    for (int k = 0; k < 3; k++)
                    {
                        var fan = prot * Quaternion.Euler(0f, 0f, (1 - k) * 16f);
                        Vector3 lp = new Vector3((k - 1) * 0.34f, 0.42f - Mathf.Abs(k - 1) * 0.05f, 0f) * sc;
                        PartBox(b0, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.36f, 0.52f, 0.02f) * sc, Color.white);
                        PartBox(b0, fan, Quaternion.Inverse(fan) * (prot * (lp + new Vector3(0f, -0.08f * sc, 0f))), new Vector3(0.12f, 0.12f, 0.03f) * sc, k == 1 ? new Color(0.85f, 0.1f, 0.15f) : new Color(0.1f, 0.1f, 0.12f));
                        aceAt[k] = b0 + prot * (lp + new Vector3(0f, 0.12f * sc, 0f));
                    }
                    aceShown = true;
                    top += 0.8f * sc;
                }
                else if (showG == Garden)
                {
                    // 猫趴在头顶：身子、脑袋、两只耳朵、垂下来的尾巴
                    Color fur = new Color(0.95f, 0.65f, 0.25f);
                    PartBox(b0, prot, new Vector3(0f, 0.15f, -0.05f) * sc, new Vector3(0.5f, 0.28f, 0.7f) * sc, fur);
                    PartBox(b0, prot, new Vector3(0f, 0.28f, 0.38f) * sc, new Vector3(0.34f, 0.3f, 0.3f) * sc, fur);
                    PartBox(b0, prot, new Vector3(-0.11f, 0.48f, 0.38f) * sc, new Vector3(0.1f, 0.12f, 0.08f) * sc, fur); PartBox(b0, prot, new Vector3(0.11f, 0.48f, 0.38f) * sc, new Vector3(0.1f, 0.12f, 0.08f) * sc, fur);
                    PartBox(b0, prot, new Vector3(0.2f + Mathf.Sin(now * 3f) * 0.06f, -0.1f, -0.42f) * sc, new Vector3(0.07f, 0.45f, 0.07f) * sc, fur);
                    top += 0.5f * sc;
                }
                else if (showG == Market)
                {
                    // 一沓发光的钞票：忽明忽暗，外面一圈光
                    float glow = 0.75f + 0.25f * Mathf.Sin(now * 8f);
                    for (int k = 0; k < 5; k++) PartBox(b0, prot, new Vector3(0f, 0.06f + k * 0.07f, 0f) * sc, new Vector3(0.6f, 0.05f, 0.32f) * sc, new Color(0.35f * glow, 1f * glow, 0.45f * glow));
                    PartBox(b0, prot, new Vector3(0f, 0.2f, 0f) * sc, new Vector3(0.9f * glow, 0.02f, 0.6f * glow) * sc, new Color(1f, 1f, 0.6f));
                    top += 0.5f * sc;
                }
                else
                {
                    // 一把旋转发光的锤子，造型与电影院里用的那把一样（灰色锤头、木柄）
                    float hg = 0.8f + 0.2f * Mathf.Sin(now * 7f);
                    var spin = prot * Quaternion.Euler(0f, now * 200f, 0f);
                    PartBox(b0, spin, new Vector3(0f, 0.75f, 0f) * sc, new Vector3(0.62f, 0.34f, 0.34f) * sc, new Color(0.80f * hg, 0.82f * hg, 0.86f * hg));
                    PartBox(b0, spin, new Vector3(0f, 0.35f, 0f) * sc, new Vector3(0.1f, 0.6f, 0.1f) * sc, new Color(0.55f, 0.38f, 0.22f));
                    PartBox(b0, spin, new Vector3(0f, 0.75f, 0f) * sc, new Vector3(0.9f * hg, 0.03f, 0.6f * hg) * sc, new Color(1f, 1f, 0.6f));
                    top += 1.0f * sc;
                }
            }
            for (int i = 0; i < fx.Count; i++)
            {
                string n = fx[i].Name;
                if (n.Contains("想吐"))
                {
                    // 酒吧输了：一脸想吐的表情，脸发绿，鼓着腮帮子，嘴角往下滴
                    PartBox(pp, prot, new Vector3(0f, 1.55f + lift, 0.24f), new Vector3(0.5f, 0.5f, 0.04f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(-0.12f, 1.65f + lift, 0.27f), new Vector3(0.12f, 0.03f, 0.02f), Color.black); PartBox(pp, prot, new Vector3(0.12f, 1.65f + lift, 0.27f), new Vector3(0.12f, 0.03f, 0.02f), Color.black);
                    float puff = 0.06f + 0.03f * Mathf.Sin(now * 5f);
                    PartBox(pp, prot, new Vector3(-0.2f, 1.47f + lift, 0.27f), new Vector3(0.14f, 0.14f, puff), fx[i].Col); PartBox(pp, prot, new Vector3(0.2f, 1.47f + lift, 0.27f), new Vector3(0.14f, 0.14f, puff), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, 1.42f + lift, 0.27f), new Vector3(0.14f, 0.05f, 0.02f), new Color(0.35f, 0.5f, 0.15f));
                    float drip = (now * 0.8f) % 1f;
                    PartBox(pp, prot, new Vector3(0.05f, 1.38f + lift - drip * 0.5f, 0.28f), new Vector3(0.05f, 0.09f, 0.03f), new Color(0.45f, 0.65f, 0.2f));
                }
                else if (n.Contains("牌背"))
                {
                    // 赌场输了：头顶三张牌，全是牌背
                    for (int k = 0; k < 3; k++)
                    {
                        var fan = prot * Quaternion.Euler(0f, 0f, (1 - k) * 16f);
                        Vector3 lp = new Vector3((k - 1) * 0.34f, top + 0.42f - Mathf.Abs(k - 1) * 0.05f, 0f);
                        PartBox(pp, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.36f, 0.52f, 0.02f), fx[i].Col);
                        PartBox(pp, fan, Quaternion.Inverse(fan) * (prot * lp), new Vector3(0.26f, 0.42f, 0.03f), new Color(0.45f, 0.55f, 0.85f));
                    }
                    top += 0.8f;
                }
                else if (n.Contains("锤子"))
                {
                    // 电影院输了（NPC-67）：同一把锤子悬在头后面，一下一下敲在头上
                    float beat = Mathf.Abs(Mathf.Sin(now * 6f)); // 0 是敲到头，1 是举到最高
                    var swing = prot * Quaternion.Euler(-80f * beat, 0f, 0f);
                    Vector3 pivot = pp + prot * new Vector3(0f, top + 0.15f, -0.75f);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(pivot + swing * new Vector3(0f, 0f, 0.35f), swing, new Vector3(0.1f, 0.1f, 0.7f)), Mat(new Color(0.55f, 0.38f, 0.22f)), 0, null, 0, null, ShadowCastingMode.Off, false);
                    Graphics.DrawMesh(cube, Matrix4x4.TRS(pivot + swing * new Vector3(0f, 0f, 0.75f), swing, new Vector3(0.62f, 0.34f, 0.34f)), Mat(fx[i].Col), 0, null, 0, null, ShadowCastingMode.Off, false);
                }
                else if (n.Contains("脸上"))
                {
                    // 猫像抱脸虫一样扒在脸上：身子贴脸，四条腿抱住头，尾巴甩来甩去
                    PartBox(pp, prot, new Vector3(0f, 1.55f + lift, 0.32f), new Vector3(0.5f, 0.45f, 0.3f), fx[i].Col);
                    for (int k = 0; k < 4; k++) PartBox(pp, prot, new Vector3(k % 2 == 0 ? -0.33f : 0.33f, (k < 2 ? 1.72f : 1.40f) + lift, 0.12f), new Vector3(0.12f, 0.12f, 0.45f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(Mathf.Sin(now * 6f) * 0.15f, 1.2f + lift, 0.38f), new Vector3(0.08f, 0.4f, 0.08f), fx[i].Col);
                }
                else
                {
                    // 赝品：一只倒扣的瓶子，瓶口朝下罩住头
                    PartBox(pp, prot, new Vector3(0f, top - 0.05f, 0f), new Vector3(0.62f, 0.5f, 0.62f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, top + 0.35f, 0f), new Vector3(0.4f, 0.35f, 0.4f), fx[i].Col);
                    PartBox(pp, prot, new Vector3(0f, top + 0.6f, 0f), new Vector3(0.5f, 0.1f, 0.5f), fx[i].Col * 0.8f);
                    top += 0.75f;
                }
            }
            if (hasFortune)
            {
                // 签：一根竹签，顶上一块按吉凶上色的签牌
                Color fc = luck > 0 ? new Color(0.95f, 0.25f, 0.2f) : luck < 0 ? new Color(0.25f, 0.25f, 0.3f) : new Color(0.9f, 0.85f, 0.7f);
                PartBox(pp, prot, new Vector3(0.18f, top + 0.4f, 0f), new Vector3(0.05f, 0.8f, 0.05f), new Color(0.8f, 0.7f, 0.45f));
                PartBox(pp, prot, new Vector3(0.18f, top + 0.85f, 0f), new Vector3(0.22f, 0.3f, 0.04f), fc);
            }
        }

        void PartBox(Vector3 origin, Quaternion rot, Vector3 local, Vector3 size, Color c)
        {
            Graphics.DrawMesh(cube, Matrix4x4.TRS(origin + rot * local, rot, size), Mat(c), 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        // ------------------------------------------------------------------ 界面
        void WorldLabel(Vector3 world, string text, GUIStyle style, float s)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) return;
            GUI.Label(new Rect(sp.x / s - 150f, (Screen.height - sp.y) / s - 12f, 300f, 24f), text, style);
        }

        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 15, richText = true, wordWrap = true };
                big = new GUIStyle(label) { fontSize = 22, alignment = TextAnchor.MiddleCenter };
                bubble = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter };
                if (font != null) { label.font = font; big.font = font; bubble.font = font; }
            }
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
                    if ((DoorPos(i) - pos).magnitude < 4.5f) WorldLabel(DoorPos(i) + new Vector3(0f, 3.2f, 0f), "<b>按 E 进入</b>", bubble, s);
                }
                if (aceShown) { GUI.color = Color.black; for (int k = 0; k < 3; k++) WorldLabel(aceAt[k], "<b>A</b>", bubble, s); GUI.color = Color.white; }
                for (int i = 0; i < walkers.Count; i++)
                    if (walkers[i].Line.Length > 0 && now - walkers[i].SaidAt < 4f) WorldLabel(new Vector3(walkers[i].X, 2.5f, walkers[i].Z), walkers[i].Line, bubble, s);
                GUI.Box(new Rect(8f, 8f, 720f, 96f), "");
                float y = 12f;
                Line(ref y, "<b>休闲街</b>   WASD 移动，鼠标转视角（点一下画面锁定，Esc 松开），门口按 E 进入   V 切换视角：" + ViewName[view]);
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
            PanelLine(px, ref y, rec + "      Q 离开");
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
                    PanelLine(px, ref y, "按 A 猜正面，按 D 猜反面。");
                    PanelLine(px, ref y, "猜错你喝一杯，满 5 杯吐一次；猜对" + Staff[Bar] + "喝一杯，满 5 杯脱一件衣服。");
                    PanelLine(px, ref y, "你：" + cupsMe + " / 5 杯      " + Staff[Bar] + "：" + cupsNpc + " / 5 杯，已脱 " + npcLayers + " 件");
                    BarGui(px, py);
                    break;
                case Casino:
                    PanelLine(px, ref y, "筹码 " + chips + "   下注 " + bet + "（A 减 100，D 加 100）");
                    if (cstate == 0) PanelLine(px, ref y, "空格发牌。筹码不能带走，下次接着玩；输光会被请出去，1 个游戏日后才能再进。");
                    else
                    {
                        string ph = "", dh = "";
                        for (int i = 0; i < hand.Count; i++) ph += CardName(hand[i]) + "  ";
                        for (int i = 0; i < dealer.Count; i++) dh += (cstate == 1 && i == 1 ? "▮▮" : CardName(dealer[i])) + "  ";
                        PanelLine(px, ref y, "你：" + ph + "  共 " + Total(hand) + " 点");
                        PanelLine(px, ref y, "庄家：" + dh + (cstate == 2 ? "  共 " + Total(dealer) + " 点" : ""));
                        PanelLine(px, ref y, cstate == 1 ? "H 要牌   S 停牌   X 加倍（只能在头两张牌时）" : "空格再来一局");
                    }
                    PanelLine(px, ref y, "规则：庄家不到 17 点必须要牌；黑杰克赔 3:2。本版没有分牌和保险。");
                    break;
                case Gym:
                    PanelLine(px, ref y, "跟着节奏交替按 A 和 D 蹬车。节奏忽快忽慢，每 10 秒加快一次，踩错为止。");
                    PanelLine(px, ref y, "坚持 30 秒以上：把单车骑上街 3 分钟。不到 30 秒：两腿酸软，移速减半 30 秒。");
                    if (!riding) PanelLine(px, ref y, "空格开始。");
                    else
                    {
                        PanelLine(px, ref y, "已坚持 " + gymT.ToString("0.0") + " 秒      下一脚：<b>" + (expectLeft ? "A（左）" : "D（右）") + "</b>");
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
                    PanelLine(px, ref y, "只有两个方向：A 向前撸，D 向后撸。");
                    PanelLine(px, ref y, "猫眯眼是舒服，继续同一个方向；猫龇牙是不舒服，要换方向。撸满 10 下成功。");
                    if (!petting) PanelLine(px, ref y, "空格开始。");
                    else
                    {
                        GUI.Label(new Rect(px, y + 6f, 660f, 60f), strokes == 0 ? "猫看着你（第一下随便哪个方向）" : catMood == 0 ? "<b>猫眯起了眼</b>（＝ω＝）" : "<b>猫龇牙了</b>（｀皿´）", big);
                        y += 72f;
                        PanelLine(px, ref y, "已撸 " + strokes + " / 10 下      上一下：" + (lastDir == 0 ? "—" : lastDir == 1 ? "向前" : "向后") + "      剩 " + Mathf.Max(0f, strokeLeft).ToString("0.0") + " 秒");
                    }
                    CatGui(px, py);
                    break;
                case Shrine:
                    PanelLine(px, ref y, "空格抽签：上上签、上签、中签、下签、下下签。");
                    PanelLine(px, ref y, "签插在你头顶，让其他小游戏变容易或变难。");
                    PanelLine(px, ref y, hasFortune ? "现在的签：<b>" + Fortune[luck + 2] + "</b>" : "你还没有签。");
                    break;
                case Market:
                    PanelLine(px, ref y, "对照图鉴找出物品上不一样的那一处：按 1 到 6 指出来；找不到就按 G 鉴定为真。");
                    if (!appraising) PanelLine(px, ref y, "空格开始。对了头顶发光钞票 3 分钟，错了赝品倒扣在头上 3 分钟。");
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
                        for (int i = 0; i < 6; i++) GUI.Label(new Rect(px + 100f + i * 90f, y, 80f, 22f), (i + 1).ToString(), bubble);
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
