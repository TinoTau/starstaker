// 对局规则集（TDD-05 A2）：一场对局的规则由数据描述，不按模式写分支。
// 标注“占位”的数值都是 TEST_PENDING 的占位参数，不得写回规则库（P0-PLAN 第三节）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public enum EntityKind : byte { Player = 0, Robot = 1, Monster = 2 }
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
        public float SweepPointBlank = 0.3f;  // 贴身到这个距离以内不再看角度（米）
        public float SweepShowSec = 0.2f;     // 横扫在别人画面上显示多久
        public float LungeStopRangeFraction = 0.6f; // 朝目标突进时停在离目标“射程 × 这个比例”的地方，不冲过头
        public float BurstGraceSec = 4f / 30f;      // 连发：上一发的冷却结束后再过这么久之内又出手，仍算连发
        // ---- 激光枪（GDD-02-R006；数值占位） ----
        public bool Hitscan;              // 出手即到，没有弹道
        public float FocusSec;            // 持续聚焦到最大所需的时间：3 秒（GDD-02-R006.1）
        public float FocusMaxMul = 1f;    // 聚焦到最大时的伤害倍率（占位）
        public int FocusBreakPulses = 2;  // 停火超过这么多个脉冲间隔即失焦
        public float BeamShowGraceSec = 2f / 30f; // 光束在别人画面上比一个脉冲间隔多显示这么久，连续照射时不闪烁
        // ---- 榴弹炮（GDD-02-R007；数值占位） ----
        public float ArcGravity;          // 大于 0：抛射弹，受重力，落点爆炸
        public float BlastRadius;         // 爆炸半径（CMB-09：测试中调整；肉鸽可扩大）
        public float HighArcBonus;        // 高角度抛射对伤害与范围的加成上限（GDD-02-R007.2，曲线待测）
        public float HighArcFromRad = 0.5236f;    // 加成从这个仰角（30 度）开始
        public float HighArcSpanRad = 0.7854f;    // 再抬高这么多（45 度，即到 75 度）加成到顶；线性，占位
        public float ArcDefaultPitchRad = 0.5236f;// 俯仰交给服务器而又没瞄中任何目标时的出手仰角（30 度）
        public float ArcLifeSec = 6f;             // 抛射弹最长飞行时间，到时在空中爆炸
    }

    public sealed class UnitDef
    {
        public string Name;
        public float MaxShield;    // 占位
        public float RegenPerSec;  // 占位
        public float Speed;        // 占位
        public float Radius;       // 占位
        public float SightRange;   // 占位
        public float AggroRange;   // 占位
        public int Weapon;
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
        public int[] PodUnitDefs = { MatchRuleSet.UnitRobotMelee }; // 每个运兵舱的兵种（GDD-06-R029）；按投放次序循环使用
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
        public bool Contains(Vec2 p) { return p.X >= Min.X && p.X <= Max.X && p.Z >= Min.Z && p.Z <= Max.Z; }
        public bool Contains(Vec2 p, ArenaShape s) { return Radius > 0f ? s.GroundDist(Center, p) <= Radius : Contains(p); }
        public bool Overlaps(float x, float z, float r, ArenaShape s)
        {
            if (Radius > 0f) return s.GroundDist(Center, new Vec2(x, z)) <= Radius + r;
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
    }

    public sealed class MatchRuleSet
    {
        public string Name = "unnamed";
        public int Seed = 1;
        public int TickHz = 30;                    // P0-PLAN：30Hz 权威 tick
        public float ArenaSize = 200f;             // 占位
        public float WallDensity = 0.004f;         // 占位：每格生成墙段的概率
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
        public ArenaShape MakeShape()
        {
            if (SphereRadius > 0f) return new ArenaShape(SphereRadius, ArenaSize, SphereOuter);
            return ShellCirc > 0f ? new ArenaShape(ShellCirc, ShellWidth) : ArenaShape.Flat;
        }
        public bool DynamicJoin;                   // 席位初始为空，玩家随时加入和退出（ARE-02）
        public float SafeInvulnSec = 0f;           // 入场或复活后在安全区内的无敌时限（ARE-18）；0 为无
        public float RoundSec = 0f;                // 回合长度（ARE-06）；0 为不分回合
        public int RoundsPerTerrain = 0;           // 每多少个回合轮换地形（MAP-04）；0 为不轮换
        public string[] TerrainTemplates;          // 地形模板（MAP-02）；为空时用随机墙段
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
        public float Ceiling = 5.61f;
        public float FlySpeed = 4f;          // 飞行的上升速度
        public float DiveSpeed = 10f;        // 飞行的下降（俯冲）速度（ARN-12、ARN-20）
        public float DiveAccel = 30f;        // 下落中朝地面加速
        /// <summary>满级（10 级）才能保持飞行；之前都只是滞空，即受重力影响越来越小（ARN-25）。</summary>
        public bool CanFly(int flight) { return flight >= MaxFlight; }
        /// <summary>坠落高度超过自己的跳跃高度才受伤；满级没有坠落伤害（ARN-26）。</summary>
        public float FallSafeHeight(int flight) { return flight >= MaxFlight ? float.MaxValue : JumpHeight / GravityScale(flight) + FallSafeMargin; }
        public float FallSafeMargin = 0.05f; // 比自己的跳跃高度多出这么多以内不算坠落（米）
        public float FallDamagePerM = 10f;
        public float MeleeVertical = 1.5f;   // 近战在垂直方向够得着的范围
        public float SightHeight = 0.8f;     // 枪口、视线、被瞄准的那一点离脚底的高度：低于 1 米的掩体，所以掩体挡得住地面上的人
        public float BodyHeight = 1.8f;      // 身高，唯一的定义：地形（头顶能不能过）与弹道的纵向命中范围（脚底到脚底加身高）都用它
        public float LungeHangSec = 0.5f;    // 空中突进命中后的滞留时间（ARN-19）
        /// <summary>飞行等级越高越不受重力影响（ARN-16）：0 级正常，10 级完全失重。</summary>
        public float GravityScale(int flight) { return flight >= MaxFlight ? 0f : 1f - flight / (float)MaxFlight; }

        // ---- 单位与武器的编号：唯一的定义处。数值表（DefaultUnits、DefaultWeapons）按这些名字填，别处一律用名字，不写数字 ----
        public const int WeaponSword = 0, WeaponRifle = 1, WeaponClaw = 2, WeaponBolter = 3, WeaponLaser = 4, WeaponGrenade = 5, WeaponHammer = 6, WeaponCount = 7;
        public const int UnitRifle = 0, UnitSword = 1, UnitMonster = 2, UnitRobotMelee = 3, UnitRobotRanged = 4, UnitLaser = 5, UnitGrenade = 6, UnitHammer = 7, UnitCount = 8;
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
        /// <summary>玩家之间是否互相挤占。关闭后自己的角色不会因为别人挤过来而被服务器纠正（NET-01）。</summary>
        public bool PlayerBodiesCollide = true;
        public int KillTarget = 0;
        public WeaponDef[] Weapons;
        public UnitDef[] Units;

        public int WildFaction { get { return Factions.Length; } }
        public int FactionCount { get { return Factions.Length + 1; } }

        public bool IsHostile(int a, int b)
        {
            if (Hostile != null) return Hostile[a, b];
            return a != b;
        }

        // ---------- 占位数值表 ----------
        public static WeaponDef[] DefaultWeapons()
        {
            var w = new WeaponDef[WeaponCount];
            w[WeaponSword] = new WeaponDef { Name = "sword",  Class = DamageClass.Melee,  Damage = 40f, HeavyDamage = 90f, HeavyCooldownSec = 1.1f, Range = 2.4f, CooldownSec = 0.45f, ProjectileSpeed = 0f,
                                // 连续挥砍时每 0.45 秒前冲 2.5 米、期间不能另外走动：约 5.6 米/秒，快过开火中的枪手，慢过转身就跑的枪手
                                FireStallSec = 0.30f, HeavyStallSec = 0.25f, FireMoveFactor = 0f, LungeMax = 2.5f, LungeCooldownSec = 0f, DodgeDistanceMul = 1.6f, Momentum = true, FinisherDodgeCdSec = 0.5f,
                                WindupSec = 0.12f, HeavyWindupSec = 0.25f };
            w[WeaponRifle] = new WeaponDef { Name = "rifle",  Class = DamageClass.Ranged, Damage = 14f, HeavyDamage = 45f, HeavyCooldownSec = 0.9f, HeatMax = 5, OverheatMultiplier = 2f, Range = 16f /* 攻击范围，占位（CMB-07）：约为场地的三分之一 */, CooldownSec = 0.25f, ProjectileSpeed = 60f,
                                // 可以持续扫射；开火期间移速减半；15 发打空或重击之后换弹
                                FireStallSec = 0.35f, HeavyStallSec = 0.35f, FireMoveFactor = 0.5f, MagSize = 15, ReloadSec = 1.5f,
                                WindupSec = 0.15f, HeavyWindupSec = 0.3f, BurstSkipsWindup = true, BurstMoveFactor = 0.3f };
            w[WeaponClaw] = new WeaponDef { Name = "claw",   Class = DamageClass.Melee,  Damage = 25f, Range = 2.0f, CooldownSec = 0.9f, ProjectileSpeed = 0f };
            w[WeaponBolter] = new WeaponDef { Name = "bolter", Class = DamageClass.Ranged, Damage = 12f, Range = 22f,  CooldownSec = 0.5f, ProjectileSpeed = 45f };
            // 激光枪：每 0.1 秒一次脉冲，起始约 30 点/秒，持续聚焦 3 秒升到 3 倍；持续输出时移速减半（CMB-02）；重击（横扫，GDD-02-R006.3）尚未实现
            w[WeaponLaser] = new WeaponDef { Name = "laser",  Class = DamageClass.Ranged, Damage = 3f, Range = 14f, CooldownSec = 0.1f, ProjectileSpeed = 0f, Hitscan = true, FocusSec = 3f, FocusMaxMul = 3f,
                                FireStallSec = 0.2f, FireMoveFactor = 0.5f, WindupSec = 0.2f, HeavyWindupSec = 0.35f, BurstSkipsWindup = true, BurstMoveFactor = 0.35f,
                                // 重击为横扫：打到面前扇形里的所有敌人，造成硬直（GDD-02-R006.3）
                                HeavyDamage = 20f, HeavyCooldownSec = 1.5f, HeavyStallSec = 0.4f, StaggerSec = 0.6f, SweepRange = 8f };
            // 榴弹炮：仅有轻击（GDD-02-R007.1）；出手原地停顿（CMB-03）；初速 18 米/秒，最远约 14 米
            w[WeaponGrenade] = new WeaponDef { Name = "grenade", Class = DamageClass.Ranged, Damage = 50f, Range = 16.5f, CooldownSec = 1.2f, ProjectileSpeed = 19.72f /* 同样的仰角落点远五分之一（CMB-24）：初速 18 × √1.2 */, MobaArcDistance = 8.5f /* 实际落点约 7.9 米，与其他视角 75 度高抛的落点一致（CMB-29） */, ArcGravity = 24f, BlastRadius = 2.5f, HighArcBonus = 0.5f,
                                FireStallSec = 0.4f, FireMoveFactor = 0f, WindupSec = 0.25f, WindupMoveFactor = 0.3f, StaggerSec = 0.4f /* 爆炸带冲击：炸到的人硬直（CMB-16） */ };
            // 双手锤：轻击带突进（CMB-20，用户 2026-12-08）；重击长按蓄力，蓄力期间移速 75%，蓄满命中造成硬直（GDD-02-R004）
            w[WeaponHammer] = new WeaponDef { Name = "hammer", Class = DamageClass.Melee, Damage = 70f, HeavyDamage = 135f /* 近战单次伤害上限是护盾的 45%（GDD-01-R009.1），再高也无效 */, HeavyCooldownSec = 0.7f, Range = 3.2f, CooldownSec = 0.55f, ProjectileSpeed = 0f,
                                FireStallSec = 0.35f, HeavyStallSec = 0.4f, FireMoveFactor = 0f, ChargeMaxSec = 1.2f, StaggerSec = 0.8f, DodgeDistanceMul = 1.3f, Momentum = true, WindupSec = 0.18f,
                                LungeMax = 2.5f, LungeCooldownSec = 0f /* 轻击带突进（CMB-20）；距离与剑相同，占位 */ };
            return w;
        }

        public static UnitDef[] DefaultUnits()
        {
            var u = new UnitDef[UnitCount];
            u[UnitRifle]       = new UnitDef { Name = "player-rifle", MaxShield = 300f, RegenPerSec = 6f, Speed = 6f,   Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponRifle };
            u[UnitSword]       = new UnitDef { Name = "player-sword", MaxShield = 300f, RegenPerSec = 6f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponSword };
            u[UnitMonster]     = new UnitDef { Name = "monster",      MaxShield = 160f, RegenPerSec = 2f, Speed = 4.5f, Radius = 0.6f,  SightRange = 25f, AggroRange = 20f, Weapon = WeaponClaw };
            u[UnitRobotMelee]  = new UnitDef { Name = "robot-melee",  MaxShield = 220f, RegenPerSec = 3f, Speed = 5f,   Radius = 0.55f, SightRange = 30f, AggroRange = 25f, Weapon = WeaponClaw };
            u[UnitRobotRanged] = new UnitDef { Name = "robot-ranged", MaxShield = 180f, RegenPerSec = 3f, Speed = 4.8f, Radius = 0.55f, SightRange = 30f, AggroRange = 28f, Weapon = WeaponBolter };
            u[UnitLaser]       = new UnitDef { Name = "player-laser",   MaxShield = 300f, RegenPerSec = 6f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponLaser };
            u[UnitGrenade]     = new UnitDef { Name = "player-grenade", MaxShield = 300f, RegenPerSec = 6f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponGrenade };
            u[UnitHammer]      = new UnitDef { Name = "player-hammer",  MaxShield = 300f, RegenPerSec = 6f, Speed = 6f, Radius = 0.45f, SightRange = 40f, AggroRange = 40f, Weapon = WeaponHammer };
            return u;
        }

        static MatchRuleSet Base(string name, float size)
        {
            return new MatchRuleSet { Name = name, ArenaSize = size, Weapons = DefaultWeapons(), Units = DefaultUnits() };
        }

        // ---------- 规则集的身份：名字 + MatchParams。按名字取规则集只有这一个入口 ----------
        public static readonly string[] Names =
        {
            "public-arena", "shell-arena", "mini-planet", "cylinder-arena", "arena-4v4", "arena-4v4v4v4", "raid-12v4", "zone-4v4", "zone-4v4-200robots", "zone-4v4-400robots",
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
                case "arena-4v4v4v4": return ArenaFourWay();
                case "raid-12v4": return Raid();
                case "zone-4v4": return ZonePvp();
                case "zone-4v4-200robots": return ZonePvpWorstCase();
                case "zone-4v4-400robots": return ZoneDouble();
                default: throw new ArgumentException("unknown rule set '" + name + "'. Known rule sets: " + string.Join(", ", Names));
            }
        }

        /// <summary>按名字和因局而变的量取规则集。服务器开局与客户端握手用的是这同一个函数。</summary>
        public static MatchRuleSet Create(string name, in MatchParams p)
        {
            var r = Create(name);
            r.Seed = p.Seed; r.Monsters = p.Monsters; r.DynamicJoin = p.DynamicJoin;
            r.LagCompMaxMs = p.LagCompMaxMs; r.RoundSec = p.RoundSec; r.RoundsPerTerrain = p.RoundsPerTerrain;
            return r;
        }

        /// <summary>这份规则集里因局而变的量的当前值。</summary>
        public MatchParams Params
        {
            get { return new MatchParams { Seed = Seed, Monsters = Monsters, DynamicJoin = DynamicJoin, LagCompMaxMs = LagCompMaxMs, RoundSec = RoundSec, RoundsPerTerrain = RoundsPerTerrain }; }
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
            r.PlayerBodiesCollide = false; // NET-01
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
            var sh = r.MakeShape();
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
}
