# 2026-12-09-01 模拟核心代码审查（PvE 搬入前）

- 依据：PVE-16（`docs/design/increments/V0.26.9_pve_match.md`）、`docs/CODING-STANDARDS.md`。
- 性质：只读审查。除本报告外没有改动仓库里的任何文件（见第 5 节的核对方法）。
- 范围：`packages/com.starstaker.sim/Runtime/**` 全部 13 个源文件逐行读完；`server/**`、`tests/**`、`packages/com.starstaker.p0c/Runtime/**` 用检索交叉核对，其中 `ZonePve.cs`、`NetSocket.cs` 读完，其余客户端文件只读了检索命中的段落。
- 行号以 2026-12-09 的文件为准。`Controllers.cs`、`Motor.cs` 等均为各自文件内的行号。

## 1. 结论摘要（按严重程度）

1. **核心里“玩家打非玩家”的命中路径是断的。** 弹性命中、激光、横扫、带回退的近战只遍历玩家席位（`Simulation.cs:817、961、999、1238`）；硬直只对玩家生效（`:842`）。按公共八角笼的规则（`ElasticHit = true`）接怪物，剑和激光打不到怪。这是搬入 PvE 的第一阻塞项。
2. **玩家运动状态 `MotorState` 靠手工在 7 处保持一致**（结构体、`Entity` 的同名字段、取出、写回、序列化、反序列化、校正比对），另有 2 份各不相同的复位清单。已经出现不一致：校正比对漏了 7 个字段，死亡复活漏清 13 个字段。
3. **线上协议的容量按“16 名玩家的八角笼”写死**：实体编号 1 字节、兵种 4 位、阵营 4 位、事件里的实体编号 1 字节、标志位 8 位已用满、客户端 `MaxEntities = 16`、快照只写玩家、发送缓冲 65536 字节。768 米产区的地形位图是 221,184 字节，爆炸事件的坐标在 X ≥ 327.68 米时溢出。
4. **客户端的规则集是写死的 `PublicArena()` 加 12 个手抄字段**（`ClientCore.cs:243-247`）。换任何一个运动参数不同的规则集，客户端预测会悄悄和服务器不一致。
5. **核心里有两套快照序列化、两个对局宿主、三条命中判定管线、两个机器人玩家大脑**，都是同一概念的并行实现。
6. **地形模型只有“平地 + 1 米掩体 + 边界 + 顶棚”四种格子**，没有高度场、水、坡度；非玩家单位的移动与寻路不看高度，`Y` 恒为 0。真正的地貌（`ZoneLandform`）在客户端、依赖 UnityEngine 与 `System.Random`、坐标原点在中心，与核心（原点在角上）不同。
7. **`ZonePve.cs` 重复实现了核心已有的 13 个概念**（清单见第 2 节 B-01）。`WorkshopApp.cs:43-46` 还有第三份机器人与炮塔数值。
8. **约 60 个测试跑在 `WithoutWindup()` 改过的规则上**，这个开关除了去前摇，还关掉了连发减速、连段闪避免冷却、闪避滑行；8 处把步枪射程改回旧值 28 米；联网测试固定只用步枪和剑。怪物、机器人的跟随/巡逻/攻击/维修指令、寻路、地形位图往返没有任何测试。
9. **静默吞错集中在传输层与握手**：服务器与客户端收发循环整体 `catch { }`；协议版本不符直接丢弃不回话；非法兵种悄悄改成步枪；客户端读包完全没有长度检查。
10. `P0cApp.cs:964` 的 CS0162 原因已确认：`WebEnv.IsWeb` 是 `const bool`（`NetSocket.cs:136、143`），`if (WebEnv.IsWeb) … else …` 的一支在编译期不可达。

## 2. 发现清单

类别：A 核心内 SSOT；B 核心与客户端之间 SSOT；C 控制流；D 静默降级与吞错；E 死代码与遗留；F 测试质量；G PvE 搬入准备。

### 高

