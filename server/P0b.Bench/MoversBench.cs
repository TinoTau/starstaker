// 会动的方块体（平台、水）上限调高的负担（用户 2026-12-13 08:50：“调整会动的物体上限会增加多少服务器开销？用户浏览器或移动端开销呢？”）。
// 同一张关卡摆 n 块会动的水（12 x 3 x 12 米，每块自己上下涨落 2 米，一个来回 8 秒），4 个人在上面乱走、跳：一份摆在平地上，一份摆在星球表面。
// 服务器：量整个对局每个 tick 的耗时（模拟的全部），几轮取中位数。
// 客户端：会动的方块体在星球上每一帧要按此刻的位置重建弯的网（ArenaView.DrawMovers → AddBentBox）。这里用同样的分格、同一个 Terrain.BoxPoint 算一遍顶点，
// 量每帧多少顶点、在这台机器的 .NET 上要多久——只是 CPU 那一半；把网交给显卡（Mesh 上传）和画的耗时这里量不到。平地上每块是一个变换，不重建网。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using StarStaker.Sim;

static class MoversBench
{
    public static int Run(string[] args)
    {
        int players = 4, ticks = 1500, rounds = 3;
        var counts = new List<int> { 40, 80, 160 };
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--players") players = int.Parse(args[i + 1]);
            else if (args[i] == "--ticks") ticks = int.Parse(args[i + 1]);
            else if (args[i] == "--rounds") rounds = int.Parse(args[i + 1]);
            else if (args[i] == "--counts") { counts.Clear(); foreach (var c in args[i + 1].Split(',')) counts.Add(int.Parse(c)); }
        }
        const float R = 41f;
        Console.WriteLine("movers  |  n pieces of water (12 x 3 x 12 m, each rising and falling 2 m every 8 s), " + players + " players walking and jumping, " + ticks + " ticks per round, " + rounds + " rounds  |  .NET " + Environment.Version);
        Console.WriteLine("flat: one floor;  planet: radius " + R + " m");
        Console.WriteLine();
        Console.WriteLine("  n    server ms/tick flat   planet     client per frame on the planet: vertices rebuilt, CPU ms (.NET here)");
        double baseF = -1, baseP = -1;
        var all = new List<int> { 0 }; all.AddRange(counts);
        foreach (int n in all) LevelBlueprint.MaxMovers = Math.Max(LevelBlueprint.MaxMovers, n + 1);
        foreach (int n in all)
        {
            var flat = FlatLevel(n); var planet = PlanetLevel(n, R);
            var tf = new List<double>(); var tp = new List<double>();
            for (int r = 0; r < rounds; r++) { tf.Add(TickMs(flat, players, ticks, false)); tp.Add(TickMs(planet, players, ticks, true)); }
            tf.Sort(); tp.Sort();
            double mf = tf[tf.Count / 2], mp = tp[tp.Count / 2];
            if (n == 0) { baseF = mf; baseP = mp; }
            int verts; double frameMs = ClientFrame(planet, out verts);
            Console.WriteLine("  " + n.ToString().PadLeft(3) + "  " + mf.ToString("0.0000").PadLeft(10) + "  " + mp.ToString("0.0000").PadLeft(10)
                + "   " + verts.ToString().PadLeft(7) + "  " + frameMs.ToString("0.000"));
        }
        Console.WriteLine();
        Console.WriteLine("  (n = 0 is the same level without any moving water: flat " + baseF.ToString("0.0000") + ", planet " + baseP.ToString("0.0000") + " ms/tick)");
        Console.WriteLine("  at 30 ticks a second one core has 33.3 ms per tick for all its matches");
        return 0;
    }

    static readonly Vec3 Centre = new Vec3(48f, 45f, 48f);

    static LevelMover Water(Vec3 a, Vec3 up)
    {
        return new LevelMover
        {
            Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, 0f, 0f), Half = new Vec3(6f, 1.5f, 6f) } },
            A = a, B = a + up * 2f, PeriodSec = 8f, Water = true,
        };
    }

    /// <summary>平地：一整块地面，n 块水按格子摆在上面（顶面比地面高 1 米，跳得上去）。</summary>
    static LevelBlueprint FlatLevel(int n)
    {
        int k = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(n + 1))); float cell = 14f, o = 8f, side = k * cell, top = 2f;
        var movers = new List<LevelMover>();
        for (int i = 1; i <= n; i++) { int gx = i % k, gz = i / k; movers.Add(Water(new Vec3(o + (gx + 0.5f) * cell, top - 0.5f, o + (gz + 0.5f) * cell), new Vec3(0f, 1f, 0f))); }
        return new LevelBlueprint
        {
            Name = "bench-movers-flat-" + n, Version = 1, Side = false, Size = o * 2f + side, FailBelowY = 0.5f,
            Solids = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(o + side * 0.5f, top - 1f, o + side * 0.5f), Half = new Vec3(side * 0.5f, 1f, side * 0.5f) } },
            Movers = movers.ToArray(), Start = new Vec3(o + 2f, top, o + 2f), Goal = new Vec3(o + side - 2f, top + 3f, o + side - 2f),
        };
    }

    /// <summary>星球：n 块水在球面上均匀撒开（斐波那契点阵），底面贴着球面，各自沿那里的“上”涨落。</summary>
    static LevelBlueprint PlanetLevel(int n, float r)
    {
        var movers = new List<LevelMover>();
        for (int i = 0; i < n; i++)
        {
            float z = 1f - 2f * (i + 0.5f) / n, rr = (float)Math.Sqrt(Math.Max(0f, 1f - z * z)), a = i * 2.39996323f;
            var d = new Vec3(rr * (float)Math.Cos(a), z, rr * (float)Math.Sin(a));
            if (d.X > 0.97f) continue;
            movers.Add(Water(Centre + d * (r + 1.5f), d));
        }
        return new LevelBlueprint
        {
            Name = "bench-movers-planet-" + n, Version = 1, Side = false, Size = 96f, FailBelowY = 0.5f,
            Rooms = new[] { new LevelRoom { Pos = Centre, Half = new Vec3(r, r, r), Floor = RoomFloor.Planet } },
            Solids = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = Centre + new Vec3(-(r + 0.5f), 0f, 0f), Half = new Vec3(1f, 0.5f, 1f) } },
            Movers = movers.ToArray(), Start = Centre + new Vec3(r, 0f, 0f), Goal = Centre + new Vec3(0f, 0f, -(r + 0.5f)),
        };
    }

    static Simulation Open(LevelBlueprint bp, int players, bool sphere, out int[] ids)
    {
        // 不查上限（MaxMovers 现在是 40）：量的就是超过它以后
        var s = new Simulation(bp.PlayRules());
        ids = new int[players];
        for (int i = 0; i < players; i++)
        {
            ids[i] = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            if (sphere)
            {
                var shape = s.Terrain.ShapeOf(1);
                float z = 1f - 2f * (i + 0.5f) / players, rr = (float)Math.Sqrt(Math.Max(0f, 1f - z * z)), a = i * 2.39996323f + 0.7f;
                s.E[ids[i]].M.Room = 1; s.E[ids[i]].M.Pos = shape.ChartOf(rr * (float)Math.Cos(a), z, rr * (float)Math.Sin(a)); s.E[ids[i]].M.Y = 3.5f;
            }
            else { s.E[ids[i]].M.Pos = new Vec2(10f + 7f * i, 12f); s.E[ids[i]].M.Y = 4f; }
            s.E[ids[i]].M.PeakY = s.E[ids[i]].M.Y;
        }
        return s;
    }

    static double TickMs(LevelBlueprint bp, int players, int ticks, bool sphere)
    {
        int[] ids;
        var s = Open(bp, players, sphere, out ids);
        uint seq = 1;
        Action<int> step = t =>
        {
            for (int i = 0; i < ids.Length; i++)
            {
                float a = t * 0.013f + i * 1.7f + (float)Math.Sin(t * 0.004f + i) * 2f;
                if (!sphere)
                {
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
        return (t1 - t0) * 1000.0 / Stopwatch.Frequency / ticks;
    }

    /// <summary>
    /// 客户端每一帧在星球上做的事（ArenaView.DrawMovers）：每块会动的方块按此刻的位置，用 AddBentBox 同样的分格重新算一遍顶点。
    /// 返回每帧的 CPU 毫秒（在这台机器的 .NET 上，200 帧平均），verts 是每帧的顶点数。
    /// </summary>
    static double ClientFrame(LevelBlueprint bp, out int verts)
    {
        int[] ids;
        var s = Open(bp, 1, true, out ids);
        var t = s.Terrain; var shape = t.ShapeOf(1);
        float cell = Math.Max(1f, 0.15f * shape.Radius);
        verts = 0;
        var v = new List<V3>(); double sink = 0;
        const int frames = 200;
        long t0 = 0;
        for (int f = -20; f < frames; f++)
        {
            if (f == 0) t0 = Stopwatch.GetTimestamp();
            s.Step();
            var boxes = t.BoxesIn(1); int still = t.StaticBoxCount(1);
            v.Clear();   // 客户端现在每帧还新建三张表；这里重用一张，只算顶点（偏少）
            for (int c = still; c < boxes.Length; c++)
            {
                var b = boxes[c];
                float[] lo = { -b.HalfU, b.Bottom, -b.HalfV }, hi = { b.HalfU, b.Top, b.HalfV };
                for (int axis = 0; axis < 3; axis++)
                    for (int side = 0; side < 2; side++)
                    {
                        int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
                        int n1 = Math.Min(16, Math.Max(1, (int)Math.Ceiling((hi[a1] - lo[a1]) / cell))), n2 = Math.Min(16, Math.Max(1, (int)Math.Ceiling((hi[a2] - lo[a2]) / cell)));
                        for (int i = 0; i < n1; i++)
                            for (int j = 0; j < n2; j++)
                                for (int k = 0; k < 4; k++)
                                {
                                    var q = new float[3];
                                    q[axis] = side == 0 ? lo[axis] : hi[axis];
                                    q[a1] = lo[a1] + (hi[a1] - lo[a1]) * (i + (k == 1 || k == 2 ? 1 : 0)) / n1;
                                    q[a2] = lo[a2] + (hi[a2] - lo[a2]) * (j + (k >= 2 ? 1 : 0)) / n2;
                                    v.Add(Terrain.BoxPoint(in b, q[0], q[2], q[1]));
                                }
                    }
            }
            if (f >= 0) verts = v.Count;
            sink += v.Count > 0 ? v[v.Count - 1].X : 0;
        }
        long t1 = Stopwatch.GetTimestamp();
        // 减去模拟本身那一份（Step）：再单独量同样多帧的 Step
        long s0 = Stopwatch.GetTimestamp();
        for (int f = 0; f < frames; f++) s.Step();
        long s1 = Stopwatch.GetTimestamp();
        double ms = ((t1 - t0) - (s1 - s0)) * 1000.0 / Stopwatch.Frequency / frames;
        if (sink == 12345.678) Console.Write("");
        return Math.Max(0, ms);
    }
}
