// 套装对决（V0.27.2，EQP-17）：在一个 PvP 规则集里，让一方（A）带指定的副武器与套装，其余各方（B）带另一套，机器人代打，量 A 的击杀占比。
// 各方的主武器阵容相同（第 k 名玩家拿同一种主武器），A 是哪一方按局轮换，抵消出生点的差别。
// 用法：dotnet run -c Release -- --mode public-arena --matches 20 --seconds 300 --a mine:2:0 --b mine:0:0 [--set 路径=值]...
// 输出一行：模式、A、B、A 每人击杀、B 每人击杀、A 每人死亡、B 每人死亡、A 击杀占比相对“各方均分”的倍数（1.00 为持平）、A 拿到最多击杀的局数。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;

static class Program
{
    static readonly string[] SecNames = { "none", "mine", "smoke", "eye", "barrier", "station" };
    static readonly int[] Units = { MatchRuleSet.UnitRifle, MatchRuleSet.UnitSword, MatchRuleSet.UnitLaser, MatchRuleSet.UnitGrenade, MatchRuleSet.UnitHammer };

    sealed class Tally : IEventSink
    {
        public Simulation Sim; public int[] Kills, Deaths;
        public void OnEvent(in MatchEvent e)
        {
            if (e.Type != MatchEventType.Kill || e.B < 0 || Sim.E[e.B].Kind != EntityKind.Player) return;
            Deaths[Sim.E[e.B].Faction]++;
            if (e.A >= 0 && Sim.E[e.A].Kind == EntityKind.Player && Sim.E[e.A].Faction != Sim.E[e.B].Faction) Kills[Sim.E[e.A].Faction]++;
        }
    }

    static void Parse(string text, out int secondary, out int a, out int b)
    {
        var f = text.Split(':');
        int sk = f.Length == 3 ? Array.IndexOf(SecNames, f[0]) : -1;
        a = b = 0;
        if (sk < 0 || !int.TryParse(f[1], out a) || !int.TryParse(f[2], out b)) throw new ArgumentException("'" + text + "' is not secondary:setA:setB (secondaries: " + string.Join(", ", SecNames) + ")");
        secondary = sk - 1;
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        string mode = "public-arena", la = "none:0:0", lb = "none:0:0"; int matches = 20; double seconds = 300; int only = -1; float huntEyes = 0f; MainWeapon crossA = MainWeapon.None, crossB = MainWeapon.None;
        var sets = new List<string> { "Growth.Enabled=true" };
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            string v = args[i + 1];
            if (args[i] == "--mode") mode = v; else if (args[i] == "--matches") matches = int.Parse(v); else if (args[i] == "--seconds") seconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--a") la = v; else if (args[i] == "--b") lb = v; else if (args[i] == "--set") sets.Add(v);
            else if (args[i] == "--hunt-eyes") huntEyes = float.Parse(v, CultureInfo.InvariantCulture); // 代打玩家在这么近以内看见敌方真眼就先去打它（跳起来打、抬枪瞄准）
            else if (args[i] == "--a-cross") crossA = (MainWeapon)Enum.Parse(typeof(MainWeapon), v, true); else if (args[i] == "--b-cross") crossB = (MainWeapon)Enum.Parse(typeof(MainWeapon), v, true); // 这一方每人的主武器都移植这种武器的特性（自己就是这种的不移植）
            else if (args[i] == "--a-side") only = int.Parse(v); // 不对称的模式（突袭）：A 固定是哪一方
            else throw new ArgumentException("unknown option " + args[i]);
        }
        int secA, a2, a4, secB, b2, b4;
        Parse(la, out secA, out a2, out a4); Parse(lb, out secB, out b2, out b4);
        double killsA = 0, killsB = 0, deathsA = 0, deathsB = 0, seatsA = 0, seatsB = 0; int topA = 0, factions = 0;
        for (int m = 0; m < matches; m++)
        {
            var rules = MatchRuleSet.Create(mode, new MatchParams { Seed = 1000 + m * 7919, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = sets.ToArray() });
            var sim = new Simulation(rules);
            if (!sim.GrowthOn) throw new InvalidOperationException("rule set '" + mode + "' did not turn the growth line on");
            factions = 0;
            for (int f = 0; f < rules.Factions.Length; f++) if (rules.Factions[f].Players > 0) factions++;
            var tally = new Tally { Sim = sim, Kills = new int[rules.Factions.Length], Deaths = new int[rules.Factions.Length] };
            sim.Events = tally;
            int sideA = only >= 0 ? only : m % factions;
            var brains = new List<BotIndividual>(); var views = new List<WorldView>(); var seats = new int[rules.Factions.Length];
            var diff = new BotDifficulty { UseGrowth = true, HuntEyesRange = huntEyes };
            int n = 0;
            for (int f = 0; f < rules.Factions.Length; f++)
                for (int k = 0; k < rules.Factions[f].Players; k++)
                {
                    int e = sim.JoinPlayer(f, Units[(m + k) % Units.Length]);
                    if (e < 0) break;
                    if (f == sideA) sim.Equip(e, secA, a2, a4); else sim.Equip(e, secB, b2, b4);
                    sim.GiveCross(e, f == sideA ? crossA : crossB);
                    seats[f]++;
                    brains.Add(new BotIndividual(e, diff, 7919 * (e + 1) + m * 31 + n++));
                    views.Add(new WorldView(sim, f));
                }
            int ticks = (int)(seconds * rules.TickHz);
            for (int t = 0; t < ticks && !sim.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], sim);
                sim.Step();
            }
            bool top = true;
            for (int f = 0; f < rules.Factions.Length; f++)
            {
                if (seats[f] == 0) continue;
                if (f == sideA) { killsA += tally.Kills[f]; deathsA += tally.Deaths[f]; seatsA += seats[f]; }
                else { killsB += tally.Kills[f]; deathsB += tally.Deaths[f]; seatsB += seats[f]; if (tally.Kills[f] >= tally.Kills[sideA]) top = false; }
            }
            if (top) topA++;
        }
        double perA = killsA / Math.Max(1, seatsA), perB = killsB / Math.Max(1, seatsB);
        double edge = perB > 0 ? perA / perB : 0;
        Console.WriteLine(string.Join("\t", mode, la + (crossA != MainWeapon.None ? "+" + crossA : ""), lb + (crossB != MainWeapon.None ? "+" + crossB : ""), perA.ToString("F2"), perB.ToString("F2"), (deathsA / Math.Max(1, seatsA)).ToString("F2"), (deathsB / Math.Max(1, seatsB)).ToString("F2"), edge.ToString("F2"), topA + "/" + matches));
        return 0;
    }
}
