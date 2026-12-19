// 产区 PvP 自动对局（方案第四步；设计文档 V0.27.6 第九十节、第九十七节）：代打打完整局，直到分出胜负。
// 双方各按一档“对手档案”（OpponentProfiles：主武器、肉鸽等级、一身装备、打法）配齐，每方 1 到 4 人、人数一样（TPL-R80）；每方一个投运兵舱的代打指挥、一个调度机器人的自动指挥。
// 量：谁赢、怎么赢的（外墙全毁、船被打掉、决战全灭）、用时、外墙还剩几段、堡垒还剩几成、船还剩几成、双方机器人各损失几台、双方玩家各倒下几次、掉了几个元素。
// 用法：dotnet run -c Release -- --attack skilled --defend skilled [--players 2] [--matches 10] [--seed 1] [--max-seconds 1800] [--landform Plain] [--set 路径=值]... [--label 名字] [--out 目录]
//       --attack、--defend 可以写 all：六档各跑一遍（两个都写 all 就是 6×6）。
// 输出：每局一行，每一组一行汇总；--out 给了目录就另存一份 CSV。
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
        public Simulation Sim; public int[] RobotsLost, PlayersDown; public int Elements, Pods; public Trace Trace;
        public void OnEvent(in MatchEvent e)
        {
            if (Trace != null) Trace.OnEvent(Sim, e);
            if (e.Type == MatchEventType.ElementDropped) Elements++;
            if (e.Type == MatchEventType.PodCalled) Pods++;
            if (e.Type != MatchEventType.Kill || e.B < 0 || Sim.E[e.B].Faction >= RobotsLost.Length) return;
            if (Sim.E[e.B].Kind == EntityKind.Robot && !Sim.Showdown) RobotsLost[Sim.E[e.B].Faction]++;   // 决战时报废的不算损失
            else if (Sim.E[e.B].Kind == EntityKind.Player) PlayersDown[Sim.E[e.B].Faction]++;
        }
    }

    sealed class Sum { public int N, AttWins, DefWins, Unfinished, Walls, Ship, Wipe; public double Sec, WallsLeft, Fort, ShipLeft, LostA, LostD; }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        if (args.Length > 0 && args[0] == "surround") return Surround.Run(args);
        if (args.Length > 0 && args[0] == "dualship") return DualShip.Run(args);   // 双船的整局（DualShip.cs）   // 另一种量法：单个玩家被一舱机器人围住（Surround.cs）
        string attack = "skilled", defend = "skilled", label = "", outDir = null; int players = 2, matches = 10, seed = 1; double maxSeconds = 1800; Landform landform = Landform.Plain;
        var sets = new List<string>();
        trace = Array.IndexOf(args, "--trace") >= 0; args = Array.FindAll(args, a => a != "--trace");
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            string v = args[i + 1];
            if (args[i] == "--attack") attack = v;
            else if (args[i] == "--defend") defend = v;
            else if (args[i] == "--players") players = int.Parse(v);
            else if (args[i] == "--matches") matches = int.Parse(v);
            else if (args[i] == "--seed") seed = int.Parse(v);
            else if (args[i] == "--max-seconds") maxSeconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--landform") landform = (Landform)Enum.Parse(typeof(Landform), v, true);
            else if (args[i] == "--set") sets.Add(v);
            else if (args[i] == "--label") label = v;
            else if (args[i] == "--out") outDir = v;
            else throw new ArgumentException("unknown option " + args[i]);
        }
        var attackers = Profiles(attack); var defenders = Profiles(defend);
        var csv = new StringBuilder("label,tuning,attack,defend,players,landform,seed,winner,how,seconds,walls_left,fort_pct,ship_pct,robots_lost_att,robots_lost_def,players_down_att,players_down_def,pods,elements,showdown\n");
        Console.WriteLine("pvp-zone | " + players + "v" + players + " | " + landform + " | " + matches + " matches each | " + (sets.Count > 0 ? string.Join(" ", sets) : "default rules") + (label.Length > 0 ? " | " + label : ""));
        var lines = new List<string>();
        foreach (var pa in attackers)
            foreach (var pd in defenders)
            {
                Console.WriteLine();
                Console.WriteLine("attack " + pa.Name + " vs defend " + pd.Name);
                Console.WriteLine("seed   winner how        time  walls fort% ship%  lostA lostD downA downD pods elem");
                var sum = new Sum();
                for (int m = 0; m < matches; m++) One(pa, pd, players, landform, seed + m * 7919, maxSeconds, sets, label, csv, sum);
                string line = string.Format("{0,-9} {1,-9} att {2,2} def {3,2} unfinished {4,2} | walls {5,2} ship {6,2} wipe {7,2} | avg {8,5:F0} s  walls left {9,4:F1}  fort {10,3:F0}%  ship {11,3:F0}%  robots lost {12,5:F1} / {13,5:F1}",
                    pa.Name, pd.Name, sum.AttWins, sum.DefWins, sum.Unfinished, sum.Walls, sum.Ship, sum.Wipe, sum.N > 0 ? sum.Sec / sum.N : 0, sum.WallsLeft / matches, sum.Fort / matches, sum.ShipLeft / matches, sum.LostA / matches, sum.LostD / matches);
                lines.Add(line);
            }
        Console.WriteLine();
        Console.WriteLine("attack    defend    wins                         | decided by              | averages (time over decided matches)");
        foreach (string line in lines) Console.WriteLine(line);
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, "p1p_zone_pvp_" + (label.Length > 0 ? label + "_" : "") + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.WriteAllText(path, csv.ToString());
            Console.WriteLine("saved: " + path);
        }
        return 0;
    }

    static bool trace;   // --trace：每分钟一行过程（Trace.cs）

    static OpponentProfile[] Profiles(string name) { return name == "all" ? OpponentProfiles.All : new[] { OpponentProfiles.Find(name) }; }

    static void One(OpponentProfile pa, OpponentProfile pd, int players, Landform landform, int seed, double maxSeconds, List<string> sets, string label, StringBuilder csv, Sum sum)
    {
        var rules = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = seed, Landform = landform, TerrainSeed = 1 + seed % 7, Party = players, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = sets.ToArray() });
        var sim = new Simulation(rules); var p = rules.Pve;
        // 老手、满配带强化机器人（OpponentProfiles.Roster；和服务器上代打带的是同一份办法）
        if (pa.EnhancedRobots > 0) sim.SetRoster(p.Attackers, OpponentProfiles.Roster(pa, seed));
        if (pd.EnhancedRobots > 0) sim.SetRoster(p.Defenders, OpponentProfiles.Roster(pd, seed + 1));
        var tally = new Tally { Sim = sim, RobotsLost = new int[rules.Factions.Length], PlayersDown = new int[rules.Factions.Length] };
        if (trace) tally.Trace = new Trace();
        sim.Events = tally;
        var from = new BotDifficulty { UseGrowth = true, Pathfind = true };   // 和服务器上产区里的代打同一份底子；档案只改反应、瞄准、闪避、专打目标
        var brains = new List<IController>(); var views = new List<WorldView>();
        var pick = new Rng(seed * 31 + 5);
        for (int k = 0; k < players; k++)
        {
            int unit = MatchRuleSet.PlayerUnits[(seed / 7919 + k) % MatchRuleSet.PlayerUnits.Length];   // 两边第 k 个席位同一种主武器（档案定了主武器的除外）
            foreach (int f in new[] { p.Defenders, p.Attackers })
            {
                var profile = f == p.Attackers ? pa : pd;
                int e = sim.JoinPlayer(f, unit);
                if (e < 0) throw new InvalidOperationException("seat " + k + " of side " + f + " could not join");
                OpponentProfiles.Dress(sim, e, profile, unit, pick);
                brains.Add(new BotIndividual(e, profile.Style(from), 7919 * (e + 1) + seed)); views.Add(new WorldView(sim, f));
            }
        }
        foreach (int f in new[] { p.Defenders, p.Attackers })
        {
            brains.Add(new BotCommander(-1, sim.Terrain.FortCentre)); views.Add(new WorldView(sim, f));
            brains.Add(new RobotCommander()); views.Add(new WorldView(sim, f));
        }
        int ticks = (int)(maxSeconds * rules.TickHz);
        for (int t = 0; t < ticks && !sim.Ended; t++)
        {
            for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], sim);
            sim.Step();
            if (tally.Trace != null) tally.Trace.Step(sim);
        }
        float sec = sim.MatchTick / (float)rules.TickHz;
        int ship = sim.PveShipEntity; bool shipAlive = sim.E[ship].Alive;
        float shipPct = shipAlive ? 100f * sim.E[ship].Shield / sim.MaxShieldOf(ship) : 0f, fortPct = 100f * sim.DefenderFortLeft01();
        int walls = sim.OuterWallsStanding;
        // 怎么赢的：进攻方赢——外墙没了是“外墙全毁”，外墙还有是“决战全灭”；守方赢——船没了是“船被打掉”，船还在是“决战全灭”
        string winner = !sim.Ended ? "-" : sim.Winner == p.Attackers ? "att" : "def";
        string how = !sim.Ended ? "unfinished" : sim.Winner == p.Attackers ? (walls == 0 ? "walls" : "wipe") : (!shipAlive ? "ship" : "wipe");
        Console.WriteLine(string.Format("{0,-6} {1,-6} {2,-10} {3,4:F0}  {4,5} {5,5:F0} {6,5:F0}  {7,5} {8,5} {9,5} {10,5} {11,4} {12,4}", seed, winner, how, sec, walls, fortPct, shipPct,
            tally.RobotsLost[p.Attackers], tally.RobotsLost[p.Defenders], tally.PlayersDown[p.Attackers], tally.PlayersDown[p.Defenders], tally.Pods, tally.Elements));
        csv.Append(label).Append(',').Append(string.Join(" ", sets)).Append(',').Append(pa.Name).Append(',').Append(pd.Name).Append(',').Append(players).Append(',').Append(landform).Append(',').Append(seed).Append(',')
           .Append(winner).Append(',').Append(how).Append(',').Append(sec.ToString("F1")).Append(',').Append(walls).Append(',').Append(fortPct.ToString("F1")).Append(',').Append(shipPct.ToString("F1")).Append(',')
           .Append(tally.RobotsLost[p.Attackers]).Append(',').Append(tally.RobotsLost[p.Defenders]).Append(',').Append(tally.PlayersDown[p.Attackers]).Append(',').Append(tally.PlayersDown[p.Defenders]).Append(',')
           .Append(tally.Pods).Append(',').Append(tally.Elements).Append(',').Append(sim.Showdown ? 1 : 0).Append('\n');
        sum.WallsLeft += walls; sum.Fort += fortPct; sum.ShipLeft += shipPct; sum.LostA += tally.RobotsLost[p.Attackers]; sum.LostD += tally.RobotsLost[p.Defenders];
        if (!sim.Ended) { sum.Unfinished++; return; }
        sum.N++; sum.Sec += sec;
        if (sim.Winner == p.Attackers) sum.AttWins++; else sum.DefWins++;
        if (how == "walls") sum.Walls++; else if (how == "ship") sum.Ship++; else sum.Wipe++;
    }
}
