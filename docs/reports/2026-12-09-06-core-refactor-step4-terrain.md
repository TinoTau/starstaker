# 2026-12-09-06 模拟核心重构第 4 步（地形有了高度、水与坡度；地貌生成搬进核心；产区规则集 pve-zone）

- 依据：`2026-12-09-01-core-code-review.md` 的 H-07、M-11；`2026-12-09-05-core-refactor-step3.md` 第 11 节第 2、3 条；规则 WLD-74 至 WLD-101（`docs/design/increments/V0.26.4_planet_world.md`）；`docs/design/prototype/P1g-LANDFORMS.md`；工作方式 PVE-37。
- 范围：`packages/com.starstaker.sim/Runtime`（含 `Net/`）、`tests/P0b.Sim.Tests`、`server/` 下四个工具，Unity 侧的 `ArenaView.cs`、`P0cApp.cs`、`ZoneLandform.cs`，以及 `ZoneTestApp.cs`、`ZonePve.cs` 各加一行。
- 没有执行 git 提交。`backups/` 没有动过。`NetSocket.cs` 与其余原型文件没有动过。
- 怪物的刷新、潮汐与暴雨的时间表、沙虫不在这一步（第 5 步）。

## 1. 改动摘要

五项全部做完，四道门全部通过。

1. **高度场进了 `Terrain`。** 同一个类里多了顶点高度、双线性查询、水位（可在运行中改）、每格的地表种类（流沙）、高度分带，以及不能拆的天然障碍（石桥用原有的顶棚格，残墙用原有的掩体格）。没有第二个地形类。
2. **地貌生成搬进核心。** 平地、平原、沙漠、峡谷、群岛、遗迹由（地貌、边长、种子）确定性生成，用核心自己的随机数、噪声和正弦，不引用 UnityEngine。形状数值全部是规则集里有名字的参数。`ZoneLandform.cs` 的生成代码已删除，改成向核心要地形的转接层（261 行变 84 行）。
3. **移动与视线都看高度，玩家与非玩家走同一条通行规则。** 陡坡走不上去、走出崖边会坠落、深水过不去、浅水减速、飞行不受坡与水限制但受限高限制；视线、弹道、榴弹落点都看地面高度；峡谷的崖顶与谷底不能互相攻击，这条规则是地形上的数据，只在伤害管线的一处生效。地面单位绕路用共用的寻路场。
4. **规则集 `pve-zone`。** 768 米，一个玩家阵营最多 4 人，地貌与地图种子是 `MatchParams`。握手加地形一共不到 100 字节，客户端用同一段代码生成逐位相同的高度场。
5. **客户端。** `ArenaView` 画高度场、水面、天然障碍；`P0cApp` 的影子与镜头以地面高度为准。服务器 `--arena` 接受规则集名字，另有 `--landform`、`--terrain-seed`、`--monsters`。

协议版本 17 → 18。测试 207 → 235，原有 207 项一行未改、全部通过。八角笼机器人对战与基线逐字相同。联网测试台八角笼六档数字与第 3 步逐格相同。

有三件事需要先知道：

- **带机器人、怪物的平地场景（`zone-4v4` 三个）行为变了。** 原因只有一个：机器人、怪物追击目标时，走不了直线就绕路，以前是顶着墙直走。只有玩家的场地（八角笼、壳中斗、迷你星球、`arena-4v4`、`raid-12v4` 等）逐位不变。证据与数字见第 6.5 节，是否接受见第 10 节第 1 条。
- **Unity 的五个文件没有编译验证**（本机没有 Unity）。逐条清单在第 8 节。
- **T5（400 毫秒、5% 丢包）下每次运行有 1 次 40 厘米的校正，发生在入场后的第 3 条输入。** 它与地形无关，是 `ClientCore` 入场阶段原有的问题，八角笼里同样存在，只是没有被计数到。T0 至 T4 在五种地貌上都是 0。诊断见第 6.3 节。

## 2. 各项做了什么

### 第 1 项：地形里的高度、水、地表、障碍

| 内容 | 位置 |
|---|---|
| 高度场字段：`Cell`、`HN`、`H`（顶点高度，平地为 null）、`Surface`（每格地表种类）、`WaterLevel` | `Terrain.cs` |
| `FieldHeight(x,z)` 双线性查询；`Slope(x,z)` 最陡方向的坡度；`Steep`；`WaterDepth`；`Quicksand` | `Terrain.cs` |
| `SetWaterLevel(level)`：水位变化的唯一入口，`Version` 递增（寻路失效，宿主重发水位）。这一步没有调用方，第 5 步的模拟调它 | `Terrain.cs` |
| `MoveBlocked(从, 到, 半径, 脚底高度)`：玩家与非玩家共用的唯一通行规则 | `Terrain.cs` |
| 高度分带 `BandLowBelow`、`BandHighAbove`、`Band(脚底高度)`、`BandsApart` | `Terrain.cs` |
| `Ground` 以高度场为底；`Blocked3` 只管格子里的东西，空地不再按“高度 0”挡人；`BlocksAt` 含“在地面以下”；三维 `Los` 沿途检查地面 | `Terrain.cs` |
| `ApplyRules(规则集)`：身高、视线高度、坡度上限、深水深度、寻路格边长在这一处设置，模拟与客户端各调一次。原来两处各抄两行的写法删除 | `Terrain.cs`；调用处在 `Simulation` 构造函数、`ClientCore` |
| 天然障碍 `Obstacle[] Obstacles`（给画面用）；碰撞查的是它们盖住的 1 米格子 | `Landform.cs` |

平地（八角笼等）没有高度场：`H` 为 null，`FieldHeight` 恒为 0，水位是 `NoWater`，分带恒为 0。

### 第 2 项：地貌生成

- 新文件 `packages/com.starstaker.sim/Runtime/Landform.cs`：`enum Landform`、`LandformRules`（形状数值）、`Terrain.LoadLandform(地貌, 种子, 形状数值)`（`Terrain` 是 partial，这是同一个类的另一半）。
- 随机数用核心的 `Rng`。噪声是两层值噪声（整数格点哈希加平滑插值）。正弦用抛物线近似（误差约千分之一），曲线只需要波浪形。全程只有加减乘除、取整、平方根，不调用任何平台的 `sin`、`pow`。
- 坐标从 0 到边长，与 `Terrain`、`Simulation` 相同。
- 地图骨架（曲线、岛屿、出生点）先由种子算出，不必生成整张高度场，所以规则集可以用 `Terrain.LandformSpawn` 取出生点。

保留了原型的形状，下面几处与原型不同，都是为了让规则成立：

