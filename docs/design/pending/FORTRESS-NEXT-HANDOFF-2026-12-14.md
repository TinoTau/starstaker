# 星际地主 交接归档：现状与工作流程（2026-12-14 19:10）

给下一段对话用。配套文件：《星际地主_堡垒后续十一项_待开发清单_2026-12-14》和《提示词_堡垒后续十一项》。三份都在 Project 里；仓库里是 `docs/design/pending/` 下的 `FORTRESS-NEXT-HANDOFF-2026-12-14.md`、`FORTRESS-NEXT-ITEMS-2026-12-14.md`、`FORTRESS-NEXT-PROMPT-2026-12-14.md`。

## 一、项目与位置
- 星际地主 / Starstaker：Unity 网页游戏。确定性的 C# 模拟 `packages/com.starstaker.sim` 由服务器和 Unity 客户端 `packages/com.starstaker.p0c` 共用。
- 仓库在用户电脑上：`D:\Programs\github\starstaker`（电脑上的 shell 里是 `$HOME/mnt/starstaker`）。
- 设计归档：`docs/design/increments/V0.27.4_unified_build_architecture.md`（堡垒、载具、首领、内部世界的统一架构；所有 ARC- 裁定和用户原话都在这里）。每做一步还在 `docs/design/increments/V0.27.3_inner_world.md` 末尾记一行。
- 代码规范：`docs/CODING-STANDARDS.md`。

## 二、到哪儿了
- 最后一次同步：**r307**。用户在 2026-12-14 18:34 提交过一次（到 r306）；19:04 说要再提交（r307）。**开工前先问或看 `git status`，确认 r307 提交了没有。**
- 协议版本：**v90**（网页版还没按 v90 重新打包，另外多了一个着色器 `Runtime/Resources/P0cLens/CommandLens.shader`）。
- 最后一个裁定编号：**ARC-R380**，下一个是 **ARC-R381**。
- 设计文档最后一节：**一百四十四**（末尾附了 R380 的确认），下一节是 **一百四十五**。
- 检查结果（r307）：模拟测试 737、遥测测试 20 全过；三个基线差异 0；六个服务器 0 错误；客户端编译通过。

## 三、今天（12 月 14 日）堡垒做到的样子
- **每座功能设施都是一间带大门的屋子**（`FacilityRoom`、`Terrain.FortRooms`，在 `CommandRoom.cs`）：挡人的是壳（三面墙、大门两侧的两段、屋顶），大门在零件自己 +x 的那一面。指挥室是其中放了复活点、储物箱、传送门的那一间；别的屋里是空的。
- **屋里的规矩**：只有守方玩家本人走得进去；进屋变成 1/3 大小、只能走路，敌方看不到、打不到（`Simulation.Sheltered`、`Untouchable`）；土著、机器人、载具被挡在外面（`FortRoomKeepsOut`）。
- **门口**：走到大门口（门洞里，或门外 0.5 米以内、正对门洞）人就先变小；出了屋要等原样大小放得下才变回去（`MotorState.CommandSmall`，`PlayerMotor.StepAs`）。
- **只有指挥室才有的**：守方在里面出生、复活（被毁就不能复活，但不算输）；储物箱（交互键 G 把背包素材全部存入，带出局外；只有站在储物箱旁才能换装）；16 个传送门（第 k 个绑第 k 个载具位，按 G 传到车旁，每个亮着的门耗电 5）；出生、复活后第一次走出大门有 30 秒无敌（期间不能攻击，离开大门 8 米就没了）。代码在 `CommandRoom.cs`、`CommandBox.cs`。
- **画面**：俯视时自己所在的那间透视屋顶、墙画矮、镜头拉近。第三、第一人称下有两面“透镜”（`ArenaView.Lens.cs`、`P0cApp.Focus.cs`）：自己在屋里，屋外的一切以大门为中心缩到 1/3；自己在屋外，透过每间屋的门洞看到的是放大 3 倍的屋内（用模板圈出门洞，着色器 `CommandLens.shader`）。
- **堡垒必须有指挥室**（`FortSpec`），不能给指挥室挂内部关卡。
- **用户的产区**：已补建指挥室（中心 383, 364，大门朝 +x），能开局。改之前的备份：`backups/zones_before_command_room_20261214_1850.db`。
- **用户存的两座蓝图**（`data/forts.db` 里两条，都叫 `my-fortress`，编号 94cc21…、4a14a3…）**没有指挥室，没有动过**。不要覆盖它们（同名保存会覆盖，ARC-R337）；测试时用一次性的名字、用完删掉。

