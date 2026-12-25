// 线上协议的版本和编号（2026-12-21 从 Protocol.cs 原样拆出：代码文件不超过 500 行）：协议版本的历史、每种消息的编号、标志位、各种上限。
// 编解码在 Protocol.cs（消息）和 Protocol.Segments.cs（快照里的各段）。
namespace StarStaker.Sim.Net
{
    public static partial class Proto
    {
        // 协议版本的历史（新的在前；两端算的要一样的改动、消息格式的改动都要升）：
        //   v156 拼装台多一种“箱庭关卡”（STN-R142）；手上那一件（LevelHold）多了前后位置两个、前后半宽、水平朝向
        //   v155 横版关卡手上那一件（LevelHold）多了“只是选中的”和半宽半高（STN-R135 旁观的人看得到连线）
        //   v154 拼装台多一种“横版关卡”（STN-R135）：AsmHoldLevel；SAssembly、SAssemblyHeld 手上那一件前面的字节多了 2（关卡里的一件）；产区里拼时 SAssembly 带上自己仓库还剩多少
        //   v153 产区里现场拼建筑（STN-R126.2）：CAssembly 多 AsmLift 至 AsmGlue（抬起整体、挪、放下、粘到地上）；新消息 SLoose（没粘地的那几座）
        //   v152 屋里的摆设、家具挡人（预测要一致，STN-R129）
        //   v151 蓝图文本里家具的 furn 行可以多一个外观编号（绑 AI 识别的物体，STN-R128）
        //   v150 拼装台多一种“建筑”（STN-R126）：CAssembly 多 AsmExtras（关卡、家具）；SAssembly 带上关卡和家具；手上那一件挪了只发 SAssemblyHeld；一座堡垒最多 600 件、不限 48 米地块
        //   v149 事件 PowerRestart（地主改了供电计划，电力系统重启，STN-R118.2）；SFortPower（游历也供电，STN-R119.2）
        //   v148 CBuild 多一种 BuildSortieVehicle（停车场“出击”，STN-R99.4、R100）
        //   v147 机器人指令多了四种阵型（RobotOrderKind.Column 至 Ring，STN-R97.2，Formations.cs），目标是队长
        //   v146 零件种类 core（机器人核心，STN-R97.1、R99.3）
        //   v145 车翻了以后（STN-R96.3、R99.2、R102.3）：运动状态多了按方向键爬起来的三个字节；快照里翻倒着的车多一个字节的倒向（FLaid）
        //   v144 车会翻（STN-R96）：玩家的运动状态多了倒向、翻倒还剩几个 tick（MotorState.Lay、FlipLeft）
        //   v143 车头会转（STN-R96.1）：玩家的运动状态多一个车速（MotorState.Speed）
        //   v142 游历里随时随地拼载具（STN-R93）：SAssembly 带上那一处在哪（每个人各在各的地方）；CAssembly 多一种“上车开走”
        //   v141 蓝图试验场的拼装台（CAssembly、SAssembly，STN-R61、R85、R86）：拼的每一步走对局消息，旁观的人看到一步一步拼起来；空间站多了一件功能物件（拼装台，挡人）
        //   v140 产区的供电计划带进对局（Pve.Fort.PowerPlan，STN-R67 第 3 步）：每栋建筑的状态字节多一位“地主关着”（BuildingDown.SwitchedOff）；消息的格式没变，升号是让旧客户端连不上（两边的规则集要一样）
        //   v139 一座堡垒里几间指挥室（STN-R80）：守方选复活在哪一间用的还是 CSpawn；有不止一间时成长那一段里也带“复活点”那一格（各间的复活点、自己选的是第几间）
        //   v138 面对面交易（CTrade、STrade，STN-R72.4）
        //   v137 在建的进度（SBuildPace，STN-R72.2）：游历和柜台远程落下的建筑也要 20 秒建造，站定的人让它加快；游历里在建的建筑入口进不去（EntranceOpenFor 两端同一条）
        //   v135 好友的提示（SNotice，STN-R63）：上线、下线、收到好友请求、成为好友
        //   v136 游历里也会收到 SFortLayout（STN-R71：地主落了蓝图，场地当场换，在场的人不用出去）；消息的样子没变，老客户端在游历里收到它会当成错误；SNotice 多一种 NoticeLevelClosed（STN-R73）
        //   v134 在场玩家的昵称（SNames，TPL-R177）：头顶显示昵称
        //   v133 对局状态段里多了怎么分出胜负（WonBy，u8）和决战还剩几个 tick（u16）：客户端照它写结果、倒计时，不再自己猜、拿本机的钟估（审查 2026-12-20）
        //   v132 背包那一段里每件带着的装备后面多一个字节：是不是试验箱领的临时装备（TPL-R166：界面上要标出来）。
        //   v131 空间站装备制造中心的试验区（TPL-R148 至 R150、R160）：站里多了 3 台机器人、3 只首领（两边的实体数、单位表要一样；消息的格式没变）。
        //   v130 每个人自己的装备库（TPL-R148、R150）：CBag 的装备按文本指、多了“拿进背包、放回仓库”两种；背包那一段里带着的装备按文本发；新加 SGearDef。
        //   v129 小队的旗随产区 PvP 的复活点那一段下发（每方累计占了几秒、谁在占；Pve.PvpFlag）
        //   v128 产区 PvP 进了决战安全区失效（TPL-R99）：人的运动两端算的要一样
        //   v127 产区 PvP 的复活点随成长那一段下发（自己选复活点，TPL-R80）
        //   v126 安全区里按攻击就解除无敌、照常出手（TPL-R83）：人的运动两端算的要一样；另有产区 PvP 的规则集 pvp-zone（r442 至 r442c）。
        //   v125 有土著堡垒的占领局多了驻军的实体（两边的实体数要一样）、不限时、精英的位置循环用（r426 至 r441；消息的格式没变，升号是让旧客户端在握手时就被拒）
        //   v124 产区的停车场（TPL-R43 至 R47）：CBuild 多一种 BuildPickVehicle（u8 收着的第几台），新消息 SGarage（停车场里收着哪几台、展示位上的模特）；游历的规则集多了机器人名额和载具位（ShowsZoneKeeps，两边的实体数要一样）
        //   v123 CBuild 多一种：摆一台机器人（TPL-R32、R33）
        //   v122 对局里当场建造（TPL-R15）：CBuild、SFortLayout、SBuild、SFunds
        //   v121 “哪几栋建筑”不再是一个 32 位整数（TPL-R25、R26：建筑数量没有上限，技术顶 250）
        //   v120 素材多了一种（首领掉的稀有素材 native-heart，TPL-R19），带素材份数的消息跟着长了一格
        //   v119 游历产区是坐运输船来的：出现在停在堡垒外面的船旁边（STN-R33）
        //   v118 场地位图下发前把成片的 0 压掉；进站在指挥室；独立的八角笼规则集删掉（STN-R28、R30）
        //   v117 空间站打开个人装备（成长线）：笼子里肉鸽全满、公共大厅的储物箱旁换装备
        //   v116 空间站八角笼里的掩体是矮的、飞行限高照八角笼（走路的结果变了）
        //   v115 空间站加大（一间 100×80 米）、笼子里有掩体模板并轮换、连续金边移出笼子（Removed 事件原因 2：人还在站里）
        //   v114 快照头里多一个字节：自己此刻的阵营；空间站公共大厅里的八角笼（围栏占格子，红蓝两方，STN-R15）
        //   v113 空间站各房间的摆设（挡人的占格子，两边的表要一样，STN-R03）
        //   v112 多了一个规则集和地形模板 station（星系空间站，V0.27.5 STN-R01；两边都要认得）
        //   v111 在首领的方块底下往上跳会撞头（ARC-R520；预测要一致）
        //   v110 首领身上的方块按自己的高度挡人（够不着底的从底下走得过去）、站在上面被带着走、小怪和机器人也按方块挡（ARC-R513 至 R519；预测要一致）
        //   v109 首领各部位只发阶段、不再发破坏到几成（ARC-R510）
        //   v108 PvE 对局状态里多了在场每一只首领的血条（ARC-R508）
        //   v107 巨大化首领身上的方块挡玩家、能站上去（ARC-R497；预测要一致）
        //   v106 新事件 BossHit（卡肉的那一下，所有人都收得到，ARC-R496）
        //   v105 卡肉改成只停攻击动作的计时（出手间隔、出手后的停顿、连段、大风车），人不再整个定住（ARC-R489；预测要一致）
        //   v104 卡肉做进模拟：运动状态多了 StopLeft、PendStop、PendStopSeq（ARC-R458、R471；预测要一致）；首领的身体换成四脚形态（ARC-R462，两边摆出来的要一样）
        //   v103 首领的巨大化：每张 PvE 快照带正在读条变身的首领（读条几成、挨了几次、要几次），新事件 BossGrow（ARC-R475）；弹道的纵向命中范围按各单位自己的身高（ARC-R481，预测要一致）
        //   v102 首领分没巨大化的（小怪的两倍大、没有部位）与巨大化以后的（方块体，新单位 native-chief-giant），精英与首领的体型改了（ARC-R459、R464；两边的单位表要一致）
        //   v101 首领是方块体、用动作模组（ARC-R452）：每张 PvE 快照带每只首领的姿势（哪一招、第几个 tick）与各部位的阶段；部位的体积由方块体摆出来（两边要一致）
        //   v100 蓝图里多了设施屋里的家具（furn 行，ARC-R446；两边都要读得出）
        //   v99 浮空组件可以定高度（蓝图里浮空组件多一个数，ARC-R436；两边定型要一致），演示场景的平台降到 6 米
        //   v98 多了一个规则集和一座内置堡垒 air-fort-test（空中堡垒的演示场景，ARC-R434；两边都要认得）
        //   v97 游历时站在光柱图案里选“进堡垒内部”还是“渗透”：新消息 CColumnChoice，快照头的光柱名单里多一位“正等着选”（ARC-R425）；光柱地面那一头可以在房顶上（ARC-R426）
        //   v96 光柱里站了几成随快照头下发（画人原地升起，ARC-R417）；运动状态多一位 FromFort（从自己的空中堡垒掉下来不摔伤，ARC-R422）；每件浮空组件一处光柱（ARC-R420）
        //   v95 空中堡垒第三步：升降光柱（服务器送人上下）、浮着的屋子按高度分里外（预测要一致，ARC-R400、R398）
        //   v94 快照头里多了每件浮空组件剩几成耐久（ARC-R416）
        //   v93 空中堡垒第二步：快照头里多了每个浮空组的高度和被打掉的浮空组件（坠落与升回、浮空组件自己的耐久，ARC-R403、R405、R409）
        //   v92 空中堡垒第一步：堡垒蓝图里可以有浮空组件，和它粘成一串的零件开局浮在固定高度（ARC-R398、R399、R405；两边定型要一致）；堡垒目录多了三种墙板
        //   v91 设施种类多了载具车间、港口、七种娱乐设施；内置堡垒多了一座载具车间，载具只在载具车间造（ARC-R383 至 R387，两边的堡垒要一样）
        //   v90 运动状态多一位 CommandSmall（出了指挥室、身体还没变回原样大小）。
        //   v89 指挥室的储物箱与传送门：交互键 CInteract，快照里多了自己存进储物箱的素材、能用的传送门（ARC-R363、R375、R30）
        //   v88 指挥室是敞着大门的屋子：在里面人变小、只能走路、打不到，运动状态的开关字节里多了“已经走出过大门”（ARC-R370 至 R373），长度不变
        //   v87 指挥室的第一版（另一个房间，已改掉）
        //   v86 设施种类 command（指挥室，ARC-R352），内置堡垒多了一座指挥室（两边的堡垒要一样）
        //   v85 地上多了一种掉落：一堆钱（带数额），快照里多了自己这一局捡到的货币（ARC-R345）
        //   v84 PvE 快照里多了正在修的建筑的位掩码（头上画维修标志，ARC-R328）
        //   v83 快照头里多了开着的门的位掩码（有堡垒的局，ARC-R305）；堡垒蓝图多了门零件
        //   v82 PvE 画面里每栋多一个字节：攻击组件展开了几成（ARC-R300）
        //   v81 堡垒墙上换成载具的攻击组件、去掉占位炮台（武器编号往前挪了一位，堡垒蓝图多了攻击组件，ARC-R298）
        //   v68 运动状态的开关字节里多了降落伞（ARC-R245），长度不变
        //   v69 对局里造载具（CBuildVehicle、SVehicleDef，ARC-R250）
        //   v70 变形键与 VehicleTransform 事件（ARC-R270）
        //   v80 去掉
        //   v79 那个字节（ARC-R294 取消了火箭跳以后一段时间不摔），火箭跳在空中被挡就不再算火箭跳
        //   v79 运动状态多一个字节：火箭跳以后不摔的剩余 tick（ARC-R290）
        //   v78 实体标志里多了降落伞、火箭跳、火箭冲刺、断电四位（别人的车也看得见，ARC-R289），长度不变
        //   v77 零件种类 swing（来回摆的机构，ARC-R260）
        //   v76 变形后锯齿强化、伸缩杆伸开后的形态不再判成散架（ARC-R285，两边定型要一致）
        //   v75 浮空载具的火箭是空中冲刺（ARC-R284，预测要一致）
        //   v74 火箭跳（运动状态的开关字节里多了一位，ARC-R283），火箭冲刺按支数、朝推的方向（ARC-R281、R282）
        //   v73 零件种类 rocket、fan（火箭冲刺、风扇，ARC-R266、R267）
        //   v72 载具耗电（运动状态的开关字节里多了断电，长度不变，ARC-R274）
        //   v71 载具的攻击组件（零件种类 cannon、laser、saw、cage，VehicleFire、VehicleCage 事件，ARC-R269）
        //   v160 拼装台收星球、壳房间，目录多了两件（手上那一件发的是目录编号）；球面上的方块绕那里的“上”水平转（STN-R151），两边要一样；消息没变
        //   v159 SLevel：不是内置的关卡，内容随握手发（建筑上挂着玩家传的关卡时，客户端原来认不出、进不去）；土著堡垒各栋挂的占位关不再一样（STN-R149）
        //   v158 安保测试房间的操作台挪到试验台的位置、一样大（站里挡人的格子两边要一样，STN-R146）；消息没变
        //   v157 关卡在内部世界安保测试房间里拼，那里多一块台子（站里挡人的格子两边要一样，STN-R145）；消息没变
        //   v161 星球、壳上的平台、陷阱、机关、终点区有了自己的水平朝向（关卡文本多了 face，STN-R153），两边要一样；消息没变
        //   v162 蓝图试验场的蓝图台拿走了（旧编辑器删掉，STN-R156）：站里挡人的东西少一件，两边要一样；消息没变
        //   v163 组队的召集（STN-R160）：mode=summoned、SNotice 多了 15 到 21；老客户端被召集了进不去，所以升一版
        //   v164 聊天 SChat（STN-R170）：有人在你听得到的频道里说了一句
        //   v165 SChat 多了话里夹着的物品（STN-R171）
        //   v166 面对面交易的出价总是列全部素材（空间站里原来一种都不列，站里交易不成），两边要一样
        public const byte Version = 166;
        // 客户端 -> 服务器
        public const byte CHello = 1, CInput = 2, CPing = 3, CLeave = 4, CJoin = 5, CBeacon = 7, CUseElement = 8, CDropElement = 9, CWear = 10, CRobotOrder = 11, CSpawn = 13 /* 选出生点（SQD-11）：u8 己方出生点的序号 */, CBag = 12 /* 背包里的东西：u8 做什么——0 把带着的一件装备扔在脚下、2 在储物箱跟前把一件装备从仓库拿进背包、3 从背包放回仓库（这三种后面是 Str 这件装备的文本）；1 把一种素材整堆扔在脚下（后面是 u16 素材的序号） */, CInteract = 15 /* 交互键（ARC-R375）：没有内容 */, CColumnChoice = 16 /* 游历时在光柱图案里选一样（ARC-R425）：u8 1 进堡垒内部、2 渗透 */, CBuild = 17, CAssembly = 19 /* 拼装台（STN-R61）：u8 Asm*，后面看是哪一种（ArenaHost.Assembly.cs） */, CTrade = 18 /* 面对面交易（STN-R72.4）：u8 Trade*，后面看是哪一种（ArenaHost.Trade.cs） */ /* 当场建造（TPL-R15）：u8 做什么——1 放一栋（Text 自己存的堡垒的编号、u8 第几栋、f32 X、f32 Z、u8 转几个直角），2 拆一栋（u8 第几栋），3 摆一台机器人（u8 这一局能出的第几种机器人——Pods.PodUnitDefs 的下标、f32 X、f32 Z）。结果用 SBuild 回给他 */, CBuildVehicle = 14 /* 造一辆自己存过的载具（ARC-R250）：Text 载具的编号（16 位十六进制） */; // CRobotOrder（GDD-06-R012）：u8 指令（RobotOrderKind）、u8 机器人个数（0 表示己方全部）、各 u16 实体号、f32 X、f32 Z（移动的终点、巡逻的另一端、维修的地点）、u16 目标实体号加 1（0 表示没有；攻击、跟随用）。 // CDropElement：u8 维度，把带着的那个元素扔在脚下（PVE-88）。 CBeacon：f32 X、f32 Z，把己方的信标（运兵舱落点）放到那里（PvE，GDD-06-R037）；CUseElement：u8 维度、u8 目标（0 主武器 1 副武器），用掉带着的那个肉鸽元素（GDD-04-R010.2）
        // 建立不可靠通道的信令（由传输层处理，不进入对局逻辑）：消息体是 u16 长度 + SDP 文本
        public const byte CRtcOffer = 6, SRtcAnswer = 8;
        // 服务器 -> 客户端
        public const byte SWelcome = 1, SSnapshot = 2, STerrain = 3, SPong = 4, SRemoved = 5, SFull = 6, SEvents = 7, SReject = 9, SLandform = 10, SGear = 11, SBag = 12 /* 背包里的装备变了（扔了、捡了）：u16 件数、各一段装备文本 */, SFortLayout = 14 /* 产区里的建筑换了一座（当场建造，TPL-R15）：u8 标志（1 第一片、2 最后一片）、u16 长度、这一片的字节；拼起来是 UTF-8 文本：第一行每栋的血，后面是蓝图文本（空的是一栋都没有了）。客户端用 BuiltFort.Apply 照着放 */, SBuild = 15 /* 放、拆的结果：u8 做的是什么、u8 成没成、Text 没成的原因 */, SFunds = 16, SGarage = 17 /* 停车场里收着的车（产区的载具，TPL-R44）：u8 台数、各一个 u16 单位编号（单位由 SVehicleDef 先发过）；再一个 u16 机器人车间展示位上模特的单位（0xFFFF 没有，TPL-R50） */ /* 他此刻能拿来建造的素材：u8 种数、各 u32 */, SGearDef = 18, SNames = 19 /* 在场玩家的昵称（TPL-R177：头顶显示）：u8 人数、各一个 u16 实体编号 + Str 昵称；整张表，变了就重发 */, SNotice = 20 /* 好友的提示（STN-R63）：u8 Notice*、Str 说的是谁的昵称 */, SAssemblyHeld = 25 /* 看着的那个人手上那一件（STN-R126）：u8 有没有、有就一件零件 */, SLoose = 26, SLevel = 27 /* 这一局的关卡蓝图（不是内置的才发，在 SWelcome 之前）：分片，写法同 SFortLayout */ /* 产区里还没粘在地上的一座（STN-R126.2）：u8 Loose*、u16 编号；没了的到此为止；别的接着 u16 谁在用（实体）、u8 抬着没有、f32 原点 X、Z、地面高、转了几度；LooseParts 再加 u16 几件、各一件零件 */, SFortPower = 24 /* 游历里的供电变了（STN-R119.2）：u8 几栋，每栋 u8 停摆的原因（BuildingDown）；u16 发电、u16 用电。对局里这些在快照的 PvE 段里 */, SAssembly = 23 /* 拼装台上此刻摆着的（自己的或正在看的那个人的；ArenaHost.Assembly.cs 的 SendAssembly） */, STrade = 22 /* 交易窗口此刻的样子（ArenaHost.Trade.cs 的 SendTrade） */, SBuildPace = 21 /* 在建的进度变了快慢（STN-R72）：u8 几栋在建，每栋 u8 第几栋、u16 还要多少步（没人帮的速度）、u8 旁边站定了几个人。客户端照 BuildPace.Done01 自己往前推着画 */ /* SGearDef 18：地上出现了一件清单之外的装备（别人自己造的）：u16 它在这一局装备表里的序号、Str 文本。自己仓库和背包里的本来就是按文本发的，不用它 */, SVehicleDef = 13 /* 这一局多了一种载具单位（ARC-R250）：u16 单位编号、Text 蓝图文本；客户端用同一个 AddVehicleUnit 加，编号必须一样 */;
        /// <summary>有人在你听得到的频道里说了一句（STN-R170，服务器的 ChatApi.cs）：u32 编号（越大越晚）、Str 频道的键、Str 谁说的（昵称）、Text 话、u8 几件物品、各一个 Str（ChatItems.cs）。以前说的、没连着对局时说的走 GET /chat。</summary>
        public const byte SChat = 28;
        /// <summary>SReject 的原因：握手或入场请求被拒绝，服务器不会再回别的。消息体是 u8 原因 + u8 服务器的协议版本（这两个字节的位置不随版本变）。</summary>
        public const byte RejectVersion = 1, RejectSide = 3, RejectMalformed = 4, RejectInProgress = 5; // 2 原来是“机体不合法”：机体不再由客户端指定（v42）
        /// <summary>SNotice 的种类（STN-R63）。</summary>
        public const byte NoticeOnline = 1, NoticeOffline = 2, NoticeRequest = 3, NoticeFriends = 4;
        /// <summary>SNotice：你所在的内部关卡结束了，回外面去——它所在的建筑被地主换了（STN-R73“在内部关卡时建筑发生变化应该直接结束关卡，把人传送出去”）。</summary>
        public const byte NoticeLevelClosed = 5;
        /// <summary>
        /// SNotice：队伍里的事（STN-R159，照魔兽世界；规矩在服务器的 Parties.cs）。about 是说的谁的昵称。消息的写法没变，所以协议版本没动：老客户端不认得的种类只当“名单变了”。
        /// Invited 有人邀请你；Declined 你邀请的人拒绝了；Expired 你邀请的人没接（过期、他进了别的队）；Withdrawn 发给你的那份邀请不算了；
        /// Joined 有人进队（about 是自己：你进了队）；Left 有人退队；Kicked 有人被请出（about 是自己：你被请出了）；Leader 队长换成了 about；Disbanded 队伍解散了。
        /// </summary>
        public const byte NoticePartyInvited = 6, NoticePartyDeclined = 7, NoticePartyExpired = 8, NoticePartyWithdrawn = 9, NoticePartyJoined = 10, NoticePartyLeft = 11, NoticePartyKicked = 12, NoticePartyLeader = 13, NoticePartyDisbanded = 14;
        /// <summary>
        /// SNotice：召集（STN-R160，规矩在服务器的 Parties.Summons.cs）。about 是说的谁的昵称（Failed 是没开成的原因）。
        /// Summoned 队友召集你；Go、Stay 你召集的人答了去、不去；Depart 出发了，该连进去了；Off 召集取消了；Missed 没答，他们先走了；Failed 你召集的那一局没开成。
        /// </summary>
        public const byte NoticeSummoned = 15, NoticeSummonGo = 16, NoticeSummonStay = 17, NoticeSummonDepart = 18, NoticeSummonOff = 19, NoticeSummonMissed = 20, NoticeSummonFailed = 21;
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
        /// <summary>CTrade 的动作：向一个人发起（u16 他的实体）、回答别人的发起（u8 同意没有）、换出价（出价）、确认或取消确认（u8）、关掉。</summary>
        public const byte TradeAsk = 1, TradeAnswer = 2, TradeOffer = 3, TradeConfirm = 4, TradeCancel = 5;
        /// <summary>STrade 的状态：没有交易、有人向你发起、你发起了在等回答、窗口开着。</summary>
        public const byte TradeNone = 0, TradeAsked = 1, TradeAsking = 2, TradeOpen = 3;
        /// <summary>CAssembly 的动作：开始拼（u8 AssemblyKind）、不拼了、拼上一件（u16 排第几、一件零件）、拆掉一件（u16 第几件）、手上拿着的那一件（u8 有没有、有就一件零件）、清空、整份换（Text 蓝图文本）。</summary>
        public const byte AsmOpen = 1, AsmClose = 2, AsmAdd = 3, AsmRemove = 4, AsmHold = 5, AsmClear = 6, AsmSet = 7, AsmBoard = 8 /* 游历里拼好的：上车开走（STN-R93） */, AsmExtras = 9 /* 建筑挂的关卡、屋里的家具整个换（Text，AssemblyDraft.ExtrasText） */,
            AsmLift = 10 /* 产区里没粘地的建筑：抬起整体（正在拼的或身边最近的那一座） */, AsmMove = 11 /* 抬着的：原点离我 f32 X、f32 Z，转成 f32 度 */, AsmDown = 12 /* 放下 */, AsmGlue = 13 /* 粘到地上 */, AsmHoldLevel = 14 /* 拼关卡时手上那一件（u8 有没有、有就一件 LevelHold） */;
        /// <summary>SLoose 说的是什么：只是挪了、换了人用；整座（零件也变了）；没了（粘住了、拆光了、收走了）。</summary>
        public const byte LoosePlace = 1, LooseParts = 2, LooseGone = 3;
        /// <summary>SAssembly 的状态：台子上没有给你看的、你自己在拼、你在看别人拼。</summary>
        public const byte AsmNone = 0, AsmOwn = 1, AsmWatch = 2;
        public const byte BuildPlace = 1, BuildRemove = 2, BuildRobot = 3, BuildPickVehicle = 4 /* 从停车场选一台停到车位上：u8 收着的第几台（TPL-R44、R45） */, BuildSortieVehicle = 5 /* 出击：停车场里收着的第几台直接摆到车位外面（u8，STN-R99.4、R100） */;
        public const int TerrainChunkBytes = 32000;
        public const int MaxNameChars = 16;
        // 实体标志位（u16，高 8 位空着）。FBeam：正在发射激光，这一行后面多一个 u16 是照着的目标（NoEntity 为没照到人，BeamSweep 为横扫）
        public const int FAlive = 1, FGolden = 2, FSafe = 4, FDodge = 8, FHidden = 16, FBeam = 32, FStagger = 64, FWindup = 128;
        // 第 8 到 10 位是体型（SizeShift）。载具与降落伞（ARC-R289：别人的车也看得见）：FChute 打着降落伞；FRocketUp 火箭跳正往上冲；FRocketDash 火箭冲刺当中（开着车）；FNoPower 开着的车断了电
        public const int FChute = 1 << 11, FRocketUp = 1 << 12, FRocketDash = 1 << 13, FNoPower = 1 << 14;
        public const int FLaid = 1 << 15;   // 车翻倒着（STN-R96）：这一行最后多一个字节，是倒向（Lay）
        /// <summary>标志的第 8 至 10 位：体型缩小了几档（0 没缩，7 缩到最小；肉鸽范围 6 级）。</summary>
        public const int SizeShift = 8, SizeSteps = 7;
        public const float SizeMin = 0.69f; // 7 档对应的体型倍数：体积 1/3 的立方根
        /// <summary>
        /// 快照里按种类分段的实体种类个数：有身体的三种（玩家、机器人、怪物），按 EntityKind 的次序。
        /// 建筑（EntityKind.Structure，排在它们后面）不在其中：它不会动，耐久在对局状态段里（WritePve）。
        /// </summary>
        public static readonly int KindCount = (int)EntityKind.Structure;
    }
}
