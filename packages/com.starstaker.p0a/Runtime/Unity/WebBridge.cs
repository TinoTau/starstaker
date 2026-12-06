// 浏览器桥的 C# 端。非 Web 平台和编辑器内全部为空实现。
using System.Runtime.InteropServices;

namespace StarStaker.P0a
{
    public static class WebBridge
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        public static readonly bool IsWeb = true;
        [DllImport("__Internal")] static extern string P0aWeb_GetString(int kind);
        [DllImport("__Internal")] static extern string P0aWeb_LsGet(string key);
        [DllImport("__Internal")] static extern void P0aWeb_LsSet(string key, string value);
        [DllImport("__Internal")] static extern void P0aWeb_Download(string name, string text, string mime);
        [DllImport("__Internal")] static extern double P0aWeb_Number(int kind);
        public static string GetString(int kind) { return P0aWeb_GetString(kind) ?? ""; }
        public static string LsGet(string key) { return P0aWeb_LsGet(key) ?? ""; }
        public static void LsSet(string key, string value) { P0aWeb_LsSet(key, value ?? ""); }
        public static void Download(string name, string text, string mime) { P0aWeb_Download(name, text, mime); }
        public static double Number(int kind) { return P0aWeb_Number(kind); }
#else
        public static readonly bool IsWeb = false;
        public static string GetString(int kind) { return ""; }
        public static string LsGet(string key) { return ""; }
        public static void LsSet(string key, string value) { }
        public static void Download(string name, string text, string mime) { }
        public static double Number(int kind) { return -1; }
#endif
        public const int QueryString = 0, UserAgent = 1;
        public const int WasmHeap = 0, JsHeap = 1, TransferBytes = 2, Now = 3, CrossOriginIsolated = 4,
            HardwareConcurrency = 5, DevicePixelRatio = 6, DeviceMemoryGb = 7, MobileUa = 8;
    }
}
