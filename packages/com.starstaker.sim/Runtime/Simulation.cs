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
        /// <summary>
        /// 位置、朝向、高度与玩家的全部运动状态。唯一定义在 MotorState（Motor.cs）：玩家由 PlayerMotor.Step 直接改它，
        /// 非玩家单位只用其中的 Pos、Vel、Facing、Y。
        /// </summary>
        public MotorState M;
        public float Shield;   // 角色只有护盾（GDD-01-R003.1）
        public int NextAttackTick, RespawnTick;      // 机器人与怪物的出手间隔按服务器时钟
        public int PendTarget, PendLeft, PendPart; public float PendAmount; public uint PendSeq; // 突进中尚未结算的近战出手（PendPart：出手时判定打中的部位，-1 为没有）
        public int FocusTarget, FocusTicks, FocusHitTick, MicroTrackUntil, SweptBy, SweptUntil; /* SweptBy、SweptUntil：被谁的横扫打中、到哪一刻为止他照上来直接满聚焦 */ public float BeamAim, BeamPitch; public uint LastPulseSeq; // 激光聚焦：对同一目标持续命中的时间（GDD-02-R006.1）
        public int BeamUntilTick, BeamTarget;                          // 激光束的显示：到哪个 tick 为止、照着谁（-1 为没照到人）
        public bool PendFinisher; public int PendLayers; public float PendCharge; public float PendArcCos, PendReach; // 突进结束时结算的那一击：带不带冲击硬直、终结技的层数、蓄力程度（交叉特性用）
        public int StaggerCount, StaggerImmuneUntil, LastStaggerTick; // 统一记录硬直：4 次衰减后免疫（GDD-01-R007）
        public float ViewLag;                                          // 这名玩家的画面比服务器晚多少个 tick（用来估计他的延迟）
        public bool Golden;    // 金边（ARE-07）
        public int Target;
        public int DodgeBuffUntil;  // 闪避后伤害提高到哪个 tick 为止（电磁步枪，或移植了它的特性）
        public float SpinAmount; public bool SpinStaggers; // 正在转的大风车：每一下的伤害、带不带冲击硬直
        public int Headshots;       // 爆头了几次（数据收集用）
        public int Squad;      // 土著小怪属于哪个小队（0：不成队；PVE-111）
        public Vec2 ChaseFrom; public bool Chasing; public int NoChaseUntil; // 成队的小怪追玩家：从哪里开始追的、是不是正在追、放弃之后到哪个 tick 之前不再追（PVE-114）
        public RobotOrderKind Order;
        public Vec2 OrderPos, OrderPos2;
        public int ReadyTick;    // 对局里造的载具（ARC-R258）：到这个 tick 才组装好、坐得进去
        public int FormTo, FormDoneTick;   // 开着的车正在变形（ARC-R270）：变完之后换成的单位加 1（0 是没在变）、到哪个 tick 变完
        public bool IsCar;       // 停着的车（ARC-R99）：场上的一个单位，不动、不出手；玩家坐进去的时候它从场上取下
        public int TrapHitTick;  // 停着的车上一次被陷阱打到是哪个 tick（同一件陷阱的间隔，占位：所有陷阱共用一个）
        public int PulledTick;   // 守卫：上一次被引力雷拉着是哪个 tick（被拉着的时候不往回走）
        public bool Homing;      // 守卫：出了缓冲距离，正在归位——跑回岗位之前不理人（ARC-R115、R119）
        public float PostY;      // 守卫的岗位有多高（归位时放回去用）
        public bool Cloaked;     // 隐形的守卫：每个 tick 续上迷彩
        public bool Posted;      // 守在 OrderPos 的非机器人单位（内部关卡的守卫，ARC-R106）：与“奉命去某处的机器人”同一条规则——不追出那一点 RobotLeashDist 以外，没有目标就走回去
        public int OrderTarget;
        public bool PatrolBack;
        /// <summary>机器人正在跳（PVE-132：滞空强化就是玩家的跳跃滞空）：这期间按 JumpVel 水平移动，落地为止。</summary>
        public bool Jumping; public Vec2 JumpVel;
        /// <summary>这个 tick 寻路的目的地（SteerTo 记下）。</summary>
        public Vec2 SteerGoal; public int SteerTick;
        /// <summary>现在这条指令是玩家下的（不是指挥 AI）；这条指令下它已经因为“跳不过去”原地跳过一次了（PVE-137：每条指令只跳一次）。</summary>
        public bool OrderByPlayer, JumpRefused;
        public bool PlayerOrdered;  // 玩家给它下过指令：之后指挥 AI 不再改它的指令（PVE-121）
        public Vec2 CarryFrom, CarryTo; public int CarryStartTick, CarryEndTick; // 机器人、怪物被飓风或水卷走的那一段：从哪到哪、哪两个 tick 之间（PVE-61）
        public int WindTargetPlus1, WindPart;          // 机器人、怪物的近战前摇（M.WindLeft 在走）打算打谁（编号加 1，0 为没有在前摇）、打在哪个部位
        public Vec2 LastDry;                           // 最近一次脚下不是深水时站的位置（PVE-55：被水漫过时送回这里）
        public int ObjTarget;                          // 机器人、怪物正在打的副武器实体（FieldObject.Id；0 为没有）
        public int SiegeBuilding; public Vec2 SiegePos; // 土著正在拆的那一格墙：属于哪个象限（-1 为没有）、格子中心（PVE-08）
        public int Kills, Deaths;           // 本次进入以来的累计（ARE-09）
        public int RoundKills, RoundDeaths; // 当前回合（ARE-06）
    }

    public struct Projectile
    {
        public byte Room;     // 在哪个房间（出手者出手时所在的房间）：Pos、Y 是相对这个房间的形状说的
        public Vec2 Pos, Vel;
        public float Y, VelY;
        public bool Arc; public float Blast; // 抛射弹：受重力，落点爆炸
        public bool Derived;                 // 派生出来的弹道（残影打的、标靶派生的）：结算时不再触发肉鸽 6 级效果
        public float StaggerSec, FlightFull; public int BornTick; public bool QuickDodge; public bool Head; // Head：出手时瞄的是头（锁定的弹道追的是身体中心，所以记在这里）
        // 交叉特性记在弹道上的：命中带硬直、飞满这么久增伤到顶、命中后闪避快速冷却
        public int Owner;
        public byte Faction;
        public short Weapon;
        public int DieTick;
        public float Damage;
        public uint ShotSeq;  // 发射它的那次输入的序号（玩家）
        public int Lock;      // 弹性命中：锁定的目标实体；-1 为未锁定
        public ushort Id;
        public byte Band;     // 出手时出手者所在的高度分带（Terrain.Band；飞行中为 0）：WLD-80、86 按它判
        public sbyte Part;    // 锁定的弹道：出手时瞄中的部位（-1 为没有）；没锁定的弹道打中哪个部位在碰到时按位置判
    }

    public struct PodState
    {
        public int Charges, NextChargeTick, Remaining, NextIndex, PodsUsed;
        public int First;               // 这个阵营的机器人在实体表里从哪里开始（共 PodRules.TotalUnits 个）
        public bool RallySet;           // 下过集合点；没下过时机器人在落点待命（GDD-06-R053）
        public int Waiting, NextProduceTick; // PvE：车间已经造好、还没发出去的台数；下一台什么时候造好（GDD-06-R036）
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
        /// <summary>每个实体的部位状态；没有部位的单位为 null。实体换成带部位的单位时在 Spawn 里分配。</summary>
        public readonly PartState[][] Parts;
        public readonly PodState[] Pods;
        public readonly Vec2[] Rally;        // 每个阵营的集合点：全队共用最后一次指令位置
        public IEventSink Events;
        public int Winner = -1;
        public bool Ended;
        public readonly IDamageStage[] DamageStages;
        readonly IWinEvaluator win;
        readonly Rng rng;
        readonly Rng combatRng; // 出手时掷的骰子（打偏、锁定）单独一个，不去动刷怪、地形事件用的那个：加一种骰子不会改变怪物从哪来
        readonly float maxSight;
        readonly int retargetTicks;
        readonly float segmentPad; // 弹道查网格时的放宽量：不小于最大的身体（含部位）伸出范围加命中余量

        // 空间哈希
        const float CellSize = 6f;
        const float SegmentPadMin = 1.2f; // 弹道查网格的放宽量至少这么多（身体半径加命中余量；见 segmentPad）
        readonly int gridN;
        readonly int[] cellStart;
        readonly int[] cellItems;
        readonly int[] cellOf;

        // 寻路距离场缓存
        readonly DistanceField[] fields = new DistanceField[8];
        int fieldBuildsThisTick;
        public int NavFieldBuilds; // 开局以来重算过多少张寻路场（压测与测试读）

        // 指令队列
        enum CmdKind : byte { RobotOrder, DeployPod, UseElement, DropElement, DropGear, DropMaterial, BuildVehicle }
        struct Cmd
        {
            public CmdKind Kind;
            public int Faction, Robot, Target; public RobotOrderKind Order; public Vec2 Pos, Pos2;
            public bool ByPlayer;   // 机器人指令：是玩家下的（不是指挥 AI 下的）
        }
        readonly List<Cmd> cmds = new List<Cmd>(256);

        struct PendingDrop { public int Faction, LandTick, Serial, N; public Vec2 Pos; }
        int[] podOf;       // 实体 -> 它在哪一个还没落地的运兵舱里（舱的序号，0 为不在）
        int podSerial;
        readonly List<PendingDrop> drops = new List<PendingDrop>(16);

        // 每个玩家席位的输入队列（抖动缓冲）
        public const int InputQueueSize = 32;
        public readonly int[] SlotOf;            // 实体 -> 席位，非玩家为 -1
        public readonly int[] SlotEntity;        // 席位 -> 实体
        readonly InputCmd[][] inQ;
        readonly uint[][] inSeq, inTime;
        readonly float[][] inView;
        readonly float[] lastView;
        // 每个实体的位置历史（延迟补偿用）：玩家出手时，候选目标不分玩家、机器人、怪物，都回退到出手者当时看到的位置
        const int PosHist = 32;
        readonly Vec2[][] posHist;
        readonly float[][] yHist;
        readonly bool[][] aliveHist;
        readonly byte[][] roomHist;   // 那时在哪个房间：回溯判定只认和出手者同一个房间的历史位置
        readonly int[] inHead, inCount;
        /// <summary>每个席位的装备属性等级 [席位][Attr.*]（GDD-05-R006）。装备库做出来之前取规则集里的测试值（EquipRules.Start*）。</summary>
        public readonly byte[][] Attrs;
        public readonly InputCmd[] LastInput;
        public readonly uint[] LastSeq, LastClientTime; // 最后处理的输入：序号与客户端时间戳
        public readonly int[] InputUnderruns, InputCatchups;
        ushort nextProjId = 1;

        public Simulation(MatchRuleSet rules)
        {
            Rules = rules;
            Dt = 1f / rules.TickHz;
            retargetTicks = Math.Max(1, Ticks(rules.UnitRetargetSec));
            rng = new Rng(rules.Seed);
            combatRng = new Rng(rules.Seed ^ 0x434D4254);
            var spawns = new Vec2[rules.Factions.Length];
            for (int f = 0; f < spawns.Length; f++) spawns[f] = rules.Factions[f].Spawn;
            var roomTable = rules.MakeRooms(); // 房间表：所有建地形的路子都从这里拿（ARC-R155）
            if (rules.LandformTerrain)
            {
                Terrain = new Terrain(rules.ArenaSize);
                Terrain.SetRooms(roomTable);
                Terrain.LoadZone(rules);
            }
            else if (rules.TerrainTemplates != null && rules.TerrainTemplates.Length > 0)
            {
                Terrain = new Terrain(rules.ArenaSize);
                Terrain.SetRooms(roomTable);
                Terrain.LoadArenaTemplate(Terrain.MainRoom, rules.TerrainTemplates[0], rules.Octagon, rules.Zones);
            }
            else
            {
                Terrain = Terrain.Generate(rules.ArenaSize, rules.WallDensity, rng, spawns, rules.SpawnWallClearance);
                Terrain.SetRooms(roomTable);
            }
            Terrain.ApplyRules(rules);

            int n = rules.Monsters;
            for (int f = 0; f < rules.Factions.Length; f++)
                n += rules.Factions[f].Players + (rules.Factions[f].HasPods ? rules.Pods.TotalUnits : 0);
            if (rules.Pve.Active) n += PveEntityCount(rules);
            VehicleFirst = n; n += VehicleSlotCount(rules);   // 对局里造的载具（ARC-R250）占的位置
            n += SquadEntityCount(rules);
            Count = n;
            E = new Entity[n];
            Parts = new PartState[n][];
            podOf = new int[n];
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
            Attrs = new byte[slots][];
            for (int q = 0; q < slots; q++)
            {
                Attrs[q] = new byte[Attr.Count];
                for (int a = 0; a < Attr.Count; a++)
                {
                    Attrs[q][a] = 0; // 属性只来自穿上的装备（Wear）
                }
            }
            inQ = new InputCmd[slots][]; inSeq = new uint[slots][]; inTime = new uint[slots][]; inView = new float[slots][]; lastView = new float[slots];
            for (int q = 0; q < slots; q++)
            {
                inQ[q] = new InputCmd[InputQueueSize]; inSeq[q] = new uint[InputQueueSize]; inTime[q] = new uint[InputQueueSize]; inView[q] = new float[InputQueueSize];
            }
            posHist = new Vec2[n][]; aliveHist = new bool[n][]; yHist = new float[n][]; roomHist = new byte[n][];
            for (int i = 0; i < n; i++) { posHist[i] = new Vec2[PosHist]; aliveHist[i] = new bool[PosHist]; yHist[i] = new float[PosHist]; roomHist[i] = new byte[PosHist]; }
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
                    short unit = (short)rules.InitialPlayerUnits[p % rules.InitialPlayerUnits.Length];
                    SlotOf[idx] = slot; SlotEntity[slot] = idx; slot++;
                    Spawn(idx++, EntityKind.Player, f, unit, Terrain.MainRoom, rules.DynamicJoin ? fs.Spawn : FindFree(Terrain.MainRoom, fs.Spawn, rules.SpawnSpread), !rules.DynamicJoin);
                }
                if (fs.HasPods)
                {
                    Pods[f].Charges = rules.Pods.StartCharges;
                    Pods[f].NextChargeTick = Ticks(rules.Pods.ChargeIntervalSec);
                    Pods[f].Remaining = rules.Pods.TotalUnits;
                    Pods[f].NextIndex = idx; Pods[f].First = idx;
                    // 还没投放的机器人先记成第一个运兵舱的兵种；真正的兵种在投放时按运兵舱次序定（TryDeployPod）
                    for (int r = 0; r < rules.Pods.TotalUnits; r++)
                        Spawn(idx++, EntityKind.Robot, f, (short)rules.Pods.PodUnitDefs[0], Terrain.MainRoom, fs.Spawn, false);
                }
            }
            for (int m = 0; m < rules.Monsters; m++)
            {
                var p = FindFree(Terrain.MainRoom, new Vec2(rules.ArenaSize * 0.5f, rules.ArenaSize * 0.5f), rules.ArenaSize * rules.MonsterSpawnSpread);
                Spawn(idx++, EntityKind.Monster, rules.WildFaction, (short)rules.MonsterUnit, Terrain.MainRoom, p, true);
            }

            if (rules.Pve.Active) InitPve(idx);
            if (rules.Squad.Active) InitSquad(n - SquadEntityCount(rules));
            InitRobotEnhance();
            if (rules.Growth.Enabled) InitGrowth();
            if (rules.Inner.Enabled) InitInner();
            if (rules.Yard.Enabled) InitYard();   // 载具试验场（ARC-R229、R230）：停着的载具
            if (VehicleSlotCount(rules) > 0) InitVehicleBuild();   // 对局里造载具（ARC-R250）
            if (InfiltrationOn) InitInfiltration();   // 要在堡垒（InitPve）之后：入口按定型出来的建筑算
            if (Terrain.Mech != null) InitMech();

            float ms = 0, reach = 0;
            for (int u = 0; u < rules.Units.Length; u++)
            {
                ms = Math.Max(ms, rules.Units[u].SightRange);
                reach = Math.Max(reach, rules.Units[u].Radius);
                foreach (var part in rules.Units[u].Parts) reach = Math.Max(reach, (float)Math.Sqrt(part.Forward * part.Forward + part.Side * part.Side) + part.Radius);
            }
            maxSight = ms;
            segmentPad = Math.Max(SegmentPadMin, reach + rules.ProjectileHitPad);

            gridN = (int)Math.Ceiling(rules.ArenaSize / CellSize) + 1;
            cellStart = new int[gridN * gridN + 1];
            cellItems = new int[n];
            cellOf = new int[n];
            for (int i = 0; i < fields.Length; i++) fields[i] = new DistanceField(Terrain.NavN);

            DamageStages = new IDamageStage[] { new HostilityStage(), new LevelBandStage(), new InvulnerabilityStage(), new BarrierStage(), new BrokenPartStage(), new SingleHitCapStage() };
            win = rules.WinEvaluator == "squad" ? WinEvaluators.Squad(rules.Squad.WinConditions) : WinEvaluators.Create(rules.WinEvaluator);
            if (rules.Squad.Active != (rules.WinEvaluator == "squad")) throw new ArgumentException("Squad.Active and WinEvaluator=squad go together");
            InitArena();
            RebuildSpatial();
            UpdateVisibility();
        }

        /// <summary>秒换算成 tick。唯一的换算在 PlayerMotor.Ticks。</summary>
        public int Ticks(float seconds) { return PlayerMotor.Ticks(seconds, Rules.TickHz); }

        /// <summary>把实体 i 放到 room 号房间的 pos。</summary>
        void Spawn(int i, EntityKind kind, int faction, short unit, int room, Vec2 pos, bool deployed)
        {
            E[i] = new Entity
            {
                Kind = kind, Faction = (byte)faction, Unit = unit, M = OnGround(new MotorState(), room, pos), Alive = deployed, Deployed = deployed,
                Shield = MaxShield(kind, i, unit), ViewLag = -1f, Target = -1, OrderTarget = -1, Order = RobotOrderKind.Move, OrderPos = pos, OrderPos2 = pos,
                SiegeBuilding = -1, PendPart = -1,
            };
            int parts = Rules.Units[unit].Parts.Length;
            if (parts == 0) Parts[i] = null;
            else if (Parts[i] == null || Parts[i].Length != parts) Parts[i] = new PartState[parts];
            else Array.Clear(Parts[i], 0, parts);
        }

        /// <summary>实体 e 的某项装备属性等级；不是玩家的为 0。</summary>
        public byte AttrOf(int e, int attr)
        {
            int q = SlotOf[e];
            if (q >= 0) return Attrs[q][attr];
            return robotEnhance != null && robotEnhance[e] != null ? robotEnhance[e][attr] : (byte)0; // 机器人：它那个运兵舱的强化（GDD-06-R003、R004）
        }

        /// <summary>每个运兵舱的强化（Rules.Pods.PodEnhance 解析出来的；没有强化为空表）与每台机器人身上的那一份（没有为 null）。</summary>
        byte[][] podEnhance; byte[][] robotEnhance;
        /// <summary>每台机器人带 3 级肉鸽的那个维度（加 1；0 为还没投放过）。投放时随机定，用自己的随机数，不打乱别处的随机序列。</summary>
        byte[] robotRog; Rng robotRogRng;

        /// <summary>解析并检查机器人的强化配置：单项 0 到 10，一个运兵舱合计不超过 20（GDD-06-R003.2、R004.1）。</summary>
        void InitRobotEnhance()
        {
            string text = Rules.Pods.PodEnhance ?? "";
            if (text.Length == 0) { podEnhance = new byte[0][]; return; }
            string[] pods = text.Split(';');
            podEnhance = new byte[pods.Length][];
            for (int k = 0; k < pods.Length; k++)
            {
                var row = new byte[Attr.All]; int total = 0;
                foreach (var a in Loadout.ParseAffixes(pods[k], "Pods.PodEnhance pod " + k))
                {
                    if (a.Level < 0 || a.Level > Rules.Equip.AttrMax) throw new ArgumentException("Pods.PodEnhance pod " + k + ": " + Attr.Names[a.Attr] + " " + a.Level + " is outside 0 to " + Rules.Equip.AttrMax);
                    if (row[a.Attr] != 0) throw new ArgumentException("Pods.PodEnhance pod " + k + " names " + Attr.Names[a.Attr] + " twice");
                    // 充能速度、充能次数是副武器的属性，落在机器人身上没有效果（用户 2026-12-11：“充能速度充能次数是副武器的，对PvP机器人无效即可”）：可以写，不起作用。
                    // 滞空是玩家那种跳跃滞空（失重）：机器人靠它跳过水面到另一个岛（TryRobotJump，PVE-132）
                    row[a.Attr] = (byte)a.Level; total += a.Level;
                }
                if (total > Rules.Pods.EnhanceMaxPoints) throw new ArgumentException("Pods.PodEnhance pod " + k + " spends " + total + " points; the most is " + Rules.Pods.EnhanceMaxPoints);
                podEnhance[k] = row;
            }
            robotEnhance = new byte[E.Length][];
        }

        /// <summary>第 pod 个投放的运兵舱里的机器人 e 带上那一舱的强化；护盾按强化后的上限给满。</summary>
        void EnhanceRobot(int e, int pod)
        {
            if (robotRog == null) { robotRog = new byte[E.Length]; robotRogRng = new Rng(Rules.Seed ^ 0x524F424F); }
            robotRog[e] = (byte)(1 + robotRogRng.Range(0, Rog.Dims));
            if (robotEnhance == null) return;
            robotEnhance[e] = podEnhance[pod % podEnhance.Length];
        }

        /// <summary>实体 e 的最大护盾：单位表里的数；玩家再按装备的“护盾上限”属性放大（GDD-05-R006）。凡是要用“最大护盾”的地方都问它。</summary>
        public float MaxShieldOf(int e) { return MaxShield(E[e].Kind, e, E[e].Unit); }
        float MaxShield(EntityKind kind, int e, int unit)
        {
            float max = Rules.Units[unit].MaxShield * Rules.Pve.PartyShield(unit);
            // 护盾上限属性：玩家来自装备（GDD-05-R006），机器人来自强化（GDD-06-R003）；同一条换算
            // 开着车的玩家：护盾就是车的血量（ARC-R95），不按自己装备的护盾上限放大
            int lv = (kind == EntityKind.Player || kind == EntityKind.Robot) && !Rules.Units[unit].Drivable ? AttrOf(e, Attr.Shield) : 0;
            return lv > 0 ? max * Rules.Equip.ShieldMul(lv) : max;
        }

        /// <summary>把一份运动状态放到 pos 处的地面上（出生、复活、换地形、运兵舱落地都用它）。平地上高度就是 0。</summary>
        /// <summary>
        /// 点 p 离守卫 i 的岗位多远（平方）：站岗的守卫，岗位是一个点；巡逻的守卫（ARC-R122），岗位是它来回走的那一段路。
        /// 追踪距离、缓冲距离、被引力雷拉走的上限，量的都是这个距离。
        /// </summary>
        public float PostDistSq(int i, Vec2 p)
        {
            // 按守卫所在房间的形状量（ARC-R166）：以岗位为原点，在那里的地面内量（平地上就是平面上的距离；球面上是岗位那一处切平面里的距离）
            var shape = Terrain.ShapeOf(E[i].M.Room);
            Vec2 a = E[i].OrderPos, b = E[i].Order == RobotOrderKind.Patrol ? E[i].OrderPos2 : a, d = shape.Delta(a, b), q = shape.Delta(a, p);
            float len2 = d.LenSq;
            if (len2 < 1e-6f) return q.LenSq;
            float t = (q.X * d.X + q.Z * d.Z) / len2;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return (q - d * t).LenSq;
        }

        /// <summary>单位 i 朝 p 走的方向与大致距离（在它脚下的地面内；按它所在房间的形状，平地上就是 p 减去它的位置）。机器人、怪物、守卫的 AI 量方向、距离都用它。</summary>
        Vec2 Toward(int i, Vec2 p) { return Terrain.ShapeOf(E[i].M.Room).Delta(E[i].M.Pos, p); }

        /// <summary>放到 room 号房间的 pos，站在地上。换房间的唯一写法之一（另一处是传送装置，第 2 步）。</summary>
        MotorState OnGround(MotorState m, int room, Vec2 pos)
        {
            m.Room = (byte)room; m.Pos = pos; m.Y = Terrain.StandHeight(room, pos.X, pos.Z); m.PeakY = m.Y;
            return m;
        }

        /// <summary>room 号房间里 near 附近 spread 以内一处放得下人的地方；找不到返回 near。</summary>
        Vec2 FindFree(int room, Vec2 near, float spread)
        {
            for (int k = 0; k < 64; k++)
            {
                var p = new Vec2(near.X + rng.Range(-spread, spread), near.Z + rng.Range(-spread, spread));
                float m = Rules.SpawnEdgeMargin;
                if (p.X < m || p.Z < m || p.X > Rules.ArenaSize - m || p.Z > Rules.ArenaSize - m) continue;
                if (!Terrain.CircleBlocked(room, p.X, p.Z, Rules.SpawnClearRadius)) return p;
            }
            return near;
        }

        // ------------------------------------------------------------------ 指令入口（ICommandSink）
        /// <summary>试玩录像用（LocalMatch）：玩家进场、每一条交进来的输入各通知一次。平时为 null。</summary>
        public IPlayTap PlayTap;

        public void SubmitInput(int entity, InputCmd input, uint seq, uint clientTimeMs, float viewTick)
        {
            if ((uint)entity >= (uint)Count) return;
            int q = SlotOf[entity];
            if (q < 0) return;
            if (PlayTap != null) PlayTap.Input(Tick, entity, input);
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

        /// <summary>
        /// 玩家下的机器人指令（ArenaHost 收到客户端的指令走这里；指挥 AI 走上面那个）。玩家指挥过的机器人，指挥 AI 之后不再改它的指令（PVE-121）：
        /// 2026-12-10 在 Unity 里实测，守堡垒的指挥 AI 每 2 秒给全体机器人重新下一次移动指令，玩家下的巡逻、维修两秒内就被盖掉。
        /// </summary>
        public void SubmitPlayerRobotOrder(int faction, int robot, RobotOrderKind kind, Vec2 pos, int target)
        {
            cmds.Add(new Cmd { Kind = CmdKind.RobotOrder, Faction = faction, Robot = robot, Order = kind, Pos = pos, Pos2 = pos, Target = target, ByPlayer = true });
        }

        public void SubmitDeployPod(int faction, Vec2 pos, Vec2 rally)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DeployPod, Faction = faction, Pos = pos, Pos2 = rally });
        }

        public void SubmitUseElement(int entity, int dim, bool onSecondary)
        {
            cmds.Add(new Cmd { Kind = CmdKind.UseElement, Robot = entity, Target = dim, Faction = onSecondary ? 1 : 0 });
        }

        public void SubmitDropElement(int entity, int dim)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropElement, Robot = entity, Target = dim });
        }

        public void SubmitDropGear(int entity, int item)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropGear, Robot = entity, Target = item });
        }

        /// <summary>造一辆载具（ARC-R250）：在下一个 tick 里造（与别的指令一起，事件随那一 tick 发出去）。unit 为 -1：没有这辆，发“造不了”。</summary>
        public void SubmitBuildVehicle(int entity, int unit)
        {
            cmds.Add(new Cmd { Kind = CmdKind.BuildVehicle, Robot = entity, Target = unit });
        }

        public void SubmitDropMaterial(int entity, int material)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropMaterial, Robot = entity, Target = material });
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
                    case CmdKind.UseElement:
                        UseElement(c.Robot, c.Target, c.Faction != 0);
                        break;
                    case CmdKind.DropElement:
                        DiscardElement(c.Robot, c.Target);
                        break;
                    case CmdKind.DropGear:
                        DiscardGear(c.Robot, c.Target);
                        break;
                    case CmdKind.DropMaterial:
                        DiscardMaterial(c.Robot, c.Target);
                        break;
                    case CmdKind.BuildVehicle:
                        BuildVehicle(c.Robot, c.Target);
                        break;
                }
            }
            cmds.Clear();
        }

        /// <summary>地面上的近战单位：不找天生会飞的目标（够不着，它们也不会落地）。单位自己找目标与自动指挥调兵用同一个判断。</summary>
        public bool GroundMelee(int unit) { var d = Rules.Units[unit]; return Rules.Weapons[d.Weapon].ProjectileSpeed <= 0f && d.FlyHeight <= 0f; }

        void SetOrder(int i, Cmd c)
        {
            if (E[i].PlayerOrdered && !c.ByPlayer) return;   // 玩家指挥过的机器人不听指挥 AI 的（PVE-121）
            if (c.ByPlayer) E[i].PlayerOrdered = true;
            E[i].OrderByPlayer = c.ByPlayer; E[i].JumpRefused = false;
            E[i].Order = c.Order; E[i].OrderPos = c.Pos; E[i].OrderPos2 = c.Pos2; E[i].OrderTarget = c.Target;
            // 巡逻：在机器人此刻所在的位置与指定的那一点之间来回（用户 2026-12-10：“巡逻就是从机器人当前位置到鼠标指定位置，来回巡逻”）
            if (c.Order == RobotOrderKind.Patrol) { E[i].OrderPos = E[i].M.Pos; E[i].OrderPos2 = c.Pos; }
            E[i].PatrolBack = false; E[i].Target = -1;
        }

        // ------------------------------------------------------------------ 运兵舱（TDD-05 A13）
        public const int RefusedNoCharge = 1, RefusedNoUnits = 2, RefusedZone = 3, RefusedNoFriendly = 4, RefusedBlocked = 5;

        void TryDeployPod(int f, Vec2 pos, Vec2 rally)
        {
            if ((uint)f >= (uint)Rules.Factions.Length || !Rules.Factions[f].HasPods) return;
            if (Rules.Pods.ProduceEverySec > 0f) { PlaceBeacon(f, pos, rally); return; } // PvE：运兵舱由车间自动发，这条指令是放信标（GDD-06-R037）
            const int room = Terrain.MainRoom; // 运兵舱落在主房间（指令里还不带房间）
            int refuse = 0;
            if (Pods[f].Charges <= 0) refuse = RefusedNoCharge;
            else if (Pods[f].Remaining <= 0) refuse = RefusedNoUnits;
            else if (Terrain.CircleBlocked(room, pos.X, pos.Z, Rules.SpawnClearRadius)) refuse = RefusedBlocked;
            else
            {
                for (int z = 0; z < Rules.Zones.Count; z++)
                    if ((Rules.Zones[z].Flags & ZoneFlags.NoPodDrop) != 0 && Rules.Zones[z].Room == room && Rules.Zones[z].InBox(pos)) { refuse = RefusedZone; break; }
                if (refuse == 0)
                {
                    // 只能落在己方单位附近（GDD-06-R031）
                    float r2 = Rules.Pods.MaxDistFromFriendly * Rules.Pods.MaxDistFromFriendly;
                    bool near = false;
                    for (int i = 0; i < Count; i++)
                        if (E[i].Alive && E[i].Deployed && E[i].Faction == f && E[i].M.Room == room && Vec2.DistSq(E[i].M.Pos, pos) <= r2) { near = true; break; }
                    if (!near) refuse = RefusedNoFriendly;
                }
            }
            if (refuse != 0) { Emit(MatchEventType.PodRefused, f, refuse, pos); return; }

            int n = Math.Min(Rules.Pods.PodSize, Pods[f].Remaining);
            var defs = Rules.Pods.PodUnitDefs;
            short unit = (short)defs[Pods[f].PodsUsed % defs.Length];
            podSerial++;
            for (int k = 0; k < n; k++) { E[Pods[f].NextIndex + k].Unit = unit; podOf[Pods[f].NextIndex + k] = podSerial; EnhanceRobot(Pods[f].NextIndex + k, Pods[f].PodsUsed); }
            drops.Add(new PendingDrop { Faction = f, LandTick = Tick + Ticks(Rules.Pods.DropDelaySec), Serial = podSerial, N = n, Pos = pos });
            Pods[f].Charges--; Pods[f].Remaining -= n; Pods[f].NextIndex += n; Pods[f].PodsUsed++;
            Rally[f] = rally; Pods[f].RallySet = true;
            Emit(MatchEventType.PodCalled, f, n, pos);
        }

        /// <summary>
        /// PvE 的车间（GDD-06-R036、R055）：每 ProduceEverySec 造好一台，在场的、在舱里的、待发的合计不超过 TotalUnits；
        /// 每满 PodSize 台向信标发一舱，到上限时不足一舱也发。被打掉的机器人让出名额，车间接着造。对局没在进行（没开始、已结束）时停产。
        /// </summary>
        void ProducePods(int f)
        {
            if (Phase != PvePhase.Swarm && Phase != PvePhase.Boss) return;
            // 机器人由车间生产（GDD-06-R015.1）：没有一座正在工作的车间（被毁、断电、被渗透）就停产，造到一半的那一台原地等着；
            // 车间恢复工作后接着造（R015.4）。已经造好的也要等车间恢复才发舱
            if (!AnyFacilityWorking(FacilityKind.Workshop)) { Pods[f].NextProduceTick++; return; }
            var pr = Rules.Pods;
            int fielded = 0;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits; i++) if (E[i].Alive || podOf[i] != 0) fielded++;
            if (fielded + Pods[f].Waiting < pr.TotalUnits && Tick >= Pods[f].NextProduceTick)
            {
                Pods[f].Waiting++;
                Pods[f].NextProduceTick = Tick + Ticks(pr.ProduceEverySec);
            }
            if (Pods[f].Waiting < pr.PodSize && (Pods[f].Waiting == 0 || fielded + Pods[f].Waiting < pr.TotalUnits)) return;
            // 信标不再合法（不在堡垒旁，附近也没有己方机器人）就回到默认落点（GDD-06-R054）
            if (!BeaconValid(f, Beacon[f])) { Beacon[f] = DefaultBeacon(f); Emit(MatchEventType.BeaconPlaced, f, 0, Beacon[f]); }
            int n = Math.Min(pr.PodSize, Pods[f].Waiting), taken = 0;
            short unit = (short)pr.PodUnitDefs[Pods[f].PodsUsed % pr.PodUnitDefs.Length];
            podSerial++;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits && taken < n; i++)
            {
                if (E[i].Alive || podOf[i] != 0) continue;
                E[i].Unit = unit; podOf[i] = podSerial; taken++; EnhanceRobot(i, Pods[f].PodsUsed);
            }
            drops.Add(new PendingDrop { Faction = f, LandTick = Tick + Ticks(pr.DropDelaySec), Serial = podSerial, N = n, Pos = Beacon[f] });
            Pods[f].Waiting -= n; Pods[f].PodsUsed++;
            Emit(MatchEventType.PodCalled, f, n, Beacon[f]);
        }

        void UpdatePods()
        {
            for (int f = 0; f < Pods.Length; f++)
            {
                if (!Rules.Factions[f].HasPods) continue;
                if (Rules.Pods.ProduceEverySec > 0f) { ProducePods(f); continue; }
                if (Showdown) continue;   // 决战：充能作废，不再充（GDD-06-R011）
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
                int first = Pods[dr.Faction].First;
                for (int i = first; i < first + Rules.Pods.TotalUnits; i++)
                {
                    if (podOf[i] != dr.Serial) continue;
                    podOf[i] = 0;
                    Vec2 at = FindFree(Terrain.MainRoom, dr.Pos, Rules.Pods.LandingSpread);
                    Spawn(i, EntityKind.Robot, dr.Faction, E[i].Unit, Terrain.MainRoom, at, true); // 整个实体重新开始：被打掉的机器人让出的编号上不留旧状态
                    E[i].OrderPos = Pods[dr.Faction].RallySet ? Rally[dr.Faction] : at; // 没下过集合点就在落点待命（GDD-06-R053）
                }
                Emit(MatchEventType.PodLanded, dr.Faction, dr.N, dr.Pos);
                drops.RemoveAt(d);
            }
        }

        // ------------------------------------------------------------------ 主循环
        public void Step()
        {
            Tick++;
            if (Terrain.Mech != null) StepMech();   // 先算机关：平台这一个 tick 走不走、门开没开
            if (Terrain.HasFort) StepFortDoors();   // 堡垒的门：这一个 tick 开不开（ARC-R305）
            Terrain.SetMoverTick(Tick);   // 会动的方块体摆到这一个 tick 的位置（没有的场地什么都不做）
            fieldBuildsThisTick = 0;
            ApplyCommands();
            UpdatePods();
            UpdateArenaClock();
            if (Rules.Pve.Active) StepPve();
            if (Rules.Inner.Enabled) StepInner();
            if (Rules.Yard.Enabled || VehicleSlotCount(Rules) > 0) StepCars();   // 试验场、对局里造的车：上车、下车（与内部世界的车同一段）
            if (InfiltrationOn) StepInfiltration();
            UpdateRespawns();
            RebuildSpatial();
            if (Rules.VisibilityEveryTicks <= 1 || Tick % Rules.VisibilityEveryTicks == 0) UpdateVisibility();
            UnitBrains();
            PlayerActions();
            Move();
            StepProjectiles();
            if (RogMain != null) StepGrowth();
            Regen();
            RecordHistory();
            if (Rules.Squad.Active) StepSquad();
            if (!Ended)
            {
                int w = win.Evaluate(this);
                if (w >= 0) { Winner = w; Ended = true; Emit(MatchEventType.MatchEnd, w, (int)WonBy, new Vec2(0, 0)); }
            }
        }

        void Emit(MatchEventType t, int a, int b, Vec2 p, int c)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = t, A = a, B = b, C = c, X = p.X, Z = p.Z };
            Events.OnEvent(in e);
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
                Vec2 at; int room;
                if (E[i].Kind == EntityKind.Player)
                {
                    if (!Rules.PlayersRespawn) continue;
                    if (Showdown) continue; // 决战：玩家不能复活（SQD-05）
                    int q = SlotOf[i];
                    if (displaced != null && displaced[q])
                    {
                        // 被飓风卷走、被洪水冲走的玩家出现在目的地：不是死亡，护盾原样；运动状态同样整个换新（只留朝向与飞行等级）
                        displaced[q] = false;
                        room = E[i].M.Room; // 卷走、冲走都在同一个房间里
                        E[i].M = new MotorState { Facing = E[i].M.Facing, Flight = E[i].M.Flight, FlaskCharges = E[i].M.FlaskCharges }; // 血瓶剩几次不因死亡而变
                        E[i].PendLeft = 0; E[i].FocusTicks = 0; E[i].FocusTarget = -1; E[i].BeamUntilTick = 0; E[i].Target = -1;
                        at = displaceTo[q];
                    }
                    else
                    {
                    at = SpawnPoint(i, out room);
                    // 重生是个人状态重置（PVE-33）：玩家操作造成的状态一律不带过死亡，全部交给唯一的复位函数。
                    // 以后有“存酒”这类明确带到下一次复活的增益时，在增益自己的状态里保留，不在这里抄回运动状态。
                    ResetPlayerCombatState(i); // 复活后在安全区内限时无敌（ARE-18）
                    }
                }
                else
                {
                    if (!stress) continue;
                    room = Terrain.MainRoom;
                    at = E[i].Kind == EntityKind.Robot
                        ? FindFree(room, Rules.Factions[E[i].Faction].Spawn, Rules.StressReviveSpread)
                        : FindFree(room, new Vec2(Rules.ArenaSize * 0.5f, Rules.ArenaSize * 0.5f), Rules.ArenaSize * Rules.MonsterSpawnSpread);
                    if (E[i].Kind == EntityKind.Robot) { E[i].Order = RobotOrderKind.Move; E[i].OrderPos = Rally[E[i].Faction]; }
                    E[i].Target = -1;
                    E[i].Shield = MaxShieldOf(i);
                    E[i].M = new MotorState { Facing = E[i].M.Facing };
                    E[i].StaggerCount = 0; E[i].StaggerImmuneUntil = 0;
                }
                E[i].Alive = true;
                E[i].M = OnGround(E[i].M, room, at);
                if (Rules.Inner.Enabled && SlotOf[i] >= 0) InnerPlace(i);
                Emit(MatchEventType.Respawn, i, 0, E[i].M.Pos);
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
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure) { cellOf[i] = -1; continue; } // 建筑不是身体：不进网格
                int c = CellIndex(E[i].M.Pos);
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

        /// <summary>位移 d 朝哪一面：0 东、1 北（Z 正向）、2 西、3 南。</summary>
        public static int SideOf(Vec2 d) { return Math.Abs(d.X) >= Math.Abs(d.Z) ? (d.X >= 0f ? 0 : 2) : (d.Z >= 0f ? 1 : 3); }

        /// <summary>离 p 最近、正在近战前摇的敌对机器人或怪物（range 以内）；没有返回 -1。机器人玩家用它决定要不要躲。</summary>
        public int NearestWindingHostile(int room, Vec2 p, float range, int faction)
        {
            int best = -1; float bestD = range * range;
            for (int j = 0; j < Count; j++)
            {
                if (E[j].M.Room != room || E[j].WindTargetPlus1 == 0 || !E[j].Alive || !Rules.IsHostile(faction, E[j].Faction)) continue;
                float d = (E[j].M.Pos - p).LenSq;
                if (d < bestD) { bestD = d; best = j; }
            }
            return best;
        }

        /// <summary>room 号房间里离 p 最近的敌对实体。visFaction >= 0 时只考虑该阵营看得见的。</summary>
        public int NearestHostile(int room, Vec2 p, float range, int faction, int visFaction) { return NearestHostile(room, p, range, faction, visFaction, false); }

        /// <summary>faction 一方看得见、离 p 不超过 range 的敌对玩家里最近的一个；没有返回 -1。烟同样挡得住（GDD-03-R009.1）。</summary>
        public int NearestHostilePlayer(int room, Vec2 p, float range, int faction)
        {
            int best = -1; float bestD = range * range;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int j = SlotEntity[q];
                if (E[j].M.Room != room || !E[j].Alive || !E[j].Deployed || !Vis[faction][j] || !Rules.IsHostile(faction, E[j].Faction)) continue;
                float d = Vec2.DistSq(p, E[j].M.Pos);
                if (d >= bestD || (smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos))) continue;
                bestD = d; best = j;
            }
            return best;
        }

        /// <summary>同上；skipFlyers 为真时不算天生会飞的单位（UnitDef.FlyHeight 大于 0，它们不会落地）：地面上的近战单位索敌时用它，否则会追着头顶够不着的目标满图跑。</summary>
        public int NearestHostile(int room, Vec2 p, float range, int faction, int visFaction, bool skipFlyers)
        {
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                // 壳体、球面上坐标不能直接加减（格子分桶不成立）：直接遍历在场的单位，按真实距离比较。
                // 守卫、车这些不是玩家的单位也在里面（ARC-R166；原来只遍历玩家，因为 PvP 的球场上只有玩家）
                float bestS = range * range; int bs = -1;
                bool[] visS = visFaction >= 0 ? Vis[visFaction] : null;
                for (int j = 0; j < Count; j++)
                {
                    if (E[j].M.Room != room || !E[j].Alive || !E[j].Deployed || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    if (visS != null && !visS[j]) continue;
                    if (skipFlyers && Rules.Units[E[j].Unit].FlyHeight > 0f) continue;
                    Vec2 rel; float relY;
                    shape.Local(p, Rules.SightHeight, E[j].M.Pos, E[j].M.Y + Rules.SightHeight, out rel, out relY);
                    float d = rel.LenSq + relY * relY;
                    if (d < bestS && smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos)) continue; // 隔着烟看不见（与平地同一条）
                    if (d < bestS) { bestS = d; bs = j; }
                }
                return bs;
            }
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
                    if (E[j].M.Room != room || !E[j].Alive || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    if (vis != null && !vis[j]) continue;
                    if (skipFlyers && Rules.Units[E[j].Unit].FlyHeight > 0f) continue;
                    float d = Vec2.DistSq(p, E[j].M.Pos);
                    if (d < best && smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos)) continue; // 隔着烟看不见（GDD-03-R009.1）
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
                    if (Rules.Units[E[t].Unit].Brain == UnitBrain.Inert) { vis[t] = true; continue; } // 运输船是双方都知道在哪的目标：始终看得见（SQD-03）
                    vis[t] = AnyViewer(f, E[t].M.Room, E[t].M.Pos, E[t].M.Y);
                }
            }
            if (RogMain != null) { EyeVisibility(); StatusVisibility(); }
            // 人在内部世界里（ARC-R214）：敌方看不见外面的身体，不会把它当目标；自己一方照样看得见（半透明，告诉队友他在里面）
            if (InnerAway.Length > 0)
                for (int t = 0; t < Count; t++)
                    if (IsAway(t)) for (int f = 0; f < Vis.Length; f++) if (Rules.IsHostile(f, E[t].Faction)) Vis[f][t] = false;
        }

        /// <summary>f 一方有没有人看得见 room 号房间里 (p, py) 处的东西：只有同一个房间里的人看得见（ARC-R155）。</summary>
        bool AnyViewer(int f, int room, Vec2 p, float py)
        {
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                // 壳体、球面：直接遍历在场的单位（守卫这些不是玩家的单位也会看，ARC-R166）
                for (int v = 0; v < Count; v++)
                {
                    if (E[v].M.Room != room || E[v].Faction != f || !E[v].Alive || !E[v].Deployed) continue;
                    float r = Rules.Units[E[v].Unit].SightRange;
                    Vec2 rel; float relY;
                    shape.Local(E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight, out rel, out relY);
                    if (rel.LenSq + relY * relY > r * r) continue;
                    if (Terrain.Los(room, E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight)) return true;
                }
                return false;
            }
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
                    if (E[v].M.Room != room || E[v].Faction != f || !E[v].Alive) continue;
                    float r = Rules.Units[E[v].Unit].SightRange;
                    if (Vec2.DistSq(E[v].M.Pos, p) > r * r) continue;
                    if (Terrain.Los(room, E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight)) return true;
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
                if (E[i].Kind == EntityKind.Player || E[i].Kind == EntityKind.Structure || !E[i].Alive || !E[i].Deployed) continue;
                // 硬直：与玩家同一份状态（MotorState）、同一个生效函数；期间不移动、不索敌、不出手（PVE-34）
                PlayerMotor.ApplyPending(ref E[i].M, ActionSeq(i));
                if (Tick < E[i].CarryEndTick)
                {
                    // 被卷走的途中（PVE-61）：沿直线贴着地面被带到目的地，期间什么也做不了
                    float k = (Tick + 1 - E[i].CarryStartTick) / (float)(E[i].CarryEndTick - E[i].CarryStartTick);
                    E[i].M = OnGround(E[i].M, E[i].M.Room, E[i].CarryFrom + (E[i].CarryTo - E[i].CarryFrom) * k);
                    E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                    continue;
                }
                if (E[i].M.StaggerLeft > 0) { E[i].M.StaggerLeft--; E[i].M.Vel = new Vec2(0, 0); E[i].M.WindLeft = 0; E[i].WindTargetPlus1 = 0; continue; } // 硬直打断前摇
                if (E[i].WindTargetPlus1 > 0)
                {
                    // 近战前摇（PVE-67：看得见、躲得开）：原地站住；前摇走完时目标还在够得着的范围里才打中，走开了就落空
                    E[i].M.Vel = new Vec2(0, 0);
                    if (--E[i].M.WindLeft > 0) continue;
                    int wt = E[i].WindTargetPlus1 - 1; E[i].WindTargetPlus1 = 0;
                    var ww = Rules.Weapons[Rules.Units[E[i].Unit].Weapon];
                    if (Body(wt) && Rules.IsHostile(E[i].Faction, E[wt].Faction) && Toward(i, E[wt].M.Pos).Len <= ww.Range * Rules.Growth.RangeMul(NpcRog(i, Rog.Range)) + Rules.NpcWindupReachSlack
                        && (Parts[wt] != null || Math.Abs(E[wt].M.Y - E[i].M.Y) <= Rules.MeleeVertical) && !Terrain.BandsApart(BandOf(i), BandOf(wt)))
                        Damage(i, E[i].Faction, BandOf(i), wt, ww, ww.Damage * PartMul(i, PartEffect.DamageMul), 0, 0, E[i].WindPart);
                    continue;
                }
                var def = Rules.Units[E[i].Unit];
                if (def.Brain == UnitBrain.Inert) continue; // 运输船：不动、不索敌、不出手
                if (E[i].Jumping) { E[i].M.Vel = E[i].JumpVel; continue; } // 跳在空中的机器人：按起跳时定好的水平速度飞，落地之前不索敌、不出手、不转向
                if (def.Brain == UnitBrain.Animal) { AnimalBrain(i, def); continue; }
                int f = E[i].Faction;
                bool robot = E[i].Kind == EntityKind.Robot || E[i].Posted;   // 守卫按机器人的指令规则走（守在一点）
                bool canFight = !(robot && E[i].Order == RobotOrderKind.Repair);

                if ((Tick + i) % retargetTicks == 0 || (E[i].Target >= 0 && (!ValidTarget(E[i].Target) || E[E[i].Target].M.Room != E[i].M.Room)))
                {
                    if (!canFight) E[i].Target = -1;
                    else if (robot && E[i].Order == RobotOrderKind.Attack && ValidTarget(E[i].OrderTarget) && E[E[i].OrderTarget].M.Room == E[i].M.Room && Vis[f][E[i].OrderTarget]
                             && Rules.IsHostile(f, E[E[i].OrderTarget].Faction))
                        E[i].Target = E[i].OrderTarget;
                    else if (def.HuntsPlayers && Terrain.HasFort)
                    {
                        // 先打视野里的玩家；没有玩家就不找单位（下面会去拆墙）；堡垒的墙都没了才打别的（机器人）
                        E[i].Target = NearestHostilePlayer(E[i].M.Room, E[i].M.Pos, def.SightRange, f);
                        if (E[i].Target < 0 && Terrain.FortBuildingMask == 0) E[i].Target = NearestHostile(E[i].M.Room, E[i].M.Pos, def.AggroRange, f, f, true);
                    }
                    else
                    {
                        E[i].Target = NearestHostile(E[i].M.Room, E[i].M.Pos, def.AggroRange, f, f, GroundMelee(E[i].Unit));
                    }
                    if (E[i].Squad != 0) SquadChase(i);
                    // 奉命去某处（移动指令）的机器人不追出离那一点 RobotLeashDist 以外：否则会被引得越走越远，丢下要守的地方
                    if (robot && E[i].Order == RobotOrderKind.Move && E[i].Target >= 0 && Terrain.ShapeOf(E[i].M.Room).Delta(E[i].OrderPos, E[E[i].Target].M.Pos).LenSq > Rules.RobotLeashDist * Rules.RobotLeashDist) E[i].Target = -1;
                    // 守卫自己在追踪距离之外（被引力雷吸出去了）：不找目标，先走回去（ARC-R115）
                    if (E[i].Posted && (E[i].Homing || PostDistSq(i, E[i].M.Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist
                        || (E[i].Target >= 0 && PostDistSq(i, E[E[i].Target].M.Pos) > Rules.RobotLeashDist * Rules.RobotLeashDist))) E[i].Target = -1;
                }

                Vec2 desired = new Vec2(0, 0);
                int t = E[i].Target;
                if (npcSecCount > 0 && NpcSecKind[i] >= 0 && t >= 0 && canFight) NpcSecondary(i, t);
                // 敌方的副武器实体（屏障、能量站）也是目标：比手上的单位目标近就先打它（用户 2026-12-09：“土著应该打副武器实体”）
                if (RogMain != null && canFight && !def.HuntsPlayers && ((Tick + i) % retargetTicks == 0 || E[i].ObjTarget != 0))
                {
                    int oi = TargetObject(i, def, t);
                    if (oi >= 0)
                    {
                        var ow = Rules.Weapons[def.Weapon];
                        Vec2 oto = Toward(i, Objects[oi].Pos);
                        E[i].M.Facing = (float)Math.Atan2(oto.Z, oto.X);
                        if (oto.Len <= ow.Range + Rules.Growth.ObjectBodyRadius)
                        {
                            if (Tick >= E[i].NextAttackTick) { E[i].NextAttackTick = Tick + Ticks(ow.CooldownSec); HitObject(oi, ow.Damage * PartMul(i, PartEffect.DamageMul)); }
                        }
                        else desired = SteerTo(i, Objects[oi].Pos);
                        E[i].M.Vel = desired * (def.Speed * Rules.Equip.SpeedMul(AttrOf(i, Attr.Speed)) * PartMul(i, PartEffect.SpeedMul));
                        continue;
                    }
                }
                if (t >= 0)
                {
                    var w = Rules.Weapons[def.Weapon];
                    Vec2 to = Toward(i, E[t].M.Pos);
                    float d = to.Len;
                    bool los = Terrain.Los(E[i].M.Room, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[t].M.Pos, E[t].M.Y + Rules.SightHeight);
                    E[i].M.Facing = (float)Math.Atan2(to.Z, to.X);
                    // 近战还要在纵向够得着（与玩家的近战同一个数 MeleeVertical）：头顶上飞着的目标打不到
                    float range = w.Range * Rules.Growth.RangeMul(NpcRog(i, Rog.Range));
                    int part = -1;
                    bool reach;
                    if (w.ProjectileSpeed > 0f) reach = d <= range;
                    else if (Parts[t] == null) reach = d <= range && Math.Abs(E[t].M.Y - E[i].M.Y) <= Rules.MeleeVertical;
                    else
                    {
                        // 有部位的目标：近战够不够得着、打在哪个部位，与玩家的近战同一个函数（HitGeometry.MeleeUnit）
                        float pd2;
                        reach = HitGeometry.MeleeUnit(Rules, Terrain.ShapeOf(E[i].M.Room), E[i].M.Pos, E[i].M.Y, d > 1e-4f ? to * (1f / d) : to, range, Rules.Units[E[t].Unit], SizeOf(t), E[t].M.Pos, E[t].M.Y, E[t].M.Facing, out pd2, out part);
                    }
                    // 隔着高度分带打不到的目标（WLD-80）不出手，继续靠近：找路下到谷底或上到崖顶
                    if (reach && los && !Terrain.BandsApart(BandOf(i), BandOf(t))) Attack(i, t, w, def.Weapon, part);
                    else desired = SteerTo(i, E[t].M.Pos);
                }
                else if (robot)
                {
                    switch (E[i].Order)
                    {
                        case RobotOrderKind.Move:
                            if (Toward(i, E[i].OrderPos).LenSq > Rules.RobotArriveDist * Rules.RobotArriveDist) desired = SteerTo(i, E[i].OrderPos);
                            break;
                        case RobotOrderKind.Follow:
                            // 跟随的对象没了：原地待命、保持警戒（PVE-123 修正，用户 2026-12-10：“玩家不操作，机器人就在原地待命，保持警戒”）。攻击指令的对象没了也一样（没有这一项就是不动）
                            if (ValidTarget(E[i].OrderTarget) && Toward(i, E[E[i].OrderTarget].M.Pos).LenSq > Rules.RobotFollowDist * Rules.RobotFollowDist)
                                desired = SteerTo(i, E[E[i].OrderTarget].M.Pos);
                            break;
                        case RobotOrderKind.Patrol:
                        {
                            Vec2 dest = E[i].PatrolBack ? E[i].OrderPos : E[i].OrderPos2;
                            if (Toward(i, dest).LenSq < Rules.PatrolTurnDist * Rules.PatrolTurnDist) E[i].PatrolBack = !E[i].PatrolBack;
                            else desired = SteerTo(i, dest);
                            break;
                        }
                        case RobotOrderKind.Repair:
                            // 维修（GDD-06-R012.1；用户 2026-12-10：“修复就是移动到鼠标指定位置修复”）：先走到指定位置，途中不作战；到了就原地维修，
                            // 每秒恢复最大护盾的 RobotRepairPerSec，期间不移动、不攻击，仍可被攻击（GDD-06 主动维修的规则）
                            if (Toward(i, E[i].OrderPos).LenSq > Rules.RobotArriveDist * Rules.RobotArriveDist) desired = SteerTo(i, E[i].OrderPos);
                            else { float full = MaxShieldOf(i); if (E[i].Shield < full) E[i].Shield = Math.Min(full, E[i].Shield + full * Rules.RobotRepairPerSec * Dt); }
                            break;
                    }
                }
                else if (f == Rules.WildFaction && Terrain.HasFort) desired = NativeAdvance(i, def); // 土著没有可打的单位：去拆堡垒（PVE-08、10）
                float speed = def.Speed * Rules.Equip.SpeedMul(AttrOf(i, Attr.Speed)) * PartMul(i, PartEffect.SpeedMul);
                if (E[i].Posted && t < 0)
                {
                    // 守卫没有目标：被引力雷拉着的时候不往回走；否则是在回岗位——快速跑回去（ARC-R119）
                    if (E[i].PulledTick >= Tick - 1 && !E[i].Homing) desired = new Vec2(0f, 0f);
                    else if (E[i].Homing || PostDistSq(i, E[i].M.Pos) > Rules.RobotArriveDist * Rules.RobotArriveDist) speed *= Rules.Inner.GuardReturnSpeedMul;   // 离了岗位（或巡逻的那段路）：跑回去；在路上巡逻是平常的速度
                }
                E[i].M.Vel = desired * speed;
                if (robot && desired.LenSq > 0f && E[i].SteerTick == Tick)
                {
                    Vec2 straight = E[i].SteerGoal - E[i].M.Pos;
                    if (straight.LenSq > 1f) TryRobotJump(i, straight.Normalized, speed);
                }
            }
        }

        /// <summary>
        /// 机器人的跳跃（PVE-132，用户 2026-12-11：“就是玩家的跳跃滞空，也就是失重效果，在群岛里可以利用失重跳到另一个岛，而不是必须飞行”）。
        /// 有滞空强化的机器人朝 dir 走、前面是过不去的深水时：在一次跳跃够得着的范围里，沿这个方向找最近的一块能落脚的地（不是深水、没有东西挡着），
        /// 找到就起跳——起跳速度、重力系数和玩家的跳跃一样；水平速度取“正好在落回原高度时到达”的那个值，不超过它走路的速度。找不到就不跳（留在岸边）。
        /// dir 是朝目的地的直线方向（不是绕路的方向）：直线上隔着一段跳得过去的水就跳，不绕远路；跳不过去的照旧按寻路走（陆路绕得到就绕，绕不到就停在岸边）。
        /// </summary>
        void TryRobotJump(int i, Vec2 dir, float speed)
        {
            int flight = AttrOf(i, Attr.Flight);
            if (flight <= 0 || E[i].Jumping || speed <= 0f || Terrain.WaterLevel == Terrain.NoWater) return;
            var def = Rules.Units[E[i].Unit];
            if (def.FlyHeight > 0f) return;                                      // 本来就会飞的不用跳
            Vec2 p = E[i].M.Pos; float y = E[i].M.Y, r = def.Radius;
            bool wading = y < Terrain.WaterLevel - Rules.ShallowWaterDepth;      // 已经泡在水里了：真的过水跳不起来（原地跳一下表示过不去还是可以的）
            // 前面一步要下水了才考虑跳（岸边通常是缓坡：先是浅水，再是深水；要在还没下水的地方起跳）
            Vec2 ahead = p + dir * (r + Rules.RobotJumpProbe);
            if (Terrain.WaterDepth(ahead.X, ahead.Z) <= Rules.ShallowWaterDepth) return;
            float air = Rules.JumpAirSec(flight), reach = speed * air, size = Rules.ArenaSize;
            float apex = y + Rules.JumpHeight / Math.Max(Rules.RobotMaxFlightScale, Rules.GravityScale(flight));
            bool deep = false, edge = false;
            for (float d = r + Rules.RobotJumpProbe; d <= reach; d += Rules.RobotJumpProbe)
            {
                Vec2 q = p + dir * d;
                if (q.X < r || q.Z < r || q.X > size - r || q.Z > size - r) { edge = true; break; }
                if (Terrain.Blocked3(E[i].M.Room, q.X, q.Z, r, Math.Min(apex, Rules.Ceiling))) return;          // 路上有墙、掩体挡着：这个方向跳不过去
                float depth = Terrain.WaterDepth(q.X, q.Z);
                if (depth > Rules.DeepWaterDepth) deep = true;
                if (depth > Rules.ShallowWaterDepth) continue;                                     // 还在水面上：接着往前找
                if (!deep) return;                                                                  // 前面只是一段蹚得过去的浅水：走过去，不用跳
                if (Terrain.Steep(q.X, q.Z) || Terrain.FieldHeight(q.X, q.Z) > apex) continue;     // 崖壁、比跳得到的最高处还高：落不了脚
                if (wading) return;
                d += r;                                                                             // 往里多落一个身位，免得落在水边上
                E[i].Jumping = true; E[i].JumpVel = dir * Math.Min(speed, d / air);
                E[i].M.Vel = E[i].JumpVel; E[i].M.VelY = Rules.JumpSpeed;
                Emit(MatchEventType.RobotJumped, i, flight, p);
                return;
            }
            // 一跳够得着的范围里没有落脚点：跳不过去（PVE-137，用户 2026-12-11：“机器人涨潮不过海，如果玩家指挥机器人去跳海，就应该让机器人原地起跳落下”；
            // 不出文字提醒：“原地降落本身就很滑稽，提醒反而破坏了这种感觉”）。只有玩家下的指令才这样；每条指令只跳一次，跳完留在起跳的地方等新的指令；
            // 陆路绕得到目的地的不算（它会绕过去）。
            if (!deep && !edge) return;
            if (!E[i].OrderByPlayer || E[i].JumpRefused) return;
            var route = GetField(E[i].SteerGoal);
            if (route == null) { E[i].M.Vel = new Vec2(0f, 0f); return; }   // 寻路场这一 tick 还没算好：先在岸边站住，下一 tick 再看（接着走就泡进水里、跳不起来了）
            if (route.Reached(p)) return;                                   // 陆路走得到：不用跳
            E[i].JumpRefused = true;
            E[i].Order = RobotOrderKind.Move; E[i].OrderPos = p; E[i].OrderPos2 = p; E[i].OrderTarget = -1; // 跳完留在原地等新的指令，不再往海里走
            E[i].Jumping = true; E[i].JumpVel = new Vec2(0f, 0f);
            E[i].M.Vel = E[i].JumpVel; E[i].M.VelY = Rules.JumpSpeed;
            Emit(MatchEventType.RobotJumpTooFar, i, flight, p);
        }

        /// <summary>
        /// 机器人、怪物朝 to 走该往哪个方向（唯一的寻路入口）。会飞的直接飞过去；地面单位能走直线就走直线（Terrain.WalkClear），
        /// 否则沿朝 to 的寻路场绕路（陡坡、深水、墙都绕开）；寻路场这一 tick 来不及算、或者根本走不到时，朝 to 直走。
        /// </summary>
        Vec2 SteerTo(int i, Vec2 to) { return SteerTo(i, to, null); }

        /// <summary>同上；known 不为 null 时用这张已经算好的寻路场（朝堡垒的那张常备），不去共用的几张里找。</summary>
        Vec2 SteerTo(int i, Vec2 to, DistanceField known)
        {
            E[i].SteerGoal = to; E[i].SteerTick = Tick; // 这一步是朝哪里去的：机器人的跳跃要用（朝目的地的直线上隔着水就跳，不绕远路）
            Vec2 from = E[i].M.Pos;
            if (Rules.Units[E[i].Unit].FlyHeight > 0f) return Toward(i, to).Normalized;
            return WalkDir(E[i].M.Room, from, to, known);
        }

        /// <summary>room 号房间里，地面上从 from 去 to 的方向（SteerTo 的地面那一半；机器人玩家经 WorldView.WalkDir 也用它）。</summary>
        public Vec2 WalkDir(int room, Vec2 from, Vec2 to, DistanceField known)
        {
            Vec2 straight = Terrain.ShapeOf(room).Delta(from, to).Normalized;
            if (Terrain.WalkClear(room, from, to, Rules.WalkBodyHalfWidth)) return straight;
            // 球面房间没有寻路场（ARC-R166：守卫直着走，碰到方块顺着墙面滑开，不绕远路）
            var fld = Terrain.LevelSpace(room) ? known ?? GetField(to) : null;
            if (fld != null)
            {
                var d = fld.Direction(from);
                if (d.LenSq > 0) return d;
            }
            return straight;
        }

        /// <summary>
        /// 朝 goal 的寻路场。所有单位共用这几张：终点正好在 goal 那一格的直接用；否则终点离 goal 不超过 NavGoalReuseDist、
        /// 并且算出来还不到 NavRefreshSec 的也可以用（目标在移动，成百个单位追它只需要隔一阵重算一张）。都没有就重算一张，每 tick 最多一张。
        /// </summary>
        DistanceField GetField(Vec2 goal)
        {
            float cellSize = Terrain.NavCell;
            int n = Terrain.NavN, cx = (int)Math.Floor(goal.X / cellSize), cz = (int)Math.Floor(goal.Z / cellSize);
            if ((uint)cx >= (uint)n || (uint)cz >= (uint)n) return null;
            int cell = cz * n + cx;
            DistanceField lru = fields[0], near = null;
            float nearD = Rules.NavGoalReuseDist * Rules.NavGoalReuseDist;
            int fresh = Ticks(Rules.NavRefreshSec);
            for (int i = 0; i < fields.Length; i++)
            {
                var fl = fields[i];
                if (fl.LastUsedTick < lru.LastUsedTick) lru = fl;
                if (fl.TargetCell < 0 || fl.TerrainVersion != Terrain.Version) continue;
                if (fl.TargetCell == cell) { fl.LastUsedTick = Tick; return fl; }
                if (Tick - fl.BuiltTick > fresh) continue;
                float d = Vec2.DistSq(new Vec2((fl.TargetCell % n + 0.5f) * cellSize, (fl.TargetCell / n + 0.5f) * cellSize), goal);
                if (d <= nearD) { nearD = d; near = fl; }
            }
            if (near != null) { near.LastUsedTick = Tick; return near; }
            if (fieldBuildsThisTick >= 1) return null; // 每 tick 最多重建一张，避免尖峰
            fieldBuildsThisTick++; NavFieldBuilds++;
            lru.Build(Terrain, cx, cz);
            lru.LastUsedTick = Tick; lru.BuiltTick = Tick;
            return lru;
        }

        // ------------------------------------------------------------------ 玩家动作
        void PlayerActions()
        {
            BuildField();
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
                    if (E[i].M.InvulnLeft > 0) E[i].M.InvulnLeft--;
                    if (E[i].M.SafeLeft > 0) E[i].M.SafeLeft--;
                    E[i].M.Vel = new Vec2(0, 0);
                    continue;
                }
                int steps = inCount[q] > Rules.InputCatchupFastAbove ? 3 : (inCount[q] > Rules.InputCatchupAbove ? 2 : 1);
                if (steps > 1) InputCatchups[q]++;
                for (int s = 0; s < steps && E[i].Alive && inCount[q] > 0; s++)
                {
                    Dequeue(q);
                    // 对局分出胜负之后玩家不能再操作人物（SQD-12）：输入照常确认，但只留朝向
                    // 人在内部世界里（ARC-R212）：外面的身体不动、不能攻击，输入照常确认、只留朝向
                    StepPlayer(i, MatchOver || IsAway(i) ? LastInput[q].Idle() : LastInput[q], LastSeq[q], lastView[q]);
                }
            }
        }

        void Dequeue(int q)
        {
            int h = inHead[q];
            LastInput[q] = inQ[q][h]; LastSeq[q] = inSeq[q][h]; LastClientTime[q] = inTime[q][h]; lastView[q] = inView[q][h];
            inHead[q] = (h + 1) % InputQueueSize; inCount[q]--;
        }

        void StepPlayer(int i, InputCmd c, uint seq, float viewTick)
        {
            var def = Rules.Units[E[i].Unit];
            Vec2 prePos = E[i].M.Pos; float preY = E[i].M.Y;
            bool growth = RogMain != null;
            if (growth) { E[i].M.RogSpeed = (byte)MainLevel(i, Rog.Speed); E[i].M.Slow = (byte)Math.Round(100f * (1f - StatusSpeedMul(i))); }
            E[i].M.AttrSpeed = AttrOf(i, Attr.Speed);
            PlayerMotor.ApplyPending(ref E[i].M, seq);
            c = PlayerMotor.GateFlask(c, E[i].Shield, MaxShieldOf(i));
            var res = PlayerMotor.Step(ref E[i].M, c, Terrain, Rules, def, E[i].Faction, Field);
            if (IsDriving(i)) RocketHits(i, res);   // 火箭跳落下来砸人（ARC-R283）；火箭跳、空中冲刺撞空中的单位（ARC-R284）
            if (growth) CrossAfterMotor(i, res, Rules.Weapons[def.Weapon]);
            if (res.Dodged) { var bw = DodgeBuffSource(i, Rules.Weapons[def.Weapon]); if (bw != null) E[i].DodgeBuffUntil = Tick + Ticks(bw.DodgeBuffSec); }
            // 大风车转着的每一下：打周围一圈（不回退到出手者看到的画面：转起来之后的命中按服务器此刻的位置算）
            if (res.SpinHit && !res.FiredHeavy && E[i].M.SpinLeft >= 0)
            {
                var sw = Rules.Weapons[def.Weapon];
                MeleeArea(i, E[i].M.Pos, E[i].M.Y, new Vec2(1, 0), sw.Range * (growth ? Rules.Growth.RangeMul(MainLevel(i, Rog.Range)) : 1f), -2f, E[i].SpinAmount, sw, seq, 0f, E[i].SpinStaggers, -1f, 0, -1);
            }
            E[i].ViewLag = viewTick >= 0f ? Math.Max(0f, Tick - viewTick) : -1f;
            // 突进结束：结算出手时锁定的那一击。闪避优先；被掩体挡住或目标已不在则作废
            if (E[i].PendLeft > 0 && --E[i].PendLeft == 0)
            {
                int pt = E[i].PendTarget;
                var pw = Rules.Weapons[def.Weapon];
                bool landed = false;
                if (pt >= 0)
                {
                    lastDamageHit = false;
                    if (!E[pt].Alive || !E[pt].Deployed || E[pt].M.Room != E[i].M.Room) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.TargetGone, 0f);
                    else if (!Terrain.Los(E[i].M.Room, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[pt].M.Pos, E[pt].M.Y + Rules.SightHeight)) EmitHit(i, pt, E[i].PendSeq, 0, HitVerdict.Blocked, 0f);
                    else Damage(i, E[i].Faction, BandOf(i), pt, pw, E[i].PendAmount, E[i].PendSeq, 0, E[i].PendPart);
                    landed = lastDamageHit;
                    if (landed && E[i].PendFinisher) Stagger(i, pt, StaggerSecFor(pw));
                    if (landed && growth) CrossMeleeHit(i, pt, E[i].PendAmount, E[i].PendLayers, E[i].PendCharge);
                }
                // 形状里的其余人（EQP-50）：按突进结束这一刻的位置与朝向算；瞄中的那个人上面已经结算过
                var face = new Vec2((float)Math.Cos(E[i].M.Facing), (float)Math.Sin(E[i].M.Facing));
                if (MeleeArea(i, E[i].M.Pos, E[i].M.Y, face, E[i].PendReach, E[i].PendArcCos, E[i].PendAmount, pw, E[i].PendSeq, 0f, E[i].PendFinisher, landed ? -1f : E[i].PendCharge, landed ? 0 : E[i].PendLayers, pt) > 0) landed = true;
                if (!landed) E[i].M.HangLeft = 0; // 没打中：不滞留（ARN-19）
            }
            // 坠落伤害：满级之前都有，落差超过自己的跳跃高度才受伤（ARN-26）
            float safeFall = Rules.FallSafeHeight(E[i].M.Flight);
            if (res.Fell > safeFall && E[i].Alive) FallDamage(i, (res.Fell - safeFall) * Rules.FallDamagePerM);
            if (!E[i].Alive) return;
            if (growth && res.FlaskHeal) FlaskHeal(i);
            if (growth && E[i].M.FlaskLeft == 0 && (c.Buttons & InputCmd.Secondary) != 0) UseSecondary(i);
            if (!res.FiredLight && !res.FiredHeavy) return;
            StatusOnAttack(i);

            var w = Rules.Weapons[def.Weapon];
            // 肉鸽（GDD-04）：范围维度放大射程与爆炸半径；远程的追踪维度放宽瞄准的容许范围。没有成长的规则集里两个倍率都是 1
            float rmul = growth ? Rules.Growth.RangeMul(MainLevel(i, Rog.Range)) : 1f;
            float tolMul = growth && w.Class == DamageClass.Ranged ? 1f + Rules.Growth.AimAssistPerLevel * MainLevel(i, Rog.Track) : 1f;
            float amount = res.FiredHeavy ? w.HeavyDamage * (res.Overheated ? w.OverheatMultiplier : 1f) : w.Damage;
            if (res.FiredHeavy && w.ChargeMaxSec > 0f) amount *= w.ChargeMinMul + (1f - w.ChargeMinMul) * res.Charge01; // 蓄得越久越重
            // 终结技：伤害按消耗的势能层数放大；双手锤的终结技造成硬直（GDD-02-R002、R004.1）。蓄力本身只加伤害，不造成硬直
            if (res.Finisher > 0)
            {
                amount *= 1f + Rules.FinisherMulPerLayer * res.Finisher;
                if (Events != null) { var fe = new MatchEvent { Tick = Tick, Type = MatchEventType.Finisher, A = i, B = res.Finisher, X = E[i].M.Pos.X, Z = E[i].M.Pos.Z, V = amount }; Events.OnEvent(in fe); }
            }
            bool staggers = res.Finisher > 0 && w.Momentum && w.StaggerSec > 0f;
            if (Tick < E[i].DodgeBuffUntil) { var bw = DodgeBuffSource(i, w); if (bw != null) { if (bw != w) CrossUsed(i, amount * (bw.DodgeBuffMul - 1f)); amount *= bw.DodgeBuffMul; } } // 闪避后伤害提高（GDD-02-R005.2）
            if (growth && CrossOnFire(i, res, w, ref amount)) staggers = true; // 交叉特性：闪避后翻倍、闪避快速冷却、终结技带冲击
            float chargeForCross = res.FiredHeavy && w.ChargeMaxSec > 0f ? res.Charge01 : -1f;
            if (growth) SixFire(i, res, w, def.Weapon, amount);
            var dir = new Vec2((float)Math.Cos(E[i].M.Facing), (float)Math.Sin(E[i].M.Facing));
            if (Terrain.Mech != null && w.ProjectileSpeed <= 0f && !w.Hitscan) MechMelee(E[i].M.Room, prePos, preY, dir, w.Range * rmul + res.Lunged);   // 近战打开关（ARC-R65）
            if (Terrain.Mech != null && w.Hitscan)
            {
                // 激光这类出手即到的：沿枪口的方向（含俯仰）照出去的那一段经过开关就算（照射与横扫都按正中的这一条线）
                float bp = c.AutoPitch ? 0f : c.PitchRad, flat = (float)Math.Cos(bp) * w.Range * rmul, by0 = E[i].M.Y + Rules.SightHeight;
                MechShot(E[i].M.Room, E[i].M.Pos, by0, E[i].M.Pos + dir * flat, by0 + (float)Math.Sin(bp) * w.Range * rmul);
            }
            // 延迟补偿：出手者当时看到的画面比服务器现在晚多少个 tick（有上限）
            // 出手没带画面时间（服务器上的机器人玩家）或上限为 0：回退量为 0，按上一个 tick 结束时的位置判定
            float rewind = 0f;
            if (viewTick >= 0f)
            {
                rewind = Tick - viewTick;
                float cap = Rules.LagCompMaxMs * Rules.TickHz / 1000f;
                if (rewind < 0f) rewind = 0f; else if (rewind > cap) rewind = cap;
                if (rewind > PosHist - 2) rewind = PosHist - 2;
            }
            if (w.Hitscan && res.FiredHeavy) FireSweep(i, dir, w, amount, seq, rewind, rmul, c.AutoPitch ? 0f : c.PitchRad);
            else if (w.ChargeMaxSec > 0f && res.FiredHeavy && w.ProjectileSpeed <= 0f)
            {
                // 蓄力武器的重击（双手锤，EQP-46）：蓄够了是大风车，打周围一圈，之后每隔一阵再打一圈；没蓄够是一记横挥，打正面扇形里的所有敌人
                float each = res.Spin ? amount * w.SpinHitFraction : amount;
                if (res.Spin) { E[i].SpinAmount = each; E[i].SpinStaggers = staggers; }
                MeleeArea(i, prePos, preY, dir, w.Range * rmul, res.Spin ? -2f : w.ArcCos(true, Rules.MeleeArcCos), each, w, seq, rewind, staggers, chargeForCross, res.Finisher, -1);
            }
            else if (w.Hitscan) FireBeam(i, dir, w, amount, seq, rewind, c, rmul, tolMul);
            else if (w.ArcGravity > 0f) FireArc(i, dir, w, def.Weapon, amount, seq, rewind, c, rmul, tolMul);
            else if (w.ProjectileSpeed <= 0f)
            {
                // 近战都是范围攻击（EQP-50）：动作决定形状（横扫宽、劈砍窄），范围等级决定够多远；形状里够得着的敌人都挨这一下。
                // 判定用的是出手前的位置加上突进距离：突进够得着的目标也算瞄中
                Vec2 from = prePos;
                float reach = w.Range * rmul + res.Lunged;
                float hitY = preY + res.LungedY; // 突进结束时所在的高度
                float arcCos = w.ArcCos(res.FiredHeavy, Rules.MeleeArcCos);
                if (res.Lunged > 0f)
                {
                    // 带突进的一击在突进结束时结算：出手时瞄中的那个人一定挨上（与原来相同），形状里的其余人按那时的位置算
                    int part;
                    int t = MeleeTarget(i, from, hitY, dir, reach, rewind, out part);
                    if (t < 0) E[i].M.HangLeft = Math.Min(E[i].M.HangLeft, Math.Max(1, Ticks(w.LungeSec)));
                    E[i].PendTarget = t; E[i].PendPart = part; E[i].PendLeft = Math.Max(1, Ticks(w.LungeSec)); E[i].PendAmount = amount; E[i].PendSeq = seq; E[i].PendFinisher = staggers;
                    E[i].PendLayers = res.Finisher; E[i].PendCharge = chargeForCross; E[i].PendArcCos = arcCos; E[i].PendReach = w.Range * rmul;
                }
                else MeleeArea(i, from, hitY, dir, reach, arcCos, amount, w, seq, rewind, staggers, chargeForCross, res.Finisher, -1);
            }
            else
            {
                float pitch = c.AutoPitch ? 0f : c.PitchRad;
                float cp = (float)Math.Cos(pitch);
                SpawnProjectile(i, dir * cp, (float)Math.Sin(pitch), w, def.Weapon, amount, seq);
                float range = w.Range * rmul;
                if (rmul != 1f) Proj[ProjCount - 1].DieTick = Tick + Ticks(range / w.ProjectileSpeed);
                // 出手那一刻就决定是否瞄中；瞄中则锁定，弹道会追到目标身上
                int lockPart;
                int lockOn = AimTarget(i, dir, range, rewind, c.AutoPitch, pitch, tolMul, out lockPart);
                if (lockOn >= 0 && !c.AutoPitch && AimsAtObject(i, dir, pitch, range)) lockOn = -1; // 自己抬枪瞄着真眼：不吸附到人身上
                if (lockOn >= 0) { Proj[ProjCount - 1].Lock = lockOn; Proj[ProjCount - 1].Part = (sbyte)lockPart; Proj[ProjCount - 1].DieTick = Tick + Ticks(Rules.LockedShotLifeMul * range / w.ProjectileSpeed) + Ticks(Rules.LockedShotGraceSec); }
                if (lockOn >= 0 && HeadAim(i, lockOn, c.AutoPitch, pitch)) Proj[ProjCount - 1].Head = true;
                if (growth) CrossOnProjectile(i, res, w, 0f);
            }
        }

        /// <summary>激光：出手即到。对同一目标持续命中则伤害逐渐升高，失焦或换目标即重置（GDD-02-R006.1）。</summary>
        void FireBeam(int i, Vec2 dir, WeaponDef w, float amount, uint seq, float rewind, InputCmd c, float rmul, float tolMul)
        {
            float pitch = c.AutoPitch ? 0f : c.PitchRad;
            int part;
            int t = AimTarget(i, dir, w.Range * rmul, rewind, c.AutoPitch, pitch, tolMul, out part);
            int pulse = Math.Max(1, Ticks(w.CooldownSec));
            // 按出手者自己的输入序号算间隔：网络卡顿不算停火
            bool paused = seq - E[i].LastPulseSeq > (uint)(pulse * w.FocusBreakPulses);
            E[i].LastPulseSeq = seq;
            // 聚焦还在不在（GDD-02-R006.1、EQP-56）：没有停火，离上一束照中聚焦目标不超过“一个脉冲 + 宽限”。宽限以内偏开了再照回来，倍率接着涨
            bool focused = !paused && E[i].FocusTarget >= 0 && E[E[i].FocusTarget].Alive && E[i].FocusTicks > 0 && Tick - E[i].FocusHitTick <= pulse + Ticks(w.FocusGraceSec);
            if (!focused) LoseFocus(i, w);
            // 微追踪（GDD-02-R006.2）：不停火的情况下，这一束与上一束之间准星动了（水平加俯仰），之后一小段时间里的伤害有倍率
            float aimNow = (float)Math.Atan2(dir.Z, dir.X), turned = Math.Abs(aimNow - E[i].BeamAim);
            if (turned > 3.14159274f) turned = 6.28318548f - turned;
            if (!paused && turned + Math.Abs(pitch - E[i].BeamPitch) >= w.MicroTrackMinRad) E[i].MicroTrackUntil = Tick + Ticks(w.MicroTrackHoldSec);
            if (paused) E[i].MicroTrackUntil = 0;
            E[i].BeamAim = aimNow; E[i].BeamPitch = pitch;
            if (t >= 0 && !c.AutoPitch && AimsAtObject(i, dir, pitch, w.Range * rmul)) t = -1; // 自己抬枪瞄着真眼：照在眼上，不照人
            // 俯视（自动俯仰）：这一束到目标的路上有打得中的敌方实体、或穿过身上挂着敌方子眼的队友，先照在眼上（“MOBA 模式下都应该先打眼”），与子弹同一个判断
            if (t >= 0 && c.AutoPitch && AnyStoppers && ObjectStops(E[i].M.Room, E[i].Faction, i, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[t].M.Pos, E[t].M.Y + Rules.SightHeight, amount)) { E[i].BeamTarget = -1; E[i].BeamUntilTick = Tick + pulse + Ticks(w.BeamShowGraceSec); return; }
            // 横扫接照射（EQP-62）：照到的是刚被自己横扫打中的人，直接从满聚焦开始；用掉即止
            if (t >= 0 && E[t].SweptBy == i && Tick <= E[t].SweptUntil)
            {
                E[t].SweptUntil = 0;
                E[i].FocusTarget = t; E[i].FocusTicks = (int)Math.Ceiling(w.FocusSec * Rules.TickHz); E[i].FocusHitTick = Tick;
            }
            if (E[i].FocusTarget < 0) E[i].FocusTarget = t; // 没有聚焦目标：照到谁就从谁聚起
            E[i].BeamTarget = t; E[i].BeamUntilTick = Tick + pulse + Ticks(w.BeamShowGraceSec);
            if (t < 0)
            {
                // 没有照到身体：这一束沿着枪口的方向（含俯仰）照出去，路上有打得中的实体（真眼、能量站）就照在它上面
                if (AnyStoppers)
                {
                    float cp = (float)Math.Cos(pitch), range = w.Range * rmul;
                    float y0 = E[i].M.Y + Rules.SightHeight;
                    ObjectStops(E[i].M.Room, E[i].Faction, i, E[i].M.Pos, y0, E[i].M.Pos + dir * (range * cp), y0 + (float)Math.Sin(pitch) * range, amount);
                }
                return;
            }
            // 聚焦的倍率只给聚焦目标；宽限以内照到的别人（准星扫过去、或原目标被挡住）按基础伤害算，也不抢走聚焦
            bool onFocus = t == E[i].FocusTarget;
            float f = onFocus && w.FocusSec > 0f ? Math.Min(1f, E[i].FocusTicks / (w.FocusSec * Rules.TickHz)) : 0f;
            if (HeadAim(i, t, c.AutoPitch, pitch)) { amount *= Rules.HeadshotMul; E[i].Headshots++; }
            if (Tick <= E[i].MicroTrackUntil) amount *= w.MicroTrackMul;
            Damage(i, E[i].Faction, BandOf(i), t, w, amount * (1f + (w.FocusMaxMul - 1f) * f), seq, 0, part);
            if (!onFocus) return;
            if (lastDamageHit) { E[i].FocusTicks += pulse; E[i].FocusHitTick = Tick; if (RogMain != null) CrossFocus(i, t, w); }
            else LoseFocus(i, w); // 被闪避：失焦
        }

        /// <summary>
        /// 给界面看的聚焦进度（脉冲累计的 tick 数）：还在开火才有，松开了键就是 0。
        /// 核心里的 FocusTicks 要到下一次开火才清（按输入序号判断停火，网络卡顿不算），直接下发的话松手后界面会停在旧值上。
        /// </summary>
        public int FocusShown(int i) { return Tick <= E[i].BeamUntilTick ? E[i].FocusTicks : 0; }

        /// <summary>失焦：倍率清零，没有聚焦目标了。</summary>
        void LoseFocus(int i, WeaponDef w)
        {
            if (E[i].FocusTicks > 0 && RogMain != null) CrossFocusLost(i, w);
            E[i].FocusTicks = 0; E[i].FocusTarget = -1;
        }

        /// <summary>激光重击：横扫面前的扇形，命中的敌人都受伤并硬直（GDD-02-R006.3）。闪避中的人不受影响。</summary>
        void FireSweep(int i, Vec2 dir, WeaponDef w, float amount, uint seq, float rewind, float rmul, float pitch)
        {
            Vec2 a = E[i].M.Pos; float ay = E[i].M.Y + Rules.SightHeight;
            E[i].BeamTarget = -2; E[i].BeamUntilTick = Tick + Ticks(w.SweepShowSec); E[i].FocusTicks = 0; // -2：横扫
            if (blockerCount > 0) SweepObjects(i, a, ay, dir, w, amount, rmul, pitch);
            int room = E[i].M.Room; var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < Count; j++)
            {
                if (j == i || !Body(j) || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                py += Rules.SightHeight;
                Vec2 h; float hy;
                shape.Local(a, ay, p, py, out h, out hy);
                float d = h.Len;
                if (d > w.SweepRange * rmul + Rules.Units[E[j].Unit].Radius || Math.Abs(hy) > w.SweepVertical) continue;
                if (d > w.SweepPointBlank && Vec2.Dot(h, dir) / d < w.SweepCos) continue;
                if (!Terrain.Los(room, a, ay, p, py)) continue;
                Damage(i, E[i].Faction, BandOf(i), j, w, amount, seq, 0, PartNear(j, a, ay));
                if (lastDamageHit) { Stagger(i, j, w.StaggerSec); if (w.SweepPrimeSec > 0f) { E[j].SweptBy = i; E[j].SweptUntil = Tick + Ticks(w.SweepPrimeSec); } }
            }
        }

        /// <summary>
        /// 让目标进入硬直，玩家、机器人、怪物走同一个函数（PVE-34）。目标统一记录次数：每次时长按比例衰减，第 4 次之后免疫一段时间（GDD-01-R007；比例与清零条件是占位）。
        /// 硬直不是立刻开始，而是从目标稍后的一个输入序号开始：这段提前量大约是他的网络往返时间，
        /// 这样他的客户端能在同一个序号上自己停下来，不会出现“先走出去再被拉回来”（NET-01）。
        /// </summary>
        void Stagger(int source, int target, float baseSec)
        {
            if (!E[target].Alive) return;
            if (Tick < E[target].StaggerImmuneUntil || E[target].M.StaggerLeft > 0 || E[target].M.PendStagger > 0)
            {
                EmitStagger(source, target, 0f);
                return;
            }
            if (Tick - E[target].LastStaggerTick > Ticks(Rules.StaggerResetSec)) E[target].StaggerCount = 0;
            int n = Math.Min(E[target].StaggerCount, Rules.StaggerDecay.Length - 1);
            float sec = baseSec * Rules.StaggerDecay[n];
            E[target].StaggerCount++;
            E[target].LastStaggerTick = Tick;
            int ticks = Math.Max(1, Ticks(sec));
            if (E[target].StaggerCount >= Rules.StaggerDecay.Length)
            {
                E[target].StaggerCount = 0;
                E[target].StaggerImmuneUntil = Tick + ticks + Ticks(Rules.StaggerImmuneSec);
            }
            int lead = E[target].ViewLag < 0f ? 0 : Math.Max(Ticks(Rules.StaggerLeadMinSec), Math.Min(Ticks(Rules.StaggerLeadMaxSec), (int)Math.Ceiling(E[target].ViewLag * Rules.StaggerLeadViewLagMul) + Ticks(Rules.StaggerLeadMarginSec)));
            E[target].M.PendStagger = ticks;
            E[target].M.PendStaggerSeq = ActionSeq(target) + (uint)lead + 1u;
            EmitStagger(source, target, sec);
        }

        /// <summary>
        /// 实体的“行动序号”：硬直约定从哪个序号开始，用的就是它。玩家按自己已处理的输入数走（Motor.cs 文件头），
        /// 机器人与怪物没有输入，按服务器 tick 走。
        /// </summary>
        uint ActionSeq(int e) { int q = SlotOf[e]; return q >= 0 ? LastSeq[q] : (uint)Tick; }

        void EmitStagger(int source, int target, float sec)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Stagger, A = source, B = target, X = E[target].M.Pos.X, Z = E[target].M.Pos.Z, V = sec };
            Events.OnEvent(in e);
        }

        /// <summary>榴弹：抛射。俯仰由客户端给；没有给（触屏、机器人）时朝瞄中的目标取低弹道，没瞄中就按武器的默认仰角抛出。</summary>
        void FireArc(int i, Vec2 dir, WeaponDef w, int weaponId, float amount, uint seq, float rewind, InputCmd c, float rmul, float tolMul)
        {
            float pitch;
            if (!c.AutoPitch) pitch = c.PitchRad;
            else
            {
                int part;
                int t = AimTarget(i, dir, w.Range, rewind, true, 0f, tolMul, out part);
                if (t >= 0)
                {
                    Vec2 ar; float ary;
                    Terrain.ShapeOf(E[i].M.Room).Local(E[i].M.Pos, E[i].M.Y, E[t].M.Pos, E[t].M.Y, out ar, out ary);
                    pitch = Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, ar.Len, ary);
                }
                else pitch = w.ArcDefaultPitchRad;
            }
            SpawnProjectile(i, dir * (float)Math.Cos(pitch), (float)Math.Sin(pitch), w, weaponId, amount, seq);
            // 高角度抛射提高伤害及冲击范围（GDD-02-R007.2；曲线待测，占位为 30 度到 75 度线性）
            float hi = (pitch - w.HighArcFromRad) / w.HighArcSpanRad;
            if (hi < 0f) hi = 0f; else if (hi > 1f) hi = 1f;
            Proj[ProjCount - 1].Arc = true;
            Proj[ProjCount - 1].DieTick = Tick + Ticks(w.ArcLifeSec);
            Proj[ProjCount - 1].Damage = amount * (1f + w.HighArcBonus * hi);
            Proj[ProjCount - 1].Blast = w.BlastRadius * (1f + w.HighArcBonus * hi) * rmul; // 榴弹的范围维度放大爆炸半径（射程由初速决定，不变）
            if (RogMain != null) CrossOnProjectile(i, default(MotorResult), w, hi);
        }

        /// <summary>爆炸：范围内的敌方都受伤；不伤队友也不伤自己（CMB-09）；掩体挡得住。</summary>
        void Explode(int p, Vec2 at, float y)
        {
            tallyOn = Proj[p].QuickDodge; dmgTally = 0f;
            bool muted = sixMuted; sixMuted = muted || Proj[p].Derived;
            BlastAt(Proj[p].Room, Proj[p].Owner, Proj[p].Faction, Proj[p].Band, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].Blast, Proj[p].ShotSeq, Proj[p].Id, at, y);
            sixMuted = muted;
            if (tallyOn) { tallyOn = false; if (dmgTally > 0f && E[Proj[p].Owner].Alive) QuickDodge(Proj[p].Owner); } // R025：高角度抛射命中后闪避快速冷却
        }

        /// <summary>
        /// 按“目标最大护盾的比例”算伤害的武器（三角雷）打在 j 身上是多大的比例：运输船、建筑 3%（SQD-08）；精英、首领 10%（EQP-07）；其余 33%（GDD-01-R009.3）。
        /// 数值都在 WeaponDef 上。
        /// </summary>
        float ShieldFractionAgainst(WeaponDef w, int j)
        {
            var d = Rules.Units[E[j].Unit];
            if (d.Structure || E[j].Kind == EntityKind.Structure) return w.StructureShieldFraction;
            return d.Heavy && w.HeavyShieldFraction > 0f ? w.HeavyShieldFraction : w.MaxShieldFraction;
        }

        /// <summary>在 room 号房间的 at 处、高度 y 炸开一次（榴弹落点、三角雷）：唯一的爆炸结算。只炸得到同一个房间里的。</summary>
        public void BlastAt(int room, int owner, int faction, int band, WeaponDef w, float amount, float radius, uint seq, int id, Vec2 at, float y)
        {
            if (Events != null)
            {
                var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Explode, A = owner, B = (int)(radius * 10f),
                                         P = (int)(Math.Max(0f, y) * 100f), X = at.X, Z = at.Z, V = radius };
                Events.OnEvent(in e);
            }
            float ey = y + Rules.BlastLosLift;
            if (Terrain.Mech != null) MechBlast(room, at, y, radius);   // 爆炸也拨得动开关
            if (blockerCount > 0) BlastObjects(room, faction, w, amount, radius, at, y);
            // 爆炸也炸敌方的墙（EQP-70，用户 2026-12-11：“榴弹炮爆炸也应该能炸敌方的墙，按固定伤害来算”）：碰到的每个象限各吃一次，
            // 数值与炸到单位的同一个（固定伤害；三角雷这类按比例的对建筑是 3%，SQD-08）
            int walls = Terrain.FortBuildingsInBlast(at, y, radius);
            for (int k = 0; walls != 0; k++, walls >>= 1)
            {
                int oe = octFirst + k;
                if ((walls & 1) == 0 || !E[oe].Alive || !Rules.IsHostile(faction, E[oe].Faction)) continue;
                Damage(owner, faction, band, oe, w, w.MaxShieldFraction > 0f ? MaxShieldOf(oe) * ShieldFractionAgainst(w, oe) : amount, seq, id, -1);
            }
            var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < E.Length; j++)
            {
                if (!Body(j) || E[j].M.Room != room || !Rules.IsHostile(faction, E[j].Faction)) continue;
                float reach = radius + Rules.Units[E[j].Unit].Radius;
                Vec2 xr; float dy;
                shape.Local(at, y, E[j].M.Pos, E[j].M.Y + Rules.SightHeight, out xr, out dy);
                if (xr.LenSq + dy * dy > reach * reach) continue;
                if (!Terrain.Los(room, at, ey, E[j].M.Pos, E[j].M.Y + Rules.SightHeight)) continue;
                Damage(owner, faction, band, j, w, w.MaxShieldFraction > 0f ? MaxShieldOf(j) * ShieldFractionAgainst(w, j) : amount, seq, id, PartNear(j, at, y));
                if (lastDamageHit && w.StaggerSec > 0f) Stagger(owner, j, w.StaggerSec); // 爆炸带冲击（CMB-16）
            }
        }

        /// <summary>某个实体在 rewind 个 tick 之前、在 room 号房间里的位置。那时不在场（已死亡、未投放）或者不在这个房间返回 false。</summary>
        bool PastPos(int e, int room, float rewind, out Vec2 p, out float y)
        {
            // 历史在每个 tick 结束时记录：客户端画面显示的 tick v 对应 posHist[v]。本 tick 尚未结束，最近一条是 Tick-1
            float t = Tick - rewind;
            if (t > Tick - 1) t = Tick - 1;
            int t0 = (int)Math.Floor(t);
            float f = t - t0;
            int a = ((t0 % PosHist) + PosHist) % PosHist, b = (a + 1) % PosHist;
            p = posHist[e][a]; y = yHist[e][a];
            if (!aliveHist[e][a] || roomHist[e][a] != room) return false;
            if (f > 0f && aliveHist[e][b] && roomHist[e][b] == room && Vec2.DistSq(posHist[e][a], posHist[e][b]) < Rules.RewindTeleportDist * Rules.RewindTeleportDist) { p = posHist[e][a] + (posHist[e][b] - posHist[e][a]) * f; y += (yHist[e][b] - y) * f; }
            return true;
        }

        void RecordHistory()
        {
            int h = Tick % PosHist;
            for (int i = 0; i < Count; i++)
            {
                posHist[i][h] = E[i].M.Pos; yHist[i][h] = E[i].M.Y; roomHist[i][h] = E[i].M.Room;
                aliveHist[i][h] = E[i].Alive && E[i].Deployed;
            }
        }

        /// <summary>
        /// 瞄中了谁（弹性命中，NET-02）：沿瞄准方向的射线，对着 rewind 个 tick 之前各个敌对实体的位置判定，取瞄得最准的那个。
        /// 激光、直射弹道的锁定、俯仰交给服务器的榴弹都用它。几何在 HitGeometry.Aim，客户端预测用的是同一个函数。
        /// </summary>
        int AimTarget(int attacker, Vec2 dir, float range, float rewind, bool autoPitch, float pitch, float tolMul, out int part)
        {
            part = -1;
            Vec2 a = E[attacker].M.Pos;
            float ay = E[attacker].M.Y + Rules.SightHeight;
            float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            int room = E[attacker].M.Room; var shape = Terrain.ShapeOf(room);
            int best = -1; float bestOff = float.MaxValue;
            for (int j = 0; j < Count; j++)
            {
                if (j == attacker || !Body(j) || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                float off, aimY; int k; Vec2 aimPos;
                if (!HitGeometry.AimUnit(Rules, shape, a, ay, dir, cp, sp, autoPitch, range, Rules.Units[E[j].Unit], SizeOf(j), Parts[j], p, py, E[j].M.Facing, tolMul, out off, out k, out aimPos, out aimY) || off >= bestOff) continue;
                if (!Terrain.Los(room, a, ay, aimPos, aimY)) continue;
                bestOff = off; best = j; part = k;
            }
            return best;
        }

        /// <summary>
        /// 近战打中了谁：射程内、正面扇形内、无遮挡的敌对实体里最近的一个，位置取 rewind 个 tick 之前的。
        /// 几何在 HitGeometry.Melee，客户端预测用的是同一个函数。
        /// </summary>
        int MeleeTarget(int attacker, Vec2 from, float fromY, Vec2 dir, float range, float rewind, out int part)
        {
            part = -1;
            int room = E[attacker].M.Room; var shape = Terrain.ShapeOf(room);
            int best = -1; float bestD = float.MaxValue;
            for (int j = 0; j < Count; j++)
            {
                if (j == attacker || !Body(j) || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                float d2; int k;
                if (!HitGeometry.MeleeUnit(Rules, shape, from, fromY, dir, range, Rules.Units[E[j].Unit], SizeOf(j), p, py, E[j].M.Facing, out d2, out k)) continue;
                if (!Terrain.Los(room, from, fromY + Rules.SightHeight, p, py + Rules.SightHeight)) continue;
                if (d2 < bestD) { bestD = d2; best = j; part = k; }
            }
            return best;
        }

        /// <summary>
        /// 近战的范围攻击（横挥、大风车）：够得着的敌人都挨一下；高度够得着的敌方实体（真眼、能量站）也挨一下。
        /// arc 为真只打 dir 正面的扇形，为假打周围一圈。返回打中了几个身体。
        /// </summary>
        int MeleeArea(int i, Vec2 from, float fromY, Vec2 dir, float reach, float arcCos, float amount, WeaponDef w, uint seq, float rewind, bool staggers, float charge, int layers, int skip)
        {
            int hits = 0;
            bool around = arcCos <= -1f, narrow = arcCos > Rules.MeleeArcCos; // 比默认的扇形还窄的（劈砍）在这里另外卡一道
            int room = E[i].M.Room; var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < Count; j++)
            {
                if (j == i || j == skip || !Body(j) || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                Vec2 toward = p - from;
                Vec2 d = !around || toward.LenSq < 1e-6f ? dir : toward.Normalized;
                if (narrow && toward.LenSq > Rules.MeleePointBlank * Rules.MeleePointBlank && (toward.X * dir.X + toward.Z * dir.Z) < arcCos * toward.Len) continue;
                float d2; int part;
                if (!HitGeometry.MeleeUnit(Rules, shape, from, fromY, d, reach, Rules.Units[E[j].Unit], SizeOf(j), p, py, E[j].M.Facing, out d2, out part)) continue;
                if (!Terrain.Los(room, from, fromY + Rules.SightHeight, p, py + Rules.SightHeight)) continue;
                Damage(i, E[i].Faction, BandOf(i), j, w, amount, seq, 0, part);
                if (!lastDamageHit) continue;
                if (staggers) Stagger(i, j, StaggerSecFor(w));
                if (hits++ == 0 && RogMain != null) CrossMeleeHit(i, j, amount, layers, charge);
            }
            if (blockerCount > 0) AreaObjects(i, from, fromY, dir, reach, around ? -2f : Math.Max(arcCos, Rules.MeleeArcCos), amount);
            return hits;
        }

        /// <summary>玩家抬枪瞄的那条线在目标身上落在头的高度（EQP-48）。自动俯仰（俯视、触屏）不算；有部位的目标（首领）按部位算，不在这里。</summary>
        bool HeadAim(int i, int t, bool autoPitch, float pitch)
        {
            if (autoPitch || t < 0 || !CanHeadshot(i, t)) return false;
            float d = Toward(i, E[t].M.Pos).Len;
            return InHead(t, E[i].M.Y + Rules.SightHeight + (float)Math.Tan(pitch) * d);
        }

        /// <summary>
        /// i 打 t 有没有爆头这回事：玩家打没有部位的目标，而且主武器的追踪等级是 0（ROG-08，用户 2026-12-10：“爆头确实和追踪冲突，也就是让玩家自己选择，
        /// 如果升级了追踪等级，就无法进行爆头操作了”）。能量站的增益把追踪抬到 1 级的那段时间也算升了级。
        /// </summary>
        bool CanHeadshot(int i, int t) { return E[i].Kind == EntityKind.Player && Parts[t] == null && MainLevel(i, Rog.Track) == 0; }

        /// <summary>高度 y 在实体 t 身上是不是头：身高的 HeadFromFrac 以上、头顶再往上 HeadAbove 以内。</summary>
        bool InHead(int t, float y)
        {
            float h = Rules.Units[E[t].Unit].Height > 0f ? Rules.Units[E[t].Unit].Height : Rules.BodyHeight;
            float rel = y - E[t].M.Y;
            return rel >= h * Rules.HeadFromFrac && rel <= h + Rules.HeadAbove;
        }

        /// <summary>机器人、怪物朝单位 t 出手一次（冷却没好就不出）。part：近战打在目标的哪个部位（-1 为没有）。</summary>
        void Attack(int i, int t, WeaponDef w, int weaponId, int part)
        {
            if (Tick < E[i].NextAttackTick) return;
            // 3 级文明起土著带肉鸽等级（PVE-110）：速度缩短出手间隔，范围放大射程，追踪让远程弹道锁定——都与玩家同一套算法
            // 机器人随机一个维度 3 级（GDD-06-R002.3）：同一套算法，只是三个维度不一样高
            int rogRange = NpcRog(i, Rog.Range), rogTrack = NpcRog(i, Rog.Track), rog = Math.Max(rogRange, rogTrack);
            E[i].NextAttackTick = Tick + Ticks(Rules.Growth.Cooldown(w.CooldownSec, NpcRog(i, Rog.Speed)));
            StatusOnAttack(i);
            float amount = w.Damage * PartMul(i, PartEffect.DamageMul);
            if (w.ProjectileSpeed <= 0f && w.WindupSec > 0f) { E[i].M.WindLeft = Ticks(w.WindupSec); E[i].WindTargetPlus1 = t + 1; E[i].WindPart = part; return; } // 有前摇的近战：先举手，走完再结算
            if (w.ProjectileSpeed <= 0f) Damage(i, E[i].Faction, BandOf(i), t, w, amount, 0, 0, part);
            else
            {
                // 机器人、怪物的远程会打偏（PVE-119）：飞着出手更容易偏。偏的那一发从目标身边擦过去，也不会锁定
                var me = Rules.Units[E[i].Unit];
                bool miss = combatRng.Next01() < (me.FlyHeight > 0f ? Rules.NpcMissChanceFlying : Rules.NpcMissChance);
                Vec2 aimAt = E[t].M.Pos;
                if (miss)
                {
                    Vec2 to = (aimAt - E[i].M.Pos).Normalized;
                    aimAt = aimAt + new Vec2(-to.Z, to.X) * ((Rules.Units[E[t].Unit].Radius + Rules.NpcMissBy) * (combatRng.Next01() < 0.5f ? 1f : -1f));
                }
                Shoot(i, aimAt, E[t].M.Y - E[i].M.Y, w, weaponId, amount);
                if (rog > 0 && miss) Proj[ProjCount - 1].DieTick = Tick + Ticks(w.Range * Rules.Growth.RangeMul(rogRange) / w.ProjectileSpeed);
                else if (rog > 0)
                {
                    float range = w.Range * Rules.Growth.RangeMul(rogRange);
                    Proj[ProjCount - 1].DieTick = Tick + Ticks(range / w.ProjectileSpeed);
                    if (rogTrack > 0 && combatRng.Next01() < Rules.Pve.NativeLockPerLevel * rogTrack) { Proj[ProjCount - 1].Lock = t; Proj[ProjCount - 1].DieTick = Tick + Ticks(Rules.LockedShotLifeMul * range / w.ProjectileSpeed) + Ticks(Rules.LockedShotGraceSec); }
                }
            } // 朝目标身体中心射击（目标可能在空中）：两人的枪口、身体中心离脚底一样高，所以高度差就是脚底的高度差
        }

        /// <summary>机器人、怪物朝一个点射出一发不锁定的弹道。pos：那一点的地面坐标；dy：它比枪口高多少。</summary>
        void Shoot(int i, Vec2 pos, float dy, WeaponDef w, int weaponId, float amount)
        {
            Vec2 h = pos - E[i].M.Pos;
            float hl = h.Len, l3 = (float)Math.Sqrt(hl * hl + dy * dy);
            if (l3 < 1e-4f) SpawnProjectile(i, h.Normalized, 0f, w, weaponId, amount, 0);
            else SpawnProjectile(i, h * (1f / l3), dy / l3, w, weaponId, amount, 0);
        }

        /// <summary>dir 是三维单位方向的水平分量，dirY 是纵向分量。</summary>
        void SpawnProjectile(int owner, Vec2 dir, float dirY, WeaponDef w, int weaponId, float amount, uint shotSeq)
        {
            SpawnProjectileFrom(owner, E[owner].M.Room, E[owner].M.Pos, E[owner].M.Y + Rules.SightHeight, dir, dirY, w, weaponId, amount, shotSeq);
        }

        /// <summary>从 room 号房间里的一点（pos、高度 y）射出：载具的火炮从它摆在车上的位置出手（ARC-R269）；别的都从出手者的枪口（上面那个）。</summary>
        void SpawnProjectileFrom(int owner, int room, Vec2 pos, float y, Vec2 dir, float dirY, WeaponDef w, int weaponId, float amount, uint shotSeq)
        {
            if (ProjCount == Proj.Length) Array.Resize(ref Proj, Proj.Length * 2);
            if (nextProjId == 0) nextProjId = 1;
            Proj[ProjCount++] = new Projectile
            {
                Room = (byte)room, Pos = pos, Vel = dir * w.ProjectileSpeed, Y = y, VelY = dirY * w.ProjectileSpeed, Owner = owner, Faction = E[owner].Faction,
                Weapon = (short)weaponId, DieTick = Tick + Ticks(w.Range / w.ProjectileSpeed), Damage = amount, ShotSeq = shotSeq, Id = nextProjId++, Lock = -1, Part = -1, Band = (byte)BandOf(owner),
            };
        }

        // ------------------------------------------------------------------ 伤害管线（TDD-05 A4）
        public void Damage(int source, int sourceFaction, int target, WeaponDef w) { Damage(source, sourceFaction, target, w, w.Damage, 0, 0); }

        /// <summary>出手即结算的攻击（近战、激光、机器人与怪物的近战）：出手者的高度分带取此刻的。</summary>
        public void Damage(int source, int sourceFaction, int target, WeaponDef w, float amount, uint shotSeq, int projId)
        {
            Damage(source, sourceFaction, BandOf(source), target, w, amount, shotSeq, projId, -1);
        }

        /// <summary>活着、在场、有身体的实体：瞄准、近战、横扫、爆炸只对它们判定。建筑没有身体（它的墙在地形里），打它走 Terrain.FortBuildingHit、NearestSiegeBuilding。</summary>
        /// 人在内部世界里时留在外面的身体不算（ARC-R214：半透明，无法被攻击）。
        bool Body(int j) { return E[j].Alive && E[j].Deployed && E[j].Kind != EntityKind.Structure && !IsAway(j); }

        /// <summary>范围攻击与机器人、怪物的近战记到目标的哪个部位（HitGeometry.NearestPart）；目标没有部位返回 -1。</summary>
        int PartNear(int target, Vec2 p, float y)
        {
            if (Parts[target] == null) return -1;
            return HitGeometry.NearestPart(Rules.Units[E[target].Unit], E[target].M.Pos, E[target].M.Y, E[target].M.Facing, p, y, Rules.Pve.PartHitSlack);
        }

        /// <summary>实体 i 身上所有已经生效的部位效果里，种类为 effect 的倍率连乘；没有部位的单位是 1。</summary>
        float PartMul(int i, PartEffect effect)
        {
            var st = Parts[i];
            if (st == null) return effect == PartEffect.SpeedMul ? StatusSpeedMul(i) : 1f;
            var defs = Rules.Units[E[i].Unit].Parts;
            float m = 1f;
            for (int k = 0; k < st.Length; k++)
            {
                if (st[k].Stage >= PartState.Broken && defs[k].BreakEffect == effect) m *= defs[k].BreakValue;
            }
            return effect == PartEffect.SpeedMul ? m * StatusSpeedMul(i) : m;
        }

        /// <summary>
        /// 一笔已经结算的伤害记到部位上（PVE-17 至 20、26）：完好的部位累计“破坏”，任何武器都算；已破坏、可断裂的部位累计“断裂”，只有能断裂的武器算（WeaponDef.Severs）。
        /// 部位的累计与总血量分开；跨过门槛时发事件、掉材料、让部位效果生效。
        /// </summary>
        void HitPart(int source, int target, int part, float amount, WeaponDef w)
        {
            var def = Rules.Units[E[target].Unit];
            var pd = def.Parts[part];
            bool severed;
            if (Parts[target][part].Stage == PartState.Intact)
            {
                Parts[target][part].BreakDamage += amount;
                if (Parts[target][part].BreakDamage < pd.BreakFraction * MaxShieldOf(target)) return;
                Parts[target][part].Stage = PartState.Broken; severed = false;
            }
            else if (Parts[target][part].Stage == PartState.Broken && pd.SeverFraction > 0f && w.Severs)
            {
                Parts[target][part].SeverDamage += amount;
                if (Parts[target][part].SeverDamage < pd.SeverFraction * MaxShieldOf(target)) return;
                Parts[target][part].Stage = PartState.Severed; severed = true;
            }
            else return;
            int material = severed ? pd.SeverMaterial : pd.BreakMaterial;
            if (severed) PartsSevered++; else PartsBroken++;
            if (Events != null)
            {
                Vec2 c; float cy;
                HitGeometry.PartCentre(pd, E[target].M.Pos, E[target].M.Y, E[target].M.Facing, out c, out cy);
                var e = new MatchEvent { Tick = Tick, Type = severed ? MatchEventType.PartSevered : MatchEventType.PartBroken, A = source, B = target, C = part, D = material < 0 ? 255 : material, X = c.X, Z = c.Z };
                Events.OnEvent(in e);
                if (material >= 0) { e.Type = MatchEventType.MaterialDrop; e.C = material; e.D = part; Events.OnEvent(in e); }
            }
            if (material >= 0 && Pickups != null)
            {
                // 部位掉的素材也是落在地上的实物（PVE-128），落在那个部位的位置
                Vec2 pc; float pcy;
                HitGeometry.PartCentre(pd, E[target].M.Pos, E[target].M.Y, E[target].M.Facing, out pc, out pcy);
                DropMaterialAt(E[target].M.Room, pc, material);
            }
            if (!severed && pd.BreakEffect == PartEffect.Stagger) Stagger(source, target, pd.BreakValue);
        }
        public int PartsBroken, PartsSevered; // 开局以来破坏、断裂了多少个部位（结算与测试读）

        /// <summary>
        /// 实体此刻在哪个高度分带（Terrain.Band：0 不在任何一带，1 低处，2 高处）。飞行中的玩家、会飞的机器人与怪物不在任何一带（WLD-80：飞行单位不受限）。
        /// </summary>
        public int BandOf(int e)
        {
            if (e < 0) return 0;
            if (E[e].Kind == EntityKind.Player ? E[e].M.Hover : Rules.Units[E[e].Unit].FlyHeight > 0f) return 0;
            return Terrain.Band(E[e].M.Y);
        }

        /// <summary>所有伤害的唯一入口。sourceBand：出手那一刻出手者的高度分带（弹道把它带在身上）。</summary>
        public void Damage(int source, int sourceFaction, int sourceBand, int target, WeaponDef w, float amount, uint shotSeq, int projId)
        {
            Damage(source, sourceFaction, sourceBand, target, w, amount, shotSeq, projId, -1);
        }

        /// <summary>同上，part 是这一击打中的部位（目标单位定义里的序号；-1 为没有打在部位上，只扣总血量）。</summary>
        public void Damage(int source, int sourceFaction, int sourceBand, int target, WeaponDef w, float amount, uint shotSeq, int projId, int part)
        {
            lastDamageHit = false;
            if (!E[target].Alive) return;
            if (IsAway(target)) return;   // 人在内部世界里：外面的身体无法被攻击（ARC-R214），什么伤害都不算
            if (MatchOver) return;   // 分出胜负之后不再有伤害（SQD-12）：结算画面出来以后场上不再死人
            var c = new DamageCtx { Source = source, SourceFaction = sourceFaction, SourceBand = sourceBand, Target = target, Amount = amount, Class = w.Class, Flags = w.Flags, Part = part };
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
            if (RogMain != null && source >= 0 && SlotOf[source] >= 0) c.Amount = CrossRamp(source, target, c.Amount, w);
            E[target].Shield -= c.Amount;
            if (tallyOn) dmgTally += c.Amount;
            lastDamageHit = true;
            if (RogMain != null && source >= 0)
            {
                if (statusActive[(int)StatusKind.Duel] > 0) DuelRefresh(source);
                if (SlotOf[source] >= 0) SixHit(source, target, c.Amount, w);
            }
            if (creditTraits != Trait.None) CreditEach(creditOwner, creditTraits, 1, c.Amount);
            StatusOnHit(target);
            if (RogMain != null && source >= 0 && E[source].Kind == EntityKind.Player)
            {
                if (w.Class == DamageClass.Melee) Lifesteal(source, c.Amount);
                BuffOnHit(source);
            }
            else if (RogMain != null && source >= 0 && w.Class == DamageClass.Melee && E[source].Kind == EntityKind.Monster) Lifesteal(source, c.Amount); // 土著近战的追踪同样是吸能（PVE-110）
            EmitHit(source, target, shotSeq, projId, HitVerdict.Hit, c.Amount);
            if (part >= 0 && source >= 0 && E[source].Kind == EntityKind.Player) HitPart(source, target, part, c.Amount, w); // 只有玩家的攻击计入部位（PVE-62）
            if (E[target].Shield > 0f) return;
            Die(source, sourceFaction, target);
        }

        bool lastDamageHit;

        /// <summary>坠落伤害：不经过伤害管线（无敌挡不住摔），没有来源。</summary>
        void FallDamage(int target, float amount)
        {
            E[target].Shield -= amount;
            EmitHit(-1, target, 0, 0, HitVerdict.Hit, amount);
            if (E[target].Shield <= 0f) Die(-1, -1, target);
        }

        void Die(int source, int sourceFaction, int target)
        {
            // 开着车的人护盾归零：坏的是车，人被弹出来、不算被打倒（ARC-R95“有血量……最后被破坏”）
            if (Driving != null && SlotOf[target] >= 0 && Driving[SlotOf[target]] >= 0) { LeaveCar(target, true); return; }
            // 护盾归零即死亡（GDD-01-R003.2）
            E[target].Shield = 0f; E[target].Alive = false; E[target].M.Vel = new Vec2(0, 0);
            E[target].M.Y = Terrain.Ground(E[target].M.Room, E[target].M.Pos.X, E[target].M.Pos.Z, 0.1f); E[target].M.VelY = 0f; E[target].M.HangLeft = 0; E[target].M.Hover = false; E[target].M.DashVelY = 0f;
            E[target].Deaths++; E[target].RoundDeaths++;
            if (Rules.Inner.Enabled && E[target].Kind == EntityKind.Player) InnerFails[SlotOf[target]]++;
            E[target].RespawnTick = Tick + Ticks(E[target].Kind == EntityKind.Player ? Rules.RespawnSec : Rules.StressReviveSec);
            if (source >= 0) { E[source].Kills++; E[source].RoundKills++; }
            if (sourceFaction >= 0) FactionKills[sourceFaction]++;
            Emit(MatchEventType.Kill, source, target, E[target].M.Pos);
            if (Rules.Pve.Active) PveDeath(source, target);
            if (Rules.Squad.Active) SquadDeath(source, target);
            if (RogMain != null) GrowthDeath(source, sourceFaction, target);
            if (Rules.RoundSec > 0f) UpdateGolden();
        }

        void EmitHit(int source, int target, uint shotSeq, int projId, HitVerdict v, float amount)
        {
            if (Events == null) return;
            // 只为有玩家参与的命中发事件，避免机器人混战时事件泛滥
            if (E[target].Kind != EntityKind.Player && (source < 0 || E[source].Kind != EntityKind.Player)) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Hit, A = source, B = target, C = (int)shotSeq, D = (int)v, P = projId, X = E[target].M.Pos.X, Z = E[target].M.Pos.Z, V = amount };
            Events.OnEvent(in e);
        }

        // ------------------------------------------------------------------ 移动与碰撞
        void Move()
        {
            float max = Rules.ArenaSize;
            for (int i = 0; i < Count; i++)
            {
                if (cellOf[i] < 0 || !E[i].Alive || E[i].Kind == EntityKind.Player) continue; // 玩家已在 StepPlayer 中移动
                var def = Rules.Units[E[i].Unit];
                float r = def.Radius;
                bool flying = def.FlyHeight > 0f;
                int room = E[i].M.Room;
                // 与玩家同一条通行规则（Terrain.MoveBlocked）；涉水减速也相同（WLD-87）。会飞的悬在地面以上，所以坡、水都碰不到它
                float step = Dt * (!flying && Terrain.WaterLevel - E[i].M.Y > Rules.ShallowWaterDepth ? Rules.ShallowWaterSpeedFactor : 1f);
                if (!flying && Terrain.Movers.Length > 0) Terrain.Carry(room, ref E[i].M.Pos, ref E[i].M.Y, r);   // 站在会动的方块体上：与玩家同一条规则（球面上的也是，ARC-R166）
                Vec2 from = E[i].M.Pos; float y = E[i].M.Y;
                // 与玩家同一条走法（ARC-R166）：按房间的形状走一步（平地上就是加上位移）；顶着墙（方块体、球面上的弯方块）就沿墙面走，走不成再两个方向分开试。
                // 关卡坐标里的场地有边（离边不到半径不走）；球面房间没有边
                var shape = Terrain.ShapeOf(room);
                bool edged = Terrain.LevelSpace(room);
                Vec2 v = E[i].M.Vel * step;
                bool alongWall = false;
                Vec2 slid;
                if (Terrain.HasWalls(room) && v.LenSq > 0f && Terrain.SlideAlongWall(room, from, y, y, v, 1f, r, out slid)   // 与玩家同一段（Terrain.SlideAlongWall）
                    && (!edged || (slid.X > r && slid.X < max - r && slid.Z > r && slid.Z < max - r)) && !Terrain.MoveBlocked(room, from.X, from.Z, slid.X, slid.Z, r, y)) { E[i].M.Pos = slid; alongWall = true; }
                if (!alongWall)
                {
                    Vec2 n1 = shape.Step(from, y, new Vec2(v.X, 0f));
                    if ((!edged || (n1.X > r && n1.X < max - r)) && !Terrain.MoveBlocked(room, from.X, from.Z, n1.X, n1.Z, r, y))
                    {
                        E[i].M.Pos = n1;
                        float f1 = Terrain.FieldHeight(n1.X, n1.Z);
                        if (f1 > y) y = f1;
                    }
                    Vec2 at1 = E[i].M.Pos;
                    Vec2 n2 = shape.Step(at1, y, new Vec2(0f, v.Z));
                    if ((!edged || (n2.Z > r && n2.Z < max - r)) && !Terrain.MoveBlocked(room, at1.X, at1.Z, n2.X, n2.Z, r, y)) E[i].M.Pos = n2;
                }
                if (solidCount > 0) SolidBlocksMove(i, from);
                // 高度：会飞的保持在地面或水面以上 FlyHeight（不超过天花板）；地面单位站在地面上，走下可行走的坡时贴着地面，落差更大则按重力坠落
                Vec2 at = E[i].M.Pos;
                if (flying)
                {
                    E[i].M.Y = Math.Min(Rules.Ceiling, Math.Max(Terrain.FieldHeight(at.X, at.Z), Terrain.WaterLevel) + def.FlyHeight);
                    continue;
                }
                float ground = Terrain.Ground(room, at.X, at.Z, r, E[i].M.Y);
                if (E[i].Jumping || E[i].M.Y - ground > Rules.MaxWalkSlope * shape.GroundDist(from, at) + Terrain.StepEps)
                {
                    // 跳在空中的机器人受的重力按它的滞空等级减小，和玩家同一个系数（PVE-132）；别的单位是普通的坠落
                    float g = Rules.Gravity * (E[i].Jumping ? Math.Max(Rules.RobotMaxFlightScale, Rules.GravityScale(AttrOf(i, Attr.Flight))) : 1f);
                    E[i].M.VelY -= g * Dt;
                    E[i].M.Y += E[i].M.VelY * Dt;
                    if (E[i].M.Y > ground) continue;
                }
                E[i].M.Y = ground; E[i].M.VelY = 0f; E[i].Jumping = false;
                // 踩在站不住的方块体表面上：与玩家同一条规则，从一边滑下去（ARC-R17、R22；Terrain.SlidesOffSolid）
                Vec2 slide;
                if (Terrain.SlidesOffSolid(room, at.X, at.Z, r, ground, out slide))
                {
                    Vec2 to = at + slide * (Rules.SolidSlideSpeed * Dt);
                    if (to.X > r && to.X < max - r && to.Z > r && to.Z < max - r && !Terrain.MoveBlocked(room, at.X, at.Z, to.X, to.Z, r, ground)) E[i].M.Pos = to;
                }
            }
            // 单位互相挤开（一遍）
            for (int i = 0; i < Count; i++)
            {
                int c0 = cellOf[i];
                if (c0 < 0 || !E[i].Alive) continue;
                int cx = c0 % gridN, cz = c0 / gridN;
                for (int z = Math.Max(0, cz - 1); z <= Math.Min(gridN - 1, cz + 1); z++)
                for (int x = Math.Max(0, cx - 1); x <= Math.Min(gridN - 1, cx + 1); x++)
                {
                    int c = z * gridN + x;
                    for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                    {
                        int j = cellItems[k];
                        if (j <= i || !E[j].Alive || E[j].M.Room != E[i].M.Room) continue; // 不同房间的互不相碰（ARC-R155）
                        if (!Terrain.LevelSpace(E[i].M.Room)) continue;   // 球面房间里的两两相挤在下面另一遍里（地面坐标的格子在接缝两边不相邻）
                        Vec2 d = E[j].M.Pos - E[i].M.Pos;
                        PushPair(i, j, d, d);
                    }
                }
            }
            // 球面房间：同一个房间里的每两个人都比（人少：内部关卡的一个球面房间、PvP 的一张球场），距离、方向按各自脚下的切平面量
            bool spheres = false;
            for (int rm = 0; rm < Terrain.RoomCount; rm++) if (Terrain.ShapeOf(rm).Sphere) spheres = true;
            if (spheres)
                for (int i = 0; i < Count; i++)
                {
                    if (cellOf[i] < 0 || !E[i].Alive || Terrain.LevelSpace(E[i].M.Room)) continue;
                    var shape = Terrain.ShapeOf(E[i].M.Room);
                    for (int j = i + 1; j < Count; j++)
                    {
                        if (cellOf[j] < 0 || !E[j].Alive || E[j].M.Room != E[i].M.Room) continue;
                        Vec2 dij = shape.Delta(E[i].M.Pos, E[j].M.Pos), dji = shape.Delta(E[j].M.Pos, E[i].M.Pos);
                        PushPair(i, j, dij, new Vec2(-dji.X, -dji.Z));
                    }
                }
        }

        /// <summary>
        /// 两个单位挤一下（同一个房间里、都活着）：d 是 j 相对 i 在哪（按 i 脚下的坐标量），dAtJ 是“离开 i 的方向”按 j 脚下的坐标量。
        /// 平地上两者都是两人位置相减；球面房间里各在各的切平面里量（ARC-R166 之后：接缝两边也挤得开）。
        /// </summary>
        void PushPair(int i, int j, Vec2 d, Vec2 dAtJ)
        {
            // 谁和谁有碰撞体积（PVE-47、64，所有场地同一条）：
            // 玩家与玩家互相穿过；玩家与自己一方的机器人互相穿过（友军不挡路）；
            // 玩家碰到敌方的机器人、怪物，碰到能源动物：对方被挤开、被挡住，玩家自己不被推（NET-01：自己的角色不因别人挤过来而被服务器纠正）；
            // 挤不动的单位（首领）谁也穿不过：碰到它的一方被挡开，玩家也一样；
            // 其余的机器人、怪物之间各让一半。
            float ri = Rules.Units[E[i].Unit].Radius;
            bool pi = E[i].Kind == EntityKind.Player, pj = E[j].Kind == EntityKind.Player;
            if (pi && pj) return;
            UnitDef di = Rules.Units[E[i].Unit], dj = Rules.Units[E[j].Unit];
            if (di.Immovable && dj.Immovable) return;
            bool solid = di.Immovable || dj.Immovable;
            // 正在归位的守卫（ARC-R115、R119）从玩家身上穿过去：横版里它绕不开、跳不过，不然路上站个人它就回不了岗位
            if ((pi || pj) && !solid && (E[i].Homing || E[j].Homing)) return;
            if ((pi || pj) && !solid && !Rules.IsHostile(E[i].Faction, E[j].Faction) && (pi ? dj : di).Brain != UnitBrain.Animal) return;
            float rr = ri + dj.Radius;
            float d2 = d.LenSq;
            if (d2 >= rr * rr) return;
            float dist = (float)Math.Sqrt(d2);
            Vec2 push = dist > 1e-4f ? d * ((rr - dist) * 0.5f / dist) : new Vec2(0.01f * ((i & 1) == 0 ? 1 : -1), 0.01f);
            Vec2 pushJ = dist > 1e-4f ? dAtJ * ((rr - dist) * 0.5f / dist) : push;   // 推 j 的方向，在 j 脚下量（平地上就是 push）
            if (pi || pj || solid)
            {
                // 有玩家参与时看高度：一个在天上一个在地上，碰不到
                float hi = di.Height > 0f ? di.Height : Rules.BodyHeight, hj = dj.Height > 0f ? dj.Height : Rules.BodyHeight;
                if ((pi || pj) && (E[i].M.Y >= E[j].M.Y + hj || E[j].M.Y >= E[i].M.Y + hi)) return;
                bool moveJ = di.Immovable || (!dj.Immovable && pi); // 让路的一方：挤不动的不让；否则是不是玩家的那一方
                if (moveJ) TryNudge(j, pushJ * 2f, dj.Radius); else TryNudge(i, new Vec2(-push.X * 2f, -push.Z * 2f), ri);
                return;
            }
            TryNudge(i, new Vec2(-push.X, -push.Z), ri);
            TryNudge(j, pushJ, rr - ri);
        }

        void TryNudge(int i, Vec2 d, float r)
        {
            Vec2 from = E[i].M.Pos;
            int room = E[i].M.Room;
            float nx, nz;
            if (Terrain.LevelSpace(room))
            {
                nx = E[i].M.Pos.X + d.X; nz = E[i].M.Pos.Z + d.Z;
                if (nx <= r || nz <= r || nx >= Rules.ArenaSize - r || nz >= Rules.ArenaSize - r) return;
            }
            else { Vec2 to = Terrain.ShapeOf(room).Step(from, E[i].M.Y, d); nx = to.X; nz = to.Z; }   // 球面房间：按房间的形状走这一小步，没有边
            if (E[i].Kind == EntityKind.Player ? PlayerMotor.Blocked(room, from, nx, nz, r, Terrain, Rules.Zones, E[i].Faction, E[i].M.Y) : Terrain.MoveBlocked(room, from.X, from.Z, nx, nz, r, E[i].M.Y)) return;
            E[i].M.Pos.X = nx; E[i].M.Pos.Z = nz;
        }

        // ------------------------------------------------------------------ 弹道
        void StepProjectiles()
        {
            for (int p = ProjCount - 1; p >= 0; p--)
            {
                Vec2 a = Proj[p].Pos;
                int room = Proj[p].Room; var shape = Terrain.ShapeOf(room); // 弹道在它自己的房间里飞
                if (Proj[p].Lock >= 0)
                {
                    // 锁定弹道：追向目标当前位置。掩体挡住则作废；到达时由伤害管线判定闪避（闪避优先于命中）
                    int t = Proj[p].Lock;
                    float speed = Rules.Weapons[Proj[p].Weapon].ProjectileSpeed;
                    bool gone = false;
                    // 追的是出手时瞄中的那一点：身体中心；瞄中的是部位时是那个部位的球心（首领的头在 8 米高处，不能朝它脚边飞）
                    Vec2 aimAt = E[t].M.Pos; float aimY = E[t].M.Y + Rules.SightHeight, aimRadius = Rules.Units[E[t].Unit].Radius;
                    if (Proj[p].Part >= 0)
                    {
                        var part = Rules.Units[E[t].Unit].Parts[Proj[p].Part];
                        HitGeometry.PartCentre(part, E[t].M.Pos, E[t].M.Y, E[t].M.Facing, out aimAt, out aimY);
                        aimRadius = part.Radius;
                    }
                    if (Tick >= Proj[p].DieTick || !E[t].Alive || !E[t].Deployed || E[t].M.Room != room) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.TargetGone, 0f); }
                    else if (!Terrain.Los(room, a, Proj[p].Y, aimAt, aimY)) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.Blocked, 0f); }
                    if (!gone && AnyStoppers)
                    {
                        // 屏障挡敌方的弹道（GDD-03-R016.2）：这一步要走的那一小段穿过屏障就停在那里
                        Vec2 toAim = aimAt - a; float al = toAim.Len;
                        Vec2 stepEnd = al <= speed * Dt ? aimAt : a + toAim * (speed * Dt / al);
                        float frac = al <= speed * Dt ? 1f : speed * Dt / al;   // 这一步走到瞄准点的几分之几：高度按同样的比例算（屏障、掩体有高度，ARC-R116）
                        if (ObjectStops(Proj[p].Room, Proj[p].Faction, Proj[p].Owner, a, Proj[p].Y, stepEnd, Proj[p].Y + (aimY - Proj[p].Y) * frac, Proj[p].Damage)) { gone = true; EmitHit(Proj[p].Owner, t, Proj[p].ShotSeq, Proj[p].Id, HitVerdict.Blocked, 0f); }
                    }
                    if (!gone && HitGeometry.Chase(shape, ref Proj[p].Pos, ref Proj[p].Y, ref Proj[p].Vel, ref Proj[p].VelY, aimAt, aimY, speed, Dt, aimRadius))
                    {
                        ProjectileHit(p, t, Proj[p].Part);
                        gone = true;
                    }
                    if (gone) Proj[p] = Proj[--ProjCount];
                    continue;
                }
                bool arc = Proj[p].Arc;
                if (arc) Proj[p].VelY -= Rules.Weapons[Proj[p].Weapon].ArcGravity * shape.GravityScale(Proj[p].Y) * Dt;
                // 在弹道当前所在处的坐标系里前进一步；壳体里换算回内壁坐标
                Vec2 b; float pya = Proj[p].Y, pyb;
                shape.FromLocal(a, pya, Proj[p].Vel * Dt, Proj[p].VelY * Dt, out b, out pyb);
                if (Terrain.Mech != null) MechShot(room, a, pya, b, pyb);   // 子弹打开关（ARC-R65）
                if (AnyStoppers && ObjectStops(Proj[p].Room, Proj[p].Faction, Proj[p].Owner, a, pya, b, pyb, Proj[p].Damage))
                {
                    if (arc) Explode(p, a, Math.Max(Terrain.FieldHeight(a.X, a.Z), pya)); // 榴弹撞在屏障上：就地爆炸
                    Proj[p] = Proj[--ProjCount]; continue;
                }
                // 落到地面（Terrain.BlocksAt 含地面高度）、撞上掩体或山坡、飞出天花板；榴弹飞进另一个高度分带的上空会被当场引爆（WLD-86）
                bool dead = Tick >= Proj[p].DieTick || !Terrain.Los(room, a, pya, b, pyb) || Terrain.BlocksAt(room, b, pyb)
                            || (arc && pyb > Rules.Ceiling + Rules.ArcCeilingMargin)
                            || (arc && Terrain.BandsApart(Proj[p].Band, Terrain.Band(Terrain.FieldHeight(b.X, b.Z))));
                if (!dead)
                {
                    float pym = (pya + pyb) * 0.5f;
                    int part;
                    int hit = SegmentHit(room, a, b, Proj[p].Faction, pym, out part);
                    if (hit >= 0)
                    {
                        if (arc) { Explode(p, E[hit].M.Pos, E[hit].M.Y + Rules.SightHeight); Proj[p] = Proj[--ProjCount]; continue; }
                        int owner = Proj[p].Owner;
                        ProjectileHit(p, hit, part);
                        dead = true;
                    }
                }
                else if (!arc && Terrain.HasFort)
                {
                    // 直射弹道撞上了堡垒的墙：伤害记到那个象限上（同一条伤害管线；自己人的子弹过不了阵营那一关）
                    int octant = Terrain.FortBuildingHit(a, pya, b, pyb);
                    if (octant >= 0) Damage(Proj[p].Owner, Proj[p].Faction, Proj[p].Band, octFirst + octant, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].ShotSeq, Proj[p].Id, -1);
                }
                if (dead)
                {
                    // 榴弹落地、撞到掩体或天花板：在上一个位置爆炸（不会炸在掩体里面）
                    if (arc) Explode(p, a, Math.Max(Terrain.FieldHeight(a.X, a.Z), pya));
                    Proj[p] = Proj[--ProjCount]; continue;
                }
                shape.Carry(a, b, ref Proj[p].Vel, ref Proj[p].VelY); // 方向在真实空间里不变
                Proj[p].Pos = b; Proj[p].Y = pyb;
            }
        }

        /// <summary>
        /// 没有锁定的弹道（没瞄中的直射弹道、榴弹、机器人与怪物的射击）这一小段擦到了谁：按各实体此刻的位置判，取最靠前的。
        /// 几何在 HitGeometry.Segment，客户端预测用的是同一个函数。平面场地用空间网格筛候选；弯曲场地的地面坐标不连续，逐个实体判。
        /// </summary>
        int SegmentHit(int room, Vec2 a, Vec2 b, int faction, float y, out int part)
        {
            part = -1;
            int best = -1; float bestT = 2f;
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                for (int j = 0; j < Count; j++)
                {
                    if (!E[j].Alive || !E[j].Deployed || E[j].M.Room != room || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    float t;
                    if (HitGeometry.Segment(Rules, shape, a, b, y, E[j].M.Pos, E[j].M.Y, Rules.Units[E[j].Unit].Radius * SizeOf(j), out t) && t < bestT) { bestT = t; best = j; }
                }
                return best;
            }
            float pad = segmentPad;
            int x0 = Math.Max(0, (int)((Math.Min(a.X, b.X) - pad) / CellSize)), x1 = Math.Min(gridN - 1, (int)((Math.Max(a.X, b.X) + pad) / CellSize));
            int z0 = Math.Max(0, (int)((Math.Min(a.Z, b.Z) - pad) / CellSize)), z1 = Math.Min(gridN - 1, (int)((Math.Max(a.Z, b.Z) + pad) / CellSize));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int j = cellItems[k];
                    if (!E[j].Alive || E[j].M.Room != room || !Rules.IsHostile(faction, E[j].Faction)) continue;
                    float t; int hitPart;
                    if (HitGeometry.SegmentUnit(Rules, shape, a, b, y, Rules.Units[E[j].Unit], SizeOf(j), E[j].M.Pos, E[j].M.Y, E[j].M.Facing, out t, out hitPart) && t < bestT) { bestT = t; best = j; part = hitPart; }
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
                if (RegenBlocked(i)) { RegenDenied(i); continue; }
                var def = Rules.Units[E[i].Unit];
                // 玩家：每秒恢复最大护盾的（1% + 每级 1 个百分点）（GDD-05-R006）；机器人：每秒 2%，“护盾恢复”强化每级再加 1 个百分点（GDD-06-R005.1）；怪物、建筑按单位表里的数
                float max = MaxShieldOf(i);
                if (E[i].Shield < max)
                {
                    float before = E[i].Shield;
                    E[i].Shield += (E[i].Kind == EntityKind.Player ? max * Rules.Equip.RegenFraction(AttrOf(i, Attr.Regen))
                                    : E[i].Kind == EntityKind.Robot ? max * (Rules.RobotRegenFraction + Rules.Equip.RegenPerLevel * AttrOf(i, Attr.Regen))
                                    : def.RegenPerSec) * Dt;
                    if (E[i].Shield > max) E[i].Shield = max;
                    if (Regenerated != null && SlotOf[i] >= 0) Regenerated[SlotOf[i]] += E[i].Shield - before;
                }
            }
        }

        /// <summary>状态摘要，用于确定性检查。</summary>
        public ulong StateHash()
        {
            ulong h = 1469598103934665603UL;
            for (int i = 0; i < Count; i++)
            {
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Pos.X)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Pos.Z)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].M.Y)) * 1099511628211UL;
                h = (h ^ (uint)BitConverter.SingleToInt32Bits(E[i].Shield)) * 1099511628211UL;
                h = (h ^ (E[i].Alive ? 1u : 0u)) * 1099511628211UL;
            }
            for (int b = 0; b < FortDown.Length; b++) h = (h ^ (uint)FortDown[b]) * 1099511628211UL;
            for (int b = 0; b < fortDeploy.Length; b++) h = (h ^ (uint)fortDeploy[b] ^ ((uint)fortNearTick[b] << 8)) * 1099511628211UL;   // 堡垒攻击组件展开到几成（ARC-R300）
            h = (h ^ (uint)Terrain.FortDoorOpen) * 1099511628211UL;   // 开着的门（ARC-R305）
            h = (h ^ (uint)FortRepairMask) * 1099511628211UL;         // 正在修的建筑（ARC-R328）
            foreach (float v in RepairSpent) h = (h ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;
            for (int k = 0; k < MechState.Length; k++) h = (h ^ MechState[k]) * 1099511628211UL;
            for (int m = 0; m < Terrain.FreePos.Length; m++)
                if (Terrain.Drive[m].Free) { h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].X)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].Y)) * 1099511628211UL; h = (h ^ (uint)BitConverter.SingleToInt32Bits(Terrain.FreePos[m].Z)) * 1099511628211UL; }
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
