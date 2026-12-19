// 线上协议（二进制，小端）。服务器与客户端共用这一份编解码。
using System;
using System.Collections.Generic;
using System.Text;

namespace StarStaker.Sim.Net
{
    /// <summary>收到的消息不符合协议（太短、太长、编号越界、次序不对）。读的一方一律抛它，不猜、不截断、不跳过。</summary>
    public sealed class ProtocolException : Exception
    {
        public ProtocolException(string message) : base(message) { }
    }

    public static partial class Proto
    {
        public const byte Version = 129;   // v129 小队的旗随产区 PvP 的复活点那一段下发（每方累计占了几秒、谁在占；Pve.PvpFlag）；v128 产区 PvP 进了决战安全区失效（TPL-R99）：人的运动两端算的要一样；v127 产区 PvP 的复活点随成长那一段下发（自己选复活点，TPL-R80）；v126 安全区里按攻击就解除无敌、照常出手（TPL-R83）：人的运动两端算的要一样；另有产区 PvP 的规则集 pvp-zone（r442 至 r442c）。 v125 有土著堡垒的占领局多了驻军的实体（两边的实体数要一样）、不限时、精英的位置循环用（r426 至 r441；消息的格式没变，升号是让旧客户端在握手时就被拒）；v124 产区的停车场（TPL-R43 至 R47）：CBuild 多一种 BuildPickVehicle（u8 收着的第几台），新消息 SGarage（停车场里收着哪几台、展示位上的模特）；游历的规则集多了机器人名额和载具位（ShowsZoneKeeps，两边的实体数要一样）；v123 CBuild 多一种：摆一台机器人（TPL-R32、R33）；v122 对局里当场建造（TPL-R15）：CBuild、SFortLayout、SBuild、SFunds；v121 “哪几栋建筑”不再是一个 32 位整数（TPL-R25、R26：建筑数量没有上限，技术顶 250）；v120 素材多了一种（首领掉的稀有素材 native-heart，TPL-R19），带素材份数的消息跟着长了一格；v119 游历产区是坐运输船来的：出现在停在堡垒外面的船旁边（STN-R33）；v118 场地位图下发前把成片的 0 压掉；进站在指挥室；独立的八角笼规则集删掉（STN-R28、R30）；v117 空间站打开个人装备（成长线）：笼子里肉鸽全满、公共大厅的储物箱旁换装备；v116 空间站八角笼里的掩体是矮的、飞行限高照八角笼（走路的结果变了）；v115 空间站加大（一间 100×80 米）、笼子里有掩体模板并轮换、连续金边移出笼子（Removed 事件原因 2：人还在站里）；v114 快照头里多一个字节：自己此刻的阵营；空间站公共大厅里的八角笼（围栏占格子，红蓝两方，STN-R15）；v113 空间站各房间的摆设（挡人的占格子，两边的表要一样，STN-R03）；v112 多了一个规则集和地形模板 station（星系空间站，V0.27.5 STN-R01；两边都要认得）；v111 在首领的方块底下往上跳会撞头（ARC-R520；预测要一致）；v110 首领身上的方块按自己的高度挡人（够不着底的从底下走得过去）、站在上面被带着走、小怪和机器人也按方块挡（ARC-R513 至 R519；预测要一致）；v109 首领各部位只发阶段、不再发破坏到几成（ARC-R510）；v108 PvE 对局状态里多了在场每一只首领的血条（ARC-R508）；v107 巨大化首领身上的方块挡玩家、能站上去（ARC-R497；预测要一致）；v106 新事件 BossHit（卡肉的那一下，所有人都收得到，ARC-R496）；v105 卡肉改成只停攻击动作的计时（出手间隔、出手后的停顿、连段、大风车），人不再整个定住（ARC-R489；预测要一致）；v104 卡肉做进模拟：运动状态多了 StopLeft、PendStop、PendStopSeq（ARC-R458、R471；预测要一致）；首领的身体换成四脚形态（ARC-R462，两边摆出来的要一样）；v103 首领的巨大化：每张 PvE 快照带正在读条变身的首领（读条几成、挨了几次、要几次），新事件 BossGrow（ARC-R475）；弹道的纵向命中范围按各单位自己的身高（ARC-R481，预测要一致）；v102 首领分没巨大化的（小怪的两倍大、没有部位）与巨大化以后的（方块体，新单位 native-chief-giant），精英与首领的体型改了（ARC-R459、R464；两边的单位表要一致）；v101 首领是方块体、用动作模组（ARC-R452）：每张 PvE 快照带每只首领的姿势（哪一招、第几个 tick）与各部位的阶段；部位的体积由方块体摆出来（两边要一致）；v100 蓝图里多了设施屋里的家具（furn 行，ARC-R446；两边都要读得出）；v99 浮空组件可以定高度（蓝图里浮空组件多一个数，ARC-R436；两边定型要一致），演示场景的平台降到 6 米；v98 多了一个规则集和一座内置堡垒 air-fort-test（空中堡垒的演示场景，ARC-R434；两边都要认得）；v97 游历时站在光柱图案里选“进堡垒内部”还是“渗透”：新消息 CColumnChoice，快照头的光柱名单里多一位“正等着选”（ARC-R425）；光柱地面那一头可以在房顶上（ARC-R426）；v96 光柱里站了几成随快照头下发（画人原地升起，ARC-R417）；运动状态多一位 FromFort（从自己的空中堡垒掉下来不摔伤，ARC-R422）；每件浮空组件一处光柱（ARC-R420）；v95 空中堡垒第三步：升降光柱（服务器送人上下）、浮着的屋子按高度分里外（预测要一致，ARC-R400、R398）；v94 快照头里多了每件浮空组件剩几成耐久（ARC-R416）；v93 空中堡垒第二步：快照头里多了每个浮空组的高度和被打掉的浮空组件（坠落与升回、浮空组件自己的耐久，ARC-R403、R405、R409）；v92 空中堡垒第一步：堡垒蓝图里可以有浮空组件，和它粘成一串的零件开局浮在固定高度（ARC-R398、R399、R405；两边定型要一致）；堡垒目录多了三种墙板；v91 设施种类多了载具车间、港口、七种娱乐设施；内置堡垒多了一座载具车间，载具只在载具车间造（ARC-R383 至 R387，两边的堡垒要一样）；v90 运动状态多一位 CommandSmall（出了指挥室、身体还没变回原样大小）。v89 指挥室的储物箱与传送门：交互键 CInteract，快照里多了自己存进储物箱的素材、能用的传送门（ARC-R363、R375、R30）；v88 指挥室是敞着大门的屋子：在里面人变小、只能走路、打不到，运动状态的开关字节里多了“已经走出过大门”（ARC-R370 至 R373），长度不变；v87 指挥室的第一版（另一个房间，已改掉）；v86 设施种类 command（指挥室，ARC-R352），内置堡垒多了一座指挥室（两边的堡垒要一样）；v85 地上多了一种掉落：一堆钱（带数额），快照里多了自己这一局捡到的货币（ARC-R345）；v84 PvE 快照里多了正在修的建筑的位掩码（头上画维修标志，ARC-R328）；v83 快照头里多了开着的门的位掩码（有堡垒的局，ARC-R305）；堡垒蓝图多了门零件；v82 PvE 画面里每栋多一个字节：攻击组件展开了几成（ARC-R300）；v81 堡垒墙上换成载具的攻击组件、去掉占位炮台（武器编号往前挪了一位，堡垒蓝图多了攻击组件，ARC-R298）；v68 运动状态的开关字节里多了降落伞（ARC-R245），长度不变；v69 对局里造载具（CBuildVehicle、SVehicleDef，ARC-R250）；v70 变形键与 VehicleTransform 事件（ARC-R270）；v80 去掉 v79 那个字节（ARC-R294 取消了火箭跳以后一段时间不摔），火箭跳在空中被挡就不再算火箭跳；v79 运动状态多一个字节：火箭跳以后不摔的剩余 tick（ARC-R290）；v78 实体标志里多了降落伞、火箭跳、火箭冲刺、断电四位（别人的车也看得见，ARC-R289），长度不变；v77 零件种类 swing（来回摆的机构，ARC-R260）；v76 变形后锯齿强化、伸缩杆伸开后的形态不再判成散架（ARC-R285，两边定型要一致）；v75 浮空载具的火箭是空中冲刺（ARC-R284，预测要一致）；v74 火箭跳（运动状态的开关字节里多了一位，ARC-R283），火箭冲刺按支数、朝推的方向（ARC-R281、R282）；v73 零件种类 rocket、fan（火箭冲刺、风扇，ARC-R266、R267）；v72 载具耗电（运动状态的开关字节里多了断电，长度不变，ARC-R274）；v71 载具的攻击组件（零件种类 cannon、laser、saw、cage，VehicleFire、VehicleCage 事件，ARC-R269）
        // 客户端 -> 服务器
        public const byte CHello = 1, CInput = 2, CPing = 3, CLeave = 4, CJoin = 5, CBeacon = 7, CUseElement = 8, CDropElement = 9, CWear = 10, CRobotOrder = 11, CSpawn = 13 /* 选出生点（SQD-11）：u8 己方出生点的序号 */, CDropGear = 12 /* 把背包里的一件装备扔在脚下：u16 装备清单里的序号 */, CInteract = 15 /* 交互键（ARC-R375）：没有内容 */, CColumnChoice = 16 /* 游历时在光柱图案里选一样（ARC-R425）：u8 1 进堡垒内部、2 渗透 */, CBuild = 17 /* 当场建造（TPL-R15）：u8 做什么——1 放一栋（Text 自己存的堡垒的编号、u8 第几栋、f32 X、f32 Z、u8 转几个直角），2 拆一栋（u8 第几栋），3 摆一台机器人（u8 这一局能出的第几种机器人——Pods.PodUnitDefs 的下标、f32 X、f32 Z）。结果用 SBuild 回给他 */, CBuildVehicle = 14 /* 造一辆自己存过的载具（ARC-R250）：Text 载具的编号（16 位十六进制） */; // CRobotOrder（GDD-06-R012）：u8 指令（RobotOrderKind）、u8 机器人个数（0 表示己方全部）、各 u16 实体号、f32 X、f32 Z（移动的终点、巡逻的另一端、维修的地点）、u16 目标实体号加 1（0 表示没有；攻击、跟随用）。 // CDropElement：u8 维度，把带着的那个元素扔在脚下（PVE-88）。 CBeacon：f32 X、f32 Z，把己方的信标（运兵舱落点）放到那里（PvE，GDD-06-R037）；CUseElement：u8 维度、u8 目标（0 主武器 1 副武器），用掉带着的那个肉鸽元素（GDD-04-R010.2）
        // 建立不可靠通道的信令（由传输层处理，不进入对局逻辑）：消息体是 u16 长度 + SDP 文本
        public const byte CRtcOffer = 6, SRtcAnswer = 8;
        // 服务器 -> 客户端
        public const byte SWelcome = 1, SSnapshot = 2, STerrain = 3, SPong = 4, SRemoved = 5, SFull = 6, SEvents = 7, SReject = 9, SLandform = 10, SGear = 11, SBag = 12 /* 背包里的装备变了（扔了、捡了）：u16 件数、各一段装备文本 */, SFortLayout = 14 /* 产区里的建筑换了一座（当场建造，TPL-R15）：u8 标志（1 第一片、2 最后一片）、u16 长度、这一片的字节；拼起来是 UTF-8 文本：第一行每栋的血，后面是蓝图文本（空的是一栋都没有了）。客户端用 BuiltFort.Apply 照着放 */, SBuild = 15 /* 放、拆的结果：u8 做的是什么、u8 成没成、Text 没成的原因 */, SFunds = 16, SGarage = 17 /* 停车场里收着的车（产区的载具，TPL-R44）：u8 台数、各一个 u16 单位编号（单位由 SVehicleDef 先发过）；再一个 u16 机器人车间展示位上模特的单位（0xFFFF 没有，TPL-R50） */ /* 他此刻能拿来建造的素材：u8 种数、各 u32 */, SVehicleDef = 13 /* 这一局多了一种载具单位（ARC-R250）：u16 单位编号、Text 蓝图文本；客户端用同一个 AddVehicleUnit 加，编号必须一样 */;
        /// <summary>SReject 的原因：握手或入场请求被拒绝，服务器不会再回别的。消息体是 u8 原因 + u8 服务器的协议版本（这两个字节的位置不随版本变）。</summary>
        public const byte RejectVersion = 1, RejectSide = 3, RejectMalformed = 4, RejectInProgress = 5; // 2 原来是“机体不合法”：机体不再由客户端指定（v42）
        public const byte SideAuto = 255, SideSpectator = 254;
        public const byte TierNone = 255;
        /// <summary>实体编号在线上是 u16。最后两个值有专门的含义，所以一场对局最多 65534 个实体。</summary>
        public const int NoEntity = 0xFFFF, BeamSweep = 0xFFFE, MaxEntities = 0xFFFE;
        /// <summary>
        /// 一条消息最长这么多字节：服务器的发送缓冲、客户端的接收缓冲都按它分配，这是唯一的定义。
        /// 快照按距离裁剪后远小于它；唯一可能超过它的是地形位图，由 STerrain 分片发送（每片不超过 TerrainChunkBytes）。
        /// </summary>
        public const int MaxMessage = 60000;
        /// <summary>SFortLayout 一片最多带多少字节（一座大堡垒的蓝图文本一条消息装不下）。</summary>
        public const int LayoutChunk = 40000;
        public const byte BuildPlace = 1, BuildRemove = 2, BuildRobot = 3, BuildPickVehicle = 4 /* 从停车场选一台停到车位上：u8 收着的第几台（TPL-R44、R45） */;
        public const int TerrainChunkBytes = 32000;
        public const int MaxNameChars = 16;
        // 实体标志位（u16，高 8 位空着）。FBeam：正在发射激光，这一行后面多一个 u16 是照着的目标（NoEntity 为没照到人，BeamSweep 为横扫）
        public const int FAlive = 1, FGolden = 2, FSafe = 4, FDodge = 8, FHidden = 16, FBeam = 32, FStagger = 64, FWindup = 128;
        // 第 8 到 10 位是体型（SizeShift）。载具与降落伞（ARC-R289：别人的车也看得见）：FChute 打着降落伞；FRocketUp 火箭跳正往上冲；FRocketDash 火箭冲刺当中（开着车）；FNoPower 开着的车断了电
        public const int FChute = 1 << 11, FRocketUp = 1 << 12, FRocketDash = 1 << 13, FNoPower = 1 << 14;
        /// <summary>标志的第 8 至 10 位：体型缩小了几档（0 没缩，7 缩到最小；肉鸽范围 6 级）。</summary>
        public const int SizeShift = 8, SizeSteps = 7;
        public const float SizeMin = 0.69f; // 7 档对应的体型倍数：体积 1/3 的立方根
        /// <summary>
        /// 快照里按种类分段的实体种类个数：有身体的三种（玩家、机器人、怪物），按 EntityKind 的次序。
        /// 建筑（EntityKind.Structure，排在它们后面）不在其中：它不会动，耐久在对局状态段里（WritePve）。
        /// </summary>
        public static readonly int KindCount = (int)EntityKind.Structure;

