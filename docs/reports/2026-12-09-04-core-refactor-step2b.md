# 2026-12-09-04 模拟核心重构第 2b 步（弹性命中成为唯一命中路径；身高合并未完成）

- 依据：负责人对 `docs/reports/2026-12-09-03-core-refactor-step2.md` 第 9 节第 1、2 条的裁定。
- 范围：`packages/com.starstaker.sim/Runtime`、`tests/P0b.Sim.Tests`、`server/P0c.NetBench`、`server/StarStaker.Server`（1 行）、`docs/design/prototype/P0c-NETCODE.md`（1 行）。
- 没有执行 git 提交。`backups/` 没有动过。

## 1. 改动摘要

1. **第 1 项做完。** `ElasticHit` 开关、它背后的旧弹道判定、握手里的那个字节都删掉了。弹性命中是唯一的命中路径。`Proto.Version` 15 → 16。三道门全过，八角笼机器人对战与基线逐字相同。
2. **第 2 项没有做成，已按约定撤回。** 合并身高后，现有测试 `HitPathTests.SegmentGeometryUsesBodySizeAndHitPadFromTheRuleSet` 的一条断言失败（第 174 行）。按任务规定没有改这条断言，把第 2 项的全部改动撤回了。现在的代码里身高仍是两处定义。详见第 4 节。
3. **有一处超出授权清单的测试改动，需要负责人确认**：`HitPathTests.EveryRuleSetUsesTheOctagonHitPathAndItsNumbers` 里删了 2 行断言 `ElasticHit` 为真的语句。字段删除后这两行无法编译，不删就无法完成第 1 项。详见第 3 节。

## 2. 第 1 项：删除清单

| 删除或改动 | 位置 |
|---|---|
| 字段 `MatchRuleSet.ElasticHit` | `Rules.cs`。注释改为说明它是唯一路径、没有开关。`ElasticPad`、`ElasticAngle`、`LagCompMaxMs` 等容许范围参数保留 |
| 字段 `Projectile.Rewind` | `Simulation.cs` |
| 函数 `Simulation.SegmentHitRewound` | `Simulation.cs` |
| `StepPlayer` 里的 `if (Rules.ElasticHit) … else Proj[…].Rewind = rewind;` | `Simulation.cs`。只留下原来 `if` 里面的两行（出手时判瞄中、瞄中则锁定） |
| `StepProjectiles` 里的 `Proj[p].Rewind > 0f ? SegmentHitRewound(…) : SegmentHit(…)` | `Simulation.cs`。改为直接调 `SegmentHit` |
| `PredictShot` 里的 `if (Rules.ElasticHit)` | `Net/ClientCore.cs`。只留下里面的两行 |
| `ViewDelayOverCap` 里对 `Rules.ElasticHit` 的判断 | `Net/ClientCore.cs` |
| 握手里的 1 个字节：`w.U8(Rules.ElasticHit ? 1 : 0)` 与对应的 `r.U8()`、`Rules.ElasticHit = elastic` | `Net/ArenaHost.cs` 的 `SendWelcome`、`Net/ClientCore.cs` 的 `ReadWelcome`。两边同时删，读写顺序仍然一一对应 |
| `Proto.Version` 15 → 16 | `Net/Protocol.cs`。主机与客户端都读这一个常量 |
| `NetHarness.Run` 的参数 `bool elastic` 以及 `if (!elastic) { rules.ElasticHit = false; rules.PlayerBodiesCollide = true; }` | `server/P0c.NetBench/NetHarness.cs` |
| 命令行选项 `--noelastic`、变量 `elastic` | `server/P0c.NetBench/Program.cs` |
| 测试台标题行里的 `elastic hit` / `no elastic hit` 字样 | 同上。现在是 `… | rewind cap default` |
| 测试台结果文件名里的 `_elastic` / `_plain` | 同上。新文件名形如 `p0c_net_sim_capdefault_日期.csv`；`results/` 里旧文件的名字没有动 |
| 服务器启动信息里的 `elastic hit, ` | `server/StarStaker.Server/Program.cs:154` |
| 文档里对 `--noelastic` 的说明 | `docs/design/prototype/P0c-NETCODE.md:175` |

