// 对局规则集（TDD-05 A2）：一场对局的规则由数据描述，不按模式写分支。
// 标注“占位”的数值都是 TEST_PENDING 的占位参数，不得写回规则库（P0-PLAN 第三节）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class MatchRuleSet
    {
        public string Name = "unnamed";
        public int Seed = 1;
        public int TickHz = 30;                    // P0-PLAN：30Hz 权威 tick
        public float ArenaSize = 200f;             // 占位
        public float WallDensity = 0.004f;         // 占位：每格生成墙段的概率
        /// <summary>对局结束后过多久服务器自动再开一局（主动 PvE、战术小队各有自己的数值；其余玩法不自动开）。</summary>
        public float RematchAfterSec { get { return Pve.Active ? Pve.RematchAfterSec : 0f; } }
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
        public float FormationGap = 2f;            // 阵型里相邻两台之间（两台的半径之外）空几米（STN-R100 确认的占位，Formations.cs）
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
        public bool PlayersUnhurtForTest;          // 测试开关：玩家什么伤害都不受，照样能出手（用户 2026-12-18“有必要的话让玩家无敌来打完”）；正式规则集都不开
        public float RoundSec = 0f;                // 回合长度（ARE-06）；0 为不分回合
        public int RoundsPerTerrain = 0;           // 每多少个回合轮换地形（MAP-04）；0 为不轮换
        public string[] TerrainTemplates;          // 地形模板（MAP-02）；为空时用随机墙段
        // ---- 产区地图（WLD-74 起）：地形由（地貌、边长 ArenaSize、种子）生成，服务器与客户端各自生成同一张 ----
        public bool LandformTerrain;               // 地形来自地貌生成（Terrain.LoadLandform），不用模板与随机墙段
        /// <summary>地貌生成半张、另一半对称（GroundKind.Mirrored：小队、双船）：每局按种子从 Squad.Landforms 里挑一种，旗、两艘船、船边的出生点和掩体由场地定（SquadGround.cs）。</summary>
        public bool MirroredGround;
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
        /// <summary>坐运输船来的玩法（游历产区，STN-R33 起）：人出现在停着的运输船旁边，走回船边或港口才能离开。船停在哪由场地定（Terrain.ShipLanding，Terrain.Landing.cs）。</summary>
        public bool ArriveByShip;
        /// <summary>
        /// 游历（TPL-R43：“游历是产区未进入PVE或PVP对局时，地主和其他玩家可以看到的产区状态”）：没有对局，但看得到这一号产区的停车场
        /// （车位上停着一台、按交互键选车、谁都能开，TPL-R44）和机器人车间门口展示位上的模特（TPL-R50）。给停车场留载具位；机器人收着（TPL-R49），不造车。
        /// </summary>
        public bool ShowsZoneKeeps;
        public bool StationCageBare;               // 基线对局用（STN-R27）：进笼子不给满级肉鸽——不穿装备、肉鸽 0 级的八角笼就是手感基线
        public bool Trade;                         // 这一局里玩家之间能面对面交易（STN-R72.4）：空间站和游历；对局里不能
        public float TradeReach = 5f;              // 交易的两个人最远隔多少米；走远了取消（先定第 6 条）
        public int TradeSlots = 6, TradeStack = 100; // 一方的交易窗口有几个格子、一格素材最多几个（STN-R78“素材按堆，每堆100个，每次交易只有6个格子，和魔兽世界一样”）；一件装备占一格，钱不占格子、没有上限
        public bool StationCage;                   // 空间站：访客走进公共大厅的八角笼就换成红方或蓝方，出来换回访客（STN-R15，Simulation.Station.cs）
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
                         UnitNativeGrunt = 8, UnitNativeFlyer = 9, UnitNativeShooter = 10, UnitNativeElite = 11, UnitNativeBoss = 12, UnitAnimalLow = 13, UnitAnimalHigh = 14, UnitFortBuilding = 15, UnitShip = 16, UnitCar = 17, UnitNativeBossGiant = 18, UnitNativeBuilding = 19 /* 土著堡垒的一栋（TPL-R58）：血量是土著自己的一份，不和玩家的建筑平摊 */, UnitCount = 20;   // 18：巨大化以后的首领（ARC-R461、R464）——方块体、部位、动作模组都在它身上；12 是没巨大化的首领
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
        public string[] Materials = (string[])AllMaterials.Clone();
        /// <summary>游戏里一共有哪些素材（仓库按它存）。空间站的规则里 Materials 是空的（站里不掉素材），所以和仓库有关的（面对面交易）看这一份。</summary>
        public static readonly string[] AllMaterials = { "native-crest", "native-shell", "native-claw", "native-greave", "native-tail-scale", "native-tail", "native-hide", "native-core", "native-heart" };
        /// <summary>
        /// 各种素材是哪一类（TPL-R19、R20“素材命名和分类以这次为准”）：普通（小怪掉，建造外墙）、高级（小怪少量掉、精英掉，建造核心设施）、
        /// 稀有（首领掉，造载具驾驶杆和机器人核心）、首领部位材料（首领被破坏的部位掉，造 PvP 机器人的强化素材）。以后还有远征、团队副本的素材。
        /// </summary>
        public MaterialClass[] MaterialClasses = { MaterialClass.BossPart, MaterialClass.BossPart, MaterialClass.BossPart, MaterialClass.BossPart, MaterialClass.BossPart, MaterialClass.BossPart, MaterialClass.Common, MaterialClass.Advanced, MaterialClass.Rare };
        /// <summary>各种素材的稀有程度（0 到 3，地上的光柱按它分颜色，PVE-128“素材也要根据稀有程度发出不同的光柱”；占位）：小怪的皮 0，核心 1，首领的部位 2，斩下的尾巴 3。</summary>
        public byte[] MaterialRarity = { 2, 2, 2, 2, 2, 3, 0, 1, 3 };
        public const int MatCrest = 0, MatShell = 1, MatClaw = 2, MatGreave = 3, MatTailScale = 4, MatTail = 5,
                         MatHide = 6,  // 普通素材：小怪按概率掉（占位，PVE-75；TPL-R19）
                         MatCore = 7,  // 高级素材：小怪小概率掉、精英必掉（TPL-R19；r389 以前的注释把它叫成了稀有素材）
                         MatHeart = 8; // 稀有素材：首领倒下时掉（TPL-R19）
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

    }

    /// <summary>载具试验场（ARC-R229、R230）：停着的载具用哪个单位（规则集里由蓝图算出来的那些，MatchRuleSet.VehicleYard）、停在哪。</summary>
    public sealed class YardRules
    {
        public bool Enabled;
        public short[] Units = new short[0];
        public Vec2[] Parks = new Vec2[0];
    }
}
