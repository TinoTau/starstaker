# 2026-12-09-05 模拟核心重构第 3 步（身高合一、一套快照与一个宿主、协议不再按 16 人、客户端规则集来自服务器）

- 依据：`2026-12-09-01-core-code-review.md` 的 H-03、H-04、H-05、M-08、M-10、M-14，以及第 2b 步报告第 4 节留下的“身高合并”。
- 范围：`packages/com.starstaker.sim/Runtime`、`tests/P0b.Sim.Tests`、`server/P0b.Bench`、`server/P0c.NetBench`、`server/StarStaker.Server`，以及 Unity 联网客户端的三个文件（`P0cApp.cs`、`ArenaView.cs`、`NetSocket.cs`）。
- 没有执行 git 提交。`backups/` 没有动过。`Zone*`、`Workshop`、`StarSystem`、`Leisure` 这些单机原型没有动过。
- 地形高度、水、坡度不在这一步。

## 1. 改动摘要

四个部分全部做完，每个部分做完后三道门各跑一遍，全部通过。

1. **身高只有一个定义。** 规则集字段 `BodyHeight = 1.8`，地形与弹道的纵向命中范围都用它；`Terrain.BodyTop`、`BodyHalf` 删除；`BodyCenter` 改名 `SightHeight`（仍是 0.8）。八角笼基线因此改变，新基线已存档。
2. **一套快照、一个宿主。** `SnapshotWriter` 与 `MatchInstance` 删除。快照的写与读都在 `Protocol.cs`，`ArenaHost` 是唯一的宿主。压测工具改为经真实握手接入连接，量到的是真实客户端收到的字节。
3. **协议升到 17，容量不再按 16 名玩家。** 实体编号 2 字节，单位、阵营各 1 字节，标志 2 字节；快照里有机器人与怪物，按距离轮流发送；事件带位置，768 米场地上准确；地形位图分片；握手被拒有明确回复；读包有长度检查。
4. **客户端规则集来自服务器。** 握手只发规则集的名字和 6 个因局而变的量，两边用同一个 `MatchRuleSet.Create` 造出规则集；手抄的 12 个字段删除；重名的规则集改名；不认识的名字报错。

三道门的最终数字：测试 207 项全过（原 195 项，新增 12 项）；八角笼机器人对战与第 1 部分的新基线逐字相同；联网测试台校正次数 T0 至 T4 为 0、T5 为 0.013。

**Unity 客户端没有编译验证**（本机没有 Unity）。改动逐条列在第 7 节，请在 Unity 里核对。

## 2. 各部分做了什么

### 第 1 部分：身高

| 改动 | 位置 |
|---|---|
| `BodyCenter` 改名 `SightHeight`（枪口、视线、被瞄准的那一点，0.8）；删 `BodyHalf`；新增 `BodyHeight = 1.8` | `Rules.cs` |
| 弹道的纵向命中范围由“离身体中心不超过半高加余量”改为“相对脚底在 −余量 到 身高加余量 之间”（平面与壳体两个分支） | `Hit.cs` 的 `HitGeometry.Segment` |
| 删常量 `Terrain.BodyTop`，改为实例字段 `BodyHeight`，与 `SightHeight` 在同一处照规则集设置 | `Terrain.cs`；设置处在 `Simulation` 构造函数与 `ClientCore.ReadTerrain` |
| 其余引用改名 | 核心 `Simulation.cs`、`ClientCore.cs`；客户端 `P0cApp.cs` 3 处 |

命中高度上限由 1.85 米（0.8 + 0.9 + 0.15）变为 1.95 米（1.8 + 0.15），下限由 −0.25 米变为 −0.15 米。

### 第 2 部分：一套快照、一个宿主

- 删除 `MatchInstance.cs` 整个文件：`SnapshotWriter`（没有客户端在用的第二种格式）、`MatchInstance`（第二个宿主）、`Connection`、`ConnectionRole`、`InstanceKind`。`EventLog` 移到 `Contracts.cs`，放在 `IEventSink` 旁边。
- 快照的写法从 `ArenaHost` 的私有函数移到 `Protocol.cs`：`Proto.WriteSnapshot(模拟, 观看者实体, 观看者阵营, 事件)`。读法同样在 `Protocol.cs`：`ReadSnapshotHeader`、`ReadEntity`、`ReadProjectile`、`ReadEvent`。`ClientCore` 只调这几个函数，不再自己逐字节解析。
- `ArenaHost` 接过原来 `MatchInstance` 的职责：控制器列表（陪练机器人与阵营指挥在同一张表里）、`AddController`、`FillWithBots`、各阶段耗时计数（`TicksAi / TicksSim / TicksNet`）。
- `server/P0b.Bench` 改用 `ArenaHost`：每个玩家席位一个连接，外加一个观战连接，全部经真实的握手入场（`NetHarness.SeatEveryone`，压测工具与测试共用）。带宽取自 `Session.BytesDown`。为了让玩家能经握手入场，压测场景一律打开 `DynamicJoin`（见第 9 节第 2 条）。

### 第 3 部分：协议 17

格式见第 3 节。除格式外：

