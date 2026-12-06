// P0a 基准测试主程序（T-P0a-06）：按测试矩阵逐个配置生成场景、测量、输出 JSON/CSV。
// 用法见仓库 README。界面文字用英文，因为 WebGL 构建默认字体没有中文字形。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using StarStaker.P0a.Core;

namespace StarStaker.P0a
{
    public sealed class P0aApp : MonoBehaviour
    {
        enum State { Menu, Loading, Running, Done }
        State state = State.Menu;
        RunOptions opt;
        bool mobile, shadows; int texSize;
        string buildFlavor = "unknown", status = "", exportInfo = "", crashedPreviously = "";
        double startupMs = -1, transferBytesAtStart = -1;

        CameraRig rig; Light sun;
        ProcAssets assets; UnitSim sim; SkinnedUnits skinnedUnits; InstancedDraw draw; FogOverlay fog; Metrics metrics;
        bool[] skinned;
        StressConfig cfg; RunResult cur; int lastSerial; float elapsed; bool measuring, runFinished;
        readonly List<RunResult> results = new List<RunResult>();
        readonly List<string> skipped = new List<string>();
        string sessionStamp;

        // HUD
        float hudTimer, hudFps; int hudFrames; float hudAccum; string hudText = "";
        bool quick = true; Vector2 scroll;

        void Awake()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            Application.runInBackground = true;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            sessionStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            string query = WebBridge.IsWeb ? WebBridge.GetString(WebBridge.QueryString) : CommandLineQuery();
            opt = RunOptions.Parse(query);
            mobile = Application.isMobilePlatform || (WebBridge.IsWeb && WebBridge.Number(WebBridge.MobileUa) > 0);
            texSize = opt.TextureSize > 0 ? opt.TextureSize : (mobile ? 256 : 512);
            shadows = opt.Shadows >= 0 ? opt.Shadows == 1 : !mobile;

            var info = Resources.Load<TextAsset>("P0a/buildinfo");
            if (info != null) buildFlavor = info.text.Trim();
            else buildFlavor = Application.isEditor ? "editor" : (WebBridge.IsWeb ? "web" : "standalone");

            if (WebBridge.IsWeb)
            {
                startupMs = WebBridge.Number(WebBridge.Now);
                transferBytesAtStart = WebBridge.Number(WebBridge.TransferBytes);
                crashedPreviously = WebBridge.LsGet("p0a_running");   // 上次运行没有正常结束时留下的标记
            }

            rig = new CameraRig(); rig.Build();
            var lg = new GameObject("P0a_Sun");
            sun = lg.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.1f;
            sun.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            lg.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        static string CommandLineQuery()
        {
            var a = Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == "-p0a") return a[i + 1];
            return "";
        }

        void Start()
        {
            if (opt.RunIds.Count > 0) StartRun(opt.RunIds);
        }

        void StartRun(List<string> ids)
        {
            var list = new List<StressConfig>();
            foreach (var id in ids)
            {
                var c = TestMatrix.Find(id);
                if (c == null) continue;
                if (c.PcOnly && (mobile || !opt.IncludePcOnly)) { skipped.Add(c.Id); continue; }
                list.Add(c);
            }
            results.Clear(); exportInfo = "";
            StartCoroutine(RunAll(list));
        }

