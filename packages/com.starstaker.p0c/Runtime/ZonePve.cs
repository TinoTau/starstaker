// P1k 主动 PvE 对局的第一版（PVE-01 至 PVE-12）：在产区测试场里按 P 开始一局 15 分钟的 PvE。
// 节奏参考“吸血鬼幸存者”：小怪越来越多，每 3 分钟一只精英，最后 3 分钟出首领；打死首领立即结束，否则首领撤退、外墙随机损伤。
// 单机、不走联网模拟核心；所有血量、伤害、数量都是占位数字，用来测节奏（用户 2026-12-08：“没有明确的先用占位数字做一版出来测试”）。
// 操作：P 开始或结束对局；逗号、句号调文明等级 1 到 5；左键射击；H 把信标放到准星处（要在己方机器人或堡垒旁边）。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Landform = StarStaker.Sim.Landform; // 地貌的种类定义在模拟核心里

namespace StarStaker.P0c
{
    public sealed partial class ZoneTestApp
    {
        const float MatchTime = 900f, EliteEvery = 180f, BossAt = 720f; // 15 分钟；精英 3 分钟一只；最后 3 分钟出首领
        const int RobotCap = 50, PodSize = 10;                         // GDD-06-R001.2、CR-002：最多 50 台，每满 10 台发一个运兵舱
        const float OctantHp = 2000f;                                  // 占位：约 20 只小怪围攻 20 秒打掉一个象限（PVE-08）
        const float SmallDps = 5f, PlayerShield = 300f, PlayerRegen = 6f;

        struct Mob { public Vector3 Pos; public float Hp, Cool, Skill; public int Kind; } // 0 小怪 1 飞行 2 精英 3 首领 4 投射
        struct Animal { public Vector3 Pos; public bool High; public float Near, Need, Life; }
        struct Shot { public Vector3 A, B; public float Until; public int Col; }

        bool pveOn, pveOver; float pveT; int civLevel = 1, kills, elitesOut, captured, capturedHigh;
        bool bossOut, bossDead; string pveResult = "";
        readonly List<Mob> mobs = new List<Mob>();
        readonly List<Animal> animals = new List<Animal>();
        readonly List<Shot> shots = new List<Shot>();
        readonly float[] octHp = new float[8];
        readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
        int gridCount = -1; Vector3 fortCentre; bool fortDown;
        float spawnAcc, shield = PlayerShield, downUntil, fireCool, robotAcc, nextAnimal = 45f;
        int podWaiting; Vector3 beacon; bool beaconSet;

        const float CivMul = 1f; // 文明等级不提高数值，只改变怪物的行为方式（PVE-10）
        int squadSide; float squadUntil, squadAt; bool pveFlooded;
        static float MobRadius(int kind) { return kind == 3 ? 3.2f : kind == 2 ? 1.3f : 0.6f; }

        void PveKeys(Keyboard kb)
        {
            if (kb.pKey.wasPressedThisFrame) { if (pveOn) PveEnd("对局中止"); else PveStart(); }
            if (!pveOn && kb.commaKey.wasPressedThisFrame) civLevel = Mathf.Max(1, civLevel - 1);
            if (!pveOn && kb.periodKey.wasPressedThisFrame) civLevel = Mathf.Min(5, civLevel + 1);
            if (pveOn && kb.hKey.wasPressedThisFrame && aimValid)
            {
                // 信标只能放在堡垒或己方机器人附近（GDD-06-R054）
                bool ok = (aimPoint - fortCentre).magnitude < 60f;
                for (int i = 0; i < robots.Count && !ok; i++) if ((robots[i].Pos - aimPoint).magnitude < 20f) ok = true;
                if (ok) { beacon = aimPoint; beaconSet = true; Say("beacon placed: the next pod lands here"); }
                else Say("beacons must be next to the fortress or to your own robots");
            }
        }

