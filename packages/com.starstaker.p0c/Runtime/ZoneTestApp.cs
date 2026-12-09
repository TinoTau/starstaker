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

        // ------------------------------------------------------------------ 地貌
        void Say(string text) { if (quietPlace) return; msg = text; msgUntil = Time.unscaledTime + 4f; }

        /// <summary>换边长、换地貌、换种子时：重新生成地图，清空摆过的东西，时钟归零。</summary>
        void Regenerate()
        {
            land.Generate((Landform)landIdx, Size, seed);
            blocks.Clear(); robots.Clear();
            for (int i = 0; i < land.NatMin.Count; i++)
                blocks.Add(new Block { Min = land.NatMin[i], Max = land.NatMax[i], Col = ColRock, Natural = true });
            clockOn = false; clock = 0f; clockMul = 1;
            windOn = false; windCount = 0; wormCycleIdx = -1; flooded = false; carried = false; roofBroken = false;
            flying = false; velY = 0f;
            pos = new Vector3(land.Spawn.x, land.HeightAt(land.Spawn.x, land.Spawn.y), land.Spawn.y);
            lastSafe = pos;
            BuildTerrainMesh();
            staticDirty = true;
        }

        int PlacedCount()
        {
            int n = 0;
            for (int i = 0; i < blocks.Count; i++) if (!blocks[i].Natural) n++;
            return n;
        }

        void BuildTerrainMesh()
        {
            int n = land.N, vn = (n + 1) * (n + 1);
            tv = new Vector3[vn]; tc = new Color32[vn];
            var uv = new Vector2[vn];
            var idx = new int[n * n * 6];
            float half = Size * 0.5f;
            for (int iz = 0; iz <= n; iz++)
                for (int ix = 0; ix <= n; ix++)
                {
                    int k = iz * (n + 1) + ix;
                    tv[k] = new Vector3(-half + ix * ZoneLandform.Cell, 0f, -half + iz * ZoneLandform.Cell);
                    uv[k] = new Vector2((ix + 0.5f) / (n + 1), (iz + 0.5f) / (n + 1));
                }
            int t = 0;
            for (int iz = 0; iz < n; iz++)
                for (int ix = 0; ix < n; ix++)
                {
                    int k = iz * (n + 1) + ix;
                    idx[t++] = k; idx[t++] = k + n + 1; idx[t++] = k + 1;
                    idx[t++] = k + 1; idx[t++] = k + n + 1; idx[t++] = k + n + 2;
                }
            if (terrainMesh == null) terrainMesh = new Mesh();
            terrainMesh.Clear();
            terrainMesh.indexFormat = IndexFormat.UInt32;
            terrainMesh.vertices = tv;
            terrainMesh.uv = uv;
            terrainMesh.triangles = idx;
            if (terrainTex != null) Destroy(terrainTex);
            terrainTex = new Texture2D(n + 1, n + 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            if (terrainMat != null)
            {
                if (terrainMat.HasProperty("_BaseMap")) terrainMat.SetTexture("_BaseMap", terrainTex);
                if (terrainMat.HasProperty("_MainTex")) terrainMat.SetTexture("_MainTex", terrainTex);
            }
            RefreshTerrainVisual();
        }

        static Color32 C32(float r, float g, float b) { return new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255); }

        /// <summary>水面高度变了（潮汐、暴雨）之后重画：水下的顶点抬到水面并涂成水色。</summary>
        void RefreshTerrainVisual()
        {
            int vn = tv.Length;
            float w = land.Water;
            for (int k = 0; k < vn; k++)
            {
                float h = land.H[k];
                float depth = w - h;
                Color32 c;
                if (depth > ZoneLandform.DeepDepth) c = C32(0.10f, 0.26f, 0.46f);
                else if (depth > ZoneLandform.ShallowDepth) c = C32(0.32f, 0.58f, 0.72f);
                else if (land.Quick[k]) c = C32(0.66f, 0.52f, 0.30f);
                else
                {
                    switch (land.Kind)
                    {
                        case Landform.Plain: { float g = Mathf.Clamp01(h / 8f); c = C32(0.27f + 0.20f * g, 0.42f + 0.10f * g, 0.24f); break; }
                        case Landform.Desert: { float g = Mathf.Clamp01(h / 14f); c = C32(0.82f - 0.12f * g, 0.72f - 0.20f * g, 0.50f - 0.14f * g); break; }
                        case Landform.Canyon: { float g = Mathf.Clamp01(h / ZoneLandform.PlateauH); c = C32(0.52f + 0.12f * g, 0.48f - 0.10f * g, 0.42f - 0.14f * g); break; }
                        case Landform.Archipelago: { float g = Mathf.Clamp01((h - w) / 5f); c = C32(0.85f - 0.50f * g, 0.80f - 0.25f * g, 0.60f - 0.32f * g); break; }
                        case Landform.Ruins: c = C32(0.38f, 0.40f, 0.36f); break;
                        default: c = C32(Palette[ColGround].r, Palette[ColGround].g, Palette[ColGround].b); break;
                    }
                }
                tc[k] = c;
                tv[k].y = depth > 0f ? w : h;
            }
            terrainMesh.vertices = tv;
            terrainMesh.RecalculateNormals();
            terrainMesh.RecalculateBounds();
            terrainTex.SetPixels32(tc);
            terrainTex.Apply(false);
            shownWater = w;
        }

        /// <summary>地面或水面的高度：机器人、特效贴着它画。</summary>
        float Surface(float x, float z) { return Mathf.Max(land.HeightAt(x, z), land.Water); }

        static void ToEdge(ref Vector3 p, float half)
        {
            if (Mathf.Abs(p.x) >= Mathf.Abs(p.z)) p.x = (p.x >= 0f ? 1f : -1f) * (half - 3f);
            else p.z = (p.z >= 0f ? 1f : -1f) * (half - 3f);
        }

        bool Sheltered(Vector3 p)
        {
            // 占位判定：离任何一个方块 6 米以内算“躲好了”。规则没有定义怎样才算躲避
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (p.x > b.Min.x - 6f && p.x < b.Max.x + 6f && p.z > b.Min.z - 6f && p.z < b.Max.z + 6f) return true;
            }
            return false;
        }

        /// <summary>下一个招牌事件的时刻（对局时钟，秒）；没有则为负。</summary>
        float NextEventAt()
        {
            switch (land.Kind)
            {
                case Landform.Plain: return (Mathf.Floor(clock / 180f) + 1f) * 180f;
                case Landform.Desert: return Mathf.Floor(clock / WormCycle) * WormCycle + (clock % WormCycle < WormWarn ? WormWarn : WormCycle + WormWarn);
                case Landform.Canyon: return clock < 600f ? 600f : -1f;
                case Landform.Archipelago: return clock < 300f ? 300f : clock < 600f ? 600f : clock < 780f ? 780f : -1f;
                case Landform.Ruins: return clock < 600f ? 600f : -1f;
            }
            return -1f;
        }

        void StepEvents(float dt)
        {
            if (!clockOn) return;
            float prev = clock;
            clock += dt * clockMul;
            float sdt = dt * clockMul;
            float half = Size * 0.5f;
            switch (land.Kind)
            {
                case Landform.Plain:
                {
                    // 每 3 分钟一次飓风，路线随机（WLD-114）
                    if (Mathf.Floor(clock / 180f) > Mathf.Floor(prev / 180f) && !windOn)
                    {
                        windOn = true; windCount++;
                        float a = (float)rng.NextDouble() * 6.2832f, b = a + 3.1416f + ((float)rng.NextDouble() - 0.5f) * 1.6f;
                        windPos = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * half * 1.3f;
                        windEnd = new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * half * 1.3f;
                        Say("HURRICANE: take shelter next to a building");
                    }
                    if (windOn)
                    {
                        const float radius = 18f, speed = 20f; // 占位
                        Vector2 d = windEnd - windPos;
                        float step = speed * sdt;
                        if (d.magnitude <= step) { windOn = false; break; }
                        windPos += d.normalized * step;
                        // 经过处的外墙被随机破坏
                        for (int i = blocks.Count - 1; i >= 0; i--)
                        {
                            var bl = blocks[i];
                            if (bl.Natural || bl.Col != 0) continue;
                            var c = new Vector2((bl.Min.x + bl.Max.x) * 0.5f, (bl.Min.z + bl.Max.z) * 0.5f);
                            if ((c - windPos).magnitude < radius && rng.NextDouble() < sdt * 0.6f) { blocks.RemoveAt(i); staticDirty = true; }
                        }
                        // 没躲好的被吹到产区边缘，没有伤害
                        if ((new Vector2(pos.x, pos.z) - windPos).magnitude < radius && !Sheltered(pos))
                        {
                            ToEdge(ref pos, half); pos.y = land.HeightAt(pos.x, pos.z); velY = 0f; blown++;
                            Say("blown to the edge of the zone (no damage)");
                        }
                        for (int i = 0; i < robots.Count; i++)
                        {
                            var r = robots[i];
                            if ((new Vector2(r.Pos.x, r.Pos.z) - windPos).magnitude < radius && !Sheltered(r.Pos)) { ToEdge(ref r.Pos, half); r.Target = r.Pos; robots[i] = r; }
                        }
                    }
                    break;
                }
                case Landform.Desert:
                {
                    // 沙虫周期性经过流沙带：先有 10 秒沙面隆起的预兆，再出现（WLD-81）；碰到就被吃，不分敌我（WLD-76、82）；飞过上空安全（WLD-83）
                    int cyc = Mathf.FloorToInt(clock / WormCycle);
                    if (cyc != wormCycleIdx)
                    {
                        wormCycleIdx = cyc;
                        wormX0 = ((float)rng.NextDouble() * 2f - 1f) * (half - WormStretch);
                        Say("the sand is swelling: sandworm in 10 s");
                    }
                    float ph = clock - cyc * WormCycle;
                    if (ph >= WormWarn && ph < WormWarn + WormPass)
                    {
                        float hx = WormHeadX(ph);
                        if (!flying && pos.y <= land.HeightAt(pos.x, pos.z) + 0.5f && land.QuickAt(pos.x, pos.z) && pos.x < hx + 6f && pos.x > hx - 48f)
                        {
                            eaten++;
                            pos = new Vector3(land.Spawn.x, land.HeightAt(land.Spawn.x, land.Spawn.y), land.Spawn.y); velY = 0f;
                            Say("EATEN by the sandworm (respawned at the centre)");
                        }
                        for (int i = robots.Count - 1; i >= 0; i--)
                        {
                            var r = robots[i];
                            if (land.QuickAt(r.Pos.x, r.Pos.z) && r.Pos.x < hx + 6f && r.Pos.x > hx - 48f) robots.RemoveAt(i);
                        }
                    }
                    break;
                }
                case Landform.Canyon:
                {
                    // 第 10 分钟暴雨（WLD-115）：所有人被冲进峡谷，一直冲到峡谷出口，期间不能行动
                    if (clock >= 600f && !flooded)
                    {
                        flooded = true; carried = true; flying = false; washed++;
                        carryCurve = land.NearestCurve(pos.x, pos.z);
                        Say("RAINSTORM: everyone is washed down to the canyon mouth");
                        for (int i = 0; i < robots.Count; i++)
                        {
                            var r = robots[i];
                            int c = land.NearestCurve(r.Pos.x, r.Pos.z);
                            float ex = half - 10f - (float)rng.NextDouble() * 20f;
                            r.Pos = new Vector3(ex, 0f, land.Curve(c, ex) + ((float)rng.NextDouble() - 0.5f) * 20f); r.Target = r.Pos;
                            robotHoldUntil = 680f; // 暴雨退去之前，被冲下来的机器人留在出口
                            robots[i] = r;
                        }
                    }
                    float w = clock < 600f ? 0f : clock < 610f ? Mathf.Lerp(0f, 1.2f, (clock - 600f) / 10f) : clock < 660f ? 1.2f : clock < 680f ? Mathf.Lerp(1.2f, 0f, (clock - 660f) / 20f) : 0f;
                    land.Water = w;
                    break;
                }
                case Landform.Archipelago:
                {
                    land.Water = ZoneLandform.TideAt(clock);
                    if (prev < 300f && clock >= 300f) Say("high tide: the islands are at their smallest, the tide turns");
                    if (prev < 600f && clock >= 600f) Say("LOW TIDE: land bridges link the islands, ground monsters attack for 3 minutes");
                    if (prev < 780f && clock >= 780f) Say("the tide returns: land bridges are cut again");
                    break;
                }
                case Landform.Ruins:
                {
                    // 第 10 分钟顶部破裂，飞行怪物涌入；限高不解除（WLD-117、121）
                    if (clock >= 600f && !roofBroken) { roofBroken = true; staticDirty = true; Say("THE ROOF BREAKS: flying monsters pour in (height limit stays)"); }
                    break;
                }
            }
        }

        float WormHeadX(float ph) { return wormX0 - WormStretch + (ph - WormWarn) / WormPass * (WormStretch * 2f + 48f); }

        /// <summary>浮桥和叠在浮桥上的方块跟着水面走；水退到海底以下就搁浅在海底。</summary>
        void UpdateFloats()
        {
            if (land.Water <= ZoneLandform.NoWater + 1f) return;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b.Float) continue;
                float support = Mathf.Max(land.Water, land.HeightAt(b.SupX, b.SupZ) + 0.5f);
                float h = b.Max.y - b.Min.y, y0 = support + b.Rel;
                if (Mathf.Abs(y0 - b.Min.y) > 1e-4f) { b.Min.y = y0; b.Max.y = y0 + h; blocks[i] = b; staticDirty = true; }
            }
        }

        /// <summary>暴雨把玩家冲向峡谷出口：先被冲到最近的峡谷中线，再沿着峡谷冲到出口。</summary>
        void CarryStep(float dt)
        {
            float half = Size * 0.5f, step = 30f * dt * clockMul;
            float cz = land.Curve(carryCurve, pos.x);
            if (Mathf.Abs(pos.z - cz) > 2f) pos.z = Mathf.MoveTowards(pos.z, cz, step);
            else { pos.x = Mathf.MoveTowards(pos.x, half - 12f, step); pos.z = land.Curve(carryCurve, pos.x); }
            pos.y = Mathf.MoveTowards(pos.y, Surface(pos.x, pos.z), step);
            velY = 0f;
            if (pos.x >= half - 12.5f)
            {
                // 冲到出口后被甩上河边的石滩（河道中间是深水，站不住）
                carried = false;
                pos.z = land.Curve(carryCurve, pos.x) + 10f;
                pos.y = land.HeightAt(pos.x, pos.z); grounded = true; lastSafe = pos;
                Say("washed to the canyon mouth: everyone ends up here");
            }
        }

        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb != null) Keys(kb);
            if (mouse != null && kb != null) Look(mouse, kb);
            StepEvents(dt);
            UpdateFloats();
            if (carried) CarryStep(dt);
            else if (kb != null) Move(kb, dt);
            StepRobots(dt);
            PveStep(dt, mouse);
            visualTimer += dt;
            if (Mathf.Abs(land.Water - shownWater) > 0.01f && visualTimer > 0.25f) { visualTimer = 0f; RefreshTerrainVisual(); }
            PlaceCamera();
            UpdateAim(mouse);
            if (mouse != null && aimValid && !pveOn && (overview || Cursor.lockState == CursorLockMode.Locked))
            {
                if (mouse.leftButton.wasPressedThisFrame) PlaceAt(aimPoint, presetIdx);
                if (mouse.rightButton.wasPressedThisFrame) RemoveAt(aimPoint);
            }
            if (timing) timeSec += dt;
            Draw();
        }

        void Keys(Keyboard kb)
        {
            PveKeys(kb);
            if (kb.digit1Key.wasPressedThisFrame) SetSize(0);
            if (kb.digit2Key.wasPressedThisFrame) SetSize(1);
            if (kb.digit3Key.wasPressedThisFrame) SetSize(2);
            if (kb.digit4Key.wasPressedThisFrame) SetSize(3);
            if (kb.leftBracketKey.wasPressedThisFrame) presetIdx = (presetIdx + Presets.Length - 1) % Presets.Length;
            if (kb.rightBracketKey.wasPressedThisFrame) presetIdx = (presetIdx + 1) % Presets.Length;
            if (kb.tabKey.wasPressedThisFrame) speedIdx = (speedIdx + 1) % Speeds.Length;
            if (kb.fKey.wasPressedThisFrame) { flying = !flying; velY = 0f; }
            if (kb.mKey.wasPressedThisFrame)
            {
                overview = !overview;
                if (overview) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
                staticDirty = true;
            }
            if (kb.gKey.wasPressedThisFrame) FillCity();
            if (kb.cKey.wasPressedThisFrame) { blocks.RemoveAll(blk => !blk.Natural); staticDirty = true; }
            if (kb.lKey.wasPressedThisFrame) { landIdx = (landIdx + 1) % LandNames.Length; Regenerate(); }
            if (kb.rKey.wasPressedThisFrame) { seed++; Regenerate(); }
            if (kb.kKey.wasPressedThisFrame) clockOn = !clockOn;
            if (kb.xKey.wasPressedThisFrame) clockMul = clockMul == 1 ? 10 : 1;
            if (kb.jKey.wasPressedThisFrame)
            {
                float next = NextEventAt();
                if (next > 0f && next - 5f > clock) { clock = next - 5f; clockOn = true; }
            }
            if (kb.nKey.wasPressedThisFrame) AddRobots(50);
            if (kb.bKey.wasPressedThisFrame) robots.Clear();
            if (kb.tKey.wasPressedThisFrame)
            {
                timing = !timing;
                if (timing) { timeSec = 0f; timeDist = 0f; }
            }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (kb.backspaceKey.wasPressedThisFrame && OnLeave != null) Leave();
        }

        void SetSize(int i)
        {
            if (i == sizeIdx) return;
            sizeIdx = i;
            Regenerate();
        }

        void Look(Mouse mouse, Keyboard kb)
        {
            if (overview) return;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                // 点一下画面才锁定鼠标：这一下不算摆放
                if (mouse.leftButton.wasPressedThisFrame && GUIUtility.hotControl == 0) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; aimValid = false; }
                return;
            }
            Vector2 d = mouse.delta.ReadValue();
            yaw += d.x * 0.12f;
            pitch = Mathf.Clamp(pitch - d.y * 0.12f, -60f, 80f);
        }

        void Move(Keyboard kb, float dt)
        {
            float f = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
            float r = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            var q = Quaternion.Euler(0f, yaw, 0f);
            Vector3 dir = q * new Vector3(r, 0f, f);
            if (dir.sqrMagnitude > 1f) dir.Normalize();
            Vector3 before = pos;
            float g0 = land.HeightAt(before.x, before.z);
            bool onTerrain = !flying && grounded && before.y <= g0 + 0.3f;
            float speed = Speeds[speedIdx];
            // 浅水可以涉水，但减速（WLD-87）。减一半是占位
            if (onTerrain && land.Water - g0 > ZoneLandform.ShallowDepth) speed *= 0.5f;
            pos += dir * (speed * dt);

            if (flying)
            {
                if (kb.eKey.isPressed) pos.y += FlyUp * dt;
                if (kb.qKey.isPressed) pos.y -= FlyDown * dt;
                velY = 0f;
            }
            else
            {
                velY -= 24f * dt;
                pos.y += velY * dt;
            }

            // 荒野进不去：限制在产区范围内
            float half = Size * 0.5f - BodyR;
            pos.x = Mathf.Clamp(pos.x, -half, half);
            pos.z = Mathf.Clamp(pos.z, -half, half);

            // 太陡的坡走不上去（崖壁）：坡度超过约 48 度
            float gNew = land.HeightAt(pos.x, pos.z);
            if (onTerrain)
            {
                float hd = new Vector2(pos.x - before.x, pos.z - before.z).magnitude;
                if (hd > 1e-4f && (gNew - g0) / hd > 1.1f) { pos.x = before.x; pos.z = before.z; gNew = g0; }
            }

            // 方块：能踩到顶上，侧面挡路
            float blockFloor = -1000f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (pos.x < b.Min.x - BodyR || pos.x > b.Max.x + BodyR || pos.z < b.Min.z - BodyR || pos.z > b.Max.z + BodyR) continue;
                if (before.y >= b.Max.y - 0.6f)
                {
                    if (b.Max.y > blockFloor) blockFloor = b.Max.y;
                    continue;
                }
                if (pos.y + BodyH <= b.Min.y) continue;
                // 从最近的一侧推出去
                float dxMin = pos.x - (b.Min.x - BodyR), dxMax = (b.Max.x + BodyR) - pos.x;
                float dzMin = pos.z - (b.Min.z - BodyR), dzMax = (b.Max.z + BodyR) - pos.z;
                float m = Mathf.Min(Mathf.Min(dxMin, dxMax), Mathf.Min(dzMin, dzMax));
                if (m == dxMin) pos.x = b.Min.x - BodyR;
                else if (m == dxMax) pos.x = b.Max.x + BodyR;
                else if (m == dzMin) pos.z = b.Min.z - BodyR;
                else pos.z = b.Max.z + BodyR;
            }
            gNew = land.HeightAt(pos.x, pos.z);

            // 深水过不去（WLD-87、WLD-59）：脚下没有桥或浮桥时，走不进去；已经泡在里面（潮水涨上来了）就送回岸上
            if (!flying && land.Water - gNew > ZoneLandform.DeepDepth && blockFloor < land.Water - 0.3f && pos.y <= land.Water + 0.2f)
            {
                bool wasDry = land.Water - g0 <= ZoneLandform.DeepDepth || (grounded && before.y > land.Water + 0.2f);
                if (wasDry)
                {
                    pos.x = before.x; pos.z = before.z; gNew = g0;
                    if (grounded) blockFloor = before.y;
                }
                else
                {
                    Vector3 safe = lastSafe;
                    if (land.Water - land.HeightAt(safe.x, safe.z) > ZoneLandform.DeepDepth) safe = new Vector3(land.Spawn.x, 0f, land.Spawn.y);
                    pos = new Vector3(safe.x, land.HeightAt(safe.x, safe.z), safe.z); velY = 0f; gNew = pos.y; blockFloor = -1000f;
                    Say("deep water: moved back to shore");
                }
            }

            float floor = Mathf.Max(gNew, blockFloor);
            grounded = false;
            if (pos.y <= floor) { pos.y = floor; velY = 0f; grounded = true; }
            // 遗迹限高（WLD-23、WLD-121）
            if (land.Ceiling > 0f && pos.y > land.Ceiling - BodyH) pos.y = Mathf.Max(floor, land.Ceiling - BodyH);
            if (grounded && blockFloor < gNew + 0.01f && land.Water - gNew <= ZoneLandform.DeepDepth) lastSafe = pos;

            if (timing) timeDist += new Vector2(pos.x - before.x, pos.z - before.z).magnitude;
        }

        void StepRobots(float dt)
        {
            float half = Size * 0.5f - 2f;
            if (pveOn) return; // 对局中机器人由 PvE 逻辑控制
            if (flooded && clock < robotHoldUntil) return;
            for (int i = 0; i < robots.Count; i++)
            {
                var r = robots[i];
                Vector3 d = r.Target - r.Pos; d.y = 0f;
                if (d.sqrMagnitude < 1f)
                    r.Target = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * half, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * half);
                else
                    r.Pos += d.normalized * (4.5f * dt);
                robots[i] = r;
            }
        }

        void AddRobots(int n)
        {
            float half = Size * 0.5f - 2f;
            for (int i = 0; i < n; i++)
            {
                var p = new Vector3((float)(rng.NextDouble() * 2.0 - 1.0) * half, 0f, (float)(rng.NextDouble() * 2.0 - 1.0) * half);
                robots.Add(new Robot { Pos = p, Target = p });
            }
        }

        // ------------------------------------------------------------------ 镜头与瞄准
        void PlaceCamera()
        {
            if (overview)
            {
                cam.transform.position = new Vector3(0f, Size * 1.2f, 0f);
                cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                return;
            }
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 head = pos + new Vector3(0f, 1.6f, 0f);
            Vector3 want = head - rot * Vector3.forward * 7f + new Vector3(0f, 1.2f, 0f);
            float camFloor = Surface(want.x, want.z) + 0.4f;
            if (want.y < camFloor) want.y = camFloor;
            cam.transform.position = want;
            cam.transform.rotation = rot;
        }

        void UpdateAim(Mouse mouse)
        {
            aimValid = false;
            Ray ray;
            if (overview)
            {
                if (mouse == null) return;
                Vector2 mp = mouse.position.ReadValue();
                ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0f));
            }
            else ray = new Ray(cam.transform.position, cam.transform.forward);
            if (ray.direction.y >= -1e-3f) return;
            // 沿视线一步步找到地面（或水面）
            float t = 0f, stepLen = overview ? 4f : 1f, maxT = overview ? Size * 3f : 140f;
            Vector3 p = ray.origin;
            bool hit = false;
            for (; t < maxT; t += stepLen)
            {
                p = ray.origin + ray.direction * t;
                if (p.y <= Surface(p.x, p.z)) { hit = true; break; }
            }
            if (!hit) return;
            if (!overview)
            {
                // 只能在身边摆放：超出 80 米就不算
                Vector3 d = p - pos; d.y = 0f;
                if (d.magnitude > 80f) return;
            }
            float half = Size * 0.5f;
            if (Mathf.Abs(p.x) > half || Mathf.Abs(p.z) > half) return;
            aimPoint = new Vector3(Mathf.Round(p.x / Grid) * Grid, 0f, Mathf.Round(p.z / Grid) * Grid);
            aimValid = true;
        }

        /// <summary>算出一个方块摆在这里的位置；不能摆时返回原因。</summary>
        bool Placement(Vector3 centre, int preset, out Block blk, out string why)
        {
            var ps = Presets[preset];
            blk = new Block { Col = ps.Col };
            why = null;
            float half = Size * 0.5f;
            Vector3 min = new Vector3(centre.x - ps.Size.x * 0.5f, 0f, centre.z - ps.Size.z * 0.5f);
            Vector3 max = new Vector3(centre.x + ps.Size.x * 0.5f, 0f, centre.z + ps.Size.z * 0.5f);
            if (min.x < -half || min.z < -half || max.x > half || max.z > half) { why = "outside the zone"; return false; }
            // 占地范围内取五个点：地面最高处、最深的水、有没有流沙
            float ground = -1000f, low = 1000f; bool quick = false;
            for (int i = 0; i < 5; i++)
            {
                float sx = i == 0 ? centre.x : (i == 1 || i == 2 ? min.x : max.x), sz = i == 0 ? centre.z : (i == 1 || i == 3 ? min.z : max.z);
                float h = land.HeightAt(sx, sz);
                if (h > ground) ground = h;
                if (h < low) low = h;
                if (land.QuickAt(sx, sz)) quick = true;
            }
            if (quick) { why = "cannot build inside quicksand (only along its edge)"; return false; } // WLD-84
            // 下面已有方块就叠上去
            int under = -1; float top = -1000f;
            for (int i = 0; i < blocks.Count; i++)
            {
                var o = blocks[i];
                if (o.Max.x <= min.x || o.Min.x >= max.x || o.Max.z <= min.z || o.Min.z >= max.z) continue;
                if (o.Max.y > top) { top = o.Max.y; under = i; }
            }
            bool overWater = land.Water - low > ZoneLandform.ShallowDepth;
            float baseY;
            if (under >= 0 && top > ground)
            {
                baseY = top;
                var o = blocks[under];
                if (o.Float) { blk.Float = true; blk.SupX = o.SupX; blk.SupZ = o.SupZ; blk.Rel = o.Rel + (o.Max.y - o.Min.y); }
            }
            else if (preset == PontoonPreset)
            {
                if (!overWater) { why = "pontoons go on water"; return false; }
                blk.Float = true; blk.SupX = centre.x; blk.SupZ = centre.z; blk.Rel = -0.5f;
                baseY = Mathf.Max(land.Water, land.HeightAt(centre.x, centre.z) + 0.5f) - 0.5f;
            }
            else
            {
                if (overWater) { why = "water here: lay a pontoon or a bridge first"; return false; } // WLD-90
                baseY = ground;
            }
            min.y = baseY; max.y = baseY + ps.Size.y;
            blk.Min = min; blk.Max = max;
            return true;
        }

        void PlaceAt(Vector3 centre, int preset)
        {
            Block blk; string why;
            if (!Placement(centre, preset, out blk, out why)) { Say(why); return; }
            blocks.Add(blk);
            staticDirty = true;
        }

        void RemoveAt(Vector3 p)
        {
            int best = -1; float bestTop = -1000f; bool natural = false;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (p.x < b.Min.x || p.x > b.Max.x || p.z < b.Min.z || p.z > b.Max.z) continue;
                if (b.Max.y > bestTop) { bestTop = b.Max.y; best = i; natural = b.Natural; }
            }
            if (best < 0) return;
            if (natural) { Say("natural obstacles cannot be removed"); return; } // WLD-88
            blocks.RemoveAt(best); staticDirty = true;
        }

        /// <summary>一键铺满：48 米街区加 12 米街道，外圈一圈墙。只是为了看“建满”是什么观感，不是布局规则。</summary>
        void FillCity()
        {
            blocks.RemoveAll(blk => !blk.Natural);
            quietPlace = true; // 铺不下的地方（水、流沙）直接跳过，不逐条提示
            var r = new System.Random(777 + sizeIdx);
            float half = Size * 0.5f;
            const float cell = 48f, street = 12f, pitchLen = cell + street, inset = 16f;
            int n = Mathf.FloorToInt((Size - inset * 2f + street) / pitchLen);
            float start = -(n * pitchLen - street) * 0.5f;
            for (int ix = 0; ix < n; ix++)
                for (int iz = 0; iz < n; iz++)
                {
                    float x0 = start + ix * pitchLen, z0 = start + iz * pitchLen;
                    int kind = r.Next(4);
                    if (kind == 0)
                    {
                        // 一栋大型设施加四座塔
                        PlaceAt(new Vector3(x0 + 24f, 0f, z0 + 24f), 3);
                        PlaceAt(new Vector3(x0 + 4f, 0f, z0 + 4f), 4);
                        PlaceAt(new Vector3(x0 + 44f, 0f, z0 + 44f), 4);
                    }
                    else if (kind == 1)
                    {
                        // 四栋中型设施
                        for (int a = 0; a < 2; a++)
                            for (int b = 0; b < 2; b++)
                                PlaceAt(new Vector3(x0 + 12f + a * 24f, 0f, z0 + 12f + b * 24f), 2);
                    }
                    else if (kind == 2)
                    {
                        // 一片小型设施
                        for (int a = 0; a < 4; a++)
                            for (int b = 0; b < 4; b++)
                                if (r.Next(4) != 0) PlaceAt(new Vector3(x0 + 4f + a * 12f, 0f, z0 + 4f + b * 12f), 1);
                    }
                    // kind == 3：留空（广场、庭院）
                }
            // 外圈墙：两格高
            float w = half - 6f;
            for (float t = -w; t <= w + 0.01f; t += Grid)
                for (int layer = 0; layer < 2; layer++)
                {
                    PlaceAt(new Vector3(t, 0f, -w), 0); PlaceAt(new Vector3(t, 0f, w), 0);
                    if (t > -w + 0.01f && t < w - 0.01f) { PlaceAt(new Vector3(-w, 0f, t), 0); PlaceAt(new Vector3(w, 0f, t), 0); }
                }
            quietPlace = false;
            staticDirty = true;
        }

        // ------------------------------------------------------------------ 绘制
        static Matrix4x4 BoxM(Vector3 min, Vector3 max)
        {
            return Matrix4x4.TRS((min + max) * 0.5f, Quaternion.identity, max - min);
        }

        void RebuildStatic()
        {
            for (int i = 0; i < staticBatches.Length; i++) staticBatches[i].Clear();
            float s = Size, half = s * 0.5f;
            bool flat = land.Kind == Landform.Flat;
            // 32 米一条网格线（只在平地测试场上画）
            for (float t = -half; flat && t <= half + 0.01f; t += 32f)
            {
                staticBatches[ColLine].Add(BoxM(new Vector3(t - 0.15f, 0f, -half), new Vector3(t + 0.15f, 0.03f, half)));
                staticBatches[ColLine].Add(BoxM(new Vector3(-half, 0f, t - 0.15f), new Vector3(half, 0.03f, t + 0.15f)));
            }
            // 荒野边界：一圈 12 米高、40 米厚的深色带
            const float wh = 12f, wt = 40f;
            float wb = -8f, wtop = (land.Kind == Landform.Canyon ? ZoneLandform.PlateauH : 0f) + wh;
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, -half - wt), new Vector3(half + wt, wtop, -half)));
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, half), new Vector3(half + wt, wtop, half + wt)));
            staticBatches[ColWild].Add(BoxM(new Vector3(-half - wt, wb, -half), new Vector3(-half, wtop, half)));
            staticBatches[ColWild].Add(BoxM(new Vector3(half, wb, -half), new Vector3(half + wt, wtop, half)));
            // 参照：中心 128 米见方的金色框 = 现有八角笼的模拟网格大小
            const float o = 64f;
            if (flat) {
            staticBatches[ColGold].Add(BoxM(new Vector3(-o, 0f, -o - 0.3f), new Vector3(o, 0.06f, -o + 0.3f)));
            staticBatches[ColGold].Add(BoxM(new Vector3(-o, 0f, o - 0.3f), new Vector3(o, 0.06f, o + 0.3f)));
            staticBatches[ColGold].Add(BoxM(new Vector3(-o - 0.3f, 0f, -o), new Vector3(-o + 0.3f, 0.06f, o)));
            staticBatches[ColGold].Add(BoxM(new Vector3(o - 0.3f, 0f, -o), new Vector3(o + 0.3f, 0.06f, o)));
            }
            if (roofBroken)
            {
                // 破顶的范围：地上一圈金色的框（俯视全图时也看得见）
                float hx = land.RoofHole.x, hz = land.RoofHole.y; const float hr = 48f;
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr, 0.3f, hz - hr - 0.5f), new Vector3(hx + hr, 0.6f, hz - hr + 0.5f)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr, 0.3f, hz + hr - 0.5f), new Vector3(hx + hr, 0.6f, hz + hr + 0.5f)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx - hr - 0.5f, 0.3f, hz - hr), new Vector3(hx - hr + 0.5f, 0.6f, hz + hr)));
                staticBatches[ColGold].Add(BoxM(new Vector3(hx + hr - 0.5f, 0.3f, hz - hr), new Vector3(hx + hr + 0.5f, 0.6f, hz + hr)));
            }
            // 遗迹的顶：用一格格的梁表示（实心的顶会挡住镜头）；破顶之后那一片没有梁
            if (land.Ceiling > 0f && !overview)
            {
                float cy = land.Ceiling;
                for (float bx = -half; bx < half - 0.01f; bx += 16f)
                    for (float bz = -half; bz < half - 0.01f; bz += 16f)
                    {
                        if (roofBroken && (new Vector2(bx + 8f, bz + 8f) - land.RoofHole).magnitude < 48f) continue;
                        staticBatches[ColBeam].Add(BoxM(new Vector3(bx, cy, bz - 0.2f), new Vector3(bx + 16f, cy + 0.3f, bz + 0.2f)));
                        staticBatches[ColBeam].Add(BoxM(new Vector3(bx - 0.2f, cy, bz), new Vector3(bx + 0.2f, cy + 0.3f, bz + 16f)));
                    }
            }
            for (int i = 0; i < blocks.Count; i++)
                staticBatches[blocks[i].Col].Add(BoxM(blocks[i].Min, blocks[i].Max));
            staticDirty = false;
        }

        void Draw()
        {
            if (cube == null || mats == null) return;
            if (staticDirty) RebuildStatic();
            for (int i = 0; i < dynBatches.Length; i++) dynBatches[i].Clear();
            if (terrainMesh != null && terrainMat != null) Graphics.DrawMesh(terrainMesh, Matrix4x4.identity, terrainMat, 0, null, 0, null, ShadowCastingMode.Off, false);
            DrawEvents();

            // 玩家：一个 1.8 米高的小人（俯视全图时放大成标记，否则看不见）
            float k = overview ? Size / 120f : 1f;
            dynBatches[ColPlayer].Add(Matrix4x4.TRS(pos + new Vector3(0f, 0.9f * k, 0f), Quaternion.Euler(0f, yaw, 0f), new Vector3(0.7f * k, 1.8f * k, 0.45f * k)));
            // 机器人占位
            float rk = overview ? Size / 250f : 1f;
            for (int i = 0; i < robots.Count; i++)
            {
                Vector3 rp = robots[i].Pos; rp.y = Surface(rp.x, rp.z);
                dynBatches[ColRobot].Add(Matrix4x4.TRS(rp + new Vector3(0f, 0.8f * rk, 0f), Quaternion.identity, new Vector3(1.2f * rk, 1.6f * rk, 1.2f * rk)));
            }
            // 摆放预览：地面一块薄板加四根角柱
            if (aimValid)
            {
                Block pb; string why;
                if (Placement(aimPoint, presetIdx, out pb, out why))
                {
                    Vector3 min = pb.Min, max = pb.Max;
                    float y0 = min.y, y1 = max.y;
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, min.z), new Vector3(max.x, y0 + 0.12f, max.z)));
                    const float p = 0.25f;
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, min.z), new Vector3(min.x + p, y1, min.z + p)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(max.x - p, y0, min.z), new Vector3(max.x, y1, min.z + p)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(min.x, y0, max.z - p), new Vector3(min.x + p, y1, max.z)));
                    dynBatches[ColGold].Add(BoxM(new Vector3(max.x - p, y0, max.z - p), new Vector3(max.x, y1, max.z)));
                }
            }
            PveDraw();
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                DrawBatch(staticBatches[i], mats[i]);
                DrawBatch(dynBatches[i], mats[i]);
            }
        }

        void DrawEvents()
        {
            // 飓风：一根越往上越粗的柱子
            if (windOn)
            {
                float gy = Surface(windPos.x, windPos.y);
                for (int i = 0; i < 10; i++)
                {
                    float wdt = 6f + i * 3.5f;
                    dynBatches[ColWind].Add(Matrix4x4.TRS(new Vector3(windPos.x, gy + 3f + i * 6f, windPos.y), Quaternion.Euler(0f, Time.unscaledTime * 240f + i * 37f, 0f), new Vector3(wdt, 6f, wdt)));
                }
            }
            if (land.Kind == Landform.Desert && clockOn && wormCycleIdx >= 0)
            {
                float ph = clock - wormCycleIdx * WormCycle;
                if (ph < WormWarn)
                {
                    // 预兆：沙面隆起，越来越高
                    float grow = ph / WormWarn;
                    for (float x = wormX0 - WormStretch; x <= wormX0 + WormStretch; x += 12f)
                        dynBatches[ColSwell].Add(Matrix4x4.TRS(new Vector3(x, 0.3f + grow, land.Curve(0, x)), Quaternion.Euler(0f, 45f, 0f), new Vector3(9f, 0.6f + grow * 2.4f, 9f)));
                }
                else if (ph < WormWarn + WormPass)
                {
                    float hx = WormHeadX(ph);
                    for (int i = 0; i < 8; i++)
                    {
                        float x = hx - i * 6f;
                        dynBatches[ColWorm].Add(Matrix4x4.TRS(new Vector3(x, 2.2f + Mathf.Sin(x * 0.2f) * 1.2f, land.Curve(0, x)), Quaternion.identity, new Vector3(6.5f, i == 0 ? 7f : 5.5f, i == 0 ? 9f : 7f)));
                    }
                }
            }
        }

        void DrawBatch(List<Matrix4x4> list, Material mat)
        {
            for (int at = 0; at < list.Count; at += chunk.Length)
            {
                int n = Mathf.Min(chunk.Length, list.Count - at);
                list.CopyTo(at, chunk, 0, n);
                Graphics.DrawMeshInstanced(cube, 0, mat, chunk, n, null, ShadowCastingMode.Off, false);
            }
        }

        // ------------------------------------------------------------------ 界面
        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };

            float size = Size;
            int cm = (int)(clock / 60f), cs = (int)(clock % 60f);
            string clockLine = "match clock (K): " + (clockOn ? "RUNNING" : "stopped") + "  " + cm.ToString("00") + ":" + cs.ToString("00") + "   speed (X): x" + clockMul + "   J: jump to next event";
            float y = 12f;
            if (overview)
            {
                // 俯视全图时只留三行，不挡地图
                GUI.Box(new Rect(8f, 8f, 470f, 68f), "");
                Line(ref y, "<b>" + size.ToString("0") + " m   landform (L): " + LandNames[landIdx] + "</b>   seed (R): " + seed + "   M: back");
                Line(ref y, clockLine);
                Line(ref y, EventLine());
            }
            else
            {
            GUI.Box(new Rect(8f, 8f, 470f, 316f), "");
            Line(ref y, "<b>ZONE SIZE TEST</b>   " + size.ToString("0") + " x " + size.ToString("0") + " m   (keys 1-4: 256 / 384 / 512 / 768)");
            Line(ref y, "cross at walk speed: " + (size / WalkSpeed).ToString("0") + " s   diagonal: " + (size * 1.4142f / WalkSpeed).ToString("0") + " s");
            Line(ref y, "area: " + (size * size / 10000f).ToString("0.0") + " ha   = " + (size * size / (128f * 128f)).ToString("0.0") + " x the 128 m arena grid (gold square)");
            Line(ref y, "pos: " + pos.x.ToString("0") + ", " + pos.z.ToString("0") + "   height: " + pos.y.ToString("0.0") + " m   " + (flying ? "FLYING" : grounded ? "on ground" : "falling"));
            Line(ref y, "speed (Tab): " + SpeedNames[speedIdx]);
            Line(ref y, "block ([ ]): " + Presets[presetIdx].Name + "   placed: " + PlacedCount() + "   robots: " + robots.Count);
            Line(ref y, "stopwatch (T): " + (timing ? "RUNNING  " : "stopped  ") + timeSec.ToString("0.0") + " s   " + timeDist.ToString("0") + " m");
            Line(ref y, "WASD move, mouse look (click to lock, Esc to release)");
            Line(ref y, "F fly on/off, E up, Q down   M overview map");
            Line(ref y, "LMB place, RMB remove   G fill city, C clear");
            Line(ref y, "N +50 robots, B clear robots");
            Line(ref y, "<b>landform (L): " + LandNames[landIdx] + "</b>   map seed (R): " + seed);
            Line(ref y, clockLine);
            Line(ref y, EventLine());
            Line(ref y, "eaten: " + eaten + "   blown away: " + blown + "   washed away: " + washed + (OnLeave != null ? "   <b>Backspace: take off, back to orbit</b>" : ""));
            }
            PveGui(w, h);
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                var old = GUI.color; GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, overview ? 82f : 330f, 700f, 26f), "<b>" + msg + "</b>", label); // 放在信息面板下面，不压在面板上
                GUI.color = old;
            }
            if (!overview && Cursor.lockState == CursorLockMode.Locked)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "block sizes, test speeds and robot shapes here are placeholders, not rules", label);
        }

        string EventLine()
        {
            if (land.Kind == Landform.Flat) return "no landform events on the flat test ground";
            if (!clockOn && clock <= 0f) return "events only happen while the match clock runs";
            float next = NextEventAt();
            string eta = next > 0f ? "  (in " + Mathf.Max(0f, next - clock).ToString("0") + " s)" : "";
            switch (land.Kind)
            {
                case Landform.Plain: return windOn ? "HURRICANE crossing the zone" : "next hurricane" + eta;
                case Landform.Desert:
                {
                    float ph = clock % WormCycle;
                    return ph < WormWarn ? "sand swelling: worm" + eta : ph < WormWarn + WormPass ? "SANDWORM passing" : "next worm" + eta;
                }
                case Landform.Canyon: return clock < 600f ? "rainstorm at 10:00" + eta : land.Water > 0.1f ? "RAINSTORM: canyons flooded" : "rainstorm over";
                case Landform.Archipelago:
                    return "sea level " + land.Water.ToString("0.0") + " m  " + (clock < 300f ? "tide rising, turns" + eta : clock < 600f ? "tide falling, land bridges" + eta : clock < 780f ? "LAND BRIDGES OPEN, cut again" + eta : "tide back, islands cut off");
                case Landform.Ruins: return roofBroken ? "ROOF BROKEN (height limit stays " + ZoneLandform.RuinCeiling.ToString("0.0") + " m)" : "roof breaks at 10:00" + eta;
            }
            return "";
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 460f, 20f), text, label);
            y += 20f;
        }
    }
}