| 编号 | 类别 | 位置 | 证据 | 问题 | 最小改法（原位） |
|---|---|---|---|---|---|
| H-01 | G、C | `Simulation.cs:817、961、999、1238`；`:768`、`:799`；`:842`；`:479、531` | `for (int q = 0; q < SlotEntity.Length; q++)`（四个函数相同）；`int t = Rules.ElasticHit \|\| rewind > 0f ? MeleeTargetRewound(...) : MeleeTarget(...)`；`FireBeam` 无条件调 `RayTargetRewound`；`if (E[target].Kind != EntityKind.Player \|\| !E[target].Alive) return;` | 弹性命中开启时近战选不到非玩家；激光与横扫在任何规则集下都选不到非玩家；怪物不会被硬直；弯曲场地上找敌与视野也只看玩家。该推断来自读代码，没有写复现测试 | 在这四个函数里把候选改为“全部敌对实体”，位置取法统一成一处：有席位的用 `PastPos`，没有席位的用当前位置（`SegmentHitRewound:1275-1279` 已经是这个思路，但写成了补丁分支）。然后删掉不带回退的 `MeleeTarget`、`SegmentHit` 两条旧路径（回退量为 0 即等价）。`Stagger` 改为对所有带硬直计时的单位生效。先补失败测试：剑、激光、横扫各打一只怪 |
| H-02 | A | `Motor.cs:8-39`；`Simulation.cs:19-35`、`:692-704`、`:713-720`；`ArenaHost.cs:319-326`；`ClientCore.cs:283-289`、`:377-382`；`Simulation.cs:408-410、425`；`Arena.cs:58-70` | `MotorState` 38 个字段在 `Entity` 里逐个重复；`GetMotor` 与 `StepPlayer` 各有一长串逐字段赋值；`w.U8(m.StaggerLeft); w.U8(m.PendStagger); …` 与 `sv.StaggerLeft = r.U8(); …` 两份对称清单；`bool timers = hState[h].DodgeCd != sv.DodgeCd \|\| …` | 同一状态 7 处手工同步。已经漂移：校正比对没有 `InvulnLeft、DashFloat、FlipInvert、WindHeavy、WindLunge、WindLungeTarget、PendStaggerSeq`；死亡复活（`UpdateRespawns`）不清 `DodgeCd、StaggerLeft、PendStagger、ChargeTicks、Momentum、LastAct、ChainLeft、WindLeft、GlideLeft、BurstLeft、Bursting、StaggerCount、StaggerImmuneUntil`，而进场与换地形（`ResetPlayerCombatState`）会清。线上还有静默截断：`w.U8((m.Momentum & 3) \| …)`、`Math.Min(255, m.ChainLeft)`、`w.U8(m.AttackCd)` | `Entity` 内嵌一个 `MotorState M`，删掉同名字段、`GetMotor` 与写回；在 `Motor.cs` 的结构体旁放唯一的 `Write / Read / SameTimers`，三处调用它；复活改为调用 `ResetPlayerCombatState`（若要保留闪避冷却，在该函数里显式写一行）。回归测试：带着待生效硬直死亡后复活不应硬直；逐字段往返测试 |
| H-03 | A、G | `ArenaHost.cs:58、342、354、364、373、391`；`Protocol.cs:20`；`ClientCore.cs:71、315`；`Terrain.cs:517`；`Simulation.cs:908`；`P0cApp.cs:662` | `readonly byte[] buf = new byte[65536]`；`for (int k = 0; k < sim.SlotEntity.Length; k++)`；`w.U8(i); … w.U8((sim.E[i].Faction & 15) \| (sim.E[i].Unit << 4))`；`w.U8(e.A & 255); w.U8(e.B & 255)`；`public const int MaxEntities = 16`；`if (id >= MaxEntities) continue;`；`C = ((int)(at.X * 100f) << 16) \| ((int)(at.Z * 100f) & 0xFFFF)` | 快照不含机器人和怪物；实体编号超过 255、兵种编号超过 15 会被截断成别的值，不报错；实体标志 8 位已用满；客户端静默丢弃编号 ≥ 16 的实体（带运兵舱的规则集里第二阵营玩家的编号从 104 起，见 `Simulation.cs:175-195`）；N=768 时地形消息 3×768²/8 = 221,184 字节，超过缓冲；爆炸坐标 X ≥ 327.68 米溢出、Z ≥ 655.36 米回绕 | 原位改 `WriteSnapshot / ReadSnapshot`：实体编号与事件 A/B 用 U16，兵种 U8，种类单独一字节；实体段按视野（已有 `Vis`）加距离裁剪；`ClientCore` 的样本表按服务器给的实体总数分配；爆炸位置直接发事件里已有的 `X、Z`（`Contracts.cs:92`），去掉 `C` 的打包；地形见 H-07。升 `Proto.Version` |
| H-04 | A | `MatchInstance.cs:25-67` 对 `ArenaHost.cs:308-380`；`MatchInstance.cs:83-149` 对 `ArenaHost.cs:43-306` | `public static class SnapshotWriter`（每实体 8 字节）；`int WriteSnapshot(Session s, bool withEvents)`（另一种格式）；两个类各自持有 `Simulation`、各自驱动机器人玩家 | 两套快照格式、两个宿主。P0b 的带宽数字量的是没有客户端在用的那套格式 | 删除 `SnapshotWriter`；把 `WriteSnapshot` 改成 `Protocol.cs` 里以“模拟 + 观看者阵营/实体”为输入的唯一函数，`MatchInstance.Step` 与 `ArenaHost.Tick` 都调它。宿主合并可随 PvE 一起做：`ArenaHost` 持有 `MatchInstance`，机器人玩家统一走 `Controllers` 列表 |
| H-05 | A、B | `ClientCore.cs:243-247`；`ArenaHost.cs:191-194`；`Rules.cs:361、409`；`server/StarStaker.Server/Program.cs:80` | `Rules = MatchRuleSet.PublicArena();` 后接 `Rules.TickHz = hz; Rules.ArenaSize = size; …` 共 12 个字段；两个规则集都写 `r.Name = "shell-arena"` | 客户端规则集与服务器规则集是两份来源，靠手抄字段对齐；没抄的字段（重力、闪避冷却、无敌时长、是否互相挤占、全部武器与单位数值）只要有规则集改了就悄悄预测错。两个规则集重名，无法按名字找回 | `Rules.cs` 增加唯一的按名字取规则集的入口，未知名字抛异常；服务器启动参数与客户端握手都用它；握手只传名字和确实因局而变的量（种子、当前 tick）。先把重名改掉 |
| H-06 | B | `ZonePve.cs` 全文；`ZoneTestApp.cs:20-22、67、149、593-600`；`WorkshopApp.cs:43-46` | 见下方“B-01 明细” | 核心已有概念的第二条（部分是第三条）实现路径 | 搬入完成的同一次提交里删除 `ZonePve.cs`；`ZoneTestApp` 里的移动与机器人改为读核心。不允许“先并存、以后再删” |
| H-07 | G | `Terrain.cs:177、189、225-231、374-383、514-526`；`Simulation.cs:32、1118-1129、589`；`ZoneLandform.cs:12、19、57、223` | `N = (int)Math.Ceiling(size)`；`return v == 0 \|\| v == 3 ? 0f : v == 1 ? CoverHeight : Tall;`；`// 高度（P1a）；非玩家单位恒为 0`；`!Terrain.CircleBlocked(nx, E[i].Pos.Z, r)`；`var rng = new System.Random(seed * 7919 + …)`；`float half = Size * 0.5f` | 核心地形没有高度场、水位、坡度；非玩家移动只查二维占用；寻路场 `DistanceField` 只认“实心/非实心”。768 米时 8 张距离场各 N² 个格子（`ushort` 距离 + `int` 队列，合计约 28 MB，按字段大小算出，未实测），每 tick 最多重建一张（`Simulation.cs:644`），耗时未测。客户端地貌用 `System.Random`，不同运行时的序列不保证一致，不能直接当权威 | 见第 4 节“地形”。原位扩展 `Terrain`，不新增第二个地形类 |

