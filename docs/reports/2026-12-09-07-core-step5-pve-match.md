# 2026-12-09-07 模拟核心第 5 步：主动 PvE 对局搬进核心

- 依据：`docs/design/increments/V0.26.9_pve_match.md`（PVE-01 至 PVE-43）、GDD-06 CR-002、`V0.26.4_planet_world.md` 的 WLD-74 至 121、第 4 步报告（`-06`）。
- 范围：`packages/com.starstaker.sim/Runtime`（含 `Net/`）、`tests/P0b.Sim.Tests`（只新增一个文件）、`server/` 的工具、Unity 侧 `P0cApp.cs`、`ArenaView.cs`、`Editor/P0cTools.cs`。
- 没有执行 git 提交。`backups/` 没有动。`ZonePve.cs` 与其余原型文件没有动。`ClientCore` 入场时的校正没有动（PVE-43 留给后续）。
- 中途因用量上限停过一次，之后按“节省”的要求收尾：结果表每格只跑了 1 个种子。

## 1. 结论

一局完整的 PvE 对局现在在核心里跑：规则集 `pve-zone` 加上文明等级（1 到 5）即开局。十项内容全部做了，四道门里三道通过，一道部分通过。

| 门 | 结果 |
|---|---|
| 1 测试 | 通过。271 项全过（原有 235 项一个文件未改，新增 36 项）。反向核对：去掉 9 条新规则，14 项新测试失败 |
| 2 八角笼机器人对战 | 通过。与基线逐字相同 |
| 3 联网测试台 | **部分通过。** 八角笼六档与第 4 步相同（T0 至 T4 为 0，T5 为 0.013）。`pve-zone` 整局 4 个客户端：峡谷 T0 至 T4 为 0；平原、沙漠、群岛在个别档位有 1 至 3 次校正（见第 6.3 节） |
| 4 无头整局 | 完成。25 局（5 地貌 × 5 等级 × 1 种子）：胜 1、时间到 8、负 16。占位数值下守方明显偏弱（第 7 节） |

需要先知道的四件事：

1. **门 3 没有完全过。** 原因已做对照试验确认：象限被毁时服务器立刻清掉墙格，客户端要等可靠通道的消息到了才清，这段时间里正贴着那面墙走的玩家会被校正一次（10 至 52 厘米）。在现有约束下修不了，见第 10 节第 1 条。
2. **占位数值下大多数对局是输。** 我没有调数值，只列了建议调哪些字段（第 7 节）。
3. **Unity 三个文件没有经过 Unity 编译。** 放进不带 Unity 的工程里编译，126 个错误全部是“找不到 Unity 的类型”，没有语法错误；方法体里对 Unity 类型的用法没有被检查到。逐条清单在第 8 节。
4. **`Terrain.Los`（三维视线）修了一处原有的缺陷**：终点正好落在格子角上时，查询会越过终点继续往后查，结果误判为被挡。首领的部位球心常落在整数坐标上，所以暴露出来。八角笼基线不受影响（已重跑）。

## 2. 对局流程

1. 服务器以 `--arena pve-zone --landform <地貌> --civ <1..5>` 启动。地形生成后，在出生点放一座堡垒。
2. 第一名玩家入场时对局时钟开始走。之后随时可以再进，最多 4 人，同一阵营。
3. 刷怪：每秒 1.5 只起，每分钟每秒多 1.2 只，小怪同时在场最多 320 只。
4. 第 3、6、9 分钟各来一次精英（5 级文明每次 3 只）。第 12 分钟首领登场，不再来精英。
5. 车间每 2 秒造一台机器人，每满 10 台向信标发一舱，3 秒后落地；在场最多 50 台，被打掉的由车间补上。
6. 地貌的招牌事件按对局时间发生；能源动物第 45 秒起每 60 至 120 秒出现一只。
7. 三种结局：
   - 首领被击杀（不论怎么死的）：立即结束，守方胜。
   - 八个象限全部被毁：立即结束，负。
   - 第 15 分钟首领还活着：首领撤退，还在的每个象限随机损失满耐久的 10% 至 50%，没有胜者。
8. 结束后土著与能源动物退场，时钟停。要再打一局需重启服务器。

## 3. 各系统做了什么

