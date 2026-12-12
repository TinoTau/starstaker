// P0b：单局权威模拟要多少 CPU 和内存（P0-PLAN G-P0b）。
// 做法：让对局以最快速度连续运行，记录每个 tick 的耗时分布、内存分配、快照字节数。
// 所有玩家由机器人玩家代替；AI 的耗时单独统计，真实玩家不会产生这部分开销。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using StarStaker.Sim;
using StarStaker.Sim.Net;

static class Program
{
    sealed class Result
    {
        public string Scenario; public int Parallel; public int Interleave = 1; public int Entities; public double SimSeconds;
        public double MeanMs, P50, P95, P99, MaxMs;
        public double AiShare, SimShare, SnapShare;
        public double AllocPerTick; public int Gen0, Gen1, Gen2;
        public double HeapPerMatchMb;
        public double AvgAlive, PeakAlive, AvgProj; public int Kills;
        public int NavBuilds; public bool Landform; // 测量期间重算了多少张寻路场；是不是由地貌生成地形的场景
        public double PlayerKbps, PlayerKbpsMax, SpectatorKbps;
        public double MatchesPerCoreMean, MatchesPerCoreP99;
        public bool Pass;
        public double WallSeconds;
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        double seconds = 300; string outDir = "results"; string label = Environment.MachineName; string only = null;
        int parallel = 0, interleave = 32; double price = 0, matchMinutes = 0;
        var landform = Landform.Plain; int terrainSeed = 1;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            string v = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "--seconds") { seconds = double.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--out") { outDir = v; i++; }
            else if (a == "--label") { label = v; i++; }
            else if (a == "--scenario") { only = v; i++; }
            else if (a == "--parallel") { parallel = int.Parse(v); i++; }
            else if (a == "--interleave") { interleave = int.Parse(v); i++; }
            else if (a == "--landform") { landform = (Landform)Enum.Parse(typeof(Landform), v, true); i++; }
            else if (a == "--terrain-seed") { terrainSeed = int.Parse(v); i++; }
            else if (a == "--price-per-core-hour") { price = double.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--match-minutes") { matchMinutes = double.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--curved-blocks") return CurvedBlocks.Run(args);
            else if (a == "--movers") return MoversBench.Run(args);
            else if (a == "--help" || a == "-h")
            {
                Console.WriteLine("P0b.Bench [--seconds 300] [--scenario name] [--parallel N] [--interleave N] [--label name] [--out results]");
                Console.WriteLine("          [--price-per-core-hour X --match-minutes M]   (换算每千场对局的费用)");
                Console.WriteLine("          [--landform plain --terrain-seed 1]   (pve-zone-400robots 的地貌与地图种子)");
                Console.WriteLine("P0b.Bench --curved-blocks [--blocks 300] [--players 4] [--ticks 3000] [--rounds 5]   (同样多的方块：平地上与星球上，每个 tick 多久；ARC-R158、R163)");
            Console.WriteLine("P0b.Bench --movers [--counts 40,80,160] [--players 4] [--ticks 1500] [--rounds 3]   (会动的水多了：平地与星球上每个 tick 多久、星球上客户端每帧重建多少顶点)");
                Console.WriteLine("场景: arena-4v4, arena-4v4v4v4, raid-12v4, zone-4v4, zone-4v4-200robots, zone-4v4-400robots, pve-zone-400robots");
                return 0;
            }
        }

        var scenarios = new List<Func<MatchRuleSet>>
        {
            MatchRuleSet.Arena, MatchRuleSet.ArenaFourWay, MatchRuleSet.Raid,
            () => MatchRuleSet.ZonePvp(), () => MatchRuleSet.ZonePvpWorstCase(), MatchRuleSet.ZoneDouble,
            () =>
            {
                // 768 米的产区：4 名玩家加 400 台机器人，机器人被轮流派往地图四角（WaypointCommander），一路上绕开崖壁、深水与残墙
                var p = MatchRuleSet.Create("pve-zone-400robots").Params;
                p.Landform = landform; p.TerrainSeed = terrainSeed;
                return MatchRuleSet.Create("pve-zone-400robots", p);
            },
        };

        int cores = Environment.ProcessorCount;
        if (parallel <= 0) parallel = Math.Max(1, cores / 2); // 物理核数的粗略估计
        Console.WriteLine("P0b server cost  |  " + CpuName() + "  |  " + cores + " logical cores  |  .NET " + Environment.Version);
        Console.WriteLine("measure " + seconds + " s of match time per scenario (after 20 s warm-up), as fast as possible");
        Console.WriteLine();