        void PveStart()
        {
            if (land.Kind == Landform.Flat) { landIdx = 1; Regenerate(); } // 平地没有招牌事件：换成平原，让地貌事件参与对局（PVE-13）
            if (PlacedCount() == 0) FillCity(); // 没有堡垒就先铺一座
            pveFlooded = false; squadUntil = 0f;
            mobs.Clear(); animals.Clear(); shots.Clear(); robots.Clear();
            pveOn = true; pveOver = false; pveT = 0f; kills = 0; elitesOut = 0; bossOut = false; bossDead = false; pveResult = "";
            spawnAcc = 0f; shield = PlayerShield; downUntil = 0f; robotAcc = 0f; podWaiting = 0; beaconSet = false; nextAnimal = 45f; captured = 0; capturedHigh = 0;
            for (int k = 0; k < 8; k++) octHp[k] = OctantHp;
            fortDown = false; gridCount = -1;
            clock = 0f; clockOn = true; clockMul = 1; // 地貌的招牌事件按对局时间走（WLD-118）
            Say("PvE match started: civilisation level " + civLevel);
        }

        void PveEnd(string result)
        {
            pveOn = false; pveOver = true; pveResult = result; clockOn = false;
            mobs.Clear(); animals.Clear();
        }

        int OctOf(Vector3 c) { return (c.x >= fortCentre.x ? 1 : 0) + (c.y >= fortCentre.y ? 2 : 0) + (c.z >= fortCentre.z ? 4 : 0); }
        static long Key(int cx, int cz) { return ((long)(cx + 4096) << 20) | (uint)(cz + 4096); }

        /// <summary>把堡垒的方块放进 16 米的网格，怪物只查自己脚下那一格；同时算出堡垒中心（八象限的原点，PVE-07）。</summary>
        void RebuildGrid()
        {
            grid.Clear(); gridCount = blocks.Count;
            Vector3 mn = Vector3.one * 1e9f, mx = Vector3.one * -1e9f; int n = 0;
            for (int i = 0; i < blocks.Count; i++)
            {
                var b = blocks[i];
                if (!b.Natural) { mn = Vector3.Min(mn, b.Min); mx = Vector3.Max(mx, b.Max); n++; }
                for (int cx = Mathf.FloorToInt((b.Min.x - 3f) / 16f); cx <= Mathf.FloorToInt((b.Max.x + 3f) / 16f); cx++)
                    for (int cz = Mathf.FloorToInt((b.Min.z - 3f) / 16f); cz <= Mathf.FloorToInt((b.Max.z + 3f) / 16f); cz++)
                    {
                        List<int> l; long key = Key(cx, cz);
                        if (!grid.TryGetValue(key, out l)) { l = new List<int>(); grid[key] = l; }
                        l.Add(i);
                    }
            }
            if (n > 0 && (pveT <= 0.05f || fortCentre == Vector3.zero)) fortCentre = (mn + mx) * 0.5f; // 象限的原点在开局时定下，之后不随损毁移动
        }

        /// <summary>这个位置够得着的、所在象限还没被毁的方块；没有则为 -1。</summary>
        int BlockNear(Vector3 p, float reach)
        {
            List<int> l;
            if (!grid.TryGetValue(Key(Mathf.FloorToInt(p.x / 16f), Mathf.FloorToInt(p.z / 16f)), out l)) return -1;
            for (int k = 0; k < l.Count; k++)
            {
                int i = l[k]; if (i >= blocks.Count) continue;
                var b = blocks[i];
                if (b.Natural || p.x < b.Min.x - reach || p.x > b.Max.x + reach || p.z < b.Min.z - reach || p.z > b.Max.z + reach) continue;
                if (octHp[OctOf((b.Min + b.Max) * 0.5f)] > 0f) return i;
            }
            return -1;
        }

        /// <summary>地面怪物能不能从 from 走到 to（PVE-11、WLD-47）：深水过不去，陡坡和崖壁上下不了，天然障碍穿不过。</summary>
        bool Passable(Vector3 from, Vector3 to)
        {
            float h0 = land.HeightAt(from.x, from.z), h1 = land.HeightAt(to.x, to.z);
            if (land.Water - h1 > ZoneLandform.DeepDepth) return false;
            float d = new Vector2(to.x - from.x, to.z - from.z).magnitude;
            if (d > 1e-4f && Mathf.Abs(h1 - h0) / d > 1.1f) return false;
            List<int> l;
            if (grid.TryGetValue(Key(Mathf.FloorToInt(to.x / 16f), Mathf.FloorToInt(to.z / 16f)), out l))
                for (int k = 0; k < l.Count; k++)
                {
                    int i = l[k]; if (i >= blocks.Count) continue;
                    var b = blocks[i];
                    if (b.Natural && b.Min.y < h1 + 2f && to.x > b.Min.x && to.x < b.Max.x && to.z > b.Min.z && to.z < b.Max.z) return false;
                }
            return true;
        }