| 不同之处 | 原因 |
|---|---|
| 同一个种子生成的地图细节与原型不同 | 随机数与噪声换成了核心自己的 |
| 深水段的河床从河心（−2.5）向两岸逐渐变浅（靠岸 −1.5），原型是平的 | 配合“在深水里只能往浅处走”：掉进河里的人回得了岸，过不了河 |
| 缓坡中间 24 米是等宽的坡面，两侧各 8 米过渡回崖壁；原型是一个漏斗形 | 坡度现在按最陡方向算，漏斗形的两侧太陡，可走的只剩约 7 米宽 |
| 石桥顶面与崖顶齐平（原型高出 0.3 米），两端搭在崖顶上 16 米（原型 11 米） | 高出 0.3 米走不上去；搭得短时桥头落在崖边的圆角上 |
| 残墙高 8 米（原型等于限高 5.61 米） | 墙与限高一样高时，贴着天花板飞的人能从墙顶掠过 |
| 流沙按 4 米的格子记（原型按曲线现算） | 任务要求“每格的种类” |
| 没有限高的地貌，飞行上限是 40 米（原型不限） | 核心里飞行一直有上限，见第 10 节第 7 条 |

### 第 3 项：移动、视线、命中

**通行规则**（`Terrain.MoveBlocked`，`PlayerMotor.Blocked` 与 `Simulation.Move`、`TryNudge` 都调它）：

1. 掩体、墙、顶棚：原来的 `Blocked3`。
2. 陡坡：要去的地方地面比脚底高，并且那里的坡度超过 `MaxWalkSlope`（按最陡方向量），挡住。在空中撞上崖壁同样挡住。往下永远不挡。
3. 深水：脚底在水面以下，要去的地方水深超过 `DeepWaterDepth` 而且比脚下更深，挡住。脚底在水面以上（飞行、跳跃）不受限。

坡度按最陡方向量是中途改的。最初按“这一步的高差 ÷ 这一步的距离”量，寻路测试里机器人斜着从崖壁上走了下去：峡谷与网格斜交的地方，沿某个方向的坡度不到上限。改成按梯度大小量之后斜着走也上不去。

**玩家**（`PlayerMotor.Step`）：

- 站在地面高度上。上坡时脚底随地面抬高；下可行走的坡时贴着地面，不算离地。
- 走出崖边照常坠落，按现有的坠落伤害结算。
- 落在陡坡上不结算坠落，起落点也不重置，落差一直累计到踩上可行走的地面为止。所以顺着崖壁一点点蹭下去同样会摔伤。
- 脚底在水面以下超过 `ShallowWaterDepth`：水平速度乘 `ShallowWaterSpeedFactor`。
- 飞行上限仍是规则集的 `Ceiling`。遗迹取八角笼的值（`MatchRuleSet.OctagonCeiling`，WLD-23），其余地貌取 `Land.FlightCeiling`。
- 客户端预测调的是同一个函数。

**机器人与怪物**（`Simulation.Move`、`UnitBrains`）：

- 通行用同一个 `MoveBlocked`，涉水减速用同样的两个数。
- 高度：地面单位站在地面上，落差超过可行走坡度时按重力下落。会飞的（`UnitDef.FlyHeight` 大于 0）悬在地面或水面以上这么高，不超过 `Ceiling`；因为悬着，坡和水都碰不到它，不需要为它另写分支。
- 视线改用三维视线，带双方的实际高度。
- 近战要在纵向够得着（`MeleeVertical`，与玩家的近战同一个数）。以前不看高度，现在有了真实高度，头顶上飞着的目标就不该打得到。
- 隔着高度分带的目标不出手，继续靠近。

**绕路**（`Simulation.SteerTo`、`GetField`，`Terrain` 的寻路格，`DistanceField`）：

- 寻路格边长是规则集的 `NavCellSize`（平地 1 米，就是占用网格；`pve-zone` 2 米，384×384 格）。格子里有墙、或中心与四角有一处在深水里、有一处坡度超过上限的九成，就不能走。陡坡上下都不走，所以寻路不会把单位带下悬崖。
- 能走直线就走直线（`Terrain.WalkClear`，寻路格上的 DDA）。有高度场时“看得见”不等于“走得到”，所以这里不再用视线判断。
- 走不了直线：用朝目的地的寻路场（广度优先）。全对局共用 8 张，每 tick 最多重算一张。终点正好在目的地那一格的直接用；终点离目的地不超过 `NavGoalReuseDist`、算出来不到 `NavRefreshSec` 的也可以用。
- 这一 tick 来不及算，或者目的地走不到：朝目的地直走（原有的行为）。
- 追击目标、跟随指令现在也走 `SteerTo`（以前只有移动与巡逻指令走）。
- `DistanceField` 的构造与 `Build` 的调用方式没有变，现有测试照常使用。

**视线与弹道**：

- 三维 `Los` 在每个格子的入口处查一次地面高度，连线在地面以下即被挡。水不挡视线。
- 只给两个地面坐标的 `Los(a, b)`：有高度场时按两点的地面高度走三维视线；平地上保持原样（见第 9 节第 3 条）。
- 弹道：`BlocksAt` 含“在地面以下”，原来写在模拟与客户端里的 `高度 < 0` 两处删除。榴弹落地的爆点取地面高度。
- 命中几何没有改：所有实体的高度现在都是绝对高度，原有的函数直接成立。

**峡谷规则**（WLD-80、86）：

- 数据：峡谷地形设置两个高度，脚底低于 `BandLowBelow` 的在“谷底”一带，高于 `BandHighAbove` 的在“崖顶”一带，中间（崖壁、缓坡）不属于任何一带。其他地形这两个数在无穷远，所有人都不在任何一带。
- 规则：伤害管线里新增一个阶段 `LevelBandStage`（`Contracts.cs`），出手者与目标一高一低就取消，结果记为“被挡住”。`Simulation.Damage` 是所有伤害的唯一入口，所以近战、激光、弹道、爆炸、机器人与怪物的攻击都经过它。
- 飞行单位不受限：`Simulation.BandOf` 对飞行中的玩家（`Hover`）与会飞的单位返回 0。
- 弹道把出手那一刻的分带带在身上（`Projectile.Band`）。
- 榴弹：飞到另一带地面的上空时当场引爆（`StepProjectiles` 里一个条件）。
- 代码里没有任何 `地貌 == 峡谷` 的判断。

用高度而不是逐格标记的原因：石桥在谷底的上方，站在桥上的人在崖顶的高度。逐格标记会把他算成谷底。

### 第 4 项：规则集与线上格式

- `MatchRuleSet.Create("pve-zone")`；另有压测用的 `pve-zone-400robots`（玩家一方带 400 台机器人，不是玩法）。`Names` 现在 12 个。
- `MatchParams` 新增 `Landform`、`TerrainSeed`。地图种子与对局的随机种子分开：同一个产区每次进入是同一张图（WLD-89）。
- `Create(名字, MatchParams)` 对由地貌生成地形的规则集，按地貌定出生点与飞行上限（`ApplyLandform`）。
- 位置量化没有变（768 米一格 1.2 厘米）。高度量化加了偏移，见第 3 节。
- 空间网格仍是 6 米一格，768 米时 129×129 格。
- 宿主改为比较“上一个 tick 结束时的地形版本”来决定要不要重发地形，原来只看 `Step` 前后。水位在两个 tick 之间被改也会发出去。

