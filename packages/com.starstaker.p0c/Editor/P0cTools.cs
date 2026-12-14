// P0c 编辑器工具：一键初始化与一键构建。菜单：StarStaker/P0c/...
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace StarStaker.P0c.EditorTools
{
    public static class P0cTools
    {
        const string ResDir = "Assets/P0c/Resources/P0c";
        const string ScenePath = "Assets/P0c/P0c.unity";

        [MenuItem("StarStaker/2 Rebuild the game scene and materials (first time, or if the scene is missing)", false, 1)]
        public static void Setup()
        {
            Directory.CreateDirectory(ResDir);
            AssetDatabase.Refresh();
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            CreateMaterial("Lit", urp ? "Universal Render Pipeline/Lit" : "Standard", false);
            CreateMaterial("Unlit", urp ? "Universal Render Pipeline/Unlit" : "Unlit/Color", false);
            CreateMaterial("Fx", urp ? "Universal Render Pipeline/Unlit" : "Sprites/Default", true);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("P0cApp").AddComponent<P0cApp>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[P0c] Setup done. Start the server (see docs/design/prototype/P0c-NETCODE.md), open " + ScenePath + " and press Play.");
        }

        static void CreateMaterial(string name, string shader, bool transparent)
        {
            var sh = Shader.Find(shader);
            if (sh == null) { Debug.LogError("[P0c] shader not found: " + shader); return; }
            string path = ResDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            m.enableInstancing = true;
            if (transparent && m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            EditorUtility.SetDirty(m);
        }

        static void EnsureSetup()
        {
            if (!File.Exists(ScenePath) || !File.Exists(ResDir + "/Lit.mat")) Setup();
        }

        // 调参候选文件（tuning/pve-candidate.txt）：自动测试（tools/pve-autotest）与试玩用同一个文件。勾上之后，下次启动服务器时 PvE 房间套上它
        const string CandidatePref = "StarStaker.P0c.PveCandidate";
        const string CandidateMenu = "StarStaker/Tools/Use the tuning candidate file (tuning\u2215pve-candidate.txt) in PvE rooms";
        [MenuItem(CandidateMenu, false, 40)]
        public static void ToggleCandidate()
        {
            bool on = !EditorPrefs.GetBool(CandidatePref, false);
            EditorPrefs.SetBool(CandidatePref, on);
            Debug.Log(on ? "[StarStaker] the next server start applies tuning/pve-candidate.txt to PvE rooms" : "[StarStaker] the next server start ignores tuning/pve-candidate.txt");
        }
        [MenuItem(CandidateMenu, true)]
        public static bool ToggleCandidateCheck() { Menu.SetChecked(CandidateMenu, EditorPrefs.GetBool(CandidatePref, false)); return true; }

        /// <summary>
        /// 试玩只有这一个入口：启动（或重启）本机的游戏服务器，然后按 Play。一个服务器开所有玩法——八角笼、壳中斗、迷你星球、PvE、战术小队、双船——
        /// 玩法、地貌、文明等级、代打人数、测试情况都在游戏的进入界面里选，换玩法不用重启服务器。
        /// 以前这里还有“单独开某一种场地、某一种地貌的服务器”和一组“PvE 测试选项”菜单（2026-12-11 清掉）：它们能做的事进入界面都能做，留着只会让人不知道从哪里开始。
        /// </summary>
        [MenuItem("StarStaker/1 Start or restart the game server (then press Play)", false, 0)]
        public static void StartAllModes()
        {
            EnsureSetup();
            StartServer("octagon --rooms --test-data" + (EditorPrefs.GetBool(CandidatePref, false) ? " --tuning-file \"" + Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..")), "tuning", "pve-candidate.txt") + "\"" : ""));
        }

        static void StartServer(string arena)
        {
            // 先让正在运行的旧服务器退出（否则端口被占、文件被锁，新的编译不过）。旧版本没有这个接口时请手动关掉它的窗口
            try
            {
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://localhost:8080/shutdown");
                req.Proxy = null;      // 不走系统代理：2026-12-10 实测旧服务器没有退出（浏览器直接访问同一地址却能让它退出），新编译的文件被它锁住，客户端连上的还是旧协议
                req.Timeout = 3000;
                using (req.GetResponse()) { }
                System.Threading.Thread.Sleep(1200);
            }
            catch (System.Net.WebException e)
            {
                // 连不上是正常情况（本来就没有服务器在跑）；别的失败要说出来，否则旧服务器还在、新的起不来却没有任何提示
                if (e.Status != System.Net.WebExceptionStatus.ConnectFailure) Debug.LogWarning("[P0c] could not stop the old server (" + e.Status + "). If the client then reports an old protocol, close the old server window by hand.");
            }
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            string proj = Path.Combine(repo, "server", "StarStaker.Server");
            if (!Directory.Exists(proj)) { Debug.LogError("[P0c] server project not found: " + proj); return; }
            string www = Path.Combine(repo, "unity", "StarStaker", "Builds", "P0c-Web");
            string args = "/k dotnet run -c Release --project \"" + proj + "\" -- --results \"" + Path.Combine(repo, "results") + "\" --data \"" + Path.Combine(repo, "data") + "\""
                + (Directory.Exists(www) ? " --www \"" + www + "\"" : "") + " --arena " + arena;
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", args) { WorkingDirectory = repo, UseShellExecute = true };
            System.Diagnostics.Process.Start(psi);
            Debug.Log("[P0c] starting server in a new command window. Wait for the line 'StarStaker arena server' in that window, then press Play and pick a mode in the game.");
        }

        /// <summary>
        /// 测试用：把内置的载具（buggy、crawler、walker、skimmer、strider、warbuggy）存进“我的载具”（和编辑器里点 SAVE 同一个上传，身份是这台电脑上游戏用的那个），
        /// 这样 PvE 里车间的造车面板就能造它们（对局里只能造自己存过的，ARC-R248）。服务器要先开着（菜单 1）。
        /// </summary>
        [MenuItem("StarStaker/Tools/Save the built-in vehicles to my vehicle list (server must be running)", false, 42)]
        public static void SaveBuiltInVehicles()
        {
            string key = StarStaker.P0c.P0cApp.PlayerKey();
            using (var http = new System.Net.Http.HttpClient())
                foreach (var name in new[] { "buggy", "crawler", "walker", "skimmer", "strider", "warbuggy" })
                {
                    try
                    {
                        var body = new System.Net.Http.StringContent(StarStaker.Sim.Vehicles.Blueprint(name).ToText(), System.Text.Encoding.UTF8, "text/plain");
                        var res = http.PostAsync("http://localhost:8080/vehicles?player=" + key, body).Result;
                        Debug.Log("[P0c] save " + name + ": " + (int)res.StatusCode + " " + res.Content.ReadAsStringAsync().Result);
                    }
                    catch (Exception e) { Debug.LogError("[P0c] save " + name + " failed (is the server running?): " + e.Message); return; }
                }
        }

        /// <summary>服务器起不来时用：把构建输出写到 results/server-build.log。</summary>
        [MenuItem("StarStaker/Tools/Diagnose the server build (writes results\u2215server-build.log)", false, 41)]
        public static void DiagnoseServer()
        {
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            string proj = Path.Combine(repo, "server", "StarStaker.Server");
            Directory.CreateDirectory(Path.Combine(repo, "results"));
            string log = Path.Combine(repo, "results", "server-build.log");
            string args = "/c (dotnet --info & dotnet build -c Release \"" + proj + "\") > \"" + log + "\" 2>&1";
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", args) { WorkingDirectory = repo, UseShellExecute = true };
            System.Diagnostics.Process.Start(psi);
            Debug.Log("[P0c] writing " + log);
        }

        /// <summary>P1 产区尺寸测试场：单机，不需要服务器。第一次会新建场景，之后直接打开。</summary>
        [MenuItem("StarStaker/Other scenes (no server needed)/Zone size test", false, 60)]
        public static void ZoneTest()
        {
            const string dir = "Assets/P1", path = "Assets/P1/ZoneTest.unity";
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(path)) { EditorSceneManager.OpenScene(path); return; }
            EnsureSetup();
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("ZoneTestApp").AddComponent<ZoneTestApp>();
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log("[P1] zone size test scene created: " + path + ". Press Play.");
        }

        /// <summary>P1h 工坊试验场：搭建、八象限受损、蓝图、试验机器人。单机，不需要服务器。</summary>
        [MenuItem("StarStaker/Other scenes (no server needed)/Workshop", false, 60)]
        public static void Workshop()
        {
            const string dir = "Assets/P1", path = "Assets/P1/Workshop.unity";
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(path)) { EditorSceneManager.OpenScene(path); return; }
            EnsureSetup();
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("WorkshopApp").AddComponent<WorkshopApp>();
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log("[P1] workshop scene created: " + path + ". Press Play.");
        }

        /// <summary>P1i 星系、轨道与宇宙航行；从轨道降落会进入产区测试场。单机，不需要服务器。</summary>
        [MenuItem("StarStaker/Other scenes (no server needed)/Star system", false, 60)]
        public static void StarSystem()
        {
            const string dir = "Assets/P1", path = "Assets/P1/StarSystem.unity";
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(path)) { EditorSceneManager.OpenScene(path); return; }
            EnsureSetup();
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("StarSystemApp").AddComponent<StarSystemApp>();
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log("[P1] star system scene created: " + path + ". Press Play.");
        }

        /// <summary>P1j 休闲街：六个娱乐场所的小游戏与工作人员。单机，不需要服务器。</summary>
        [MenuItem("StarStaker/Other scenes (no server needed)/Leisure street", false, 60)]
        public static void Leisure()
        {
            const string dir = "Assets/P1", path = "Assets/P1/Leisure.unity";
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (File.Exists(path)) { EditorSceneManager.OpenScene(path); return; }
            EnsureSetup();
            Directory.CreateDirectory(dir);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("LeisureApp").AddComponent<LeisureApp>();
            EditorSceneManager.SaveScene(scene, path);
            Debug.Log("[P1] leisure street scene created: " + path + ". Press Play.");
        }

        [MenuItem("StarStaker/Build/Web", false, 20)]
        public static void BuildWeb()
        {
            EnsureSetup();
            PlayerSettings.WebGL.threadsSupport = false; // 单线程：http 下手机也能打开
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
            Build(BuildTargetGroup.WebGL, BuildTarget.WebGL, "Builds/P0c-Web");
        }

        [MenuItem("StarStaker/Build/Windows", false, 21)]
        public static void BuildWindows()
        {
            EnsureSetup();
            Build(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64, "Builds/P0c-Win/StarStakerArena.exe");
        }

        static void Build(BuildTargetGroup group, BuildTarget target, string path)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
                throw new Exception("[P0c] cannot switch to build target " + target + ": install the module in Unity Hub.");
            var opts = new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = path, target = target, targetGroup = group, options = BuildOptions.None };
            var report = BuildPipeline.BuildPlayer(opts);
            var sum = report.summary;
            string msg = "[P0c] build " + target + " -> " + path + ": " + sum.result + ", " + (sum.totalSize / 1048576.0).ToString("0.0") + " MB, " + sum.totalTime;
            if (sum.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) Debug.Log(msg);
            else throw new Exception(msg);
        }
    }
}
