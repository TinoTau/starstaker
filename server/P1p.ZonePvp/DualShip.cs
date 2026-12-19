// 双船的自动对局（设计文档 V0.27.6 第一百五十节；双船迁移第四步）：规则集 pvp-dualship，代打打完整局。
// 和产区 PvP 的整局量法（Program.cs）同一份办法：双方各按一档对手档案配齐、每方 1 到 4 人，每方一个投运兵舱的代打指挥、一个机器人指挥。
// 量：谁赢、怎么分出来的（船被打掉、决战全灭、平局）、用时、两艘船各剩几成、哪一艘船第一次挨打是什么时候、双方机器人各损失几台、双方玩家各倒下几次。
// 用法：dotnet run -c Release -- dualship [--a skilled] [--b skilled] [--players 2] [--matches 10] [--seed 1] [--max-seconds 1800] [--landforms flat,plain,...] [--set 路径=值]... [--label 名字] [--out 目录]
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;

static class DualShip
{
    sealed class Tally : IEventSink
    {
        public Simulation Sim; public int[] RobotsLost = new int[2], PlayersDown = new int[2]; public int Pods; public float FirstShipHit = -1f; public Dictionary<string, float[]> ShipHits;
        public void OnEvent(in MatchEvent e)
        {
            if (e.Type == MatchEventType.PodCalled) Pods++;
            if (ShipHits != null && e.Type == MatchEventType.Hit && e.B >= 0 && Sim.IsPveShip(e.B) && e.V > 0f)
            {
                // 船挨的伤害按出手的是谁分开记（DUALSHIP_SHIPS=1）：没有出手者、玩家拿的哪种主武器、机器人拿的哪种
                string who = e.A < 0 ? "no source" : Sim.E[e.A].Kind + " " + Sim.Rules.Units[Sim.E[e.A].Unit].Name;
                float[] sum; if (!ShipHits.TryGetValue(who, out sum)) ShipHits[who] = sum = new float[3];
                sum[0] += e.V; sum[1]++; if (e.V > sum[2]) sum[2] = e.V;
            }
            if (e.Type != MatchEventType.Kill || e.B < 0 || Sim.E[e.B].Faction >= 2) return;
            if (Sim.E[e.B].Kind == EntityKind.Robot && !Sim.Showdown) RobotsLost[Sim.E[e.B].Faction]++;   // 决战时报废的不算损失
            else if (Sim.E[e.B].Kind == EntityKind.Player) PlayersDown[Sim.E[e.B].Faction]++;
        }
    }

    static readonly bool shipTrace = Environment.GetEnvironmentVariable("DUALSHIP_SHIPS") == "1";