**B-01 明细：`ZonePve.cs` 重复的概念与核心里的现有归属**

| ZonePve 里的实现 | 位置 | 核心里已有的归属 |
|---|---|---|
| 怪物结构体与列表 | `:18、:24` | `Entity` + `EntityKind.Monster`（`Simulation.cs:8`、`Rules.cs:8`） |
| 怪物种类 0–4 与内联的血量、速度、伤害、半径 | `:35、:193、:288、:446` | `UnitDef` 表（`Rules.cs:66-76、263-276`）、`WeaponDef` |
| 机器人结构体、生产、上限 50、每 10 台一舱 | `:14、:248-256`；`ZoneTestApp.cs:67` | `PodRules`（`Rules.cs:79-89`）、`TryDeployPod / UpdatePods`（`Simulation.cs:304-363`） |
| 机器人索敌 30 米、射程 12 米、每 0.5 秒 15 伤害 | `:257-275` | `UnitBrains`（`Simulation.cs:565`）、`UnitDef.AggroRange`、`WeaponDef` |
| 信标只能放在堡垒或己方机器人附近 | `:42-48` | `TryDeployPod` 的己方单位距离检查（`Simulation.cs:317-322`）、`ZoneFlags.NoPodDrop` |
| 玩家护盾 300、每秒恢复 6 | `:16、:214-215` | `UnitDef`（`Rules.cs:267`）、`Regen`（`Simulation.cs:1311`） |
| 倒下 5 秒后回到堡垒 | `:201、:214` | `RespawnSec`（`Rules.cs:131`）、`UpdateRespawns`、`SpawnPoint` |
| 射击：每 0.15 秒一发、25 伤害的即时命中 | `:233-246` | `WeaponDef` + `StepPlayer / FireBeam` |
| 玩家移动、重力 24、升 4 降 10、身体半径 0.45 | `ZoneTestApp.cs:20-22、593-600` | `PlayerMotor.Step`、`Rules.Gravity / FlySpeed / DiveSpeed`、`UnitDef.Radius` |
| 伤害结算 `Hp -= …`、`HurtPlayer` | `:197、:245、:269、:311-313` | 伤害管线 `Damage` 与三个阶段（`Simulation.cs:1063`、`Contracts.cs:112-143`）。ZonePve 没有单次伤害上限与无敌判定 |
| 对局时钟与结束条件 | `:13、:284、:396-403` | `IWinEvaluator`（`Contracts.cs:145-177`）、回合时钟（`Arena.cs:140`） |
| 16 米网格字典、`Passable`、`StepToward` | `:28、:73-142` | 空间哈希（`Simulation.cs:90-94`）、`Terrain` 碰撞、`DistanceField / SteerTo` |
| 随机数 `System.Random` | `ZoneTestApp.cs:149` | `Rng`（`Basics.cs:24`） |
| 用 `Say()` 字符串通知 | 多处 | `MatchEvent / IEventSink`（`Contracts.cs:80-95`） |

核心里目前没有、因此不算重复的：八象限耐久、地貌事件、能源动物、文明等级行为、波次与精英首领的节奏。

### 中

