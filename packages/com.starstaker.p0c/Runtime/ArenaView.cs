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
        Material lit, unlit, fx;
        MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly List<ZoneVolume> zones = new List<ZoneVolume>();
        float arenaSize = 48f;

        public static readonly Color Red = new Color(0.90f, 0.25f, 0.22f), Blue = new Color(0.22f, 0.50f, 0.95f);
        static readonly Color Gold = new Color(1f, 0.82f, 0.15f), WallCol = new Color(0.55f, 0.58f, 0.62f), RimCol = new Color(0.16f, 0.17f, 0.20f), FloorCol = new Color(0.30f, 0.33f, 0.36f);

        public bool Ready { get { return lit != null; } }

        public string Init()
        {
            lit = LoadMat("Lit", new[] { "Universal Render Pipeline/Lit", "Standard" });
            unlit = LoadMat("Unlit", new[] { "Universal Render Pipeline/Unlit", "Unlit/Color" });
            fx = LoadMat("Fx", new[] { "Universal Render Pipeline/Unlit", "Sprites/Default" });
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
                    else AddBox(wv, wn, wi, new Vector3(x + 0.5f, 1.1f, z + 0.5f), new Vector3(1f, 2.2f, 1f));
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
        void Draw(Mesh m, Material mat, Matrix4x4 trs, Color c)
        {
            if (m == null || mat == null) return;
            mpb.SetColor(BaseColor, c); mpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, trs, mat, 0, null, 0, mpb, ShadowCastingMode.Off, false);
        }

        static Matrix4x4 Trs(Vector3 p, float yawDeg, Vector3 s) { return Matrix4x4.TRS(p, Quaternion.Euler(0, yawDeg, 0), s); }

        public void DrawWorld()
        {
            Draw(floor, lit, Matrix4x4.identity, FloorCol);
            Draw(walls, lit, Matrix4x4.identity, WallCol);
            Draw(rim, lit, Matrix4x4.identity, RimCol);
            for (int i = 0; i < zones.Count; i++)
            {
                var z = zones[i];
                if ((z.Flags & ZoneFlags.SafeZone) == 0) continue;
                Color c = z.Owner == 0 ? Red : Blue; c.a = 0.28f;
                var center = new Vector3((z.Min.X + z.Max.X) * 0.5f, 0.03f, (z.Min.Z + z.Max.Z) * 0.5f);
                Draw(box, fx, Trs(center, 0, new Vector3(z.Max.X - z.Min.X, 0.02f, z.Max.Z - z.Min.Z)), c);
            }
        }

        /// <summary>facing 为模拟里的弧度（X 轴为 0，朝 +Z 增大）。</summary>
        public void DrawPlayer(Vector3 p, float facing, int faction, int unit, bool golden, bool safe, bool dodging, float shield01, bool self, float radius, float swing01)
        {
            Color body = faction == 0 ? Red : Blue;
            if (dodging) body = Color.Lerp(body, Color.white, 0.75f);
            float yaw = -facing * Mathf.Rad2Deg;
            float d = radius * 2f;
            Draw(cyl, lit, Trs(p + Vector3.up * 0.9f, 0, new Vector3(d, 1.8f, d)), body);
            // 朝向与武器：步枪是一根枪管，剑是一片刀
            var fwd = new Vector3(Mathf.Cos(facing), 0, Mathf.Sin(facing));
            if (unit == 0) Draw(box, lit, Trs(p + Vector3.up * 1.15f + fwd * (radius + 0.45f), yaw, new Vector3(0.9f, 0.14f, 0.14f)), new Color(0.12f, 0.12f, 0.14f));
            else
            {
                float sw = swing01 > 0f ? Mathf.Lerp(-70f, 70f, 1f - swing01) : 25f;
                var q = Quaternion.Euler(0, yaw + sw, 0);
                Draw(box, lit, Matrix4x4.TRS(p + Vector3.up * 1.1f + q * Vector3.right * (radius + 0.75f), q, new Vector3(1.5f, 0.08f, 0.22f)), new Color(0.85f, 0.88f, 0.92f));
            }
            // 脚下的圈：自己是白色，金边是金色（ARE-07，阵营颜色保留在身体上）
            if (golden) Draw(disc, unlit, Trs(p + Vector3.up * 0.05f, 0, new Vector3(d * 2.4f, 1, d * 2.4f)), Gold);
            if (self) Draw(disc, unlit, Trs(p + Vector3.up * 0.04f, 0, new Vector3(d * 1.7f, 1, d * 1.7f)), new Color(1, 1, 1, 1));
            if (safe) { Color c = new Color(1f, 1f, 1f, 0.22f); Draw(cyl, fx, Trs(p + Vector3.up * 1.0f, 0, new Vector3(d * 1.9f, 2.2f, d * 1.9f)), c); }
            // 护盾条
            if (shield01 >= 0f)
            {
                Draw(box, unlit, Trs(p + Vector3.up * 2.25f, 0, new Vector3(1.2f, 0.10f, 0.10f)), new Color(0.1f, 0.1f, 0.1f));
                float w = Mathf.Max(0.02f, 1.2f * Mathf.Clamp01(shield01));
                Draw(box, unlit, Trs(p + new Vector3(-(1.2f - w) * 0.5f, 2.25f, -0.01f), 0, new Vector3(w, 0.14f, 0.14f)), new Color(0.35f, 0.9f, 1f));
            }
        }

        public void DrawProjectile(Vector3 p, float angle, bool mine)
        {
            Draw(box, unlit, Trs(p + Vector3.up * 1.15f, -angle * Mathf.Rad2Deg, new Vector3(1.1f, 0.10f, 0.10f)), mine ? new Color(1f, 0.95f, 0.5f) : new Color(1f, 0.55f, 0.2f));
        }

        public void DrawMarker(Vector3 p, Color c, float size)
        {
            Draw(disc, unlit, Trs(p + Vector3.up * 0.06f, 0, new Vector3(size, 1, size)), c);
        }
    }
}