        /// <summary>
        /// 玩家运动状态（MotorState 的全部字段）在线上的唯一写法；ReadMotor 是唯一读法。服务器写快照、客户端读快照都调这两个函数。
        /// 计时器按线上宽度截断：超过宽度的值在客户端读出来与服务器不同，校正时会被当作“预测不一致”。
        /// </summary>
        public static void WriteMotor(ref W w, in MotorState m)
        {
            w.U8(m.Room); w.F32(m.Pos.X); w.F32(m.Pos.Z); w.F32(m.Vel.X); w.F32(m.Vel.Z); w.F32(m.Facing);
            w.U16(m.DodgeCd); w.U8(m.InvulnLeft); w.U8(m.DashLeft); w.U8(m.AttackCd); w.U16(m.SafeLeft);
            w.F32(m.DashDir.X); w.F32(m.DashDir.Z); w.U8(m.Heat);
            w.U8(m.StallLeft); w.U16(m.LungeCd); w.F32(m.DashSpeed); w.U8(m.Ammo);
            w.F32(m.Y); w.F32(m.VelY); w.F32(m.PeakY); w.U8(m.Flight); w.U8(m.HangLeft); w.U8((m.DashFloat ? 1 : 0) | (m.Hover ? 2 : 0) | (m.FlipInvert ? 4 : 0) | ((m.Warps & MotorState.WarpMask) << 3)); w.F32(m.DashVelY);
            w.U8(m.StaggerLeft); w.U8(m.PendStagger); w.U32(m.PendStaggerSeq); w.U8(m.ChargeTicks);
            w.U8(m.StopLeft); w.U8(m.PendStop); w.U32(m.PendStopSeq);   // v104 卡肉（ARC-R458）
            w.U8((m.Momentum & 3) | ((m.LastAct & 3) << 2) | (m.FromFort ? 16 : 0)); w.U8(Math.Min(255, m.ChainLeft));
            w.U8(m.WindLeft); w.U8((m.WindHeavy ? 1 : 0) | (m.WindLungeTarget ? 2 : 0) | (m.Bursting ? 4 : 0) | (m.Chute ? 8 : 0) | (m.NoPower ? 16 : 0) | (m.RocketJump ? 32 : 0) | (m.CommandOut ? 64 : 0) | (m.CommandSmall ? 128 : 0)); w.U8(m.WindLunge); w.F32(m.WindLungePitch); w.U8(m.BurstLeft); w.U8(m.GlideLeft);
            w.U8(m.RogSpeed); w.U8(m.AttrSpeed); w.U8(m.FlaskLeft); w.U8(m.FlaskCharges); w.U8(m.SpinLeft); w.U8(m.Slow);
        }

