// WebSocket 的统一封装：网页端走浏览器的 WebSocket（jslib），编辑器和桌面版走 .NET 的 ClientWebSocket。
using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
#if !UNITY_WEBGL || UNITY_EDITOR
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
#endif

namespace StarStaker.P0c
{
    public sealed class NetSocket
    {
        public enum State { Connecting = 0, Open = 1, Closed = 3 }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void P0cWs_Connect(string url);
        [DllImport("__Internal")] static extern int P0cWs_State();
        [DllImport("__Internal")] static extern int P0cWs_Send(byte[] data, int len);
        [DllImport("__Internal")] static extern int P0cWs_Recv(byte[] buf, int max);
        [DllImport("__Internal")] static extern void P0cWs_Close();

        public void Connect(string url) { P0cWs_Connect(url); }
        public State Status { get { return (State)P0cWs_State(); } }
        public void Send(byte[] data, int len) { P0cWs_Send(data, len); }
        public int Receive(byte[] buf) { int n = P0cWs_Recv(buf, buf.Length); return n < 0 ? 0 : n; }
        public void Close() { P0cWs_Close(); P0cRtc_Close(); }

        // ---- 不可靠通道（WebRTC 数据通道）----
        [DllImport("__Internal")] static extern void P0cRtc_Start();
        [DllImport("__Internal")] static extern int P0cRtc_State();
        [DllImport("__Internal")] static extern int P0cRtc_GetOffer(byte[] buf, int max);
        [DllImport("__Internal")] static extern void P0cRtc_SetAnswer(string sdp);
        [DllImport("__Internal")] static extern int P0cRtc_Send(byte[] data, int len);
        [DllImport("__Internal")] static extern int P0cRtc_Recv(byte[] buf, int max);
        [DllImport("__Internal")] static extern void P0cRtc_Close();
        public const bool RtcSupported = true;
        /// <summary>0 未开始 1 准备中 2 offer 就绪 3 已打开 4 失败或关闭</summary>
        public int RtcState { get { return P0cRtc_State(); } }
        public void RtcStart() { P0cRtc_Start(); }
        public int RtcGetOffer(byte[] buf) { return P0cRtc_GetOffer(buf, buf.Length); }
        public void RtcSetAnswer(string sdp) { P0cRtc_SetAnswer(sdp); }
        public void RtcSend(byte[] data, int len) { P0cRtc_Send(data, len); }
        public int RtcReceive(byte[] buf) { int n = P0cRtc_Recv(buf, buf.Length); return n < 0 ? 0 : n; }
        public void RtcClose() { P0cRtc_Close(); }
#else
        // 编辑器和桌面版没有接不可靠通道，只走 WebSocket
        public const bool RtcSupported = false;
        public int RtcState { get { return 0; } }
        public void RtcStart() { }
        public int RtcGetOffer(byte[] buf) { return 0; }
        public void RtcSetAnswer(string sdp) { }
        public void RtcSend(byte[] data, int len) { }
        public int RtcReceive(byte[] buf) { return 0; }
        public void RtcClose() { }

        ClientWebSocket ws;
        CancellationTokenSource cts;
        readonly ConcurrentQueue<byte[]> inbox = new ConcurrentQueue<byte[]>();
        readonly BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        volatile int state = 3;

        public void Connect(string url)
        {
            Close();
            state = 0;
            cts = new CancellationTokenSource();
            ws = new ClientWebSocket();
            var token = cts.Token; var sock = ws;
            Task.Run(async () =>
            {
                try
                {
                    await sock.ConnectAsync(new Uri(url), token);
                    state = 1;
                    var send = Task.Run(async () =>
                    {
                        try
                        {
                            foreach (var m in outbox.GetConsumingEnumerable(token))
                                await sock.SendAsync(new ArraySegment<byte>(m), WebSocketMessageType.Binary, true, token);
                        }
                        catch { }
                    });
                    var buf = new byte[65536];
                    while (sock.State == WebSocketState.Open)
                    {
                        var r = await sock.ReceiveAsync(new ArraySegment<byte>(buf), token);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        if (!r.EndOfMessage) continue;
                        var copy = new byte[r.Count];
                        Buffer.BlockCopy(buf, 0, copy, 0, r.Count);
                        inbox.Enqueue(copy);
                    }
                }
                catch { }
                state = 3;
            });
        }

        public State Status { get { return (State)state; } }

        public void Send(byte[] data, int len)
        {
            if (state != 1) return;
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            outbox.Add(copy);
        }

        public int Receive(byte[] buf)
        {
            byte[] m;
            if (!inbox.TryDequeue(out m)) return 0;
            int n = Math.Min(m.Length, buf.Length);
            Buffer.BlockCopy(m, 0, buf, 0, n);
            return n;
        }

        public void Close()
        {
            if (cts != null) { try { cts.Cancel(); } catch { } cts = null; }
            if (ws != null) { try { ws.Dispose(); } catch { } ws = null; }
            state = 3;
        }
#endif
    }

    public static class WebEnv
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern string P0cWeb_GetString(int kind);
        [DllImport("__Internal")] static extern void P0cWeb_Download(string name, string text);
        [DllImport("__Internal")] static extern int P0cWeb_IsMobile();
        public const bool IsWeb = true;
        public static string Query { get { return P0cWeb_GetString(0) ?? ""; } }
        public static string Host { get { return P0cWeb_GetString(1) ?? ""; } }
        public static bool Https { get { return (P0cWeb_GetString(2) ?? "") == "https:"; } }
        public static void Download(string name, string text) { P0cWeb_Download(name, text); }
        public static bool IsMobile { get { return P0cWeb_IsMobile() != 0; } }
#else
        public const bool IsWeb = false;
        public static string Query { get { return ""; } }
        public static string Host { get { return ""; } }
        public static bool Https { get { return false; } }
        public static void Download(string name, string text) { }
        public static bool IsMobile { get { return UnityEngine.Application.isMobilePlatform; } }
#endif
    }
}
