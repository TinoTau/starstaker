// P0a 渲染端：骨骼蒙皮单位、GPU 实例化绘制、迷雾遮罩、相机。
// 只负责把 UnitSim 的状态画出来，不改变单位数量，也不做任何玩法判定。
using System;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.P0a.Core;

namespace StarStaker.P0a
{
    static class Conv
    {
        public static Vector3 V(V3 v) { return new Vector3(v.x, v.y, v.z); }
        public static float KindScale(UnitKind k) { return k == UnitKind.Monster ? 1.5f : k == UnitKind.Player ? 1f : 1.1f; }
        public static bool IsCharacter(UnitKind k) { return k == UnitKind.Player || k == UnitKind.RobotMelee || k == UnitKind.RobotRanged || k == UnitKind.Monster; }
        public const float Lod0Dist = 30f, Lod1Dist = 80f;
        public static int Lod(float distSq) { return distSq < Lod0Dist * Lod0Dist ? 0 : distSq < Lod1Dist * Lod1Dist ? 1 : 2; }
        /// <summary>带 15% 迟滞的 LOD 选择：在边界附近来回走动时不反复换网格。</summary>
        public static int Lod(float distSq, int current)
        {
            float d0 = Lod0Dist * (current == 0 ? 1.15f : 1f), d1 = Lod1Dist * (current <= 1 ? 1.15f : 1f);
            return distSq < d0 * d0 ? 0 : distSq < d1 * d1 ? 1 : 2;
        }
    }

    /// <summary>每个单位一个 SkinnedMeshRenderer＋8 根骨骼，骨骼由脚本驱动。代表“未做动画优化”的真实成本。</summary>
    public sealed class SkinnedUnits
    {
        struct Item { public int Unit; public Transform Root; public Transform[] Bones; public SkinnedMeshRenderer Smr; public int Lod; }
        Item[] items = new Item[0];
        GameObject holder;
        public int Count { get { return items.Length; } }
        public int VisibleCount;   // 上一帧在任意相机内可见的数量

        public void Build(UnitSim sim, ProcAssets a, bool[] skinned, bool shadows)
        {
            holder = new GameObject("P0a_SkinnedUnits");
            int n = 0; for (int i = 0; i < sim.Count; i++) if (skinned[i]) n++;
            items = new Item[n];
            float seg = ProcAssets.UnitHeight / ProcAssets.BoneCount;
            int k = 0;
            for (int i = 0; i < sim.Count; i++)
            {
                if (!skinned[i]) continue;
                var root = new GameObject("u" + i).transform;
                root.SetParent(holder.transform, false);
                float s = Conv.KindScale(sim.Kind[i]);
                root.localScale = new Vector3(s, s, s);
                var bones = new Transform[ProcAssets.BoneCount];
                Transform parent = root;
                for (int b = 0; b < bones.Length; b++)
                {
                    var t = new GameObject("b" + b).transform;
                    t.SetParent(parent, false);
                    t.localPosition = new Vector3(0f, b == 0 ? 0f : seg, 0f);
                    bones[b] = t; parent = t;
                }
                var smr = root.gameObject.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = a.UnitLods[sim.Model[i]][1];
                smr.sharedMaterial = a.UnitMats[sim.Model[i]];
                smr.bones = bones; smr.rootBone = bones[0];
                smr.localBounds = new Bounds(new Vector3(0f, ProcAssets.UnitHeight * 0.5f, 0f), new Vector3(2f, 2.6f, 2f));
                smr.updateWhenOffscreen = false;
                smr.quality = SkinQuality.Bone2;
                smr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                smr.receiveShadows = shadows;
                items[k++] = new Item { Unit = i, Root = root, Bones = bones, Smr = smr, Lod = 1 };
            }
        }

        public void Update(UnitSim sim, ProcAssets a, Vector3 camPos)
        {
            int vis = 0;
            for (int k = 0; k < items.Length; k++)
            {
                int i = items[k].Unit;
                if (items[k].Smr.isVisible) vis++;
                Vector3 p = Conv.V(sim.Pos[i]);
                items[k].Root.SetPositionAndRotation(p, Quaternion.Euler(0f, sim.Yaw[i], 0f));
                int lod = Conv.Lod((p - camPos).sqrMagnitude, items[k].Lod);
                if (lod != items[k].Lod) { items[k].Lod = lod; items[k].Smr.sharedMesh = a.UnitLods[sim.Model[i]][lod]; }
                float ph = sim.AnimPhase[i], amp = 6f + 14f * sim.Speed01[i];
                var bones = items[k].Bones;
                for (int b = 1; b < bones.Length; b++)
                    bones[b].localRotation = Quaternion.Euler(Mathf.Sin(ph + b * 0.7f) * amp, 0f, Mathf.Cos(ph * 0.5f + b * 1.1f) * amp * 0.5f);
            }
            VisibleCount = vis;
        }

