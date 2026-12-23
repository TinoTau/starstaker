// 画面：地形的网格（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：BuildTerrain、BuildLandform、RebuildBentBlocks、BuildSphereFloors、AddBentBox、AddTriFacing、BuildShell、Bend、ToMesh、AddBox……
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        // ------------------------------------------------------------------ 地形
        public void BuildTerrain(StarStaker.Sim.Terrain t, MatchRuleSet rules)
        {
            arenaSize = rules.ArenaSize;
            zones.Clear(); zones.AddRange(rules.Zones);
            terrain = t;
            var main = t.ShapeOf(StarStaker.Sim.Terrain.MainRoom); // 按模板生成的场地在主房间（ARC-R155 第 1 步：网格只画主房间的）
            for (int i = 0; i < land.Length; i++) land[i] = null;
            BuildSphereFloors(t);
            if (main.Sphere)
            {
                // PvP 的球场：地面与掩体（弯的方块）都由 BuildSphereFloors 按房间建
                floor = null;
                walls = ToMesh(walls, new List<Vector3>(), new List<Vector3>(), new List<int>());
                rim = ToMesh(rim, new List<Vector3>(), new List<Vector3>(), new List<int>());
                return;
            }
            if (main.Shell) { BuildShell(t, main); return; }
            floor = null;
            if (t.H != null) { BuildLandform(t, rules); return; }
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
            var rv = new List<Vector3>(); var rn = new List<Vector3>(); var ri = new List<int>();
            int n = t.N;
            for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    if (!t.Solid(x, z)) continue;
                    bool outside = rules.Octagon && t.OutsideOctagon(x, z);
                    if (outside)
                    {
                        // 只画贴着场地的那一圈，其余是场外
                        bool edge = !t.Solid(x - 1, z) || !t.Solid(x + 1, z) || !t.Solid(x, z - 1) || !t.Solid(x, z + 1)
                                 || !t.Solid(x - 1, z - 1) || !t.Solid(x + 1, z + 1) || !t.Solid(x - 1, z + 1) || !t.Solid(x + 1, z - 1);
                        if (edge) AddBox(rv, rn, ri, new Vector3(x + 0.5f, 1.6f, z + 0.5f), new Vector3(1f, 3.2f, 1f));
                    }
                    else AddBox(wv, wn, wi, new Vector3(x + 0.5f, t.CoverHeight * 0.5f, z + 0.5f), new Vector3(1f, t.CoverHeight, 1f)); // 掩体：跳得上去
                }
            walls = ToMesh(walls, wv, wn, wi);
            rim = ToMesh(rim, rv, rn, ri);
            if (floor == null)
            {
                var fv = new List<Vector3>(); var fn = new List<Vector3>(); var fi = new List<int>();
                AddBox(fv, fn, fi, new Vector3(arenaSize * 0.5f, -0.25f, arenaSize * 0.5f), new Vector3(arenaSize + 40f, 0.5f, arenaSize + 40f));
                floor = ToMesh(null, fv, fn, fi);
            }
        }

        // 产区地形（有高度场）：地面按“低、中、高、流沙、浅水、深水”分成六张网，各用一种颜色画（不依赖顶点色或贴图）；
        // 水面画在水位的高度上；天然障碍（石桥、残墙）按 Terrain.Obstacles 画成方块。水位变化时整张重建。占位画法
        readonly Mesh[] land = new Mesh[6];
        readonly Color[] landCol = new Color[6];

        void BuildLandform(StarStaker.Sim.Terrain t, MatchRuleSet rules)
        {
            int n = t.HN; float cell = t.Cell;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < t.H.Length; i++) { if (t.H[i] < lo) lo = t.H[i]; if (t.H[i] > hi) hi = t.H[i]; }
            if (lo < t.WaterLevel) lo = t.WaterLevel; // 水下的地面不参与分色
            float span = Mathf.Max(1f, hi - lo);
            var lv = new List<Vector3>[6]; var ln = new List<Vector3>[6]; var li = new List<int>[6];
            for (int c = 0; c < 6; c++) { lv[c] = new List<Vector3>(); ln[c] = new List<Vector3>(); li[c] = new List<int>(); }
            for (int cz = 0; cz < n; cz++)
                for (int cx = 0; cx < n; cx++)
                {
                    int k = cz * (n + 1) + cx;
                    float h00 = t.H[k], h10 = t.H[k + 1], h01 = t.H[k + n + 1], h11 = t.H[k + n + 2];
                    float mid = (h00 + h10 + h01 + h11) * 0.25f, depth = t.WaterLevel - mid;
                    int cls;
                    if (depth > rules.DeepWaterDepth) cls = 5;
                    else if (depth > rules.ShallowWaterDepth) cls = 4;
                    else if (t.Surface[cz * n + cx] == StarStaker.Sim.Terrain.SurfaceQuicksand) cls = 3;
                    else { float g = (mid - lo) / span; cls = g < 0.33f ? 0 : g < 0.66f ? 1 : 2; }
                    if (cls >= 4) { h00 = t.WaterLevel; h10 = t.WaterLevel; h01 = t.WaterLevel; h11 = t.WaterLevel; }
                    float x0 = cx * cell, z0 = cz * cell, x1 = x0 + cell, z1 = z0 + cell;
                    var a = new Vector3(x0, h00, z0); var b = new Vector3(x1, h10, z0); var c2 = new Vector3(x0, h01, z1); var d = new Vector3(x1, h11, z1);
                    Vector3 nrm = Vector3.Cross(c2 - a, b - a).normalized;
                    int b0 = lv[cls].Count;
                    lv[cls].Add(a); lv[cls].Add(b); lv[cls].Add(c2); lv[cls].Add(d);
                    for (int q = 0; q < 4; q++) ln[cls].Add(nrm);
                    li[cls].Add(b0); li[cls].Add(b0 + 2); li[cls].Add(b0 + 1);
                    li[cls].Add(b0 + 1); li[cls].Add(b0 + 2); li[cls].Add(b0 + 3);
                }
            for (int c = 0; c < 6; c++) land[c] = ToMesh(null, lv[c], ln[c], li[c]);
            Color low = FloorCol, high = FloorCol * 1.25f;
            switch (rules.Landform)
            {
                case Landform.Plain: low = new Color(0.27f, 0.42f, 0.24f); high = new Color(0.47f, 0.52f, 0.24f); break;
                case Landform.Desert: low = new Color(0.82f, 0.72f, 0.50f); high = new Color(0.70f, 0.52f, 0.36f); break;
                case Landform.Canyon: low = new Color(0.52f, 0.48f, 0.42f); high = new Color(0.64f, 0.38f, 0.28f); break;
                case Landform.Archipelago: low = new Color(0.85f, 0.80f, 0.60f); high = new Color(0.35f, 0.55f, 0.28f); break;
                case Landform.Ruins: low = new Color(0.38f, 0.40f, 0.36f); high = new Color(0.46f, 0.48f, 0.44f); break;
            }
            landCol[0] = low; landCol[1] = Color.Lerp(low, high, 0.5f); landCol[2] = high;
            landCol[3] = new Color(0.66f, 0.52f, 0.30f); landCol[4] = new Color(0.32f, 0.58f, 0.72f); landCol[5] = new Color(0.10f, 0.26f, 0.46f);
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
            for (int i = 0; i < t.Obstacles.Length; i++)
            {
                var ob = t.Obstacles[i];
                AddBox(wv, wn, wi, new Vector3((ob.MinX + ob.MaxX) * 0.5f, (ob.Bottom + ob.Top) * 0.5f, (ob.MinZ + ob.MaxZ) * 0.5f), new Vector3(ob.MaxX - ob.MinX, ob.Top - ob.Bottom, ob.MaxZ - ob.MinZ));
            }
            walls = ToMesh(walls, wv, wn, wi);
            rim = ToMesh(rim, new List<Vector3>(), new List<Vector3>(), new List<int>());
        }

        /// <summary>球面房间的地面（每个球面房间一份，画在 RoomTable.World 给的位置上）：深浅两色的格子，移动时才看得出自己在动；Blocks 是那里的弯方块。</summary>
        struct SphereFloor { public int Room; public Mesh Dark, Light, Blocks; }
        readonly List<SphereFloor> sphereFloors = new List<SphereFloor>();
        int curvedSeen;   // 建弯方块的网时 Terrain.CurvedVersion 是几：门开关之后变了，就只重建那几张弯方块的网（ARC-R167）

        void RebuildBentBlocks()
        {
            curvedSeen = terrain.CurvedVersion;
            for (int i = 0; i < sphereFloors.Count; i++)
            {
                var f = sphereFloors[i]; var shape = terrain.ShapeOf(f.Room);
                Vector3 centre = U3(terrain.Rooms.World(f.Room, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
                var boxes = terrain.BoxesIn(f.Room); int still = terrain.StaticBoxCount(f.Room);
                for (int c = 0; c < still; c++) AddBentBox(wv, wn, wi, boxes[c], shape, centre);   // 会动的方块体每一帧另画（DrawMovers）
                f.Blocks = ToMesh(f.Blocks, wv, wn, wi); sphereFloors[i] = f;
            }
        }

        /// <summary>一个球面的地面（球心在 centre）：摊开后的方格深浅相间，深的一张网、浅的一张；星球只有朝外的面，壳只有朝里的面（从外面看，近的半边自己就不画）。对局和关卡编辑器都用它。</summary>
        static KeyValuePair<Mesh, Mesh> BallFloor(ArenaShape shape, Vector3 centre)
        {
            const int n = 72;
            var av = new List<Vector3>(); var an = new List<Vector3>(); var ai = new List<int>();
            var bv = new List<Vector3>(); var bn2 = new List<Vector3>(); var bi = new List<int>();
            float step = shape.Chart / n;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    bool dark = ((i + j) & 1) == 0;
                    var v = dark ? av : bv; var nn = dark ? an : bn2; var idx = dark ? ai : bi;
                    int b = v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        float cu = (i + (k == 1 || k == 2 ? 1 : 0)) * step, cv = (j + (k >= 2 ? 1 : 0)) * step;
                        Vector3 w = centre + U3(shape.World(new Vec2(cu, cv), 0f));
                        v.Add(w); nn.Add(shape.Outer ? (w - centre).normalized : -(w - centre).normalized);
                    }
                    AddTriFacing(v, idx, centre, b, b + 1, b + 2, !shape.Outer);
                    AddTriFacing(v, idx, centre, b, b + 2, b + 3, !shape.Outer);
                }
            return new KeyValuePair<Mesh, Mesh>(ToMesh(null, av, an, ai), ToMesh(null, bv, bn2, bi));
        }

        /// <summary>每个球面房间（PvP 的球场、内部关卡里地板是 planet / shell 的房间）建一份地面：按摊开后的方格分成深浅相间的两张网。</summary>
        void BuildSphereFloors(StarStaker.Sim.Terrain t)
        {
            sphereFloors.Clear(); curvedSeen = t.CurvedVersion;
            for (int r = 0; r < t.RoomCount; r++)
            {
                var shape = t.ShapeOf(r);
                if (!shape.Sphere) continue;
                Vector3 centre = U3(t.Rooms.World(r, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                var floor = BallFloor(shape, centre);
                var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
                var boxes = t.BoxesIn(r); int still = t.StaticBoxCount(r);
                for (int c = 0; c < still; c++) AddBentBox(wv, wn, wi, boxes[c], shape, centre);   // 会动的方块体每一帧另画（DrawMovers）
                sphereFloors.Add(new SphereFloor { Room = r, Dark = floor.Key, Light = floor.Value, Blocks = ToMesh(null, wv, wn, wi) });
            }
        }

        /// <summary>
        /// 一块弯的方块（Terrain.BoxObj）画出来：和模拟里判定的是同一个形状——水平范围按弧长量（ARC-R169），高度按离球面的距离量。
        /// 每个面分成小格，每个顶点按 (u, v, 高度) 落到真实空间（Terrain.BoxPoint）。小格的边长随球的大小放大（大球上弯得少）。
        /// centre：这个房间的球心在画面里的位置。
        /// </summary>
        static void AddBentBox(List<Vector3> v, List<Vector3> nrm, List<int> idx, StarStaker.Sim.Terrain.BoxObj b, ArenaShape shape, Vector3 centre)
        {
            float cell = Mathf.Max(1f, 0.15f * shape.Radius);
            // 与模拟里判定的同一个形状（Terrain.BoxPoint）：横向按弧长，四面墙沿那里的“上”竖直（ARC-R169）
            System.Func<float, float, float, Vector3> at = (u, w, h) => centre + U3(StarStaker.Sim.Terrain.BoxPoint(in b, u, w, h));
            Vector3 mid = at(0f, 0f, (b.Bottom + b.Top) * 0.5f);
            float[] lo = { -b.HalfU, b.Bottom, -b.HalfV }, hi = { b.HalfU, b.Top, b.HalfV };
            // 六个面：固定一条轴取最小或最大，另两条轴分格
            for (int axis = 0; axis < 3; axis++)
                for (int side = 0; side < 2; side++)
                {
                    int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
                    int n1 = Mathf.Clamp(Mathf.CeilToInt((hi[a1] - lo[a1]) / cell), 1, 16), n2 = Mathf.Clamp(Mathf.CeilToInt((hi[a2] - lo[a2]) / cell), 1, 16);
                    for (int i = 0; i < n1; i++)
                        for (int j = 0; j < n2; j++)
                        {
                            int bv = v.Count;
                            for (int k = 0; k < 4; k++)
                            {
                                var q = new float[3];
                                q[axis] = side == 0 ? lo[axis] : hi[axis];
                                q[a1] = Mathf.Lerp(lo[a1], hi[a1], (i + (k == 1 || k == 2 ? 1 : 0)) / (float)n1);
                                q[a2] = Mathf.Lerp(lo[a2], hi[a2], (j + (k >= 2 ? 1 : 0)) / (float)n2);
                                v.Add(at(q[0], q[2], q[1]));
                            }
                            Vector3 fn = Vector3.Cross(v[bv + 1] - v[bv], v[bv + 2] - v[bv]).normalized;
                            Vector3 fc = (v[bv] + v[bv + 1] + v[bv + 2] + v[bv + 3]) * 0.25f;
                            bool flip = Vector3.Dot(fn, fc - mid) < 0f;   // 朝外
                            if (flip) fn = -fn;
                            for (int k = 0; k < 4; k++) nrm.Add(fn);
                            if (!flip) { idx.Add(bv); idx.Add(bv + 1); idx.Add(bv + 2); idx.Add(bv); idx.Add(bv + 2); idx.Add(bv + 3); }
                            else { idx.Add(bv); idx.Add(bv + 2); idx.Add(bv + 1); idx.Add(bv); idx.Add(bv + 3); idx.Add(bv + 2); }
                        }
                }
        }

        static void AddTriFacing(List<Vector3> v, List<int> idx, Vector3 centre, int a, int b, int c, bool inward)
        {
            // 壳中斗：三角形朝向球心（从里面看得见）；迷你星球：朝外
            Vector3 nrm = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            float facing = Vector3.Dot(nrm, v[a] + v[b] + v[c] - 3f * centre);
            if (inward ? facing > 0f : facing < 0f) { int t = b; b = c; c = t; }
            idx.Add(a); idx.Add(b); idx.Add(c);
        }

        /// <summary>壳体：先按平铺的格子摆好方块，再把每个顶点弯到圆筒内壁上。</summary>
        /// <remarks>圆筒只能是一局里唯一的房间（Terrain.SetShapes），所以这里的 ToWorld、FrameRot（按正在看的房间换算）就是按这个圆筒换算。</remarks>
        void BuildShell(StarStaker.Sim.Terrain t, ArenaShape shape)
        {
            var fv = new List<Vector3>(); var fn = new List<Vector3>(); var fi = new List<int>();
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
            var rv = new List<Vector3>(); var rn = new List<Vector3>(); var ri = new List<int>();
            int n = t.N, w = (int)shape.Width;
            bool station = IsStation(shape);
            var sv = new List<Vector3>(); var sn = new List<Vector3>(); var si = new List<int>();   // 空间站：八角笼的护盾
            var tv = new List<Vector3>(); var tn = new List<Vector3>(); var ti = new List<int>();   // 空间站：顶上的梁
            for (int x = 0; x < n; x++)
            {
                for (int z = 0; z < w; z++)
                {
                    if (station && StationWindowCell(rv, rn, ri, x, z)) continue;   // 空间站两圈之间的那一段：朝外的是大窗框，中间是太空（ArenaView.Station.cs）
                    // 地面：空间站很大，圆环里的地面每一列铺一整条（轴向是直的），只有通道里一格一格铺；别的圆筒场地一格一格铺
                    if (!station || StationLayout.InGap(z)) AddBox(fv, fn, fi, new Vector3(x + 0.5f, -0.1f, z + 0.5f), new Vector3(1f, 0.2f, 1f));
                    int k = t.Kind(x, z);
                    if (k == 1 && station && StationLayout.CageWallCell(x, z)) { AddCageShield(sv, sn, si, x, z); continue; }   // 八角笼的围栏：一圈护盾，半透明（STN-R31；另一张网格，ArenaView.Station.cs）
                    if (k == 1 && station && StarStaker.Sim.Terrain.StationPropAt(x, z)) continue;   // 空间站里摆设占的格子不按墙画（摆设另画，ArenaView.Station.cs）
                    if (k == 1) { float top = t.CoverTop(x, z); AddBox(wv, wn, wi, new Vector3(x + 0.5f, top * 0.5f, z + 0.5f), new Vector3(1f, top, 1f)); }   // 柱子、墙（空间站八角笼里的掩体是矮的）
                    else if (k == 3) AddBox(wv, wn, wi, new Vector3(x + 0.5f, (t.RoofBottom + t.RoofTop) * 0.5f, z + 0.5f), new Vector3(1f, t.RoofTop - t.RoofBottom, 1f)); // 顶棚
                }
                // 轴向两端的端壁
                if (station)
                {
                    for (int ring = 0; ring < StationLayout.Rings; ring++)
                        AddBox(fv, fn, fi, new Vector3(x + 0.5f, -0.1f, (StationLayout.RingMin(ring) + StationLayout.RingMax(ring)) * 0.5f), new Vector3(1f, 0.2f, StationLayout.RingWidth));
                    AddWindowFrame(rv, rn, ri, x, -0.5f, x % WindowBay == 0); AddWindowFrame(rv, rn, ri, x, w + 0.5f, x % WindowBay == 0); continue;
                }
                AddBox(rv, rn, ri, new Vector3(x + 0.5f, 2f, -0.5f), new Vector3(1f, 4f, 1f));
                AddBox(rv, rn, ri, new Vector3(x + 0.5f, 2f, w + 0.5f), new Vector3(1f, 4f, 1f));
            }
            if (station) AddStationRoof(tv, tn, ti, n);   // 顶上的梁另放一张网格：俯视时不画（STN-R31）
            Bend(fv, fn); Bend(wv, wn); Bend(rv, rn); Bend(sv, sn); Bend(tv, tn);
            stationShield = ToMesh(stationShield, sv, sn, si); stationRoof = ToMesh(stationRoof, tv, tn, ti);
            floor = ToMesh(floor, fv, fn, fi);
            walls = ToMesh(walls, wv, wn, wi);
            rim = ToMesh(rim, rv, rn, ri);
        }

        void Bend(List<Vector3> v, List<Vector3> nrm)
        {
            for (int i = 0; i < v.Count; i++)
            {
                Quaternion q = FrameRot(v[i]);
                nrm[i] = q * nrm[i];
                v[i] = ToWorld(v[i]);
            }
        }

        static Mesh ToMesh(Mesh m, List<Vector3> v, List<Vector3> nrm, List<int> idx)
        {
            if (m == null) m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.Clear();
            m.SetVertices(v); m.SetNormals(nrm); m.SetTriangles(idx, 0);
            m.RecalculateBounds();
            return m;
        }

        static readonly Vector3[] faceN = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };

        static void AddBox(List<Vector3> v, List<Vector3> nrm, List<int> idx, Vector3 c, Vector3 size)
        {
            Vector3 h = size * 0.5f;
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = faceN[f];
                Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(nn, u);
                int b = v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float su = (k == 0 || k == 3) ? -1f : 1f, sw = k < 2 ? -1f : 1f;
                    Vector3 p = nn + u * su + w * sw;
                    v.Add(c + new Vector3(p.x * h.x, p.y * h.y, p.z * h.z));
                    nrm.Add(nn);
                }
                idx.Add(b); idx.Add(b + 1); idx.Add(b + 2); idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
                // 双面：不同面的环绕方向不一致也不会被剔除
                idx.Add(b); idx.Add(b + 2); idx.Add(b + 1); idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
            }
        }

        static Mesh MakeBox()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var i = new List<int>();
            AddBox(v, n, i, Vector3.zero, Vector3.one);
            return ToMesh(null, v, n, i);
        }

        static Mesh MakeCylinder(int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var idx = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0, Mathf.Sin(a1) * 0.5f);
                int b = v.Count;
                v.Add(p0 + Vector3.down * 0.5f); v.Add(p1 + Vector3.down * 0.5f); v.Add(p1 + Vector3.up * 0.5f); v.Add(p0 + Vector3.up * 0.5f);
                n.Add(p0.normalized); n.Add(p1.normalized); n.Add(p1.normalized); n.Add(p0.normalized);
                idx.Add(b); idx.Add(b + 2); idx.Add(b + 1); idx.Add(b); idx.Add(b + 3); idx.Add(b + 2);
                idx.Add(b); idx.Add(b + 1); idx.Add(b + 2); idx.Add(b); idx.Add(b + 2); idx.Add(b + 3);
                // 顶盖
                b = v.Count;
                v.Add(Vector3.up * 0.5f); v.Add(p0 + Vector3.up * 0.5f); v.Add(p1 + Vector3.up * 0.5f);
                n.Add(Vector3.up); n.Add(Vector3.up); n.Add(Vector3.up);
                idx.Add(b); idx.Add(b + 2); idx.Add(b + 1); idx.Add(b); idx.Add(b + 1); idx.Add(b + 2);
                // 底盖（轮子横过来画，两头都看得见，Unity 查看 r574）
                b = v.Count;
                v.Add(Vector3.down * 0.5f); v.Add(p0 + Vector3.down * 0.5f); v.Add(p1 + Vector3.down * 0.5f);
                n.Add(Vector3.down); n.Add(Vector3.down); n.Add(Vector3.down);
                idx.Add(b); idx.Add(b + 2); idx.Add(b + 1); idx.Add(b); idx.Add(b + 1); idx.Add(b + 2);
            }
            return ToMesh(null, v, n, idx);
        }

        static Mesh MakeDisc(int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var idx = new List<int>();
            for (int s = 0; s < sides; s++)
            {
                float a0 = s * Mathf.PI * 2f / sides, a1 = (s + 1) * Mathf.PI * 2f / sides;
                int b = v.Count;
                v.Add(Vector3.zero); v.Add(new Vector3(Mathf.Cos(a0) * 0.5f, 0, Mathf.Sin(a0) * 0.5f)); v.Add(new Vector3(Mathf.Cos(a1) * 0.5f, 0, Mathf.Sin(a1) * 0.5f));
                n.Add(Vector3.up); n.Add(Vector3.up); n.Add(Vector3.up);
                idx.Add(b); idx.Add(b + 2); idx.Add(b + 1); idx.Add(b); idx.Add(b + 1); idx.Add(b + 2);
            }
            return ToMesh(null, v, n, idx);
        }
    }
}
