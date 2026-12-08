# 2026-12-09-03 模拟核心重构第 2 步（重生复位、非玩家硬直、命中路径与数值）

- 依据：裁定 PVE-30 至 PVE-35（`docs/design/increments/V0.26.9_pve_match.md` 末尾）；`docs/reports/2026-12-09-01-core-code-review.md`；`docs/reports/2026-12-09-02-core-refactor-step1.md`。
- 范围：模拟核心 `packages/com.starstaker.sim/Runtime`，测试 `tests/P0b.Sim.Tests`，工具 `server/P0c.NetBench`、`server/P1e.BotBattle` 各几行。
- 没有执行 git 提交。`backups/` 没有动过。Unity 侧的两个包（`com.starstaker.p0a`、`com.starstaker.p0c`）没有改动。
- 文中“改动前”的行号指 C 部分开始之前（A、B 做完之后）的文件。

## 1. 改动摘要

1. **A 部分做完。** 重生只走唯一的复位函数，第 1 步留下的 6 组状态不再带过死亡。八角笼基线因此改变，新基线已存档。
2. **B 部分做完。** 怪物和机器人能被硬直，走的是玩家那一个硬直函数、同一份状态、同样的衰减与免疫。B 之后新基线逐字相同。
3. **C 部分做完大半，有一项按任务约定停下了。**
   - 做完的：命中几何只剩一份，服务器判定与客户端预测调同一组函数；近战只剩一条路径；所有规则集默认走八角笼的命中路径；逻辑里的玩法数值移成 61 个有名字的字段（规则集 30、武器 11、运兵舱 1、机器人玩家 19）；单位与武器的编号改为一处命名。C 之后新基线逐字相同。
   - **停下的：`ElasticHit` 开关和它背后的旧弹道判定还在代码里**（1 个开关、`Projectile.Rewind` 字段、`SegmentHitRewound` 函数、服务器与客户端各 1 个分支）。没有任何规则集再用它，但有 3 个现有测试拿它作对照；删掉它就必须改这 3 个测试，而任务规定现有测试不得为此改动。详见第 9 节第 1 条，那里列了删除时的最小改法。
   - **另有一项没法做：身高的两处定义没有合并**（`Terrain.BodyTop = 1.8` 与规则集的 0.8 + 0.9 = 1.7）。原因见第 9 节第 2 条。
4. 三道门在 A、B、C 之后各跑一遍，全部通过。测试 161 → 197 个，全过。联网测试台六档的校正次数与改动前相同（T0 至 T4 为 0，T5 为 0.013）。
5. 线上格式没有变，`Proto.Version` 仍是 15。

## 2. A 部分：重生是个人状态重置（PVE-33）

- `Simulation.UpdateRespawns` 里复位之后抄回 13 个字段的那几行删掉了，玩家重生只调 `ResetPlayerCombatState`。
- “存酒”（`docs/design/current/GDD-03.md` 第 442 行起，A2 增益）在核心里没有实现：在 `packages/com.starstaker.sim/Runtime` 里检索“存酒”、wine、R026 都没有结果。所以这一步没有为它做任何事。代码里留了一句注释：以后实现时，要保留的东西放在增益自己的状态里，不在重生时抄回运动状态。
- 压测用的“机器人、怪物重新上场”（`StressReviveSec`）也改成整个换新运动状态，并清掉硬直次数与免疫期（B 部分让它们有了硬直状态）。

### 基线前后对照（八角笼，20 局 × 300 秒）

旧基线 `docs/reports/baseline/2026-12-09-botbattle-pre-refactor.txt`（保留）；新基线 `docs/reports/baseline/2026-12-09-botbattle-after-respawn-reset.txt`。

| 武器 | 击杀 | 死亡 | K/D | 每分钟伤害 | 命中 | 被闪避 % | 终结技 1/2/3 层 | 造成硬直 | 平均秒 | 被拒 | 被硬直 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 步枪 | 324 → 359 | 180 → 197 | 1.80 → 1.82 | 844 → 912 | 5218 → 5651 | 6.0 → 5.2 | — | — | — | — | 504 → 547 |
| 剑 | 303 → 349 | 388 → 453 | 0.78 → 0.77 | 757 → 870 | 1742 → 2119 | 4.5 → 3.6 | 80/386/267 → 48/426/101 | — | — | — | 757 → 813 |
| 激光 | 116 → 125 | 261 → 282 | 0.44 → 0.44 | 381 → 411 | 12722 → 13528 | 7.1 → 6.5 | — | 534 → 578 | 0.49 → 0.47 | 63 → 67 | 439 → 491 |
| 榴弹 | 311 → 343 | 176 → 176 | 1.77 → 1.95 | 819 → 907 | 2603 → 2885 | 4.2 → 4.4 | — | 2128 → 2357 | 0.30 → 0.30 | 164 → 185 | 411 → 495 |
| 锤 | 314 → 365 | 363 → 433 | 0.87 → 0.84 | 696 → 802 | 1121 → 1317 | 4.4 → 5.0 | 139/294/119 → 61/241/47 | 146 → 137 | 0.72 → 0.76 | 10 → 11 | 697 → 726 |

读法：总击杀从 1368 升到 1541（约多 13%）。最明显的是 3 层终结技大幅减少（剑 267 → 101，锤 119 → 47）：以前势能层数带过死亡，重生后身上还有 3 层；现在要重新攒。这张表与第 1 步报告里“六组全清时的参考数字”逐项相同。

任何一处行为差别都会让之后的对局走向分叉，所以上表的幅度不等于这 6 组状态各自影响的大小，没有逐组测量。

## 3. B 部分：怪物和机器人能被硬直（PVE-34），延迟补偿对它们生效（PVE-35）