## 四、还没在 Unity 里看过的（只有自动测试，或完全没验）
- 第三人称下进出门（用户截图里卡住、手臂被放大的那种情况，改了代码没有再看）。
- 屋里有队友时，从屋外透过门洞看到的人；真有单位从门口经过时凹透镜的效果；第一人称。
- 储物箱真的存入素材；储物箱旁按 I 换装。
- 走进能源设施；土著被挡在设施门外；设施被毁以后。
- 网页版（WebGL）里放大镜的着色器能不能用。
- 中途退出时钱和背包带回仓库（ARC-R364）。

## 五、必须遵守的规矩（用户定的）
1. **不要 git commit、不要 push。** 用户自己提交。每次同步后提醒哪些还没提交。仓库里的 git 只读着用。
2. 用中文回答。
3. 用户的每一条裁定都记进设计文档：给编号（ARC-R…），照抄用户原话。
4. 和归档对不上的地方先指出来，不要自己改设计（“不要自己瞎改”“不要乱设计”）。自己先定的做法要标出来，列成“Claude 先定的做法（请用户确认）”。
5. 问之前先翻归档和历史，定过的事不要再问。用户说冻结的话题不再问，细节按冻结的规则自己定并记档。
6. 一件事只有一套逻辑、一个数据来源（SSOT）；不做悄悄的兜底。能用机制平衡的不靠改个别数值；能搭框架的不写一串 if/else。
7. **不放宽测试。** 只有新裁定或协议、签名变了才改写断言，改了哪条逐条报告。
8. 代码文件最好不超过 500 行，超了就拆。修的时候按代码规范来，方法接口能复用就复用、能合并就合并。
9. 开子代理之前先问用户。不要安排以后的自动跟进。
10. 用户说可以才操作 Unity；用户在用电脑时不要动屏幕；用完释放电脑控制。
11. 美术以后再做；到了要定美术风格的时候告诉用户。密钥不经过 Claude（Tripo 的密钥在环境变量 TRIPO_API_KEY 里）。
12. 检查全过、基线差异 0 才同步。
13. 汇报时说清楚：做了什么、检查结果、Unity 里看过什么、**没看过什么**。

## 六、这段对话里用的工作流程（下一段对话要自己重建工作区）
这段对话是在云端工作区里改代码、跑检查，再把改动同步到用户电脑上的。**云端工作区不会带到下一段对话**，需要重新建：把仓库里的 `packages`、`server`、`tests`、`tools`、`docs/reports/baseline` 取到云端（电脑上的 shell 里打包，再用取文件的工具拿过来），装 .NET 8 SDK。

### 检查脚本（原样）
```bash
#!/bin/bash
export PATH=/opt/dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
R=<仓库在云端的位置>
echo "== 1 sim tests"
cd $R/tests/P0b.Sim.Tests && dotnet build -c Release --no-incremental -v q -nologo 2>&1 | grep -E "error|Warn.*[1-9] |Error" | head -20
dotnet test -c Release --no-build 2>&1 | grep -E "Passed!|Failed!|Failed |error" | head -30
echo "== 2 telemetry"
cd $R/tests/P2a.Telemetry.Tests && dotnet test -c Release 2>&1 | grep -E "Passed!|Failed!|Failed |error" | head
echo "== 3 octagon baseline"
cd $R/server/P1e.BotBattle && dotnet build -c Release --no-incremental -v q -nologo 2>&1 | grep -E " error " | head
dotnet bin/Release/net8.0/P1e.BotBattle.dll --out /tmp | grep -v '^saved' | diff - ../../docs/reports/baseline/2026-12-11-botbattle-after-laser-rework.txt | wc -l
echo "== 3b shell-arena"
dotnet bin/Release/net8.0/P1e.BotBattle.dll --arena shell-arena --matches 6 --seconds 120 --out /tmp | grep -v '^saved' | diff - ../../docs/reports/baseline/2026-12-13-botbattle-shell-arena-after-arc-bullets.txt | wc -l
echo "== 3c mini-planet"
dotnet bin/Release/net8.0/P1e.BotBattle.dll --arena mini-planet --matches 6 --seconds 120 --out /tmp | grep -v '^saved' | diff - ../../docs/reports/baseline/2026-12-13-botbattle-mini-planet-after-arc-bullets.txt | wc -l
echo "== 4 six servers"
for p in StarStaker.Server P1k.PveMatch P1m.SetDuel P0b.Bench P0c.NetBench P1n.SquadMatch; do
  cd $R/server/$p && r=$(dotnet build -c Release -v q -nologo --no-incremental 2>&1 | grep -cE " error "); echo "$p errors=$r"; done
echo "== 5 client"
cd $R/tools/client-compile-check && dotnet build -v q -nologo --no-incremental 2>&1 | grep -E " error |Build succeeded|Warn" | sort -u | head -20
```
- 一定用 `--no-incremental`：增量编译出过假的失败。
- 客户端在云端只能查“编不编得过”（`tools/client-compile-check`，Unity 的东西是空壳）；着色器、画面只能在 Unity 里看。
- 测试之间共用一个静态量 `NetHarness.Units`：单独跑一条联网测试和整套一起跑，结果可能不同，以整套为准。