        public static MotorState ReadMotor(ref R r)
        {
            var m = new MotorState();
            m.Room = (byte)r.U8(); m.Pos = new Vec2(r.F32(), r.F32()); m.Vel = new Vec2(r.F32(), r.F32()); m.Facing = r.F32();
            m.DodgeCd = r.U16(); m.InvulnLeft = r.U8(); m.DashLeft = r.U8(); m.AttackCd = r.U8(); m.SafeLeft = r.U16();
            m.DashDir = new Vec2(r.F32(), r.F32()); m.Heat = (byte)r.U8();
            m.StallLeft = r.U8(); m.LungeCd = r.U16(); m.DashSpeed = r.F32(); m.Ammo = (byte)r.U8();
            m.Y = r.F32(); m.VelY = r.F32(); m.PeakY = r.F32(); m.Flight = (byte)r.U8(); m.HangLeft = r.U8();
            int fl = r.U8(); m.DashFloat = (fl & 1) != 0; m.Hover = (fl & 2) != 0; m.FlipInvert = (fl & 4) != 0; m.Warps = (byte)((fl >> 3) & MotorState.WarpMask);
            m.DashVelY = r.F32();
            m.StaggerLeft = r.U8(); m.PendStagger = r.U8(); m.PendStaggerSeq = r.U32(); m.ChargeTicks = r.U8();
            m.StopLeft = r.U8(); m.PendStop = r.U8(); m.PendStopSeq = r.U32();
            int mo = r.U8(); m.Momentum = (byte)(mo & 3); m.LastAct = (byte)((mo >> 2) & 3); m.FromFort = (mo & 16) != 0;
            m.ChainLeft = r.U8();
            m.WindLeft = r.U8();
            int wf = r.U8(); m.WindHeavy = (wf & 1) != 0; m.WindLungeTarget = (wf & 2) != 0; m.Bursting = (wf & 4) != 0; m.Chute = (wf & 8) != 0; m.NoPower = (wf & 16) != 0; m.RocketJump = (wf & 32) != 0; m.CommandSmall = (wf & 128) != 0; m.CommandOut = (wf & 64) != 0;
            m.WindLunge = (byte)r.U8(); m.WindLungePitch = r.F32(); m.BurstLeft = r.U8(); m.GlideLeft = r.U8();
            m.RogSpeed = (byte)r.U8(); m.AttrSpeed = (byte)r.U8(); m.FlaskLeft = (byte)r.U8(); m.FlaskCharges = (byte)r.U8(); m.SpinLeft = (byte)r.U8(); m.Slow = (byte)r.U8();
            return m;
        }

