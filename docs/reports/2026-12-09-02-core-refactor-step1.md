# 2026-12-09-02 模拟核心重构第 1 步（MotorState 单一定义；命中对所有实体生效）

- 依据：`docs/reports/2026-12-09-01-core-code-review.md` 的 H-02（本报告称 R1）、H-01（R2）、L-01（R3）。
- 范围：只做这三项。地形、PvE、协议容量、删除第二套序列化都没有动。
- 没有执行 git 提交。备份 `backups/core-2026-12-09-pre-refactor.tgz` 没有动过。
- 行号以本次改完后的文件为准。

## 1. 结论

1. 三道门全部通过：测试 161 个全过（原有 133 个加新增 28 个）；机器人对战基线与重构前逐字相同；联网测试台六档网络条件的校正次数与重构前相同。
2. R2 的怀疑属实，但不是全部武器。重构前在公共八角笼规则（弹性命中开启）下，**剑（轻击、带突进的轻击、重击）、锤（轻击、蓄力重击）、激光（光束、横扫）、俯仰交给服务器的榴弹**打不到怪物也打不到机器人；**步枪和手动给俯仰的榴弹爆炸**本来就打得到。现在十种出手对两种靶子全部命中。
3. R1 做完了结构部分；漂移问题修掉一部分。**复活时有 13 个字段（6 组）仍然带过死亡**，包括任务点名的“待生效的硬直”。原因：逐组试过，清掉其中任何一组都会改变机器人对战基线，按任务要求停在这里，等负责人裁定（第 6 节第 1 条）。
4. 线上格式逐字节未变，`Proto.Version` 仍是 15。
5. 现有测试的断言一条没改。10 个现有测试文件里有 390 处把 `E[i].字段` 改写成 `E[i].M.字段`，这是 `Entity` 改结构后编译必需的改名，除此之外这些文件没有别的差异（已用脚本核对，见第 4 节）。

## 2. 改动摘要

### R1 玩家运动状态只有一份定义

| 改了什么 | 位置 | 为什么 |
|---|---|---|
| `Entity` 里与 `MotorState` 同名的 38 个字段全部删除，换成一个 `public MotorState M`。位置、速度、朝向、高度对所有实体都在 `M` 里，非玩家单位只用这四个 | `Simulation.cs:8-36` | 原来同一状态在结构体和 `Entity` 里各有一份 |
| 删除 `GetMotor`（逐字段取出）和 `StepPlayer` 里的逐字段写回；`PlayerMotor.Step` 直接改 `E[i].M` | `Simulation.cs:691-697` | 取出与写回是 7 处手工同步里的两处 |
| 新增 `Proto.WriteMotor` 与 `Proto.ReadMotor`，是运动状态上线的唯一写法和唯一读法；服务器写快照、客户端读快照改为调用它们 | `Protocol.cs:22-55`；`ArenaHost.cs:318`；`ClientCore.cs:282` | 原来两边各有一份对称的字段清单 |
| 新增 `MotorState.Same`，校正时唯一的比较函数：位置与高度允许 5 厘米误差，其余 36 个字段必须相等 | `Motor.cs:40-63`；`ClientCore.cs:370` | 原来的比较写在 `Reconcile` 里，除位置和高度外只比 21 个字段 |
| `ResetPlayerCombatState` 改为“整个换成新的 `MotorState`，只留位置、朝向、飞行等级，并重新给安全区无敌”；复活改为调用它 | `Arena.cs:58-70`；`Simulation.cs:396-411、424` | 原来入场/换地形一份清单、复活另一份清单；现在只有一个复位函数，以后加字段不用回来改 |

### R2 命中对任何实体生效

