// 弯方块的服务器负担（ARC-R158：“只要不增加太多服务器负担，就按b来”；ARC-R163：做完以后计算一下服务器负担）。
// 同样多的方块（2x1x2，跳得上去）、同样多的人：一份摆在平地上，一份摆在星球表面（与平地同样大的面积）。人一直乱走、隔一会儿跳一下，碰上方块就被挡住、能跳上去。
// 量的是整个对局每个 tick 的耗时（模拟的全部：移动、碰撞、站在哪、视线……），两份轮流跑几轮取中位数；另外单独量三种地形查询各要多久。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using StarStaker.Sim;

static class CurvedBlocks
{
    public static int Run(string[] args)
    {
        int blocks = 300, players = 4, ticks = 3000, rounds = 5;   // 内部关卡一局最多 4 人（合作）
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--blocks") blocks = int.Parse(args[i + 1]);
            else if (args[i] == "--players") players = int.Parse(args[i + 1]);
            else if (args[i] == "--ticks") ticks = int.Parse(args[i + 1]);
            else if (args[i] == "--rounds") rounds = int.Parse(args[i + 1]);
        }
        const float R = 41f;                                   // 星球半径（房间半宽 41 米）
        float side = (float)Math.Sqrt(4.0 * Math.PI * R * R);  // 同样面积的平地边长
        var planet = PlanetLevel(blocks, R);
        var flat = FlatLevel(blocks, side);
        Console.WriteLine("curved blocks  |  " + blocks + " blocks (2 x 1 x 2 m, can be jumped onto), " + players + " players walking and jumping, " + ticks + " ticks per round, " + rounds + " rounds  |  .NET " + Environment.Version);
        Console.WriteLine("planet radius " + R + " m (surface " + (4.0 * Math.PI * R * R).ToString("0") + " m2)  vs  flat floor " + side.ToString("0.0") + " m square (same area)");
        var tf = new List<double>(); var tp = new List<double>();
        string sf = "", sp = "";
        for (int r = 0; r < rounds; r++)
        {
            tf.Add(TickMs(flat, players, ticks, false, out sf));
            tp.Add(TickMs(planet, players, ticks, true, out sp));
        }
        Console.WriteLine("  flat:   " + sf);
        Console.WriteLine("  planet: " + sp);
        tf.Sort(); tp.Sort();
        double mf = tf[tf.Count / 2], mp = tp[tp.Count / 2];
        Console.WriteLine();
        Console.WriteLine("whole match, mean ms per tick (median of rounds):  flat " + mf.ToString("0.0000") + "   planet " + mp.ToString("0.0000") + "   planet / flat = " + (mp / mf).ToString("0.00"));
        Console.WriteLine("  rounds flat:   " + string.Join(" ", tf.ConvertAll(x => x.ToString("0.0000"))));
        Console.WriteLine("  rounds planet: " + string.Join(" ", tp.ConvertAll(x => x.ToString("0.0000"))));
        Console.WriteLine("  at 30 ticks a second one core runs about " + (1000.0 / 30.0 / mf).ToString("0") + " flat or " + (1000.0 / 30.0 / mp).ToString("0") + " planet matches like this");
        // 单独的地形查询：随机的点，同样多次
        Queries(flat, false); Queries(planet, true);
        return 0;
    }

    static readonly Vec3 Centre = new Vec3(48f, 45f, 48f);

    /// <summary>星球房间：球面上均匀撒 n 块（斐波那契点阵），每块中心离球面 0.5 米（底面贴着球面）。起点在 +X 一侧的球面上，终点在 -Z 一侧。</summary>
    static LevelBlueprint PlanetLevel(int n, float r)
    {
        var solids = new List<BlueprintPart>();
        for (int i = 0; i < n; i++)
        {
            float z = 1f - 2f * (i + 0.5f) / n, rr = (float)Math.Sqrt(Math.Max(0f, 1f - z * z)), a = i * 2.39996323f;
            var d = new Vec3(rr * (float)Math.Cos(a), z, rr * (float)Math.Sin(a));
            if (d.X > 0.97f) continue;   // 起点附近空着
            solids.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = Centre + d * (r + 0.5f), Half = new Vec3(1f, 0.5f, 1f), Yaw = i * 37f % 360f });
        }
        return new LevelBlueprint
        {
            Name = "bench-planet", Version = 1, Side = false, Size = 96f, FailBelowY = 0.5f,
            Rooms = new[] { new LevelRoom { Pos = Centre, Half = new Vec3(r, r, r), Floor = RoomFloor.Planet } },
            Solids = solids.ToArray(), Start = Centre + new Vec3(r, 0f, 0f), Goal = Centre + new Vec3(0f, 0f, -(r + 0.5f)),
        };
    }

    /// <summary>平地：一整块地面，上面按格子撒 n 块（每格里位置、朝向错开一点）。起点在一个角上。</summary>
    static LevelBlueprint FlatLevel(int n, float side)
    {
        float top = 2f, o = 8f;
        var solids = new List<BlueprintPart> { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(o + side * 0.5f, top - 1f, o + side * 0.5f), Half = new Vec3(side * 0.5f, 1f, side * 0.5f) } };
        int k = (int)Math.Ceiling(Math.Sqrt(n)); float cell = side / k; var rnd = new Random(7);
        for (int i = 0; i < k * k && solids.Count <= n; i++)
        {
            int gx = i % k, gz = i / k;
            if (gx == 0 && gz == 0) continue;   // 起点那一格空着
            solids.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(o + (gx + 0.3f + 0.4f * (float)rnd.NextDouble()) * cell, top + 0.5f, o + (gz + 0.3f + 0.4f * (float)rnd.NextDouble()) * cell), Half = new Vec3(1f, 0.5f, 1f), Yaw = i * 37f % 360f });
        }
        return new LevelBlueprint
        {
            Name = "bench-flat", Version = 1, Side = false, Size = o * 2f + side, FailBelowY = 0.5f,
            Solids = solids.ToArray(), Start = new Vec3(o + 2f, top, o + 2f), Goal = new Vec3(o + side - 2f, top + 3f, o + side - 2f),
        };
    }

    static Simulation Open(LevelBlueprint bp, int players, bool sphere, out int[] ids)
    {
        var p = bp.Validate();
        if (p.Count > 0) throw new InvalidOperationException(bp.Name + ": " + string.Join(" | ", p.ToArray()));
        var s = new Simulation(bp.PlayRules());
        ids = new int[players];
        for (int i = 0; i < players; i++)
        {
            ids[i] = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            if (ids[i] < 0) throw new InvalidOperationException("the level takes at most " + i + " players");
            // 人散开：星球上按斐波那契点阵，平地上按格子；都站在地面上（方块之间）
            if (sphere)
            {
                var shape = s.Terrain.ShapeOf(1);
                float z = 1f - 2f * (i + 0.5f) / players, rr = (float)Math.Sqrt(Math.Max(0f, 1f - z * z)), a = i * 2.39996323f + 0.7f;
                s.E[ids[i]].M.Room = 1; s.E[ids[i]].M.Pos = shape.ChartOf(rr * (float)Math.Cos(a), z, rr * (float)Math.Sin(a)); s.E[ids[i]].M.Y = 0.5f;
            }
            else
            {
                float side = bp.Size - 16f;
                s.E[ids[i]].M.Pos = new Vec2(8f + side * (0.1f + 0.8f * ((i * 0.618f) % 1f)), 8f + side * (0.1f + 0.8f * ((i * 0.382f + 0.5f) % 1f))); s.E[ids[i]].M.Y = 2.5f;
            }
            s.E[ids[i]].M.PeakY = s.E[ids[i]].M.Y;
        }
        return s;
    }

    /// <summary>跑 ticks 个 tick（先空跑 300 个热身），返回每个 tick 平均多少毫秒。人一直走，方向慢慢转，每 2 秒跳一下。</summary>
    static double TickMs(LevelBlueprint bp, int players, int ticks, bool sphere, out string what)
    {
        int[] ids;
        var s = Open(bp, players, sphere, out ids);
        uint seq = 1;
        double walked = 0; int onTop = 0, deaths = 0, stuck = 0; var last = new Vec2[ids.Length]; var wasAlive = new bool[ids.Length];
        float floorY = sphere ? 0f : 2f;
        for (int i = 0; i < ids.Length; i++) { last[i] = s.E[ids[i]].M.Pos; wasAlive[i] = true; }
        Action<int> step = t =>
        {
            for (int i = 0; i < ids.Length; i++)
            {
                float a = t * 0.013f + i * 1.7f + (float)Math.Sin(t * 0.004f + i) * 2f;
                if (!sphere)
                {
                    // 平地有边：离边不到 6 米就朝中间走（星球没有边）
                    var at = s.E[ids[i]].M.Pos; float mid = bp.Size * 0.5f, half = mid - 8f;
                    if (Math.Abs(at.X - mid) > half - 6f || Math.Abs(at.Z - mid) > half - 6f) a = (float)Math.Atan2(mid - at.Z, mid - at.X);
                }
                byte b = (t + i * 7) % 60 == 0 ? InputCmd.Jump : (byte)0;
                s.SubmitInput(ids[i], InputCmd.From(new Vec2((float)Math.Cos(a), (float)Math.Sin(a)), a, b), seq, 0, -1f);
            }
            seq++;
            s.Step();
        };
        for (int t = 0; t < 300; t++) step(t);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long t0 = Stopwatch.GetTimestamp();
        for (int t = 300; t < 300 + ticks; t++) step(t);
        long t1 = Stopwatch.GetTimestamp();
        // 核对（不计时）：再跑一遍同样的输入，数一数人走了多远、有多少时间站在方块顶上、倒下几次——确认两份都真的在方块之间走
        var shape = s.Terrain.ShapeOf(sphere ? 1 : 0);
        for (int t = 300 + ticks; t < 300 + 2 * ticks; t++)
        {
            step(t);
            for (int i = 0; i < ids.Length; i++)
            {
                var m = s.E[ids[i]].M; bool al = s.E[ids[i]].Alive;
                if (al && wasAlive[i]) { float d = shape.GroundDist(last[i], m.Pos); walked += d; if (d < 0.05f) stuck++; }
                if (!al && wasAlive[i]) deaths++;
                if (al && m.Y > floorY + 0.9f) onTop++;
                last[i] = m.Pos; wasAlive[i] = al;
            }
        }
        what = "walked " + (walked / ids.Length).ToString("0") + " m per player in " + (ticks / 30.0).ToString("0") + " s, on top of a block " + (100.0 * onTop / (ticks * ids.Length)).ToString("0.0") + "% of the time, held up (moved < 5 cm in a tick) " + (100.0 * stuck / (ticks * ids.Length)).ToString("0.0") + "%, " + deaths + " deaths";
        return (t1 - t0) * 1000.0 / Stopwatch.Frequency / ticks;
    }

    /// <summary>三种地形查询（脚下站在哪、一点被不被挡、两点之间的视线）各随机问 20 万次，每次多少纳秒。</summary>
    static void Queries(LevelBlueprint bp, bool sphere)
    {
        int[] ids;
        var s = Open(bp, 1, sphere, out ids);
        var t = s.Terrain; int room = sphere ? 1 : 0; var rnd = new Random(3);
        const int n = 200000;
        var pts = new Vec2[n]; var ys = new float[n];
        float side = bp.Size - 16f;
        for (int i = 0; i < n; i++)
        {
            if (sphere) { pts[i] = new Vec2((float)rnd.NextDouble() * bp.Size, (float)rnd.NextDouble() * bp.Size); ys[i] = (float)rnd.NextDouble() * 3f; }
            else { pts[i] = new Vec2(8f + (float)rnd.NextDouble() * side, 8f + (float)rnd.NextDouble() * side); ys[i] = 2f + (float)rnd.NextDouble() * 3f; }
        }
        double sink = 0;
        long a0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < n; i++) sink += t.Ground(room, pts[i].X, pts[i].Z, 0.4f, ys[i]);
        long a1 = Stopwatch.GetTimestamp();
        for (int i = 0; i < n; i++) if (t.BlocksAt(room, pts[i], ys[i])) sink += 1;
        long a2 = Stopwatch.GetTimestamp();
        int los = 0;
        for (int i = 0; i + 1 < n; i += 2)
        {
            // 视线：两点相距 10 米以内（太远的在球面上被地平线挡住，不算方块）
            Vec2 b = pts[i + 1];
            if (sphere) { Vec2 rel = new Vec2((float)rnd.NextDouble() * 10f - 5f, (float)rnd.NextDouble() * 10f - 5f); float by; t.ShapeOf(room).FromLocal(pts[i], 1f, rel, 0f, out b, out by); }
            else b = new Vec2(pts[i].X + (float)rnd.NextDouble() * 10f - 5f, pts[i].Z + (float)rnd.NextDouble() * 10f - 5f);
            if (t.Los(room, pts[i], b)) los++;
        }
        long a3 = Stopwatch.GetTimestamp();
        double f = 1e9 / Stopwatch.Frequency;
        Console.WriteLine("queries on " + (sphere ? "planet" : "flat  ") + ":  stand-height " + ((a1 - a0) * f / n).ToString("0") + " ns   point-blocked " + ((a2 - a1) * f / n).ToString("0") + " ns   line-of-sight (<=7 m) " + ((a3 - a2) * f / (n / 2)).ToString("0") + " ns   (" + (sink + los).ToString("0") + ")");
    }
}