        IEnumerator RunAll(List<StressConfig> list)
        {
            for (int k = 0; k < list.Count; k++)
            {
                cfg = list[k];
                state = State.Loading;
                status = "Building " + cfg.Id + " (" + (k + 1) + "/" + list.Count + ")";
                WebBridge.LsSet("p0a_running", cfg.Id + " @" + sessionStamp);
                yield return null;

                float t0 = Time.realtimeSinceStartup;
                if (assets == null || assets.Variety != cfg.ModelVariety || assets.TextureSize != texSize)
                {
                    if (assets != null) assets.Dispose();
                    assets = new ProcAssets();
                    yield return assets.Build(cfg.ModelVariety, texSize, p => status = "Generating models " + Mathf.RoundToInt(p * 100f) + "%");
                }
                var world = World.Generate(cfg);
                sim = new UnitSim(cfg, world);
                skinned = new bool[sim.Count];
                for (int i = 0; i < sim.Count; i++)
                {
                    bool character = Conv.IsCharacter(sim.Kind[i]);
                    bool asSprite = cfg.Presentation == Presentation.HybridSprite && sim.Kind[i] != UnitKind.Player;
                    skinned[i] = character && cfg.Anim == AnimMode.Skinned && !asSprite;
                }
                skinnedUnits = new SkinnedUnits(); skinnedUnits.Build(sim, assets, skinned, shadows);
                draw = new InstancedDraw(); draw.Build(sim, assets, skinned, shadows);
                fog = new FogOverlay(); fog.Build(assets, cfg.MapSize);
                metrics = new Metrics();
                cur = new RunResult { Cfg = cfg, UnitsActual = sim.Count, PiecesActual = world.Pieces.Length };
                cur.BuildWorldMs = (Time.realtimeSinceStartup - t0) * 1000.0;
                lastSerial = sim.DestructionSerial; elapsed = 0f; measuring = false; runFinished = false;
                hudAccum = 0; hudFrames = 0;
                yield return null;

                state = State.Running;
                while (!runFinished) yield return null;

                state = State.Loading;
                status = "Finishing " + cfg.Id;
                metrics.Fill(cur); metrics.Dispose();
                cur.ProjectilesFired = sim.ProjectilesFired; cur.ProjectilesDropped = sim.ProjectilesDropped; cur.ProjPeak = sim.ProjPeak;
                cur.DestructionEvents = world.DestructionEvents; cur.Regenerations = world.Regenerations;
                results.Add(cur);
                skinnedUnits.Dispose(); fog.Dispose();
                sim = null; draw = null; skinnedUnits = null; fog = null;
                SavePartial();
                yield return Resources.UnloadUnusedAssets();
                GC.Collect();
                yield return null;
            }
            WebBridge.LsSet("p0a_running", "");
            Export();
            state = State.Done;
        }

        void Update()
        {
            if (state != State.Running || sim == null) return;
            float dt = Time.unscaledDeltaTime;

            sim.Step(dt);
            if (sim.DestructionSerial != lastSerial)
            {
                lastSerial = sim.DestructionSerial;
                draw.RebuildBuildings();
                if (measuring) cur.Stats.MarkEvent();
            }
            rig.Update(sim, cfg.Camera, dt);
            skinnedUnits.Update(sim, assets, rig.Cam.transform.position);
            draw.Draw(rig.Cam);
            fog.Update(sim, dt);

            elapsed += dt;
            if (elapsed >= opt.WarmupSec)
            {
                if (!measuring) { measuring = true; metrics.Begin(); cur.WarmupSec = elapsed; }
                else { cur.Stats.Add(dt * 1000f); metrics.Sample(); metrics.SampleVisible(skinnedUnits.VisibleCount); }
            }
            if (measuring && elapsed >= opt.WarmupSec + opt.DurationSec)
            {
                cur.MeasuredSec = elapsed - cur.WarmupSec;
                runFinished = true; state = State.Loading;
            }

            hudAccum += dt; hudFrames++; hudTimer -= dt;
            if (hudTimer <= 0f)
            {
                hudTimer = 0.5f;
                hudFps = hudAccum > 0 ? hudFrames / hudAccum : 0; hudAccum = 0; hudFrames = 0;
                hudText = cfg.Id + "  " + (measuring ? "measure " : "warmup ") + Mathf.FloorToInt(elapsed) + "/" + Mathf.CeilToInt(opt.WarmupSec + opt.DurationSec) + "s"
                    + "  fps " + hudFps.ToString("0.0") + "  units " + sim.Count + " (skinned " + skinnedUnits.Count + ", visible " + skinnedUnits.VisibleCount + ")"
                    + "  pieces " + sim.World.AliveCount + "  proj " + sim.ProjCount + "  inst " + draw.LastInstanceCount;
            }
        }