| 改了什么 | 位置 | 说明 |
|---|---|---|
| `Stagger` 不再判断“目标是不是玩家” | `Simulation.cs` 的 `Stagger` | 次数、衰减、免疫、清零全是同一段代码；没有第二个函数 |
| 新增 `ActionSeq(e)`：实体的“行动序号” | 同上，`Stagger` 下方 | 硬直约定“从目标稍后的某个序号开始”。玩家的序号是已处理的输入数；机器人与怪物没有输入，序号就是服务器 tick。提前量的算法不变：没有画面延迟信息的（非玩家）提前量为 0，即下一个 tick 开始 |
| 机器人、怪物每 tick 先调 `PlayerMotor.ApplyPending`，硬直中则这一 tick 不索敌、不移动、不出手 | `Simulation.cs` 的 `UnitBrains` 开头 2 行 | 硬直状态用的就是 `MotorState` 里玩家那几个字段（`PendStagger`、`PendStaggerSeq`、`StaggerLeft`） |
| 新生成的实体 `ViewLag = -1`（还没有画面延迟信息） | `Simulation.Spawn` | 原来默认是 0，会被当成“延迟为 0 的玩家”，给 4 个 tick 的提前量 |

行为说明：

- 硬直的时长与玩家相同。例：激光横扫基础 0.6 秒，第一次不衰减，怪物恰好 18 个 tick 不行动（测试断言了这个数）。
- 锤的蓄力重击单独不造成硬直，对玩家如此（现有测试 `ChargeAddsDamageButOnlyFinisherStaggers`），对怪物和机器人也如此。它作为终结技（闪避后直接重击、消耗势能）时才造成硬直。任务要求测“锤的蓄力重击使怪物硬直”，按现有规则只能测终结技的情形；另补了一个“单纯蓄满不硬直”的用例。
- 硬直中的单位仍会被别的单位挤开（玩家互相挤占开启时也是这样）。
- 延迟补偿对非玩家生效在第 1 步之后已经成立，这一步只补了测试：靶子被挪走后，出手者的画面还停在挪走之前，激光和剑都判中；画面是最新的则判不中。

## 4. C 部分

### C1 命中路径

**现在的唯一路径（也就是八角笼今天的做法）：**

| 出手 | 判定 |
|---|---|
| 近战（剑、锤） | `Simulation.MeleeTarget`：正面扇形内、够得着、无遮挡的敌对实体里最近的一个；位置取出手者当时看到的 |
| 激光光束 | `Simulation.AimTarget`：瞄得最准的那个敌对实体；位置同上 |
| 激光横扫 | `FireSweep`：扇形内全部敌对实体；位置同上 |
| 直射弹道（步枪） | 出手时用 `AimTarget` 判是否瞄中。瞄中：弹道锁定目标并追上去（`HitGeometry.Chase`）。没瞄中：弹道直飞，每 tick 用 `SegmentHit` 按各实体此刻的位置判 |
| 榴弹 | 俯仰交给服务器时用 `AimTarget` 取仰角；飞行中用 `SegmentHit`；落点爆炸遍历全部敌对实体 |
| 机器人、怪物的攻击 | 近战直接结算；远程弹道用 `SegmentHit` |

回退量：出手带了画面时间就是“当前 tick 减画面 tick”，截到规则集的上限 `LagCompMaxMs`；没带（服务器上的机器人玩家）为 0，按上一个 tick 结束时的位置判。

**命中几何只有一份**：新文件 `packages/com.starstaker.sim/Runtime/Hit.cs`，静态类 `HitGeometry`，4 个函数。它不认识实体，只吃位置、高度、半径；服务器和客户端各自只负责列举候选。

| 函数 | 服务器调用方 | 客户端调用方 | 原来的重复 |
|---|---|---|---|
| `HitGeometry.Aim` | `Simulation.AimTarget` | `ClientCore.RayTargetOnScreen` | 服务器 `RayTargetRewound` 与客户端各抄一份 |
| `HitGeometry.Melee` | `Simulation.MeleeTarget` | `ClientCore.MeleeTargetOnScreen` | 服务器 `MeleeTargetRewound`、`MeleeTarget` 与客户端共三份 |
| `HitGeometry.Segment` | `Simulation.SegmentHit`、`SegmentHitRewound` | `ClientCore.StepGhosts`、`VisualImpacts` | 服务器 3 份（平面、壳体、带回退），客户端 3 份（平面、壳体、飞向自己的弹道） |
| `HitGeometry.Chase` | `Simulation.StepProjectiles` 的锁定弹道 | `ClientCore.StepGhosts` 的锁定弹道 | 两边各一份 |

**被合并或删除的分支与开关：**

| 项 | 改动前 | 现在 |
|---|---|---|
| 近战选哪条判定 | `Rules.ElasticHit \|\| rewind > 0f ? MeleeTargetRewound(...) : MeleeTarget(...)`（`Simulation.cs:741`） | 只有 `MeleeTarget(i, from, hitY, dir, reach, rewind)` |
| 不补偿的近战 `MeleeTarget`（两个公开重载，先取最近的敌人再查角度） | `Simulation.cs:989-1004` | 删除。除上一行那个分支外没有调用方，测试也没有用到 |
| `MeleeTargetRewound`、`RayTargetRewound` | 两个函数 | 改名为 `MeleeTarget`、`AimTarget`（只剩一条路径，不需要后缀） |
| `SegmentHitShell`（壳体专用的线段判定，带可选回退） | `Simulation.cs:1206-1226` | 删除，并入 `HitGeometry.Segment` |
| 延迟补偿的开关 `Rules.LagCompMaxMs > 0f &&` | `Simulation.cs:725` | 删除。上限为 0 时回退量本来就截成 0，这个判断是多余的 |
| 规则集默认值 `ElasticHit = false`、`LagCompMaxMs = 0` | `Rules.cs` | 默认 `true`、`350`（八角笼的数值，PVE-32）。`PublicArena()` 里单独设置它们的两行删除 |
| 运兵舱兵种的兜底 `defs != null && defs.Length > 0 ? … : (short)3` | `Simulation.cs:321` | 删除。`PodRules.PodUnitDefs` 的默认值就是近战机器人；规则集给了空数组会直接抛异常，不再悄悄换成别的 |
| 客户端 `VisualImpacts` 里手写的线段判定 | `ClientCore.cs:522-526` | 调 `HitGeometry.Segment` |