        // ------------------------------------------------------------------ 规则集的身份：名字 + MatchParams
        // 握手里只发这些；客户端用服务器开局时的同一个函数（MatchRuleSet.Create）造出规则集，不再逐个字段抄。

        public static void WriteRuleSet(ref W w, MatchRuleSet rules)
        {
            var p = rules.Params;
            w.Str(rules.Name);
            w.U32((uint)p.Seed); w.U16(p.Monsters); w.U8(p.DynamicJoin ? 1 : 0); w.F32(p.LagCompMaxMs); w.F32(p.RoundSec); w.U16(p.RoundsPerTerrain);
            w.U8((int)p.Landform); w.U32((uint)p.TerrainSeed); w.U8(p.CivLevel); w.U8(p.Party);
            if (p.Tuning.Length > 255) throw new InvalidOperationException(p.Tuning.Length + " tuning entries do not fit the welcome message (at most 255)");
            w.U8(p.Tuning.Length); for (int k = 0; k < p.Tuning.Length; k++) w.Str(p.Tuning[k]);
        }

        /// <summary>名字不认识时 MatchRuleSet.Create 报错（服务器与客户端不是同一版代码）。</summary>
        public static MatchRuleSet ReadRuleSet(ref R r)
        {
            string name = r.Str();
            var p = new MatchParams();
            p.Seed = (int)r.U32(); p.Monsters = r.U16(); p.DynamicJoin = r.U8() != 0; p.LagCompMaxMs = r.F32(); p.RoundSec = r.F32(); p.RoundsPerTerrain = r.U16();
            int landform = r.U8();
            if (!Enum.IsDefined(typeof(Landform), (byte)landform)) throw new ProtocolException("welcome names landform " + landform + ", which this client does not know");
            p.Landform = (Landform)landform; p.TerrainSeed = (int)r.U32(); p.CivLevel = r.U8(); p.Party = r.U8();
            p.Tuning = new string[r.U8()]; for (int k = 0; k < p.Tuning.Length; k++) p.Tuning[k] = r.Str();
            return MatchRuleSet.Create(name, p);
        }