| 改了什么 | 位置 | 为什么 |
|---|---|---|
| 位置历史（延迟补偿用）从“每个玩家席位一份”改为“每个实体一份”；`PastPos` 的参数从席位号改为实体号 | `Simulation.cs:112-117、159-160、903-927` | 原来只有玩家有历史，所以带回退的判定只能遍历玩家 |
| `FireSweep`、`RayTargetRewound`、`MeleeTargetRewound`、`SegmentHitShell`、`SegmentHitRewound` 的候选从“玩家席位”改为“全部实体” | `Simulation.cs:790、929、969、1206、1228` | 这五个函数原来都是 `for (q < SlotEntity.Length)` |
| 删掉 `SegmentHitRewound` 末尾“非玩家再走一遍不回退的判定”的补丁分支 | 原 `Simulation.cs:1275-1279` | 候选已包含全部实体，补丁分支成了第二条路径 |
| 删掉没有调用方的三参数 `PastPos` 重载 | 原 `Simulation.cs:926` | 审查 L-02 列出的死代码，正好在改动的函数旁边 |

没有新增第二条路径，也没有删除任何一条命中管线。对只有玩家的规则集，候选顺序与原来相同（席位号与实体号同序），所以结果不变，基线验证了这一点。

### R3

`NetSocket.cs:136、143` 的 `public const bool IsWeb` 改为 `public static readonly bool IsWeb`，与 `p0a` 包的 `WebBridge` 一致。`packages/com.starstaker.p0c` 里只改了这两行。`WebEnv.IsWeb` 只有 `P0cApp.cs:134、962` 两处 `if` 在用，都不要求常量。

### 影响到的文件

- 核心：`Simulation.cs`、`Motor.cs`、`Arena.cs`、`Net/Protocol.cs`、`Net/ArenaHost.cs`、`Net/ClientCore.cs`；`Contracts.cs`、`Controllers.cs`、`MatchInstance.cs` 只有 `.M.` 改名。
- 客户端包：`packages/com.starstaker.p0c/Runtime/NetSocket.cs`（两行）。
- 测试：新增 `NonPlayerHitTests.cs`、`MotorStateTests.cs`；10 个现有文件只有 `.M.` 改名。
- `server/` 下的工具源码没有改。Unity 侧代码不直接访问 `Entity` 字段、`GetMotor`，检索结果为 0，所以不需要跟着改。

## 3. 修掉的不一致

| 编号 | 原来 | 现在 | 对玩法的影响 |
|---|---|---|---|
| 1 | 校正比较漏了 `InvulnLeft、DashFloat、FlipInvert、WindHeavy、WindLunge、WindLungeTarget、PendStaggerSeq`，以及 `Vel、Facing、DashDir、DashSpeed、VelY、PeakY、DashVelY、WindLungePitch` | 38 个字段全部参与比较 | 只影响客户端：这些字段与服务器不一致时，客户端现在会回到服务器状态重放。服务器结果不变。正式配置下联网测试台只有一个数字变了一个样本（第 4 节） |
| 2 | 复活不清前摇（`WindLeft` 及随它保存的 `WindHeavy、WindLunge、WindLungePitch、WindLungeTarget`） | 清 | 没有安全区无敌的规则集（`arena-4v4`、`zone-4v4` 等）里，死前按下的那一击不再在复活后打出来。公共八角笼里安全区无敌本来就会顺带清掉前摇，所以基线不变 |
| 3 | 复活不清硬直次数与免疫期（`StaggerCount、StaggerImmuneUntil`） | 清，与入场一致 | 公共八角笼复活要 10 秒，免疫期和次数到那时本来就过期了；复活 5 秒的规则集里会有差别 |
| 4 | 复活不清激光聚焦与光束显示（`FocusTicks、FocusTarget、BeamUntilTick`）、`FlipInvert`、`Target` | 清 | 基线不变。`FlipInvert` 只在壳体场地有意义：原来按着“升”死掉，复活后升降会反向直到松手 |
| 5 | 入场、换地形不清 `DashDir、DashSpeed、PendStaggerSeq、WindHeavy、WindLunge、WindLungePitch、WindLungeTarget、FlipInvert` | 清 | 前七个只在对应的计时器大于 0 时才被读取，而计时器本来就清了，所以没有可见差别；`FlipInvert` 同上 |
| 6 | 带回退的弹道判定里玩家目标永远优先于非玩家目标 | 按弹道上的先后取最近的 | 只影响“弹性命中关、延迟补偿开、场上有非玩家”的组合，现有规则集里没有 |