        public void Dispose()
        {
            if (holder != null) UnityEngine.Object.Destroy(holder);
            holder = null; items = new Item[0];
        }
    }

    /// <summary>一个网格＋一个材质的实例化批次。</summary>
    sealed class Batch
    {
        public Mesh Mesh; public RenderParams Rp; public Matrix4x4[] M = new Matrix4x4[32]; public int N;
        public Batch(Mesh mesh, Material mat, bool shadows)
        {
            Mesh = mesh;
            Rp = new RenderParams(mat)
            {
                worldBounds = new Bounds(Vector3.zero, new Vector3(2000f, 2000f, 2000f)),
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = shadows
            };
        }
        public void Add(Matrix4x4 m) { if (N == M.Length) Array.Resize(ref M, N * 2); M[N++] = m; }
        public void Draw()
        {
            if (Mesh == null || Rp.material == null) return;
            for (int s = 0; s < N; s += 1023) Graphics.RenderMeshInstanced(Rp, Mesh, 0, M, Math.Min(1023, N - s), s);
        }
    }

    public sealed class InstancedDraw
    {
        ProcAssets a; UnitSim sim; bool[] skinned; bool sprite;
        Batch[] unitBatches;      // [模型*3+LOD] 刚体单位
        Batch[] spriteBatches;    // [模型] 面片单位
        Batch[] building;         // [形状]
        Batch ground, turrets, turretBarrels, vehicles, projectiles, explosions, smoke, barriers;
        public int LastInstanceCount;

        public void Build(UnitSim sim, ProcAssets a, bool[] skinned, bool shadows)
        {
            this.sim = sim; this.a = a; this.skinned = skinned;
            sprite = sim.Cfg.Presentation == Presentation.HybridSprite;
            unitBatches = new Batch[a.Variety * 3];
            spriteBatches = new Batch[a.Variety];
            for (int m = 0; m < a.Variety; m++)
            {
                for (int l = 0; l < 3; l++) unitBatches[m * 3 + l] = new Batch(a.UnitLods[m][l], a.UnitMats[m], shadows);
                spriteBatches[m] = new Batch(a.Quad, a.UnitMats[m], false);
            }
            Mesh[] shapes = { a.Cube, a.Cylinder, a.SphereLow, a.Hull };
            building = new Batch[4];
            for (int s = 0; s < 4; s++) building[s] = new Batch(shapes[s], a.BuildingMats[s], shadows);
            ground = new Batch(a.Cube, a.Ground, false);
            ground.Add(Matrix4x4.TRS(new Vector3(0f, -0.5f, 0f), Quaternion.identity, new Vector3(sim.Cfg.MapSize, 1f, sim.Cfg.MapSize)));
            turrets = new Batch(a.Cylinder, a.Turret, shadows);
            turretBarrels = new Batch(a.Cube, a.Turret, shadows);
            vehicles = new Batch(a.Cube, a.Vehicle, shadows);
            projectiles = new Batch(a.SphereLow, a.Projectile, false);
            explosions = new Batch(a.SphereLow, a.Explosion, false);
            smoke = new Batch(a.SphereLow, a.Smoke, false);
            barriers = new Batch(a.Cube, a.Barrier, false);
            RebuildBuildings();
        }

        /// <summary>分区被移除后重建建筑批次。这一步的耗时就是规格里要测的“破坏事件尖峰”。</summary>
        public void RebuildBuildings()
        {
            for (int s = 0; s < 4; s++) building[s].N = 0;
            var w = sim.World;
            for (int i = 0; i < w.Pieces.Length; i++)
            {
                if (!w.Alive[i]) continue;
                var p = w.Pieces[i];
                building[(int)p.Shape].Add(Matrix4x4.TRS(Conv.V(p.Pos), Quaternion.Euler(0f, p.RotY, 0f), Conv.V(p.Scale)));
            }
        }