### 第 5 项：客户端与服务器

见第 8 节。服务器：

```
StarStaker.Server --arena pve-zone --landform canyon --terrain-seed 3 [--monsters 30]
```

- `--arena` 的四个词（octagon、shell、planet、cylinder）照旧；别的取值当作规则集的名字，不认识的名字报错并列出认识的。以前不认识的词会悄悄变成八角笼。
- `--landform`、`--terrain-seed` 用在没有生成地形的规则集上会报错。开局时席位已满的规则集（联网进不去）也报错。
- `/status` 里的 `terrain`：产区显示“地貌-种子”。以前这一行对没有模板的规则集会抛异常。

## 3. 地形数据结构与协议 18

### 地形里有什么

| 数据 | 形状 | 说明 |
|---|---|---|
| `solid` | N×N 字节，1 米一格 | 原有：0 空地、1 掩体（高 `CoverHeight`）、2 边界、3 顶棚（`RoofBottom` 到 `RoofTop` 的一块板）。768 米时 59 万字节 |
| `H` | (HN+1)² 个 float | 顶点的地面高度。768 米、4 米一格：193×193 = 37,249 个，约 15 万字节 |
| `Surface` | HN² 字节 | 每个高度场格子的地表：0 普通、1 流沙 |
| `WaterLevel` | 1 个 float | 当前水位；`NoWater`（−1000）为没有水 |
| `BandLowBelow`、`BandHighAbove` | 2 个 float | 高度分带 |
| `Obstacles` | 数组 | 天然障碍的长方体，给画面用 |
| 曲线、岛屿、出生点、破顶位置 | 若干 | 地图骨架；第 5 步的事件（暴雨、沙虫、潮汐）要用 |
| 寻路格 | (边长 ÷ NavCell)² 个 bool | 由上面的数据导出，地形版本变了才重算 |

天然障碍怎么落到格子上：石桥是顶棚格（种类 3），这张地形的 `RoofBottom`、`RoofTop` 设为桥的底面与顶面；残墙是掩体格（种类 1），`CoverHeight` 设为墙高。站上去、从下面过、挡视线、挡弹道都走原有的代码。

### 协议 18

| 消息 | 变化 |
|---|---|
| `SWelcome` | 规则集的身份末尾多 u8 地貌、u32 地图种子 |
| `SLandform`（新，类型 10） | u8 地貌、f32 边长、u32 种子、f32 水位，连类型共 14 字节。由地貌生成地形的规则集用它代替 `STerrain`：握手之后发一次，水位变化时再发 |
| 快照里的高度（实体、弹道） | 仍是 u16 厘米，零点移到 10000：能表示 −100 米到 555 米。河床、海底在 0 以下，以前会被贴到 0 |
| 其余 | 没有变 |

- 客户端收到 `SLandform`：核对地貌、边长、种子与握手里的规则集一致（不一致抛 `ProtocolException`）；第一次收到时生成地形，之后只改水位。
- 握手加地形，`pve-zone` 一共不到 100 字节（测试断言）。同样大小的位图是 22 万字节。
- 对 0 以上的高度，新旧编码读回来的值逐位相同，所以八角笼的数字没有变。被迷雾挡住的那一行，高度读回来仍是 0。

## 4. 移入规则集的参数清单与取值

全部是占位，不是规则。

### `MatchRuleSet` 新增

| 字段 | 取值 | 含义 |
|---|---|---|
| `LandformTerrain` | false；`pve-zone` 为 true | 地形来自地貌生成 |
| `Landform`、`TerrainSeed` | `pve-zone` 默认平原、1 | 因局而变（`MatchParams`） |
| `Land` | 见下表 | 地貌形状数值 |
| `MaxWalkSlope` | 1.11 | 走得上去的最大坡度，约 48 度（原型的取值） |
| `ShallowWaterDepth` | 0.15 | 脚底在水面以下超过它算涉水 |
| `ShallowWaterSpeedFactor` | 0.5 | 涉水时的移速倍率 |
| `DeepWaterDepth` | 0.8 | 水深超过它，地面单位过不去 |
| `NavCellSize` | 1；`pve-zone` 为 2 | 寻路格边长（米） |
| `NavSlopeMargin` | 0.9 | 寻路时坡度上限打的折扣 |
| `NavRefreshSec` | 0.5 | 朝移动目标的寻路场最多用多久 |
| `NavGoalReuseDist` | 6 | 目的地离寻路场终点多近可以共用 |
| `OctagonCeiling`（常量） | 5.61 | 原有 `Ceiling` 默认值有了名字，遗迹引用它 |
| `UnitDef.FlyHeight` | 0 | 大于 0 为会飞的单位，悬停高度 |

`pve-zone` 自己的取值：边长 768；一个阵营 4 个席位；随时加入；怪物默认 0；`PlayerBodiesCollide = false`（与八角笼相同，NET-01）；`Ceiling` 遗迹 5.61、其余 40；出生点取地图的出生点。其余全部是默认值，也就是八角笼的手感数值（PVE-32）。

### `LandformRules`（`MatchRuleSet.Land`）