| 编号 | 类别 | 位置 | 证据 | 问题 | 最小改法（原位） |
|---|---|---|---|---|---|
| M-01 | A | `Simulation.cs:955-994` 对 `ClientCore.cs:666-698`；`:996-1014` 对 `:704-721`；`:1235-1309` 对 `:763-786`；`:1173-1199` 对 `:730-749` | 客户端注释 `// 与服务器的 RayTargetRewound 相同的判定`，随后是同一段公式的手抄 | 瞄中判定、近战判定、线段命中、锁定弹道追踪各有服务器与客户端两份。改一边不改另一边，命中争议率就会上升，且测试只按阈值断言，不会报具体原因 | 把四段几何判定各提成一个以“候选的位置、高度、半径”为输入的静态函数，服务器与客户端只负责各自枚举候选 |
| M-02 | A、C | `Simulation.cs:768、785-791、1213` | `Rules.ElasticHit \|\| rewind > 0f ? …Rewound : …`；`if (Rules.ElasticHit) { …Lock… } else Proj[ProjCount - 1].Rewind = rewind;` | 命中有三条管线并存：不补偿、位置回退（`Proj.Rewind`）、弹性锁定（`Proj.Lock`）。后者是 2026-12-07 的裁决（NET-02），前两条是此前的做法，仍由规则开关保留 | 由用户确认是否只保留弹性命中；确认后删 `Proj.Rewind`、`SegmentHitRewound` 的回退分支与对应的对比测试（`NetTests.cs:65`）。未确认前不动 |
| M-03 | A | `Motor.cs:58` 对 `Simulation.cs:219` 对 `Controllers.cs:142`；`Simulation.cs:886、890` 对 `ClientCore.cs:638`；`Simulation.cs:1010、1029` 对 `ClientCore.cs:717`；`Simulation.cs:1247-1304`（6 处）对 `ClientCore.cs:523、773-784`（5 处）；`Controllers.cs:84、90` 对 `ClientCore.cs:165`；`Simulation.cs:575`；`Motor.cs:230`；`Simulation.cs:816`；`MatchInstance.cs:52` | `(int)Math.Ceiling(seconds * hz - 1e-4f)` 两份，另有 `(int)(w.ChargeMaxSec * hz)`；`0.5236f`；`< 0.5f`（近战扇形）；`+ 0.15f`（命中余量）；`w.Range * 0.6f`（突进停距）；`(Tick + i) % 6`；`Ticks(w.CooldownSec) + 4`；`Tick + 6`；`60f * 60f` | 同一个数或公式散落多处，且都不在 `MatchRuleSet` 里。`% 6`、`+ 4`、`+ 6` 以 tick 为单位，隐含 30Hz | 秒到 tick 的换算只留 `PlayerMotor.Ticks`；其余各取一个名字放进 `MatchRuleSet`（已有 `ElasticPad` 等先例），以秒为单位 |
| M-04 | C | `Simulation.cs:1085`，读取处 `:730、731、776、809、831、921` | `bool lastDamageHit;` 由 `Damage` 写、6 处调用方事后读 | 用成员变量代替返回值，属于隐藏的共享状态；`Explode` 里循环调用时尤其容易读错 | `Damage` 返回是否命中，删字段 |
| M-05 | C | `Motor.cs:109-327` | `PlayerMotor.Step` 共 219 行，最深 4 层；`staggered` 出现 9 次；`:253` 一行里 4 层嵌套三目算移速倍率；连招、蓄力、前摇、连发、弹匣、突进、滑行、飞行、越过轴心全在一个函数里 | 核心里最长、分支最多的函数，也是服务器与客户端预测共用的函数，任何改动都影响两边 | 不改行为，原位拆成同文件的私有步骤：计时器递减、闪避、出手判定、出手结算、横向移动、纵向移动。硬直在入口处一次性把输入清空，替代 9 处判断 |
| M-06 | C | `Simulation.cs:706-793`；`:1168-1231`；`ClientCore.cs:723-801`、`:511-555`；`ClientCore.cs:141-200` | `StepPlayer` 88 行，`:759-792` 按武器形态 5 路分支；`StepProjectiles` 64 行、4 层；`StepGhosts` 79 行、6 层；`VisualImpacts` 用 `goto touched`（`:533`） | 次一级的热点 | `StepPlayer` 的状态拷贝随 H-02 消失后约剩一半；5 路分支保留（由数据字段决定，不是按名字）。`StepGhosts` 随 M-01 缩短。去掉 `goto` |
| M-07 | A | `Rules.cs:195-196、128、267-276、293`；`Simulation.cs:182、193、329`；`ArenaHost.cs:292`；`NetHarness.cs:115`；`P0cApp.cs:152、728、765`；`tests/…/ArenaTests.cs:17` | `public const int UnitRifle = 0, UnitSword = 1, UnitLaser = 5, UnitGrenade = 6, UnitHammer = 7;` 与数组下标对应；`Weapon = 1`；`Spawn(idx++, EntityKind.Robot, f, 3, …)`；`: (short)3`；`short unit = (short)(rules.PlayerUnit + (p & 1)); // 占位：一半步枪一半剑`；`r.Weapons[1].Range = 28f` | 兵种与武器靠数组下标的魔法数互相指认，至少 9 处；5 行玩家单位除 `Weapon` 外完全相同（身体数值重复 5 遍）；“可选武器”的名单在核心 2 处、服务器 1 处、客户端 3 处；`: (short)3` 是没有配置时的静默兜底 | `UnitDef` 加 `PlayerSelectable` 与显示字母，`IsPlayerUnit`、机器人轮换名单、客户端三张表都从 `Units` 推出；`UnitDef.Weapon` 与 `PodUnitDefs` 在构表时按名字解析一次，找不到抛异常；删 `(short)3` 兜底与 `Simulation.cs:193` 的写死 |
| M-08 | A | `MatchInstance.cs:72`；`ArenaHost.cs:57`；`Contracts.cs:80` | `new int[16]` 两处；`MatchEventType` 现有 15 个值（0–14） | 再加 2 个事件类型即越界。PvE 至少要加波次、象限损毁、部位破坏、捕获 | 两处改为按枚举长度分配，或只保留 `EventLog` 一处计数 |
| M-09 | A、B | `ClientCore.cs:219-220`；`ArenaHost.cs:210`；`Terrain.cs:79、337` | `if (Shape.Shell) Terrain.CoverHeight = Terrain.RoofTop;`（客户端）与 `CoverHeight = RoofTop;`（地形两处）；`Terrain.LoadSphere(TerrainIndex == 255 ? "open" : "sphere", Rules.Zones)` | 掩体高度由三处各自设置；球面掩体不传输，客户端写死模板名 `"sphere"`，服务器只发模板序号且从不发 255，所以 `"open"` 分支不可达；服务器若用别的球面模板，两边地形不同且无提示 | 地形消息带模板名；`CoverHeight` 只由 `Terrain` 的加载函数决定，删客户端那一行 |
| M-10 | A | `Terrain.cs:191、388`；`Rules.cs:188-189`；`Simulation.cs:827`；`Rules.cs:187` | `public const float BodyTop = 1.8f;`；`BodyCenter = 0.8f`、`BodyHalf = 0.9f`（合计 1.7）；`LosShell(a, 0.8f, b, 0.8f)`；`Math.Abs(hy) > 2f`；`MeleeVertical = 1.5f` | 身高有 1.8 与 1.7 两个值；二维视线写死 0.8；横扫的纵向范围 2 米是规则集之外的第二个“纵向够得着”数值 | 身体尺寸只留 `MatchRuleSet` 一处，`Terrain` 从调用方拿；横扫纵向范围进 `WeaponDef` 或复用 `MeleeVertical` |
| M-11 | A | `Terrain.cs:272-295` 对 `:386-405`；`:234-250` 对 `:374-383` | 两份网格 DDA 视线；`Blocked3`（看高度）与 `CircleBlocked`（不看高度） | 玩家与非玩家走两套碰撞和视线。加高度场后非玩家那套必然出错 | `Los(a, b)` 改为调用三维版本并传身体中心高度；非玩家移动改用 `Blocked3 / Ground`，删 `CircleBlocked` |
| M-12 | B | `P0cApp.cs:40`；`ClientCore.cs:93`；`ZoneLandform.cs:19` 对 `Rules.cs:178`；`ZoneTestApp.cs:20-22、599` | `const double TickMs = 1000.0 / 30.0;`（同文件 `:564、:800` 却读 `core.Rules.TickHz`）；`float dtMs = 1000f / 30f;`；`public const float RuinCeiling = 5.61f;`；`const float WalkSpeed = 6f; // 与玩家单位的移动速度一致（Rules.cs）`；`velY -= 24f * dt;` | tick 频率、天花板、步行速度、升降速度、重力在客户端各抄了一份，注释里写着“与规则一致” | 联网客户端的 tick 间隔取 `core.Rules.TickHz`；单机原型里的数随 H-06 一并改为读核心 |
| M-13 | A | `Controllers.cs:57-109` 对 `server/P0c.NetBench/NetHarness.cs:24-83` | 两段都是“选最近敌人、按射程 0.7/0.8 进退、连招走 `ComboAi.Pick`、否则按积热或 25% 概率重击” | 两个机器人玩家大脑。差别只在感知来源（服务器视野对客户端画面） | 决策部分提成一个以“自己状态 + 目标相对位置 + 是否有视线”为输入的函数，两边各自只做感知 |
| M-14 | D | `ArenaHost.cs:115、118、121、161`；`Simulation.cs:238、244-247、630、644`；`Protocol.cs:35`；`ClientCore.cs:266-351`；`NetSocket.cs:84、97、91、116`；`server/StarStaker.Server/Program.cs:36、197、207、222`；`Basics.cs:43`；`Shape.cs:21`；`P0cApp.cs:444` | `if (ver != Proto.Version) return;`；`s.Unit = MatchRuleSet.IsPlayerUnit(unit) ? unit : 0;`；`side < Rules.Factions.Length ? side : -1`；`return near;`（64 次找不到空位后返回原点，可能在墙里）；队列满丢最旧的不计数；`return (to - from).Normalized;`（视线→距离场→直线，两级降级）；`int n = Math.Min(b.Length, 32);`（可能截断在 UTF-8 字符中间）；客户端读包全程没有 `r.Ok`；`catch { }`；`if (!r.EndOfMessage) continue;`；`int n = Math.Min(m.Length, buf.Length);`；`if (disc < 0f) return 0.7853982f;`；`Mathf.Clamp(core.Unit, 0, …)` | 版本不符时客户端永远等不到回应；非法兵种、非法阵营被悄悄换成默认值；服务器收包循环的 `catch { }`（`:222`）把 `host.Receive` 里的任何异常都变成一次无声的断线；分片消息与超长消息被无声丢弃或截断（地形消息一旦超过 64K 就是这种表现） | 版本不符回一条拒绝消息；非法兵种与阵营拒绝入场并回消息；`FindFree` 失败抛异常或返回失败标志由调用方决定；收包循环只捕获连接关闭类异常，其余记录后断开；读包统一检查长度，失败计数 |
| M-15 | F | `Rules.cs:204-209`；`tests/…/ArenaTests.cs:16、241、275、302、333、432、446、557`、`HeightTests.cs:14`、`StaggerTests.cs:15、201`、`WeaponTests.cs:15`；`ArenaTests.cs:17`（另 7 处）；`NetTests.cs:12-13`；`ShellTests.cs:84`、`PlanetTests.cs:91` | `Weapons[i].WindupSec = 0f; Weapons[i].HeavyWindupSec = 0f; Weapons[i].BurstMoveFactor = -1f; … ChainDodgeIgnoresCooldown = false; DodgeGlideSec = 0f;`；`r.Weapons[1].Range = 28f; // 这些测试写于步枪射程 28 米时，距离按那时的数值摆的`；`// 这些对比写于只有步枪和剑的时候，阈值按那时的武器组合定`、`NetHarness.Units = new[] { UnitRifle, UnitSword }` | 12 处夹具、约 60 个测试不在正式规则上跑。开关名叫“去掉前摇”，实际还关了连发减速、连段闪避、闪避滑行。失去的覆盖：前摇期间被打断后的高度与突进（HeightTests 全部）、带前摇的硬直与终结技时序（StaggerTests）、带前摇的激光与榴弹（WeaponTests）、正式射程 16 米下的全部步枪场景。联网预测对激光、榴弹、锤的蓄力与前摇没有任何测试。`NetHarness.Units` 是静态可变量，由测试构造函数改写，测试类并行时互相影响（未观察到失败，属推断） | 把夹具改回正式规则并按 16 米重摆距离；`WithoutWindup` 从 `MatchRuleSet` 删除；联网测试加一组五种武器全开的用例，阈值重新量；`NetHarness` 的静态量改为 `Run` 的参数 |
| M-16 | F | `tests/P0b.Sim.Tests/**` 检索结果 | 出现次数为 0：`Monster`、`Patrol`、`Follow`、`Repair`、`RobotOrderKind.Attack`、`SteerTo`、`PackBits`、`LoadBits`、`InputCatchups`、`InputUnderruns`、`ComboAi`、`BotCommander`、`StressRevive`、`FocusTicks`、`FlipInvert` | 怪物行为、机器人四种指令、寻路、地形位图往返、输入追赶与欠载、连招 AI、死亡复活的状态清理没有测试。这些正是 PvE 要直接依赖的部分 | 搬入前先为怪物索敌与攻击、机器人四种指令、`DistanceField` 绕墙、地形位图往返各补一个测试 |
| M-17 | E | `Rules.cs:133、204`；`ArenaHost.cs:27、30-31、117、162`；`ClientCore.cs:8-28、126`；`MatchInstance.cs:92、107`；`Rules.cs:297-308、311、441、454` | `/// 仅用于压测…不是游戏规则`；`public int Flight; // 测试用飞行等级`；`// 测试开关：没有装备系统之前由客户端指定飞行等级`；`LinkEmulator Up, Down`；`NetMetrics`；`FillWithBots … 用于压测`；`ZonePvpWorstCase / Arena / Raid / ZoneDouble` 只被 `server/P0b.Bench/Program.cs:58-59` 引用 | 压测与测试专用的开关、网络条件模拟器、统计、场景都住在正式类型里。飞行等级由客户端在握手里自报，服务器只做上限截断 | 压测场景移到 `server/P0b.Bench`；`StressReviveSec` 改为压测工程里对规则的包装；网络模拟器从 `Session` 移到传输适配层（`IOutbox` 的一个包装）；飞行等级自报在装备系统接入前保留，但握手里标明是测试字段并由服务器启动参数开关 |
| M-18 | A | `Simulation.cs:474-490、529-542`；`Terrain.cs`（`Shape.Shell / Sphere` 判断 13 处）；`Controllers.cs:102-103`；`Rules.cs:1` | `if (Shape.Shell) { // 壳体上人数少…：直接遍历玩家 … }`；文件头写着“不按模式写分支” | 弯曲场地是靠在平面实现里插分支做出来的，并且分支里只处理玩家。PvE 用平面场地，短期不受影响，但这些分支会随非玩家单位的加入继续增多 | 本轮不动；记录为：弯曲场地要支持非玩家时，把空间查询收到 `ArenaShape` 后面，不再逐函数加分支 |

