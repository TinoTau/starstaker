// 机器人自动对战（P1e）：让机器人用五种武器互相打，按武器统计战果，用来调数值和连招。
// 每场 4 对 4（壳中斗与迷你星球为四队各 4 人），各队的武器组合逐场轮换，保证每种武器上场次数相同。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;

static class Program
{
    static readonly int[] Units = MatchRuleSet.PlayerUnits;
    static readonly string[] Names = { "rifle", "sword", "laser", "grenade", "hammer" };

    sealed class Stat
    {
        public int Slots, Kills, Deaths, Hits, Dodged, Staggers, StaggerRefused, Staggered;
        public double Damage, StaggerSec;
        public int[] Finishers = new int[4];
        // “谁削的血”（--softened）：这种武器打出的伤害里，落在“最后被自己打死的人”身上的、落在“最后被别人打死的人”身上的；
        // 自己的击杀里，死者这条命挨的伤害有多大比例是击杀者本人打的（累加，除以击杀数是平均）；击杀者本人打的不到一半的击杀有多少
        public double OwnKillDamage, OthersKillDamage, KillerShareSum; public int Pickups;
        public double[] SoftenedFor = new double[5]; // 削了血、最后被第 k 种武器的人打死的那部分伤害
    }

    sealed class Sink : IEventSink
    {
        public Simulation Sim; public Stat[] S;
        // 每个人这条命挨的伤害：按出手的实体记（死了清零）
        readonly Dictionary<int, Dictionary<int, double>> life = new Dictionary<int, Dictionary<int, double>>();
        static int Idx(int unit) { return Array.IndexOf(Units, unit); }
        public void OnEvent(in MatchEvent e)
        {
            int a = e.A >= 0 && e.A < Sim.E.Length ? Idx(Sim.E[e.A].Unit) : -1;
            int b = e.B >= 0 && e.B < Sim.E.Length ? Idx(Sim.E[e.B].Unit) : -1;
            switch (e.Type)
            {
                case MatchEventType.Kill:
                    if (a >= 0) S[a].Kills++; if (b >= 0) S[b].Deaths++;
                    Dictionary<int, double> took;
                    if (life.TryGetValue(e.B, out took))
                    {
                        double all = 0, own = 0;
                        foreach (var kv in took) { all += kv.Value; if (kv.Key == e.A) own += kv.Value; }
                        foreach (var kv in took)
                        {
                            int w = Idx(Sim.E[kv.Key].Unit);
                            if (w < 0) continue;
                            if (kv.Key == e.A) S[w].OwnKillDamage += kv.Value;
                            else { S[w].OthersKillDamage += kv.Value; if (a >= 0) S[w].SoftenedFor[a] += kv.Value; }
                        }
                        if (a >= 0 && all > 0) { S[a].KillerShareSum += own / all; if (own < 0.5 * all) S[a].Pickups++; }
                        took.Clear();
                    }
                    break;
                case MatchEventType.Hit:
                    if (a < 0) break;
                    if (e.D == (int)HitVerdict.Hit)
                    {
                        S[a].Hits++; S[a].Damage += e.V;
                        if (e.B >= 0) { Dictionary<int, double> t; if (!life.TryGetValue(e.B, out t)) life[e.B] = t = new Dictionary<int, double>(); double v; t.TryGetValue(e.A, out v); t[e.A] = v + e.V; }
                    }
                    else if (e.D == (int)HitVerdict.Dodged) S[a].Dodged++;
                    break;
                case MatchEventType.Stagger:
                    if (a < 0) break;
                    if (e.V > 0f) { S[a].Staggers++; S[a].StaggerSec += e.V; if (b >= 0) S[b].Staggered++; } else S[a].StaggerRefused++;
                    break;
                case MatchEventType.Finisher: if (a >= 0) S[a].Finishers[Math.Min(3, e.B)]++; break;
            }
        }
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        int matches = 20; double seconds = 300; string arena = "cage"; string outDir = "results"; bool softened = false;
        for (int i = 0; i < args.Length; i += 2)
        {
            if (args[i] == "--softened") { softened = true; i--; continue; } // 另外打印“谁削的血”两张表（默认不打印：基线比对用的输出不变）
            if (i + 1 >= args.Length) break;
            if (args[i] == "--matches") matches = int.Parse(args[i + 1]);
            else if (args[i] == "--seconds") seconds = double.Parse(args[i + 1], CultureInfo.InvariantCulture);
            else if (args[i] == "--arena") arena = args[i + 1];
            else if (args[i] == "--out") outDir = args[i + 1];
        }
        var stats = new Stat[Units.Length];
        for (int i = 0; i < stats.Length; i++) stats[i] = new Stat();
        double simSeconds = 0;
        for (int m = 0; m < matches; m++)
        {
            // cage（空间站公共大厅的八角笼，默认）、shell、planet 是三个基线用的名字（每方 4 人，基线用）；别的按规则集的名字开（每方人数按规则集），名字不认识就报错。
            // 2026-12-10 之前别的名字会悄悄当成八角笼跑，结果看上去是那个模式的、其实不是
            bool named = arena != "cage" && arena != "shell" && arena != "planet";
            var rules = arena == "shell" ? MatchRuleSet.SphereArena() : arena == "planet" ? MatchRuleSet.PlanetArena() : arena == "cage" ? MatchRuleSet.Station()
                : MatchRuleSet.Create(arena, new MatchParams { Seed = 1000 + m * 7919, DynamicJoin = true, LagCompMaxMs = 350f });
            rules.Seed = 1000 + m * 7919;
            // 八角笼的基线（STN-R27）：就是空间站公共大厅里的那只笼子，代打不穿装备、肉鸽 0 级（不给笼子里的满级）。红蓝各 4 人直接放到笼子里各自的出生点
            bool cage = arena == "cage";
            if (cage) rules.StationCageBare = true;
            var sim = new Simulation(rules);
            var sink = new Sink { Sim = sim, S = stats };
            sim.Events = sink;
            var brains = new List<IController>(); var views = new List<WorldView>();
            var diff = new BotDifficulty();
            int n = 0;
            var cageSide = new List<int>();   // 笼子基线：每个代打是哪一方（走出了笼子、被移出了，就放回自己那一方的出生点，ARE-32 可以立刻再进）
            for (int f = 0; f < (cage ? 2 : rules.Factions.Length); f++)
                for (int k = 0; k < (named ? rules.Factions[f].Players : 4); k++)
                {
                    int u = (m + f * 2 + k) % Units.Length;
                    int side = cage ? StationLayout.Red + f : f;
                    int e = sim.JoinPlayer(cage ? StationLayout.Visitors : f, Units[u]);
                    if (e < 0) continue;
                    if (cage) { sim.EnterCage(e, side); cageSide.Add(side); }
                    stats[u].Slots++;
                    brains.Add(new BotIndividual(e, diff, 7919 * (e + 1) + m * 31 + n++));
                    views.Add(new WorldView(sim, side));
                }
            // 有运兵舱的模式：和服务器一样，每一方有投放运兵舱的指挥和机器人的自动指挥（PVE-122）
            for (int f = 0; f < rules.Factions.Length; f++)
            {
                if (!rules.Factions[f].HasPods) continue;
                int anchor = -1;
                for (int i = 0; i < sim.Count; i++) if (sim.E[i].Kind == EntityKind.Player && sim.E[i].Faction == f && sim.E[i].Deployed) { anchor = i; break; }
                if (anchor < 0) continue;
                brains.Add(new BotCommander(anchor, new Vec2(rules.ArenaSize * 0.5f, rules.ArenaSize * 0.5f))); views.Add(new WorldView(sim, f));
                brains.Add(new RobotCommander()); views.Add(new WorldView(sim, f));
            }
            int ticks = (int)(seconds * rules.TickHz);
            for (int t = 0; t < ticks; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], sim);
                sim.Step();
                if (cage) for (int i = 0; i < cageSide.Count; i++) { int e = sim.SlotEntity[i]; if (sim.E[e].Deployed && sim.E[e].Faction == StationLayout.Visitors) sim.EnterCage(e, cageSide[i]); }
            }
            simSeconds += seconds;
        }

        var sb = new StringBuilder();
        sb.AppendLine("weapon,slots,kills,deaths,kd,damage_per_min,hits,dodged_pct,finishers_1,finishers_2,finishers_3,staggers_caused,avg_stagger_sec,stagger_refused,times_staggered");
        Console.WriteLine("bot battle | arena " + arena + " | " + matches + " matches x " + seconds + " s");
        Console.WriteLine("weapon    slots  kills deaths   K/D  dmg/min   hits dodged% | finishers 1/2/3 layers | staggers  avg s  refused | was staggered");
        for (int i = 0; i < Units.Length; i++)
        {
            var s = stats[i];
            double min = Math.Max(1e-9, s.Slots * (simSeconds / matches) / 60.0);
            double kd = s.Deaths > 0 ? (double)s.Kills / s.Deaths : 0;
            double dg = s.Hits + s.Dodged > 0 ? 100.0 * s.Dodged / (s.Hits + s.Dodged) : 0;
            double avg = s.Staggers > 0 ? s.StaggerSec / s.Staggers : 0;
            Console.WriteLine(string.Format("{0,-8} {1,6} {2,6} {3,6} {4,5:F2} {5,8:F0} {6,6} {7,7:F1} | {8,6} {9,6} {10,6}  | {11,8} {12,6:F2} {13,8} | {14,8}",
                Names[i], s.Slots, s.Kills, s.Deaths, kd, s.Damage / min, s.Hits, dg, s.Finishers[1], s.Finishers[2], s.Finishers[3], s.Staggers, avg, s.StaggerRefused, s.Staggered));
            sb.AppendLine(string.Join(",", Names[i], s.Slots, s.Kills, s.Deaths, kd.ToString("F2"), (s.Damage / min).ToString("F0"), s.Hits, dg.ToString("F1"),
                s.Finishers[1], s.Finishers[2], s.Finishers[3], s.Staggers, avg.ToString("F2"), s.StaggerRefused, s.Staggered));
        }
        if (softened)
        {
            Console.WriteLine();
            Console.WriteLine("who softened | damage a weapon dealt to victims this life, split by who finally killed them");
            Console.WriteLine("weapon     kills  killer's own share  kills where killer dealt <50%  | dmg on own kills  dmg on others' kills  wasted on others %");
            for (int i = 0; i < Units.Length; i++)
            {
                var s = stats[i];
                double led = s.OwnKillDamage + s.OthersKillDamage;
                Console.WriteLine(string.Format("{0,-8} {1,7} {2,18:F0}% {3,22} ({4,3:F0}%) | {5,16:F0} {6,21:F0} {7,18:F0}%",
                    Names[i], s.Kills, s.Kills > 0 ? 100.0 * s.KillerShareSum / s.Kills : 0, s.Pickups, s.Kills > 0 ? 100.0 * s.Pickups / s.Kills : 0, s.OwnKillDamage, s.OthersKillDamage, led > 0 ? 100.0 * s.OthersKillDamage / led : 0));
            }
            Console.WriteLine();
            Console.WriteLine("damage on victims that someone else finished: row = who softened, column = whose kill it became");
            Console.WriteLine("softener   " + string.Join("", Array.ConvertAll(Names, n => n.PadLeft(9))));
            for (int i = 0; i < Units.Length; i++)
                Console.WriteLine(Names[i].PadRight(11) + string.Join("", Array.ConvertAll(stats[i].SoftenedFor, v => v.ToString("F0").PadLeft(9))));
        }
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, "p1e_bot_battle_" + arena + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine("saved: " + path);
        return 0;
    }
}
