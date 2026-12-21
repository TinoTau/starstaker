// WebSocket 的统一封装：网页端走浏览器的 WebSocket（jslib），编辑器和桌面版走 .NET 的 ClientWebSocket。
using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using StarStaker.Sim.Net;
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

        /// <summary>网页版：浏览器的 WebSocket 加不了请求头，bearer 不用——同一个站点的 cookie 浏览器自己带（登录，TPL-R174）。</summary>
        public void Connect(string url, string bearer = null) { P0cWs_Connect(url); }
        public State Status { get { return (State)P0cWs_State(); } }
        public void Send(byte[] data, int len) { P0cWs_Send(data, len); }
        public int Receive(byte[] buf) { int n = P0cWs_Recv(buf, buf.Length); if (n < 0) throw new ProtocolException("server message does not fit the " + buf.Length + "-byte receive buffer"); return n; }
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
        public int RtcReceive(byte[] buf) { int n = P0cRtc_Recv(buf, buf.Length); if (n < 0) throw new ProtocolException("server datagram does not fit the " + buf.Length + "-byte receive buffer"); return n; }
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
        // 每条连接各有一份收、发的队列和一个代号：断开一条马上连下一条（从堡垒外面进建筑的内部房间，ARC-R203）时，
        // 旧连接收尾的那段后台任务不能把新连接的状态改成“已关”，也不能把旧消息塞进新连接、把新消息从旧连接发出去（2026-12-13 Unity 里遇到）
        volatile ConcurrentQueue<byte[]> inbox = new ConcurrentQueue<byte[]>();
        volatile BlockingCollection<byte[]> outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        volatile int state = 3;
        volatile int generation;

        /// <summary>连上 url。bearer：登录的令牌（有的话放在请求头里，不写在地址里——地址会进服务器日志）。</summary>
        public void Connect(string url, string bearer = null)
        {
            Close();
            int gen = ++generation;
            var myIn = new ConcurrentQueue<byte[]>(); var myOut = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
            inbox = myIn; outbox = myOut;
            state = 0;
            cts = new CancellationTokenSource();
            ws = new ClientWebSocket();
            if (!string.IsNullOrEmpty(bearer)) ws.Options.SetRequestHeader("Authorization", "Bearer " + bearer);
            var token = cts.Token; var sock = ws;
            Task.Run(async () =>
            {
                try
                {
                    await sock.ConnectAsync(new Uri(url), token);
                    if (generation == gen) state = 1;
                    var send = Task.Run(async () =>
                    {
                        try
                        {
                            foreach (var m in myOut.GetConsumingEnumerable(token))
                                await sock.SendAsync(new ArraySegment<byte>(m), WebSocketMessageType.Binary, true, token);
                        }
                        catch (OperationCanceledException) { }  // Close() 取消了这条连接
                        catch (ObjectDisposedException) { }     // 同上：连接已被 Close() 释放
                        catch (WebSocketException) { }          // 对方断开：由 Status 变成 Closed 表达
                        catch (Exception e) { UnityEngine.Debug.LogException(e); } // 其余的是程序错误：写进日志
                    });
                    var buf = new byte[Proto.MaxMessage];
                    while (sock.State == WebSocketState.Open)
                    {
                        var r = await sock.ReceiveAsync(new ArraySegment<byte>(buf), token);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        if (!r.EndOfMessage) throw new ProtocolException("server message is longer than Proto.MaxMessage (" + buf.Length + " bytes)");
                        var copy = new byte[r.Count];
                        Buffer.BlockCopy(buf, 0, copy, 0, r.Count);
                        myIn.Enqueue(copy);
                    }
                }
                catch (OperationCanceledException) { }  // Close() 取消了这条连接
                catch (ObjectDisposedException) { }     // 同上：连接已被 Close() 释放
                catch (WebSocketException) { }          // 连不上或对方断开：由 Status 变成 Closed 表达，界面会显示
                catch (Exception e) { UnityEngine.Debug.LogException(e); } // 其余的是程序错误（包括不合协议的消息）：写进日志
                if (generation == gen) state = 3;   // 已经换成了下一条连接：不动它的状态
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
            if (m.Length > buf.Length) throw new ProtocolException("server message of " + m.Length + " bytes does not fit the " + buf.Length + "-byte receive buffer");
            Buffer.BlockCopy(m, 0, buf, 0, m.Length);
            return m.Length;
        }

        public void Close()
        {
            generation++;
            if (cts != null) { try { cts.Cancel(); } catch { } cts = null; }
            if (ws != null) { try { ws.Dispose(); } catch { } ws = null; }
            inbox = new ConcurrentQueue<byte[]>(); outbox = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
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
        public static readonly bool IsWeb = true;
        public static string Query { get { return P0cWeb_GetString(0) ?? ""; } }
        public static string Host { get { return P0cWeb_GetString(1) ?? ""; } }
        public static bool Https { get { return (P0cWeb_GetString(2) ?? "") == "https:"; } }
        public static void Download(string name, string text) { P0cWeb_Download(name, text); }
        public static bool IsMobile { get { return P0cWeb_IsMobile() != 0; } }
#else
        public static readonly bool IsWeb = false;
        public static string Query { get { return ""; } }
        public static string Host { get { return ""; } }
        public static bool Https { get { return false; } }
        public static void Download(string name, string text) { }
        public static bool IsMobile { get { return UnityEngine.Application.isMobilePlatform; } }
#endif
    }
}
