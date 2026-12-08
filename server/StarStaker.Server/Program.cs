// 八角笼服务器（P0c）。一个进程一个八角笼实例：
//   /ws           对局的 WebSocket
//   /status       运行状态（JSON）
//   /p0c-result   客户端上传测量结果（POST），存到 results/
//   其余路径      托管网页构建（带跨域隔离响应头，支持 Unity 的 .br/.gz 压缩文件）
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using SIPSorcery.Net;

static class Program
{
    sealed class WsOutbox : IUnreliableOutbox
    {
        public volatile RTCDataChannel Dc;
        public bool UnreliableReady { get { var d = Dc; return d != null && d.readyState == RTCDataChannelState.open; } }
        public void SendUnreliable(byte[] data, int len)
        {
            var d = Dc;
            if (d == null) return;
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            try { d.send(copy); } catch { }
        }

        public readonly BlockingCollection<byte[]> Queue = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        public void Send(byte[] data, int len)
        {
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            if (Queue.Count < 2048) Queue.Add(copy); // 客户端收不动时不无限堆积
        }
    }

    static readonly object gate = new object();
    static ArenaHost host;
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static double tickMsSum, tickMsMax; static long tickCount;
    static double Now { get { return clock.Elapsed.TotalMilliseconds; } }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        bool botsGiven = false; int port = 8080, bots = 7; float lagComp = -1f /* 小于 0：用规则集的默认值 */, roundSec = -1; int roundsPerTerrain = -1;
        string www = null, results = "results", arena = "octagon";
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i], v = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "--port") { port = int.Parse(v); i++; }
            else if (a == "--bots") { bots = int.Parse(v); botsGiven = true; i++; }
            else if (a == "--lagcomp") { lagComp = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--round") { roundSec = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--rounds-per-terrain") { roundsPerTerrain = int.Parse(v); i++; }
            else if (a == "--www") { www = v; i++; }
            else if (a == "--arena") { arena = v; i++; } // octagon（默认）、shell（壳中斗：球壳）、planet（迷你星球）、cylinder（最初的圆筒原型）
            else if (a == "--results") { results = v; i++; }
            else if (a == "--help" || a == "-h")
            {
                Console.WriteLine("StarStaker.Server [--port 8080] [--bots 7] [--www <网页构建目录>] [--lagcomp 300]");
                Console.WriteLine("                  [--round 180] [--rounds-per-terrain 10] [--results results]");
                Console.WriteLine("  --bots   陪练机器人数量（0-8）。有玩家进来时自动让出席位。");
                Console.WriteLine("  --round  回合秒数。测试地形轮换时可以调短，例如 --round 20 --rounds-per-terrain 2");
                return 0;
            }
        }

        var rules = arena == "shell" ? MatchRuleSet.SphereArena() : arena == "planet" ? MatchRuleSet.PlanetArena() : arena == "cylinder" ? MatchRuleSet.ShellArena() : MatchRuleSet.PublicArena();
        // 没有指定机器人数量时：把所有队伍填满，留一个位置给玩家
        if (!botsGiven) { int slots = 0; for (int f = 0; f < rules.Factions.Length; f++) slots += rules.Factions[f].Players; bots = slots - 1; }
        if (lagComp >= 0f) rules.LagCompMaxMs = lagComp;
        if (roundSec > 0) rules.RoundSec = roundSec;
        if (roundsPerTerrain > 0) rules.RoundsPerTerrain = roundsPerTerrain;
        host = new ArenaHost(rules, Math.Max(0, Math.Min(15, bots)));

        var loop = new Thread(GameLoop) { IsBackground = true, Name = "arena" };
        loop.Start();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseUrls("http://0.0.0.0:" + port);
        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

        string wwwRoot = www != null ? Path.GetFullPath(www) : null;
        string resultsDir = Path.GetFullPath(results);

        app.Run(async ctx =>
        {
            string path = ctx.Request.Path.Value ?? "/";
            if (path == "/ws")
            {
                if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
                using (var ws = await ctx.WebSockets.AcceptWebSocketAsync()) await Serve(ws);
                return;
            }
            if (path == "/shutdown")
            {
                // 只接受本机请求：Unity 菜单重启服务器时用它让旧进程退出
                var ip = ctx.Connection.RemoteIpAddress;
                if (ip == null || !System.Net.IPAddress.IsLoopback(ip)) { ctx.Response.StatusCode = 403; return; }
                await ctx.Response.WriteAsync("bye");
                Console.WriteLine("shutdown requested");
                _ = Task.Run(async () => { await Task.Delay(200); Environment.Exit(0); });
                return;
            }
            if (path == "/status")
            {
                ctx.Response.ContentType = "application/json";
                string json;
                lock (gate)
                {
                    json = "{\"tick\":" + host.Sim.Tick + ",\"sessions\":" + host.SessionCount + ",\"players\":" + host.Sim.AliveCount()
                        + ",\"round\":" + host.Sim.RoundIndex + ",\"terrain\":\"" + host.Rules.TerrainTemplates[host.Sim.TerrainIndex] + "\""
                        + ",\"tickMsAvg\":" + (tickCount > 0 ? tickMsSum / tickCount : 0).ToString("0.###", CultureInfo.InvariantCulture)
                        + ",\"tickMsMax\":" + tickMsMax.ToString("0.###", CultureInfo.InvariantCulture)
                        + ",\"protocol\":" + Proto.Version + ",\"dataChannels\":" + openChannels + ",\"badMessages\":" + host.BadMessages
                        + ",\"lagCompMaxMs\":" + host.Rules.LagCompMaxMs.ToString(CultureInfo.InvariantCulture) + "}";
                }
                await ctx.Response.WriteAsync(json);
                return;
            }
            if (path == "/p0c-result" && ctx.Request.Method == "POST")
            {
                using (var ms = new MemoryStream())
                {
                    await ctx.Request.Body.CopyToAsync(ms);
                    if (ms.Length > 4 * 1024 * 1024) { ctx.Response.StatusCode = 413; return; }
                    Directory.CreateDirectory(resultsDir);
                    string name = "p0c_client_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json";
                    await File.WriteAllBytesAsync(Path.Combine(resultsDir, name), ms.ToArray());
                    Console.WriteLine("saved result: " + name);
                    await ctx.Response.WriteAsync("ok " + name);
                }
                return;
            }
            await ServeFile(ctx, wwwRoot, path);
        });

        Console.WriteLine("StarStaker arena server");
        Console.WriteLine("  ws://localhost:" + port + "/ws    status: http://localhost:" + port + "/status");
        Console.WriteLine("  arena " + rules.Name + "  |  bots " + host.WantedBots + "  |  " + "rewind cap " + rules.LagCompMaxMs + " ms  |  protocol v" + StarStaker.Sim.Net.Proto.Version + "  |  round " + rules.RoundSec + " s  |  terrain every " + rules.RoundsPerTerrain + " rounds");
        Console.WriteLine(wwwRoot != null ? "  web build: " + wwwRoot + "  ->  http://localhost:" + port + "/" : "  no --www given: only the game socket is served");
        app.Run();
        return 0;
    }

    static int badSeen;

    static void GameLoop()
    {
        double dt = 1000.0 / host.Rules.TickHz;
        double next = Now + dt;
        while (true)
        {
            double now = Now;
            if (now >= next)
            {
                long t0 = Stopwatch.GetTimestamp();
                lock (gate)
                {
                    host.Tick(now);
                    if (host.BadMessages != badSeen) { badSeen = host.BadMessages; Console.WriteLine("bad client message #" + badSeen + ": " + host.LastBadMessage); }
                }
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                tickMsSum += ms; tickCount++; if (ms > tickMsMax) tickMsMax = ms;
                next += dt;
                if (now - next > 250) next = now + dt; // 进程被挂起过：不追帧
            }
            else
            {
                lock (gate) host.Pump(now); // 放行到时间的模拟延迟数据
                Thread.Sleep(1);
            }
        }
    }

    static async Task Serve(WebSocket ws)
    {
        var box = new WsOutbox();
        int id;
        lock (gate) id = host.Connect(box);
        var cts = new CancellationTokenSource();
        var sender = Task.Run(async () =>
        {
            try
            {
                foreach (var msg in box.Queue.GetConsumingEnumerable(cts.Token))
                    await ws.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Binary, true, cts.Token);
            }
            catch { }
        });
        var buf = new byte[Proto.MaxMessage];
        RTCPeerConnection pc = null;
        int lastType = -1, lastLen = 0; // 正在处理的那条消息：出错时写进日志
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (r.MessageType != WebSocketMessageType.Binary || !r.EndOfMessage || r.Count < 1)
                {
                    // 协议里没有文本帧、空消息，也没有比缓冲更长的客户端消息：说明原因后断开，不悄悄丢掉
                    Console.WriteLine("session " + id + ": closing, unusable frame (" + r.MessageType + ", " + r.Count + " bytes" + (r.EndOfMessage ? "" : ", longer than " + buf.Length) + ")");
                    break;
                }
                lastType = buf[0]; lastLen = r.Count;
                if (r.Count >= 3 && buf[0] == Proto.CRtcOffer)
                {
                    // 客户端请求建立不可靠通道：这是传输层的事，不进对局逻辑
                    int n = buf[1] | (buf[2] << 8);
                    if (n > 0 && n <= r.Count - 3)
                    {
                        if (pc != null) { try { pc.close(); } catch { } }
                        pc = await StartRtc(box, id, Encoding.UTF8.GetString(buf, 3, n));
                    }
                    continue;
                }
                lock (gate) host.Receive(id, buf, r.Count, Now);
            }
        }
        catch (WebSocketException e) { Console.WriteLine("session " + id + ": connection lost (" + e.WebSocketErrorCode + ")"); } // 对方掉线：预期之内
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            // 其余的都是服务器自己的错：带上正在处理的消息写进日志，再照常往上抛
            Console.Error.WriteLine("session " + id + ": failed while handling message type " + lastType + " (" + lastLen + " bytes): " + e);
            throw;
        }
        finally
        {
            lock (gate) host.Disconnect(id);
            if (pc != null) { box.Dc = null; try { pc.close(); } catch { } }
            cts.Cancel();
            box.Queue.CompleteAdding();
            try { await sender; } catch { }
            try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
        }
    }

    static int openChannels;

    static async Task<RTCPeerConnection> StartRtc(WsOutbox box, int id, string offerSdp)
    {
        try
        {
            var pc = new RTCPeerConnection(new RTCConfiguration());
            pc.ondatachannel += dc =>
            {
                dc.onmessage += (c, proto, data) => { lock (gate) host.Receive(id, data, data.Length, Now, true); };
                Interlocked.Increment(ref openChannels);
                dc.onclose += () => { if (box.Dc == dc) box.Dc = null; Interlocked.Decrement(ref openChannels); };
                box.Dc = dc;
            };
            var res = pc.setRemoteDescription(new RTCSessionDescriptionInit { type = RTCSdpType.offer, sdp = offerSdp });
            if (res != SetDescriptionResultEnum.OK) { Console.WriteLine("rtc: bad offer: " + res); pc.close(); return null; }
            var answer = pc.createAnswer(null);
            await pc.setLocalDescription(answer);
            var sdp = Encoding.UTF8.GetBytes(pc.localDescription.sdp.ToString());
            var msg = new byte[3 + sdp.Length];
            msg[0] = Proto.SRtcAnswer; msg[1] = (byte)sdp.Length; msg[2] = (byte)(sdp.Length >> 8);
            Buffer.BlockCopy(sdp, 0, msg, 3, sdp.Length);
            box.Send(msg, msg.Length);
            return pc;
        }
        catch (Exception e) { Console.WriteLine("rtc: " + e.Message); return null; }
    }

    static string Mime(string ext)
    {
        switch (ext)
        {
            case ".html": return "text/html; charset=utf-8";
            case ".js": return "application/javascript";
            case ".wasm": return "application/wasm";
            case ".json": return "application/json";
            case ".css": return "text/css";
            case ".png": return "image/png";
            case ".jpg": return "image/jpeg";
            case ".ico": return "image/x-icon";
            case ".svg": return "image/svg+xml";
            default: return "application/octet-stream";
        }
    }

    static async Task ServeFile(HttpContext ctx, string root, string path)
    {
        if (root == null) { ctx.Response.StatusCode = 404; await ctx.Response.WriteAsync("no web build configured (--www)"); return; }
        if (path.EndsWith("/")) path += "index.html";
        string full = Path.GetFullPath(Path.Combine(root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.Ordinal) || !File.Exists(full)) { ctx.Response.StatusCode = 404; return; }
        string ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext == ".br" || ext == ".gz")
        {
            ctx.Response.Headers["Content-Encoding"] = ext == ".br" ? "br" : "gzip";
            ext = Path.GetExtension(Path.GetFileNameWithoutExtension(full)).ToLowerInvariant();
        }
        ctx.Response.ContentType = Mime(ext);
        // 跨域隔离：多线程网页构建需要
        ctx.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
        ctx.Response.Headers["Cross-Origin-Embedder-Policy"] = "require-corp";
        ctx.Response.Headers["Cache-Control"] = "no-cache";
        await ctx.Response.SendFileAsync(full);
    }
}
