// 主动 PvE 对局的规则数值（V0.26.9，PVE-01 至 PVE-37）。全部是占位：取自原型 P1k 给负责人看过的数字，或在旁边写明理由。
// 逻辑在 Pve.cs（Simulation 的另一半）；这里只有数据。新增对局模式时换的是这份数据，不是逻辑（PVE-31）。
using System;

namespace StarStaker.Sim
{
    /// <summary>对局此刻处在哪一段。Swarm、Boss 是进行中；后三个是结局。</summary>
    public enum PvePhase : byte
    {
        None = 0,      // 没有开 PvE 对局
        Swarm = 1,     // 刷小怪与精英（产区 PvP：对局进行中）
        Boss = 2,      // 最后一段：首领在场
        Won = 3,       // 守方胜：首领被击杀，对局立即结束（PVE-01）；产区 PvP 是打掉对方的船、决战里全灭对方
        TimeUp = 4,    // 时间到：首领撤退，堡垒外墙随机损伤（PVE-01）。算防守方胜利（PVE-58）
        Lost = 5,      // 进攻的一方胜：堡垒的八个象限全部被毁（PvE）；产区 PvP 是外墙全毁、决战里守方被全灭
        Draw = 6,      // 平局：没有哪一方赢（双船：决战的时限到了还没有一方被全灭，TPL-R124、R125）。Winner 是 -1
    }

    /// <summary>地貌的招牌事件（WLD-114 至 117、PVE-13）。哪种地貌用哪一个，是 PveRules.Lands 里的数据。</summary>
    public enum ZoneEvent : byte { None = 0, Hurricane = 1, Sandworm = 2, Flood = 3, Tide = 4, RoofBreak = 5 }

    /// <summary>
    /// 一级文明的行为方式（PVE-10：文明等级改变的是行为，不是数值）。五级的内容是 V0.26.9 里的提案表；等级越高，前面各级的行为都保留。
    /// </summary>
    public sealed class CivBehaviour
    {
        public bool Shooters;             // 2 级起：出现投射角色，隔着十几米停下来射击建筑和玩家，不贴上来
        public bool Squads;               // 3 级起：成队进攻，一段时间内集中从同一侧的一段边界进来
        public bool TargetWeakest;        // 4 级起：找堡垒最薄弱的象限打
        public int EliteGroup = 1;        // 每次精英来的一队有几只：1 至 3 级两只一队（PVE-102：用户 2026-12-10“1-3级文明精英也应该成队来”），4 级起三只一队（PVE-79）；每队几只都是占位
        public int EliteSquads = 1;       // 每次来几队：5 级 2 队，各从一侧来（PVE-79：“数量更多的精英小队”；几队是占位）
        public bool AirGroundCoordinated; // 5 级：飞行的与地面的打同一个目标（不同种族合作，SPC-10）；之前飞行怪物各打各的，直奔堡垒中心
    }

    /// <summary>一种地貌在对局里的安排（WLD-96、97、101、114 至 117）。</summary>
    public sealed class LandMatchRules
    {
        public ZoneEvent Event;
        public float FlyerShare = 0.25f;          // 刷出的小怪里飞行的比例（原型：四分之一）
        public float FlyersFromSec = 0f;          // 这一秒之前不出飞行怪物（遗迹：破顶之后才有）
        public float GroundFromSec = 0f;          // 只在这两个时刻之间出地面怪物（群岛：退潮连通的那几分钟）
        public float GroundUntilSec = float.MaxValue;
    }

