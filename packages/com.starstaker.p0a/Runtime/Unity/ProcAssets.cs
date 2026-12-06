// P0a 占位资源生成器（T-P0a-02）：全部模型、纹理、材质由代码生成，不使用任何美术资源或 AI 模型。
// 预算对应 P0a-CLIENT-STRESS.md §1.4：高 3000–6000 面 / 中 800–1500 面 / 低 100–300 面，作为同一模型的 LOD0/1/2。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StarStaker.P0a
{
    public sealed class ProcAssets
    {
        public const int BoneCount = 8;
        public const float UnitHeight = 1.8f;
        // 经度×纬度分段 → 三角面数 = 2×经×纬
        static readonly int[] LodLon = { 64, 32, 12 };
        static readonly int[] LodLat = { 36, 18, 9 };

        public int Variety { get; private set; }
        public int TextureSize { get; private set; }
        public Mesh[][] UnitLods;          // [模型][LOD]，带骨骼权重（刚体实例化时忽略权重）
        public Material[] UnitMats;        // [模型]
        public Mesh Cube, Cylinder, SphereLow, Hull, Quad;
        public Material[] BuildingMats;    // 按形状 4 种
        public Material Ground, Turret, Vehicle, Projectile, Explosion, Smoke, Barrier, Fog;
        public string MaterialSource = "";
        public long TextureBytes;          // 生成纹理的估算显存（未压缩，含 mip）
        public readonly int[] LodTriangles = new int[3];

        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();

        public static int TrianglesOf(int lod) { return 2 * LodLon[lod] * LodLat[lod]; }

        /// <summary>分帧生成，避免一次性卡死浏览器主线程。</summary>
        public IEnumerator Build(int variety, int textureSize, Action<float> progress)
        {
            Variety = Mathf.Max(1, variety);
            TextureSize = Mathf.Clamp(textureSize, 16, 2048);
            for (int l = 0; l < 3; l++) LodTriangles[l] = TrianglesOf(l);

            Material lit = LoadBase("Lit", new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Standard" });
            Material unlit = LoadBase("Unlit", new[] { "Universal Render Pipeline/Unlit", "Unlit/Color" });
            Material fx = LoadBase("Fx", new[] { "Sprites/Default", "Universal Render Pipeline/Unlit" });

            Cube = Own(MakeCube());
            Cylinder = Own(MakeCylinder(24));
            SphereLow = Own(MakeBlob(-1, 12, 9, false));
            Hull = Own(MakeBlob(7777, 8, 5, false));
            Quad = Own(MakeQuad());

            BuildingMats = new Material[4];
            Color[] bc = { new Color(0.62f, 0.62f, 0.66f), new Color(0.5f, 0.56f, 0.64f), new Color(0.66f, 0.58f, 0.5f), new Color(0.5f, 0.62f, 0.52f) };
            for (int i = 0; i < 4; i++) BuildingMats[i] = Tint(lit, bc[i], MakeTexture(9000 + i, 128));
            Ground = Tint(lit, new Color(0.42f, 0.47f, 0.4f), null);   // 纯色地面：一张贴图拉伸到 300m 只会糊成色块
            Turret = Tint(lit, new Color(0.25f, 0.27f, 0.32f), null);
            Vehicle = Tint(lit, new Color(0.7f, 0.55f, 0.2f), null);
            Projectile = Tint(unlit, new Color(1f, 0.9f, 0.3f), null);
            Explosion = Tint(fx, new Color(1f, 0.55f, 0.15f, 0.55f), null);
            Smoke = Tint(fx, new Color(0.6f, 0.6f, 0.62f, 0.35f), null);
            Barrier = Tint(fx, new Color(0.3f, 0.7f, 1f, 0.4f), null);
            Fog = Tint(fx, new Color(0f, 0f, 0f, 1f), null);

            UnitLods = new Mesh[Variety][];
            UnitMats = new Material[Variety];
            for (int m = 0; m < Variety; m++)
            {
                UnitLods[m] = new Mesh[3];
                for (int l = 0; l < 3; l++) UnitLods[m][l] = Own(MakeBlob(1000 + m, LodLon[l], LodLat[l], true));
                UnitMats[m] = Tint(lit, Color.white, MakeTexture(1000 + m, TextureSize));
                if (progress != null) progress((m + 1f) / Variety);
                if (m % 4 == 3) yield return null;
            }
        }

        public void Dispose()
        {
            foreach (var o in owned) if (o != null) UnityEngine.Object.Destroy(o);
            owned.Clear();
        }

        T Own<T>(T o) where T : UnityEngine.Object { owned.Add(o); return o; }

        // ---------- 材质 ----------
        Material LoadBase(string name, string[] fallbackShaders)
        {
            var m = Resources.Load<Material>("P0a/" + name);
            if (m != null) { MaterialSource += name + "=resources;"; return m; }
            foreach (var s in fallbackShaders)
            {
                var sh = Shader.Find(s);
                if (sh == null) continue;
                MaterialSource += name + "=fallback(" + s + ");";
                var mat = Own(new Material(sh));
                mat.enableInstancing = true;
                return mat;
            }
            MaterialSource += name + "=MISSING;";
            Debug.LogError("[P0a] 找不到材质 " + name + "：请先在编辑器执行 StarStaker/P0a/1 Setup。");
            return null;
        }

        Material Tint(Material src, Color c, Texture2D tex)
        {
            if (src == null) return null;
            var m = Own(new Material(src));
            m.enableInstancing = true;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        public void SetTexture(Material m, Texture tex)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
        }

        // ---------- 纹理 ----------
        Texture2D MakeTexture(int seed, int size)
        {
            var t = Own(new Texture2D(size, size, TextureFormat.RGBA32, true));
            t.wrapMode = TextureWrapMode.Repeat;
            var px = new Color32[size * size];
            var rnd = new System.Random(seed);
            Color a = Color.HSVToRGB((float)rnd.NextDouble(), 0.55f, 0.85f);
            Color b = Color.HSVToRGB((float)rnd.NextDouble(), 0.5f, 0.45f);
            int stripes = 2 + rnd.Next(7), cells = 2 + rnd.Next(6);
            float inv = 1f / size;
            for (int y = 0; y < size; y++)
            {
                float v = y * inv;
                for (int x = 0; x < size; x++)
                {
                    float u = x * inv;
                    float k = 0.5f + 0.5f * Mathf.Sin((u * stripes + v * cells) * 6.2832f);
                    bool chk = (((int)(u * cells * 2) + (int)(v * stripes * 2)) & 1) == 0;
                    Color c = Color.Lerp(a, b, chk ? k : 1f - k * 0.6f);
                    px[y * size + x] = c;
                }
            }
            t.SetPixels32(px);
            t.Apply(true, true);   // 生成 mip 并释放 CPU 端副本
            TextureBytes += (long)(size * (long)size * 4 * 4 / 3);
            return t;
        }

        // ---------- 网格 ----------
        /// <summary>
        /// 形变球体。seed 决定外形（各 LOD 使用同一形变函数，轮廓一致）。
        /// unit=true：脚底在原点、高 1.8m，并写入沿 Y 轴 8 根骨骼的权重与 bindpose。
        /// </summary>
        static Mesh MakeBlob(int seed, int lon, int lat, bool unit)
        {
            var rnd = new System.Random(seed);
            float k1 = 1.5f + (float)rnd.NextDouble() * 3f, p1 = (float)rnd.NextDouble() * 6.28f;
            float k2 = 2f + (float)rnd.NextDouble() * 4f, p2 = (float)rnd.NextDouble() * 6.28f;
            float wide = 0.28f + (float)rnd.NextDouble() * 0.2f;
            int lobes = 2 + rnd.Next(4);
            bool plain = seed < 0;

            int vc = (lon + 1) * (lat + 1);
            var verts = new Vector3[vc];
            var uvs = new Vector2[vc];
            var weights = unit ? new BoneWeight[vc] : null;
            float seg = UnitHeight / BoneCount;
            int v = 0;
            for (int j = 0; j <= lat; j++)
            {
                float t = (float)j / lat;                  // 0=底 1=顶
                float polar = Mathf.PI * (1f - t);
                float ringR = Mathf.Sin(polar), ringY = Mathf.Cos(polar);
                for (int i = 0; i <= lon; i++)
                {
                    float a = (float)i / lon * Mathf.PI * 2f;
                    Vector3 p;
                    if (unit)
                    {
                        float body = wide + 0.22f * Mathf.Abs(Mathf.Sin(k1 * t * 3.1416f + p1));
                        float bump = 1f + 0.18f * Mathf.Sin(lobes * a + p2) * Mathf.Sin(k2 * t * 3.1416f);
                        float r = ringR * body * bump;
                        p = new Vector3(Mathf.Cos(a) * r, (ringY * 0.5f + 0.5f) * UnitHeight, Mathf.Sin(a) * r);
                        float f = Mathf.Clamp(p.y / seg, 0f, BoneCount - 1f);
                        int b0 = Mathf.Min((int)f, BoneCount - 1), b1 = Mathf.Min(b0 + 1, BoneCount - 1);
                        float w1 = f - b0;
                        weights[v] = new BoneWeight { boneIndex0 = b0, weight0 = 1f - w1, boneIndex1 = b1, weight1 = w1 };
                    }
                    else
                    {
                        float bump = plain ? 1f : 1f + 0.25f * Mathf.Sin(lobes * a + p2) * Mathf.Sin(k2 * t * 3.1416f + p1);
                        p = new Vector3(Mathf.Cos(a) * ringR, ringY, Mathf.Sin(a) * ringR) * (0.5f * bump);
                    }
                    verts[v] = p;
                    uvs[v] = new Vector2((float)i / lon, t);
                    v++;
                }
            }
            var tris = new int[lon * lat * 6];
            int q = 0;
            for (int j = 0; j < lat; j++)
                for (int i = 0; i < lon; i++)
                {
                    int a0 = j * (lon + 1) + i, a1 = a0 + 1, b0 = a0 + lon + 1, b1 = b0 + 1;
                    tris[q++] = a0; tris[q++] = b0; tris[q++] = a1;
                    tris[q++] = a1; tris[q++] = b0; tris[q++] = b1;
                }
            var m = new Mesh();
            m.name = (unit ? "unit" : "blob") + seed + "_" + lon + "x" + lat;
            m.vertices = verts; m.uv = uvs; m.triangles = tris;
            m.RecalculateNormals();
            if (unit)
            {
                m.boneWeights = weights;
                var bind = new Matrix4x4[BoneCount];
                for (int b = 0; b < BoneCount; b++) bind[b] = Matrix4x4.Translate(new Vector3(0f, -b * seg, 0f));
                m.bindposes = bind;
            }
            m.RecalculateBounds();
            m.UploadMeshData(false);
            return m;
        }

        static Mesh MakeCube()
        {
            Vector3[] n = { Vector3.up, Vector3.down, Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
            var verts = new Vector3[24]; var norms = new Vector3[24]; var uvs = new Vector2[24]; var tris = new int[36];
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = n[f];
                Vector3 u = Mathf.Abs(nn.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 w = Vector3.Cross(nn, u);
                int o = f * 4;
                verts[o] = (nn - u - w) * 0.5f; verts[o + 1] = (nn + u - w) * 0.5f;
                verts[o + 2] = (nn + u + w) * 0.5f; verts[o + 3] = (nn - u + w) * 0.5f;
                for (int k = 0; k < 4; k++) norms[o + k] = nn;
                uvs[o] = new Vector2(0, 0); uvs[o + 1] = new Vector2(0, 1); uvs[o + 2] = new Vector2(1, 1); uvs[o + 3] = new Vector2(1, 0);
                int t = f * 6;
                tris[t] = o; tris[t + 1] = o + 1; tris[t + 2] = o + 2; tris[t + 3] = o; tris[t + 4] = o + 2; tris[t + 5] = o + 3;
            }
            var m = new Mesh { name = "p0a_cube" };
            m.vertices = verts; m.normals = norms; m.uv = uvs; m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        static Mesh MakeCylinder(int segs)
        {
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var uvs = new List<Vector2>(); var tris = new List<int>();
            for (int i = 0; i <= segs; i++)
            {
                float a = (float)i / segs * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                verts.Add(d * 0.5f + Vector3.down * 0.5f); verts.Add(d * 0.5f + Vector3.up * 0.5f);
                norms.Add(d); norms.Add(d);
                uvs.Add(new Vector2((float)i / segs, 0)); uvs.Add(new Vector2((float)i / segs, 1));
            }
            for (int i = 0; i < segs; i++)
            {
                int a0 = i * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                tris.Add(a0); tris.Add(a1); tris.Add(b0); tris.Add(b0); tris.Add(a1); tris.Add(b1);
            }
            for (int cap = 0; cap < 2; cap++)
            {
                float y = cap == 0 ? 0.5f : -0.5f; Vector3 nn = cap == 0 ? Vector3.up : Vector3.down;
                int c = verts.Count;
                verts.Add(new Vector3(0, y, 0)); norms.Add(nn); uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= segs; i++)
                {
                    float a = (float)i / segs * Mathf.PI * 2f;
                    verts.Add(new Vector3(Mathf.Cos(a) * 0.5f, y, Mathf.Sin(a) * 0.5f)); norms.Add(nn);
                    uvs.Add(new Vector2(Mathf.Cos(a) * 0.5f + 0.5f, Mathf.Sin(a) * 0.5f + 0.5f));
                }
                for (int i = 0; i < segs; i++)
                {
                    if (cap == 0) { tris.Add(c); tris.Add(c + 2 + i); tris.Add(c + 1 + i); }
                    else { tris.Add(c); tris.Add(c + 1 + i); tris.Add(c + 2 + i); }
                }
            }
            var m = new Mesh { name = "p0a_cylinder" };
            m.SetVertices(verts); m.SetNormals(norms); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>XY 平面上的单位面片，正面朝 -Z（用相机旋转即可面向相机）。</summary>
        static Mesh MakeQuad()
        {
            var m = new Mesh { name = "p0a_quad" };
            m.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) };
            m.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateBounds();
            return m;
        }
    }
}
