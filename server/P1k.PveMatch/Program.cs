// 无头的整场 PvE 对局（P1k）：真实的 ArenaHost，每个玩家席位一条经握手入场的连接（只计字节），席位由机器人玩家操作。
// 用来看占位数值下的对局结果（地貌 × 文明等级 × 种子），以及每 tick 的开销与每名玩家的下行带宽。
// 用法：P1k.PveMatch [--landform plain|desert|canyon|archipelago|ruins|all] [--civ 1..5|all] [--seeds 3] [--seed 1] [--players 4] [--terrain-seed 1]
//                    [--set 路径=数值]... [--tuning-file 文件] [--compare] [--targets 文件] [--jobs N] [--label 名字] [--out 目录] [--trace]
// --tuning-file：从文件读数值覆盖（每行一条“路径=数值”，# 为注释），与 --set 同义、可同时用。
// --compare：同样的地貌、等级、种子先用默认数值跑一遍，再用覆盖跑一遍，并列出各项指标的变化。
// --bots skilled|mindless：代打的打法（默认 skilled）。--skill-gap：同样的对局用两种打法各跑一遍，量“需不需要操作”（PVE-67）。
// --tune 文件：自动调参（见 Tune()）。按文件里列的可调数值与目标自动搜索，最好的一组写到 --tune-out 指定的文件（候选文件的格式）。
//   其余选项（--landform、--civ、--seeds、--jobs、--set、--tuning-file）决定每一轮跑哪些对局、在什么基础数值上调。
// --targets：目标文件（每行“指标名 下限..上限”）；有指标落在范围外时退出码为 2。指标名见 Metrics()。
// --jobs：同时跑几局（默认 1）。大于 1 时跑得快，对局结果不变（每局是确定的），但每 tick 毫秒数会互相干扰，不能当性能数据用。
// --label：这一批的名字，写进结果文件名与每一行，方便把调参前后的两批放在一起比。
// 一键脚本：tools/pve-autotest.cmd（Windows）、tools/pve-autotest.sh。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;

static class Program
{
    sealed class Counter : IOutbox { public void Send(byte[] data, int len) { } }

    sealed class Log : IEventSink
    {
        public ArenaHost Host; public bool Trace;
        public int PlayerDeaths, PlayerKills, RobotsLost, ElitesKilled, Displaced, Eaten, Captured, Drops;
        // 精英从“第一次被玩家打中”到被打死用了多久（PVE-97 的击杀时间；从出场算的话大半是它走过来的路程）
        public readonly Dictionary<int, int> EliteFirstHit = new Dictionary<int, int>(); public double EliteTtkSum; public int EliteTtkN;
        // “秒人”的量（PVE-111）：一名玩家在任意 1 秒里掉的护盾占他上限的最大比例；从接近满盾（九成以上）到死不超过 2 秒的次数
        public double BurstMax01; public int FastDeaths;
        /// <summary>快死之前 2 秒里这名玩家挨的伤害，按出手的单位分（单位名 → 伤害）：回答“死在谁手里”。</summary>
        public readonly SortedDictionary<string, double> FastBy = new SortedDictionary<string, double>();
        readonly List<KeyValuePair<long, float>> lately = new List<KeyValuePair<long, float>>(); // (tick << 20 | 玩家 << 8 | 单位, 伤害)
        readonly Dictionary<int, Queue<KeyValuePair<int, float>>> recent = new Dictionary<int, Queue<KeyValuePair<int, float>>>();
        readonly Dictionary<int, int> healthyAt = new Dictionary<int, int>();
        void PlayerHit(Simulation sim, int who, float amount)
        {
            float max = sim.MaxShieldOf(who);
            if (sim.E[who].Shield + amount >= 0.9f * max) healthyAt[who] = sim.Tick;
            Queue<KeyValuePair<int, float>> q;
            if (!recent.TryGetValue(who, out q)) recent[who] = q = new Queue<KeyValuePair<int, float>>();
            q.Enqueue(new KeyValuePair<int, float>(sim.Tick, amount));
            while (q.Peek().Key <= sim.Tick - sim.Rules.TickHz) q.Dequeue();
            float sum = 0f; foreach (var h in q) sum += h.Value;
            if (sum / max > BurstMax01) BurstMax01 = sum / max;
        }

        void FastSources(Simulation sim, int who)
        {
            foreach (var h in lately)
            {
                if ((int)((h.Key >> 8) & 0xFFF) != who || (h.Key >> 20) < sim.Tick - 2 * sim.Rules.TickHz) continue;
                int unit = (int)(h.Key & 0xFF);
                string name = unit < sim.Rules.Units.Length ? sim.Rules.Units[unit].Name : "other";
                double v; FastBy.TryGetValue(name, out v); FastBy[name] = v + h.Value;
            }
        }