    /// <summary>堡垒（PVE-07、08）：一圈方形的围墙，四面各有一个门。按中心分成八个象限：东西 × 南北 × 上下两层，各有一份耐久（单位表里的 fortress-building）。</summary>
    public sealed class FortRules
    {
        public CommandRoomRules Command = new CommandRoomRules();   // 指挥室的室内（ARC-R354 起，CommandRoom.cs）
        public float HalfSize = 24f;        // 围墙外沿到中心的距离（米）
        public float WallThickness = 2f;
        public float WallHeight = 6f;       // 墙高；上下两层各一半
        public float GateHalfWidth = 3f;    // 四面正中各留一个门，半宽
        public float FlattenMargin = 8f;    // 把围墙以外这么宽的一圈地面也整平到中心的高度
        public float FlattenBlend = 16f;    // 再往外这么宽过渡回原来的地面
        public float WeakPointOutside = 4f; // “最薄弱的一栋”的进攻点：那栋建筑离中心最远的一角外这么远
        // 用哪一份内置蓝图（Blueprints.Fort）。pve-fort：方墙 + 一座能源设施 + 一座机器人车间（现有玩法，用户 2026-12-12 06:57）。
        // walls：只有那圈方墙（没有能源设施也没有车间：炮台不工作、不生产机器人）。walls-with-test-facilities：测试用，多三座没有功能的设施
        public string Layout = "pve-fort";
        // pve-fort 里两座设施的位置与尺寸（占位）：中心在对角线上离堡垒正中这么远（两个方向各这么多米）、半边长、高
        public float FacilityOffset = 11f, FacilityHalf = 3f, FacilityHeight = 4f;
        /// <summary>载具车间大门外自带的停车场（一个车位）的边长（米，占位；TPL-R44、R45“只需要一个车位，载具本身超限就超限”、TPL-R46 确认 6 米）。别的零件不能压它（FortParking）。</summary>
        public float ParkingSize = 6f;
        /// <summary>机器人车间大门外自带的展示位（站一台模特）的边长（米，占位；TPL-R49、R50“照停车场：门口自带一块，别的零件不能压”）。</summary>
        public float ShowcaseSize = 3f;
        // ---- 供电（统一架构 A3；数值都是占位）。电是“此刻的功率”：供电与耗电每个 tick 重新算，没有储电 ----
        public float EnergyOutput = 200f;   // 每座正在工作的能源设施的发电量（用户 2026-12-12 06:57：固定发电量，占位；能源动物与繁育到产区经营再接）。
                                            // 原来 100，建筑正好用完；ARC-R279（用户 2026-12-13 22:09“都按建议”）改成 200：建筑用 100，留 100 给开着的载具（ARC-R274）
        // 外墙上占位的炮台（每栋耗电 15）删掉了：ARC-R298 换成堡垒蓝图里的攻击组件，每件按 VehicleRules.Power 耗它那一栋的电（FortPower.PowerWanted）
        // 门（ARC-R305、R307 至 R309，用户 2026-12-14）：己方玩家、己方机器人走近自动开；看得见的敌人靠近就关（隐形的敌人看不见，可以跟着潜进去）
        public float DoorOpenReach = 3f;        // 占位：己方单位离门多近就开
        public float DoorEnemyReach = 10f;      // 占位：看得见的敌人离门多近就关
        public float DoorPower = 2f;            // 占位：一扇门耗多少电（会动的机关都耗电，ARC-R273）；断电、被渗透时门停在原样
        public float FloatRiseSpeed = 2f;       // 占位：来电以后升回去每秒这么多米（ARC-R403、R410）；坠落按 MatchRuleSet.Gravity
        public float FloatHealthShare = 0.25f;  // 占位：一件浮空组件自己的耐久是一栋建筑耐久的这么多（ARC-R409、R410）
        public float FloatNavClear = 3f;        // 浮空组抬过这么高，寻路就把它底下当空地（比人高，几何上的间隙）
        // 升降光柱（ARC-R400、R410）：数值都是占位
        public float ColumnSpeed = 6f;          // 每秒升降这么多米：在圈里站满 FloatHeight ÷ ColumnSpeed 秒就到另一头
        public float ColumnRadius = 1.5f;       // 圈的半径
        public float ColumnClear = 0.5f;        // 上面那一头要空出这么大的地方（比人的半径大一点；8 米的板上放了 6 米的设施，剩下 1 米宽的边正好站得下）
        public float ColumnReachY = 1.5f;       // 人的脚离那一头的高度差在这以内才算站在圈里（从底下走过、飞过去不算）
        public float EdgeStep = 1f;             // 守方站在浮着的堡垒上走到边上停住（ARC-R422）：下一步脚下比现在低了超过这么多（或没有地板了）就不让走。占位
        public float FloatHeight = 12f;         // 占位：浮空组件没定高度时浮在这么高，也是能定的最高（ARC-R436 高度由玩家在蓝图里定，R438 范围 3 到 12 米；原来的 ARC-R399“固定一个高度”被替换）
        public float FloatHeightMin = 3f, FloatHeightStep = 1f;   // 能定的最低高度、每一档多少米（ARC-R438“3 到 12 米，每档 1 米”）
        public float MechHoldSec = 1f;          // 占位：对局外堡垒上的机关自己来回动（ARC-R389），走到头停这么久再往回走
        public float ArmDeploySec = 0.6f;       // 占位：堡垒上的攻击组件从收着到展开要多久（ARC-R300“要有收起和展开”）；收起一样快
        public float ArmRetractDelaySec = 3f;   // 占位：附近没有敌人多久以后收起来
        public bool WeaponsFire = true;     // 堡垒上的攻击组件开不开火（测试用的开关：各看一件事的测试把它关掉）
        public float WorkshopPower = 40f;   // 每座机器人车间耗电
        public float EntertainmentPower = 30f;   // 每座娱乐设施耗电（NPC-09“娱乐设施耗电较高”；占位）。能源设施、指挥室、载具车间、港口、没有功能的设施自己不耗电
        /// <summary>一座设施自己耗多少电（粘在它上面的攻击组件、门另算；指挥室的传送门另算，FortPower.PowerWanted）。</summary>
        public float FacilityPower(FacilityKind kind)
        {
            if (kind == FacilityKind.Workshop) return WorkshopPower;
            return Facilities.Of(kind).Entertainment ? EntertainmentPower : 0f;
        }
        // ---- 把堡垒落到产区（ARC-R314 至 R318，用户 2026-12-14）：试验场与编辑器里不花，落到产区才从地主的仓库扣素材（BLD-17、20） ----
        // 每个零件花哪种素材、几份（ARC-R315“照载具的做法”：每种零件一种素材一个数量；素材是 MatchRuleSet.Materials 的序号；数字全是占位）。
        // 攻击组件与机关（载具类的零件）用 VehicleRules.CostMaterial/CostCount，与造车同一张表，不另记一份
        public int CostWallMaterial = 6, CostWallCount = 1;              // 外墙：蓝图里拼的每一件几何体 1 份普通素材（TPL-R31：用了几件是在蓝图编辑器里拼好的，对局里按件付）
        /// <summary>TPL-R28“外墙武器还是收普通素材，方便玩家起步……活动机关倒是可以用高级素材”：堡垒上的攻击组件、活动机关各收哪种素材（份数照造车的表）。</summary>
        public int CostArmMaterial = 6, CostMechanismMaterial = 7;
        public int CostDoorMaterial = 6, CostDoorCount = 1;              // 门（TPL-R25：和外墙一样收普通素材）
        // 功能设施，下标按 FacilityKind（Facilities.All 的次序）：没有功能的、能源设施、机器人车间、指挥室、载具车间、港口、酒吧、赌场、健身房、影院、庭院、神龛、黑市
        // TPL-R25“不要先定这么复杂的素材配方……就按我刚才说的来”（TPL-R19：普通素材造外墙，高级素材造设施）：外墙和门收普通素材（6），设施一律收高级素材（7）；不收首领部位材料
        public int[] CostFacilityMaterial = { 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7, 7 };
        public int[] CostFacilityCount = { 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2 };   // 设施：每件 2 份高级素材（占位）
        // 产区里不能建设的那片进攻方落点（WLD-52：沼泽或森林，贴着产区边缘，是 WLD-45“建造范围是整个产区”的例外）。
        // 地形里还没有这片沼泽、森林：先只是一块长方形（占位）——贴着离出生点最远的那条边，正对出生点，沿边 LandingWidth 米、往里 LandingDepth 米
        public float LandingWidth = 96f, LandingDepth = 48f;
        public float ZoneEdgeMargin = 8f;   // 零件离产区边缘至少这么远（占位：要比 EdgeBuffer 宽，人还能绕到墙外）
        public float PlaceSnap = 1f;        // 落地的位置吸附到这么大的格子（米，占位）
        // ---- 损伤与维修（ARC-R323 至 R331，用户 2026-12-14 09:28、09:41） ----
        public float RepairNearPerSec = 0.04f;   // R328：局内只有己方玩家在建筑附近才修，每秒恢复 4%（不会自动修）
        /// <summary>产区 PvP 的局内维修（D-G09“固定时间、不耗材”，TPL-R79 确认）：守方玩家站在旁边，一栋从零修到满用这么多秒，不花素材。25 秒是占位（和 PvE 的每秒 4% 一样快）。</summary>
        public float PvpRepairSec = 25f;
        public float RepairReach = 3f;           // “附近”：离这栋建筑的外包范围（水平）这么近（米，占位）
        public float RepairPriceScale = 1f;      // R325 按零件价钱的比例修：修回 x 成花价钱的 x 成 × 这个倍数（占位 1）
        /// <summary>开局时每栋的耐久（R324 打坏多少留多少）：逗号分隔，按建筑编号，0 到 1；空的是全满。服务器按产区存着的填（ZoneRepair.PerBuilding）。</summary>
        public string StartHealth = "";
        /// <summary>产区的供电计划（STN-R67 第 3 步：哪几栋关着、断电的先后；写法见 ZonePower.cs）。空的是没有计划：和以前逐项相同。服务器按产区存着的填。</summary>
        public string PowerPlan = "";
        /// <summary>对局开着时地主改了供电计划（STN-R118.2“当场生效，只不过是一个电力系统重启的过程”）：重启要多少秒（占位）。这段时间不浮空的建筑都断电。</summary>
        public float PowerRestartSec = 3f;
        /// <summary>
        /// 土著的那几块零件（TPL-R55：进攻占领有土著堡垒的无主产区）：布局里排在最前面的这么多块是土著堡垒的，玩家当场建的接在后面。
        /// 用到这几块零件的建筑归土著（Terrain.FortBuildingIsNative）；0 是整座都归守方玩家（别的对局都是 0）。
        /// </summary>
        public int NativeParts = 0;
        /// <summary>开局时从地主仓库带进来、局内维修能花的素材（R329）：逗号分隔，按素材序号；空的是没有（局内修不了）。</summary>

    }