| 系统 | 做法 | 位置 |
|---|---|---|
| 规则数据 | 全部数值在 `PveRules`（节奏、文明行为表、地貌安排表、堡垒、能源动物、事件）；文明等级是 `MatchParams.CivLevel`，0 为不开对局 | `PveRules.cs`、`Rules.cs` |
| 对局逻辑 | `Simulation` 的另一半：节奏、刷怪、结局、土著拆墙、信标、事件、能源动物 | `Pve.cs` |
| 堡垒 | 一圈方形围墙写进占用网格，新增三种格子（两层都在、只剩下层、只剩上层）；移动、视线、弹道、寻路走原有代码。每个象限是一个实体（新种类 `Structure`，单位 `fortress-octant`，2000 耐久），伤害走同一条管线 | `Fortress.cs`、`Terrain.cs` |
| 八象限 | 东西 × 南北 × 上下两层，原点是围墙中心。象限被毁时它的墙格清空，不挡路、不挡弹道、不再吸收伤害。只剩上层的墙可以从下面走过 | 同上 |
| 土著 | 五种单位：小怪、飞行、投射、精英、首领。有可打的单位（20 米内看得见）先打单位，否则去拆墙：近战拆最下面还在的一层，投射与飞行从远处打上层 | `Rules.cs`、`Pve.cs` 的 `NativeAdvance` |
| 文明等级 | 1：近战加飞行，零散，直奔中心。2：加投射角色。3：25 秒一个窗口，集中从同一条边的同一段进来。4：全去最薄弱象限那一角。5：精英三只一队，飞行怪物也去同一角。各级的单位表、武器表逐字段相同 | `CivBehaviour` 表 |
| 地形限制 | 地面怪物的出生点必须走得到堡垒（朝堡垒的寻路场常备一张）；飞行的不受限。群岛平时只有飞行怪物，退潮连通的 3 分钟才有地面的；遗迹破顶前只有地面的 | `GroundEntry`、`LandMatchRules` |
| 机器人 | 沿用原有的机器人、运兵舱、落地代码；`PodRules` 加“持续生产”一档。信标只能放在堡垒 60 米内或己方机器人 20 米内，失效后回到堡垒旁；没下集合点时在落点待命 | `Simulation.ProducePods`、`PlaceBeacon` |
| 能源动物 | 中立阵营。玩家进到 25 米就背着他跑；有玩家在 6 米内则进度加一，否则按两倍掉。低级 10 至 15 秒、高级 15 至 20 秒抓到；120 秒没人抓就离开 | `AnimalBrain` |
| 地貌事件 | 见下表 | `StepZoneEvent` |
| 机器人玩家 | `BotIndividual` 加两样：可选的绕路（`BotDifficulty.Pathfind`，八角笼不开），打带部位的目标时自己取俯仰瞄部位。新增 `FortCommander`：把机器人调到离堡垒最近的敌人处 | `Controllers.cs` |

地貌事件：

| 地貌 | 事件 | 对玩家、怪物、机器人的作用 |
|---|---|---|
| 平原 | 飓风，每 3 分钟一次，半径 18 米，路线随机 | 离任何墙超过 6 米的被吹到最近的边界，无伤害；首领吹不动；罩住堡垒时每个象限每秒掉 20 |
| 沙漠 | 沙虫，45 秒一轮：10 秒预兆，6 秒穿过一段 140 米的流沙带 | 虫身经过处站在流沙上的全部被吃掉，首领也是；飞着的、跳在半空的没事。流沙本身没有伤害（PVE-42） |
| 峡谷 | 第 10 分钟暴雨 | 所有单位被冲到最近那条峡谷的出口；水位 10 秒涨 1.2 米，第 660 秒起退，第 680 秒恢复 |
| 群岛 | 潮汐（沿用第 4 步的潮位函数） | 退潮时沙脊露出，地面单位走得过来；深水只挡路，不淹人（PVE-39） |
| 遗迹 | 第 10 分钟破顶 | 破口 12 米内的单位各挨 80 点落石；之后飞行怪物从破口涌入；限高不变 |

- 挪动玩家的做法：玩家被卷走、冲走后有 2 秒不在场上，然后出现在目的地，护盾原样、不计死亡。这样客户端不必预测一次自己没做的移动。机器人、怪物立刻到位。
- 水位按 0.25 米一级变化。暴雨一共变 10 次，潮汐 851 秒里变 40 至 60 次。

## 4. 部位破坏的架构与数据格式

原则：部位写在单位定义上；伤害只走 `Simulation.Damage` 一条路径。

| 内容 | 定义 |
|---|---|
| `UnitDef.Parts`（`PartDef[]`，可为空） | 名称；体积是一个球，球心在单位自己的坐标系里（`Forward` 沿朝向、`Side` 向左、`Up` 离脚底）加 `Radius`；`BreakFraction`；`SeverFraction`（0 为永不断裂）；破坏与断裂各自的效果与数值；各自掉落的材料 |
| `WeaponDef.Severs` | 这把武器的伤害能否计入断裂。单手剑、步枪、激光为真；锤子、榴弹炮为假；机器人与土著的武器为假 |
| `PartState`（每个带部位的实体一份） | 累计破坏伤害、累计断裂伤害、阶段（完好、已破坏、已断裂） |
| `PartEffect` | 无、硬直、露出弱点、出手伤害倍率、移速倍率、出手距离倍率 |

规则：

1. 有部位的单位，命中判定按部位的球来；没有的按身体。瞄准线、近战、弹道三种判定各包了一层（`HitGeometry.AimUnit`、`MeleeUnit`、`SegmentUnit`），服务器与客户端预测共用。
2. 爆炸、横扫、机器人与怪物的近战按“离攻击点最近、球面不超过 0.5 米”记到部位；都更远则只扣总血量。
3. 俯仰交给服务器时（俯视视角），瞄准线上的几个部位里先取还有进度的。
4. 同一笔伤害扣总血量，同时记到部位上。完好时任何武器都累计破坏；已破坏且可断裂时，只有 `Severs` 的武器累计断裂。破坏那一下多出来的不带进断裂。
5. 露出弱点的倍率是伤害管线里新增的一个阶段（`WeakPointStage`）。
6. 跨过门槛时发 `PartBroken` 或 `PartSevered`，有材料则再发 `MaterialDrop`。
7. 锁定的弹道追的是出手时瞄中的那个部位的球心。