删除之后，在 `packages`、`tests`、`server` 的源码里检索 `ElasticHit`、`Rewind`（作为字段）、`SegmentHitRewound`、`noelastic`，只剩两个测试的名字里带 `ElasticHit` 字样（`ArenaTests.ElasticHitUsesWhereTheShooterSawTheTargetUpToTheCap`、`NetTests.ElasticHitMakesWhatTheShooterSawCountAndRemovesPullbacks`），没有改名。

## 3. 测试变更清单

测试总数 197 → 195。

**按授权删除：**

| 项 | 做法 |
|---|---|
| `ArenaTests.WithoutElasticHitTheSameShotMisses` | 整个删除 |
| `NetTests.LagCompensationReducesShotDisputes` | 整个删除（两次运行都是 `elastic: false`） |
| `NetTests.ElasticHitMakesWhatTheShooterSawCountAndRemovesPullbacks` 里的对照部分 | 删 2 行：`var plain = NetHarness.Run(1, 8, 180, 4, 100, 200f, false, true, false);` 与 `Assert.True(elastic.ShotDisputePct < plain.ShotDisputePct * 0.75, …);`。测试保留，另外两条绝对值断言（争议率低于 6%、校正少于每分钟 1 次）没有动 |
| 测试台选项 `--noelastic`、`NetHarness.Run` 的 `elastic` 参数 | 删除 |

**授权清单之外、但不改就无法编译的（请确认）：**

| 项 | 做法 |
|---|---|
| `HitPathTests.EveryRuleSetUsesTheOctagonHitPathAndItsNumbers` | 删 2 行：`Assert.True(oct.ElasticHit);` 与 `Assert.True(r.ElasticHit, r.Name + " does not use elastic hit");`。它们断言的字段已不存在；该测试其余 6 条断言（回退上限、瞄准容许范围、近战扇形、身体尺寸、锁定弹道寿命）没有动 |

其余测试文件与本步开工前逐字节相同（已核对）。没有新增 `WithoutWindup()` 的用法。

一处没有改的过时注释：`MotorStateTests.cs:89` 写着“协议版本 15 的长度”。它断言的是输入包的长度（81 字节），这次没有变；因为不得改测试，注释里的版本号留着没动。

## 4. 第 2 项：身高合并，试做后撤回

**试做的内容（已全部撤回）：**

- 规则集：`BodyCenter` 改名为 `SightHeight = 0.8`（枪口、视线高度），`BodyHalf` 删除，新增 `BodyHeight = 1.8`。
- `HitGeometry.Segment`：垂直方向的判定从“离身体中心不超过半高加余量”改为“相对脚底的高度在 −余量 到 身高加余量 之间”。
- `Terrain`：删掉常量 `BodyTop`，改为实例字段 `BodyHeight`，由持有地形的一方照规则集设置（`Simulation` 构造函数、`ClientCore` 收到地形时，与 `SightHeight` 同一处）。
- 引用修改：核心 37 处、测试 6 处（`SphereTests.cs:152`、`HitPathTests.cs:33`、`WeaponTests.cs:81、113`、`NonPlayerHitTests.cs:166`、`NonPlayerStaggerTests.cs:147`）、Unity 客户端 `P0cApp.cs` 3 处。

**失败的测试：** `HitPathTests.SegmentGeometryUsesBodySizeAndHitPadFromTheRuleSet`，第 174 行。

```
// 高度：身体中心 0.8、半高 0.9、余量 0.15，所以 1.85 以内擦到，再高就从头顶飞过
Assert.True(HitGeometry.Segment(…, 1.8f, …));    // 第 173 行，仍通过
Assert.False(HitGeometry.Segment(…, 1.9f, …));   // 第 174 行，失败：Expected False, Actual True
```

