// P1j 休闲街：六个娱乐场所的小游戏与工作人员（NPC-51 至 NPC-60）。产区里的娱乐设施和空间站的休闲场所用的是同一套（NPC-58）。
// 单机。成绩存在本机，工作人员按成绩称呼玩家（NPC-60）。台词与称号是 Claude 按授权设计的提案（NPC-59），可随意改。
// 时间限制、概率、门槛等数值全是占位，不是规则。
// 操作（STN-R61）：方向加三个功能键“确定”“返回”“视角”，键盘、手柄、触屏、鼠标都能玩（LeisureApp.Pad.cs）；街上按住鼠标右键转视角。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class LeisureApp : MonoBehaviour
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

        // ---- 由游戏挂起来时（Hosted；P0cApp.StationRooms.cs）：用游戏的镜头，出去时把镜头和环境光还原，街上多一个“回空间站”的按钮
        public bool Hosted; public Action OnLeave; public Camera UseCamera;
        CameraClearFlags keepFlags; Color keepBack, keepAmbient; float keepFov, keepNear, keepFar;
        void OnDestroy()
        {
            if (!Hosted || cam == null) return;
            cam.clearFlags = keepFlags; cam.backgroundColor = keepBack; cam.fieldOfView = keepFov; cam.nearClipPlane = keepNear; cam.farClipPlane = keepFar;
            RenderSettings.ambientLight = keepAmbient;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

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
            cam = UseCamera != null ? UseCamera : Camera.main;
            if (cam == null) { var go = new GameObject("Camera"); cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            keepFlags = cam.clearFlags; keepBack = cam.backgroundColor; keepFov = cam.fieldOfView; keepNear = cam.nearClipPlane; keepFar = cam.farClipPlane; keepAmbient = RenderSettings.ambientLight;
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

    }
}
