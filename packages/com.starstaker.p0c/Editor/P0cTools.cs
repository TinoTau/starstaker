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

        static void StartServer(string arena)
        {
            // 先让正在运行的旧服务器退出（否则端口被占、文件被锁，新的编译不过）。旧版本没有这个接口时请手动关掉它的窗口
            try
            {
                var req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://localhost:8080/shutdown");
                req.Timeout = 800;
                using (req.GetResponse()) { }
                System.Threading.Thread.Sleep(700);
            }
            catch { }
            string repo = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".."));
            string proj = Path.Combine(repo, "server", "StarStaker.Server");
            if (!Directory.Exists(proj)) { Debug.LogError("[P0c] server project not found: " + proj); return; }
            string www = Path.Combine(repo, "unity", "StarStaker", "Builds", "P0c-Web");
            string args = "/k dotnet run -c Release --project \"" + proj + "\" -- --results \"" + Path.Combine(repo, "results") + "\""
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