        public void OnEvent(in MatchEvent e)
        {
            Host.OnEvent(in e);
            var sim = Host.Sim;
            switch (e.Type)
            {
                case MatchEventType.Kill:
                    if (e.A >= 0 && sim.E[e.A].Kind == EntityKind.Player && sim.E[e.B].Kind != EntityKind.Player) PlayerKills++;
                    if (sim.E[e.B].Kind == EntityKind.Player) { PlayerDeaths++; int ok; if (healthyAt.TryGetValue(e.B, out ok) && sim.Tick - ok <= 2 * sim.Rules.TickHz) { FastDeaths++; FastSources(sim, e.B); } }
                    else if (sim.E[e.B].Kind == EntityKind.Robot) RobotsLost++;
                    else if (sim.E[e.B].Unit == sim.Rules.Pve.NativeElite)
                    {
                        ElitesKilled++;
                        int since;
                        if (EliteFirstHit.TryGetValue(e.B, out since)) { EliteTtkSum += (sim.Tick - since) / (double)sim.Rules.TickHz; EliteTtkN++; EliteFirstHit.Remove(e.B); }
                    }
                    if (e.A < 0 && sim.E[e.B].Kind != EntityKind.Structure) Eaten++;
                    break;
                case MatchEventType.Hit:
                    if (e.B >= 0 && e.V > 0f && sim.E[e.B].Kind == EntityKind.Player)
                    {
                        PlayerHit(sim, e.B, e.V);
                        lately.Add(new KeyValuePair<long, float>(((long)sim.Tick << 20) | ((long)e.B << 8) | (uint)(e.A >= 0 ? sim.E[e.A].Unit : 255), e.V));
                        if (lately.Count > 4096) lately.RemoveRange(0, 2048);
                    }
                    if (e.B >= 0 && e.V > 0f && sim.E[e.B].Unit == sim.Rules.Pve.NativeElite && !EliteFirstHit.ContainsKey(e.B)) EliteFirstHit[e.B] = sim.Tick;
                    break;
                case MatchEventType.Displaced: Displaced++; break;
                case MatchEventType.AnimalCaptured: Captured++; break;
                case MatchEventType.MaterialDrop: Drops++; break;
            }
            if (!Trace || e.Type == MatchEventType.Hit || e.Type == MatchEventType.Kill || e.Type == MatchEventType.Stagger || e.Type == MatchEventType.Finisher || e.Type == MatchEventType.Explode
                || e.Type == MatchEventType.Respawn || e.Type == MatchEventType.Displaced) return;
            Console.WriteLine(string.Format("  {0,6:F1}s  {1,-16} A={2} B={3} C={4} D={5} at ({6:F0}, {7:F0})", sim.MatchTick / (double)sim.Rules.TickHz, e.Type, e.A, e.B, e.C, e.D, e.X, e.Z));
        }
    }

    sealed class Row
    {
        public string Landform; public int Civ, Seed;
        public double EliteTtk, BossTtk; // 精英平均、首领的击杀用时（秒，从第一次被打中算起）；没有打死过为 -1
        public double BossFightSec, BossDamage; // 首领从第一次掉血到对局结束过了多久、一共掉了多少护盾
        public double BurstMax01; public int FastDeaths; public string FastBy = "";
        public PvePhase Outcome; public double Seconds; public int Kills, Elites, ElitesKilled, OctantsLost, Broken, Severed, PlayerDeaths, PlayerKills, RobotsLost, Captured, Displaced, Eaten, PeakUnits;
        public float FortLeft01, Boss01;
        public int Elements; public double LevelsPerPlayer; // 这一局掉了多少个肉鸽元素；局末每名玩家主武器三个维度的等级之和（平均）
        public double MsMean, MsP99, MsMax, KbpsMean, KbpsPeak;
    }