原因：这条断言把旧的命中高度上限写死了。旧上限是 0.8 + 0.9 + 0.15 = 1.85 米，1.9 米高的弹道从头顶飞过。新上限是 1.8 + 0.15 = 1.95 米，1.9 米高的弹道擦到头顶。这正是裁定要的变化，所以代码没有错，是断言与新定义冲突。其余 194 个测试在试做状态下全部通过。

**撤回的核对：** 把试做时动过的 11 个文件恢复为第 1 项完成后的版本，与当时留的副本逐文件比较无差别；之后三道门重跑一遍（第 6 节的数字就是撤回之后的）。

**需要负责人决定：** 允许把第 174 行的探测高度从 1.9 改成高于 1.95 的数（例如 2.0），并把第 172 行注释改成新定义。只需改这一处，第 2 项就能按裁定完成。

### 基线前后对照（八角笼，20 局 × 300 秒）

“前”是现行基线 `docs/reports/baseline/2026-12-09-botbattle-after-respawn-reset.txt`，也是现在代码的输出。“后”是试做状态下跑出的数字，**仅供参考**：没有存为基线，`2026-12-09-botbattle-after-body-height.txt` 没有创建。

| 武器 | 击杀 | 死亡 | K/D | 每分钟伤害 | 命中 | 被闪避 % | 终结技 1/2/3 层 | 造成硬直 | 平均秒 | 被拒 | 被硬直 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 步枪 | 359 → 331 | 197 → 190 | 1.82 → 1.74 | 912 → 880 | 5651 → 5499 | 5.2 → 5.5 | — | — | — | — | 547 → 579 |
| 剑 | 349 → 378 | 453 → 456 | 0.77 → 0.83 | 870 → 901 | 2119 → 2189 | 3.6 → 3.9 | 48/426/101 → 36/429/93 | — | — | — | 813 → 833 |
| 激光 | 125 → 124 | 282 → 279 | 0.44 → 0.44 | 411 → 413 | 13528 → 13518 | 6.5 → 6.6 | — | 578 → 579 | 0.47 → 0.48 | 67 → 67 | 491 → 490 |
| 榴弹 | 343 → 349 | 176 → 181 | 1.95 → 1.93 | 907 → 930 | 2885 → 2961 | 4.4 → 4.5 | — | 2357 → 2422 | 0.30 → 0.31 | 185 → 190 | 495 → 502 |
| 锤 | 365 → 363 | 433 → 439 | 0.84 → 0.83 | 802 → 791 | 1317 → 1300 | 5.0 → 5.0 | 61/241/47 → 64/242/42 | 137 → 137 | 0.76 → 0.73 | 11 → 10 | 726 → 734 |

总击杀 1541 → 1545。任何一处判定差别都会让之后的对局走向分叉，所以单行的升降不能解读为“身高变化对这把武器的影响”。

试做状态下联网测试台的校正次数：T0 至 T4 为 0，T5 为 0.013，与现在相同。

## 5. 客户端引用修正清单（`packages/com.starstaker.p0c/Runtime/*.cs`）

**最终没有任何改动。** 检索了下列标识符：

| 标识符 | 结果 |
|---|---|
| `ElasticHit`、`Projectile.Rewind`、`SegmentHitRewound`（本步删除） | 没有引用 |
| `RayTargetRewound`、`MeleeTargetRewound`、`SegmentHitShell`、公开的 `MeleeTarget`、`AimTarget`（第 2 步改名或删除） | 没有引用 |
| `ReactionTicks`、`ComboAi`、`MatchRuleSet.PlayerUnit`、`PodUnitDefs`、`Simulation.Ticks`（第 2 步改名或改签名） | 没有引用 |
| 单位、武器编号常量 | 只用到 `MatchRuleSet.IsPlayerUnit`（`P0cApp.cs:718`），它还在 |
| `Proto.Version` | 没有引用；客户端通过核心的 `ClientCore` 握手，版本号随核心变 |
| `BodyCenter` | `P0cApp.cs:402、442、593` 共 3 处。第 2 项撤回后这个字段还在，所以不用改。第 2 项重做时这 3 处要改成新名字 |
| `BodyHalf`、`BodyTop` | 没有引用 |