| 分组 | 字段与取值 |
|---|---|
| 通用 | `CellSize` 4；`FlightCeiling` 40 |
| 曲线 | `CurveAmp1Frac` 0.06；`CurveAmp2Frac` 0.03；`CurveWave1Frac` 0.9；`CurveWave2Frac` 0.37；`BandOffsetMinFrac` 0.20；`BandOffsetRangeFrac` 0.10 |
| 河 | `RiverBankSlopeWidth` 2；`RiverFordBed` −0.5；`RiverDeepBed` −2.5；`RiverShoulderBed` −1.5 |
| 平原 | `PlainHillBase` 0.5；`PlainHillHeight` 7；`PlainHillNoiseScale` 0.012；`PlainHillSharpness` 1；`PlainRiverHalfWidth` 7；`PlainRiverBankHeight` 0.4；`PlainRiverBankBlend` 20；`PlainFordWavelength` 110；`PlainFordThreshold` 0.55 |
| 沙漠 | `DesertDuneBase` 0.8；`DesertDuneHeight` 3；`DesertDuneNoiseScale` 0.02；`DesertPlateauHeight` 12；`DesertPlateauNoiseScale` 0.008；`DesertPlateauNoiseOffset` 300；`DesertPlateauThreshold` 0.62；`DesertPlateauEdge` 0.12；`DesertPlateauClearOfBand` 30；`DesertPlateauBandBlend` 20；`QuickHalfWidth` 18；`QuickHeight` 0.3；`QuickEdgeBlend` 12 |
| 峡谷 | `CanyonPlateauHeight` 24；`CanyonFloorHeight` 0.5；`CanyonFloorHalfWidth` 18；`CanyonWallWidth` 8；`CanyonRampWallWidth` 56；`CanyonRampHalfLength` 20；`CanyonRampEdgeBlend` 8；`CanyonRampOffsetFrac` 0.22；`CanyonThreeFromSize` 512；`CanyonOffsetTwoFrac` 0.25；`CanyonOffsetThreeFrac` 0.30；`CanyonRiverHalfWidth` 5；`CanyonFordWavelength` 90；`CanyonFordThreshold` 0.3；`CanyonBridgeOffsetFrac` 0.12；`CanyonBridgeHalfWidth` 4；`CanyonBridgeThickness` 3；`CanyonBridgeOverhang` 16；`CanyonFloorBandFrac` 0.25；`CanyonPlateauBandFrac` 0.75 |
| 群岛 | `SeaBed` −5；`IslandsSmall` 5；`IslandsLarge` 7；`IslandsLargeFromSize` 512；`MainIslandRadiusFrac` 0.16；`IslandRadiusMinFrac` 0.08；`IslandRadiusRangeFrac` 0.06；`IslandPeak` 8；`IslandFalloff` 13；`IslandPlacementTries` 12；`IslandSpreadFrac` 0.78；`RidgeTop` −2；`RidgeDrop` 3；`RidgeHalfWidth` 14；`SeaNoiseScale` 0.05；`SeaNoiseAmp` 0.6 |
| 潮位 | `TideHigh` 2.5；`TideLow` −3.2；`TideTurnSec` 300；`TideLowSec` 600；`TideHoldSec` 180；`TideReturnSec` 60 |
| 遗迹 | `RuinGroundNoiseAmp` 0.3；`RuinGroundNoiseScale` 0.03；`RuinRowSpacing` 48；`RuinRowInset` 24；`RuinWallThickness` 4；`RuinWallHeight` 8；`RuinWallLenMin` 12；`RuinWallLenRange` 20；`RuinGapMin` 8；`RuinGapRange` 8；`RuinSkipChance` 0.25；`RuinEdgeStart` 8；`RuinEdgeEnd` 12；`RuinSpawnClear` 22；`RuinRoofHoleSpreadFrac` 0.5 |

沙漠高地的阈值由原型的 0.55 改为 0.62：值噪声的分布比 Unity 的柏林噪声宽，0.55 时高地太多。现在高于 10 米的面积约 14%。

### 还留在代码里的数

| 数 | 位置 | 性质 |
|---|---|---|
| `StepEps` 0.05、`ClimbEps` 0.001 | `Terrain.cs` | 数值容差，与原有的 `GroundEps` 同类 |
| 正弦近似的 0.775、0.225；噪声两层的权重 2 比 1、偏移 37.5 与 11.25；哈希常数；种子混合的 7919、31 | `Landform.cs` | 算法常数。改了地图就全变，不是用来调的 |
| 寻路格取中心与四角五处；寻路场 8 张、每 tick 最多重算 1 张 | `Terrain.cs`、`Simulation.cs` | 后两个是原有的 |
| 高度量化的零点 10000 厘米 | `Protocol.cs` | 线上格式 |
| 分色的 0.33、0.66 与各地貌的颜色 | `ArenaView.cs` | 占位画法 |
| 压测的四个巡回点、每 40 秒换一个 | `P0b.Bench` | 工具 |

## 5. 占位清单

1. 第 4 节两张表里的全部取值。
2. 在深水里的规则：只能往浅处走，没有溺水、没有送回岸上（第 10 节第 2 条）。
3. 陡坡上累计落差的规则（第 10 节第 3 条）。
4. 高度分带的两个比例（崖高的 25%、75%），以及“中间一带与两边都能互相攻击”。
5. “飞行中”的定义：玩家是 `Hover`（满级并且正在飞），单位是 `FlyHeight` 大于 0。跳跃不算。
6. 没有限高的地貌飞行上限 40 米。
7. 流沙只有数据，没有任何效果。
8. 机器人、怪物没有坠落伤害。
9. `FlyHeight` 这个字段有了，但默认单位表里没有会飞的单位。测试是临时把怪物、机器人设成会飞来验证的。
10. 潮位函数 `LandformRules.TideLevel` 在核心里，目前只有原型的转接层在用，模拟还没有调它。
11. 噪声是值噪声，平原的山丘看得出格点的方向感，不如柏林噪声自然。
12. `ArenaView` 的地形画法：六种颜色、每格一个平面、水位一变整张重建。
13. `pve-zone-400robots` 与压测里的巡回指挥，只是为了量开销。

## 6. 验证记录

环境：.NET SDK 8.0，`dotnet build -c Release --no-incremental`，Intel Xeon 2.10 GHz 虚拟机（2 个逻辑核）。工具输出都写到 `/tmp`，仓库里没有新增结果文件。