    /// <summary>
    /// 代打的机器人玩家怎么打（--bots）。用来量“需不需要操作”（PVE-67）：
    /// skilled：会走位、拉开距离、残血闪避、用重击与终结技，看到身边的怪举手（近战前摇）就走开；
    /// mindless：无脑刷怪——站桩按住轻击，不闪避、不后退、不用重击、横扫与终结技。
    /// 两种打法的战果差得越多，说明对局越需要操作。
    /// </summary>
    public static float FocusElites = 0f;       // “有操作”的打法：这么近以内有精英就集火护盾最少的那只（--focus-elites 米数）。默认 0 不集火：2026-12-09 量过，集火对胜负没有帮助（PVE-89）
    public static float SkilledEvadeRange = 4f; // “有操作”的打法：这么近的范围里有怪在前摇就走开（--evade-range；0 为不躲，即改动前的打法）
    static BotDifficulty Profile(string bots, MatchRuleSet rules)
    {
        var d = new BotDifficulty { Pathfind = true, RoamSpread = rules.Pve.Fort.HalfSize + ArenaHost.SparringPatrolOutside }; // 没有目标时绕着堡垒巡逻
        d.LeashRange = d.RoamSpread + ArenaHost.SparringLeashOutside;                                                          // 与对局里的机器人队友相同：不追出去太远
        d.UseGrowth = true;                                                                                                    // 两种打法都用手上的元素与副武器：有没有由对局的数值覆盖定（Growth.DefaultSecondary、Growth.StartMainLevel）
        if (bots == "skilled") { d.EvadeWindupRange = SkilledEvadeRange; d.FocusEliteRange = FocusElites; return d; }
        if (bots != "mindless") throw new ArgumentException("--bots must be skilled or mindless, got " + bots);
        d.DodgeBelowShield = 0f; d.RetreatRangeFraction = 0f; d.DodgeEngageExtra = 0f;
        d.HeavyChance = 0f; d.SweepChance = 0f; d.FinishAtMomentum = int.MaxValue; d.FinishEarlyChance = 0f;
        return d;
    }

    /// <summary>
    /// 诊断（--probe 秒数，配合 --jobs 1 跑单局）：每隔这么久打印一次场上的分布——各类单位有多少、离堡垒多远、站在哪个高度分带
    /// （0 中间、1 谷底、2 崖顶；隔着分带的地面单位互相打不到，WLD-80），以及每名玩家的位置、护盾与当前离最近敌人的距离。
    /// </summary>
    public static int ProbeEverySec = 0;
    static void Probe(Simulation sim, MatchRuleSet rules, int sec)
    {
        var fc = sim.Terrain.FortCentre;
        var n = new int[3, 3]; var near = new int[3]; var dist = new double[3];
        for (int i = 0; i < sim.E.Length; i++)
        {
            var e = sim.E[i];
            if (!e.Alive || !e.Deployed || e.Kind == EntityKind.Structure || e.Faction == rules.NeutralFaction) continue;
            int k = e.Kind == EntityKind.Player ? 0 : e.Kind == EntityKind.Robot ? 1 : 2;
            double d = (e.M.Pos - fc).Len;
            n[k, sim.BandOf(i)]++; dist[k] += d; if (d < rules.Pve.Fort.HalfSize + 20f) near[k]++;
        }
        string[] names = { "players", "robots", "monsters" };
        var sb = new StringBuilder(string.Format("  probe {0,4}s | fort at ({1:F0},{2:F0}) band {3} |", sec, fc.X, fc.Z, sim.Terrain.Band(sim.Terrain.FortBase)));
        for (int k = 0; k < 3; k++)
        {
            int tot = n[k, 0] + n[k, 1] + n[k, 2];
            sb.Append(string.Format(" {0} {1} (mid {2}, floor {3}, top {4}; near fort {5}; avg {6:F0} m) |", names[k], tot, n[k, 0], n[k, 1], n[k, 2], near[k], tot > 0 ? dist[k] / tot : 0));
        }
        Console.WriteLine(sb.ToString());
        for (int q = 0; q < sim.SlotEntity.Length; q++)
        {
            int i = sim.SlotEntity[q]; var e = sim.E[i];
            if (!e.Deployed) continue;
            int h = e.Alive ? sim.NearestHostile(e.M.Pos, 200f, e.Faction, -1) : -1;
            Console.WriteLine(string.Format("        player {0}: {1} at ({2:F0},{3:F0}) y {4:F1} band {5} shield {6:F0} | nearest enemy {7}", q, e.Alive ? "alive" : "dead ", e.M.Pos.X, e.M.Pos.Z, e.M.Y, sim.BandOf(i), e.Shield,
                h < 0 ? "none within 200 m" : string.Format("{0:F0} m away, band {1}, y {2:F1}", (sim.E[h].M.Pos - e.M.Pos).Len, sim.BandOf(h), sim.E[h].M.Y)));
        }
    }