**还在的开关（没删成，见第 9 节第 1 条）：** `MatchRuleSet.ElasticHit`。现在只在 2 处被读：`Simulation.StepPlayer` 直射弹道那一支、`ClientCore.PredictShot` 对应的那一支（另有 `ViewDelayOverCap` 的提示条件）。它为假时走的旧做法：`Projectile.Rewind` 加 `SegmentHitRewound`。

**弯曲场地的分支没有动**（审查 M-18）：`NearestHostile`、`AnyViewer`、`SegmentHit` 里按 `Shape.Shell` 分的支是“怎么列举候选”的差别（弯曲场地的地面坐标不连续，不能用空间网格），不是在几条命中管线之间选。

### C2 数值移入规则集

全部字段的默认值等于原来的字面量，八角笼基线逐字不变验证了这一点。原来以 tick 为单位、隐含 30Hz 的数改成了秒；测试 `DurationsThatUsedToBeTickCountsGiveTheSameTicksAt30Hz` 断言它们在 30Hz 下换算回原来的 tick 数。

**`MatchRuleSet`（`Rules.cs`）**

| 原位置（改动前） | 原字面量 | 新字段 | 默认值 |
|---|---|---|---|
| `Simulation.cs:983`、`ClientCore.cs:704` | `< 0.5f` | `MeleeArcCos` | 0.5 |
| `Simulation.cs:949`、客户端同一段 | `t < -0.5f` | `AutoAimBehindSlack` | 0.5 |
| `Simulation.cs:1218-1270`（6 处）、`ClientCore.cs:510、760-771`（5 处） | `+ 0.15f` | `ProjectileHitPad` | 0.15 |
| `Simulation.cs:762`、`ClientCore.cs:647` | `2f * 射程 / 弹速`、`2000.0 *` | `LockedShotLifeMul` | 2 |
| `Simulation.cs:762` | `+ 2`（tick） | `LockedShotGraceSec` | 2/30 秒 |
| `Simulation.cs:914` | `< 25f`（5 米的平方） | `RewindTeleportDist` | 5 |
| `ClientCore.cs:433、435` | `< 10f`、`< 100f` | `InterpTeleportDist` | 10 |
| `Simulation.cs:889` | `y + 0.2f` | `BlastLosLift` | 0.2 |
| `Simulation.cs:1182` | `Ceiling + 3f` | `ArcCeilingMargin` | 3 |
| `Simulation.cs:670` | `> 10 ? 3 : (> 2 ? 2 : 1)` | `InputCatchupFastAbove`、`InputCatchupAbove` | 10、2 |
| `Simulation.cs:831` | `Math.Max(4, Math.Min(16, Ceiling(ViewLag * 2f) + 2))` | `StaggerLeadMinSec`、`StaggerLeadMaxSec`、`StaggerLeadViewLagMul`、`StaggerLeadMarginSec` | 4/30、16/30、2、2/30 |
| `Simulation.cs:570` | `(Tick + i) % 6` | `UnitRetargetSec` | 0.2 秒 |
| `Simulation.cs:596` | `> 2.25f` | `RobotArriveDist` | 1.5 |
| `Simulation.cs:599` | `> 9f` | `RobotFollowDist` | 3 |
| `Simulation.cs:605` | `< 4f` | `PatrolTurnDist` | 2 |
| `Simulation.cs:176`、`Arena.cs:55` | `FindFree(…, 5f)` | `SpawnSpread` | 5 |
| `Simulation.cs:228、302` | `CircleBlocked(…, 0.7f)` | `SpawnClearRadius` | 0.7 |
| `Simulation.cs:227` | `1.5f`（4 处） | `SpawnEdgeMargin` | 1.5 |
| `Simulation.cs:190、409` | `ArenaSize * 0.4f` | `MonsterSpawnSpread` | 0.4 |
| `Simulation.cs:408` | `FindFree(…, 8f)` | `StressReviveSpread` | 8 |
| `Simulation.cs:136` | `Terrain.Generate(…, 10f)` | `SpawnWallClearance` | 10 |
| `Arena.cs:48、51` | `0.8f`（5 处） | `SafeSpawnMargin` | 0.8 |
| `Arena.cs:48` | `* 0.7f` | `SafeSpawnRadiusFraction` | 0.7 |
| `Arena.cs:52` | `CircleBlocked(…, 0.6f)` | `SafeSpawnClearRadius` | 0.6 |
| `Rules.cs:185` | `+ 0.05f` | `FallSafeMargin` | 0.05 |
| `Simulation.cs:174` | `PlayerUnit + (p & 1)` | `InitialPlayerUnits` | { 步枪, 剑 } |

**`WeaponDef`（`Rules.cs`）**

| 原位置 | 原字面量 | 新字段 | 默认值 |
|---|---|---|---|
| `Simulation.cs:799` | `Math.Abs(hy) > 2f` | `SweepVertical` | 2 |
| `Simulation.cs:800` | `d > 0.3f` | `SweepPointBlank` | 0.3 |
| `Simulation.cs:789` | `Tick + 6` | `SweepShowSec` | 0.2 秒 |
| `Simulation.cs:775` | `pulse * 2` | `FocusBreakPulses` | 2 |
| `Simulation.cs:778` | `pulse + 2` | `BeamShowGraceSec` | 2/30 秒 |
| `Simulation.cs:864`、`ClientCore.cs:625` | `0.5236f` | `ArcDefaultPitchRad` | 0.5236 |
| `Simulation.cs:868` | `(pitch - 0.5236f) / 0.7854f` | `HighArcFromRad`、`HighArcSpanRad` | 0.5236、0.7854 |
| `Simulation.cs:871`、`ClientCore.cs:629` | `Ticks(6f)`、`6000.0` | `ArcLifeSec` | 6 秒 |
| `Motor.cs:255` | `Ticks(冷却) + 4` | `BurstGraceSec` | 4/30 秒 |
| `ClientCore.cs:165`、`Controllers.cs:84、90` | `射程 * 0.6f` | `LungeStopRangeFraction` | 0.6 |

