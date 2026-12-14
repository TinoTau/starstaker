// PvE 对局批量测试：按目标调数值（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ReadTargets、Range、Format、Loss、Tune
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;

static partial class Program
{
    /// <summary>目标文件：每行“指标名 下限..上限”（任一端可省略，如 40..70、80..、..2）；# 之后是注释。指标名见 Metrics。</summary>
    static List<string[]> ReadTargets(string path)
    {
        var list = new List<string[]>();
        foreach (string raw in File.ReadAllLines(path))
        {
            int hash = raw.IndexOf('#');
            string line = (hash >= 0 ? raw.Substring(0, hash) : raw).Trim();
            if (line.Length == 0) continue;
            string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            int dots = parts.Length == 2 ? parts[1].IndexOf("..", StringComparison.Ordinal) : -1;
            if (dots < 0) throw new ArgumentException(path + ": '" + line + "' is not of the form  name low..high");
            list.Add(new[] { parts[0], parts[1].Substring(0, dots), parts[1].Substring(dots + 2) });
        }
        return list;
    }

    // ================= 自动调参（--tune）=================
    // 调参文件每行一条，# 之后是注释：
    //   param 路径 下限..上限 起点     可以动的数值、允许的范围、从哪个值开始（一般写现在的默认值）
    //   goal  指标 下限..上限          想要的结果；指标是 Metrics() 里的名字（按“有操作”的打法算），另有两个对比两种打法的：
    //                                  mindless_kills_pct：无脑打法的玩家击杀数是有操作打法的百分之几；
    //                                  mindless_kd_pct：无脑打法“每死一次换来的击杀”是有操作打法的百分之几
    //   iterations N                   试多少轮（默认 30）
    // 做法：每一轮随机挑一个数值，在它的范围里挪一步（步长从范围的 TuneStepStart 逐渐缩到 TuneStepEnd），
    // 用两种打法各跑一批对局，算“离目标还差多少”；更好就留下，否则退回。随机数固定，同样的输入得到同样的结果。
    const double TuneStepStart = 0.30, TuneStepEnd = 0.08;
    sealed class TuneParam { public string Path; public double Low, High, Value; public bool Whole; }
    sealed class TuneGoal { public string Metric; public double Low = double.NegativeInfinity, High = double.PositiveInfinity; }

    static void Range(string text, string line, out double low, out double high)
    {
        int dots = text.IndexOf("..", StringComparison.Ordinal);
        if (dots < 0) throw new ArgumentException("'" + line + "': expected low..high, got '" + text + "'");
        string a = text.Substring(0, dots), b = text.Substring(dots + 2);
        low = a.Length > 0 ? double.Parse(a, CultureInfo.InvariantCulture) : double.NegativeInfinity;
        high = b.Length > 0 ? double.Parse(b, CultureInfo.InvariantCulture) : double.PositiveInfinity;
        if (low > high) throw new ArgumentException("'" + line + "': the low end is above the high end");
    }

    static string Format(TuneParam p) { return p.Path + "=" + (p.Whole ? Math.Round(p.Value).ToString("F0") : p.Value.ToString("0.###")); }

    /// <summary>离目标还差多少：每个目标按“超出范围多少，除以范围的尺度”算，平方后相加。0 表示全部达标。</summary>
    static double Loss(List<TuneGoal> goals, Dictionary<string, double> m)
    {
        double loss = 0;
        foreach (var g in goals)
        {
            double v = m[g.Metric], over = v < g.Low ? g.Low - v : v > g.High ? v - g.High : 0;
            double scale = Math.Max(1.0, Math.Max(double.IsInfinity(g.Low) ? 0 : Math.Abs(g.Low), double.IsInfinity(g.High) ? 0 : Math.Abs(g.High)));
            loss += (over / scale) * (over / scale);
        }
        return loss;
    }

    static int Tune(string file, string outFile, List<int[]> todo, int terrainSeed, int players, List<string> baseSets, int jobs, string outDir, string label)
    {
        var ps = new List<TuneParam>(); var goals = new List<TuneGoal>(); int iterations = 30;
        foreach (string raw in File.ReadAllLines(file))
        {
            int hash = raw.IndexOf('#');
            string line = (hash >= 0 ? raw.Substring(0, hash) : raw).Trim();
            if (line.Length == 0) continue;
            string[] t = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (t[0] == "param" && t.Length == 4)
            {
                var p = new TuneParam { Path = t[1], Value = double.Parse(t[3], CultureInfo.InvariantCulture), Whole = t[2].IndexOf('.') == t[2].IndexOf("..", StringComparison.Ordinal) && t[2].LastIndexOf('.') == t[2].IndexOf("..", StringComparison.Ordinal) + 1 && t[3].IndexOf('.') < 0 };
                Range(t[2], line, out p.Low, out p.High);
                if (double.IsInfinity(p.Low) || double.IsInfinity(p.High)) throw new ArgumentException("'" + line + "': a param needs both ends of its range");
                if (p.Value < p.Low || p.Value > p.High) throw new ArgumentException("'" + line + "': the starting value is outside the range");
                ps.Add(p);
            }
            else if (t[0] == "goal" && t.Length == 3) { var g = new TuneGoal { Metric = t[1] }; Range(t[2], line, out g.Low, out g.High); goals.Add(g); }
            else if (t[0] == "iterations" && t.Length == 2) iterations = int.Parse(t[1], CultureInfo.InvariantCulture);
            else throw new ArgumentException(file + ": '" + line + "' is not  param path low..high start,  goal metric low..high  or  iterations N");
        }
        if (ps.Count == 0 || goals.Count == 0) throw new ArgumentException(file + ": needs at least one param and one goal");

        Func<List<TuneParam>, Dictionary<string, double>> evaluate = cur =>
        {
            var sets = new List<string>(baseSets); foreach (var p in cur) sets.Add(Format(p));
            string[] arr = sets.ToArray();
            var all = new Row[todo.Count * 2];
            System.Threading.Tasks.Parallel.For(0, all.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = jobs }, k =>
            {
                int[] m = todo[k % todo.Count];
                all[k] = Play((Landform)m[0], m[1], m[2], terrainSeed, players, false, arr, k < todo.Count ? "mindless" : "skilled");
            });
            var mind = new Row[todo.Count]; var skill = new Row[todo.Count];
            Array.Copy(all, 0, mind, 0, todo.Count); Array.Copy(all, todo.Count, skill, 0, todo.Count);
            var d = new Dictionary<string, double>(); double mk = 0, mkd = 0;
            foreach (var kv in Metrics(mind, players)) { if (kv.Key == "player_kills") mk = kv.Value; if (kv.Key == "kills_per_death") mkd = kv.Value; }
            foreach (var kv in Metrics(skill, players)) d[kv.Key] = kv.Value;
            d["mindless_kills_pct"] = d["player_kills"] > 0 ? 100.0 * mk / d["player_kills"] : 0;
            d["mindless_kd_pct"] = d["kills_per_death"] > 0 ? 100.0 * mkd / d["kills_per_death"] : 0;
            return d;
        };

