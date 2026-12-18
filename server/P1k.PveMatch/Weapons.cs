// 武器强度（--weapons；TPL-R68“设计各种简单场景来测试武器在各种肉鸽等级下的强度，再用来平衡 pve 对局的难度”）。
// 一个人（代打，有操作的打法）拿一种主武器、肉鸽等级定死（三个维度都是同一级；不掉元素，打的过程中不升级），在几个简单场景里各打一局：
//   swarm   ：小怪多到一个人杀不完（没有堡垒，小怪、射手、飞的都冲着人来，在离场地中心 40 米的一圈上登场），3 分钟。量每分钟杀多少只、死几次——一个人的清怪能力。
//   elites  ：只来精英，20 秒一只，在 30 米外登场，5 分钟。量打死一只精英要几秒（从第一次挨打算起）、打死几只、死几次。
//   chief   ：开局就来首领（没巨大化的），没有别的怪，5 分钟。量打死首领要几秒（打不死记 -）、死几次。
//   command ：不用代打：有土著堡垒的占领局里，人贴着土著的指挥室站（选中间没有别的建筑挡着的那一面；近战 1 米、远程 6 米），朝它出手 20 秒，
//             量每秒打掉多少、一个人把它打毁要几分钟（指挥室只能打毁，TPL-R67；耐久是 Pve.NativeFortHealth 按土著的栋数平摊）。
// 等级：0 是一把只带 1 级范围的主武器（1-0-0，装备的下限），2、4、6 是三个维度都到这一级（6 是上限 MainMax）。
// 副武器（用户 2026-12-18“副武器是用来应对精英和首领的，如果测试中打不死，就加入副武器试试”）：elites、chief 两个场景另外每种副武器各跑一遍，
// 副武器的等级跟主武器的等级走（最高 SecMax 5 级）；swarm、command 只带主武器（“主武器加肉鸽等级应该就能轻松消灭土著小怪”）。
// 文明等级照 --civ（默认 5）；command 场景的产区是土卫二的，文明等级是星球定的（5）。代打不当场建造、不穿防具（没有套装效果）。
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarStaker.Sim;

static partial class Program
{
    sealed class WeaponScene { public string Name; public string[] Sets; public bool Secondaries; }

