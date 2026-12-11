# starstaker

《星际地主》Starstaker。当前阶段：**P0 技术原型**——P0a 客户端压力（第一轮已完成）、P0b 服务器开销（第一轮已完成）、P0c 网页联机手感（自动测量已完成，可玩客户端待在 Unity 中验证）。

## 仓库结构

| 路径 | 内容 |
|---|---|
| `docs/design/` | 规则基准库 V0.24.2.1.3：`current/` 现行规则、`pending/` 待决、`deprecated/` 废弃登记、`trace/` 溯源矩阵、`roadmap/` 未展开主题、`prototype/` 原型规格 |
| `packages/com.starstaker.p0a/` | P0a 原型代码（Unity 本地包）。`Runtime/Core` 是不依赖 Unity 的纯 C#，`Runtime/Unity` 是渲染与测量，`Editor` 是初始化和构建工具 |
| `packages/com.starstaker.sim/` | 权威战斗模拟与联网公共代码（纯 C#，不依赖 Unity）。服务器和 Unity 客户端编译同一份源码 |
| `packages/com.starstaker.p0c/` | P0c 客户端：公共八角笼的可玩版本（Unity 本地包） |
| `server/StarStaker.Sim/` | 只有工程文件，编译上面那个包里的源码 |
| `server/StarStaker.Server/` | 八角笼服务器：WebSocket 对局，同时托管网页构建 |
| `server/P0b.Bench/`、`server/P0c.NetBench/` | P0b、P0c 的测量程序 |
| `tests/P0a.Core.Tests/`、`tests/P0b.Sim.Tests/` | 独立测试，不需要 Unity |
| `docs/reports/` | 各轮测试报告 |
| `tools/` | `serve.mjs` 本地 Web 服务器；`build.ps1` 命令行一键构建 |
| `unity/StarStaker/` | Unity 工程（**需要你在本机用 Unity Hub 创建**，见下） |

## 第一次运行（约 10 分钟）

1. 在 Unity Hub 安装 Unity 6，勾选 **Web Build Support** 模块（Windows 版构建不需要额外模块）。本工程使用 **6000.6.12f1**，P0 阶段不要升级。
2. Unity Hub → New project → 模板选 **Universal 3D** → Location 填 `D:\Programs\github\starstaker\unity`，Project name 填 `StarStaker`。
3. 关闭 Unity，打开 `unity/StarStaker/Packages/manifest.json`，在 `"dependencies": {` 下面加一行：
   ```json
   "com.starstaker.p0a": "file:../../../packages/com.starstaker.p0a",
   ```
4. 重新打开工程，菜单 **StarStaker → Old performance test (P0a) → 1 Setup (materials + scene)**。
5. 点 Play。画面左上出现菜单：选一个配置（默认快速模式：10 秒预热 + 60 秒测量），或 Run FULL MATRIX。

Unity 版本锁定为 6000.6.12f1（见 `docs/design/prototype/P0-PLAN.md` §四）。

## 构建与测量

- 菜单 **StarStaker → Old performance test (P0a) → 2/3/4** 分别构建 Web 多线程、Web 单线程、Windows。产物在 `unity/StarStaker/Builds/`。
- 打开 Web 构建：`node tools/serve.mjs unity/StarStaker/Builds/P0a-Web-ST 8080`，浏览器访问 `http://localhost:8080/`。
- 自动运行靠 URL 参数（Windows 版用命令行 `StarStakerP0a.exe -p0a "run=all&tier=PC-mid"`）：

| 参数 | 含义 | 默认 |
|---|---|---|
| `run` | `all` 或配置编号列表，如 `B,M1-300,S`；不带则显示菜单 | 菜单 |
| `dur` / `warm` | 每个配置的测量秒数 / 预热秒数 | 600 / 60 |
| `tier` | 手动标注设备档位，写进结果文件名，如 `PC-low`、`phone-mid` | 自动 pc/mobile |
| `tex` | 单位纹理边长 | 手机 256，PC 512 |
| `shadows` | 0/1 | 手机关，PC 开 |
| `post` | 跑完后把结果 JSON POST 到该地址 | 无 |

  正式测量示例：`http://localhost:8080/?run=all&tier=PC-mid`（16 个配置 × 11 分钟 ≈ 3 小时）。长时间测试：`?run=B&dur=3600`。
- 结果：Web 端自动下载 `p0a_<构建>_<档位>_<时间>.json` 和 `.csv`；Windows 端写到 `%USERPROFILE%\AppData\LocalLow\<公司>\<产品>\p0a\`。每跑完一个配置都会存一份中间结果，手机浏览器中途崩溃时已完成的数据不丢，下次打开会提示上次停在哪个配置。
- 判定：每个配置的 `verdict` 字段按 G-P0a 给出 PASS/FAIL（帧时间 P95 ≤ 50ms、破坏事件单帧 ≤ 100ms、长时间 P95 劣化 ≤ 20%）。`S` 配置只记录。

### 手机测试注意
- 手机和电脑在同一 Wi-Fi 下，用 `http://电脑IP:8080/` 可以打开**单线程**构建。
- **多线程**构建需要 SharedArrayBuffer，浏览器只在 https 或 localhost 下提供。手机上测多线程构建，需要把构建目录放到支持自定义响应头的 https 静态托管（需发送 `Cross-Origin-Opener-Policy: same-origin` 和 `Cross-Origin-Embedder-Policy: require-corp`），或用 https 隧道转发本地端口。

## P0b：服务器开销（不需要 Unity）

需要 .NET 8 SDK。在仓库根目录：
```
dotnet test tests/P0b.Sim.Tests
dotnet run -c Release --project server/P0b.Bench -- --label 机器名
```
十几秒跑完，结果写到 `results/p0b_*.json` 和 `.csv`。场景、判定标准和未覆盖的内容见 `docs/design/prototype/P0b-SERVER-COST.md`，第一轮结果见 `docs/reports/P0b-round1.md`。

## P0c：八角笼可玩版本与联网手感

```
dotnet run -c Release --project server/P0c.NetBench -- --lagcomp 200
dotnet run -c Release --project server/StarStaker.Server -- --www unity/StarStaker/Builds/P0c-Web
```
第一条是自动测量（不需要 Unity）；第二条启动服务器。Unity 里用菜单 **StarStaker → 1 Start or restart the game server** 启动服务器（一个服务器开所有玩法，玩法在游戏的进入界面里选），然后点 Play 即可进入；网页版用 **2 Build Web** 构建后访问 `http://localhost:8080/`。详见 `docs/design/prototype/P0c-NETCODE.md`，第一轮结果见 `docs/reports/P0c-round1.md`。

## 不开 Unity 也能跑的测试

```
dotnet test tests/P0a.Core.Tests
```
覆盖测试矩阵、地图生成（组件数严格等于配置、确定性、无重叠）、单位脚本（数量与编成、10 分钟模拟不出界、弹道上限）、帧时间统计与关卡判定、结果 JSON 格式。

## 当前状态

见 `packages/com.starstaker.p0a/README.md`。