    /// <summary>能源动物（PVE-12、SPC-18 至 21；数值是原型 P1k 的占位）。</summary>
    public sealed class AnimalRules
    {
        public int MaxAlive = 4;
        public float FirstSec = 45f;                         // 开局后多久出现第一只
        public float EveryMinSec = 60f, EveryMaxSec = 120f;  // 之后每隔这么久一只
        public float HighShare = 1f / 3f;                    // 高级的比例
        public float SpawnDistMin = 40f, SpawnDistMax = 80f; // 出现在某名玩家周围这么远的地方
        public float FleeRange = 25f;                        // 玩家进到这么近它就跑
        public float FollowRange = 6f;                       // “紧跟”：离它不超过这么远
        public float LowNeedMinSec = 10f, LowNeedMaxSec = 15f;   // 低级要紧跟这么久（PVE-12）
        public float HighNeedMinSec = 15f, HighNeedMaxSec = 20f; // 高级
        public float LoseMul = 2f;                           // 跟丢了，进度按这个倍率掉
        public float LifeSec = 120f;                         // 这么久没被抓到就离开
        public float EdgeMargin = 5f;
    }

    public sealed class PveRules
    {
        /// <summary>这份规则集有没有 PvE 对局（pve-zone 有）。</summary>
        public bool Enabled;
        /// <summary>
        /// 堡垒的总耐久，平均分给每一栋建筑（ARC-R44）。64000 是换成“按栋”之前八个象限各 8000 的总和（PVE-70），先保持不变（ARC-R46），占位。
        /// </summary>
        public float FortHealth = 64000f;
        public float NativeFortHealth = 64000f;   // 土著堡垒的总耐久（TPL-R58：土著自己的一份，按土著的栋数平摊）；占位，和玩家的一样
        /// <summary>这一局的文明等级（MatchParams.CivLevel）。0：没有土著，不开对局。</summary>
        public int CivLevel;
        public bool Active { get { return Enabled && (CivLevel > 0 || Pvp); } }
        /// <summary>
        /// 产区 PvP（TPL-R10 至 R12、R78；V0.27.6 第九十一节）：进攻的是这个玩家阵营，不是土著；-1 是 PvE（进攻的是土著）。
        /// 产区 PvP 和 PvE 是同一套产区对局（同一座按归属分的堡垒、同一艘船、同一个结束出口）：不同的只有“进攻的是谁”和由它带出来的几条规矩（Pve.Pvp.cs）。
        /// </summary>
        public int Attackers = -1;
        public bool Pvp { get { return Attackers >= 0; } }
        // 产区 PvP 进攻方船边的固定复活点（TPL-R80、R81；个数和位置都是占位）：几个；离船心这么远；每个点带这么大一圈安全区（守方没有指挥室的堡垒，中心那一圈也是这么大）；
        // 复活时去附近（这么多米内）对方玩家最少的那一个
        public int PvpSpawnPoints = 3;
        public float PvpShipSpawnRing = 10f, PvpSpawnSafeRadius = 4f, PvpSpawnQuietRadius = 15f;
        /// <summary>产区 PvP 的决战最多打多久（秒）：到点还没有一方被全灭，算守方赢（TPL-R99；5 分钟是用户举的数）。</summary>
        public float PvpShowdownSec = 300f;
        // 决战的时限到了、没有一方被全灭：false 是守方赢（产区 PvP，TPL-R99：进攻方没拿下）；true 是平局（双船：没有守方，TPL-R125）。
        // 决战里同一步双方都被全灭也照这一条（产区 PvP 守方赢，TPL-R11 第 4 条；双船平局）
        public bool PvpTimeoutDraw;
        /// <summary>这一局把仓库带进来、能当场花素材（建、摆、造、修）：所有 PvE 对局（TPL-R34“所有pve对局都需要把仓库带进对局，PvP 是禁用仓库的”）。</summary>
        public bool Warehouse { get { return Active && !Pvp; } }
        /// <summary>
        /// 这个产区有没有主人（ARC-R319，用户 2026-12-14：“没捡的归产区地主，产区不属于任何玩家的话没捡的就消失”）：守方胜时地上没捡的素材与装备送进地主的仓库（EQP-65.6）；
        /// 没有主人时消失。服务器给不是谁的产区的房间（内置堡垒、fort= 选的那一座）设成 false；默认 true（自己的产区、离线的自动对局）。
        /// </summary>
        public bool HasLandlord = true;
        /// <summary>
        /// 守方有一艘运输船停在场上（占领无主产区的那一局，STN-R56“玩家只有一个飞船”、TPL-R16“运输船被土著打掉算占领失败”）：
        /// 一队共用一艘，人在船边出生、复活；它有血量、没有自卫能力，土著会打它，被打掉这一局就输了。
        /// </summary>
        public bool Ship;
        /// <summary>那艘船归哪个玩家阵营（第九十一节第 3 条）：占领局里归玩家（守方），产区 PvP 里归进攻方。船被打掉，输的是它的主人。</summary>
        public int ShipFaction;
        /// <summary>
        /// 对等的坐船 PvP（双船；TPL-R124“双船按产区来，只是排除堡垒建筑的条件”，V0.27.6 第一百四十四、一百四十七节）：两边各一艘船、各记归属，谁都没有堡垒。
        /// 这一套里的“守方”“进攻方”在这种对局里只是 0 方、1 方的叫法（没有攻守）。
        /// </summary>
        public bool ShipEachSide;
        /// <summary>
        /// 战术小队（产区 PvP 那一套上的第三张表，TPL-R131；V0.27.6 第一百五十四节）：中场有一面旗，累计占满 Squad.FlagHoldSec 的一方直接赢（SQD-04；圈的大小是 Squad.FlagRadius）。
        /// </summary>
        public bool PvpFlag;
        /// <summary>进场时每人发这么多个肉鸽升级道具，升哪一项自己选（SQD-02；TPL-R78“没有机器人的 PvP 模式是进场就给固定数量的肉鸽元素让玩家自己选择升级”）。0：不发（肉鸽靠机器人掉）。</summary>
        public int PvpUpgradeItems;
        /// <summary>f 方有没有自己的运输船：占领局的玩家、产区 PvP 的进攻方、双船的两边。坐船来的一方在自己船边出生、复活，运兵舱只能投在己方单位附近（没有车间可走出来）。</summary>
        public bool HasShip(int f) { return Ship && (ShipEachSide || f == ShipFaction); }
        /// <summary>运输船周围这么多米算守方的安全区（TPL-R23“还是给30秒无敌吧，和安全区逻辑一样”）：在船边入场、复活后这一圈里无敌，时限是 SafeInvulnSec；走出去、时间到就没有了；无敌时不能出手。</summary>
        public float ShipSafeRadius = 12f;
        /// <summary>地主小队的人数（MatchParams.Party，PVE-63）：全员入场时开战，开战后不再接受加入（PVE-51）。</summary>
        public int Party;
        public CivBehaviour Behaviour { get { return Civ[CivLevel]; } }