- **客户端**：删 `ClientCore.MaxEntities = 16` 与 `if (id >= MaxEntities) continue;`。样本表按握手里的实体总数分配（`ClientCore.EntityCount`）；快照里的编号超出总数时抛异常。
- **快照里有机器人与怪物**：`RemoteEntity` 新增 `Kind`。机器人、怪物被摧毁后不再出现在快照里，客户端收到击杀事件时当场把它拿掉（`ClientCore.Forget`），不等它“过期”。
- **事件计数数组**按 `MatchEventType` 的个数分配（`EventLog.TypeCount`），`ArenaHost.EventCounts` 与 `EventLog.CountByType` 都用它。
- **握手与收包**：
  - 协议版本不符：服务器回 `SReject`（原因 + 服务器的版本号），客户端记在 `ClientCore.Rejected / RejectText`。以前是服务器不回话。
  - 非法单位、非法阵营：回 `SReject`，不入场。以前分别被改成步枪、改成“自动分边”。
  - 握手里的名字、飞行等级改为必填（以前缺了就取默认值）；网络档位、飞行等级超出范围算不合协议。
  - 不合协议的客户端消息（太短、多出字节、不认识的类型、输入条数越界、NaN）：`ArenaHost` 记数并保留最近一条的说明（`BadMessages`、`LastBadMessage`），握手与入场请求另回 `SReject`。服务器把它打印出来，`/status` 里也有。
  - 服务器收包循环的 `catch { }` 改为：连接断开、取消是预期情况，各自处理；其余异常带上“正在处理的消息类型与长度”写进错误输出后照常上抛。文本帧、空消息、超长消息说明原因后断开，不再悄悄跳过。
  - 客户端读包：`R` 的每次读取先查长度，读过头抛 `ProtocolException`，说明消息类型、实际长度、出错位置；每条消息读完后检查是否正好读完（`R.Done`）。不认识的消息类型、握手之前到的地形、接不上的地形分片都抛异常。
  - `W` 写出缓冲之外时抛异常并说明；`W.Str` 不再悄悄截到 32 字节（名字由 `WriteHello` 明确取前 16 个字符）。
- **缓冲区**：`Proto.MaxMessage = 60000` 是一条消息的长度上限，也是唯一的定义；服务器发送缓冲、服务器收包缓冲、客户端收包缓冲都按它分配。唯一会超过它的是地形位图，只在 `Proto.WriteTerrainChunk / ReadTerrainChunk` 一处分片。
- **爆炸位置**：`MatchEvent.C` 里“厘米、X 在高 16 位”的打包删除，爆炸位置就是事件的 `X、Z`。

### 第 4 部分：规则集的身份

- `MatchRuleSet.Create(名字)` 是按名字取规则集的唯一入口，名单在 `MatchRuleSet.Names`（10 个）。不认识的名字抛 `ArgumentException`，并列出认识的名字。
- `MatchParams` 是因局而变的量，共 6 个：`Seed`、`Monsters`、`DynamicJoin`、`LagCompMaxMs`、`RoundSec`、`RoundsPerTerrain`。`MatchRuleSet.Create(名字, MatchParams)` 是服务器开局与客户端握手共用的同一个函数。
- 握手里的规则集部分只有名字和这 6 个量（`Proto.WriteRuleSet / ReadRuleSet`）。`ClientCore` 里的 `Rules = MatchRuleSet.PublicArena()` 与随后手抄的 12 个字段、逐个区域的传输全部删除。
- **宿主开局时核对**：`ArenaHost` 构造时用 `MatchRuleSet.FirstDifference` 把拿到的规则集与“按名字和 MatchParams 重新造的那一份”逐字段比较（包括武器表、单位表、区域）。有任何不同就不开局，并指出是哪个字段。这样“服务器改了规则、客户端不知道”不会再悄悄发生。这个比较用反射，只在服务器开局时跑一次；客户端不用反射。
- 重名：圆筒原型 `ShellArena()` 的名字由 `shell-arena` 改为 `cylinder-arena`；`shell-arena` 留给球壳的壳中斗（`SphereArena()`）。
- 球面场地的掩体由两边各自生成：客户端原来写死模板名 `"sphere"`（另有一个永远走不到的 `"open"` 分支），现在用规则集里的模板名 `Rules.TerrainTemplates[TerrainIndex]`。
- 因为宿主会核对，联网测试台的 `--range` 选项与 `NetHarness.Run` 的 `tweak` 参数删除了（它们只改服务器一侧的规则，客户端不知道）。

## 3. 协议 17 的格式

二进制，小端。定义全部在 `Protocol.cs`。

**握手（客户端到服务器）** `CHello`：u8 类型、u8 版本、u8 阵营（255 自动，254 观战）、u8 单位、u8 网络档位（255 无）、短文本名字（u8 字节数 + UTF-8，最多 16 个字符）、u8 飞行等级。各项必填。类型与版本两个字节的位置不随版本变。

**拒绝** `SReject`（新，类型 9）：u8 原因（1 版本不符，2 单位无效，3 阵营无效，4 消息不合协议）、u8 服务器的协议版本。发出后服务器不再回别的。`SFull`（席位已满、转为观战）保持原样，它后面仍然跟着握手回复。

