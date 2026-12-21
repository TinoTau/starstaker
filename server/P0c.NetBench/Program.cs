// 联网压测工具：起一个房间、接上若干个机器人客户端跑一段时间，量延迟、校正、流量（P0c）。命令行参数见 Main。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;

static class Program
{
    static string cookie;
    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        double seconds = 600; int clients = 8, interp = 66, seed = 1; float lagComp = -1f; bool datagram = false, lead = true; string connect = null; int tierArg = -1; bool rtc = false; string outDir = "results", label = "sim"; int only = -99;
        string zone = null; int terrainSeed = 1, monsters = 0, civ = 0; float roam = 150f;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i], v = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "--seconds") { seconds = double.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--clients") { clients = int.Parse(v); i++; }
            else if (a == "--interp") { interp = int.Parse(v); i++; }
            else if (a == "--lagcomp") { lagComp = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--datagram") datagram = true;
            else if (a == "--connect") { connect = v; i++; }
            else if (a == "--cookie") { cookie = v; i++; }
            else if (a == "--zone-file") { var zs = ZoneState.Parse(File.ReadAllText(v)); Forts.RegisterZone(zs.Layout, ZoneState.Rules(zs.Landform, zs.Seed), true); i++; }   // 和 --connect 一起游历一个产区：先把 GET /zone 拿到的那一份登记上（真客户端进房间前做的事）                // 和 --connect 一起：带上登录的 cookie（名字=值），进要登录的房间（游历自己的产区等）
            else if (a == "--rtc") rtc = true;
            else if (a == "--tier") { tierArg = int.Parse(v) - 1; i++; }
            else if (a == "--nolead") lead = false;
            else if (a == "--seed") { seed = int.Parse(v); i++; }
            else if (a == "--nojump") ScreenBot.JumpChance = 0f;
            else if (a == "--shell") NetHarness.Shell = true;
            else if (a == "--planet") NetHarness.Planet = true;
            else if (a == "--zone") { zone = v; i++; }                    // 在产区（pve-zone）里跑：后面跟地貌 flat、plain、desert、canyon、archipelago、ruins
            else if (a == "--terrain-seed") { terrainSeed = int.Parse(v); i++; }
            else if (a == "--monsters") { monsters = int.Parse(v); i++; }
            else if (a == "--civ") { civ = int.Parse(v); i++; }           // 在产区里开一局 PvE（文明等级 1 到 5）；--seconds 给够一整局（默认数值是 900 秒）
            else if (a == "--roam") { roam = float.Parse(v, CultureInfo.InvariantCulture); i++; } // 产区里模拟玩家游走的范围（米），默认 150
            else if (a == "--only") { only = int.Parse(v) - 1; i++; }
            else if (a == "--out") { outDir = v; i++; }
            else if (a == "--label") { label = v; i++; }
        }
        if (connect != null) return RealClient(connect, seconds, tierArg, interp, rtc).GetAwaiter().GetResult();
        Console.WriteLine("P0c netcode  |  " + clients + " clients  |  " + seconds + " s per tier (virtual time)  |  interpolation delay " + interp + " ms  |  " + "rewind cap " + (lagComp < 0 ? "default" : lagComp + " ms") + (datagram ? "  |  UNRELIABLE channel for state and inputs, reliable for events" : "") + (lead ? "" : "  |  projectile lead off"));
        Console.WriteLine();
        Console.WriteLine("tier            corr/min  >50cm/min  mean cm  max cm | confirm p50  p95   max | snap gap p95  p99   max | frozen% | shot dispute% (client-only/server-only) dodged% cover% | dodge agree% disagree% unseen% phantom% | kbps down/up");
        var rs = new List<TierResult>();
        for (int t = -1; t < NetTier.All.Length; t++)
        {
            if (only != -99 && t != only) continue;
            TierResult r;
            if (zone != null)
            {
                var p = MatchRuleSet.Create("pve-zone").Params;
                p.Seed = seed; p.Landform = (Landform)Enum.Parse(typeof(Landform), zone, true); p.TerrainSeed = terrainSeed; p.Monsters = monsters; p.CivLevel = civ; p.Party = civ > 0 ? clients : 0;
                if (lagComp >= 0f) p.LagCompMaxMs = lagComp;
                r = NetHarness.Run(MatchRuleSet.Create("pve-zone", p), t, clients, seconds, seed, interp, datagram, lead, roam);
            }
            else r = NetHarness.Run(t, clients, seconds, seed, interp, lagComp, datagram, lead);
            rs.Add(r);
            Console.WriteLine(r.Tier.PadRight(15)
                + r.CorrectionsPerMin.ToString("F1").PadLeft(9) + r.LargeCorrectionsPerMin.ToString("F1").PadLeft(11) + r.CorrectionMeanCm.ToString("F0").PadLeft(9) + r.CorrectionMaxCm.ToString("F0").PadLeft(8)
                + " |" + r.RttP50.ToString("F0").PadLeft(12) + r.RttP95.ToString("F0").PadLeft(5) + r.RttMax.ToString("F0").PadLeft(6)
                + " |" + r.SnapGapP95.ToString("F0").PadLeft(13) + r.SnapGapP99.ToString("F0").PadLeft(5) + r.SnapGapMax.ToString("F0").PadLeft(6)
                + " |" + r.StarvedPct.ToString("F2").PadLeft(8)
                + " |" + (r.ShotDisputePct.ToString("F1") + " (" + r.ShotClientOnlyPct.ToString("F1") + "/" + r.ShotServerOnlyPct.ToString("F1") + ")").PadLeft(40) + r.ShotDodgedPct.ToString("F1").PadLeft(8) + r.ShotBlockedPct.ToString("F1").PadLeft(7)
                + " |" + r.DodgeAgreePct.ToString("F1").PadLeft(13) + r.DodgeDisagreePct.ToString("F1").PadLeft(10) + r.IncomingUnseenPct.ToString("F1").PadLeft(8) + r.IncomingPhantomPct.ToString("F1").PadLeft(9)
                + " |" + (" " + r.KbpsDown.ToString("F0") + "/" + r.KbpsUp.ToString("F0")).PadRight(8)
                + (civ > 0 ? " | PvE " + r.Outcome + " at " + r.MatchSeconds.ToString("F0") + " s  native kills " + r.NativeKills + "  octants lost " + r.FortBuildingsLost + "  parts " + r.PartsBroken + "/" + r.PartsSevered : "")
                + (zone != null ? " | height " + r.MinY.ToString("F1") + ".." + r.MaxY.ToString("F1") + " m  wading " + r.WadeTicks + "  airborne " + r.AirTicks + " ticks  deaths " + r.Deaths : "")
                + " | rifle K/D " + r.KillsRifle + "/" + r.DeathsRifle + "  sword K/D " + r.KillsSword + "/" + r.DeathsSword + "  laser K/D " + r.KillsLaser + "/" + r.DeathsLaser + "  grenade K/D " + r.KillsGrenade + "/" + r.DeathsGrenade);
        }
        Directory.CreateDirectory(outDir);
        string name = Path.Combine(outDir, "p0c_net_" + label + "_cap" + (lagComp < 0 ? "default" : ((int)lagComp).ToString()) + (datagram ? "_datagram" : "") + (lead ? "" : "_nolead") + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        var sb = new StringBuilder("tier,rttMs,loss,clients,seconds,interpDelayMs,lagCompMaxMs,correctionsPerMin,largeCorrectionsPerMin,correctionMeanCm,correctionMaxCm,confirmP50Ms,confirmP95Ms,confirmMaxMs,snapGapP95Ms,snapGapP99Ms,snapGapMaxMs,frozenPct,shots,shotDisputePct,shotClientOnlyPct,shotServerOnlyPct,shotDodgedPct,shotBlockedByCoverPct,shotTargetGonePct,incoming,dodgeAgreePct,dodgeDisagreePct,incomingUnseenPct,incomingPhantomPct,kbpsDown,kbpsUp,killsRifle,deathsRifle,killsSword,deathsSword,kills,inputUnderruns,inputCatchups,stalls\n");
        foreach (var r in rs)
            sb.Append(string.Join(",", new object[] { r.Tier, r.RttMs, r.Loss, r.Clients, r.Seconds, interp, lagComp, F(r.CorrectionsPerMin), F(r.LargeCorrectionsPerMin), F(r.CorrectionMeanCm), F(r.CorrectionMaxCm),
                F(r.RttP50), F(r.RttP95), F(r.RttMax), F(r.SnapGapP95), F(r.SnapGapP99), F(r.SnapGapMax), F(r.StarvedPct), r.Shots, F(r.ShotDisputePct), F(r.ShotClientOnlyPct), F(r.ShotServerOnlyPct), F(r.ShotDodgedPct), F(r.ShotBlockedPct), F(r.ShotGonePct),
                r.Incoming, F(r.DodgeAgreePct), F(r.DodgeDisagreePct), F(r.IncomingUnseenPct), F(r.IncomingPhantomPct), F(r.KbpsDown), F(r.KbpsUp), r.KillsRifle, r.DeathsRifle, r.KillsSword, r.DeathsSword, r.Kills, r.Underruns, r.Catchups, r.Stalls })).Append('\n');
        File.WriteAllText(name + ".csv", sb.ToString());
        Console.WriteLine();
        Console.WriteLine("saved: " + name + ".csv");
        return 0;
    }
    /// <summary>用真实的 WebSocket 连一台正在运行的服务器，由模拟玩家操作，检查端到端是否联通。</summary>
    static async Task<int> RealClient(string url, double seconds, int tier, int interp, bool rtc)
    {
        SIPSorcery.Net.RTCPeerConnection pc = null; SIPSorcery.Net.RTCDataChannel dc = null; int dcIn = 0, dcOut = 0;
        Exception recvError = null;
        var bot = new ScreenBot(42);
        bot.Core.InterpDelayMs = interp;
        var core = bot.Core;
        using (var ws = new ClientWebSocket())
        {
            if (cookie != null) ws.Options.SetRequestHeader("Cookie", cookie);
            await ws.ConnectAsync(new Uri(url), CancellationToken.None);
            var clock = Stopwatch.StartNew();
            var gate = new object();
            var buf = new byte[256];
            int n = core.WriteHello(buf, Proto.SideAuto, tier < 0 ? Proto.TierNone : tier, "headless");
            await ws.SendAsync(new ArraySegment<byte>(buf, 0, n), WebSocketMessageType.Binary, true, CancellationToken.None);
            var recv = Task.Run(async () =>
            {
                var rb = new byte[Proto.MaxMessage];
                try
                {
                    while (ws.State == WebSocketState.Open)
                    {
                        var r = await ws.ReceiveAsync(new ArraySegment<byte>(rb), CancellationToken.None);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        if (!r.EndOfMessage) throw new ProtocolException("server message is longer than Proto.MaxMessage (" + rb.Length + " bytes)");
                        if (r.Count >= 3 && rb[0] == Proto.SRtcAnswer)
                        {
                            int sn = rb[1] | (rb[2] << 8);
                            if (pc != null) pc.setRemoteDescription(new SIPSorcery.Net.RTCSessionDescriptionInit { type = SIPSorcery.Net.RTCSdpType.answer, sdp = System.Text.Encoding.UTF8.GetString(rb, 3, sn) });
                            continue;
                        }
                        lock (gate) core.OnMessage(rb, r.Count, clock.Elapsed.TotalMilliseconds);
                    }
                }
                catch (WebSocketException e) { Console.WriteLine("connection lost: " + e.WebSocketErrorCode); }
                catch (Exception e) { recvError = e; Console.Error.WriteLine("receive failed: " + e); } // 记下来，主循环据此退出并返回失败
            });
            if (rtc)
            {
                // 建立不可靠通道：信令走已有的 WebSocket
                pc = new SIPSorcery.Net.RTCPeerConnection(new SIPSorcery.Net.RTCConfiguration());
                dc = await pc.createDataChannel("u", new SIPSorcery.Net.RTCDataChannelInit { ordered = false, maxRetransmits = 0 });
                dc.onmessage += (c, proto, data) => { dcIn++; lock (gate) core.OnMessage(data, data.Length, clock.Elapsed.TotalMilliseconds); };
                var offer = pc.createOffer(null);
                await pc.setLocalDescription(offer);
                var sdp = System.Text.Encoding.UTF8.GetBytes(pc.localDescription.sdp.ToString());
                var msg = new byte[3 + sdp.Length];
                msg[0] = Proto.CRtcOffer; msg[1] = (byte)sdp.Length; msg[2] = (byte)(sdp.Length >> 8);
                Buffer.BlockCopy(sdp, 0, msg, 3, sdp.Length);
                await ws.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Binary, true, CancellationToken.None);
            }
            double next = 0, dt = 1000.0 / 30.0;
            while (clock.Elapsed.TotalSeconds < seconds && recvError == null && core.Rejected == 0)
            {
                double now = clock.Elapsed.TotalMilliseconds;
                if (now < next) { await Task.Delay(1); continue; }
                next += dt;
                int len;
                lock (gate)
                {
                    Vec2 mv; float aim; byte btn;
                    bot.Think(now, out mv, out aim, out btn);
                    len = core.Tick(now, mv, aim, btn, buf);
                    core.SampleRender(now, dt);
                    core.Events.Clear();
                }
                bool viaDc = dc != null && dc.readyState == SIPSorcery.Net.RTCDataChannelState.open;
                lock (gate) core.Unreliable = viaDc; // 下一条输入起带冗余
                if (len > 0 && viaDc) { var copy = new byte[len]; Buffer.BlockCopy(buf, 0, copy, 0, len); dc.send(copy); dcOut++; }
                else if (len > 0) await ws.SendAsync(new ArraySegment<byte>(buf, 0, len), WebSocketMessageType.Binary, true, CancellationToken.None);
            }
            try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
        }
        var m = core.M;
        Console.WriteLine("connected: " + core.Welcomed + "  entity " + core.Entity + "  faction " + core.Faction + "  rules " + (core.Rules != null ? core.Rules.Name : "-"));
        if (rtc) Console.WriteLine("data channel: " + (dc != null ? dc.readyState.ToString() : "none") + "  sent " + dcOut + "  received " + dcIn);
        if (pc != null) { try { pc.close(); } catch { } }
        Console.WriteLine("inputs " + m.Inputs + "  snapshots " + m.Snapshots + "  corrections " + m.Corrections + " (large " + m.LargeCorrections + ")");
        Console.WriteLine("confirm ms p50 " + NetMetrics.Pct(m.RttMs, 0.5).ToString("F0") + "  p95 " + NetMetrics.Pct(m.RttMs, 0.95).ToString("F0")
            + "  |  snapshot gap p95 " + NetMetrics.Pct(m.SnapGapMs, 0.95).ToString("F0") + "  max " + NetMetrics.Pct(m.SnapGapMs, 1.0).ToString("F0")
            + "  |  frozen " + (m.RenderSamples > 0 ? 100.0 * m.RenderStarved / m.RenderSamples : 0).ToString("F2") + "%");
        Console.WriteLine("shots " + m.Shots + "  agree " + m.ShotAgree + "  client-only " + m.ShotClientOnly + "  server-only " + m.ShotServerOnly + "  |  kills " + m.Kills + "  deaths " + m.Deaths);
        if (core.BuildPaceSeq > 0 || core.FortLayoutSeq > 0)
        {
            int building = 0; foreach (int l in core.BuildLeft) if (l > 0) building++;
            Console.WriteLine("fortress layouts received " + core.FortLayoutSeq + "  |  build progress messages " + core.BuildPaceSeq + "  |  buildings under construction at the end " + building + " of " + (core.Terrain != null ? core.Terrain.FortBuildings : 0));
        }
        if (core.Rejected != 0) Console.WriteLine("REJECTED by the server: " + core.RejectText);
        bool ok = recvError == null && core.Rejected == 0 && core.Welcomed && m.Snapshots > seconds * 20 && core.Entity >= 0 && (!rtc || dcIn > seconds * 15);
        Console.WriteLine(ok ? "RESULT: OK" : "RESULT: FAIL");
        return ok ? 0 : 1;
    }

    static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
}
