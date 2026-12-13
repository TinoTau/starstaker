// 八角笼的画面。全部用程序生成的几何体占位（方块、圆柱、圆片），不依赖任何美术资源；
// 画风确定之前，这里只负责把战斗状态清楚地画出来。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed class ArenaView
    {
        Mesh box, cyl, disc;
        Mesh walls, rim, floor;
        Material lit, unlit, fx, occluded, ghost;
        /// <summary>接下来画的东西有多不透明（1 是照常）。小于 1 时用半透明的材质（人在建筑的内部世界里时留在外面的身体，ARC-R214）。画完要设回 1。</summary>
        public float Alpha = 1f;
        /// <summary>这个画面看的是哪个房间（自己所在的房间；P0cApp 每帧写）。镜头、瞄准按这个房间换算。</summary>
        public int Room;
        /// <summary>
        /// 下面 Draw 按哪个房间把“地面坐标 + 高度”换到画面里：画单位、子弹、地上的东西之前由 P0cApp 写成它们的房间（DrawIn）；每帧开头（DrawWorld）回到 Room。
        /// 关卡里写的东西（方块体、机关、起终点）不走这里：关卡坐标就是画面坐标（DrawLevel）。
        /// </summary>
        int drawRoom;
        public void DrawIn(int room) { drawRoom = room; }
        StarStaker.Sim.Terrain terrain; // BuildTerrain 时记下：房间的形状、在画面里的位置从它取（Terrain.Rooms），这里不另存一份
        /// <summary>
        /// 正在看的那个房间的形状。画东西时传进来的坐标一律是“地面坐标 + 高度”（x 沿地面，y 高度，z 沿地面），这里换算到真实空间；平面场地两者相同。
        /// 地形还没到的时候是平的（与原来一样）。
        /// </summary>
        public ArenaShape Shape { get { return ShapeOf(Room); } }
        ArenaShape ShapeOf(int room) { return terrain != null ? terrain.ShapeOf(room) : ArenaShape.Flat; }

        /// <summary>所有房间画在同一个空间里（RoomTable.World）：平的房间就是关卡坐标，球面房间的球心在关卡里它的房间中心。</summary>
        public Vector3 ToWorld(Vector3 chart) { return ToWorld(Room, chart); }
        public Vector3 ToWorld(int room, Vector3 chart)
        {
            if (terrain == null) return chart;
            return U3(terrain.Rooms.World(room, new Vec2(chart.x, chart.z), chart.y));
        }

        static Vector3 U3(V3 v) { return new Vector3(v.X, v.Y, v.Z); }
        static Vector3 V3v(Vec3 v) { return new Vector3(v.X, v.Y, v.Z); }

        /// <summary>某处的朝向：本地 X、Z 在地面内，本地 Y 是“上”（壳体里朝向中心）。chart 是“地面坐标 + 高度”。</summary>
        public Quaternion FrameRot(Vector3 chart) { return FrameRot(Room, chart); }
        public Quaternion FrameRot(int room, Vector3 chart)
        {
            var shape = ShapeOf(room);
            if (!shape.Shell) return Quaternion.identity;
            V3 eu, up, ev;
            shape.Frame(new Vec2(chart.x, chart.z), out eu, out up, out ev);
            return Quaternion.LookRotation(U3(ev), U3(up));
        }

        public Vector3 ToChart(Vector3 world)
        {
            if (terrain == null) return world;
            Vec2 p; float y;
            terrain.Rooms.ToChart(Room, new V3(world.x, world.y, world.z), out p, out y);
            return new Vector3(p.X, y, p.Z);
        }
        MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly List<ZoneVolume> zones = new List<ZoneVolume>();
        float arenaSize = 48f;

        public static readonly Color Red = new Color(0.90f, 0.25f, 0.22f), Blue = new Color(0.22f, 0.50f, 0.95f);
        // 四支队伍（ARN-37、ARN-38）：红、蓝、黄、绿。黄和绿的明暗与红蓝不同，色弱也能分开
        public static readonly Color Yellow = new Color(0.98f, 0.80f, 0.20f), Green = new Color(0.20f, 0.70f, 0.45f);
        public static Color FactionColor(int f) { return f == 0 ? Red : f == 1 ? Blue : f == 2 ? Yellow : Green; }
        static readonly Color Gold = new Color(1f, 0.82f, 0.15f), WallCol = new Color(0.55f, 0.58f, 0.62f), RimCol = new Color(0.16f, 0.17f, 0.20f), FloorCol = new Color(0.30f, 0.33f, 0.36f);

        public bool Ready { get { return lit != null; } }

        public string Init()
        {
            lit = LoadMat("Lit", new[] { "Universal Render Pipeline/Lit", "Standard" });
            unlit = LoadMat("Unlit", new[] { "Universal Render Pipeline/Unlit", "Unlit/Color" });
            fx = LoadMat("Fx", new[] { "Universal Render Pipeline/Unlit", "Sprites/Default" });
            // 被遮挡时的提示（ARN-31）：只在被别的东西挡住的地方画出来
            var osh = Shader.Find("Hidden/Internal-Colored");
            if (osh != null)
            {
                occluded = new Material(osh);
                occluded.SetInt("_ZTest", (int)CompareFunction.Greater);
                occluded.SetInt("_ZWrite", 0);
                occluded.SetInt("_Cull", (int)CullMode.Back);
                occluded.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                occluded.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                ghost = new Material(osh);
                ghost.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                ghost.SetInt("_ZWrite", 0);
                ghost.SetInt("_Cull", (int)CullMode.Back);
                ghost.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                ghost.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }
            mpb = new MaterialPropertyBlock();
            box = MakeBox(); cyl = MakeCylinder(14); disc = MakeDisc(24);
            if (lit == null) return "materials missing: run menu StarStaker > P0c > 1 Setup";
            return null;
        }

        static Material LoadMat(string name, string[] fallback)
        {
            var m = Resources.Load<Material>("P0c/" + name);
            if (m != null) return m;
            foreach (var s in fallback)
            {
                var sh = Shader.Find(s);
                if (sh != null) return new Material(sh) { enableInstancing = true };
            }
            return null;
        }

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

        /// <summary>每个球面房间（PvP 的球场、内部关卡里地板是 planet / shell 的房间）建一份地面：按摊开后的方格分成深浅相间的两张网。</summary>
        void BuildSphereFloors(StarStaker.Sim.Terrain t)
        {
            sphereFloors.Clear(); curvedSeen = t.CurvedVersion;
            for (int r = 0; r < t.RoomCount; r++)
            {
                var shape = t.ShapeOf(r);
                if (!shape.Sphere) continue;
                const int n = 72;
                var av = new List<Vector3>(); var an = new List<Vector3>(); var ai = new List<int>();
                var bv = new List<Vector3>(); var bn2 = new List<Vector3>(); var bi = new List<int>();
                float step = shape.Chart / n;
                Vector3 centre = U3(t.Rooms.World(r, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                for (int j = 0; j < n; j++)
                    for (int i = 0; i < n; i++)
                    {
                        bool dark = ((i + j) & 1) == 0;
                        var v = dark ? av : bv; var nn = dark ? an : bn2; var idx = dark ? ai : bi;
                        int b = v.Count;
                        for (int k = 0; k < 4; k++)
                        {
                            float cu = (i + (k == 1 || k == 2 ? 1 : 0)) * step, cv = (j + (k >= 2 ? 1 : 0)) * step;
                            Vector3 w = U3(t.Rooms.World(r, new Vec2(cu, cv), 0f));
                            v.Add(w); nn.Add(shape.Outer ? (w - centre).normalized : -(w - centre).normalized);
                        }
                        AddTriFacing(v, idx, centre, b, b + 1, b + 2, !shape.Outer);
                        AddTriFacing(v, idx, centre, b, b + 2, b + 3, !shape.Outer);
                    }
                var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
                var boxes = t.BoxesIn(r); int still = t.StaticBoxCount(r);
                for (int c = 0; c < still; c++) AddBentBox(wv, wn, wi, boxes[c], shape, centre);   // 会动的方块体每一帧另画（DrawMovers）
                sphereFloors.Add(new SphereFloor { Room = r, Dark = ToMesh(null, av, an, ai), Light = ToMesh(null, bv, bn2, bi), Blocks = ToMesh(null, wv, wn, wi) });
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
            for (int x = 0; x < n; x++)
            {
                for (int z = 0; z < w; z++)
                {
                    AddBox(fv, fn, fi, new Vector3(x + 0.5f, -0.1f, z + 0.5f), new Vector3(1f, 0.2f, 1f));
                    int k = t.Kind(x, z);
                    if (k == 1) AddBox(wv, wn, wi, new Vector3(x + 0.5f, t.CoverHeight * 0.5f, z + 0.5f), new Vector3(1f, t.CoverHeight, 1f));              // 柱子
                    else if (k == 3) AddBox(wv, wn, wi, new Vector3(x + 0.5f, (t.RoofBottom + t.RoofTop) * 0.5f, z + 0.5f), new Vector3(1f, t.RoofTop - t.RoofBottom, 1f)); // 顶棚
                }
                // 轴向两端的端壁
                AddBox(rv, rn, ri, new Vector3(x + 0.5f, 2f, -0.5f), new Vector3(1f, 4f, 1f));
                AddBox(rv, rn, ri, new Vector3(x + 0.5f, 2f, w + 0.5f), new Vector3(1f, 4f, 1f));
            }
            Bend(fv, fn); Bend(wv, wn); Bend(rv, rn);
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

        // ------------------------------------------------------------------ 绘制
        /// <summary>trs 是“地面坐标 + 高度”里的摆放；壳体上换到真实空间：位置弯到内壁上，朝向跟着当地的“上”。</summary>
        void Draw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (ShapeOf(drawRoom).Shell)
            {
                Vector3 p = trs.GetColumn(3);
                Matrix4x4 rs = trs; rs.SetColumn(3, new Vector4(0, 0, 0, 1));
                trs = Matrix4x4.TRS(ToWorld(drawRoom, p), FrameRot(drawRoom, p), Vector3.one) * rs;
            }
            DrawRaw(m, mat, trs, c);
        }

        /// <summary>关卡里写的东西（方块体、机关、起终点、编辑器）：关卡坐标就是画面坐标（RoomTable.World 让所有房间画在关卡空间里），不按房间换算。</summary>
        void DrawLevel(Mesh m, Material mat, Matrix4x4 trs, Color c) { DrawRaw(m, mat, mechFrame * trs, c); }

        /// <summary>
        /// 画机关时的“立着”：机关在星球、壳房间里时，它的标记绕它那一点转到球面那一处的上（ARC-R167）；平的房间是单位矩阵（画法与原来相同）。
        /// 每件机关的标记照旧按关卡坐标写（以关卡的上为上），由这一处统一转过去，不必每种机关各写一套。
        /// </summary>
        Matrix4x4 mechFrame = Matrix4x4.identity;

        void SetMechFrame(Vec3 at)
        {
            mechFrame = Matrix4x4.identity;
            if (terrain == null) return;
            int room; V3 e1, up, e2;
            terrain.MechAxes(at, out room, out e1, out up, out e2);   // 与模拟里机关的坐标系同一套轴（关卡 X → 长边方向，Y → 上，Z → 宽边方向）
            if (terrain.LevelSpace(room)) return;
            Vector3 a = new Vector3(at.X, at.Y, at.Z);
            mechFrame = Matrix4x4.Translate(a) * Matrix4x4.Rotate(Quaternion.LookRotation(U3(e2), U3(up))) * Matrix4x4.Translate(-a);
        }

        /// <summary>
        /// 关卡里写在一点上、要“立着”的标记（检查点、终点、传送装置的两头）：画在 at（关卡坐标就是画面坐标），按那里的“上”立着——
        /// 平的房间是关卡的上；星球、壳房间是球面那一处的上（ARC-R165）。local 是标记自己的摆放（以 at 为原点、y 朝上）。
        /// </summary>
        void DrawUpright(Mesh m, Material mat, Vec3 at, Matrix4x4 local, Color c)
        {
            Quaternion up = Quaternion.identity;
            if (terrain != null)
            {
                var spot = terrain.Rooms.ToRoom(at);
                if (!terrain.LevelSpace(spot.Room)) up = FrameRot(spot.Room, new Vector3(spot.Pos.X, spot.Y, spot.Pos.Z));
            }
            DrawRaw(m, mat, Matrix4x4.TRS(new Vector3(at.X, at.Y, at.Z), up, Vector3.one) * local, c);
        }

        void DrawRaw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (m == null || mat == null) return;
            if (Alpha < 1f && ghost != null) { mat = ghost; c.a *= Alpha; }
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, trs, mat, 0, null, 0, mpb, ShadowCastingMode.Off, false);
        }

        static Matrix4x4 Trs(Vector3 p, float yawDeg, Vector3 s) { return Matrix4x4.TRS(p, Quaternion.Euler(0, yawDeg, 0), s); }

        public void DrawWorld()
        {
            drawRoom = Room;
            // 关卡坐标里的地面、格子墙、高度场（平的房间、圆筒、0 号房间外面）：人在球面房间里时不画（只画所在的房间）
            bool level = AllRooms || terrain == null || terrain.LevelSpace(Room);
            if (level) DrawRaw(floor, lit, Matrix4x4.identity, FloorCol);
            if (terrain != null && terrain.CurvedVersion != curvedSeen) RebuildBentBlocks();
            for (int i = 0; i < sphereFloors.Count; i++)
            {
                if (OtherRoom(sphereFloors[i].Room)) continue;   // 别的房间不画
                DrawRaw(sphereFloors[i].Dark, lit, Matrix4x4.identity, FloorCol);
                DrawRaw(sphereFloors[i].Light, lit, Matrix4x4.identity, FloorCol * 1.25f);
                DrawRaw(sphereFloors[i].Blocks, lit, Matrix4x4.identity, WallCol);
            }
            if (level)
            {
                for (int i = 0; i < land.Length; i++) DrawRaw(land[i], lit, Matrix4x4.identity, landCol[i]);
                DrawRaw(walls, lit, Matrix4x4.identity, WallCol);
                DrawRaw(rim, lit, Matrix4x4.identity, RimCol);
            }
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if ((z.Flags & ZoneFlags.SafeZone) == 0 || z.Room != Room) continue; // 别的房间里的安全区不画
                Color c = FactionColor(z.Owner); c.a = 0.28f;
                if (z.Radius > 0f)
                {
                    // 圆形安全区：一个贴着地面的圆片
                    Draw(disc, fx, Trs(new Vector3(z.Center.X, 0.15f, z.Center.Z), 0, new Vector3(z.Radius * 2f, 1f, z.Radius * 2f)), c);
                    continue;
                }
                if (Shape.Shell)
                {
                    // 内壁是弯的：一格一格地铺
                    for (int zx = (int)z.Min.X; zx < (int)z.Max.X; zx++)
                        for (int zz = (int)z.Min.Z; zz < (int)z.Max.Z; zz++)
                            Draw(box, fx, Trs(new Vector3(zx + 0.5f, 0.03f, zz + 0.5f), 0, new Vector3(1f, 0.02f, 1f)), c);
                    continue;
                }
                var center = new Vector3((z.Min.X + z.Max.X) * 0.5f, 0.03f, (z.Min.Z + z.Max.Z) * 0.5f);
                Draw(box, fx, Trs(center, 0, new Vector3(z.Max.X - z.Min.X, 0.02f, z.Max.Z - z.Min.Z)), c);
            }
        }

        /// <summary>简易人形的姿势。Wind01：前摇或蓄力的进度；Swing01：出手后从 1 落到 0；Move01：移动快慢；Phase：步伐相位。</summary>
        public struct Pose { public float Wind01, Swing01, Move01, Phase, Time; public bool Heavy, Stagger, Air; }

        static float Ease(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        /// <summary>一段肢体：从 pivot 出发，沿当地的“下”伸出 len。</summary>
        void Limb(Matrix4x4 frame, Vector3 pivot, Quaternion rot, float len, float thick, Color c)
        {
            Draw(box, lit, frame * Matrix4x4.TRS(pivot, rot, Vector3.one) * Matrix4x4.TRS(new Vector3(0, -len * 0.5f, 0), Quaternion.identity, new Vector3(thick, len, thick)), c);
        }

        /// <summary>
        /// 占位用的简易人形（ART-20）：头、躯干、背包、两臂、两腿和手里的武器，全部用方块拼成，动作按状态现算。
        /// 能看出走路、前摇（蓄力）、出手、后摇、闪避、硬直。等正式美术资源做出来后整体替换。
        /// facing 为模拟里的弧度（X 轴为 0，朝 +Z 增大）。人形自己的坐标：+X 朝前，+Y 朝上，-Z 是右手一侧。
        /// </summary>
        public void DrawPlayer(Vector3 p, float facing, int faction, int unit, bool golden, bool safe, bool dodging, float shield01, bool self, float radius, Pose pose)
        {
            Color body = FactionColor(faction);
            if (dodging) body = Color.Lerp(body, Color.white, 0.75f);
            Color limb = Color.Lerp(body, Color.white, 0.45f), dark = new Color(0.14f, 0.15f, 0.18f);
            float yaw = -facing * Mathf.Rad2Deg;
            float d = radius * 2f;
            bool hammer = unit == MatchRuleSet.UnitHammer, sword = unit == MatchRuleSet.UnitSword, melee = hammer || sword;
            float wd = pose.Wind01, t = pose.Swing01;

            // ---- 由状态决定姿势：持武器手臂抬多高（0 垂下，90 平举向前，180 举过头顶）、往哪边摆，躯干前倾与扭转 ----
            float armA, armYaw = 0f, lean = 0f, twist = 0f, crouch = 0f;
            if (melee && pose.Heavy)
            {
                // 重击：举过头顶再砸下来。锤的蓄力就是慢慢举高
                float top = hammer ? 200f : 185f;
                armA = 80f;
                if (wd > 0f) { armA = Mathf.Lerp(80f, top, Ease(wd)); lean = -14f * Ease(wd); }
                if (t > 0f) { armA = Mathf.Lerp(30f, top, t * t); lean = Mathf.Lerp(24f, -14f, t); }
            }
            else if (melee)
            {
                // 轻击：先拉到身体右后方，再横扫到左边
                armA = 78f; armYaw = 30f;
                if (wd > 0f) { armYaw = Mathf.Lerp(30f, 120f, Ease(wd)); twist = 35f * Ease(wd); }
                if (t > 0f) { armYaw = Mathf.Lerp(-80f, 120f, t * t); twist = Mathf.Lerp(-30f, 35f, t); lean = 10f * (1f - t); }
            }
            else
            {
                // 枪：平时斜端着，前摇是抬枪瞄准，出手后枪口上跳
                armA = unit == MatchRuleSet.UnitGrenade ? 84f : 72f;
                if (wd > 0f) { armA = Mathf.Lerp(armA - 18f, 92f, Ease(wd)); lean = -5f * wd; }
                if (t > 0f) { armA = 92f + 24f * t; lean = -9f * t; }
            }
            float legA = Mathf.Sin(pose.Phase) * 38f * pose.Move01, legB = -legA;
            float offA = melee ? -legA * 0.8f + 10f : 58f; // 另一只手：近战随步伐摆，持枪托着枪
            if (pose.Air) { legA = -22f; legB = 14f; }
            if (dodging) { lean = 42f; crouch = 0.22f; legA = 62f; legB = -48f; armA = 40f; armYaw = 0f; twist = 0f; }
            if (pose.Stagger)
            {
                // 硬直：后仰，手臂垂下来乱晃
                float wob = Mathf.Sin(pose.Time * 22f);
                lean = -22f + 4f * wob; twist = 8f * wob; armA = 18f + 14f * wob; armYaw = 0f; offA = 18f - 14f * wob; legA = 8f; legB = -8f;
            }

            Matrix4x4 root = Matrix4x4.TRS(p + Vector3.up * -crouch, Quaternion.Euler(0, yaw, 0), Vector3.one);
            float hip = 0.64f;
            Matrix4x4 torso = root * Matrix4x4.TRS(new Vector3(0, hip, 0), Quaternion.Euler(0, twist, 0) * Quaternion.AngleAxis(-lean, Vector3.forward), Vector3.one);
            // 腿
            Limb(root, new Vector3(0, hip, -0.13f), Quaternion.AngleAxis(legA, Vector3.forward), 0.62f, 0.19f, limb);
            Limb(root, new Vector3(0, hip, 0.13f), Quaternion.AngleAxis(legB, Vector3.forward), 0.62f, 0.19f, limb);
            // 躯干、背包、头（头大一些：四到五头身，ART-03）、面罩
            Draw(box, lit, torso * Matrix4x4.TRS(new Vector3(0, 0.30f, 0), Quaternion.identity, new Vector3(0.34f, 0.62f, 0.50f)), body);
            Draw(box, lit, torso * Matrix4x4.TRS(new Vector3(-0.23f, 0.34f, 0), Quaternion.identity, new Vector3(0.14f, 0.36f, 0.32f)), dark);
            float nod = pose.Stagger ? -18f : 0f;
            Matrix4x4 head = torso * Matrix4x4.TRS(new Vector3(0, 0.62f, 0), Quaternion.AngleAxis(-nod, Vector3.forward), Vector3.one);
            Draw(box, lit, head * Matrix4x4.TRS(new Vector3(0, 0.23f, 0), Quaternion.identity, new Vector3(0.44f, 0.44f, 0.46f)), limb);
            Draw(box, lit, head * Matrix4x4.TRS(new Vector3(0.20f, 0.24f, 0), Quaternion.identity, new Vector3(0.08f, 0.17f, 0.36f)), dark);
            // 手臂
            Quaternion armR = Quaternion.Euler(0, armYaw, 0) * Quaternion.AngleAxis(armA, Vector3.forward);
            Quaternion offR = hammer ? armR : Quaternion.AngleAxis(offA, Vector3.forward);
            Vector3 shR = new Vector3(0, 0.52f, -0.32f), shL = new Vector3(0, 0.52f, 0.32f);
            Limb(torso, shR, armR, 0.50f, 0.14f, limb);
            Limb(torso, shL, offR, 0.50f, 0.14f, limb);
            // 武器：握在右手里，顺着手臂的方向伸出去，所以手臂怎么挥武器就怎么挥
            Matrix4x4 hand = torso * Matrix4x4.TRS(shR, armR, Vector3.one) * Matrix4x4.Translate(new Vector3(0, -0.50f, 0));
            if (hammer)
            {
                Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.55f, 0), Quaternion.identity, new Vector3(0.09f, 1.3f, 0.09f)), new Color(0.35f, 0.25f, 0.18f));
                Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -1.25f, 0), Quaternion.identity, new Vector3(0.50f, 0.42f, 0.70f)), new Color(0.55f, 0.57f, 0.62f));
            }
            else if (sword) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.72f, 0), Quaternion.identity, new Vector3(0.20f, 1.4f, 0.06f)), new Color(0.85f, 0.88f, 0.92f));
            else if (unit == MatchRuleSet.UnitLaser) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.42f, 0), Quaternion.identity, new Vector3(0.10f, 1.1f, 0.10f)), new Color(0.35f, 0.9f, 1f));
            else if (unit == MatchRuleSet.UnitGrenade) Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.22f, 0), Quaternion.identity, new Vector3(0.26f, 0.62f, 0.26f)), new Color(0.25f, 0.3f, 0.2f));
            else Draw(box, lit, hand * Matrix4x4.TRS(new Vector3(0, -0.32f, 0), Quaternion.identity, new Vector3(0.13f, 0.9f, 0.13f)), dark);
            // 脚下的圈：自己是白色，金边是金色（ARE-07，阵营颜色保留在身体上）
            if (golden) Draw(disc, unlit, Trs(p + Vector3.up * 0.05f, 0, new Vector3(d * 2.4f, 1, d * 2.4f)), Gold);
            if (self) Draw(disc, unlit, Trs(p + Vector3.up * 0.04f, 0, new Vector3(d * 1.7f, 1, d * 1.7f)), new Color(1, 1, 1, 1));
            if (safe) { Color c = new Color(1f, 1f, 1f, 0.22f); Draw(cyl, fx, Trs(p + Vector3.up * 1.0f, 0, new Vector3(d * 1.9f, 2.2f, d * 1.9f)), c); }
            // 头顶的护盾条：自己的不画（在底部的黏土界面里已经有了），别人的照画（UI-01）
            if (!self && shield01 >= 0f) DrawBar(p + Vector3.up * 2.25f, 1.2f, shield01, faction);
        }

        /// <summary>
        /// 方块体（统一架构 A1 的测试场）：每块按它自己的朝向画成一个长方体。占位画法，等美术；颜色按它是不是与坐标轴对齐分两种，便于在测试场里辨认。
        /// </summary>
        public void DrawSolids(SolidSet solids) { DrawSolids(solids, null, null); }

        /// <summary>俯视里只画当前这一层（ARC-R124“多层房间只显示当前层的内容，不做透视”）：底面在这个高度以上的东西算上面一层，不画。正无穷 = 都画。</summary>
        public float HideFrom = float.PositiveInfinity;
        public bool AboveFloor(float bottomY) { return bottomY >= HideFrom; }

        /// <summary>
        /// 对局里只画自己所在的那个房间（ARC-R146）：按房间编号判断（ARC-R155 第 2 步）。单位看它自己记着的房间；关卡里的东西（方块体、机关、起终点）
        /// 看它在关卡里写的位置落在哪个房间（RoomTable.RoomOfPoint，和模拟用的是同一个函数）。“房间外面”是 0 号，也算一个房间。
        /// 死了、观战的时候 AllRooms 为真：都画（和原来一样）。
        /// </summary>
        public bool AllRooms = true;
        public bool OtherRoom(int room) { return !AllRooms && room != Room; }
        public bool OtherRoom(Vec3 levelPoint) { return !AllRooms && terrain != null && terrain.Rooms.RoomOfPoint(levelPoint) != Room; }

        /// <summary>同上；hidden[i] 为真的是隐形的方块体（ARC-R110）：unseen[i] 为真时不画（没有被己方的眼照到），照到了画成发青的半亮色。</summary>
        public void DrawSolids(SolidSet solids, bool[] hidden, bool[] unseen)
        {
            for (int i = 0; i < solids.Items.Length; i++)
            {
                bool isHidden = hidden != null && i < hidden.Length && hidden[i];
                if (isHidden && unseen != null && i < unseen.Length && unseen[i]) continue;
                var s = solids.Items[i];
                var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                bool aligned = s.AxisX.X == 1f && s.AxisY.Y == 1f;
                if (OtherRoom(s.Centre)) continue;
                if (AboveFloor(s.Centre.Y - (Mathf.Abs(s.AxisX.Y) * s.Half.X + Mathf.Abs(s.AxisY.Y) * s.Half.Y + Mathf.Abs(s.AxisZ.Y) * s.Half.Z))) continue;
                DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), isHidden ? new Color(0.35f, 0.85f, 0.9f) : aligned ? WallCol : new Color(0.72f, 0.60f, 0.45f));
            }
        }

        /// <summary>会动的方块体：每一组按它此刻的位置与朝向画（占位画法，蓝色，便于辨认）。</summary>
        /// <summary>
        /// 内部关卡的路线标记（占位的画法）：检查点是一根细柱，开启过的是绿色、没开启的是白色；
        /// 终点是紧急停止按钮（ARC-R196）：灰色的底座上一个红色的大按钮，按下以后按钮沉下去、一明一暗地闪（alarmSec：按下了多久，没按下为负）。
        /// </summary>
        public void DrawCourse(InnerCourse c, int reached, float alarmSec, bool coverUp)
        {
            // 终点区（ARC-R206、R207）：在区的底面描一圈细边（占位）；区里有守卫时是红的，没有时是灰的。星球、壳上贴着球面描
            if (c.HasGoalZone && !OtherRoom(c.GoalZonePos) && !AboveFloor(c.GoalZonePos.Y))
                ZoneOutline(terrain != null ? terrain.Rooms : null, c.GoalZonePos, c.GoalZoneHalf, true, 0.08f, coverUp ? new Color(1f, 0.3f, 0.25f) : new Color(0.6f, 0.6f, 0.6f), LevelToWorld);
            for (int k = 0; k < c.Checkpoints.Length; k++)
            {
                var p = c.Checkpoints[k];
                if (AboveFloor(p.Y) || OtherRoom(p)) continue;
                DrawUpright(box, lit, p, Matrix4x4.TRS(new Vector3(0f, 1.5f, 1.2f), Quaternion.identity, new Vector3(0.15f, 3f, 0.15f)), k <= reached ? new Color(0.25f, 0.8f, 0.35f) : new Color(0.9f, 0.9f, 0.9f));
            }
            if (!AboveFloor(c.Goal.Y) && !OtherRoom(c.Goal))
            {
                bool pressed = alarmSec >= 0f;
                DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, 0.5f, 1.2f), Quaternion.identity, new Vector3(0.7f, 1f, 0.7f)), new Color(0.55f, 0.55f, 0.58f));
                float glow = pressed ? 0.5f + 0.5f * Mathf.Sin(alarmSec * 6f) : 1f;
                DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, pressed ? 1.04f : 1.12f, 1.2f), Quaternion.identity, new Vector3(0.55f, pressed ? 0.08f : 0.24f, 0.55f)), Color.Lerp(new Color(0.45f, 0.05f, 0.05f), new Color(1f, 0.12f, 0.1f), glow));
                // 保护罩（ARC-R205、R206）：终点区里有守卫时，按钮外面罩着一个浅蓝的框（占位：四根立柱加一块顶板）
                if (coverUp)
                {
                    var cc = new Color(0.55f, 0.85f, 1f);
                    for (int k = 0; k < 4; k++)
                        DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3((k & 1) == 0 ? -0.45f : 0.45f, 0.75f, 1.2f + ((k & 2) == 0 ? -0.45f : 0.45f)), Quaternion.identity, new Vector3(0.08f, 1.5f, 0.08f)), cc);
                    DrawUpright(box, lit, c.Goal, Matrix4x4.TRS(new Vector3(0f, 1.5f, 1.2f), Quaternion.identity, new Vector3(1.0f, 0.08f, 1.0f)), cc);
                }
            }
        }

        // 每件触发器一种颜色；它控制的门、平台带同一种颜色的标记，中间有一条同色的连线。
        static readonly Color[] MechColors = { new Color(0.2f, 0.85f, 0.95f), new Color(0.95f, 0.45f, 0.85f), new Color(0.95f, 0.85f, 0.25f), new Color(0.55f, 0.95f, 0.45f), new Color(0.95f, 0.6f, 0.25f) };

        /// <summary>
        /// 机关（ARC-R67，用户 2026-12-12 08:20：“尽量不要给文字提示，用更自然的方式让玩家感受到应该怎么做”）。占位的画法，但规矩是定的：
        /// 不出文字；一件触发器和它控制的东西用同一种颜色，中间画一条连线——没通时暗着，通了亮起来并且一明一暗地闪；
        /// 开关是一个斜着的小方块，通了变大变亮；压力板是贴地的一片，踩下去会沉；关着的门正面有一道同色的竖条，开了只剩门槛；
        /// 受控的平台正面有一道同色的横条。
        /// </summary>
        readonly System.Collections.Generic.List<BeamSeg> beamSegs = new System.Collections.Generic.List<BeamSeg>();
        bool[] beamLit = new bool[0];
        readonly System.Collections.Generic.List<Vec3> boltDraw = new System.Collections.Generic.List<Vec3>();

        public void DrawMech(StarStaker.Sim.Terrain t, byte[] state, Vec3[] keyAt, InnerRules inner, int tickHz, MotorField field, MatchRuleSet rules)
        {
            // 能源光束（ARC-R74）：与模拟用同一个函数走一遍，画出每一段。颜色与玩家的子弹、激光都不同（青白色，占位，美术未定）
            if (state.Length >= t.Mech.Length)
            {
                if (beamLit.Length != t.Mech.Length) beamLit = new bool[t.Mech.Length];
                beamSegs.Clear();
                Beams.Trace(t, t.Mech, state, inner.BeamMaxLen, inner.BeamMaxBounces, beamSegs, beamLit);
                foreach (var sg in beamSegs)
                {
                    Vector3 a = new Vector3(sg.A.X, sg.A.Y, sg.A.Z), b = new Vector3(sg.B.X, sg.B.Y, sg.B.Z), d3 = b - a; float len = d3.magnitude;
                    if (len < 0.01f) continue;
                    DrawLevel(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, 0.09f, 0.09f)), new Color(0.6f, 1f, 0.95f) * (0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 20f)));
                }
            }
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            int colour = 0;
            var colourOf = new int[t.Mech.Length];
            for (int k = 0; k < t.Mech.Length; k++) if (t.Mech[k].IsSource) colourOf[k] = colour++ % MechColors.Length;
            for (int k = 0; k < t.Mech.Length && k < state.Length; k++)
            {
                var p = t.Mech[k]; bool on = state[k] != 0;
                if (AboveFloor(p.Pos.Y) || (p.Kind != MechKind.Teleport && OtherRoom(p.Pos))) continue;   // 上面一层的机关：俯视里不画（ARC-R124）；别的房间里的不画（ARC-R146；传送装置两头可以在不同房间，各头自己看）
                SetMechFrame(p.Pos);
                if (p.Kind == MechKind.Switch)
                {
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, on ? 45f : 0f), Vector3.one * (on ? 0.6f : 0.45f)), on ? c * pulse : c * 0.6f);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y - 0.45f, p.Pos.Z), Quaternion.identity, new Vector3(0.12f, 0.7f, 0.12f)), new Color(0.3f, 0.3f, 0.32f));   // 底下的立柱
                }
                else if (p.Kind == MechKind.Bounce)
                {
                    // 弹跳垫：一块粉色的厚垫子，一鼓一鼓的；断着的时候是扁的
                    float puff = on ? 0.12f + 0.06f * Mathf.Sin(Time.unscaledTime * 8f) : 0.04f;
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + puff * 0.5f, p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f, puff, p.Radius * 2f)), on ? new Color(1f, 0.55f, 0.75f) : new Color(0.5f, 0.35f, 0.4f));
                }
                else if (p.Kind == MechKind.Swing)
                {
                    // 摆荡点：一个绿色的小环（斜着的方块），下面垂着一截短绳示意能钩；断着的时候暗
                    Color sc = on ? new Color(0.4f, 1f, 0.6f) * pulse : new Color(0.25f, 0.4f, 0.3f);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.45f), sc);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y - 0.6f, p.Pos.Z), Quaternion.identity, new Vector3(0.05f, 0.9f, 0.05f)), sc * 0.7f);
                }
                else if (p.Kind == MechKind.Magnet)
                {
                    mechFrame = Matrix4x4.identity;   // 两头都是关卡里的真实位置：直接连起来画
                    // 磁性表面：一条发绿的板（《双影奇境》里是发绿光的表面；占位）
                    DrawAlong(t, k, p.Pos, t.ViewB(k), 0f, 1f, new Vector3(1f, 0.12f, 1.2f), on ? new Color(0.3f, 0.95f, 0.45f) * pulse : new Color(0.2f, 0.4f, 0.25f));
                }
                else if (p.Kind == MechKind.MagnetSwitch)
                {
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.5f), on ? new Color(0.3f, 0.95f, 0.45f) * pulse : new Color(0.2f, 0.5f, 0.3f));
                }
                else if (p.Kind == MechKind.Rail)
                {
                    mechFrame = Matrix4x4.identity;   // 两头都是关卡里的真实位置：直接连起来画
                    // 滑轨：一根金色的细杆，上面几个顺着滑的方向跑的小块（断着的时候暗、不跑）
                    var vb = t.ViewB(k); float rl = (vb - p.Pos).Len;
                    if (rl > 0.01f)
                    {
                        DrawAlong(t, k, p.Pos, vb, 0f, 1f, new Vector3(1f, 0.1f, 0.3f), on ? new Color(1f, 0.8f, 0.3f) : new Color(0.45f, 0.4f, 0.25f));
                        if (on) for (int i = 0; i < 4; i++) { float f = Mathf.Repeat(Time.unscaledTime * p.Power / rl + i * 0.25f, 1f); DrawAlong(t, k, p.Pos, vb, f, f + 0.3f / rl, new Vector3(1f, 0.16f, 0.36f), new Color(1f, 0.95f, 0.6f)); }
                    }
                }
                else if (p.Kind == MechKind.Gravity)
                {
                    // 低重力的范围：里面几粒慢慢往上飘的小方块（断着的时候不画）
                    if (on)
                        for (int i = 0; i < 8; i++)
                        {
                            float u = Mathf.Repeat(Time.unscaledTime * 0.15f + i * 0.29f, 1f) * 2f - 1f, v = ((i * 0.618f) % 1f) * 2f - 1f;
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X + v * p.Half.X * 0.9f, p.Pos.Y + u * p.Half.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * 0.12f), new Color(0.75f, 0.6f, 1f) * (1f - Mathf.Abs(u) * 0.6f));
                        }
                }
                else if (p.Kind == MechKind.Wind)
                {
                    // 气流：范围里几根顺着风向不停飘过去的细条（断着的时候不画）
                    if (on)
                    {
                        Vec3 wd = Beams.Oriented(new MechPart { Kind = MechKind.Emitter, Pos = p.Pos, Turn = p.Turn }, false).AxisX;
                        var dir = new Vector3(wd.X, wd.Y, wd.Z); var side = new Vector3(-dir.y, dir.x, 0f);
                        float along = Mathf.Abs(dir.x) * p.Half.X + Mathf.Abs(dir.y) * p.Half.Y, across = Mathf.Abs(side.x) * p.Half.X + Mathf.Abs(side.y) * p.Half.Y;
                        for (int i = 0; i < 6; i++)
                        {
                            float u = Mathf.Repeat(Time.unscaledTime * p.Power * 0.25f + i * 0.37f, 1f) * 2f - 1f, v = ((i * 0.618f) % 1f) * 2f - 1f;
                            var c0 = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z) + dir * (u * along) + side * (v * across * 0.8f);
                            DrawLevel(box, lit, Matrix4x4.TRS(c0, Quaternion.FromToRotation(Vector3.right, dir), new Vector3(0.7f, 0.05f, 0.05f)), new Color(0.8f, 0.95f, 1f) * (1f - Mathf.Abs(u) * 0.7f));
                        }
                    }
                }
                else if (p.Kind == MechKind.Shooter)
                {
                    // 射击装置：一个朝着射击方向的深色方块；弹丸是橙色的小方块，位置与模拟用同一个函数算
                    var o = Beams.Oriented(new MechPart { Kind = MechKind.Emitter, Pos = p.Pos, Turn = p.Turn }, false);
                    var rot = Quaternion.LookRotation(new Vector3(o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z), new Vector3(o.AxisY.X, o.AxisY.Y, o.AxisY.Z));
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), rot, new Vector3(0.8f, 0.6f, 0.6f)), on ? new Color(0.55f, 0.2f, 0.15f) : new Color(0.3f, 0.25f, 0.25f));
                    if (on)
                    {
                        Bolts.At(t, k, t.MoverTick, rules, boltDraw, null, field);   // 被屏障、掩体挡下的弹丸不画（ARC-R112）
                        mechFrame = Matrix4x4.identity;   // 弹丸的位置在装置的坐标系里：换成画面里的一点（球面上沿弧飞，ARC-R169）
                        foreach (var bv in boltDraw) { var b = t.ViewToLevel(k, bv); DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(b.X, b.Y, b.Z), Quaternion.Euler(0f, 0f, 45f), Vector3.one * (rules.ProjectileHitPad * 2f)), new Color(1f, 0.6f, 0.15f) * pulse); }
                    }
                }
                else if (p.Kind == MechKind.Teleport)
                {
                    // 传送装置：两头各一块同色的发光垫子，上面一根慢慢转的细柱；断着的时候暗
                    Color c = new Color(0.6f, 0.4f, 0.95f) * (on ? pulse : 0.4f);
                    foreach (var end in new[] { p.Pos, p.Track.B })
                    {
                        if (OtherRoom(end)) continue;   // 两头可以在不同的房间
                        DrawUpright(box, lit, end, Matrix4x4.TRS(new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(p.Radius * 2f, 0.1f, p.Radius * 2f)), c);
                        if (on) DrawUpright(box, lit, end, Matrix4x4.TRS(new Vector3(0f, 1f, 0f), Quaternion.Euler(0f, Time.unscaledTime * 120f, 0f), new Vector3(0.12f, 1.8f, 0.12f)), c * 0.8f);
                    }
                    if (!p.Return) { }   // 只能从 Pos 那一头进：另一头画得一样（占位，没有区分入口出口）
                }
                else if (p.Kind == MechKind.Plate)
                {
                    Color c = MechColors[colourOf[k]];
                    // 倒计时的压力板：板上方一根横条，剩多少时间就有多长（ARC-R83，不给文字）
                    if (p.HoldSec > 0f && on) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + 0.6f, p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f * state[k] / InnerRules.CountdownSteps, 0.12f, 0.12f)), c * pulse);
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + (on ? 0.02f : 0.07f), p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f, on ? 0.04f : 0.14f, p.Radius * 2f)), on ? c * pulse : c * 0.55f);
                }
                else if (p.Kind == MechKind.Key)
                {
                    // 钥匙：一个慢慢转的同色小方块，在原处、在带着它的人头顶、或者掉在地上；用掉了就不画
                    if (state[k] != KeyState.Used && keyAt != null && k < keyAt.Length)
                    {
                        SetMechFrame(keyAt[k]);   // 钥匙卡可能跟着人走开：按它此刻那一点立着
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(keyAt[k].X, keyAt[k].Y + 0.08f * Mathf.Sin(Time.unscaledTime * 3f), keyAt[k].Z), Quaternion.Euler(0f, Time.unscaledTime * 120f, 45f), new Vector3(0.38f, 0.38f, 0.12f)), MechColors[colourOf[k]] * pulse);
                    }
                }
                else if (p.Kind == MechKind.Sensor)
                {
                    // 感应器：它的范围画成一个立着的细框，有人在里面时亮
                    Color c = MechColors[colourOf[k]] * (on ? pulse : 0.6f);
                    float d = p.Radius * 2f;
                    foreach (float sy in new[] { -1f, 1f }) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + sy * p.Radius, p.Pos.Z), Quaternion.identity, new Vector3(d, 0.05f, 0.05f)), c);
                    foreach (float sx in new[] { -1f, 1f }) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X + sx * p.Radius, p.Pos.Y, p.Pos.Z), Quaternion.identity, new Vector3(0.05f, d, 0.05f)), c);
                }
                else if (p.Kind == MechKind.Relay || p.Kind == MechKind.Timer)
                {
                    // 线路的节点、定时器：一个小方块，通了亮；定时器通着的时候慢慢转。到它读的每一件有一条连线
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, p.Kind == MechKind.Timer && on ? Time.unscaledTime * 180f : 0f), Vector3.one * 0.3f), on ? c * pulse : c * 0.6f);
                    // 对局里不画联动的线，也不画标签（ARC-R136：“对局里不需要显示连线和数字标签，只需要在蓝图阶段显示就可以”）
                }
                else if (p.Kind == MechKind.Crate)
                {
                    // 箱子本身由 DrawMovers 画（它是一组会动的方块体）；这里只画挨打留下的裂痕：每挨一下多一道深色的斜条（ARC-R77，不给文字）
                    int hits = state[k] & CrateState.HitMask; var at = t.ViewToLevel(k, t.FreePos[p.Mover]);   // 球面上的箱子：它自己坐标系里的位置换成画面里的一点
                    SetMechFrame(at);
                    for (int h = 0; h < hits && (state[k] & CrateState.Lost) == 0; h++)
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(at.X + (h - 0.5f) * p.Half.X * 0.6f, at.Y + p.Half.Y, at.Z - p.Half.Z - 0.02f), Quaternion.Euler(0f, 0f, h == 0 ? 55f : -50f), new Vector3(p.Half.X * 1.7f, 0.07f, 0.03f)), new Color(0.08f, 0.1f, 0.15f));
                }
                else if (p.Kind == MechKind.Emitter || p.Kind == MechKind.Mirror)
                {
                    // 发射器：一个朝着发射方向的小方块；镜子：一块薄板，朝向就是它此刻的朝向，读了别的机关的用那件机关的颜色描一条边
                    var o = Beams.Oriented(p, on);
                    var rot = Quaternion.LookRotation(new Vector3(o.AxisZ.X, o.AxisZ.Y, o.AxisZ.Z), new Vector3(o.AxisY.X, o.AxisY.Y, o.AxisY.Z));
                    var at = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z);
                    if (p.Kind == MechKind.Emitter) DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(0.7f, 0.45f, 0.45f)), on ? new Color(0.5f, 0.9f, 0.85f) : new Color(0.25f, 0.35f, 0.35f));
                    else
                    {
                        DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(p.Half.X * 2f, p.Half.Y * 2f, p.Half.Z * 2f)), new Color(0.85f, 0.92f, 1f));
                        if (p.Inputs.Length > 0)
                        {
                            Color c = MechColors[colourOf[p.Inputs[0]]];
                            DrawLevel(box, lit, Matrix4x4.TRS(at, rot, new Vector3(p.Half.X * 2f + 0.1f, p.Half.Y * 1.2f, 0.08f)), on ? c * pulse : c * 0.6f);
                            var sp = t.Mech[p.Inputs[0]];
                            Vector3 a = new Vector3(sp.Pos.X, sp.Pos.Y, p.Pos.Z - 1.53f), b = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z - 1.53f), d3 = b - a; float len = d3.magnitude;
                            if (len > 0.01f) DrawLevel(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, on ? 0.1f : 0.06f, 0.03f)), on ? c * pulse : c * 0.45f);
                        }
                    }
                }
                else if (p.Kind == MechKind.Receiver)
                {
                    // 接收器：一个斜着的小方块，被照到时亮
                    Color c = MechColors[colourOf[k]];
                    DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(45f, 0f, 45f), Vector3.one * (p.Radius * 1.3f)), on ? c * pulse : c * 0.5f);
                }
                else if (p.Kind == MechKind.Hazard)
                {
                    // 周期障碍：红色的长方体，开着的时候一明一暗；位置与会动的方块体用同一个 tick
                    var at = t.ViewToLevel(k, t.HazardCentre(k, t.MoverTick));   // 障碍此刻的中心在画面里的哪一点（与模拟同一个，Terrain.HazardCentre；球面上沿弧走）
                    SetMechFrame(at);
                    Color hc = on ? new Color(0.95f, 0.2f, 0.15f) * pulse : new Color(0.4f, 0.2f, 0.2f);
                    bool spikes = p.Track.A.X == p.Track.B.X && p.Track.A.Y == p.Track.B.Y && p.Track.A.Z == p.Track.B.Z;
                    if (!spikes) Batch(Matrix4x4.TRS(new Vector3(at.X, at.Y, at.Z), Quaternion.identity, new Vector3(p.Half.X * 2f, p.Half.Y * 2f, p.Half.Z * 2f)), hc);
                    else
                    {
                        // 尖刺（不动的障碍）：一排立着的尖角（斜着的小方块露出一个角），断着的时候缩进去
                        int n = Mathf.Max(2, Mathf.RoundToInt(p.Half.X * 2f / 0.4f)); float w = p.Half.X * 2f / n, rise = on ? 0f : -p.Half.Y * 1.5f;
                        for (int i = 0; i < n; i++)
                            Batch(Matrix4x4.TRS(new Vector3(at.X - p.Half.X + (i + 0.5f) * w, at.Y - p.Half.Y + rise, at.Z), Quaternion.Euler(0f, 0f, 45f), new Vector3(w * 0.7f, w * 0.7f, p.Half.Z * 1.6f)), on ? new Color(0.85f, 0.85f, 0.9f) : hc);
                    }
                }
                else if (p.Kind == MechKind.Door || p.Kind == MechKind.Platform)
                {
                    // 被控制的东西（门、受控的平台）：自己身上的同色标记，加上到每件触发器的连线。
                    // 别的种类不走这里：原来这里是“其余一律当平台”，跷跷板（没有触发器）进来就读了不存在的第一件触发器（2026-12-12 在 Unity 里试“机关一览”时报错）
                    Vector3 at; float front;
                    StarStaker.Sim.Terrain.BoxObj cd; int cdRoom;
                    if (p.Kind == MechKind.Door && t.DoorCurved(k, out cdRoom, out cd))
                    {
                        // 星球、壳房间里的门（ARC-R167）：关着时那块弯方块本身由球面地面一起画；这里只画同色标记——开着时底下一片，关着时正面一块
                        mechFrame = Matrix4x4.identity;
                        var cc = t.CurvedCentre(cdRoom, in cd);
                        var frame = Matrix4x4.TRS(new Vector3(cc.X, cc.Y, cc.Z), Quaternion.LookRotation(new Vector3(cd.Ev.X, cd.Ev.Y, cd.Ev.Z), new Vector3(cd.Up.X, cd.Up.Y, cd.Up.Z)), Vector3.one);
                        float hh = (cd.Top - cd.Bottom) * 0.5f;
                        Color c = p.Inputs.Length > 0 ? MechColors[colourOf[p.Inputs[0]]] : new Color(0.55f, 0.4f, 0.3f);
                        if (on) DrawRaw(box, lit, frame * Matrix4x4.TRS(new Vector3(0f, -hh + 0.03f, 0f), Quaternion.identity, new Vector3(cd.HalfU * 2f, 0.06f, cd.HalfV * 2f)), c * pulse);
                        else DrawRaw(box, lit, frame * Matrix4x4.TRS(new Vector3(0f, 0f, -cd.HalfV - 0.03f), Quaternion.identity, new Vector3(cd.HalfU * 0.8f, hh * 1.6f, 0.04f)), c * 0.75f);
                        at = new Vector3(cc.X, cc.Y, cc.Z); front = cc.Z;
                    }
                    else if (p.Kind == MechKind.Door)
                    {
                        var d = t.DoorSolid(k);
                        at = new Vector3(d.Centre.X, d.Centre.Y, d.Centre.Z); front = d.Centre.Z - d.Half.Z - 0.03f;
                        // 能炸开的墙（不读机关的门）：墙面上两道裂纹示意“这堵墙不结实”；炸开之后地上留一片碎渣的颜色
                        Color c = p.Inputs.Length > 0 ? MechColors[colourOf[p.Inputs[0]]] : new Color(0.55f, 0.4f, 0.3f);
                        if (p.Inputs.Length == 0 && !on)
                        {
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y + d.Half.Y * 0.3f, front), Quaternion.Euler(0f, 0f, 50f), new Vector3(d.Half.X * 1.6f, 0.06f, 0.04f)), new Color(0.12f, 0.1f, 0.1f));
                            DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y - d.Half.Y * 0.3f, front), Quaternion.Euler(0f, 0f, -40f), new Vector3(d.Half.X * 1.6f, 0.06f, 0.04f)), new Color(0.12f, 0.1f, 0.1f));
                        }
                        if (on) DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Min.Y + 0.03f, d.Centre.Z), Quaternion.identity, new Vector3(d.Half.X * 2f, 0.06f, d.Half.Z * 2f)), c * pulse);
                        else DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y, front), Quaternion.identity, new Vector3(d.Half.X * 0.8f, d.Half.Y * 1.6f, 0.04f)), c * 0.75f);
                    }
                    else
                    {
                        var pose = t.MoverCentre(p.Mover);   // 球面上的平台：它那块弯方块的中心（ARC-R166）
                        SetMechFrame(pose);   // 球面上的平台：标记绕它的中心立到那里的“上”（平的房间不变）
                        at = new Vector3(pose.X, pose.Y - 0.2f, pose.Z); front = pose.Z - 1.53f;
                        Color c = MechColors[colourOf[p.Inputs[0]]];
                        DrawLevel(box, lit, Matrix4x4.TRS(new Vector3(pose.X, pose.Y - 0.2f, front), Quaternion.identity, new Vector3(2.4f, 0.12f, 0.04f)), on ? c * pulse : c * 0.55f);
                    }
                    // 对局里不画联动的线，也不画标签（ARC-R136：“对局里不需要显示连线和数字标签，只需要在蓝图阶段显示就可以”）
                }
            }
            mechFrame = Matrix4x4.identity;
            FlushBatches();   // 尖刺、横杆这些同一种颜色的方块一次画完
        }

        // ------------------------------------------------------------------ 关卡编辑器（ARC-R78：横版侧视）
        // 编辑的时候画的是示意：每件东西一个色块，线是连线。样子全是占位（美术没有定）；试玩的时候画的才是对局里的样子。
        static readonly Color[] EditColors =
        {
            new Color(0.55f, 0.6f, 0.68f),  // Block
            new Color(0.4f, 0.45f, 0.6f),   // Door
            new Color(0.5f, 0.6f, 0.5f),    // Platform
            new Color(0.2f, 0.85f, 0.95f),  // Plate
            new Color(0.95f, 0.45f, 0.85f), // Switch
            new Color(0.95f, 0.85f, 0.3f),  // Key
            new Color(0.95f, 0.2f, 0.15f),  // Hazard
            new Color(0.4f, 0.9f, 0.5f),    // Sensor
            new Color(0.9f, 0.6f, 0.3f),    // Relay
            new Color(0.9f, 0.6f, 0.6f),    // Timer
            new Color(0.3f, 0.5f, 0.85f),   // Crate
            new Color(0.5f, 0.9f, 0.85f),   // Emitter
            new Color(0.85f, 0.92f, 1f),    // Mirror
            new Color(0.95f, 0.8f, 0.2f),   // Receiver
            new Color(0.3f, 0.9f, 0.3f),    // Start
            new Color(1f, 0.82f, 0.15f),    // Goal
            new Color(0.3f, 0.75f, 0.35f),  // Checkpoint
            new Color(0.9f, 0.25f, 0.2f),   // Spikes
            new Color(0.75f, 0.3f, 0.25f),  // Shooter
            new Color(0.6f, 0.4f, 0.95f),   // Teleporter
            new Color(1f, 0.55f, 0.75f),    // Bounce
            new Color(0.7f, 0.9f, 1f),      // Wind
            new Color(0.75f, 0.6f, 1f),     // LowGravity
            new Color(1f, 0.8f, 0.3f),      // Rail
            new Color(0.4f, 1f, 0.6f),      // Swing
            new Color(0.85f, 0.3f, 0.3f),   // Guard
            new Color(0.85f, 0.3f, 0.3f),   // GuardPatrol
            new Color(0.3f, 0.95f, 0.45f),  // Magnet
            new Color(0.3f, 0.95f, 0.45f),  // MagnetSwitch
            new Color(0.8f, 0.65f, 0.4f),   // Seesaw
            new Color(0.95f, 0.75f, 0.2f),  // Car
            new Color(0.9f, 0.55f, 0.95f),  // Room
            new Color(1f, 0.35f, 0.3f),     // GoalZone
        };

        /// <summary>
        /// 终点区的十二条边（ARC-R206、R207）：从底面中心 bottom 起，高 0 到 2·half.Y。编辑器和对局画的是同一个形状。onlyFloor：只描底面四条边（对局里）。
        /// </summary>
        void ZoneOutline(RoomTable table, Vec3 bottom, Vec3 half, bool onlyFloor, float thick, Color c, System.Func<Vec3, Vector3> toWorld)
        {
            GroundBox(table, bottom, half.X, onlyFloor ? 0.03f : 0f, 2f * half.Y, half.Z, 0f, onlyFloor, thick, c, toWorld);
        }

        /// <summary>
        /// 一个方块形状的十二条边，跟着地面的形状画（ARC-R207、R208）：锚点 anchor 那一片地面坐标里，左右 ±hx、前后 ±hz、高 y0 到 y1，
        /// 每条边分几段，每一点都走 RoomTable.FromAnchor（平地上就是加一下，星球、壳上贴着弧走），再换成画面里的位置（toWorld）。
        /// yaw：在那一片地面里转的角度（与 Solid.Turned 的 yaw 同一个方向）。onlyFloor：只描 y0 那一圈。终点区和编辑器里的选中框都用它。
        /// </summary>
        void GroundBox(RoomTable table, Vec3 anchor, float hx, float y0, float y1, float hz, float yaw, bool onlyFloor, float thick, Color c, System.Func<Vec3, Vector3> toWorld)
        {
            float cy = Mathf.Cos(yaw * Mathf.Deg2Rad), sy = Mathf.Sin(yaw * Mathf.Deg2Rad);
            System.Func<float, float, float, Vector3> at = (x, y, z) =>
            {
                var off = new Vec3(cy * x + sy * z, y, -sy * x + cy * z);
                return toWorld(table != null ? table.FromAnchor(anchor, off) : anchor + off);
            };
            const int Steps = 8;
            foreach (float y in onlyFloor ? new[] { y0 } : new[] { y0, y1 })
                for (int k = 0; k < Steps; k++)
                {
                    float u0 = -1f + 2f * k / Steps, u1 = -1f + 2f * (k + 1) / Steps;
                    EditLine(at(u0 * hx, y, -hz), at(u1 * hx, y, -hz), thick, c); EditLine(at(u0 * hx, y, hz), at(u1 * hx, y, hz), thick, c);
                    EditLine(at(-hx, y, u0 * hz), at(-hx, y, u1 * hz), thick, c); EditLine(at(hx, y, u0 * hz), at(hx, y, u1 * hz), thick, c);
                }
            if (!onlyFloor)
                foreach (var cx in new[] { -hx, hx }) foreach (var cz in new[] { -hz, hz }) EditLine(at(cx, y0, cz), at(cx, y1, cz), thick, c);
        }

        /// <summary>关卡里的一点在画面里的位置（星球、壳的房间按它的形状换）。</summary>
        Vector3 LevelToWorld(Vec3 p)
        {
            if (terrain == null) return V3v(p);
            var spot = terrain.Rooms.ToRoom(p);
            return ToWorld(spot.Room, new Vector3(spot.Pos.X, spot.Y, spot.Pos.Z));
        }

        void EditLine(Vector3 a, Vector3 b, float thick, Color c)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.01f) return;
            DrawRaw(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d / len), new Vector3(len, thick, 0.04f)), c);
        }

        /// <summary>selected：选中的那件（描一圈白边）；wiring：正在拖的线从哪件出发（-1 没有），拖到 wireTo。</summary>
        /// <summary>联动标签的颜色：跟着编号走（ARC-R130）。</summary>
        public static Color LinkColor(int number) { return MechColors[(number - 1) % MechColors.Length]; }

        /// <summary>一条联动的线：只走水平和竖直，不出现斜线（ARC-R136）——先横着走到对方的左右位置，再前后，最后上下。</summary>
        void EditWire(Vector3 a, Vector3 b, float thick, Color c)
        {
            Vector3 m1 = new Vector3(b.x, a.y, a.z), m2 = new Vector3(b.x, a.y, b.z);
            EditLine(a, m1, thick, c); EditLine(m1, m2, thick, c); EditLine(m2, b, thick, c);
        }

        /// <summary>编辑器里一件东西的朝向：用的是模拟核心里同一个算法（水平朝向加竖直面里的角度），画出来和对局里一致。</summary>
        static Quaternion EditRot(float yaw, float roll)
        {
            var t = Solid.Turned(default(Vec3), new Vec3(1f, 1f, 1f), yaw, 0f, roll);
            return Quaternion.LookRotation(new Vector3(t.AxisZ.X, t.AxisZ.Y, t.AxisZ.Z), new Vector3(t.AxisY.X, t.AxisY.Y, t.AxisY.Z));
        }

        /// <summary>编辑器里每件弯着画的东西的网（按件缓存）：位置、大小、房间都没变就不重建（与对局里的省法同一个道理）。</summary>
        struct BentKey { public Vec3 Pos; public float HX, HY, HZ; public int Room; public Vec3 RoomPos, RoomHalf; public RoomFloor Floor; }
        readonly Dictionary<int, KeyValuePair<BentKey, Mesh>> editBent = new Dictionary<int, KeyValuePair<BentKey, Mesh>>();

        /// <summary>
        /// 编辑器里放在星球、壳房间里的方块类（方块、门、平台、水、箱子、尖刺、横杆）画成弯的（用户 2026-12-13 09:24：“放在球面上的时候应该变成弯的”）：
        /// 和对局里同一个换法（CurvedPart.Bend → AddBentBox）。不在球面房间里的返回 false（照平的画）。
        /// </summary>
        bool EditBent(LevelEditor ed, EditItem it, RoomTable table, Color c)
        {
            var centreAt = LevelEditor.BodyCentre(it, table);
            int room = table.RoomOfPoint(centreAt);
            if (table.LevelSpace(room)) return false;
            var shape = table.Shape(room);
            LevelRoom lr = default(LevelRoom); var rooms = ed.RoomList(); if (room - 1 >= 0 && room - 1 < rooms.Length) lr = rooms[room - 1];
            var key = new BentKey { Pos = centreAt, HX = it.HalfX, HY = it.HalfY, HZ = ed.DepthOf(it), Room = room, RoomPos = lr.Pos, RoomHalf = lr.Half, Floor = lr.Floor };
            KeyValuePair<BentKey, Mesh> got;
            Mesh m;
            if (editBent.TryGetValue(it.Id, out got) && got.Key.Equals(key)) m = got.Value;
            else
            {
                var b = CurvedPart.Bend(table, room, new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = centreAt, Half = new Vec3(it.HalfX, it.HalfY, ed.DepthOf(it)) });
                Vector3 centre = U3(table.World(room, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                scratchV.Clear(); scratchN.Clear(); scratchI.Clear();
                AddBentBox(scratchV, scratchN, scratchI, b, shape, centre);
                m = ToMesh(got.Value, scratchV, scratchN, scratchI);
                editBent[it.Id] = new KeyValuePair<BentKey, Mesh>(key, m);
            }
            DrawRaw(m, lit, Matrix4x4.identity, c);
            return true;
        }

        public void DrawEditor(LevelEditor ed, int selected, int wiring, Vector3 wireTo, float layerY)
        {
            var linkNo = ed.LinkNumbers();
            float pulse = 0.8f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f);
            // 联动的线画在东西的外面：横版在朝镜头的那一面前面，箱庭在东西上方一点
            Vector3 wireOff = ed.Side ? new Vector3(0f, 0f, -LevelEditor.Depth - 0.06f) : new Vector3(0f, 0.12f, 0f);
            if (ed.Side) EditLine(new Vector3(0f, ed.FailBelowY, ed.PlaneZ), new Vector3(ed.Size, ed.FailBelowY, ed.PlaneZ), 0.05f, new Color(0.8f, 0.2f, 0.2f, 1f));   // 失败线
            else
            {
                // 箱庭：工作高度那一层的边框（关卡的范围），东西摆在这一层上
                Color lc = new Color(0.9f, 0.9f, 0.5f, 1f); float n = ed.Size;
                EditLine(new Vector3(0f, layerY, 0f), new Vector3(n, layerY, 0f), 0.06f, lc); EditLine(new Vector3(n, layerY, 0f), new Vector3(n, layerY, n), 0.06f, lc);
                EditLine(new Vector3(n, layerY, n), new Vector3(0f, layerY, n), 0.06f, lc); EditLine(new Vector3(0f, layerY, n), new Vector3(0f, layerY, 0f), 0.06f, lc);
            }
            // 星球、壳房间（ARC-R165）：里面的东西按那一处球面的“上”立着画；球按对局里的房间表画（同一个 RoomTable.ForLevel）
            var curved = ed.CurvedTable();
            int roomNo = 0;
            foreach (var it in ed.Items)
            {
                float z = it.Pos.Z, depth = ed.DepthOf(it) * 2f;
                Color c = it.Water ? new Color(0.15f, 0.45f, 0.8f) : it.Hidden ? new Color(0.35f, 0.85f, 0.9f) * 0.6f : it.Cloaked ? new Color(0.45f, 0.2f, 0.45f) : EditColors[(int)it.Kind];
                var at = new Vector3(it.Pos.X, it.CentreY, z);
                Quaternion upRot = Quaternion.identity;
                if (curved != null && !LevelEditor.IsArea(it.Kind))
                {
                    var spot = curved.ToRoom(it.Pos);
                    if (!curved.LevelSpace(spot.Room))
                    {
                        V3 eu, up, ev;
                        curved.Shape(spot.Room).Frame(spot.Pos, out eu, out up, out ev);
                        upRot = Quaternion.FromToRotation(Vector3.up, U3(up));
                        if (it.Bottom) at = new Vector3(it.Pos.X, it.Pos.Y, it.Pos.Z) + U3(up) * it.HalfY;   // 脚踩在球面上：身体沿那里的“上”立起来
                    }
                }
                bool solid = it.Kind == EditKind.Block || it.Kind == EditKind.Door || it.Kind == EditKind.Platform || it.Kind == EditKind.Crate || it.Kind == EditKind.Hazard || it.Kind == EditKind.Spikes;
                var size = new Vector3(it.HalfX * 2f, it.HalfY * 2f, solid ? depth : 0.3f);
                if (it.Kind == EditKind.Sensor) size.z = 0.05f;
                if (it.Kind == EditKind.GoalZone)
                {
                    // 终点区：十二条边，贴着球面的就跟着弯（ARC-R207）；编辑器里关卡坐标就是画面坐标
                    ZoneOutline(curved, it.Pos, new Vec3(it.HalfX, it.HalfY, depth * 0.5f), false, 0.07f, c, V3v);
                }
                else if (it.Kind == EditKind.Room)
                {
                    // 房间：只描十二条边（一块范围，不挡路）
                    float rx = it.HalfX, ry = it.HalfY, rz = depth * 0.5f;
                    for (int sa = -1; sa <= 1; sa += 2)
                        for (int sb = -1; sb <= 1; sb += 2)
                        {
                            EditLine(at + new Vector3(-rx, sa * ry, sb * rz), at + new Vector3(rx, sa * ry, sb * rz), 0.07f, c);
                            EditLine(at + new Vector3(sa * rx, -ry, sb * rz), at + new Vector3(sa * rx, ry, sb * rz), 0.07f, c);
                            EditLine(at + new Vector3(sa * rx, sb * ry, -rz), at + new Vector3(sa * rx, sb * ry, rz), 0.07f, c);
                        }
                    if (it.Kind == EditKind.Room) roomNo++;   // 终点区不是房间：不算房间的编号
                    if (it.Kind == EditKind.Room && it.Floor != RoomFloor.Flat && curved != null)
                    {
                        // 星球、壳：画出那个球（三个互相垂直的圈），大小就是对局里的那个球（房间表里的形状）；占位的画法
                        float rad = curved.Shape(roomNo).Radius;
                        Color fc = it.Floor == RoomFloor.Planet ? new Color(0.45f, 0.8f, 0.5f) : new Color(0.5f, 0.75f, 0.95f);
                        for (int seg = 0; seg < 24; seg++)
                        {
                            float a0 = seg * Mathf.PI / 12f, a1 = (seg + 1) * Mathf.PI / 12f;
                            Vector2 p0 = new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * rad, p1 = new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * rad;
                            EditLine(at + new Vector3(p0.x, p0.y, 0f), at + new Vector3(p1.x, p1.y, 0f), 0.07f, fc);
                            EditLine(at + new Vector3(p0.x, 0f, p0.y), at + new Vector3(p1.x, 0f, p1.y), 0.07f, fc);
                            EditLine(at + new Vector3(0f, p0.x, p0.y), at + new Vector3(0f, p1.x, p1.y), 0.07f, fc);
                        }
                    }
                }
                else if (it.Kind == EditKind.LowGravity)
                {
                    Vector3 a0 = at + new Vector3(-it.HalfX, -it.HalfY), a1 = at + new Vector3(it.HalfX, -it.HalfY), a2 = at + new Vector3(it.HalfX, it.HalfY), a3 = at + new Vector3(-it.HalfX, it.HalfY);
                    EditLine(a0, a1, 0.05f, c); EditLine(a1, a2, 0.05f, c); EditLine(a2, a3, 0.05f, c); EditLine(a3, a0, 0.05f, c);
                }
                else if (it.Kind == EditKind.Wind)
                {
                    // 气流：范围画成四条边的框，里面一支指着风向的箭头
                    Vector3 a0 = at + new Vector3(-it.HalfX, -it.HalfY), a1 = at + new Vector3(it.HalfX, -it.HalfY), a2 = at + new Vector3(it.HalfX, it.HalfY), a3 = at + new Vector3(-it.HalfX, it.HalfY);
                    EditLine(a0, a1, 0.05f, c); EditLine(a1, a2, 0.05f, c); EditLine(a2, a3, 0.05f, c); EditLine(a3, a0, 0.05f, c);
                    Vector3 d = Quaternion.Euler(0f, 0f, it.Roll) * Vector3.right;
                    EditLine(at - d * 0.8f, at + d * 0.8f, 0.12f, c); EditLine(at + d * 0.8f, at + d * 0.3f + new Vector3(-d.y, d.x) * 0.35f, 0.1f, c); EditLine(at + d * 0.8f, at + d * 0.3f - new Vector3(-d.y, d.x) * 0.35f, 0.1f, c);
                }
                else if (it.Kind == EditKind.Seesaw)
                {
                    // 跷跷板：两块板和中间一根连杆（示意）
                    DrawRaw(box, lit, Matrix4x4.TRS(at + Vector3.left * it.Power, Quaternion.identity, new Vector3(it.HalfX * 2f, it.HalfY * 2f, depth)), c);
                    DrawRaw(box, lit, Matrix4x4.TRS(at + Vector3.right * it.Power, Quaternion.identity, new Vector3(it.HalfX * 2f, it.HalfY * 2f, depth)), c);
                    EditLine(at + Vector3.left * it.Power, at + Vector3.right * it.Power, 0.06f, c * 0.7f);
                }
                else if (solid && curved != null && EditBent(ed, it, curved, c)) { }   // 放在星球、壳上：和对局里一样弯（AddBentBox）
                else DrawRaw(box, lit, Matrix4x4.TRS(at, upRot * EditRot(it.Yaw, it.Roll), size), it.Kind == EditKind.Sensor ? c * 0.5f : c);
                if (it.Kind == EditKind.Shooter) EditLine(at, at + Quaternion.Euler(0f, 0f, it.Roll) * Vector3.right * 1.2f, 0.12f, new Color(1f, 0.6f, 0.2f));
                if (it.Kind == EditKind.Emitter) EditLine(at, at + EditRot(it.Yaw, it.Roll) * Vector3.right * 1.5f, 0.08f, new Color(0.6f, 1f, 0.95f));
                if (it.Kind == EditKind.Mirror) DrawRaw(box, lit, Matrix4x4.TRS(at, EditRot(it.YawOn, it.RollOn), new Vector3(size.x, 0.03f, 0.1f)), new Color(0.95f, 0.45f, 0.85f) * 0.8f);   // 通了之后的角度：一条细线
                if (LevelEditor.TwoEnded(it.Kind))
                {
                    var b = new Vector3(it.PosB.X, it.PosB.Y + (it.Bottom ? it.HalfY : 0f), it.PosB.Z);
                    Quaternion upB = Quaternion.identity;
                    if (curved != null)
                    {
                        var sb = curved.ToRoom(it.PosB);
                        if (!curved.LevelSpace(sb.Room))
                        {
                            V3 eu, up, ev; curved.Shape(sb.Room).Frame(sb.Pos, out eu, out up, out ev);
                            upB = Quaternion.FromToRotation(Vector3.up, U3(up));
                            if (it.Bottom) b = new Vector3(it.PosB.X, it.PosB.Y, it.PosB.Z) + U3(up) * it.HalfY;
                        }
                    }
                    // 两头之间的路线：球面房间里沿着弧（与对局里它走的路线同一个换算，RoomTable.Along）；别处是直线
                    int ra, rb; bool across = ed.TeleportAcross(it, out ra, out rb);   // 两头在不同房间的传送装置：照跨房间联动，不把线拉过去（ARC-R185），两头的提示由编辑器界面写
                    int segs = across ? 0 : curved == null ? 1 : Mathf.Clamp(Mathf.CeilToInt((b - at).magnitude / 1.5f), 1, 32);
                    Vec3 pa = new Vec3(at.x, at.y, at.z), pb = new Vec3(b.x, b.y, b.z); Vector3 last = at;
                    for (int sg = 1; sg <= segs; sg++)
                    {
                        Vector3 q = sg == segs ? b : V3v(curved.Along(pa, pb, sg / (float)segs));
                        EditLine(last, q, 0.05f, c * 0.7f); last = q;
                    }
                    DrawRaw(box, lit, Matrix4x4.TRS(b, upB, new Vector3(size.x, size.y, 0.2f)), c * 0.45f);     // 另一头：暗一点的影子，可以拖
                }
                if (it.Id == selected && it.Kind == EditKind.GoalZone)
                {
                    // 选中的终点区：白框就是它那个形状外面一圈（平地上是盒子，星球、壳上跟着弯）（ARC-R208）
                    const float m = 0.08f;
                    GroundBox(curved, it.Pos, it.HalfX + m, -m, 2f * it.HalfY + m, depth * 0.5f + m, 0f, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected && it.Kind != EditKind.Room && curved != null && !curved.LevelSpace(curved.RoomOfPoint(LevelEditor.BodyCentre(it, curved))))
                {
                    // 选中的、放在星球或壳上的那件：白框跟着那里地面的形状弯（ARC-R208）；中心是它身体的中心，沿那里的“上”上下各一半
                    const float m = 0.08f; float hz = size.z * 0.5f + m;
                    GroundBox(curved, LevelEditor.BodyCentre(it, curved), it.HalfX + m, -it.HalfY - m, it.HalfY + m, hz, solid ? 0f : it.Yaw, false, 0.06f, Color.white, V3v);
                }
                else if (it.Id == selected)
                {
                    // 选中的那件：描出整个长方体的十二条边（3D 视角里从哪边看都看得出选中的是哪一件）
                    float hx = it.HalfX + 0.08f, hy = it.HalfY + 0.08f, hz = size.z * 0.5f + 0.08f; var q = upRot * EditRot(it.Yaw, it.Roll);
                    for (int sa = -1; sa <= 1; sa += 2)
                        for (int sb = -1; sb <= 1; sb += 2)
                        {
                            EditLine(at + q * new Vector3(-hx, sa * hy, sb * hz), at + q * new Vector3(hx, sa * hy, sb * hz), 0.06f, Color.white);
                            EditLine(at + q * new Vector3(sa * hx, -hy, sb * hz), at + q * new Vector3(sa * hx, hy, sb * hz), 0.06f, Color.white);
                            EditLine(at + q * new Vector3(sa * hx, sb * hy, -hz), at + q * new Vector3(sa * hx, sb * hy, hz), 0.06f, Color.white);
                        }
                }
                foreach (int src in it.Inputs)
                {
                    var s = ed.Find(src); if (s == null) continue;
                    if (it.Id != selected && src != selected) continue;   // 线只在选中它两头的某一件时才画（ARC-R130）；平时靠颜色加数字的标签认
                    if (ed.RoomOf(s) != ed.RoomOf(it))
                    {
                        // 跨房间的：不把线拉过去，只在选中的这一头画一小段，旁边的文字说连到哪个房间（ARC-R130）
                        var me = it.Id == selected ? at : new Vector3(s.Pos.X, s.CentreY, s.Pos.Z);
                        EditLine(me + wireOff, me + wireOff + Vector3.up * 1.5f, 0.08f, LinkColor(linkNo[src]));
                        continue;
                    }
                    EditWire(new Vector3(s.Pos.X, s.CentreY, s.Pos.Z) + wireOff, at + wireOff, 0.08f, LinkColor(linkNo[src]));
                }
            }
            if (wiring >= 0)
            {
                var s = ed.Find(wiring);
                if (s != null) EditWire(new Vector3(s.Pos.X, s.CentreY, s.Pos.Z) + wireOff, wireTo + wireOff, 0.1f, EditColors[(int)s.Kind] * pulse);
            }
        }

        /// <summary>
        /// 沿第 k 件机关坐标系里从 a 到 b 的一段（取其中 from 到 to 的部分），画一串方块连起来：关卡坐标里是一整根；球面房间里分成小段沿着弧（ARC-R169）。
        /// size：x 是长度方向的倍数（1 就是正好连上），y、z 是粗细。
        /// </summary>
        void DrawAlong(StarStaker.Sim.Terrain t, int k, Vec3 a, Vec3 b, float from, float to, Vector3 size, Color c)
        {
            mechFrame = Matrix4x4.identity;
            int n = t.ViewCurved(k) ? Mathf.Clamp(Mathf.CeilToInt((b - a).Len / 1.5f), 2, 24) : 1;
            for (int i = 0; i < n; i++)
            {
                float f0 = Mathf.Lerp(from, to, i / (float)n), f1 = Mathf.Lerp(from, to, (i + 1) / (float)n);
                Vec3 q0 = t.ViewToLevel(k, a + (b - a) * f0), q1 = t.ViewToLevel(k, a + (b - a) * f1);
                Vector3 p0 = new Vector3(q0.X, q0.Y, q0.Z), p1 = new Vector3(q1.X, q1.Y, q1.Z), d = p1 - p0; float l = d.magnitude;
                if (l < 0.001f) continue;
                DrawLevel(box, lit, Matrix4x4.TRS((p0 + p1) * 0.5f, Quaternion.FromToRotation(Vector3.right, d / l), new Vector3(l * size.x, size.y, size.z)), c);
            }
        }


        public void DrawMovers(SolidMover[] movers)
        {
            // 球面上的会动的方块体（ARC-R166）：按此刻的位置建弯的网（与不动的弯方块同一个 AddBentBox）。
            // 每组一张网，只在这一组走动了（走到的几分之几变了）、或者地形重建过时重建；停着的、不动的水原样再画（2026-12-13 用户要的省法）
            if (terrain != null && terrain.HasCurvedMovers)
            {
                int n = terrain.CurvedMoverCount;
                while (moverMesh.Count < n) { moverMesh.Add(null); moverMeshU.Add(float.NaN); }
                if (moverMeshVersion != terrain.CurvedVersion) { moverMeshVersion = terrain.CurvedVersion; for (int c = 0; c < n; c++) moverMeshU[c] = float.NaN; }
                for (int c = 0; c < n; c++)
                {
                    int r; bool water; float u; int[] slots;
                    terrain.CurvedMoverInfo(c, out r, out water, out u, out slots);
                    var shape = terrain.ShapeOf(r);
                    if (!shape.Sphere || OtherRoom(r)) continue;
                    if (moverMesh[c] == null || moverMeshU[c] != u)
                    {
                        var boxes = terrain.BoxesIn(r);
                        Vector3 centre = U3(terrain.Rooms.World(r, new Vec2(0f, 0f), 0f) - shape.World(new Vec2(0f, 0f), 0f));
                        scratchV.Clear(); scratchN.Clear(); scratchI.Clear();   // 每帧重用同一份表，不新建（免得手机上回收垃圾时卡一下）
                        foreach (int slot in slots) AddBentBox(scratchV, scratchN, scratchI, boxes[slot], shape, centre);
                        moverMesh[c] = ToMesh(moverMesh[c], scratchV, scratchN, scratchI);
                        moverMeshU[c] = u;
                    }
                    DrawRaw(moverMesh[c], lit, Matrix4x4.identity, water ? WaterColour() : MoverColour);
                }
            }
            // 平的地方：同一种颜色的方块一次画完（instancing）；画面不支持时一块一块画
            instNormal.Clear(); instWater.Clear();
            for (int m = 0; m < movers.Length; m++)
            {
                var g = movers[m].Group;
                var pose = Matrix4x4.TRS(new Vector3(g.Pose.Pos.X, g.Pose.Pos.Y, g.Pose.Pos.Z), Quaternion.Euler(0f, g.Pose.YawDeg, 0f), Vector3.one);
                for (int i = 0; i < g.Local.Items.Length; i++)
                {
                    var s = g.Local.Items[i];
                    var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                    (movers[m].Water ? instWater : instNormal).Add(mechFrame * pose * Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)));
                }
            }
            DrawMany(box, instNormal, MoverColour);
            DrawMany(box, instWater, WaterColour());
        }

        readonly List<Mesh> moverMesh = new List<Mesh>();
        readonly List<float> moverMeshU = new List<float>();
        int moverMeshVersion = -1;
        readonly List<Vector3> scratchV = new List<Vector3>(), scratchN = new List<Vector3>();
        readonly List<int> scratchI = new List<int>();
        readonly List<Matrix4x4> instNormal = new List<Matrix4x4>(), instWater = new List<Matrix4x4>();
        Matrix4x4[] instBuf = new Matrix4x4[0];
        static readonly Color MoverColour = new Color(0.40f, 0.62f, 0.85f);
        static Color WaterColour() { return new Color(0.15f, 0.45f, 0.8f) * (0.9f + 0.1f * Mathf.Sin(Time.unscaledTime * 2f)); }

        // 攒起来一次画的小方块（同一张 box 网）：按颜色分堆，FlushBatches 时每堆一次（instancing）。横版、平地、球面上都一样
        readonly List<Color> batchColour = new List<Color>();
        readonly List<List<Matrix4x4>> batchList = new List<List<Matrix4x4>>();
        int batchUsed;

        /// <summary>和 DrawLevel 一样（套上机关的“立着”），只是先攒起来。</summary>
        void Batch(Matrix4x4 trs, Color c)
        {
            int at = -1;
            for (int b = 0; b < batchUsed; b++) if (batchColour[b] == c) { at = b; break; }
            if (at < 0)
            {
                at = batchUsed++;
                if (at == batchList.Count) { batchList.Add(new List<Matrix4x4>()); batchColour.Add(c); }
                batchColour[at] = c; batchList[at].Clear();
            }
            batchList[at].Add(mechFrame * trs);
        }

        void FlushBatches()
        {
            for (int b = 0; b < batchUsed; b++) DrawMany(box, batchList[b], batchColour[b]);
            batchUsed = 0;
        }

        /// <summary>同一张网、同一种颜色的一堆：支持 instancing 时每 1023 个一次画完，不支持时一个一个画。</summary>
        void DrawMany(Mesh m, List<Matrix4x4> list, Color c)
        {
            if (list.Count == 0 || m == null || lit == null) return;
            if (!SystemInfo.supportsInstancing || !lit.enableInstancing) { foreach (var trs in list) DrawRaw(m, lit, trs, c); return; }
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            for (int at = 0; at < list.Count; at += 1023)
            {
                int k = Mathf.Min(1023, list.Count - at);
                if (instBuf.Length < k) instBuf = new Matrix4x4[1023];
                list.CopyTo(at, instBuf, 0, k);
                Graphics.DrawMeshInstanced(m, 0, lit, instBuf, k, mpb, ShadowCastingMode.Off, false);
            }
        }

        /// <summary>每一帧由宿主写入：相机的朝向（头顶的条正对着它），和看的人自己的阵营（分己方、敌方的颜色；观战时是 -1）。</summary>
        public Quaternion BarFacing = Quaternion.identity;
        public int ViewerFaction = -1;
        static readonly Color BarFriendly = new Color(0.35f, 0.85f, 0.4f), BarHostile = new Color(0.92f, 0.3f, 0.3f), BarBack = new Color(0.1f, 0.1f, 0.1f);

        /// <summary>
        /// 头顶的护盾条（UI-03、UI-04，用户 2026-12-11 21:37）：己方绿色、敌方红色；永远正对相机（一块跟着相机转的薄片，不是固定朝向的方块）。
        /// 玩家、机器人、怪物、运输船共用这一个画法。at 是条的中心，width 是满条的宽度（米）。
        /// </summary>
        void DrawBar(Vector3 at, float width, float v01, int faction)
        {
            float w = Mathf.Max(0.02f, width * Mathf.Clamp01(v01));
            Draw(box, unlit, Matrix4x4.TRS(at, BarFacing, new Vector3(width, 0.10f, 0.01f)), BarBack);
            // 填充靠左对齐，比底板朝相机近一点
            Vector3 fill = at + BarFacing * new Vector3(-(width - w) * 0.5f, 0f, -0.02f);
            Draw(box, unlit, Matrix4x4.TRS(fill, BarFacing, new Vector3(w, 0.13f, 0.01f)), faction == ViewerFaction ? BarFriendly : BarHostile);
        }

        /// <summary>
        /// 机器人与怪物的占位画法（等美术定稿）：一个带朝向的方块加护盾条。机器人用阵营色（偏灰），远程的比近战的高；怪物用紫色。
        /// </summary>
        public void DrawUnit(Vector3 p, float facing, EntityKind kind, int faction, int unit, float shield01, float radius)
        {
            bool ship = unit == MatchRuleSet.UnitShip;          // 运输船（战术小队，SQD-03）：用阵营色，画得高一些。占位，等美术
            bool monster = kind == EntityKind.Monster && !ship;
            Color body = monster ? new Color(0.62f, 0.30f, 0.78f) : Color.Lerp(FactionColor(faction), new Color(0.5f, 0.5f, 0.5f), 0.35f);
            float d = radius * 2f, h = ship ? 3f : monster ? 1.2f : unit == MatchRuleSet.UnitRobotRanged ? 1.6f : 1.3f;
            float wide = d; // 身体的横向宽度（飞行怪物是扁的）
            // PvE 的土著与能源动物：各有一个占位的形状与颜色，一眼分得出（等美术定稿）
            if (unit == MatchRuleSet.UnitNativeFlyer) { body = new Color(0.45f, 0.75f, 0.95f); h = 0.5f; wide = d * 1.6f; }
            else if (unit == MatchRuleSet.UnitNativeShooter) { body = new Color(0.85f, 0.45f, 0.75f); h = 1.7f; d *= 0.7f; wide = d; }
            else if (unit == MatchRuleSet.UnitNativeElite) { body = new Color(0.95f, 0.75f, 0.2f); h = 3.2f; }
            else if (unit == MatchRuleSet.UnitNativeBoss) { body = new Color(0.75f, 0.18f, 0.18f); h = 9f; d = radius * 1.2f; wide = d; }
            else if (unit == MatchRuleSet.UnitAnimalLow) { body = new Color(0.3f, 0.85f, 0.55f); h = 0.9f; }
            else if (unit == MatchRuleSet.UnitAnimalHigh) { body = new Color(1f, 0.85f, 0.3f); h = 1.2f; }
            float yaw = -facing * Mathf.Rad2Deg;
            Draw(box, lit, Trs(p + Vector3.up * (h * 0.5f), yaw, new Vector3(d, h, wide)), body);
            // 朝向：正面伸出的一小块
            Draw(box, lit, Trs(p + Vector3.up * (h * 0.7f), yaw, Vector3.one) * Matrix4x4.TRS(new Vector3(radius, 0, 0), Quaternion.identity, new Vector3(d * 0.5f, 0.18f, 0.18f)), new Color(0.14f, 0.15f, 0.18f));
            DrawBar(p + Vector3.up * (h + 0.35f), 1.0f, shield01, faction);
        }

        /// <summary>
        /// 蓝图搭的载具（ARC-R229）：按零件一块一块画（零件的位置相对车底中心，+x 朝车头），跟着车头转。颜色按零件的种类，占位（美术以后再说，R238）。
        /// 贴地在干活的移动组件让它动起来（ARC-R232“至少从外部能看到这个贴地组件在动”）放在 V1d。shield01 小于 0 时不画血条。
        /// </summary>
        public void DrawVehicle(Vector3 p, float facing, Blueprint bp, int faction, float shield01) { DrawVehicle(p, facing, bp, faction, shield01, null, 0f, 0f); }

        /// <summary>
        /// 同上；working 不为 null 时，在干活的移动组件动起来（ARC-R232“至少从外部能看到这个贴地组件在动”，ARC-R289；占位画法）：
        /// 轮子按走过的路程 travel 绕轴转（多画一根深色的辐条看得出转）、步足一条一条地抬起放下、履带上一块深色的履齿往后走、浮空器一明一暗。time 是秒。
        /// </summary>
        public void DrawVehicle(Vector3 p, float facing, Blueprint bp, int faction, float shield01, bool[] working, float travel, float time)
        {
            var at = Matrix4x4.TRS(p, Quaternion.Euler(0f, -facing * Mathf.Rad2Deg, 0f), Vector3.one);
            float top = 0f;
            for (int i = 0; i < bp.Parts.Length; i++)
            {
                var part = bp.Parts[i];
                var c = VehiclePartCol[Mathf.Clamp((int)part.Vehicle, 0, VehiclePartCol.Length - 1)];
                if (part.Vehicle == VehicleKind.Body) c = Color.Lerp(c, FactionColor(faction), 0.3f);
                bool on = working != null && i < working.Length && working[i];
                var m = at * PartMatrix(part);
                if (on && part.Vehicle == VehicleKind.Leg) m = Matrix4x4.Translate(Vector3.up * (0.25f * Mathf.Max(0f, Mathf.Sin(travel * 2.5f + i * Mathf.PI)))) * m;   // 两两交替地抬起
                if (on && part.Vehicle == VehicleKind.Hover) c = Color.Lerp(c, Color.white, 0.35f * (0.5f + 0.5f * Mathf.Sin(time * 8f + i)));
                if (on && part.Vehicle == VehicleKind.Wheel)
                {
                    var spin = Matrix4x4.Rotate(Quaternion.Euler(0f, 0f, -travel / Mathf.Max(0.05f, part.Half.Y) * Mathf.Rad2Deg));
                    Draw(box, lit, m * spin, c);
                    Draw(box, lit, m * spin * Matrix4x4.Scale(new Vector3(1.02f, 0.18f, 1.04f)), new Color(0.45f, 0.45f, 0.45f));
                    top = Mathf.Max(top, part.Pos.Y + VehicleEditor.Extent(part, new Vec3(0f, 1f, 0f)));
                    continue;
                }
                Draw(box, lit, m, c);
                if (on && part.Vehicle == VehicleKind.Track)
                {
                    float u = 0.5f - Mathf.Repeat(travel / Mathf.Max(0.1f, 2f * part.Half.X), 1f);   // 上面那一截往后走
                    Draw(box, lit, m * Matrix4x4.Translate(new Vector3(u, 0.5f, 0f)) * Matrix4x4.Scale(new Vector3(0.08f, 0.12f, 1.04f)), new Color(0.45f, 0.42f, 0.38f));
                }
                top = Mathf.Max(top, part.Pos.Y + VehicleEditor.Extent(part, new Vec3(0f, 1f, 0f)));
            }
            if (shield01 >= 0f) DrawBar(p + Vector3.up * (top + 0.4f), 1.2f, shield01, faction);
        }

        /// <summary>一个零件在车自己的坐标里的摆放（位置、三轴转过的朝向、大小）：朝向与模拟定型用的是同一个 Solid.Turned，画出来和撞上去的是同一个形状。</summary>
        static Matrix4x4 PartMatrix(BlueprintPart part)
        {
            var s = Solid.Turned(part.Pos, part.Half, part.Yaw, part.Pitch, part.Roll);
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(s.AxisX.X, s.AxisX.Y, s.AxisX.Z, 0f) * (2f * part.Half.X));
            m.SetColumn(1, new Vector4(s.AxisY.X, s.AxisY.Y, s.AxisY.Z, 0f) * (2f * part.Half.Y));
            m.SetColumn(2, new Vector4(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z, 0f) * (2f * part.Half.Z));
            m.SetColumn(3, new Vector4(part.Pos.X, part.Pos.Y, part.Pos.Z, 1f));
            return m;
        }

        /// <summary>
        /// 正在组装的载具（ARC-R258“给一个组装动画，10秒后可以使用”）：零件一个一个从上面落下来装上（按蓝图里的先后），没装上的画成半透明的虚影；
        /// 下面一圈转着的光点，表示还在组装。t 是组装到几成（0 到 1），time 是秒（转圈用）。占位画法。
        /// </summary>
        public void DrawVehicleAssembling(Vector3 p, float facing, Blueprint bp, int faction, float t, float time)
        {
            var at = Matrix4x4.TRS(p, Quaternion.Euler(0f, -facing * Mathf.Rad2Deg, 0f), Vector3.one);
            int n = bp.Parts.Length;
            for (int k = 0; k < n; k++)
            {
                var part = bp.Parts[k];
                var c = VehiclePartCol[Mathf.Clamp((int)part.Vehicle, 0, VehiclePartCol.Length - 1)];
                if (part.Vehicle == VehicleKind.Body) c = Color.Lerp(c, FactionColor(faction), 0.3f);
                // 第 k 件在 [k/n, (k+1)/n] 这段时间里（压到前 85%，最后一段整辆亮一下）从 5 米高落到位
                float s0 = 0.85f * k / n, s1 = 0.85f * (k + 1) / n, f = Mathf.Clamp01((t - s0) / Mathf.Max(1e-4f, s1 - s0));
                if (f <= 0f) { float keep = Alpha; Alpha = 0.18f; Draw(box, lit, at * PartMatrix(part), c); Alpha = keep; continue; }
                float drop = (1f - f) * (1f - f) * 5f;
                Draw(box, lit, Matrix4x4.Translate(Vector3.up * drop) * at * PartMatrix(part), f < 1f ? Color.Lerp(Color.white, c, f) : c);
            }
            for (int k = 0; k < 8; k++)
            {
                float a = time * 3f + k * Mathf.PI / 4f;
                Draw(box, unlit, Matrix4x4.TRS(p + new Vector3(Mathf.Cos(a) * 2.2f, 0.15f, Mathf.Sin(a) * 2.2f), Quaternion.identity, Vector3.one * 0.18f), new Color(1f, 0.85f, 0.3f));
            }
        }

        /// <summary>
        /// 载具编辑器（V1c）：地面一块板加格子线、每个零件（选中的亮一点）、拿在手上的那一件会落在哪（半透明；ok 为假时是红的：放不下）。占位画法。
        /// </summary>
        /// <param name="plotHalf">堡垒模式（ARC-R299）：堡垒地块的半边长，地上画出地块的边；0 是载具（地上画车头朝向的箭头）。</param>
        public void DrawVehicleEditor(System.Collections.Generic.List<BlueprintPart> parts, int selected, bool hasGhost, BlueprintPart ghost, float plotHalf = 0f)
        {
            int g = plotHalf > 0f ? Mathf.CeilToInt(plotHalf) + 4 : 12;
            DrawRaw(box, lit, Matrix4x4.TRS(new Vector3(0f, -0.05f, 0f), Quaternion.identity, new Vector3(g * 2f, 0.1f, g * 2f)), new Color(0.32f, 0.34f, 0.36f));
            int step = plotHalf > 0f ? 2 : 1;
            for (int k = -g; k <= g; k += step)
            {
                Color line = k % 4 == 0 ? new Color(0.45f, 0.47f, 0.5f) : new Color(0.38f, 0.4f, 0.42f);
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(k, 0.002f, 0f), Quaternion.identity, new Vector3(0.02f, 0.004f, g * 2f)), line);
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.002f, k), Quaternion.identity, new Vector3(g * 2f, 0.004f, 0.02f)), line);
            }
            if (plotHalf > 0f)
            {
                // 堡垒的地块：零件都要在这个方框里（FortSpec）；中间一个小方块是堡垒的中心
                Color edge = new Color(0.95f, 0.8f, 0.3f);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(sgn * plotHalf, 0.01f, 0f), Quaternion.identity, new Vector3(0.2f, 0.01f, plotHalf * 2f)), edge);
                    DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.01f, sgn * plotHalf), Quaternion.identity, new Vector3(plotHalf * 2f, 0.01f, 0.2f)), edge);
                }
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(0f, 0.01f, 0f), Quaternion.identity, new Vector3(0.6f, 0.01f, 0.6f)), edge);
            }
            else
            {
                // 车头朝 +x（开起来的时候朝前的那一边）：地上一个箭头
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(9f, 0.01f, 0f), Quaternion.identity, new Vector3(3f, 0.01f, 0.25f)), new Color(0.95f, 0.8f, 0.3f));
                DrawRaw(box, unlit, Matrix4x4.TRS(new Vector3(10.3f, 0.01f, 0f), Quaternion.Euler(0f, 45f, 0f), new Vector3(0.8f, 0.01f, 0.8f)), new Color(0.95f, 0.8f, 0.3f));
            }
            for (int i = 0; i < parts.Count; i++)
            {
                var c = PartColor(parts[i]);
                if (i == selected) c = Color.Lerp(c, new Color(1f, 0.95f, 0.5f), 0.55f);
                DrawRaw(box, lit, PartMatrix(parts[i]), c);
            }
            if (hasGhost)
            {
                float keep = Alpha; Alpha = 0.45f;
                DrawRaw(box, lit, PartMatrix(ghost), PartColor(ghost));
                Alpha = keep;
            }
        }

        /// <summary>
        /// 一跃入舱的人（ARC-R241，夸张搞笑）：一个身体加一个头，绕横轴翻跟头（spin 度），squash 小于 1 时被压扁、横向变胖。占位画法。
        /// </summary>
        public void DrawLeaper(Vector3 p, float yawDeg, float spinDeg, float squash, int faction)
        {
            var at = Matrix4x4.TRS(p + Vector3.up * 0.8f, Quaternion.Euler(0f, yawDeg, 0f) * Quaternion.Euler(spinDeg, 0f, 0f), new Vector3(1f / Mathf.Sqrt(squash), squash, 1f / Mathf.Sqrt(squash)));
            Draw(box, lit, at * Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.6f, 1.1f, 0.45f)), FactionColor(faction));
            Draw(box, lit, at * Matrix4x4.TRS(new Vector3(0f, 0.8f, 0f), Quaternion.identity, new Vector3(0.45f, 0.45f, 0.45f)), new Color(0.95f, 0.85f, 0.7f));
            // 张开的四肢：两只手两条腿，伸得老长
            for (int side = -1; side <= 1; side += 2)
            {
                Draw(box, lit, at * Matrix4x4.TRS(new Vector3(side * 0.55f, 0.35f, 0f), Quaternion.Euler(0f, 0f, side * 50f), new Vector3(0.18f, 0.8f, 0.18f)), FactionColor(faction));
                Draw(box, lit, at * Matrix4x4.TRS(new Vector3(side * 0.25f, -0.8f, 0f), Quaternion.Euler(0f, 0f, side * 25f), new Vector3(0.2f, 0.8f, 0.2f)), new Color(0.2f, 0.2f, 0.24f));
            }
        }

        /// <summary>降落伞（ARC-R245）：头顶上一块扁的伞面加四根伞绳。占位画法。</summary>
        public void DrawChute(Vector3 p, int faction)
        {
            Vector3 top = p + Vector3.up * 4f;
            Draw(box, lit, Matrix4x4.TRS(top, Quaternion.identity, new Vector3(3.2f, 0.35f, 3.2f)), Color.Lerp(FactionColor(faction), Color.white, 0.45f));
            for (int k = 0; k < 4; k++)
            {
                Vector3 corner = top + new Vector3((k & 1) == 0 ? -1.4f : 1.4f, -0.2f, (k & 2) == 0 ? -1.4f : 1.4f), hand = p + Vector3.up * 1.6f;
                Draw(box, unlit, Matrix4x4.TRS((corner + hand) * 0.5f, Quaternion.LookRotation(corner - hand), new Vector3(0.04f, 0.04f, (corner - hand).magnitude)), new Color(0.15f, 0.15f, 0.15f));
            }
        }

        // 占位颜色，按 VehicleKind：车身、驾驶座、轮子、步足、履带、浮空器、转动关节、伸缩
        /// <summary>零件的占位颜色（编辑器与对局里的堡垒同一份）：外墙蓝灰、能源设施黄、车间橙、没有功能的设施灰；载具零件、堡垒上的攻击组件和机构按种类。</summary>
        static Color PartColor(BlueprintPart p)
        {
            if (p.Class == PartClass.Wall) return new Color(0.55f, 0.62f, 0.68f);
            if (p.Class == PartClass.Door) return new Color(0.45f, 0.35f, 0.25f);   // 门：深一点的木色（占位）
            if (p.Class == PartClass.Facility) return p.Kind == FacilityKind.Energy ? new Color(0.85f, 0.75f, 0.30f) : p.Kind == FacilityKind.Workshop ? new Color(0.80f, 0.52f, 0.28f) : new Color(0.60f, 0.60f, 0.60f);
            return VehiclePartCol[Mathf.Clamp((int)p.Vehicle, 0, VehiclePartCol.Length - 1)];
        }

        static readonly Color[] VehiclePartCol = { new Color(0.55f, 0.56f, 0.6f), new Color(0.3f, 0.45f, 0.75f), new Color(0.12f, 0.12f, 0.13f), new Color(0.4f, 0.36f, 0.3f), new Color(0.2f, 0.2f, 0.18f), new Color(0.35f, 0.8f, 0.9f), new Color(0.95f, 0.55f, 0.15f), new Color(0.9f, 0.75f, 0.2f), new Color(0.22f, 0.24f, 0.28f), new Color(0.85f, 0.25f, 0.65f), new Color(0.82f, 0.82f, 0.85f), new Color(0.55f, 0.45f, 0.3f), new Color(0.85f, 0.2f, 0.15f), new Color(0.75f, 0.9f, 0.95f) };   // 火炮、激光炮、锯齿、铁笼、火箭、风扇（占位）

        /// <summary>
        /// 带部位的单位（首领）：每个部位在它的位置上画一个方块（位置的算法与命中判定是同一个函数 HitGeometry.PartCentre）。
        /// 完好是浅色，已破坏是橙色并缩小，已断裂的不画。stage 为 null（还没收到对局状态）时都按完好画。
        /// </summary>
        public void DrawParts(Vector3 p, float facing, PartDef[] parts, byte[] stage)
        {
            float yaw = -facing * Mathf.Rad2Deg;
            for (int k = 0; k < parts.Length; k++)
            {
                int st = stage != null && k < stage.Length ? stage[k] : PartState.Intact;
                Vec2 c; float cy;
                HitGeometry.PartCentre(parts[k], new Vec2(p.x, p.z), p.y, facing, out c, out cy);
                if (st == PartState.Severed)
                {
                    // 断裂（PVE-44）：只断掉一小截（PartDef.SeverLength），剩下的照画但短一截，朝外的一端画一块暗红的断口。占位画法
                    float keep = parts[k].Radius * 1.1f * (1f - parts[k].SeverLength);
                    Vector3 at = new Vector3(c.X, cy, c.Z), outward = new Vector3(c.X - p.x, 0f, c.Z - p.z).normalized;
                    Draw(box, lit, Trs(at - outward * (parts[k].Radius * parts[k].SeverLength * 0.5f), yaw, new Vector3(keep, keep, keep)), new Color(0.7f, 0.4f, 0.15f));
                    Draw(box, lit, Trs(at + outward * (keep * 0.5f - parts[k].Radius * parts[k].SeverLength * 0.5f), yaw, new Vector3(keep * 0.6f, keep * 0.6f, keep * 0.6f)), new Color(0.6f, 0.05f, 0.05f));
                    continue;
                }
                float size = parts[k].Radius * (st == PartState.Broken ? 1.1f : 1.5f);
                Draw(box, lit, Trs(new Vector3(c.X, cy, c.Z), yaw, new Vector3(size, size, size)), st == PartState.Broken ? new Color(1f, 0.55f, 0.15f) : new Color(0.9f, 0.82f, 0.7f));
            }
        }

        /// <summary>
        /// 堡垒的围墙（ARC-R40、R41）：每一栋外墙按它定型出来的方块体画（与挡人的是同一份数据）。
        /// 破损分四个阶段，由剩余耐久决定（BuildingHealth.Stage）：完好是墙的颜色；75%、50%、25% 以下逐级变深变红，表示露出了更多内部；
        /// 被摧毁的画成贴在地上的一层深色废墟，不挡路。**占位画法**：真正的“露出内部世界的贴图”“地基废墟”需要美术定。
        /// </summary>
        /// <param name="arm01">每栋上的攻击组件展开了几成（ARC-R300）；null（闲逛、没有对局）当作收着。收着的画成沉进它下面的墙里（占位画法，没有展开的动画）。</param>
        public void DrawFort(StarStaker.Sim.Terrain t, float[] wall01, float[] arm01 = null)
        {
            if (wall01 == null || t.Fort == null) return;
            var baked = t.Fort;
            for (int i = 0; i < baked.Solids.Items.Length; i++)
            {
                int w = baked.UnitOfSolid[i];
                if (w >= wall01.Length) continue;
                var s = baked.Solids.Items[i];
                var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                int stage = BuildingHealth.Stage(wall01[w]);
                bool arm = baked.Parts != null && i < baked.Parts.Length && Bake.IsAttachment(baked.Parts[i]);   // 攻击组件、门和机关：那一栋被毁时一起没了
                bool deploys = arm && VehicleSpec.IsArm(baked.Parts[i].Vehicle);   // 只有攻击组件收起、展开（ARC-R300）；门和机关对局里收着不动（R296）
                if (arm && stage == 4) continue;   // 墙上的攻击组件（ARC-R298）跟着那一栋一起没了，不留废墟
                if (stage == 4)
                {
                    // 废墟：同样的占地，高 0.2 米
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, t.FortBase + 0.1f, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, 0.2f, s.Half.Z * 2f)), new Color(0.22f, 0.20f, 0.19f));
                    continue;
                }
                // 占位的颜色（PartColor，与编辑器同一份）；受损越重越偏红
                Color whole = baked.Parts != null && i < baked.Parts.Length ? PartColor(baked.Parts[i]) : new Color(0.55f, 0.62f, 0.68f);
                Color col = Color.Lerp(whole, new Color(0.70f, 0.28f, 0.22f), stage / 3f);
                float sink = 0f;
                // 开着的门（ARC-R305）：沉进地里（占位画法，没有开门的动画）
                if (baked.Parts != null && i < baked.Parts.Length && baked.Parts[i].Class == PartClass.Door)
                {
                    int dk = System.Array.IndexOf(t.FortDoorPart, i);
                    if (dk >= 0 && t.FortDoorIsOpen(dk)) sink = s.Max.Y - s.Min.Y - 0.15f;
                }
                if (deploys) { float d = arm01 != null && w < arm01.Length ? Mathf.Clamp01(arm01[w]) : 0f; sink = (1f - d) * (s.Max.Y - s.Min.Y + 0.05f); }
                Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y - sink, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), col);
            }
        }

        public void DrawProjectile(Vector3 p, float angle, bool mine)
        {
            Draw(box, unlit, Trs(p, -angle * Mathf.Rad2Deg, new Vector3(1.1f, 0.10f, 0.10f)), mine ? new Color(1f, 0.95f, 0.5f) : new Color(1f, 0.55f, 0.2f));
        }

        /// <summary>激光束：从 a 到 b 的一根细条。</summary>
        /// <summary>前摇或蓄力提示：身体外面一圈橙色的光。</summary>
        public void DrawWindup(Vector3 p, float radius)
        {
            float d = radius * 2f;
            Draw(cyl, fx, Trs(p + Vector3.up * 1.0f, 0, new Vector3(d * 1.5f, 1.9f, d * 1.5f)), new Color(1f, 0.55f, 0.1f, 0.35f));
        }

        /// <summary>硬直提示：头顶三颗绕圈的黄色小块。</summary>
        public void DrawStun(Vector3 p, float clockMs)
        {
            for (int k = 0; k < 3; k++)
            {
                float an = clockMs * 0.008f + k * 2.094f;
                Draw(box, unlit, Trs(p + Vector3.up * 2.55f + new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)) * 0.4f, an * Mathf.Rad2Deg, new Vector3(0.16f, 0.16f, 0.16f)), new Color(1f, 0.85f, 0.2f));
            }
        }

        public void DrawBeam(Vector3 a, Vector3 b, Color c, float width)
        {
            a = ToWorld(a); b = ToWorld(b); // 真实空间里是一条直线
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.05f) return;
            DrawRaw(box, unlit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.LookRotation(d / len), new Vector3(width, width, len)), c);
        }

        /// <summary>爆炸：半透明的圆柱，直径由调用者按时间放大。</summary>
        public void DrawBlast(Vector3 p, float radius, Color c)
        {
            Draw(cyl, fx, Trs(p, 0, new Vector3(radius * 2f, 0.5f, radius * 2f)), c);
        }

        /// <summary>自己或友军被掩体挡住时的提示（ARN-31）：被挡住的部分显示成半透明的阵营色轮廓。</summary>
        public void DrawOccluded(Vector3 p, int faction, float radius)
        {
            if (occluded == null) return;
            Color c = FactionColor(faction); c = Color.Lerp(c, Color.white, 0.35f); c.a = 0.55f;
            float d = radius * 2f * 1.12f;
            Draw(cyl, occluded, Trs(p + Vector3.up * 0.9f, 0, new Vector3(d, 1.9f, d)), c);
        }

        /// <summary>
        /// 建筑的入口（ARC-R210，占位的方块，黏土美术以后做）：p 在墙脚、贴着墙面，outward 是朝外的方向。
        /// 裂缝（WallPanel）：墙上一道竖着的黑缝；炸弹按钮（Blast）：一根矮柱子顶着一个红按钮；暗门（HiddenDoor）：墙上一块颜色稍浅的门板。
        /// </summary>
        /// <summary>
        /// 驾驶舱（ARC-R234、R238：开车时从驾驶舱朝外看，看得到窗框；先做一个所有载具共用的，不要仪表盘）。
        /// 跟着镜头摆在镜头前面一米左右：下面一条台面，两边两根往里斜的窗柱，上面一根顶梁。造型、颜色都是占位（美术以后再说，R238）。
        /// 宽度按画面的宽高比放，窗柱总在画面两边。
        /// </summary>
        public void DrawCockpit(Camera cam)
        {
            if (cam == null || box == null) return;
            float halfH = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), halfW = halfH * cam.aspect;   // 一米远处画面的一半高、一半宽
            Matrix4x4 eye = cam.transform.localToWorldMatrix;
            Color frame = CockpitFrameCol, dash = CockpitDashCol;
            float keepAlpha = Alpha; Alpha = 1f;
            // 台面：盖住画面下面约五分之一，朝外微微往下斜
            DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(0f, -halfH * 0.86f, 1.05f), Quaternion.Euler(-8f, 0f, 0f), new Vector3(halfW * 2.4f, halfH * 0.42f, 0.7f)), dash);
            // 两根窗柱：从台面两端往上、往里斜
            for (int side = -1; side <= 1; side += 2)
                DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(side * halfW * 0.86f, 0f, 1f), Quaternion.Euler(0f, 0f, side * 14f), new Vector3(halfW * 0.11f, halfH * 2.3f, 0.1f)), frame);
            // 顶梁
            DrawRaw(box, lit, eye * Matrix4x4.TRS(new Vector3(0f, halfH * 0.9f, 1f), Quaternion.identity, new Vector3(halfW * 2.4f, halfH * 0.24f, 0.25f)), frame);
            Alpha = keepAlpha;
        }

        static readonly Color CockpitFrameCol = new Color(0.17f, 0.18f, 0.2f), CockpitDashCol = new Color(0.24f, 0.24f, 0.26f);   // 占位颜色

        public void DrawEntrance(Vector3 p, Vector3 outward, InnerEntry kind)
        {
            float yaw = Mathf.Atan2(outward.x, outward.z) * Mathf.Rad2Deg;
            var rot = Quaternion.Euler(0f, yaw, 0f);
            switch (kind)
            {
                case InnerEntry.WallPanel:
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f, rot * Quaternion.Euler(0f, 0f, 8f), new Vector3(0.25f, 2.2f, 0.12f)), new Color(0.08f, 0.07f, 0.07f));
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.9f + rot * Vector3.right * 0.12f, rot * Quaternion.Euler(0f, 0f, -25f), new Vector3(0.12f, 0.7f, 0.12f)), new Color(0.08f, 0.07f, 0.07f));
                    break;
                case InnerEntry.Blast:
                    Draw(box, lit, Matrix4x4.TRS(p + outward * 0.5f + Vector3.up * 0.5f, rot, new Vector3(0.3f, 1f, 0.3f)), new Color(0.3f, 0.3f, 0.33f));
                    Draw(cyl, lit, Matrix4x4.TRS(p + outward * 0.5f + Vector3.up * 1.05f, rot, new Vector3(0.36f, 0.1f, 0.36f)), new Color(0.9f, 0.15f, 0.12f));
                    break;
                default:
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f, rot, new Vector3(1.2f, 2.2f, 0.1f)), Color.Lerp(WallCol, Color.white, 0.25f));
                    Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f + rot * Vector3.right * 0.45f + outward * 0.06f, rot, new Vector3(0.08f, 0.08f, 0.06f)), new Color(0.25f, 0.22f, 0.18f));
                    break;
            }
        }

        public void DrawMarker(Vector3 p, Color c, float size)
        {
            Draw(disc, unlit, Trs(p + Vector3.up * 0.06f, 0, new Vector3(size, 1, size)), c);
        }

        /// <summary>建筑头上的维修标志（ARC-R328，占位画法：一个慢慢转的绿色加号；美术以后再定）。</summary>
        public void DrawRepairSign(Vector3 p)
        {
            var rot = Quaternion.Euler(0f, Time.time * 90f, 0f);
            var c = new Color(0.35f, 0.95f, 0.45f);
            Draw(box, unlit, Matrix4x4.TRS(p, rot, new Vector3(1.6f, 0.45f, 0.2f)), c);
            Draw(box, unlit, Matrix4x4.TRS(p, rot, new Vector3(0.45f, 1.6f, 0.2f)), c);
        }
    }
}