**握手回复** `SWelcome`：u8 版本、u8 入场序号、u16 自己的实体（65535 为观战）、u8 阵营（255 为无）、u32 服务器 tick、u16 实体总数、规则集的身份。规则集的身份：短文本名字、u32 种子、u16 怪物数、u8 是否随时加入、f32 延迟补偿上限、f32 回合秒数、u16 每多少回合换地形。

**地形** `STerrain`（可分片）：u8 模板序号、u16 格子边数、u32 位图总字节数、u32 这一片的起点、u16 这一片的字节数、数据。每片最多 32000 字节。走可靠通道，按次序到，客户端收齐最后一片才换地形。

**快照** `SSnapshot`：

1. 开头：u32 tick、u32 已确认的输入序号、u32 该输入的客户端时间、u8 是否带自己的状态；带的话接着是运动状态（81 字节，没有变）、u8 激光聚焦、f32 护盾、u8 是否活着、u16 复活倒计时。然后 u16 回合序号、u16 回合剩余 tick、u32 距换地形的 tick、u8 地形模板序号。
2. 实体：每个实体种类一段，次序是玩家、机器人、怪物。每段是 u16 个数加逐行。
3. 弹道：u16 个数加逐行。
4. 事件：u16 个数加逐条。

| 一行 | 内容 | 字节 |
|---|---|---|
| 实体 | u16 编号、u16 标志、u8 单位、u8 阵营、u16 X、u16 Z、u16 高度（厘米）、u8 朝向、u8 护盾比例 | 14 |
| 实体，带激光标志时 | 再加 u16 目标（65535 没照到人，65534 横扫） | +2 |
| 实体，玩家 | 再加 u16 累计击杀、u16 累计死亡、u16 本回合击杀 | +6 |
| 弹道 | u16 编号、u16 X、u16 Z、u16 高度、u16 方向、u8 武器、u16 发射者、u16 锁定目标（65535 未锁定） | 15 |
| 事件 | u8 类型、u16 A、u16 B、u32 C、u8 D、u16 P、u16 V×10、u16 X、u16 Z | 18 |

- 标志 16 位，用了低 8 位（活着、金边、安全区无敌、闪避、迷雾、激光、硬直、前摇），高 8 位空着。种类不占位，由所在的段决定。
- 位置按场地边长量化成 u16：768 米场地一格约 1.2 厘米，1024 米约 1.6 厘米。超出场地范围的值贴到边上；NaN 抛异常。
- 事件的 A、B 为 −1（没有）时写 65535，读回 −1；其余装不下 u16 的值抛异常，不截断。
- 一场对局最多 65534 个实体；`ArenaHost` 开局时检查实体总数、单位数、武器数、阵营数是否装得下。

**快照里写谁**（唯一的规则在 `Proto.WriteSnapshot`，三个数在规则集里）：

| 对象 | 规则 |
|---|---|
| 玩家 | 在场的每人每次都写（计分牌公开）。在观看者迷雾里的只留计分牌内容，位置、高度、朝向、护盾写 0。与以前相同 |
| 机器人、怪物 | 只写活着的、观看者阵营看得见的。离观看者不超过 `SnapshotNearRange`（30 米）的每 `SnapshotNearEvery`（2）次快照轮到一次，即每秒 15 次；更远的每 `SnapshotFarEvery`（6）次轮到一次，即每秒 5 次。按实体编号错开，每次快照大小接近。观战者没有位置，全部按“远” |
| 弹道 | 离观看者不超过 30 米的，以及他自己发出的、锁定他的，每次都写。观战者全收 |
| 事件 | 命中事件只发给当事人，其余公开。与以前相同 |

近处取每秒 15 次的理由：客户端显示别人本来就延后两个快照做插值，隔一次发一次仍然每次都有两个样本可插。三个数都是占位，可以在规则集里改；`SnapshotNearEvery = 1` 就是每次都发。

**没有变的**：输入消息 `CInput`、`CPing / SPong`、`CLeave`、`CJoin`、`SRemoved`、`SFull`、`SEvents` 的外层、运动状态的 81 字节。

## 4. 基线前后对照（第 1 部分）

八角笼，20 局 × 300 秒。“前”是 `baseline/2026-12-09-botbattle-after-respawn-reset.txt`，“后”是新基线 `baseline/2026-12-09-botbattle-after-body-height.txt`。第 2、3、4 部分之后的输出都与“后”逐字相同。

