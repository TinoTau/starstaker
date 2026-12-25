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
        /// <summary>阵型（Formations.cs）：哪一种（RobotOrderKind 的值，0 是不在阵型里）、队长、自己那一格在队长车头坐标里的位置、队长此刻的朝向。</summary>
        public byte FormShape; public int FormLeader; public Vec2 FormOffset; public float FormHeading;
        /// <summary>装了核心、没人开的车翻倒着：到哪个 tick 自己起身（0：没在等，CarBots.cs）。</summary>
        public int RightAt;
        /// <summary>机器人正在跳（PVE-132：滞空强化就是玩家的跳跃滞空）：这期间按 JumpVel 水平移动，落地为止。</summary>
        public bool Jumping; public Vec2 JumpVel;
        /// <summary>这个 tick 寻路的目的地（SteerTo 记下）。</summary>
        public Vec2 SteerGoal; public int SteerTick;
        /// <summary>现在这条指令是玩家下的（不是指挥 AI）；这条指令下它已经因为“跳不过去”原地跳过一次了（PVE-137：每条指令只跳一次）。</summary>
        public bool OrderByPlayer, JumpRefused;
        public bool PlayerOrdered;  // 玩家给它下过指令：之后指挥 AI 不再改它的指令（PVE-121）
        public Vec2 CarryFrom, CarryTo; public int CarryStartTick, CarryEndTick; // 机器人、怪物被飓风或水卷走的那一段：从哪到哪、哪两个 tick 之间（PVE-61）
        public bool Bot;   // 代打队友（服务器接了机器人玩家的玩家角色）：不算玩家，算机器人——打断不了首领的变身读条（ARC-R486）
        public int GrowTick, GrowHitTick; public byte GrowHits, GrowNeed; public bool GrowDone;   // 首领的巨大化读条（ARC-R475）：从哪个 tick 开始读（0 没在读）、挨了几次、要几次、这一局不会再变（巨大化过了或被打断了）；GrowHitTick 记在出手的玩家身上（上一次算数是哪个 tick）
        public byte BossMove; public int BossMoveTick, BossNextMoveTick, BossDownTick, BossDownSeen;   // 有方块体的首领（ARC-R452）：正在出第几招（BossBody.Moves 的序号加 1，0 是没在出招）、从哪个 tick 开始的、下一招最早什么时候、从哪个 tick 起跪倒（硬直）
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
        public float StaggerSec, FlightFull; public int BornTick; public bool QuickDodge; public bool Manual; public bool Head; // Head：出手时瞄的是头（锁定的弹道追的是身体中心，所以记在这里）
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
        enum CmdKind : byte { RobotOrder, DeployPod, UseElement, DropElement, DropGear, DropMaterial, BuildVehicle, Interact, ColumnChoice, MoveGear }
        struct Cmd
        {
            public CmdKind Kind;
            public int Faction, Robot, Target; public RobotOrderKind Order; public Vec2 Pos, Pos2;
            public bool ByPlayer;   // 机器人指令：是玩家下的（不是指挥 AI 下的）
        }
        readonly List<Cmd> cmds = new List<Cmd>(256);

        struct PendingDrop { public int Faction, LandTick, Serial, N; public Vec2 Pos; public bool Exact; /* Exact：玩家摆放的那一台，就落在这一点（不在落点周围散开） */ }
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
            Rules = rules; PartySize = rules.Pve.Party;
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
            if (rules.StationCage) { TrialFirst = n; n += StationLayout.TrialDummies; }   // 空间站试验区的 3 台机器人、3 只首领（Simulation.StationTrial.cs）
            VehicleFirst = n; n += VehicleSlotCount(rules);   // 对局里造的载具（ARC-R250）占的位置
            Count = n;
            E = new Entity[n];
            Parts = new PartState[n][];
            podOf = new int[n];
            InitRobotBuild();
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
            if (TrialFirst >= 0) InitStationTrial();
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
                if (rules.Units[u].Body != null) reach = Math.Max(reach, rules.Units[u].Body.Bound + 1.5f);   // 方块体出招时手、尾巴伸得比站直时远一些
            }
            maxSight = ms;
            segmentPad = Math.Max(SegmentPadMin, reach + rules.ProjectileHitPad);

            gridN = (int)Math.Ceiling(rules.ArenaSize / CellSize) + 1;
            cellStart = new int[gridN * gridN + 1];
            cellItems = new int[n];
            cellOf = new int[n];
            for (int i = 0; i < fields.Length; i++) fields[i] = new DistanceField(Terrain.NavN);

            DamageStages = new IDamageStage[] { new HostilityStage(), new LevelBandStage(), new InvulnerabilityStage(), new BarrierStage(), new BrokenPartStage(), new SingleHitCapStage() };
            win = WinEvaluators.Create(rules.WinEvaluator);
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

        /// <summary>解析并检查机器人的强化配置：单项 0 到 10，一个运兵舱合计不超过 15、只有四项（TPL-R91、R92；原 GDD-06-R003.2、R004.1 是六项 20 点）。</summary>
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
                    // 充能速度、充能次数是副武器的属性，机器人用不了副武器：不是强化的词条（TPL-R91“舍弃掉副武器强化的词条”，取代 12-11 的“可以写，不起作用”）
                    if (a.Attr == Attr.ChargeSpeed || a.Attr == Attr.ChargeCount) throw new ArgumentException("Pods.PodEnhance pod " + k + ": " + Attr.Names[a.Attr] + " is a secondary-weapon attribute; robots carry no secondary weapon, so it is not a robot enhancement");
                    // 滞空是玩家那种跳跃滞空（失重）：机器人靠它跳过水面到另一个岛（TryRobotJump，PVE-132）
                    row[a.Attr] = (byte)a.Level; total += a.Level;
                }
                if (total > Rules.Pods.EnhanceMaxPoints) throw new ArgumentException("Pods.PodEnhance pod " + k + " spends " + total + " points; the most is " + Rules.Pods.EnhanceMaxPoints);
                podEnhance[k] = row;
            }
            robotEnhance = new byte[E.Length][];
        }

        static bool IsPlain(byte[] row) { foreach (byte v in row) if (v != 0) return false; return true; }

        /// <summary>第 pod 个投放的运兵舱里的机器人 e 带上那一舱的强化；护盾按强化后的上限给满。</summary>
        void EnhanceRobot(int e, int pod)
        {
            if (robotRog == null) { robotRog = new byte[E.Length]; robotRogRng = new Rng(Rules.Seed ^ 0x524F424F); }
            // 随机一个肉鸽维度 3 级只属于带强化的机器人（TPL-R93、R98“pve和双船的机器人都去掉3级肉鸽”）：这一舱没有强化的——临时机器人、PvE 的机器人——没有
            byte[] row = podEnhance.Length > 0 ? podEnhance[pod % podEnhance.Length] : null;   // 没配运兵舱强化的对局（产区 PvP：强化跟着名单里的每一台，Pve.Roster.cs）是 null
            if (robotEnhance != null) robotEnhance[e] = row;
            robotRog[e] = (byte)(robotEnhance == null || row == null || IsPlain(row) ? 0 : 1 + robotRogRng.Range(0, Rog.Dims));
        }

        /// <summary>实体 e 的最大护盾：单位表里的数；玩家再按装备的“护盾上限”属性放大（GDD-05-R006）。凡是要用“最大护盾”的地方都问它。</summary>
        public float MaxShieldOf(int e) { return MaxShield(E[e].Kind, e, E[e].Unit); }
        float MaxShield(EntityKind kind, int e, int unit)
        {
            float max = Rules.Units[unit].MaxShield * Rules.Pve.PartyShield(unit);
            // 护盾上限属性：玩家来自装备（GDD-05-R006），机器人来自强化（GDD-06-R003）；同一条换算
            // 开着车的玩家：护盾就是车的血量（ARC-R95），不按自己装备的护盾上限放大
            if (kind == EntityKind.Robot && RosterIndex(e) >= 0) max *= Rules.Pve.ForgedRobotShield;   // 造出来带进对局的机器人底子比临时的厚（TPL-R119）；强化的再照下面的护盾词条往上加
            int lv = (kind == EntityKind.Player || kind == EntityKind.Robot) && !Rules.Units[unit].Drivable ? AttrOf(e, Attr.Shield) : 0;
            return lv > 0 ? max * Rules.Equip.ShieldMul(lv) : max;
        }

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

        /// <summary>room 号房间里 near 附近 spread 以内一处放得下人的地方：不被挡、也不在设施的屋子里（屋子只有玩家本人进得去，ARC-R354）；找不到返回 near。</summary>
        Vec2 FindFree(int room, Vec2 near, float spread)
        {
            for (int k = 0; k < 64; k++)
            {
                var p = new Vec2(near.X + rng.Range(-spread, spread), near.Z + rng.Range(-spread, spread));
                float m = Rules.SpawnEdgeMargin;
                if (p.X < m || p.Z < m || p.X > Rules.ArenaSize - m || p.Z > Rules.ArenaSize - m) continue;
                if (!Terrain.CircleBlocked(room, p.X, p.Z, Rules.SpawnClearRadius) && !Terrain.FortRoomKeepsOut(room, p, Rules.SpawnClearRadius)) return p;
            }
            return near;
        }

    }
}
