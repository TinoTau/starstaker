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
        Material lit, unlit, fx, occluded;
        /// <summary>场地形状。画东西时传进来的坐标一律是“地面坐标 + 高度”（x 沿地面，y 高度，z 沿地面），这里换算到真实空间；平面场地两者相同。</summary>
        public ArenaShape Shape = ArenaShape.Flat;

        public Vector3 ToWorld(Vector3 chart)
        {
            if (!Shape.Shell) return chart;
            float wx, wy, wz;
            Shape.ToWorld(new Vec2(chart.x, chart.z), chart.y, out wx, out wy, out wz);
            return new Vector3(wx, wy, wz);
        }

        static Vector3 U3(V3 v) { return new Vector3(v.X, v.Y, v.Z); }

        /// <summary>某处的朝向：本地 X、Z 在地面内，本地 Y 是“上”（壳体里朝向中心）。chart 是“地面坐标 + 高度”。</summary>
        public Quaternion FrameRot(Vector3 chart)
        {
            if (!Shape.Shell) return Quaternion.identity;
            V3 eu, up, ev;
            Shape.Frame(new Vec2(chart.x, chart.z), out eu, out up, out ev);
            return Quaternion.LookRotation(U3(ev), U3(up));
        }

        public Vector3 ToChart(Vector3 world)
        {
            if (!Shape.Shell) return world;
            Vec2 p; float y;
            Shape.ToChart(world.x, world.y, world.z, out p, out y);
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
            Shape = t.Shape;
            for (int i = 0; i < land.Length; i++) land[i] = null;
            if (Shape.Sphere) { BuildSphere(t); return; }
            floor2 = null;
            if (Shape.Shell) { BuildShell(t); return; }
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

        Mesh floor2; // 球壳的地面分成深浅两色的格子，移动时才看得出自己在动

        /// <summary>球壳：内壁是一个朝里的球面，按摊开后的方格分成深浅相间的两张网；掩体按各自的朝向摆在内壁上。</summary>
        void BuildSphere(StarStaker.Sim.Terrain t)
        {
            const int n = 72;
            var av = new List<Vector3>(); var an = new List<Vector3>(); var ai = new List<int>();
            var bv = new List<Vector3>(); var bn2 = new List<Vector3>(); var bi = new List<int>();
            float step = Shape.Chart / n;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    bool dark = ((i + j) & 1) == 0;
                    var v = dark ? av : bv; var nn = dark ? an : bn2; var idx = dark ? ai : bi;
                    int b = v.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        float cu = (i + (k == 1 || k == 2 ? 1 : 0)) * step, cv = (j + (k >= 2 ? 1 : 0)) * step;
                        Vector3 w = U3(Shape.World(new Vec2(cu, cv), 0f));
                        v.Add(w); nn.Add(Shape.Outer ? w.normalized : -w.normalized);
                    }
                    AddTriFacing(v, idx, b, b + 1, b + 2, !Shape.Outer);
                    AddTriFacing(v, idx, b, b + 2, b + 3, !Shape.Outer);
                }
            floor = ToMesh(floor, av, an, ai);
            floor2 = ToMesh(floor2, bv, bn2, bi);
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
            // 掩体由方块拼成：柱子、墙、顶棚、平台（见 Terrain.LoadSphere）
            for (int c = 0; c < t.Boxes.Length; c++)
            {
                var bo = t.Boxes[c];
                Vector3 bs = U3(bo.Base), eu = U3(bo.Eu), up = U3(bo.Up), ev = U3(bo.Ev);
                AddBoxFramed(wv, wn, wi, bs + up * ((bo.Bottom + bo.Top) * 0.5f), eu, up, ev, new Vector3(bo.HalfU * 2f, bo.Top - bo.Bottom, bo.HalfV * 2f));
            }
            walls = ToMesh(walls, wv, wn, wi);
            rim = ToMesh(rim, new List<Vector3>(), new List<Vector3>(), new List<int>());
        }

        static void AddTriFacing(List<Vector3> v, List<int> idx, int a, int b, int c, bool inward)
        {
            // 壳中斗：三角形朝向球心（从里面看得见）；迷你星球：朝外
            Vector3 nrm = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
            float facing = Vector3.Dot(nrm, v[a] + v[b] + v[c]);
            if (inward ? facing > 0f : facing < 0f) { int t = b; b = c; c = t; }
            idx.Add(a); idx.Add(b); idx.Add(c);
        }

        static void AddBoxFramed(List<Vector3> v, List<Vector3> nrm, List<int> idx, Vector3 centre, Vector3 eu, Vector3 up, Vector3 ev, Vector3 size)
        {
            int b = v.Count;
            AddBox(v, nrm, idx, Vector3.zero, size);
            for (int i = b; i < v.Count; i++)
            {
                v[i] = centre + eu * v[i].x + up * v[i].y + ev * v[i].z;
                nrm[i] = eu * nrm[i].x + up * nrm[i].y + ev * nrm[i].z;
            }
        }

        /// <summary>壳体：先按平铺的格子摆好方块，再把每个顶点弯到圆筒内壁上。</summary>
        void BuildShell(StarStaker.Sim.Terrain t)
        {
            var fv = new List<Vector3>(); var fn = new List<Vector3>(); var fi = new List<int>();
            var wv = new List<Vector3>(); var wn = new List<Vector3>(); var wi = new List<int>();
            var rv = new List<Vector3>(); var rn = new List<Vector3>(); var ri = new List<int>();
            int n = t.N, w = (int)Shape.Width;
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
            if (Shape.Shell)
            {
                Vector3 p = trs.GetColumn(3);
                Matrix4x4 rs = trs; rs.SetColumn(3, new Vector4(0, 0, 0, 1));
                trs = Matrix4x4.TRS(ToWorld(p), FrameRot(p), Vector3.one) * rs;
            }
            DrawRaw(m, mat, trs, c);
        }

        void DrawRaw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (m == null || mat == null) return;
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, trs, mat, 0, null, 0, mpb, ShadowCastingMode.Off, false);
        }

        static Matrix4x4 Trs(Vector3 p, float yawDeg, Vector3 s) { return Matrix4x4.TRS(p, Quaternion.Euler(0, yawDeg, 0), s); }

        public void DrawWorld()
        {
            DrawRaw(floor, lit, Matrix4x4.identity, FloorCol);
            DrawRaw(floor2, lit, Matrix4x4.identity, FloorCol * 1.25f);
            for (int i = 0; i < land.Length; i++) DrawRaw(land[i], lit, Matrix4x4.identity, landCol[i]);
            DrawRaw(walls, lit, Matrix4x4.identity, WallCol);
            DrawRaw(rim, lit, Matrix4x4.identity, RimCol);
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if ((z.Flags & ZoneFlags.SafeZone) == 0) continue;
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
        public void DrawSolids(SolidSet solids)
        {
            for (int i = 0; i < solids.Items.Length; i++)
            {
                var s = solids.Items[i];
                var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                bool aligned = s.AxisX.X == 1f && s.AxisY.Y == 1f;
                Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), aligned ? WallCol : new Color(0.72f, 0.60f, 0.45f));
            }
        }

        /// <summary>会动的方块体：每一组按它此刻的位置与朝向画（占位画法，蓝色，便于辨认）。</summary>
        /// <summary>内部关卡的路线标记（占位的画法）：检查点是一根细柱，碰到过的是绿色、没碰到的是白色；终点是金色的粗柱。</summary>
        public void DrawCourse(InnerCourse c, int reached)
        {
            for (int k = 0; k < c.Checkpoints.Length; k++)
            {
                var p = c.Checkpoints[k];
                Draw(box, lit, Matrix4x4.TRS(new Vector3(p.X, p.Y + 1.5f, p.Z + 1.2f), Quaternion.identity, new Vector3(0.15f, 3f, 0.15f)), k <= reached ? new Color(0.25f, 0.8f, 0.35f) : new Color(0.9f, 0.9f, 0.9f));
            }
            Draw(box, lit, Matrix4x4.TRS(new Vector3(c.Goal.X, c.Goal.Y + 2f, c.Goal.Z + 1.2f), Quaternion.identity, new Vector3(0.4f, 4f, 0.4f)), new Color(0.95f, 0.78f, 0.2f));
        }

        // 每件触发器一种颜色；它控制的门、平台带同一种颜色的标记，中间有一条同色的连线。
        static readonly Color[] MechColors = { new Color(0.2f, 0.85f, 0.95f), new Color(0.95f, 0.45f, 0.85f), new Color(0.95f, 0.85f, 0.25f), new Color(0.55f, 0.95f, 0.45f), new Color(0.95f, 0.6f, 0.25f) };

        /// <summary>
        /// 机关（ARC-R67，用户 2026-12-12 08:20：“尽量不要给文字提示，用更自然的方式让玩家感受到应该怎么做”）。占位的画法，但规矩是定的：
        /// 不出文字；一件触发器和它控制的东西用同一种颜色，中间画一条连线——没通时暗着，通了亮起来并且一明一暗地闪；
        /// 开关是一个斜着的小方块，通了变大变亮；压力板是贴地的一片，踩下去会沉；关着的门正面有一道同色的竖条，开了只剩门槛；
        /// 受控的平台正面有一道同色的横条。
        /// </summary>
        public void DrawMech(StarStaker.Sim.Terrain t, byte[] state, Vec3[] keyAt)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 6f);
            int colour = 0;
            var colourOf = new int[t.Mech.Length];
            for (int k = 0; k < t.Mech.Length; k++) if (t.Mech[k].IsSource) colourOf[k] = colour++ % MechColors.Length;
            for (int k = 0; k < t.Mech.Length && k < state.Length; k++)
            {
                var p = t.Mech[k]; bool on = state[k] != 0;
                if (p.Kind == MechKind.Switch)
                {
                    Color c = MechColors[colourOf[k]];
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, on ? 45f : 0f), Vector3.one * (on ? 0.6f : 0.45f)), on ? c * pulse : c * 0.6f);
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y - 0.45f, p.Pos.Z), Quaternion.identity, new Vector3(0.12f, 0.7f, 0.12f)), new Color(0.3f, 0.3f, 0.32f));   // 底下的立柱
                }
                else if (p.Kind == MechKind.Plate)
                {
                    Color c = MechColors[colourOf[k]];
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + (on ? 0.02f : 0.07f), p.Pos.Z), Quaternion.identity, new Vector3(p.Radius * 2f, on ? 0.04f : 0.14f, p.Radius * 2f)), on ? c * pulse : c * 0.55f);
                }
                else if (p.Kind == MechKind.Key)
                {
                    // 钥匙：一个慢慢转的同色小方块，在原处、在带着它的人头顶、或者掉在地上；用掉了就不画
                    if (state[k] != KeyState.Used && keyAt != null && k < keyAt.Length)
                        Draw(box, lit, Matrix4x4.TRS(new Vector3(keyAt[k].X, keyAt[k].Y + 0.08f * Mathf.Sin(Time.unscaledTime * 3f), keyAt[k].Z), Quaternion.Euler(0f, Time.unscaledTime * 120f, 45f), new Vector3(0.38f, 0.38f, 0.12f)), MechColors[colourOf[k]] * pulse);
                }
                else if (p.Kind == MechKind.Sensor)
                {
                    // 感应器：它的范围画成一个立着的细框，有人在里面时亮
                    Color c = MechColors[colourOf[k]] * (on ? pulse : 0.6f);
                    float d = p.Radius * 2f;
                    foreach (float sy in new[] { -1f, 1f }) Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y + sy * p.Radius, p.Pos.Z), Quaternion.identity, new Vector3(d, 0.05f, 0.05f)), c);
                    foreach (float sx in new[] { -1f, 1f }) Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X + sx * p.Radius, p.Pos.Y, p.Pos.Z), Quaternion.identity, new Vector3(0.05f, d, 0.05f)), c);
                }
                else if (p.Kind == MechKind.Relay || p.Kind == MechKind.Timer)
                {
                    // 线路的节点、定时器：一个小方块，通了亮；定时器通着的时候慢慢转。到它读的每一件有一条连线
                    Color c = MechColors[colourOf[k]];
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z), Quaternion.Euler(0f, 0f, p.Kind == MechKind.Timer && on ? Time.unscaledTime * 180f : 0f), Vector3.one * 0.3f), on ? c * pulse : c * 0.6f);
                    foreach (int src in p.Inputs)
                    {
                        var sp = t.Mech[src]; bool live = src < state.Length && (sp.Kind == MechKind.Key ? state[src] == KeyState.Used : state[src] != 0);
                        Vector3 a = new Vector3(sp.Pos.X, sp.Pos.Y, p.Pos.Z - 1.53f), b = new Vector3(p.Pos.X, p.Pos.Y, p.Pos.Z - 1.53f), d3 = b - a; float len = d3.magnitude;
                        if (len < 0.01f || sp.Kind == MechKind.Key) continue;
                        Draw(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, live ? 0.1f : 0.06f, 0.03f)), live ? MechColors[colourOf[src]] * pulse : MechColors[colourOf[src]] * 0.45f);
                    }
                }
                else if (p.Kind == MechKind.Hazard)
                {
                    // 周期障碍：红色的长方体，开着的时候一明一暗；位置与会动的方块体用同一个 tick
                    var at = p.Track.At(t.MoverTick).Pos;
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(at.X, at.Y, at.Z), Quaternion.identity, new Vector3(p.Half.X * 2f, p.Half.Y * 2f, p.Half.Z * 2f)), on ? new Color(0.95f, 0.2f, 0.15f) * pulse : new Color(0.4f, 0.2f, 0.2f));
                }
                else
                {
                    // 被控制的东西：自己身上的同色标记，加上到每件触发器的连线
                    Vector3 at; float front;
                    if (p.Kind == MechKind.Door)
                    {
                        var d = t.DoorSolid(k);
                        at = new Vector3(d.Centre.X, d.Centre.Y, d.Centre.Z); front = d.Centre.Z - d.Half.Z - 0.03f;
                        Color c = MechColors[colourOf[p.Inputs[0]]];
                        if (on) Draw(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Min.Y + 0.03f, d.Centre.Z), Quaternion.identity, new Vector3(d.Half.X * 2f, 0.06f, d.Half.Z * 2f)), c * pulse);
                        else Draw(box, lit, Matrix4x4.TRS(new Vector3(d.Centre.X, d.Centre.Y, front), Quaternion.identity, new Vector3(d.Half.X * 0.8f, d.Half.Y * 1.6f, 0.04f)), c * 0.75f);
                    }
                    else
                    {
                        var g = t.Movers[p.Mover].Group; var pose = g.Pose.Pos;
                        at = new Vector3(pose.X, pose.Y - 0.2f, pose.Z); front = pose.Z - 1.53f;
                        Color c = MechColors[colourOf[p.Inputs[0]]];
                        Draw(box, lit, Matrix4x4.TRS(new Vector3(pose.X, pose.Y - 0.2f, front), Quaternion.identity, new Vector3(2.4f, 0.12f, 0.04f)), on ? c * pulse : c * 0.55f);
                    }
                    foreach (int src in p.Inputs)
                    {
                        var s = t.Mech[src];
                        bool isKey = s.Kind == MechKind.Key, live = src < state.Length && (isKey ? state[src] == KeyState.Used : state[src] != 0);
                        Color c = MechColors[colourOf[src]];
                        if (isKey) continue;   // 钥匙和它的门靠同一种颜色认，不画连线（钥匙会被带着走）
                        Vector3 a = new Vector3(s.Pos.X, s.Pos.Y, front), b = new Vector3(at.x, at.y, front);
                        Vector3 d3 = b - a; float len = d3.magnitude;
                        if (len < 0.01f) continue;
                        Draw(box, lit, Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.right, d3 / len), new Vector3(len, live ? 0.1f : 0.06f, 0.03f)), live ? c * pulse : c * 0.45f);
                    }
                }
            }
        }

        public void DrawMovers(SolidMover[] movers)
        {
            for (int m = 0; m < movers.Length; m++)
            {
                var g = movers[m].Group;
                var pose = Matrix4x4.TRS(new Vector3(g.Pose.Pos.X, g.Pose.Pos.Y, g.Pose.Pos.Z), Quaternion.Euler(0f, g.Pose.YawDeg, 0f), Vector3.one);
                for (int i = 0; i < g.Local.Items.Length; i++)
                {
                    var s = g.Local.Items[i];
                    var rot = Quaternion.LookRotation(new Vector3(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z), new Vector3(s.AxisY.X, s.AxisY.Y, s.AxisY.Z));
                    Draw(box, lit, pose * Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), new Color(0.40f, 0.62f, 0.85f));
                }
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
        public void DrawFort(StarStaker.Sim.Terrain t, float[] wall01)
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
                if (stage == 4)
                {
                    // 废墟：同样的占地，高 0.2 米
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, t.FortBase + 0.1f, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, 0.2f, s.Half.Z * 2f)), new Color(0.22f, 0.20f, 0.19f));
                    continue;
                }
                // 占位的颜色：外墙蓝灰、能源设施黄、车间橙、没有功能的设施灰；受损越重越偏红
                var unit = baked.Units[w];
                Color whole = unit.Class == PartClass.Wall ? new Color(0.55f, 0.62f, 0.68f) : unit.Kind == FacilityKind.Energy ? new Color(0.85f, 0.75f, 0.30f)
                    : unit.Kind == FacilityKind.Workshop ? new Color(0.80f, 0.52f, 0.28f) : new Color(0.60f, 0.60f, 0.60f);
                Color col = Color.Lerp(whole, new Color(0.70f, 0.28f, 0.22f), stage / 3f);
                Draw(box, lit, Matrix4x4.TRS(new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z), rot, new Vector3(s.Half.X * 2f, s.Half.Y * 2f, s.Half.Z * 2f)), col);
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

        public void DrawMarker(Vector3 p, Color c, float size)
        {
            Draw(disc, unlit, Trs(p + Vector3.up * 0.06f, 0, new Vector3(size, 1, size)), c);
        }
    }
}