**`PodRules`**：`Simulation.cs:347` 的 `FindFree(…, 3f)` → `LandingSpread = 3`；`PodUnitDefs` 默认 `{ UnitRobotMelee }`（原来是 `null` 加代码里的兜底 3）。

**`BotDifficulty`（`Controllers.cs`，机器人玩家的打法参数）**：`ReactionTicks = 6` 改为 `ReactionSec = 0.2`；`Controllers.cs:76-161` 里的 17 个数移成字段：`ApproachRangeFraction` 0.8、`RetreatRangeFraction` 0.4、`ComboApproachRangeFraction` 0.7、`FireRangeSlack` 0.5、`SweepChance` 0.1、`HeavyChance` 0.25、`RoamSpread` 12、`RoamArriveDist` 4、`RoamRepickSec` 8、`ShellRoamSpread` 30、`ShellRoamEdgeMargin` 2、`FinishAtMomentum` 2、`FinishEarlyChance` 0.25、`LightRepeatChance` 0.5、`DodgeEngageExtra` 4、`ChargedHeavyReachExtra` 1、`ChargeGiveUpExtra` 6。`ComboAi.Pick` 多了一个 `BotDifficulty` 参数。`BotCommander` 的“每秒决策、每 15 秒重下指令”成为它的两个字段 `ThinkSec`、`ReorderSec`。

说明：任务要求移入 `MatchRuleSet / WeaponDef / UnitDef`。机器人玩家怎么打不是对局规则，核心里已有专门放这类数据的 `BotDifficulty`，所以放在那里。如果希望它们也进规则集，把 `BotDifficulty` 挂到 `MatchRuleSet` 上即可。

**其他同类整理：**

- 秒换 tick 只剩 `PlayerMotor.Ticks` 一处，`Simulation.Ticks` 改为调它；`ComboAi` 里的 `(int)(ChargeMaxSec * hz)` 也改为调它。
- “离地多近算站在地面上”的 0.01 原来写了 3 处（`Motor.cs:147、339`、`ClientCore.cs:167`），现在是 `PlayerMotor.GroundEps` 一个常量。它是数值容差，不是玩法数值，所以没有进规则集。
- 突进距离的最小量 `0.05f` 原来写了 3 处，改为引用已有的 `InputCmd.LungeUnit`。
- 客户端的 `dtMs = 1000f / 30f`（握手之前假定 30Hz）删掉初值，握手时按服务器的 tick 频率设置；握手之前没有任何地方读它。
- 客户端丢弃旧弹道记录的 `+ 45`（tick）改为常量 `ProjTrackKeepSec = 1.5` 秒，按 tick 频率换算。
- 壳体里二维视线用的 `0.8f`（`Terrain.cs:388`）改为 `Terrain.SightHeight`，由持有地形的一方按规则集的 `BodyCenter` 设置（`Simulation` 构造函数、`ClientCore` 收到地形时）。

**单位与武器的编号**：`MatchRuleSet` 里一处定义 `UnitRifle … UnitHammer`、`UnitMonster`、`UnitRobotMelee`、`UnitRobotRanged`、`UnitCount` 与 `WeaponSword … WeaponHammer`、`WeaponCount`。`DefaultUnits()`、`DefaultWeapons()` 按名字填表（`u[UnitRifle] = … Weapon = WeaponRifle`），不再靠书写顺序对应下标。`PlayerUnits` 是“玩家可选单位”的唯一名单，`IsPlayerUnit`、`ArenaHost.BotUnits`、两个工具的武器轮换表都从它来。原有常量的名字和数值没有变，现有测试和 Unity 侧不用改。

**留着没动的字面量（边界情况）：**

| 位置 | 数 | 为什么没动 |
|---|---|---|
| `Simulation.cs` `CellSize = 6f`、`SegmentHit` 的 `pad = 1.2f` | 空间网格的格子大小与查询放宽量 | 性能参数，不改变结果。`pad` 必须不小于“最大身体半径 + 命中余量”，现在是 0.6 + 0.15，加了注释；将来有更大的单位要跟着改 |
| `Simulation.cs` `PosHist = 32` | 位置历史的长度 | 数组大小。但它同时把回退量悄悄截到 30 个 tick：30Hz 下是 1 秒，远大于 350 毫秒的上限，现在碰不到；tick 频率或上限调高后会碰到，且不报错 |
| `Simulation.cs` `InputQueueSize = 32` | 输入队列长度 | 数组大小。队列满时丢最旧的一条且不计数（审查 M-14） |
| `Simulation.cs` `FindFree` 的 64 次、`Arena.cs` `SpawnPoint` 的 32 次 | 找空位的尝试次数 | 循环上限。64 次都失败时返回原点、可能在墙里（审查 M-14），没有动 |
| `Simulation.cs` `Die` 里 `Terrain.Ground(…, 0.1f)` | 倒地时查脚下地面用的探测半径 | 几何探测，倾向于不算玩法数值 |
| `Simulation.cs` `Move` 里互相挤开的 `0.5f`、`0.01f` | 平分推开量、完全重合时的微小错开 | 几何 |
| `Motor.cs:174` `mv.LenSq > 0.01f` | 闪避时“有没有在推摇杆”的阈值 | 输入死区，倾向于算玩法数值，但改它要同时看客户端输入量化，留给负责人定 |
| `ClientCore.cs` `InterpDelayMs = 66`、`CorrectionEps = 0.05f`、`Redundancy = 8` | 显示延后量、校正容差、输入冗余条数 | 已经是有名字的公开配置，不在逻辑里。66 毫秒是按 30Hz 两个快照间隔取的 |
| `ClientCore.cs` `OwnSweepUntilMs = nowMs + 250.0`、`OwnBeamUntilMs … + 50.0` | 自己的横扫、光束在自己画面上画多久 | 只影响自己的显示。注意别人看到横扫是 0.2 秒（`SweepShowSec`），自己看到是 0.25 秒，两个数不一样 |
| `ClientCore.cs` 时钟估计的 `0.02`、往返时间平滑的 `0.1f`、`ServerTick - 2`、`LastTick + 2.5`、`1500`、`2500`、`0.5f`（大校正的阈值） | 联网估计与统计 | 不影响服务器判定；其中几个以 tick 为单位 |
| `ArenaHost.cs` 的缓冲大小、`count > 16`、各种量化系数；`Contracts.cs` 的输入量化 | 协议 | 属于协议那一步（审查 H-03） |
| `Shape.cs:74、84` 的 `Radius * 0.35f`、`Radius * 0.3f` | 壳体里离内壁越高移动越快的上限、重力随高度减弱的范围 | 是玩法数值（注释标着占位），但不在本步列出的文件里，没有动，见第 8 节 |
| `Terrain.cs` 的掩体、顶棚尺寸与 `0.05f` 等 | 地形几何 | 同上 |
| `MatchInstance.cs` `projRange2 = 60f * 60f` | P0b 那套快照的弹道裁剪距离 | 这套快照格式是待删除项（审查 H-04） |