| 武器 | 击杀 | 死亡 | K/D | 每分钟伤害 | 命中 | 被闪避 % | 终结技 1/2/3 层 | 造成硬直 | 平均秒 | 被拒 | 被硬直 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 步枪 | 359 → 331 | 197 → 190 | 1.82 → 1.74 | 912 → 880 | 5651 → 5499 | 5.2 → 5.5 | — | — | — | — | 547 → 579 |
| 剑 | 349 → 378 | 453 → 456 | 0.77 → 0.83 | 870 → 901 | 2119 → 2189 | 3.6 → 3.9 | 48/426/101 → 36/429/93 | — | — | — | 813 → 833 |
| 激光 | 125 → 124 | 282 → 279 | 0.44 → 0.44 | 411 → 413 | 13528 → 13518 | 6.5 → 6.6 | — | 578 → 579 | 0.47 → 0.48 | 67 → 67 | 491 → 490 |
| 榴弹 | 343 → 349 | 176 → 181 | 1.95 → 1.93 | 907 → 930 | 2885 → 2961 | 4.4 → 4.5 | — | 2357 → 2422 | 0.30 → 0.31 | 185 → 190 | 495 → 502 |
| 锤 | 365 → 363 | 433 → 439 | 0.84 → 0.83 | 802 → 791 | 1317 → 1300 | 5.0 → 5.0 | 61/241/47 → 64/242/42 | 137 → 137 | 0.76 → 0.73 | 11 → 10 | 726 → 734 |

总击杀 1541 → 1545。这组数字与第 2b 步试做时记录的完全一样。任何一处判定差别都会让之后的对局走向分叉，所以单行的升降不能解读为“身高变化对这把武器的影响”。

## 5. 带宽

**八角笼**（联网测试台，8 个客户端，每档 600 秒，每个客户端的平均值）：

| | 下行 kbps | 上行 kbps |
|---|---|---|
| 第 3 部分之前（协议 16） | 55.66 | 5.76 |
| 第 3 部分之后（协议 17） | 69.17 | 5.76 |

多出的 13.5 kbps 主要来自每个玩家每行多 6 字节（编号、标志、单位与阵营各宽 1 字节，三个计分数各宽 1 字节）和每条事件多 6 字节。各档位之间差别不到 0.3 kbps。

**产区**（`server/P0b.Bench --seconds 60`，每个玩家连接的平均 / 最高 / 观战连接，kbps）：

| 场景 | 实体数 | 旧的 `SnapshotWriter`（没有客户端在用） | 真实格式，协议 16（只有玩家） | 真实格式，协议 17 |
|---|---|---|---|---|
| arena-4v4 | 8 | 13 / 13 / 13 | 56 / 56 / 35 | 70 / 70 / 48 |
| zone-4v4 | 238 | 45 / 47 / 72 | 70 / 70 / 48 | 100 / 111 / 78 |
| zone-4v4-200robots | 238 | 334 / 339 / 462 | 178 / 178 / 157 | 323 / 360 / 306 |
| zone-4v4-400robots | 468 | 645 / 679 / 888 | 227 / 227 / 205 | 425 / 634 / 479 |

读这张表要注意三点：

- 第一列量的是已删除的格式（每实体 8 字节，不带玩家自己的状态与事件），当时 P0b 报告的带宽就是它。
- 第二列是这一步之前真实客户端实际收到的：快照里没有机器人与怪物，所以数字小，客户端也画不出它们。
- 后两列的压测场景打开了 `DynamicJoin`（玩家经握手入场），与第一列的开局方式不同，对局走向不完全一样。

zone-4v4-400robots 是“超出目标的加压场景”：400 台机器人被摧毁后 3 秒重新上场，全部挤在场地中央。调参时量过它的构成：把近处范围设为 45 米、每次都发时，一名玩家平均每次快照有 189 个实体和 31 发弹道，761 kbps。改为现在的 30 米、每秒 15 次后是 425 kbps。同一场景下试过的其他取值：

| 近处范围 | 近处每几次发一次 | 平均 / 最高 kbps |
|---|---|---|
| 45 米 | 1 | 761 / 1102 |
| 30 米 | 1 | 606 / 989 |
| 30 米 | 2（现在的取值） | 425 / 634 |
| 25 米 | 2 | 399 / 595 |
| 30 米 | 3 | 365 / 515 |

观战连接的 479 kbps 里大约一半是弹道（观战者收全场的弹道，每秒 30 次）。

## 6. 测试变更与新增清单

测试总数 195 → 207。没有新增 `WithoutWindup()` 的用法。

### 改动的现有测试