    /// <summary>
    /// 每名玩家带什么（--loadout，逗号分开，按玩家次序循环使用）：主武器:副武器:A套件数:B套件数，如 rifle:mine:2:0,sword:barrier:0:4。
    /// 副武器写 none 为不带。不给 --loadout 时照旧：主武器按种子轮换，副武器与套装按数值覆盖（Growth.DefaultSecondary 等）全队相同。
    /// </summary>
    public static string[] Loadouts = new string[0];
    /// <summary>每名玩家穿的整身装备（--wear，用 | 分开，按玩家次序循环）：写法见 Loadout.cs 开头。给了它就不看 --loadout；主武器取装备里 weapon 那一件，没有则步枪。</summary>
    public static string[] Wears = new string[0];
    static readonly string[] UnitNames = { "rifle", "sword", "laser", "grenade", "hammer" };
    static readonly int[] UnitIds = { MatchRuleSet.UnitRifle, MatchRuleSet.UnitSword, MatchRuleSet.UnitLaser, MatchRuleSet.UnitGrenade, MatchRuleSet.UnitHammer };
    static readonly string[] SecNames = { "none", "mine", "smoke", "eye", "barrier", "station" };
    static void ParseLoadout(string text, out int unit, out int secondary, out int a, out int b)
    {
        var f = text.Split(':');
        int u = f.Length == 4 ? Array.IndexOf(UnitNames, f[0]) : -1, sk = f.Length == 4 ? Array.IndexOf(SecNames, f[1]) : -1;
        if (u < 0 || sk < 0 || !int.TryParse(f[2], out a) || !int.TryParse(f[3], out b)) throw new ArgumentException("--loadout entry '" + text + "' is not weapon:secondary:setA:setB (weapons: " + string.Join(", ", UnitNames) + "; secondaries: " + string.Join(", ", SecNames) + ")");
        unit = UnitIds[u]; secondary = sk - 1;
    }

    static Row Play(Landform lf, int civ, int seed, int terrainSeed, int players, bool trace, string[] tuning, string bots)
    {
        var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = seed, Landform = lf, TerrainSeed = terrainSeed, CivLevel = civ, Party = players, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        var host = new ArenaHost(rules, 0);
        var log = new Log { Host = host, Trace = trace };
        host.Sim.Events = log;
        var sessions = new List<Session>();
        var hello = new ClientCore(); var buf = new byte[64]; var sink = new Counter();
        var diff = Profile(bots, rules);
        for (int k = 0; k < players; k++)
        {
            int id = host.Connect(sink);
            int unit = MatchRuleSet.PlayerUnits[(seed + k) % MatchRuleSet.PlayerUnits.Length], sec = 0, setA = 0, setB = 0;
            if (Loadouts.Length > 0) ParseLoadout(Loadouts[k % Loadouts.Length], out unit, out sec, out setA, out setB);
            Loadout wear = Wears.Length > 0 ? Loadout.Parse(Wears[k % Wears.Length]) : null;
            if (wear != null) unit = wear.Items[(int)Slot.Weapon] != null ? wear.Items[(int)Slot.Weapon].Unit : MatchRuleSet.UnitRifle;
            host.Receive(id, buf, hello.WriteHello(buf, rules.Pve.Defenders, unit, Proto.TierNone, "bot" + k, 0), 0);
            var s = host.GetSession(id);
            if (s.Entity < 0) throw new InvalidOperationException("player " + k + " could not join");
            if (wear != null) host.Sim.Wear(s.Entity, wear);
            else if (Loadouts.Length > 0) host.Sim.Equip(s.Entity, sec, setA, setB);
            host.AddController(new BotIndividual(s.Entity, diff, seed * 31 + s.Entity), rules.Pve.Defenders);
            sessions.Add(s);
        }
        // 机器人按面布防的指挥由宿主自带（PVE-71），这里不再另加
        var sim = host.Sim;
        double toMs = 1000.0 / Stopwatch.Frequency, dt = 1000.0 / rules.TickHz;
        var ms = new List<double>(30000);
        int peak = 0, window = rules.TickHz * 10; long windowStart = 0; double kbpsPeak = 0;
        int limit = (int)(rules.Pve.MatchSec * rules.TickHz) + rules.TickHz * 5, bossFirstHit = -1;
        for (int t = 1; t <= limit && !sim.Ended; t++)
        {
            if (ProbeEverySec > 0 && t % (ProbeEverySec * rules.TickHz) == 0) Probe(sim, rules, t / rules.TickHz);
            long a = Stopwatch.GetTimestamp();
            host.Tick(t * dt);
            if (bossFirstHit < 0 && sim.Phase == PvePhase.Boss && sim.E[sim.BossEntity].Shield < sim.MaxShieldOf(sim.BossEntity)) bossFirstHit = sim.Tick;
            ms.Add((Stopwatch.GetTimestamp() - a) * toMs);
            int alive = sim.AliveCount();
            if (alive > peak) peak = alive;
            if (t % window == 0)
            {
                long bytes = 0;
                foreach (var s in sessions) bytes += s.BytesDown;
                kbpsPeak = Math.Max(kbpsPeak, (bytes - windowStart) * 8.0 / 10.0 / 1000.0 / players);
                windowStart = bytes;
            }
        }
        ms.Sort();
        double sum = 0; foreach (double m in ms) sum += m;
        long total = 0; foreach (var s in sessions) total += s.BytesDown;
        float fort = 0f;
        for (int k = 0; k < Terrain.Octants; k++) fort += sim.E[sim.OctantEntity(k)].Shield;
        double levels = 0;
        if (sim.GrowthOn) for (int q = 0; q < players; q++) for (int d = 0; d < Rog.Dims; d++) levels += sim.RogMain[q][d];
        return new Row
        {
            Landform = lf.ToString().ToLowerInvariant(), Civ = civ, Seed = seed, Outcome = sim.Phase, Seconds = sim.MatchTick / (double)rules.TickHz,
            Kills = sim.NativeKills, Elites = sim.ElitesSpawned, ElitesKilled = log.ElitesKilled, OctantsLost = sim.OctantsLost, Broken = sim.PartsBroken, Severed = sim.PartsSevered,
            PlayerDeaths = log.PlayerDeaths, PlayerKills = log.PlayerKills, RobotsLost = log.RobotsLost, Captured = log.Captured, Displaced = log.Displaced, Eaten = log.Eaten, PeakUnits = peak,
            FortLeft01 = fort / (Terrain.Octants * rules.Units[MatchRuleSet.UnitOctant].MaxShield),
            Elements = sim.GrowthOn ? sim.ElementsDropped : 0, LevelsPerPlayer = levels / players,
            Boss01 = sim.Phase == PvePhase.Won ? 0f : sim.E[sim.BossEntity].Shield / sim.MaxShieldOf(sim.BossEntity),
            EliteTtk = log.EliteTtkN > 0 ? log.EliteTtkSum / log.EliteTtkN : -1, BossTtk = sim.Phase == PvePhase.Won && bossFirstHit >= 0 ? (sim.Tick - bossFirstHit) / (double)rules.TickHz : -1,
            BurstMax01 = log.BurstMax01, FastDeaths = log.FastDeaths, FastBy = FastText(log.FastBy),
            BossFightSec = bossFirstHit >= 0 ? (sim.Tick - bossFirstHit) / (double)rules.TickHz : 0,
            BossDamage = bossFirstHit >= 0 ? sim.MaxShieldOf(sim.BossEntity) - (sim.Phase == PvePhase.Won ? 0f : sim.E[sim.BossEntity].Shield) : 0,
            MsMean = sum / ms.Count, MsP99 = ms[(int)(ms.Count * 0.99)], MsMax = ms[ms.Count - 1],
            KbpsMean = total * 8.0 / (ms.Count / (double)rules.TickHz) / 1000.0 / players, KbpsPeak = kbpsPeak,
        };
    }