        // ---- 节奏（PVE-01；原型 P1k 的占位）----
        public float MatchSec = 900f;          // 一局 15 分钟
        public bool Timed = true;              // false：不限时，MatchSec 到了也不 TimeUp（有土著堡垒的占领局，TPL-R55“不限时，只有船被打掉才算输”）
        public float EliteEverySec = 180f;     // 精英每 3 分钟一只
        public float BossLastSec = 180f;       // 最后 3 分钟出首领
        public float AloftRangeMargin = 0.9f;  // 远程土著打空中的建筑：走到“直线距离不超过射程的这么多”才开火（留一点余量，子弹到头之前打得到）。占位
        public float SwarmEntryDist = 0f;      // 地面小怪登场的地方：0 是地图边界（正式玩法）；大于 0 是离堡垒中心这么远的一圈上（只有演示场景用，不用等它们走过整张图）
        public float SpawnBasePerSec = 1.5f;   // 开局每秒刷这么多只
        public float SpawnRampPerMin = 1.2f;   // 每过一分钟，每秒多刷这么多只
        // 小怪的刷新速度随地主小队的人数变（PVE-84，占位）：上面两个数是 4 人时的；人少时乘这个比例。此前不随人数变，单人对局面对的是 4 人份的怪
        public float SpawnMul1 = 0.4f, SpawnMul2 = 0.6f, SpawnMul3 = 0.8f, SpawnMul4 = 1f;
        public float SpawnMul(int party) { return party <= 1 ? SpawnMul1 : party == 2 ? SpawnMul2 : party == 3 ? SpawnMul3 : SpawnMul4; }
        public int MaxMonsters = 320;          // 小怪同时在场的上限（4 人份）
        /// <summary>
        /// 这一局小怪同时在场的上限：随小队人数变，比例和刷新量用同一组（SpawnMul，PVE-126）。
        /// 只让刷新量随人数变不够：刷新量远大于打得掉的量，在场数一直顶在上限，单人面对的仍是 4 人份的怪潮。
        /// </summary>
        public int MonsterCap { get { return Math.Max(1, (int)Math.Round(MaxMonsters * SpawnMul(Party))); } }
        public float SlotReuseSec = 2f;        // 被打掉的怪物，过这么久它的实体编号才给新刷的用（还锁着它的弹道先飞完）
        // 有土著堡垒的占领局的驻军（TPL-R57 第 4 条“先用建议的数字占位”；NativeGarrison.cs）：按文明等级（下标是等级），4 人份，含守指挥室的那一只首领；
        // 人少照 SpawnMul 打折（TPL-R68）；首领以外精英占几成，其余按 ShooterShare 分小怪、射手
        public int[] GarrisonByCiv = { 0, 0, 0, 0, 12, 20 };
        public float GarrisonEliteShare = 0.2f;
        public float ShooterShare = 0.25f;     // 2 级文明起：地面小怪里投射角色的比例
        public float SpawnEdgeInset = 2f;      // 怪物出现在离产区边界这么远的地方（WLD-46）
        public int SpawnTries = 10;            // 地面怪物的出生点要走得到堡垒：最多试这么多个位置
        public float RematchAfterSec = 20f;    // 对局结束后过这么久，服务器自动再开一局（换一个随机种子，在场的人原样入场）。0：不自动再开
        public float HeavyEntryDist = 0f;      // 大于 0：精英与首领不从边界来，直接在离堡垒这么远的地方登场（测试用：不必等它走完半张图）。0：照常
        // 机器人出手的伤害倍率，按打的是什么分两个数（调平衡的旋钮，V0.27.6 第一百三十六节）：打人和别的单位、打建筑。默认 1，只有产区 PvP 的模版改它
        public float RobotVsUnitMul = 1f, RobotVsBuildingMul = 1f;
        // 名单里的机器人（玩家造出来带进对局的，强化没强化都算）护盾上限的底子是临时机器人的这么多倍；强化的再照护盾词条往上加（TPL-R118、R119）。只有产区 PvP 的模版改它
        public float ForgedRobotShield = 1f;
        public float PvpTestLandingDist = 0f;  // 测试用（大于 0）：产区 PvP 进攻方的船不落在进攻方落点，落在堡垒西边外墙外这么远的地方——一进局投舱就能打起来，不用走半张图。0：照常
        public float LandingDist = 120f;       // 精英与首领：从边界没有陆路可走（群岛涨潮时）就在离堡垒这么远、走得到的地方登场
        public float WallStandOff = 3f;     // 外墙挨打时机器人去守的位置：那一格墙朝外这么远（占位，PVE-124）
        public int SquadSize = 6;              // 3 级文明起：小怪攒够这么多只才一起进场，算一个小队（PVE-111；占位）
        public float SquadSpreadM = 6f;        // 一个小队进场时散开的半宽（米；占位）
        public float SquadChaseDist = 18f;     // 成队的小怪追玩家，离开始追的地方超过这么远就放弃（PVE-114：“小队的追击范围不需要太大”；占位）
        public float SquadNoticeDist = 12f;    // 成队的小怪要玩家近到这么远才盯上他（不成队的按单位自己的 AggroRange）；占位
        public float SquadGiveUpSec = 6f;      // 放弃之后这么久不再追玩家，回去干原来的事（占位）
        public float SquadCentreFrac = 0.7f;   // 这一段的中心在那条边上的位置范围（-1 到 1 里的 ±这么多）
        public float RetreatDamageMinFrac = 0.1f, RetreatDamageMaxFrac = 0.5f; // 时间到、首领撤退时：还在的每个象限损失这么大比例的满耐久（随机）
        // 精英小队随地主小队的人数变（PVE-82；按人数 0 到 4 取，0 不用）：2 人时队数不变、每队多 1 只；3 人时队数翻倍、每队只数不变；4 人时队数翻倍、每队多 1 只
        public int[] PartySquadMul = { 1, 1, 1, 2, 2 };
        public int[] PartyEliteExtra = { 0, 0, 1, 0, 1 };
        public int Defenders = 0;              // 守方：堡垒属于这个玩家阵营
        public float SiegeApproach = 30f;      // 土著离要拆的墙不到这么远时，不再跟着寻路场走，直接朝最近的那格墙去
        public float HurricaneEdgeSpread = 8f; // 被吹到边缘的落点散布在这么大的范围里（避开深水与崖壁）
        public float LandingSpread = 4f;       // 被洪水冲到出口、能源动物出现时，落点同样在这么大的范围里找空地
        public float SiegeReach = 0.8f;        // 近战拆墙：武器距离加身体半径之外再放宽这么多（墙格是 1 米见方，量到格子中心）
        public BossRules Boss = new BossRules();
        public float BrokenPartDamageMul = 1.3f; // PVE-93、PVE-96：打已经被破坏的部位的伤害倍率。用户定在 1.25 到 1.35 之间（参照《怪物猎人》），取中间的 1.3
        /// <summary>精英与首领从这一级文明起带副武器（PVE-107：用户 2026-12-10“土著小怪不带副武器，精英怪和boss在4级文明以后开始带副武器”）；套装随机并搭配这种副武器（EQP-09）。</summary>
        public int NpcSecondaryFromCiv = 4;
        // 首领小队（PVE-105，用户 2026-12-10“文明5级的首领改成小队”“4级仍是1只”；只数 2026-12-11“boss小队2-4只根据测试结果而定”）
        public int BossSquadFromCiv = 5;     // 从这一级文明起首领是小队
        public int BossSquad = 2;            // 小队几只。占位：2 到 4 之间，按测试结果定
        public int BossSquadMax = 4;         // 最多几只（预留实体用）
        /// <summary>3 级文明起土著带肉鸽等级（PVE-110：用户 2026-12-10；4 级以上 3 级来自旧档摘要，3 级文明的 1 级是占位）。作用在出手间隔、射程与近战距离、追踪（远程锁定、近战吸能）上，与玩家同一套算法。</summary>
        public int NativeRogLevel3 = 1, NativeRogLevel4 = 3, NativeRogLevel5 = 3;
        /// <summary>这一局土著的肉鸽等级（三个维度同一个数）：1、2 级文明没有（PVE-110）。</summary>
        public int NativeRog { get { return CivLevel == 3 ? NativeRogLevel3 : CivLevel == 4 ? NativeRogLevel4 : CivLevel >= 5 ? NativeRogLevel5 : 0; } }
        /// <summary>土著远程的“追踪”：每一级让一发弹道有这么大的概率锁定目标（锁定的弹道会追人，掩体挡得住、闪避躲得开）。占位。</summary>
        public float NativeLockPerLevel = 0.17f;
        public float NpcBarrierWithin = 8f;   // 占位：目标进到这么近，带屏障的精英才立屏障
        /// <summary>
        /// 首领的护盾随小队人数变（PVE-97：四人打得最快，人少则削弱血量）：一人、两人、三人时是四人的多少倍；单位表里写的是四人的血量。默认都是 1（不变），候选值在 tuning/pve-candidate.txt。
        /// 精英不用这个：精英按人数加数量（PVE-82），血量不变，本来就该被堡垒武器很快打死（PVE-100）。
        /// </summary>
        public float BossShieldMul1 = 1f, BossShieldMul2 = 1f, BossShieldMul3 = 1f;
        /// <summary>这一局里单位 unit 的护盾倍率。</summary>
        public float PartyShield(int unit)
        {
            if (!Active || !IsBoss(unit)) return 1f;
            return Party <= 1 ? BossShieldMul1 : Party == 2 ? BossShieldMul2 : Party == 3 ? BossShieldMul3 : 1f;
        }
        /// <summary>首领在离堡垒这么远的地方登场（PVE-101、PVE-106：用户 2026-12-10“boss刷新位置再近一点，给玩家更多攻击时间”）。40 米是占位；0：从地图边界走进来。</summary>
        public float BossEntryDist = 40f;
        /// <summary>没有玩家指令的 PvE 机器人的追踪范围（ARC-R469）：只打离己方信标“堡垒半边长 + 这么多”以内的目标。占位 30 米；0：不限。</summary>
        public float RobotLeashOutside = 30f;
        public float PartHitSlack = 0.5f;      // 范围攻击（爆炸、横扫、机器人与怪物的近战）记到哪个部位：离攻击点最近、且不超过“部位半径 + 这么多”的那个
        public int StateEverySnapshots = 6;    // 对局状态（时钟、象限耐久、首领部位等）每这么多次快照带一次（每秒 5 次）