`packages/com.starstaker.p0a` 也检索过，没有引用。

## 6. 验证记录

环境：.NET SDK 8.0。下面的数字都是第 2 项撤回之后、`dotnet build -c Release --no-incremental` 之后取得的。第 1 项刚做完时也跑过一遍，结果相同。

### 门 1 测试

```
$ cd tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental
    0 Warning(s)
    0 Error(s)
$ dotnet test -c Release --no-build
Passed!  - Failed:     0, Passed:   195, Skipped:     0, Total:   195, Duration: 3 s - P0b.Sim.Tests.dll (net8.0)
```

`server/` 下 `StarStaker.Server`、`P0b.Bench`、`P0c.NetBench`、`P1e.BotBattle` 都是 0 警告 0 错误。

### 门 2 机器人对战

```
$ cd server/P1e.BotBattle && dotnet build -c Release --no-incremental
$ dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp/fin | grep -v '^saved' \
    | diff ../../docs/reports/baseline/2026-12-09-botbattle-after-respawn-reset.txt -
（无输出，退出码 0）
```

输出写到 `/tmp`（`--out`），仓库里没有生成结果文件，所以没有需要删除的。`server/P1e.BotBattle/results/` 里有 4 个 `…_20261209_…` 文件（`004124`、`004528`、`011140`、`020000`），都在本步开工之前就有，不是本步生成的，没有删。

### 门 3 联网测试台

`cd server/P0c.NetBench && dotnet bin/Release/net8.0/P0c.NetBench.dll --out /tmp/fin`（8 个客户端，每档 600 秒虚拟时间）。

| 档位 | 校正/分钟 | 超过 50 厘米/分钟 | 出手数 | 出手争议 % | 击杀 |
|---|---|---|---|---|---|
| T0 无 | 0 | 0 | 2311 | 0.716 | 182 |
| T1 20ms 0% | 0 | 0 | 2305 | 0.905 | 185 |
| T2 80ms 0.5% | 0 | 0 | 2499 | 1.859 | 173 |
| T3 150ms 1% | 0 | 0 | 2325 | 4.554 | 182 |
| T4 250ms 3% | 0 | 0 | 2510 | 14.28 | 171 |
| T5 400ms 5% | 0.013 | 0 | 2683 | 31.752 | 156 |

每一格都与第 2 步报告的数字相同。

## 7. 未验证项与遗留问题

- **第 2 项未完成**，等第 4 节的决定。
- **授权外删掉的 2 行断言**（第 3 节）请确认。
- **Unity 侧没有编译验证。** 本机没有 Unity。
- **没有运行真实 WebSocket 服务器与真实客户端的握手。** 握手的读写两侧是对照着改的，`NetTests` 的 8 个测试走的是同一对 `ArenaHost` 与 `ClientCore`，全部通过；但真实网络上的端到端没有跑。
- 协议版本升到 16 后，旧版本的客户端构建连不上（主机收到版本不符的握手直接丢弃）。已部署的 Unity WebGL 构建需要重新打包。
- 第 2 项重做时有一点要留意：`BodyCenter` 现在身兼两职，一是自己的枪口、视线高度，二是瞄别人、看别人、追别人时取对方身上的那一点。试做时两种用法都改成了 `SightHeight`（数值不变，行为不变）。如果“瞄对方身上哪一点”应当是身高的一半（0.9 米），那是第三个概念，会再改一次基线，需要负责人说明。
- `Terrain` 的 `BodyHeight` 是从规则集抄来的一份（与现有的 `SightHeight` 同样做法）。不经 `Simulation` 或 `ClientCore`、直接 `new Terrain` 的代码拿到的是 0。现在只有 `ArenaTests.cs:245` 这样用，它不查头顶高度，不受影响。