## 5. 其他规则集的行为变化

量法：临时写的对比程序（放在 `/tmp`，不在仓库里），每个规则集 4 局 × 120 秒，全部由机器人玩家操作，种子固定，结果可重复。四栏分别是：第 1 步之后、A 与 B 之后、只合并近战之后（默认值还没改）、最终。A 之后与 B 之后逐字相同（另行核对过），所以并成一栏。

| 规则集 | 指标 | 第 1 步后 | A、B 后 | 只合并近战 | 最终 |
|---|---|---|---|---|---|
| public-arena | 击杀 / 命中 / 被闪避 | 110 / 2061 / 152 | 110 / 1869 / 96 | 同左 | 同左 |
| shell-arena（球壳） | 同上 | 161 / 3276 / 174 | 180 / 3413 / 192 | 同左 | 同左 |
| mini-planet | 同上 | 131 / 2505 / 185 | 121 / 2444 / 188 | 同左 | 同左 |
| shell-arena（圆筒） | 同上 | 127 / 2201 / 109 | 133 / 2337 / 174 | 同左 | 同左 |
| arena-4v4 | 同上 | 216 / 2255 / 132 | 213 / 2372 / 111 | 207 / 2277 / 118 | 233 / 2613 / 162 |
| arena-4v4v4v4 | 同上 | 396 / 4286 / 232 | 415 / 4384 / 244 | 414 / 4393 / 245 | 428 / 4685 / 377 |
| raid-12v4 | 同上 | 300 / 3338 / 218 | 285 / 3107 / 268 | 290 / 3206 / 301 | 292 / 3305 / 494 |
| zone-4v4 | 击杀（其中玩家）/ 命中 / 被闪避 | 374 (161) / 2325 / 145 | 385 (169) / 2467 / 159 | 391 (184) / 2517 / 194 | 378 (165) / 2444 / 183 |
| zone-4v4-200robots | 同上 | 2669 (270) / 2761 / 232 | 2616 (266) / 2767 / 213 | 2598 (257) / 2923 / 246 | 2686 (243) / 3016 / 337 |
| zone-4v4-400robots | 同上 | 5198 (353) / 3185 / 196 | 5244 (301) / 2956 / 240 | 5257 (308) / 2988 / 235 | 5247 (274) / 3021 / 329 |

另外三种弹道结局在最终一栏明显增多（arena-4v4：目标先没了 6 → 42，被掩体挡住 0 → 7；raid-12v4：70 → 353）：这两种结局只有锁定的弹道才会报告，原来这些规则集里没有锁定的弹道。

逐条说明：

1. **A 部分改变了所有会重生的规则集**（上表前两栏的差）。
2. **B 部分没有改变任何一个规则集的机器人对战结果。** 产区规则集里玩家只有步枪和剑（占位的开局配置），没有会造成硬直的武器。只要进来一把激光、榴弹或锤，机器人和怪物就会被硬直。
3. **八角笼系的四个规则集（public-arena、球壳、迷你星球、圆筒）在 C 部分没有任何变化。** 20 局 × 300 秒的机器人对战三个场地都逐字相同（圆筒只有上表的 4 局数据）。
4. **原来不开弹性命中的六个规则集（arena-4v4、arena-4v4v4v4、raid-12v4、zone-4v4 及两个加压版）在 C 部分变了，变成和八角笼一样：**
   - 近战：原来先取离自己最近的敌人（不管在哪个方向），再看它是否在正面、是否够得着，不满足就落空；现在在正面扇形里取最近的。身后贴着一个敌人、正面还有一个时，原来落空，现在打中正面那个（新测试 `MeleeInOtherRuleSetsPicksTheEnemyInFrontNotTheNearestOne`）。
   - 近战的位置：原来取各实体此刻的位置（同一 tick 里先行动的玩家已经走了一步）；现在取上一个 tick 结束时的位置，带了画面时间则取出手者当时看到的位置。
   - 近战的遮挡：原来用二维视线（沿途有掩体格子就算挡）；现在用身体中心高度的三维视线。地面上两者一致（掩体高 1 米，身体中心 0.8 米）；站在掩体上方或空中时，原来算挡住的现在可能不算。
   - 步枪：原来子弹直飞，目标走开就打不中；现在出手时瞄中即锁定，子弹追上去，闪避和掩体仍然有效（新测试 `AimedRifleShotInOtherRuleSetsLocksAndFollowsTheTarget`）。瞄中的容许范围是“目标半径 + 0.6 米 + 每米 0.06 米”。在产区规则集里，机器人和怪物同样会被锁定。
   - 延迟补偿上限：原来 0，现在 350 毫秒。只对带画面时间的出手有区别，也就是真实客户端；这六个规则集目前只有服务器上的机器人玩家在用，所以上表里看不出这一项。
