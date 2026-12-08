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
    public sealed class StarSystemApp : MonoBehaviour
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

        // ------------------------------------------------------------------ 每帧
        void Update()
        {
            if (mode == Mode.InZone) return;
            float dt = Mathf.Min(0.05f, Time.unscaledDeltaTime);
            simTime += dt * TimeScales[timeIdx];
            UpdateBodies();
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (kb == null || mouse == null) return;
            bool locked = Cursor.lockState == CursorLockMode.Locked;
            if (!locked && mouse.leftButton.wasPressedThisFrame && !showTravel) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
            if (kb.escapeKey.wasPressedThisFrame) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (kb.leftBracketKey.wasPressedThisFrame) timeIdx = Mathf.Max(0, timeIdx - 1);
            if (kb.rightBracketKey.wasPressedThisFrame) timeIdx = Mathf.Min(TimeScales.Length - 1, timeIdx + 1);
            if (kb.mKey.wasPressedThisFrame) showMap = !showMap;
            Vector2 md = locked ? mouse.delta.ReadValue() : Vector2.zero;

            switch (mode)
            {
                case Mode.Space: SpaceStep(kb, md, dt); break;
                case Mode.Orbit: OrbitStep(kb, md); break;
                case Mode.Warp:
                    phaseT += dt;
                    if (phaseT >= WarpTime) Arrive(warpTarget);
                    break;
                case Mode.TransitDown:
                    phaseT += dt;
                    if (phaseT >= TransitTime) EnterZone();
                    break;
                case Mode.TransitUp:
                    phaseT += dt;
                    if (phaseT >= TransitTime) mode = Mode.Orbit;
                    break;
            }
            if (mode != Mode.InZone) { PlaceCamera(); Draw(); }
        }

        void TravelKeys(Keyboard kb)
        {
            if (kb.tKey.wasPressedThisFrame) showTravel = !showTravel;
            if (!showTravel) return;
            int pick = -1;
            if (kb.digit1Key.wasPressedThisFrame) pick = 0; if (kb.digit2Key.wasPressedThisFrame) pick = 1; if (kb.digit3Key.wasPressedThisFrame) pick = 2;
            if (kb.digit4Key.wasPressedThisFrame) pick = 3; if (kb.digit5Key.wasPressedThisFrame) pick = 4; if (kb.digit6Key.wasPressedThisFrame) pick = 5;
            if (kb.digit7Key.wasPressedThisFrame) pick = 6; if (kb.digit8Key.wasPressedThisFrame) pick = 7; if (kb.digit9Key.wasPressedThisFrame) pick = 8;
            if (kb.digit0Key.wasPressedThisFrame) pick = 9;
            var list = TravelList();
            if (pick >= 0 && pick < list.Count)
            {
                // 快速旅行：进入亚空间，所以不会撞到沿途的星球（WLD-27、62）
                showTravel = false; warpTarget = list[pick]; mode = Mode.Warp; phaseT = 0f;
                if (orbitBody >= 0) { shipPos = cam.transform.position; orbitBody = -1; }
                Say("entering subspace: " + bodies[warpTarget].Name);
            }
        }

        List<int> TravelList()
        {
            var list = new List<int>();
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Colonizable || bodies[i].Kind == BodyKind.Station) list.Add(i);
            return list;
        }

        void Arrive(int target)
        {
            var b = bodies[target];
            Vector3 side = b.Pos.sqrMagnitude > 1f ? -b.Pos.normalized : Vector3.back; // 停在朝向恒星的一侧，星球是亮的
            shipPos = b.Pos + (side + Vector3.up * 0.25f).normalized * (b.R * 3.2f + 40f);
            Vector3 look = b.Pos - shipPos;
            yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(look.normalized.y) * Mathf.Rad2Deg;
            mode = Mode.Space;
            if (b.Colonizable) EnterOrbit(target);
            else Say("arrived: " + b.Name);
        }

        void EnterOrbit(int i)
        {
            orbitBody = i; selZone = -1; mode = Mode.Orbit;
            Vector3 rel = shipPos - bodies[i].Pos;
            orbitYaw = Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg; orbitPitch = Mathf.Asin(Mathf.Clamp(rel.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            Say("in orbit over " + bodies[i].Name + ": aim at a zone, Enter to land");
        }

        void SpaceStep(Keyboard kb, Vector2 md, float dt)
        {
            yaw += md.x * 0.1f; pitch = Mathf.Clamp(pitch - md.y * 0.1f, -85f, 85f);
            var rot = Quaternion.Euler(pitch, yaw, 0f);
            float thr = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 0.5f : 0f);
            shipPos += rot * Vector3.forward * (thr * ShipSpeed * (kb.leftShiftKey.isPressed ? BoostMul : 1f) * dt);
            // 撞不进星球
            for (int i = 0; i < bodies.Count; i++)
            {
                Vector3 rel = shipPos - bodies[i].Pos; float min = bodies[i].R + 4f;
                if (rel.magnitude < min) shipPos = bodies[i].Pos + rel.normalized * min;
            }
            Vector3 srel = shipPos; if (srel.magnitude < StarR + 20f) shipPos = srel.normalized * (StarR + 20f);
            TravelKeys(kb);
            float dist; int near = Nearest(out dist);
            if (kb.oKey.wasPressedThisFrame && near >= 0 && dist < bodies[near].R * 3f + 60f)
            {
                if (bodies[near].Colonizable) EnterOrbit(near);
                else Say(Why(bodies[near]));
            }
        }

        void OrbitStep(Keyboard kb, Vector2 md)
        {
            var b = bodies[orbitBody];
            orbitYaw += md.x * 0.15f; orbitPitch = Mathf.Clamp(orbitPitch + md.y * 0.15f, -80f, 80f);
            // 准星对准的产区
            selZone = -1;
            Vector3 camP = OrbitCamPos(b, 1f), dir = (b.Pos - camP).normalized;
            Vector3 oc = camP - b.Pos; float bq = Vector3.Dot(oc, dir), cq = oc.sqrMagnitude - b.R * b.R, disc = bq * bq - cq;
            if (disc > 0f)
            {
                Vector3 hit = (camP + dir * (-bq - Mathf.Sqrt(disc)) - b.Pos).normalized;
                var spin = Spin(b); float best = Mathf.Cos(0.8f * Patch / b.R);
                for (int i = 0; i < b.Zones.Length; i++)
                {
                    float d = Vector3.Dot(spin * b.Zones[i].Dir, hit);
                    if (d > best) { best = d; selZone = i; }
                }
            }
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) && selZone >= 0) { mode = Mode.TransitDown; phaseT = 0f; Say("crossing the wilderness (this flight is the loading screen)"); }
            if (kb.backspaceKey.wasPressedThisFrame) { shipPos = OrbitCamPos(b, 1f); Vector3 look = b.Pos - shipPos; yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg; pitch = -Mathf.Asin(look.normalized.y) * Mathf.Rad2Deg; orbitBody = -1; mode = Mode.Space; return; }
            TravelKeys(kb);
        }

        Vector3 OrbitCamPos(Body b, float k)
        {
            return b.Pos + Quaternion.Euler(-orbitPitch, orbitYaw, 0f) * Vector3.forward * (b.R * Mathf.Lerp(1.12f, 3f, k));
        }

        void EnterZone()
        {
            var b = bodies[orbitBody]; var z = b.Zones[selZone];
            mode = Mode.InZone;
            // 地面上的太阳方向固定（昼夜变化本版未做）
            sun.transform.rotation = Quaternion.Euler(55f, 30f, 0f); sun.intensity = 1.2f;
            RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);
            ZoneTestApp.OnLeave = LeaveZone;
            if (zoneApp == null) { ZoneTestApp.StartLandform = z.Landform; ZoneTestApp.StartSeed = z.Seed; ZoneTestApp.StartKey = z.Seed; zoneApp = gameObject.AddComponent<ZoneTestApp>(); }
            else { zoneApp.enabled = true; zoneApp.Enter(z.Landform, z.Seed, z.Seed); }
        }

        void LeaveZone()
        {
            SetupSpaceCamera();
            mode = Mode.TransitUp; phaseT = 0f;
            Say("back in orbit: the zone you just left shows your latest layout");
        }

        void PlaceCamera()
        {
            Vector3 lightFrom;
            if (mode == Mode.Space || mode == Mode.Warp)
            {
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                cam.transform.SetPositionAndRotation(shipPos - rot * Vector3.forward * 16f + rot * Vector3.up * 4f, rot);
                cam.fieldOfView = mode == Mode.Warp ? Mathf.Lerp(55f, 110f, Mathf.Sin(phaseT / WarpTime * Mathf.PI)) : 55f;
                lightFrom = shipPos;
            }
            else
            {
                var b = bodies[orbitBody];
                float k = mode == Mode.TransitDown ? 1f - Mathf.SmoothStep(0f, 1f, phaseT / TransitTime) : mode == Mode.TransitUp ? Mathf.SmoothStep(0f, 1f, phaseT / TransitTime) : 1f;
                if ((mode == Mode.TransitDown || mode == Mode.TransitUp) && selZone >= 0)
                {
                    // 朝选中的产区俯冲下去 / 从它上空升起来
                    Vector3 zd = Spin(b) * b.Zones[selZone].Dir;
                    Vector3 from = OrbitCamPos(b, 1f), to = b.Pos + zd * (b.R * 1.12f);
                    Vector3 p = b.Pos + Vector3.Slerp((from - b.Pos).normalized, zd, 1f - k) * Mathf.Lerp((to - b.Pos).magnitude, (from - b.Pos).magnitude, k);
                    cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(b.Pos - p, Vector3.up));
                }
                else
                {
                    Vector3 p = OrbitCamPos(b, 1f);
                    cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(b.Pos - p, Vector3.up));
                }
                cam.fieldOfView = 55f;
                lightFrom = b.Pos;
            }
            // 光从恒星照过来
            if (lightFrom.sqrMagnitude > 1f) sun.transform.rotation = Quaternion.LookRotation(lightFrom.normalized);
        }

        // ------------------------------------------------------------------ 绘制
        void DrawList(Mesh mesh, List<Matrix4x4> list, Material mat)
        {
            for (int at = 0; at < list.Count; at += chunk.Length)
            {
                int n = Mathf.Min(chunk.Length, list.Count - at);
                list.CopyTo(at, chunk, 0, n);
                Graphics.DrawMeshInstanced(mesh, 0, mat, chunk, n, null, ShadowCastingMode.Off, false);
            }
        }

        void DrawOne(Mesh mesh, Matrix4x4 m, Material mat) { Graphics.DrawMesh(mesh, m, mat, 0, null, 0, null, ShadowCastingMode.Off, false); }

        void Draw()
        {
            Vector3 cp = cam.transform.position;
            // 背景星点跟着镜头走
            tmpM.Clear();
            for (int i = 0; i < starsM.Count; i++) { var m = starsM[i]; m.m03 += cp.x; m.m13 += cp.y; m.m23 += cp.z; tmpM.Add(m); }
            DrawList(cube, tmpM, whiteMat);
            DrawOne(sphere, Matrix4x4.TRS(Vector3.zero, Quaternion.identity, Vector3.one * StarR * sphereK), starMat);
            DrawList(cube, orbitM, lineMat);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Kind == BodyKind.Station)
                {
                    // 空间站：一个环加一根轴，占位造型
                    var rot = Quaternion.Euler(20f, (float)(simTime % 120.0) * 3f, 0f);
                    DrawOne(cube, Matrix4x4.TRS(b.Pos, rot, new Vector3(12f, 70f, 12f)), stationMat);
                    for (int k = 0; k < 12; k++)
                    {
                        var r2 = rot * Quaternion.Euler(0f, k * 30f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(b.Pos + r2 * Vector3.forward * 36f, r2, new Vector3(20f, 8f, 8f)), stationMat);
                    }
                    continue;
                }
                DrawOne(sphere, Matrix4x4.TRS(b.Pos, Spin(b), Vector3.one * b.R * sphereK), Mat(b.Col));
                if (b.Kind == BodyKind.GasGiant) // 环
                    for (int k = 0; k < 48; k++)
                    {
                        var r2 = Quaternion.Euler(12f, k * 7.5f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(b.Pos + r2 * Vector3.forward * b.R * 1.7f, r2, new Vector3(b.R * 0.24f, 1.5f, b.R * 0.35f)), Mat(new Color(0.70f, 0.62f, 0.50f)));
                    }
                if (b.Zones != null && (cp - b.Pos).magnitude < b.R * 8f) DrawZones(b, i == orbitBody);
            }
            if (mode == Mode.Space || mode == Mode.Warp)
            {
                // 运输飞船：占位造型
                var rot = Quaternion.Euler(pitch, yaw, 0f);
                DrawOne(cube, Matrix4x4.TRS(shipPos, rot, new Vector3(2.4f, 1.4f, 6f)), shipMat);
                DrawOne(cube, Matrix4x4.TRS(shipPos - rot * Vector3.forward * 1.5f, rot, new Vector3(7f, 0.3f, 2.2f)), shipMat);
                if (mode == Mode.Warp)
                {
                    // 亚空间：向后掠过的光条
                    var rng = new System.Random(7);
                    tmpM.Clear();
                    for (int k = 0; k < 120; k++)
                    {
                        float a = (float)rng.NextDouble() * 6.2832f, rr = 10f + (float)rng.NextDouble() * 60f, zz = ((float)rng.NextDouble() * 600f - phaseT * 900f) % 600f;
                        tmpM.Add(Matrix4x4.TRS(shipPos + rot * new Vector3(Mathf.Cos(a) * rr, Mathf.Sin(a) * rr, zz + 300f), rot, new Vector3(0.3f, 0.3f, 40f)));
                    }
                    DrawList(cube, tmpM, whiteMat);
                }
            }
        }

        /// <summary>轨道上看到的产区：一小块按地貌上色的地面，加上布局摘要里的建筑方块（WLD-09、10、54）。</summary>
        void DrawZones(Body b, bool detailed)
        {
            var spin = Spin(b);
            for (int i = 0; i < b.Zones.Length; i++)
            {
                var z = b.Zones[i];
                Vector3 d = spin * z.Dir;
                var rot = Quaternion.FromToRotation(Vector3.up, d) * Quaternion.Euler(0f, z.Spin, 0f);
                Vector3 centre = b.Pos + d * (b.R + 0.25f);
                DrawOne(cube, Matrix4x4.TRS(centre, rot, new Vector3(Patch, 0.5f, Patch)), Mat(LandColors[z.Landform]));
                if (detailed && i == selZone)
                    for (int k = 0; k < 4; k++)
                    {
                        var r2 = rot * Quaternion.Euler(0f, k * 90f, 0f);
                        DrawOne(cube, Matrix4x4.TRS(centre + r2 * Vector3.forward * (Patch * 0.5f + 0.6f) + d * 0.6f, r2, new Vector3(Patch + 2.4f, 1.2f, 1.2f)), goldMat);
                    }
                if (!detailed) continue;
                List<ZoneTestApp.SummaryBlock> real;
                if (ZoneTestApp.Summaries.TryGetValue(z.Seed, out real))
                {
                    // 玩家去过的产区：离开地面时就更新成最新布局（WLD-10）
                    for (int k = 0; k < real.Count; k++)
                    {
                        var s = real[k];
                        float h = Mathf.Max(0.3f, s.H * Patch * 3f); // 高度夸大三倍，否则从轨道上看不出来
                        DrawOne(cube, Matrix4x4.TRS(centre + rot * new Vector3(s.X * Patch, 0.25f + h * 0.5f, s.Z * Patch), rot, new Vector3(Mathf.Max(0.2f, s.SX * Patch), h, Mathf.Max(0.2f, s.SZ * Patch))), Mat(s.Col));
                    }
                }
                else if (!z.Empty)
                {
                    // 别人的产区：每天更新一次的布局摘要（这里用种子编出来代替）
                    var rng = new System.Random(z.Seed);
                    int n = 5 + rng.Next(8);
                    for (int k = 0; k < n; k++)
                    {
                        float x = ((float)rng.NextDouble() - 0.5f) * Patch * 0.8f, zz = ((float)rng.NextDouble() - 0.5f) * Patch * 0.8f, sx = 1f + (float)rng.NextDouble() * 2f, h = 0.6f + (float)rng.NextDouble() * 2f;
                        DrawOne(cube, Matrix4x4.TRS(centre + rot * new Vector3(x, 0.25f + h * 0.5f, zz), rot, new Vector3(sx, h, sx)), Mat(new Color(0.62f, 0.64f, 0.68f)));
                    }
                }
            }
        }

        // ------------------------------------------------------------------ 界面
        void OnGUI()
        {
            if (mode == Mode.InZone) return;
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (label == null) label = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            GUI.Box(new Rect(8f, 8f, 560f, 132f), "");
            float y = 12f;
            string modeName = mode == Mode.Space ? "flying" : mode == Mode.Orbit ? "in orbit" : mode == Mode.Warp ? "SUBSPACE" : "crossing the wilderness";
            Line(ref y, "<b>STAR SYSTEM</b>   " + modeName + "   time speed ([ ]): x" + TimeScales[timeIdx].ToString("0") + "   M: star map   T: fast travel");
            if (mode == Mode.Space)
            {
                float dist; int near = Nearest(out dist);
                Line(ref y, "W forward, S back, mouse steer (click to lock, Esc to release), Shift x" + BoostMul.ToString("0") + " (test only)");
                if (near >= 0)
                {
                    var b = bodies[near];
                    Line(ref y, "nearest: <b>" + b.Name + "</b>   " + dist.ToString("0") + " away   " + (dist / ShipSpeed).ToString("0") + " s at cruise speed");
                    if (dist < b.R * 3f + 60f) Line(ref y, b.Colonizable ? "<b>O: enter orbit</b> (60 zones)" : Why(b));
                    else Line(ref y, "");
                }
                Line(ref y, "there are no other ships out here, and no space combat");
            }
            else if (mode == Mode.Orbit)
            {
                var b = bodies[orbitBody];
                Line(ref y, "<b>" + b.Name + "</b>   radius " + b.R.ToString("0") + "   60 zones   one turn every 2 real hours");
                Line(ref y, "mouse: look around the planet   <b>Enter: land on the aimed zone</b>   Backspace: leave orbit");
                if (selZone >= 0)
                {
                    var z = b.Zones[selZone];
                    bool mine = ZoneTestApp.Summaries.ContainsKey(z.Seed);
                    Line(ref y, "zone " + (selZone + 1) + ": <b>" + LandNames[z.Landform] + "</b>   " + (mine ? "visited: layout updated when you left" : z.Empty ? "nothing built" : "layout snapshot, refreshed once a day"));
                }
                else Line(ref y, "aim the crosshair at a zone");
                Line(ref y, "zone colours: green plain, sand desert, brown canyon, blue archipelago, grey ruins");
            }
            else Line(ref y, mode == Mode.Warp ? "in subspace nothing can be hit on the way" : "the flight over the wilderness stands in for loading");

            if (Cursor.lockState == CursorLockMode.Locked && mode == Mode.Orbit)
            {
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 7f, 2f, 14f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 7f, h * 0.5f - 1f, 14f, 2f), Texture2D.whiteTexture);
            }
            if (showTravel)
            {
                var list = TravelList();
                GUI.Box(new Rect(w - 320f, 8f, 312f, 30f + list.Count * 20f), "");
                float ty = 12f;
                GUI.Label(new Rect(w - 312f, ty, 300f, 20f), "<b>FAST TRAVEL</b> (press the number)", label); ty += 22f;
                for (int i = 0; i < list.Count; i++) { GUI.Label(new Rect(w - 312f, ty, 300f, 20f), ((i + 1) % 10) + "  " + bodies[list[i]].Name, label); ty += 20f; }
            }
            if (showMap) DrawMap(w, h);
            if (msg.Length > 0 && Time.unscaledTime < msgUntil)
            {
                GUI.color = new Color(1f, 0.9f, 0.3f);
                GUI.Label(new Rect(14f, 144f, w - 28f, 24f), "<b>" + msg + "</b>", label);
                GUI.color = Color.white;
            }
            GUI.Label(new Rect(8f, h - 26f, w - 16f, 22f), "system layout, distances, orbital periods, ship speed and planet sizes here are placeholders, not rules", label);
        }

        /// <summary>星图：俯视整个星系，位置与实际一致（WLD-33）。</summary>
        void DrawMap(float w, float h)
        {
            float size = Mathf.Min(w, h) - 80f, cx = w * 0.5f, cy = h * 0.5f, maxA = 1f;
            for (int i = 0; i < bodies.Count; i++) if (bodies[i].Parent < 0) maxA = Mathf.Max(maxA, bodies[i].A * (1f + bodies[i].E));
            float k = size * 0.5f / maxA;
            GUI.color = new Color(0f, 0f, 0f, 0.82f); GUI.DrawTexture(new Rect(cx - size * 0.5f - 10f, cy - size * 0.5f - 10f, size + 20f, size + 20f), Texture2D.whiteTexture);
            GUI.color = new Color(0.35f, 0.42f, 0.52f);
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Parent >= 0) continue;
                for (int q = 0; q < 72; q++) { Vector3 p = OrbitPoint(bodies[i], 6.2832f * q / 72f); GUI.DrawTexture(new Rect(cx + p.x * k - 1f, cy - p.z * k - 1f, 2f, 2f), Texture2D.whiteTexture); }
            }
            GUI.color = new Color(1f, 0.92f, 0.65f); GUI.DrawTexture(new Rect(cx - 7f, cy - 7f, 14f, 14f), dot);
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                float r = b.Kind == BodyKind.GasGiant ? 7f : b.Parent >= 0 ? 2.5f : 4.5f;
                // 卫星离母星太近，在图上把间距放大才看得见
                Vector3 p = b.Parent >= 0 ? bodies[b.Parent].Pos + (b.Pos - bodies[b.Parent].Pos).normalized * (14f / k) : b.Pos;
                GUI.color = b.Col; GUI.DrawTexture(new Rect(cx + p.x * k - r, cy - p.z * k - r, r * 2f, r * 2f), dot);
                if (b.Parent < 0) { GUI.color = Color.white; GUI.Label(new Rect(cx + p.x * k + 8f, cy - p.z * k - 10f, 200f, 20f), b.Name, label); }
            }
            Vector3 me = orbitBody >= 0 ? bodies[orbitBody].Pos : shipPos;
            GUI.color = new Color(0.3f, 1f, 0.4f);
            GUI.DrawTexture(new Rect(cx + me.x * k - 6f, cy - me.z * k - 1f, 12f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx + me.x * k - 1f, cy - me.z * k - 6f, 2f, 12f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(cx - size * 0.5f, cy + size * 0.5f - 14f, 400f, 20f), "green cross = you   M: close", label);
        }

        void Line(ref float y, string text)
        {
            GUI.Label(new Rect(14f, y, 900f, 20f), text, label);
            y += 20f;
        }
    }
}