**没有修的**：复活时仍带过死亡的 13 个字段，见第 6 节第 1 条。

## 4. 新增测试

`tests/P0b.Sim.Tests/NonPlayerHitTests.cs`：10 个用例，各对怪物和机器人跑一遍，共 20 个。规则集是 `PublicArena()` 原样（弹性命中开、带前摇，没有用 `WithoutWindup`），只改了三处数据好让靶子站着不动：空地形模板、放一只怪物和一台敌方机器人、野怪阵营不主动攻击别人。出手时带画面时间（两个 tick 之前），所以走的是带回退的路径。

| 用例 | 重构前 | 重构后 |
|---|---|---|
| `SwordLightHitsNonPlayer` | 失败 ×2 | 通过 |
| `SwordLightWithLungeHitsNonPlayer` | 失败 ×2 | 通过 |
| `SwordHeavyHitsNonPlayer` | 失败 ×2 | 通过 |
| `HammerLightHitsNonPlayer` | 失败 ×2 | 通过 |
| `HammerChargedHeavyHitsNonPlayer` | 失败 ×2 | 通过 |
| `LaserBeamHitsNonPlayer` | 失败 ×2 | 通过 |
| `LaserSweepHitsNonPlayer` | 失败 ×2 | 通过 |
| `GrenadeAutoAimHitsNonPlayer`（俯仰交给服务器） | 失败 ×2 | 通过 |
| `RifleHitsNonPlayer` | 通过 ×2 | 通过 |
| `GrenadeBlastHitsNonPlayer`（手动俯仰） | 通过 ×2 | 通过 |

步枪原来就能打到，是因为瞄不中非玩家时弹道不锁定，退回到不补偿的线段判定，而那条判定用空间网格，包含所有实体。手动俯仰的榴弹同理，爆炸本来就遍历全部实体。

`tests/P0b.Sim.Tests/MotorStateTests.cs`：8 个。字段清单用反射从 `MotorState` 取，所以以后加了字段而漏改读写、比较、复位中的任何一处，测试会指出是哪个字段。

| 用例 | 检查什么 |
|---|---|
| `MotorStateHasFields` | 反射确实取到了字段（防止测试空转） |
| `EveryFieldSurvivesTheWireOnItsOwn` | 每个字段单独写出再读回，值不变，也不串到别的字段 |
| `AllFieldsSurviveTheWireTogetherAndTheSizeIsUnchanged` | 全部字段一起往返；长度固定为 81 字节（协议版本 15 的长度） |
| `ReconcileComparisonNoticesADifferenceInAnyField` | 任何一个字段不同，`Same` 都返回不一致 |
| `ReconcileComparisonToleratesSmallPositionErrorOnly` | 位置误差 5 厘米以内算一致，超过不算 |
| `TerrainRotationResetsEveryMotorFieldExceptPositionFacingAndFlight` | 换地形后除位置、朝向、飞行等级、安全区无敌外全部回到初始值 |
| `RespawnUsesTheSameResetAsJoining` | 复活后同上；13 个待裁定字段不在检查之列，测试里有一张表列着它们 |
| `RespawnDoesNotResumeAWindupFromBeforeDeath` | 没有安全区无敌的规则集里，死前的前摇不带到复活后 |

对新测试做过一次反向验证：临时从 `Same` 里去掉 `InvulnLeft`、临时让复活保留 `WindLeft`，对应的 3 个测试立即失败并报出字段名；随后恢复。

## 5. 验证记录

环境：.NET SDK 8.0.134。所有最终结果都在 `dotnet build -c Release --no-incremental` 之后取得。原因：过程中发现一次增量构建没有识别出被恢复的源文件，跑出来的是旧程序；之后凡是作为结论的数字都强制完整重建后重跑。