| 测试 | 改动 | 性质 |
|---|---|---|
| `HitPathTests.SegmentGeometryUsesBodySizeAndHitPadFromTheRuleSet` | 断言“打不中”的探测高度由 1.9 改为 `BodyHeight + ProjectileHitPad + 0.05`（2.0）；注释改为新定义 | 已授权 |
| `MotorStateTests`（第 89 行的注释） | “协议版本 15 的长度”改为“玩家运动状态在线上的长度” | 已授权 |
| `HitPathTests.EveryRuleSetUsesTheOctagonHitPathAndItsNumbers` | 一条断言里的 `oct.BodyCenter == r.BodyCenter && oct.BodyHalf == r.BodyHalf` 改为 `oct.SightHeight == r.SightHeight && oct.BodyHeight == r.BodyHeight` | **授权清单之外**。`BodyHalf` 已不存在，不改无法编译；第 2b 步列出的 6 处引用修改里有它。请确认 |
| `SphereTests.RoofedCoverOnTheSphereSheltersFromAbove` | 期望值表达式里的 `Terrain.BodyTop` 改为 `s.Rules.BodyHeight`（同为 1.8） | 改名 |
| `WeaponTests`（2 处）、`NonPlayerHitTests`（1 处）、`NonPlayerStaggerTests`（1 处） | 算仰角时的 `Rules.BodyCenter` 改为 `Rules.SightHeight` | 改名 |
| `SimTests.EnemyBehindWallIsHiddenAndLeftOutOfSnapshot` | 原来只测被删除的 `SnapshotWriter`，按字节数断言（被挡住后少 8 字节；观战者的字节数不变）。移到真实格式后改为按内容断言：看得见时带着敌人的位置；被墙挡住后那一行标为迷雾，位置、高度、朝向、护盾都是 0；观战者照样看得见位置 | 按原意移植，断言改写 |
| `SimTests.SameSeedGivesIdenticalMatch`（辅助函数 `Run`） | `MatchInstance` 换成 `ArenaHost`。断言不变 | 换宿主 |
| `SimTests.WorstCaseScenarioActuallyFieldsAllRobotsAndFights` | 同上；击杀数由 `m.Log.CountByType` 改读 `m.EventCounts`；原来附带的 1 个观战连接去掉（它只用来计字节）。断言不变 | 换宿主 |
| `SimTests.TickDoesNotAllocate` | `MatchInstance` 换成 `ArenaHost`，8 个席位各接一个经握手入场的连接（为此打开 `DynamicJoin`），tick 里包含给每个连接写真实格式的快照。阈值不变（每 tick 少于 256 字节） | 换宿主，覆盖面比原来大 |
| `ArenaTests.BotsFightInThePublicArena` | `MatchInstance` 换成“模拟 + 事件日志 + 机器人玩家”的直接循环。它用的是去掉前摇的规则集，新的宿主会拒绝被改过的规则集，所以不走宿主。断言不变 | 换写法 |

### 新增的测试

| 测试 | 验证什么 |
|---|---|
| `HitPathTests.BodyHeightIsOneRuleSetNumberUsedByBothTheHitVolumeAndTheTerrain` | 身高 1.8、视线 0.8；纵向命中范围是脚底到脚底加身高，上下各放宽余量；改规则集里的这一个数，命中范围与地形的头顶净空都跟着变 |
| `WireTests.EventCountersAreSizedFromTheEventEnum` | 两处事件计数数组的长度等于事件类型的个数 |
| `WireTests.SnapshotCarriesEveryEntityOfABigMatchWithIdsAbove255` | 468 个实体的对局：连续 6 次快照里，一直活着的每个机器人与怪物（超过 255 个，编号超过 255 的超过 100 个）都出现，种类、单位、阵营、位置、高度、朝向、护盾、硬直与模拟一致；玩家每次都在；对一名玩家，近处的每 2 次出现一次，迷雾里的从不出现 |
| `WireTests.ClientHasRobotsAndMonstersAfterSnapshotsAndForgetsTheDestroyed` | 真实的 `ArenaHost` 对真实的 `ClientCore`：客户端的实体总数等于服务器的；活着的机器人与怪物都在客户端里，位置在允许的滞后之内；被摧毁的在当个 tick 就从客户端消失 |
| `WireTests.PositionsAndExplosionsAreExactNear760MetresOnA768MetreMap` | 768 米场地上，760 米附近的实体位置与一次真实的榴弹爆炸，经真实格式往返后误差不超过一格（约 1.2 厘米）；事件的编号字段不截成 8 位，−1 读回 −1，1024 米范围装得下；装不下的值抛异常 |
| `WireTests.TerrainOfA768MetreMapArrivesInChunksAndIsIdentical` | 768 米的位图（22 万字节）分成多片发出、收齐后逐格相同；片接不上时抛异常；长度不对的位图抛异常 |
| `WireTests.HandshakeProblemsGetAnExplicitRejectionTheClientCanShow` | 版本不符、非法单位（怪物、机器人、不存在的编号）、不存在的阵营、观战者入场时报非法单位、截短的握手、不认识的消息，各自得到明确的拒绝或记数；正常握手照常入场，名字取前 16 个字符 |
| `WireTests.ClientReadPathFailsLoudlyOnMessagesThatDoNotFitTheProtocol` | 握手回复、地形、快照在各个位置截短，或多出一个字节，客户端都抛异常并说明消息类型与长度；不认识的类型、空消息、握手之前的地形、超出实体总数的编号同样抛异常 |
| `WireTests.EveryRuleSetHasOneNameAndIsBuiltByThatName` | 名字不重复；每个造规则集的函数都登记在名单里；不认识的名字抛异常并列出认识的名字 |
| `WireTests.FirstDifferenceSeesEveryFieldIncludingTablesAndZones` | 规则集比较能看出标量、武器表、单位表、区域、地形模板、运兵舱兵种、阵营关系表里的改动 |
| `WireTests.ClientBuildsExactlyTheServersRuleSetForEveryRuleSet` | 10 个规则集，各取默认值与“6 个因局而变的量全部改掉”两种：客户端收到的规则集与服务器的逐字段相同，场地形状与地形也相同 |
| `WireTests.HostRefusesARuleSetTheClientCouldNotRebuild` | 改了别的字段的规则集、没有登记名字的规则集，宿主不开局并指出原因；客户端收到不认识的规则集名字时抛异常 |

