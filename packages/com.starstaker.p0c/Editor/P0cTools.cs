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

        [MenuItem("StarStaker/P0c/1 Setup (materials + scene)")]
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

        /// <summary>在一个命令行窗口里启动本机的八角笼服务器（需要 .NET 8 SDK）。关掉那个窗口即停止。</summary>
        [MenuItem("StarStaker/P0c/0 Start or restart local server (port 8080)")]
        public static void StartServer() { StartServer("octagon"); }

        /// <summary>壳中斗：圆筒内壁场地（ARN-01）。</summary>
        [MenuItem("StarStaker/P0c/0b Start or restart local server: shell arena")]
        public static void StartShellServer() { StartServer("shell"); }

        /// <summary>迷你星球：站在小星球的表面上（ARN-01、ARN-38）。</summary>
        [MenuItem("StarStaker/P0c/0c Start or restart local server: mini planet")]
        public static void StartPlanetServer() { StartServer("planet"); }

        // ---- 主动 PvE 对局（pve-zone）：先在“PvE civilisation level”里选文明等级（记在编辑器偏好里，默认 1），再选一种地貌启动服务器；然后按 Play，在客户端里 JOIN ----
        const string CivPref = "StarStaker.P0c.PveCiv";
        static int PveCiv { get { return EditorPrefs.GetInt(CivPref, 1); } }
        static void SetCiv(int level) { EditorPrefs.SetInt(CivPref, level); Debug.Log("[P0c] PvE civilisation level for the next server start: " + level); }
        [MenuItem("StarStaker/P0c/PvE/civilisation level 1 (melee, scattered)")] public static void Civ1() { SetCiv(1); }
        [MenuItem("StarStaker/P0c/PvE/civilisation level 2 (adds shooters)")] public static void Civ2() { SetCiv(2); }
        [MenuItem("StarStaker/P0c/PvE/civilisation level 3 (squads from one side)")] public static void Civ3() { SetCiv(3); }
        [MenuItem("StarStaker/P0c/PvE/civilisation level 4 (targets the weakest octant)")] public static void Civ4() { SetCiv(4); }
        [MenuItem("StarStaker/P0c/PvE/civilisation level 5 (elite trios, air and ground together)")] public static void Civ5() { SetCiv(5); }
        [MenuItem("StarStaker/P0c/PvE/Start or restart local PvE server: plain (hurricane)")] public static void StartPvePlain() { StartPve("plain"); }
        [MenuItem("StarStaker/P0c/PvE/Start or restart local PvE server: desert (sandworm)")] public static void StartPveDesert() { StartPve("desert"); }
        [MenuItem("StarStaker/P0c/PvE/Start or restart local PvE server: canyon (rainstorm)")] public static void StartPveCanyon() { StartPve("canyon"); }
        [MenuItem("StarStaker/P0c/PvE/Start or restart local PvE server: archipelago (tides)")] public static void StartPveArchipelago() { StartPve("archipelago"); }
        [MenuItem("StarStaker/P0c/PvE/Start or restart local PvE server: ruins (roof break)")] public static void StartPveRuins() { StartPve("ruins"); }
        // ---- 测试用的对局选项（记在编辑器偏好里，下一次启动服务器时生效）：造出指定的情况，不必打完整局去等 ----
        const string CasePref = "StarStaker.P0c.PveCase", MatesPref = "StarStaker.P0c.PveMates";
        static void SetCase(string label, string sets) { EditorPrefs.SetString(CasePref, sets); Debug.Log("[P0c] PvE test case for the next server start: " + label + (sets.Length > 0 ? "  (" + sets + ")" : "")); }
        static void SetMates(int n) { EditorPrefs.SetInt(MatesPref, n); Debug.Log("[P0c] bot teammates for the next PvE server start: " + n); }
        [MenuItem("StarStaker/P0c/PvE test options/case: normal match (15 min)")] public static void CaseNormal() { SetCase(StarStaker.P0c.PveTestCases.Names[0], StarStaker.P0c.PveTestCases.Sets[0]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: chief at once, 70 m from the fortress")] public static void CaseChief() { SetCase(StarStaker.P0c.PveTestCases.Names[1], StarStaker.P0c.PveTestCases.Sets[1]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: chief alone (no other monsters)")] public static void CaseChiefAlone() { SetCase(StarStaker.P0c.PveTestCases.Names[2], StarStaker.P0c.PveTestCases.Sets[2]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: an elite every 30 s, 70 m from the fortress")] public static void CaseElites() { SetCase(StarStaker.P0c.PveTestCases.Names[3], StarStaker.P0c.PveTestCases.Sets[3]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: landform event within 20 s")] public static void CaseEvent() { SetCase(StarStaker.P0c.PveTestCases.Names[4], StarStaker.P0c.PveTestCases.Sets[4]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: no monsters (walk the map, events still run)")] public static void CaseEmpty() { SetCase(StarStaker.P0c.PveTestCases.Names[5], StarStaker.P0c.PveTestCases.Sets[5]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: heavy swarm from the start")] public static void CaseSwarm() { SetCase(StarStaker.P0c.PveTestCases.Names[6], StarStaker.P0c.PveTestCases.Sets[6]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: fortress 10 times tougher")] public static void CaseTough() { SetCase(StarStaker.P0c.PveTestCases.Names[7], StarStaker.P0c.PveTestCases.Sets[7]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: fortress falls fast (a tenth)")] public static void CaseWeak() { SetCase(StarStaker.P0c.PveTestCases.Names[8], StarStaker.P0c.PveTestCases.Sets[8]); }
        [MenuItem("StarStaker/P0c/PvE test options/case: short match (3 min, chief in the last minute)")] public static void CaseShort() { SetCase(StarStaker.P0c.PveTestCases.Names[9], StarStaker.P0c.PveTestCases.Sets[9]); }
        [MenuItem("StarStaker/P0c/PvE test options/bot teammates: 0")] public static void Mates0() { SetMates(0); }
        [MenuItem("StarStaker/P0c/PvE test options/bot teammates: 1")] public static void Mates1() { SetMates(1); }
        [MenuItem("StarStaker/P0c/PvE test options/bot teammates: 3")] public static void Mates3() { SetMates(3); }
        // 调参候选文件（tuning/pve-candidate.txt）：自动测试（tools/pve-autotest）与试玩用同一个文件。打开后，下次启动 PvE 服务器时套上它
        const string CandidatePref = "StarStaker.P0c.PveCandidate";
        [MenuItem("StarStaker/P0c/PvE test options/tuning candidate file: use")] public static void CandidateOn() { EditorPrefs.SetBool(CandidatePref, true); Debug.Log("[P0c] the next PvE server start applies tuning/pve-candidate.txt"); }
        [MenuItem("StarStaker/P0c/PvE test options/tuning candidate file: ignore")] public static void CandidateOff() { EditorPrefs.SetBool(CandidatePref, false); Debug.Log("[P0c] the next PvE server start ignores tuning/pve-candidate.txt"); }
        /// <summary>一个服务器开所有玩法：客户端菜单里选八角笼、壳中斗、迷你星球或 PvE（地貌、文明等级、测试情况都在客户端选），换玩法不用重启。</summary>
        [MenuItem("StarStaker/P0c/00 Start test server (all modes, pick in the client)")]
        public static void StartAllModes()
        {
            StartServer("octagon --rooms" + (EditorPrefs.GetBool(CandidatePref, false) ? " --tuning-file \"" + Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..")), "tuning", "pve-candidate.txt") + "\"" : ""));
        }

        static void StartPve(string landform)
        {
            string sets = EditorPrefs.GetBool(CandidatePref, false) ? " --tuning-file \"" + Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..")), "tuning", "pve-candidate.txt") + "\"" : "";
            foreach (string s in EditorPrefs.GetString(CasePref, "").Split(' ')) if (s.Length > 0) sets += " --set " + s;
            StartServer("pve-zone --landform " + landform + " --civ " + PveCiv + " --bots " + EditorPrefs.GetInt(MatesPref, 0) + sets);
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
            Debug.Log("[P0c] starting server in a new command window. Wait for the line 'StarStaker arena server', then press Play.");
        }

        /// <summary>服务器起不来时用：把构建输出写到 results/server-build.log。</summary>
        [MenuItem("StarStaker/P0c/9 Diagnose server build (writes results/server-build.log)")]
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
        [MenuItem("StarStaker/P1/Zone size test (open scene)")]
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
        [MenuItem("StarStaker/P1/Workshop (open scene)")]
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
        [MenuItem("StarStaker/P1/Star system (open scene)")]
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
        [MenuItem("StarStaker/P1/Leisure street (open scene)")]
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

        [MenuItem("StarStaker/P0c/2 Build Web")]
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

        [MenuItem("StarStaker/P0c/3 Build Windows")]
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