### 6.1 门 1：测试

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release
Passed!  - Failed:     0, Passed:   235, Skipped:     0, Total:   235, Duration: 9 s - P0b.Sim.Tests.dll (net8.0)
```

`server/` 下 `StarStaker.Server`、`P0b.Bench`、`P0c.NetBench`、`P1e.BotBattle` 都是 0 警告 0 错误。

原有 207 项：没有改任何一个测试文件。`NetHarness.cs`（联网测试台，测试工程链接它）有改动：模拟玩家的游走范围由写死的 10 米变成实例字段（默认 10，表达式不变）；`Run` 拆出一个接受规则集的重载；结果里多了几个地形统计。

新增 28 项，都在新文件 `LandformTests.cs`，没有用 `WithoutWindup()`：

| 测试 | 验证什么 |
|---|---|
| `EveryLandformIsGeneratedDeterministicallyFromLandformSizeAndSeed` | 六种地貌各生成两次，逐位相同；换种子得到另一张图；出生点不在墙里、深水里 |
| `HeightQueryIsBilinearBetweenTheVertices` | 顶点上是顶点的值，边中点是两端平均，格子中心是四角平均；地图外取边上的值 |
| `LandformsHaveTheShapesTheRulesAskFor` | 平原有深水段与浅滩；沙漠的流沙带横贯全图且有高地；峡谷三条、各有一座石桥（桥下能走、桥面能站、两端与崖顶齐平）；群岛的沙脊平时在深水里、最低潮时露出；遗迹的墙高过限高、出生点周围没有墙 |
| `ClientRegeneratesTheServersTerrainBitForBitForEveryLandformAndSeveralSeeds` | 真实的 `ArenaHost` 对真实的 `ClientCore`，六种地貌 × 三个种子：高度逐位相同，格子、地表、水位、障碍、分带、曲线、通行数值全部相同；握手加地形不到 100 字节 |
| `WaterLevelChangesReachTheClientWithoutRegeneratingTheMap` | 水位没变不重发；变了客户端只改水位、不重新生成；消息与规则集对不上时客户端报错 |
| `HeightsBelowZeroSurviveTheSnapshot` | 站在浅滩（−0.5 米）里的怪物，经真实格式的快照读回来仍是负数 |
| `PlayerIsStoppedByACliffButWalksUpTheRamp` | 玩家走不上崖壁；沿缓坡走上 24 米的崖顶，脚始终贴地，不掉护盾 |
| `PlayerWalkingOffACliffFallsAndWalkingDownASlopeDoesNot` | 走出崖边会离地、落到谷底、掉护盾超过 100；走下缓坡全程贴地、不掉护盾 |
| `DeepWaterStopsAPlayerOnFootAndShallowWaterSlowsHim` | 深水段过不去，停在水深不超过 0.8 米处；浅滩过得去，水里的速度正好是一半，上岸后恢复 |
| `FlightIgnoresSlopeAndWaterButStopsAtTheCeiling` | 飞过深水；升到 40 米为止；从高处飞过崖边，飞得低则撞在崖壁上；遗迹里升到 5.61 米为止 |
| `MonsterAndRobotAreStoppedByACliff` | 怪物、机器人各一 |
| `MonsterAndRobotFallOffACliff` | 怪物从崖顶跌落；机器人跌下悬崖后一直走到谷底的深水边上停住 |
| `DeepWaterStopsAMonsterAndARobot` | 同上 |
| `ShallowWaterSlowsAMonsterAndARobot` | 过得去，水里速度一半 |
| `FlyingUnitsIgnoreGroundPassabilityAndStopAtTheCeiling` | 会飞的怪物直接飞过深水、飞上悬崖；会飞的机器人直线飞过河，不绕浅滩；遗迹里两者都停在限高 |
| `GroundUnitCrossesThePlainRiverAtAFord` | 直线上是深水，机器人绕到浅滩过河，途中水深不超过 0.8 米 |
| `GroundUnitGoesDownIntoACanyonByTheRamp` | 从崖顶出生点到谷底：绕到缓坡走下去，任何一个 tick 的下降都不到 0.5 米 |
| `HundredsOfUnitsShareOneDistanceFieldPerGoal` | 400 台机器人去同一个谷底的目的地，寻路场只算了 1 张，整队朝缓坡走 |
| `AHillBetweenTwoPointsBlocksLineOfSightAndVisibility` | 沙漠里隔着一道隆起的两点：视线被挡；模拟里互相看不见、怪物不索敌；玩家飞高之后看见 |
| `GrenadeLandsOnRaisedGround` | 崖顶上抛出的榴弹在 24 米的地面上爆炸；在缓坡上朝上坡抛，爆点在更高的坡面上 |
| `PlateauAndCanyonFloorCannotAttackEachOtherExceptFlyingUnits` | 两个方向都无效并记为“被挡住”；飞行中的玩家两个方向都有效；站在坡上的人与两边都能互相攻击；会飞的怪物不受限 |
| `BeamFromThePlateauDoesNotHurtTheCanyonFloorThroughTheRealHitPath` | 真实的出手路径（输入、前摇、瞄准、伤害管线）：崖边的激光打谷底无效；同一位置升空后有效 |
| `GrenadeThrownFromThePlateauIsDetonatedOverTheCanyon` | 榴弹飞到谷底上空就在半空爆炸，崖下的怪物没有受伤 |
| `FlatArenasHaveNoHeightfieldAndTheirTerrainAnswersAsBefore` | 现有 10 个平地规则集（含每个地形模板）：没有高度场、没有水、没有分带；随机取样下通行、脚下地面、“能否直走”都与原来的算法结果相同 |
| `FlatLandformPlaysLikeAnEmptyArena` | 地貌“平地”（有高度场、全为 0）与没有高度场的空场地，同样的随机输入 900 个 tick，玩家的运动状态逐位相同 |
| `ClientPredictionNeedsNoCorrectionOnSlopesWaterAndCliffs`（3 例） | 平原、峡谷、群岛各 4 个真实客户端 120 秒（T3：150 毫秒、1% 丢包，带 40 只怪物）：校正 0 次，并确认模拟玩家确实走过了起伏与水 |

关于崖高：峡谷崖顶到谷底 23.5 米，超过所有武器的射程。所以“真实出手路径”那条测试临时把激光的射程调到 80 米，只为够得着，没有动任何断言对象。

**反向核对**：临时去掉 7 处新逻辑（高度分带阶段、榴弹引爆、深水、视线查地面、陡坡、弹道查地面、玩家涉水减速），12 项新测试失败，原有 207 项仍通过；恢复后 235 项全过。

### 6.2 门 2：八角笼机器人对战

```
$ cd server/P1e.BotBattle && dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp/p5/bb | grep -v '^saved' \
    | diff ../../docs/reports/baseline/2026-12-09-botbattle-after-body-height.txt -