    /// <summary>“单位名:占比%”用分号连起来，占比从大到小。</summary>
    static string FastText(SortedDictionary<string, double> by)
    {
        double all = 0; foreach (var kv in by) all += kv.Value;
        var list = new List<KeyValuePair<string, double>>(by); list.Sort((a, b) => b.Value.CompareTo(a.Value));
        var parts = new List<string>(); foreach (var kv in list) parts.Add(kv.Key + ":" + (100.0 * kv.Value / Math.Max(1e-9, all)).ToString("F0"));
        return string.Join(";", parts);
    }

    const string Header = "landform     civ seed outcome  time   kills elites octants fort% boss% broke sever pdeath robots- animal moved eaten | units  ms mean   p99    max | kbps mean peak";
    static string Line(Row r)
    {
        return string.Format("{0,-12} {1,3} {2,4} {3,-7} {4,5:F0} {5,7} {6,3}/{7,-2} {8,7} {9,5:F0} {10,5:F0} {11,5} {12,5} {13,6} {14,7} {15,6} {16,5} {17,5} | {18,5} {19,8:F3} {20,6:F2} {21,6:F2} | {22,7:F1} {23,6:F1}",
            r.Landform, r.Civ, r.Seed, r.Outcome, r.Seconds, r.Kills, r.ElitesKilled, r.Elites, r.OctantsLost, 100f * r.FortLeft01, 100f * r.Boss01, r.Broken, r.Severed, r.PlayerDeaths, r.RobotsLost,
            r.Captured, r.Displaced, r.Eaten, r.PeakUnits, r.MsMean, r.MsP99, r.MsMax, r.KbpsMean, r.KbpsPeak);
    }
    const string CsvHeader = "label,tuning,landform,civ,seed,outcome,seconds,kills,elites_killed,elites,octants_lost,fort_left_pct,boss_left_pct,parts_broken,parts_severed,player_deaths,robots_lost,animals,displaced,eaten,peak_units,ms_mean,ms_p99,ms_max,kbps_mean,kbps_peak,elite_kill_sec,boss_kill_sec,boss_fight_sec,boss_damage,burst_max_pct,fast_deaths,fast_death_sources";
    static string Csv(Row r, string label, string tuning)
    {
        return string.Join(",", label, "\"" + tuning + "\"", r.Landform, r.Civ, r.Seed, r.Outcome, r.Seconds.ToString("F0"), r.Kills, r.ElitesKilled, r.Elites, r.OctantsLost, (100f * r.FortLeft01).ToString("F0"), (100f * r.Boss01).ToString("F0"),
            r.Broken, r.Severed, r.PlayerDeaths, r.RobotsLost, r.Captured, r.Displaced, r.Eaten, r.PeakUnits, r.MsMean.ToString("F3"), r.MsP99.ToString("F2"), r.MsMax.ToString("F2"), r.KbpsMean.ToString("F1"), r.KbpsPeak.ToString("F1"), r.EliteTtk.ToString("F0"), r.BossTtk.ToString("F0"), r.BossFightSec.ToString("F0"), r.BossDamage.ToString("F0"), (100.0 * r.BurstMax01).ToString("F0"), r.FastDeaths, r.FastBy);
    }