        var results = new List<Result>();
        foreach (var make in scenarios)
        {
            var rules = make();
            if (only != null && rules.Name != only) continue;
            var r = RunOne(make, seconds, 1, 1);
            results.Add(r); Print(r);
            if (rules.Name == "zone-4v4-200robots" || only != null)
            {
                // 同一个核上轮流跑多场：对局之间互相挤占 CPU 缓存，更接近真实部署
                if (interleave > 1) { var ri = RunOne(make, seconds, 1, interleave); results.Add(ri); Print(ri); }
                // 所有核同时跑：看多核同时满载时单场是否变慢
                if (parallel > 1) { var rp = RunOne(make, seconds, parallel, interleave > 1 ? interleave : 1); results.Add(rp); Print(rp); }
            }
        }

        Console.WriteLine();
        Console.WriteLine("gate G-P0b: P99 tick <= 33.3 ms at 30 Hz");
        bool all = true;
        foreach (var r in results) { all &= r.Pass; }
        Console.WriteLine(all ? "RESULT: PASS (all scenarios)" : "RESULT: FAIL (see rows marked FAIL)");

        if (price > 0 && matchMinutes > 0)
        {
            Console.WriteLine();
            Console.WriteLine("cost per 1000 matches (" + matchMinutes + " min each, " + price + " per core-hour, sized by P99):");
            foreach (var r in results)
            {
                if (r.Parallel != 1) continue;
                double coreHours = 1000.0 * matchMinutes / 60.0 / Math.Max(1e-9, r.MatchesPerCoreP99);
                Console.WriteLine("  " + r.Scenario.PadRight(22) + (coreHours * price).ToString("F2"));
            }
        }

