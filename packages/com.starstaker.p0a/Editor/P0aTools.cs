// P0a 编辑器工具（T-P0a-01）：一键初始化与一键构建。
// 菜单：StarStaker/P0a/...；命令行：-executeMethod StarStaker.P0a.EditorTools.P0aTools.BuildAllCI
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace StarStaker.P0a.EditorTools
{
    public static class P0aTools
    {
        const string Dir = "Assets/P0a";
        const string ResDir = "Assets/P0a/Resources/P0a";
        const string ScenePath = "Assets/P0a/P0a.unity";
        const string BuildInfoPath = ResDir + "/buildinfo.txt";

        // ---------- 初始化 ----------
        [MenuItem("StarStaker/Old performance test (P0a)/1 Setup (materials + scene)", false, 80)]
        public static void Setup()
        {
            Directory.CreateDirectory(ResDir);
            AssetDatabase.Refresh();

            bool urp = GraphicsSettings.currentRenderPipeline != null;
            CreateMaterial("Lit", urp ? new[] { "Universal Render Pipeline/Lit" } : new[] { "Standard" }, false);
            CreateMaterial("Unlit", urp ? new[] { "Universal Render Pipeline/Unlit" } : new[] { "Unlit/Color" }, false);
            CreateMaterial("Fx", urp ? new[] { "Universal Render Pipeline/Unlit" } : new[] { "Sprites/Default" }, true);
            WriteBuildInfo("editor");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("P0aApp").AddComponent<P0aApp>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.enableFrameTimingStats = true;   // GPU/CPU 帧时间
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
            Debug.Log("[P0a] Setup 完成（" + (urp ? "URP" : "内置管线") + "）。打开 " + ScenePath + " 点 Play 即可在编辑器内试跑。");
        }

        static void CreateMaterial(string name, string[] shaders, bool transparent)
        {
            Shader sh = null;
            foreach (var s in shaders) { sh = Shader.Find(s); if (sh != null) break; }
            if (sh == null) { Debug.LogError("[P0a] 找不到着色器：" + string.Join(" / ", shaders)); return; }
            string path = ResDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            m.enableInstancing = true;
            if (transparent && m.HasProperty("_Surface"))
            {
                // URP 透明材质设置
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.2f);
            EditorUtility.SetDirty(m);
        }

        static void WriteBuildInfo(string flavor)
        {
            Directory.CreateDirectory(ResDir);
            File.WriteAllText(BuildInfoPath, flavor);
            AssetDatabase.ImportAsset(BuildInfoPath);
        }

        static void EnsureSetup()
        {
            if (!File.Exists(ScenePath) || !File.Exists(ResDir + "/Lit.mat")) Setup();
        }

        // ---------- 构建 ----------
        [MenuItem("StarStaker/Old performance test (P0a)/2 Build Web (multithreaded)", false, 80)]
        public static void BuildWebMT() { BuildWeb(true); }

        [MenuItem("StarStaker/Old performance test (P0a)/3 Build Web (single thread)", false, 80)]
        public static void BuildWebST() { BuildWeb(false); }

        [MenuItem("StarStaker/Old performance test (P0a)/4 Build Windows", false, 80)]
        public static void BuildWindows()
        {
            EnsureSetup();
            WriteBuildInfo("win");
            Build(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64, "Builds/P0a-Win/StarStakerP0a.exe");
        }

        static void BuildWeb(bool threads)
        {
            EnsureSetup();
            WriteBuildInfo(threads ? "web-mt" : "web-st");
            // 多线程构建需要服务器发送 COOP/COEP 响应头（tools/serve.mjs 已处理），否则浏览器不提供 SharedArrayBuffer。
            PlayerSettings.WebGL.threadsSupport = threads;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;   // 不要求服务器配置 Content-Encoding
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.None;
            Build(BuildTargetGroup.WebGL, BuildTarget.WebGL, threads ? "Builds/P0a-Web-MT" : "Builds/P0a-Web-ST");
        }

        static void Build(BuildTargetGroup group, BuildTarget target, string path)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
                throw new Exception("[P0a] 无法切换到构建目标 " + target + "：请在 Unity Hub 给该编辑器版本安装对应的构建模块。");
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = path,
                target = target,
                targetGroup = group,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(opts);
            var sum = report.summary;
            string msg = "[P0a] 构建 " + target + " → " + path + "：" + sum.result + "，大小 " + (sum.totalSize / 1048576.0).ToString("0.0") + " MB，耗时 " + sum.totalTime;
            if (sum.result == UnityEditor.Build.Reporting.BuildResult.Succeeded) Debug.Log(msg);
            else throw new Exception(msg);
        }

        /// <summary>命令行一键构建三种产物。见 tools/build.ps1。</summary>
        public static void BuildAllCI()
        {
            BuildWindows();
            BuildWebST();
            BuildWebMT();
        }
    }
}
