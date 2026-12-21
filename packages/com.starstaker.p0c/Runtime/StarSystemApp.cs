// P1i 星系、轨道与宇宙航行（WLD-06 至 WLD-45、WLD-104）：恒星、椭圆轨道上的行星与卫星、空间站、手动飞行、快速旅行、
// 轨道视角下的 60 个产区、降落与起飞。星球位置只是时间的函数，不需要联网同步。
// 第一个星系是太阳系（STN-R45）：空间站在地球旁边，地球不允许殖民，第一个殖民星球是木卫三（60 个产区，见模拟里的 ColonyWorld）。
// 两种用法：单独的场景（Unity 菜单 Other scenes > Star system，降落只到云层）；或者由游戏挂起来（Hosted）——从空间站的运输船飞进宇宙、
// 从产区的运输船进入行星轨道，降落和靠站交回给游戏（OnLand、OnDock）。
// 星系的组成、距离、公转周期、飞船速度、星球大小、产区在轨道上的画法全是占位，不是规则。
// 宇宙：鼠标转向（点一下画面锁定，Esc 松开），W 前进，S 后退，Shift 加速（仅供测试）；T 快速旅行；M 星图；[ ] 调时间流速；靠近星球按 O 进入轨道。
// 轨道：按住拖动转星球、松开吸到产区，点底下的按钮降落、降到低空、离开轨道（TPL-R53；回车、L、Backspace 照留）。产区里按 Backspace 起飞。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp : MonoBehaviour
    {
        enum BodyKind { Colony, GasGiant, Extreme, TooSmall, DecorMoon, ColonyMoon, Station, Home, Closed }
        enum Mode { Space, Orbit, Warp, TransitDown, TransitUp, Low, Cruise }
        struct Zone { public Vector3 Dir; public int Landform; public float Spin; public int Seed; public bool Empty; public byte[] Outline; }   // Outline：堡垒的粗略轮廓（ZoneOutline），没有是 null
        sealed class Body
        {
            public string Name; public BodyKind Kind; public int Env, Parent = -1, Seed;
            public float R, A, E, W, M0, Period, Inc;
            public Color Col; public Vector3 Pos; public Zone[] Zones; public bool Rings; public string NameZh;
            /// <summary>这颗星球是 ColonyWorld.Planets 里的第几个；不是殖民星球是 -1。它的第 i 个产区（0 起）就是这颗星球的 i + 1 号。</summary>
            public int Colony = -1;
            /// <summary>殖民星球：60 个产区怎么散在球面上的那个种子（MakeZones）。</summary>
            public int ZoneSeed;
            public ZoneId IdOf(int i) { return new ZoneId(Colony, i + 1); }
            public bool Colonizable { get { return Kind == BodyKind.Colony || Kind == BodyKind.ColonyMoon; } }
        }
        static readonly string[] EnvNames = { "desert", "lush", "frozen", "ocean" };
        static readonly Color[] EnvColors = { new Color(0.80f, 0.62f, 0.38f), new Color(0.30f, 0.62f, 0.35f), new Color(0.80f, 0.88f, 0.95f), new Color(0.20f, 0.42f, 0.75f) };
        internal static readonly string[] LandNames = { "flat", "plain", "desert", "canyon", "archipelago", "ruins" }, LandNamesZh = { "平地", "平原", "沙漠", "峡谷", "群岛", "遗迹" };
        static readonly Color[] LandColors = { Color.gray, new Color(0.40f, 0.70f, 0.35f), new Color(0.90f, 0.78f, 0.45f), new Color(0.70f, 0.40f, 0.28f), new Color(0.35f, 0.65f, 0.95f), new Color(0.55f, 0.55f, 0.52f) };
        // 占位数值
        const float StarR = 150f, ShipSpeed = 60f, BoostMul = 5f, Patch = 14f, ColonyMinR = 60f;
        const float DayLength = 7200f;      // 行星自转一圈 = 一个游戏日 = 2 现实小时（WLD-104）
        const float InnerPeriod = 3f * 3600f; // 最内圈公转一圈的现实时间（占位；规则只确定内圈快外圈慢）
        const float WarpTime = 3f, TransitTime = 3f;
        static readonly float[] TimeScales = { 1f, 60f, 3600f };

        readonly List<Body> bodies = new List<Body>();
        readonly List<Matrix4x4> orbitM = new List<Matrix4x4>(), starsM = new List<Matrix4x4>(), tmpM = new List<Matrix4x4>();
        readonly Matrix4x4[] chunk = new Matrix4x4[1023];
        double simTime; int timeIdx;
        Mode mode = Mode.Space;
        Vector3 shipPos; float yaw, pitch;
        int orbitBody = -1, selZone = -1, warpTarget = -1; float orbitYaw, orbitPitch = 20f, phaseT;
        bool showMap, showTravel;
        Camera cam; Light sun;
        Mesh sphere, cube; float sphereK = 2f;
        Material baseMat, starMat, lineMat, shipMat, whiteMat, goldMat, stationMat;
        readonly Dictionary<int, Material> colorMats = new Dictionary<int, Material>();
        Texture2D dot; GUIStyle label;
        string msg = ""; float msgUntil;

        // ---- 由游戏挂起来时（Hosted）游戏给的东西
        /// <summary>由游戏挂起来：降落、靠站交回给游戏；退出时把镜头和光照还原。</summary>
        public bool Hosted;
        /// <summary>界面用的字体（带中文的）；给了就用中文。</summary>
        public Font TextFont;
        /// <summary>选了木卫三的第几号产区降落（过场放完时调）。</summary>
        public Action<ZoneId> OnLand;
        /// <summary>在空间站旁边按 O 靠站。</summary>
        public Action OnDock;
        /// <summary>游戏给的：自己选中的那一个产区是哪一号（没有是 None，TPL-R37）。</summary>
        [NonSerialized] public ZoneId MyZone = ZoneId.None;
        /// <summary>
        /// 游戏给的：有主人的产区（自己的、别人的）堡垒的粗略轮廓，从服务器每颗星球一份的记录里来（还没取到、没有主人是 null）。
        /// TPL-R38：“别人的产区还是要画轮廓的……可以异步更新轮廓，不需要那么精确”；TPL-R42、R43：每颗星球一个记录、五分钟更新——取到了游戏调 OutlinesChanged 重画。
        /// </summary>
        [NonSerialized] public Func<ZoneId, byte[]> OwnedOutline;
        /// <summary>用游戏的那台镜头（不给就找场景里的主镜头）。</summary>
        public Camera UseCamera;
        /// <summary>从哪开始：-2 在空间站旁边；-1 在木卫三的轨道上；0 以上在木卫三的轨道上、对着这一号产区。</summary>
        [NonSerialized] public bool StartAtColony; [NonSerialized] public ZoneId StartZone;
        int stationBody = -1;
        /// <summary>殖民星球（ColonyWorld.Planets 里的第几个）是哪个天体；没有就是 -1。</summary>
        int BodyOfColony(int planet) { for (int i = 0; i < bodies.Count; i++) if (bodies[i].Zones != null && bodies[i].Colony == planet) return i; return -1; }
        CameraClearFlags keepFlags; Color keepBack, keepAmbient; float keepFov, keepNear, keepFar, keepSun; Quaternion keepSunRot;

        string L(string en, string zh) { return TextFont != null ? zh : en; }
        string NameOf(Body b) { return TextFont != null && b.NameZh != null ? b.NameZh : b.Name; }

        void OnDestroy()
        {
            if (!Hosted || cam == null) return;
            cam.clearFlags = keepFlags; cam.backgroundColor = keepBack; cam.fieldOfView = keepFov; cam.nearClipPlane = keepNear; cam.farClipPlane = keepFar;
            RenderSettings.ambientLight = keepAmbient;
            if (sun != null) { sun.intensity = keepSun; sun.transform.rotation = keepSunRot; }
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }

        void Say(string t) { msg = t; msgUntil = Time.unscaledTime + 4f; }

        Material Mat(Color c)
        {
            int key = ((int)(c.r * 255f) << 16) | ((int)(c.g * 255f) << 8) | (int)(c.b * 255f);
            Material m;
            if (colorMats.TryGetValue(key, out m)) return m;
            m = new Material(baseMat); m.enableInstancing = true;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            colorMats[key] = m;
            return m;
        }

        void Start()
        {
            Application.targetFrameRate = 60;
            cam = UseCamera != null ? UseCamera : Camera.main;
            if (cam == null) { var go = new GameObject("Camera"); cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            sun = FindAnyObjectByType<Light>();
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.None; }
            keepFlags = cam.clearFlags; keepBack = cam.backgroundColor; keepFov = cam.fieldOfView; keepNear = cam.nearClipPlane; keepFar = cam.farClipPlane;
            keepAmbient = RenderSettings.ambientLight; keepSun = sun.intensity; keepSunRot = sun.transform.rotation;
            sphere = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            sphereK = 1f / Mathf.Max(0.01f, sphere.bounds.extents.x); // 内置球体网格的半径不一定是 0.5，按实际大小换算
            baseMat = Resources.Load<Material>("P0c/Lit");
            if (baseMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                baseMat = new Material(sh);
            }
            var unlit = Resources.Load<Material>("P0c/Unlit");
            starMat = new Material(unlit != null ? unlit : baseMat); starMat.enableInstancing = true;
            if (starMat.HasProperty("_BaseColor")) starMat.SetColor("_BaseColor", new Color(1f, 0.92f, 0.65f));
            if (starMat.HasProperty("_Color")) starMat.SetColor("_Color", new Color(1f, 0.92f, 0.65f));
            whiteMat = new Material(starMat);
            if (whiteMat.HasProperty("_BaseColor")) whiteMat.SetColor("_BaseColor", Color.white);
            if (whiteMat.HasProperty("_Color")) whiteMat.SetColor("_Color", Color.white);
            lineMat = new Material(starMat);
            if (lineMat.HasProperty("_BaseColor")) lineMat.SetColor("_BaseColor", new Color(0.30f, 0.36f, 0.45f));
            if (lineMat.HasProperty("_Color")) lineMat.SetColor("_Color", new Color(0.30f, 0.36f, 0.45f));
            goldMat = new Material(starMat);
            if (goldMat.HasProperty("_BaseColor")) goldMat.SetColor("_BaseColor", new Color(1f, 0.82f, 0.15f));
            if (goldMat.HasProperty("_Color")) goldMat.SetColor("_Color", new Color(1f, 0.82f, 0.15f));
            shipMat = Mat(new Color(0.85f, 0.87f, 0.90f));
            stationMat = Mat(new Color(0.70f, 0.72f, 0.78f));

            dot = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            for (int y = 0; y < 16; y++)
                for (int x = 0; x < 16; x++)
                {
                    float d = Mathf.Sqrt((x - 7.5f) * (x - 7.5f) + (y - 7.5f) * (y - 7.5f));
                    dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(7.5f - d)));
                }
            dot.Apply();

            // 现实时间就是星系时间：所有人算出来的星球位置相同
            simTime = NowSeconds();
            Generate();
            UpdateBodies();
            var st = bodies[stationBody];
            shipPos = st.Pos + new Vector3(0f, 30f, -220f);
            Vector3 toStation = st.Pos - shipPos; yaw = Mathf.Atan2(toStation.x, toStation.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(toStation.normalized.y) * Mathf.Rad2Deg;
            SetupSpaceCamera();
            if (StartAtColony)
            {
                // 从产区的运输船进入行星轨道（STN-R40）：直接在那颗星球的轨道上，对着刚才那个产区
                int at = BodyOfColony(StartZone.Valid ? StartZone.Planet : 0);
                Arrive(at);
                if (StartZone.Valid)
                {
                    AimAt(bodies[at], StartZone.Number - 1);
                    if (StartLow) EnterLow(at, StartZone.Number - 1, StartX, StartZ);   // 从产区的运输船选了“低空”（STN-R40、R49）
                }
            }
            if (AutoTo.Valid) StartCruise();   // 去好友的最佳产区：离站后自己飞过去（StarSystemApp.Cruise.cs）
            // 背景星点
            var rng = new System.Random(99);
            for (int i = 0; i < 500; i++)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude < 0.01f) continue;
                starsM.Add(Matrix4x4.TRS(d.normalized * 60000f, Quaternion.identity, Vector3.one * (60f + (float)rng.NextDouble() * 120f)));
            }
        }

        void SetupSpaceCamera()
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.01f, 0.03f);
            cam.fieldOfView = 55f; cam.nearClipPlane = 1f; cam.farClipPlane = 90000f;
            RenderSettings.ambientLight = new Color(0.22f, 0.23f, 0.27f);
            sun.intensity = 1.3f;
        }

        // ------------------------------------------------------------------ 星系
        /// <summary>
        /// 太阳系（STN-R45）。距离是压缩过的（WLD-31：相邻的两条轨道巡航约 25 秒）；周期按开普勒第三定律从最内圈推出来；大小、颜色、近点角都是占位。
        /// 地球不允许殖民；木卫三是第一个殖民星球；别的岩石行星这一版标“还没开放殖民”（占位）；气态行星不能殖民（WLD-37）；别的卫星只能环绕看（WLD-40）。
        /// </summary>
        void Generate()
        {
            bodies.Clear();
            bodies.AddRange(SystemTable(out stationBody));
            foreach (var body in bodies) if (body.Colony >= 0) MakeZones(body, body.Colony, new System.Random(body.ZoneSeed));

            // 轨道线
            orbitM.Clear();
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Parent >= 0) continue;
                const int seg = 96;
                Vector3 prev = OrbitPoint(b, 0f);
                for (int k = 1; k <= seg; k++)
                {
                    Vector3 p = OrbitPoint(b, 6.2832f * k / seg), d = p - prev;
                    orbitM.Add(Matrix4x4.TRS((p + prev) * 0.5f, Quaternion.LookRotation(d), new Vector3(4f, 4f, d.magnitude)));
                    prev = p;
                }
            }
        }

        /// <summary>这个星系有哪些天体（只有这一张表：宇宙场景和空间站指挥室的全息星图都照它）。殖民星球标了 Colony 和 ZoneSeed，产区由 Generate 另外生成。</summary>
        static List<Body> SystemTable(out int station)
        {
            var bodies = new List<Body>();
            var rng = new System.Random(20261215);
            // 名字、中文名、种类、半径、轨道半长轴、偏心率、颜色
            Planet(bodies, "Mercury", "水星", BodyKind.Closed, 34f, 1500f, 0.20f, new Color(0.55f, 0.52f, 0.50f), rng);
            Planet(bodies, "Venus", "金星", BodyKind.Extreme, 70f, 3000f, 0.01f, new Color(0.88f, 0.74f, 0.45f), rng);
            int earth = Planet(bodies, "Earth", "地球", BodyKind.Home, 75f, 4500f, 0.02f, new Color(0.25f, 0.50f, 0.85f), rng);
            Planet(bodies, "Mars", "火星", BodyKind.Closed, 52f, 6000f, 0.09f, new Color(0.75f, 0.36f, 0.22f), rng);
            int jupiter = Planet(bodies, "Jupiter", "木星", BodyKind.GasGiant, 320f, 9000f, 0.05f, new Color(0.82f, 0.68f, 0.50f), rng);
            int saturn = Planet(bodies, "Saturn", "土星", BodyKind.GasGiant, 270f, 12000f, 0.06f, new Color(0.85f, 0.78f, 0.58f), rng);
            bodies[saturn].Rings = true;
            Planet(bodies, "Uranus", "天王星", BodyKind.GasGiant, 140f, 15000f, 0.05f, new Color(0.60f, 0.85f, 0.88f), rng);
            Planet(bodies, "Neptune", "海王星", BodyKind.GasGiant, 135f, 18000f, 0.01f, new Color(0.30f, 0.45f, 0.85f), rng);
            Moon(bodies, "Moon", "月球", earth, BodyKind.DecorMoon, 20f, 620f, 2700f, new Color(0.70f, 0.70f, 0.72f), 1f);   // 在空间站的轨道外面，不和空间站挤在一起
            Moon(bodies, "Io", "木卫一", jupiter, BodyKind.DecorMoon, 22f, 520f, 1100f, new Color(0.88f, 0.80f, 0.40f), 0.5f);
            Moon(bodies, "Europa", "木卫二", jupiter, BodyKind.DecorMoon, 20f, 700f, 1700f, new Color(0.85f, 0.83f, 0.78f), 2.2f);
            // 木卫三：第一个殖民星球（STN-R45），冰冻环境，60 个产区（哪一号是什么见 ColonyWorld）
            int ganymede = Moon(bodies, ColonyWorld.Planets[0], ColonyWorld.PlanetsZh[0], jupiter, BodyKind.ColonyMoon, 78f, 950f, 2600f, EnvColors[2], 3.6f);
            bodies[ganymede].Env = 2; bodies[ganymede].Colony = 0; bodies[ganymede].ZoneSeed = 503;
            // 土卫二：5 级文明的殖民星球（TPL-R05），60 个产区，有的无主产区上立着土著堡垒（TPL-R04）
            int enceladus = Moon(bodies, ColonyWorld.Planets[1], ColonyWorld.PlanetsZh[1], saturn, BodyKind.ColonyMoon, 78f, 1150f, 3300f, EnvColors[2], 4.4f);
            bodies[enceladus].Env = 2; bodies[enceladus].Colony = 1; bodies[enceladus].ZoneSeed = 617;
            Moon(bodies, "Callisto", "木卫四", jupiter, BodyKind.DecorMoon, 24f, 1250f, 3900f, new Color(0.45f, 0.42f, 0.40f), 5.1f);
            Moon(bodies, "Titan", "土卫六", saturn, BodyKind.DecorMoon, 26f, 760f, 2400f, new Color(0.85f, 0.65f, 0.35f), 1.4f);
            // 星系空间站在地球旁边（STN-R45）：绕着地球转（WLD-28 空间站有自己的轨道）
            station = Moon(bodies, "system station", "星系空间站", earth, BodyKind.Station, 40f, 330f, 2100f, Color.white, 4.2f);
            return bodies;
        }

        /// <summary>星系时间就是现实时间（从 2026 年 1 月 1 日起的秒数）：所有人、所有地方算出来的星球位置相同。</summary>
        static double NowSeconds() { return (DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds; }

        /// <summary>全息星图要的一颗天体（P0cApp.StarMap.cs）：现在在哪（恒星在原点）、多大、绕着谁（Parent 是这张表里的序号，-1 是绕恒星）、轨道半长轴、能不能殖民、是不是空间站。</summary>
        public struct MapBody { public string Name, NameZh; public Vector3 Pos; public float R, A; public int Parent; public bool Colonizable, Station; }

        /// <summary>此刻整个星系的位置：和宇宙场景里是同一张表、同一个算法（SystemTable、Place）。</summary>
        public static List<MapBody> Snapshot()
        {
            int station;
            var bodies = SystemTable(out station);
            Place(bodies, NowSeconds());
            var map = new List<MapBody>();
            for (int i = 0; i < bodies.Count; i++)
                map.Add(new MapBody { Name = bodies[i].Name, NameZh = bodies[i].NameZh, Pos = bodies[i].Pos, R = bodies[i].R, A = bodies[i].A, Parent = bodies[i].Parent, Colonizable = bodies[i].Colonizable, Station = i == station });
            return map;
        }

        static int Planet(List<Body> bodies, string name, string zh, BodyKind kind, float r, float a, float e, Color col, System.Random rng)
        {
            var b = new Body { Name = name, NameZh = zh, Kind = kind, R = r, A = a, E = e, Col = col, Seed = bodies.Count };
            b.W = (float)rng.NextDouble() * 6.2832f; b.M0 = (float)rng.NextDouble() * 6.2832f; b.Inc = ((float)rng.NextDouble() - 0.5f) * 0.06f;
            b.Period = InnerPeriod * Mathf.Pow(a / 1500f, 1.5f);   // 内圈快、外圈慢（开普勒第三定律）
            bodies.Add(b); return bodies.Count - 1;
        }

        static int Moon(List<Body> bodies, string name, string zh, int parent, BodyKind kind, float r, float a, float period, Color col, float m0)
        {
            bodies.Add(new Body { Name = name, NameZh = zh, Parent = parent, Kind = kind, R = r, A = a, E = 0.02f, Period = period, Col = col, M0 = m0, Seed = bodies.Count });
            return bodies.Count - 1;
        }

        /// <summary>60 个产区不均匀地散在球面上（WLD-07、13）；星球越大间隔越大（WLD-41）。</summary>
        void MakeZones(Body b, int colony, System.Random rng)
        {
            b.Colony = colony;
            var zones = new List<Zone>();
            float minDot = Mathf.Cos(1.3f * Patch / b.R);
            int guard = 0;
            while (zones.Count < ColonyWorld.Zones && guard++ < 20000)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude < 0.01f || d.sqrMagnitude > 1f) continue;
                d.Normalize();
                bool ok = true;
                for (int i = 0; i < zones.Count; i++) if (Vector3.Dot(zones[i].Dir, d) > minDot) { ok = false; break; }
                if (!ok) continue;
                // 第几号是什么地貌、有没有人、立着什么，都按 ColonyWorld（服务器开这一号的产区用的是同一张表）
                var slot = new ZoneId(colony, zones.Count + 1);
                var outline = OutlineOf(slot);
                zones.Add(new Zone { Dir = d, Landform = (int)ColonyWorld.LandformOf(slot), Spin = (float)rng.NextDouble() * 360f, Seed = zones.Count, Empty = outline == null, Outline = outline });
            }
            b.Zones = zones.ToArray();
        }

        readonly Dictionary<ZoneId, byte[]> builtInOutlines = new Dictionary<ZoneId, byte[]>();

        /// <summary>这一号堡垒的轮廓（没有堡垒是 null）：有主人的按服务器的记录，别的按 ColonyWorld（占位堡垒、土著堡垒；同一段 ZoneOutline 本机算）。</summary>
        byte[] OutlineOf(ZoneId slot)
        {
            var outline = OwnedOutline != null ? OwnedOutline(slot) : null;
            if (outline == null && !builtInOutlines.TryGetValue(slot, out outline)) { outline = ZoneOutline.Of(ColonyWorld.Fort(slot)); builtInOutlines[slot] = outline; }
            return ZoneOutline.Empty(outline) ? null : outline;
        }

        /// <summary>游戏取到了新的轮廓记录：各颗殖民星球上的产区照新的重画（轨道上的远眺图、低空的轮廓都跟着变）。</summary>
        public void OutlinesChanged()
        {
            foreach (var b in bodies)
                if (b.Zones != null)
                    for (int i = 0; i < b.Zones.Length; i++) { var outline = OutlineOf(b.IdOf(i)); b.Zones[i].Outline = outline; b.Zones[i].Empty = outline == null; }
        }

        /// <summary>平近点角为 m 时在轨道上的位置（相对它绕的那个天体）。</summary>
        static Vector3 OrbitPoint(Body b, float m)
        {
            // 解开普勒方程 E - e sin E = M
            float e = b.E, ea = m;
            for (int i = 0; i < 6; i++) ea -= (ea - e * Mathf.Sin(ea) - m) / (1f - e * Mathf.Cos(ea));
            Vector3 p = new Vector3(b.A * (Mathf.Cos(ea) - e), 0f, b.A * Mathf.Sqrt(1f - e * e) * Mathf.Sin(ea));
            return Quaternion.Euler(b.Inc * Mathf.Rad2Deg, b.W * Mathf.Rad2Deg, 0f) * p;
        }

        void UpdateBodies() { Place(bodies, simTime); }

        /// <summary>把各天体摆到 simTime 这一刻的位置上：先摆绕恒星的，再摆绕着它们的。</summary>
        static void Place(List<Body> bodies, double simTime)
        {
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < bodies.Count; i++)
                {
                    var b = bodies[i];
                    if ((b.Parent >= 0) != (pass == 1)) continue;
                    float m = b.M0 + (float)(simTime % b.Period) / b.Period * 6.2832f;
                    b.Pos = OrbitPoint(b, m) + (b.Parent >= 0 ? bodies[b.Parent].Pos : Vector3.zero);
                }
        }

        Quaternion Spin(Body b) { return Quaternion.Euler(0f, (float)(simTime % DayLength) / DayLength * 360f, 0f); }

        int Nearest(out float dist)
        {
            int best = -1; dist = 1e12f;
            for (int i = 0; i < bodies.Count; i++)
            {
                float d = (bodies[i].Pos - shipPos).magnitude - bodies[i].R;
                if (d < dist) { dist = d; best = i; }
            }
            return best;
        }

        string Why(Body b)
        {
            switch (b.Kind)
            {
                case BodyKind.GasGiant: return L("gas giant: cannot be colonised", "气态行星：不能殖民");
                case BodyKind.Extreme: return L("extreme climate: scenery only, cannot be colonised", "极端气候：只能看，不能殖民");
                case BodyKind.TooSmall: return L("too small to fit 60 zones: cannot be colonised", "太小，放不下 60 个产区：不能殖民");
                case BodyKind.DecorMoon: return L("moon: you can circle it, but not land", "卫星：可以绕着飞，不能登陆");
                case BodyKind.Home: return L("Earth: home world, colonising is not allowed", "地球：母星，不允许殖民");
                case BodyKind.Closed: return L("not open for colonising yet", "还没有开放殖民");
                case BodyKind.Station: return Hosted ? L("system station: O to dock", "星系空间站：按 O 靠站") : "system station (dock from the game, not from this scene)";
            }
            return "";
        }

    }
}
