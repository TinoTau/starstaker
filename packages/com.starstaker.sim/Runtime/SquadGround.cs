// 战术小队、双船的场地（SQD-13）：随机的地貌，生成半张、另一半对称；旗、两条船、每条船的出生点与掩体都在这里定。
// 模拟与客户端都只经 Terrain.LoadZone 走到这里，所以两边逐位相同（客户端只收到“哪一种地貌、哪个种子”）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>旗在哪（没有旗的玩法里是“中场”的集合点）；每一方的船停在哪；每一方的出生点（[阵营][第几个]）。</summary>
        public Vec2 FlagSpot;
        public Vec2[] ShipSpots = new Vec2[0];
        public Vec2[][] SquadSpawns = new Vec2[0][];

        /// <summary>
        /// 在已经生成好的地貌上摆出小队的场地：平地图先撒随机墙段；整张图左右翻成对称；群岛固定在退潮（岛之间有陆路）；
        /// 然后定旗、0 方的船、出生点与掩体，再翻一次把它们搬到 1 方。摆不下（船或出生点落在水里、崖上，或者走不到中场）时抛 InvalidOperationException，
        /// 由规则集换下一种地貌（MatchRuleSet.ApplyLandform）。
        /// </summary>
        void LoadSquadGround(MatchRuleSet rules)
        {
            if (rules.Factions.Length != 2) throw new ArgumentException("the squad ground is laid out for two sides; rule set '" + rules.Name + "' has " + rules.Factions.Length);
            Vec2 s0 = rules.Factions[0].Spawn, s1 = rules.Factions[1].Spawn;
            if (Math.Abs(s0.X + s1.X - Size) > 0.01f || Math.Abs(s0.Z - s1.Z) > 0.01f || s0.X >= Size * 0.5f)
                throw new ArgumentException("the squad ground is mirrored left to right: side 0 must spawn in the left half and side 1 at its mirror image");
            ApplyRules(rules);
            if (Landform == Landform.Flat && rules.WallDensity > 0f) ScatterWalls(rules.WallDensity, layout.Rng, new[] { s0, s1 }, rules.SpawnWallClearance);
            MirrorLeftToRight();
            if (Landform == Landform.Archipelago) SetWaterLevel(rules.Land.TideLow);   // 占位：小队里的群岛一直是退潮（潮汐是 PvE 的地貌事件）

            var q = rules.Squad;
            float shipR = rules.Units[MatchRuleSet.UnitShip].Radius, half = Size * 0.5f;
            // 旗：中线上离正中最近的一块能站的地方（中线上的点左右对称）
            FlagSpot = SeamSpot(half, 1f);
            var toFlag = new DistanceField(NavN);
            toFlag.Build(this, (int)Math.Floor(FlagSpot.X / NavCell), (int)Math.Floor(FlagSpot.Z / NavCell));
            // 0 方的船：出生点背后（远离中场的一侧），挪到最近的一块放得下、船前面走得到中场的空地
            Vec2 outward = new Vec2(-1f, 0f);
            Vec2 want = s0 + outward * q.ShipBehindSpawn;
            float edge = shipR + 1f;
            want = new Vec2(Math.Max(edge, want.X), Math.Min(Size - edge, Math.Max(edge, want.Z)));
            if (q.SpawnPoints < 1) throw new ArgumentException("Squad.SpawnPoints must be at least 1");
            double arc = q.SpawnArcDeg * Math.PI / 180.0;
            // 出生点在船朝中场的一侧排成一段弧，相邻两个之间从船边砌一道掩体隔开（SQD-11）。
            // 停船的位置要让这些掩体真的挡得住、出生点走得到中场：每个候选位置都把掩体砌出来查一遍，不行就拆掉换下一个位置
            var pts = new Vec2[q.SpawnPoints];
            byte[] before = (byte[])solid.Clone();
            Vec2 ship = ShipSpot(want, shipR, half, toFlag, q, arc, at =>
            {
                for (int k = 0; k < pts.Length; k++) pts[k] = SpawnPointAt(at, k, q, arc);
                for (int k = 0; k + 1 < pts.Length; k++)
                {
                    double ang = (k + 0.5 - (pts.Length - 1) * 0.5) * arc;
                    var dir = new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang));
                    AddWall(at + dir * (shipR + 1.5f), at + dir * (q.SpawnRing + q.SpawnCoverBeyond));
                }
                for (int k = 0; k < pts.Length; k++) ClearDisc(pts[k], q.SpawnClear);
                bool good = true;
                for (int k = 0; k + 1 < pts.Length && good; k++) good = !Los(MainRoom, pts[k], pts[k + 1]);
                // 掩体砌好之后每个出生点还得站得住、走得到中场（掩体可能正好把路堵死）
                if (good)
                {
                    Version++;
                    toFlag.Build(this, (int)Math.Floor(FlagSpot.X / NavCell), (int)Math.Floor(FlagSpot.Z / NavCell));
                    for (int k = 0; k < pts.Length && good; k++) good = !CircleBlocked(MainRoom, pts[k].X, pts[k].Z, 0.6f) && toFlag.Reached(pts[k]);
                }
                if (!good)
                {
                    Array.Copy(before, solid, solid.Length); Version++;
                    toFlag.Build(this, (int)Math.Floor(FlagSpot.X / NavCell), (int)Math.Floor(FlagSpot.Z / NavCell));
                }
                return good;
            });
            MirrorLeftToRight();   // 0 方的掩体与空地搬到 1 方
            // 摆完之后再查一遍：每个出生点都站得住、走得到中场
            toFlag.Build(this, (int)Math.Floor(FlagSpot.X / NavCell), (int)Math.Floor(FlagSpot.Z / NavCell));
            for (int k = 0; k < pts.Length; k++)
                if (CircleBlocked(MainRoom, pts[k].X, pts[k].Z, 0.6f) || !toFlag.Reached(pts[k]))
                    throw new InvalidOperationException("spawn point " + k + " at (" + pts[k].X + ", " + pts[k].Z + ") is blocked or cannot reach the middle of the arena");
            var mirrored = new Vec2[pts.Length];
            for (int k = 0; k < pts.Length; k++) mirrored[k] = new Vec2(Size - pts[k].X, pts[k].Z);
            ShipSpots = new[] { ship, new Vec2(Size - ship.X, ship.Z) };
            SquadSpawns = new[] { pts, mirrored };
            RebuildCoverObstacles();
        }

        /// <summary>中线（x 固定）上离场地正中最近、放得下半径 radius、寻路格也能走的一点；整条中线都不行时抛错。</summary>
        Vec2 SeamSpot(float x, float radius)
        {
            float mid = Size * 0.5f;
            for (int step = 0; step <= (int)mid - 2; step++)
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    if (step == 0 && sign > 0) continue;
                    var at = new Vec2(x, mid + sign * step);
                    if (!CircleBlocked(MainRoom, at.X, at.Z, radius) && NavOpen((int)Math.Floor(at.X / NavCell), (int)Math.Floor(at.Z / NavCell))) return at;
                }
            throw new InvalidOperationException("no standable ground anywhere on the centre line");
        }

        /// <summary>
        /// 离 want 最近、放得下船的一块空地：整个船身底下没有墙、寻路格都能走（不在崖壁上）、不在水里，船朝中场的一侧有一点走得到中场；
        /// 它的每个出生点都在自己的半场里、不在水里；coversWork 把出生点的掩体砌出来查视线，挡不住的位置不要。一圈一圈往外找（每圈 1 米、16 个方向），不出自己的半场；找不到抛错。
        /// </summary>
        Vec2 ShipSpot(Vec2 want, float radius, float half, DistanceField toFlag, SquadRules q, double arc, Func<Vec2, bool> coversWork)
        {
            for (int ring = 0; ring <= (int)half; ring++)
                for (int k = 0; k < (ring == 0 ? 1 : 16); k++)
                {
                    double ang = k * Math.PI / 8.0;
                    var at = new Vec2(want.X + ring * (float)Math.Cos(ang), want.Z + ring * (float)Math.Sin(ang));
                    if (at.X < radius + 1f || at.Z < radius + 1f || at.X > half - radius - 1f || at.Z > Size - radius - 1f) continue;
                    if (CircleBlocked(MainRoom, at.X, at.Z, radius) || !Dry(at)) continue;
                    bool open = true;
                    for (int p = 0; p < q.SpawnPoints && open; p++)
                    {
                        Vec2 sp = SpawnPointAt(at, p, q, arc);
                        open = sp.X >= 2f && sp.Z >= 2f && sp.X <= half - 2f && sp.Z <= Size - 2f && Dry(sp);
                        // 与下一个出生点之间的那道掩体要挡得住视线：坡上的掩体顶比两头连线低就挡不住，这样的地方不停船
                        if (open && p + 1 < q.SpawnPoints)
                        {
                            Vec2 next = SpawnPointAt(at, p + 1, q, arc), mid = (sp + next) * 0.5f;
                            float line = (FieldHeight(sp.X, sp.Z) + FieldHeight(next.X, next.Z)) * 0.5f + SightHeight;
                            open = FieldHeight(mid.X, mid.Z) + CoverHeight > line + CoverSightMargin;
                        }
                    }
                    for (int c = 0; c < 8 && open; c++)
                    {
                        double a = c * Math.PI / 4.0;
                        open = Dry(new Vec2(at.X + radius * (float)Math.Cos(a), at.Z + radius * (float)Math.Sin(a))) && NavOpen((int)Math.Floor((at.X + radius * (float)Math.Cos(a)) / NavCell), (int)Math.Floor((at.Z + radius * (float)Math.Sin(a)) / NavCell));
                    }
                    if (!open || !NavOpen((int)Math.Floor(at.X / NavCell), (int)Math.Floor(at.Z / NavCell))) continue;
                    if (!toFlag.Reached(new Vec2(at.X + radius + 1.5f, at.Z))) continue;
                    if (!coversWork(at)) continue;
                    return at;
                }
            throw new InvalidOperationException("no ground for a transport ship near (" + want.X + ", " + want.Z + ")");
        }

        /// <summary>选停船位置时，掩体顶要比两个出生点的视线高出这么多才算挡得住（米；几何上的余量，不是玩法数值：掩体按格子砌，顶面取格子正中的地面）。</summary>
        const float CoverSightMargin = 0.1f;

        /// <summary>船在 ship 时它的第 k 个出生点：朝中场（+X）的一段弧上，离船 SpawnRing 米，相邻两个隔 SpawnArcDeg 度。</summary>
        static Vec2 SpawnPointAt(Vec2 ship, int k, SquadRules q, double arc)
        {
            double ang = (k - (q.SpawnPoints - 1) * 0.5) * arc;
            return new Vec2(ship.X + q.SpawnRing * (float)Math.Cos(ang), ship.Z + q.SpawnRing * (float)Math.Sin(ang));
        }

        /// <summary>这一点的地面不在水面以下。</summary>
        bool Dry(Vec2 p) { return WaterLevel == NoWater || FieldHeight(p.X, p.Z) >= WaterLevel; }

        /// <summary>
        /// 按现在的掩体格重新列出“天然障碍”（客户端照这张表画方块）：顶棚（石桥）原样留着，掩体按每一行里连着的格子各合成一块。
        /// 小队的场地在地貌之上又加了随机墙段、出生点的掩体，还清出了出生点的空地，原来那张表对不上了。
        /// </summary>
        void RebuildCoverObstacles()
        {
            var list = new List<Obstacle>();
            if (Obstacles != null)
                for (int k = 0; k < Obstacles.Length; k++)
                {
                    var o = Obstacles[k];
                    if (Kind((int)Math.Floor((o.MinX + o.MaxX) * 0.5f), (int)Math.Floor((o.MinZ + o.MaxZ) * 0.5f)) == 3) list.Add(o);
                }
            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    if (solid[z * N + x] != 1) continue;
                    int x1 = x;
                    while (x1 + 1 < N && solid[z * N + x1 + 1] == 1) x1++;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int c = x; c <= x1 + 1; c++)
                        for (int dz = 0; dz <= 1; dz++) { float h = FieldHeight(c, z + dz); if (h < lo) lo = h; if (h > hi) hi = h; }
                    list.Add(new Obstacle { MinX = x, MaxX = x1 + 1, MinZ = z, MaxZ = z + 1, Bottom = lo, Top = hi + CoverHeight });
                    x = x1;
                }
            Obstacles = list.ToArray();
            Version++;
        }
    }
}