        // ---------- 输出 ----------
        string BuildJson()
        {
            var j = new JsonW();
            j.Obj();
            j.P("schema", "starstaker-p0a-1").P("session", sessionStamp).P("deviceTier", opt.DeviceTier);
            j.Obj("build").P("flavor", buildFlavor).P("unity", Application.unityVersion).P("platform", Application.platform.ToString())
                .P("version", Application.version).P("materials", assets != null ? assets.MaterialSource : "").End();
            j.Obj("device")
                .P("model", SystemInfo.deviceModel).P("os", SystemInfo.operatingSystem).P("cpu", SystemInfo.processorType)
                .P("cpuCount", (long)SystemInfo.processorCount).P("systemMemoryMB", (long)SystemInfo.systemMemorySize)
                .P("gpu", SystemInfo.graphicsDeviceName).P("gpuApi", SystemInfo.graphicsDeviceType.ToString()).P("gpuMemoryMB", (long)SystemInfo.graphicsMemorySize)
                .P("screen", Screen.width + "x" + Screen.height)
                .P("mobile", mobile).P("jobWorkers", (long)Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerCount)
                .P("userAgent", WebBridge.GetString(WebBridge.UserAgent))
                .P("crossOriginIsolated", WebBridge.Number(WebBridge.CrossOriginIsolated) > 0)
                .P("hardwareConcurrency", WebBridge.Number(WebBridge.HardwareConcurrency))
                .P("devicePixelRatio", WebBridge.Number(WebBridge.DevicePixelRatio))
                .P("deviceMemoryGB", WebBridge.Number(WebBridge.DeviceMemoryGb)).End();
            j.Obj("options").P("durationSec", (double)opt.DurationSec).P("warmupSec", (double)opt.WarmupSec)
                .P("textureSize", (long)texSize).P("shadows", shadows)
                .P("lodTrianglesHigh", (long)ProcAssets.TrianglesOf(0)).P("lodTrianglesMid", (long)ProcAssets.TrianglesOf(1)).P("lodTrianglesLow", (long)ProcAssets.TrianglesOf(2))
                .P("textureBytesUncompressed", assets != null ? assets.TextureBytes : -1L).End();
            j.Obj("web").P("startupMs", startupMs).P("transferBytesAtStart", transferBytesAtStart)
                .P("crashedPreviously", crashedPreviously).End();
            j.Arr("skipped"); foreach (var s in skipped) j.P(null, s); j.End(false);
            j.Arr("runs"); foreach (var r in results) r.Write(j); j.End(false);
            j.End();
            return j.ToString();
        }

        string BuildCsv()
        {
            var sb = new StringBuilder();
            sb.Append(RunResult.CsvHeader).Append('\n');
            foreach (var r in results) sb.Append(r.CsvRow()).Append('\n');
            return sb.ToString();
        }

        string FileBase()
        {
            string tier = string.IsNullOrEmpty(opt.DeviceTier) ? (mobile ? "mobile" : "pc") : opt.DeviceTier;
            return "p0a_" + buildFlavor + "_" + tier + "_" + sessionStamp;
        }

        /// <summary>每跑完一个配置就落一次盘：手机浏览器中途被系统杀掉时，已完成的数据不丢。</summary>
        void SavePartial()
        {
            try
            {
                string json = BuildJson();
                if (WebBridge.IsWeb) WebBridge.LsSet("p0a_partial", json);
                else WriteLocal(FileBase() + ".partial.json", json);
            }
            catch (Exception e) { Debug.LogWarning("[P0a] partial save failed: " + e.Message); }
        }