首领（`native-chief`，约 9 米高）的部位表：

| 部位 | 破坏 | 断裂 | 破坏后的变化 | 材料 |
|---|---|---|---|---|
| 头 | 6% | 不会 | 当场硬直 3 秒 | native-crest |
| 胸壳 | 6% | 不会 | 此后打胸伤害 1.5 倍 | native-shell |
| 左手、右手 | 6% | 不会（PVE-26） | 每只：出手伤害乘 0.8 | native-claw |
| 左脚、右脚 | 6% | 不会（PVE-26） | 每只：移速乘 0.8 | native-greave |
| 尾巴 | 6% | 再 9% | 破坏只掉鳞；断裂后出手距离乘 0.7 | native-tail-scale、native-tail |

肉鸽技能与副武器是定义里两个有名字的空位（`RoguelikeSkill`、`SecondaryWeapon`），没有行为（PVE-15）。

## 5. 协议 18 → 19

| 消息 | 变化 |
|---|---|
| `SWelcome` | 规则集身份末尾多 u8 文明等级 |
| `SLandform` | 末尾多 u8 还在的象限；象限被毁时重发 |
| `CBeacon`（新，类型 7） | f32 X、f32 Z：把信标放到那里 |
| `SSnapshot` | 只有开了 PvE 对局的规则集：事件段后面多一个对局状态段。每 6 次快照带一次内容（每秒 5 次），其余只有 1 个字节 |
| 事件 | 新增 11 种：`PartBroken`、`PartSevered`、`MaterialDrop`、`PvePhase`、`OctantDestroyed`、`AnimalAppeared`、`AnimalCaptured`、`AnimalLeft`、`ZoneEvent`、`Displaced`、`BeaconPlaced` |

- 对局状态段的内容：阶段、剩余 tick、在场小怪、击杀数、精英数、捕获数、机器人数与待发数、八个象限的耐久、信标、事件标志与位置、首领实体与血量、各部位的阶段与进度、各能源动物的进度。一共 40 至 60 字节。
- 快照的实体段仍是三段（玩家、机器人、怪物）。象限不在实体段里。
- 八角笼的快照一个字节都没变；玩家运动状态仍是 81 字节。

## 6. 验证记录

环境同第 4 步。命令都用 `dotnet <dll>`，结果文件写到 `/tmp`。

### 6.1 门 1

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release
Passed!  - Failed:     0, Passed:   271, Skipped:     0, Total:   271, Duration: 33 s - P0b.Sim.Tests.dll (net8.0)
```

- 原有 16 个测试文件的校验和与开工前相同。`NetHarness.cs`（工具，测试工程链接它）有改动：模拟玩家的索敌改用规则集的敌对关系，PvE 里绕着信标游走，结果里多了对局结局。
- 新增 36 项，都在 `PveMatchTests.cs`，没有用 `WithoutWindup()`。

| 要求 | 测试 |
|---|---|
| 占位数值在规则集里 | `PlaceholderNumbersAreTheOnesTheOwnerHasSeenAndAllLiveInTheRuleSet` |
| 刷怪递增、精英与首领的时刻 | `SpawningRampsUp...` |
| 击杀首领即胜 | `KillingTheBossEndsTheMatchAtOnceAsAWin`、`SandwormEatsTheChiefToo` |
| 时间到 | `AtTimeUpTheBossRetreats...` |
| 堡垒全毁即负 | `TheMatchIsLostWhenTheNativesDestroyEveryOctant` |
| 象限之和、20 只 20 秒、被毁后不挡 | `FortressDurabilityIsTheSumOfEightOctantPools`、`TwentyGruntsBreakOneOctantInAboutTwentySeconds`、`ADestroyedOctantNoLongerBlocks...`、`NativeShotsThatHitTheWall...` |
| 文明等级 | `CivilisationLevelChangesBehaviourButNoNumber`、`LevelOneHasOnlyMelee...`、`LevelThreeAttacksInSquads...`、`LevelFourGoesForTheWeakestOctant...`、`LevelFiveSendsElitesInThrees` |
| 机器人与信标 | `TheWorkshopSendsPodsOfTen...`、`TheBeaconMustBeNextToTheFortressOrToOwnRobots` |
| 能源动物 | `AnEnergyAnimalIsCapturedByStayingCloseForTenToTwentySeconds`、`AnEnergyAnimalRunsAway...` |
| 五种事件 | `HurricaneBlows...`、`SandwormEats...`、`CanyonFloodWashes...`、`TideOpensLandBridges...`、`RoofBreakDropsDebris...`、`ArchipelagoHasOnlyFlyers...` |
| 部位 | `PartDamageIsCountedApart...`、`SwordRifleAndLaserSever...`、`HandsAndFeetAreArmourOnly...`、`BrokenAndSeveredPartsChangeTheChief`、`HitGeometryDecidesWhichPartIsStruck...`、`TheChiefIsStaggeredAndLagCompensated...` |
| 联网 | `FourPlayersJoinAtDifferentTimes...`、`ClientsSeeTheBossItsPartsAndTheResult`、`ClientPredictionNeedsNoCorrectionInAPveMatch` |
| 确定性 | `AFullMatchWithBotPlayersIsDeterministicAndReachesAResult`（整局 900 秒跑两遍，逐 tick 的状态摘要相同）、`TheOctagonIsUntouchedByThePveMatch` |

说明两处测试写得弱的地方：潮汐“对三种单位”的验证是用同一个通行函数分别带三种半径查的，没有让三个单位真的走过去；断尾后“出手距离乘 0.7”只断言了部位阶段，没有断言距离。

**反向核对**：临时改掉 9 处（断裂不看武器、机器人上限、击杀首领不结束、象限被毁不清墙、飓风不看躲避、能源动物进度不掉、不找最薄弱象限、水位不分级、时间到不损伤外墙），14 项新测试失败，原有 235 项仍通过；恢复后 271 项全过。

### 6.2 门 2

```
$ dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp/p5/bb | grep -v '^saved' \
    | diff ../../docs/reports/baseline/2026-12-09-botbattle-after-body-height.txt -