        public int NativeGrunt = MatchRuleSet.UnitNativeGrunt, NativeFlyer = MatchRuleSet.UnitNativeFlyer, NativeShooter = MatchRuleSet.UnitNativeShooter,
                   NativeElite = MatchRuleSet.UnitNativeElite, NativeBoss = MatchRuleSet.UnitNativeBoss, NativeBossGiant = MatchRuleSet.UnitNativeBossGiant;
        /// <summary>是不是首领（没巨大化的和巨大化以后的都算，ARC-R461）。</summary>
        public bool IsBoss(int unit) { return unit == NativeBoss || unit == NativeBossGiant; }

        /// <summary>文明 0 到 5 级（0 级是占位，不开对局）。</summary>
        public CivBehaviour[] Civ =
        {
            new CivBehaviour(),
            new CivBehaviour { EliteGroup = 2 },
            new CivBehaviour { Shooters = true, EliteGroup = 2 },
            new CivBehaviour { Shooters = true, Squads = true, EliteGroup = 2 },
            new CivBehaviour { Shooters = true, Squads = true, TargetWeakest = true, EliteGroup = 3 },
            new CivBehaviour { Shooters = true, Squads = true, TargetWeakest = true, EliteGroup = 3, EliteSquads = 2, AirGroundCoordinated = true },
        };

