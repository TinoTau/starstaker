// P1i 星系、轨道与宇宙航行（WLD-06 至 WLD-45、WLD-104）：恒星、椭圆轨道上的行星与卫星、空间站、手动飞行、快速旅行、
// 轨道视角下的 60 个产区、降落与起飞。单机的客户端场景：星球位置只是时间的函数，不需要联网同步。
// 星系的组成、距离、公转周期、飞船速度、星球大小、产区在轨道上的画法全是占位，不是规则。
// 宇宙：鼠标转向（点一下画面锁定，Esc 松开），W 前进，S 后退，Shift 加速（仅供测试）；T 快速旅行；M 星图；[ ] 调时间流速；靠近星球按 O 进入轨道。
// 轨道：鼠标绕着星球看，准星对准一个产区，回车降落；Backspace 离开轨道。产区里按 Backspace 起飞。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp : MonoBehaviour
    {
        enum BodyKind { Colony, GasGiant, Extreme, TooSmall, DecorMoon, ColonyMoon, Station }
        enum Mode { Space, Orbit, Warp, TransitDown, TransitUp, InZone }
        struct Zone { public Vector3 Dir; public int Landform; public float Spin; public int Seed; public bool Empty; }
        sealed class Body
        {
            public string Name; public BodyKind Kind; public int Env, Parent = -1, Seed;
            public float R, A, E, W, M0, Period, Inc;
            public Color Col; public Vector3 Pos; public Zone[] Zones;
            public bool Colonizable { get { return Kind == BodyKind.Colony || Kind == BodyKind.ColonyMoon; } }
        }
        static readonly string[] EnvNames = { "desert", "lush", "frozen", "ocean" };
        static readonly Color[] EnvColors = { new Color(0.80f, 0.62f, 0.38f), new Color(0.30f, 0.62f, 0.35f), new Color(0.80f, 0.88f, 0.95f), new Color(0.20f, 0.42f, 0.75f) };
        static readonly string[] LandNames = { "flat", "plain", "desert", "canyon", "archipelago", "ruins" };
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
        ZoneTestApp zoneApp;
        Texture2D dot; GUIStyle label;
        string msg = ""; float msgUntil;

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
            cam = Camera.main;
            if (cam == null) { var go = new GameObject("Camera"); cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            sun = FindAnyObjectByType<Light>();
            if (sun == null) { sun = new GameObject("Sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.shadows = LightShadows.None; }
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
            simTime = (DateTime.UtcNow - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            Generate(1);
            UpdateBodies();
            var st = bodies[bodies.Count - 1];
            shipPos = st.Pos + new Vector3(0f, 30f, -220f);
            SetupSpaceCamera();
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
        void Generate(int seed)
        {
            bodies.Clear();
            var rng = new System.Random(seed * 1337);
            int n = 5 + rng.Next(4); // 4 到 9 颗的范围内取（WLD-36，范围为占位）
            int gas = n - 2, extreme = 0, small = n - 1;
            for (int i = 0; i < n; i++)
            {
                var b = new Body { Seed = seed * 100 + i };
                b.A = 1500f + 1500f * i + (float)rng.NextDouble() * 300f;
                b.E = 0.02f + (float)rng.NextDouble() * 0.16f;           // 椭圆轨道（WLD-30）
                b.W = (float)rng.NextDouble() * 6.2832f; b.M0 = (float)rng.NextDouble() * 6.2832f;
                b.Inc = ((float)rng.NextDouble() - 0.5f) * 0.08f;
                b.Period = InnerPeriod * Mathf.Pow(b.A / 1500f, 1.5f);   // 内圈快、外圈慢（开普勒第三定律）
                if (i == gas) { b.Kind = BodyKind.GasGiant; b.R = 320f; b.Col = new Color(0.82f, 0.68f, 0.50f); b.Name = "gas giant"; }
                else if (i == extreme) { b.Kind = BodyKind.Extreme; b.R = 65f; b.Col = new Color(0.75f, 0.28f, 0.15f); b.Name = "scorched world"; }
                else if (i == small) { b.Kind = BodyKind.TooSmall; b.R = 34f; b.Col = new Color(0.55f, 0.52f, 0.50f); b.Name = "dwarf world"; }
                else
                {
                    b.Kind = BodyKind.Colony; b.Env = rng.Next(4); b.R = 75f + (float)rng.NextDouble() * 60f;
                    b.Col = EnvColors[b.Env]; b.Name = EnvNames[b.Env] + " planet " + (char)('A' + i);
                    MakeZones(b, rng);
                }
                bodies.Add(b);
            }
            // 卫星：气态巨行星有一颗可殖民的大卫星（WLD-38）和一颗装饰卫星；另有一颗行星带装饰卫星（WLD-39、40）
            var cm = new Body { Kind = BodyKind.ColonyMoon, Parent = gas, Env = rng.Next(4), R = 78f, A = 900f, E = 0.03f, Period = 2400f, Seed = seed * 100 + 50 };
            cm.Col = EnvColors[cm.Env]; cm.Name = EnvNames[cm.Env] + " moon"; MakeZones(cm, rng); bodies.Add(cm);
            bodies.Add(new Body { Kind = BodyKind.DecorMoon, Parent = gas, R = 22f, A = 560f, E = 0.05f, Period = 1500f, Col = new Color(0.60f, 0.60f, 0.62f), Name = "small moon", M0 = 2f });
            bodies.Add(new Body { Kind = BodyKind.DecorMoon, Parent = 1, R = 18f, A = bodies[1].R * 3.2f, E = 0.04f, Period = 1200f, Col = new Color(0.65f, 0.63f, 0.60f), Name = "small moon", M0 = 1f });
            // 星系空间站有自己的轨道（WLD-28）
            bodies.Add(new Body { Kind = BodyKind.Station, R = 40f, A = 2250f, E = 0.02f, Period = InnerPeriod * Mathf.Pow(2250f / 1500f, 1.5f), M0 = (float)rng.NextDouble() * 6.2832f, Col = Color.white, Name = "system station" });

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

        /// <summary>60 个产区不均匀地散在球面上（WLD-07、13）；星球越大间隔越大（WLD-41）。</summary>
        void MakeZones(Body b, System.Random rng)
        {
            var zones = new List<Zone>();
            float minDot = Mathf.Cos(1.3f * Patch / b.R);
            int guard = 0;
            while (zones.Count < 60 && guard++ < 20000)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude < 0.01f || d.sqrMagnitude > 1f) continue;
                d.Normalize();
                bool ok = true;
                for (int i = 0; i < zones.Count; i++) if (Vector3.Dot(zones[i].Dir, d) > minDot) { ok = false; break; }
                if (!ok) continue;
                // 地貌的搭配为占位；只有“海洋星球多给群岛”是规则（WLD-21）
                int land;
                double r = rng.NextDouble();
                if (b.Env == 3) land = r < 0.5 ? 4 : r < 0.7 ? 1 : r < 0.85 ? 3 : 5;
                else if (b.Env == 0) land = r < 0.45 ? 2 : r < 0.7 ? 3 : r < 0.85 ? 1 : r < 0.93 ? 5 : 4;
                else land = r < 0.4 ? 1 : r < 0.6 ? 3 : r < 0.75 ? 2 : r < 0.9 ? 5 : 4;
                zones.Add(new Zone { Dir = d, Landform = land, Spin = (float)rng.NextDouble() * 360f, Seed = b.Seed * 100 + zones.Count, Empty = rng.NextDouble() < 0.25 });
            }
            b.Zones = zones.ToArray();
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

        void UpdateBodies()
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
                case BodyKind.GasGiant: return "gas giant: cannot be colonised (its large moon can)";
                case BodyKind.Extreme: return "extreme climate: scenery only, cannot be colonised";
                case BodyKind.TooSmall: return "too small to fit 60 zones: cannot be colonised";
                case BodyKind.DecorMoon: return "moon: you can circle it, but not land";
                case BodyKind.Station: return "system station (interior not built in this prototype)";
            }
            return "";
        }

    }
}