（无输出）
```

改完命中路径后、修完 `Los` 后各跑一遍，都相同。

### 6.3 门 3

**八角笼**（8 个客户端，每档 600 秒）：T0 至 T4 校正 0；T5 每分钟 0.013，8 厘米；T5 出手 2768、争议 33.396%。与第 4 步逐格相同。下行带宽这次没有逐格核对。

**pve-zone 整局**（`P0c.NetBench --zone <地貌> --civ <n> --clients 4 --seconds 910 --roam 40`）。每档是 60.7 个“客户端·分钟”，所以 0.016 就是 1 次。

| 地貌、等级 | T0 | T1 | T2 | T3 | T4 | T5 | 下行/上行 kbps |
|---|---|---|---|---|---|---|---|
| 峡谷，1 | 0 | 0 | 0 | 0 | 0 | 1 次，40 厘米 | 99 至 130 / 6 |
| 平原，2 | 0 | 0 | 0 | 0 | **3 次，最大 52 厘米** | 1 次，40 厘米 | 110 至 126 / 6 |
| 沙漠，3 | 0 | **1 次，18 厘米** | 0 | **1 次，20 厘米** | **1 次，20 厘米** | 1 次，40 厘米 | 134 至 158 / 6 |
| 群岛，1 | 0 | 0 | **1 次，24 厘米** | **2 次，10 厘米** | 0 | 1 次，40 厘米 | 127 至 158 / 6 |

- T5 的那 1 次是第 4 步已知的入场问题。
- 这些对局都在 205 至 685 秒时以“负”结束（模拟玩家不会绕路、没有人指挥机器人），所以每局都经历了 8 次象限被毁。
- **原因的对照试验**：临时让象限被毁时不清墙格，沙漠与平原重跑，T0 至 T4 全部为 0。所以校正来自“墙在服务器上先消失”。试验后已恢复。

## 7. 对局结果表（门 4）

`P1k.PveMatch --seeds 1`：4 个机器人玩家（武器轮换，会绕路，绕堡垒巡逻）加一个调动机器人的指挥；地图种子 1，对局种子 1。每格 1 局，偶然性大，只能看趋势。

| 地貌 | 等级 | 结局 | 秒 | 击杀 | 精英击杀/出场 | 象限损失 | 堡垒剩余 % | 首领剩余 % | 部位破坏/断裂 | 玩家死亡 | 机器人损失 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 平原 | 1 | 负 | 322 | 601 | 0/1 | 8 | 0 | 未登场 | 0/0 | 4 | 15 |
| 平原 | 2 | 负 | 774 | 2062 | 3/3 | 8 | 0 | 100 | 0/0 | 30 | 47 |
| 平原 | 3 | 负 | 746 | 2147 | 3/3 | 8 | 0 | 100 | 0/0 | 21 | 57 |
| 平原 | 4 | 负 | 473 | 995 | 2/2 | 8 | 0 | 未登场 | 0/0 | 16 | 86 |
| 平原 | 5 | **胜** | 827 | 2322 | 9/9 | 5 | 20 | 0 | 2/0 | 38 | 95 |
| 沙漠 | 1 | 负 | 329 | 615 | 1/1 | 8 | 0 | 未登场 | 0/0 | 13 | 20 |
| 沙漠 | 2 | 时间到 | 900 | 2477 | 3/3 | 3 | 37 | 91 | 0/0 | 26 | 66 |
| 沙漠 | 3 | 负 | 592 | 1544 | 2/3 | 8 | 0 | 未登场 | 0/0 | 28 | 52 |
| 沙漠 | 4 | 负 | 489 | 1224 | 2/2 | 8 | 0 | 未登场 | 0/0 | 7 | 51 |
| 沙漠 | 5 | 负 | 270 | 323 | 0/3 | 8 | 0 | 未登场 | 0/0 | 1 | 36 |
| 峡谷 | 1 | 负 | 245 | 154 | 0/1 | 8 | 0 | 未登场 | 0/0 | 6 | 7 |
| 峡谷 | 2 | 负 | 447 | 552 | 0/2 | 8 | 0 | 未登场 | 0/0 | 2 | 9 |
| 峡谷 | 3 | 负 | 544 | 748 | 2/3 | 8 | 0 | 未登场 | 0/0 | 7 | 23 |
| 峡谷 | 4 | 负 | 729 | 1163 | 3/3 | 8 | 0 | 100 | 0/0 | 3 | 60 |
| 峡谷 | 5 | 负 | 507 | 547 | 6/6 | 8 | 0 | 未登场 | 0/0 | 7 | 32 |
| 群岛 | 1 | 时间到 | 900 | 1479 | 3/3 | 5 | 19 | 100 | 0/0 | 14 | 54 |
| 群岛 | 2 | 时间到 | 900 | 1526 | 3/3 | 4 | 19 | 100 | 0/0 | 11 | 56 |
| 群岛 | 3 | 时间到 | 900 | 2353 | 2/3 | 7 | 8 | 100 | 0/0 | 14 | 50 |
| 群岛 | 4 | 负 | 469 | 1057 | 2/2 | 8 | 0 | 未登场 | 0/0 | 11 | 48 |
| 群岛 | 5 | 负 | 574 | 1654 | 6/9 | 8 | 0 | 未登场 | 0/0 | 5 | 59 |
| 遗迹 | 1 | 时间到 | 900 | 2956 | 2/3 | 7 | 3 | 100 | 0/0 | 16 | 18 |
| 遗迹 | 2 | 时间到 | 900 | 2896 | 2/3 | 6 | 9 | 100 | 0/0 | 23 | 40 |
| 遗迹 | 3 | 负 | 683 | 1783 | 1/3 | 8 | 0 | 未登场 | 0/0 | 19 | 22 |
| 遗迹 | 4 | 时间到 | 900 | 2811 | 1/3 | 3 | 37 | 100 | 0/0 | 28 | 50 |
| 遗迹 | 5 | 时间到 | 900 | 2897 | 4/9 | 4 | 34 | 100 | 0/0 | 41 | 46 |

25 局里没有一只能源动物被抓到（机器人玩家不追它）。

看得出的问题与建议调的字段（都没有改）：

1. **守不住。** 峡谷五局全负，平原、沙漠各四负。怪物从四面来，机器人集中在一处；320 只的上限在 3 至 5 分钟就到。可调：`Units[fortress-octant].MaxShield`（2000）、`Pve.SpawnRampPerMin`（1.2）、`Pve.MaxMonsters`（320）、`Pods.ProduceEverySec`（2）、`Pods.TotalUnits`（50，这是冻结规则 R001.2，动它要裁定）。
2. **峡谷最难。** 击杀数只有别处的四分之一到一半，机器人损失也少，说明机器人没接上敌。没有查原因；怀疑堡垒在崖顶、怪物从谷底经缓坡上来，机器人的站位与进攻方向错开。需要在画面上看一局。
3. **首领几乎没人打。** 它每秒走 3 米，从边界到堡垒要两分钟左右，最后 3 分钟里只剩约 1 分钟交战；八局“时间到”里七局首领满血。唯一赢的一局首领是被机器人围死的，只破了两只脚。可调：`Units[native-chief].Speed`（3）、`Pve.BossLastSec`（180）、`Pve.LandingDist`，或让首领出现在离堡垒更近的地方。
4. **部位断裂在自动对局里看不到。** 断裂要玩家用剑、步枪、激光持续打同一个部位；机器人的伤害不计入断裂。等有人试玩再看 6% 与 9% 是否合适。
5. **4、5 级明显比 1 至 3 级难**（集中打一角，约 5 至 8 分钟破城）。这是行为差异的预期方向，幅度是否合适待定。
6. **群岛平时只有飞行怪物**，打的都是上层象限；玩家里只有远程武器够得着 10 米高的飞行怪物。

## 8. 性能与带宽

同一批 25 局里量的（4 条经真实握手的连接；机器是 2 核虚拟机，测量时另有联网测试在跑，最大值受干扰）。

| 项 | 数值 |
|---|---|
| 在场单位峰值 | 382 至 390 |
| 每 tick 毫秒，平均 | 0.27 至 0.95 |
| P99 | 1.0 至 9.0 |
| 最大 | 10 至 49（25 局里 4 局超过 33.3 毫秒的预算：平原 4 级 35.1、群岛 4 级 37.6、遗迹 1 级 39.3、遗迹 2 级 48.8） |
| 每名玩家下行 kbps，全局平均 | 105 至 212 |
| 最忙的 10 秒 | 138 至 359 |
| 上行 | 6 |

- 最大值的尖峰对应“地形变了”的那个 tick：寻路格重算（第 4 步量过 11 至 22 毫秒）加朝堡垒的寻路场重算。象限被毁、水位变一级都会触发。没有单独拆开量。
- 带宽来自原有的快照规则：30 米内的单位每秒 15 次、每行 13 字节。几百只怪物围着堡垒时，守在墙边的玩家就是这个数。对局状态段本身约 2 kbps。

## 9. 所有占位数字

出处“原型”指 `ZonePve.cs`、`ZoneTestApp.cs` 里负责人看过的数；“自定”是这一步为了能跑起来定的。

**节奏与刷怪（`Pve.*`）**

| 字段 = 取值 | 出处 |
|---|---|
| `MatchSec` 900、`EliteEverySec` 180、`BossLastSec` 180 | PVE-01、原型 |
| `SpawnBasePerSec` 1.5、`SpawnRampPerMin` 1.2、`MaxMonsters` 320 | 原型 |
| `ShooterShare` 0.25；`Lands[*].FlyerShare` 0.25 | 原型 |
| `SquadWindowSec` 25、`SquadCentreFrac` 0.7、`SquadSpreadFrac` 0.125 | 原型 |
| `SpawnEdgeInset` 2、`SpawnTries` 10、`SlotReuseSec` 2、`LandingDist` 120、`LandingSpread` 4 | 自定 |
| `RetreatDamageMinFrac` 0.1、`RetreatDamageMaxFrac` 0.5 | 自定（原型是随机拆掉五分之一的墙块） |
| `SiegeReach` 0.8、`SiegeApproach` 30、`PartHitSlack` 0.5、`StateEverySnapshots` 6 | 自定 |
| `Civ[1..5]` 行为表 | V0.26.9 的提案表 |
| `Lands[群岛]` 地面怪物的时间窗 600 至 780 | 取自潮汐数值，不另写 |
| `Lands[遗迹].FlyersFromSec` 600（也是破顶时刻） | 原型 |

**堡垒（`Pve.Fort.*`）**：`HalfSize` 24、`WallThickness` 2、`WallHeight` 6、`GateHalfWidth` 3、`FlattenMargin` 8、`FlattenBlend` 16、`WeakPointOutside` 4，全部自定（核心里没有玩家建造的堡垒，这是一座代用的）。

**单位**

| 单位 | 护盾 | 移速 | 半径 | 武器 | 出处 |
|---|---|---|---|---|---|
| native-grunt | 60 | 4.5 | 0.6 | native-claw：5 点/1 秒，1.8 米 | 原型 |
| native-flyer | 40 | 6 | 0.6 | native-dart：4 点/1 秒，12 米，弹速 30；悬停 10 米 | 原型；射程自定 |
| native-shooter | 45 | 4.5 | 0.6 | native-sling：10 点/2 秒，14 米，弹速 30 | 原型 |
| native-elite | 1500 | 4 | 1.3 | elite-maul：25 点/1 秒，2.6 米 | 原型 |
| native-chief | 15000 | 3 | 3.2 | boss-fist：60 点/1 秒，5 米；吹不动 | 原型 |
| energy-animal / -high | 100 | 5 / 9 | 0.6 / 0.7 | 无 | 原型 |
| fortress-octant | 2000 | — | — | 无；不恢复 | PVE-08、原型 |

土著的视野 25、索敌 20（首领视野 40、精英 30）沿用原有怪物的取值。

**部位**：`PartBreakFraction` 0.06、`PartSeverFraction` 0.09（PVE-20）；七个部位的球心与半径、七个效果的数值（3 秒、1.5、0.8、0.8、0.7）、六种材料的名字，全部自定。

**机器人（`Pods.*`）**：`TotalUnits` 50、`PodSize` 10、`DropDelaySec` 3（GDD-06）；`ProduceEverySec` 2（原型）；`BeaconFortDist` 60、`BeaconRobotDist` 20（原型）；`DefaultBeaconOutside` 12（自定）。机器人本身的数值没有动。

**能源动物（`Pve.Animals.*`）**：`FirstSec` 45、`EveryMinSec` 60、`EveryMaxSec` 120、`HighShare` 1/3、`SpawnDistMin` 40、`SpawnDistMax` 80、`FleeRange` 25、`FollowRange` 6、`LowNeedMinSec` 10、`LowNeedMaxSec` 15、`HighNeedMinSec` 15、`HighNeedMaxSec` 20、`LoseMul` 2、`LifeSec` 120（原型与 PVE-12）；`MaxAlive` 4、`EdgeMargin` 5（自定）。

**事件（`Pve.*`）**

| 字段 = 取值 | 出处 |
|---|---|
| `HurricaneEverySec` 180、`HurricaneRadius` 18、`HurricaneSpeed` 20、`HurricanePathFrac` 1.3、`HurricaneTurnRad` 0.8、`HurricaneEdgeInset` 3、`ShelterDist` 6 | 原型、PVE-09 |
| `HurricaneFortDps` 20、`HurricaneEdgeSpread` 8 | 自定 |
| `WormCycleSec` 45、`WormWarnSec` 10、`WormPassSec` 6、`WormStretch` 70、`WormBody` 48、`WormHead` 6、`WormAirClear` 0.5 | 原型 |
| `WormDamage` 100000 | 自定（“一口吃掉”） |
| `FloodAtSec` 600、`FloodRiseSec` 10、`FloodHoldUntilSec` 660、`FloodFallUntilSec` 680、`FloodRise` 1.2、`FloodMouthInset` 12、`FloodMouthSpread` 25、`FloodBankOffset` 8、`FloodBankSpread` 6 | 原型 |
| `RoofDebrisRadius` 12、`RoofDebrisDamage` 80 | 自定 |
| `DisplaceSec` 2、`WaterStep` 0.25 | 自定 |

**机器人玩家**：`BotDifficulty.Pathfind`（开关）；`FortCommander` 的 `ThinkSec` 2、`GuardRange` 80、`StandOff` 6；`ArenaHost.SparringPatrolOutside` 12。自定。

还留在代码里的数：`OctantHit` 每半米取一点；`Simulation.SegmentPadMin` 1.2（原有的数，改成了有名字的下限）；对局状态段的量化位宽；客户端占位画法的颜色与尺寸。

## 10. Unity 客户端逐条改动与启动方法

行号是改完之后的。**都没有经过 Unity 编译。**

### `P0cApp.cs`

| 行 | 改动 |
|---|---|
| 352 | 新增：PvE 对局里按 B，把信标放到自己脚下（发 `CBeacon`） |
| 423、432 | 清警告：删掉没有用到的 `pickedEnemy`（声明与赋值各一处），行为不变 |
| 427 | 鼠标指向的瞄准对象由“不同阵营”改为“敌对阵营”（`Rules.IsHostile`）：能源动物是中立的。没有 PvE 的规则集里结果相同 |
| 602 | 新增：画首领时调 `view.DrawParts` |
| 616 | 新增：有对局状态时调 `RenderPve()` |
| 697–712 | `ConsumeEvents` 新增 12 个 `case`：阶段、部位破坏与断裂、材料、象限被毁、能源动物、信标、被吹走、地貌事件，各播报一行文字 |
| 736–853 | 新增四个方法：`PartName`、`ZoneText`、`RenderPve`（堡垒、信标、飓风、沙虫）、`HudPve`（时钟与阶段、计数、八个象限的耐久条、首领血条与部位格、能源动物进度、结局横幅） |
| 912 | 菜单里新增一行说明文字 |
| 921–922 | 清警告：`NetSocket.RtcSupported` 是按平台定的常量，直接写在 `if` 里另一支被报“执行不到”；改为先取到局部变量再判断，行为不变 |
| 960 | `Hud` 里新增：有对局状态时调 `HudPve` |

### `ArenaView.cs`

| 行 | 改动 |
|---|---|
| 518–541 | `DrawUnit`：新增按单位区分的占位形状与颜色（飞行：扁、浅蓝；投射：瘦高、粉；精英：金色 3.2 米；首领：红色 9 米；能源动物：绿与金）。机器人与原有怪物的画法不变。身体方块的第三个尺寸由 `d` 改为变量 `wide`（其余单位 `wide` 等于 `d`） |
| 545–559 | 新增 `DrawParts`：每个部位一个方块，位置用 `HitGeometry.PartCentre`；已破坏为橙色并缩小，已断裂的不画 |
| 563–580 | 新增 `DrawFort`：每个还在的象限画两段墙，颜色按耐久从灰到红 |

用到的 Unity 接口都是这两个文件里已经在用的。

### `Editor/P0cTools.cs`

75–89 行新增：菜单 `StarStaker/P0c/PvE/` 下 5 项“civilisation level 1..5”（存进编辑器偏好）与 5 项“Start or restart local PvE server: <地貌>”，后者以 `--arena pve-zone --landform <地貌> --civ <等级>` 调原有的 `StartServer`。原有三项菜单不变。

### 启动方法

1. Unity 菜单 `StarStaker/P0c/PvE/civilisation level N` 选等级（默认 1）。
2. `StarStaker/P0c/PvE/Start or restart local PvE server: <地貌>`，等命令行窗口出现 `StarStaker arena server`。
3. 按 Play，`side` 选 auto 或 red，JOIN。再开的客户端同样 JOIN，最多 4 人。
4. 或者手动：`dotnet run -c Release --project server/StarStaker.Server -- --arena pve-zone --landform canyon --civ 3 [--terrain-seed 1] [--bots 0..3]`。`--arena pve-zone` 不带 `--civ` 时默认 1；`--civ 0` 只有地形。`/status` 里有阶段、剩余秒数、怪物数、象限损失。

## 11. 与规则不一致、或规则没写明而自行决定之处

1. **堡垒是一座代用的。** 核心里没有玩家建造的堡垒，这一步放的是固定的方形围墙（48 米见方、高 6 米、四门）。PVE-07 的“原点取外包范围中心”照做；“没有零件的象限不存在”用不上（八个都有）。
2. **象限的上下两层**：下层被毁后上层悬空，可以从下面走过。近战怪物在下层没了之后会接着拆上层（否则只有地面怪物的地貌永远拆不完）。
3. **结局“时间到”既不算胜也不算负。**
4. **首领被沙虫吃掉也算击杀**，对局立即结束。原型里是悄悄移除。
5. **破顶的落石**（半径 12 米、80 点）是为了让破顶对三种单位都有作用而加的，规则里没有。
6. **玩家被吹走、冲走时有 2 秒不在场上。** 规则只说“吹到边缘、没有伤害”；原型里暴雨是把玩家一路冲过去。
7. **暴雨把所有单位一次挪到出口**，包括飞行的怪物与玩家；首领也被冲走（飓风吹不动它，暴雨冲得动，与原型一致）。
8. **机器人的武器不能断裂部位，只能破坏。** PVE-18、19 只说了玩家的五种武器。
9. **俯视视角打首领**：服务器替玩家在瞄准线上选还有进度的部位，按部位表的次序。
10. **文明等级 0** 表示不开对局。原有的 28 项地形测试都在这个状态下跑。
11. **群岛的地面怪物从别的岛上来**（边界是海）；精英与首领没有陆路时在离堡垒 120 米、走得到的地方登场。
12. **遗迹里堡垒范围内的残墙被清掉**，否则四个门会被堵住。
13. **服务器的 PvE 对局默认不放机器人玩家**（第 4 步遗留的第 10 条）；`--bots N` 放 N 个队友。
14. **对局时钟从第一名玩家入场开始**，不是从服务器启动开始。
15. **机器人玩家在产区里会绕路**（`ArenaHost` 对生成地形的规则集打开 `Pathfind`）；八角笼不变。
16. **冻结规则**：没有改 `docs/design/current` 里的任何规则。碰到的冻结规则是 GDD-06 的 R001.2、R036、R037、R052 至 R055，都按原文做。R037“每个车间各一个信标”、R038“选中车间点地图设集合点”没有做：核心里没有车间这个东西，现在是每个阵营一个信标，集合点跟着信标。我没有逐条通读六份 GDD。

## 12. 未做与未验证项

1. Unity 侧没有编译、没有运行；画面是什么样没有看过。
2. 门 3 在平原、沙漠、群岛的个别档位有校正（第 6.3 节）。遗迹没有跑联网整局。
3. 结果表每格只有 1 个种子；峡谷全负的原因没有查。
4. 再打一局要重启服务器，没有“重新开局”。
5. 投降（WLD-102）、局后维修、掉落进背包、机器人的修理包与强化、高级能源动物的光环、6 级效果，都没有做。材料掉落只有事件。
6. 机器人的五种指令里，联网客户端只能放信标；移动、攻击、跟随、巡逻没有对应的消息与界面。
7. 多人时部位耐久是否随人数提高、刷怪是否随人数变化：都没有，1 人与 4 人面对同样的对局。
8. 客户端预测自己出手时不知道首领各部位的状态，俯视视角下预测的部位可能与服务器不同；只影响统计，不影响命中。
9. 首领的身体仍是一个半径 3.2 米的圆（挤占用）；它过不了 6 米宽的门，只能拆墙。
10. `Terrain.WalkClear` 与二维 `Los(a, b)` 有与三维 `Los` 同样的“终点在格子角上”的写法，没有改：二维 `Los` 决定八角笼基线；`WalkClear` 误判时只是改走寻路场。
11. 性能的最大值是在机器被占用时量的，没有在空闲机器上重测；没有重跑 `P0b.Bench` 的平地场景对照。
12. 第 4 步的 T5 入场校正没有动（PVE-43）。

## 13. 需要负责人裁定的问题

1. **象限被毁时的校正怎么处理。** 现状：每 60 个客户端·分钟 0 至 3 次，10 至 52 厘米，只发生在墙消失的那一刻正贴着墙走的玩家身上。三个办法：
   - 接受现状。
   - 让墙的变化按每名玩家约定的输入序号生效（与硬直同一个办法）。这要在玩家运动状态里加字段，而现有测试把它在线上的长度钉在 81 字节，需要先允许改那条断言。
   - 象限被毁后墙只是不再吸收伤害，仍然挡路。这与 PVE-07“不再挡”的本意不符。
2. **占位数值下守不住**：先调哪几个数（第 7 节第 1、3 条）。
3. **峡谷为什么全负**：需要在画面上看一局再定是数值还是站位的问题。
4. 第 11 节第 2、3、4、5、6、8 条是否接受。
5. 机器人的指令界面做到什么程度（第 12 节第 6 条）。
6. 带宽：守在堡垒边的玩家 140 至 360 kbps。要不要降低近处单位的更新频率（`SnapshotNearEvery`），或给成群的怪物另设一档。

## 14. 下一步建议

1. 在 Unity 里编译，核对第 10 节；先跑八角笼确认没变，再开一局平原 1 级。
2. 裁定第 13 节第 1 条。
3. 按试玩调第 7 节列的几个数，每调一次用 `P1k.PveMatch` 重出结果表（建议每格 3 个种子）。
4. 第 6 步：删除 `ZonePve.cs`，`ZoneTestApp` 的移动改为读核心。
5. 补两处弱测试（潮汐让单位真的走过沙脊、断尾后的出手距离），补遗迹的联网整局。
6. 地形变化那个 tick 的尖峰：把寻路格改成只重算变了的那一片。
