// P1h 工坊试验场（BLD-02 至 BLD-23）：自由拼贴的搭建、八象限受损、蓝图存取、会进攻和会逃跑的机器人、真实物理开关。
// 单机，只在玩家自己的设备上运行（BLD-16）。零件目录、耐久、武器与机器人的数值全是占位，不是规则（BLD-21：目录待审阅）。
// 搭建：WASD 移动，E/Q 升降，Shift 加速，鼠标转视角（点一下画面锁定，Esc 松开）；1-8 选零件；R/T/Y 绕三个轴转 45 度（按住 Ctrl 为 5 度）；
//       滚轮调远近；左键粘上去；G 把对准的零件拿起来；X 拆掉对准的零件；Z 撤销上一个；V 切换武器座的武器；H 按象限上色；
//       F5 存蓝图，F9 读蓝图，F6 放一座示例堡垒，F8 清空。
// 试验：Tab 切换搭建与试验；左键开枪；U 放 10 个进攻机器人，I 放 10 个逃跑机器人，O 复原；P 开关真实物理。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class WorkshopApp : MonoBehaviour
    {
        enum Kind { Structure, Core, Weapon, Power, Wheel, Seat }
        struct PartDef { public string Name; public Vector3 Size; public int Col; public bool Cyl; public Kind Kind; }
        static readonly PartDef[] Defs =
        {
            new PartDef { Name = "block 2x2x2",     Size = new Vector3(2f, 2f, 2f),     Col = 0, Kind = Kind.Structure },
            new PartDef { Name = "slab 4x0.5x4",    Size = new Vector3(4f, 0.5f, 4f),   Col = 0, Kind = Kind.Structure },
            new PartDef { Name = "beam 0.5x0.5x4",  Size = new Vector3(0.5f, 0.5f, 4f), Col = 1, Kind = Kind.Structure },
            new PartDef { Name = "pillar 1x4",      Size = new Vector3(1f, 4f, 1f),     Col = 1, Kind = Kind.Structure, Cyl = true },
            new PartDef { Name = "CORE",            Size = new Vector3(1.5f, 1.5f, 1.5f), Col = 2, Kind = Kind.Core },
            new PartDef { Name = "weapon mount",    Size = new Vector3(1f, 1f, 1.6f),   Col = 3, Kind = Kind.Weapon },
            new PartDef { Name = "power room",      Size = new Vector3(2f, 2f, 2f),     Col = 4, Kind = Kind.Power },
            new PartDef { Name = "wheel",           Size = new Vector3(1.6f, 0.5f, 1.6f), Col = 5, Kind = Kind.Wheel, Cyl = true },
            new PartDef { Name = "driver seat",     Size = new Vector3(1f, 1f, 1f),     Col = 6, Kind = Kind.Seat },
        };
        static readonly Color[] Palette =
        {
            new Color(0.62f, 0.64f, 0.68f), new Color(0.45f, 0.47f, 0.52f), new Color(1.00f, 0.82f, 0.15f), new Color(0.88f, 0.30f, 0.25f),
            new Color(0.30f, 0.70f, 0.45f), new Color(0.20f, 0.20f, 0.22f), new Color(0.35f, 0.55f, 0.90f),
        };
        static readonly Color[] OctColors =
        {
            new Color(0.90f, 0.35f, 0.35f), new Color(0.95f, 0.65f, 0.25f), new Color(0.90f, 0.85f, 0.30f), new Color(0.45f, 0.80f, 0.35f),
            new Color(0.30f, 0.75f, 0.75f), new Color(0.35f, 0.50f, 0.90f), new Color(0.60f, 0.40f, 0.85f), new Color(0.85f, 0.45f, 0.70f),
        };
        static readonly string[] WeaponNames = { "rifle", "sword", "laser", "grenade", "hammer" };
        // 占位数值
        const float PartHp = 100f;              // 每个零件给所在建筑贡献的耐久；建筑总耐久平均分到各象限（总耐久守恒，BLD-19）
        const float TurretRange = 30f, TurretDamage = 40f, TurretInterval = 0.5f;
        const float BotHp = 300f, BotRange = 18f, BotDamage = 30f, BotInterval = 1f, BotSpeed = 4.5f, RunnerSpeed = 6f;
        const float PlayerShot = 150f;
        const float Arena = 60f;

        sealed class Part
        {
            public int Type, Weapon;
            public GameObject Go; public Renderer Rend; public Collider Col;
            public int Building = -1, Oct;      // Oct：核心序号 × 8 + 象限
            public bool Hidden, Scorched;
            public float Cool;
        }
        sealed class Building
        {
            public readonly List<Part> Parts = new List<Part>(), Cores = new List<Part>();
            public float[] Hp; public float HpMax; public bool Dead; public bool Grounded;
            public int Wheels, Seats, Weapons, Powers;
        }
        struct Bot { public Vector3 Pos; public float Hp, Cool; public bool Runner; }
        struct Tracer { public Vector3 A, B; public float Until; public int Col; }

        [Serializable] sealed class PartData { public int type; public Vector3 pos; public Quaternion rot; public int weapon; }
        [Serializable] sealed class Blueprint { public List<PartData> parts = new List<PartData>(); }

        readonly List<Part> parts = new List<Part>();
        readonly Dictionary<Collider, Part> byCollider = new Dictionary<Collider, Part>();
        readonly List<Building> buildings = new List<Building>();
        readonly List<Bot> bots = new List<Bot>();
        readonly List<Tracer> tracers = new List<Tracer>();
        bool dirty = true;

        Camera cam; float yaw, pitch = 15f;
        Vector3 camPos = new Vector3(0f, 6f, -18f);
        Material[] mats, octMats; Material darkMat, ghostMat, botMat, runnerMat, groundMat, tracerMat;
        Mesh cube;
        GameObject ghost; int ghostType; Quaternion ghostRot = Quaternion.identity; float ghostDist = 8f; bool ghostValid;
        int sel;
        bool testMode, showOct, physicsOn;
        readonly List<GameObject> physRoots = new List<GameObject>();
        Vector3[] savedPos; Quaternion[] savedRot;
        Part aimed;
        float testTime; bool testRunning; float destroyedAt = -1f, clearedAt = -1f; int kills, spawned;
        string msg = ""; float msgUntil;
        GUIStyle label;
        System.Random rng = new System.Random(4242);
        readonly Matrix4x4[] chunk = new Matrix4x4[1023];
        readonly List<Matrix4x4> botM = new List<Matrix4x4>(), runnerM = new List<Matrix4x4>(), tracerM = new List<Matrix4x4>();

        string BlueprintPath { get { return Path.Combine(Application.persistentDataPath, "blueprint_slot1.json"); } }

        void Say(string t) { msg = t; msgUntil = Time.unscaledTime + 4f; }

        Material Mat(Material baseMat, Color c)
        {
            var m = new Material(baseMat); m.enableInstancing = true;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            return m;
        }

        void Start()
        {
            Application.targetFrameRate = 60;
            cam = Camera.main;
            if (cam == null) { var go = new GameObject("Camera"); cam = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.68f, 0.80f);
            cam.fieldOfView = 55f; cam.nearClipPlane = 0.2f; cam.farClipPlane = 600f;
            if (FindAnyObjectByType<Light>() == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional; l.intensity = 1.2f; l.transform.rotation = Quaternion.Euler(55f, 30f, 0f); l.shadows = LightShadows.None;
            }
            RenderSettings.ambientLight = new Color(0.50f, 0.52f, 0.55f);
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var baseMat = Resources.Load<Material>("P0c/Lit");
            if (baseMat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                baseMat = new Material(sh);
            }
            mats = new Material[Palette.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = Mat(baseMat, Palette[i]);
            octMats = new Material[OctColors.Length];
            for (int i = 0; i < octMats.Length; i++) octMats[i] = Mat(baseMat, OctColors[i]);
            darkMat = Mat(baseMat, new Color(0.16f, 0.15f, 0.15f));
            ghostMat = Mat(baseMat, new Color(1f, 0.95f, 0.55f));
            botMat = Mat(baseMat, new Color(0.85f, 0.25f, 0.22f));
            runnerMat = Mat(baseMat, new Color(0.25f, 0.50f, 0.95f));
            groundMat = Mat(baseMat, new Color(0.30f, 0.38f, 0.30f));
            tracerMat = Mat(baseMat, new Color(1f, 0.9f, 0.4f));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.position = new Vector3(0f, -0.5f, 0f);
            ground.transform.localScale = new Vector3(Arena * 2f, 1f, Arena * 2f);
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            MakeGhost();
        }

        // ------------------------------------------------------------------ 零件
        GameObject MakeGo(int type, Vector3 pos, Quaternion rot)
        {
            var d = Defs[type];
            var go = GameObject.CreatePrimitive(d.Cyl ? PrimitiveType.Cylinder : PrimitiveType.Cube);
            go.name = d.Name;
            go.transform.SetPositionAndRotation(pos, rot);
            // Unity 的圆柱原型高 2、直径 1
            go.transform.localScale = d.Cyl ? new Vector3(d.Size.x, d.Size.y * 0.5f, d.Size.z) : d.Size;
            return go;
        }

        Part AddPart(int type, Vector3 pos, Quaternion rot, int weapon)
        {
            var go = MakeGo(type, pos, rot);
            var p = new Part { Type = type, Weapon = weapon, Go = go, Rend = go.GetComponent<Renderer>(), Col = go.GetComponent<Collider>() };
            parts.Add(p); byCollider[p.Col] = p; dirty = true;
            return p;
        }

        void RemovePart(Part p)
        {
            byCollider.Remove(p.Col); parts.Remove(p);
            p.Col.enabled = false; Destroy(p.Go); dirty = true;
        }

        void ClearAll()
        {
            for (int i = parts.Count - 1; i >= 0; i--) RemovePart(parts[i]);
            bots.Clear();
        }

        void MakeGhost()
        {
            if (ghost != null) Destroy(ghost);
            ghostType = sel;
            ghost = MakeGo(sel, Vector3.zero, ghostRot);
            ghost.name = "Ghost";
            ghost.GetComponent<Collider>().enabled = false;
            ghost.GetComponent<Renderer>().sharedMaterial = ghostMat;
        }

        /// <summary>零件沿某个方向的半厚度：粘合时让表面贴着表面，任意角度都成立（BLD-03）。</summary>
        static float Extent(Vector3 size, Quaternion rot, Vector3 n)
        {
            return (Mathf.Abs(Vector3.Dot(n, rot * Vector3.right)) * size.x + Mathf.Abs(Vector3.Dot(n, rot * Vector3.up)) * size.y + Mathf.Abs(Vector3.Dot(n, rot * Vector3.forward)) * size.z) * 0.5f;
        }

        /// <summary>按“是否贴在一起”把零件分成一栋栋建筑（BLD-18），给每个零件定象限（BLD-11、13、19）。</summary>
        void Rebuild()
        {
            dirty = false;
            Physics.SyncTransforms();
            int n = parts.Count;
            var parent = new int[n];
            var index = new Dictionary<Part, int>(n);
            for (int i = 0; i < n; i++) { parent[i] = i; index[parts[i]] = i; }
            Func<int, int> find = null;
            find = x => parent[x] == x ? x : (parent[x] = find(parent[x]));
            var touchGround = new bool[n];
            for (int i = 0; i < n; i++)
            {
                var p = parts[i]; var d = Defs[p.Type];
                var hits = Physics.OverlapBox(p.Go.transform.position, d.Size * 0.5f + Vector3.one * 0.06f, p.Go.transform.rotation);
                for (int h = 0; h < hits.Length; h++)
                {
                    Part o;
                    if (hits[h] == p.Col) continue;
                    if (byCollider.TryGetValue(hits[h], out o)) { int a = find(i), b = find(index[o]); if (a != b) parent[a] = b; }
                    else touchGround[i] = true; // 碰到的不是零件，就是地面
                }
            }
            buildings.Clear();
            var map = new Dictionary<int, Building>();
            for (int i = 0; i < n; i++)
            {
                int r = find(i);
                Building b;
                if (!map.TryGetValue(r, out b)) { b = new Building(); map[r] = b; buildings.Add(b); }
                var p = parts[i];
                p.Building = buildings.IndexOf(b);
                b.Parts.Add(p);
                if (touchGround[i]) b.Grounded = true;
                switch (Defs[p.Type].Kind)
                {
                    case Kind.Core: b.Cores.Add(p); break;
                    case Kind.Weapon: b.Weapons++; break;
                    case Kind.Power: b.Powers++; break;
                    case Kind.Wheel: b.Wheels++; break;
                    case Kind.Seat: b.Seats++; break;
                }
            }
            for (int bi = 0; bi < buildings.Count; bi++)
            {
                var b = buildings[bi];
                int cores = Mathf.Max(1, b.Cores.Count);
                b.Hp = new float[cores * 8];
                b.Dead = false;
                // 每个零件归属离得最近的核心（BLD-19）；每个核心名下那一组零件，以这组零件外包范围的中心为原点分八个象限。
                // 用外包中心而不用核心的位置：核心通常放在底层，以它为原点的话下面四个象限会是空的
                var owner = new int[b.Parts.Count];
                var bmin = new Vector3[cores]; var bmax = new Vector3[cores];
                for (int c = 0; c < cores; c++) { bmin[c] = Vector3.one * 1e9f; bmax[c] = Vector3.one * -1e9f; }
                for (int i = 0; i < b.Parts.Count; i++)
                {
                    Vector3 pp = b.Parts[i].Go.transform.position;
                    int ci = 0; float best = 1e9f;
                    for (int c = 0; c < b.Cores.Count; c++)
                    {
                        float dd = (b.Cores[c].Go.transform.position - pp).sqrMagnitude;
                        if (dd < best) { best = dd; ci = c; }
                    }
                    owner[i] = ci;
                    bmin[ci] = Vector3.Min(bmin[ci], pp); bmax[ci] = Vector3.Max(bmax[ci], pp);
                }
                var used = new bool[cores * 8];
                for (int i = 0; i < b.Parts.Count; i++)
                {
                    var p = b.Parts[i];
                    p.Hidden = false; p.Scorched = false;
                    Vector3 rel = p.Go.transform.position - (bmin[owner[i]] + bmax[owner[i]]) * 0.5f;
                    p.Oct = owner[i] * 8 + (rel.x >= 0f ? 1 : 0) + (rel.y >= 0f ? 2 : 0) + (rel.z >= 0f ? 4 : 0);
                    used[p.Oct] = true;
                }
                // 总耐久不变（BLD-19），平均分给有零件的象限；没有零件的象限不存在，耐久记为 0
                int usedCount = 0;
                for (int k = 0; k < used.Length; k++) if (used[k]) usedCount++;
                b.HpMax = b.Parts.Count * PartHp / Mathf.Max(1, usedCount);
                for (int k = 0; k < b.Hp.Length; k++) b.Hp[k] = used[k] ? b.HpMax : 0f;
            }
            for (int i = 0; i < n; i++) Look(parts[i]);
        }

        void Look(Part p)
        {
            var b = p.Building >= 0 && p.Building < buildings.Count ? buildings[p.Building] : null;
            p.Rend.enabled = !p.Hidden;
            if (b != null && (b.Dead || p.Scorched)) p.Rend.sharedMaterial = darkMat;
            else if (showOct && b != null && b.Cores.Count > 0) p.Rend.sharedMaterial = octMats[p.Oct % 8];
            else p.Rend.sharedMaterial = mats[Defs[p.Type].Col];
        }

        /// <summary>打中某个零件：伤害记在它所在的象限上。象限归零即被破坏（BLD-11、12）；全部象限被毁，设施才停工（BLD-14）。</summary>
        void Damage(Part p, float amount)
        {
            if (p.Building < 0 || p.Building >= buildings.Count) return;
            var b = buildings[p.Building];
            if (b.Cores.Count == 0) { Say("no core in this structure: it is not a building, so it takes no damage"); return; }
            if (b.Dead || b.Hp[p.Oct] <= 0f) return;
            b.Hp[p.Oct] -= amount;
            if (b.Hp[p.Oct] > 0f) return;
            b.Hp[p.Oct] = 0f;
            // 表现：这个象限的结构件大部分消失，剩下的烧黑，里面的功能件露出来（仍然挡路，不能进入）
            int seq = 0;
            for (int i = 0; i < b.Parts.Count; i++)
            {
                var q = b.Parts[i];
                if (q.Oct != p.Oct) continue;
                if (Defs[q.Type].Kind == Kind.Structure) { if (seq++ % 10 < 7) q.Hidden = true; else q.Scorched = true; }
                Look(q);
            }
            bool all = true;
            for (int k = 0; k < b.Hp.Length; k++) if (b.Hp[k] > 0f) all = false;
            if (all)
            {
                b.Dead = true;
                for (int i = 0; i < b.Parts.Count; i++) Look(b.Parts[i]);
                if (destroyedAt < 0f && testRunning) destroyedAt = testTime;
                Say("BUILDING DESTROYED: all octants down, facilities stop");
            }
            else Say("octant destroyed: walls gone, inside exposed, facilities still working");
        }

        bool Live(Part p)
        {
            if (p.Building < 0 || p.Building >= buildings.Count) return false;
            var b = buildings[p.Building];
            return !b.Dead && b.Cores.Count > 0 && b.Hp[p.Oct] > 0f;
        }

        /// <summary>一枪打出去，打中的第一个“所在象限还没被毁”的零件。已被毁的象限不再吸收伤害，子弹穿过去打后面的（占位做法，规则未定）。</summary>
        Part ShotHit(Vector3 from, Vector3 dir, float range, out Vector3 point)
        {
            point = from + dir * range;
            var hits = Physics.RaycastAll(new Ray(from, dir), range);
            Part best = null; float bd = 1e9f;
            for (int i = 0; i < hits.Length; i++)
            {
                Part p;
                if (!byCollider.TryGetValue(hits[i].collider, out p) || !Live(p)) continue;
                if (hits[i].distance < bd) { bd = hits[i].distance; best = p; point = hits[i].point; }
            }
            return best;
        }

        void RestoreDamage()
        {
            bots.Clear(); tracers.Clear();
            testRunning = false; testTime = 0f; destroyedAt = -1f; clearedAt = -1f; kills = 0; spawned = 0;
            dirty = true;
        }

        // ------------------------------------------------------------------ 蓝图（BLD-07）
        void SaveBlueprint()
        {
            var bp = new Blueprint();
            for (int i = 0; i < parts.Count; i++)
                bp.parts.Add(new PartData { type = parts[i].Type, pos = parts[i].Go.transform.position, rot = parts[i].Go.transform.rotation, weapon = parts[i].Weapon });
            try { File.WriteAllText(BlueprintPath, JsonUtility.ToJson(bp)); Say("blueprint saved: " + parts.Count + " parts"); }
            catch (Exception e) { Say("save failed: " + e.Message); }
        }

        void LoadBlueprint()
        {
            if (!File.Exists(BlueprintPath)) { Say("no saved blueprint yet (F5 saves one)"); return; }
            Blueprint bp;
            try { bp = JsonUtility.FromJson<Blueprint>(File.ReadAllText(BlueprintPath)); }
            catch (Exception e) { Say("load failed: " + e.Message); return; }
            ClearAll();
            for (int i = 0; i < bp.parts.Count; i++)
                if (bp.parts[i].type >= 0 && bp.parts[i].type < Defs.Length) AddPart(bp.parts[i].type, bp.parts[i].pos, bp.parts[i].rot, bp.parts[i].weapon);
            Say("blueprint loaded: " + parts.Count + " parts");
        }

        /// <summary>示例堡垒：四面墙、一个顶、核心、能源房、两个武器座。只为了不用手搭也能试验。</summary>
        void SampleFort()
        {
            ClearAll();
            var I = Quaternion.identity;
            for (int layer = 0; layer < 2; layer++)
                for (int i = -3; i <= 3; i++)
                {
                    float y = 1f + layer * 2f;
                    AddPart(0, new Vector3(i * 2f, y, -6f), I, 0); AddPart(0, new Vector3(i * 2f, y, 6f), I, 0);
                    if (i > -3 && i < 3) { AddPart(0, new Vector3(-6f, y, i * 2f), I, 0); AddPart(0, new Vector3(6f, y, i * 2f), I, 0); }
                }
            for (int ix = -1; ix <= 1; ix++)
                for (int iz = -1; iz <= 1; iz++)
                    AddPart(1, new Vector3(ix * 4f, 4.25f, iz * 4f), I, 0);
            AddPart(4, new Vector3(0f, 0.75f, 0f), I, 0);
            AddPart(3, new Vector3(0f, 2.75f, 0f), I, 0); // 柱子把核心和屋顶连成一体
            AddPart(6, new Vector3(3f, 1f, 3f), I, 0);
            AddPart(3, new Vector3(3f, 3f, 3f), I, 0);    // 柱子把能源房和屋顶连成一体（下端与能源房重叠 1 米，占位）
            AddPart(5, new Vector3(-4f, 5f, -4f), I, 0);
            AddPart(5, new Vector3(4f, 5f, 4f), I, 2);
            Say("sample fort placed");
        }

        // ------------------------------------------------------------------ 真实物理（BLD-16）
        void SetPhysics(bool on)
        {
            if (on == physicsOn) return;
            if (dirty) Rebuild();
            physicsOn = on;
            if (on)
            {
                savedPos = new Vector3[parts.Count]; savedRot = new Quaternion[parts.Count];
                for (int i = 0; i < parts.Count; i++) { savedPos[i] = parts[i].Go.transform.position; savedRot[i] = parts[i].Go.transform.rotation; }
                // 粘在一起的零件是一个刚体；没粘住的各自掉落
                for (int bi = 0; bi < buildings.Count; bi++)
                {
                    var b = buildings[bi];
                    Vector3 c = Vector3.zero;
                    for (int i = 0; i < b.Parts.Count; i++) c += b.Parts[i].Go.transform.position;
                    var root = new GameObject("Body");
                    root.transform.position = c / b.Parts.Count;
                    for (int i = 0; i < b.Parts.Count; i++) b.Parts[i].Go.transform.SetParent(root.transform, true);
                    var rb = root.AddComponent<Rigidbody>();
                    rb.mass = b.Parts.Count;
                    physRoots.Add(root);
                }
                Say("REAL PHYSICS ON: unsupported things fall, press P to put everything back");
            }
            else
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    parts[i].Go.transform.SetParent(null, true);
                    parts[i].Go.transform.SetPositionAndRotation(savedPos[i], savedRot[i]);
                }
                for (int i = 0; i < physRoots.Count; i++) Destroy(physRoots[i]);
                physRoots.Clear();
                dirty = true;
                Say("physics off: everything put back");
            }
        }

    }
}