### 低

| 编号 | 类别 | 位置 | 证据 | 问题 | 最小改法（原位） |
|---|---|---|---|---|---|
| L-01 | E | `NetSocket.cs:136、143`；`P0cApp.cs:962-964` | `public const bool IsWeb = false;`；`if (WebEnv.IsWeb) { string post = … } else { try { … } }` | CS0162 的原因：常量条件使一支在编译期不可达（非网页构建报在 964 行，网页构建报在 else 一支）。`p0a` 包的同类开关用 `static readonly`（`WebBridge.cs:9、21`），所以不报 | 改成 `static readonly bool`，与 `WebBridge` 一致；两个包各有一个网页桥也是重复，合并留待以后 |
| L-02 | E | `Simulation.cs:926、1017`；`Motor.cs:95`；`Controllers.cs:36`；`MatchInstance.cs:8`；`NetSocket.cs:140、147`；`Basics.cs:38`、`Terrain.cs:363` | `bool PastPos(int q, float rewind, out Vec2 p)`、四参数 `MeleeTarget`、六参数 `Blocked` 没有任何调用方；`ISquadPlanner`“预留”无实现无引用；`InstanceKind.Hub / PersistentZone` 无引用；`WebEnv.Download` 无引用；`HighArc`、`SolidAt` 只被测试调用 | 无调用方的重载是“为旧签名保留的兼容层”，预留接口是没有需求的扩展点 | 删除。其余短签名重载（`InsideOwnSafeZone` 三参数、`Ground` 三参数、`Damage` 四参数、`ClientCore.Tick` 五参数、`WriteHello / WriteJoin` 短版本）只被测试或压测工具调用，改调用方后一并删除 |
| L-03 | E | `Simulation.cs:2、30、469、1016、1233-1234`；`Rules.cs:40-41、94、171、202-203、248、253`；`ClientCore.cs:126` | `// 它不知道网络`（同文件有输入序号、客户端时间戳、`ViewLag`、延迟补偿）；`ViewLag` 行尾挂着激光束的注释；`/// 最近的敌对实体` 挂在 `Shape` 属性上；`/// 客户端预测命中时调用同一函数`（客户端用的是自己的 `MeleeTargetOnScreen`）；两条 `<summary>` 叠在一个函数上；`重击（横扫）尚未实现`（下两行就是实现）；`初速 18 米/秒，最远约 14 米`（实际 19.72 与 16.5）；`P0b 只用到“禁止投放”`（安全区已在用）；`飞行等级 0..3`（上限是 10） | 注释与代码矛盾或挂错位置 | 逐条改正或删除 |
| L-04 | A | `Simulation.cs:816`；`ArenaHost.cs:360`；`ClientCore.cs:313`；`Simulation.cs:27、772` | `E[i].BeamTarget = -2; // -2：横扫`；`BeamTarget == -2 ? 254 : … < 0 ? 255 : …`；`bt == 255 ? -1 : bt == 254 ? -2 : bt`；`E[i].PendFinisher = staggers;` | 横扫用目标编号的魔法值表示，三处各自编码；`PendFinisher` 存的其实是“这一击是否造成硬直” | 光束状态改成一个小枚举字段，编解码放进 H-02 的唯一读写函数；字段改名 |
| L-05 | A | `Simulation.cs:314`；`Rules.cs:101-102` | `Rules.Zones[z].Contains(pos)`（只看矩形） | 禁投区检查没有传场地形状，圆形区域（`Radius > 0`）永远判不中 | 改调带形状的重载；删只看矩形的重载 |
| L-06 | G | `docs/design/increments/V0.26.9_pve_match.md`“原型 P1k 里的占位”一节对 `ZonePve.cs:13-16、193、218、288` | 文档写“每级提高 35%”“5 米内累计待满 3 秒”；代码是 `const float CivMul = 1f` 与 `away.magnitude < 6f`、`Need = 10–20 秒` | 占位数值在文档和代码里各写一遍，且文档这一节已经过时（同一文档后面的 PVE-10、PVE-12 更正了规则，但前面的数值清单没改） | 文档里的占位数值清单删掉，改为一句“占位数值以核心规则集为准”。规则文档里带规则编号的数（如 `GDD-01-R009` 的 45% 与 37.5%，对应 `Rules.cs:134-135`）是规则本身，代码注释已标编号，保持 |
| L-07 | G | `docs/CODING-STANDARDS.md:5-8` | `D:\Programs\github\trailink\vibe coding代码规范` 等三条本机路径 | 规范的权威正文不在本仓库，本次审查无法读到，只能按任务书里转述的六条执行 | 未验证项，见第 5 节 |
| L-08 | E | `server/P0c.NetBench/NetHarness.cs:161` | `c.WriteJoin(buf, i % 2, (i / 2) % 2)` | 被移出后重新入场时固定用两个阵营、步枪或剑，与同文件 `:140` 首次入场用的 `Units` 与 `rules.Factions.Length` 不一致 | 两处用同一表达式 |