        /// <summary>朝目标走一步；正前方走不通就向两侧偏着绕。飞行的不受地形限制。</summary>
        Vector3 StepToward(Vector3 p, Vector3 goal, float dist, bool fly)
        {
            Vector3 to = goal - p; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) return p;
            to.Normalize();
            if (fly) return p + to * dist;
            for (int k = 0; k < 7; k++)
            {
                float ang = k == 0 ? 0f : (k % 2 == 1 ? 1f : -1f) * (35f * ((k + 1) / 2));
                Vector3 q = p + Quaternion.Euler(0f, ang, 0f) * to * dist;
                if (Passable(p, q)) return q;
            }
            return p;
        }

        /// <summary>怪物的进攻目标点。文明 4 级起会找堡垒最薄弱的一面打（PVE-10，行为为提案）。</summary>
        Vector3 AssaultGoal()
        {
            if (civLevel < 4) return fortCentre;
            int weak = -1; float wh = 1e9f;
            for (int k = 0; k < 8; k++) if (octHp[k] > 0f && octHp[k] < wh) { wh = octHp[k]; weak = k; }
            if (weak < 0) return fortCentre;
            float off = Size * 0.22f;
            return fortCentre + new Vector3((weak & 1) != 0 ? off : -off, 0f, (weak & 4) != 0 ? off : -off);
        }

        void DamageFort(int block, float amount)
        {
            int oct = OctOf((blocks[block].Min + blocks[block].Max) * 0.5f);
            if (octHp[oct] <= 0f) return;
            octHp[oct] -= amount;
            if (octHp[oct] > 0f) return;
            octHp[oct] = 0f;
            // 象限被毁：这一块的外墙大部分消失，里面的设施露出来但照常工作（BLD-12、14）
            int seq = 0;
            for (int i = blocks.Count - 1; i >= 0; i--)
            {
                var b = blocks[i];
                if (b.Natural || b.Col != 0 || OctOf((b.Min + b.Max) * 0.5f) != oct) continue;
                if (seq++ % 10 < 7) blocks.RemoveAt(i);
            }
            staticDirty = true; gridCount = -1;
            fortDown = true; for (int k = 0; k < 8; k++) if (octHp[k] > 0f) fortDown = false;
            Say(fortDown ? "ALL OCTANTS DOWN: facilities stop, no more robots" : "an octant has fallen: walls gone, inside exposed");
        }

        void SpawnMob(int kind)
        {
            float half = Size * 0.5f - 2f;
            Vector3 p = Vector3.zero;
            for (int tries = 0; tries < 10; tries++)
            {
                int side; float t;
                if (civLevel >= 3)
                {
                    // 文明 3 级起成队进攻：一段时间内集中从同一侧的一段边界进来（PVE-10，提案）
                    if (pveT >= squadUntil) { squadUntil = pveT + 25f; squadSide = rng.Next(4); squadAt = (float)rng.NextDouble() * 1.4f - 0.7f; }
                    side = squadSide; t = Mathf.Clamp(squadAt + ((float)rng.NextDouble() - 0.5f) * 0.25f, -1f, 1f);
                }
                else { float a = (float)rng.NextDouble() * 4f; side = (int)a; t = (a - side) * 2f - 1f; }
                p = side == 0 ? new Vector3(t * half, 0f, -half) : side == 1 ? new Vector3(t * half, 0f, half) : side == 2 ? new Vector3(-half, 0f, t * half) : new Vector3(half, 0f, t * half);
                // 不会飞的只能从陆路连通的地方进来（WLD-47）：出生点不能在深水里
                if (kind == 1 || land.Water - land.HeightAt(p.x, p.z) <= ZoneLandform.DeepDepth) break;
            }
            float hp = kind == 3 ? 15000f : kind == 2 ? 1500f : kind == 1 ? 40f : kind == 4 ? 45f : 60f;
            mobs.Add(new Mob { Pos = p, Hp = hp, Kind = kind, Skill = 6f });
        }

