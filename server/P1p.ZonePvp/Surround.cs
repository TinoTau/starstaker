// 量法“单个玩家被一舱机器人围住”（TPL-R88：“PvP 机器人的强度应该是让单个玩家需要避开被围攻的”；V0.27.6 第一百零一、一百零二节）。
// 一名代打玩家（对手档案 × 五种主武器）站在堡垒外的空地上，对方的 N 台临时机器人围成一圈、奉命打他；量到玩家第一次倒下或机器人全灭为止。
// --enhanced N：这一圈里头 N 台换成强化机器人（守方名单里的，强化、肉鸽、主武器照 RobotForge 随机）；--kits 1：它们各带一个修理包（TPL-R102）。
// --forged N：这一圈里头 N 台是造出来、没强化的机器人。
// 用法：P1p.ZonePvp surround [--profile all|名字] [--robots 10] [--enhanced 0] [--kits 0] [--matches 5] [--seed 1] [--max-seconds 90] [--set 路径=数值]... [--out 目录]
// 代打不等于真人（它不会边打边退、不会绕掩体）；这张表量的是“站着硬打打不打得过”。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;

static class Surround
{
    const float RingRadius = 12f, AwayFromShip = 45f;

    public static int Run(string[] args)
    {
        string profile = "all", outDir = null; int robots = 10, matches = 5, seed = 1, enhanced = 0, kits = 0; double maxSeconds = 90;
        var sets = new List<string> { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" };
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            string v = args[i + 1];
            if (args[i] == "--profile") profile = v;
            else if (args[i] == "--robots") robots = int.Parse(v);
            else if (args[i] == "--enhanced") enhanced = int.Parse(v);
            else if (args[i] == "--forged") forged = int.Parse(v);
            else if (args[i] == "--approach") approach = float.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--kits") kits = int.Parse(v);
            else if (args[i] == "--matches") matches = int.Parse(v);
            else if (args[i] == "--seed") seed = int.Parse(v);
            else if (args[i] == "--max-seconds") maxSeconds = double.Parse(v, CultureInfo.InvariantCulture);
            else if (args[i] == "--set") sets.Add(v);
            else if (args[i] == "--out") outDir = v;
            else throw new ArgumentException("unknown option " + args[i]);
        }
        var profiles = profile == "all" ? OpponentProfiles.All : new[] { OpponentProfiles.Find(profile) };
        var csv = new StringBuilder("profile,weapon,robots,seed,result,seconds,player_shield_pct,robots_killed\n");
        Console.WriteLine("one player surrounded by " + robots + " pod robots (" + enhanced + " of them enhanced, " + kits + " repair kit each) | " + matches + " runs each | " + string.Join(" ", sets));
        Console.WriteLine("profile   weapon    player wins  avg time  shield left when he wins  robots killed (avg)");
        foreach (var p in profiles)
            foreach (int unit in MatchRuleSet.PlayerUnits)
            {
                if (p.Weapon >= 0 && p.Weapon != unit) continue;   // 档案自己定了主武器的只量那一种
                int wins = 0; double sec = 0, left = 0, killed = 0; string weapon = null;
                for (int m = 0; m < matches; m++)
                {
                    int s = seed + m * 7919; bool won; float t, pct; int k;
                    weapon = One(p, unit, robots, enhanced, kits, s, maxSeconds, sets, out won, out t, out pct, out k);
                    if (won) { wins++; left += pct; }
                    sec += t; killed += k;
                    csv.Append(p.Name).Append(',').Append(weapon).Append(',').Append(robots).Append(',').Append(s).Append(',').Append(won ? "player" : t >= maxSeconds ? "timeout" : "robots").Append(',')
                       .Append(t.ToString("F1")).Append(',').Append(pct.ToString("F0")).Append(',').Append(k).Append('\n');
                }
                Console.WriteLine(string.Format("{0,-9} {1,-9} {2,2} / {3,-2}      {4,5:F1} s   {5,5}                     {6,4:F1} / {7}", p.Name, weapon, wins, matches, sec / matches, wins > 0 ? (left / wins).ToString("F0") + "%" : "-", killed / matches, robots));
            }
        if (outDir != null)
        {
            Directory.CreateDirectory(outDir);
            string path = Path.Combine(outDir, "p1p_surround_" + robots + "_e" + enhanced + "k" + kits + "_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".csv");
            File.WriteAllText(path, csv.ToString());
            Console.WriteLine("saved: " + path);
        }
        return 0;
    }

    static float approach;   // --approach D：不围成一圈，这一舱落在离人 D 米的一处（一小团），追过来打——量“人看见一舱过来、边打边退”的情况
    static int forged;   // --forged N：圈里头 N 台是造出来没强化的机器人（名单里的）

    static string One(OpponentProfile profile, int unit, int robots, int enhanced, int kits, int seed, double maxSeconds, List<string> sets, out bool playerWon, out float seconds, out float shieldPct, out int killed)
    {
        var rules = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = seed, Landform = Landform.Plain, TerrainSeed = 1 + seed % 7, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = sets.ToArray() });
        var sim = new Simulation(rules); var p = rules.Pve; var t = sim.Terrain;
        if (forged > 0) { var plain = new ForgedRobot[Math.Min(forged, robots)]; for (int k = 0; k < plain.Length; k++) plain[k] = new ForgedRobot { Id = -1 - k, Kind = RobotForge.Kinds[k % 2], Weapon = RobotForge.Weapons[k % RobotForge.Weapons.Length], Kits = kits }; sim.SetRoster(p.Defenders, plain); }
        else if (enhanced > 0) sim.SetRoster(p.Defenders, OpponentProfiles.Roster(new OpponentProfile { EnhancedRobots = Math.Min(enhanced, robots), RobotKits = kits }, seed));   // 名单里的先出来，所以圈里头几台就是它们
        int me = sim.JoinPlayer(p.Attackers, unit), idle = sim.JoinPlayer(p.Defenders, MatchRuleSet.UnitRifle);
        if (me < 0 || idle < 0) throw new InvalidOperationException("the two seats could not join");
        OpponentProfiles.Dress(sim, me, profile, unit, new Rng(seed * 31 + 5));
        for (int k = 0; k < 5; k++) sim.Step();
        // 守方的机器人从车间出来（TPL-R85），够数为止；然后搬到玩家周围一圈
        var ring = new List<int>();
        for (int guard = 0; ring.Count < robots && guard < 2000; guard++)
        {
            if (guard % 200 == 0) sim.SubmitDeployPod(p.Defenders, Simulation.FromWorkshop, Simulation.FromWorkshop);
            sim.Step();
            ring.Clear();
            for (int e = 0; e < sim.Count; e++) if (sim.E[e].Kind == EntityKind.Robot && sim.E[e].Faction == p.Defenders && sim.E[e].Alive && sim.E[e].Deployed) ring.Add(e);
        }
        if (ring.Count < robots) throw new InvalidOperationException("only " + ring.Count + " robots came out of the workshop");
        ring.RemoveRange(robots, ring.Count - robots);
        // 圈里的武器固定成五种轮着来（每种一样多）：临时的和强化的拿同一批武器才能比（原来各自随机，一边三把锤一边三把激光，比出来的是武器不是强化）
        for (int k = 0; k < ring.Count; k++) { sim.E[ring[k]].Unit = (short)rules.UnitNamed(RobotForge.UnitFor(RobotForge.Weapons[k % RobotForge.Weapons.Length])); sim.E[ring[k]].Shield = sim.MaxShieldOf(ring[k]); }
        // 玩家：离开船边的安全圈，站到朝堡垒方向 45 米处；去掉入场的无敌
        Vec2 from = sim.E[me].M.Pos, dir = t.FortCentre - from; float len = dir.Len; dir = new Vec2(dir.X / len, dir.Z / len);
        Vec2 at = from + new Vec2(dir.X * AwayFromShip, dir.Z * AwayFromShip);
        Put(sim, me, at); sim.E[me].M.SafeLeft = 0;
        for (int k = 0; k < ring.Count; k++)
        {
            double a = 2 * Math.PI * k / ring.Count;
            if (approach > 0f) Put(sim, ring[k], at + new Vec2(dir.X * approach + (k % 4 - 1.5f) * 2f, dir.Z * approach + (k / 4 - 1f) * 2f));   // 朝堡垒那一侧 D 米处的一小团
            else Put(sim, ring[k], at + new Vec2(RingRadius * (float)Math.Cos(a), RingRadius * (float)Math.Sin(a)));
            sim.SubmitRobotOrder(p.Defenders, ring[k], RobotOrderKind.Attack, at, at, me);
        }
        var why = Environment.GetEnvironmentVariable("SURROUND_WHY") != null ? new Why { Sim = sim, Me = me } : null; if (why != null) sim.Events = why;
        var brain = new BotIndividual(me, profile.Style(new BotDifficulty { UseGrowth = true, Pathfind = true }), 7919 * (me + 1) + seed); var view = new WorldView(sim, p.Attackers);
        int ticks = (int)(maxSeconds * rules.TickHz), n = 0; bool down = false; killed = 0;
        for (; n < ticks; n++)
        {
            brain.Think(view, sim); sim.Step();
            if (!sim.E[me].Alive) { down = true; break; }
            killed = 0; foreach (int e in ring) if (!sim.E[e].Alive) killed++;
            if (killed == ring.Count) break;
        }
        killed = 0; foreach (int e in ring) if (!sim.E[e].Alive) killed++;
        if (why != null) { var names = new List<string>(); foreach (int e in ring) names.Add(rules.Units[sim.E[e].Unit].Name.Replace("robot-", "") + ":" + sim.MaxShieldOf(e).ToString("F0")); Console.WriteLine("    ring: " + string.Join(" ", names)); }
        if (why != null) Console.WriteLine(string.Format("    {0} seed {1}: max shield {2:F0}; taken from robots {3:F0} in {4} hits, from himself {5:F0}, from nobody {6:F0}, other {7:F0}; he dealt {8:F0} in {9} hits over {10:F1} s", rules.Units[unit].Name, seed, sim.MaxShieldOf(me), why.Robot, why.Hits, why.Self, why.None, why.Other, why.Dealt, why.DealtHits, n / (float)rules.TickHz));
        playerWon = !down && killed == ring.Count;
        seconds = n / (float)rules.TickHz;
        shieldPct = down ? 0f : 100f * sim.E[me].Shield / sim.MaxShieldOf(me);
        return rules.Units[unit].Name;
    }

    // SURROUND_WHY=1：这个人挨的伤害是从哪来的（机器人、自己、没有出手者、别的）
    sealed class Why : IEventSink
    {
        public Simulation Sim; public int Me, Hits, DealtHits; public float Robot, Self, None, Other, Dealt;
        public void OnEvent(in MatchEvent e)
        {
            if (e.Type == MatchEventType.Hit && e.A == Me && e.B != Me) { Dealt += e.V; DealtHits++; if (Environment.GetEnvironmentVariable("SURROUND_HITS") != null && DealtHits <= 40) Console.Write(" t" + e.Tick + ":" + e.V.ToString("F0") + ">" + e.B); }
            if (e.Type != MatchEventType.Hit || e.B != Me) return;
            if (e.A < 0) None += e.V; else if (e.A == Me) Self += e.V; else if (Sim.E[e.A].Kind == EntityKind.Robot) { Robot += e.V; Hits++; } else Other += e.V;
        }
    }

    static void Put(Simulation s, int e, Vec2 at)
    {
        s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0, 0);
        s.E[e].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
    }
}