（无输出，退出码 0）
```

做完第 1 至 3 项的核心改动后、改成按最陡方向量坡度后、最终状态，各跑一遍，三次都逐字相同。

### 6.3 门 3：联网测试台

**八角笼**（`P0c.NetBench`，8 个客户端，每档 600 秒）：

| 档位 | 校正/分钟 | 超过 50 厘米/分钟 | 出手数 | 出手争议 % | 下行 kbps | 上行 kbps | 击杀 |
|---|---|---|---|---|---|---|---|
| T0 无 | 0 | 0 | 2354 | 0.265 | 69.171 | 5.76 | 177 |
| T1 20ms 0% | 0 | 0 | 2305 | 0.905 | 69.145 | 5.76 | 185 |
| T2 80ms 0.5% | 0 | 0 | 2413 | 2.338 | 69.297 | 5.76 | 180 |
| T3 150ms 1% | 0 | 0 | 2383 | 4.642 | 69.199 | 5.759 | 174 |
| T4 250ms 3% | 0 | 0 | 2438 | 13.821 | 69.396 | 5.758 | 165 |
| T5 400ms 5% | 0.013 | 0 | 2768 | 33.396 | 69.425 | 5.757 | 156 |

每一格都与第 3 步报告相同。`--shell`、`--planet`、`--datagram` 各 200 秒：六档校正全部为 0。

**产区**（`--zone <地貌> --clients 4 --seconds 600`，每种地貌六档）：

| 地貌与选项 | T0 至 T4 校正 | T5 校正 | 脚底高度范围（米） | 涉水的客户端 tick（T0） | 下行/上行 kbps |
|---|---|---|---|---|---|
| 平原 `--roam 300` | 0 | 1 次，40 厘米 | 1.0 至 7.1 | 0 | 48 / 6 |
| 峡谷 `--roam 150` | 0 | 1 次，40 厘米 | −2.0 至 25.2 | 17,556 | 48 / 6 |
| 群岛 `--roam 200` | 0 | 1 次，40 厘米 | −1.3 至 9.4 | 14,845 | 49 / 6 |
| 沙漠 `--roam 300` | 0 | 1 次，40 厘米 | 0.3 至 16.4 | 0 | 48 / 6 |
| 遗迹 `--roam 150` | 0 | 1 次，40 厘米 | 0.0 至 1.5 | 0 | 48 / 6 |
| 峡谷，200 只怪物 | 0 | 1 次，40 厘米 | −2.1 至 25.2 | 21,223 | 49 / 6 |
| 平原，200 只怪物 | 0 | 1 次，40 厘米 | −2.0 至 7.2 | 0（T1 为 55,299） | 50 / 6 |

- 每个模拟玩家每档约有 4,600 至 5,000 个 tick 离地（跳跃、坠落）。峡谷里玩家多次从崖顶跌进谷底和河里。
- 平原上模拟玩家很少走到河边（河离出生点 150 米以上），涉水主要由峡谷与群岛两档检验。

**T5 那 1 次校正的原因**（临时加打印查的，查完已恢复）：

- 它出现在入场后第 752 毫秒，对应第 3 条输入，误差正好是两个 tick 的位移。
- 机制：服务器处理第一条输入之前，发来的快照里“已确认的输入序号”是 0。`ClientCore` 见到 0 就把预测位置直接换成服务器位置，已经发出的几条输入不重放。400 毫秒延迟下这种快照有十几条，每条都把预测拉回出生点。等到第一批确认到达，历史里记的位置比服务器少走了两步。
- 八角笼里同样有这些回拉（打印里看得到），只是那条历史恰好没被拿来比较，所以没有计数。八角笼 T5 的那 1 次（8 厘米，第 236 秒）是另一回事。
- 所以它与地形无关，是入场阶段原有的问题。这一步没有改它：改动会动到八角笼 T5 的数字。处理办法见第 10 节第 8 条。

**真实的 WebSocket 端到端**：

```
$ StarStaker.Server --port 18491 --arena pve-zone --landform canyon --terrain-seed 3 --monsters 30 --bots 2
  arena pve-zone  |  bots 2  |  rewind cap 350 ms  |  protocol v18  |  round 0 s  |  terrain every 0 rounds