        // ------------------------------------------------------------------ 地形位图：唯一会超过一条消息长度的内容，只在这里分片
        // 768 米的场地约 22 万字节。每片是 u8 模板序号、u16 格子边数、u32 总字节数、u32 这一片的起点、u16 这一片的字节数，然后是数据。
        // 走可靠通道，按次序到；收齐最后一片才算完整。

        /// <summary>写出从 at 开始的一片（整条 STerrain 消息），返回这一片带走了多少字节。</summary>
        public static int WriteTerrainChunk(ref W w, int templateIndex, int gridN, byte[] bits, int at)
        {
            int n = Math.Min(TerrainChunkBytes, bits.Length - at);
            w.U8(STerrain); w.U8(templateIndex); w.U16(gridN); w.U32((uint)bits.Length); w.U32((uint)at); w.U16(n); w.Bytes(bits, at, n);
            return n;
        }

        /// <summary>
        /// 读一片（消息类型字节已经读掉），接到 rx 后面；rxAt 是已经收到多少。这一片接不上前一片时抛 ProtocolException。
        /// 返回的 Complete 为真时 rx 就是完整的位图。
        /// </summary>
        public static TerrainChunk ReadTerrainChunk(ref R r, ref byte[] rx, ref int rxAt)
        {
            var c = new TerrainChunk();
            c.TemplateIndex = r.U8(); c.GridN = r.U16();
            int total = (int)r.U32(), at = (int)r.U32(), len = r.U16();
            if (at == 0) { rx = new byte[total]; rxAt = 0; }
            if (rx == null || rx.Length != total || at != rxAt)
                throw new ProtocolException("terrain chunk at " + at + " of " + total + " does not continue the one before it (expected " + rxAt + ")");
            r.Bytes(rx, at, len);
            rxAt += len;
            c.Complete = rxAt == total;
            return c;
        }

        // ------------------------------------------------------------------ 由地貌生成的地形：不传高度数据，只传“是哪一张”与当前水位
        // SLandform：u8 地貌、f32 边长、u32 种子、f32 水位、堡垒还在的建筑（Terrain.FortBuildingMask；W.Buildings：一个字节的字数 + 这几个 32 位的字）。有建筑被毁时同样重发这一条。
        // （原）SLandform：u8 地貌、f32 边长、u32 种子、f32 水位。客户端用同一段生成代码（Terrain.LoadLandform）造出逐位相同的高度场；
        // 水位变化（潮汐、暴雨）时服务器重发这一条，客户端只改水位。

        public static void WriteLandform(ref W w, MatchRuleSet rules, Terrain t)
        {
            w.U8(SLandform); w.U8((int)rules.Landform); w.F32(rules.ArenaSize); w.U32((uint)rules.TerrainSeed); w.F32(t.WaterLevel); w.Buildings(t.HasFort ? t.FortBuildingMask : BuildingSet.None);
        }

        public static LandformHeader ReadLandform(ref R r)
        {
            var h = new LandformHeader();
            h.Landform = r.U8(); h.Size = r.F32(); h.Seed = (int)r.U32(); h.WaterLevel = r.F32(); h.FortBuildings = r.Buildings();
            return h;
        }

        // ------------------------------------------------------------------ 快照：唯一的写法与读法
        // 服务器（ArenaHost）对每个连接调 WriteSnapshot；客户端（ClientCore）按同样的次序调 ReadSnapshotHeader、ReadEntity、ReadProjectile、ReadEvent。
        // 压测工具量带宽、测试核对内容，用的也是这几个函数，所以量到的、测到的就是真实客户端收到的格式。
        //
        // 快照 = 开头（SnapshotHeader）+ 每个实体种类一段（u16 个数 + 逐行）+ 弹道段（u16 个数 + 逐行）+ 事件段（u16 个数 + 逐条）。
        // 谁写进去（相关性，唯一的一处规则）：
        //   玩家：在场的每人每次都写（计分牌公开，ARE-08）；在观看者迷雾里的只留计分牌内容，不带位置（GDD-01-R013.1）。
        //   机器人、怪物：只写活着的、观看者阵营看得见的，并且轮流写：离观看者不超过 SnapshotNearRange 的每 SnapshotNearEvery 次快照轮到一次，
        //     更远的每 SnapshotFarEvery 次轮到一次（按实体编号错开，每次快照的大小差不多）。观战者没有位置，全部按“远”处理。
        //   弹道：离观看者不超过 SnapshotNearRange 的，以及他自己发出的、锁定他的，每次都写。观战者全收。
        // 位置按场地边长量化成 u16（768 米场地约 1.2 厘米一格），高度按厘米量化成 u16（零点偏移 100 米，见 QHeight）；超出范围的贴到边上。

        static int QPos(float v, float arenaSize)
        {
            if (float.IsNaN(v)) throw new InvalidOperationException("snapshot: a position is NaN");
            float q = v * (65535f / arenaSize);
            return q <= 0f ? 0 : q >= 65535f ? 65535 : (int)q;
        }

        static float DPos(int q, float arenaSize) { return q * (arenaSize / 65535f); }

        /// <summary>高度按厘米量化成 u16，零点在 HeightBiasCm：能表示 -100 米到 555 米（河床、海底在 0 以下）。超出范围的贴到边上。</summary>
        public const int HeightBiasCm = 10000;

        static int QHeight(float y)
        {
            if (float.IsNaN(y)) throw new InvalidOperationException("snapshot: a height is NaN");
            double q = Math.Floor(y * 100f) + HeightBiasCm;
            return q <= 0 ? 0 : q >= 65535 ? 65535 : (int)q;
        }

        static float DHeight(int q) { return (q - HeightBiasCm) * 0.01f; }