    /// <summary>跑一批对局（jobs 局同时），按原定次序逐行打印。</summary>
    static Row[] RunBatch(List<int[]> todo, int terrainSeed, int players, bool trace, string[] tuning, int jobs, string bots)
    {
        var rows = new Row[todo.Count];
        Console.WriteLine(Header);
        int printed = 0; object gate = new object();
        System.Threading.Tasks.Parallel.For(0, todo.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = jobs }, k =>
        {
            rows[k] = Play((Landform)todo[k][0], todo[k][1], todo[k][2], terrainSeed, players, trace, tuning, bots);
            lock (gate) while (printed < rows.Length && rows[printed] != null) Console.WriteLine(Line(rows[printed++])); // 前面的还没跑完就先等着
        });
        return rows;
    }

    /// <summary>
    /// 一批对局的指标（名字 → 数值）。目标文件（--targets）里写的就是这些名字；要加指标只改这里。
    /// 胜 = 打死首领；守 = 守到时间到，也算守方胜（PVE-58）；负 = 堡垒全毁。
    /// </summary>
    static List<KeyValuePair<string, double>> Metrics(Row[] rows, int players)
    {
        double pkills = 0; foreach (var r in rows) pkills += r.PlayerKills;
        int n = rows.Length, won = 0, held = 0, lost = 0, bossHit = 0; double secs = 0, lostAt = 0, oct = 0, fort = 0, broke = 0, sever = 0, deaths = 0, robots = 0, kills = 0, animals = 0, bossLeft = 0;
        foreach (var r in rows)
        {
            if (r.Outcome == PvePhase.Won) won++; else if (r.Outcome == PvePhase.TimeUp) held++; else { lost++; lostAt += r.Seconds; }
            if (r.Boss01 < 0.999f) bossHit++;
            secs += r.Seconds; oct += r.OctantsLost; fort += r.FortLeft01; broke += r.Broken; sever += r.Severed; deaths += r.PlayerDeaths; robots += r.RobotsLost; kills += r.Kills; animals += r.Captured; bossLeft += r.Boss01;
        }
        var m = new List<KeyValuePair<string, double>>();
        Action<string, double> add = (name, v) => m.Add(new KeyValuePair<string, double>(name, v));
        add("matches", n);
        add("defenders_win_pct", 100.0 * (won + held) / n);     // 守方胜率（打死首领 + 守到时间到）
        add("chief_killed_pct", 100.0 * won / n);               // 打死首领的比例
        add("lost_pct", 100.0 * lost / n);
        add("lost_at_sec", lost > 0 ? lostAt / lost : 0);       // 输的那些局平均撑了多久（没有输的局为 0）
        add("match_sec", secs / n);
        add("octants_lost", oct / n);
        add("fort_left_pct", 100.0 * fort / n);
        add("chief_damaged_pct", 100.0 * bossHit / n);          // 首领挨过打的局占比（太低说明首领没参战）
        add("chief_left_pct", 100.0 * bossLeft / n);
        add("parts_broken", broke / n);
        add("parts_severed", sever / n);
        add("player_deaths", deaths / n);                       // 每局全队死了几次
        add("player_kills", pkills / n);                        // 每局由玩家亲手打死的怪（其余是机器人打死的）
        add("player_kill_share_pct", kills > 0 ? 100.0 * pkills / kills : 0); // 玩家亲手击杀占全部击杀的比例
        add("kills_per_death", pkills / Math.Max(1.0, deaths)); // 玩家每死一次换来几个击杀
        add("robots_lost", robots / n);
        add("kills", kills / n);
        add("animals_captured", animals / n);
        double elements = 0, lv = 0; foreach (var r in rows) { elements += r.Elements; lv += r.LevelsPerPlayer; }
        add("elements_dropped", elements / n);                 // 每局掉了多少个肉鸽元素（上限见 PVE-83）
        add("levels_per_player", lv / n);                      // 局末每名玩家主武器三个维度的等级之和
        return m;
    }

    static void Grid(Row[] rows, List<Landform> lands, List<int> civs)
    {
        Console.Write("  won/held/lost"); foreach (int c in civs) Console.Write("   civ " + c + "  "); Console.WriteLine();
        foreach (var lf in lands)
        {
            string name = lf.ToString().ToLowerInvariant();
            Console.Write("  " + name.PadRight(13));
            foreach (int c in civs)
            {
                int won = 0, held = 0, lost = 0;
                foreach (var r in rows) if (r.Landform == name && r.Civ == c) { if (r.Outcome == PvePhase.Won) won++; else if (r.Outcome == PvePhase.TimeUp) held++; else lost++; }
                Console.Write(("   " + won + "/" + held + "/" + lost).PadRight(10));
            }
            Console.WriteLine();
        }
    }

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

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        string landform = "all", civ = "all", outDir = "results", label = "", targetsFile = null; int seeds = 3, players = 4, terrainSeed = 1, firstSeed = 1, jobs = 1; bool trace = false, compare = false, skillGap = false; string bots = "skilled", tuneFile = null, tuneOut = null;
        var sets = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i], v = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "--landform") { landform = v; i++; }
            else if (a == "--civ") { civ = v; i++; }
            else if (a == "--seeds") { seeds = int.Parse(v); i++; }
            else if (a == "--seed") { firstSeed = int.Parse(v); i++; }
            else if (a == "--players") { players = int.Parse(v); i++; }
            else if (a == "--terrain-seed") { terrainSeed = int.Parse(v); i++; }
            else if (a == "--out") { outDir = v; i++; }
            else if (a == "--trace") trace = true;
            else if (a == "--jobs") { jobs = int.Parse(v); i++; }
            else if (a == "--label") { label = v; i++; }
            else if (a == "--set") { sets.Add(v); i++; }
            else if (a == "--tuning-file") { sets.AddRange(MatchRuleSet.ParseTuning(File.ReadAllText(v))); i++; }
            else if (a == "--compare") compare = true;
            else if (a == "--bots") { bots = v; i++; }
            else if (a == "--loadout") { Loadouts = v.Split(','); i++; }
            else if (a == "--wear") { Wears = v.Split('|'); i++; }
            else if (a == "--skill-gap") skillGap = true;
            else if (a == "--evade-range") { SkilledEvadeRange = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--focus-elites") { FocusElites = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--probe") { ProbeEverySec = int.Parse(v); i++; }
            else if (a == "--tune") { tuneFile = v; i++; }
            else if (a == "--tune-out") { tuneOut = v; i++; }
            else if (a == "--targets") { targetsFile = v; i++; }
            else throw new ArgumentException("unknown argument " + a);
        }
        var lands = new List<Landform>();
        if (landform == "all") lands.AddRange(new[] { Landform.Plain, Landform.Desert, Landform.Canyon, Landform.Archipelago, Landform.Ruins });
        else lands.Add((Landform)Enum.Parse(typeof(Landform), landform, true));
        var civs = new List<int>();
        if (civ == "all") civs.AddRange(new[] { 1, 2, 3, 4, 5 }); else civs.Add(int.Parse(civ));
        if (jobs < 1) throw new ArgumentException("--jobs must be at least 1");
        if (trace && jobs > 1) throw new ArgumentException("--trace prints one match as it runs; use it with --jobs 1");
        if (compare && skillGap) throw new ArgumentException("--compare and --skill-gap are two different comparisons; run them one at a time");
        if (compare && sets.Count == 0) throw new ArgumentException("--compare needs overrides to compare against the defaults (--set or --tuning-file with at least one entry)");
        foreach (char ch in label) if (!(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')) throw new ArgumentException("--label may only contain letters, digits, - and _");
        var targets = targetsFile != null ? ReadTargets(targetsFile) : new List<string[]>();
        string tuning = string.Join(";", sets);
        var todo = new List<int[]>();
        foreach (var lf in lands) foreach (int c in civs) for (int s = 0; s < seeds; s++) todo.Add(new[] { (int)lf, c, firstSeed + s });

        if (tuneFile != null)
        {
            if (compare || skillGap || trace) throw new ArgumentException("--tune runs its own comparison; do not combine it with --compare, --skill-gap or --trace");
            return Tune(tuneFile, tuneOut, todo, terrainSeed, players, sets, jobs, outDir, label);
        }
        Console.WriteLine("pve match | " + players + " bot players | terrain seed " + terrainSeed + " | " + todo.Count + " matches, " + jobs + " at a time" + (label.Length > 0 ? " | label " + label : ""));
        if (jobs > 1) Console.WriteLine("(more than one match at a time: results are unaffected, but the ms columns are not a performance measurement)");
        var sb = new StringBuilder();
        sb.AppendLine(CsvHeader);
        // 两种对比，都是同样的地貌、等级、种子跑两批：
        //   --compare：默认数值 对 带覆盖的数值（代打的打法相同）；
        //   --skill-gap：无脑刷怪的打法 对 有操作的打法（数值相同，都带覆盖）。
        bool two = compare || skillGap;
        string firstName = compare ? "defaults" : "mindless", secondName = compare ? "overrides" : skillGap ? "skilled" : "value";
        Row[] before = null;
        if (tuning.Length > 0) Console.WriteLine("overrides: " + tuning);
        if (two)
        {
            Console.WriteLine(); Console.WriteLine(compare ? "== defaults (the numbers in the rule set) ==" : "== mindless bots: stand and hold light attack, no dodge, no retreat, no heavy ==");
            before = RunBatch(todo, terrainSeed, players, trace, compare ? new string[0] : sets.ToArray(), jobs, compare ? bots : "mindless");
            foreach (var r in before) sb.AppendLine(Csv(r, (label.Length > 0 ? label + "-" : "") + firstName, compare ? "" : tuning));
        }
        Console.WriteLine(); Console.WriteLine(compare ? "== with overrides ==" : skillGap ? "== skilled bots: move, kite, dodge when low, use heavy attacks ==" : "== " + bots + " bots ==");
        Row[] rows = RunBatch(todo, terrainSeed, players, trace, sets.ToArray(), jobs, skillGap ? "skilled" : bots);
        foreach (var r in rows) sb.AppendLine(Csv(r, two ? (label.Length > 0 ? label + "-" : "") + secondName : label, tuning));

        Console.WriteLine();
        if (two) { Console.WriteLine(firstName + ":"); Grid(before, lands, civs); Console.WriteLine(secondName + ":"); }
        Grid(rows, lands, civs);

        // ---- 指标、与默认值的差、是否落在目标范围里 ----
        var now = Metrics(rows, players); var was = two ? Metrics(before, players) : null;
        int failed = 0;
        Console.WriteLine();
        Console.WriteLine("  " + "metric".PadRight(20) + (two ? firstName.PadLeft(10) : "") + secondName.PadLeft(10) + (two ? "change".PadLeft(10) : "") + (targets.Count > 0 ? "   target" : ""));
        for (int k = 0; k < now.Count; k++)
        {
            string verdict = "";
            foreach (var t in targets)
                if (t[0] == now[k].Key)
                {
                    bool ok = (t[1].Length == 0 || now[k].Value >= double.Parse(t[1], CultureInfo.InvariantCulture)) && (t[2].Length == 0 || now[k].Value <= double.Parse(t[2], CultureInfo.InvariantCulture));
                    if (!ok) failed++;
                    verdict = "   " + t[1] + ".." + t[2] + (ok ? "  ok" : "  OUTSIDE");
                }
            Console.WriteLine("  " + now[k].Key.PadRight(20) + (two ? was[k].Value.ToString("F1").PadLeft(10) : "") + now[k].Value.ToString("F1").PadLeft(10)
                + (two ? (now[k].Value - was[k].Value).ToString("+0.0;-0.0;0.0").PadLeft(10) : "") + verdict);
        }
        if (skillGap)
        {
            // 需不需要操作（PVE-67）：无脑打法的战果是有操作打法的百分之几。越接近 100 越说明无脑也行
            double killsNow = 0, killsWas = 0, kdNow = 0, kdWas = 0;
            for (int k = 0; k < now.Count; k++) { if (now[k].Key == "player_kills") { killsNow = now[k].Value; killsWas = was[k].Value; } if (now[k].Key == "kills_per_death") { kdNow = now[k].Value; kdWas = was[k].Value; } }
            Console.WriteLine();
            Console.WriteLine(string.Format("skill gap: mindless play gets {0:F0}% of the kills and {1:F0}% of the kills per death of skilled play (100% = operating makes no difference)",
                killsNow > 0 ? 100.0 * killsWas / killsNow : 0, kdNow > 0 ? 100.0 * kdWas / kdNow : 0));
        }
        foreach (var t in targets) { bool known = false; foreach (var kv in now) if (kv.Key == t[0]) known = true; if (!known) throw new ArgumentException(targetsFile + ": no metric named '" + t[0] + "'"); }
        if (targets.Count > 0) Console.WriteLine(failed == 0 ? "all " + targets.Count + " targets met" : failed + " of " + targets.Count + " targets are outside their range");

        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, "p1k_pve_match_" + (label.Length > 0 ? label + "_" : "") + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine("saved: " + path);
        return failed == 0 ? 0 : 2;
    }
}
