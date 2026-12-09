# 2026-12-09 第 8 份：PVE-43 至 PVE-63 的落实（主会话直接修改，未用子代理）

## 1. 结论

用户 09:21、09:32、09:44 的裁定全部落实或做了占位。测试 273 个通过；八角笼机器人对战与基线 `baseline/2026-12-09-botbattle-after-body-height.txt` 逐字一致；八角笼联网各档校正为 0（T5 由 0.013 变为 0）。协议 19 → 20。

## 2. 改动

| 裁定 | 改动 | 位置 |
|---|---|---|
| PVE-43 | 服务器尚未处理过本机输入（ack 为 0）时，从服务器状态起重放已发出的输入，不再丢弃；握手时清空预测历史 | `Net/ClientCore.cs` Reconcile、ReadWelcome |
| PVE-48 | `WeaponDef.SweepShowSec` 0.2 → 0.25；客户端自己的横扫改用同一个字段 | `Rules.cs`、`Net/ClientCore.cs` |
| PVE-57 | `Terrain.NearestWall` 增加 `reachHeight`：近战只选够得着的墙 | `Fortress.cs`、`Pve.cs` |
| PVE-58 | 时间到，`Winner` 为守方 | `Pve.cs` EndMatch |
| PVE-59 | 沙虫咬首领扣 `WormBossFraction`（0.25）× 总血量，每轮一次 | `Pve.cs`、`PveRules.cs` |
| PVE-60 | 删除破顶落石伤害；`RoofDebrisRadius/Damage` → `RoofBreakRadius`（只用于显示） | `Pve.cs`、`PveRules.cs` |
| PVE-44 | 删除 `PartDef.SeverEffect/SeverValue` 与 `PartEffect.ReachMul`；新增 `SeverLength`（1/3，只用于显示） | `Rules.cs`、`Contracts.cs`、`Simulation.cs` |
| PVE-62 | 只有玩家的攻击计入部位 | `Simulation.cs` Damage |
| PVE-51、63 | `MatchParams.Party`（1 至 4）；全员入场时开战；开战后握手、入场一律回 `RejectInProgress` | `Rules.cs`、`PveRules.cs`、`Pve.cs`、`Net/Protocol.cs`、`Net/ArenaHost.cs`、`Net/ClientCore.cs`；服务器 `--party` |
| PVE-55 | 水位上涨后，脚在深水里的单位被送回最近站过的干地（`Entity.LastDry`、`Shore`） | `Pve.cs`、`Simulation.cs` |
| PVE-61 | 机器人、怪物被卷走时在 `DisplaceSec` 内沿直线贴地移动（`CarryFrom/To/StartTick/EndTick`）；玩家仍是这段时间不在场，客户端按 `Displaced` 事件画一个移动的亮圈 | `Pve.cs`、`Simulation.cs`、`P0cApp.cs` |
| PVE-47 | 删除 `PlayerBodiesCollide`；所有场地一条规则（见第 3 节） | `Simulation.cs`、`Rules.cs` |
| PVE-52 | 远处的非玩家单位显示时刻再往回拨“样本间隔 − 近处间隔” | `Net/ClientCore.cs` GetRemote |
| PVE-53 | `MatchRuleSet.EdgeBuffer`（pve-zone 6 米，其余 0）；玩家不能往缓冲带里走得更深 | `Rules.cs`、`Terrain.cs`、`Motor.cs` |
| PVE-49 | `ArenaHost.BotTuning`；服务器 `--bot 字段=数值` | `Net/ArenaHost.cs`、`StarStaker.Server/Program.cs` |

## 3. 占位做法（等手感测试后裁定）

1. **玩家与敌方单位的碰撞（PVE-47）**：只把对方挤开，玩家自己不被推、也不被挡住；首领（吹不动的单位）挤不动，玩家可以穿过它。原因：让玩家被挡住需要把“别的单位的位置”放进客户端预测，否则会产生位置校正。高度相差超过身高时不算碰到。
2. **被卷走的过程（PVE-61）**：直线、匀速、贴地，用时 `DisplaceSec`（2 秒）。玩家在服务器上这段时间不在场（不可被攻击）；机器人、怪物在场且可被攻击。
3. **被水漫过（PVE-55）**：水每涨一级检查一次；送回的地方若下一级又被淹，会再送一次。找不到干地时抛异常（64 圈 × 4 米）。
4. **远处单位平滑（PVE-52）**：远处单位的显示比近处晚最多 4 个快照；玩家向 30 米外的单位开火时，服务器的延迟补偿没有计入这段额外延后。
5. **边缘缓冲带（PVE-53）**：6 米。怪物从边界内 2 米处出现、飓风把人吹到边界内 3 至 11 米，都在带内，可以往外走。
6. **小队（PVE-63）**：人数是服务器启动参数。掉线的队员开战后回不来（协议里没有玩家身份）。邀请、传送、放弃回到战前状态属于大厅层，未实现。
7. **斩断的视觉（PVE-44）**：数据里有 `SeverLength`，客户端尚未按它画断口。