        /// <summary>按 Landform 的数值取。平地没有招牌事件。</summary>
        public LandMatchRules[] Lands =
        {
            new LandMatchRules { Event = ZoneEvent.None },                                             // Flat
            new LandMatchRules { Event = ZoneEvent.Hurricane },                                        // Plain（WLD-114）
            new LandMatchRules { Event = ZoneEvent.Sandworm },                                         // Desert（WLD-76、81 至 83）
            new LandMatchRules { Event = ZoneEvent.Flood },                                            // Canyon（WLD-115）
            new LandMatchRules { Event = ZoneEvent.Tide, FlyerShare = 0.25f },                         // Archipelago（WLD-96、116）：平时只有飞行怪物；地面怪物的时间窗是退潮那一段，由 MatchRuleSet.PveZone 按潮汐的数值填
            new LandMatchRules { Event = ZoneEvent.RoofBreak, FlyersFromSec = 600f },                  // Ruins（WLD-97、117）：破顶之前只有地面怪物
        };

        public FortRules Fort = new FortRules();
        /// <summary>有土著堡垒的占领局（TPL-R03、R55）：开局就立着土著的堡垒（Fort 的前 NativeParts 块零件归土著）。各处问“是不是这种局”都用它。</summary>
        public bool HasNativeFort { get { return Fort.NativeParts > 0; } }
        /// <summary>对局里当场建造（TPL-R15，FortBuild.cs）。</summary>
        public BuildRules Build = new BuildRules();
        public AnimalRules Animals = new AnimalRules();