其中“被摧毁的当场消失”这一条做过反向核对：临时去掉 `ClientCore` 里的那一行，该测试失败；恢复后通过。

## 7. Unity 客户端改动逐条清单

三个文件，行号是改完之后的。**都没有经过 Unity 编译。** 做过的唯一检查：把这三个文件放进一个临时的 .NET 工程编译，除了“找不到 Unity 的类型”之外没有别的错误（即没有语法错误，但对 Unity 类型的用法没有验证）。

### `P0cApp.cs`

| 行 | 改动 |
|---|---|
| 36 | 接收缓冲 `new byte[65536]` 改为 `new byte[Proto.MaxMessage]` |
| 46–55 | 8 个动作状态数组原来按 `ClientCore.MaxEntities` 在声明处分配（`readonly`）；改为先分配成长度 0，新增 `SizeAnim(int n)` 按给定长度重新分配 |
| 241–246 | 新增：握手被拒（`core.Rejected != 0 && !core.Welcomed`）时把 `core.RejectText` 放进 `status`，关闭连接，转到 `Phase.Lost` |
| 259 | 握手完成、进入对局的那一处新增一行 `SizeAnim(core.EntityCount);` |
| 416、456、615 | `core.Rules.BodyCenter` 改为 `core.Rules.SightHeight`（3 处） |
| 423、565、616、742、930、934 | 循环上限 `ClientCore.MaxEntities` 改为 `core.EntityCount`（6 处） |
| 591–598 | 画实体的循环里新增一段：不是玩家的实体调 `view.DrawUnit(…)`，硬直时调 `view.DrawStun(…)`，然后 `continue` |
| 679–685 | 击杀播报只播报玩家被击杀（查被击杀者的 `Kind`）。不加的话，成百上千的机器人与怪物会把这一栏刷满 |
| 690 | 爆炸位置由 `(e.C >> 16) / 100f … (e.C & 0xFFFF) / 100f` 改为 `e.X … e.Z` |
| 896 | 观战提示那一行：入场请求被拒时显示 `c.RejectText` |
| 930、937 | 计分牌的两个循环只算玩家（加 `Kind == EntityKind.Player`）。不加的话，野怪阵营会让计分牌变成四队，机器人会出现在计分牌里 |

### `ArenaView.cs`

| 行 | 改动 |
|---|---|
| 455–471 | 新增 `DrawUnit(位置, 朝向, 种类, 阵营, 单位, 护盾比例, 半径)`：一个带朝向的方块加护盾条。机器人用偏灰的阵营色，远程的比近战的高；怪物用紫色、护盾条用红色。占位画法 |

### `NetSocket.cs`

| 行 | 改动 |
|---|---|
| 5 | 新增 `using StarStaker.Sim.Net;` |
| 28、46 | 网页版：`P0cWs_Recv`、`P0cRtc_Recv` 返回负数（消息比缓冲长）时抛 `ProtocolException`。以前当作“没有消息” |
| 85–88、101–104 | 编辑器与桌面版：发送、接收两处的 `catch { }` 各改为四条：取消、连接已释放、`WebSocketException` 三种是预期情况；其余的 `UnityEngine.Debug.LogException` |
| 90 | 接收缓冲 `new byte[65536]` 改为 `new byte[Proto.MaxMessage]` |
| 95 | 分片未结束的消息（比缓冲长）：由 `continue` 改为抛 `ProtocolException` |
| 123–125 | `Receive`：消息比调用方的缓冲长时抛 `ProtocolException`。以前截断 |

需要在 Unity 里看的：能否编译；八角笼里的表现与之前相同；握手被拒时菜单上出现原因；`Editor/P0cTools.cs` 没有改，它启动服务器用的 `--arena` 取值没有变。

## 8. 验证记录

环境：.NET SDK 8.0，`dotnet build -c Release --no-incremental`。下面是第 4 部分之后的输出；第 1、2、3 部分之后各跑过一遍，结果见本节末尾的表。

### 门 1 测试

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release --no-build
Passed!  - Failed:     0, Passed:   207, Skipped:     0, Total:   207, Duration: 4 s - P0b.Sim.Tests.dll (net8.0)
```

`server/` 下 `StarStaker.Server`、`P0b.Bench`、`P0c.NetBench`、`P1e.BotBattle` 都是 0 警告 0 错误。

### 门 2 机器人对战

```
$ cd server/P1e.BotBattle && dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp/p4/bb | grep -v '^saved' \
    | diff ../../docs/reports/baseline/2026-12-09-botbattle-after-body-height.txt -