        void HurtPlayer(float amount)
        {
            if (now() < downUntil) return;
            shield -= amount;
            if (shield <= 0f) { shield = 0f; downUntil = now() + 5f; Say("you are down: back at the fortress in 5 s"); }
        }
        float now() { return Time.unscaledTime; }

        void PveStep(float dt, Mouse mouse)
        {
            for (int i = shots.Count - 1; i >= 0; i--) if (now() > shots[i].Until) shots.RemoveAt(i);
            if (!pveOn) return;
            if (gridCount != blocks.Count) RebuildGrid();
            pveT += dt;
            float half = Size * 0.5f;

            // 玩家：护盾恢复；倒下 5 秒后回到堡垒（占位）
            if (downUntil > 0f && now() >= downUntil) { downUntil = 0f; shield = PlayerShield; pos = new Vector3(fortCentre.x, 40f, fortCentre.z); velY = 0f; }
            if (downUntil <= 0f) shield = Mathf.Min(PlayerShield, shield + PlayerRegen * dt);

            // 刷怪：越往后越密（占位：每秒 1.5 只起，每分钟多 1.2 只；同时最多 320 只）
            spawnAcc += (1.5f + pveT / 60f * 1.2f) * dt;
            while (spawnAcc >= 1f)
            {
                spawnAcc -= 1f;
                if (mobs.Count >= 320) continue;
                // 群岛平时只有飞行怪物，退潮连通的 3 分钟里才有地面怪物；遗迹平时只有地面怪物，破顶后才有飞行的（WLD-96、97、116、117）
                bool groundOnly = land.Kind == Landform.Ruins && !roofBroken, flyOnly = land.Kind == Landform.Archipelago && !(pveT >= 600f && pveT < 780f);
                int kind = flyOnly ? 1 : groundOnly ? 0 : rng.Next(4) == 0 ? 1 : 0;
                if (kind == 0 && civLevel >= 2 && rng.Next(4) == 0) kind = 4; // 文明 2 级起出现投射角色
                SpawnMob(kind);
            }
            if (pveT >= (elitesOut + 1) * EliteEvery && pveT < BossAt) { elitesOut++; int n = civLevel >= 5 ? 3 : 1; for (int q = 0; q < n; q++) SpawnMob(2); Say(n > 1 ? "an ELITE SQUAD has entered the zone" : "an ELITE has entered the zone"); } // 文明 5 级精英成队出现
            if (!bossOut && pveT >= BossAt) { bossOut = true; SpawnMob(3); Say("THE CHIEF HAS ARRIVED: kill it before the match ends"); }

            // 射击：左键，打中视线上最近的怪
            fireCool -= dt;
            if (downUntil <= 0f && !overview && Cursor.lockState == CursorLockMode.Locked && mouse != null && mouse.leftButton.isPressed && fireCool <= 0f)
            {
                fireCool = 0.15f;
                Vector3 o = cam.transform.position, d = cam.transform.forward; int best = -1; float bt = 90f;
                for (int i = 0; i < mobs.Count; i++)
                {
                    Vector3 c = mobs[i].Pos + Vector3.up * MobRadius(mobs[i].Kind); float t = Vector3.Dot(c - o, d);
                    if (t < 0f || t > bt) continue;
                    if ((o + d * t - c).magnitude < MobRadius(mobs[i].Kind) + 0.5f) { bt = t; best = i; }
                }
                shots.Add(new Shot { A = pos + Vector3.up * 1.4f, B = o + d * bt, Until = now() + 0.06f, Col = ColGold });
                if (best >= 0) { var m = mobs[best]; m.Hp -= 25f; mobs[best] = m; }
            }

            // 机器人：车间持续生产，每满 10 台发一个运兵舱到信标（CR-002）；堡垒全毁后停产
            if (!fortDown && robots.Count + podWaiting < RobotCap) { robotAcc += dt / 2f; if (robotAcc >= 1f) { robotAcc -= 1f; podWaiting++; } }
            if (podWaiting >= PodSize || (podWaiting > 0 && robots.Count + podWaiting >= RobotCap))
            {
                Vector3 at = beaconSet ? beacon : fortCentre + new Vector3(0f, 0f, -70f);
                for (int i = 0; i < podWaiting; i++)
                    robots.Add(new Robot { Pos = at + new Vector3((i % 5 - 2) * 2f, 0f, (i / 5) * 2f), Target = at, Hp = 160f });
                podWaiting = 0; Say("a drop pod has landed with robots");
            }
            for (int i = robots.Count - 1; i >= 0; i--)
            {
                var r = robots[i];
                int best = -1; float bd = 30f * 30f;
                for (int k = 0; k < mobs.Count; k++) { float dd = (mobs[k].Pos - r.Pos).sqrMagnitude; if (dd < bd) { bd = dd; best = k; } }
                r.Cool -= dt;
                if (best >= 0)
                {
                    Vector3 to = mobs[best].Pos - r.Pos; to.y = 0f;
                    if (to.magnitude > 12f) r.Pos += to.normalized * (4.5f * dt);
                    else if (r.Cool <= 0f)
                    {
                        r.Cool = 0.5f; var m = mobs[best]; m.Hp -= 15f; mobs[best] = m;
                        shots.Add(new Shot { A = r.Pos + Vector3.up * 1.2f + Vector3.up * Surface(r.Pos.x, r.Pos.z), B = mobs[best].Pos + Vector3.up, Until = now() + 0.05f, Col = ColRobot });
                    }
                }
                if (r.Hp <= 0f) { robots.RemoveAt(i); continue; }
                robots[i] = r;
            }

            // 怪物
            for (int i = mobs.Count - 1; i >= 0; i--)
            {
                var m = mobs[i];
                if (m.Hp <= 0f)
                {
                    kills++; mobs.RemoveAt(i);
                    if (m.Kind == 3) { bossDead = true; PveEnd("胜利：首领被击杀，对局立即结束（" + (pveT / 60f).ToString("0.0") + " 分钟）"); return; }
                    continue;
                }
                bool fly = m.Kind == 1; float r0 = MobRadius(m.Kind);
                float speed = (m.Kind == 3 ? 3f : m.Kind == 2 ? 4f : fly ? 6f : 4.5f), dps = (m.Kind == 3 ? 60f : m.Kind == 2 ? 25f : fly ? 4f : m.Kind == 4 ? 0f : SmallDps) * CivMul;
                bool ranged = m.Kind == 4;
                Vector3 toPlayer = pos - m.Pos; toPlayer.y = 0f;
                bool chase = downUntil <= 0f && toPlayer.magnitude < 20f && !(flying && !fly && pos.y > Surface(pos.x, pos.z) + 3f);
                int blk = chase && !ranged ? -1 : BlockNear(m.Pos, ranged ? 14f : r0 + 1.5f);
                if (ranged)
                {
                    // 投射角色：隔着一段距离停下来射击，不贴上来
                    m.Cool -= dt;
                    bool canPlayer = downUntil <= 0f && toPlayer.magnitude < 20f;
                    if ((blk >= 0 || canPlayer) && m.Cool <= 0f)
                    {
                        m.Cool = 2f;
                        if (canPlayer) { HurtPlayer(10f); shots.Add(new Shot { A = m.Pos + Vector3.up, B = pos + Vector3.up, Until = now() + 0.1f, Col = ColWind }); }
                        else { DamageFort(blk, 10f); if (blk < blocks.Count) shots.Add(new Shot { A = m.Pos + Vector3.up, B = (blocks[blk].Min + blocks[blk].Max) * 0.5f, Until = now() + 0.1f, Col = ColWind }); }
                    }
                    if (blk < 0 && !canPlayer) m.Pos = StepToward(m.Pos, AssaultGoal(), speed * dt, false);
                    m.Pos.x = Mathf.Clamp(m.Pos.x, -half, half); m.Pos.z = Mathf.Clamp(m.Pos.z, -half, half);
                    m.Pos.y = Surface(m.Pos.x, m.Pos.z);
                    mobs[i] = m; continue;
                }
                int rob = -1;
                for (int k = 0; k < robots.Count; k++) if ((robots[k].Pos - m.Pos).sqrMagnitude < (r0 + 2f) * (r0 + 2f)) { rob = k; break; }
                if (rob >= 0) { var r = robots[rob]; r.Hp -= dps * dt; robots[rob] = r; }
                else if (chase && toPlayer.magnitude < r0 + 1.2f) HurtPlayer(dps * dt);
                else if (blk >= 0) DamageFort(blk, dps * dt);
                else
                {
                    // 文明 5 级：飞行的与地面的打同一个目标（不同种族合作，SPC-10）；低等级的飞行怪物各打各的，直奔中心
                    Vector3 goal = chase ? pos : (fly && civLevel < 5 ? fortCentre : AssaultGoal());
                    m.Pos = StepToward(m.Pos, goal, speed * dt, fly || m.Kind == 3);
                }
                m.Pos.x = Mathf.Clamp(m.Pos.x, -half, half); m.Pos.z = Mathf.Clamp(m.Pos.z, -half, half);
                m.Pos.y = Surface(m.Pos.x, m.Pos.z) + (fly ? 10f : 0f);
                if (m.Kind == 3)
                {
                    // 首领的肉鸽技能（范围类，占位）：每 8 秒一圈冲击波；副武器：远程点射玩家
                    m.Skill -= dt; m.Cool -= dt;
                    if (m.Skill <= 0f)
                    {
                        m.Skill = 8f;
                        if (toPlayer.magnitude < 16f) HurtPlayer(60f);
                        for (int k = 0; k < robots.Count; k++) if ((robots[k].Pos - m.Pos).magnitude < 16f) { var r = robots[k]; r.Hp -= 60f; robots[k] = r; }
                        for (int q = 0; q < 24; q++) { var dir = Quaternion.Euler(0f, q * 15f, 0f) * Vector3.forward; shots.Add(new Shot { A = m.Pos + Vector3.up + dir * 3f, B = m.Pos + Vector3.up + dir * 16f, Until = now() + 0.35f, Col = ColWorm }); }
                    }
                    if (m.Cool <= 0f && downUntil <= 0f && toPlayer.magnitude < 60f)
                    {
                        m.Cool = 2f; HurtPlayer(25f);
                        shots.Add(new Shot { A = m.Pos + Vector3.up * 5f, B = pos + Vector3.up, Until = now() + 0.12f, Col = ColWorm });
                    }
                }
                mobs[i] = m;
            }

            // 地貌的招牌事件对怪物同样生效（WLD-114、76、82、115）
            clockMul = 1;
            if (land.Kind == Landform.Plain && windOn)
            {
                for (int i = 0; i < mobs.Count; i++)
                {
                    var m = mobs[i];
                    if (m.Kind == 3 || (new Vector2(m.Pos.x, m.Pos.z) - windPos).magnitude > 18f || Sheltered(m.Pos)) continue;
                    ToEdge(ref m.Pos, half); mobs[i] = m; // 被吹到产区边缘，没有伤害
                }
            }
            else if (land.Kind == Landform.Desert && wormCycleIdx >= 0)
            {
                float ph = clock - wormCycleIdx * WormCycle;
                if (ph >= WormWarn && ph < WormWarn + WormPass)
                {
                    float hx = WormHeadX(ph);
                    for (int i = mobs.Count - 1; i >= 0; i--)
                        if (mobs[i].Kind != 1 && land.QuickAt(mobs[i].Pos.x, mobs[i].Pos.z) && mobs[i].Pos.x < hx + 6f && mobs[i].Pos.x > hx - 48f) mobs.RemoveAt(i); // 沙虫什么都吃，首领也一口吃掉
                }
            }
            else if (land.Kind == Landform.Canyon && flooded && !pveFlooded)
            {
                pveFlooded = true;
                for (int i = 0; i < mobs.Count; i++)
                {
                    var m = mobs[i]; int c = land.NearestCurve(m.Pos.x, m.Pos.z); float ex = half - 12f - (float)rng.NextDouble() * 25f;
                    m.Pos = new Vector3(ex, 0f, land.Curve(c, ex) + 8f + (float)rng.NextDouble() * 6f); mobs[i] = m; // 暴雨：连飞行的一起冲到峡谷出口，聚在一起混战
                }
            }

            // 能源动物：随机出现，要持续追着它才能捕获（SPC-18 至 21）。高级的跑得比步行快，要靠飞行或移速加成
            if (pveT >= nextAnimal)
            {
                nextAnimal = pveT + 60f + (float)rng.NextDouble() * 60f;
                float a = (float)rng.NextDouble() * 6.2832f, dist = 40f + (float)rng.NextDouble() * 40f;
                animals.Add(new Animal { Pos = new Vector3(Mathf.Clamp(pos.x + Mathf.Cos(a) * dist, -half + 5f, half - 5f), 0f, Mathf.Clamp(pos.z + Mathf.Sin(a) * dist, -half + 5f, half - 5f)), High = rng.Next(3) == 0, Life = 120f });
                var na = animals[animals.Count - 1]; na.Need = na.High ? 15f + (float)rng.NextDouble() * 5f : 10f + (float)rng.NextDouble() * 5f; animals[animals.Count - 1] = na; // 要紧跟 10 到 20 秒（PVE-12）
                Say("an energy animal has appeared nearby: stay close to it to capture it");
            }
            for (int i = animals.Count - 1; i >= 0; i--)
            {
                var an = animals[i];
                Vector3 away = an.Pos - pos; away.y = 0f;
                if (away.magnitude < 25f && away.sqrMagnitude > 0.01f) an.Pos += away.normalized * ((an.High ? 9f : 5f) * dt);
                an.Pos.x = Mathf.Clamp(an.Pos.x, -half + 2f, half - 2f); an.Pos.z = Mathf.Clamp(an.Pos.z, -half + 2f, half - 2f);
                an.Pos.y = Surface(an.Pos.x, an.Pos.z);
                an.Near = away.magnitude < 6f ? an.Near + dt : Mathf.Max(0f, an.Near - dt * 2f); // 跟丢了进度掉得快
                an.Life -= dt;
                if (an.Near >= an.Need) { captured++; if (an.High) capturedHigh++; animals.RemoveAt(i); Say("energy animal captured" + (an.High ? " (HIGH grade)" : "")); continue; }
                if (an.Life <= 0f) { animals.RemoveAt(i); continue; }
                animals[i] = an;
            }

            if (pveT >= MatchTime)
            {
                // 没打死首领：首领撤退，堡垒外墙随机损伤（PVE-01）
                int broken = 0;
                for (int i = blocks.Count - 1; i >= 0; i--) if (!blocks[i].Natural && blocks[i].Col == 0 && rng.Next(5) == 0) { blocks.RemoveAt(i); broken++; }
                staticDirty = true;
                PveEnd("时间到：首领撤退，外墙随机损坏了 " + broken + " 段");
            }
        }

