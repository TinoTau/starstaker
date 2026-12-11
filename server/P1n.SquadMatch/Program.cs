// 战术小队自动对局（SQD-01 至 SQD-07）：代打打完整局，直到分出胜负。量：每种胜利方式出现的比例、对局时长、两边谁赢、船还剩多少、各占了多久的旗、击杀数。
// 每名代打进场时穿的是“代打队友的一身”（EquipRules.BotOutfit：副武器随机、那种副武器的一套 4 件、与主武器相符的特性项链），主武器按座位轮换，两边阵容相同。
// 用法：dotnet run -c Release -- --matches 20 [--max-seconds 1500] [--seed 1] [--set 路径=值]... [--ship-attack-every 3] [--defend-radius 25] [--label 名字] [--out 目录]
// 输出：每局一行，最后是汇总；--out 给了目录就另存一份 CSV。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;

static class Program
{
    sealed class Tally : IEventSink
    {
        public Simulation Sim; public int[] Kills;
        public void OnEvent(in MatchEvent e)
        {
            if (e.Type != MatchEventType.Kill || e.B < 0 || Sim.E[e.B].Kind != EntityKind.Player) return;
            if (e.A >= 0 && Sim.E[e.A].Kind == EntityKind.Player && Sim.E[e.A].Faction != Sim.E[e.B].Faction) Kills[Sim.E[e.A].Faction]++;
        }
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        int matches = 20, seed = 1, attackEvery = -1; double maxSeconds = 1500; float defend = -1f; int side1Players = -1; bool joinReverse = false; string ruleSet = "squad-4v4"; string label = "", outDir = null;
        var sets = new List<string>();
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            string v = args[i + 1];
            if (args[i] == "--matches") matches = int.Parse(v);
            else if (args[i] == "--max-seconds") maxSeconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--seed") seed = int.Parse(v);
            else if (args[i] == "--set") sets.Add(v);
            else if (args[i] == "--ship-attack-every") attackEvery = int.Parse(v);   // 每几名代打里有一名去打船；0 没有人专门打船
            else if (args[i] == "--defend-radius") defend = float.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--label") label = v;
            else if (args[i] == "--rules") ruleSet = v;
            else if (args[i] == "--side1-players") side1Players = int.Parse(v);   // 1 方只上这么多人（碾压局：人数不对等）   // squad-4v4（默认）或 dualship-4v4
            else if (args[i] == "--out") outDir = v;
            else if (args[i] == "--join-order") { if (v != "forward" && v != "reverse") throw new ArgumentException("--join-order is forward or reverse"); joinReverse = v == "reverse"; }
            else throw new ArgumentException("unknown option " + args[i]);
        }
        var csv = new StringBuilder("label,tuning,seed,winner,reason,seconds,ship0_pct,ship1_pct,flag0_s,flag1_s,kills0,kills1,showdown\n");
        var byReason = new Dictionary<string, int>(); var wins = new int[2]; double secSum = 0; int decided = 0;
        Console.WriteLine(ruleSet + " | " + matches + " matches | " + (sets.Count > 0 ? string.Join(" ", sets) : "default rules") + (label.Length > 0 ? " | " + label : ""));
        Console.WriteLine("seed   winner reason          time   ship0% ship1%  flag0  flag1  kills0 kills1");
        for (int m = 0; m < matches; m++)
        {
            int ms = seed + m * 7919;
            var rules = MatchRuleSet.Create(ruleSet, new MatchParams { Seed = ms, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = sets.ToArray() });
            var sim = new Simulation(rules);
            var tally = new Tally { Sim = sim, Kills = new int[rules.Factions.Length] };
            sim.Events = tally;
            var diff = new BotDifficulty { UseGrowth = true, Pathfind = true }; // 与服务器上战术小队房间的代打同一份设置（ArenaHost）
            if (attackEvery >= 0) diff.SquadShipAttackEvery = attackEvery;
            if (defend >= 0f) diff.SquadDefendRadius = defend;
            var brains = new List<IController>(); var views = new List<WorldView>();
            var pick = new Rng(ms * 31 + 5);
            for (int k = 0; k < rules.Factions[0].Players; k++)
            {
                // 两边第 k 个座位用同一种主武器、同一身装备：比的是出生的一侧与随机性，不是阵容
                int unit = MatchRuleSet.PlayerUnits[(m + k) % MatchRuleSet.PlayerUnits.Length];
                var outfit = rules.Equip.BotOutfit(unit, pick.Range(0, (int)SecondaryKind.Station + 1), pick.Range(0, 2), pick.Range(0, 5), pick.Range(0, 20));
                for (int j = 0; j < rules.Factions.Length; j++)
                {
                    // --join-order reverse：每个座位先让 1 方进场（实体编号在前），用来分辨“哪一方赢得多”是出生的一侧造成的还是进场先后造成的
                    int f = joinReverse ? rules.Factions.Length - 1 - j : j;
                    if (f == 1 && side1Players >= 0 && k >= side1Players) continue;
                    int e = sim.JoinPlayer(f, unit);
                    if (e < 0) throw new InvalidOperationException("seat " + k + " of side " + f + " could not join");
                    sim.Wear(e, Loadout.Parse(outfit.ToString()));
                    brains.Add(new BotIndividual(e, diff, 7919 * (e + 1) + ms)); views.Add(new WorldView(sim, f));
                }
            }
            // 有运兵舱的玩法（双船）：每方一个投放运兵舱的指挥、一个调度机器人的自动指挥，与服务器上的房间同一套（ArenaHost）
            for (int f = 0; f < rules.Factions.Length; f++)
            {
                if (!rules.Factions[f].HasPods) continue;
                int anchor = -1;
                for (int i = 0; i < sim.Count && anchor < 0; i++) if (sim.E[i].Kind == EntityKind.Player && sim.E[i].Faction == f) anchor = i;
                brains.Add(new BotCommander(anchor, new Vec2(rules.ArenaSize * 0.5f, rules.ArenaSize * 0.5f))); views.Add(new WorldView(sim, f));
                brains.Add(new RobotCommander()); views.Add(new WorldView(sim, f));
            }
            int ticks = (int)(maxSeconds * rules.TickHz);
            for (int t = 0; t < ticks && !sim.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], sim);
                sim.Step();
            }
            float sec = sim.SquadTick / (float)rules.TickHz;
            Func<int, float> ship = f => { int e = sim.ShipEntity[f]; return e >= 0 && sim.E[e].Alive ? 100f * sim.E[e].Shield / sim.MaxShieldOf(e) : 0f; };
            string reason = sim.Ended ? sim.WonBy.ToString() : "Unfinished";
            Console.WriteLine(string.Format("{0,-6} {1,-6} {2,-15} {3,5:F0}  {4,6:F0} {5,6:F0}  {6,5:F0}  {7,5:F0}  {8,6} {9,6}", ms, sim.Ended ? sim.Winner.ToString() : "-", reason, sec, ship(0), ship(1),
                sim.FlagHeldTicks[0] / (float)rules.TickHz, sim.FlagHeldTicks[1] / (float)rules.TickHz, tally.Kills[0], tally.Kills[1]));
            csv.Append(label).Append(',').Append(string.Join(" ", sets)).Append(',').Append(ms).Append(',').Append(sim.Ended ? sim.Winner : -1).Append(',').Append(reason).Append(',').Append(sec.ToString("F1")).Append(',')
               .Append(ship(0).ToString("F1")).Append(',').Append(ship(1).ToString("F1")).Append(',').Append((sim.FlagHeldTicks[0] / (float)rules.TickHz).ToString("F1")).Append(',').Append((sim.FlagHeldTicks[1] / (float)rules.TickHz).ToString("F1")).Append(',')
               .Append(tally.Kills[0]).Append(',').Append(tally.Kills[1]).Append(',').Append(sim.Showdown ? 1 : 0).Append('\n');
            int n; byReason.TryGetValue(reason, out n); byReason[reason] = n + 1;
            if (sim.Ended) { wins[sim.Winner]++; secSum += sec; decided++; }
        }
        Console.WriteLine();
        foreach (var kv in byReason) Console.WriteLine(string.Format("  {0,-15} {1,3} / {2}", kv.Key, kv.Value, matches));
        Console.WriteLine(string.Format("  side 0 won {0}, side 1 won {1}; average length of a decided match {2:F0} s", wins[0], wins[1], decided > 0 ? secSum / decided : 0));
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, "p1n_squad_match_" + (label.Length > 0 ? label + "_" : "") + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.WriteAllText(path, csv.ToString());
            Console.WriteLine("saved: " + path);
        }
        return 0;
    }
}