## 3. 搬入 PvE 前必须先处理的项与可随搬入处理的项

**阻塞项（先做，各自带回归测试）**

1. H-01：玩家命中与硬直对非玩家生效，并删掉并行的旧判定路径。
2. H-02：`MotorState` 单一定义与单一读写；复活改用同一份复位。
3. H-03、H-04：一套快照格式，容量够用（实体 U16、兵种 U8、含非玩家、按视野裁剪）。
4. H-05：规则集按名字唯一取得，客户端不再写死 `PublicArena()`。
5. M-07：兵种与武器按名字解析，去掉下标魔法数。否则新增精英、首领、飞行、投射、能源动物、建筑等单位时每加一行都要改 9 处。
6. M-08：事件计数数组不再写死 16。
7. M-11 与 H-07 的前半：非玩家的移动与视线改走带高度的那一套。
8. M-15、M-16：测试回到正式规则；补怪物、机器人指令、寻路、地形往返的测试。没有这些，搬入时无法判断是新代码错了还是原有行为本来就没被验证过。

**可随搬入一起处理**

- H-06（删 `ZonePve.cs`，必须在搬入完成的同一次提交里）、H-07 的高度场与水位、M-01、M-03、M-04、M-05、M-06、M-09、M-10、M-12、M-13、M-14、M-17、L-01 至 L-08。