        void PveDraw()
        {
            for (int i = 0; i < mobs.Count; i++)
            {
                var m = mobs[i]; float r0 = MobRadius(m.Kind);
                int col = m.Kind == 3 ? ColWorm : m.Kind == 2 ? ColGold : m.Kind == 1 ? ColWind : m.Kind == 4 ? ColRock : ColPlayer;
                Vector3 size = m.Kind == 3 ? new Vector3(6f, 9f, 6f) : m.Kind == 2 ? new Vector3(2.4f, 3.2f, 2.4f) : m.Kind == 1 ? new Vector3(1.6f, 0.5f, 1f) : new Vector3(1f, 1.1f, 1f);
                dynBatches[m.Kind == 0 ? ColSwell : col].Add(Matrix4x4.TRS(m.Pos + Vector3.up * size.y * 0.5f, Quaternion.identity, size));
            }
            for (int i = 0; i < animals.Count; i++)
                dynBatches[animals[i].High ? ColGold : 4].Add(Matrix4x4.TRS(animals[i].Pos + Vector3.up * 0.6f, Quaternion.Euler(0f, Time.unscaledTime * 90f, 0f), animals[i].High ? new Vector3(1.4f, 1.2f, 2f) : new Vector3(1f, 0.9f, 1.4f)));
            for (int i = 0; i < shots.Count; i++)
            {
                Vector3 d = shots[i].B - shots[i].A;
                if (d.sqrMagnitude < 0.01f) continue;
                dynBatches[shots[i].Col].Add(Matrix4x4.TRS((shots[i].A + shots[i].B) * 0.5f, Quaternion.LookRotation(d), new Vector3(0.12f, 0.12f, d.magnitude)));
            }
            if (pveOn && beaconSet) dynBatches[ColGold].Add(Matrix4x4.TRS(beacon + Vector3.up * (Surface(beacon.x, beacon.z) + 4f), Quaternion.identity, new Vector3(0.4f, 8f, 0.4f)));
        }