        /// <summary>事件里的实体编号（或阵营、数量、原因）：-1 表示“没有”，写成 NoEntity。装不下的值直接报错，不截断。</summary>
        static int WireRef(int v)
        {
            if (v < -1 || v >= NoEntity) throw new InvalidOperationException("event field " + v + " does not fit the wire (allowed: -1 to " + (NoEntity - 1) + ")");
            return v < 0 ? NoEntity : v;
        }

        /// <summary>
        /// 给一个观看者写一条快照。viewer：他自己的角色（-1 为观战）；viewerFaction：按哪个阵营的视野裁剪（-1 为观战，看全场，A9）。
        /// events：随快照一起发的本 tick 事件；为 null 时不带事件（事件另走可靠通道）。
        /// </summary>
        public static void WriteSnapshot(ref W w, Simulation sim, int viewer, int viewerFaction, List<MatchEvent> events)
        {
            var rules = sim.Rules;
            w.U8(SSnapshot); w.U32((uint)sim.Tick);
            if (viewer >= 0)
            {
                int q = sim.SlotOf[viewer];
                w.U32(sim.LastSeq[q]); w.U32(sim.LastClientTime[q]); w.U8(1);
                WriteMotor(ref w, in sim.E[viewer].M);
                var fw = rules.Weapons[rules.Units[sim.E[viewer].Unit].Weapon];
                w.U8(fw.FocusSec > 0f ? (int)Math.Min(255f, 255f * sim.FocusShown(viewer) / (fw.FocusSec * rules.TickHz)) : 0); // 激光聚焦进度
                w.F32(sim.E[viewer].Shield); w.U8(sim.E[viewer].Alive ? 1 : 0);
                w.U16(sim.E[viewer].Alive ? 0 : Math.Min(65535, Math.Max(0, sim.E[viewer].RespawnTick - sim.Tick)));
                w.U8(sim.E[viewer].Faction);   // v114 自己此刻的阵营：空间站里走进八角笼会换阵营（STN-R15），客户端的预测与索敌要跟着换
            }
            else { w.U32(0); w.U32(0); w.U8(0); }

            w.U16(sim.RoundIndex); w.U16(sim.RoundTicksLeft);
            int tt = sim.TicksUntilTerrainChange;
            w.U32(tt < 0 ? 0xFFFFFFFFu : (uint)tt); w.U8(sim.TerrainIndex);
            // v65 内部关卡：全队开到的检查点（加 1，0 是起点）、按下停止按钮的人（加 1，0 是还没有）——中途进来的人靠它知道进度（ARC-R190、R201）
            // v66：停止按钮的保护罩还在不在（终点区里有没有守卫，ARC-R206）
            if (rules.Inner.Enabled) { w.U8(sim.InnerCheckpoint + 1); w.U16(sim.InnerClearedBy < 0 ? 0 : sim.InnerClearedBy + 1); w.U8(sim.InnerCoverUp ? 1 : 0); }
            // v83 堡垒的门（ARC-R305）：开着的门的位掩码。有堡垒的局才有；客户端按它开关门，预测走同一份方块体
            if (rules.HasFortress) w.U32((uint)sim.Terrain.FortDoorOpen);
            // v93 空中堡垒（ARC-R403、R409）：每个浮空组此刻抬了多高（厘米）、被打掉的浮空组件的位掩码。客户端按它重摆方块体，预测走同一份
            if (rules.HasFortress) { w.U8(sim.Terrain.FortLift.Length); foreach (float v in sim.Terrain.FortLift) w.U16((int)Math.Round(v * 100f)); w.U32((uint)sim.Terrain.FortFloatsGone);
                // v94 每件浮空组件剩几成耐久（ARC-R416“浮空组件的耐久应该能被看到”）
                w.U8(sim.FloatHealth.Length); foreach (float v in sim.FloatHealth) w.U8(Math.Min(255, (int)Math.Ceiling(255f * v / sim.FloatHealthFull)));
                // v96 正在光柱里站着的人（ARC-R417 原地升起的动画）：实体编号、站了几成（0 到 255）、第几处光柱（低 5 位；64：正等着他选进堡垒内部还是渗透，ARC-R425；128：站的是上面那一头）
                int riders = 0;
                for (int q = 0; q < sim.SlotEntity.Length; q++) if (sim.ColumnOf(q) >= 0) riders++;
                w.U8(riders);
                for (int q = 0; q < sim.SlotEntity.Length; q++) if (sim.ColumnOf(q) >= 0) { w.U16(sim.SlotEntity[q]); w.U8((int)Math.Round(255f * sim.ColumnProgress01(q))); w.U8(sim.ColumnOf(q) | (sim.ColumnAsks(q) ? 64 : 0) | (sim.ColumnFromTop(q) ? 128 : 0)); } }
            // v67 从外面闯进内部世界（ARC-R210、R212、R214）：正在入口旁边倒计时的人与此刻在里面的人，一人一行——实体编号、饼图走了几成（0 到 255）、在哪一栋里面（加 1，0 是不在）
            if (rules.Infiltration.Mode != InfiltrationMode.None)
            {
                int n = 0;
                for (int q = 0; q < sim.InnerAway.Length; q++) if (sim.InnerAway[q] >= 0 || sim.InfiltrateAt[q] >= 0) n++;
                w.U8(n);
                for (int q = 0; q < sim.InnerAway.Length; q++)
                {
                    if (sim.InnerAway[q] < 0 && sim.InfiltrateAt[q] < 0) continue;
                    w.U16(sim.SlotEntity[q]); w.U8((int)Math.Round(255f * sim.InfiltrateProgress01(q))); w.U8(sim.InnerAway[q] + 1);
                }
            }

            bool[] vis = viewerFaction >= 0 ? sim.Vis[viewerFaction] : null;
            int eyeRoom = viewer >= 0 ? sim.E[viewer].M.Room : Terrain.MainRoom; // 远近按看的人所在的房间量；别的房间里的一律算远
            var shape = sim.Terrain.ShapeOf(eyeRoom);
            Vec2 eye = viewer >= 0 ? sim.E[viewer].M.Pos : new Vec2(0, 0);
            float near2 = rules.SnapshotNearRange * rules.SnapshotNearRange;
            int turn = sim.Tick / rules.SnapshotEveryTicks;

            for (int kind = 0; kind < KindCount; kind++)
            {
                int countAt = w.N; w.U16(0);
                int n = 0;
                if (kind == (int)EntityKind.Player)
                {
                    for (int k = 0; k < sim.SlotEntity.Length; k++)
                    {
                        int i = sim.SlotEntity[k];
                        if (!sim.E[i].Deployed) continue;
                        WriteEntity(ref w, sim, i, sim.E[i].Alive && vis != null && !vis[i]);
                        n++;
                    }
                }
                else
                {
                    for (int i = 0; i < sim.Count; i++)
                    {
                        if ((int)sim.E[i].Kind != kind || !sim.E[i].Alive || !sim.E[i].Deployed) continue;
                        if (vis != null && !vis[i]) continue;
                        bool near = viewer >= 0 && sim.E[i].M.Room == eyeRoom && shape.Delta(eye, sim.E[i].M.Pos).LenSq <= near2;
                        if ((turn + i) % (near ? rules.SnapshotNearEvery : rules.SnapshotFarEvery) != 0) continue;
                        WriteEntity(ref w, sim, i, false);
                        n++;
                    }
                }
                w.PatchU16(countAt, n);
            }

            {
                int countAt = w.N; w.U16(0);
                int n = 0;
                for (int p = 0; p < sim.ProjCount; p++)
                {
                    if (viewer >= 0 && sim.Proj[p].Owner != viewer && sim.Proj[p].Lock != viewer && (sim.Proj[p].Room != eyeRoom || shape.Delta(eye, sim.Proj[p].Pos).LenSq > near2) && !sim.TracerShownTo(p, viewer)) continue;
                    w.U16(sim.Proj[p].Id); w.U8(sim.Proj[p].Room);
                    w.U16(QPos(sim.Proj[p].Pos.X, rules.ArenaSize)); w.U16(QPos(sim.Proj[p].Pos.Z, rules.ArenaSize)); w.U16(QHeight(sim.Proj[p].Y));
                    float a = (float)Math.Atan2(sim.Proj[p].Vel.Z, sim.Proj[p].Vel.X); if (a < 0) a += 6.28318548f;
                    w.U16((int)(a * (65536f / 6.28318548f)) & 0xFFFF);
                    w.U8(sim.Proj[p].Weapon); w.U16(sim.Proj[p].Owner); w.U16(sim.Proj[p].Lock >= 0 ? sim.Proj[p].Lock : NoEntity);
                    n++;
                }
                w.PatchU16(countAt, n);
            }

            if (events != null) WriteEvents(ref w, events, viewer, rules.ArenaSize); else w.U16(0);
            if (rules.Inner.Enabled) WriteMech(ref w, sim);
            if (rules.Pve.Active)
            {
                bool full = turn % rules.Pve.StateEverySnapshots == 0;
                WritePve(ref w, sim, full, viewerFaction);
                if (full && sim.GrowthOn) WriteGrowth(ref w, sim, viewer);
            }
            else if (sim.GrowthOn)
            {
                // 开了局内成长的 PvP 对局（协议 38 起）：没有 PvE 对局状态段，成长段自己带一个“这一次带不带”的字节，节奏与 PvE 相同
                bool full = turn % rules.Pve.StateEverySnapshots == 0;
                w.U8(full ? 1 : 0);
                if (full) WriteGrowth(ref w, sim, viewer);
            }
        }