### 同步到电脑的步骤
1. 找出改过的文件；改之前电脑上那一份的 md5 先记下来。
2. 打成一个包，连同“改之前的 md5”“改之后的 md5”一起送到电脑。
3. 在电脑上：先核对改之前的 md5（确认用户没有在这期间改过这些文件），解包覆盖，再核对改之后的 md5，删掉临时文件。
4. 设计文档追加一节，`V0.27.3_inner_world.md` 追加一行。
5. Project 里写一份同内容的文档。
- 电脑上的 shell 默认不能删文件（临时文件能删是因为之前批准过）；数据库用 sqlite 改时加 `pragma journal_mode=memory`。

### 操作 Unity（屏幕 1389×868）
- 重新编译：点一下 Unity，`ctrl+r`，等约 45 秒，看 Console 有没有红色。
- 启动服务器：菜单 StarStaker → “1 Start or restart the game server”，等约 45 秒（会弹出一个终端窗口挡住 Unity）。**协议变了必须重启服务器。**
- 进出 Play：`ctrl+p`（第三人称下游戏锁着鼠标，点不到 Play 按钮，用快捷键）。
- 大厅里的按钮要“移过去、按下、等 0.3 秒、松开”才点得中，有时还要先晃一下鼠标；对局里的 leave 经常点不中，直接 `ctrl+p` 两次回大厅。
- 一次批量操作里等待的总时长不要超过 50 秒。

## 七、代码地图（堡垒相关）
| 内容 | 文件 |
|---|---|
| 蓝图、零件种类、定型 | `Blueprint.cs`、`VehicleEditor.cs`（零件目录） |
| 堡垒的规矩（必须有什么） | `FortSpec.cs` |
| 堡垒放进地形、挡人的方块体、门 | `Fortress.cs` |
| 设施的室内、指挥室 | `CommandRoom.cs`、`CommandBox.cs` |
| 供电与断电 | `FortPower.cs` |
| 损伤与维修 | `FortRepair.cs` |
| 渗透、内部世界的入口 | `Infiltration.cs` |
| 产区里落堡垒、价钱 | `ZoneFort.cs`；服务器 `StarStaker.Server/Api.cs`、`StarStaker.Telemetry/Estates.cs` |
| 人的移动（进屋变小等） | `Motor.cs`、`MotorState.cs` |
| 协议 | `Net/Protocol.cs`、`Net/Protocol.Segments.cs` |
| 画堡垒、画壳 | `ArenaView.Marks.cs` |
| 两面透镜 | `ArenaView.Lens.cs`、`P0cApp.Focus.cs`、`Resources/P0cLens/CommandLens.shader` |
| 指挥室的界面与提示 | `P0cApp.PveView.cs`、`P0cApp.Menu.cs`、`P0cApp.Input.cs` |
| 测试 | `tests/P0b.Sim.Tests/PveMatchTests.Command.cs`、`PveMatchTests.CommandBox.cs`、`CommandRoomTests.cs` |