        void PveGui(float w, float h)
        {
            if (!pveOn && !pveOver) { GUI.Label(new Rect(w - 420f, 10f, 410f, 22f), "P: start a PvE match   , . civilisation level: " + civLevel, label); return; }
            GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(w - 430f, 8f, 422f, 150f), Texture2D.whiteTexture); GUI.color = Color.white;
            float x = w - 422f, y = 12f;
            if (pveOver) { GUI.Label(new Rect(x, y, 410f, 44f), "<b>" + pveResult + "</b>", label); y += 46f; }
            float left = Mathf.Max(0f, MatchTime - pveT);
            GUI.Label(new Rect(x, y, 410f, 22f), "<b>PvE</b> civ " + civLevel + "   " + ((int)(left / 60f)).ToString("00") + ":" + ((int)(left % 60f)).ToString("00") + " left   " + (bossOut ? "CHIEF ON THE FIELD" : pveT < BossAt ? "chief in " + (BossAt - pveT).ToString("0") + " s" : ""), label); y += 20f;
            GUI.Label(new Rect(x, y, 410f, 22f), "monsters " + mobs.Count + "   kills " + kills + "   elites " + elitesOut + "   robots " + robots.Count + " / " + RobotCap + " (+" + podWaiting + " in the pod)", label); y += 20f;
            GUI.Label(new Rect(x, y, 410f, 22f), "shield " + shield.ToString("0") + " / " + PlayerShield.ToString("0") + (downUntil > 0f ? "   DOWN" : "") + "   energy animals " + captured + " (high " + capturedHigh + ")" + (animals.Count > 0 ? "   tracking " + animals[0].Near.ToString("0") + " / " + animals[0].Need.ToString("0") + " s" : ""), label); y += 20f;
            GUI.Label(new Rect(x, y, 410f, 22f), "LMB shoot   H beacon   P end   fortress octants:", label); y += 22f;
            for (int k = 0; k < 8; k++)
            {
                GUI.color = new Color(0.2f, 0.2f, 0.2f); GUI.DrawTexture(new Rect(x + k * 51f, y, 47f, 12f), Texture2D.whiteTexture);
                GUI.color = octHp[k] > 0f ? new Color(0.4f, 0.85f, 0.45f) : new Color(0.5f, 0.2f, 0.2f); GUI.DrawTexture(new Rect(x + k * 51f + 1f, y + 1f, 45f * Mathf.Clamp01(octHp[k] / OctantHp), 10f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            for (int i = 0; i < mobs.Count; i++)
                if (mobs[i].Kind == 3) { GUI.color = new Color(0.8f, 0.2f, 0.2f); GUI.DrawTexture(new Rect(w * 0.5f - 250f, 40f, 500f * Mathf.Clamp01(mobs[i].Hp / 15000f), 14f), Texture2D.whiteTexture); GUI.color = Color.white; GUI.Label(new Rect(w * 0.5f - 250f, 56f, 500f, 22f), "CHIEF " + mobs[i].Hp.ToString("0"), label); }
        }
    }
}
