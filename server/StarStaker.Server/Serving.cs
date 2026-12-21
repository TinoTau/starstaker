// 服务器：对局循环、一条连接的收发、WebRTC、托管网页文件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：GameLoop、Serve、StartRtc、Mime、ServeFile
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
using StarStaker.Telemetry;
using SIPSorcery.Net;

static partial class Program
{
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
                    for (int k = rooms.Count - 1; k >= 0; k--)
                    {
                        var room = rooms[k];
                        // 一个房间算坏了不连累别的房间（代码审查 2026-12-14 A2；原来这条线程一抛异常，所有房间一起停）：记下来，关掉这一个
                        try { room.Host.Tick(now); room.Recorder.AfterTick(); SaveBuildPace(room); }
                        catch (Exception e)
                        {
                            Console.WriteLine("room " + (room.Key.Length > 0 ? room.Key : "(default)") + " failed and " + (k == 0 ? "was restarted" : "was closed") + ": " + e);
                            try { File.AppendAllText(roomFailuresLog, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + room.Key + " : " + e + "\n"); } catch (IOException) { }
                            if (k == 0) room.Host.Rematch(now); else { rooms.RemoveAt(k); room.Host.ReleaseWarehouses(); }   // 房间关了：押着的仓库放开（TPL-R59）
                            // 房间里的人断开连接（ARC-R349，用户 2026-12-14：“房间出错需要自动退回大厅”）：客户端连接一断就回大厅；原来画面停在那里不动
                            var broken = room.Broken; room.Broken = new CancellationTokenSource(); broken.Cancel();
                            continue;
                        }
                        if (room.Host.BadMessages != room.BadSeen) { room.BadSeen = room.Host.BadMessages; Console.WriteLine("bad client message #" + room.BadSeen + (room.Key.Length > 0 ? " in room " + room.Key : "") + ": " + room.Host.LastBadMessage); }
                        if (k == 0) continue;
                        if (room.Host.SessionCount > 0 || room.Host.ParkedCount > 0) room.EmptySinceMs = -1;   // 有人在建筑的内部世界里（身体停放着）：外面这一局不关
                        else if (room.EmptySinceMs < 0) room.EmptySinceMs = now;
                        else if (now - room.EmptySinceMs > RoomIdleSec * 1000)
                        {
                            rooms.RemoveAt(k); Console.WriteLine("room closed: " + room.Key);
                            room.Host.ReleaseWarehouses();   // 押着的仓库放开（TPL-R59）
                        }
                    }
                    if (telemetry.Failed != telemetryFailedSeen) { telemetryFailedSeen = telemetry.Failed; Console.WriteLine("telemetry: " + telemetryFailedSeen + " records could not be stored: " + telemetry.LastError); }
                }
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                tickMsSum += ms; tickCount++; if (ms > tickMsMax) tickMsMax = ms;
                next += dt;
                if (now - next > 250) next = now + dt; // 进程被挂起过：不追帧
            }
            else
            {
                lock (gate) foreach (var room in rooms) room.Host.Pump(now); // 放行到时间的模拟延迟数据
                Thread.Sleep(1);
            }
        }
    }

    static async Task Serve(WebSocket ws, Room room, string who, bool lands, Vec2 land)
    {
        var host = room.Host;
        var box = new WsOutbox();
        int id;
        lock (gate)
        {
            id = host.Connect(box);
            if (lands) host.SetArrival(id, land);   // 坐船来、自己挑了落点（STN-R50、R51）：他的船停在那，别人的船各在各处
            if (who != null)
            {
                room.Players[id] = who;
                host.SetSessionKey(id, who);   // 进了建筑的内部世界、断开这条连接时，按它把身体停放着（ARC-R203）
                var acct = accounts.InfoOf(who);
                if (acct != null) host.SetSessionName(id, acct.Nickname);   // 头顶显示的昵称（TPL-R177）
                // 他的装备库：进场时仓库里只有他自己的装备（TPL-R150）。里面有现在的规则下不合规的（规则改过）：说明原因，那一件这一次不带进来，库里不动
                var owned = new System.Collections.Generic.List<string>();
                foreach (string item in estates.GearOf(who))
                {
                    if (owned.Count >= EquipRules.OwnedMax) { Console.WriteLine("the equipment storage of " + who + " holds more than " + EquipRules.OwnedMax + " pieces: the rest stay in storage, not brought in"); break; }
                    try { host.CheckItem(item); owned.Add(item); }
                    catch (Exception e) when (e is ArgumentException || e is FormatException) { Console.WriteLine("owned item of " + who + " is no longer usable (" + e.Message + "): left in storage, not brought in"); }
                }
                host.SetOwnedGear(id, owned);
                // 存着的那一身：进场就穿上。从没存过的是第一次来（宿主默认给一把单手剑）
                string saved = loadouts.Load(who);
                if (saved != null)
                {
                    try { host.SetSavedLoadout(id, saved); }
                    catch (Exception e) when (e is ArgumentException || e is FormatException)
                    {
                        // 存着的那一身在现在的规则下不合规了（装备清单或规则改过）：说明原因，这一次按第一次来的那一身进场；他下次换装成功时会覆盖掉
                        Console.WriteLine("saved loadout of " + who + " is no longer usable (" + e.Message + "): entering with the first-time loadout");
                    }
                }
            }
        }
        var cts = CancellationTokenSource.CreateLinkedTokenSource(room.Broken.Token);   // 房间算坏了也断开这条连接（ARC-R349）
        if (who != null) lock (gate) TakeOver(who, cts, room, id);   // 一个账号同时只在一处进游戏：他别处的那条连接断开（AccountApi.cs）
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
                        pc = await StartRtc(host, box, id, Encoding.UTF8.GetString(buf, 3, n));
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
            lock (gate)
            {
                host.Disconnect(id);
                if (who != null) LetGo(who, cts);
                // 从建筑的内部房间出来（ARC-R212）：告诉外面那一局，里面按过停止按钮没有；他连回外面时回到入口
                if (room.Outer != null && who != null) room.Outer.Host.InnerDone(who, host.Sim.InnerClearedTick >= 0, Now);
                // 所有人都退出了：这一栋的内部世界重置（ARC-R220）——下一个进来的人从头开始（机关、守卫、检查点、用时）
                if (room.Outer != null && host.SessionCount == 0) host.Restart();
            }
            if (pc != null) { box.Dc = null; try { pc.close(); } catch { } }
            cts.Cancel();
            box.Queue.CompleteAdding();
            try { await sender; } catch { }
            try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
        }
    }

    static int openChannels;

    static async Task<RTCPeerConnection> StartRtc(ArenaHost host, WsOutbox box, int id, string offerSdp)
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