### 门 1 测试

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release --no-build
Passed!  - Failed:     0, Passed:   161, Skipped:     0, Total:   161, Duration: 4 s - P0b.Sim.Tests.dll (net8.0)
```

重构前先把 `NonPlayerHitTests.cs` 放到备份解出的原始代码上跑（在 `/tmp` 下，不在仓库里）：

```
Failed!  - Failed:    16, Passed:   137, Skipped:     0, Total:   153, Duration: 4 s - P0b.Sim.Tests.dll (net8.0)
   sword light did not hit the Monster        sword light did not hit the Robot
   sword lunge did not hit the Monster        sword lunge did not hit the Robot
   sword heavy did not hit the Monster        sword heavy did not hit the Robot
   hammer light did not hit the Monster       hammer light did not hit the Robot
   hammer heavy did not hit the Monster       hammer heavy did not hit the Robot
   laser beam did not hit the Monster         laser beam did not hit the Robot
   laser sweep did not hit the Monster        laser sweep did not hit the Robot
   grenade auto-aim did not hit the Monster   grenade auto-aim did not hit the Robot
```

现有测试文件的核对：把每个现有测试文件里的 `.M.` 换回 `.`，与备份里的原文件比较，10 个文件全部相同。

另外 `tests/P0a.Core.Tests` 25 个通过；`server/` 下五个工程与两个测试工程全部 0 警告 0 错误。

### 门 2 机器人对战基线

```
$ cd server/P1e.BotBattle && dotnet build -c Release --no-incremental && dotnet bin/Release/net8.0/P1e.BotBattle.dll | grep -v '^saved' > /tmp/after.txt
$ grep -v '^saved' ../../docs/reports/baseline/2026-12-09-botbattle-pre-refactor.txt > /tmp/before.txt; diff /tmp/before.txt /tmp/after.txt
（无输出，退出码 0）
$ cat /tmp/after.txt
bot battle | arena octagon | 20 matches x 300 s
weapon    slots  kills deaths   K/D  dmg/min   hits dodged% | finishers 1/2/3 layers | staggers  avg s  refused | was staggered
rifle        32    324    180  1.80      844   5218     6.0 |      0      0      0  |        0   0.00        0 |      504
sword        32    303    388  0.78      757   1742     4.5 |     80    386    267  |        0   0.00        0 |      757
laser        32    116    261  0.44      381  12722     7.1 |      0      0      0  |      534   0.49       63 |      439
grenade      32    311    176  1.77      819   2603     4.2 |      0      0      0  |     2128   0.30      164 |      411
hammer       32    314    363  0.87      696   1121     4.4 |    139    294    119  |      146   0.72       10 |      697
```

每次运行生成的 `server/P1e.BotBattle/results/p1e_bot_battle_*.csv` 都已删除；该目录里只剩开工前就有的两个文件。仓库根下的 `results/` 没有新增文件。

基线只覆盖八角笼。额外用备份代码和新代码各跑了壳中斗、迷你星球各 6 局 300 秒（`--arena shell`、`--arena planet`，输出到 `/tmp`），两边输出逐字相同。

### 门 3 联网测试台

校正次数由 `ClientCore.Reconcile` 统计（预测位置与服务器相差超过 5 厘米记一次，`NetMetrics.Corrections`），`server/P0c.NetBench` 按每名玩家每分钟汇总。命令：`cd server/P0c.NetBench && dotnet build -c Release --no-incremental && dotnet bin/Release/net8.0/P0c.NetBench.dll --out /tmp/nb_post`（8 个客户端，每档 600 秒虚拟时间，五种武器，弹性命中开）。

| 档位 | 校正/分钟（前→后） | 超过 50 厘米/分钟 | 出手数 | 出手争议 % | 击杀 | 输入欠载 | 输入追赶 |
|---|---|---|---|---|---|---|---|
| T0 无 | 0 → 0 | 0 → 0 | 2480 | 0.711 | 165 | 1 | 0 |
| T1 20ms 0% | 0 → 0 | 0 → 0 | 2382 | 0.658 | 174 | 6 | 0 |
| T2 80ms 0.5% | 0 → 0 | 0 → 0 | 2271 | 2.877 | 174 | 2274 | 2117 |
| T3 150ms 1% | 0 → 0 | 0 → 0 | 2299 | 4.295 | 179 | 6105 | 5906 |
| T4 250ms 3% | 0 → 0 | 0 → 0 | 2336 | 12.64 | 171 | 19672 | 17235 |
| T5 400ms 5% | 0.013 → 0.013 | 0 → 0 | 2626 | 31.006 | 152 | 37327 | 29034 |

- 出手数、争议率、击杀、欠载、追赶、上下行码率（56/6 kbps）前后完全相同。
- T5 的 0.013 是重构前就有的：80 个玩家分钟里 1 次 8 厘米的校正。所以准确的说法是“T0 到 T4 为 0，T5 与重构前相同，不是 0”。
- 整份输出只有一处不同：T2 的“闪避判定一致/不一致”从 57.443% / 6.667% 变成 57.352% / 6.758%，即 1095 次里有 1 次换了栏。原因是第 3 节第 1 条：客户端现在会跟上服务器的 `InvulnLeft`。
- 测试里的 `NetTests`（含“单人在坏网络下一次校正都没有”）全部通过。

同样的前后对比还跑了 `--shell`（同样只有 T2 一个样本的差别）、`--planet`（相同）、`--datagram`（相同），各 200 秒。

`--noelastic`（弹性命中关、玩家互相挤占，只作对照用，不是正式配置）前后不同。这个配置下服务器经常推挤玩家，客户端重放得更勤之后，模拟玩家看到的自身状态不同，做出的操作不同，整局走向随之分叉。用 6 个种子各 600 秒比较：全部档位平均校正 75.6 → 78.3 次/分钟，超过 50 厘米的 0.83 → 0.70，出手争议 15.56% → 15.62%；单个种子的波动（同一档 41 到 112）远大于这个差。把比较函数临时换回原来的 21 个字段后，该配置的输出与重构前逐字相同，说明差别只来自第 3 节第 1 条。

### 其他

- `server/P0b.Bench --scenario zone-4v4-400robots --seconds 60 --parallel 1` 前后各跑两次：平均每 tick 0.46–0.55 毫秒 → 0.53–0.57 毫秒，在两次运行之间的波动范围内，P99 远低于 33.3 毫秒的门槛。该场景的码率从 667 变为 665 kbps，说明对局走向有变化；临时让复活保留第 3 节第 2 到 4 条的字段后回到 667，所以变化只来自复活复位的修正。
- 开工时核对过备份解出的 `packages`、`server`、`tests` 与仓库当时的文件一致，所有“重构前”的数字都是用备份解到 `/tmp/pre` 的代码跑的。

## 6. 需要负责人裁定的问题

**1. 复活时要不要清掉下面 6 组状态。** 现在它们带过死亡，与重构前一样；入场和换地形都会清。代码在 `Simulation.cs:400-410`，是复位之后显式抄回的几行，裁定后删掉对应的行即可（同时更新 `MotorStateTests.cs` 里的那张表）。逐组单独清掉，基线都会变：

| 组 | 字段 | 带过死亡的后果 |
|---|---|---|
| a | `StaggerLeft、PendStagger、PendStaggerSeq` | 硬直中或硬直待生效时死亡，复活后在安全区里继续硬直 |
| b | `ChargeTicks` | 锤蓄力到一半死亡，复活后蓄力值还在，离开安全区松手即打出蓄力重击 |
| c | `GlideLeft、DashDir、DashSpeed` | 闪避滑行中死亡，复活后最多 6 个 tick 朝原方向滑一小段，可能滑出安全区而失去无敌 |
| d | `BurstLeft、Bursting` | 连发窗口内死亡，复活后头 12 个 tick 内开的第一枪算连发（不带前摇、移速更低）。公共八角笼里要先走出安全区才能开枪，很少碰到 |
| e | `DodgeCd` | 闪避冷却不因死亡重置 |
| f | `Momentum、LastAct、ChainLeft` | 势能层数与连招位置不因死亡重置（7 秒不出手会自然清零，但计时只在活着时走） |

a 到 d 看起来是缺陷，e 和 f 更像玩法选择。六组全清时的基线（20 局 × 300 秒）作参考：

```
weapon    slots  kills deaths   K/D  dmg/min   hits dodged% | finishers 1/2/3 layers | staggers  avg s  refused | was staggered
rifle        32    359    197  1.82      912   5651     5.2 |      0      0      0  |        0   0.00        0 |      547
sword        32    349    453  0.77      870   2119     3.6 |     48    426    101  |        0   0.00        0 |      813
laser        32    125    282  0.44      411  13528     6.5 |      0      0      0  |      578   0.47       67 |      491
grenade      32    343    176  1.95      907   2885     4.4 |      0      0      0  |     2357   0.30      185 |      495
hammer       32    365    433  0.84      802   1317     5.0 |     61    241     47  |      137   0.76       11 |      726
```

没有逐组记录各自的数字，只确认了每组单独清都与基线不同。任何一处行为差别都会让之后的对局分叉，所以上表的幅度不等于这些字段本身的影响大小。

**2. 怪物和机器人吃不吃硬直。** `GDD-01-R007` 写“目标统一记录硬直”，`GDD-02-R004.1、R006.3` 写“造成硬直”，`GDD-02-R007.3` 的规则写“命中者进入硬直”、验收写“敌方玩家进入硬直”。都没有说非玩家单位。按任务要求保持只对玩家生效（`Simulation.cs:818-819`）。现状：横扫、爆炸、终结技打到怪物或机器人只造成伤害。要支持的话，非玩家单位需要有硬直状态并让 `UnitBrains` 遵守，是新行为。

**3. 三条命中管线保留哪几条（审查 M-02）。** 本步没有删。现在由规则开关这样选：

| 出手 | 走哪条 | 选择条件 |
|---|---|---|
| 激光光束、激光横扫 | 带回退的即时判定（`RayTargetRewound`、`FireSweep`） | 只看武器的 `Hitscan`；与 `ElasticHit` 无关 |
| 近战（剑、锤） | 带回退的 `MeleeTargetRewound` | `ElasticHit` 为真，或回退量大于 0 |
| 近战（剑、锤） | 不补偿的 `MeleeTarget`（空间网格里最近的敌人，再判距离与角度） | `ElasticHit` 为假且回退量为 0 |
| 直射弹道（步枪） | 弹性锁定（`Proj.Lock`）：出手时用 `RayTargetRewound` 判是否瞄中，瞄中则追踪 | `ElasticHit` 为真且瞄中 |
| 直射弹道（步枪） | 不补偿的线段判定（`SegmentHit`） | `ElasticHit` 为真但没瞄中；或 `ElasticHit` 为假且回退量为 0 |
| 直射弹道（步枪） | 位置回退（`Proj.Rewind` → `SegmentHitRewound`） | `ElasticHit` 为假且回退量大于 0 |
| 榴弹 | 飞行中走不补偿的线段判定，落点爆炸遍历全部实体 | 只看武器的 `ArcGravity`；俯仰交给服务器时用 `RayTargetRewound` 取仰角 |
| 机器人、怪物的攻击 | 近战直接结算；远程走不补偿的线段判定 | 固定 |

回退量：`LagCompMaxMs > 0` 且出手带了画面时间时，等于“当前 tick 减画面 tick”，截到上限；否则为 0。服务器上的机器人玩家不带画面时间，回退量恒为 0。

各规则集的取值：`PublicArena`、`SphereArena`、`PlanetArena`、`ShellArena` 是 `ElasticHit = true`、`LagCompMaxMs = 350`；`Arena`、`ArenaFourWay`、`Raid`、`ZonePvp` 及其变体是 `ElasticHit = false`、`LagCompMaxMs = 0`，全部走不补偿的那条。“位置回退”这条只有测试台的 `--noelastic --lagcomp N` 和两个 `NetTests` 在用。

注意两条近战判定的选法不同：不补偿的那条先取最近的敌人再检查角度，带回退的那条在符合角度的敌人里取最近的。面前有两个敌人时结果可能不同。

**4. 非玩家单位也参与延迟补偿，是否认可。** 为了只留一条路径，现在所有实体都记位置历史，玩家出手时怪物和机器人也回退到出手者当时看到的位置。这与对玩家的做法一致，但属于我的实现选择，规则库没有写。另一种做法是非玩家永远取当前位置，那需要在判定里按实体种类分支。

**5. 第 3 节第 2 到 4 条的复活修正会改变非八角笼规则集的对局走向**（见第 5 节 P0b 的码率变化）。八角笼基线不受影响。如不认可，把相应字段加回 `Simulation.cs:400-410` 的保留清单即可。

## 7. 未做与未验证项

- **Unity 侧没有编译验证。** 本机没有 Unity。`packages/com.starstaker.sim` 的改动用到 `in` 参数和 `ref` 传结构体字段，Unity 支持的 C# 版本可以编译，但没有实际跑过；`NetSocket.cs` 的两行同样没有编译过，CS0162 是否消失没有实测。
- **客户端看不到也预测不了非玩家目标。** 快照只含玩家（审查 H-03），`ClientCore` 的画面判定只遍历 16 个玩家编号。服务器现在能判中怪物，但客户端不会显示它们，出手会被统计成“只有服务器判中”。属于协议容量那一步。
- **弯曲场地上的找敌与视野仍只看玩家**（`NearestHostile`、`AnyViewer` 的壳体分支，`Simulation.cs:478、530`，审查 M-18）。壳体场地里的机器人、怪物因此找不到非玩家目标。任务范围只含命中路径，没有动。
- **性能。** 带回退的判定现在每次出手遍历全部实体，而不是 16 个席位；位置历史每 tick 多记全部实体。468 个实体的场景里没量出超过波动的差别，但那个场景的玩家几乎不走带回退的路径。768 米产区加大量怪物、且弹性命中开启时的开销没有测。
- **线上截断仍在**（`Momentum & 3`、`ChainLeft` 截到 255、`AttackCd` 一个字节）。为保持格式不变原样搬进了 `WriteMotor`。按现有数值不会触发（`ChainLeft` 最大 210，`AttackCd` 最大 72）；一旦数值超过宽度，客户端每个快照都会判为不一致并重放，不会报错。
- **待裁定的 6 组字段没有回归测试**（行为还没定）。
- 审查里与 H-01 同条的另两件事没有做：删除不补偿的 `MeleeTarget`、`SegmentHit`（任务要求本步不删管线），以及让硬直对所有单位生效（第 6 节第 2 条）。
- 没有运行真实 WebSocket 服务器与真实客户端的端到端联通检查（`P0c.NetBench --connect`）。
- `docs/CODING-STANDARDS.md` 指向的 trailink 规范正文不在本机，按任务书里的条目执行。

## 8. 下一步建议

1. 先裁定第 6 节第 1 条。建议 a 到 d 四组清掉，e、f 由玩法决定；清完重跑机器人对战，把新结果存成新的基线文件，旧基线保留。
2. 裁定第 6 节第 2 条之后再做“非玩家硬直”，它和 PvE 的首领、精英行为是同一件事。
3. 做协议那一步（审查 H-03、H-04）时，把非玩家实体放进快照，并把 `ClientCore` 的画面判定候选从固定 16 个改为快照里的全部实体。那之后客户端才能显示和预测对怪物的命中，“只有服务器判中”的统计才有意义。
4. 裁定第 6 节第 3 条。如果只留弹性命中，可以删掉 `Proj.Rewind`、`SegmentHitRewound`、不补偿的 `MeleeTarget`，以及用它们作对照的两个联网测试；两条近战判定选法不一致的问题随之消失。
5. 产区规模下给带回退的判定加空间筛选（按回退上限把查询范围放大），在此之前先量一次开销，确认值得做。
6. 在 Unity 里编译一次，确认 CS0162 消失、核心包无新警告。
