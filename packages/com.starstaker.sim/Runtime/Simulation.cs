// 权威战斗模拟：固定步长、确定性、单线程、tick 内不分配内存。
// 一个 Simulation 就是一场对局的全部战斗状态；它不知道网络，也不知道自己属于哪种玩法。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public struct Entity
    {
        public EntityKind Kind;
        public byte Faction;   // 阵营编号（TDD-05 A1），不是“敌/我”
        public bool Alive;
        public bool Deployed;  // 未投放的机器人不参与模拟
        public short Unit;
        public Vec2 Pos, Vel;
        public float Facing;
        public float Shield;   // 角色只有护盾（GDD-01-R003.1）
        public int NextAttackTick, RespawnTick;      // 机器人与怪物的出手间隔按服务器时钟
        public int DodgeCd, InvulnLeft, DashLeft, AttackCd, SafeLeft; // 玩家的计时器按已处理的输入数递减（见 Motor.cs）
        public Vec2 DashDir;
        public float DashSpeed;
        public int StallLeft, LungeCd;
        public int PendTarget, PendLeft; public float PendAmount; public uint PendSeq; // 突进中尚未结算的近战出手
        public byte Heat, Ammo;
        public bool Golden;    // 金边（ARE-07）
        public int Target;
        public RobotOrderKind Order;
        public Vec2 OrderPos, OrderPos2;
        public int OrderTarget;
        public bool PatrolBack;
        public int Kills, Deaths;           // 本次进入以来的累计（ARE-09）
        public int RoundKills, RoundDeaths; // 当前回合（ARE-06）
    }

    public struct Projectile
    {
        public Vec2 Pos, Vel;
        public int Owner;
        public byte Faction;
        public short Weapon;
        public int DieTick;
        public float Damage;
        public uint ShotSeq;  // 发射它的那次输入的序号（玩家）
        public float Rewind;  // 延迟补偿：判定时把目标回退多少个 tick
        public int Lock;      // 弹性命中：锁定的目标实体；-1 为未锁定
        public ushort Id;
    }

    public struct PodState
    {
        public int Charges, NextChargeTick, Remaining, NextIndex, PodsUsed;
    }

    public sealed partial class Simulation : ICommandSink
    {
        public readonly MatchRuleSet Rules;
        public readonly Terrain Terrain;
        public readonly Entity[] E;
        public readonly int Count;
        public Projectile[] Proj = new Projectile[1024];
        public int ProjCount;
        public int Tick;
        public readonly float Dt;
        public readonly bool[][] Vis;        // [阵营][实体]：该阵营当前是否看得见（GDD-01-R013）
        public readonly int[] FactionKills;
        public readonly PodState[] Pods;
        public readonly Vec2[] Rally;        // 每个阵营的集合点：全队共用最后一次指令位置
        public IEventSink Events;
        public int Winner = -1;
        public bool Ended;
        public readonly IDamageStage[] DamageStages;
        readonly IWinEvaluator win;
        readonly Rng rng;
        readonly float maxSight;

        // 空间哈希
        const float CellSize = 6f;
        readonly int gridN;
        readonly int[] cellStart;
        readonly int[] cellItems;
        readonly int[] cellOf;

        // 寻路距离场缓存
        readonly DistanceField[] fields = new DistanceField[8];
        int fieldBuildsThisTick;

        // 指令队列
        enum CmdKind : byte { RobotOrder, DeployPod }
        struct Cmd
        {
            public CmdKind Kind;
            public int Faction, Robot, Target; public RobotOrderKind Order; public Vec2 Pos, Pos2;
        }
        readonly List<Cmd> cmds = new List<Cmd>(256);

        struct PendingDrop { public int Faction, LandTick, Start, N; public Vec2 Pos; }
        readonly List<PendingDrop> drops = new List<PendingDrop>(16);

        // 每个玩家席位的输入队列（抖动缓冲）
        public const int InputQueueSize = 32;
        public readonly int[] SlotOf;            // 实体 -> 席位，非玩家为 -1
        public readonly int[] SlotEntity;        // 席位 -> 实体
        readonly InputCmd[][] inQ;
        readonly uint[][] inSeq, inTime;
        readonly float[][] inView;
        readonly float[] lastView;
        // 玩家位置历史（延迟补偿用）
        const int PosHist = 32;
        readonly Vec2[][] posHist;
        readonly bool[][] aliveHist;
        readonly int[] inHead, inCount;
        public readonly InputCmd[] LastInput;
        public readonly uint[] LastSeq, LastClientTime; // 最后处理的输入：序号与客户端时间戳
        public readonly int[] InputUnderruns, InputCatchups;
        ushort nextProjId = 1;

        public Simulation(MatchRuleSet rules)
        {
            Rules = rules;
            Dt = 1f / rules.TickHz;
            rng = new Rng(rules.Seed);
            var spawns = new Vec2[rules.Factions.Length];
            for (int f = 0; f < spawns.Length; f++) spawns[f] = rules.Factions[f].Spawn;
            if (rules.TerrainTemplates != null && rules.TerrainTemplates.Length > 0)
            {
                Terrain = new Terrain(rules.ArenaSize);
                Terrain.LoadArenaTemplate(rules.TerrainTemplates[0], rules.Octagon, rules.Zones);
            }
            else Terrain = Terrain.Generate(rules.ArenaSize, rules.WallDensity, rng, spawns, 10f);

            int n = rules.Monsters;
            for (int f = 0; f < rules.Factions.Length; f++)
                n += rules.Factions[f].Players + (rules.Factions[f].HasPods ? rules.Pods.TotalUnits : 0);
            Count = n;
            E = new Entity[n];
            Vis = new bool[rules.FactionCount][];
            for (int f = 0; f < Vis.Length; f++) Vis[f] = new bool[n];
            FactionKills = new int[rules.FactionCount];
            Pods = new PodState[rules.Factions.Length];
            Rally = new Vec2[rules.Factions.Length];

            int slots = 0;
            for (int f = 0; f < rules.Factions.Length; f++) slots += rules.Factions[f].Players;
            SlotOf = new int[n];
            for (int i = 0; i < n; i++) SlotOf[i] = -1;
            SlotEntity = new int[slots];
            inQ = new InputCmd[slots][]; inSeq = new uint[slots][]; inTime = new uint[slots][]; inView = new float[slots][]; lastView = new float[slots];
            posHist = new Vec2[slots][]; aliveHist = new bool[slots][];
            for (int q = 0; q < slots; q++)
            {
                inQ[q] = new InputCmd[InputQueueSize]; inSeq[q] = new uint[InputQueueSize]; inTime[q] = new uint[InputQueueSize]; inView[q] = new float[InputQueueSize];
                posHist[q] = new Vec2[PosHist]; aliveHist[q] = new bool[PosHist];
            }
            inHead = new int[slots]; inCount = new int[slots];
            LastInput = new InputCmd[slots]; LastSeq = new uint[slots]; LastClientTime = new uint[slots];
            InputUnderruns = new int[slots]; InputCatchups = new int[slots];
            int slot = 0;

            int idx = 0;
            for (int f = 0; f < rules.Factions.Length; f++)
            {
                var fs = rules.Factions[f];
                Rally[f] = fs.Spawn;
                for (int p = 0; p < fs.Players; p++)
                {
                    // 占位：一半步枪一半剑
                    short unit = (short)(rules.PlayerUnit + (p & 1));
                    SlotOf[idx] = slot; SlotEntity[slot] = idx; slot++;
                    Spawn(idx++, EntityKind.Player, f, unit, rules.DynamicJoin ? fs.Spawn : FindFree(fs.Spawn, 5f), !rules.DynamicJoin);
                }
                if (fs.HasPods)
                {
                    Pods[f].Charges = rules.Pods.StartCharges;
                    Pods[f].NextChargeTick = Ticks(rules.Pods.ChargeIntervalSec);
                    Pods[f].Remaining = rules.Pods.TotalUnits;
                    Pods[f].NextIndex = idx;
                    for (int r = 0; r < rules.Pods.TotalUnits; r++)
                        Spawn(idx++, EntityKind.Robot, f, 3, fs.Spawn, false);
                }
            }
            for (int m = 0; m < rules.Monsters; m++)
            {
                var p = FindFree(new Vec2(rules.ArenaSize * 0.5f, rules.ArenaSize * 0.5f), rules.ArenaSize * 0.4f);
                Spawn(idx++, EntityKind.Monster, rules.WildFaction, (short)rules.MonsterUnit, p, true);
            }

            float ms = 0;
            for (int u = 0; u < rules.Units.Length; u++) ms = Math.Max(ms, rules.Units[u].SightRange);
            maxSight = ms;

            gridN = (int)Math.Ceiling(rules.ArenaSize / CellSize) + 1;
            cellStart = new int[gridN * gridN + 1];
            cellItems = new int[n];
            cellOf = new int[n];
            for (int i = 0; i < fields.Length; i++) fields[i] = new DistanceField(Terrain.N);

            DamageStages = new IDamageStage[] { new HostilityStage(), new InvulnerabilityStage(), new SingleHitCapStage() };
            win = WinEvaluators.Create(rules.WinEvaluator);
            InitArena();
            RebuildSpatial();
            UpdateVisibility();
        }

        public int Ticks(float seconds) { return (int)Math.Ceiling(seconds * Rules.TickHz - 1e-4f); }

        void Spawn(int i, EntityKind kind, int faction, short unit, Vec2 pos, bool deployed)
        {
            E[i] = new Entity
            {
                Kind = kind, Faction = (byte)faction, Unit = unit, Pos = pos, Alive = deployed, Deployed = deployed,
                Shield = Rules.Units[unit].MaxShield, Target = -1, OrderTarget = -1, Order = RobotOrderKind.Move, OrderPos = pos, OrderPos2 = pos,
            };
        }

        Vec2 FindFree(Vec2 near, float spread)
        {
            for (int k = 0; k < 64; k++)
            {
                var p = new Vec2(near.X + rng.Range(-spread, spread), near.Z + rng.Range(-spread, spread));
                if (p.X < 1.5f || p.Z < 1.5f || p.X > Rules.ArenaSize - 1.5f || p.Z > Rules.ArenaSize - 1.5f) continue;
                if (!Terrain.CircleBlocked(p.X, p.Z, 0.7f)) return p;
            }
            return near;
        }

        // ------------------------------------------------------------------ 指令入口（ICommandSink）
        public void SubmitInput(int entity, InputCmd input, uint seq, uint clientTimeMs, float viewTick)
        {
            if ((uint)entity >= (uint)Count) return;
            int q = SlotOf[entity];
            if (q < 0) return;
            if (inCount[q] == InputQueueSize) { inHead[q] = (inHead[q] + 1) % InputQueueSize; inCount[q]--; } // 队列满：丢最旧的
            int at = (inHead[q] + inCount[q]) % InputQueueSize;
            inQ[q][at] = input; inSeq[q][at] = seq; inTime[q][at] = clientTimeMs; inView[q][at] = viewTick;
            inCount[q]++;
        }

        public int QueuedInputs(int entity) { int q = SlotOf[entity]; return q < 0 ? 0 : inCount[q]; }

        public void SubmitRobotOrder(int faction, int robot, RobotOrderKind kind, Vec2 pos, Vec2 pos2, int target)
        {
            cmds.Add(new Cmd { Kind = CmdKind.RobotOrder, Faction = faction, Robot = robot, Order = kind, Pos = pos, Pos2 = pos2, Target = target });
        }

        public void SubmitDeployPod(int faction, Vec2 pos, Vec2 rally)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DeployPod, Faction = faction, Pos = pos, Pos2 = rally });
        }

        void ApplyCommands()
        {
            for (int k = 0; k < cmds.Count; k++)
            {
                var c = cmds[k];
                switch (c.Kind)
                {
                    case CmdKind.RobotOrder:
                    {
                        if ((uint)c.Faction >= (uint)Rules.Factions.Length) break;
                        if (c.Robot >= 0)
                        {
                            if (c.Robot < Count && E[c.Robot].Kind == EntityKind.Robot && E[c.Robot].Faction == c.Faction) SetOrder(c.Robot, c);
                        }
                        else
                        {
                            for (int i = 0; i < Count; i++)
                                if (E[i].Kind == EntityKind.Robot && E[i].Faction == c.Faction && E[i].Deployed) SetOrder(i, c);
                            if (c.Order == RobotOrderKind.Move) Rally[c.Faction] = c.Pos;
                        }
                        break;
                    }
                    case CmdKind.DeployPod:
                        TryDeployPod(c.Faction, c.Pos, c.Pos2);
                        break;
                }
            }
            cmds.Clear();
        }

        void SetOrder(int i, Cmd c)
        {
            E[i].Order = c.Order; E[i].OrderPos = c.Pos; E[i].OrderPos2 = c.Pos2; E[i].OrderTarget = c.Target;
            E[i].PatrolBack = false; E[i].Target = -1;
        }

        // ------------------------------------------------------------------ 运兵舱（TDD-05 A13）
        public const int RefusedNoCharge = 1, RefusedNoUnits = 2, RefusedZone = 3, RefusedNoFriendly = 4, RefusedBlocked = 5;

        void TryDeployPod(int f, Vec2 pos, Vec2 rally)
        {
            if ((uint)f >= (uint)Rules.Factions.Length || !Rules.Factions[f].HasPods) return;
            int refuse = 0;
            if (Pods[f].Charges <= 0) refuse = RefusedNoCharge;
            else if (Pods[f].Remaining <= 0) refuse = RefusedNoUnits;
            else if (Terrain.CircleBlocked(pos.X, pos.Z, 0.7f)) refuse = RefusedBlocked;
            else
            {
                for (int z = 0; z < Rules.Zones.Count; z++)
                    if ((Rules.Zones[z].Flags & ZoneFlags.NoPodDrop) != 0 && Rules.Zones[z].Contains(pos)) { refuse = RefusedZone; break; }
                if (refuse == 0)
                {
                    // 只能落在己方单位附近（GDD-06-R031）
                    float r2 = Rules.Pods.MaxDistFromFriendly * Rules.Pods.MaxDistFromFriendly;
                    bool near = false;
                    for (int i = 0; i < Count; i++)
                        if (E[i].Alive && E[i].Deployed && E[i].Faction == f && Vec2.DistSq(E[i].Pos, pos) <= r2) { near = true; break; }
                    if (!near) refuse = RefusedNoFriendly;
                }
            }
            if (refuse != 0) { Emit(MatchEventType.PodRefused, f, refuse, pos); return; }

            int n = Math.Min(Rules.Pods.PodSize, Pods[f].Remaining);
            var defs = Rules.Pods.PodUnitDefs;
            short unit = defs != null && defs.Length > 0 ? (short)defs[Pods[f].PodsUsed % defs.Length] : (short)3;
            for (int k = 0; k < n; k++) E[Pods[f].NextIndex + k].Unit = unit;
            drops.Add(new PendingDrop { Faction = f, LandTick = Tick + Ticks(Rules.Pods.DropDelaySec), Start = Pods[f].NextIndex, N = n, Pos = pos });
            Pods[f].Charges--; Pods[f].Remaining -= n; Pods[f].NextIndex += n; Pods[f].PodsUsed++;
            Rally[f] = rally;
            Emit(MatchEventType.PodCalled, f, n, pos);
        }

        void UpdatePods()
        {
            for (int f = 0; f < Pods.Length; f++)
            {
                if (!Rules.Factions[f].HasPods) continue;
                if (Tick >= Pods[f].NextChargeTick)
                {
                    if (Pods[f].Charges < Rules.Pods.MaxCharges) Pods[f].Charges++;
                    Pods[f].NextChargeTick += Ticks(Rules.Pods.ChargeIntervalSec);
                }
            }
            for (int d = drops.Count - 1; d >= 0; d--)
            {
                var dr = drops[d];
                if (Tick < dr.LandTick) continue;
                for (int k = 0; k < dr.N; k++)
                {
                    int i = dr.Start + k;
                    E[i].Pos = FindFree(dr.Pos, 3f);
                    E[i].Alive = true; E[i].Deployed = true;
                    E[i].Shield = Rules.Units[E[i].Unit].MaxShield;
                    E[i].Order = RobotOrderKind.Move; E[i].OrderPos = Rally[dr.Faction]; E[i].Target = -1;
                }
                Emit(MatchEventType.PodLanded, dr.Faction, dr.N, dr.Pos);
                drops.RemoveAt(d);
            }
        }

        // ------------------------------------------------------------------ 主循环
        public void Step()
        {
            Tick++;
            fieldBuildsThisTick = 0;
            ApplyCommands();
            UpdatePods();
            UpdateArenaClock();
            UpdateRespawns();
            RebuildSpatial();
            if (Rules.VisibilityEveryTicks <= 1 || Tick % Rules.VisibilityEveryTicks == 0) UpdateVisibility();
            UnitBrains();
            PlayerActions();
            Move();
            StepProjectiles();
            Regen();
            RecordHistory();
            if (!Ended)
            {
                int w = win.Evaluate(this);
                if (w >= 0) { Winner = w; Ended = true; Emit(MatchEventType.MatchEnd, w, 0, new Vec2(0, 0)); }
            }
        }

        void Emit(MatchEventType t, int a, int b, Vec2 p)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = t, A = a, B = b, X = p.X, Z = p.Z };
            Events.OnEvent(in e);
        }

        void UpdateRespawns()
        {
            bool stress = Rules.StressReviveSec > 0f;
            if (!Rules.PlayersRespawn && !stress) return;
            for (int i = 0; i < Count; i++)
            {
                if (E[i].Alive || !E[i].Deployed || Tick < E[i].RespawnTick) continue;
                Vec2 at;
                if (E[i].Kind == EntityKind.Player)
                {
                    if (!Rules.PlayersRespawn) continue;
                    at = SpawnPoint(i);
                    E[i].SafeLeft = Ticks(Rules.SafeInvulnSec); // 复活后在安全区内限时无敌（ARE-18）
                    E[i].InvulnLeft = 0; E[i].DashLeft = 0; E[i].AttackCd = 0; E[i].Heat = 0;
                    E[i].StallLeft = 0; E[i].LungeCd = 0; E[i].PendLeft = 0; E[i].Ammo = 0;
                }
                else
                {
                    if (!stress) continue;
                    at = E[i].Kind == EntityKind.Robot
                        ? FindFree(Rules.Factions[E[i].Faction].Spawn, 8f)
                        : FindFree(new Vec2(Rules.ArenaSize * 0.5f, Rules.ArenaSize * 0.5f), Rules.ArenaSize * 0.4f);
                    if (E[i].Kind == EntityKind.Robot) { E[i].Order = RobotOrderKind.Move; E[i].OrderPos = Rally[E[i].Faction]; }
                    E[i].Target = -1;
                }
                E[i].Alive = true;
                E[i].Shield = Rules.Units[E[i].Unit].MaxShield;
                E[i].Pos = at;
                E[i].Vel = new Vec2(0, 0);
                Emit(MatchEventType.Respawn, i, 0, E[i].Pos);
            }
        }

        // ------------------------------------------------------------------ 空间哈希
        int CellIndex(Vec2 p)
        {
            int cx = (int)(p.X / CellSize), cz = (int)(p.Z / CellSize);
            if (cx < 0) cx = 0; else if (cx >= gridN) cx = gridN - 1;
            if (cz < 0) cz = 0; else if (cz >= gridN) cz = gridN - 1;
            return cz * gridN + cx;
        }

        void RebuildSpatial()
        {
            Array.Clear(cellStart, 0, cellStart.Length);
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed) { cellOf[i] = -1; continue; }
                int c = CellIndex(E[i].Pos);
                cellOf[i] = c;
                cellStart[c + 1]++;
            }
            for (int c = 0; c < gridN * gridN; c++) cellStart[c + 1] += cellStart[c];
            // 倒序填充后 cellStart[c] 回到起点
            for (int i = Count - 1; i >= 0; i--)
            {
                int c = cellOf[i];
                if (c < 0) continue;
                cellItems[--cellStart[c + 1]] = i;
            }
            // 上面的填充把 cellStart[c+1] 减成了本格起点，整体左移一位恢复“起点数组”
            for (int c = 0; c < gridN * gridN; c++) cellStart[c] = cellStart[c + 1];
            cellStart[gridN * gridN] = AliveDeployedCount();
        }

        int AliveDeployedCount()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (cellOf[i] >= 0) n++;
            return n;
        }

        /// <summary>最近的敌对实体。visFaction >= 0 时只考虑该阵营看得见的。</summary>
        public int NearestHostile(Vec2 p, float range, int faction, int visFaction)
        {
            int x0 = Math.Max(0, (int)((p.X - range) / CellSize)), x1 = Math.Min(gridN - 1, (int)((p.X + range) / CellSize));
            int z0 = Math.Max(0, (int)((p.Z - range) / CellSize)), z1 = Math.Min(gridN - 1, (int)((p.Z + range) / CellSize));
            float best = range * range;
            int bi = -1;
            bool[] vis = visFaction >= 0 ? Vis[visFaction] : null;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int j = cellItems[k];
                    if (!E[j].Alive || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    if (vis != null && !vis[j]) continue;
                    float d = Vec2.DistSq(p, E[j].Pos);
                    if (d < best) { best = d; bi = j; }
                }
            }
            return bi;
        }

        // ------------------------------------------------------------------ 视野（GDD-01-R013.1、R013.2）
        void UpdateVisibility()
        {
            for (int f = 0; f < Vis.Length; f++)
            {
                var vis = Vis[f];
                for (int t = 0; t < Count; t++)
                {
                    if (cellOf[t] < 0) { vis[t] = false; continue; }
                    if (E[t].Faction == f) { vis[t] = true; continue; }
                    vis[t] = AnyViewer(f, E[t].Pos);
                }
            }
        }

        bool AnyViewer(int f, Vec2 p)
        {
            float range = maxSight;
            int x0 = Math.Max(0, (int)((p.X - range) / CellSize)), x1 = Math.Min(gridN - 1, (int)((p.X + range) / CellSize));
            int z0 = Math.Max(0, (int)((p.Z - range) / CellSize)), z1 = Math.Min(gridN - 1, (int)((p.Z + range) / CellSize));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int v = cellItems[k];
                    if (E[v].Faction != f || !E[v].Alive) continue;
                    float r = Rules.Units[E[v].Unit].SightRange;
                    if (Vec2.DistSq(E[v].Pos, p) > r * r) continue;
                    if (Terrain.Los(E[v].Pos, p)) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ 单位行为（机器人、怪物的个体层）
        bool ValidTarget(int t) { return t >= 0 && t < Count && E[t].Alive && E[t].Deployed; }

        void UnitBrains()
        {
            for (int i = 0; i < Count; i++)
            {
                if (E[i].Kind == EntityKind.Player || !E[i].Alive || !E[i].Deployed) continue;
                var def = Rules.Units[E[i].Unit];
                int f = E[i].Faction;
                bool robot = E[i].Kind == EntityKind.Robot;
                bool canFight = !(robot && E[i].Order == RobotOrderKind.Repair);

                if ((Tick + i) % 6 == 0 || (E[i].Target >= 0 && !ValidTarget(E[i].Target)))
                {
                    if (!canFight) E[i].Target = -1;
                    else if (robot && E[i].Order == RobotOrderKind.Attack && ValidTarget(E[i].OrderTarget) && Vis[f][E[i].OrderTarget]
                             && Rules.IsHostile(f, E[E[i].OrderTarget].Faction))
                        E[i].Target = E[i].OrderTarget;
                    else E[i].Target = NearestHostile(E[i].Pos, def.AggroRange, f, f);
                }

                Vec2 desired = new Vec2(0, 0);
                int t = E[i].Target;
                if (t >= 0)
                {
                    var w = Rules.Weapons[def.Weapon];
                    Vec2 to = E[t].Pos - E[i].Pos;
                    float d = to.Len;
                    bool los = Terrain.Los(E[i].Pos, E[t].Pos);
                    E[i].Facing = (float)Math.Atan2(to.Z, to.X);
                    if (d <= w.Range && los) Attack(i, t, w, def.Weapon);
                    else desired = to.Normalized;
                }
                else if (robot)
                {
                    switch (E[i].Order)
                    {
                        case RobotOrderKind.Move:
                            if (Vec2.DistSq(E[i].Pos, E[i].OrderPos) > 2.25f) desired = SteerTo(E[i].Pos, E[i].OrderPos);
                            break;
                        case RobotOrderKind.Follow:
                            if (ValidTarget(E[i].OrderTarget) && Vec2.DistSq(E[i].Pos, E[E[i].OrderTarget].Pos) > 9f)
                                desired = (E[E[i].OrderTarget].Pos - E[i].Pos).Normalized;
                            break;
                        case RobotOrderKind.Patrol:
                        {
                            Vec2 dest = E[i].PatrolBack ? E[i].OrderPos : E[i].OrderPos2;
                            if (Vec2.DistSq(E[i].Pos, dest) < 4f) E[i].PatrolBack = !E[i].PatrolBack;
                            else desired = SteerTo(E[i].Pos, dest);
                            break;
                        }
                        // Repair：停止作战并主动维修（GDD-06-R012.1）。维修对象与速度尚无规则，P0b 只实现“停止作战”。
                    }
                }
                E[i].Vel = desired * def.Speed;
            }
        }

        Vec2 SteerTo(Vec2 from, Vec2 to)
        {
            if (Terrain.Los(from, to)) return (to - from).Normalized;
            var fld = GetField((int)Math.Floor(to.X), (int)Math.Floor(to.Z));
            if (fld != null)
            {
                var d = fld.Direction(from);
                if (d.LenSq > 0) return d;
            }
            return (to - from).Normalized;
        }

        DistanceField GetField(int cx, int cz)
        {
            if ((uint)cx >= (uint)Terrain.N || (uint)cz >= (uint)Terrain.N) return null;
            int cell = cz * Terrain.N + cx;
            DistanceField lru = fields[0];
            for (int i = 0; i < fields.Length; i++)
            {
                var fl = fields[i];
                if (fl.TargetCell == cell && fl.TerrainVersion == Terrain.Version) { fl.LastUsedTick = Tick; return fl; }
                if (fl.LastUsedTick < lru.LastUsedTick) lru = fl;
            }
            if (fieldBuildsThisTick >= 1) return null; // 每 tick 最多重建一张，避免尖峰
            fieldBuildsThisTick++;
            lru.Build(Terrain, cx, cz);
            lru.LastUsedTick = Tick;
            return lru;
        }

        // ------------------------------------------------------------------ 玩家动作
        void PlayerActions()
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed) { inCount[q] = 0; continue; }
                if (!E[i].Alive)
                {
                    // 死亡期间照常确认输入，但不执行
                    while (inCount[q] > 0) Dequeue(q);
                    continue;
                }
                // 服务器只执行客户端真正发来的输入，一条不多一条不少，这样客户端的预测才不会被推翻。
                // 输入没到时角色原地等待；到得多了（网络卡顿后一次涌来）就加快处理追上。
                if (inCount[q] == 0)
                {
                    InputUnderruns[q]++;
                    // 无敌类计时按服务器时间走，卡顿不能延长无敌
                    if (E[i].InvulnLeft > 0) E[i].InvulnLeft--;
                    if (E[i].SafeLeft > 0) E[i].SafeLeft--;
                    E[i].Vel = new Vec2(0, 0);
                    continue;
                }
                int steps = inCount[q] > 10 ? 3 : (inCount[q] > 2 ? 2 : 1);
                if (steps > 1) InputCatchups[q]++;
                for (int s = 0; s < steps && E[i].Alive && inCount[q] > 0; s++)
                {
                    Dequeue(q);
                    StepPlayer(i, LastInput[q], LastSeq[q], lastView[q]);
                }
            }
        }

        void Dequeue(int q)
        {
            int h = inHead[q];
            LastInput[q] = inQ[q][h]; LastSeq[q] = inSeq[q][h]; LastClientTime[q] = inTime[q][h]; lastView[q] = inView[q][h];
            inHead[q] = (h + 1) % InputQueueSize; inCount[q]--;
        }

        public MotorState GetMotor(int i)
        {
            return new MotorState
            {
                Pos = E[i].Pos, Vel = E[i].Vel, Facing = E[i].Facing, DodgeCd = E[i].DodgeCd, InvulnLeft = E[i].InvulnLeft,
                DashLeft = E[i].DashLeft, AttackCd = E[i].AttackCd, SafeLeft = E[i].SafeLeft, DashDir = E[i].DashDir, Heat = E[i].Heat,
                StallLeft = E[i].StallLeft, LungeCd = E[i].LungeCd, DashSpeed = E[i].DashSpeed, Ammo = E[i].Ammo,
            };
        }

        void StepPlayer(int i, InputCmd c, uint seq, float viewTick)
        {
            var def = Rules.Units[E[i].Unit];
            var m = GetMotor(i);
            Vec2 prePos = m.Pos;
            var res = PlayerMotor.Step(ref m, c, Terrain, Rules, def, E[i].Faction);
            E[i].Pos = m.Pos; E[i].Vel = m.Vel; E[i].Facing = m.Facing; E[i].DodgeCd = m.DodgeCd; E[i].InvulnLeft = m.InvulnLeft;
            E[i].DashLeft = m.DashLeft; E[i].AttackCd = m.AttackCd; E[i].SafeLeft = m.SafeLeft; E[i].DashDir = m.DashDir; E[i].Heat = m.Heat;
            E[i].StallLeft = m.StallLeft; E[i].LungeCd = m.LungeCd; E[i].DashSpeed = m.DashSpeed; E[i].Ammo = m.Ammo;
            // 突进结束：结算出手时锁定的那一击。闪避优先；被掩体挡住或目标已不在则作废
            if (E[i].PendLeft > 0 && --E[i].PendLeft == 0)
            {
                int pt = E[i].PendTarget;
                var pw = Rules.Weapons[def.Weapon];
                if (!E[pt].Alive || !E[pt].Deployed) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.TargetGone, 0f);
                else if (!Terrain.Los(E[i].Pos, E[pt].Pos)) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.Blocked, 0f);
                else Damage(i, E[i].Faction, pt, pw, E[i].PendAmount, E[i].PendSeq, 0);
            }
            if (!res.FiredLight && !res.FiredHeavy) return;

            var w = Rules.Weapons[def.Weapon];
            float amount = res.FiredHeavy ? w.HeavyDamage * (res.Overheated ? w.OverheatMultiplier : 1f) : w.Damage;
            var dir = new Vec2((float)Math.Cos(m.Facing), (float)Math.Sin(m.Facing));
            // 延迟补偿：出手者当时看到的画面比服务器现在晚多少个 tick（有上限）
            float rewind = 0f;
            if (Rules.LagCompMaxMs > 0f && viewTick >= 0f)
            {
                rewind = Tick - viewTick;
                float cap = Rules.LagCompMaxMs * Rules.TickHz / 1000f;
                if (rewind < 0f) rewind = 0f; else if (rewind > cap) rewind = cap;
                if (rewind > PosHist - 2) rewind = PosHist - 2;
            }
            if (w.ProjectileSpeed <= 0f)
            {
                // 判定用的是出手前的位置加上突进距离：突进够得着的目标也算瞄中
                Vec2 from = prePos;
                float reach = w.Range + res.Lunged;
                int t = Rules.ElasticHit || rewind > 0f ? MeleeTargetRewound(i, from, dir, reach, rewind) : MeleeTarget(from, dir, reach, E[i].Faction);
                if (t >= 0)
                {
                    if (res.Lunged > 0f) { E[i].PendTarget = t; E[i].PendLeft = Math.Max(1, Ticks(w.LungeSec)); E[i].PendAmount = amount; E[i].PendSeq = seq; }
                    else Damage(i, E[i].Faction, t, w, amount, seq, 0);
                }
            }
            else
            {
                SpawnProjectile(i, dir, w, def.Weapon, amount, seq);
                if (Rules.ElasticHit)
                {
                    // 出手那一刻就决定是否瞄中；瞄中则锁定，弹道会追到目标身上
                    int lockOn = RayTargetRewound(i, dir, w.Range, rewind);
                    if (lockOn >= 0) { Proj[ProjCount - 1].Lock = lockOn; Proj[ProjCount - 1].DieTick = Tick + Ticks(2f * w.Range / w.ProjectileSpeed) + 2; }
                }
                else Proj[ProjCount - 1].Rewind = rewind;
            }
        }

        /// <summary>某个玩家席位在 rewind 个 tick 之前的位置。</summary>
        bool PastPos(int q, float rewind, out Vec2 p)
        {
            // 历史在每个 tick 结束时记录：客户端画面显示的 tick v 对应 posHist[v]。本 tick 尚未结束，最近一条是 Tick-1
            float t = Tick - rewind;
            if (t > Tick - 1) t = Tick - 1;
            int t0 = (int)Math.Floor(t);
            float f = t - t0;
            int a = ((t0 % PosHist) + PosHist) % PosHist, b = (a + 1) % PosHist;
            p = posHist[q][a];
            if (!aliveHist[q][a]) return false;
            if (f > 0f && aliveHist[q][b] && Vec2.DistSq(posHist[q][a], posHist[q][b]) < 25f) p = posHist[q][a] + (posHist[q][b] - posHist[q][a]) * f;
            return true;
        }

        void RecordHistory()
        {
            int h = Tick % PosHist;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                posHist[q][h] = E[i].Pos;
                aliveHist[q][h] = E[i].Alive && E[i].Deployed;
            }
        }

        /// <summary>沿瞄准方向的射线，对着 rewind 个 tick 之前的玩家位置判定瞄中了谁（弹性命中）。</summary>
        int RayTargetRewound(int attacker, Vec2 dir, float range, float rewind)
        {
            Vec2 a = E[attacker].Pos;
            int best = -1; float bestT = float.MaxValue;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int j = SlotEntity[q];
                if (j == attacker || !E[j].Alive || !E[j].Deployed || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p;
                if (!PastPos(q, rewind, out p)) continue;
                float t = Vec2.Dot(p - a, dir);
                if (t < 0f || t > range) continue;
                // 选瞄得最准的那个：瞄准线到目标的距离占容许范围的比例最小
                float tol = Rules.ElasticTolerance(Rules.Units[E[j].Unit].Radius, t);
                float off = (float)Math.Sqrt(Vec2.DistSq(a + dir * t, p)) / tol;
                if (off > 1f || off >= bestT) continue;
                if (!Terrain.Los(a, p)) continue;
                bestT = off; best = j;
            }
            return best;
        }

        int MeleeTargetRewound(int attacker, Vec2 from, Vec2 dir, float range, float rewind)
        {
            int best = -1; float bestD = float.MaxValue;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int j = SlotEntity[q];
                if (j == attacker || !E[j].Alive || !E[j].Deployed || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p;
                if (!PastPos(q, rewind, out p)) continue;
                Vec2 to = p - from;
                float reach = range + Rules.Units[E[j].Unit].Radius;
                float d2 = to.LenSq;
                if (d2 > reach * reach || Vec2.Dot(to.Normalized, dir) < 0.5f || !Terrain.Los(from, p)) continue;
                if (d2 < bestD) { bestD = d2; best = j; }
            }
            return best;
        }

        /// <summary>近战命中判定：射程内、正面约 120 度、无遮挡的最近敌人。客户端预测命中时调用同一函数。</summary>
        public int MeleeTarget(Vec2 from, Vec2 dir, float range, int faction)
        {
            int t = NearestHostile(from, range + 0.6f, faction, -1);
            if (t < 0) return -1;
            Vec2 to = E[t].Pos - from;
            float reach = range + Rules.Units[E[t].Unit].Radius;
            if (to.LenSq > reach * reach) return -1;
            if (Vec2.Dot(to.Normalized, dir) < 0.5f) return -1;
            return Terrain.Los(from, E[t].Pos) ? t : -1;
        }

        void Attack(int i, int t, WeaponDef w, int weaponId)
        {
            if (Tick < E[i].NextAttackTick) return;
            E[i].NextAttackTick = Tick + Ticks(w.CooldownSec);
            if (w.ProjectileSpeed <= 0f) Damage(i, E[i].Faction, t, w, w.Damage, 0, 0);
            else SpawnProjectile(i, (E[t].Pos - E[i].Pos).Normalized, w, weaponId, w.Damage, 0);
        }

        void SpawnProjectile(int owner, Vec2 dir, WeaponDef w, int weaponId, float amount, uint shotSeq)
        {
            if (ProjCount == Proj.Length) Array.Resize(ref Proj, Proj.Length * 2);
            if (nextProjId == 0) nextProjId = 1;
            Proj[ProjCount++] = new Projectile
            {
                Pos = E[owner].Pos, Vel = dir * w.ProjectileSpeed, Owner = owner, Faction = E[owner].Faction,
                Weapon = (short)weaponId, DieTick = Tick + Ticks(w.Range / w.ProjectileSpeed), Damage = amount, ShotSeq = shotSeq, Id = nextProjId++, Lock = -1,
            };
        }

        // ------------------------------------------------------------------ 伤害管线（TDD-05 A4）
        public void Damage(int source, int sourceFaction, int target, WeaponDef w) { Damage(source, sourceFaction, target, w, w.Damage, 0, 0); }

        public void Damage(int source, int sourceFaction, int target, WeaponDef w, float amount, uint shotSeq, int projId)
        {
            if (!E[target].Alive) return;
            var c = new DamageCtx { Source = source, SourceFaction = sourceFaction, Target = target, Amount = amount, Class = w.Class, Flags = w.Flags };
            for (int s = 0; s < DamageStages.Length; s++)
            {
                DamageStages[s].Apply(this, ref c);
                if (c.Cancelled)
                {
                    if (s > 0) EmitHit(source, target, shotSeq, projId, c.Verdict, 0f); // 被无敌挡下的攻击也要通知（用于判定一致率）
                    return;
                }
            }
            if (c.Amount <= 0f) return;
            E[target].Shield -= c.Amount;
            EmitHit(source, target, shotSeq, projId, HitVerdict.Hit, c.Amount);
            if (E[target].Shield > 0f) return;
            // 护盾归零即死亡（GDD-01-R003.2）
            E[target].Shield = 0f; E[target].Alive = false; E[target].Vel = new Vec2(0, 0);
            E[target].Deaths++; E[target].RoundDeaths++;
            E[target].RespawnTick = Tick + Ticks(E[target].Kind == EntityKind.Player ? Rules.RespawnSec : Rules.StressReviveSec);
            if (source >= 0) { E[source].Kills++; E[source].RoundKills++; }
            FactionKills[sourceFaction]++;
            Emit(MatchEventType.Kill, source, target, E[target].Pos);
            if (Rules.RoundSec > 0f) UpdateGolden();
        }

        void EmitHit(int source, int target, uint shotSeq, int projId, HitVerdict v, float amount)
        {
            if (Events == null) return;
            // 只为有玩家参与的命中发事件，避免机器人混战时事件泛滥
            if (E[target].Kind != EntityKind.Player && (source < 0 || E[source].Kind != EntityKind.Player)) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Hit, A = source, B = target, C = (int)shotSeq, D = (int)v, P = projId, X = E[target].Pos.X, Z = E[target].Pos.Z, V = amount };
            Events.OnEvent(in e);
        }

        // ------------------------------------------------------------------ 移动与碰撞
        void Move()
        {
            float max = Rules.ArenaSize;
            for (int i = 0; i < Count; i++)
            {
                if (cellOf[i] < 0 || !E[i].Alive || E[i].Kind == EntityKind.Player) continue; // 玩家已在 StepPlayer 中移动
                float r = Rules.Units[E[i].Unit].Radius;
                float nx = E[i].Pos.X + E[i].Vel.X * Dt;
                if (nx > r && nx < max - r && !Terrain.CircleBlocked(nx, E[i].Pos.Z, r)) E[i].Pos.X = nx;
                float nz = E[i].Pos.Z + E[i].Vel.Z * Dt;
                if (nz > r && nz < max - r && !Terrain.CircleBlocked(E[i].Pos.X, nz, r)) E[i].Pos.Z = nz;
            }
            // 单位互相挤开（一遍）
            for (int i = 0; i < Count; i++)
            {
                int c0 = cellOf[i];
                if (c0 < 0 || !E[i].Alive) continue;
                float ri = Rules.Units[E[i].Unit].Radius;
                int cx = c0 % gridN, cz = c0 / gridN;
                for (int z = Math.Max(0, cz - 1); z <= Math.Min(gridN - 1, cz + 1); z++)
                for (int x = Math.Max(0, cx - 1); x <= Math.Min(gridN - 1, cx + 1); x++)
                {
                    int c = z * gridN + x;
                    for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                    {
                        int j = cellItems[k];
                        if (j <= i || !E[j].Alive) continue;
                        if (!Rules.PlayerBodiesCollide && (E[i].Kind == EntityKind.Player || E[j].Kind == EntityKind.Player)) continue;
                        float rr = ri + Rules.Units[E[j].Unit].Radius;
                        Vec2 d = E[j].Pos - E[i].Pos;
                        float d2 = d.LenSq;
                        if (d2 >= rr * rr) continue;
                        float dist = (float)Math.Sqrt(d2);
                        Vec2 push = dist > 1e-4f ? d * ((rr - dist) * 0.5f / dist) : new Vec2(0.01f * ((i & 1) == 0 ? 1 : -1), 0.01f);
                        TryNudge(i, new Vec2(-push.X, -push.Z), ri);
                        TryNudge(j, push, rr - ri);
                    }
                }
            }
        }

        void TryNudge(int i, Vec2 d, float r)
        {
            float nx = E[i].Pos.X + d.X, nz = E[i].Pos.Z + d.Z;
            if (nx <= r || nz <= r || nx >= Rules.ArenaSize - r || nz >= Rules.ArenaSize - r) return;
            if (E[i].Kind == EntityKind.Player ? PlayerMotor.Blocked(nx, nz, r, Terrain, Rules.Zones, E[i].Faction) : Terrain.CircleBlocked(nx, nz, r)) return;
            E[i].Pos.X = nx; E[i].Pos.Z = nz;
        }

        // ------------------------------------------------------------------ 弹道
        void StepProjectiles()
        {
            for (int p = ProjCount - 1; p >= 0; p--)
            {
                Vec2 a = Proj[p].Pos;
                if (Proj[p].Lock >= 0)
                {
                    // 锁定弹道：追向目标当前位置。掩体挡住则作废；到达时由伤害管线判定闪避（闪避优先于命中）
                    int t = Proj[p].Lock;
                    float speed = Rules.Weapons[Proj[p].Weapon].ProjectileSpeed;
                    bool gone = false;
                    if (Tick >= Proj[p].DieTick || !E[t].Alive || !E[t].Deployed) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.TargetGone, 0f); }
                    else if (!Terrain.Los(a, E[t].Pos)) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.Blocked, 0f); }
                    if (!gone)
                    {
                        Vec2 to = E[t].Pos - a;
                        float d = to.Len;
                        if (d <= speed * Dt + Rules.Units[E[t].Unit].Radius)
                        {
                            Damage(Proj[p].Owner, Proj[p].Faction, t, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].ShotSeq, Proj[p].Id);
                            gone = true;
                        }
                        else { Vec2 dirT = to * (1f / d); Proj[p].Vel = dirT * speed; Proj[p].Pos = a + dirT * (speed * Dt); }
                    }
                    if (gone) Proj[p] = Proj[--ProjCount];
                    continue;
                }
                Vec2 b = a + Proj[p].Vel * Dt;
                bool dead = Tick >= Proj[p].DieTick || !Terrain.Los(a, b) || Terrain.SolidAt(b.X, b.Z);
                if (!dead)
                {
                    int hit = Proj[p].Rewind > 0f ? SegmentHitRewound(a, b, Proj[p].Faction, Proj[p].Rewind) : SegmentHit(a, b, Proj[p].Faction);
                    if (hit >= 0)
                    {
                        int owner = Proj[p].Owner;
                        Damage(owner, Proj[p].Faction, hit, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].ShotSeq, Proj[p].Id);
                        dead = true;
                    }
                }
                if (dead) { Proj[p] = Proj[--ProjCount]; continue; }
                Proj[p].Pos = b;
            }
        }

        /// <summary>带延迟补偿的弹道判定：玩家目标取 rewind 个 tick 之前的位置；非玩家目标仍按当前位置。</summary>
        int SegmentHitRewound(Vec2 a, Vec2 b, int faction, float rewind)
        {
            Vec2 ab = b - a;
            float len2 = ab.LenSq;
            int best = -1; float bestT = 2f;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int j = SlotEntity[q];
                if (!E[j].Alive || !E[j].Deployed || !Rules.IsHostile(faction, E[j].Faction)) continue;
                Vec2 pos;
                if (!PastPos(q, rewind, out pos)) continue;
                float t = len2 > 1e-8f ? Vec2.Dot(pos - a, ab) / len2 : 0f;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                float r = Rules.Units[E[j].Unit].Radius + 0.15f;
                if (Vec2.DistSq(a + ab * t, pos) <= r * r && t < bestT) { bestT = t; best = j; }
            }
            if (Count > SlotEntity.Length)
            {
                int other = SegmentHit(a, b, faction);
                if (other >= 0 && E[other].Kind != EntityKind.Player && best < 0) best = other;
            }
            return best;
        }

        int SegmentHit(Vec2 a, Vec2 b, int faction)
        {
            const float pad = 1.2f;
            int x0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - pad) / CellSize)), x1 = Math.Min(gridN - 1, (int)((Math.Max(a.X, b.X) + pad) / CellSize));
            int z0 = Math.Max(0, (int)((Math.Min(a.Z, b.Z) - pad) / CellSize)), z1 = Math.Min(gridN - 1, (int)((Math.Max(a.Z, b.Z) + pad) / CellSize));
            Vec2 ab = b - a;
            float len2 = ab.LenSq;
            int best = -1; float bestT = 2f;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int j = cellItems[k];
                    if (!E[j].Alive || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    float t = len2 > 1e-8f ? Vec2.Dot(E[j].Pos - a, ab) / len2 : 0f;
                    if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                    Vec2 q = a + ab * t;
                    float r = Rules.Units[E[j].Unit].Radius + 0.15f;
                    if (Vec2.DistSq(q, E[j].Pos) <= r * r && t < bestT) { bestT = t; best = j; }
                }
            }
            return best;
        }

        void Regen()
        {
            // 自动护盾恢复不因受击中断（GDD-01-R004）
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed) continue;
                var def = Rules.Units[E[i].Unit];
                if (E[i].Shield < def.MaxShield)
                {
                    E[i].Shield += def.RegenPerSec * Dt;
                    if (E[i].Shield > def.MaxShield) E[i].Shield = def.MaxShield;
                }
            }
        }

        /// <summary>状态摘要，用于确定性检查。</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < Count; i++)
            {
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].Pos.X)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].Pos.Z)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].Shield)) * 1099511628211UL;
                h = (h ^ (E[i].Alive ? 1u : 0u)) * 1099511628211UL;
            }
            return h;
        }

        public int AliveCount()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (E[i].Alive && E[i].Deployed) n++;
            return n;
        }
    }
}
