# 代码地图（自动生成，2026-12-25）

每个代码文件第一行的说明汇总在这里。**改了文件第一行的说明、加了或删了文件，就重新生成**：在仓库根目录跑 `python3 tools/code-map.py`。没有说明的文件标“（没有说明）”；新写的文件请在第一行写一句它管什么。

规矩见 `docs/CODING-STANDARDS.md`：一件事只写一套逻辑；单个代码文件不超过 500 行；模拟核心是唯一的规则实现，客户端只画、只预测。

## 从哪里看起

- **一局对战怎么走**：`Simulation.Step.cs`（每个 tick 的先后）→ `Simulation.Players.cs`、`Simulation.Units.cs`、`Simulation.Move.cs`、`Simulation.Weapons.cs`、`Simulation.Damage.cs`。
- **人的移动（服务器与客户端预测是同一段）**：`Motor.cs`、`MotorState.cs`、`MotorField.cs`。
- **规则与数值**：`Rules.cs`、`RuleTypes.cs`、`Rules.Create.cs`（单位、武器表）、`Rules.Sets.cs`（各玩法的规则集）、`PveRules.cs`。调参串（`A.B.C=值`）由 `MatchRuleSet.ApplyTuning` 套上。
- **首领**：身体与招式的数据 `BossBody.cs`；模拟里的姿势、选招、生效 `Simulation.Boss.cs`；巨大化 `Simulation.Grow.cs`；卡肉与腿部倒地 `Simulation.BossHits.cs`；部位破坏 `Simulation.Damage.cs`（HitPart）；命中体积 `Hit.cs`；客户端 `P0cApp.Boss.cs`、`P0cApp.HitStop.cs`、`ArenaView.Boss.cs`。
- **堡垒与载具**：`Blueprint.cs`、`Fortress.cs`、`FortSpec.cs`、`FortPower.cs`、`FortRepair.cs`、`CommandRoom.cs`、`Vehicle*.cs`、`ZoneFort.cs`。
- **内部世界**：`Level*.cs`、`Mech*.cs`、`TerrainSolids*.cs`、`Infiltration.cs`。
- **协议**：`Net/Protocol.Ids.cs`（版本号与每一版改了什么、消息编号）、`Net/Protocol.cs`、`Net/Protocol.Segments.cs`、`Net/ArenaHost*.cs`（房间）、`Net/ClientCore*.cs`（客户端）。
- **检查**：模拟测试 `tests/P0b.Sim.Tests`；客户端编译检查 `tools/client-compile-check`；自动对局 `server/P1k.PveMatch`、基线 `server/P1e.BotBattle`。