        /// <summary>
        /// 一个实体在快照里的一行：u16 编号、u16 标志、u8 单位、u8 阵营、u8 房间（隐形的为 0）、u16 X、u16 Z、u16 高度、u8 朝向、u8 护盾比例；
        /// 带 FBeam 时多一个 u16 激光目标；玩家再多三个 u16（累计击杀、累计死亡、本回合击杀）。种类不在行里，由它所在的段决定。
        /// hidden：在观看者的迷雾里，只留计分牌要用的内容，位置、高度、朝向、护盾都写 0。
        /// </summary>
        static void WriteEntity(ref W w, Simulation sim, int i, bool hidden)
        {
            var rules = sim.Rules;
            int flags = (sim.E[i].Alive ? FAlive : 0) | (sim.E[i].Golden ? FGolden : 0)
                      | (sim.E[i].M.SafeLeft > 0 ? FSafe : 0) | (sim.E[i].M.InvulnLeft > 0 ? FDodge : 0);
            if (hidden) flags |= FHidden;
            bool beam = !hidden && sim.E[i].Alive && sim.Tick < sim.E[i].BeamUntilTick;
            if (beam) flags |= FBeam;
            if (!hidden && sim.E[i].M.StaggerLeft > 0) flags |= FStagger;
            if (!hidden && (sim.E[i].M.WindLeft > 0 || sim.E[i].M.ChargeTicks > 0)) flags |= FWindup;
            if (!hidden && sim.E[i].M.Chute) flags |= FChute;
            if (!hidden && sim.E[i].M.RocketJump && sim.E[i].M.VelY > 0f) flags |= FRocketUp;
            if (!hidden && sim.E[i].M.DashLeft > 0 && sim.IsDriving(i)) flags |= FRocketDash;
            if (!hidden && sim.E[i].M.NoPower) flags |= FNoPower;
            if (!hidden) flags |= Math.Min(SizeSteps, Math.Max(0, (int)Math.Round((1f - sim.SizeOf(i)) / (1f - SizeMin) * SizeSteps))) << SizeShift;
            w.U16(i); w.U16(flags); w.U8(sim.E[i].Unit); w.U8(sim.E[i].Faction); w.U8(hidden ? 0 : sim.E[i].M.Room);
            w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.X, rules.ArenaSize)); w.U16(hidden ? 0 : QPos(sim.E[i].M.Pos.Z, rules.ArenaSize));
            w.U16(QHeight(hidden ? 0f : sim.E[i].M.Y));
            float fa = sim.E[i].M.Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
            w.U8(hidden ? 0 : (int)(fa * (256f / 6.28318548f)) & 255);
            w.U8(hidden ? 0 : (int)Math.Min(255f, 255f * sim.E[i].Shield / sim.MaxShieldOf(i)));
            if (beam) w.U16(sim.E[i].BeamTarget == -2 ? BeamSweep : sim.E[i].BeamTarget < 0 ? NoEntity : sim.E[i].BeamTarget);
            if (sim.E[i].Kind == EntityKind.Player) { w.U16(Math.Min(65535, sim.E[i].Kills)); w.U16(Math.Min(65535, sim.E[i].Deaths)); w.U16(Math.Min(65535, sim.E[i].RoundKills)); }
        }

        public static RemoteEntity ReadEntity(ref R r, float arenaSize, EntityKind kind, out int id)
        {
            id = r.U16(); int flags = r.U16();
            var e = new RemoteEntity
            {
                Present = true, Kind = kind, Alive = (flags & FAlive) != 0, Golden = (flags & FGolden) != 0, Safe = (flags & FSafe) != 0,
                Dodging = (flags & FDodge) != 0, Hidden = (flags & FHidden) != 0, Staggered = (flags & FStagger) != 0, Windup = (flags & FWindup) != 0,
                Size = 1f - ((flags >> SizeShift) & 7) / (float)SizeSteps * (1f - SizeMin),
                Chute = (flags & FChute) != 0, RocketUp = (flags & FRocketUp) != 0, RocketDash = (flags & FRocketDash) != 0, NoPower = (flags & FNoPower) != 0,
            };
            e.Unit = r.U8(); e.Faction = r.U8(); e.Room = r.U8();
            e.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            e.Y = DHeight(r.U16());
            e.Facing = r.U8() * (6.28318548f / 256f);
            e.Shield01 = r.U8() / 255f;
            if ((flags & FBeam) != 0) { int bt = r.U16(); e.Beam = true; e.BeamTarget = bt == NoEntity ? -1 : bt == BeamSweep ? -2 : bt; }
            if (kind == EntityKind.Player) { e.Kills = r.U16(); e.Deaths = r.U16(); e.RoundKills = r.U16(); }
            return e;
        }

        /// <summary>弹道的一行：u16 编号、u8 房间、u16 X、u16 Z、u16 高度、u16 方向、u8 武器、u16 发射者、u16 锁定的目标（NoEntity 为未锁定）。</summary>
        public static WireProjectile ReadProjectile(ref R r, float arenaSize)
        {
            var p = new WireProjectile();
            p.Id = r.U16(); p.Room = r.U8();
            p.Pos = new Vec2(DPos(r.U16(), arenaSize), DPos(r.U16(), arenaSize));
            p.Y = DHeight(r.U16());
            p.Angle = r.U16() * (6.28318548f / 65536f);
            p.Weapon = r.U8(); p.Owner = r.U16(); p.Lock = r.U16();
            if (p.Lock == NoEntity) p.Lock = -1;
            return p;
        }

        /// <summary>事件段：u16 个数加逐条事件。命中事件只发给当事人，其余事件公开。返回写了几条。</summary>
        public static int WriteEvents(ref W w, List<MatchEvent> events, int viewer, float arenaSize)
        {
            int countAt = w.N; w.U16(0);
            int n = 0;
            for (int k = 0; k < events.Count; k++)
            {
                if (events[k].Type == MatchEventType.Hit && events[k].A != viewer && events[k].B != viewer) continue;
                if (n == 65535) throw new InvalidOperationException("more than 65535 events in one tick do not fit one message");
                WriteEvent(ref w, events[k], arenaSize);
                n++;
            }
            w.PatchU16(countAt, n);
            return n;
        }

        /// <summary>
        /// 一条事件：u8 类型、u16 A、u16 B、u32 C、u8 D、u16 P、u16 V×10、u16 X、u16 Z。A、B 为 -1（没有）时写 NoEntity。
        /// 位置与实体位置用同一种量化，所以在 768 米的场地上也准确（爆炸的位置就是这里的 X、Z，高度在 P 里，厘米）。
        /// </summary>
        public static void WriteEvent(ref W w, in MatchEvent e, float arenaSize)
        {
            w.U8((int)e.Type); w.U16(WireRef(e.A)); w.U16(WireRef(e.B)); w.U32((uint)e.C); w.U8(e.D); w.U16(e.P); w.U16((int)Math.Min(65535f, e.V * 10f));
            w.U16(QPos(e.X, arenaSize)); w.U16(QPos(e.Z, arenaSize));
        }

        public static ClientEvent ReadEvent(ref R r, float arenaSize)
        {
            var e = new ClientEvent();
            e.Type = (MatchEventType)r.U8(); e.A = r.U16(); e.B = r.U16(); e.C = r.U32(); e.D = r.U8(); e.P = r.U16(); e.V = r.U16() / 10f;
            if (e.A == NoEntity) e.A = -1;
            if (e.B == NoEntity) e.B = -1;
            e.X = DPos(r.U16(), arenaSize); e.Z = DPos(r.U16(), arenaSize);
            return e;
        }
    }

}