（无输出，退出码 0）
```

```
bot battle | arena octagon | 20 matches x 300 s
weapon    slots  kills deaths   K/D  dmg/min   hits dodged% | finishers 1/2/3 layers | staggers  avg s  refused | was staggered
rifle        32    331    190  1.74      880   5499     5.5 |      0      0      0  |        0   0.00        0 |      579
sword        32    378    456  0.83      901   2189     3.9 |     36    429     93  |        0   0.00        0 |      833
laser        32    124    279  0.44      413  13518     6.6 |      0      0      0  |      579   0.48       67 |      490
grenade      32    349    181  1.93      930   2961     4.5 |      0      0      0  |     2422   0.31      190 |      502
hammer       32    363    439  0.83      791   1300     5.0 |     64    242     42  |      137   0.73       10 |      734
```

### 门 3 联网测试台

`cd server/P0c.NetBench && dotnet bin/Release/net8.0/P0c.NetBench.dll --out /tmp/p4/net`（8 个客户端，每档 600 秒虚拟时间）。

| 档位 | 校正/分钟 | 超过 50 厘米/分钟 | 出手数 | 出手争议 % | 下行 kbps | 上行 kbps | 击杀 |
|---|---|---|---|---|---|---|---|
| T0 无 | 0 | 0 | 2354 | 0.265 | 69.171 | 5.76 | 177 |
| T1 20ms 0% | 0 | 0 | 2305 | 0.905 | 69.145 | 5.76 | 185 |
| T2 80ms 0.5% | 0 | 0 | 2413 | 2.338 | 69.297 | 5.76 | 180 |
| T3 150ms 1% | 0 | 0 | 2383 | 4.642 | 69.199 | 5.759 | 174 |
| T4 250ms 3% | 0 | 0 | 2438 | 13.821 | 69.396 | 5.758 | 165 |
| T5 400ms 5% | 0.013 | 0 | 2768 | 33.396 | 69.425 | 5.757 | 156 |

### 各部分之后的门

| | 测试 | 机器人对战 | 校正/分钟 T0–T4 / T5 | T0 下行 kbps |
|---|---|---|---|---|
| 第 1 部分之后 | 196 通过 | 存为新基线 | 0 / 0.013 | 55.658 |
| 第 2 部分之后 | 196 通过 | 与新基线逐字相同 | 0 / 0.013 | 55.658 |
| 第 3 部分之后 | 203 通过 | 与新基线逐字相同 | 0 / 0.013 | 69.172 |
| 第 4 部分之后 | 207 通过 | 与新基线逐字相同 | 0 / 0.013 | 69.171 |

第 1 至第 4 部分之后，联网测试台的出手数、争议率、击杀数每一格都相同（第 1 部分相对第 2b 步有变化，因为命中范围变了：例如 T0 出手 2311 → 2354）。

### 额外做的

- **真实的 WebSocket 端到端**：本机启动 `StarStaker.Server`，用 `P0c.NetBench --connect ws://127.0.0.1:…/ws` 接入，四种场地各一次。

  ```
  connected: True  entity 7  faction 1  rules public-arena      inputs 239  snapshots 240  corrections 0 (large 0)   RESULT: OK
  connected: True  entity 15  faction 3  rules shell-arena      inputs 149  snapshots 150  corrections 0 (large 0)   RESULT: OK
  connected: True  entity 15  faction 3  rules mini-planet      inputs 149  snapshots 150  corrections 0 (large 0)   RESULT: OK
  connected: True  entity 7  faction 1  rules cylinder-arena    inputs 149  snapshots 149  corrections 0 (large 0)   RESULT: OK
  ```

  `/status` 返回 `"protocol":17 … "badMessages":0`。这条路径以前的报告里一直是未验证项。没有测不可靠通道（`--rtc`）。
- 联网测试台的 `--shell`、`--planet`、`--datagram` 各 200 秒：三种模式六个档位的校正次数全部为 0。
- `P0b.Bench --seconds 60`：六个场景全部 PASS（P99 tick 最高 1.8 毫秒），带宽见第 5 节。

所有工具的输出都写到 `/tmp`，仓库里没有生成结果文件。

## 9. 未做与未验证项