        public void Draw(Camera cam)
        {
            Vector3 camPos = cam.transform.position; Quaternion camRot = cam.transform.rotation;
            for (int b = 0; b < unitBatches.Length; b++) unitBatches[b].N = 0;
            for (int b = 0; b < spriteBatches.Length; b++) spriteBatches[b].N = 0;
            vehicles.N = 0; turrets.N = 0; turretBarrels.N = 0; projectiles.N = 0; explosions.N = 0; smoke.N = 0; barriers.N = 0;

            for (int i = 0; i < sim.Count; i++)
            {
                if (skinned[i]) continue;
                var kind = sim.Kind[i];
                Vector3 p = Conv.V(sim.Pos[i]);
                Quaternion r = Quaternion.Euler(0f, sim.Yaw[i], 0f);
                if (!Conv.IsCharacter(kind))
                {
                    vehicles.Add(Matrix4x4.TRS(p + Vector3.up * 0.9f, r, new Vector3(3f, 1.6f, 5.5f)));
                    continue;
                }
                float s = Conv.KindScale(kind);
                if (sprite && kind != UnitKind.Player)
                {
                    spriteBatches[sim.Model[i]].Add(Matrix4x4.TRS(p + Vector3.up * (0.9f * s), camRot, new Vector3(1.2f * s, 1.8f * s, 1f)));
                }
                else
                {
                    // 刚体模式没有骨骼，用整体轻微摆动代替动画。
                    float bob = Mathf.Sin(sim.AnimPhase[i]) * 4f * sim.Speed01[i];
                    int lod = Conv.Lod((p - camPos).sqrMagnitude);
                    unitBatches[sim.Model[i] * 3 + lod].Add(Matrix4x4.TRS(p, r * Quaternion.Euler(bob, 0f, 0f), new Vector3(s, s, s)));
                }
            }
            for (int t = 0; t < sim.TurretPos.Length; t++)
            {
                if (!sim.World.TurretAlive(t)) continue;
                Vector3 p = Conv.V(sim.TurretPos[t]);
                Quaternion r = Quaternion.Euler(0f, sim.TurretYaw[t], 0f);
                turrets.Add(Matrix4x4.TRS(p, r, new Vector3(1.2f, 1.2f, 1.2f)));
                turretBarrels.Add(Matrix4x4.TRS(p + r * new Vector3(0f, 0.3f, 1f), r, new Vector3(0.25f, 0.25f, 2f)));
            }
            for (int k = 0; k < sim.ProjCount; k++)
                projectiles.Add(Matrix4x4.TRS(Conv.V(sim.ProjPos[k]), Quaternion.identity, new Vector3(0.35f, 0.35f, 0.35f)));
            for (int k = 0; k < sim.FxCount; k++)
            {
                var f = sim.Fxs[k];
                Vector3 p = Conv.V(f.Pos);
                float t01 = f.Age / f.Life;
                if (f.Kind == FxKind.Explosion)
                {
                    float d = f.Radius * 2f * (0.2f + 0.8f * t01);
                    explosions.Add(Matrix4x4.TRS(p, Quaternion.identity, new Vector3(d, d, d)));
                }
                else if (f.Kind == FxKind.Smoke)
                {
                    float grow = Mathf.Min(1f, f.Age / 2f);
                    for (int c = 0; c < 6; c++)
                    {
                        float ang = c * 1.047f + f.Yaw;
                        Vector3 off = new Vector3(Mathf.Cos(ang), 0.25f, Mathf.Sin(ang)) * (f.Radius * 0.5f * grow);
                        float d = f.Radius * (0.9f + 0.1f * Mathf.Sin(f.Age + c)) * grow;
                        smoke.Add(Matrix4x4.TRS(p + off, Quaternion.identity, new Vector3(d, d * 0.7f, d)));
                    }
                }
                else
                {
                    barriers.Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, f.Yaw, 0f), new Vector3(f.Radius * 2f, 3f, 0.2f)));
                }
            }

            int total = 0;
            ground.Draw();
            for (int s = 0; s < 4; s++) { building[s].Draw(); total += building[s].N; }
            for (int b = 0; b < unitBatches.Length; b++) if (unitBatches[b].N > 0) { unitBatches[b].Draw(); total += unitBatches[b].N; }
            for (int b = 0; b < spriteBatches.Length; b++) if (spriteBatches[b].N > 0) { spriteBatches[b].Draw(); total += spriteBatches[b].N; }
            vehicles.Draw(); turrets.Draw(); turretBarrels.Draw(); projectiles.Draw();
            explosions.Draw(); smoke.Draw(); barriers.Draw();
            LastInstanceCount = total + vehicles.N + turrets.N + turretBarrels.N + projectiles.N + explosions.N + smoke.N + barriers.N;
        }
    }

    /// <summary>战争迷雾的表现层遮罩：低分辨率贴图盖在地面上。不做真实视野计算（视野开销在 P0b 测）。</summary>
    public sealed class FogOverlay
    {
        const int Res = 64;
        Texture2D tex; Color32[] px; Material mat; Mesh quad; float timer; float mapSize;

        public void Build(ProcAssets a, float mapSize)
        {
            this.mapSize = mapSize; quad = a.Quad;
            tex = new Texture2D(Res, Res, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            px = new Color32[Res * Res];
            if (a.Fog != null) { mat = new Material(a.Fog); a.SetTexture(mat, tex); }
        }

        public void Update(UnitSim sim, float dt)
        {
            if (mat == null) return;
            timer -= dt;
            if (timer <= 0f)
            {
                timer = 0.25f;
                var dark = new Color32(255, 255, 255, 70);
                for (int i = 0; i < px.Length; i++) px[i] = dark;
                float toTex = Res / mapSize; int r = Mathf.CeilToInt(22f * toTex);
                for (int u = 0; u < sim.Count; u++)
                {
                    if (sim.Team[u] != 0) continue;
                    int cx = (int)((sim.Pos[u].x + mapSize * 0.5f) * toTex), cy = (int)((sim.Pos[u].z + mapSize * 0.5f) * toTex);
                    for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(Res - 1, cy + r); y++)
                        for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(Res - 1, cx + r); x++)
                            if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) px[y * Res + x].a = 0;
                }
                tex.SetPixels32(px);
                tex.Apply(false);
            }
            var rp = new RenderParams(mat) { worldBounds = new Bounds(Vector3.zero, new Vector3(2000f, 100f, 2000f)) };
            Graphics.RenderMesh(rp, quad, 0, Matrix4x4.TRS(new Vector3(0f, 0.25f, 0f), Quaternion.Euler(90f, 0f, 0f), new Vector3(mapSize, mapSize, 1f)));
        }

        public void Dispose()
        {
            if (tex != null) UnityEngine.Object.Destroy(tex);
            if (mat != null) UnityEngine.Object.Destroy(mat);
            tex = null; mat = null;
        }
    }

    /// <summary>相机（T-P0a-05）：跟随一名按固定路线移动的玩家，保证各次测量画面一致。</summary>
    public sealed class CameraRig
    {
        public Camera Cam; float yaw;

        public void Build()
        {
            var go = new GameObject("P0a_Camera");
            go.tag = "MainCamera";
            Cam = go.AddComponent<Camera>();
            Cam.nearClipPlane = 0.3f; Cam.farClipPlane = 600f; Cam.fieldOfView = 50f;
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = new Color(0.55f, 0.68f, 0.8f);
            go.transform.position = new Vector3(0f, 45f, -30f);
            go.transform.LookAt(Vector3.zero);
        }

        public void Update(UnitSim sim, Core.CameraMode mode, float dt)
        {
            if (sim.Count == 0) return;
            int follow = sim.FocusIndex >= 0 ? sim.FocusIndex : 0;
            Vector3 p = Conv.V(sim.Pos[follow]); p.y = 0f;  // 忽略跳跃，避免镜头抖动
            yaw = Mathf.LerpAngle(yaw, sim.Yaw[follow], Mathf.Clamp01(dt * 3f));
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            var t = Cam.transform;
            if (mode == Core.CameraMode.Moba)
            {
                t.position = p + new Vector3(0f, 45f, -30f);
                t.rotation = Quaternion.LookRotation(p - t.position, Vector3.up);
                Cam.fieldOfView = 50f;
            }
            else if (mode == Core.CameraMode.ThirdPerson)
            {
                t.position = p + r * new Vector3(0f, 3.2f, -6.5f);
                t.rotation = Quaternion.LookRotation(p + Vector3.up * 1.5f + r * Vector3.forward * 6f - t.position, Vector3.up);
                Cam.fieldOfView = 65f;
            }
            else
            {
                t.position = p + Vector3.up * 1.7f + r * Vector3.forward * 0.6f;
                t.rotation = r;
                Cam.fieldOfView = 75f;
            }
        }
    }
}