        void Export()
        {
            string json = BuildJson(), csv = BuildCsv(), name = FileBase();
            Debug.Log("[P0a] RESULT_JSON " + json);
            if (WebBridge.IsWeb)
            {
                WebBridge.LsSet("p0a_last", json);
                WebBridge.Download(name + ".json", json, "application/json");
                WebBridge.Download(name + ".csv", csv, "text/csv");
                exportInfo = "Downloaded " + name + ".json / .csv (also in localStorage 'p0a_last')";
            }
            else
            {
                exportInfo = "Saved " + WriteLocal(name + ".json", json);
                WriteLocal(name + ".csv", csv);
            }
            if (!string.IsNullOrEmpty(opt.PostUrl)) StartCoroutine(Post(opt.PostUrl, json));
        }

        static string WriteLocal(string file, string text)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return "";
#else
            string dir = System.IO.Path.Combine(Application.persistentDataPath, "p0a");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, file);
            System.IO.File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
#endif
        }

        IEnumerator Post(string url, string json)
        {
            // 相对地址（如 /p0a-result）自己拼成完整地址：引擎补全相对地址时可能丢掉端口号。
            if (url.StartsWith("/") && !string.IsNullOrEmpty(Application.absoluteURL))
            {
                try { url = new Uri(Application.absoluteURL).GetLeftPart(UriPartial.Authority) + url; }
                catch (Exception) { }
            }
            using (var req = UnityWebRequest.Put(url, Encoding.UTF8.GetBytes(json)))
            {
                req.method = "POST";
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
                exportInfo += req.result == UnityWebRequest.Result.Success ? "  | POST ok -> " + url : "  | POST failed (" + url + "): " + req.error;
            }
        }

        // ---------- 界面 ----------
        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 540f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;

            if (state == State.Running) { GUI.Label(new Rect(8, 4, w - 16, 44), hudText); return; }
            if (state == State.Loading) { GUI.Label(new Rect(8, 4, w - 16, 44), status); return; }

            GUILayout.BeginArea(new Rect(10, 10, Mathf.Min(520, w - 20), h - 20), GUI.skin.box);
            GUILayout.Label("StarStaker P0a client stress test   [" + buildFlavor + "]  " + (mobile ? "mobile" : "pc") + "  tex " + texSize + "  shadows " + (shadows ? "on" : "off"));
            if (!string.IsNullOrEmpty(crashedPreviously)) GUILayout.Label("! Previous session did not finish: " + crashedPreviously);
            if (state == State.Done)
            {
                GUILayout.Label(exportInfo);
                foreach (var r in results)
                    GUILayout.Label(r.Cfg.Id + ": " + Gate.Judge(r.Cfg, r.Stats, r.MeasuredSec) + "  p95 " + r.Stats.Percentile(95).ToString("0.0") + "ms  avg " + r.Stats.AvgFps.ToString("0.0") + "fps");
                if (GUILayout.Button("Download results again", GUILayout.Height(30))) Export();
            }
            quick = GUILayout.Toggle(quick, quick ? " Quick mode: 10s warmup + 60s per config" : " Full mode: 60s warmup + 600s per config");
            if (GUILayout.Button("Run FULL MATRIX", GUILayout.Height(34)))
            {
                ApplyQuick(); var ids = new List<string>(); foreach (var c in TestMatrix.All()) ids.Add(c.Id); StartRun(ids);
            }
            scroll = GUILayout.BeginScrollView(scroll);
            foreach (var c in TestMatrix.All())
            {
                if (GUILayout.Button(c.Id + "   units " + c.TotalUnits + "  pieces " + c.BuildingPieces + "  models " + c.ModelVariety, GUILayout.Height(26)))
                {
                    ApplyQuick(); StartRun(new List<string> { c.Id });
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void ApplyQuick()
        {
            if (quick) { opt.DurationSec = 60f; opt.WarmupSec = 10f; }
            else { opt.DurationSec = 600f; opt.WarmupSec = 60f; }
        }
    }
}