    static readonly WeaponScene[] WeaponScenes =
    {
        new WeaponScene { Name = "swarm", Sets = new[] { "Pve.Fort.Layout=none", "Pve.MatchSec=180", "Pve.BossLastSec=0", "Pve.EliteEverySec=100000", "Pve.SpawnBasePerSec=6", "Pve.SpawnRampPerMin=0", "Pve.SwarmEntryDist=40",
            "Units.native-grunt.HuntsPlayers=true", "Units.native-shooter.HuntsPlayers=true", "Units.native-flyer.HuntsPlayers=true" } },
        new WeaponScene { Name = "elites", Secondaries = true, Sets = new[] { "Pve.Fort.Layout=none", "Pve.MatchSec=300", "Pve.BossLastSec=0", "Pve.EliteEverySec=20", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.HeavyEntryDist=30" } },
        new WeaponScene { Name = "chief", Secondaries = true, Sets = new[] { "Pve.Fort.Layout=none", "Pve.MatchSec=310", "Pve.BossLastSec=300", "Pve.EliteEverySec=100000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.HeavyEntryDist=30" } },
    };

    static readonly int[] WeaponLevels = { 0, 2, 4, 6 };
    const float CommandHitSec = 20f;

    static readonly string[] SecondaryNames = { "mine", "smoke", "eye", "barrier", "station" };   // 和 Loadout 的写法一样

    /// <summary>一格的统计（种子平均）：每分钟杀几只、死几次、打死几只精英、打死要几秒（只算打死过的局）及打死过的局数。</summary>
    sealed class Cell { public double KillsPerMin, Deaths, ElitesKilled, Ttk; public int TtkN, N; }

    static int RunWeapons(int civ, int seeds, int firstSeed, string[] sets, int jobs, string bots, string outDir, string label)
    {
        var probe = MatchRuleSet.Create("pve-zone");
        var todo = new List<int[]>();   // 武器下标、等级下标、场景下标、种子、副武器（-1 为不带）
        for (int w = 0; w < UnitIds.Length; w++) for (int l = 0; l < WeaponLevels.Length; l++) for (int c = 0; c < WeaponScenes.Length; c++)
            for (int sec = -1; sec < (WeaponScenes[c].Secondaries ? SecondaryNames.Length : 0); sec++) for (int s = 0; s < seeds; s++) todo.Add(new[] { w, l, c, firstSeed + s, sec });
        Console.WriteLine("weapon strength | 1 " + bots + " bot player | " + UnitIds.Length + " weapons x " + WeaponLevels.Length + " levels, scenes " + string.Join(", ", Array.ConvertAll(WeaponScenes, x => x.Name)) + " (elites and chief also with each secondary) and command | "
            + todo.Count + " matches, " + jobs + " at a time | civ " + civ + (label.Length > 0 ? " | label " + label : ""));
        if (sets.Length > 0) Console.WriteLine("overrides: " + string.Join(";", sets));
        var rows = new Row[todo.Count]; int done = 0; object gate = new object();
        System.Threading.Tasks.Parallel.For(0, todo.Count, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = jobs }, k =>
        {
            int[] t = todo[k]; int lv = WeaponLevels[t[1]]; var scene = WeaponScenes[t[2]];
            var tuning = new List<string>(scene.Sets) { "Growth.ElementDropChance=0", "Growth.EliteElements=0", "Growth.StartRange=" + lv, "Growth.StartSpeed=" + lv, "Growth.StartTrack=" + lv,
                "Growth.StartSecLevel=" + Math.Min(lv, probe.Growth.SecMax) };
            tuning.AddRange(sets);
            string wear = "weapon:" + probe.Weapons[probe.Units[UnitIds[t[0]]].Weapon].Name + ":1-0-0" + (t[4] >= 0 ? ";sec:" + SecondaryNames[t[4]] : "");
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = t[3], Landform = Landform.Plain, TerrainSeed = 1, CivLevel = civ, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning.ToArray() });
            rows[k] = Play(rules, scene.Name, t[3], 1, false, bots, new[] { wear });
            lock (gate) { done++; if (done % 50 == 0) Console.WriteLine("  " + done + " / " + todo.Count); }
        });
        var sb = new StringBuilder("label,weapon,level,secondary,scene,seed,outcome,seconds,player_kills,player_deaths,elites_killed,elite_ttk,boss_ttk,command_dps\n");
        for (int k = 0; k < todo.Count; k++)
        {
            int[] t = todo[k]; var r = rows[k];
            sb.AppendLine(string.Join(",", label, probe.Units[UnitIds[t[0]]].Name, WeaponLevels[t[1]], t[4] >= 0 ? SecondaryNames[t[4]] : "none", WeaponScenes[t[2]].Name, t[3], r.Outcome, r.Seconds.ToString("F1"),
                r.PlayerKills, r.PlayerDeaths, r.ElitesKilled, r.EliteTtk.ToString("F1"), r.BossTtk.ToString("F1"), ""));
        }
        Func<int, int, int, int, Cell> cell = (w, l, c, sec) =>
        {
            var x = new Cell();
            for (int k = 0; k < todo.Count; k++)
            {
                int[] t = todo[k]; if (t[0] != w || t[1] != l || t[2] != c || t[4] != sec) continue;
                var r = rows[k]; x.N++;
                x.KillsPerMin += r.PlayerKills / Math.Max(1.0 / 60, r.Seconds / 60.0); x.Deaths += r.PlayerDeaths; x.ElitesKilled += r.ElitesKilled;
                double ttk = WeaponScenes[c].Name == "elites" ? r.EliteTtk : r.BossTtk;
                if (ttk >= 0) { x.Ttk += ttk; x.TtkN++; }
            }
            x.KillsPerMin /= x.N; x.Deaths /= x.N; x.ElitesKilled /= x.N; if (x.TtkN > 0) x.Ttk /= x.TtkN;
            return x;
        };
        Func<Cell, string> ttkText = x => x.TtkN > 0 ? x.Ttk.ToString("F0") + (x.TtkN < x.N ? "(" + x.TtkN + "/" + x.N + ")" : "") : "-";
        int swarm = Array.FindIndex(WeaponScenes, x => x.Name == "swarm"), elites = Array.FindIndex(WeaponScenes, x => x.Name == "elites"), chief = Array.FindIndex(WeaponScenes, x => x.Name == "chief");
        // 一、只带主武器（种子平均）
        Console.WriteLine();
        Console.WriteLine("main weapon only");
        Console.WriteLine("weapon         level | swarm kills/min deaths | elites ttk-s killed deaths | chief ttk-s deaths | command dmg/s minutes");
        for (int w = 0; w < UnitIds.Length; w++)
            for (int l = 0; l < WeaponLevels.Length; l++)
            {
                Cell sw = cell(w, l, swarm, -1), el = cell(w, l, elites, -1), ch = cell(w, l, chief, -1);
                double hp; double dps = CommandDps(UnitIds[w], WeaponLevels[l], sets, out hp);
                sb.AppendLine(string.Join(",", label, probe.Units[UnitIds[w]].Name, WeaponLevels[l], "none", "command", "", "", CommandHitSec, "", "", "", "", "", dps.ToString("F1")));
                Console.WriteLine(string.Format("{0,-14} {1,5} | {2,15:F1} {3,6:F1} | {4,11} {5,6:F1} {6,6:F1} | {7,11} {8,6:F1} | {9,13:F1} {10,7}",
                    probe.Units[UnitIds[w]].Name, WeaponLevels[l], sw.KillsPerMin, sw.Deaths, ttkText(el), el.ElitesKilled, el.Deaths, ttkText(ch), ch.Deaths, dps, dps > 0 ? (hp / dps / 60.0).ToString("F1") : "-"));
            }
        // 二、加上副武器（副武器的等级跟主武器的等级走，最高 SecMax）
        Console.WriteLine();
        Console.WriteLine("with a secondary (its level follows the main weapon's, at most " + probe.Growth.SecMax + ")");
        Console.WriteLine("weapon         level secondary | elites ttk-s killed deaths | chief ttk-s deaths");
        for (int w = 0; w < UnitIds.Length; w++)
            for (int l = 0; l < WeaponLevels.Length; l++)
                for (int sec = -1; sec < SecondaryNames.Length; sec++)
                {
                    Cell el = cell(w, l, elites, sec), ch = cell(w, l, chief, sec);
                    Console.WriteLine(string.Format("{0,-14} {1,5} {2,-9} | {3,11} {4,6:F1} {5,6:F1} | {6,11} {7,6:F1}",
                        probe.Units[UnitIds[w]].Name, WeaponLevels[l], sec >= 0 ? SecondaryNames[sec] : "none", ttkText(el), el.ElitesKilled, el.Deaths, ttkText(ch), ch.Deaths));
                }
        Directory.CreateDirectory(outDir);
        string path = Path.Combine(outDir, "p1k_weapons_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine("saved: " + path);
        return 0;
    }