**需要用户先裁定**

- M-02：三条命中管线是否只保留弹性命中。
- M-18：弯曲场地是否要支持非玩家单位（决定现在是否值得收拢那些分支）。

## 4. PvE 搬入方案核对

| 概念 | 由哪个现有类型承载 | 需要改的现有文件 | 诱人但错误的做法 |
|---|---|---|---|
| 规则集 | `MatchRuleSet` 新增一个工厂方法（与 `ZonePvp()` 并列），一个阵营 4 名玩家，野怪阵营沿用 `WildFaction`，敌对关系沿用默认 | `Rules.cs` | 新建 `PveRules` 类；在模拟里写 `if (Rules.Name == "pve")` |
| 波次刷怪 | 数据放 `MatchRuleSet`（仿 `PodRules` 的写法）；机制复用运兵舱已有的“预先分配、未投放、到点投放”（`PodState`、`PendingDrop`、`UpdatePods`，`Simulation.cs:62-65、109-110、337-363`）。现状：实体总数在构造时固定（`:146-150`），`Rules.Monsters` 开局全部在场（`:196-200`） | `Rules.cs`、`Simulation.cs`（把投放队列从“只给运兵舱”改成通用；怪物池大小即同时在场上限） | 另建 `WaveSpawner` 类自己持有 `List<Mob>`；运行时扩容 `E[]`（会破坏“tick 内不分配”的测试 `SimTests.cs:376`） |
| 精英、首领、飞行与投射怪 | `UnitDef` 加行；行为差异用 `UnitDef` 上的数据字段（是否飞行、是否保持距离）驱动 `UnitBrains`；首领技能与副武器用 `WeaponDef`（已有爆炸半径、硬直）；部位破坏：`Entity` 加部位耐久，`DamageCtx` 带命中部位，新增一个 `IDamageStage`（`Contracts.cs:109`），可断裂与否是 `WeaponDef` 上的标记（仿 `DamageFlags`） | `Rules.cs`、`Simulation.cs`（`UnitBrains`、`Entity`）、`Contracts.cs` | `if (unit == Boss)`、`kind == 3` 这类按编号的分支（`ZonePve.cs:288、322` 的写法）；在伤害管线之外另写首领扣血 |
| 对局结束（击杀首领或超时） | `IWinEvaluator` 新增一个实现并登记到 `WinEvaluators.Create`（`Contracts.cs:166-177`） | `Contracts.cs` | 在 `Step()` 里直接判断首领是否死亡 |
| 堡垒建筑与八象限耐久 | 碰撞与视线归 `Terrain`（文件头已写“格子可被清除，为分区摧毁留位置”，`Set()` 会递增 `Version` 使寻路场失效）；耐久建议让每个象限成为一个实体（`EntityKind` 加一种，护盾即象限耐久，速度为 0、不恢复），这样伤害管线、击毁事件、快照都复用；击毁时清掉该象限外墙的格子 | `Rules.cs`（`EntityKind`、`UnitDef`）、`Simulation.cs`（`UnitBrains`、`Move`、`Regen`、复活对该种类跳过；怪物索敌把它当目标）、`Terrain.cs` | 单独的 `float[8] octHp` 加 `DamageFort()`（`ZonePve.cs:27、155` 的写法），等于第二条伤害路径 |
| 地形（768 米、高度、水、坡） | `Terrain`。把“格子种类决定高度”（`Height()`，`:225-231`）改为每格存高度，另加水位；`Blocked3 / Ground`（`:234-269`）已经按高度工作，玩家侧改动小；坡度与深水的可通行判断加在 `Terrain` 里，`DistanceField.Build`（`:555`）与非玩家 `Move` 调它。格子边长需要成为 `Terrain` 的参数（现为 1 米，`ZoneLandform.Cell` 是 4 米）。生成沿用“服务器与客户端用同一段代码各自生成，不传输”（`LoadSphere` 已是这个做法，`:75`），随机数必须换成核心的 `Rng`。坐标原点统一为核心的角上原点 | `Terrain.cs`、`Simulation.cs`（`Move`、`FindFree`、`SpawnPoint`）、`ArenaHost.cs / ClientCore.cs`（地形消息改为“模板名 + 种子 + 事件造成的差异”）、`ArenaView.cs`（渲染改读核心地形） | 把 `ZoneLandform` 原样搬进核心与 `Terrain` 并列；玩家走新地形、怪物走旧占用网格；用位图传 768² 的高度 |
| 地貌事件 | 仿 `Arena.cs` 的回合时钟：`Simulation` 的一个分部文件按对局时间推进；事件表是 `MatchRuleSet` 里的数据；效果只通过已有入口落地（改 `Terrain` 的水位或格子、对实体走位移或伤害管线、发 `MatchEvent`） | `Rules.cs`、`Arena.cs` 或同级的一个分部文件、`Contracts.cs`（事件类型） | 把 `ZonePve.cs:344-371` 按地貌名的 `if / else if` 链抄进 `Step()` |
| 能源动物 | `UnitDef` 加行；用敌对关系表（`Rules.cs:126`）让它不被攻击；逃跑行为由 `UnitDef` 字段驱动 `UnitBrains`；捕获进度是 `Entity` 上的字段，完成时发事件 | `Rules.cs`、`Simulation.cs`、`Contracts.cs` | 单独的 `List<Animal>` 与单独的更新循环 |
| PvE 机器人（上限 50、持续生产、满 10 台一舱、信标） | `PodRules`（加“按时间生产”的参数）与 `TryDeployPod`；信标就是 `SubmitDeployPod` 的落点，距离检查已有（`Simulation.cs:317-322`） | `Rules.cs`、`Simulation.cs` | 在 PvE 代码里另写生产与落舱 |
| 快照与协议 | H-03、H-04 改完之后的唯一 `WriteSnapshot / ReadSnapshot`；新增内容只有：实体种类、部位状态、对局阶段、地形差异 | `Protocol.cs`、`ArenaHost.cs`、`ClientCore.cs` | 为 PvE 另开一种快照消息 |