$ P0c.NetBench --connect ws://127.0.0.1:18491/ws --seconds 8
inputs 238  snapshots 240  corrections 0 (large 0)
RESULT: OK
$ curl /status
{"tick":366,"sessions":0,"players":32,"round":1,"terrain":"Canyon-3","tickMsAvg":0.202,"tickMsMax":10.592,"protocol":18,"dataChannels":0,"badMessages":0,"lagCompMaxMs":350}
```

### 6.4 门 4：性能

见第 7 节。

### 6.5 平地场景前后对照

用同一个小程序分别编译改动前的代码（开工前的整份拷贝）与现在的代码，各跑 1800 个 tick，每个 tick 把 `StateHash` 累加进一个数：

| 场景 | 改动前 | 现在 | 结论 |
|---|---|---|---|
| 八角笼，8 个机器人玩家 | 2076903255991304015 | 2076903255991304015 | 相同 |
| arena-4v4 | 14895327879460086788 | 14895327879460086788 | 相同 |
| raid-12v4 | 5739669318581163493 | 5739669318581163493 | 相同 |
| shell-arena、mini-planet、cylinder-arena（空场） | 各自的值 | 相同 | 相同 |
| zone-4v4 | 11222558618337470276，击杀 68 | 3061607959268708595，击杀 63 | **不同** |
| zone-4v4-200robots | 2839834689118729776，击杀 327 | 12894986186401718971，击杀 341 | **不同** |
| zone-4v4-400robots | 1261250666457679319，击杀 580 | 12249840769866223428，击杀 579 | **不同** |

三个不同的场景，原因做过对照试验：临时把“追击目标”“跟随指令”两处改回朝目标直走，三个数就与改动前逐位相同。也就是说，高度场、水、通行规则、非玩家的三维视线、寻路格这些改动在平地上都没有改变结果；改变结果的只有“追击时绕路”。

这几个哈希没有写进测试：`Math.Sin` 这类函数在不同操作系统上最后一位可能不同，写死的哈希换一台机器可能失败。测试里用的是与平台无关的等价性检查（6.1 节最后三项）。

## 7. 性能与带宽

### 768 米产区，4 名玩家加 400 台机器人

`P0b.Bench --seconds 120 --scenario pve-zone-400robots --landform <地貌> --interleave 1 --parallel 1`。4 名玩家各接一个真实握手的连接，另有 1 个观战连接。400 台机器人每 40 秒被派往地图四角中的下一个，一路上绕开崖壁、深水、残墙。

| 地貌 | 在场单位 | 每 tick 毫秒：平均 | P50 | P95 | P99 | 最大 | 每玩家 kbps 平均 / 最高 | 观战 kbps |
|---|---|---|---|---|---|---|---|---|
| 平原 | 385 | 0.964 | 0.902 | 1.569 | 1.917 | 6.256 | 369 / 378 | 241 |
| 沙漠 | 385 | 0.919 | 0.847 | 1.537 | 2.051 | 7.540 | 310 / 318 | 241 |
| 峡谷 | 385 | 0.435 | 0.391 | 0.728 | 0.901 | 4.969 | 320 / 351 | 241 |
| 群岛 | 385 | 0.748 | 0.691 | 1.316 | 1.463 | 3.669 | 493 / 496 | 241 |
| 遗迹 | 250 | 0.402 | 0.385 | 0.720 | 0.921 | 3.877 | 289 / 323 | 165 |

- tick 预算是 33.3 毫秒。P99 最高 2.1 毫秒，最大 7.5 毫秒。
- tick 内分配 0 字节；每场对局堆内存约 8.0 MB。
- 遗迹平均在场只有 250：没有查原因，可能是墙边的投放被拒（第 9 节第 9 条）。
- 每玩家 290 至 500 kbps 是“400 台机器人大多挤在玩家 30 米之内”的数字，与第 3 步的 `zone-4v4-400robots`（425）同一量级，用的是同一套快照规则。
- 测量期间寻路场只重算了 2 至 3 张（目的地每 40 秒换一次）。

**一次性开销**（同一工具量的）：

| 事项 | 耗时 |
|---|---|
| 生成一张 768 米的地形 | 1.7 至 8.1 毫秒 |
| 地形变化后重算寻路格（384×384） | 11 至 22 毫秒；群岛 3.3 毫秒 |
| 重算一张寻路场 | 1.3 至 2.2 毫秒；群岛 0.1 毫秒 |

重算寻路格的 11 至 22 毫秒要注意：**水位每变一次就要重算一次**。第 5 步的潮汐如果每个 tick 都改水位，每个 tick 就多出这么多。水位应当分级变化（例如每几秒一级），或者把寻路格改成增量更新。

**没有怪物时的带宽**：`pve-zone` 4 名玩家，每人下行 48 kbps、上行 6 kbps。带 200 只散布全图的怪物时 49 至 51 kbps。

### 平地场景（`P0b.Bench --seconds 60`，单线程）

| 场景 | 改动前：平均 / P99 / 最大（毫秒） | 现在：平均 / P99 / 最大 |
|---|---|---|
| arena-4v4 | 0.041 / 0.093 / 0.966 | 0.051 / 0.092 / 1.200 |
| arena-4v4v4v4 | 0.104 / 0.272 / 0.435 | 0.103 / 0.322 / 2.288 |
| raid-12v4 | 0.047 / 0.107 / 0.248 | 0.065 / 0.123 / 2.556 |
| zone-4v4 | 0.111 / 0.238 / 0.338 | 0.151 / 1.351 / 2.687 |
| zone-4v4-200robots | 0.362 / 0.751 / 4.293 | 0.430 / 1.450 / 1.878 |
| zone-4v4-400robots | 0.740 / 2.439 / 3.740 | 1.061 / 2.338 / 3.764 |

- 前三个场景只有玩家，模拟结果逐位相同；数字的差别在这台虚拟机两次运行的波动之内（每个场景只跑了一次，没有重复测）。
- 三个 zone 场景变慢是真实的：追击时绕路，随机墙段多，寻路场几乎每个 tick 都在重算一张（200×200 格）。平均多出 0.04 至 0.32 毫秒，仍在预算的 4% 以内。

## 8. Unity 客户端与原型文件的逐条改动清单

行号是改完之后的。**都没有经过 Unity 编译。**

做过的检查：

- `ZoneLandform.cs`：配上只含 `Vector2`、`Vector3`、`Mathf.Min` 的桩，与核心一起编译通过（0 警告 0 错误）。这一个文件的语义检查是完整的。
- 其余四个文件：放进不带 Unity 的工程编译，310 个错误全部是“找不到 Unity 的类型”。这只说明没有语法错误；方法体里对 Unity 类型的用法没有被检查到。

### `ArenaView.cs`

| 行 | 改动 |
|---|---|
| 98 | `BuildTerrain` 开头新增：把六张地面网清空（`land[i] = null`），换回别的场地时不残留 |
| 103 | 新增：地形有高度场时调 `BuildLandform(t, rules)` 后返回。位置在球面、圆筒两个分支之后，所以那两种场地不受影响 |
| 131–187 | 新增字段 `land`（6 张网）、`landCol`（6 个颜色）与方法 `BuildLandform`：每个高度场格子一个四边形，按格子中心的高度与水深归入“低、中、高、流沙、浅水、深水”之一；水面格子画在水位的高度上；法线按格子自己的朝向算；各地貌的两端颜色取自原型；天然障碍按 `t.Obstacles` 画成方块放进 `walls`；`rim` 清空 |
| 384 | `DrawWorld` 新增一行：画六张地面网，用现有的 `lit` 材质和 `DrawRaw` |

用到的 Unity 接口都是这个文件里已经在用的：`List<Vector3>`、`ToMesh`、`AddBox`、`DrawRaw`、`Vector3.Cross`、`Color.Lerp`、`Mathf.Max`。

### `P0cApp.cs`

| 行 | 改动 |
|---|---|
| 355 | 降落时“已经落地”的判断由 `Predicted.Y <= 0.01f` 改为与脚下的地面高度比 |
| 527–529 | 新增 `GroundY(x, z)`：`core.Terrain.FieldHeight`，没有地形时为 0 |
| 535 | 观战镜头的注视点高度由 0 改为场地中心的地面高度 |
| 551–552 | 第一、第三人称“镜头不钻到地面下面”由固定的 0.3 米改为地面高度加 0.3 米 |
| 578–579 | 自己离地时画在地面的影子：由“高度大于 0.05、画在 0”改为“高于地面 0.05、画在地面高度” |
| 604–605 | 别人的影子同上 |

玩家与单位的位置本来就用快照与预测里的高度画，现在这些高度是绝对高度，不需要改。

### `ZoneLandform.cs`

整个文件重写，261 行变 84 行。生成代码（`Generate` 的全部内容、噪声、曲线参数、`SegDist`）与 `enum Landform` 删除。

| 成员 | 现在怎么来 |
|---|---|
| `enum Landform` | 删除；定义在核心（`StarStaker.Sim.Landform`），成员名与数值不变（Flat 0 至 Ruins 5） |
| `Cell`、`NoWater`、`PlateauH`、`RuinCeiling`、`ShallowDepth`、`DeepDepth` | 由 `const` 改为 `static readonly`，取自核心的规则集（`MatchRuleSet.Create("pve-zone")`） |
| `CanyonFloorHalf`、`RiverHalf`、`CanyonRiverHalf`、`QuickHalf`、`Islands`、`IslandR` | 删除。检索过，这个文件之外没有人用 |
| `Kind`、`Size`、`N`、`Ceiling`、`Spawn`、`RoofHole`、`NatMin`、`NatMax` | 仍是字段，`Generate` 里由核心地形填 |
| `H` | 就是核心地形的高度数组（同一个数组，不是副本）。顶点排列与原来相同 |
| `Quick` | 仍是按顶点的 `bool[]`，由核心按格子记的地表换算 |
| `Water` | 由字段改为属性，读写核心地形的水位 |
| `CurveCount` | 由字段改为只读属性 |
| `Generate`、`Curve`、`HeightAt`、`QuickAt`、`NearestCurve` | 调核心，坐标加减半个边长换算（原型的原点在地图中心） |
| `TideAt` | 调 `LandformRules.TideLevel` |

需要在 Unity 里留意的行为差别：

- 原来的常量现在不是编译期常量。检索过 `ZoneTestApp.cs`、`ZonePve.cs` 的全部 16 处引用，都在普通表达式里，没有用在 `const`、`case`、默认参数里。
- 地图与以前同一个种子的不一样；残墙高 8 米；石桥与崖顶齐平。
- `Ceiling` 只有遗迹非 0，与以前相同。
- `ZoneTestApp` 自己的移动、涉水、陡坡判断仍是它自己的代码（H-06 的范围），没有改成读核心。

### `ZoneTestApp.cs`、`ZonePve.cs`

| 文件 | 行 | 改动 |
|---|---|---|
| `ZoneTestApp.cs` | 12 | 新增 `using Landform = StarStaker.Sim.Landform;` |
| `ZonePve.cs` | 8 | 同上 |

只加了别名，没有引入整个 `StarStaker.Sim` 命名空间，以免 `Terrain` 与 `UnityEngine.Terrain` 冲突。

### 没有改的

`Editor/P0cTools.cs`：菜单里启动服务器的两项仍只传 octagon 与 shell。要在 Unity 里试产区，目前得手动用上面的命令启动服务器。

## 9. 未做与未验证项

1. **Unity 侧没有编译，也没有运行。** 第 8 节每一条都要在 Unity 里核对；地形画出来是什么样没有看过。
2. **不同运行时之间的逐位一致没有验证。** 服务器与客户端地形逐位相同是在 .NET 8 对 .NET 8 上测的。生成代码不调用平台的数学函数，只有加减乘除、取整、平方根，理论上各平台一致；但 Unity 的 Mono、IL2CPP、WebGL 没有实测，个别编译器把乘加合并成一条指令时结果可能差最后一位。这个风险对玩家移动的预测本来就存在，不是这一步新增的。
3. **只给两个地面坐标的视线查询 `Los(a, b)` 在平地上仍是原来的二维实现**（M-11 的一半）。机器人玩家索敌用它，它的结果决定了八角笼基线。它与三维版本的差别在于：目标站在掩体上、或跳起来高过掩体时，二维版本认为看不见。要合并就得重新生成基线。`CircleBlocked` 也还在，现在只用于“这里能不能放东西”（出生点、运兵舱落点）。
4. **水位在运行中变化只测了传输**，没有测“水位在变、玩家在走”时的预测。水位变化到达客户端有延迟，客户端重放输入时用的是新水位，在临界处可能产生校正。
5. **流沙没有任何效果**；沙虫、暴雨、潮汐、飓风、破顶都没有。
6. **爆炸事件里的高度**仍是无符号的厘米数，0 以下的爆点（浅滩里）在客户端显示在 0。
7. **客户端自己预演的榴弹**不知道“飞到另一带上空会被引爆”，画面上会多飞一段，以服务器的爆炸事件为准。
8. **死亡时身体的高度**仍按“脚底在 0”查地面：死在石桥上的身体会落到桥下的谷底。只影响显示。
9. **压测里遗迹平均在场只有 250 个单位**，没有查原因。
10. **陪练机器人玩家在产区里的表现没有调。** 它们朝地图中心游走，峡谷里会走下悬崖。
11. **没有会飞的默认单位**，`FlyHeight` 只在测试里用过。
12. **非玩家出手仍按水平距离判断射程**（近战另加了纵向够得着的判断）。高度差很大时，远程单位可能在够不着的距离上开火，弹道飞到射程尽头消失。
13. **T5 入场时的 1 次校正**没有修（第 6.3 节）。
14. **冻结规则**：没有改动 `docs/design/current/GDD-*.md` 里的任何规则，也没有发现哪一条因这一步失效。我没有逐条通读这些文件，这个判断基于这一步触及的行为（坠落伤害、近战范围、伤害上限、视野都沿用原有数值）。

## 10. 需要负责人裁定的问题

1. **平地上带机器人、怪物的场景行为变了，接受吗？** 追击时绕路是这一步要求的“地面单位能绕开障碍”，产区里必须有；它不分场地，所以 `zone-4v4` 三个场景也变了（第 6.5、7 节）。八角笼没有非玩家单位，不受影响。如果要这三个场景保持原样，只能给规则集加一个“追击时不绕路”的开关，那是为旧数字留的第二条路径，我没有加。
2. **在深水里怎么办。** 现在：走不进深水；跳进去、掉进去之后只能往浅处走，回得了岸过不了河；没有伤害，也不会被送回岸上。原型是“潮水淹到玩家时送回最近站过的岸上”。第 5 步的潮汐、暴雨会让水漫过站着的人，到时这条规则要定下来。
3. **崖壁上的落差累计。** 现在：陡坡不是能站稳的地面，顺着崖壁蹭下去，落差累计到踩上可走的地面时一次结算。沙漠高地边缘较陡的土坎（约 3 米）因此会掉大约 17 点护盾。可以接受吗？
4. **高度分带的细节。** 按脚底高度分三带（谷底、中间、崖顶），比例是崖高的 25% 与 75%；中间一带与两边都能互相攻击；“飞行中”指满级飞行或会飞的单位，跳跃不算；榴弹飞到另一带的上空被引爆；弹道按出手时的分带算。WLD-80 只说了崖顶与谷底，中间这一带是我补的。
5. **流沙对移动有没有影响。** 规则里只说流沙区有沙虫、不能建造。现在走在流沙上与普通地面一样。
6. **机器人、怪物要不要有坠落伤害。** 现在没有。
7. **没有限高的地貌，飞行上限 40 米（绝对高度）合适吗？** 峡谷崖顶 24 米，所以崖顶上方还能飞 16 米。核心里的榴弹、镜头都假定有上限，没有做“不限高”。
8. **T5 入场时的校正要不要修。** 办法：握手时清空预测历史；收到“已确认序号为 0”的快照时，以服务器状态为起点重放已发出的输入，而不是直接丢弃。改动在 `ClientCore.Reconcile`，会影响八角笼 T5 的数字（预期变好或不变），需要重新确认那一档。
9. **Unity 菜单要不要加“启动产区服务器”一项。** `Editor/P0cTools.cs` 不在这一步允许改动的文件里。
10. **服务器默认的陪练机器人数量**是“席位数减 1”，`pve-zone` 就是 3 个与玩家同阵营的机器人玩家。PvE 里要不要默认为 0？

## 11. 下一步建议

1. 在 Unity 里编译，核对第 8 节；先跑八角笼确认没有变化，再用 `--arena pve-zone --landform canyon` 看地形与移动。
2. 第 5 步（PvE 对局）接地形时要处理的三件事：
   - 水位分级变化，不要每个 tick 都改（第 7 节）；同时补“水位变化时的预测”测试。
   - 怪物的目的地（玩家、堡垒）走 `SteerTo`。几百只怪物追 4 名玩家只需要 4 张寻路场，每半秒各重算一次，每秒约 8 张，每张 1.3 毫秒。
   - 沙虫用 `Terrain.Quicksand` 与 `Terrain.Curve`；暴雨用 `NearestCurve`；它们已经在核心里。
3. 定下第 10 节第 2、3、5 条之后，把深水、陡坡、流沙的规则写进 `V0.26.4_planet_world.md`。
4. 修 T5 入场的校正（第 10 节第 8 条），单独一步，前后各跑一遍八角笼六档。
5. 下次因为别的原因要重新生成八角笼基线时，顺便把二维的 `Los(a, b)` 并进三维版本（第 9 节第 3 条）。
6. H-06：`ZoneTestApp` 的移动与 `ZonePve` 改为读核心。地形这一半已经通了，剩下的是移动与战斗。