    /// <summary>
    /// command 场景：一个人（不用代打）贴着土著的指挥室朝它出手 CommandHitSec 秒，每秒打掉多少；hp 是指挥室的满耐久。
    /// 站在中间没有别的建筑挡着的那一面（四面挨个试，Terrain.FortBuildingHit 先碰到的是它）；近战离墙 1 米，远程 6 米；人不会死（每 tick 补满）。
    /// </summary>
    static double CommandDps(int unit, int level, string[] sets, out double hp)
    {
        var zone = ColonyWorld.FirstNative(); string name = ColonyWorld.ClaimName(zone);
        var tuning = new List<string> { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Pve.GarrisonByCiv.5=1", "Growth.StartRange=" + level, "Growth.StartSpeed=" + level, "Growth.StartTrack=" + level };
        tuning.AddRange(sets);
        var p = MatchRuleSet.Create(name).Params; p.Seed = 1; p.CivLevel = ColonyWorld.CivLevelOf(zone); p.Party = 1; p.DynamicJoin = true; p.Tuning = tuning.ToArray();
        var s = new Simulation(MatchRuleSet.Create(name, p));
        int a = s.JoinPlayer(-1, unit); s.Step();
        int b = -1;
        for (int k = 0; k < s.Terrain.FortBuildings; k++) if (s.Terrain.FortBuildingIsNative(k) && s.Terrain.Fort.Units[k].IsCommand) b = k;
        if (b < 0) throw new InvalidOperationException("the native fortress has no command room");
        var u = s.Terrain.Fort.Units[b]; int e = s.FortBuildingEntity(b); hp = s.E[e].Shield;
        float off = s.Rules.Weapons[s.Rules.Units[unit].Weapon].ProjectileSpeed <= 0f && !s.Rules.Weapons[s.Rules.Units[unit].Weapon].Hitscan ? 1f : 6f;
        var c = u.Centre; float mid = (u.Min.Y + u.Max.Y) * 0.5f;
        var sides = new[] { new Vec2(u.Max.X + off, c.Z), new Vec2(u.Min.X - off, c.Z), new Vec2(c.X, u.Max.Z + off), new Vec2(c.X, u.Min.Z - off) };
        Vec2 at = sides[0]; bool found = false;
        foreach (var side in sides) if (!found && s.Terrain.FortBuildingHit(side, s.Terrain.FieldHeight(side.X, side.Z) + s.Rules.SightHeight, c, mid) == b) { at = side; found = true; }
        if (!found) throw new InvalidOperationException("every side of the command room has another building in the way");
        float facing = (float)Math.Atan2(c.Z - at.Z, c.X - at.X); uint seq = 1;
        s.E[a].M.Pos = at; s.E[a].M.SafeLeft = 0;
        float before = s.E[e].Shield;
        for (int k = 0; k < (int)(CommandHitSec * s.Rules.TickHz); k++)
        {
            s.E[a].Shield = 1e6f;
            s.SubmitInput(a, InputCmd.From(new Vec2(0f, 0f), facing, InputCmd.Light, 0f), seq++, 0, 0f);
            s.Step();
        }
        return (before - s.E[e].Shield) / CommandHitSec;
    }

}
