// 星系场景：低空飞行（STN-R40“低空是飞跃荒野的模式，也就是在星球表面探索游历，可以直接飞跃荒野进入邻近的产区”；
// STN-R49“低空飞行也需要玩家自己开船飞，找空地或者港口着陆”）。
// 贴着木卫三的表面飞：W 前进、S 减速后退、A D 或鼠标转向、Shift 加速；产区之间是荒野（只是景，WLD-06）。
// 飞到一个产区上空，船底下的标记说这里能不能落——空地（绿）、港口的台面（青）、落不了（红）；点“降落”（或回车），落在哪由服务器按同一个函数再定一遍。
// 产区里的东西照真实比例画（零件一块一个方块、港口的台面、水、天然障碍）；船和高度也照这个比例。数值都是占位。
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using StarStaker.Sim;
using SimTerrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class StarSystemApp
    {
        const float LowAlt = 1.6f, LowSpeed = 1.5f, LowBoost = 3f, LowTurn = 1.6f;   // 高度、速度（星球上的单位每秒）、Shift 的倍数、转向（弧度每秒）
        const int LowWater = 24;   // 水面按 24×24 格画

        /// <summary>低空飞到一个产区上空、选了落点降落：第几号、产区里的坐标（米）。</summary>
        public Action<ZoneId, float, float> OnLandAt;
        /// <summary>自己那一号产区的规则集（地貌、种子、立着的那一座）：低空飞到它上空时用来判断哪里能落。别的号按 ColonyWorld。</summary>
        [NonSerialized] public MatchRuleSet MyRules;
        /// <summary>从低空开始（从产区的运输船选“低空”）：在 StartZone 那个产区上空、产区里的这一点。</summary>
        public bool StartLow; public float StartX, StartZ;

        Vector3 lowDir = Vector3.up, lowFwd = Vector3.forward;   // 船在星球上的位置（方向）与船头（都在星球自己的坐标里，不含自转）
        int lowZone = -1; Vec2 lowAt; ShipLandingKind lowKind;    // 船底下是第几号产区、产区里的哪一点、这里能不能落
        readonly Dictionary<ZoneId, SimTerrain> zoneGround = new Dictionary<ZoneId, SimTerrain>();
        readonly List<Vector3> wildDir = new List<Vector3>(); readonly List<float> wildSize = new List<float>(); int wildBody = -1;
        float zoneSize = -1f;

        float ZoneSize { get { if (zoneSize < 0f) zoneSize = ZoneState.Rules(Landform.Plain, 0).ArenaSize; return zoneSize; } }
        Quaternion PatchRot(Zone z) { return Quaternion.FromToRotation(Vector3.up, z.Dir) * Quaternion.Euler(0f, z.Spin, 0f); }

        /// <summary>进低空：在这个天体的第 zi 个产区上空、产区里的 (x, z) 处（米）。</summary>
        void EnterLow(int body, int zi, float x, float z)
        {
            var b = bodies[body]; var zn = b.Zones[zi];
            float k = Patch / ZoneSize;
            Vector3 local = PatchRot(zn) * new Vector3((x / ZoneSize - 0.5f) * Patch, 0f, (z / ZoneSize - 0.5f) * Patch);
            lowDir = (zn.Dir * b.R + local).normalized;
            lowFwd = Vector3.ProjectOnPlane(PatchRot(zn) * Vector3.right, lowDir).normalized;
            orbitBody = body; mode = Mode.Low; selZone = -1;
            if (wildBody != body) { wildDir.Clear(); wildSize.Clear(); wildBody = body; MakeWilds(b); }
            Say(L("low altitude: drag to fly over the wilds to another zone; find open ground or a port and press Land", "低空：按住拖动飞越荒野去别的产区；找空地或者港口，点“降落”"));
        }

        /// <summary>荒野里的景（WLD-06 只是景，进不去）：散在产区之间的石头、冰丘，占位。</summary>
        void MakeWilds(Body b)
        {
            var rng = new System.Random(77);
            float keep = Mathf.Cos(0.75f * Patch / b.R);
            int guard = 0;
            while (wildDir.Count < 2600 && guard++ < 40000)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude < 0.01f || d.sqrMagnitude > 1f) continue;
                d.Normalize();
                bool inZone = false;
                for (int i = 0; i < b.Zones.Length; i++) if (Vector3.Dot(b.Zones[i].Dir, d) > keep) { inZone = true; break; }
                if (inZone) continue;
                wildDir.Add(d); wildSize.Add(0.15f + (float)rng.NextDouble() * 0.7f);
            }
        }

        SimTerrain GroundOf(ZoneId slot)
        {
            SimTerrain t;
            if (zoneGround.TryGetValue(slot, out t)) return t;
            try
            {
                var rules = slot == MyZone && MyRules != null ? MyRules : MatchRuleSet.Create(ColonyWorld.RuleName(slot));
                t = new SimTerrain(rules.ArenaSize); t.LoadZone(rules);
            }
            catch (Exception e) { Debug.LogWarning("[star system] zone " + slot + " could not be built for the low flight: " + e.Message); t = null; }
            zoneGround[slot] = t;
            return t;
        }

        void LowStep(Keyboard kb, Vector2 md, float dt)
        {
            var b = bodies[orbitBody];
            float turn = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
            float thr = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 0.5f : 0f);
            // 按住拖（手机上是手指）：像摇杆一样，离按下那一点往上拖是往前飞、往下是后退，左右是转弯；拖得越远越快（TPL-R60）
            if (dragging && Mouse.current != null)
            {
                Vector2 off = (Mouse.current.position.ReadValue() - dragFrom) / Mathf.Max(1f, Screen.height * 0.15f);
                off = Vector2.ClampMagnitude(off, 1f);
                if (off.magnitude > 0.1f) { thr = Mathf.Clamp(thr + off.y, -0.5f, 1f); turn = Mathf.Clamp(turn + off.x, -1f, 1f); }
            }
            lowFwd = Quaternion.AngleAxis(turn * LowTurn * dt * Mathf.Rad2Deg + md.x * 0.15f, lowDir) * lowFwd;   // 键盘和拖动按速度转
            float ang = thr * LowSpeed * (kb.leftShiftKey.isPressed ? LowBoost : 1f) * dt / b.R * Mathf.Rad2Deg;
            var move = Quaternion.AngleAxis(ang, Vector3.Cross(lowDir, lowFwd));
            lowDir = (move * lowDir).normalized; lowFwd = Vector3.ProjectOnPlane(move * lowFwd, lowDir).normalized;

            // 船底下是哪个产区、产区里的哪一点、能不能落
            lowZone = -1; lowKind = ShipLandingKind.None;
            for (int i = 0; i < b.Zones.Length; i++)
            {
                var zn = b.Zones[i];
                if (Vector3.Dot(zn.Dir, lowDir) < 0.9f) continue;
                Vector3 local = Quaternion.Inverse(PatchRot(zn)) * (lowDir * b.R / Mathf.Max(0.2f, Vector3.Dot(zn.Dir, lowDir)) - zn.Dir * b.R);   // 船正下方那一点落在这块地的平面上的位置
                if (Mathf.Abs(local.x) > Patch * 0.5f || Mathf.Abs(local.z) > Patch * 0.5f) continue;
                lowZone = i; lowAt = new Vec2((local.x / Patch + 0.5f) * ZoneSize, (local.z / Patch + 0.5f) * ZoneSize);
                var ground = GroundOf(b.IdOf(i));
                if (ground != null) lowKind = ground.LandingAt(lowAt);
                break;
            }
            bool land = askLowLand, up = askLowUp; askLowLand = askLowUp = false;   // 底下的按钮（LowButtons）
            if ((kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || land) && lowZone >= 0)
            {
                if (lowKind == ShipLandingKind.None) Say(L("cannot land here: find open ground or a port", "这里落不了：找空地或者港口"));
                else if (Hosted && OnLandAt != null) { OnLandAt(bodies[orbitBody].IdOf(lowZone), lowAt.X, lowAt.Z); return; }
                else Say("landing is played in the game (open this scene from the game)");
            }
            if (kb.oKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame || up)
            {
                // 升到轨道上：镜头对着船底下这一带
                Vector3 zd = Spin(b) * lowDir;
                mode = Mode.Orbit; selZone = -1;
                orbitYaw = Mathf.Atan2(zd.x, zd.z) * Mathf.Rad2Deg; orbitPitch = Mathf.Asin(Mathf.Clamp(zd.y, -1f, 1f)) * Mathf.Rad2Deg;
                Say(L("up in orbit", "升到轨道上"));
            }
        }

        void LowCamera()
        {
            var b = bodies[orbitBody]; var spin = Spin(b);
            Vector3 up = spin * lowDir, fwd = spin * lowFwd, p = b.Pos + up * (b.R + LowAlt);
            Vector3 eye = p - fwd * 3.2f + up * 1.5f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(p + fwd * 2.5f - eye, up));
            cam.fieldOfView = 60f; cam.nearClipPlane = 0.05f;
        }

        /// <summary>低空画的东西：荒野的景、附近产区里照真实比例的零件与水、船、船底下的落点标记。</summary>
        void DrawLow(Body b)
        {
            var spin = Spin(b);
            Vector3 upW = spin * lowDir, fwdW = spin * lowFwd, ship = b.Pos + upW * (b.R + LowAlt);
            // 荒野：只画船附近的
            tmpM.Clear();
            for (int i = 0; i < wildDir.Count; i++)
            {
                if (Vector3.Dot(wildDir[i], lowDir) < 0.75f) continue;
                Vector3 d = spin * wildDir[i]; float s = wildSize[i];
                tmpM.Add(Matrix4x4.TRS(b.Pos + d * (b.R + s * 0.3f), Quaternion.FromToRotation(Vector3.up, d), new Vector3(s, s * 0.8f, s)));
            }
            DrawList(cube, tmpM, Mat(new Color(0.62f, 0.68f, 0.74f)));
            // 附近的产区：照真实比例
            float k = Patch / ZoneSize;
            for (int i = 0; i < b.Zones.Length; i++)
            {
                var zn = b.Zones[i];
                if (Vector3.Dot(zn.Dir, lowDir) < 0.86f) continue;
                Vector3 d = spin * zn.Dir, centre = b.Pos + d * (b.R + 0.5f);
                var rot = spin * PatchRot(zn);
                if (zn.Outline != null)
                {
                    // 堡垒的粗略轮廓（ZoneOutline 的 16×16 格，TPL-R38“不需要那么精确”），照真实比例：一格一个方块，港口那几格画成停机坪
                    int n = ZoneOutline.Grid; float cellM = ZoneSize / n;
                    for (int z = 0; z < n; z++)
                        for (int x = 0; x < n; x++)
                        {
                            byte c = zn.Outline[z * n + x];
                            if (c == 0) continue;
                            bool port = c == ZoneOutline.Port;
                            float s = cellM * k * 0.92f, h = Mathf.Max(0.04f, ZoneOutline.Height(c) * k);
                            Vector3 at = centre + rot * new Vector3(((x + 0.5f) * cellM - ZoneSize * 0.5f) * k, h * 0.5f, ((z + 0.5f) * cellM - ZoneSize * 0.5f) * k);
                            DrawOne(cube, Matrix4x4.TRS(at, rot, new Vector3(s, h, s)), port ? Mat(new Color(0.25f, 0.62f, 0.68f)) : Mat(new Color(0.62f, 0.64f, 0.68f)));
                            if (port) DrawOne(cube, Matrix4x4.TRS(at + rot * Vector3.up * (h * 0.5f + 0.005f), rot, new Vector3(s * 0.45f, 0.01f, s * 0.7f)), goldMat);   // 停机坪的标志（占位：一块黄的）
                        }
                }
                if (i != lowZone) continue;
                // 船底下的这个产区：水、天然障碍（建好了场地才有）
                var ground = GroundOf(b.IdOf(i));
                if (ground == null) continue;
                float cell = ZoneSize / LowWater;
                tmpM.Clear();
                if (ground.WaterLevel != SimTerrain.NoWater)
                    for (int z = 0; z < LowWater; z++)
                        for (int x = 0; x < LowWater; x++)
                            if (ground.FieldHeight((x + 0.5f) * cell, (z + 0.5f) * cell) < ground.WaterLevel)
                                tmpM.Add(Matrix4x4.TRS(centre + rot * new Vector3(((x + 0.5f) * cell - ZoneSize * 0.5f) * k, 0.01f, ((z + 0.5f) * cell - ZoneSize * 0.5f) * k), rot, new Vector3(cell * k, 0.02f, cell * k)));
                DrawList(cube, tmpM, Mat(new Color(0.22f, 0.45f, 0.80f)));
                tmpM.Clear();
                foreach (var o in ground.Obstacles)
                    tmpM.Add(Matrix4x4.TRS(centre + rot * new Vector3(((o.MinX + o.MaxX) * 0.5f - ZoneSize * 0.5f) * k, 0.03f, ((o.MinZ + o.MaxZ) * 0.5f - ZoneSize * 0.5f) * k), rot, new Vector3(Mathf.Max(0.04f, (o.MaxX - o.MinX) * k), 0.06f, Mathf.Max(0.04f, (o.MaxZ - o.MinZ) * k))));
                DrawList(cube, tmpM, Mat(new Color(0.35f, 0.33f, 0.30f)));
            }
            // 船（照这里的比例：14 米长）和船底下的落点标记
            var shipRot = Quaternion.LookRotation(fwdW, upW);
            DrawOne(cube, Matrix4x4.TRS(ship, shipRot, new Vector3(0.13f, 0.08f, 0.26f)), shipMat);
            DrawOne(cube, Matrix4x4.TRS(ship - fwdW * 0.06f, shipRot, new Vector3(0.34f, 0.02f, 0.1f)), shipMat);
            if (lowZone >= 0)
            {
                Color c = lowKind == ShipLandingKind.OpenGround ? new Color(0.3f, 0.95f, 0.4f) : lowKind == ShipLandingKind.Port ? new Color(0.3f, 0.9f, 0.95f) : new Color(0.95f, 0.25f, 0.2f);
                Vector3 under = b.Pos + upW * (b.R + 0.56f);
                for (int q = 0; q < 4; q++)
                {
                    var r2 = shipRot * Quaternion.Euler(0f, q * 90f, 0f);
                    DrawOne(cube, Matrix4x4.TRS(under + r2 * Vector3.forward * 0.2f, r2, new Vector3(0.44f, 0.02f, 0.04f)), UnlitMat(c));
                }
            }
        }

        readonly Dictionary<int, Material> unlitMats = new Dictionary<int, Material>();
        Material UnlitMat(Color c)
        {
            int key = ((int)(c.r * 255f) << 16) | ((int)(c.g * 255f) << 8) | (int)(c.b * 255f);
            Material m;
            if (unlitMats.TryGetValue(key, out m)) return m;
            m = new Material(whiteMat);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            unlitMats[key] = m;
            return m;
        }

        /// <summary>游戏给的：这一号产区归谁（0 没有主人，1 我占下来的，2 别人占下来的）、是不是正有人在占领（STN-R51）。不给就都当没有。</summary>
        public Func<ZoneId, int> OwnerOf; public Func<ZoneId, bool> BeingClaimed;

        /// <summary>界面上说这一号是谁的。</summary>
        string WhoText(ZoneId slot)
        {
            if (ColonyWorld.IsPlaceholder(slot)) return L("someone else's zone (placeholder)", "别人的产区（占位）");
            if (ColonyWorld.IsNative(slot) && (OwnerOf == null || OwnerOf(slot) == 0)) return L("nobody's, with a NATIVE FORTRESS on it", "无主产区，上面有土著堡垒");
            int owner = OwnerOf != null ? OwnerOf(slot) : 0;
            if (owner == 1) return L("YOUR ZONE", "你的产区");
            if (owner == 2) return L("someone else's zone", "别人的产区");
            if (BeingClaimed != null && BeingClaimed(slot)) return L("being claimed by a player right now", "正有玩家在占领");
            return L("empty land, nobody's: register at your ship to claim it", "没人的空地：落地后在船边向空间站登记才能占领");
        }

        /// <summary>低空时界面上的那几行。</summary>
        Vector2 dragFrom;              // 低空按住拖动时按下的那一点（屏幕像素）
        bool askLowLand, askLowUp;     // 低空底下的按钮按了（下一帧 LowStep 里做，和按键同一段）

        /// <summary>低空底下两个按钮：降落、回轨道（TPL-R60）。界面坐标（OnGUI 已经按缩放换算过）。</summary>
        void LowButtons(float w, float h)
        {
            float bw = 180f, by = h - 74f, bx = w * 0.5f - bw - 5f;
            GUI.enabled = lowZone >= 0 && lowKind != ShipLandingKind.None;
            if (GUI.Button(new Rect(bx, by, bw, 40f), L("land here", "降落"))) askLowLand = true;
            GUI.enabled = true;
            if (GUI.Button(new Rect(bx + bw + 10f, by, bw, 40f), L("up to orbit", "回轨道"))) askLowUp = true;
        }

        void LowGui(ref float y)
        {
            Line(ref y, L("drag to fly that way (or W A S D), Shift faster   <b>buttons below: land, up to orbit</b> (Enter, O)", "按住拖动往那边飞（或 W A S D），Shift 加速   <b>底下的按钮：降落、回轨道</b>（回车、O）"));
            if (lowZone < 0) { Line(ref y, L("over the wilds (scenery only): fly on to a zone", "荒野上空（只是景，进不去）：往前飞到一个产区")); return; }
            string who = WhoText(bodies[orbitBody].IdOf(lowZone));
            var zn = bodies[orbitBody].Zones[lowZone];
            Line(ref y, L("zone ", "产区 ") + (lowZone + 1) + L(": <b>", "：<b>") + (TextFont != null ? LandNamesZh[zn.Landform] : LandNames[zn.Landform]) + "</b>   <b>" + who + "</b>");
            Line(ref y, lowKind == ShipLandingKind.OpenGround ? L("<b>open ground here: you can land</b>", "<b>这里是空地：可以降落</b>")
                : lowKind == ShipLandingKind.Port ? L("<b>over the port: you can land on its deck</b>", "<b>港口上空：可以降落在港口的高台上</b>")
                : L("cannot land here (water, buildings, rocks or the edge): find open ground or a port", "这里落不了（水、建筑、石头或者太靠边）：找空地或者港口"));
        }
    }
}