        Console.WriteLine("auto-tune: " + ps.Count + " params, " + goals.Count + " goals, " + iterations + " iterations, " + todo.Count * 2 + " matches per iteration (" + jobs + " at a time)");
        var csv = new StringBuilder();
        csv.Append("iteration,kept,loss"); foreach (var p in ps) csv.Append("," + p.Path); foreach (var g in goals) csv.Append("," + g.Metric); csv.AppendLine();
        Action<int, bool, double, List<TuneParam>, Dictionary<string, double>> log = (it, kept, loss, cur, m) =>
        {
            csv.Append(it + "," + (kept ? 1 : 0) + "," + loss.ToString("F4"));
            foreach (var p in cur) csv.Append("," + Format(p).Substring(p.Path.Length + 1));
            foreach (var g in goals) csv.Append("," + m[g.Metric].ToString("F1"));
            csv.AppendLine();
            var sb = new StringBuilder(string.Format("{0,3} {1} loss {2,7:F4} |", it, kept ? "keep" : "    ", loss));
            foreach (var g in goals) sb.Append(" " + g.Metric + " " + m[g.Metric].ToString("F1"));
            Console.WriteLine(sb.ToString());
        };
        var first = evaluate(ps);
        foreach (var g in goals) if (!first.ContainsKey(g.Metric)) throw new ArgumentException(file + ": no metric named '" + g.Metric + "'");
        var best = first; double bestLoss = Loss(goals, first);
        var start = new List<string>(); foreach (var p in ps) start.Add(Format(p));
        log(0, true, bestLoss, ps, first);
        var rng = new Random(12345);
        for (int it = 1; it <= iterations && bestLoss > 0; it++)
        {
            var p = ps[rng.Next(ps.Count)];
            double old = p.Value, step = (TuneStepStart + (TuneStepEnd - TuneStepStart) * it / iterations) * (p.High - p.Low);
            double next = Math.Max(p.Low, Math.Min(p.High, old + (rng.Next(2) == 0 ? -1 : 1) * step * (0.5 + rng.NextDouble())));
            if (p.Whole) next = Math.Round(next);
            if (next == old) { it--; continue; }
            p.Value = next;
            var m = evaluate(ps); double loss = Loss(goals, m);
            bool keep = loss < bestLoss;
            log(it, keep, loss, ps, m);
            if (keep) { best = m; bestLoss = loss; } else p.Value = old;
        }

        Console.WriteLine();
        Console.WriteLine(bestLoss == 0 ? "all goals met" : "best found (not every goal is met):");
        foreach (var g in goals)
        {
            double v = best[g.Metric]; bool ok = v >= g.Low && v <= g.High;
            Console.WriteLine("  " + g.Metric.PadRight(22) + first[g.Metric].ToString("F1").PadLeft(8) + " -> " + v.ToString("F1").PadLeft(8) + "   goal " + (double.IsInfinity(g.Low) ? "" : g.Low.ToString("0.#")) + ".." + (double.IsInfinity(g.High) ? "" : g.High.ToString("0.#")) + (ok ? "  ok" : "  OUTSIDE"));
        }
        var outText = new StringBuilder();
        outText.AppendLine("# 自动调参的结果（" + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "，" + file + "）。格式与 tuning/pve-candidate.txt 相同：可以直接试玩、再跑 pve-autotest 对比。");
        outText.AppendLine("# 离目标的差距：" + bestLoss.ToString("F4") + "（0 为全部达标）。每行后面是调之前的值。");
        Console.WriteLine("values:");
        for (int k = 0; k < ps.Count; k++)
        {
            Console.WriteLine("  " + Format(ps[k]) + "   (was " + start[k].Substring(ps[k].Path.Length + 1) + ")");
            outText.AppendLine(Format(ps[k]) + "   # 原来 " + start[k].Substring(ps[k].Path.Length + 1));
        }
        foreach (string b in baseSets) outText.AppendLine(b + "   # 基础覆盖（调参时一直带着）");
        if (outFile != null) { File.WriteAllText(outFile, outText.ToString()); Console.WriteLine("written: " + outFile); }
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, "p1k_pve_tune_" + (label.Length > 0 ? label + "_" : "") + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, csv.ToString());
        Console.WriteLine("saved: " + path);
        return bestLoss == 0 ? 0 : 2;
    }
}