## 模拟核心（服务器与客户端共用）（`packages/com.starstaker.sim/Runtime`，157 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `AimAssist.cs` | 36 | 自动瞄准选谁（只是“朝哪里瞄”的决定，命中判定不在这里）。放在模拟包里是为了能测：客户端把候选目标离准星（俯视时是鼠标）的屏幕距离算好交进来。 |
| `AirFortScene.cs` | 40 | 空中堡垒的演示场景（ARC-R434，用户 2026-12-14 22:45：“请为空中堡垒设计一个场景，远程土著打浮空堡垒的底部，把外墙打破， |
| `Arena.cs` | 217 | 八角笼的进出、回合、金边与地形轮换（V0.25.4–V0.25.6）。 |
| `Assembly.Level.cs` | 117 | 拼装台上的横版关卡（STN-R85.1 第三种，STN-R135）和箱庭关卡（STN-R142）：草稿里装的是一份关卡蓝图，不是零件。 |
| `Assembly.cs` | 270 | 蓝图试验场的拼装台（STN-R61“蓝图试验场接入蓝图编辑器……建造方式照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、 |
| `Basics.cs` | 64 | 权威模拟的基础类型。模拟在 XZ 平面上进行（P0b 只测地面战斗的开销；飞行高度留待 P0c）。 |
| `Battlefield.cs` | 375 | 搭战场（TPL-R01：“将所有对局和玩法放在一个流程里，搭建战场，先判断地形，是平地还是迷你星球还是壳中斗还是八角笼，再判断是PvP 还是pve，再判断双方各是谁， |
| `Beams.cs` | 190 | 能源光束（ARC-R74，用户 2026-12-12 09:13：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”）。 |
| `Blueprint.cs` | 497 | 蓝图与定型（统一架构 A2 的第一步，ARC-01、ARC-03）：堡垒、载具、内部关卡共用的数据与“搭建时自由、运行时定型”的那一步（BLD-08）。 |
| `BossBody.cs` | 294 | 首领的方块体与动作模组（BOSS-R01 至 R04，用户 2026-12-11 23:51；ARC-R452，用户 2026-12-15 00:49： |
| `BuildingSet.cs` | 90 | 一座堡垒里的“哪几栋”（还在的、是外墙的、正在修的……）。 |
| `CarBots.cs` | 68 | 车队第二轮：自己开、自己打的车（STN-R99.3“驾驶座和核心可以同装……没人开就听 RTS 指令”、STN-R111“载具装了机器人核心就可以接受rts指令”）。 |
| `ChatItems.cs` | 60 | 聊天里发的物品（STN-R171.3“聊天频道里需要能够发布物品信息，比如武器装备素材”，照魔兽世界的物品链接）：一句话里夹着几件东西，别人点一下看得到是什么。 |
| `ChatLog.cs` | 86 | 聊天，客户端手上存着的（STN-R170）：有哪几个标签、每个标签里的话、哪个标签有没看过的话。画面和点击在 P0cApp.Chat*.cs，频道和话算数的在服务器（Chat.cs）。 |
| `ColonyWorld.cs` | 200 | 可殖民星球上的产区：每颗星球 60 个，一个产区用“星球 + 1 到 60 的编号”来指（TPL-R06：“产区号不要自增长，按星球+编号1-60即可”；WLD-07、41 每颗可殖民星球固定 60 个产区）。 |
| `CommandBox.cs` | 125 | 指挥室里的储物箱与传送门（ARC-R350、R353、R363、R375，ARC-R30、R31、R35、R36、R38、R366；用户 2026-12-14）。 |
| `CommandRoom.cs` | 330 | 指挥室（ARC-R350 至 R373，用户 2026-12-14）。 |
| `Commanders.cs` | 161 | 指挥层的控制器：代打指挥、机器人指挥、连招（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Contracts.cs` | 291 | 模拟对外的接口形状：指令（TDD-05 A6）、事件流（A8）、伤害管线阶段（A4）、胜负判定器（A3）。 |
| `Controllers.cs` | 359 | AI 作为“虚拟玩家”（TDD-05 A6）：只通过 WorldView 感知（受视野限制），只通过 ICommandSink 行动。 |
| `Cross.cs` | 247 | 主武器的交叉特性（特性项链，GDD-02-R009 至 R028）：五种主武器、交叉特性的数值（CrossRules）与各条特性的结算。 |
| `EquipRules.cs` | 303 | 装备属性的规则数值（V0.27.2，GDD-05-R002、R006、R007）。六种属性各 0 到 10 级；逻辑在 Simulation（MaxShieldOf、Regen、充能）与 PlayerMotor（移动速度）。 |
| `Facilities.cs` | 89 | 功能设施的种类表（ARC-R382 至 R387，用户 2026-12-14 19:16–19:22）：一种设施的存档词、名字、占位颜色、断电排在哪一级、室内摆的样子都写在这一处； |
| `FloatText.cs` | 102 | ---- 小数写成文字：同一个 float 在任何运行环境写出来逐字相同 ---- |
| `Formations.cs` | 107 | 车队第三轮：阵型（STN-R97.2“阵型”；细节设计第三节第 5 条，STN-R100 确认：间距两半径 + 2 米、格子只在选阵型时分一次、跟随中开火不追、普通机器人也能用）。 |
| `FortBuild.Construction.cs` | 251 | 在建的建筑（2026-12-21 从 FortBuild.cs 原样拆出再加：代码文件不超过 500 行）： |
| `FortBuild.Funds.cs` | 63 | 对局里花的素材：仓库带进对局（TPL-R34“所有pve对局都需要把仓库带进对局，PvP 是禁用仓库的”）。建筑、载具、机器人都从这一本账上扣 |
| `FortBuild.cs` | 356 | 对局里当场建造（对局模版第五步 5b，TPL-R15、R16、R17、R24）：占领无主产区时，玩家兑换一栋建筑放在空地上。 |
| `FortCarry.cs` | 106 | 当场建造放一栋、拆一栋以后，场地照新的一座重新定型（ApplyFortLayout），建筑重新编号、按栋按零件记的状态都重新开始。 |
| `FortColumn.cs` | 277 | 空中堡垒第三步：升降光柱，与光柱处的渗透（ARC-R400、R410、R411、R415；R417–R421 改过，用户 2026-12-14 20:05–21:36）。 |
| `FortDoors.cs` | 100 | 堡垒的门（ARC-R305、R307 至 R310，用户 2026-12-14）： |
| `FortEdge.cs` | 78 | 守方不会从自己的空中堡垒上走下来；真的掉下来也不摔伤（ARC-R422，用户 2026-12-14 21:36： |
| `FortFloat.cs` | 218 | 空中堡垒第二步：坠落与升回、浮空组件自己的耐久（ARC-R402、R403、R405、R406、R409、R410；用户 2026-12-14 20:05–20:47）。 |
| `FortMechanisms.cs` | 38 | 堡垒上的机关在对局外自己来回动（清单第 4 项；ARC-R389，用户 2026-12-14 19:49：“闲逛时机关自己来回动”）。 |
| `FortParking.cs` | 98 | 设施门口自带的一块地（TPL-R43 至 R50）：载具车间大门外一个车位（停车场，TPL-R44、R45），机器人车间大门外一个展示位（站一台模特，TPL-R49、R50）。 |
| `FortPower.cs` | 233 | 设施状态与供电（统一架构 A3 第二步；ARC-06、ARC-R07、R09、R11、R12、R38；GDD-06-R015.4；用户 2026-12-12 06:57 的四点）。 |
| `FortRepair.cs` | 211 | 堡垒的损伤与维修（ARC-R323 至 R331，用户 2026-12-14 09:28、09:41）： |
| `FortSpec.cs` | 174 | 玩家搭的堡垒（ARC-R299 编辑器堡垒模式、R301 能放什么、R302 限制、R303 建房时选）。 |
| `Fortress.cs` | 338 | 堡垒在地形里的那一半（PVE-07、08；统一架构 A2、A3，ARC-R39 至 R46）：堡垒是一份蓝图（Blueprints.Fort）定型出来的方块体， |
| `Furniture.cs` | 204 | 设施屋里的家具（ARC-R445、R446，用户 2026-12-14 23:35：“港口和七种娱乐设施的屋里先空着，具体放什么东西可以在蓝图编辑时让玩家自己设计…… |
| `GearForge.cs` | 131 | 装备的制造和拆解（设计文档 V0.27.6 第一百七十一节；TPL-R147 至 R150、R152；归档 GDD-05）：规矩和价目都在这里，服务器的装备库（EstateStore 的 Gear.cs）、 |
| `Growth.Loot.cs` | 413 | 局内成长：元素、装备与素材的丢与掉、地上没捡的怎么结算、被打死时掉什么（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：UseElement、DiscardElement、DiscardGear、DiscardMaterial、Wearing、Owns、DropMateria… |
| `Growth.Objects.cs` | 254 | 局内成长：副武器放出来的东西、每个 tick（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ThrowPoint、RemoveObject、CountObjects、TargetObject、HitObject、SmokeRadius、SegCircle、InSmoke、S… |
| `Growth.cs` | 260 | 局内成长（V0.27.1，PVE-73 起）：肉鸽三个维度的等级与元素（GDD-04）、五种副武器（GDD-03）、素材清单（PVE-75）。 |
| `GrowthRules.cs` | 240 | 局内成长的规则数值（V0.27.1，PVE-73 起）：肉鸽三个维度（GDD-04）、五种副武器（GDD-03）、素材掉落（PVE-25、46）。 |
| `Hit.cs` | 224 | 命中几何的唯一实现（PVE-30）：瞄准线、近战扇形、弹道线段、追踪弹道各一份。 |
| `Infiltration.cs` | 173 | 从堡垒外面闯进内部世界（ARC-R203 第 2 步的模拟那一半）。 |
| `Inner.cs` | 347 | 内部世界的对局那一半（统一架构 A4 第一步；IW-006、010 至 012、020 的检查点与起终点；ARC-R60 至 R63）。 |
| `Landform.cs` | 454 | 产区地貌（WLD-74 至 WLD-101、WLD-89）：由（地貌、边长、种子）确定性地生成高度场、水位、流沙、天然障碍。 |
| `LandingScene.cs` | 67 | 运输船落点的两个测试场景（用户 2026-12-15 20:49：“那先把没做完的先做完，生成需要的场景来测试”，STN-R44）。测试用，不是玩法。 |
| `Level.Bake.cs` | 135 | 关卡蓝图的定型、通关录像（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Build、ToSolid、CrateCount、BuildUnchecked、PlayRules、VerifyClear |
| `Level.Check.cs` | 238 | 关卡蓝图的检查（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：CheckMech、Dist3、PostDist、OnCurvedNow、NotOnCurvedYet、Validate、OnCurvedTop |
| `Level.cs` | 377 | 关卡蓝图（统一架构 A4；ARC-R18、ARC-R71，用户 2026-12-12 08:58：“内部世界不管是横板过关还是箱庭解谜，都是允许玩家在蓝图里自己设计的…… |
| `LevelChallenge.cs` | 29 | 挑战别人传上来的一关（STN-R157“采用并行的方法，单人在本机玩，多人在服务器上建房间”）： |
| `LevelClears.cs` | 49 | 自己通关过的关卡（ARC-R72“必须自己通关一遍”、STN-R135 第 4 步）：试玩从起点走到终点，录像记在这里；拼装台的“上传”亮不亮、传什么都问它。 |
| `LevelEditor.Blueprint.cs` | 301 | 关卡编辑器：变成关卡蓝图、从关卡蓝图读回（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Problems、BodyCentre、ToBlueprint、IsMech、Repiece、FromBlueprint |
| `LevelEditor.Box.cs` | 169 | 关卡编辑器：在台子上拼箱庭（STN-R142）——每一件怎么转、此刻占着的长方体、点画面点到哪里手就放到哪里、手下面离多高、再来一件往哪摆。 |
| `LevelEditor.Curved.cs` | 302 | 关卡编辑器：在拼装台上往星球、壳房间里摆（STN-R151）——按手的高度摞起来、悬空，挨着别的方块对齐（位置和朝向）；挪动、改大小星球和壳时里面的东西跟着走。 |
| `LevelEditor.Hand.cs` | 216 | 关卡编辑器：拼装台上的手在平地和星球、壳上怎么走（STN-R151 第 2 步）——手记住自己的朝向，跟着平移；左右前后沿球面走，举高放低沿那里的“上”； |
| `LevelEditor.Hold.cs` | 104 | 关卡编辑器：拼装台上举着一件（横版关卡，STN-R85.1、R135）——举起来是什么样、摆上、把摆好的一件拿起来挪；零件库分几页、每一件的中文名。 |
| `LevelEditor.Place.cs` | 208 | 关卡编辑器：放置、移动、吸附、删除（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Place、Move、MoveItem、Halves、MoveEnd、KeepLift、SphereLift、RoomList、CurvedTable…… |
| `LevelEditor.Settings.cs` | 177 | 关卡编辑器：拼装台上的机关（横版关卡拼装第 3 步，STN-R85.1、R135）——连线不分先点哪头、剪线、两头的东西单独挪一头、每一件能改的设置、台子上旁观的人看到的那一件。 |
| `LevelEditor.Wires.cs` | 195 | 关卡编辑器：连线、连在一起的水（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Connect、Disconnect、IsArea、ResizeRoom、NextFloor、RoomName、LinkNames、RoomOf、CrossRoomLinks、TeleportAc… |
| `LevelEditor.cs` | 175 | 关卡编辑器的模型（统一架构 A4 第六步；IW-028“组件化编辑器支持放置、吸附、配置、事件连接；禁止任意用户脚本”）。 |
| `LevelSearch.cs` | 21 | 搜关卡（STN-R147“搜索出来进行挑战”）：安保测试房间的操作台上，自己的、别人的两张列表用同一条规矩。 |
| `LevelTypes.cs` | 149 | 内部关卡用到的类型：定型好的关卡、机关零件、房间、守卫、关卡流程（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Levels.cs` | 371 | 手写的内部关卡（测试关、机关一览、箱庭测试关……）（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Loadout.cs` | 266 | 装备与词条（V0.27.2，GDD-05）：一名玩家穿了哪七件，每件上有哪些词条、属于哪一套；合不合规；合起来是多少属性、几件套。 |
| `LooseFort.cs` | 117 | 产区里现场拼、还没粘在地上的建筑（STN-R126.2“在建筑完工之前并不粘在地上，允许玩家抬起整体进行调整角度和位置……作为一个占位物体存在， |
| `Market.cs` | 61 | 交易所的买卖规则（ARC-R339、R340，用户 2026-12-14：全服共用一个交易所，卖素材换货币、用货币买素材，抽税 15%；设定按魔兽世界拍卖行，从最低价的开始买）。 |
| `MatchEntries.cs` | 89 | 对局的入口（对局模版第四步，TPL-R01、R12）：玩家从哪个入口进（服务器房间的 mode=、启动参数 --arena 的词），就是选了哪一张模版。 |
| `MatchTemplate.cs` | 126 | 对局模版（TPL-R01、R03、R06；设计文档 V0.27.6）：一局对局由一张表说清楚—— |
| `MatchTemplates.cs` | 241 | 对局模版的表（TPL-R01；设计文档 V0.27.6 第二、三节）：每个规则集的名字是一张填好的模版。加一种对局是在这里加一张表，不再另写一个函数。 |
| `Mech.Devices.cs` | 257 | 机关：倒计时板、传送、门等各种装置的每一步（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：StepCountdownPlate、StepShooter、StepTeleport、Stepped、OnPad、PlayersPresent、SomeoneOn、SomeoneIn… |
| `Mech.Sensors.cs` | 221 | 机关：感应器、尖刺、射击装置（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SomeoneNear、StepMech、Strike、Strikable、CrateLost、MechMelee、MechBlast、MechShot |
| `Mech.cs` | 271 | 机关在模拟里的那一半（统一架构 A4 第二步；IW-020、IW-037、IWA-05、IWA-06；ARC-R65、R66）。 |
| `Motor.Drive.cs` | 78 | 车头会转（STN-R96.1“做，先做车头会转”；细节设计第一节，STN-R100 确认）：蓝图搭的载具有车头和车速，前后是油门和倒车，左右是转弯。 |
| `Motor.Tip.cs` | 111 | 车会翻：什么时候翻（STN-R96.2、R103、R104；细节设计第二节第 3、4 条）。规则判断，不上真物理（BLD-08）；服务器和客户端预测同一段。 |
| `Motor.Zones.cs` | 45 | 玩家运动里问“这里是不是安全区、走不走得进去”的两段（2026-12-21 从 Motor.cs 原样拆出：代码文件不超过 500 行）。 |
| `Motor.cs` | 479 | 玩家角色的移动与出手判定。客户端预测和服务器调用的是同一个函数，输入是量化后的 InputCmd， |
| `MotorField.cs` | 259 | 走一步时身边的东西：障碍、场上物件的形状、力场（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `MotorState.cs` | 107 | 运动状态与走一步的结果（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `NativeGarrison.cs` | 68 | 有土著堡垒的占领局：土著的驻军（TPL-R55“土著既守堡垒”；TPL-R57 第 4、6 条；V0.27.6 第六十五节第三步）。 |
| `NativeLevels.cs` | 63 | 土著堡垒的每一栋挂哪一关（STN-R149）。正式的关卡由用户自己搭（ARC-R197），在拼装台搭好、通关、上传以后标成“给土著堡垒用”就进池子（服务器 LevelStore）； |
| `OpponentProfile.cs` | 130 | 对手档案（TPL-R77“增加模拟玩家的对手工具，分别具有不同的肉鸽等级和装备，用来平衡和测试”；设计文档 V0.27.6 第九十节、第九十五节）： |
| `PartyRules.cs` | 51 | 队伍里两边都要问的规矩（STN-R159、R160）：一支队伍最多几个人；哪几种对局只有队长能开、一方按几个人开；对着一个人（队伍框的一格、别人头顶的名字、好友名单的一行）此刻能做哪几件事。 |
| `Perf.cs` | 60 | 词条与套装效果在一局里的表现（EQP-26：记进数据收集，用来平衡数值）。 |
| `Placement.cs` | 132 | 摆位：把每一方放在哪——只在这一处（对局模版第三步，TPL-R01：“把对应的玩家或者土著放在对应的进攻或者防御位置上”；设计文档 V0.27.6 第三节第 5 栏）。 |
| `Pve.Pvp.cs` | 112 | 产区 PvP（TPL-R10 至 R12、R78、R79；设计文档 V0.27.6 第十五、九十一、九十二节）：地主一方守堡垒，别的玩家一方乘运输船落在进攻方落点来攻。 |
| `Pve.Roster.cs` | 126 | 产区 PvP 里每一方带进来的自有机器人（永久、强化；TPL-R85、R88、R98、R101；设计文档 V0.27.6 第一百一十六节）。 |
| `Pve.Zone.cs` | 330 | PvE：土著拆堡垒、信标、地貌的招牌事件、能源动物（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WeakestFortBuilding、NativeAdvance、DefaultBeacon、BeaconValid、PlaceBeacon、StepZoneEvent、Se… |
| `Pve.cs` | 420 | 主动 PvE 对局（V0.26.9）：对局的节奏、土著的进攻、堡垒的八个象限、地貌的招牌事件、能源动物。 |
| `PveRules.cs` | 374 | 主动 PvE 对局的规则数值（V0.26.9，PVE-01 至 PVE-37）。全部是占位：取自原型 P1k 给负责人看过的数字，或在旁边写明理由。 |
| `Registry.cs` | 30 | 按名字登记的内容（代码审查 2026-12-14：载具、堡垒、产区里的堡垒、关卡原来各有一份同样写法的登记表，而且只加不删）。 |
| `RobotBuild.cs` | 140 | PvE 对局里的机器人怎么来、怎么付（对局模版 5e，TPL-R32、R33、R34）。所有 PvE 对局都收素材（仓库带进对局）；PvP 的机器人是另一套规矩（归档 GDD-06），不走这里。 |
| `RobotForge.cs` | 148 | PvP 机器人的制造（设计文档 V0.27.6 第一百一十四节；TPL-R85、R88 至 R93、R98、R101；归档 GDD-06）：永久机器人和强化机器人是玩家在空间站里造的资产。 |
| `RoomTable.cs` | 318 | 房间表与弯曲的地面：位置、地面块、弯的会动件与零件（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `RuleTypes.cs` | 339 | 规则集里用到的类型：武器、单位、部位、运兵舱、区域、阵营、对局参数、内部世界的规则（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Rules.Create.cs` | 371 | 规则集的占位数值表、身份（名字 + MatchParams）与按名字取规则集的唯一入口、数值覆盖（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Rules.Sets.cs` | 134 | 各种玩法的规则集的入口和它们的来历（每个名字现在是一张模版，经 Battlefield.cs 的流程造出来，TPL-R01；这里留着按名字取的函数和原来的说明）。 |
| `Rules.cs` | 288 | 对局规则集（TDD-05 A2）：一场对局的规则由数据描述，不按模式写分支。 |
| `Secondary.Rules.cs` | 206 | 副武器：通用规则（挡攻击、挡视线……）、能量站的增益（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Stops、Crosses、ObjectStops、SegSphere、AreaObjects、SweepObjects、AimsAtObject、BlastObjects、… |
| `Secondary.Use.cs` | 196 | 副武器：换装、精英与首领的副武器、使用、每个 tick 场上的东西（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Equip、DropSecondaryEffects、GiveNpcSecondary、NpcSecondary、UseSecondary、StepWearer… |
| `Secondary.cs` | 500 | 副武器实体的行为与套装效果（V0.27.2，GDD-03、GDD-05-R010）。 |
| `Shape.cs` | 300 | 场地形状：位置一律存成“地面坐标 + 沿当地‘上’方向的高度”，由形状负责换算到真实三维。 |
| `Simulation.Boss.cs` | 218 | 首领的动作模组在模拟里的那一半（BOSS-R01 至 R04、ARC-R452）：姿势、命中体积、选招、生效段扫到谁。身体与招式的数据在 BossBody.cs。 |
| `Simulation.BossHits.cs` | 50 | 打在有方块体的首领身上以后发生的两件事：卡肉（出手的人攻击动作停一小段）与腿部倒地。部位的破坏与切断在 Simulation.Damage.cs（HitPart），这两件由它和 Damage 调。 |
| `Simulation.Commands.cs` | 267 | 模拟收到的指令（ICommandSink）与运兵舱。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Damage.cs` | 204 | 伤害管线与死亡。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Grow.cs` | 129 | 首领的巨大化：濒死读条、玩家打断、变成巨大化以后的单位、补时（ARC-R461、R472 至 R479、R498）。成员：Growing、Grow01、GrowHitsNeeded、CanGrow、GrowCheck、GrowHit、StepBossGrow、GrowIntoTheOpen、Gr… |
| `Simulation.Move.cs` | 340 | 移动与碰撞、弹道。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Players.cs` | 197 | 玩家的动作：按输入走一步、出手。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Station.cs` | 136 | 空间站里的八角笼（V0.27.5，STN-R15、R21；规则照 ARE、MAP）：访客从红门、蓝门走进笼子就成了红方、蓝方，出来又是访客。 |
| `Simulation.StationTrial.cs` | 110 | 空间站装备制造中心的试验区（V0.27.6 第一百七十四节；TPL-R147 至 R150、R160、R161）：靠窗一边三分之一的长条（StationLayout.Trial*）。 |
| `Simulation.Step.cs` | 320 | 模拟的主循环（每个 tick 的先后）、空间哈希、视野。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Tip.cs` | 101 | 车会翻：模拟里的那一半（STN-R96.2、R103、R104；细节设计第二节第 3、4 条）。坡、台阶在 PlayerMotor.TipCheck（服务器和客户端预测同一段）。 |
| `Simulation.TrialKit.cs` | 186 | 空间站装备制造中心的试验箱（V0.27.6 第一百七十五、一百七十六节；TPL-R147“玩家可以自己拿取临时装备和肉鸽元素，在一个立体空间里随意试验各种毕业装战术”、R149、R156、R158、R165）。 |
| `Simulation.Units.cs` | 311 | 非玩家单位的行为（机器人、怪物）。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.Weapons.cs` | 430 | 各种出手（光束、横扫、抛射、爆炸）、硬直、瞄准与近战找目标、延迟补偿的历史位置。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。 |
| `Simulation.cs` | 431 | 权威战斗模拟：固定步长、确定性、单线程、tick 内不分配内存。 |
| `Six.cs` | 229 | 肉鸽 6 级效果（GDD-04-R003 至 R008）。 |
| `SolidGroup.cs` | 115 | 成组的方块体：姿态、整组移动、轨迹（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `Solids.cs` | 422 | 方块体（ARC-04，统一架构第一段 A1 的第一步）：堡垒的外部与内部关卡共用的碰撞几何。 |
| `Squad.cs` | 126 | 战术小队 PvP（GDD-12 摘要：“小队无机器人”“摧毁对方船”“20分钟死斗”；用户 2026-12-11 13:27 的裁定 SQD-01 至 SQD-07）。 |
| `SquadGround.cs` | 183 | 战术小队、双船的场地（SQD-13）：随机的地貌，生成半张、另一半对称；旗、两条船、每条船的出生点与掩体都在这里定。 |
| `Station.Props.cs` | 211 | 空间站各房间先摆好的东西（V0.27.5 第二步，STN-R03、R09、R10、R14）：一张表，全部是占位方块。 |
| `Station.cs` | 171 | 星系空间站的布局（V0.27.5，STN-R01 至 R05、R18；房间的排法 STN-R58）：两个并排的圆环，每个圆环五等分成五间房。数只有这一处； |
| `Status.cs` | 266 | 角色身上的状态（V0.27.2；毒素、光学迷彩、附着的真眼；传播规则 GDD-04-R012 至 R017）。 |
| `Terrain.Build.cs` | 211 | 地形：往场地里加墙、八角笼与清场（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：AddWall、Generate、ScatterWalls、OutsideOctagon、LoadArenaTemplate、Put、PackBits、LoadBits |
| `Terrain.Curved.cs` | 278 | 地形：球面房间里跟着球面弯的方块（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：BoxesIn、SetCurved、CurvedDistSq、CurvedBody、CurvedCentre、Near、Beside、BoxLocal、BoxPoint、Round…… |
| `Terrain.Ground.cs` | 217 | 地形：身体站在哪、头顶多高、掩体高度（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SphereBody、SlideAlongWall、HasWalls、Terrain、Solid、Kind、BlocksSpan、Headroom、CoverTop、Height…… |
| `Terrain.Landing.cs` | 312 | 地形：运输船落在产区的哪里（V0.27.5 第十七节，STN-R33、R35；NPC-28、29、34，WLD-52）。 |
| `Terrain.Nav.cs` | 107 | 地形：寻路格（地面单位绕路用）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：EnsureNav、NavOpen、WalkClear |
| `Terrain.Sight.cs` | 212 | 地形：视线、壳体场地的模板、圆形身体挡不挡（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Los、LosShell、LoadShell、SolidAt、Set、CircleBlocked、ClearDisc |
| `Terrain.Station.cs` | 77 | 地形：空间站的墙（V0.27.5）。圆筒壳体的格子里，按 StationLayout 立起隔墙（留门洞）和两圈之间的那一段（留通道）。 |
| `Terrain.cs` | 273 | 地形：1 米格子的占用网格。墙块是标准格子（P0-PLAN：只做标准碰撞体墙块）。 |
| `TerrainSolids.Bodies.cs` | 119 | 地形里的方块体：倒圆的车身挡不挡、顺墙滑开、挡视线（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：RoundedBlocks、BodyCapsuleBlocks、SolidsGround、SlidesOffSolid、NavSolidsContain、SolidsConta… |
| `TerrainSolids.Movers.cs` | 338 | 地形里的方块体：会动的东西（平台、水、箱子）的位置与推动（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：CurvedMoverInfo、StaticBoxCount、LoadCurvedMovers、LoadCurvedLevel、PlaceCurvedMovers、Car… |
| `TerrainSolids.Rails.cs` | 170 | 地形里的方块体：颠倒重力、滑轨、门（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：InvertedAt、StickToMagnet、RideRail、ApplyZones、SetDoorsOpen、DoorSolid、DoorCurved、IsWaterBox |
| `TerrainSolids.cs` | 403 | 方块体接进地形（ARC-04，统一架构 A1）：移动、落脚与滑落、头顶、视线、弹道、寻路问的都是 Terrain 的那几个函数， |
| `Trade.cs` | 74 | 面对面交易（STN-R72.4“面对面交易窗口，不抽税”——照魔兽世界：双方各放东西和钱、都点确认才成交；素材、装备、普通货币）。 |
| `TwoTap.cs` | 23 | 要点两下才做的按钮（ARC-R338“删除加一步确认”；好友的删除、屏蔽也是）：第一下只记住是哪一个，按钮换成“再点一次”，同一个再点一下才做。 |
| `Vehicle.cs` | 466 | 载具搭建（ARC-R227，用户 2026-12-13 17:40：“开始实现载具搭建吧”）第一段 V1a：载具的蓝图、验证、由零件算出的性能。 |
| `VehicleArms.cs` | 429 | 载具的攻击组件（V2b；ARC-R264 至 R269、R271）：火炮、激光炮、锯齿、铁笼；风扇（V2c，ARC-R267）也在这里（开着车一直吹）。火箭跳、火箭冲刺在 PlayerMotor 里（ARC-R266、R281 至 R283），落地砸人在这里（RocketStomp）。 |
| `VehicleBuild.cs` | 201 | 对局里造载具（ARC-R250 至 R258）。 |
| `VehicleEditor.Furniture.cs` | 113 | 编辑器里给设施摆家具（ARC-R445、R446）：加一件、挪、转、拿掉。位置是那间屋自己的坐标，吸到格子上、夹在屋里。 |
| `VehicleEditor.Hold.cs` | 130 | 举起、旋转、拼上（蓝图试验场的拼装台，STN-R61“照王国之泪：举起一件、旋转调好角度、再拼上”、R85；ARC-R228 粘表面、R412 45 度一档、5 度微调）。 |
| `VehicleEditor.cs` | 462 | 载具编辑器的模型（V1c；ARC-R226 同一个编辑器、R228 同一套块按造物区分：载具三轴可转、贴着表面粘；R248 零件固定尺寸；R249 存在蓝图里、保存就上传）。 |
| `VehicleLay.cs` | 158 | 车会翻（STN-R96、R103、R104；细节设计第二节）：六种倒向，定型时每种倒向各算一份（不在对局里算）。 |
| `VehicleMech.cs` | 207 | 载具的运动机构（ARC-R260：按规则运动，不做真实物理；R261 机构只给创作空间，走法仍由移动组件定；R270 形态是玩家用机构搭出来的）。 |
| `WorldView.cs` | 394 | 控制器看到的世界（WorldView）（2026-12-14 原样拆出：代码文件不超过 500 行） |
| `ZoneFort.cs` | 457 | 把堡垒落到产区（ARC-R314 至 R318，用户 2026-12-14“好的，先做1-3”之后的四个选择）： |
| `ZoneGarage.cs` | 262 | 产区的载具和停车场（对局模版 P2；TPL-R43 至 R47）。 |
| `ZoneKeep.cs` | 124 | 载具和机器人留在产区上（对局模版 5f-3）。 |
| `ZoneManage.cs` | 88 | 产区管理面板上的数（STN-R67 第 1 步）：一个产区存着的内容（ZoneState）算成面板要写的那几样—— |
| `ZoneOutline.cs` | 69 | 产区上堡垒的粗略轮廓（轨道上的远眺图、低空飞过时看到的样子）。 |
| `ZonePower.cs` | 140 | 产区的供电计划（STN-R67 第 3 步“供电分配”，NPC-03“玩家决定……供电分配”；用户 2026-12-20：每座设施一行、能关、排断电先后）。 |

## 模拟核心：联网（协议、房间、客户端预测）（`packages/com.starstaker.sim/Runtime/Net`，28 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `ArenaHost.Assembly.cs` | 292 | 对局宿主：拼装台（STN-R61、R85、R86；规矩在 Assembly.cs）。空间站蓝图试验场的那一处谁都能拼；自己产区游历时载具车间门口那一处只有地主能拼（STN-R91）。 |
| `ArenaHost.Build.cs` | 229 | 对局宿主：当场建造（对局模版 5b-2，TPL-R15、R21、R24）。 |
| `ArenaHost.Calls.cs` | 46 | 对局宿主：在对局循环里调服务器给的回调（交易成交、随地拼车扣素材、存拼装草稿、问是不是好友、问屏蔽）。 |
| `ArenaHost.Gear.cs` | 152 | 对局宿主：每个人自己的装备（V0.27.6 第一百六十九节；TPL-R148、R150、R151）。 |
| `ArenaHost.Join.cs` | 294 | 对局宿主：入场、欢迎消息、下发、代打队友（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Join、SendGear、WriteBag、SendBagIfChanged、SendWelcome、SendTerrain、SendVehicleDef、SendTo、HasUnre… |
| `ArenaHost.Keep.cs` | 81 | 对局宿主：载具和机器人留在产区上（对局模版 5f-3，TPL-R17、R37、R41；模拟那一段在 ZoneKeep.cs、ZoneGarage.cs）。 |
| `ArenaHost.Loose.cs` | 203 | 对局宿主：产区里现场拼、还没粘在地上的建筑（STN-R126.2；一座的数据和算法在 LooseFort.cs）。只有游历里有。 |
| `ArenaHost.Names.cs` | 89 | 在场玩家的昵称（TPL-R177“游戏里应该在玩家角色头顶显示昵称，三种视角都需要”）：服务器按登录给每条连接一个昵称（SetSessionName）， |
| `ArenaHost.Pvp.cs` | 73 | 对局宿主：产区 PvP 的测试期入口（设计文档 V0.27.6 第九十九节）。对面是代打：真人坐在选好的一方，另一方和己方缺的席位由代打按“对手档案” |
| `ArenaHost.Receive.cs` | 266 | 对局宿主：收客户端的消息（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Receive、Handle、Reject、ValidSeat、Dispatch |
| `ArenaHost.Trade.cs` | 179 | 对局宿主：面对面交易的窗口（STN-R72.4；规矩见 Trade.cs 开头）。 |
| `ArenaHost.cs` | 432 | 对局宿主（TDD-05 B1）：一场对局的模拟、连接、控制器与事件流，全部在这一个类里；与进程内其他对局互不共享状态。 |
| `ChatWords.cs` | 7 | 聊天里的一句（STN-R170）：服务器推给客户端的（SChat）和客户端手上存着的是同一样东西。频道的键怎么写见服务器的 Chat.cs。 |
| `ClientCore.Assembly.cs` | 66 | 客户端：蓝图试验场的拼装台（STN-R61、R85、R86）。发：开始拼、不拼了、拼上一件、拆一件、手上拿着的那一件、清空、整份换（CAssembly）； |
| `ClientCore.Build.cs` | 163 | 客户端：当场建造（对局模版 5b-2，TPL-R15）。发请求（WriteBuildPlace、WriteBuildRemove），收新的一座（SFortLayout）、结果（SBuild）、能花的素材（SFunds）。 |
| `ClientCore.Hits.cs` | 310 | 客户端核心：闪避判定一致性、命中争议（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：VisualImpacts、CompareIncoming、Expire、OnHitEvent、PredictShot、RayTargetOnScreen、MeleeTargetOnScre… |
| `ClientCore.Loose.cs` | 51 | 客户端：产区里现场拼、还没粘在地上的建筑（SLoose，STN-R126.2；服务器那一半在 ArenaHost.Loose.cs）。发：抬起整体、挪和转、放下、粘到地上。 |
| `ClientCore.Predict.cs` | 197 | 客户端核心：预测校正、插值（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：TickOfInput、Reconcile、Replay、RenderTick、ProjectileTick、GetRemote、SampleRender、GetProjectiles、ScreenP… |
| `ClientCore.Receive.cs` | 283 | 客户端核心：接收（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：OnMessage、ReadTerrain、ReadLandform、ReadWelcome、ReadSnapshot、ReadEvents、Forget |
| `ClientCore.Send.cs` | 225 | 客户端核心：发送（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WriteHello、WriteBeacon、WriteRobotOrder、WriteUseElement、FieldNow、WriteBuildVehicle、WriteWear、WriteSpawnCho… |
| `ClientCore.Trade.cs` | 34 | 客户端：面对面交易（STN-R72.4）。发：向一个人发起、回答、换出价、确认、关掉（CTrade）；收：窗口此刻的样子（STrade）。规矩在 Trade.cs、ArenaHost.Trade.cs。 |
| `ClientCore.cs` | 168 | 客户端联网核心（不依赖 Unity）：自己角色的预测与校正、其他单位的插值、命中与闪避的一致性统计。 |
| `LinkEmulator.cs` | 55 | 网络条件模拟（单方向）。模拟的是 WebSocket 所在的 TCP：数据不会丢，也不会乱序； |
| `LocalMatch.cs` | 105 | 本机试玩的房间（ARC-09：试玩、创作者亲自通关都是“在本机用正式的模拟代码跑这份蓝图”）。 |
| `Protocol.Ids.cs` | 174 | 线上协议的版本和编号（2026-12-21 从 Protocol.cs 原样拆出：代码文件不超过 500 行）：协议版本的历史、每种消息的编号、标志位、各种上限。 |
| `Protocol.Segments.cs` | 390 | 协议：快照里的 PvE 对局状态段、局内成长段（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WriteMech、ReadMech、WritePve、WriteGrowth、ReadGrowth、ReadPve、ReadSnapshotHeader |
| `Protocol.cs` | 392 | 线上协议（二进制，小端）。服务器与客户端共用这一份编解码。 |
| `ProtocolTypes.cs` | 168 | 协议读出来的各种视图、读写用的 W 与 R、网络档位（2026-12-14 原样拆出：代码文件不超过 500 行） |

## Unity 客户端（`packages/com.starstaker.p0c/Runtime`，103 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `ArenaView.Boss.cs` | 119 | 画面：首领的方块体（ARC-R452）。全部是占位画法（美术以后再做）。成员：DrawBoss、DrawBossPiece、DrawTelegraph。 |
| `ArenaView.Draw.cs` | 228 | 画面：单位、堡垒等的绘制（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Draw、DrawLevel、SetMechFrame、DrawUpright、DrawRaw、Trs、DrawWorld、Ease、Limb、DrawPlayer |
| `ArenaView.Editor.cs` | 394 | 画面：关卡编辑器里的东西（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ZoneOutline、GroundBox、LevelToWorld、EditLine、LinkColor、EditWire、EditRot、EditBent、DrawEditor |
| `ArenaView.Lens.cs` | 149 | 画面：设施大门上的两面“透镜”（指挥室 ARC-R377、R378；别的功能设施一样，ARC-R358）。 |
| `ArenaView.Marks.cs` | 333 | 画面：降落伞、弹道、标记等小件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawChute、PartColor、DrawFort、DrawProjectile、DrawWindup、DrawStun、DrawBeam、DrawBlast、DrawOccluded…… |
| `ArenaView.Parts.cs` | 352 | 画面：沿弧画的东西、成批绘制、载具与堡垒的零件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawAlong、DrawMovers、WaterColour、Batch、FlushBatches、DrawMany、DrawBar、DrawUnit、DrawVehicle、… |
| `ArenaView.Solids.cs` | 335 | 画面：方块体、机关与内部关卡（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawSolids、AboveFloor、OtherRoom、DrawCourse、DrawMech |
| `ArenaView.Station.cs` | 217 | 画面：空间站圆环中心的轮毂、推进器与辐条（V0.27.5，STN-R04），大窗框、顶上的框、星星（STN-R20），八角笼的护盾罩与门（STN-R31）。只是画面；全部是占位方块（美术以后再做）。 |
| `ArenaView.Terrain.cs` | 360 | 画面：地形的网格（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：BuildTerrain、BuildLandform、RebuildBentBlocks、BuildSphereFloors、AddBentBox、AddTriFacing、BuildShell、Bend、To… |
| `ArenaView.cs` | 121 | 八角笼的画面。全部用程序生成的几何体占位（方块、圆柱、圆片），不依赖任何美术资源； |
| `GearUi.cs` | 380 | 装备、背包与仓库的界面（V0.27.2，EQP-27；用户 2026-12-10：“装备和背包界面参考暗黑破坏神系列，仓库界面参考怪物猎人”）。 |
| `InnerCinematic.cs` | 396 | 进出内部世界的镜头调度（ARC-R196，用户 2026-12-13 12:56）： |
| `LeisureApp.Draw.cs` | 238 | 休闲场所原型：绘制（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：PlaceCamera、Box、Draw、PartBox |
| `LeisureApp.Gui.cs` | 207 | 休闲场所原型：界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WorldLabel、OnGUI、VenueGui、PanelLine、Line |
| `LeisureApp.Pad.cs` | 75 | 休闲街的操作（STN-R61，2026-12-20：“休闲街的小游戏也需要考虑触屏和手柄的操作，尽量改，哪怕改成两三个需要按的功能键都可以，快捷键方面最多使用方向键来完成游戏，减少学习成本”）： |
| `LeisureApp.Rooms.cs` | 430 | 休闲场所原型：各个场所的小游戏（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：GardenStep、ShrineStep、MarketStep、CinemaStep、SeatBoxes、RayBox、FirstSeat、CinemaCamera、DrawCinema、Cin… |
| `LeisureApp.Step.cs` | 211 | 休闲场所原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、Street、BarStep、CardValue、CardName、Total、Draw1、CasinoStep、Settle、GymStep |
| `LeisureApp.cs` | 209 | P1j 休闲街：六个娱乐场所的小游戏与工作人员（NPC-51 至 NPC-60）。产区里的娱乐设施和空间站的休闲场所用的是同一套（NPC-58）。 |
| `NetSocket.cs` | 170 | WebSocket 的统一封装：网页端走浏览器的 WebSocket（jslib），编辑器和桌面版走 .NET 的 ClientWebSocket。 |
| `P0cApp.Account.cs` | 177 | 登录（TPL-R173 至 R176，归档 V0.27.6 第一百八十二节；服务器那一半在 server/StarStaker.Server/AccountApi.cs）： |
| `P0cApp.AirFort.cs` | 197 | 空中堡垒的画面（第四步，ARC-R417、R48）：站在光柱里的人原地升起；浮空组坠落时歪着晃。都只是画面——模拟里人是站满了被送过去的，浮空组是直着落下去的。 |
| `P0cApp.Assembly.cs` | 380 | 蓝图试验场的拼装台在客户端的那一半（STN-R61“照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、R85、R86； |
| `P0cApp.AssemblyFurniture.cs` | 158 | 拼装台上给建筑摆家具（STN-R128“把家具也放在蓝图里作为完整零件，不允许拆分或者组装，但允许玩家使用ai识别的物体绑定家具模型”）：零件库的第四页。 |
| `P0cApp.AssemblyGui.cs` | 276 | 拼装台的界面（P0cApp.Assembly.cs；TPL-R170、R171 按钮为主、触屏和手柄都能用，不靠快捷键）： |
| `P0cApp.AssemblyHand.cs` | 168 | 拼装台上手在哪：绕着台子走、推远拉近、左移右移、举高放低，点一下台面手就过去（STN-R126.3 第 6 条）；“再来一件”（第 5 条）；空着手点中一件；拼的时候的镜头。 |
| `P0cApp.AssemblyKinds.cs` | 267 | 拼装台上载具、建筑两种（STN-R85.1、R126）不一样的地方：零件库分几页、零件叫什么、还差什么、存在哪、试验台怎么试；换一种来拼。 |
| `P0cApp.AssemblyLevel.cs` | 284 | 拼装台上拼关卡。横版（STN-R85.1 第三种，STN-R135）：台子上立起一块竖着的板，关卡是立在上面的缩小模型，拼的人看正侧面。 |
| `P0cApp.AssemblyLevelGui.cs` | 158 | 拼装台上拼关卡（横版、箱庭）的界面（P0cApp.AssemblyLevel.cs）：顶上一块、左边一列、底下零件库五页，摆法和拼载具、建筑的那一套一样（P0cApp.AssemblyGui.cs），种类、保存、名字那几行就是同一段。 |
| `P0cApp.AssemblyTools.cs` | 222 | 拼装台上拼建筑多出来的几样（STN-R126 第 3 步）：看机关动起来、看浮空组升起来、定浮空高度（升高、降低）、给一栋挂内部关卡和选闯入方式、给家具绑外观。 |
| `P0cApp.Auction.cs` | 228 | 拍卖行（V0.27.6 第一百六十四节；STN-R08“拍卖行用来下单和交易”；ARC-R339、R340“拍卖行（交易所）的设定都按魔兽世界的来”； |
| `P0cApp.AuctionGear.cs` | 85 | 拍卖行里的装备（V0.27.6 第一百七十三节；TPL-R149“武器项链装备都可以交易”）。照机器人的做法（P0cApp.AuctionRobots.cs）：一件一笔、一口价（服务器 GearMarket.cs）。 |
| `P0cApp.AuctionRobots.cs` | 88 | 拍卖行里的机器人（V0.27.6 第一百六十五节；TPL-R98“永久机器人和强化机器人……可以放进拍卖行交易”）。一台一笔、一口价（服务器 RobotMarket.cs）。 |
| `P0cApp.Bank.cs` | 139 | 银行（V0.27.6 第一百六十四节；STN-R07“在银行里可以打开仓库，看到自己所有产区的经营状态和仓库”； |
| `P0cApp.Boss.cs` | 115 | 首领的方块体在客户端的那一半（ARC-R452）：按快照里的姿势摆、画；护甲掉落与断尾的那一截；俯视时前摇期间在地面画出要打到的范围（BOSS-P05）。 |
| `P0cApp.Build.cs` | 334 | 对局里当场建造的界面（对局模版 5b-3，TPL-R15、R16、R24、R30）：占领无主产区时，屏幕上一直有“兑换建筑”的按钮，随时能开（不用在船边，TPL-R30）—— |
| `P0cApp.BuildPace.cs` | 45 | 在建的建筑（STN-R72.2“都要 20 秒，可加速”；STN-R72.3“每人加一倍，可叠加”）：读条和旁边站定的人数。 |
| `P0cApp.Chat.cs` | 94 | 聊天，客户端“知道什么、告诉服务器什么”的这一半（STN-R170，归档 V0.27.5；服务器那一半在 server/StarStaker.Server/ChatApi.cs，手上存着的话在 StarStaker.Sim/ChatLog.cs）： |
| `P0cApp.ChatGui.cs` | 235 | 聊天框（STN-R170“频道直接用标签切换，不需要额外勾选或者屏蔽”）：屏幕左下，上面一排标签（世界、星系、小队、自建的、＋），中间是话，下面是输入框。 |
| `P0cApp.ChatItems.cs` | 123 | 聊天里发物品（STN-R171.3；STN-R174“物品应该是放在背包里的，打开背包点击物品才会进入聊天框”）：正在聊天框里打字时，点背包、身上、仓库、银行里的东西， |
| `P0cApp.CombatKeys.cs` | 176 | 客户端：四个战斗功能键——闪避、重击、副武器、血瓶（STN-R115）。成员：CombatKeyName、CombatKeyAt、CombatKeyClick、CombatRowTop、ReadCombatKeys、DrawCombatKeys |
| `P0cApp.Consoles.cs` | 85 | 玩法挂到游戏里的操作台上（STN-R113：“pve对局和产区PvP 接到空间站和产区指挥台上，双船接到空间站指挥台上，战术小队接到八角笼房间。如果join菜单只作为测试工具倒是可以保留”）。 |
| `P0cApp.DriveView.cs` | 53 | 开车时的视线（STN-R99.1，用户 2026-12-21 11:45：“如果玩家在驾驶舱里，那么驾驶舱视角就是受车头方向影响的，玩家可以在座位上摇摆视线，但车窗外的景象肯定是车头方向”； |
| `P0cApp.Field.cs` | 144 | 对局里画在场上的东西（代码审查 2026-12-14：从 P0cApp.cs 里拆出来，原样搬过来）：PvE 的场上标记，副武器放出来的东西、地上的掉落（元素、血瓶充能、素材、装备、一堆钱）。 |
| `P0cApp.Focus.cs` | 25 | 指挥室大门上的两面“透镜”（用户 2026-12-14）： |
| `P0cApp.FriendBuild.cs` | 56 | 好友也能建（STN-R72.1“好友也能建”——地主和他的好友能建，花自己的仓库，建的归地主）： |
| `P0cApp.Friends.cs` | 272 | 好友（STN-R62、R63，归档 V0.27.5 STN-R63；服务器那一半在 server/StarStaker.Server/FriendsApi.cs）： |
| `P0cApp.GearForge.cs` | 249 | 装备制造中心制作区的界面（V0.27.6 第一百七十二节；TPL-R147“装备制作界面也是尽可能简洁，直接与玩家仓库打通，可以直接调取素材进行制作，做完以后选择直接穿上还是放进仓库”）。 |
| `P0cApp.GuiPoints.cs` | 35 | 客户端：世界里的一点画到界面上的哪里（头顶的名字、读条、人数，屏幕边上的方向标记）。原来每处各算一遍“屏幕像素 ÷ 界面倍数、上下翻过来”，合到这里（STN-R117）。 |
| `P0cApp.HitStop.cs` | 77 | 卡肉的画面（ARC-R456、R458、R489、R496，用户 2026-12-15：“画面上的卡肉特效按怪物猎人联机效果来”）。 |
| `P0cApp.Http.cs` | 208 | 客户端向游戏服务器发的请求（代码审查 2026-12-14：原来十几处各写一遍 UnityWebRequest、各自拼出错的说法）：都走 Http 这一个。 |
| `P0cApp.Hud.cs` | 387 | 对局里的信息界面（代码审查 2026-12-14：从 P0cApp.cs 里拆出来，原样搬过来）：粘土风格的面板与样式、底部的技能栏、PvE 的对局状态与战果、 |
| `P0cApp.HudFort.cs` | 75 | PvE 对局顶部正中那一列的排法（Unity 查看 r564 看到的毛病）： |
| `P0cApp.Input.cs` | 363 | 客户端：输入（键鼠、触屏）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ReadInput、ReadTouch |
| `P0cApp.Interact.cs` | 191 | 交互键（TPL-R136“G统一为交互键，触屏里有需要按G的地方都给一个功能键的图标就好，具体图标内容根据实际功能来定，先给个简单图案，后期统一美术风格以后再换”）。 |
| `P0cApp.Lay.cs` | 118 | 车翻倒的画面和操作（STN-R96.3、R99.2、R102.3；细节设计第二节第 5、7 条）： |
| `P0cApp.LevelChallenge.cs` | 103 | 挑战别人传上来的一关（STN-R157）：一个人在本机玩，几个人进服务器上的房间（LevelChallenge，规矩和测试在模拟里）。有队友时先召集（P0cApp.Summon.cs），答了“去”的一起进。 |
| `P0cApp.LevelConsole.cs` | 103 | 安保测试房间的操作台（STN-R145、R147“试玩不试玩是玩家自己选择或者搜索出来进行挑战的，不是打开什么玩什么”）： |
| `P0cApp.LevelLinks.cs` | 223 | 拼装台上横版关卡的机关（第 3 步，STN-R85.1、R135）：连线（先点“连线”再点另一件，或者按住一件拖过去，ARC-R80）、剪线、两头的东西单独挪一头、改设置；颜色和数字的标签（ARC-R130），旁观的人也看得到。 |
| `P0cApp.LevelPlay.cs` | 113 | 拼装台的关卡（横版、箱庭同一段）：试玩、通关、上传（第 4 步，STN-R135；ARC-R72 自己通关一遍才能给别人用，ARC-R187 没通关只能存着）。 |
| `P0cApp.Lobby.cs` | 201 | 客户端：结果导出、大厅里的堡垒与关卡列表（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：N、SaveStats、Post、LevelList、FortList、LoadFortList、JoinWithFort、SortLevels、DeleteLevel…… |
| `P0cApp.LocalPlay.cs` | 47 | 本机玩关卡（试玩自己的，一个人挑战别人的，STN-R157）：在这个进程里开一个房间（LocalMatch，ARC-09），走的就是联网对局的那套客户端代码，只是消息不过网络。 |
| `P0cApp.Looks.cs` | 37 | 客户端：玩家的 AI 识别的物体（STN-R128；服务器 LooksApi.cs）。家具绑着编号，画的时候按编号取一次物体（名字、比例），取不到就画占位的样子。模型文件还没有。 |
| `P0cApp.Loose.cs` | 186 | 产区里现场拼、还没粘在地上的建筑，客户端这一半（STN-R126.2；拼的界面就是拼装台那一套，P0cApp.Assembly*.cs；消息在 ClientCore.Loose.cs）。 |
| `P0cApp.MapView.cs` | 137 | 客户端：小地图和大地图（STN-R122.7“任何场景都需要小地图，小地图也应该可以随时点开变成大地图界面，玩家可以拖拽查看视野外的内容，参考 mmorpg 的小地图”）。 |
| `P0cApp.Menu.cs` | 470 | 客户端：界面（大厅菜单、计分板……）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawEnemyBubbles、OnGUI、RoomQuery、Menu、Choice、Hud、Scoreboard、Clock |
| `P0cApp.Names.cs` | 77 | 玩家头顶的昵称（TPL-R177“游戏里应该在玩家角色头顶显示昵称，三种视角都需要”）：俯视、第三人称、第一人称都画， |
| `P0cApp.Parking.cs` | 170 | 产区的停车场和机器人展示位（TPL-R43 至 R50）。 |
| `P0cApp.Party.cs` | 122 | 队伍，客户端这一半里“知道什么、告诉服务器什么”（STN-R159、R160，归档 V0.27.5；服务器那一半在 server/StarStaker.Server/PartyApi.cs）： |
| `P0cApp.PartyGui.cs` | 236 | 队伍画在屏幕上的（STN-R159、R160，归档 V0.27.5 r645）：屏幕左边的队伍框（一人一格）、点一格或点别人头顶的名字出的小菜单、屏幕中间的邀请弹窗。 |
| `P0cApp.PveView.cs` | 382 | 客户端：PvE 对局的画面文字、进出建筑的过场与镜头（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：PartName、ZoneText、Name、LeaveMatch、EnterBuildingIfInside、StartTransit、TransitStep、CamFol… |
| `P0cApp.Render.cs` | 434 | 客户端：对局的画面、事件的处理（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：FarApart、ChaseClear、SelfRenderPos、GroundY、Render、ConsumeEvents、Note |
| `P0cApp.RobotBox.cs` | 61 | 机器人制造箱（V0.27.6 第一百五十八节；TPL-R104“把制造好的机器人放在仓库里，而不是以列表形式展示在制造界面里”； |
| `P0cApp.RobotForms.cs` | 120 | 运兵舱的编队（V0.27.6 第一百五十九节；TPL-R138“记在服务器，玩家的常用编队，允许记录10套编队，允许改编队名字”）。 |
| `P0cApp.RobotPods.cs` | 147 | 编组运兵舱（V0.27.6 第一百一十九、一百五十八节；TPL-R104“从仓库里把堆叠好的机器人拖进运兵舱，一个运兵舱最多容纳10个机器人”）。 |
| `P0cApp.RobotWorks.cs` | 167 | PvP 机器人在客户端的界面（V0.27.6 第一百一十九节；TPL-R98、R101、R102、R104）。规矩和价目在模拟包的 RobotForge，存档和扣素材在服务器（/robots），这里只是界面。 |
| `P0cApp.Setup.cs` | 224 | 客户端：镜头的搭建、身份、连接与 WebRTC（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SetupCamera、PlayerKey、IdentityQuery、HttpBase、Connect、ConnectTo、Update、PumpRtc、DrawIdle |
| `P0cApp.Space.cs` | 219 | 宇宙与行星轨道（STN-R36、R40、R45；WLD-25、27、61）：把星系场景 StarSystemApp 挂进游戏里。 |
| `P0cApp.SpaceArrive.cs` | 103 | 去好友的最佳产区（STN-R64、R65）：从机库起飞进宇宙，飞船自己亚光速飞过去、俯冲降落，落地后一段镜头从云层下来推到人身后——不直接传送，没有读条的画面。 |
| `P0cApp.SpawnPick.cs` | 82 | 选复活点（TPL-R80、STN-R80）：产区 PvP 里己方的几个固定复活点；守方的堡垒里有几间指挥室时选复活在哪一间。同一条消息（CSpawn）、同一排按钮。 |
| `P0cApp.StarMap.cs` | 67 | 指挥室的全息星图（V0.27.6 第一百六十八节；STN-R10“星图在指挥室”；TPL-R147“星图就以全息影像的形式出现在房间中央，悬浮在空中即可， |
| `P0cApp.Station.cs` | 221 | 空间站在客户端的那一半（V0.27.5）：画圆环中心的轮毂；界面上写出自己在哪一间房。银行、拍卖行、机库离站的界面到后面几步加在这里。 |
| `P0cApp.StationMap.cs` | 197 | 客户端：地图上画什么（小地图、大地图共用，P0cApp.MapView.cs）。全是占位（Claude 先定；STN-R122.7“具体细节等美术资产到位”）： |
| `P0cApp.StationRooms.cs` | 63 | 空间站里三间新房间的功能（V0.27.6 第一百六十二节；STN-R58，TPL-R140“新房间是蓝图编辑器，内部世界的快速挑战和休闲街小游戏的内容”， |
| `P0cApp.Summon.cs` | 230 | 召集，客户端这一半（STN-R160，照魔兽世界的就位确认；归档 V0.27.5 r648。规矩在服务器的 Parties.Summons.cs，开房间在 Summoning.cs）： |
| `P0cApp.Trade.cs` | 151 | 面对面交易的界面（STN-R72.4“面对面交易窗口，不抽税”——照魔兽世界：双方各放东西和钱、都点确认才成交）。规矩在模拟的 Trade.cs、ArenaHost.Trade.cs。 |
| `P0cApp.Travel.cs` | 242 | 空间站与产区之间坐运输船来回（V0.27.5 第十六节，STN-R33 至 R38；WLD-04、48、49、61、62）。第一步：最短的一条路—— |
| `P0cApp.TrialBox.cs` | 185 | 试验箱的界面（V0.27.6 第一百七十五、一百七十六节；TPL-R149“装备上的词条都是A档随机出，允许玩家重新随机，肉鸽等级由玩家手动点选”、R156 收藏（愿望单）、R158“试验箱也应该能连接仓库”、 |
| `P0cApp.VehicleList.cs` | 73 | 对局里造载具的面板：列出自己存过的载具和价钱。成员：VehPanelToggle、VehFetch、VehiclePanel |
| `P0cApp.VehicleView.cs` | 277 | 对局里的载具：组装、开火等事件与画法、此刻的零件位置（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：VehicleBuiltEvent、VehicleRefusedEvent、AssemblyDone、VehicleTransformEvent、DrawVehicleFx、… |
| `P0cApp.Zone.cs` | 121 | 大厅里的“我的产区”（ARC-R314 至 R318）：地主仓库里的素材、测试用的素材， |
| `P0cApp.ZoneDesk.cs` | 279 | 产区管理面板（STN-R67 第 1 步；STN-R68 银行里原来的“我的产区”一栏并到这里）。同一块面板两个入口： |
| `P0cApp.ZonePlace.cs` | 319 | 在产区里建造：摆放（STN-R67 第 2 步；ARC-R314 至 R318 落蓝图、多退少补、整座换掉或加建）。 |
| `P0cApp.ZonePower.cs` | 81 | 产区管理面板上的“供电”一页（STN-R67 第 3 步“供电分配”：每座设施一行、能关、排断电先后；STN-R83 几间指挥室各是各的一行）。 |
| `P0cApp.ZonePvp.cs` | 323 | 产区 PvP 的入口和界面（设计文档 V0.27.6 第九十九节；测试期对面是代打）。 |
| `P0cApp.cs` | 416 | P0c 客户端：公共八角笼的可玩版本，同时是联网手感的测量工具。 |
| `RobotCommandUi.cs` | 408 | 指挥机器人的界面（只在俯视视角）：框选、单击、双击选机器人，右键下指令（GDD-06-R012、R013；PVE-113）。 |
| `SceneKit.cs` | 62 | 客户端：挂在游戏里的小场景（休闲街 LeisureApp、星系 StarSystemApp）共用的几样：拿占位材质、按颜色缓存材质、借用游戏的镜头和环境光、出去时还回去。 |
| `StarSystemApp.Cruise.cs` | 84 | 去好友的最佳产区（STN-R64“不是直接传送，而是一段从机库进入宇宙进行亚光速飞行再抵达的过程，避免出现读条的画面”）： |
| `StarSystemApp.Draw.cs` | 268 | 星系原型：绘制、界面（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawList、DrawOne、Draw、DrawZones、OnGUI、DrawMap、Line |
| `StarSystemApp.Low.cs` | 251 | 星系场景：低空飞行（STN-R40“低空是飞跃荒野的模式，也就是在星球表面探索游历，可以直接飞跃荒野进入邻近的产区”； |
| `StarSystemApp.Step.cs` | 236 | 星系原型：每帧（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Update、TravelKeys、TravelList、Arrive、EnterOrbit、SpaceStep、OrbitStep、OrbitCamPos、EnterZone、LeaveZone…… |
| `StarSystemApp.cs` | 361 | P1i 星系、轨道与宇宙航行（WLD-06 至 WLD-45、WLD-104）：恒星、椭圆轨道上的行星与卫星、空间站、手动飞行、快速旅行、 |
| `TestTrace.cs` | 113 | 试玩记录（测试用）：在 Unity 编辑器里从仓库运行时，把自己每一 tick 的运动状态、出手结果、镜头位置、 |

## Unity 编辑器菜单（`packages/com.starstaker.p0c/Editor`，1 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `P0cTools.cs` | 220 | P0c 编辑器工具：一键初始化与一键构建。菜单：StarStaker/P0c/... |

## 服务器与工具：P0b.Bench（`server/P0b.Bench`，3 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `CurvedBlocks.cs` | 199 | 弯方块的服务器负担（ARC-R158：“只要不增加太多服务器负担，就按b来”；ARC-R163：做完以后计算一下服务器负担）。 |
| `MoversBench.cs` | 198 | 会动的方块体（平台、水）上限调高的负担（用户 2026-12-13 08:50：“调整会动的物体上限会增加多少服务器开销？用户浏览器或移动端开销呢？”）。 |
| `Program.cs` | 370 | P0b：单局权威模拟要多少 CPU 和内存（P0-PLAN G-P0b）。 |

## 服务器与工具：P0c.NetBench（`server/P0c.NetBench`，2 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `NetHarness.cs` | 294 | 虚拟时间里的联网测试台：一个 ArenaHost 加若干个客户端，全部在同一个线程里按毫秒推进。 |
| `Program.cs` | 190 | 联网压测工具：起一个房间、接上若干个机器人客户端跑一段时间，量延迟、校正、流量（P0c）。命令行参数见 Main。 |

## 服务器与工具：P1e.BotBattle（`server/P1e.BotBattle`，1 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `Program.cs` | 181 | 机器人自动对战（P1e）：让机器人用五种武器互相打，按武器统计战果，用来调数值和连招。 |

## 服务器与工具：P1k.PveMatch（`server/P1k.PveMatch`，4 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `Native.cs` | 54 | 有土著堡垒的占领局跑一批（--native；V0.27.6 第六十五节第七步）。只用来查卡没卡住、有没有报错：代打不当场建造（造外墙、车间、机器人守船）， |
| `Program.cs` | 475 | 无头的整场 PvE 对局（P1k）：真实的 ArenaHost，每个玩家席位一条经握手入场的连接（只计字节），席位由机器人玩家操作。 |
| `Tune.cs` | 169 | PvE 对局批量测试：按目标调数值（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：ReadTargets、Range、Format、Loss、Tune |
| `Weapons.cs` | 149 | 武器强度（--weapons；TPL-R68“设计各种简单场景来测试武器在各种肉鸽等级下的强度，再用来平衡 pve 对局的难度”）。 |

## 服务器与工具：P1m.SetDuel（`server/P1m.SetDuel`，1 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `Program.cs` | 140 | 套装对决（V0.27.2，EQP-17）：在一个 PvP 规则集里，让一方（A）穿指定的一身装备，其余各方（B）穿另一身，机器人代打，量 A 的击杀占比。 |

## 服务器与工具：P1p.ZonePvp（`server/P1p.ZonePvp`，5 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `Common.cs` | 81 | 三种量法（Program.cs 整局产区 PvP、DualShip.cs 双船和小队、Surround.cs 一个人被一舱围住）共用的几样：一局的计数、命令行的读法、存 CSV（代码审查 2026-12-20：原来各写一遍）。 |
| `DualShip.cs` | 105 | 双船的自动对局（设计文档 V0.27.6 第一百五十节；双船迁移第四步）：规则集 pvp-dualship，代打打完整局。 |
| `Program.cs` | 112 | 产区 PvP 自动对局（方案第四步；设计文档 V0.27.6 第九十节、第九十七节）：代打打完整局，直到分出胜负。 |
| `Surround.cs` | 123 | 量法“单个玩家被一舱机器人围住”（TPL-R88：“PvP 机器人的强度应该是让单个玩家需要避开被围攻的”；V0.27.6 第一百零一、一百零二节）。 |
| `Trace.cs` | 43 | 产区 PvP 自动对局的“过程”（--trace）：每分钟一行，看一局是怎么僵住的（设计文档 V0.27.6 第一百三十七节）。 |

## 服务器与工具：StarStaker.Server（`server/StarStaker.Server`，18 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `AccountApi.cs` | 146 | 登录（TPL-R173 起，归档 V0.27.6 第一百八十一节）：认人只有这一处（IdentityOf），账号的接口（/account），交易要有密码，一个账号同时只在一处进游戏。 |
| `Api.cs` | 380 | 带身份的文字接口（代码审查 2026-12-14：原来写在 Program.cs 的请求处理里，九处各写一遍“回文字、取身份、没带身份回 401”）： |
| `ChatApi.cs` | 118 | 聊天（STN-R170，参考魔兽世界；频道、自建、限速、留几句的规矩在 StarStaker.Telemetry/Chat.cs）： |
| `Colony.cs` | 225 | 殖民星球上的产区归属与占领登记（STN-R51）： |
| `FriendsApi.cs` | 135 | 好友（STN-R62、R63，归档 V0.27.5 STN-R63；表和规矩在 StarStaker.Telemetry/Accounts.Friends.cs）： |
| `GearApi.cs` | 121 | 装备库的接口（设计文档 V0.27.6 第一百七十节；TPL-R148、R150）：存档在 EstateStore 的 Gear.cs。 |
| `LevelApi.cs` | 133 | 玩家关卡的接口（ARC-R186 起）：上传、列表、取蓝图、点赞、删除；在本机玩的次数和成绩（STN-R157）；给不给土著堡垒用（STN-R149.1）。用法见 Program.cs 开头。 |
| `LooksApi.cs` | 69 | 玩家的“AI 识别的物体”的接口（STN-R128，设计归档 V0.27.5；存在 Looks.cs）。家具绑的就是它们的编号（Furniture.cs 的 furn 行）。 |
| `Outlines.cs` | 44 | 堡垒轮廓的记录（TPL-R42：“堡垒轮廓的同步最好是每个星球一个记录，定时更新就好，而不是每个用户进出都要请求最新数据”；TPL-R43：五分钟更新）。 |
| `PartyApi.cs` | 124 | 队伍（STN-R159“按魔兽世界的组队方式重新设计”、R160；规矩和测试在 StarStaker.Telemetry/Parties.cs，谁在线在 Presence.cs）： |
| `Placing.cs` | 102 | 往产区里落建筑（ARC-R314 至 R318）：摆一份存好的蓝图（POST /zone/place，素材从落的人的仓库扣），把现场拼好的一座粘到地上（STN-R126.2，素材拼的时候就付过了）。 |
| `Program.cs` | 371 | 八角笼服务器（P0c）。一个进程一个八角笼实例： |
| `RobotsApi.cs` | 110 | PvP 机器人的接口（V0.27.6 第一百一十四节；规矩和价目在 RobotForge，存档在 EstateStore 的 Robots.cs）：空间站的机器人制造中心用。 |
| `Rooms.cs` | 335 | 服务器的房间（--rooms）：按查询串找到或开一个对局、玩家的身份、关卡与堡垒内部的房间（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：IdentityOf、AddRoom、RoomFor、HookLevelStats、FindLevel、FortInnerRoom |
| `Serving.cs` | 245 | 服务器：对局循环、一条连接的收发、WebRTC、托管网页文件（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：GameLoop、Serve、StartRtc、Mime、ServeFile |
| `Summoning.cs` | 141 | 召集的人进同一局（STN-R160；规矩在 StarStaker.Telemetry/Parties.Summons.cs，接口在 PartyApi.cs）： |
| `TrialApi.cs` | 100 | 试验箱的接口（设计文档 V0.27.6 第一百七十五节；TPL-R149、R156、R158）。人要在空间站里、站在装备制造中心的试验箱跟前（模拟查，Simulation.TrialKit.cs）。 |
| `ZonePick.cs` | 93 | 四 产区数据（对局模版第四步，TPL-R01）：这一局用哪块地、上面立着什么——服务器这边的来源收在这一处。 |

## 服务器与工具：StarStaker.Telemetry（`server/StarStaker.Telemetry`，25 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `Accounts.Friends.cs` | 218 | 好友（STN-R62、R63：参考魔兽世界的好友系统；归档 V0.27.5 STN-R63）： |
| `Accounts.Sessions.cs` | 96 | 账号的会话和名字（Accounts.cs 的另一半）。 |
| `Accounts.cs` | 228 | 账号（TEL-06、TEL-12；登录方案 TPL-R173 起，归档 V0.27.6 第一百八十一节）：先存在服务器本机的 SQLite 文件里，进入不删档测试时再接云端的登录服务。 |
| `Chat.cs` | 178 | 聊天（STN-R170，参考魔兽世界）：频道、谁在自建的频道里、说过的话。规矩都在这里，接口和推送在 StarStaker.Server/ChatApi.cs。 |
| `Colony.cs` | 324 | 殖民星球上的产区（产区用“星球 + 1 到 60 的编号”来指，TPL-R06）：归谁，和它的内容——地貌、地形种子、立着的那一座、每块零件的损伤、是不是自动维修（TPL-R37：产区的内容按星球 + 编号存）。 |
| `Estates.cs` | 380 | 每名玩家的家当：产区、地主仓库、钱包（交易所的挂单在 Exchange.cs，同一个类、同一个库）。原来叫 ZoneStore，加了钱包和挂单以后改名（代码审查 2026-12-14）。 |
| `Exchange.cs` | 238 | 交易所（ARC-R339、R340，用户 2026-12-14）：全服共用一个，玩家挂单卖素材换货币、用货币买素材，成交抽税 15%（从卖家所得里扣），买的时候从最低价的开始买。 |
| `Formations.cs` | 180 | 每名玩家存着的运兵舱编队（V0.27.6 第一百五十九节；TPL-R138“记在服务器，玩家的常用编队，允许记录10套编队，允许改编队名字”）。 |
| `Gear.cs` | 142 | 每名玩家的装备库（设计文档 V0.27.6 第一百六十九、一百七十节；TPL-R148、R150）：他有哪些装备，一件一行，值是装备的文本（Loadout.cs 的写法）。 |
| `GearFavorites.cs` | 76 | 试验箱的收藏（愿望单；V0.27.6 第一百七十五至一百七十七节；TPL-R156“收藏以后身上的整套装备就保存在试验箱的收藏页面的列表里，以便下次可以直接领取这一身”； |
| `Levels.cs` | 259 | 玩家传上服务器的关卡（IW-029、ARC-R72、ARC-R186：“留好换成账号的接口就行，开始做4吧”）。 |
| `Loadouts.cs` | 63 | 每名玩家存着的那一身装备（EQP-69）：用户原话“每次用户对局结束以后，包括PVE和PVP，都应该记录用户装备的信息，下次对局就直接使用，直到用户手动切换”。 |
| `Looks.cs` | 76 | 玩家自己的“AI 识别的物体”（STN-R128；TPL-R146 的“玩家自己上传的 AI 识别模型外观”）：编号、谁的、叫什么、它自己的半边长（用来定比例）。存在服务器本机的 looks.db。 |
| `LooseBuildings.cs` | 108 | 产区里现场拼、还没粘在地上的建筑押着的素材（STN-R126.3 第 10 条）：拼上一件从拼的人的仓库扣，拿下来退给他；粘到地上时算进那一座的价钱（Spend 的 fromLoose）。 |
| `MatchRecorder.cs` | 310 | 对局内的数据（TEL-10）：服务器旁听对局的事件流，一局（PvE）或一个回合（PvP）结束时写出汇总。 |
| `Parties.Summons.cs` | 167 | 召集（STN-R160，照魔兽世界的就位确认；归档 V0.27.5 r648）：队里有人要开一局，问队友“去”还是“不去”，点了“去”的人一起进同一局。 |
| `Parties.cs` | 213 | 队伍（STN-R159“按魔兽世界的组队方式重新设计”、R160；归档 V0.27.5）：队伍只是一群人，和玩什么无关。 |
| `PieceMarket.cs` | 210 | 拍卖行里一件一笔的东西：机器人、装备（V0.27.6 第一百六十五、一百七十三节；TPL-R98“永久机器人和强化机器人……可以放进拍卖行交易”、 |
| `Presence.cs` | 94 | 谁在线（好友名单的在线、上下线提示、组队能不能邀请，都问这一处；STN-R63、R160）： |
| `Robots.cs` | 206 | 每名玩家名下的 PvP 机器人（设计文档 V0.27.6 第一百一十四节；TPL-R98、R101；规矩和价目在模拟里的 RobotForge）： |
| `Schema.cs` | 112 | 记什么（TEL-08）：所有记录的种类与字段集中定义在这一个文件里。要加、要删字段或种类，只改这里。 |
| `Sql.cs` | 20 | 发一条 SQL（账号、聊天、对局记录共用；参数按次序写成 $0、$1……）。不加锁：各个库自己锁。 |
| `Store.cs` | 157 | 存到哪里（TEL-11）：服务器本机的一个 SQLite 文件。写入走后台线程，不占对局的 tick；定期清理旧数据。 |
| `Vehicles.cs` | 215 | 玩家搭的载具与堡垒（V1c；ARC-R249，用户 2026-12-13 19:25：“玩家的车也存在蓝图里，保存后直接上传”；ARC-R299、R303 堡垒同一种存法）。 |
| `WarehouseLocks.cs` | 39 | 进 PvE 对局时冻结仓库（TPL-R59：用户 2026-12-17 选“进局时冻结仓库”）。 |

## 测试：P0a.Core.Tests（`tests/P0a.Core.Tests`，1 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `CoreTests.cs` | 287 | （没有说明） |

## 测试：P0b.Sim.Tests（`tests/P0b.Sim.Tests`，171 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `AirFortSceneTests.cs` | 62 | 空中堡垒的演示场景（ARC-R434）：远程土著打浮空平台的底，把外墙打破，整组坠落，上面的设施落到地面。 |
| `AirFortTests.2.cs` | 183 | 空中堡垒第四步（ARC-R417、R399）：光柱里站了几成随快照头下发（画人原地升起）；编辑器里看浮空组升起来的样子。 |
| `AirFortTests.3.cs` | 224 | 空中堡垒第五步：落到产区的空中堡垒；代打的队友从空中堡垒下来。 |
| `AirFortTests.cs` | 497 | 空中堡垒第一步（ARC-R398、R399、R405、R407、R409，用户 2026-12-14 20:05–20:34）：浮空组件是粘在外墙上的组件； |
| `ArenaTests.2.cs` | 142 | ArenaTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：SwordAndRifleHaveTheSameBaseSpeed、Travel、RifleCanSprayWhileMovingButAtHalfSpeed、RifleReloadsAft… |
| `ArenaTests.cs` | 445 | （没有说明） |
| `AssemblyBoxLevelTests.cs` | 163 | 拼装台上的箱庭关卡（STN-R142）第 1 步，数据和服务器：单独一种、单独一份草稿，和横版互不影响、互不收；星球、壳房间也收（STN-R151）； |
| `AssemblyFortTests.cs` | 294 | 拼装台上拼建筑（STN-R126；第二种，STN-R85.1）：和拼载具同一套举起、旋转、拼上（VehicleEditor.Hold.cs）、同一套消息和草稿（Assembly.cs、ArenaHost.Assembly.cs）， |
| `AssemblyLevelTests.cs` | 161 | 拼装台上的横版关卡（STN-R85.1 第三种，STN-R135）：草稿整份换、存取一字不差、搭一半也收、箱庭和太大的不收；旁观的人看得到关卡和手上那一件；只在蓝图试验场拼。 |
| `AssemblyTests.cs` | 434 | 蓝图试验场的拼装台（STN-R61“举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西……优先看自己好友的，都是好友就随机看一个好友的”、 |
| `BlueprintTests.cs` | 230 | 蓝图与定型（统一架构 A2，ARC-01、ARC-03、ARC-R02、R06、R15）。 |
| `BoxTests.cs` | 448 | （没有说明） |
| `BuildBoostTests.cs` | 95 | 站定加速建造（STN-R72“玩家可以通过在建筑旁站定3秒来加速建筑制造过程，这也是多人产区的玩法”；STN-R72.3“每人加一倍，可叠加”）： |
| `BuildingSetTests.cs` | 97 | “哪几栋建筑”不再是一个 32 位整数（TPL-R25“建筑数量没有上限”，TPL-R26 留一个玩家实际碰不到的技术顶 250）。 |
| `CageKit.cs` | 37 | 测试用的小工具：在空间站公共大厅的八角笼里开一局（STN-R27、R28：八角笼就在空间站里，战斗的测试都在这只笼子里跑）。 |
| `CarBotTests.cs` | 187 | 车队第二轮（STN-R99.3、R111；CarBots.cs）：装了机器人核心的车没人开时自己开、自己打、听 RTS 指令—— |
| `ChatItemsTests.cs` | 74 | 聊天里发的物品（STN-R171.3；ChatItems）：输入框里的名字换成记号、收到以后换回名字；名字被改掉的不算；同名的两件各算各的。 |
| `ChatLogTests.cs` | 109 | 客户端手上的聊天（STN-R170；ChatLog）：标签换了留不留话、同一句来两次、漏掉的能不能补上、哪个标签亮没看过的点。 |
| `ClaimChainTests.cs` | 106 | 占领成功的整条路（代码审查 12-17 第四节“最该补的”）：对局里打赢 → 房间交出结算（ArenaHost.PveSettled）→ 服务器同一笔结算里把这一号归他 |
| `ColonyWorldTests.cs` | 329 | 殖民星球上的产区：每颗 60 个，用“星球 + 1 到 60 的编号”来指（STN-R45、TPL-R05、R06）。 |
| `CombatRulingsTests.cs` | 167 | （没有说明） |
| `CommandRoomTests.cs` | 122 | 指挥室（ARC-R350 至 R363，用户 2026-12-14）第一步：它是一种功能设施，每座堡垒必须有；不是内部世界、不能挂关卡； |
| `DualShipEntryTests.cs` | 113 | 双船迁移第三步（设计文档 V0.27.6 第一百四十八节）：入口。服务器房间的 mode=dualship 指到新的那张表 pvp-dualship；和产区 PvP 的测试期入口是同一套—— |
| `DualShipPvpTests.cs` | 434 | 双船迁移第二步（TPL-R124、R125；设计文档 V0.27.6 第一百四十四、一百四十七节）：双船做成产区 PvP 那一套上的第二张模版表（pvp-dualship）。 |
| `FacilityKindTests.cs` | 134 | 设施种类（ARC-R382 至 R387，用户 2026-12-14 19:16–19:22）：指挥室、能源设施、机器人车间、载具车间、港口、七种娱乐设施； |
| `FormationTests.cs` | 156 | 车队第三轮：阵型（STN-R97.2；细节设计第三节第 5 条，STN-R100 确认；Formations.cs）—— |
| `FortBuildNetTests.cs` | 383 | 当场建造过联网（对局模版 5b-2，TPL-R15、R21、R24）：客户端发请求，服务器取他自己存的蓝图、从他的仓库扣、把新的一座发给所有人。 |
| `FortBuildTests.cs` | 405 | 对局里当场建造（对局模版 5b-1，TPL-R15、R16、R24）：占领无主产区时兑换一栋放在空地上。 |
| `FortCarryTests.cs` | 56 | 审查第三节：当场建造放一栋、拆一栋以后建筑重新编号，按栋记的对局状态要跟着对回去（FortCarry.cs）。 |
| `FortDoorTests.cs` | 235 | 堡垒的门（ARC-R305、R307 至 R310，用户 2026-12-14）： |
| `FortEditorTests.cs` | 229 | 编辑器的堡垒模式（ARC-R299）、能放什么（R301）、限制（R302）、建房时选堡垒（R303）。 |
| `FortMechanismTests.cs` | 113 | 堡垒上的机关在对局外自己来回动（ARC-R389，用户 2026-12-14 19:49：“闲逛时机关自己来回动”）。只是画面：这里测的是“此刻摆成什么样”的算法。 |
| `FortParkingTests.cs` | 59 | 载具车间的停车场（TPL-R44、R45、R46）：大门外（车间自己的 +x）一个 6 米见方的车位，别的零件不能压；车间转了向，车位跟着转。 |
| `FortPieces.cs` | 13 | 测试共用：按名字找建筑零件库里的零件（原来二十来个测试类各写一份，r614 合到这里）。用的地方写 using static StarStaker.Sim.Tests.FortPieces。 |
| `FortRepairTests.cs` | 206 | 堡垒的损伤与维修（ARC-R323 至 R331）：打坏多少留多少、开局按存着的、局内己方玩家在附近才修（每秒 4%）、花带进来的仓库素材、局外够多少修多少。 |
| `FurnitureHandTests.cs` | 182 | 拼装台上的家具（STN-R128）：在蓝图里是一件完整的零件——举起、转、放进屋里、整件拿走；吸格子、不重叠（垫子除外）；绑 AI 识别的物体只换外观、不多占地方；不是自己的物体要取下来。 |
| `FurnitureTests.cs` | 183 | 设施屋里的家具（ARC-R445、R446）：玩家在蓝图编辑时自己摆；只是画面。另：摞着的建筑落到产区跟着脚下那一栋放、机器人落在空中堡垒底下的地面上（r320）。 |
| `GearForgeTests.cs` | 137 | 装备的制造和拆解的规矩（设计文档 V0.27.6 第一百七十一节；TPL-R148 至 R150、R152）：玩家挑大类，档次和词条全随机；随机出来的每一件都合规； |
| `GearLedgerTests.cs` | 119 | 装备库和对局里的仓库对得上（代码审查 2026-12-20 的 X1、X2、X3）： |
| `GrowthTests.2.cs` | 455 | GrowthTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheBarrierCurvesWithTheSpeedLevelUntilItSurroundsAndLastsLongerWithTheTrackLevel、TheStationGiv… |
| `GrowthTests.3.cs` | 289 | GrowthTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ARobotWithTheFlightEnhancementJumpsAcrossWaterAndOneWithoutNeverJumps、AnExplosionDamagesHostil… |
| `GrowthTests.Cross.cs` | 195 | （没有说明） |
| `GrowthTests.Library.cs` | 171 | 每个人自己的装备库（设计文档 V0.27.6 第一百六十九节；TPL-R148、R150、R151）：清单之外的装备（玩家自己造的，词条随机）进得了对局的装备表； |
| `GrowthTests.Loadout.cs` | 402 | （没有说明） |
| `GrowthTests.Rulings1210b.cs` | 425 | 2026-12-10 17:59 的几条裁定：追踪等级与爆头二选一（ROG-08）、永久标靶的派生弹道没有上限（ROG-09）、 |
| `GrowthTests.Sets.2.cs` | 394 | GrowthTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：AClientPredictsBeingStoppedByAnEnemyBarrierWalkingThroughAFriendlyB4BarrierAndBeingPulledByAGr… |
| `GrowthTests.Sets.3.cs` | 66 | GrowthTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EyeB2TagsHostilesInRangeSmokeClearsTheTagAndB4TagsBreedFromCarrierToCarrier |
| `GrowthTests.Sets.cs` | 371 | （没有说明） |
| `GrowthTests.Six.cs` | 165 | （没有说明） |
| `GrowthTests.cs` | 420 | （没有说明） |
| `HeightTests.cs` | 341 | （没有说明） |
| `HitPathTests.cs` | 293 | （没有说明） |
| `InnerTests.2.cs` | 423 | InnerTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：AKeyCardIsCarriedToItsDoorAndStaysOnItsCarrierThroughAFailure、APeriodicHazardTakesShieldEachTim… |
| `InnerTests.3.cs` | 419 | InnerTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ACrateIsPushedByWalkingIntoItAndCanOnlyBePushed、ACrateHoldsAPressurePlateDownAndCanBeJumpedOver… |
| `InnerTests.4.cs` | 442 | InnerTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ACountdownPlateKeepsItsDoorOpenForItsTimeAndThenLetsGo、ABouncePadThrowsWhoeverStandsOnItToItsHe… |
| `InnerTests.5.cs` | 434 | InnerTests 的第 5 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheNewTrapsAreInTheEditorCatalogueAndSurviveTheRoundTrip、ALocalPlaytestRecordsAClearThatVerifie… |
| `InnerTests.6.cs` | 397 | InnerTests 的第 6 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ABarrierStopsTrapBoltsFromTheFrontOnly、ABarrierInFrontDoesNotStopSpikesUnderfoot、AShooterOnlyFi… |
| `InnerTests.7.cs` | 418 | InnerTests 的第 7 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：BarriersAndCoverHaveAHeightAndAttacksAboveItPass、ABarrierProtectsOnlyThePlayersBehindItFromAMov… |
| `InnerTests.8.cs` | 419 | InnerTests 的第 8 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ASeesawSinksUnderWhoeverStandsOnItAndLiftsTheOtherEnd、ASeesawWithOnePlayerOnEachEndStaysWhereIt… |
| `InnerTests.cs` | 432 | 内部世界（统一架构 A4 第一步）：横版的测试关。IW-006、010 至 012、020（检查点、起终点）；ARC-R14；ARC-R60 至 R63（用户 2026-12-12 07:34 之后的四点）。 |
| `LandformTests.2.cs` | 425 | LandformTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：MonsterAndRobotAreStoppedByACliff、MonsterAndRobotFallOffACliff、DeepWaterStopsAMonsterAndARob… |
| `LandformTests.3.cs` | 105 | LandformTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：FlatArenasHaveNoHeightfieldAndTheirTerrainAnswersAsBefore、FlatLandformPlaysLikeAnEmptyArena、… |
| `LandformTests.cs` | 442 | （没有说明） |
| `LandingSceneTests.cs` | 63 | 运输船落点的测试场景（STN-R44）和“游历也显示废墟”（STN-R43）。 |
| `LevelBoxHoldTests.cs` | 202 | 在台子上拼箱庭第 2 步“摆起来”（STN-R142）：点画面放到顶上、贴着侧面、空处高度不变；水平转和歪（45 度、5 度），门、平台、陷阱一次 90 度； |
| `LevelBoxPlayTests.cs` | 62 | 拼装台上的箱庭第 4 步“试玩、上传、挂到设施上”（STN-R142）：和横版走同一条路（LevelPlayTests 管细的），这里从拼到挂走一遍箱庭的—— |
| `LevelBoxSettingTests.cs` | 99 | 在台子上拼箱庭第 3 步“机关和房间”（STN-R142）：发射器、镜子朝哪边（ARC-R138“不限角度”）、房间和终点区的深、场地多大（ARC-R145、R150）； |
| `LevelCurvedFacingTests.cs` | 151 | 星球、壳上的平台、陷阱、机关、终点区有自己的水平朝向（STN-R153.3“以简化用户操作为目标”）：手走到哪都不转；挨着、压在方块上就自己转成平行； |
| `LevelCurvedHandTests.cs` | 290 | 在台子上往星球、壳房间里摆，第 2 步手和点画面（STN-R151）：点球面、点弯着的东西的顶和侧面、点空处；手沿球面走、绕一圈回到原处，朝向跟着平移； |
| `LevelCurvedHoldTests.cs` | 194 | 在台子上往星球、壳房间里摆，第 1 步规则和数据（STN-R151）：水平转绕那里的“上”；按手的高度摞、悬空，挨着的对齐；挪动、改大小星球时里面的东西跟着走； |
| `LevelCurvedPlayTests.cs` | 197 | 星球和壳的拼装第 4 步“连成关，走通”（STN-R151）：在拼装台上从空的拼出“平地 → 星球 → 壳”，试玩、从检查点练、通关、上传、挂到功能设施，别人进得去、也走得通。 |
| `LevelHoldTests.cs` | 167 | 拼装台上摆横版关卡（STN-R135）：举着的会摆成什么样、摆上、拿起来挪（线和设置还在）、45 度和 5 度、按住越来越快、台子上缩成多大；零件库五页、每一件有中文名。 |
| `LevelPlayTests.cs` | 121 | 拼装台的横版关卡：试玩、通关、上传（第 4 步，STN-R135；ARC-R72）：从检查点开始、走到终点不算；从起点通关才能上传，改了一点就要重来，改名不用；挂关卡的列表自己的在前。 |
| `LevelSearchTests.cs` | 21 | 搜关卡（STN-R147，LevelSearch）。 |
| `LevelSettingTests.cs` | 154 | 拼装台上横版关卡的机关（STN-R135 第 3 步）：连线先点哪头都行、连不上说为什么；两头的东西单独挪一头；每一件能改哪些设置、改到哪为止；旁观的人认得出选中的是哪一件、编号数得一样。 |
| `LooseFortTests.cs` | 339 | 产区里现场拼建筑（STN-R126.2、R126.3 第 10 至 12 条、R126.4）：拼一件收一件、拿下来退给付的人、在场的人都看得到、抬起整体、粘到地上（冲突不让粘）、人都走了素材退给地主。 |
| `MarketTests.cs` | 57 | 交易所的买卖规则（ARC-R339、R340）：从最低价的开始买、同价先买挂得早的、不买自己的、钱不够买齐就能买多少买多少、卖家所得扣税 15%。 |
| `MatchTemplateTests.cs` | 173 | 对局模版（TPL-R01、R03、R06；V0.27.6）：每个规则集的名字是一张模版，经“搭战场”的流程造出来。 |
| `MotorStateTests.cs` | 231 | （没有说明） |
| `NameTagTests.cs` | 81 | 玩家头顶的昵称（TPL-R177）：服务器按登录给的昵称（SetSessionName）发给在场所有人（SNames）；后进来的人也拿到；有人走了表里就没有他；没登录的（代打）不在表里。 |
| `NativeClaimTests.cs` | 146 | 进攻占领有土著堡垒的无主产区（TPL-R03、R04、R55、R57）第一步：堡垒里的建筑分归属——土著的、玩家当场建的。 |
| `NativeClaimWinTests.cs` | 141 | 进攻占领有土著堡垒的无主产区第二步：胜负（TPL-R04、R55）。 |
| `NativeFortLayoutTests.cs` | 47 | 土著堡垒的样子（TPL-R71 第 1 条“甲”）：生成时入口前要留够空地——每个有土著堡垒的产区，每一栋有入口的土著建筑， |
| `NativeGarrisonTests.cs` | 163 | 进攻占领有土著堡垒的无主产区第三步：土著（TPL-R55、R57 第 4 至 6 条；V0.27.6 第六十五、六十六节）；土著不找无敌的人；测试开关“直接渗透成功”（用户 2026-12-17 23:31）。 |
| `NativeLevelTests.cs` | 112 | 土著堡垒挂哪一关（STN-R149；NativeLevels）；建筑上挂着玩家搭的关卡时，内容随握手发给客户端（Proto.SLevel）；从进攻到拿下产区连起来走一遍。 |
| `NavGoalInWallTests.cs` | 60 | 寻路场的终点落在墙里（V0.27.6 第一百二十二节；2026-12-19 在遗迹地貌的产区 PvP 上查出）：指挥机器人去的点贴着堡垒外墙、落在墙格里时， |
| `NearestFreeTests.cs` | 88 | “最近的空地”只有一处（Simulation.NearestFree；r436 把涨水送回岸上的 Shore 并进来，用户 2026-12-18“那就合并吧，合并完做好测试”）： |
| `NetTests.cs` | 112 | （没有说明） |
| `NonPlayerHitTests.cs` | 184 | （没有说明） |
| `NonPlayerStaggerTests.cs` | 321 | （没有说明） |
| `OpponentProfileTests.cs` | 196 | 产区 PvP 第二步（设计文档 V0.27.6 第九十节、第九十五节；TPL-R77）：对手档案（一张表：主武器、肉鸽等级、一身装备、打法）、每个席位各自的肉鸽起始等级、 |
| `PartyRulesTests.cs` | 65 | 队伍的按钮出不出现（STN-R159、R160；PartyRules）：谁能邀请、点开一个人的菜单里有哪几项、哪几项要点两下。 |
| `PlacementTests.cs` | 183 | 摆位（对局模版第三步，TPL-R01：“把对应的玩家或者土著放在对应的进攻或者防御位置上”；TPL-R09：“如果有必要的话就生成一些堡垒和玩家来测试pve和PvP的战场建立流程”）。 |
| `PlanetTests.cs` | 166 | （没有说明） |
| `PveMatchTests.2.cs` | 430 | PveMatchTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：FortressDurabilityIsSharedEvenlyAmongItsWallBuildings、TwentyGruntsBreakOneWallBuildingInAbou… |
| `PveMatchTests.3.cs` | 413 | PveMatchTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheWorkshopSendsPodsOfTenUpToFiftyRobotsAndRefillsLosses、TheBeaconMustBeNextToTheFortressOrT… |
| `PveMatchTests.4.cs` | 413 | PveMatchTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：MonsterMeleeHasAWindupThatWalkingAwayDodgesAndAStaggerInterrupts、FortWeaponsStayRetractedUnt… |
| `PveMatchTests.5.cs` | 428 | PveMatchTests 的第 5 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：BrokenAndSeveredPartsChangeTheChief、HitGeometryDecidesWhichPartIsStruckThroughTheRealHitPath… |
| `PveMatchTests.6.cs` | 447 | PveMatchTests 的第 6 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EveryFacilityIsABuildingOfItsOwnAndTheFortressHealthIsSharedAmongAllBuildings、NativesTearDow… |
| `PveMatchTests.7.cs` | 99 | PveMatchTests 的第 7 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheOuterRoomKeepsTheBodyWhileThePlayerIsInsideAndPutsItBackAtTheEntrance、WanderingTheZoneWit… |
| `PveMatchTests.Boss.cs` | 321 | 首领的方块体与动作模组（BOSS-R01 至 R04；ARC-R452 至 R455，用户 2026-12-15）。 |
| `PveMatchTests.Command.cs` | 272 | 指挥室（ARC-R350 至 R373，用户 2026-12-14）：外面世界里一座敞着大门的屋子。守方在里面出生、复活；在屋里人变小、只能走路、敌方看不到打不到； |
| `PveMatchTests.CommandBox.cs` | 86 | 指挥室里的储物箱与传送门（ARC-R350、R353、R363、R375，ARC-R30、R31、R35、R38、R366）。做法见 CommandBox.cs。 |
| `PveMatchTests.CommandRooms.cs` | 186 | 一座堡垒里有几间指挥室（加建出来的）：每一间都是全功能（STN-R80，用户 2026-12-21：“加建的指挥室应该拥有全功能，并且可以让玩家选择复活在哪一间”）。 |
| `PveMatchTests.Giant.cs` | 351 | 首领改设定的测试（ARC-R456 起）的前一半：两个单位与体型、先打玩家、机器人追踪范围、读条与打断、巨大化、腿部倒地、锯齿断尾。后一半在 PveMatchTests.Giant2.cs。 |
| `PveMatchTests.Giant2.cs` | 294 | PveMatchTests.Giant.cs 的后一半（代码文件不超过 500 行）：卡肉、变大不卡墙、爆头、首领小队只有最后三只巨大化、代打队友。 |
| `PveMatchTests.cs` | 448 | （没有说明） |
| `PveZoneBuildTests.cs` | 115 | 守自己产区的主动 PvE 里也能当场建造（STN-R72“在pve对局中，多个玩家可以快速建造外墙和功能设施来达到防御或者出兵的效果”）： |
| `PvpSquadEntryTests.cs` | 127 | 战术小队迁移第二步（设计文档 V0.27.6 第一百五十五节）：入口和协议。服务器房间的 mode=squad 指到新的那张表 pvp-squad； |
| `PvpSquadTests.cs` | 217 | 战术小队迁到产区 PvP 那一套上（TPL-R131；设计文档 V0.27.6 第一百五十四节）：第三张模版表 pvp-squad。 |
| `RespawnResetTests.cs` | 153 | （没有说明） |
| `ReviewFixTests.cs` | 106 | 代码审查（2026-12-17）后修的“和设计不符”几条（V0.27.6 第七十一节）：建造中不用电、不能接到废墟上、接到建好的上不停工不回血、 |
| `ReviewR441Tests.cs` | 110 | 代码审查 r420 至 r440（2026-12-18）后修的几条（V0.27.6 第八十九节，r441）：不限时的占领局里精英的位置循环用、打死守指挥室的首领不算赢、 |
| `RobotBuildTests.cs` | 159 | 对局里的机器人（对局模版 5e，TPL-R32、R33）：玩家用虚影摆放、车间自动出，都从仓库扣；名额满了挤掉最早的一台、素材全退；被打掉的不退。 |
| `RobotForgeTests.cs` | 102 | PvP 机器人的制造规矩（设计文档 V0.27.6 第一百一十四节；TPL-R91、R92、R93、R101）：强化随机出来的词条只有四项、合计 15 点、单项不超过 10， |
| `RoomShapeTests.2.cs` | 420 | RoomShapeTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheCurvedBlocksTestLevelIsValidAndPutsItsBlocksIntoTheRightRooms、TheEditorPutsThingsOntoThe… |
| `RoomShapeTests.3.cs` | 422 | RoomShapeTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ASwitchOnThePlanetDrivesAPlatformThereAndItStopsWhenSwitchedOff、AClientRidingAPlatformOnThe… |
| `RoomShapeTests.4.cs` | 265 | RoomShapeTests 的第 4 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：InsideAShellThePlateDoorPlatformCrateBeamSpikesAndRailAllWorkTheSameWay、WaterOnThePlanetRis… |
| `RoomShapeTests.cs` | 436 | 场地形状按房间取（ARC-R155）。 |
| `SeatLevelTests.cs` | 25 | 对手档案定的肉鸽起始等级是给坐在那个席位上的那个人的（OpponentProfile.cs 的 SetSeatLevels）：他走了，下一个坐这个席位的人不带着它（代码审查 2026-12-20）。 |
| `ShellTests.cs` | 245 | （没有说明） |
| `ShipLandingTests.cs` | 115 | 运输船默认落在堡垒外的空地上（NPC-29）：正东南西北都放不下、或者离建筑很远时（水、迷宫墙、分散的据点），落在离建筑最近的空地， |
| `ShipSafeTests.cs` | 103 | 审查 12-17 第四节缺的两条：船边无敌（TPL-R22、R23：在船边入场、复活后 30 秒无敌，和安全区一样——走出去就没有了、无敌时不能出手）； |
| `SimTests.cs` | 400 | （没有说明） |
| `SolidTests.cs` | 441 | 方块体的几何（ARC-04、ARC-R01）：任意朝向与轴对齐两种长方体，射线、身体、顶面高度。 |
| `SortieTests.cs` | 101 | 车队第四轮（STN-R99.4、R100、R101、R110、R111）：停车场“出击”——收着的车直接摆到车位外面，连续出击互相挤开，不收素材、不改名额； |
| `SphereTests.cs` | 269 | （没有说明） |
| `SquadTests.2.cs` | 110 | SquadTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：EachShipHasSeveralSpawnPointsWalledOffFromEachOtherAndAPlayerRespawnsAtTheOneTheyChose、OnceTheM… |
| `SquadTests.cs` | 205 | （没有说明） |
| `StaggerTests.cs` | 231 | （没有说明） |
| `StationCageTests.cs` | 292 | 空间站公共大厅里的八角笼（V0.27.5 第三步，STN-R15、R16、R20）：从门走进去就成了红方或蓝方、能互相打；笼子外面的人伤不到也被伤不到； |
| `StationConsoleTests.cs` | 29 | 玩法挂到空间站的操作台上（STN-R113）：指挥室指挥席前面的两个操作台是作战台（产区主动 PvE、产区 PvP、双船）， |
| `StationForgeTests.cs` | 91 | 装备制造中心制作区的三张台子（V0.27.6 第一百七十二节；TPL-R147“制作区是三个台子，主武器，项链，装备……做完以后选择直接穿上还是放进仓库”）： |
| `StationTests.cs` | 290 | 星系空间站（V0.27.5）的测试：布局的数、墙与门洞、两圈之间的通道、绕一圈回到原地、全站谁也伤不到谁。 |
| `StationTrialKitTests.cs` | 200 | 空间站装备制造中心的试验箱（V0.27.6 第一百七十五、一百七十六节；TPL-R149、R156、R158、R165）：一件一件领临时装备（每个部位自己挑，防具 A 档、词条随机），领到的在背包里、同一个部位可以领好几件； |
| `StationTrialTests.cs` | 187 | 空间站装备制造中心的试验区（V0.27.6 第一百七十四节；TPL-R147 至 R150、R160、R161）： |
| `SummonedMatchTests.cs` | 157 | 召集来的 PvE、占领局（STN-R160“人数和难度照实际进去的人算”，PVE-51“开战后不能再进”）：等的人数开局时给（Pve.Party）； |
| `TempoTests.cs` | 136 | （没有说明） |
| `TestLevels.cs` | 55 | 只有测试用的两张关卡：星球、壳房间各一间的最小样子。原来是旧关卡编辑器列表里的“曲面房间”“曲面方块”，旧编辑器删掉时从游戏里拿出来（STN-R156）。 |
| `TradeTests.cs` | 202 | 面对面交易（STN-R72.4“面对面交易窗口，不抽税”；先定第 6、7 条）：5 米以内才能发起、对方同意才开窗口；两边各放素材、钱、背包里的装备； |
| `TravelTests.cs` | 126 | 空间站与产区之间坐运输船来回（V0.27.5 第十六、十七节，STN-R33 起）：游历产区时人出现在停着的运输船旁边； |
| `TwoTapTests.cs` | 30 | 要点两下才做的按钮（ARC-R338“删除加一步确认”）：第一下不做，同一个再点一下才做；点了别的、重开列表都从头来。 |
| `VehicleArmsTests.cs` | 277 | 载具的攻击组件（V2b；ARC-R264、R268、R269、R271）：按住攻击键时各自瞄准、轮流开火，各有冷却；锯齿碰到就扣、跟着机构摆； |
| `VehicleBuildTests.cs` | 178 | 对局里造载具（ARC-R250 至 R258）：自家堡垒的车间门口组装，PvE 花素材（占位数字），10 秒后才坐得进去；PvP 里没有自家堡垒造不了； |
| `VehicleCoreTests.cs` | 93 | 车队第一轮：机器人核心零件（STN-R97.1、R99.3“驾驶座和核心可以同装”、R111；细节设计第三节第 1、2 条，STN-R100 确认）—— |
| `VehicleDriveTests.cs` | 128 | 车头会转（STN-R96.1“做，先做车头会转”；细节设计第一节，STN-R100 确认的数值）：蓝图搭的载具有车头和车速—— |
| `VehicleEditorTests.cs` | 111 | 载具编辑器（V1c；ARC-R226 同一个编辑器、R228 三轴可转、粘表面、R248 零件固定尺寸、R249 存在蓝图里）： |
| `VehicleMechTests.cs` | 99 | 载具的运动机构与变形（ARC-R260、R261、R270）：机构按规则转、伸；一辆车两种形态（全关、全开），各自验证、各自的走法； |
| `VehiclePowerTests.cs` | 110 | 载具耗电（ARC-R274，用户 2026-12-13 21:23）：开着的车按会动的零件耗堡垒的电，排在所有建筑之后；电不够时开不动、浮空的落地、攻击组件和机构都停。 |
| `VehicleRocketFanTests.cs` | 241 | 火箭与风扇（V2c）：ARC-R266、R281 至 R283 火箭能转向，没变形时跳（落下来砸人）、变形后冲刺，支数越多越猛、三支到顶，跳和冲共用冷却； |
| `VehicleTests.cs` | 112 | 载具搭建第一段 V1a（ARC-R227、R229）：载具的蓝图、验证、由零件算出的性能。 |
| `VehicleTipAfterTests.cs` | 214 | 车会翻第二步：翻了以后（STN-R96.3、R99.2、R102.3、R103、R104；细节设计第二节第 5、7 条）—— |
| `VehicleTipTests.cs` | 227 | 车会翻第一步（STN-R96、R103、R104；细节设计第二节第 1 至 4 条）：六种倒向、一次翻 90 度；定型时每种倒向各算一份（支撑范围、重心、倾翻余量）； |
| `VehicleYardTests.cs` | 252 | 载具搭建第一段 V1b（ARC-R229“搭好能在试验场里开”、R230“联网的试验场”）：蓝图算出来的性能真的管着怎么走—— |
| `VisitBuildTests.cs` | 236 | 游历和柜台远程落下的建筑也要 20 秒建造（STN-R72.2“都要 20 秒，可加速”——游历、PvE 对局里落下都从一成血建 20 秒，站旁边 3 秒后加速；柜台远程落下也一样）： |
| `VisitPowerTests.cs` | 51 | 游历也供电（STN-R119.2“游历也要供电，电力不足就显现出来”；取代 r565 的“游历里不供电”）：游历的房间每一步照同一份供电计划算一遍， |
| `WeaponTests.cs` | 262 | （没有说明） |
| `WireTests.2.cs` | 240 | WireTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：HandshakeProblemsGetAnExplicitRejectionTheClientCanShow、ClientReadPathFailsLoudlyOnMessagesThatD… |
| `WireTests.cs` | 331 | （没有说明） |
| `ZoneFortTests.cs` | 326 | 把堡垒落到产区（ARC-R314 至 R318）：价钱、贴地、整座换掉与加建的多退少补、重合拆除、产区的规矩、对局里按原样放。 |
| `ZoneGarageTests.cs` | 213 | 产区的停车场（TPL-R43 至 R47）：车位上只停一台（地主最后开过的，没有就是最后造的）；菜单选一台停上来、原来那台收起来；开走了换下一台； |
| `ZoneKeepTests.cs` | 136 | 载具和机器人留在产区上（对局模版 5f-3，TPL-R17、R37、R41）：打完时活着的机器人、没坏的载具记下来；下一局开局就在车间旁边、满血、马上能用； |
| `ZoneManageTests.cs` | 239 | 产区管理（STN-R67）：面板上的数（ZoneSummary）——文明等级、外墙几段设施几座、耐久、全修好要多少、哪种素材不够、发电用电、还缺什么； |
| `ZoneOutlineTests.cs` | 38 | 产区堡垒的粗略轮廓（ZoneOutline；STN-R48、TPL-R38、R42、R43）：16×16 格，每格记最高的零件有多高、港口另记；写成文字再读回来一样。 |
| `ZonePowerTests.cs` | 149 | 产区的供电计划（STN-R67 第 3 步“供电分配”：每座设施一行、能关、排断电先后；STN-R83“指挥室传送门能源各算各的”）。做法见 ZonePower.cs、FortPower.cs。 |
| `ZonePvpCommanderTests.cs` | 78 | 产区 PvP 里代打指挥的两处打法（设计文档 V0.27.6 第一百三十八节）： |
| `ZonePvpEntryTests.cs` | 112 | 产区 PvP 第五步（设计文档 V0.27.6 第九十九节）：入口。服务器房间的 mode=pvp 就是模版“产区 PvP”；测试期对面是代打——真人坐在开房间时选好的一方， |
| `ZonePvpRobotTests.cs` | 303 | 产区 PvP 第三步（设计文档 V0.27.6 第九十六节）：机器人和运兵舱。每方 100 台、10 个运兵舱分批投（GDD-06-R001.3、R027、R028）； |
| `ZonePvpRosterTests.cs` | 275 | 产区 PvP 里每一方带进来的自有机器人（设计文档 V0.27.6 第一百一十六节；TPL-R85、R88、R98、R101）：名单里的先投、每台各自的强化和主武器； |
| `ZonePvpSpawnTests.cs` | 106 | 产区 PvP 第五步（下）（设计文档 V0.27.6 第一百零六节；TPL-R80“给几个固定的复活点，避免被堵”）：进攻方自己选在船边哪一个复活点复活； |
| `ZonePvpTests.cs` | 489 | 产区 PvP 第一步：规则集和胜负（TPL-R10 至 R12、R78、R79；设计文档 V0.27.6 第九十一、九十二节）。 |

## 测试：P2a.Telemetry.Tests（`tests/P2a.Telemetry.Tests`，13 个文件）

| 文件 | 行数 | 说明 |
|---|---|---|
| `TelemetryTests.2.cs` | 496 | TelemetryTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：APvpPlayerWhoLeavesMidRoundStillGetsThatRoundsRecord、ASquadMatchLeavesItsOutcomeTheShipCurv… |
| `TelemetryTests.3.cs` | 305 | 蓝图库（TPL-R60：“一模一样的也是两份蓝图，根本不需要去重”）。 |
| `TelemetryTests.Accounts.cs` | 167 | 账号（TPL-R173 起，归档 V0.27.6 第一百八十一节）：起昵称就是账号、密码可选、会话落库、账号名和改昵称、锁定、放出不来的昵称、每天起名的次数、游客家当并进账号、老库搬过来。 |
| `TelemetryTests.Chat.cs` | 154 | 聊天（STN-R170，规矩在 server/StarStaker.Telemetry/Chat.cs）：自建频道的进、退、三个上限、同名；说话的收拾、长度、限速、留最近几句； |
| `TelemetryTests.Friends.cs` | 145 | 好友（STN-R63，归档 V0.27.5 STN-R63）：要对方同意、请求 7 天作废、互相发请求就成、一方删两边没、上限、备注只自己看、屏蔽。 |
| `TelemetryTests.Gear.cs` | 305 | TelemetryTests 的装备库部分（V0.27.6 第一百七十节；TPL-R148、R150）：每个人有哪些装备一件一行地存着；对局里扔了、捡了当场改； |
| `TelemetryTests.Looks.cs` | 45 | 玩家的 AI 识别的物体（STN-R128）：谁的归谁，编号谁都能取来画；存满了不收。 |
| `TelemetryTests.Party.cs` | 221 | 队伍（STN-R159、R160，照魔兽世界；规矩在 server/StarStaker.Telemetry/Parties.cs）： |
| `TelemetryTests.Presence.cs` | 113 | 谁在线（server/StarStaker.Telemetry/Presence.cs；STN-R63、R160）：连着对局或者隔几秒来问一次都算在线； |
| `TelemetryTests.Pvp.cs` | 118 | TelemetryTests 的产区 PvP 部分（V0.27.6 第一百零九节）：结算——损伤存回产区、进攻方接管换主人、放弃接管变成无主。 |
| `TelemetryTests.Robots.cs` | 264 | TelemetryTests 的 PvP 机器人部分（V0.27.6 第一百一十四、一百一十七节）：每个人名下的机器人——造、强化、局外维修、拆解，都从他的仓库收或者退素材；修理包买了放在仓库里。 |
| `TelemetryTests.Summons.cs` | 144 | 召集（STN-R160，规矩在 server/StarStaker.Telemetry/Parties.Summons.cs）：谁能召集、问到谁、都答了自动出发、时间到、按“出发”不等、 |
| `TelemetryTests.cs` | 471 | （没有说明） |