    public static int Run(string[] args)
    {
        string a = "skilled", b = "skilled", label = "", outDir = null, landforms = null, ruleSet = "pvp-dualship"; /* --rules pvp-squad：战术小队（没有机器人，多一种赢法：占旗） */ int players = 2, matches = 10, seed = 1; double maxSeconds = 1800;
        var sets = new List<string>();
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            string v = args[i + 1];
            if (args[i] == "--a") a = v;
            else if (args[i] == "--b") b = v;
            else if (args[i] == "--rules") ruleSet = v;
            else if (args[i] == "--players") players = int.Parse(v);
            else if (args[i] == "--matches") matches = int.Parse(v);
            else if (args[i] == "--seed") seed = int.Parse(v);
            else if (args[i] == "--max-seconds") maxSeconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--landforms") landforms = v;
            else if (args[i] == "--set") sets.Add(v);
            else if (args[i] == "--label") label = v;
            else if (args[i] == "--out") outDir = v;
            else throw new ArgumentException("unknown option " + args[i]);
        }
        if (landforms != null) sets.Add("Squad.Landforms=" + landforms);
        var pa = OpponentProfiles.Find(a); var pb = OpponentProfiles.Find(b);
        Console.WriteLine(ruleSet + " | " + players + "v" + players + " | side 0 " + pa.Name + " vs side 1 " + pb.Name + " | " + matches + " matches | " + (sets.Count > 0 ? string.Join(" ", sets) : "default rules") + (label.Length > 0 ? " | " + label : ""));
        Console.WriteLine("seed   landform     winner how        time  ship0% ship1% 1st-hit  lost0 lost1 down0 down1 pods");
        var csv = new StringBuilder("label,tuning,side0,side1,players,seed,landform,winner,how,seconds,ship0_pct,ship1_pct,first_ship_hit_s,robots_lost_0,robots_lost_1,players_down_0,players_down_1,pods,showdown\n");
        var times = new List<float>(); int[] wins = new int[2]; int draws = 0, unfinished = 0, byShip = 0, byWipe = 0, byFlag = 0; double firstHit = 0; int firstHits = 0;
        for (int m = 0; m < matches; m++)
        {
            int s = seed + m * 7919;
            var rules = MatchRuleSet.Create(ruleSet, new MatchParams { Seed = s, Party = players, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = sets.ToArray() });
            var sim = new Simulation(rules);
            bool pods = rules.Factions[0].HasPods;
            if (pods && pa.EnhancedRobots > 0) sim.SetRoster(0, OpponentProfiles.Roster(pa, s));
            if (pods && pb.EnhancedRobots > 0) sim.SetRoster(1, OpponentProfiles.Roster(pb, s + 1));
            var tally = new Tally { Sim = sim, ShipHits = shipTrace ? new Dictionary<string, float[]>() : null }; sim.Events = tally;
            var from = new BotDifficulty { UseGrowth = true, Pathfind = true };
            var brains = new List<IController>(); var views = new List<WorldView>(); var pick = new Rng(s * 31 + 5);
            for (int k = 0; k < players; k++)
            {
                int unit = MatchRuleSet.PlayerUnits[(s / 7919 + k) % MatchRuleSet.PlayerUnits.Length];   // 两边第 k 个席位同一种主武器
                for (int f = 0; f < 2; f++)
                {
                    var profile = f == 0 ? pa : pb;
                    int e = sim.JoinPlayer(f, unit);
                    if (e < 0) throw new InvalidOperationException("seat " + k + " of side " + f + " could not join");
                    OpponentProfiles.Dress(sim, e, profile, unit, pick);
                    brains.Add(new BotIndividual(e, profile.Style(from), 7919 * (e + 1) + s)); views.Add(new WorldView(sim, f));
                }
            }
            for (int f = 0; f < 2 && pods; f++)
            {
                brains.Add(new BotCommander(-1, sim.Terrain.ShipSpotOf(1 - f))); views.Add(new WorldView(sim, f));
                brains.Add(new RobotCommander()); views.Add(new WorldView(sim, f));
            }
            int ticks = (int)(maxSeconds * rules.TickHz);
            for (int t = 0; t < ticks && !sim.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], sim);
                sim.Step();
                // 环境变量 DUALSHIP_SHIPS=1：有船挨过打以后每 2 秒一行——两艘船的血、每艘船 25 米内对方的机器人和玩家各几个
                if (shipTrace && tally.FirstShipHit >= 0f && sim.MatchTick % (2 * rules.TickHz) == 0)
                {
                    var line = new StringBuilder("  t " + sim.MatchTick / rules.TickHz);
                    for (int f = 0; f < 2; f++)
                    {
                        int ship = sim.PveShipOf(f), robots = 0, men = 0;
                        for (int e = 0; e < sim.Count; e++)
                            if (sim.E[e].Alive && sim.E[e].Deployed && sim.E[e].Faction == 1 - f && Vec2.DistSq(sim.E[e].M.Pos, sim.E[ship].M.Pos) < 625f) { if (sim.E[e].Kind == EntityKind.Robot) robots++; else if (sim.E[e].Kind == EntityKind.Player) men++; }
                        line.Append("  ship" + f + " " + sim.E[ship].Shield.ToString("F0") + " (foes near: robots " + robots + ", players " + men + ")");
                    }
                    Console.WriteLine(line);
                }
                if (tally.FirstShipHit < 0f && (sim.E[sim.PveShipOf(0)].Shield < sim.MaxShieldOf(sim.PveShipOf(0)) || sim.E[sim.PveShipOf(1)].Shield < sim.MaxShieldOf(sim.PveShipOf(1)))) tally.FirstShipHit = sim.MatchTick / (float)rules.TickHz;
            }
            if (shipTrace) foreach (var kv in tally.ShipHits) Console.WriteLine("  ships hit by " + kv.Key + ": total " + kv.Value[0].ToString("F0") + " in " + kv.Value[1] + " hits, biggest " + kv.Value[2].ToString("F0"));
            float sec = sim.MatchTick / (float)rules.TickHz;
            var left = new float[2]; bool shipDown = false;
            for (int f = 0; f < 2; f++) { int ship = sim.PveShipOf(f); left[f] = sim.E[ship].Alive ? 100f * sim.E[ship].Shield / sim.MaxShieldOf(ship) : 0f; if (!sim.E[ship].Alive) shipDown = true; }
            string winner = !sim.Ended ? "-" : sim.Winner < 0 ? "draw" : "side" + sim.Winner;
            string how = !sim.Ended ? "unfinished" : sim.Winner < 0 ? "draw" : shipDown ? "ship" : sim.WonBy == WinReason.FlagHeld ? "flag" : "wipe";
            Console.WriteLine(string.Format("{0,-6} {1,-12} {2,-6} {3,-10} {4,4:F0}  {5,5:F0}  {6,5:F0}  {7,6:F0}  {8,5} {9,5} {10,5} {11,5} {12,4}", s, rules.Landform, winner, how, sec, left[0], left[1], tally.FirstShipHit,
                tally.RobotsLost[0], tally.RobotsLost[1], tally.PlayersDown[0], tally.PlayersDown[1], tally.Pods));
            csv.Append(label).Append(',').Append(string.Join(" ", sets)).Append(',').Append(pa.Name).Append(',').Append(pb.Name).Append(',').Append(players).Append(',').Append(s).Append(',').Append(rules.Landform).Append(',')
               .Append(winner).Append(',').Append(how).Append(',').Append(sec.ToString("F1")).Append(',').Append(left[0].ToString("F1")).Append(',').Append(left[1].ToString("F1")).Append(',').Append(tally.FirstShipHit.ToString("F1")).Append(',')
               .Append(tally.RobotsLost[0]).Append(',').Append(tally.RobotsLost[1]).Append(',').Append(tally.PlayersDown[0]).Append(',').Append(tally.PlayersDown[1]).Append(',').Append(tally.Pods).Append(',').Append(sim.Showdown ? 1 : 0).Append('\n');
            if (tally.FirstShipHit >= 0f) { firstHit += tally.FirstShipHit; firstHits++; }
            if (!sim.Ended) { unfinished++; continue; }
            times.Add(sec);
            if (sim.Winner < 0) draws++; else { wins[sim.Winner]++; if (shipDown) byShip++; else if (how == "flag") byFlag++; else byWipe++; }
        }
        times.Sort();
        if (shipTrace) Console.WriteLine();
        int under5 = 0, under10 = 0; double total = 0;
        foreach (float t in times) { total += t; if (t < 300f) under5++; if (t < 600f) under10++; }
        Console.WriteLine();
        Console.WriteLine(string.Format("side0 {0}  side1 {1}  draw {2}  unfinished {3} | by ship {4}  by wipe {5} | time avg {6:F0} s  median {7:F0} s  shortest {8:F0} s | ended before 5 min {9}/{10}, before 10 min {11}/{10} | first ship hit avg {12:F0} s",
            wins[0], wins[1], draws, unfinished, byShip, byWipe, times.Count > 0 ? total / times.Count : 0, times.Count > 0 ? times[times.Count / 2] : 0, times.Count > 0 ? times[0] : 0, under5, matches, under10, firstHits > 0 ? firstHit / firstHits : 0));
        if (byFlag > 0) Console.WriteLine("by flag " + byFlag);
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, "p1p_dualship_" + (label.Length > 0 ? label + "_" : "") + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.WriteAllText(path, csv.ToString());
            Console.WriteLine("saved: " + path);
        }
        return 0;
    }
}