**规则文档与代码是否构成两个来源**：冻结规则里的数（例如 `GDD-01-R009` 的 45%、37.5%，`GDD-06-R027/R028` 的 100 台、每舱 10 台、2 次起、5 次封顶、60 秒）在 `Rules.cs:81-85、134-137` 各有一份，代码注释标了规则编号，方向是“文档定规则、代码实现”，可以接受，但没有自动核对，靠人工。占位数值不应出现在文档里（L-06）。只抽查了 GDD-01、GDD-06 与 V0.26.9，其余文档未逐条核对。

## 5. 验证记录

| 命令 | 结果 |
|---|---|
| `dotnet --version` | 8.0.134 |
| `dotnet test tests/P0b.Sim.Tests/P0b.Sim.Tests.csproj --artifacts-path /tmp/ss-artifacts --nologo -v q` | 通过 133，失败 0，跳过 0，用时约 4 秒。构建产物全部写在 `/tmp`，没有写进仓库 |
| `dotnet build tests/P0b.Sim.Tests/P0b.Sim.Tests.csproj --artifacts-path /tmp/ss-artifacts2 --nologo -v q` | 0 警告，0 错误（核心、联网测试台、测试三个工程） |
| 测试前后对仓库做 `find . -type f -printf '%T@ %p\n' \| sort` 并 `diff` | 无差异 |
| `grep` 交叉检索（常量、调用方、`catch`、测试里出现的符号） | 结果已写入各条证据 |

**未验证项**

- H-01、H-02 里“复活后仍带硬直”“剑与激光打不到怪”是读代码得出的推断，没有写测试复现（任务要求不改源文件）。
- H-07 的内存估算按字段大小算出，寻路场在 768 米下的重建耗时没有实测。
- L-01 的 CS0162 没有用 Unity 编译复现，结论来自常量定义与分支结构。
- M-15 里“测试类并行时互相影响”是推断，本次运行没有出现失败。
- `tests/P0a.Core.Tests`（18 个）没有运行；`packages/com.starstaker.p0a` 没有审查。
- `ZoneTestApp.cs`、`WorkshopApp.cs`、`StarSystemApp.cs`、`LeisureApp.cs`、`ZoneLandform.cs`、`P0cApp.cs`、`ArenaView.cs` 只读了检索命中的段落；`server/P0b.Bench`、`server/P1e.BotBattle` 只看了 `catch` 与规则集引用。
- `docs/CODING-STANDARDS.md` 指向的 trailink 规范正文在本机路径 `D:\Programs\github\trailink\…`，本次读不到，审查按任务书转述的六条标准执行。
- `docs/design` 只抽查了 GDD-01、GDD-06、V0.26.9 与含 5.61 的几处；没有逐条比对全部规则文档与代码里的数值。