## 4. 测试改动

- 原有测试（第 1 至 4 步）改了两处：`HitPathTests` 钉住横扫 6 帧的断言改为 8 帧（PVE-48 改了数值）；`LandformTests` 一处初始化删掉了已不存在的 `PlayerBodiesCollide`。
- 第 5 步的 PvE 测试改了 8 条：破顶落石、时间到胜负、沙虫与首领、机器人计入部位、四人中途加入（改为“到齐开战、开战后拒绝”）、近战选墙、飓风与暴雨（非玩家单位改为途中再到达）。
- 新增 2 条：水漫过后送回岸上；边缘缓冲带。

## 5. 验证记录

- `dotnet test -c Release`：273 通过。
- 八角笼机器人对战：与基线逐字一致。
- `P0c.NetBench`（八角笼，8 客户端，每档 600 秒）：T0 至 T5 校正全为 0。
- `P0c.NetBench --zone canyon --civ 2 --clients 4 --seconds 300 --roam 40`：T0 至 T5 全为 0。平原 1 级同样参数在这一轮中途（碰撞规则改完、高度条件与边缘缓冲带还没加时）跑过一次：T4 出现 1 次 18 厘米的校正，原因没有查，推测是象限被毁时的已知问题；最终代码没有重跑平原。
- `P1k.PveMatch --landform canyon --civ 1`：一局跑完（负，896 秒），最大帧 39.6 毫秒。

## 6. 未验证

- 整张 5 × 5 结果表没有重跑；碰撞与卷走的改动会改变各局结果。
- `zone-4v4` 系列因 PVE-47 行为改变，没有量新的数字。
- 客户端的亮圈、远处平滑没有在联网对局里看过效果。

## 7. 补充（10:23 的裁定，PVE-64 至 66）

- `UnitDef.WindImmune` 改名为 `Immovable`（吹不动、挤不动是同一件事），新增 `UnitDef.Height`（首领 9 米；0 表示用规则集的身高）。
- 碰撞规则（`Simulation.cs` 的挤开一段）：玩家挤开敌方机器人、怪物和能源动物，自己不动；玩家穿过友军机器人和别的玩家；首领不让路，碰到它的单位被挡到它身体之外，玩家也是；有玩家参与时按高度判断碰不碰得到。
- 占位之处：玩家被首领挡开是服务器把玩家推出去的，客户端没有预测，贴着首领时会有位置校正。载具（PVE-65）核心里没有，未实现。
- 新增测试 `WhoPushesWhomWhenBodiesOverlap`；共 274 个通过。八角笼基线逐字一致。

## 8. 补充（10:36：测试用的对局选项）

- 新增数值覆盖：`MatchParams.Tuning`（“路径=数值”的列表），`MatchRuleSet.ApplyTuning` 在按名字造出规则集之后逐条套上；握手里原样发给客户端。协议 20 → 21。写错路径或数值时报错并列出可用字段。
- 新增 `Pve.HeavyEntryDist`：大于 0 时精英与首领直接在离堡垒这么远处登场。
- 服务器与 `P1k.PveMatch` 新增 `--set 路径=数值`（可多次）。
- Unity 菜单 StarStaker/P0c/PvE test options：10 种情况（正常、首领立刻出场、只有首领、每 30 秒一个精英、地貌事件 20 秒内发生、没有怪物、开局重兵、堡垒十倍耐久、堡垒很脆、3 分钟短局）与机器人队友数量（0、1、3）；记在编辑器偏好里，下次启动服务器时生效。
- 新增测试 `TuningOverridesReachTheClientAndBadOnesAreRefusedWithAReason`；共 275 个通过，八角笼基线逐字一致。
- 无头试跑：“首领立刻出场”在平原 1 级、4 个机器人玩家下 67 秒打死首领（破坏 1 个部位）；“只有首领”在沙漠 61 秒。说明首领 15000 的血量在被 20 台机器人加 4 名玩家集火时撑不到一分钟。
- 数据收集与调参的提案：`docs/design/increments/V0.27.0_telemetry_tuning.md`（未实现，待裁定）。
