// P1 产区尺寸测试场（WLD 产区尺寸、CF-09 机器人数量上限复核）。
// 单机、不连服务器、不走模拟核心：只用来感受“一个产区多大才够建成都市、从一头到另一头要多久”。
// 这里的建筑方块尺寸、载具速度、机器人外形都是测试用的占位，不是规则。
// 操作：WASD 移动，鼠标转视角（点一下画面锁定鼠标，Esc 松开），F 开关飞行，E 上升，Q 下降，Tab 切换移动速度。
//       1-4 切换产区边长；[ ] 选方块；左键摆放，右键拆除；G 一键铺满都市，C 清空；N 加 50 个机器人，B 清空机器人；
//       M 俯视全图（此时用鼠标直接点地面摆放）；T 秒表。
// P1g 地貌与招牌事件（WLD-74 至 WLD-121）：L 切换地貌，R 换一张随机地图，K 开始或停止对局时钟，X 时钟快进 10 倍，
//       J 直接跳到下一个招牌事件前 5 秒。招牌事件只在对局时钟走着的时候发生（WLD-118）。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp : MonoBehaviour
    {
        static readonly float[] Sizes = { 256f, 384f, 512f, 768f };
        const float Grid = 4f;          // 摆放对齐的格子
        const float WalkSpeed = 6f;     // 与玩家单位的移动速度一致（Rules.cs）
        const float FlyUp = 4f, FlyDown = 10f; // 与规则里的飞行升降速度一致
        const float BodyR = 0.45f, BodyH = 1.8f;
        static readonly float[] Speeds = { WalkSpeed, 12f, 24f };
        static readonly string[] SpeedNames = { "walk 6 m/s (rule value)", "12 m/s (test only)", "24 m/s (test only)" };

        struct Preset { public string Name; public Vector3 Size; public int Col; }
        static readonly Preset[] Presets =
        {
            new Preset { Name = "wall 4x4x4",        Size = new Vector3(4f, 4f, 4f),    Col = 0 },
            new Preset { Name = "small 8x8x8",       Size = new Vector3(8f, 8f, 8f),    Col = 1 },
            new Preset { Name = "medium 16x12x16",   Size = new Vector3(16f, 12f, 16f), Col = 2 },
            new Preset { Name = "large 32x16x32",    Size = new Vector3(32f, 16f, 32f), Col = 3 },
            new Preset { Name = "tower 8x32x8",      Size = new Vector3(8f, 32f, 8f),   Col = 4 },
            new Preset { Name = "pontoon 8x1x8 (floats)", Size = new Vector3(8f, 1f, 8f), Col = 15 },
        };
        const int PontoonPreset = 5;
        static readonly Color[] Palette =
        {
            new Color(0.55f, 0.58f, 0.62f), // 0 墙
            new Color(0.85f, 0.62f, 0.35f), // 1 小型
            new Color(0.40f, 0.62f, 0.80f), // 2 中型
            new Color(0.62f, 0.45f, 0.75f), // 3 大型
            new Color(0.85f, 0.80f, 0.45f), // 4 高塔
            new Color(0.27f, 0.36f, 0.27f), // 5 地面
            new Color(0.20f, 0.27f, 0.20f), // 6 网格线
            new Color(0.10f, 0.22f, 0.12f), // 7 荒野边界
            new Color(1.00f, 0.82f, 0.15f), // 8 参照框与预览
            new Color(0.90f, 0.25f, 0.22f), // 9 玩家
            new Color(0.22f, 0.50f, 0.95f), // 10 机器人
            new Color(0.47f, 0.42f, 0.38f), // 11 天然岩石与遗迹残墙
            new Color(0.20f, 0.20f, 0.22f), // 12 遗迹顶部的梁
            new Color(0.45f, 0.25f, 0.18f), // 13 沙虫
            new Color(0.80f, 0.82f, 0.85f), // 14 飓风
            new Color(0.60f, 0.42f, 0.25f), // 15 浮桥
            new Color(0.50f, 0.40f, 0.24f), // 16 沙面隆起
        };
        const int ColGround = 5, ColLine = 6, ColWild = 7, ColGold = 8, ColPlayer = 9, ColRobot = 10, ColRock = 11, ColBeam = 12, ColWorm = 13, ColWind = 14, ColSwell = 16;
        static readonly string[] LandNames = { "flat (size test)", "plain", "desert", "canyon", "archipelago", "ruins" };

        struct Block
        {
            public Vector3 Min, Max; public int Col;
            public bool Natural;            // 天然障碍：不能拆（WLD-88）
            public bool Float;              // 浮在水面上，随潮水升降；退潮时搁浅在海底（WLD-90、WLD-120）
            public float SupX, SupZ, Rel;   // 浮动时：支撑点与相对支撑面的高度
        }
        struct Robot { public Vector3 Pos, Target; public float Hp, Cool; }

        // ---- 从星球轨道降落进来（P1i）：外部指定地貌与地图种子；离开时把布局交回去，轨道上据此显示（WLD-10）
        public struct SummaryBlock { public float X, Z, SX, SZ, H; public Color Col; } // 位置与尺寸都按产区边长归一化
        public static readonly Dictionary<int, List<SummaryBlock>> Summaries = new Dictionary<int, List<SummaryBlock>>();
        static readonly Dictionary<int, List<Block>> savedZones = new Dictionary<int, List<Block>>();
        public static int StartLandform = -1, StartSeed, StartKey = -1;
        public static System.Action OnLeave;
        int zoneKey = -1; bool started;

        /// <summary>进入某个产区：同一个产区每次进来地图相同（WLD-89），上次摆的东西还在（WLD-48）。</summary>
        public void Enter(int landform, int mapSeed, int key)
        {
            StartLandform = landform; StartSeed = mapSeed; StartKey = key;
            if (!started) return;
            landIdx = Mathf.Clamp(landform, 0, LandNames.Length - 1); seed = mapSeed; zoneKey = key; overview = false;
            Regenerate();
            List<Block> saved;
            if (key >= 0 && savedZones.TryGetValue(key, out saved)) { blocks.Clear(); blocks.AddRange(saved); staticDirty = true; }
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.68f, 0.80f);
            cam.fieldOfView = 50f; cam.nearClipPlane = 0.3f; cam.farClipPlane = 3000f;
        }

        void Leave()
        {
            if (zoneKey >= 0)
            {
                savedZones[zoneKey] = new List<Block>(blocks);
                var list = new List<SummaryBlock>();
                float sz = Size;
                for (int i = 0; i < blocks.Count && list.Count < 400; i++)
                {
                    var b = blocks[i];
                    if (b.Natural) continue;
                    list.Add(new SummaryBlock { X = (b.Min.x + b.Max.x) * 0.5f / sz, Z = (b.Min.z + b.Max.z) * 0.5f / sz, SX = (b.Max.x - b.Min.x) / sz, SZ = (b.Max.z - b.Min.z) / sz, H = (b.Max.y - b.Min.y) / sz, Col = Palette[b.Col] });
                }
                Summaries[zoneKey] = list;
            }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
            enabled = false;
            var cb = OnLeave;
            if (cb != null) cb();
        }

        int sizeIdx = 3, presetIdx = 1, speedIdx; // 默认用最大的 768 米开发和测试（PVE-05）
        float Size { get { return Sizes[sizeIdx]; } }
        readonly List<Block> blocks = new List<Block>();
        readonly List<Robot> robots = new List<Robot>();

        Vector3 pos = new Vector3(0f, 0f, 0f);
        float yaw, pitch = 15f, velY;
        bool flying, overview, grounded = true;
        bool timing; float timeSec, timeDist;
        bool aimValid; Vector3 aimPoint;

        // 地貌与招牌事件
        readonly ZoneLandform land = new ZoneLandform();
        int landIdx, seed = 1;
        Mesh terrainMesh; Texture2D terrainTex; Material terrainMat; Vector3[] tv; Color32[] tc;
        float shownWater = -12345f, visualTimer;
        bool clockOn; float clock; int clockMul = 1;
        Vector3 lastSafe;
        string msg = ""; float msgUntil; int eaten, blown, washed;
        bool quietPlace;
        // 平原飓风（WLD-114）
        bool windOn; Vector2 windPos, windEnd; int windCount;
        // 沙漠沙虫（WLD-76、81、82）
        const float WormCycle = 45f, WormWarn = 10f, WormPass = 6f, WormStretch = 70f;
        float wormX0; int wormCycleIdx = -1;
        // 峡谷暴雨（WLD-115）
        bool flooded, carried; int carryCurve; float robotHoldUntil;
        // 遗迹破顶（WLD-117、121）
        bool roofBroken;

        Camera cam;
        Mesh cube;
        Material[] mats;
        readonly List<Matrix4x4>[] staticBatches = new List<Matrix4x4>[Palette.Length];
        readonly List<Matrix4x4>[] dynBatches = new List<Matrix4x4>[Palette.Length];
        readonly Matrix4x4[] chunk = new Matrix4x4[1023];
        bool staticDirty = true;
        GUIStyle label;
        System.Random rng = new System.Random(12345);

        void Start()
        {
            Application.targetFrameRate = 60;
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Camera");
                cam = go.AddComponent<Camera>();
                go.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.68f, 0.80f);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 3000f;
            if (FindAnyObjectByType<Light>() == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.2f;
                l.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
                l.shadows = LightShadows.None;
            }
            RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);

            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var baseMat = Resources.Load<Material>("P0c/Lit");
            if (baseMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                if (sh != null) baseMat = new Material(sh);
            }
            if (baseMat != null) { terrainMat = new Material(baseMat); if (terrainMat.HasProperty("_BaseColor")) terrainMat.SetColor("_BaseColor", Color.white); if (terrainMat.HasProperty("_Color")) terrainMat.SetColor("_Color", Color.white); }
            mats = new Material[Palette.Length];
            for (int i = 0; i < Palette.Length; i++)
            {
                staticBatches[i] = new List<Matrix4x4>();
                dynBatches[i] = new List<Matrix4x4>();
                if (baseMat == null) continue;
                var m = new Material(baseMat);
                m.enableInstancing = true;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Palette[i]);
                if (m.HasProperty("_Color")) m.SetColor("_Color", Palette[i]);
                mats[i] = m;
            }
            started = true;
            if (StartLandform >= 0) Enter(StartLandform, StartSeed, StartKey);
            else Regenerate();
        }

    }
}