5. **壳中斗与迷你星球的联网测试台**：校正次数、出手数、击杀、码率全部相同；“闪避判定一致率”一栏有个别样本换了位置（各 300 秒：球壳 T2 一致 71.6% → 71.8%；迷你星球 T3 一致 52.0% → 51.7%、画面碰到但服务器没判 0.4% → 0.9%）。原因：客户端判断“飞来的弹道在画面上有没有碰到我”原来直接拿地面坐标相减，在球面上不对（那里的地面坐标不是米）；现在走共用的几何函数，按真实距离算。这只是客户端的统计，不影响服务器判定。八角笼这一栏没有变化。
6. **开销**：`server/P0b.Bench --scenario zone-4v4-400robots --seconds 60` 前后各跑 3 次，平均每 tick 0.53 至 0.67 毫秒 → 0.55 至 0.75 毫秒，P99 1.4 至 1.8 → 1.7 至 2.3 毫秒，两组的范围重叠，分不出差别；门槛是 33.3 毫秒。

## 6. 新增与修改的测试

测试总数 161 → 197。**现有测试文件里只有 `MotorStateTests.cs` 有改动**（其余 11 个文件与改动前逐字节相同，已核对）；没有删除、跳过或放宽任何测试；没有新增 `WithoutWindup()` 的用法。

**修改（1 个测试，因 PVE-33）：** `MotorStateTests.RespawnUsesTheSameResetAsJoining`

- 原来：`if (KeptByReset.Contains(f.Name) || CarriedThroughDeathPendingRuling.Contains(f.Name)) continue;`，即 13 个待裁定字段不检查。
- 现在：`if (KeptByReset.Contains(f.Name)) continue;`，即除位置、朝向、飞行等级、安全区无敌之外全部字段都要回到初始值。
- 同时删掉了只为这一行服务的那张表 `CarriedThroughDeathPendingRuling`。断言变严了，不是变松。

**新增 `RespawnResetTests.cs`（8 个，A 部分）**：六组各一个（`RespawnClearsStaggerAndPendingStagger`、`RespawnClearsHeavyCharge`、`RespawnClearsDodgeGlide`、`RespawnClearsBurst`、`RespawnClearsDodgeCooldown`、`RespawnClearsMomentumAndCombo`），外加两个行为用例：硬直判定后人先死了，复活后走到约定的序号不硬直且能移动；锤蓄力到一半死亡，复活后松手不出手。放到改动前的代码上 8 个全部失败。

**新增 `NonPlayerStaggerTests.cs`（19 个，B 部分）**，规则集是公共八角笼原样（带前摇），每项各对怪物和机器人跑一遍：

| 用例 | 检查什么 |
|---|---|
| `HammerChargedHeavyFinisherStaggersNonPlayer` ×2 | 锤的蓄力重击作为终结技使靶子硬直，且硬直状态确实开始 |
| `HammerChargedHeavyWithoutMomentumDoesNotStaggerNonPlayer` ×2 | 单纯蓄满只有伤害，不硬直（与玩家相同） |
| `FinisherStaggersNonPlayer` ×2 | 重击后接轻击的终结技 |
| `LaserSweepStaggersNonPlayer` ×2 | 激光横扫 |
| `GrenadeBlastStaggersNonPlayer` ×2 | 榴弹爆炸 |
| `StaggeredNonPlayerDoesNotMoveOrAttack` ×2 | 正在逼近的敌人被硬直后：位置不变、不出手、玩家不掉血，恰好 18 个 tick；结束后恢复出手 |
| `PlayerStaggerDecaysToImmunityThenStartsOver` | 对玩家连扫：四次逐次变短，之后免疫，免疫期过后从头算 |
| `NonPlayerStaggerDecayAndImmunityMatchPlayers` ×2 | 同一套操作对怪物、机器人：每次的硬直秒数与免疫到期的 tick 都与玩家相同 |
| `LagCompensationRewindsNonPlayers` ×2、`…ForMelee` ×2 | PVE-35：画面停在靶子被挪走之前则判中，画面是最新的则判不中 |

放到改动前的代码上：硬直相关的 12 个失败；其余 7 个通过（延迟补偿 4 个、“单纯蓄满不硬直”2 个、玩家基准 1 个），它们描述的行为在改动前就成立。

**新增 `HitPathTests.cs`（9 个，C 部分）**：

| 用例 | 检查什么 |
|---|---|
| `EveryRuleSetUsesTheOctagonHitPathAndItsNumbers` | 10 个内置规则集的命中开关与命中数值都和八角笼相同 |
| `MeleeInOtherRuleSetsPicksTheEnemyInFrontNotTheNearestOne` | arena-4v4：身后有更近的敌人时打中正面的 |
| `AimedRifleShotInOtherRuleSetsLocksAndFollowsTheTarget` | arena-4v4：瞄中后目标跑开仍命中 |
| `AimGeometry…`、`MeleeGeometry…`、`SegmentGeometry…` | 直接测 `HitGeometry` 的三个函数，并验证改规则集里的数会改变结果 |
| `DurationsThatUsedToBeTickCountsGiveTheSameTicksAt30Hz` | 改成秒的那些数在 30Hz 下等于原来的 tick 数；`Simulation.Ticks` 与 `PlayerMotor.Ticks` 是同一个换算 |
| `UnitAndWeaponTablesAreFilledByName` | 两张数值表按名字对得上；玩家可选名单；运兵舱兵种的默认值 |
| `SweepVerticalReachComesFromTheWeapon` | 把武器的 `SweepVertical` 从 2 调到 1，原来扫得到的 1.8 米高处目标扫不到了 |

反向验证：把 `ElasticHit` 的默认值临时改回 `false`，13 个测试失败（含上表第一、第三个）；随后恢复。

## 7. 验证记录

环境：.NET SDK 8.0.134。结论性的数字都在 `dotnet build -c Release --no-incremental` 之后取得。机器人对战与联网测试台的输出都写到 `/tmp`（`--out`），没有在仓库里生成结果文件。