1. **Unity 侧没有编译，也没有运行。** 第 7 节的每一条都需要在 Unity 里核对。真实浏览器、WebRTC 不可靠通道都没有测。
2. **没有 768 米的规则集，所以没有“768 米场地 + 真实宿主 + 真实客户端”的整场运行。** 768 米的验证在编解码这一层：实体位置、爆炸事件、地形分片各有测试，用的是真实的读写函数。整场运行要等 PvE 规则集（下一步）。大对局的整场运行是在 200 米、468 个实体的 zone-4v4-400robots 上做的。
3. **产区的规则集默认不是“随时加入”**：开局时所有席位已经在场，联网客户端只能观战。压测与测试是通过 `MatchParams.DynamicJoin = true` 让玩家经握手入场的。真实服务器的 `--arena` 仍只接受 octagon、shell、planet、cylinder 四个词，没有办法指定产区规则集或打开随时加入。
4. **近处的机器人与怪物每秒 15 次**对“打机器人、打怪物”的出手争议率有没有影响，没有量：联网测试台里没有机器人和怪物。
5. **远处的单位每秒 5 次，画面上是一跳一跳的**，客户端没有做额外的平滑。俯视视角下 30 米以外大多在画面之外；第一、第三人称看得到。
6. **不可靠通道上的大快照**：468 个实体的观战快照有几千字节。WebRTC 数据通道对单条消息的长度限制因实现而异，没有验证。
7. **这一步没有碰的静默处理**（都在审查报告 M-14 里）：服务器 `WsOutbox.Send` 在队列超过 2048 条时丢弃消息（现在如果丢的是地形分片，客户端会抛异常）；`SendUnreliable` 与发送任务里的 `catch { }`；输入队列满时丢最旧的；`FindFree` 找不到空位时返回原点；`P0cApp` 里对单位编号的 `Mathf.Clamp`；`NetSocket.Close` 里的两个 `catch { }`。
8. **掩体高度**（M-09 的另一半）：圆筒场地的客户端仍有一行 `if (Shape.Shell) Terrain.CoverHeight = Terrain.RoofTop;`。模板名的硬编码已经去掉，这一行没有动。新测试核对了每个规则集下两边的掩体高度相同。
9. `Terrain.BodyHeight` 是从规则集抄来的一份（与 `SightHeight` 同样做法，按第 2b 步的方案）。不经 `Simulation` 或 `ClientCore`、直接 `new Terrain` 的代码拿到的是 0。
10. 运动状态里按线上宽度截断的计时器（第 1 步报告里说明过）没有动。计分数超过 65535 时停在 65535。
11. `server/P0b.Bench` 现在的 CPU 数字与以前的 P0b 结果不能直接比：场景打开了随时加入，每个连接写的是真实格式的快照（“快照”一栏的占比因此升高）。
12. 机器人对战、联网测试台、服务器三个工具各自把“场地的词”对应到规则集，共三处，没有合并（见第 10 节第 4 条）。

## 10. 需要负责人裁定的问题

1. **`HitPathTests.EveryRuleSetUsesTheOctagonHitPathAndItsNumbers` 的那条断言**（第 6 节）：`BodyHalf` 相等改成了 `BodyHeight` 相等。授权清单里没有它，但不改无法编译。请确认。
2. **`SimTests.EnemyBehindWallIsHiddenAndLeftOutOfSnapshot` 的断言改写**（第 6 节）：原来断言“少 8 字节”，在真实格式里被挡住的玩家仍有计分牌那一行，所以改成了断言“那一行不带位置”。请确认这符合原意。
3. **因局而变的量里有 `DynamicJoin` 和 `Monsters`。** 加它们是因为压测与测试需要“同一个产区规则集、玩家经握手入场”和“怪物数量不同的同一个规则集”。如果产区、PvE 的规则集本来就应当是随时加入，可以直接在规则集里写定，把 `DynamicJoin` 从这 6 个量里拿掉。
4. **服务器的 `--arena` 要不要改成直接接受规则集的名字**（`public-arena`、`shell-arena`、`zone-4v4` 等）。这样三个工具里的对应关系可以去掉，产区规则集也能用真实服务器跑。代价是 Unity 菜单脚本 `Editor/P0cTools.cs` 里传的词要跟着改，这一步没有动它。
5. **近处范围 30 米、近处每秒 15 次、远处每秒 5 次**这三个数是占位。425 kbps（400 台机器人挤在一起的加压场景）能不能接受，要不要再压，请定一个目标。可以再压的地方：近处改为每秒 10 次（365 kbps）；弹道不必每次都发；机器人与怪物的单位、阵营两个字节是不变的，可以只在第一次出现时发。后两项会让格式变复杂，这一步没有做。
6. **位置超出场地范围时贴到边上**（量化的定义域是 0 到场地边长）。NaN 会抛异常，越界不会。如果希望越界也抛异常，改一处即可，但服务器会因为某个实体被挤出场外而停下。
7. **规则集比较用了反射**（只在服务器开局时跑一次，客户端不用）。如果核心里不允许反射，可以改为“宿主只接受名字和 `MatchParams`，自己造规则集”，同样杜绝被改过的规则集，但现有直接传规则集对象的调用处都要改。
8. **联网测试台的 `--range` 选项删掉了**（它只改服务器一侧的步枪射程）。如果还需要不同射程的对比，应当做成一个有名字的规则集或加进 `MatchParams`。

## 11. 下一步建议

1. 在 Unity 里编译并跑一遍八角笼，核对第 7 节。
2. 地形：高度场、水位、坡度进 `Terrain`（审查报告 H-07），非玩家的移动与视线改走带高度的那一套（M-11）。位图传输到时候换成“模板名 + 种子 + 差异”，分片的那一处可以保留给差异。
3. PvE 规则集（768 米、最多 4 名玩家、随时加入）登记进 `MatchRuleSet.Names`。有了它就能补上第 9 节第 2 条的整场运行，并在联网测试台里放进机器人与怪物，量第 9 节第 4 条。
4. 单位与武器按名字解析、`UnitDef` 带种类与“玩家可选”（M-07）。做完后客户端可以从单位表推出实体种类与画法，`DrawUnit` 里按单位编号选高度的那一行也能去掉。
5. 第 9 节第 7 条里的静默处理，随传输层一起清理。