        // ---- 地貌事件的数值（原型 P1g、P1k 的占位）----
        /// <summary>被这种事件卷走要多久到落点（期间不能行动）：飓风是先转再抛，水是 DisplaceSec。</summary>
        public float CarrySec(ZoneEvent cause) { return cause == ZoneEvent.Hurricane ? HurricaneSpinSec + HurricaneThrowSec : DisplaceSec; }
        public float DisplaceSec = 2f;            // 被飓风卷走、被水冲走要这么久到目的地；期间不能行动，不掉护盾、不计死亡（PVE-55、61）
        public float WaterStep = 0.25f;           // 水位按这么大的台阶变化（米）：每变一次寻路格要重算一遍，不能每个 tick 都变
        // 飓风（平原，WLD-114）：每 3 分钟一次，路线随机；没躲好的被吹到产区边缘，没有伤害；经过堡垒时拆墙
        public float HurricaneEverySec = 180f, HurricaneRadius = 18f, HurricaneSpeed = 20f;
        public float HurricanePathFrac = 1.3f;    // 起点、终点在离地图中心“半边长 × 这么多”的圆上
        public float HurricaneTurnRad = 0.8f;     // 终点大致在起点的正对面，左右偏这么多弧度以内
        public float ShelterDist = 6f;            // PVE-09：离任何墙（堡垒、残墙、石桥）这么近算躲好了
        public float HurricaneEdgeInset = 3f;     // 吹到离边界这么远的地方
        // 被飓风卷走的过程（PVE-127，用户 2026-12-10：“在飓风里被吹2秒然后被抛出去”）：先在风里转 HurricaneSpinSec，再用 HurricaneThrowSec 被抛到落点
        public float HurricaneSpinSec = 2f;
        public float HurricaneThrowSec = 1f;      // 占位
        public float HurricaneFortDps = 20f;      // 飓风罩住堡垒时，每个还在的象限每秒掉这么多耐久
        // 沙虫（沙漠，WLD-76、81 至 83）：每 45 秒一轮，先有 10 秒沙面隆起的预兆，再用 6 秒穿过一段流沙带；碰到的不分敌我都被吃掉，飞在上空的没事
        public float WormCycleSec = 45f, WormWarnSec = 10f, WormPassSec = 6f;
        public float WormStretch = 70f;           // 这一轮经过的那一段流沙带的半长
        public float WormBody = 48f, WormHead = 6f; // 虫头前方这么远、身后这么长的范围内都算碰到
        public float WormAirClear = 0.5f;         // 脚底离地超过这么高算在上空
        public float WormDamage = 100000f;        // 一口吃掉：远大于任何单位的血量
        public float WormBossFraction = 0.25f;    // 首领被咬一口扣总血量的这个比例，每一轮沙虫只咬一次；剩余血量不够就死（PVE-59）
        // 暴雨（峡谷，WLD-115）：第 10 分钟所有人被冲到峡谷出口；谷底的水位涨起来又退下去
        public float FloodAtSec = 600f, FloodRiseSec = 10f, FloodHoldUntilSec = 660f, FloodFallUntilSec = 680f, FloodRise = 1.2f;
        public float FloodMouthInset = 12f, FloodMouthSpread = 25f; // 冲到离出口一侧的边界这么远、再随机往里这么多
        public float FloodBankOffset = 8f, FloodBankSpread = 6f;    // 落点在峡谷中线旁边这么远
        // 破顶（遗迹，WLD-117）：第 10 分钟顶部破裂，飞行怪物从破口涌入；落石砸伤破口下面的所有单位（落石是自行决定的占位）
        // 破顶的时刻就是 Lands 里遗迹的 FlyersFromSec（一个数，不写两遍）
        public float RoofBreakRadius = 12f;         // 破顶特效的范围（只用于显示，PVE-60）
    }
    /// <summary>首领动作模组里不跟着哪一种首领走的数（ARC-R452）。招式自己的数在 BossBody 上。</summary>
    public sealed class BossRules
    {
        // 巨大化（ARC-R461、R472、R474 至 R477）：血量降到 GrowAt 开始读条 GrowCastSec 秒；打断要 GrowHitsBase + GrowHitsPerPlayer × 人数 次；巨大化时剩余时间补足到 GrowMatchSec。GrowAt = 0：不巨大化
        public float GrowAt = 0.1f, GrowCastSec = 5f, GrowHitGapSec = 0.25f, GrowMatchSec = 480f;
        public float GrowPushbackSec = 0.5f;   // 占位：读条中被玩家命中一次回退这么多秒（ARC-R484）
        public int GrowHitsBase = 2, GrowHitsPerPlayer = 2;
        public int GrowMax = 3;   // 首领小队里最多这么多只巨大化：最后剩下的这么多只才有巨大化的能力（ARC-R498）
        // 卡肉（ARC-R458、R471，数值占位，沿用第一百六十五节画面卡肉的那几个数）。HitStopMaxSec = 0：不卡
        public float HitStopBaseSec = 0.05f, HitStopPerDamage = 0.0012f, HitStopMinSec = 0.06f, HitStopMaxSec = 0.18f, HitStopArmourMul = 1.3f, HitStopVehicleMaxSec = 0.09f;
        public float TripSec = 4f, TripGrow = 1.5f;   // 占位：腿被打倒一次倒地几秒；之后这条腿的门槛乘这么多（ARC-R473）
        public float PartScale = 1f;          // 部位破坏、断裂要累计的量再乘这么多（平时是 1；测试情况里调小，几刀就破，好看护甲掉落与断尾）
        public float GripSpeed = 8f;          // 占位：首领身上的方块一下动得比这快（米每秒），站在上面的带不住、留在原地（ARC-R517）；平常走路每秒 3 米、转身每秒 90 度带得住
        public float GroundedWithin = 0.4f;   // 占位：脚离地面不超过这么多算“踩在地上”（踩踏的震波只打这样的；跳起来躲得开）
        public float StrikeFromHeight = 4f;   // 占位：招式打不打得到，看从首领身体这么高的地方到目标之间有没有东西挡着（外墙 6 米高，挡得住）
    }
}