        Directory.CreateDirectory(outDir);
        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string baseName = Path.Combine(outDir, "p0b_" + Sanitize(label) + "_" + stamp);
        File.WriteAllText(baseName + ".json", ToJson(results, label, seconds, cores));
        File.WriteAllText(baseName + ".csv", ToCsv(results));
        Console.WriteLine();
        Console.WriteLine("saved: " + baseName + ".json / .csv");
        return all ? 0 : 1;
    }

    static Result RunOne(Func<MatchRuleSet> make, double seconds, int parallel, int interleave)
    {
        var rules0 = make();
        int hz = rules0.TickHz;
        int warm = 20 * hz, n = (int)(seconds * hz);
        var per = new Result[parallel];
        var times = new double[parallel][];
        var threads = new Thread[parallel];
        using (var start = new ManualResetEventSlim(false))
        {
            for (int t = 0; t < parallel; t++)
            {
                int id = t;
                threads[t] = new Thread(() =>
                {
                    var ms = new ArenaHost[interleave];
                    var sessions = new List<Session>[interleave];
                    MatchRuleSet rules = null;
                    bool measureHeap = parallel == 1;
                    long heap0 = measureHeap ? GC.GetTotalMemory(true) : 0;
                    for (int q = 0; q < interleave; q++)
                    {
                        rules = make(); rules.Seed = 1 + id * 1000 + q;
                        ms[q] = Populate(rules, out sessions[q]);
                    }
                    long heap1 = measureHeap ? GC.GetTotalMemory(true) : 0;
                    double tickMs = 1000.0 / hz; int tickNo = 0;
                    for (int k = 0; k < warm; k++) { tickNo++; for (int q = 0; q < interleave; q++) ms[q].Tick(tickNo * tickMs); }
                    var ts = new double[n * interleave];
                    start.Wait();
                    var m = ms[0];
                    int kills0 = 0, nav0 = m.Sim.NavFieldBuilds;
                    for (int q = 0; q < interleave; q++)
                    {
                        ms[q].TicksAi = ms[q].TicksSim = ms[q].TicksNet = 0;
                        foreach (var c in sessions[q]) { c.BytesDown = 0; c.Snapshots = 0; }
                    }
                    kills0 = m.EventCounts[(int)MatchEventType.Kill];
                    long alloc0 = GC.GetAllocatedBytesForCurrentThread();
                    int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
                    double sumAlive = 0, peakAlive = 0, sumProj = 0;
                    double toMs = 1000.0 / Stopwatch.Frequency;
                    long wall0 = Stopwatch.GetTimestamp();
                    int w = 0;
                    for (int k = 0; k < n; k++)
                    {
                        tickNo++;
                        for (int q = 0; q < interleave; q++)
                        {
                            long a = Stopwatch.GetTimestamp();
                            ms[q].Tick(tickNo * tickMs);
                            ts[w++] = (Stopwatch.GetTimestamp() - a) * toMs;
                        }
                        if ((k & 15) == 0) { int al = m.Sim.AliveCount(); sumAlive += al; if (al > peakAlive) peakAlive = al; sumProj += m.Sim.ProjCount; }
                    }
                    long wall1 = Stopwatch.GetTimestamp();
                    var r = new Result { Scenario = rules.Name, Parallel = parallel, Interleave = interleave, Entities = m.Sim.Count, SimSeconds = seconds };
                    r.AllocPerTick = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / (double)(n * interleave);
                    r.Gen0 = GC.CollectionCount(0) - g0; r.Gen1 = GC.CollectionCount(1) - g1; r.Gen2 = GC.CollectionCount(2) - g2;
                    r.HeapPerMatchMb = (heap1 - heap0) / 1048576.0 / interleave;
                    double tot = m.TicksAi + m.TicksSim + m.TicksNet;
                    r.AiShare = m.TicksAi / tot; r.SimShare = m.TicksSim / tot; r.SnapShare = m.TicksNet / tot;
                    int samples = (n + 15) / 16;
                    r.AvgAlive = sumAlive / samples; r.PeakAlive = peakAlive; r.AvgProj = sumProj / samples;
                    r.Kills = m.EventCounts[(int)MatchEventType.Kill] - kills0;
                    r.NavBuilds = m.Sim.NavFieldBuilds - nav0; r.Landform = rules.LandformTerrain;
                    if (rules.LandformTerrain && id == 0) TimeTerrain(rules, m.Sim.Terrain);
                    double pk = 0, pkMax = 0; int pc = 0; double sp = 0;
                    foreach (var c in sessions[0])
                    {
                        double kbps = c.BytesDown * 8.0 / seconds / 1000.0;
                        if (c.Entity < 0) sp = kbps;
                        else { pk += kbps; pc++; if (kbps > pkMax) pkMax = kbps; }
                    }
                    r.PlayerKbps = pc > 0 ? pk / pc : 0; r.PlayerKbpsMax = pkMax; r.SpectatorKbps = sp;
                    r.WallSeconds = (wall1 - wall0) / (double)Stopwatch.Frequency;
                    per[id] = r; times[id] = ts;
                }, 16 * 1024 * 1024);
                threads[t].Start();
            }
            Thread.Sleep(parallel == 1 ? 50 : 500);
            start.Set();
            foreach (var th in threads) th.Join();
        }

        // 合并各线程的 tick 耗时
        int per1 = n * interleave;
        var all = new double[per1 * parallel];
        for (int t = 0; t < parallel; t++) Array.Copy(times[t], 0, all, t * per1, per1);
        Array.Sort(all);
        var res = per[0];
        double sum = 0; foreach (var x in all) sum += x;
        res.MeanMs = sum / all.Length;
        res.P50 = all[(int)(all.Length * 0.50)]; res.P95 = all[(int)(all.Length * 0.95)];
        res.P99 = all[Math.Min(all.Length - 1, (int)(all.Length * 0.99))]; res.MaxMs = all[all.Length - 1];
        double budget = 1000.0 / hz;
        res.MatchesPerCoreMean = budget / res.MeanMs;
        res.MatchesPerCoreP99 = budget / res.P99;
        res.Pass = res.P99 <= budget;
        if (parallel > 1)
        {
            double w = 0; foreach (var p in per) w = Math.Max(w, p.WallSeconds);
            res.WallSeconds = w;
        }
        return res;
    }

    /// <summary>
    /// 一场压测对局：每个玩家席位一个连接，外加一个观战连接，全部经真实的握手入场（所以带宽就是真实客户端会收到的字节数）；
    /// 入场的角色由机器人玩家操作，有运兵舱的阵营由指挥投放。
    /// </summary>
    static ArenaHost Populate(MatchRuleSet rules, out List<Session> sessions)
    {
        rules.DynamicJoin = true; // 席位开局为空，玩家经握手入场
        var host = new ArenaHost(rules, 0);
        sessions = StarStaker.NetBench.NetHarness.SeatEveryone(host, 1);
        if (rules.LandformTerrain)
            for (int f = 0; f < rules.Factions.Length; f++)
                if (rules.Factions[f].HasPods) host.AddController(new WaypointCommander(rules.ArenaSize), f);
        return host;
    }

    /// <summary>
    /// 压测用的指挥：每秒给本阵营全体机器人下一次移动指令，目的地在地图四角之间每 40 秒换一个。
    /// 这样几百台机器人一直在长距离寻路，寻路场也会定期重算。（SeatEveryone 接的那个指挥每 15 秒下一次“去地图中心”，一秒后就被这里的指令盖掉。）
    /// </summary>
    sealed class WaypointCommander : IController
    {
        readonly Vec2[] goals;
        public WaypointCommander(float size)
        {
            goals = new[] { new Vec2(size * 0.15f, size * 0.15f), new Vec2(size * 0.85f, size * 0.20f), new Vec2(size * 0.80f, size * 0.85f), new Vec2(size * 0.20f, size * 0.80f) };
        }
        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % v.TickHz != 0) return;
            Vec2 g = goals[(v.Tick / (40 * v.TickHz)) % goals.Length];
            sink.SubmitRobotOrder(v.Faction, -1, RobotOrderKind.Move, g, g, -1);
        }
    }

    static bool headerDone;
    static void Print(Result r)
    {
        if (!headerDone)
        {
            headerDone = true;
            Console.WriteLine("scenario               thr x n  ents alive  mean    p50    p95    p99    max   ai% sim% snap%  alloc/t  kbps(avg/max/spec)  matches/core(mean|p99)");
        }
        Console.WriteLine(
            r.Scenario.PadRight(22) + (r.Parallel + "x" + r.Interleave).PadLeft(8) + r.Entities.ToString().PadLeft(6) + r.AvgAlive.ToString("F0").PadLeft(6)
            + F(r.MeanMs) + F(r.P50) + F(r.P95) + F(r.P99) + F(r.MaxMs)
            + (r.AiShare * 100).ToString("F0").PadLeft(5) + (r.SimShare * 100).ToString("F0").PadLeft(5) + (r.SnapShare * 100).ToString("F0").PadLeft(6)
            + r.AllocPerTick.ToString("F0").PadLeft(9)
            + ("  " + r.PlayerKbps.ToString("F0") + "/" + r.PlayerKbpsMax.ToString("F0") + "/" + r.SpectatorKbps.ToString("F0")).PadRight(21)
            + ("  " + r.MatchesPerCoreMean.ToString("F0") + " | " + r.MatchesPerCoreP99.ToString("F0")).PadRight(16)
            + (r.Pass ? "PASS" : "FAIL"));
        if (r.Landform) Console.WriteLine("    distance fields rebuilt during the measurement: " + r.NavBuilds + " (at most one per tick)   " + terrainTimes);
    }

    static string terrainTimes = "";

    /// <summary>768 米地图上三件一次性的事各要多久：生成地形、地形变化后重算寻路格、重算一张寻路场。</summary>
    static void TimeTerrain(MatchRuleSet rules, Terrain live)
    {
        double toMs = 1000.0 / Stopwatch.Frequency;
        var t = new Terrain(rules.ArenaSize); t.ApplyRules(rules);
        t.LoadLandform(rules.Landform, rules.TerrainSeed, rules.Land); // 预热
        long a = Stopwatch.GetTimestamp();
        for (int k = 0; k < 5; k++) t.LoadLandform(rules.Landform, rules.TerrainSeed, rules.Land);
        double gen = (Stopwatch.GetTimestamp() - a) * toMs / 5;
        t.NavOpen(0, 0);
        a = Stopwatch.GetTimestamp();
        for (int k = 0; k < 5; k++) { t.SetWaterLevel(t.WaterLevel + 0.001f); t.NavOpen(0, 0); }
        double nav = (Stopwatch.GetTimestamp() - a) * toMs / 5;
        var f = new DistanceField(t.NavN);
        int c = (int)(t.Spawn.X / t.NavCell), cz = (int)(t.Spawn.Z / t.NavCell);
        f.Build(t, c, cz);
        a = Stopwatch.GetTimestamp();
        for (int k = 0; k < 20; k++) f.Build(t, c, cz);
        double field = (Stopwatch.GetTimestamp() - a) * toMs / 20;
        terrainTimes = "one-off costs on " + rules.Landform + ": generate terrain " + gen.ToString("F1") + " ms, rebuild nav grid " + nav.ToString("F1") + " ms, one distance field (" + t.NavN + "x" + t.NavN + ") " + field.ToString("F2") + " ms";
    }

    static string F(double v) { return v.ToString("F3").PadLeft(7); }

    static string CpuName()
    {
        try
        {
            if (File.Exists("/proc/cpuinfo"))
                foreach (var line in File.ReadLines("/proc/cpuinfo"))
                    if (line.StartsWith("model name")) return line.Substring(line.IndexOf(':') + 1).Trim();
        }
        catch { }
        return Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unknown cpu";
    }

    static string Sanitize(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-');
        return sb.ToString();
    }

    static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString("0.####", CultureInfo.InvariantCulture); }

    static string ToJson(List<Result> rs, string label, double seconds, int cores)
    {
        var sb = new StringBuilder();
        sb.Append("{\n  \"test\": \"P0b\",\n  \"label\": \"" + label.Replace("\"", "'") + "\",\n  \"cpu\": \"" + CpuName().Replace("\"", "'") + "\",\n");
        sb.Append("  \"logicalCores\": " + cores + ",\n  \"runtime\": \"" + Environment.Version + "\",\n  \"os\": \"" + Environment.OSVersion.ToString().Replace("\"", "'") + "\",\n");
        sb.Append("  \"measuredMatchSeconds\": " + N(seconds) + ",\n  \"tickBudgetMs\": 33.3333,\n  \"results\": [\n");
        for (int i = 0; i < rs.Count; i++)
        {
            var r = rs[i];
            sb.Append("    {\"scenario\": \"" + r.Scenario + "\", \"parallel\": " + r.Parallel + ", \"interleave\": " + r.Interleave + ", \"entities\": " + r.Entities
                + ", \"avgAlive\": " + N(r.AvgAlive) + ", \"peakAlive\": " + N(r.PeakAlive) + ", \"avgProjectiles\": " + N(r.AvgProj) + ", \"kills\": " + r.Kills
                + ", \"meanMs\": " + N(r.MeanMs) + ", \"p50Ms\": " + N(r.P50) + ", \"p95Ms\": " + N(r.P95) + ", \"p99Ms\": " + N(r.P99) + ", \"maxMs\": " + N(r.MaxMs)
                + ", \"aiShare\": " + N(r.AiShare) + ", \"simShare\": " + N(r.SimShare) + ", \"snapshotShare\": " + N(r.SnapShare)
                + ", \"allocBytesPerTick\": " + N(r.AllocPerTick) + ", \"gen0\": " + r.Gen0 + ", \"gen1\": " + r.Gen1 + ", \"gen2\": " + r.Gen2
                + ", \"heapPerMatchMb\": " + N(r.HeapPerMatchMb)
                + ", \"playerKbpsAvg\": " + N(r.PlayerKbps) + ", \"playerKbpsMax\": " + N(r.PlayerKbpsMax) + ", \"spectatorKbps\": " + N(r.SpectatorKbps)
                + ", \"matchesPerCoreMean\": " + N(r.MatchesPerCoreMean) + ", \"matchesPerCoreP99\": " + N(r.MatchesPerCoreP99)
                + ", \"wallSeconds\": " + N(r.WallSeconds) + ", \"pass\": " + (r.Pass ? "true" : "false") + "}" + (i + 1 < rs.Count ? "," : "") + "\n");
        }
        sb.Append("  ]\n}\n");
        return sb.ToString();
    }

    static string ToCsv(List<Result> rs)
    {
        var sb = new StringBuilder("scenario,parallel,interleave,entities,avgAlive,peakAlive,avgProjectiles,kills,meanMs,p50Ms,p95Ms,p99Ms,maxMs,aiShare,simShare,snapshotShare,allocBytesPerTick,gen0,gen1,gen2,heapPerMatchMb,playerKbpsAvg,playerKbpsMax,spectatorKbps,matchesPerCoreMean,matchesPerCoreP99,pass\n");
        foreach (var r in rs)
            sb.Append(r.Scenario + "," + r.Parallel + "," + r.Interleave + "," + r.Entities + "," + N(r.AvgAlive) + "," + N(r.PeakAlive) + "," + N(r.AvgProj) + "," + r.Kills + ","
                + N(r.MeanMs) + "," + N(r.P50) + "," + N(r.P95) + "," + N(r.P99) + "," + N(r.MaxMs) + "," + N(r.AiShare) + "," + N(r.SimShare) + "," + N(r.SnapShare) + ","
                + N(r.AllocPerTick) + "," + r.Gen0 + "," + r.Gen1 + "," + r.Gen2 + "," + N(r.HeapPerMatchMb) + "," + N(r.PlayerKbps) + "," + N(r.PlayerKbpsMax) + "," + N(r.SpectatorKbps) + ","
                + N(r.MatchesPerCoreMean) + "," + N(r.MatchesPerCoreP99) + "," + (r.Pass ? "PASS" : "FAIL") + "\n");
        return sb.ToString();
    }
}
