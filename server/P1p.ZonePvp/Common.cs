// 三种量法（Program.cs 整局产区 PvP、DualShip.cs 双船和小队、Surround.cs 一个人被一舱围住）共用的几样：一局的计数、命令行的读法、存 CSV（代码审查 2026-12-20：原来各写一遍）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using StarStaker.Sim;

/// <summary>一局里数的：每方损失几台机器人（决战时报废的不算）、倒下几个人，投了几舱、掉了几个肉鸽元素；可选的每分钟过程（Trace）和船挨打按出手的是谁分开记（ShipHits）。</summary>
sealed class Tally : IEventSink
{
    public Simulation Sim; public int[] RobotsLost, PlayersDown; public int Elements, Pods; public Trace Trace;
    public Dictionary<string, float[]> ShipHits;   // 不是 null：船挨的伤害按出手的是谁分开记（合计、次数、最大一下）
    public float FirstShipHit = -1f;               // 哪一艘船第一次挨打是第几秒（双船量“速推”用；还没挨过是 -1）
    public Tally(Simulation sim) { Sim = sim; RobotsLost = new int[sim.Rules.Factions.Length]; PlayersDown = new int[sim.Rules.Factions.Length]; }
    public void OnEvent(in MatchEvent e)
    {
        if (Trace != null) Trace.OnEvent(Sim, e);
        if (e.Type == MatchEventType.ElementDropped) Elements++;
        if (e.Type == MatchEventType.PodCalled) Pods++;
        if (ShipHits != null && e.Type == MatchEventType.Hit && e.B >= 0 && Sim.IsPveShip(e.B) && e.V > 0f)
        {
            string who = e.A < 0 ? "no source" : Sim.E[e.A].Kind + " " + Sim.Rules.Units[Sim.E[e.A].Unit].Name;
            float[] sum; if (!ShipHits.TryGetValue(who, out sum)) ShipHits[who] = sum = new float[3];
            sum[0] += e.V; sum[1]++; if (e.V > sum[2]) sum[2] = e.V;
        }
        if (e.Type != MatchEventType.Kill || e.B < 0 || Sim.E[e.B].Faction >= RobotsLost.Length) return;
        if (Sim.E[e.B].Kind == EntityKind.Robot && !Sim.Showdown) RobotsLost[Sim.E[e.B].Faction]++;   // 决战时报废的不算损失
        else if (Sim.E[e.B].Kind == EntityKind.Player) PlayersDown[Sim.E[e.B].Faction]++;
    }
}

/// <summary>命令行：从 start 起一对一对的“--名字 值”（--set 可以写好几次）；不认识的名字报错。</summary>
sealed class Options
{
    readonly Dictionary<string, List<string>> given = new Dictionary<string, List<string>>();
    public Options(string[] args, int start, params string[] known)
    {
        for (int i = start; i < args.Length; i += 2)
        {
            if (Array.IndexOf(known, args[i]) < 0 || i + 1 >= args.Length) throw new ArgumentException("unknown option " + args[i] + " (known: " + string.Join(" ", known) + ")");
            List<string> list; if (!given.TryGetValue(args[i], out list)) given[args[i]] = list = new List<string>();
            list.Add(args[i + 1]);
        }
    }
    public string Text(string name, string fallback) { List<string> v; return given.TryGetValue(name, out v) ? v[v.Count - 1] : fallback; }
    public int Int(string name, int fallback) { string v = Text(name, null); return v == null ? fallback : int.Parse(v, CultureInfo.InvariantCulture); }
    public double Number(string name, double fallback) { string v = Text(name, null); return v == null ? fallback : double.Parse(v, CultureInfo.InvariantCulture); }
    public List<string> All(string name) { List<string> v; return given.TryGetValue(name, out v) ? new List<string>(v) : new List<string>(); }
}

static class How
{
    /// <summary>一局怎么分出来的，写成一个词（照模拟定的 WonBy；不按船血、外墙自己猜）：unfinished、draw、ship、flag、walls、wipe、time。</summary>
    public static string Of(Simulation sim)
    {
        if (!sim.Ended) return "unfinished";
        if (sim.Winner < 0) return "draw";
        switch (sim.WonBy)
        {
            case WinReason.ShipDestroyed: return "ship";
            case WinReason.FlagHeld: return "flag";
            case WinReason.WallsDown: return "walls";
            case WinReason.TimeUp: return "time";
            default: return "wipe";
        }
    }
}

static class Csv
{
    /// <summary>outDir 给了就存一份（文件名是 名字前缀 + 时刻.csv），写出存在哪。</summary>
    public static void Save(string outDir, string stem, string text)
    {
        if (outDir == null) return;
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, stem + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, text);
        Console.WriteLine("saved: " + path);
    }
}
