// 规则集里用到的类型：武器、单位、部位、运兵舱、区域、阵营、对局参数、内部世界的规则（2026-12-14 原样拆出：代码文件不超过 500 行）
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
        public float SeverMul = 1f;       // 记到“断裂”累计上的量乘这么多（载具的锯齿大幅加快断尾，ARC-R466）
        public bool Severs;               // 这把武器的伤害能否计入部位的“断裂”（PVE-18、19）：单手剑、步枪、激光器能；锤子、榴弹炮只能造成“破坏”
    }

    public sealed class UnitDef
    {
        public UnitDef Clone() { return (UnitDef)MemberwiseClone(); }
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
        /// <summary>有部位的单位的方块体与动作模组（ARC-R452、BOSS-R01）：部位的体积、招式都在这里；有部位就一定有它。</summary>
        public BossBody Body;
        /// <summary>坐得进去开的（ARC-R95 内部世界的车、ARC-R229 蓝图搭的载具）：停着时是场上一个不动的单位，玩家坐进去就换成它。客户端按这个认“正在开车”（驾驶舱视角）。</summary>
        public bool Drivable;
        /// <summary>蓝图搭的载具装了机器人核心（STN-R99.3、R111）：没人开时听 RTS 指令。坐不进去的（Drivable 为假）是只装核心的无人车。</summary>
        public bool RobotCore;
        /// <summary>蓝图搭的载具（ARC-R229）：它的蓝图（客户端按零件画）。内部世界的占位小车没有蓝图（null）。</summary>
        public Blueprint Vehicle;
        /// <summary>蓝图搭的载具按哪种移动组件走（VehicleSpec.Move）：车头会转的手感按它（VehicleRules.TurnDegPerSec 等，STN-R96.1）。</summary>
        public VehicleKind Gait;
        /// <summary>蓝图搭的载具：六种倒向各一份（STN-R96 车会翻，VehicleLay.cs）、车重（吨，冲击按它分摊）。</summary>
        public VehicleLay[] Lays; public float Mass;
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
        public float TripDamage; public byte TripCount;   // 腿（ARC-R473）：这条腿累计挨了多少、已经把首领打倒过几次（门槛逐次升高）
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
    /// 体积不写在这里：由单位的方块体（UnitDef.Body）按此刻的姿势摆出来（BossBody.Place），首领出招时部位跟着动（ARC-R452）。
    /// 破坏：打在这个部位上的任何伤害都累计，累计到“总血量 × BreakFraction”即被破坏。
    /// 断裂：SeverFraction 大于 0 的部位在被破坏之后，再累计“总血量 × SeverFraction”的可断裂伤害（WeaponDef.Severs）即断裂；等于 0 的永远不会断（手、脚，PVE-26）。
    /// </summary>
    public sealed class PartDef
    {
        public string Name;
        public float BreakFraction;
        public float SeverFraction;
        public float SeverLength;      // 断裂时断掉这个部位的多长一截（0 到 1，只用于显示）；断裂不改变单位的动作与数值（PVE-44）
        public PartEffect BreakEffect; public float BreakValue;
        public float TripFraction;     // 大于 0：这是一条腿——累计伤害到总血量的这个比例，首领倒地一次（ARC-R473）；之后这条腿的门槛乘 BossRules.TripGrow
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
        /// 每个运兵舱里机器人的强化（GDD-06-R003、R004；TPL-R91、R92 改过：四项属性——移速、滞空、护盾上限、护盾恢复——合计最多 15 点、单项上限 10；
        /// 机器人用不了副武器，充能速度、充能次数不是强化的词条，写了报错；
        /// 强化不提高基础战斗力与肉鸽等级，R003.4）。写法同装备的词条：一个运兵舱一段，用分号分开，按投放次序循环，如 "speed4+shield6+regen10;regen5"；空为不强化。
        /// 和 PodUnitDefs 一样，是“准备阶段的配置”在规则集里的占位：机器人资产与强化的制作做出来之后改成从那里来。
        /// </summary>
        public string PodEnhance = "";
        public int EnhanceMaxPoints = 15;      // TPL-R92“把20点降为15点”（原来 20：GDD-06-R003.2、R004.1）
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
        /// <summary>这一方的玩家出生、复活在哪（对局模版的“摆位”，TPL-R01；由搭战场的流程按地形和这一方的角色定，见 Battlefield.cs 的 PlaceStep、Placement.cs）。</summary>
        public SidePlace Place;
    }

    /// <summary>素材的类别（TPL-R19）。</summary>
    public enum MaterialClass : byte { Common = 0, Advanced = 1, Rare = 2, BossPart = 3 }

    /// <summary>
    /// 摆位：一方的玩家放在哪（TPL-R01：“把对应的玩家或者土著放在对应的进攻或者防御位置上”）。括号里是放不了时退到哪。
    /// </summary>
    public enum SidePlace
    {
        /// <summary>这一方的出生点（FactionSetup.Spawn）附近的空位：对等的各方；没有堡垒的守方（产区的出生点）。</summary>
        Spawn,
        /// <summary>己方安全区里随机一处（ARE-04）：八角笼的红门蓝门、壳中斗和迷你星球的各队。（安全区里找不到空位：出生点）</summary>
        SafeZone,
        /// <summary>堡垒的指挥室里（ARC-R350、R351）：守方。（堡垒没有指挥室、指挥室不能用：出生点，也就是堡垒中心）</summary>
        CommandRoom,
        /// <summary>自己那艘运输船旁边（STN-R51 各有各的船）：访客；船停在港口高台上就在台面上。</summary>
        OwnShip,
        /// <summary>关卡的起点、检查点或能量站（内部世界）。</summary>
        LevelMark,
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
}