### 门 1 测试（最终）

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release --no-build
Passed!  - Failed:     0, Passed:   197, Skipped:     0, Total:   197, Duration: 3 s - P0b.Sim.Tests.dll (net8.0)
```

各部分之后：A 之后 169 个全过；B 之后 188 个全过；C 之后 197 个全过。`tests/P0a.Core.Tests` 25 个通过。`server/` 下四个工程（`StarStaker.Server`、`P0b.Bench`、`P0c.NetBench`、`P1e.BotBattle`）0 警告 0 错误。

### 门 2 机器人对战

A 之前（确认环境与第 1 步一致）：

```
$ grep -v '^saved' docs/reports/baseline/2026-12-09-botbattle-pre-refactor.txt | diff - /tmp/pre/bb_octagon.txt
（无输出）
```

A 之后的输出存为新基线。B 之后、C 之后：

```
$ cd server/P1e.BotBattle && dotnet build -c Release --no-incremental && dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp/C_final | grep -v '^saved' \
    | diff ../../docs/reports/baseline/2026-12-09-botbattle-after-respawn-reset.txt -
（无输出，退出码 0）
$ cat docs/reports/baseline/2026-12-09-botbattle-after-respawn-reset.txt
bot battle | arena octagon | 20 matches x 300 s
weapon    slots  kills deaths   K/D  dmg/min   hits dodged% | finishers 1/2/3 layers | staggers  avg s  refused | was staggered
rifle        32    359    197  1.82      912   5651     5.2 |      0      0      0  |        0   0.00        0 |      547
sword        32    349    453  0.77      870   2119     3.6 |     48    426    101  |        0   0.00        0 |      813
laser        32    125    282  0.44      411  13528     6.5 |      0      0      0  |      578   0.47       67 |      491
grenade      32    343    176  1.95      907   2885     4.4 |      0      0      0  |     2357   0.30      185 |      495
hammer       32    365    433  0.84      802   1317     5.0 |     61    241     47  |      137   0.76       11 |      726
```

`--arena shell`、`--arena planet`（各 20 局 × 300 秒）：A 之后与 B 之后、C 之后三者逐字相同。

`server/P1e.BotBattle/results/` 里现有 3 个文件（`…_004124`、`…_004528`、`…_011140`），修改时间都早于本步开工（最晚 01:11，本步第一条命令在 01:27），不是本步生成的，没有删。第 1 步报告说当时是 2 个，第 3 个的来历不清楚。

### 门 3 联网测试台

`cd server/P0c.NetBench && dotnet bin/Release/net8.0/P0c.NetBench.dll --out /tmp/…`（8 个客户端，每档 600 秒虚拟时间，五种武器）。

| 档位 | 校正/分钟：第 1 步后 → A 后 → B 后 → C 后 | 超过 50 厘米/分钟 | 出手数（A 后起） | 出手争议 % | 击杀 |
|---|---|---|---|---|---|
| T0 无 | 0 → 0 → 0 → 0 | 0 | 2311 | 0.716 | 182 |
| T1 20ms 0% | 0 → 0 → 0 → 0 | 0 | 2305 | 0.905 | 185 |
| T2 80ms 0.5% | 0 → 0 → 0 → 0 | 0 | 2499 | 1.859 | 173 |
| T3 150ms 1% | 0 → 0 → 0 → 0 | 0 | 2325 | 4.554 | 182 |
| T4 250ms 3% | 0 → 0 → 0 → 0 | 0 | 2510 | 14.28 | 171 |
| T5 400ms 5% | 0.013 → 0.013 → 0.013 → 0.013 | 0 | 2683 | 31.752 | 156 |

- A 改变了对局走向，所以出手数、争议率、击杀等与第 1 步报告里的数字不同（例如 T0 出手 2480 → 2311）；校正次数不变。T5 的 0.013 仍是 80 个玩家分钟里 1 次 8 厘米的校正。
- B 之后、C 之后的整份输出与 A 之后逐字相同（`diff` 无输出）。
- `--datagram`、`--noelastic`（各 300 秒）：C 前后逐字相同。`--shell`、`--planet`：只有第 5 节第 5 条说的那一栏有差别。
- 测试里的 `NetTests` 9 个（含“单人在坏网络下一次校正都没有”）全部通过，文件没有改动。

## 8. 未做与未验证项

- **Unity 侧没有编译验证。** 本机没有 Unity。核心包新增了一个文件 `Hit.cs`（Unity 会自动生成 `.meta`）；用到 `ref` 传数组元素的字段、`in` 参数，Unity 支持的 C# 版本可以编译，但没有实际跑过。Unity 侧的两个包检索过，没有用到这次改名或改签名的接口（`ComboAi.Pick`、`BotDifficulty.ReactionTicks`、`MatchRuleSet.PlayerUnit`、公开的 `Simulation.MeleeTarget`）。
- **`ElasticHit` 开关与旧弹道判定没有删**（第 9 节第 1 条）。
- **身高的两处定义没有合并**（第 9 节第 2 条）。
- **`Shape.cs`、`Terrain.cs` 里的玩法数值没有移**（壳体里的移速上限与重力衰减、掩体与顶棚尺寸等）。任务列出的文件是 `Simulation.cs、Motor.cs、Controllers.cs、Arena.cs、Net/*.cs`；这两个文件只动了任务点名的那一处视线高度。
- **客户端的规则集仍是写死的 `PublicArena()` 加握手里的十几个字段**（审查 H-05）。这一步新增的规则字段客户端都取默认值；如果某个规则集改了其中影响预测的数（如 `BurstGraceSec`、`LungeStopRangeFraction`），客户端不会知道。属于协议那一步。
- **客户端仍看不到非玩家**（快照只含玩家，审查 H-03）。所以“对怪物的命中预测”和“怪物被硬直的显示”在客户端都还没有；`FStagger` 标志位只对玩家写。
- **非玩家单位被硬直时的提前量是 0**（下一个 tick 开始）。它们没有客户端预测，不需要提前量；等非玩家进了快照、客户端要显示硬直时再看是否足够。
- **开销只在 468 个实体的压测场景量过**，结论是分不出差别。768 米产区加大量怪物时，每次近战与每发步枪出手要遍历全部实体，没有测。
- **握手里仍然传 `ElasticHit` 那一个字节**；线上格式因此没有变。开关删除时要么保留这个字节的位置，要么升协议版本。
- 没有运行真实 WebSocket 服务器与真实客户端的端到端检查。
- 审查里的其他项（静默吞错 M-14、`WithoutWindup` 夹具 M-15、两套快照 H-04 等）不在本步范围，没有动。`ArenaHost` 里“非法兵种悄悄改成步枪”的两行（`: 0`）也没有动。

## 9. 需要负责人裁定的问题

**1. 允许改写 3 个现有测试，以便删掉 `ElasticHit` 开关。** 这是 C1 唯一没做完的部分。

现状：所有规则集都走八角笼的路径；开关为假的旧做法（弹道不锁定，飞行中按回退后的位置判）只剩测试和测试台的 `--noelastic` 在用。挡住删除的是：

| 测试 | 它依赖什么 |
|---|---|
| `ArenaTests.WithoutElasticHitTheSameShotMisses`（`ArenaTests.cs:331`） | 第 335 行直接写 `r.ElasticHit = false`，字段删了就编译不过。它断言“不开弹性命中时同一枪打不中” |
| `NetTests.LagCompensationReducesShotDisputes`（`NetTests.cs:65`） | 通过测试台的 `elastic: false` 比较回退上限 0 与 200 毫秒 |
| `NetTests.ElasticHitMakesWhatTheShooterSawCountAndRemovesPullbacks`（`NetTests.cs:73`） | 比较“旧做法”与“弹性命中”的出手争议率 |

做过一次试验：临时把两处分支强制走弹性命中（等于开关不存在），当时的 188 个测试全部通过，包括这 3 个。但它们通过的原因变了：第一个是因为开枪时还没有位置历史所以没锁定，第三个比较的两边都成了弹性命中（差别只剩玩家是否互相挤占与回退上限）。也就是说，删掉开关后这 3 个测试即使不改也多半能过，但名字和实际测的东西对不上了，所以没有这样做。

获准之后的最小改法（估计 40 行以内）：

- 删 `MatchRuleSet.ElasticHit`、`Projectile.Rewind`、`Simulation.SegmentHitRewound`，`StepPlayer` 与 `ClientCore.PredictShot` 里各去掉一层 `if`，`StepProjectiles` 里的 `Proj[p].Rewind > 0f ? … : …` 改为直接调 `SegmentHit`；`ViewDelayOverCap` 去掉对开关的判断。
- 握手里那个字节：保留位置写常量 1，或者删掉并把 `Proto.Version` 升到 16。
- `NetHarness.Run` 的 `elastic` 参数改名为它剩下的含义（玩家是否互相挤占），`--noelastic` 改名或删除；`StarStaker.Server/Program.cs:154` 的启动信息去掉这个词。
- 三个测试：第一个删除（“瞄偏了不锁定”已由 `ShotAimedWideDoesNotLock` 覆盖）；第二个保留，改名为“回退上限从 0 提到 200 毫秒，出手争议下降”，阈值重新量；第三个只保留两条绝对值断言（争议率低于 6%、校正少于每分钟 1 次）。

**2. 身高到底是 1.8 米还是 1.7 米。** `Terrain.BodyTop = 1.8`（顶棚下能不能站人、头顶到板底）与规则集的 `BodyCenter 0.8 + BodyHalf 0.9 = 1.7`（子弹打不打得到）是两个不同的数，代码里各用各的。这一步没有合并，原因有二：合成任何一个值都会改变八角笼的行为（命中高度上限现在是 1.7 + 0.15 = 1.85 米）；`SphereTests.cs:152` 直接引用静态常量 `Terrain.BodyTop`，把它挪进规则集就要改这个测试。请裁定用哪个值；裁定后改法是：规则集加一个 `BodyHeight`，`Terrain` 从持有它的一方拿（和这一步的 `SightHeight` 同样做法），`BodyHalf` 由它推出，并重新生成基线。

**3. 其他规则集是否也要“玩家互不挤占”。** 八角笼是 `PlayerBodiesCollide = false`（NET-01：不因别人挤过来而被服务器纠正），其他规则集默认是 `true`。这不属于命中路径，这一步没有动。但它是手感的一部分：开着的时候联网测试台每分钟约 80 次校正（`--noelastic` 那一组数字），关着是 0。按 PVE-32“其他场地向八角笼统一”，是否把默认值也改成 `false`？产区里玩家与机器人、怪物之间是否互相挤占需要一并说明。

**4. 机器人玩家的打法参数放在 `BotDifficulty` 而不是 `MatchRuleSet`，是否认可**（理由见 C2）。

**5. 延迟补偿上限的默认值现在对所有规则集都是 350 毫秒。** 这是把八角笼的占位数值当成了默认值（PVE-32）。产区规模更大、单位更多，是否沿用同一个上限，等有真实客户端进产区时再测。

**6. 自己看到的横扫显示 0.25 秒、别人看到 0.2 秒**，两个数原来就不一样。是有意为之，还是应当统一成 `SweepShowSec`？

## 10. 下一步建议

1. 先裁定第 9 节第 1 条。这是让“命中只有一条路径”在代码里名副其实的最后一步，改动小，试验已表明不会有别的测试受影响。
2. 裁定第 2、3 条。它们都会改变八角笼基线，建议放在同一次改动里，只重新生成一次基线。
3. 做协议那一步（审查 H-03、H-04、H-05）：非玩家实体进快照；握手改为传规则集的名字，客户端按名字取同一份规则集，不再手抄字段。那之后这一步新增的规则字段才对客户端真正生效，客户端才能显示怪物被硬直。
4. 把 `Shape.cs`、`Terrain.cs` 里标着占位的玩法数值按同样做法移进规则集。
5. 产区规模下给 `MeleeTarget`、`AimTarget` 加空间筛选之前先量一次开销，确认值得做。
6. 在 Unity 里编译一次，确认核心包无新警告。
