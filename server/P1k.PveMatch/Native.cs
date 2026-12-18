// 有土著堡垒的占领局跑一批（--native；V0.27.6 第六十五节第七步）。只用来查卡没卡住、有没有报错：代打不当场建造（造外墙、车间、机器人守船），
// 量出来的胜负不拿来定难度（TPL-R68：难度按人数调，守船靠玩家自己建造，以真人在 Unity 里打的为准）。
// 每个立着土著堡垒的产区（ColonyWorld.IsNative）× 种子各跑一局；代打没有敌人可打时去拿下土著堡垒（BotIndividual.NativeAssault）。
// 代打进不了内部关卡（那是真人玩的横版、箱庭），所以这一批开着测试开关“直接渗透成功”（Infiltration.InstantForTest）：
// 站满入口的倒计时就算渗透了——量出来的时长里没有闯关卡的时间。代打不当场建造。
// 不限时：跑到 --native-minutes（默认 30 分钟）还没分出胜负就停下记一行。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarStaker.Sim;

static partial class Program
{
    static int RunNative(int seeds, int firstSeed, int players, string[] sets, int jobs, string bots, string outDir, string label)
    {
        var zones = new List<ZoneId>(ColonyWorld.NativeZones());
        var tuning = new List<string>(sets) { "Infiltration.InstantForTest=true" };
        var todo = new List<KeyValuePair<ZoneId, int>>();
        foreach (var z in zones) for (int s = 0; s < seeds; s++) todo.Add(new KeyValuePair<ZoneId, int>(z, firstSeed + s));
        Console.WriteLine("native fortress claims | " + players + " " + bots + " bot players | " + todo.Count + " matches (" + zones.Count + " zones x " + seeds + " seeds), " + jobs + " at a time | at most " + UntimedCapSec / 60 + " min each"
            + (label.Length > 0 ? " | label " + label : ""));
        Console.WriteLine("overrides: " + string.Join(";", tuning));
        Console.WriteLine("zone              civ seed outcome  minutes  natives-left  kills  player-deaths  elements  levels/player");
        var rows = new Row[todo.Count]; int printed = 0; object gate = new object();
        System.Threading.Tasks.Parallel.For(0, todo.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = jobs }, k =>
        {
            var z = todo[k].Key; int seed = todo[k].Value; string name = ColonyWorld.ClaimName(z);
            var p = MatchRuleSet.Create(name).Params; p.Seed = seed; p.CivLevel = ColonyWorld.CivLevelOf(z); p.Party = players; p.DynamicJoin = true; p.LagCompMaxMs = 350f; p.Tuning = tuning.ToArray();
            rows[k] = Play(MatchRuleSet.Create(name, p), z.ToString(), seed, players, false, bots);
            lock (gate)
                while (printed < rows.Length && rows[printed] != null)
                {
                    var r = rows[printed++];
                    Console.WriteLine(string.Format("{0,-17} {1,3} {2,4} {3,-8} {4,7:F1} {5,13} {6,6} {7,14} {8,9} {9,14:F1}", r.Landform, r.Civ, r.Seed, r.Outcome, r.Seconds / 60.0, r.NativeLeft, r.Kills, r.PlayerDeaths, r.Elements, r.LevelsPerPlayer));
                }
        });
        int won = 0, lost = 0, open = 0; double wonMin = 0, elements = 0, levels = 0;
        foreach (var r in rows) { if (r.Outcome == PvePhase.Won) { won++; wonMin += r.Seconds / 60.0; } else if (r.Outcome == PvePhase.Lost) lost++; else open++; elements += r.Elements; levels += r.LevelsPerPlayer; }
        Console.WriteLine();
        Console.WriteLine(string.Format("taken {0} / lost (ship destroyed) {1} / not decided in {2} min {3}; minutes to take it: {4}", won, lost, UntimedCapSec / 60, open, won > 0 ? (wonMin / won).ToString("F1") : "-"));
        Console.WriteLine(string.Format("elements dropped per match {0:F1}; levels per player at the end {1:F1} (averages over all matches)", elements / rows.Length, levels / rows.Length));
        var sb = new StringBuilder();
        sb.AppendLine("label,zone,civ,seed,players,outcome,seconds,natives_left,kills,player_deaths,elements,levels_per_player");
        foreach (var r in rows) sb.AppendLine(string.Join(",", label, r.Landform, r.Civ, r.Seed, players, r.Outcome, r.Seconds.ToString("F1"), r.NativeLeft, r.Kills, r.PlayerDeaths, r.Elements, r.LevelsPerPlayer.ToString("F1")));
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, "p1k_native_claims_" + (label.Length > 0 ? label + "_" : "") + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine("saved: " + path);
        return 0;
    }

}
