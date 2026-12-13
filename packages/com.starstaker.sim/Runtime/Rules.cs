// 对局规则集（TDD-05 A2）：一场对局的规则由数据描述，不按模式写分支。
// 标注“占位”的数值都是 TEST_PENDING 的占位参数，不得写回规则库（P0-PLAN 第三节）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>Structure：建筑（堡垒的象限）。它有耐久、走同一条伤害管线，但不是身体：不进空间网格，不被索敌、不被挤开，也不在快照的实体段里。</summary>
    public enum EntityKind : byte { Player = 0, Robot = 1, Monster = 2, Structure = 3 }
    public enum DamageClass : byte { Melee = 0, Ranged = 1, Fixed = 2 }

    /// <summary>攻击来源上的标记（TDD-05 A4）。只由数据授予。</summary>
    [Flags]
    public enum DamageFlags : byte { None = 0, BypassSingleHitCap = 1 }

    public sealed class WeaponDef
    {
        public string Name;
        public DamageClass Class;
        public float Damage;          // 占位（轻击）
        public float HeavyDamage;     // 占位（重击）；0 表示没有重击
        public float HeavyCooldownSec; // 占位
        // ---- 近战与远程的制衡（用户裁决 2026-12-07 第二版，数值均为占位） ----
        // 远程：一边攻击一边被减速，停止攻击后恢复全速；持续扫射需要换弹。
        // 近战：轻击带突进，一边挥剑一边往前冲；闪避距离更长。
        public float FireStallSec;    // 出手后移动受限的时长（轻击）
        public float HeavyStallSec;   // 出手后移动受限的时长（重击）
        public float FireMoveFactor;  // 受限期间的移速倍率：0 为原地停顿，0.5 为减半
        public int MagSize;           // 弹匣容量；打空后换弹。0 为不需要换弹
        public float ReloadSec;       // 换弹用时：这段时间不能出手（可以全速移动）
        public float LungeMax;        // 近战轻击朝瞄准方向突进的距离；0 为不突进
        public float LungeSec = 0.15f;        // 突进用时
        public float LungeCooldownSec;        // 两次突进之间的间隔；0 为每次轻击都突进
        public float DodgeDistanceMul = 1f;   // 闪避距离倍率
        public int HeatMax;           // 轻击积热上限；电磁步枪为 5（GDD-02-R005.1）；0 表示无积热
        public float OverheatMultiplier = 1f; // 过热重击倍率；电磁步枪为 2（GDD-02-R005.1）
        public float Range;           // 占位
        public float CooldownSec;     // 占位
        public float ProjectileSpeed; // 0 表示近战即时命中；占位
        public DamageFlags Flags;
        // ---- 蓄力与硬直（GDD-02-R004、R006.3；GDD-01-R007；数值占位） ----
        // ---- 前摇与连发（CMB-21、CMB-22；数值占位）----
        public float WindupSec;               // 轻击前摇：按下到出手之间的时间
        public float HeavyWindupSec;          // 重击前摇（蓄力武器的蓄力本身就是前摇，不再另加）
        public float WindupMoveFactor = 0.5f; // 前摇期间的移速倍率
        public bool BurstSkipsWindup;         // 远程连发：按住不放时，第二发起不再有前摇
        public float BurstMoveFactor = -1f;   // 不小于 0：连发期间（第二发起）的移速倍率，比单发更慢
        public float MobaArcDistance;         // 俯视视角下榴弹的固定落点距离（CMB-25；占位）
        public bool Momentum;                 // 剑与锤：按“闪避→轻击→重击→闪避”积累势能，反向衔接放终结技（GDD-02-R002）
        public float FinisherDodgeCdSec = -1f;// 不小于 0：终结技把闪避剩余冷却压到这么短（单手剑，GDD-02-R003；占位）
        public float ChargeMaxSec;            // 大于 0：重击要长按蓄力，松开出手（双手锤，GDD-02-R004.2）
        public float ChargeMoveFactor = 0.75f;// 蓄力期间的移速倍率：正常值的 75%（GDD-02-R004.2）
        public float ChargeMinMul = 0.4f;     // 不蓄力直接松开时的重击伤害倍率（占位）
        public float StaggerSec;              // 这把武器造成硬直时的基础时长；0 为不造成硬直
        public float SweepRange;              // 激光重击（横扫，GDD-02-R006.3）的距离
        public float SweepCos = 0.766f;       // 横扫的半角余弦：左右各 40 度（占位）
        public float SweepVertical = 2f;      // 横扫在垂直方向够得着的范围（米）
        public float SweepBeamHalf = 0.4f;    // 横扫的光束有多粗（半径，米；随范围等级放大）：打副武器实体按光束实际扫过的高度算，头顶的真眼要抬枪瞄才扫得到（EQP-45；占位）
        // ---- 蓄力重击的两种样子（双手锤，EQP-46）：蓄不到 SpinFromSec 是一记横挥，蓄够了是大风车 ----
        // ---- 近战动作的形状（EQP-50：动作决定挥砍的样子，范围等级决定够多远）：正面扇形的半角，度；0 为默认（MeleeArcCos，左右各 60 度）----
        public float LightArcDeg, HeavyArcDeg;
        public float ArcCos(bool heavy, float fallback) { float deg = heavy ? HeavyArcDeg : LightArcDeg; return deg > 0f ? (float)Math.Cos(deg * Math.PI / 180.0) : fallback; }
        public float SpinFromSec;             // 大于 0：蓄力达到这么久，松开是大风车（转着打一圈圈，可以走、可以跳）
        public float SpinMinSec, SpinMaxSec;  // 大风车转多久：刚够蓄力时到蓄满时，线性（占位）
        public float SpinHitEverySec = 0.3f;  // 大风车每隔这么久打一次周围一圈（占位）
        public float SpinHitFraction = 0.45f;  // 大风车每一下的伤害是这次重击伤害的这么大比例（占位）
        // ---- 闪避后一段时间伤害提高（电磁步枪，GDD-02-R005.2；移植给别的武器见 Cross.cs）----
        public float DodgeBuffSec, DodgeBuffMul = 1f;
        public bool Tracer;                   // 这种弹道双方（开枪的一方、被它追的一方，连同各自的友军）不论多远都看得到（永久标靶的派生弹道，ROG-06）
        public float SweepPointBlank = 0.3f;  // 贴身到这个距离以内不再看角度（米）
        public float SweepShowSec = 0.25f;    // 横扫显示多久：自己和别人的画面用同一个数（PVE-48）
        public float LungeStopRangeFraction = 0.6f; // 朝目标突进时停在离目标“射程 × 这个比例”的地方，不冲过头
        public float BurstGraceSec = 4f / 30f;      // 连发：上一发的冷却结束后再过这么久之内又出手，仍算连发
        // ---- 激光枪（GDD-02-R006；数值占位） ----
        public bool Hitscan;              // 出手即到，没有弹道
        public float FocusSec;            // 持续聚焦到最大所需的时间：3 秒（GDD-02-R006.1）
        public float FocusMaxMul = 1f;    // 聚焦到最大时的伤害倍率（占位）
        public int FocusBreakPulses = 2;  // 停火超过这么多个脉冲间隔即失焦
        // 聚焦的宽限（EQP-56，用户 2026-12-10：“光线短暂离开目标，在0.5秒内再次命中目标，持续伤害倍率不断”）。不做锁定：光束始终照在准星所指的地方
        public float FocusGraceSec;       // 离开聚焦目标后这么久以内再照中它，聚焦的倍率接着算
        // 微追踪（GDD-02-R006.2“激光枪有效微追踪操作可提高伤害”；倍率由用户 2026-12-10 给出：“摇晃激光可以在目标身上造成1.5倍伤害”）
        public float MicroTrackMul = 1f;        // 照射中一直在动准星（跟着目标微调、来回晃）时的伤害倍率；1 为没有这个机制
        public float MicroTrackMinRad = 0.01f;  // 占位：相邻两束之间准星转过这么多弧度（约 0.6 度）才算在动
        public float MicroTrackHoldSec = 0.3f;  // 占位：动过一次之后这么久以内都算“在微追踪”
        // 横扫接照射（EQP-62，用户 2026-12-10 23:55：“激光横扫之后再用轻攻击能直接造成最大倍率的持续伤害”）
        public float SweepPrimeSec;             // 被这个人的横扫打中之后这么久以内，他的照射一照上来就是聚焦满的倍率。0 为没有这个机制
        public float BeamShowGraceSec = 2f / 30f; // 光束在别人画面上比一个脉冲间隔多显示这么久，连续照射时不闪烁
        // ---- 榴弹炮（GDD-02-R007；数值占位） ----
        public float ArcGravity;          // 大于 0：抛射弹，受重力，落点爆炸
        public float BlastRadius;         // 爆炸半径（CMB-09：测试中调整；肉鸽可扩大）
        public float HighArcBonus;        // 高角度抛射对伤害与范围的加成上限（GDD-02-R007.2，曲线待测）
        public float HighArcFromRad = 0.5236f;    // 加成从这个仰角（30 度）开始
        public float HighArcSpanRad = 0.7854f;    // 再抬高这么多（45 度，即到 75 度）加成到顶；线性，占位
        public float ArcDefaultPitchRad = 0.5236f;// 俯仰交给服务器而又没瞄中任何目标时的出手仰角（30 度）
        public float ArcLifeSec = 6f;             // 抛射弹最长飞行时间，到时在空中爆炸
        public float MaxShieldFraction;   // 大于 0：伤害不是固定数，而是目标最大护盾的这个比例（三角雷固定 33%，GDD-01-R009.3）
        public float HeavyShieldFraction; // 同上，但目标是精英、首领（UnitDef.Heavy）时用这个比例（EQP-07：三角雷对它们 10%，因为可以有好几名玩家同时扔）
        public float StructureShieldFraction; // 同上，但目标是运输船、建筑时用这个比例（SQD-08，用户 2026-12-11：“三角雷百分比伤害对运输船和建筑伤害都降低为3%，不能让玩家依赖”）
        public bool Severs;               // 这把武器的伤害能否计入部位的“断裂”（PVE-18、19）：单手剑、步枪、激光器能；锤子、榴弹炮只能造成“破坏”
    }

    public sealed class UnitDef
    {
        public string Name;
        public float MaxShield;    // 占位
        public float RegenPerSec;  // 占位。只对机器人、怪物、建筑有效：玩家的护盾恢复按最大护盾的比例算（EquipRules，GDD-05-R006）
        public float Speed;        // 占位
        public float Radius;       // 占位
        public float SightRange;   // 占位
        public float AggroRange;   // 占位
        public int Weapon;
        public float FlyHeight;    // 大于 0：会飞的机器人、怪物，悬停在地面（或水面）以上这么高；不受坡度、水、流沙限制，也不受高度分带限制（WLD-80）
        public UnitBrain Brain;    // 机器人、怪物的个体行为：作战（默认），或能源动物（见到玩家就跑，被紧跟够久即被捕获，PVE-12）
        public bool Heavy;         // 精英、首领：按比例扣护盾的攻击对它们用较小的比例（WeaponDef.HeavyShieldFraction）
        public bool HuntsPlayers;  // 索敌的先后（PVE-91，精英）：视野里有玩家就打玩家；没有就去拆墙，不理会机器人；墙都没了才打机器人
        public bool Structure;     // 建筑一类的目标（运输船）：按“目标最大护盾的比例”算伤害的武器对它用 WeaponDef.StructureShieldFraction（SQD-08）。堡垒的象限（EntityKind.Structure）同样对待
        public bool Immovable;     // 吹不动、挤不动（首领）：飓风不卷它；别的单位碰到它是自己被挡开，它不让路，谁也穿不过它（PVE-64）
        public float Height;       // 身体有多高（米），只用于判断“一个在天上一个在地上碰不碰得到”。0：用规则集的 BodyHeight
        /// <summary>可破坏部位（PVE-17 至 26）：有部位的单位，命中判定按部位的体积来（打中哪个部位由命中几何决定），没有的按身体。</summary>
        public PartDef[] Parts = new PartDef[0];
        /// <summary>坐得进去开的（ARC-R95 内部世界的车、ARC-R229 蓝图搭的载具）：停着时是场上一个不动的单位，玩家坐进去就换成它。客户端按这个认“正在开车”（驾驶舱视角）。</summary>
        public bool Drivable;
        /// <summary>蓝图搭的载具（ARC-R229）：它的蓝图（客户端按零件画）。内部世界的占位小车没有蓝图（null）。</summary>
        public Blueprint Vehicle;
        /// <summary>自带走法（载具，BLD-08 由零件算出来）：这个单位走的那一步换成 Mobility（坡度、水、台阶、浮空）；为假时按规则集的走路规矩。</summary>
        public bool OwnMobility; public Terrain.Mobility Mobility;
        /// <summary>浮空的载具离地（或水面）多高（Mobility.Hover 时有用）。</summary>
        public float HoverHeight;
        /// <summary>有运动机构的载具（ARC-R270）：这是第几种形态（0 全关、1 全开）、另一种形态是哪个单位（没有为 -1）、变一次要几秒。</summary>
        public int Form, OtherForm = -1; public float TransformSec;
        /// <summary>蓝图搭的载具：它的机构（变形当中按它摆零件）、这一种形态时零件摆在哪（攻击组件从这里出手，ARC-R269）。</summary>
        public VehicleRig Rig; public Blueprint Posed;
        /// <summary>蓝图搭的载具开着时耗多少电（ARC-R274：从堡垒的电里分，排在所有建筑之后）。</summary>
        public float Power;
        /// <summary>车上有几支火箭（ARC-R281 至 R283：形态 0 火箭跳、形态 1 火箭冲刺，支数决定冲多快多远、跳多高，三支到顶）；载具多大（火箭跳砸人的伤害按它）。</summary>
        public int RocketCount; public VehicleSize VehicleSize;
        // ---- 首领的肉鸽技能与副武器（PVE-04）：放到下一步（PVE-15）。这里只留有名字的空位，没有任何行为 ----
        public string RoguelikeSkill = "";   // 空：没有
        public int SecondaryWeapon = -1;     // -1：没有
    }

    public enum UnitBrain : byte { Fighter = 0, Animal = 1, Inert = 2 /* 不动、不索敌、不出手：运输船 */ }

    /// <summary>一个单位实例身上一个部位的状态（PVE-24 第 3 条）：累计的破坏伤害、破坏之后累计的可断裂伤害、处在哪一步。与总血量分开累计。</summary>
    public struct PartState
    {
        public const byte Intact = 0, Broken = 1, Severed = 2;
        public float BreakDamage, SeverDamage;
        public byte Stage;
    }

    /// <summary>部位被破坏之后，单位身上发生什么变化（数值在 PartDef 的 BreakValue 里）。断裂没有这类效果（PVE-44）。</summary>
    public enum PartEffect : byte
    {
        None = 0,
        Stagger = 1,    // 当场硬直这么多秒（走统一的硬直函数）
        // 2 曾是“露出弱点”（只有胸壳有）；PVE-93 之后打任何已破坏的部位都有加成，不再是某个部位的效果
        DamageMul = 3,  // 这个单位的出手伤害乘这个倍率
        SpeedMul = 4,   // 移速乘这个倍率
    }

    /// <summary>
    /// 一个可破坏部位的定义（PVE-24：写在单位定义上，首领、精英、以后任何单位用同一套）。
    /// 体积是一个球：球心在单位自己的坐标系里（Forward 沿朝向，Side 向左，Up 离脚底的高度），半径 Radius。
    /// 破坏：打在这个部位上的任何伤害都累计，累计到“总血量 × BreakFraction”即被破坏。
    /// 断裂：SeverFraction 大于 0 的部位在被破坏之后，再累计“总血量 × SeverFraction”的可断裂伤害（WeaponDef.Severs）即断裂；等于 0 的永远不会断（手、脚，PVE-26）。
    /// </summary>
    public sealed class PartDef
    {
        public string Name;
        public float Forward, Side, Up, Radius;
        public float BreakFraction;
        public float SeverFraction;
        public float SeverLength;      // 断裂时断掉这个部位的多长一截（0 到 1，只用于显示）；断裂不改变单位的动作与数值（PVE-44）
        public PartEffect BreakEffect; public float BreakValue;
        public int BreakMaterial = -1, SeverMaterial = -1; // 破坏、断裂时掉落的材料（MatchRuleSet.Materials 的序号）；-1 为不掉
    }

    /// <summary>运兵舱规则（TDD-05 A13）。默认值来自 GDD-06-R027、R028。</summary>
    public sealed class PodRules
    {
        public int TotalUnits = 100;           // GDD-06-R027
        public int PodSize = 10;               // GDD-06-R027
        public int StartCharges = 2;           // GDD-06-R028
        public int MaxCharges = 5;             // GDD-06-R028
        public float ChargeIntervalSec = 60f;  // GDD-06-R028
        public float DropDelaySec = 3f;        // 用户裁决 2026-12-05
        public float MaxDistFromFriendly = 15f; // 占位：“己方单位附近”的距离
        public float LandingSpread = 3f;       // 落地时机器人散布在落点周围这么大的范围内（米）
        // ---- PvE：车间持续生产，自动投放（GDD-06-R036、R037、R053 至 R055）。ProduceEverySec 为 0 的规则集（PvP）不用这几项 ----
        public float ProduceEverySec = 0f;     // 大于 0：每这么久生产一台；在场与待发的合计不超过 TotalUnits；每满 PodSize 台自动向信标发一舱，到上限时不足一舱也发
        public float BeaconFortDist = 60f;     // 占位：信标离堡垒中心不超过这么远算“在堡垒旁”
        public float BeaconRobotDist = 20f;    // 占位：或者离某台己方机器人不超过这么远
        public float DefaultBeaconOutside = 12f; // 占位：默认落点在堡垒南墙外这么远
        public int[] PodUnitDefs = { MatchRuleSet.UnitRobotMelee }; // 每个运兵舱的兵种（GDD-06-R029）；按投放次序循环使用
        /// <summary>
        /// 每个运兵舱里机器人的强化（GDD-06-R003、R004：六项属性——移速、滞空、护盾上限、护盾恢复、充能速度、充能次数——合计最多 20 点、单项上限 10；
        /// 强化不提高基础战斗力与肉鸽等级，R003.4）。写法同装备的词条：一个运兵舱一段，用分号分开，按投放次序循环，如 "speed4+shield6+regen10;regen5"；空为不强化。
        /// 和 PodUnitDefs 一样，是“准备阶段的配置”在规则集里的占位：机器人资产与强化的制作做出来之后改成从那里来。
        /// </summary>
        public string PodEnhance = "";
        public int EnhanceMaxPoints = 20;      // GDD-06-R003.2、R004.1
    }

    [Flags]
    public enum ZoneFlags : byte { None = 0, NoPodDrop = 1, SafeZone = 2 }

    /// <summary>带规则的区域（TDD-05 A11）。P0b 只用到“禁止投放”（堡垒内部，GDD-06-R031）。</summary>
    public struct ZoneVolume
    {
        public Vec2 Min, Max;
        public ZoneFlags Flags;
        public int Owner; // 安全区所属阵营；敌方玩家不能进入（ARE-26）
        public Vec2 Center; public float Radius; // 圆形区域（弯曲的场地上用）：Radius 大于 0 时生效，按真实距离算
        public byte Room;                        // 在哪个房间（Terrain.ShapeOf 的下标；不写就是 0 号，也就是 Terrain.MainRoom）；别的房间里的位置一律不在区域里
        /// <summary>只看方框（Min、Max），不看房间、不看圆形。</summary>
        public bool InBox(Vec2 p) { return p.X >= Min.X && p.X <= Max.X && p.Z >= Min.Z && p.Z <= Max.Z; }
        /// <summary>room 号房间里的位置 p 在不在区域里：圆形区域按那个房间的形状量真实距离。</summary>
        public bool Contains(int room, Vec2 p, Terrain t) { return room == Room && (Radius > 0f ? t.ShapeOf(Room).GroundDist(Center, p) <= Radius : InBox(p)); }
        public bool Overlaps(int room, float x, float z, float r, Terrain t)
        {
            if (room != Room) return false;
            if (Radius > 0f) return t.ShapeOf(Room).GroundDist(Center, new Vec2(x, z)) <= Radius + r;
            return x + r > Min.X && x - r < Max.X && z + r > Min.Z && z - r < Max.Z;
        }
    }

    public sealed class FactionSetup
    {
        public int Players;         // 玩家席位数
        public bool HasPods;
        public Vec2 Spawn;
    }

    /// <summary>
    /// 一场对局里因局而变的量。规则集 = 名字 + 这几个量，别的全部由名字决定（MatchRuleSet.Create）。
    /// 服务器在握手里只发名字和它们，客户端用同一个 Create 造出同一份规则集；要让别的量也能因局而变，就加在这里。
    /// </summary>
    public struct MatchParams
    {
        public int Seed;
        public int Monsters;          // 开局的怪物数量
        public bool DynamicJoin;      // 席位开局为空、玩家经握手随时加入（联网对局）；否则开局时所有席位已经在场（离线模拟）
        public float LagCompMaxMs;    // 延迟补偿上限（服务器启动参数 --lagcomp）
        public float RoundSec;        // 回合秒数（--round）
        public int RoundsPerTerrain;  // 每多少回合轮换地形（--rounds-per-terrain）
        public Landform Landform;     // 产区地图的地貌（--landform）；只对由地貌生成地形的规则集有意义
        public int TerrainSeed;       // 产区地图的种子（--terrain-seed）：同一个产区每次进入都是同一张图（WLD-89），与对局的随机种子 Seed 无关
        /// <summary>
        /// 对规则集里任何数值的覆盖，每条是“字段路径=数值”（MatchRuleSet.ApplyTuning 说明写法）。测试对局用它造出指定的情况（--set），
        /// 上线后按收集到的数据调参也走这里：服务器在握手里原样发给客户端，两边用同一个函数套上去，所以预测仍然一致。null 或空：不覆盖。
        /// </summary>
        public string[] Tuning;
        public int Party;             // 主动 PvE：地主小队的人数 1 到 4（--party，PVE-63）。全员到齐开战，开战后不再接受加入（PVE-51）。不开 PvE 对局时为 0
        public int CivLevel;          // 星球的文明等级 1 到 5（--civ）：决定土著的行为方式（PVE-10）。0：这颗星球没有土著，不开 PvE 对局（只有地形）
    }

    /// <summary>内部世界的规则（统一架构 A4；数值都是占位）。关卡的路线（起点、检查点、终点、横版的平面）在关卡数据里：Terrain.Course。</summary>
    public sealed class InnerRules
    {
        public bool Enabled;
        public float CheckpointRadius = 1.5f;   // 离检查点、终点这么近（水平与竖直都算）就算碰到
        /// <summary>
        /// 星球房间的天花板按几级滞空的跳跃高度算（ARC-R168，用户 2026-12-13 00:14：“离球心不超过半径加9级滞空的高度作为房间的天花板”）：
        /// 离球心不超过“半径 + 这一级的跳跃高度”的东西都算这个房间的，人也最高升到这里。
        /// </summary>
        public int PlanetCeilingFlight = 9;
        public float RetrySec = 1f;             // 掉下去或被打倒之后，过这么久回到最近的检查点（ARC-R63：次数不限）
        public float PlateReach = 0.3f;         // 脚底离压力板的板面不超过这么高才算踩着
        public float SwitchRearmSec = 0.4f;     // 开关挨了一下之后，这么久之内再挨不算（同一下攻击只切换一次）
        public float CrateLostReturnSec = 5f;   // 掉到失败线以下的箱子这么久回到原处（钥匙的掉落与归位已作废，ARC-R134）
        public float CratePushSpeed = 2.5f;     // 推着箱子走的速度（米/秒；比人走得慢）
        public float CrateLiftStep = 0.6f;      // 箱子一个 tick 最多被底下升上来的东西顶高这么多
        public int Cars;                        // 这张关卡有几辆车（由关卡蓝图定）
        public float CarTopHeight = 1.0f;       // 占位：车顶离它停的地面多高——从上面落到车顶上就坐进去（ARC-R95“跳到载具头上就坐进去”）
        public float CarEnterBand = 0.3f;       // 占位：脚落在车顶以下这么多以内都算落在车顶上（下落一步最多走这么远）
        public float CarBesideReach = 1.5f;     // 占位：离车身（车的半径）不超过这么远起跳就算要开车（ARC-R241“人在车旁跳起就默认要驾驶，不管车多高”）
        public float CarCrushDamage = 60f;      // 占位：碾压——开着车碰到敌人，每隔 CarCrushSec 扣它这么多（ARC-R95“碾压能力”）
        public float CarCrushSec = 0.5f;
        public float CarCrushReach = 0.6f;      // 占位：车身之外这么远以内的敌人算被碾到
        public float CarReenterSec = 1f;        // 占位：下车之后这么久之内不会又坐回去
        public float MagnetReach = 0.8f;        // 占位：身体离磁性表面这么近（再加半个身体）就被吸住（ARC-R94）
        public float MagnetLetGoSpeed = 1f;     // 占位：离开磁性表面的速度超过这么多，就不再被它吸回去
        public float MagnetSwitchHoldSec = 3f;  // 占位：磁性开关在带近战武器的人离开之后还保持通这么久（ARC-R127“磁性开关用保持一会儿”）
        public float FloorViewHeadroom = 2f;    // 占位：俯视里只画当前这一层（ARC-R124）——底面比脚下的地面高出这么多的东西算上面一层，不画
        public float MagnetLaunchSpeed = 9f;    // 占位：从天花板、地板一类的磁性表面弹开时的纵向速度
        public float GuardPullFar = 14f;        // 占位：引力雷最多能把小怪、精英守卫拉到离岗位这么远（ARC-R118“小怪精英守卫被拉得最远”）
        public float GuardPullNear = 3f;        // 占位：首领守卫最多被拉到离岗位这么远（ARC-R118“首领守卫拉得近”）
        public float GuardReturnSpeedMul = 3f;  // 占位：守卫跑回岗位时的速度是平常的这么多倍（ARC-R119“快速跑回去”）
        public float GuardBuffer = 4f;          // 占位：缓冲距离——守卫被弄到离岗位“追踪距离 + 这么多”以内，自己走回去；再远就直接归位（ARC-R115）
        public float GuardLeash = 8f;           // 占位：守卫的追踪距离——只打离它的岗位这么近以内的目标，丢了目标走回岗位（ARC-R106）
        public int Guards;                      // 这张关卡有几个守卫（由关卡蓝图定；规则集按它留出敌人的位置）
        public float SwitchRadius = 2f;         // 离起点、到过的检查点这么近才能换装（ARC-R89“只在起点和检查点”）
        public float SwingCatch = 1.5f;         // 离摆荡点比绳长多出这么远以内按跳跃键就钩得上（占位）
        public float RailReach = 0.5f;          // 脚离滑轨不超过这么远就算踩上了（占位）
        public float WindAccel = 40f;           // 气流把人加速到它的速度有多快（米/秒²，占位）
        public const int CountdownSteps = 16;   // 倒计时压力板的状态分几档发给客户端（画剩下多少用）
        public int CrateBreakHits = 3;          // 箱子挨几下打破、回到原处（ARC-R77）
        public float CrateFallSpeed = 8f;       // 箱子没有托着时往下掉的速度（匀速，占位）
        public float BeamMaxLen = 80f;          // 能源光束最多照多远
        public int BeamMaxBounces = 16;         // 一束最多反射几次
        public float KeyUseReach = 1.2f;        // 带着钥匙的人离门这么近，门就开
        public float HazardReach = 0.1f;        // 身体离周期障碍这么近就算碰到
    }

    public sealed partial class MatchRuleSet
    {
        public string Name = "unnamed";
        public int Seed = 1;
        public int TickHz = 30;                    // P0-PLAN：30Hz 权威 tick
        public float ArenaSize = 200f;             // 占位
        public float WallDensity = 0.004f;         // 占位：每格生成墙段的概率
        /// <summary>对局结束后过多久服务器自动再开一局（主动 PvE、战术小队各有自己的数值；其余玩法不自动开）。</summary>
        public float RematchAfterSec { get { return Pve.Active ? Pve.RematchAfterSec : Squad.Active ? Squad.RematchAfterSec : 0f; } }
        public float SpawnWallClearance = 10f;     // 占位：随机墙段离各阵营出生点至少这么远（米）
        public FactionSetup[] Factions = new FactionSetup[0];
        /// <summary>阵营关系表（TDD-05 A1）。为空时默认“不同阵营即敌对”。野怪阵营编号 = Factions.Length。</summary>
        public bool[,] Hostile;
        public int Monsters;
        public int MonsterUnit = UnitMonster;
        /// <summary>不走“入场时选单位”的规则集里，各席位开局时的单位：按席位次序循环使用（占位：一半步枪一半剑）。</summary>
        public int[] InitialPlayerUnits = { UnitRifle, UnitSword };
        public bool PlayersRespawn = true;
        public float RespawnSec = 5f;              // 占位
        /// <summary>仅用于压测：被摧毁的机器人和怪物在若干秒后重新上场，使场上数量长期维持在峰值。0 为关闭。不是游戏规则。</summary>
        public float StressReviveSec = 0f;
        public float StressReviveSpread = 8f;      // 同上，仅用于压测：机器人重新上场时散布在出生点周围的范围（米）
        // ---- 出生位置（数值均为占位）----
        public float SpawnSpread = 5f;             // 没有安全区时，出生在阵营出生点周围这么大的范围内（米）
        public float SpawnClearRadius = 0.7f;      // 出生点、运兵舱落点周围至少这么大的空地（米）
        public float SpawnEdgeMargin = 1.5f;       // 出生点离场地边缘至少这么远（米）
        public float MonsterSpawnSpread = 0.4f;    // 怪物开局散布在场地中心周围，范围是场地边长的这个比例
        public float SafeSpawnMargin = 0.8f;       // 在安全区内出生时离安全区边缘至少这么远（米）
        public float SafeSpawnRadiusFraction = 0.7f; // 圆形安全区：出生点取在内圈这个比例的范围里
        public float SafeSpawnClearRadius = 0.6f;  // 安全区内的出生点周围至少这么大的空地（米）
        // ---- 机器人与怪物的个体行为（数值均为占位）----
        public float UnitRetargetSec = 0.2f;       // 每隔这么久重新找一次目标
        public float RobotArriveDist = 1.5f;       // 移动指令：离目的地这么近就算到了（米）
        public float RobotJumpProbe = 0.5f;      // 机器人找落脚点时沿前进方向每隔这么远看一次（米）
        public int RobotRogLevel = 3;            // 机器人随机一个肉鸽维度有这么多级（GDD-06-R002.3）
        public float RobotRegenFraction = 0.02f; // 机器人的基础护盾恢复：每秒最大护盾的 2%，可以靠“护盾恢复”强化提高（GDD-06-R005.1）
        public float RobotRepairPerSec = 0.04f; // 主动维修每秒恢复最大护盾的 4%（GDD-06“主动维修每秒恢复4%，期间不可移动或攻击，仍可被攻击”）
        public float RobotFollowDist = 3f;         // 跟随指令：离跟随对象超过这么远才动（米）
        public float PatrolTurnDist = 2f;          // 巡逻指令：离端点这么近就折返（米）
        public float MeleeCapFraction = 0.45f;     // GDD-01-R009.1
        public float RangedCapFraction = 0.375f;   // GDD-01-R009.2
        public float DodgeCooldownSec = 6f;        // GDD-01-R005.1
        public float DodgeInvulnSec = 0.3f;        // GDD-01-R005.2
        public float DodgeGlideSec = 0.2f;         // 主动闪避结束后，速度在这段时间里从闪避速度平滑降回走路速度，不再骤停（CMB-28；占位）
        public float DodgeSpeed = 14f;             // 占位
        public PodRules Pods = new PodRules();
        public List<ZoneVolume> Zones = new List<ZoneVolume>();
        public int VisibilityEveryTicks = 3;       // 占位：视野 10Hz 更新
        public int SnapshotEveryTicks = 1;         // 占位：每 tick 发快照
        // ---- 快照里写谁（唯一的规则在 Proto.WriteSnapshot；数值占位）----
        public float SnapshotNearRange = 30f;      // “近处”的范围（米）：离观看者不超过这么远。比射程最远的武器（22 米）多出一截
        public int SnapshotNearEvery = 2;          // 近处的机器人、怪物每这么多次快照写一次（30Hz 下是每秒 15 次；客户端的显示本来就延后两个快照做插值，看不出差别）
        public int SnapshotFarEvery = 6;           // 更远的每这么多次快照写一次（每秒 5 次）
        public string WinEvaluator = "none";       // TDD-05 A3
        // ---- 八角笼（V0.25.4–V0.25.6） ----
        public bool Octagon;                       // 场地为八边形
        public float ShellCirc, ShellWidth;        // 圆筒壳体：内壁一圈的长度与轴向宽度；0 为不是圆筒
        public float SphereRadius;                 // 球面场地的半径：壳中斗（ARN-32）是内壁到中心的距离，迷你星球是星球的半径；0 为不是球面
        public bool SphereOuter;                   // 迷你星球：站在球的外面
        /// <summary>
        /// 这一局的房间表（ARC-R155）。服务器与客户端都只从这里拿，交给 Terrain.SetRooms。
        /// 内部关卡：按关卡蓝图里的房间（0 号是房间外面，星球、壳的房间各是一个球面；摊开的正方形边长取关卡边长 ArenaSize）；
        /// 别的玩法只有 0 号：有 SphereRadius 是球面，有 ShellCirc 是圆筒，否则是平的。
        /// </summary>
        public RoomTable MakeRooms()
        {
            if (SolidLevel != null && !SolidLevels.HandWritten(SolidLevel)) return RoomTable.ForLevel(SolidLevels.Blueprint(SolidLevel).Rooms, ArenaSize);
            if (SphereRadius > 0f) return RoomTable.Single(new ArenaShape(SphereRadius, ArenaSize, SphereOuter));
            return RoomTable.Single(ShellCirc > 0f ? new ArenaShape(ShellCirc, ShellWidth) : ArenaShape.Flat);
        }
        public bool DynamicJoin;                   // 席位初始为空，玩家随时加入和退出（ARE-02）
        public float SafeInvulnSec = 0f;           // 入场或复活后在安全区内的无敌时限（ARE-18）；0 为无
        public float RoundSec = 0f;                // 回合长度（ARE-06）；0 为不分回合
        public int RoundsPerTerrain = 0;           // 每多少个回合轮换地形（MAP-04）；0 为不轮换
        public string[] TerrainTemplates;          // 地形模板（MAP-02）；为空时用随机墙段
        // ---- 产区地图（WLD-74 起）：地形由（地貌、边长 ArenaSize、种子）生成，服务器与客户端各自生成同一张 ----
        public bool LandformTerrain;               // 地形来自地貌生成（Terrain.LoadLandform），不用模板与随机墙段
        public Landform Landform;                  // 哪种地貌（因局而变：MatchParams）
        public int TerrainSeed;                    // 地图种子（因局而变：MatchParams）
        public LandformRules Land = new LandformRules(); // 地貌的形状数值（全部占位）
        // ---- 在有高度、有水的地面上移动（数值均为占位；平地上不起作用）----
        public float MaxWalkSlope = 1.11f;         // 走得上去的最大坡度（高差 ÷ 水平距离，按最陡的方向量）：约 48 度（P1g 原型的取值）。更陡的是崖壁，斜着走也上不去
        public float ShallowWaterDepth = 0.15f;    // 脚底在水面以下超过这么多算涉水（WLD-87）
        public float ShallowWaterSpeedFactor = 0.5f; // 涉水时的移速倍率
        /// <summary>这张场地上的方块体关卡的名字（SolidLevels）；null 为没有。</summary>
        public string SolidLevel;
        public float SolidSlideSpeed = 4f;         // 占位：在站不住的方块体表面上滑下去的速度，米/秒（ARC-R17 的占位原先写的是按重力分量加速；加速度要在运动状态里多存一个量，先用匀速）
        public float DeepWaterDepth = 0.8f;        // 水深超过这么多，地面单位过不去（WLD-87）
        public float EdgeBuffer = 0f;              // 场地边缘的缓冲带宽度（米，PVE-53）：玩家不能主动往里走得更深（被卷进去的可以走出来）；机器人、怪物不受限。0 为没有
        // ---- 地面单位绕路（寻路格与寻路场；数值均为占位）----
        public float NavCellSize = 1f;             // 寻路格的边长（米）。平地上是 1 米，就是占用网格；768 米的产区用 2 米
        public float NavSlopeMargin = 0.9f;        // 寻路时把坡度上限打这个折扣：留一点余量，免得把单位带到差一点走不上去的坡上
        public float NavRefreshSec = 0.5f;         // 目标在移动时，朝它的寻路场最多用这么久就重算
        public float WalkBodyHalfWidth = 0.5f;     // 判断“能不能走直线”时身体按这么宽算（玩家、机器人的半径约 0.45）：直线要连同两侧这么宽都走得通
        public float NavGoalReuseDist = 6f;        // 目标离某张寻路场的终点不超过这么远，就共用那一张（成百个单位追同一个目标只算一张）
        public bool RemoveOnConsecutiveGolden;     // 连续两回合金边者被移出（ARE-21、ARE-29）
        // ---- 命中判定（PVE-30、PVE-32）：所有规则集走同一条路径，就是八角笼的那一条；下面的默认值就是八角笼的数值 ----
        /// <summary>
        /// 延迟补偿上限（毫秒）：判定玩家的出手时，把目标（玩家、机器人、怪物都一样，PVE-35）回退到出手者当时看到的位置，最多回退这么久。
        /// 0 表示不回退，按上一个 tick 结束时的位置判定。占位，待 P0c 测试后由用户决定。
        /// </summary>
        public float LagCompMaxMs = 350f;
        /// <summary>
        /// 弹性命中（NET-02，用户裁决 2026-12-07）：出手那一刻按出手者看到的画面判定是否瞄中；瞄中则弹道锁定目标并追到它身上，
        /// 目标之后跑开也算命中。闪避优先于命中；弹道到达前被掩体挡住则不算。回退量受 LagCompMaxMs 限制。
        /// 它是为补偿延迟而设的，是唯一的命中路径，没有开关（用户裁决 2026-12-09）。下面两个数是它的容许范围。
        /// </summary>
        public float ElasticPad = 0.6f;            // 占位：瞄准判定在目标半径之外放宽的距离（米）
        public float ElasticAngle = 0.06f;         // 占位：再按距离放宽，每米多放宽这么多米（约 3.4 度）。远处的目标更难点准
        public float AutoAimBehindSlack = 0.5f;    // 俯仰交给服务器时，正上方或正下方的目标水平距离接近 0：允许目标在身后这么远以内（米）
        public float LockedShotLifeMul = 2f;       // 锁定的弹道最多飞“射程 ÷ 弹速”的这么多倍时间，追不上就作废
        public float LockedShotGraceSec = 2f / 30f;// 再加上这点余量
        public float ProjectileHitPad = 0.15f;     // 弹道擦过身体多近算打中：身体半径之外、脚底以下与头顶以上各再放宽这么多（米）
        public float RewindTeleportDist = 5f;      // 延迟补偿：相邻两个 tick 之间位置差超过这么多视为瞬移（复活、换地形），不在两者之间插值
        public float InterpTeleportDist = 10f;     // 客户端显示别人时同理：相邻两个快照之间差这么多就不插值
        public float MeleePointBlank = 0.6f;       // 贴到这么近，再窄的劈砍也算在正面（占位）
        public float MeleeArcCos = 0.5f;           // 近战正面扇形的半角余弦：左右各 60 度
        public float BlastLosLift = 0.2f;          // 爆炸判断“有没有被掩体挡住”时，把爆心抬高这么多（米），贴地爆炸不至于被地面上的小起伏挡掉
        public float ArcCeilingMargin = 3f;        // 榴弹可以高出玩家天花板这么多（米）：75 度高抛的最高点约 8.4 米（CMB-24 之后）；占位
        // ---- 输入队列与硬直提前量（NET-01；数值均为占位）----
        public int InputCatchupAbove = 2;          // 一名玩家积压的输入超过这么多条：每 tick 处理 2 条追上去
        public int InputCatchupFastAbove = 10;     // 超过这么多条：每 tick 处理 3 条
        public float StaggerLeadMinSec = 4f / 30f; // 硬直从目标稍后的输入开始：提前量的下限
        public float StaggerLeadMaxSec = 16f / 30f;// 提前量的上限
        public float StaggerLeadViewLagMul = 2f;   // 提前量 = 目标画面延迟的这么多倍（一来一回）
        public float StaggerLeadMarginSec = 2f / 30f; // 再加上这点余量

        /// <summary>瞄准线离目标多近算瞄中。服务器与客户端共用。</summary>
        // ---- 高度、跳跃、滞空（P1a；ARN-06、ARN-11 至 ARN-21；数值均为占位） ----
        public float Gravity = 24f;          // 米/秒²
        public float JumpHeight = 1.2f;      // 0 级飞行时的跳跃高度
        public const int MaxFlight = 10;     // 飞行等级沿用装备词条的分级，满级 10（ARN-22）
        // 场地天花板：脚底能到的最高处（ARN-17、ARN-23）。占位取法：3 级滞空的近战跳到最高点再朝上突进，刚好够得着天花板处的人，2 级够不着：
        // 3 级跳跃高度 1.2/0.7 = 1.71，加突进 2.5（ARN-28），加近战垂直范围 1.5，留 0.1 余量。实际数值试玩后定
        public const float OctagonCeiling = 5.61f;
        public float Ceiling = OctagonCeiling;
        public float FlySpeed = 4f;          // 飞行的上升速度
        public float DiveSpeed = 10f;        // 飞行的下降（俯冲）速度（ARN-12、ARN-20）
        public float DiveAccel = 30f;        // 下落中朝地面加速
        /// <summary>满级（10 级）才能保持飞行；之前都只是滞空，即受重力影响越来越小（ARN-25）。</summary>
        public bool CanFly(int flight) { return flight >= MaxFlight; }
        /// <summary>坠落高度超过自己的跳跃高度才受伤；满级没有坠落伤害（ARN-26）。</summary>
        public float FallSafeHeight(int flight) { return flight >= MaxFlight ? float.MaxValue : JumpHeight / GravityScale(flight) + FallSafeMargin; }
        public float FallSafeMargin = 0.05f; // 比自己的跳跃高度多出这么多以内不算坠落（米）
        public float FallDamagePerM = 10f;
        public float ChuteFallSpeed = 3f;    // 占位：降落伞下落最快多快（米/秒，ARC-R245）
        public float ChuteFromHeight = 2f;   // 占位：下车时离地超过这么高才开伞
        public float RobotLeashDist = 45f;       // 移动指令下的机器人只打离指令地点这么近以内的目标（占位）
        public float NpcWindupReachSlack = 0.3f; // 机器人、怪物的近战前摇走完时，目标在“射程 + 这么多米”以内才算打中（占位）
        public float MeleeVertical = 1.5f;   // 近战在垂直方向够得着的范围
        public float SightHeight = 0.8f;     // 枪口、视线、被瞄准的那一点离脚底的高度：低于 1 米的掩体，所以掩体挡得住地面上的人
        public float HeadshotMul = 1.5f;     // 爆头倍率（EQP-48：用户 2026-12-10“增加爆头的设定，爆头倍率1.5倍”）
        public float HeadFromFrac = 0.78f;   // 身高的这个比例以上算头（占位）
        public float HeadAbove = 0.15f;      // 头顶以上这么多以内仍算打在头上（占位）
        // ---- 机器人、怪物的远程会打偏（PVE-119：用户 2026-12-10“给所有怪物和机器人增加miss率，飞行状态下miss率更高”）----
        public float NpcMissChance = 0.2f;        // 站在地上出手，这一发打偏的概率（占位）
        public float NpcMissChanceFlying = 0.4f;  // 飞行中出手（占位）
        public float NpcMissBy = 1.2f;            // 打偏的那一发从目标身边这么远处擦过（米，另加目标的半径；占位）
        public float BodyHeight = 1.8f;      // 身高，唯一的定义：地形（头顶能不能过）与弹道的纵向命中范围（脚底到脚底加身高）都用它
        public float LungeHangSec = 0.5f;    // 空中突进命中后的滞留时间（ARN-19）
        /// <summary>飞行等级越高越不受重力影响（ARN-16）：0 级正常，10 级完全失重。</summary>
        public float GravityScale(int flight) { return flight >= MaxFlight ? 0f : 1f - flight / (float)MaxFlight; }
        /// <summary>这一级滞空从平地起跳能跳多高（满级能一直飞，没有“跳多高”，不能问）。</summary>
        public float JumpHeightAt(int flight)
        {
            if (flight >= MaxFlight) throw new ArgumentOutOfRangeException("flight", "level " + flight + " flies; it has no jump height");
            return JumpHeight / GravityScale(flight);
        }
        /// <summary>起跳的竖直速度：玩家的跳跃与机器人的跳跃（PVE-132）用同一个数。</summary>
        public float JumpSpeed { get { return (float)Math.Sqrt(2f * Gravity * JumpHeight); } }
        /// <summary>
        /// 从平地起跳、落回同样高度要多久：2 × 起跳速度 ÷（重力 × 该滞空等级的重力系数）。滞空等级越高在空中越久，同样的移速就跳得越远。
        /// 满级（10 级）重力系数是 0，玩家靠它保持飞行；机器人没有飞行的操作，满级按 RobotMaxFlightScale 这个很小的系数算一次很长的跳跃（占位）。
        /// </summary>
        public float JumpAirSec(int flight) { return 2f * JumpSpeed / (Gravity * Math.Max(RobotMaxFlightScale, GravityScale(flight))); }
        public float RobotMaxFlightScale = 0.05f;

        // ---- 单位与武器的编号：唯一的定义处。数值表（DefaultUnits、DefaultWeapons）按这些名字填，别处一律用名字，不写数字 ----
        public const int WeaponSword = 0, WeaponRifle = 1, WeaponClaw = 2, WeaponBolter = 3, WeaponLaser = 4, WeaponGrenade = 5, WeaponHammer = 6,
                         WeaponNativeClaw = 7, WeaponNativeDart = 8, WeaponNativeSling = 9, WeaponEliteMaul = 10, WeaponBossFist = 11, WeaponNone = 12, WeaponEnvironment = 13, WeaponTriMine = 14, WeaponMarkShot = 15, WeaponTrapShooter = 16, WeaponTrapSpikes = 17, WeaponTrapBar = 18, WeaponVehicleCannon = 19, WeaponVehicleLaser = 20, WeaponVehicleSaw = 21, WeaponVehicleStomp = 22, WeaponCount = 23;   // 原来 14 号是外墙上占位的炮台 fort-turret：ARC-R298 换成堡垒上的攻击组件，删掉了
        public const int UnitRifle = 0, UnitSword = 1, UnitMonster = 2, UnitRobotMelee = 3, UnitRobotRanged = 4, UnitLaser = 5, UnitGrenade = 6, UnitHammer = 7,
                         UnitNativeGrunt = 8, UnitNativeFlyer = 9, UnitNativeShooter = 10, UnitNativeElite = 11, UnitNativeBoss = 12, UnitAnimalLow = 13, UnitAnimalHigh = 14, UnitFortBuilding = 15, UnitShip = 16, UnitCar = 17, UnitCount = 18;
        /// <summary>玩家入场时可选的单位：步枪、剑、激光枪、榴弹炮、双手锤（CMB-08：目前只在入场时选）。陪练机器人也按这个次序轮换。</summary>
        public static readonly int[] PlayerUnits = { UnitRifle, UnitSword, UnitLaser, UnitGrenade, UnitHammer };
        public static bool IsPlayerUnit(int u) { return Array.IndexOf(PlayerUnits, u) >= 0; }

        // ---- 硬直（GDD-01-R007：目标统一记录硬直，4 次衰减后免疫 5 秒；GDD-01-R005.3：硬直期间不能主动闪避）----
        // 衰减比例与“未满 4 次的清零条件”在规则库里是待测项，下面三个数都是占位，不是已确认的数值
        public float[] StaggerDecay = { 1f, 0.7f, 0.45f, 0.25f }; // 第 1 到第 4 次硬直的时长比例
        public float StaggerImmuneSec = 5f;
        // ---- 势能与终结技（GDD-02-R002；倍率与保留时间是占位）----
        /// <summary>去掉前摇与连发减速：只给不关心出手节奏的测试用，让它们继续按“按下即出手”验证别的机制。</summary>
        public MatchRuleSet WithoutWindup()
        {
            for (int i = 0; i < Weapons.Length; i++) { Weapons[i].WindupSec = 0f; Weapons[i].HeavyWindupSec = 0f; Weapons[i].BurstMoveFactor = -1f; }
            ChainDodgeIgnoresCooldown = false; DodgeGlideSec = 0f;
            return this;
        }

        public bool ChainDodgeIgnoresCooldown = true; // 连段里的闪避（重击之后接闪避）不受冷却限制（CMB-21）
        public int MomentumMax = 3;
        public float MomentumHoldSec = 7f;      // 这么久没有做出闪避、轻击、重击中的任何一个，势能清零（略长于闪避冷却）
        public float FinisherMulPerLayer = 0.5f;// 终结技伤害 = 原伤害 ×（1 + 0.5 × 势能层数）
        public float StaggerResetSec = 8f;                        // 这么久没有再被硬直，次数清零

        public float ElasticTolerance(float targetRadius, float distance) { return targetRadius + ElasticPad + distance * ElasticAngle; }
        public int KillTarget = 0;
        public WeaponDef[] Weapons;
        public UnitDef[] Units;

        public int WildFaction { get { return Factions.Length; } }
        /// <summary>中立阵营（能源动物）：与谁都不敌对。只有开了 PvE 对局的规则集里有成员。</summary>
        public int NeutralFaction { get { return Factions.Length + 1; } }
        public int FactionCount { get { return Factions.Length + (Pve.Active ? 2 : 1); } }
        /// <summary>主动 PvE 对局的全部数值（PveRules.cs）。Active 为假的规则集里它不起任何作用。</summary>
        public PveRules Pve = new PveRules();
        public InnerRules Inner = new InnerRules();
        /// <summary>能不能从外面闯进堡垒建筑的内部世界（ARC-R203、R210、R212）。默认不能。</summary>
        public InfiltrationRules Infiltration = new InfiltrationRules();
        /// <summary>这一局有没有堡垒：PvE 对局，或者能从外面闯进内部世界（产区闲逛、渗透测试）。放堡垒、快照里写门的开关都按这一条。</summary>
        public bool HasFortress { get { return Pve.Active || Infiltration.Mode != InfiltrationMode.None; } }
        /// <summary>载具搭建的占位数值（ARC-R227）。</summary>
        public VehicleRules Vehicles = new VehicleRules();
        /// <summary>载具试验场（ARC-R229、R230）：停着哪些载具、停在哪。默认没有。</summary>
        public YardRules Yard = new YardRules();
        /// <summary>材料的名字（占位）：部位破坏、断裂时掉落的东西，事件里用序号指它。</summary>
        public string[] Materials = { "native-crest", "native-shell", "native-claw", "native-greave", "native-tail-scale", "native-tail", "native-hide", "native-core" };
        /// <summary>各种素材的稀有程度（0 到 3，地上的光柱按它分颜色，PVE-128“素材也要根据稀有程度发出不同的光柱”；占位）：小怪的皮 0，核心 1，首领的部位 2，斩下的尾巴 3。</summary>
        public byte[] MaterialRarity = { 2, 2, 2, 2, 2, 3, 0, 1 };
        public const int MatCrest = 0, MatShell = 1, MatClaw = 2, MatGreave = 3, MatTailScale = 4, MatTail = 5,
                         MatHide = 6,  // 普通素材：小怪按概率掉（占位，PVE-75）
                         MatCore = 7;  // 稀有素材：小怪小概率掉、精英必掉（占位，PVE-75；GDD-06-R004.1）
        /// <summary>局内成长：肉鸽、副武器、素材（GrowthRules.cs）。Enabled 为假的规则集里它不起任何作用。</summary>
        public GrowthRules Growth = new GrowthRules();
        public SquadRules Squad = new SquadRules();
        public CrossRules Cross = new CrossRules();
        /// <summary>装备属性（EquipRules.cs）：六种属性每级的效果，所有规则集共用（GDD-05-R001.3：PvE 与 PvP 装备通用）。</summary>
        public EquipRules Equip = new EquipRules();

        public bool IsHostile(int a, int b)
        {
            if (Pve.Active && (a == NeutralFaction || b == NeutralFaction)) return false;
            if (Hostile != null) return Hostile[a, b];
            return a != b;
        }

        // ---------- 占位数值表 ----------
        /// <summary>武器的名字对应的编号（关卡蓝图里写名字）；没有这个名字返回 -1。</summary>
        public static int WeaponNamed(string name)
        {
            var w = DefaultWeapons();
            for (int k = 0; k < w.Length; k++) if (w[k] != null && w[k].Name == name) return k;
            return -1;
        }

        public static WeaponDef[] DefaultWeapons()
        {
            var w = new WeaponDef[WeaponCount];
            w[WeaponSword] = new WeaponDef { Name = "sword",  Class = DamageClass.Melee,  LightArcDeg = 60f /* 轻击是横扫 */, HeavyArcDeg = 20f /* 重击是劈砍：窄（占位） */, Damage = 40f, HeavyDamage = 90f, HeavyCooldownSec = 1.1f, Range = 2.4f, CooldownSec = 0.45f, ProjectileSpeed = 0f,
                                // 连续挥砍时每 0.45 秒前冲 2.5 米、期间不能另外走动：约 5.6 米/秒，快过开火中的枪手，慢过转身就跑的枪手
                                FireStallSec = 0.30f, HeavyStallSec = 0.25f, FireMoveFactor = 0f, LungeMax = 2.5f, LungeCooldownSec = 0f, DodgeDistanceMul = 1.6f, Momentum = true, FinisherDodgeCdSec = 0.5f,
                                WindupSec = 0.12f, HeavyWindupSec = 0.25f, Severs = true };
            w[WeaponRifle] = new WeaponDef { Name = "rifle",  Class = DamageClass.Ranged, Damage = 14f, HeavyDamage = 45f, HeavyCooldownSec = 0.9f, HeatMax = 5, OverheatMultiplier = 1.5f /* EQP-47：用户 2026-12-10“降低重击倍率为1.5”；原为 2 */, DodgeBuffSec = 5f, DodgeBuffMul = 1.5f /* GDD-02-R005.2 的 5 秒；倍率 EQP-47“闪避倍率1.5”，原为 2 */, Range = 16f /* 攻击范围，占位（CMB-07）：约为场地的三分之一 */, CooldownSec = 0.25f, ProjectileSpeed = 60f,
                                // 可以持续扫射；开火期间移速减半；15 发打空或重击之后换弹
                                FireStallSec = 0.35f, HeavyStallSec = 0.35f, FireMoveFactor = 0.5f, MagSize = 15, ReloadSec = 0.9f /* EQP-47：“缩短换弹时间，现在太卡手了”；原为 1.5，新值占位 */,
                                WindupSec = 0.15f, HeavyWindupSec = 0.3f, BurstSkipsWindup = true, BurstMoveFactor = 0.3f, Severs = true };
            w[WeaponClaw] = new WeaponDef { Name = "claw",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.0f, CooldownSec = 0.9f, ProjectileSpeed = 0f };
            w[WeaponBolter] = new WeaponDef { Name = "bolter", Class = DamageClass.Ranged, Damage = 12f, Range = 22f,  CooldownSec = 0.5f, ProjectileSpeed = 45f };
            // 激光枪：每 0.1 秒一次脉冲，起始约 30 点/秒，持续聚焦 3 秒升到 3 倍；持续输出时移速减半（CMB-02）；重击（横扫，GDD-02-R006.3）尚未实现
            w[WeaponLaser] = new WeaponDef { Name = "laser",  Class = DamageClass.Ranged, Damage = 3f, Range = 14f, CooldownSec = 0.1f, ProjectileSpeed = 0f, Hitscan = true, FocusSec = 3f, FocusMaxMul = 3f, FocusGraceSec = 0.5f, MicroTrackMul = 1.5f, SweepPrimeSec = 3f /* 占位：横扫之后要等 1.5 秒才能再出手，留够接上的时间 */,
                                FireStallSec = 0.2f, FireMoveFactor = 0.5f, WindupSec = 0.2f, HeavyWindupSec = 0.35f, BurstSkipsWindup = true, BurstMoveFactor = 0.35f,
                                // 重击为横扫：打到面前扇形里的所有敌人，造成硬直（GDD-02-R006.3）
                                HeavyDamage = 20f, HeavyCooldownSec = 1.5f, HeavyStallSec = 0.4f, StaggerSec = 0.6f, SweepRange = 8f, Severs = true };
            // 榴弹炮：仅有轻击（GDD-02-R007.1）；出手原地停顿（CMB-03）；初速 18 米/秒，最远约 14 米
            w[WeaponGrenade] = new WeaponDef { Name = "grenade", Class = DamageClass.Ranged, Damage = 50f, Range = 16.5f, CooldownSec = 1.2f, ProjectileSpeed = 19.72f /* 同样的仰角落点远五分之一（CMB-24）：初速 18 × √1.2 */, MobaArcDistance = 8.5f /* 实际落点约 7.9 米，与其他视角 75 度高抛的落点一致（CMB-29） */, ArcGravity = 24f, BlastRadius = 2.5f, HighArcBonus = 0.5f,
                                FireStallSec = 0.4f, FireMoveFactor = 0f, WindupSec = 0.25f, WindupMoveFactor = 0.3f, StaggerSec = 0.4f /* 爆炸带冲击：炸到的人硬直（CMB-16） */ };
            // 双手锤：轻击带突进（CMB-20，用户 2026-12-08）；重击长按蓄力，蓄力期间移速 75%，蓄满命中造成硬直（GDD-02-R004）
            w[WeaponHammer] = new WeaponDef { Name = "hammer", Class = DamageClass.Melee, Damage = 70f, HeavyDamage = 135f /* 近战单次伤害上限是护盾的 45%（GDD-01-R009.1），再高也无效 */, HeavyCooldownSec = 0.7f, Range = 3.2f, CooldownSec = 0.55f, ProjectileSpeed = 0f,
                                FireStallSec = 0.35f, HeavyStallSec = 0.4f, FireMoveFactor = 0f, ChargeMaxSec = 1.2f, SpinFromSec = 0.3f, SpinMinSec = 0.6f, SpinMaxSec = 1.5f, StaggerSec = 0.8f, DodgeDistanceMul = 1.3f, Momentum = true, WindupSec = 0.18f,
                                LungeMax = 2.5f, LungeCooldownSec = 0f /* 轻击带突进（CMB-20）；距离与剑相同，占位 */ };
            // ---- 土著的武器（PvE；数值是原型 P1k 给负责人看过的占位：小怪每秒 5、飞行每秒 4、投射每 2 秒 10、精英每秒 25、首领每秒 60）----
            w[WeaponNativeClaw]  = new WeaponDef { Name = "native-claw",  Class = DamageClass.Melee,  Damage = 20f /* PVE-70 */, Range = 1.8f, CooldownSec = 1f, WindupSec = 0.5f /* 前摇（占位，PVE-67）：走开就落空，硬直能打断 */ };
            w[WeaponNativeDart]  = new WeaponDef { Name = "native-dart",  Class = DamageClass.Ranged, Damage = 4f,  Range = 12f,  CooldownSec = 1f, ProjectileSpeed = 30f };
            w[WeaponNativeSling] = new WeaponDef { Name = "native-sling", Class = DamageClass.Ranged, Damage = 10f, Range = 14f,  CooldownSec = 2f, ProjectileSpeed = 30f };
            w[WeaponEliteMaul]   = new WeaponDef { Name = "elite-maul",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.6f, CooldownSec = 1f, WindupSec = 0.6f /* PVE-87：精英与首领同小怪一样有前摇；0.6 秒是占位 */ };
            w[WeaponBossFist]    = new WeaponDef { Name = "boss-fist",    Class = DamageClass.Melee,  Damage = 60f, Range = 5f,   CooldownSec = 1f, WindupSec = 0.8f /* 占位 */ };
            w[WeaponNone]        = new WeaponDef { Name = "none",         Class = DamageClass.Fixed };   // 不出手的单位（建筑、能源动物）
            // 环境造成的伤害（沙虫、飓风拆墙、破顶的落石、首领撤退时的外墙损伤）：数额由事件给，不受单次伤害上限限制
            // 三角雷（GDD-03-R004）：落地后过一小段引信爆炸。基础形态固定造成目标最大护盾 33% 的伤害（GDD-01-R009.3：是 33%，不是 1/3）；爆炸半径是占位
            // 内部世界的射击装置开的武器（ARC-R174、R175、R177）：攻击范围以内有玩家才开火，一发沿地面飞到攻击范围为止；几秒一发是冷却。全部占位
            w[WeaponTrapShooter] = new WeaponDef { Name = "trap-shooter", Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap /* 同原来的“环境”伤害 */, Damage = 40f, Range = 15f, CooldownSec = 3f, ProjectileSpeed = 12f };
            // 尖刺、会动的横杆（ARC-R180、R181）：碰上的那一下就扣，一直碰着每隔冷却再扣一下。全部占位
            w[WeaponTrapSpikes]  = new WeaponDef { Name = "trap-spikes", Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap, Damage = 60f, CooldownSec = 1f };
            w[WeaponTrapBar]     = new WeaponDef { Name = "trap-bar",    Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap, Damage = 60f, CooldownSec = 1f };
            // 载具的攻击组件（ARC-R264、R269、R271）：各自瞄准、轮流开火；冷却就是装弹或冷却的时间。伤害不高（用户 2026-12-13 20:31“伤害不用很高，让用户体验到边开边打就可以了”）。全部占位
            w[WeaponVehicleCannon] = new WeaponDef { Name = "vehicle-cannon", Class = DamageClass.Ranged, Damage = 8f, Range = 18f, CooldownSec = 2f, ProjectileSpeed = 22f };
            w[WeaponVehicleLaser]  = new WeaponDef { Name = "vehicle-laser",  Class = DamageClass.Ranged, Damage = 5f, Range = 15f, CooldownSec = 1.5f };   // 出手即中（画面上是一道光）
            w[WeaponVehicleSaw]    = new WeaponDef { Name = "vehicle-saw",    Class = DamageClass.Melee,  Damage = 6f, CooldownSec = 0.5f };                 // 碰着就扣，一直碰着每隔冷却再扣
            w[WeaponVehicleStomp]  = new WeaponDef { Name = "vehicle-stomp",  Class = DamageClass.Fixed };   // 火箭跳落下来砸人（ARC-R283）：伤害按载具大小，VehicleRules.StompDamage
            w[WeaponMarkShot]    = new WeaponDef { Name = "mark-shot", Class = DamageClass.Ranged, Range = 30f, ProjectileSpeed = 40f, Tracer = true }; // 永久标靶的派生弹道（肉鸽远程追踪 6 级）：伤害是目标最大护盾的 1%（SixRules.MarkDamage）；射程、弹速占位
            w[WeaponTriMine]     = new WeaponDef { Name = "tri-mine",     Class = DamageClass.Fixed, MaxShieldFraction = 0.33f, HeavyShieldFraction = 0.10f, StructureShieldFraction = 0.03f, BlastRadius = 5f };
            w[WeaponEnvironment] = new WeaponDef { Name = "environment",  Class = DamageClass.Fixed, Flags = DamageFlags.BypassSingleHitCap };
            return w;
        }

        public static UnitDef[] DefaultUnits()
        {
            var u = new UnitDef[UnitCount];
            u[UnitRifle]       = new UnitDef { Name = "player-rifle", MaxShield = 300f, Speed = 6f,   Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponRifle };
            u[UnitSword]       = new UnitDef { Name = "player-sword", MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponSword };
            u[UnitMonster]     = new UnitDef { Name = "monster",      MaxShield = 160f, RegenPerSec = 2f, Speed = 4.5f, Radius = 0.6f,  SightRange = 25f, AggroRange = 20f, Weapon = WeaponClaw };
            u[UnitRobotMelee]  = new UnitDef { Name = "robot-melee",  MaxShield = 220f, RegenPerSec = 3f, Speed = 5f,   Radius = 0.55f, SightRange = 30f, AggroRange = 25f, Weapon = WeaponClaw };
            u[UnitRobotRanged] = new UnitDef { Name = "robot-ranged", MaxShield = 180f, RegenPerSec = 3f, Speed = 4.8f, Radius = 0.55f, SightRange = 30f, AggroRange = 28f, Weapon = WeaponBolter };
            u[UnitLaser]       = new UnitDef { Name = "player-laser",   MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponLaser };
            u[UnitGrenade]     = new UnitDef { Name = "player-grenade", MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponGrenade };
            u[UnitHammer]      = new UnitDef { Name = "player-hammer",  MaxShield = 300f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponHammer };
            // ---- 土著（PvE；血量与移速是原型 P1k 的占位：小怪 60、飞行 40、投射 45、精英 1500、首领 15000）。文明等级不改这张表（PVE-10）----
            u[UnitNativeGrunt]   = new UnitDef { Name = "native-grunt",   MaxShield = 60f,    Speed = 4.5f, Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeClaw };
            u[UnitNativeFlyer]   = new UnitDef { Name = "native-flyer",   MaxShield = 40f,    Speed = 6f,   Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeDart, FlyHeight = 10f };
            u[UnitNativeShooter] = new UnitDef { Name = "native-shooter", MaxShield = 45f,    Speed = 4.5f, Radius = 0.6f, SightRange = 25f, AggroRange = 20f, Weapon = WeaponNativeSling };
            u[UnitNativeElite]   = new UnitDef { Name = "native-elite",   MaxShield = 1100f /* PVE-90：用户 2026-12-09 22:53“精英血量 1100写进默认值吧”；原为 1500 */,  Speed = 4f,   Radius = 1.3f, SightRange = 30f, AggroRange = 20f, Weapon = WeaponEliteMaul, HuntsPlayers = true, Heavy = true };
            u[UnitNativeBoss]    = new UnitDef { Name = "native-chief",   MaxShield = 15000f, Speed = 3f,   Radius = 3.2f, SightRange = 40f, AggroRange = 20f, Weapon = WeaponBossFist, Immovable = true, Heavy = true, Height = 9f, Parts = ChiefParts() };
            // 能源动物（SPC-18 至 21）：低级每秒 5 米，走路追得上；高级每秒 9 米，要靠飞行、闪避或移速加成
            u[UnitAnimalLow]     = new UnitDef { Name = "energy-animal",      MaxShield = 100f, Speed = 5f, Radius = 0.6f, SightRange = 25f, Weapon = WeaponNone, Brain = UnitBrain.Animal };
            u[UnitAnimalHigh]    = new UnitDef { Name = "energy-animal-high", MaxShield = 100f, Speed = 9f, Radius = 0.7f, SightRange = 25f, Weapon = WeaponNone, Brain = UnitBrain.Animal };
            // 堡垒的一个象限（PVE-07、08）：2000 耐久，按“20 只小怪（每秒 5）围攻 20 秒”算出；不恢复
            u[UnitFortBuilding]        = new UnitDef { Name = "fortress-building", MaxShield = 16000f /* 由 ApplyFortHealth 按 Pve.FortHealth ÷ 建筑数 改写（ARC-R44）；这里只是没有 PvE 的规则集里的默认值 */, Radius = 1f, Weapon = WeaponNone };
            u[UnitShip]          = new UnitDef { Name = "transport-ship", MaxShield = 30000f /* 占位（SQD-03）：归档没有给运输船的耐久；30000 是自动对局里两边胜率持平、平均 12 分钟一局的值（docs/reports/2026-12-11-02-squad-balance.md） */, Radius = 2.5f, Weapon = WeaponNone, Immovable = true, Brain = UnitBrain.Inert, Structure = true };
            // 内部世界的占位小车（ARC-R99，用户 2026-12-12：“内部世界载具先做一个占位吧……只需要一个能驾驶的小车就可以进行一些验证了”）。数值全是占位。
            // 停着的时候是场上的一个单位（不动、不出手）；玩家坐进去之后，玩家自己就用这个单位（它的护盾就是车的血量）
            u[UnitCar]           = new UnitDef { Name = "inner-car", MaxShield = 400f, Speed = 7f, Radius = 0.9f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponBolter, Brain = UnitBrain.Inert, Height = 1.2f, Drivable = true };
            return u;
        }

        // ---- 首领的部位（PVE-21、22、26；全部占位）----
        public const float PartBreakFraction = 0.06f;  // 破坏：累计伤害达到总血量的 6%（PVE-20 的换算）
        public const float PartSeverFraction = 0.09f;  // 断裂：破坏之后再累计总血量 9% 的可断裂伤害
        public const float PartSeverLength = 1f / 3f;  // 断裂只断掉约三分之一（PVE-44）
        public const int PartHead = 0, PartChest = 1, PartHandL = 2, PartHandR = 3, PartFootL = 4, PartFootR = 5, PartTail = 6;

        /// <summary>
        /// 巨大化的土著首领（PVE-23），约 9 米高：头、胸壳、双手、双脚只可破坏（手脚是护甲损坏，PVE-26）；尾巴可破坏、可断裂（造型有尾巴，PVE-22）。
        /// 破坏、断裂之后的变化（占位）：头被破坏当场硬直 3 秒；胸壳没有单独的效果（原来的“露出弱点 1.5 倍”已经变成所有部位通用的加成，PVE-93）；每只手破了出手伤害乘 0.8；每只脚破了移速乘 0.8；
        /// 尾巴破坏掉鳞，可断裂；断裂只断一小截、只有视觉变化，不改动作与数值（PVE-44）。可断裂的只有尾巴和翅膀，这个造型没有翅膀。每次破坏、断裂掉一份材料。
        /// </summary>
        static PartDef[] ChiefParts()
        {
            var p = new PartDef[7];
            p[PartHead]  = new PartDef { Name = "head",       Forward = 0.5f,  Side = 0f,    Up = 8.2f, Radius = 1.3f, BreakFraction = PartBreakFraction, BreakEffect = PartEffect.Stagger,   BreakValue = 3f,   BreakMaterial = MatCrest };
            p[PartChest] = new PartDef { Name = "chest-shell", Forward = 0f,   Side = 0f,    Up = 5f,   Radius = 2.5f, BreakFraction = PartBreakFraction, BreakMaterial = MatShell };
            p[PartHandL] = new PartDef { Name = "hand-left",  Forward = 1.5f,  Side = 3f,    Up = 4.2f, Radius = 1.2f, BreakFraction = PartBreakFraction, BreakEffect = PartEffect.DamageMul, BreakValue = 0.8f, BreakMaterial = MatClaw };
            p[PartHandR] = new PartDef { Name = "hand-right", Forward = 1.5f,  Side = -3f,   Up = 4.2f, Radius = 1.2f, BreakFraction = PartBreakFraction, BreakEffect = PartEffect.DamageMul, BreakValue = 0.8f, BreakMaterial = MatClaw };
            p[PartFootL] = new PartDef { Name = "foot-left",  Forward = 1.6f,  Side = 1.5f,  Up = 0.9f, Radius = 1.5f, BreakFraction = PartBreakFraction, BreakEffect = PartEffect.SpeedMul,  BreakValue = 0.8f, BreakMaterial = MatGreave };
            p[PartFootR] = new PartDef { Name = "foot-right", Forward = 1.6f,  Side = -1.5f, Up = 0.9f, Radius = 1.5f, BreakFraction = PartBreakFraction, BreakEffect = PartEffect.SpeedMul,  BreakValue = 0.8f, BreakMaterial = MatGreave };
            p[PartTail]  = new PartDef { Name = "tail",       Forward = -3.2f, Side = 0f,    Up = 1.6f, Radius = 1.4f, BreakFraction = PartBreakFraction, BreakMaterial = MatTailScale,
                                         SeverFraction = PartSeverFraction, SeverLength = PartSeverLength, SeverMaterial = MatTail };
            return p;
        }

        static MatchRuleSet Base(string name, float size)
        {
            return new MatchRuleSet { Name = name, ArenaSize = size, Weapons = DefaultWeapons(), Units = DefaultUnits() };
        }

        // ---------- 规则集的身份：名字 + MatchParams。按名字取规则集只有这一个入口 ----------
        public static readonly string[] Names =
        {
            "public-arena", "shell-arena", "mini-planet", "cylinder-arena", "arena-4v4", "squad-4v4", "dualship-4v4", "solid-yard", "inner-side-test", "inner-puzzle-test", "inner-box-test", "arena-4v4v4v4", "raid-12v4", "zone-4v4", "zone-4v4-200robots", "zone-4v4-400robots", "pve-zone", "pve-zone-400robots", "pve-infiltration-test", "zone-visit", "vehicle-yard",
        };

        /// <summary>按名字取规则集（各量取默认值）。不认识的名字直接报错。</summary>
        public static MatchRuleSet Create(string name)
        {
            switch (name)
            {
                case "public-arena": return PublicArena();
                case "shell-arena": return SphereArena();
                case "mini-planet": return PlanetArena();
                case "cylinder-arena": return ShellArena();
                case "arena-4v4": return Arena();
                case "squad-4v4": return Squad4v4();
                case "solid-yard": return SolidYard();
                case "inner-side-test": return InnerSideTest();
                case "inner-box-test": return InnerLevel("inner-box-test", "box-test");   // 箱庭的第一张测试关（IW-007）
                case "inner-puzzle-test": return InnerLevel("inner-puzzle-test", "puzzle-test");   // 箱子与能源光束的测试关（ARC-R73、R74）
                case "dualship-4v4": return DualShip4v4();
                case "arena-4v4v4v4": return ArenaFourWay();
                case "raid-12v4": return Raid();
                case "zone-4v4": return ZonePvp();
                case "zone-4v4-200robots": return ZonePvpWorstCase();
                case "zone-4v4-400robots": return ZoneDouble();
                case "pve-zone": return PveZone();
                case "pve-zone-400robots": return PveZoneStress();
                case "pve-infiltration-test": return PveInfiltrationTest();
                case "zone-visit": return ZoneVisit();
                case "vehicle-yard": return VehicleYard();
                default:
                    // 一份登记过的关卡蓝图的规则集（玩家搭的、试玩的）：名字里带着蓝图的名字，所以两端按名字造出来的是同一份。蓝图没登记过会报错
                    if (name.StartsWith(InnerLevelPrefix, StringComparison.Ordinal)) return InnerLevel(name, name.Substring(InnerLevelPrefix.Length));
                    // 试开玩家搭的载具（V1c，ARC-R229、R249）：试验场里多停一辆登记过的载具；名字里带着登记的名字（由内容算出来），两端造出来的是同一份
                    if (name.StartsWith(VehicleYardPrefix, StringComparison.Ordinal)) return VehicleYard(name.Substring(VehicleYardPrefix.Length));
                    throw new ArgumentException("unknown rule set '" + name + "'. Known rule sets: " + string.Join(", ", Names));
            }
        }

        /// <summary>按名字和因局而变的量取规则集。服务器开局与客户端握手用的是这同一个函数。</summary>
        public static MatchRuleSet Create(string name, in MatchParams p)
        {
            var r = Create(name);
            r.Seed = p.Seed; r.Monsters = r.Inner.Enabled ? r.Inner.Guards + r.Inner.Cars : r.Yard.Enabled ? r.Yard.Parks.Length : p.Monsters;   // 内部关卡的敌人数量由关卡蓝图定（守卫），试验场由停着的载具定，不由开局参数定
             r.DynamicJoin = p.DynamicJoin;
            r.LagCompMaxMs = p.LagCompMaxMs; r.RoundSec = p.RoundSec; r.RoundsPerTerrain = p.RoundsPerTerrain;
            r.Landform = p.Landform; r.TerrainSeed = p.TerrainSeed;
            if (r.Yard.Enabled && r.Landform != Landform.Yard) throw new ArgumentException("rule set '" + name + "' is the vehicle yard; its ground is the yard landform, not " + r.Landform);
            if (p.CivLevel < 0 || p.CivLevel >= r.Pve.Civ.Length) throw new ArgumentException("civilisation level " + p.CivLevel + " is not one of 0 to " + (r.Pve.Civ.Length - 1));
            if (p.CivLevel > 0 && !r.Pve.Enabled) throw new ArgumentException("rule set '" + name + "' has no PvE match, so it takes no civilisation level");
            r.Pve.CivLevel = p.CivLevel;
            int seats = r.Factions[r.Pve.Defenders].Players;
            if (p.CivLevel > 0 ? (p.Party < 1 || p.Party > seats) : p.Party != 0)
                throw new ArgumentException(p.CivLevel > 0 ? "a PvE match needs a party of 1 to " + seats + " players, got " + p.Party : "party size " + p.Party + " was given but no PvE match is opened (civilisation level 0)");
            r.Pve.Party = p.Party;
            if (r.Pve.Active) for (int f = 0; f < r.Factions.Length; f++) r.Factions[f].HasPods = true; // 开了对局才有车间与运兵舱
            r.Tuning = p.Tuning ?? new string[0];
            for (int k = 0; k < r.Tuning.Length; k++) ApplyTuning(r, r.Tuning[k]);
            if (r.LandformTerrain) r.ApplyLandform();
            if (r.Pve.Enabled) r.ApplyFortHealth();
            return r;
        }

        /// <summary>
        /// 每栋外墙的耐久（ARC-R44）：堡垒的总耐久（Pve.FortHealth）除以建筑的总数，平均分。建筑数取自围墙的蓝图定型的结果。
        /// 调参（Pve.FortHealth、Pve.Fort.*）套用之后调一次；服务器与客户端走同一个 Create，所以算出来的是同一个数。
        /// </summary>
        void ApplyFortHealth() { if (Simulation.FortBuildingCount(this) == 0) return; Units[UnitFortBuilding].MaxShield = BuildingHealth.PerBuilding(Pve.FortHealth, Simulation.FortBuildingCount(this)); }

        /// <summary>这一局套用的数值覆盖（MatchParams.Tuning），按套用的次序。</summary>
        public string[] Tuning = new string[0];

        /// <summary>
        /// 套一条数值覆盖，写法是“路径=数值”。路径用点分开，从规则集出发逐级走公开字段：Pve.MatchSec=300、Pve.Fort.HalfSize=30、MaxWalkSlope=1.2。
        /// 走到数组时下一段选元素：有 Name 的（单位、武器）用名字，Units.native-chief.Speed=6、Weapons.rifle.Damage=20；
        /// 按地貌排的表用地貌的名字，Pve.Lands.Canyon.FlyerShare=0.5；别的用序号，Pve.Civ.3.Squads=false。
        /// 数值按字段的类型读（整数、小数、true/false、枚举的名字）。路径或数值不对时报错并说明哪一段不对，不会悄悄忽略。
        /// </summary>
        /// <summary>把调参文件的内容拆成覆盖条目：每行一条“路径=数值”，空行与 # 开头的行跳过，行内 # 之后是注释。只做拆分，对不对由 ApplyTuning 在开局时检查。</summary>
        public static string[] ParseTuning(string text)
        {
            var list = new List<string>();
            foreach (string raw in text.Split('\n'))
            {
                int hash = raw.IndexOf('#');
                string line = (hash >= 0 ? raw.Substring(0, hash) : raw).Trim();
                if (line.Length > 0) list.Add(line.Replace(" ", ""));
            }
            return list.ToArray();
        }

        public static void ApplyTuning(MatchRuleSet rules, string item)
        {
            int eq = item.IndexOf('=');
            if (eq <= 0) throw new ArgumentException("tuning '" + item + "' is not of the form path=value");
            string[] parts = item.Substring(0, eq).Trim().Split('.');
            string text = item.Substring(eq + 1).Trim();
            object o = rules;
            for (int k = 0; k < parts.Length; k++)
            {
                string part = parts[k];
                bool last = k == parts.Length - 1;
                var list = o as Array;
                if (list != null)
                {
                    int at = -1, n;
                    var nameField = list.GetType().GetElementType().GetField("Name");
                    Landform lf;
                    if (nameField != null) { for (int e = 0; e < list.Length; e++) if (list.GetValue(e) != null && (string)nameField.GetValue(list.GetValue(e)) == part) at = e; }
                    else if (int.TryParse(part, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n)) at = n;
                    else if (Enum.TryParse(part, true, out lf)) at = (int)lf;
                    if (at < 0 || at >= list.Length || list.GetValue(at) == null) throw new ArgumentException("tuning '" + item + "': no element '" + part + "' in that table");
                    if (last) throw new ArgumentException("tuning '" + item + "' stops at a table element; name a field of it");
                    o = list.GetValue(at);
                    continue;
                }
                var field = o.GetType().GetField(part);
                if (field == null || field.IsStatic || field.IsLiteral)
                {
                    var names = new List<string>();
                    foreach (var f in o.GetType().GetFields()) if (!f.IsStatic) names.Add(f.Name);
                    throw new ArgumentException("tuning '" + item + "': " + o.GetType().Name + " has no field '" + part + "'. Its fields: " + string.Join(", ", names));
                }
                if (!last)
                {
                    o = field.GetValue(o);
                    if (o == null || o.GetType().IsValueType || o is string) throw new ArgumentException("tuning '" + item + "': '" + part + "' is a value, not something with fields");
                    continue;
                }
                var t = field.FieldType;
                object value;
                try
                {
                    value = t.IsEnum ? Enum.Parse(t, text, true) : t == typeof(bool) ? (object)bool.Parse(text) : Convert.ChangeType(text, t, System.Globalization.CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException || ex is ArgumentException)
                {
                    throw new ArgumentException("tuning '" + item + "': '" + text + "' is not a valid " + t.Name + " for " + part);
                }
                if (!(t.IsPrimitive || t.IsEnum || t == typeof(string))) throw new ArgumentException("tuning '" + item + "': '" + part + "' is a " + t.Name + ", only numbers, true/false, named choices and text can be set");
                field.SetValue(o, value);
            }
        }

        /// <summary>这份规则集里因局而变的量的当前值。</summary>
        public MatchParams Params
        {
            get { return new MatchParams { Seed = Seed, Monsters = Monsters, DynamicJoin = DynamicJoin, LagCompMaxMs = LagCompMaxMs, RoundSec = RoundSec, RoundsPerTerrain = RoundsPerTerrain, Landform = Landform, TerrainSeed = TerrainSeed, CivLevel = Pve.CivLevel, Party = Pve.Party, Tuning = Tuning }; }
        }

        /// <summary>
        /// 两份规则集第一处不同的地方（字段路径与两边的值）；完全相同返回 null。逐个公开字段比较，包括武器表、单位表、区域。
        /// 宿主开局时用它确认“按名字和 MatchParams 能原样造出这份规则集”，测试用它确认客户端收到的与服务器的相同。
        /// </summary>
        public static string FirstDifference(MatchRuleSet a, MatchRuleSet b) { return Differ(a, b, "rules"); }

        static string Differ(object a, object b, string path)
        {
            if (a == null || b == null) return a == b ? null : path + ": " + (a == null ? "null" : "set") + " vs " + (b == null ? "null" : "set");
            var t = a.GetType();
            if (t != b.GetType()) return path + ": " + t.Name + " vs " + b.GetType().Name;
            if (t.IsPrimitive || t.IsEnum || t == typeof(string)) return a.Equals(b) ? null : path + ": " + a + " vs " + b;
            var la = a as System.Collections.IEnumerable;
            if (la != null)
            {
                // 数组（含二维）与列表：逐项比较，长度不同也算不同
                var ea = la.GetEnumerator(); var eb = ((System.Collections.IEnumerable)b).GetEnumerator();
                for (int i = 0; ; i++)
                {
                    bool ma = ea.MoveNext(), mb = eb.MoveNext();
                    if (ma != mb) return path + ": different lengths";
                    if (!ma) return null;
                    string d = Differ(ea.Current, eb.Current, path + "[" + i + "]");
                    if (d != null) return d;
                }
            }
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                string d = Differ(f.GetValue(a), f.GetValue(b), path + "." + f.Name);
                if (d != null) return d;
            }
            return null;
        }

        /// <summary>
        /// 由地貌决定的量：各阵营的出生点（这张地图的出生点）与飞行高度上限（遗迹限高同八角笼，WLD-23；其余地貌用 Land.FlightCeiling）。
        /// 地貌与种子定下来之后调一次（PveZone 的默认值、Create 带 MatchParams 时）。
        /// </summary>
        void ApplyLandform()
        {
            if (Squad.Active) { PickSquadLandform(); Ceiling = Landform == Landform.Ruins ? OctagonCeiling : Land.FlightCeiling; return; }
            Vec2 spawn = Terrain.LandformSpawn(Landform, ArenaSize, TerrainSeed, Land);
            // 产区里立着玩家落下的那一座（ARC-R316，可以在产区的任何地方）：出生在它的中心，与内置那一座摆在出生点时一样
            if (Forts.IsZone(Pve.Fort.Layout)) { float half; ZoneFort.Extent(Bake.Run(Forts.Blueprint(Pve.Fort.Layout), new Vec3(0f, 0f, 0f)), out spawn, out half); }
            for (int f = 0; f < Factions.Length; f++) Factions[f].Spawn = spawn;
            Ceiling = Landform == Landform.Ruins ? OctagonCeiling : Land.FlightCeiling;
        }

        /// <summary>
        /// 战术小队、双船这一局用哪种地貌（SQD-13）：地形的种子就是对局的种子；从 Squad.Landforms 里按种子挑一种，摆不下船和出生点就顺着表换下一种。
        /// 服务器开局与客户端握手走的是同一个函数（MatchRuleSet.Create），所以两边挑到的是同一种。出生点不动：两方左右各一个，写在规则集里。
        /// </summary>
        void PickSquadLandform()
        {
            TerrainSeed = Seed;
            string[] names = Squad.Landforms.Split(',');
            var kinds = new Landform[names.Length];
            for (int k = 0; k < names.Length; k++)
            {
                Landform lf;
                if (!Enum.TryParse(names[k].Trim(), true, out lf) || !Enum.IsDefined(typeof(Landform), lf)) throw new ArgumentException("Squad.Landforms names '" + names[k] + "'; known: flat, plain, desert, canyon, archipelago, ruins");
                kinds[k] = lf;
            }
            int start = (int)((uint)Seed % (uint)kinds.Length);
            string why = "";
            for (int k = 0; k < kinds.Length; k++)
            {
                Landform = kinds[(start + k) % kinds.Length];
                try { new Terrain(ArenaSize).LoadZone(this); return; }
                catch (InvalidOperationException e) { why += " " + Landform + ": " + e.Message + ";"; }
            }
            throw new ArgumentException("none of the landforms in Squad.Landforms (" + Squad.Landforms + ") can hold the ships and spawn points for seed " + Seed + ":" + why);
        }

        /// <summary>
        /// 主动 PvE 的产区（PVE-02、PVE-05）：768 米，一个玩家阵营最多 4 人、随时加入；怪物是野怪阵营，开局数量由 MatchParams.Monsters 给（默认 0，刷怪在下一步）。
        /// 地形由地貌与种子生成。手感数值全部沿用默认值，也就是八角笼的数值（PVE-32）。
        /// </summary>
        public static MatchRuleSet PveZone()
        {
            var r = Base("pve-zone", 768f);
            r.LandformTerrain = true;
            r.Landform = Landform.Plain; r.TerrainSeed = 1;
            r.WallDensity = 0f;
            r.DynamicJoin = true;
            r.Monsters = 0;
            r.NavCellSize = 2f;
            r.EdgeBuffer = 6f;                  // 占位（PVE-53）
            r.Factions = new[] { new FactionSetup { Players = 4 } };
            // 主动 PvE 对局（PVE-01 起）：文明等级（MatchParams.CivLevel）大于 0 时开。机器人由车间持续生产、每满一舱自动投放（GDD-06-R036、R055）
            r.Pve.Enabled = true;
            var isles = r.Pve.Lands[(int)Landform.Archipelago];   // 群岛只在退潮连通的那一段出地面怪物（WLD-96）：时间窗取自潮汐的数值
            isles.GroundFromSec = r.Land.TideLowSec; isles.GroundUntilSec = r.Land.TideLowSec + r.Land.TideHoldSec;
            r.Pods.TotalUnits = 20;             // PVE-76（用户 2026-12-09 试玩后转正）：20 台。规则库 GDD-06-R001.2 写的是最多 50 台，本来就待产区尺寸测试后复核（CF-09）；这里是占位，规则库未改
            r.Pods.ProduceEverySec = 8f;        // PVE-76：每 8 秒生产一台（原型 P1k 是 2 秒）
            r.Growth.Enabled = true;            // 局内成长：肉鸽、副武器、素材（PVE-73 起）
            r.Pods.StartCharges = 0; r.Pods.MaxCharges = 0; // PvE 没有“次数”：生产满一舱就发
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            r.ApplyLandform();
            r.ApplyFortHealth();
            return r;
        }

        /// <summary>
        /// 在产区里闲逛（ARC-R216，用户 2026-12-13 17:29：“玩家在自己或者其他人的产区闲逛时可以通过建筑的入口处开启渗透测试，进入内部世界，进行内部世界的闯关。而不是需要打PVE对局”）：
        /// 产区的地形和那座堡垒，没有 PvE 对局（没有土著、没有对局时钟、没有输赢）；建筑的入口开着，进去是安保测试——通关只记数据和点赞，不停摆（ARC-R13）。
        /// 堡垒现在是内置的那一座（建筑编辑器、玩家自己的产区还没有）。
        /// </summary>
        public static MatchRuleSet ZoneVisit()
        {
            var r = PveZone();
            r.Name = "zone-visit";
            r.Pve.Enabled = false;   // 没有 PvE 对局（给了文明等级就报错）；堡垒照样按 Pve.Fort 的尺寸放
            r.Growth.Enabled = false;   // 闲逛没有局内成长（内部世界里带得进副武器、套装是内部关卡的规则集管，ARC-R104）
            r.Infiltration.Mode = InfiltrationMode.SecurityTest;
            return r;
        }

        /// <summary>
        /// 载具试验场（V1b；ARC-R229，用户 2026-12-13：“搭好能在试验场里开”；ARC-R230“联网的试验场”）：96 米见方的平地，
        /// 一片池塘（浅的一边、深的一边，WLD-59 地面载具不能过水）、四条不同坡度的坡道、四级不同高度的台阶（方块体，SolidLevels 的 vehicle-yard），
        /// 四辆内置的载具停在出生点旁边，跳到车上坐进去开（ARC-R95 的做法），按住下加跳下车。没有敌人、没有成长、没有输赢。
        /// 玩家在编辑器里搭的载具以后也停进来（V1c）。尺寸、位置都是为了试验，不是规则。
        /// </summary>
        public static MatchRuleSet VehicleYard() { return VehicleYard(null); }

        /// <summary>“vehicle-yard:” 后面跟着一辆登记过的载具（Vehicles.Register 给的名字）：试验场里在四辆内置的旁边多停这一辆。</summary>
        public const string VehicleYardPrefix = "vehicle-yard:";

        /// <summary>extra 不为 null 时多停一辆登记过的载具（玩家搭的，V1c）。没登记过会报错。</summary>
        static MatchRuleSet VehicleYard(string extra)
        {
            var r = Base(extra == null ? "vehicle-yard" : VehicleYardPrefix + extra, 96f);
            r.LandformTerrain = true;
            r.Landform = Landform.Yard; r.TerrainSeed = 1;
            r.SolidLevel = SolidLevels.VehicleYardName;
            r.WallDensity = 0f;
            r.DynamicJoin = true;
            r.Factions = new[] { new FactionSetup { Players = 4 } };
            string[] builtIn = { "buggy", "crawler", "walker", "skimmer", "strider", "warbuggy" };
            var names = new List<string>(builtIn); if (extra != null) names.Add(extra);
            r.Yard.Enabled = true;
            r.Yard.Units = new short[names.Count]; r.Yard.Parks = new Vec2[names.Count];
            for (int k = 0; k < names.Count; k++)
            {
                r.Yard.Units[k] = (short)r.AddVehicleUnit(Sim.Vehicles.Blueprint(names[k]));   // 有机构的加两个单位（两种形态）
                r.Yard.Parks[k] = k < builtIn.Length ? new Vec2(22f, 36f + 8f * k) : new Vec2(12f, 24f);   // 玩家搭的那辆停在出生点西南边的空地上（最长 16 米也放得下）
            }
            r.Monsters = r.Yard.Parks.Length;   // 停着的载具占敌人的位置（与内部世界的车同一种做法）
            r.ApplyLandform();
            return r;
        }

        /// <summary>
        /// 测试用，不是玩法（ARC-R203 第 2 步）：主动 PvE 的那一局，加上“从外面闯进建筑的内部世界”（站在入口 5 秒、通关就渗透那一栋）。
        /// 用来走通进去、出来、停摆这一条路。第 3 步换成正式的渗透测试场（堡垒归土著、放土著守军，ARC-R213）。
        /// </summary>
        public static MatchRuleSet PveInfiltrationTest()
        {
            var r = PveZone();
            r.Name = "pve-infiltration-test";
            r.Infiltration.Mode = InfiltrationMode.Infiltrate;
            return r;
        }

        /// <summary>
        /// 压测场景，不是玩法：产区里玩家一方带 400 台机器人，开场即可全部投放。用来量 768 米地图上几百个地面单位寻路、移动的开销与带宽。
        /// </summary>
        public static MatchRuleSet PveZoneStress()
        {
            var r = PveZone();
            r.Name = "pve-zone-400robots";
            r.Pve.Enabled = false; r.Growth.Enabled = false; r.Pods = new PodRules();
            r.Factions[0].HasPods = true;
            r.Pods.TotalUnits = 400;
            r.Pods.StartCharges = 40;
            r.Pods.MaxCharges = 40;
            r.Pods.DropDelaySec = 0.5f;
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            return r;
        }

        /// <summary>产区 PvP：4v4，每方 100 台机器人，按 GDD-06-R027/R028 的正常节奏投放。</summary>
        public static MatchRuleSet ZonePvp(int monsters = 30)
        {
            var r = Base("zone-4v4", 200f);
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(30, 100) },
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(170, 100) },
            };
            r.Monsters = monsters;
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            return r;
        }

        /// <summary>P0-PLAN 的 P0b 目标场景：4v4＋200 机器人＋怪物。开场即可全部投放，用来测最坏情况。</summary>
        public static MatchRuleSet ZonePvpWorstCase(int monsters = 30)
        {
            var r = ZonePvp(monsters);
            r.Name = "zone-4v4-200robots";
            r.Pods.StartCharges = 10;
            r.Pods.MaxCharges = 10;
            r.Pods.DropDelaySec = 0.5f;
            r.PlayersRespawn = true;
            r.StressReviveSec = 3f;
            return r;
        }

        /// <summary>
        /// 战术小队 PvP（SQD-01 至 SQD-07）：没有机器人；开局每人 15 个肉鸽升级道具；胜利方式是摧毁对方运输船、中场占旗累计 10 分钟、20 分钟后决战全灭对方。
        /// 占位：4 对 4（归档与用户都还没说人数）、80 米的空场地、复活时间 10 秒。
        /// 按“最大护盾比例”算的伤害（三角雷）对运输船只有 3%（SQD-08，WeaponDef.StructureShieldFraction）：原来的 33% 三颗就炸掉一艘船，船有多少耐久都一样（自动对局实测）。
        /// </summary>
        public static MatchRuleSet Squad4v4()
        {
            var r = Base("squad-4v4", 80f);
            // 场地（SQD-09、SQD-13，用户 2026-12-11：“小队专用地图待定……暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”）：
            // 每局按种子挑一种地貌（Squad.Landforms），生成半张、另一半对称；旗、船、出生点都由场地定（Terrain.LoadZone）
            r.LandformTerrain = true;
            r.Squad.Landforms = "flat,plain,desert,canyon,ruins";   // 群岛不进小队模式（SQD-14，用户 2026-12-11 21:46）；双船仍是六种
            r.DynamicJoin = true;   // 联网的玩法：座位开局是空的，玩家握手后入场（服务器按默认参数开房间，缺了这一条房间开不出来——12-11 在 Unity 里实测查出）
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(14, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(66, 40) },
            };
            r.Growth.Enabled = true;
            r.PlayersRespawn = true; r.RespawnSec = 10f;
            r.Squad.Active = true;
            r.WinEvaluator = "squad";
            r.ApplyLandform();
            return r;
        }

        /// <summary>
        /// 双船 PvP（DSH-01 至 DSH-06，用户 2026-12-11 17:07）：在小队的框架上加机器人和运兵舱。每方 100 台机器人（GDD-06-R001.3），双方都用轨道信标召唤运兵舱（R042），
        /// 只有临时机器人；胜负只有摧毁对方运输船和 20 分钟决战全灭，没有占旗；开局没有升级道具，击杀对方的机器人获得。
        /// 占位：4 对 4、200 米见方的对称随机墙场地（与原来的产区测试场同样大小）、没有野怪、击杀一台机器人得 1 个道具、复活 10 秒。
        /// </summary>
        public static MatchRuleSet DualShip4v4()
        {
            var r = Base("dualship-4v4", 200f);
            r.LandformTerrain = true;   // 与小队同一套场地（SQD-13）
            r.DynamicJoin = true;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(30, 100) },
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(170, 100) },
            };
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            r.Growth.Enabled = true;
            r.PlayersRespawn = true; r.RespawnSec = 10f;
            r.Squad.Active = true;
            r.Squad.WinConditions = "ship,showdown";
            r.Squad.UpgradeItems = 0;
            r.Squad.ItemsPerRobotKill = 1;
            // 占位（DSH-08，用户 2026-12-11 17:56：“双船全都拖到决战是不合理的，碾压局是可以提前摧毁对方运输船的，但也应该允许用特殊战术偷家的方式来赢得比赛，
            // 比如烟雾弹套装B四件套+攻速6榴弹炮”）：船的耐久比小队低。8000：烟雾 B 四件套加 6 级攻速的榴弹炮一个人打 3 分钟；4 打 2 的碾压局九成在 7 分钟左右打掉船
            r.Units[UnitShip].MaxShield = 8000f;
            r.WinEvaluator = "squad";
            r.ApplyLandform();
            return r;
        }

        /// <summary>P0b 用的八角笼开销场景：8 名玩家常驻，随机墙段，不分回合。</summary>
        public static MatchRuleSet Arena()
        {
            var r = Base("arena-4v4", 60f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 30) },
                new FactionSetup { Players = 4, Spawn = new Vec2(48, 30) },
            };
            return r;
        }

        /// <summary>
        /// 公共八角笼的完整规则集（V0.25.4–V0.25.6，PRO-01）：红蓝各 4 席、随时进出、10 秒复活、
        /// 安全区 30 秒无敌、180 秒回合、金边、每 10 回合轮换地形。场地尺寸为占位（TEST_PENDING）。
        /// </summary>
        /// <summary>
        /// 方块体的测试场（统一架构 A1）：48 米的平地加一组手写的方块体（SolidLevels.Yard），两方对打、随时进出。
        /// 只用来试任意朝向的墙、能站的顶面、滑落、坡道、头顶的板；不是一种正式玩法。
        /// </summary>
        /// <summary>
        /// 内部世界的横版测试关（统一架构 A4 第一步；IW-006、010 至 012、ARC-R14、R60 至 R63）。一个独立的房间、一份独立的规则集（IWA-01）：
        /// 成长线整个关着，所以没有装备词条、套装、肉鸽、装备给的滞空——角色用的就是单位表里的标准数值（IW-010、011、012）；
        /// 玩家带进来的只有“主武器是哪一种”（ARC-R62）。合作闯关：只有一方，最多 4 人（人数上限没有裁定，占位）。
        /// </summary>
        public static MatchRuleSet InnerSideTest() { return InnerLevel("inner-side-test", "side-test"); }

        /// <summary>一份内部关卡的规则集：规则都一样，只是用哪一份关卡蓝图不同。</summary>
        public const string InnerLevelPrefix = "inner-level:";

        static MatchRuleSet InnerLevel(string name, string level)
        {
            var r = Base(name, SolidLevels.Blueprint(level).Size);
            // 内部世界里带得进副武器与套装效果（ARC-R104，用户 2026-12-12 13:01：“我甚至觉得套装效果也应该能带进内部世界，使套装效果参与解谜”）：
            // 成长线打开——副武器、身上装备的套装效果、血瓶都按外面的同一套逻辑起作用；肉鸽元素不掉（IW-011 仍然有效：关卡里不靠打怪升级）
            r.Growth.Enabled = true; r.Growth.ElementDropChance = 0f; r.Growth.EliteElements = 0;
            r.Equip.StandardValues = true;
            r.RobotLeashDist = r.Inner.GuardLeash;
            r.Growth.Station.RespawnPoint = true;
            r.Growth.Flask.Charges = 0; r.Growth.Flask.DropChance = 0f; r.Growth.Flask.EliteDrops = 0;   // 血瓶不带进来：ARC-R104 只说了副武器和套装效果，血瓶没有规定，保持原样（没有）
            r.Inner.Guards = SolidLevels.Blueprint(level).Guards.Length; r.Inner.Cars = SolidLevels.Blueprint(level).Cars.Length; r.Monsters = r.Inner.Guards + r.Inner.Cars;
            r.Ceiling = r.ArenaSize;   // 关卡有多大就能上多高：八角笼的天花板（5.61 米）不适用（2026-12-12 做弹跳垫时发现人弹不过 5.61 米）
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.SolidLevel = level;
            r.Inner.Enabled = true;
            r.WinEvaluator = "none";   // 到终点不结束对局：后面的人还能接着到（ARC-R188）；离开靠玩家自己点按钮
            r.PlayersRespawn = true; r.RespawnSec = r.Inner.RetrySec;
            r.Factions = new[] { new FactionSetup { Players = 4, Spawn = new Vec2(6, 32) } };
            return r;
        }

        public static MatchRuleSet SolidYard()
        {
            var r = Base("solid-yard", 48f);
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.SolidLevel = SolidLevels.YardName;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(5, 24) },
                new FactionSetup { Players = 4, Spawn = new Vec2(43, 24) },
            };
            return r;
        }

        public static MatchRuleSet PublicArena()
        {
            var r = Base("public-arena", 48f);
            r.Octagon = true;
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.RespawnSec = 10f;          // ARE-04
            r.SafeInvulnSec = 30f;       // ARE-18
            r.RoundSec = 180f;           // ARE-06
            r.RoundsPerTerrain = 10;     // MAP-04
            r.RemoveOnConsecutiveGolden = true; // ARE-21
            // 平面模拟只能表达不含高低差的模板；中央高台、沟壑、阶梯平台待有高度后补（MAP-02）
            r.TerrainTemplates = new[] { "staggered", "pillars", "ring" };
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(5f, 24f) },   // 红方入口
                new FactionSetup { Players = 4, Spawn = new Vec2(43f, 24f) },  // 蓝方入口
            };
            r.Zones.Add(new ZoneVolume { Min = new Vec2(0f, 19f), Max = new Vec2(8f, 29f), Flags = ZoneFlags.SafeZone, Owner = 0 });
            r.Zones.Add(new ZoneVolume { Min = new Vec2(40f, 19f), Max = new Vec2(48f, 29f), Flags = ZoneFlags.SafeZone, Owner = 1 });
            return r;
        }

        /// <summary>
        /// 壳中斗（ARN-01 至 ARN-12、ARN-32）：球形壳体的内壁，面积不少于 8 个八角笼。
        /// 八角笼宽 48 米，面积约 1909 平方米；8 个约 15270 平方米，对应球的半径约 34.9 米，这里取 35 米。正对面相距 70 米。
        /// 胜负与进出规则沿用八角笼；两个安全区在球面上正相对的两处；内壁上有带顶棚的掩体（ARN-30）。
        /// </summary>
        public static MatchRuleSet SphereArena()
        {
            var r = PublicArena();
            r.Name = "shell-arena";
            r.ArenaSize = 128f; r.Octagon = false;   // 球面摊开后的正方形边长（只是坐标范围，不是米）
            r.SphereRadius = 35f;
            r.Ceiling = 1000f;                         // 没有天花板：升过中心就到了对面
            r.TerrainTemplates = new[] { "sphere" };
            FourTeams(r, 7f);
            return r;
        }

        /// <summary>四支队伍同时进入（ARN-37、ARN-38）：四个安全区放在球面上彼此距离相等的四处（正四面体的四个顶点）。</summary>
        static void FourTeams(MatchRuleSet r, float zoneRadius)
        {
            var sh = r.MakeRooms().Shape(Terrain.MainRoom);
            float[,] d = { { 1, 1, 1 }, { 1, -1, -1 }, { -1, 1, -1 }, { -1, -1, 1 } };
            r.Factions = new FactionSetup[4];
            r.Zones.Clear();
            for (int f = 0; f < 4; f++)
            {
                Vec2 c = sh.ChartOf(d[f, 0], d[f, 1], d[f, 2]);
                r.Factions[f] = new FactionSetup { Players = 4, Spawn = c };
                r.Zones.Add(new ZoneVolume { Center = c, Radius = zoneRadius, Flags = ZoneFlags.SafeZone, Owner = f });
            }
        }

        /// <summary>
        /// 迷你星球（ARN-01、ARN-38）：站在一颗小星球的表面上，重力指向球心；远处的人会被地平线挡住。
        /// 给四支队伍用，所以不能太小：占位半径 30 米，表面积约 11300 平方米（约 6 个八角笼）。掩体同样带顶棚。
        /// 飞行高度上限占位 15 米（星球没有“对面”可去，不设上限会飞走）。
        /// </summary>
        public static MatchRuleSet PlanetArena()
        {
            var r = PublicArena();
            r.Name = "mini-planet";
            r.ArenaSize = 128f; r.Octagon = false;
            r.SphereRadius = 30f; r.SphereOuter = true;
            r.Ceiling = 15f;
            r.TerrainTemplates = new[] { "sphere" };
            FourTeams(r, 6f);
            return r;
        }

        /// <summary>
        /// 圆筒版的壳体（最初的原型，保留作对照）：圆筒内壁，全员站在内壁上，头顶对面是另一侧。胜负与进出规则沿用八角笼（用户裁定：按建议）。
        /// 占位尺寸：一圈 60 米（半径约 9.5 米，对面约 19 米远，超出步枪与激光的射程）、宽 20 米；内壁上有掩体。
        /// </summary>
        public static MatchRuleSet ShellArena()
        {
            var r = PublicArena();
            r.Name = "cylinder-arena";
            r.ArenaSize = 60f; r.Octagon = false;
            r.ShellCirc = 60f; r.ShellWidth = 20f;
            r.Ceiling = 1000f; // 没有天花板：升过轴心就到了对面
            r.TerrainTemplates = new[] { "shell" };
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(4f, 10f) },   // 红方：内壁上相对的两处
                new FactionSetup { Players = 4, Spawn = new Vec2(34f, 10f) },  // 蓝方
            };
            r.Zones.Clear();
            r.Zones.Add(new ZoneVolume { Min = new Vec2(1f, 6f), Max = new Vec2(7f, 14f), Flags = ZoneFlags.SafeZone, Owner = 0 });
            r.Zones.Add(new ZoneVolume { Min = new Vec2(31f, 6f), Max = new Vec2(37f, 14f), Flags = ZoneFlags.SafeZone, Owner = 1 });
            return r;
        }

        /// <summary>游轮决赛（CRU-03）：4v4v4v4，用来验证多阵营。</summary>
        public static MatchRuleSet ArenaFourWay()
        {
            var r = Base("arena-4v4v4v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(68, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 12) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 68) },
            };
            return r;
        }

        /// <summary>团队副本（EXP-30）：三队玩家同阵营，对一队 AI。</summary>
        public static MatchRuleSet Raid()
        {
            var r = Base("raid-12v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 12, Spawn = new Vec2(14, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(66, 40) },
            };
            return r;
        }

        /// <summary>超出目标的加压场景：把机器人数量翻倍，看余量。</summary>
        public static MatchRuleSet ZoneDouble()
        {
            var r = ZonePvpWorstCase(60);
            r.Name = "zone-4v4-400robots";
            r.Pods.TotalUnits = 200;
            r.Pods.StartCharges = 20;
            r.Pods.MaxCharges = 20;
            return r;
        }
    }

    /// <summary>载具试验场（ARC-R229、R230）：停着的载具用哪个单位（规则集里由蓝图算出来的那些，MatchRuleSet.VehicleYard）、停在哪。</summary>
    public sealed class YardRules
    {
        public bool Enabled;
        public short[] Units = new short[0];
        public Vec2[] Parks = new Vec2[0];
    }
}
