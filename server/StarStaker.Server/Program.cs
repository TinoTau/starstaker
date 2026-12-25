// 八角笼服务器（P0c）。一个进程一个八角笼实例：
//   /ws           对局的 WebSocket。带 --rooms 启动时可以加查询串选一个房间，不必重启服务器换玩法：
//                 /ws?mode=station|shell|planet|vehicleyard|pve[&landform=plain..][&civ=1..5][&bots=N][&party=N][mode=pvp: &zone=星球:编号&side=att|def&foe=档案&ally=档案][&set=路径=数值][&fort=编号]...
//                 同样的查询串进同一个房间；房间在第一个人连上时创建，空了 RoomIdleSec 秒后关掉。不带查询串进命令行指定的那一个
//   /status       运行状态（JSON）
//   /p0c-result   客户端上传测量结果（POST），存到 results/
//   /account/register、/account/login   注册、登录（POST，JSON：name、password）；登录返回令牌（V0.27.0）
//   /telemetry    客户端上报对局之外的活动（POST，带令牌；记录种类见 StarStaker.Telemetry/Schema.cs）
//   /levels       玩家关卡（ARC-R186）：POST 上传（要登录，正文是 LevelUpload.Pack 的写法；核对通关录像后才收）；
//                 GET 列出全部（纯文本，一关一行，制表符隔开：编号、横版 side 或箱庭 box、是不是自己传的 mine 或 -、名字、
//                 游玩次数、通关次数、点赞数、单人最快用时秒数（没有为 -）、给不给土著堡垒用 native 或 -（不是测试服务器就空着）——ARC-R192、R195，STN-R149）
//   /vehicles     玩家的载具（ARC-R249）：POST 存一辆（带身份，正文是蓝图文本；验证不过不收），回“ok 编号”；GET 自己存过的（编号、名字）；
//   /vehicles/编号 GET 这一辆的蓝图文本（客户端登记后用 /ws?mode=vehicleyard&vehicle=编号 进试验场试开）；
//   /forts、/forts/编号  玩家的堡垒（ARC-R299、R303），用法与 /vehicles 一样（验证用 FortSpec，连建筑挂的关卡一起查）；PvE、产区闲逛、渗透测试的房间用 fort=编号 选它
//   /looks        玩家的 AI 识别的物体（STN-R128）：能绑在家具上换外观，用法见 LooksApi.cs
//   /zone         自己的产区（WLD-48；ARC-R314 至 R318）：GET 地貌、种子、地主仓库里的素材、立着的那一座（ZoneState 的写法；第一次来就开一个新产区）
//   /zone/place   POST 把存过的一座堡垒落到自己的产区：fort=编号&x=&z=&turn=0..3&mode=replace（整座换掉）|add（在原地加建，重合的拆掉）；
//                 多退少补，素材从仓库扣；回新的产区（ZoneState）。PvE、产区闲逛、渗透测试的房间用 zone=mine 进自己的产区
//   /chat         聊天：世界、星系、小队、自建的频道（STN-R170），用法见 ChatApi.cs
//   /exchange     全服共用的交易所（ARC-R339、R340）：GET 现在挂着的单（一行一笔：order 编号 素材 份数 单价 mine|other）；POST /exchange/sell?material=&count=&price= 挂单卖（素材从仓库进挂单）；
//                 POST /exchange/buy?material=&count= 从最低价的开始买；POST /exchange/cancel?id= 撤单；POST /exchange/test-data 测试用：加一些货币、放几笔不同价钱的挂单（ARC-R342）
//   /zone/repair  POST 用仓库里的素材修自己的堡垒，不够的用货币去交易所买（ARC-R330、R339）；/zone/autorepair?on=1|0 结算后自动修；/zone/power?plan= 供电计划（哪几栋关着、断电的先后，STN-R67 第 3 步）；/zone/test-materials 测试用：每种素材加一批（ARC-R331）；/zone/rename?name= 给自己的产区起名字（STN-R70；空的是不起名）
//   /vehicles/draft、/forts/draft、/side-levels/draft、/box-levels/draft  GET 自己在拼装台上最后拼的那一份（带身份；没有回空的）
//   /side-levels、/box-levels（后面加 /编号）  自己存着的横版关卡（STN-R135）、箱庭关卡（STN-R142），用法与 /forts 一样；都还没上传，只有自己拿得到。通关了上传走 /levels
//   /vehicles/编号、/forts/编号  DELETE 删掉自己存的一份；同一个人同一个名字再存，新的换掉旧的（ARC-R337）
//   /levels/编号  GET 这一关的蓝图文本（客户端按它造出同一份规则集：一个人在本机玩，几个人用 /ws?mode=level&level=编号 进房间）；
//                 DELETE 删关（只有上传者，带身份；ARC-R194）
//   /levels/编号/native?on=1、0  POST 自己传的一关给土著堡垒用、收回（只有带 --test-data 的服务器，STN-R149.1）
//   /levels/编号/play   POST 在本机开始玩这一关：游玩次数加一（带身份，STN-R157）
//   /levels/编号/clear  POST 在本机单人走到了终点：正文是录像（LevelProof 的写法），服务器重放认了才记通关和用时，回“ok 秒数[ best]”（带身份）。多人的走 /ws?mode=level，由房间记
//   /levels/编号/like  POST 点赞（带身份；通关过这一关才能点，一人一次；ARC-R16a、R192）
//   其余路径      托管网页构建（带跨域隔离响应头，支持 Unity 的 .br/.gz 压缩文件）
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using SIPSorcery.Net;

static partial class Program
{
    sealed class WsOutbox : IUnreliableOutbox
    {
        public volatile RTCDataChannel Dc;
        public bool UnreliableReady { get { var d = Dc; return d != null && d.readyState == RTCDataChannelState.open; } }
        public void SendUnreliable(byte[] data, int len)
        {
            var d = Dc;
            if (d == null) return;
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            try { d.send(copy); } catch { }
        }

        public readonly BlockingCollection<byte[]> Queue = new BlockingCollection<byte[]>(new ConcurrentQueue<byte[]>());
        public void Send(byte[] data, int len)
        {
            var copy = new byte[len];
            Buffer.BlockCopy(data, 0, copy, 0, len);
            if (Queue.Count < 2048) Queue.Add(copy); // 客户端收不动时不无限堆积
        }
    }

    static readonly object gate = new object();
    static ArenaHost host;
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static double tickMsSum, tickMsMax; static long tickCount;
    static double Now { get { return clock.Elapsed.TotalMilliseconds; } }

    /// <summary>
    /// 按场地与选项开一个对局宿主（命令行的那一个、--rooms 的每个房间共用）。arena：shell、planet、cylinder，或规则集的名字（station 是空间站）。
    /// 负数、null 表示“没给”：用规则集的默认。选项不合规则集时抛 ArgumentException 并说明原因。
    /// </summary>
    static ArenaHost MakeHost(string arena, string landform, int terrainSeed, int monsters, int civ, int party, int bots, string[] tuning, float lagComp, float roundSec, int roundsPerTerrain, int seed = -1)
    {
        // 入口的词各对应一个规则集；别的取值就是规则集的名字，不认识的名字由 MatchRuleSet.Create 报错并列出认识的
        var word = MatchEntries.Find(arena);   // 入口的词（shell、planet、cylinder、station……）各对应一个规则集，见 MatchEntries
        string ruleSet = word != null && word.Name == EntryName.Fixed ? word.RuleSet : arena;
        var p = MatchRuleSet.Create(ruleSet).Params;
        if (lagComp >= 0f) p.LagCompMaxMs = lagComp;
        if (roundSec > 0) p.RoundSec = roundSec;
        if (roundsPerTerrain > 0) p.RoundsPerTerrain = roundsPerTerrain;
        if (landform != null) p.Landform = (Landform)Enum.Parse(typeof(Landform), landform, true);
        if (terrainSeed >= 0) p.TerrainSeed = terrainSeed;
        if (seed >= 0) p.Seed = seed;   // 对局种子（双船：对称地貌按它挑；-1 用规则集默认的）
        if (monsters >= 0) p.Monsters = monsters;
        // 有 PvE 对局的规则集默认开一局 1 级文明的；civ 0 明确不开。没有 PvE 对局的规则集给了文明等级由 MatchRuleSet.Create 报错
        var zoneMatch = MatchRuleSet.Create(ruleSet).Pve;
        if (civ >= 0) p.CivLevel = civ; else if (zoneMatch.Enabled && !zoneMatch.Pvp) p.CivLevel = 1;   // 产区 PvP 没有土著：不带文明等级
        if (p.CivLevel > 0 || zoneMatch.Pvp) p.Party = party;   // 产区 PvP：party 是每一方几个人（TPL-R80）
        p.Tuning = tuning;
        var rules = MatchRuleSet.Create(ruleSet, p);
        if (!rules.LandformTerrain && (landform != null || terrainSeed >= 0)) throw new ArgumentException("landform and terrain seed apply to rule sets with generated terrain (pve-zone); '" + ruleSet + "' has fixed terrain");
        if (!rules.DynamicJoin) throw new ArgumentException("rule set '" + ruleSet + "' starts with every seat taken, so nobody could join over the network");
        // 没有指定机器人数量时：把所有队伍填满，留一个位置给玩家；PvE 对局里玩家是一队，默认不放机器人玩家
        if (bots < 0) { int slots = 0; for (int f = 0; f < rules.Factions.Length; f++) slots += rules.Factions[f].Players; bots = rules.Pve.Active ? 0 : slots - 1; }
        var host = new ArenaHost(rules, Math.Max(0, Math.Min(15, bots)));
        host.VehicleSource = id => vehicles != null ? vehicles.Blueprint(id) : null;   // 对局里造载具（ARC-R250）：玩家存过的载具从这里取
        // 对局里当场建造（TPL-R15、R21、R24）：只能用自己存的堡垒；进场时把自己的仓库带进对局
        host.FortSource = (who, id) => forts != null ? forts.BlueprintOf(id, who) : null;
        // 面对面交易（STN-R72.4）：素材和钱两个人的在同一笔里动；被对方屏蔽的人发不了
        host.TradeCommit = (a, giveA, b, giveB) => estates == null ? "this server keeps no warehouses" : estates.Trade(a, giveA.Materials, giveA.Coins, b, giveB.Materials, giveB.Coins);
        host.TradeBlocked = (from, to) => accounts != null && accounts.Blocks(to, from);
        // 蓝图试验场的拼装台（STN-R61、R86）：每人每种一份草稿存服务器（载具存在载具的库里、建筑存在堡垒的库里）；旁观时好友优先
        host.DraftLoad = (who, kind) => DraftStore(kind)?.Draft(who);
        host.DraftSave = (who, kind, text) => DraftStore(kind)?.SetDraft(who, text, DateTime.UtcNow);
        if (estates != null) host.WarehouseStock = who => estates.Stock(who);
        host.AreFriends = (a, b) => accounts != null && accounts.AreFriends(a, b);
        host.FieldCarPay = (who, cost) => estates == null ? "this server keeps no warehouses" : estates.TakeMaterials(who, cost, rules.Materials);   // 游历里随地拼的车变成车时一次扣（STN-R93.2）
        // 进局时冻结仓库（TPL-R59）：押在别的对局里的带不进来（这一局能花的只有投进船里的）
        host.WarehouseSource = who => estates == null ? null : estates.HoldWarehouse(who, host) ?? new int[rules.Materials.Length];
        host.WarehouseRelease = who => WarehouseLocks.Release(who, host);
        host.WarehouseHold = who => WarehouseLocks.Hold(who, host);
        host.OnCallFailed = (what, e) => Console.WriteLine("room " + rules.Name + ": " + what + " failed: " + e.GetType().Name + ": " + e.Message);   // 交易、拼车等回调出错：记下来，房间照常（ArenaHost.Calls.cs）
        return host;
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        var botTuning = new List<string>(); var tuning = new List<string>();
        string dataDir = "data", group = "default"; int keepDays = 90;
        bool botsGiven = false; int port = 8080, bots = 7; float lagComp = -1f /* 小于 0：用规则集的默认值 */, roundSec = -1; int roundsPerTerrain = -1;
        string www = null, results = "results", arena = "station", landform = null; int terrainSeed = -1, monsters = -1, civ = -1, party = 1;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i], v = i + 1 < args.Length ? args[i + 1] : null;
            if (a == "--port") { port = int.Parse(v); i++; }
            else if (a == "--bots") { bots = int.Parse(v); botsGiven = true; i++; }
            else if (a == "--set") { tuning.Add(v); i++; }              // 覆盖规则集里的一个数值：--set 路径=数值，可以给多次（写法见 MatchRuleSet.ApplyTuning）。例：--set Pve.MatchSec=240
            else if (a == "--tuning-file") { tuning.AddRange(MatchRuleSet.ParseTuning(File.ReadAllText(v))); tuningFile = v; i++; } // 从文件读覆盖（每行一条，# 为注释）；自动测试与试玩用同一个文件
            else if (a == "--bot") { botTuning.Add(v); i++; }           // 机器人玩家的打法参数：--bot 字段=数值，可以给多次（字段见 BotDifficulty，PVE-49）
            else if (a == "--lagcomp") { lagComp = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--round") { roundSec = float.Parse(v, CultureInfo.InvariantCulture); i++; }
            else if (a == "--rounds-per-terrain") { roundsPerTerrain = int.Parse(v); i++; }
            else if (a == "--www") { www = v; i++; }
            else if (a == "--arena") { arena = v; i++; } // station（默认：空间站，八角笼在它的公共大厅里）、shell（壳中斗：球壳）、planet（迷你星球）、cylinder（最初的圆筒原型），或规则集的名字（例如 pve-zone）
            else if (a == "--landform") { landform = v; i++; }        // 产区的地貌：flat、plain、desert、canyon、archipelago、ruins
            else if (a == "--terrain-seed") { terrainSeed = int.Parse(v); i++; }
            else if (a == "--monsters") { monsters = int.Parse(v); i++; }
            else if (a == "--party") { party = int.Parse(v); i++; }     // 主动 PvE 的小队人数 1 到 4（默认 1）：全员入场时开战，开战后不再接受加入
            else if (a == "--civ") { civ = int.Parse(v); i++; }        // 文明等级 1 到 5：开 PvE 对局（pve-zone 默认 1）；0：不开对局，只有地形
            else if (a == "--results") { results = v; i++; }
            else if (a == "--rooms") roomsEnabled = true;                // 允许客户端用 /ws?mode=... 选房间（本机测试用）：一个服务器同时开多种玩法
            else if (a == "--test-data") testData = true;                // 打开测试用的接口（/zone/test-materials、/exchange/test-data）：只给本机测试用，正式的服务器不带
            else if (a == "--data") { dataDir = v; i++; }                // 数据收集与账号的 SQLite 文件放在哪个目录（默认 data）
            else if (a == "--telemetry-keep-days") { keepDays = int.Parse(v); i++; } // 收集的数据保留多少天，更早的定期清掉（默认 90）
            else if (a == "--group") { group = v; i++; }                 // 分组对比：这台服务器开的对局记在哪一组名下（默认 default）
            else if (a == "--help" || a == "-h")
            {
                Console.WriteLine("StarStaker.Server [--port 8080] [--bots 7] [--www <网页构建目录>] [--lagcomp 300]");
                Console.WriteLine("                  [--round 180] [--rounds-per-terrain 10] [--results results]");
                Console.WriteLine("                  [--arena station|shell|planet|cylinder|<规则集名字>] [--landform plain] [--terrain-seed 1] [--monsters 0] [--civ 1] [--party 1] [--set 路径=数值]... [--bot 字段=数值]...");
                Console.WriteLine("  --arena  场地。四个词之外的取值当作规则集的名字（" + string.Join("、", MatchRuleSet.Names) + "）；不认识的名字报错。");
                Console.WriteLine("  --landform、--terrain-seed  产区（pve-zone）的地貌与地图种子：flat、plain、desert、canyon、archipelago、ruins。");
                Console.WriteLine("  --civ    文明等级 1 到 5：在 pve-zone 上开一局主动 PvE（默认 1）；0 为不开对局。例：--arena pve-zone --landform canyon --civ 3");
                Console.WriteLine("  --bots   陪练机器人数量（0-8）。有玩家进来时自动让出席位。PvE 对局默认 0（机器人玩家是队友）。");
                Console.WriteLine("  --round  回合秒数。测试地形轮换时可以调短，例如 --round 20 --rounds-per-terrain 2");
                return 0;
            }
        }

        foreach (string t in tuning) Console.WriteLine("rule override: " + t);
        host = MakeHost(arena, landform, terrainSeed, monsters, civ, party, botsGiven ? bots : -1, tuning.ToArray(), lagComp, roundSec, roundsPerTerrain);
        var rules = host.Rules;
        foreach (string kv in botTuning)
        {
            int eq = kv.IndexOf('=');
            var field = eq > 0 ? typeof(BotDifficulty).GetField(kv.Substring(0, eq)) : null;
            if (field == null)
            {
                var names = new List<string>(); foreach (var f in typeof(BotDifficulty).GetFields()) names.Add(f.Name);
                throw new ArgumentException("--bot " + kv + ": expected field=value; fields are " + string.Join(", ", names));
            }
            field.SetValue(host.BotTuning, Convert.ChangeType(kv.Substring(eq + 1), field.FieldType, CultureInfo.InvariantCulture));
            Console.WriteLine("bot tuning: " + field.Name + " = " + field.GetValue(host.BotTuning));
        }

        // 数据收集与账号（V0.27.0）：存在本机的 SQLite 文件里；启动时和之后每 6 小时清一次过期数据
        dataDir = Path.GetFullPath(dataDir);
        Directory.CreateDirectory(dataDir);
        roomFailuresLog = Path.Combine(dataDir, "room-failures.log");
        var recordStore = new SqliteRecordStore(Path.Combine(dataDir, "telemetry.db"));
        accounts = new AccountStore(Path.Combine(dataDir, "accounts.db"));
        loadouts = new LoadoutStore(Path.Combine(dataDir, "loadouts.db"));
        levels = new LevelStore(Path.Combine(dataDir, "levels.db"));
        vehicles = new BlueprintStore(Path.Combine(dataDir, "vehicles.db"), "vehicle");
        sideLevels = new BlueprintStore(Path.Combine(dataDir, "side-levels.db"), "level");   // 自己存着的横版关卡和正在拼的草稿（STN-R135）；通关了上传的在 levels.db
        boxLevels = new BlueprintStore(Path.Combine(dataDir, "box-levels.db"), "level");   // 箱庭关卡的那一份：另放一处，和横版互不影响（STN-R142）
        forts = new BlueprintStore(Path.Combine(dataDir, "forts.db"), "fortress");   // 玩家的堡垒（ARC-R299、R303）
        ClearOldDoorways();   // LooksApi.cs
        looks = new LookStore(Path.Combine(dataDir, "looks.db"));   // 玩家的 AI 识别的物体（STN-R128，LooksApi.cs）
        estates = new EstateStore(Path.Combine(dataDir, "zones.db"), MatchRuleSet.Create("pve-zone").Materials);   // 每人的产区、地主仓库、钱包与挂单（ARC-R314 至 R318、R339）；库文件沿用原来的名字 zones.db
        int looseZones = estates.ReturnAllLoose();   // 上次关的时候还没粘在地上的建筑：素材退给地主（STN-R126.2）
        if (looseZones > 0) Console.WriteLine("materials of unfinished buildings from before the restart went back to the landlords of " + looseZones + " zones");
        chat = new ChatStore(Path.Combine(dataDir, "chat.db")); chatSent = chat.LastId;   // 聊天（STN-R170，ChatApi.cs）
        telemetry = new Recorder(recordStore);
        StartOutlines();   // 每颗星球一份堡垒轮廓的记录，每 5 分钟更新（TPL-R42、R43）
        StartLobby();      // 队伍、谁在线：每秒清理一次（PartyApi.cs）
        gameVersion = typeof(Program).Assembly.GetName().Version.ToString(); recordGroup = group;
        AddRoom("", host);
        activityContext = new RecordContext { GameVersion = gameVersion, Protocol = Proto.Version, RuleSet = "", TuningId = "", Tuning = "", Group = group, MatchId = "" };
        var purge = new Timer(_ => { int n = recordStore.Purge(DateTime.UtcNow.AddDays(-keepDays)); if (n > 0) Console.WriteLine("telemetry: removed " + n + " records older than " + keepDays + " days"); }, null, TimeSpan.Zero, TimeSpan.FromHours(6));

        var loop = new Thread(GameLoop) { IsBackground = true, Name = "arena" };
        loop.Start();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.WebHost.UseUrls("http://0.0.0.0:" + port);
        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

        string wwwRoot = www != null ? Path.GetFullPath(www) : null;
        string resultsDir = Path.GetFullPath(results);

        // 接口里抛出来的“输入不对”统一在这里变成 4xx（代码审查 2026-12-14 A4；原来各处各接各的，漏接的回 500）：
        // ArgumentException、FormatException 是 400，InvalidOperationException（此刻做不了：素材不够、对局进行中）是 409
        app.Use(async (ctx, next) =>
        {
            try { await next(); }
            catch (Exception e) when ((e is ArgumentException || e is FormatException || e is InvalidOperationException) && !ctx.Response.HasStarted)
            {
                Console.WriteLine("refused " + ctx.Request.Method + " " + ctx.Request.Path + ": " + e.Message);
                ctx.Response.StatusCode = e is InvalidOperationException ? 409 : 400;
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                await ctx.Response.WriteAsync(e.Message);
            }
        });
        app.Run(async ctx =>
        {
            string path = ctx.Request.Path.Value ?? "/";
            if (path == "/ws")
            {
                if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
                Room room; string who; Vec2 land; bool lands;
                try { who = IdentityOf(ctx); lands = LandingPick(ctx.Request.Query, out land); bool near = LandingNear(ctx.Request.Query); lock (gate) { room = RoomFor(ctx.Request.Query, who); if (near) land = room.Host.Sim.Terrain.NearestLanding(land, Terrain.TestLandingReach); } }
                catch (Exception e) when (e is ArgumentException || e is FormatException || e is InvalidOperationException)
                {
                    Console.WriteLine("room refused (" + ctx.Request.QueryString + "): " + e.Message);
                    // 也记进数据目录里的一个文件：服务器窗口常被最小化，看不到时从这里查（2026-12-13 Unity 里测渗透时遇到）
                    try { File.AppendAllText(Path.Combine(dataDir, "room-refusals.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + ctx.Request.QueryString + " : " + e.Message + "\n"); } catch (IOException) { }
                    ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return;
                }
                using (var ws = await ctx.WebSockets.AcceptWebSocketAsync()) await Serve(ws, room, who, lands, land);
                return;
            }
            if (path == "/shutdown")
            {
                // 只接受本机请求：Unity 菜单重启服务器时用它让旧进程退出
                var ip = ctx.Connection.RemoteIpAddress;
                if (ip == null || !System.Net.IPAddress.IsLoopback(ip)) { ctx.Response.StatusCode = 403; return; }
                await ctx.Response.WriteAsync("bye");
                Console.WriteLine("shutdown requested");
                _ = Task.Run(async () => { await Task.Delay(200); Environment.Exit(0); });
                return;
            }
            if (path == "/status")
            {
                ctx.Response.ContentType = "application/json";
                string json;
                lock (gate)
                {
                    json = "{\"tick\":" + host.Sim.Tick + ",\"sessions\":" + host.SessionCount + ",\"players\":" + host.Sim.AliveCount()
                        + ",\"round\":" + host.Sim.RoundIndex + ",\"terrain\":\"" + (host.Rules.LandformTerrain ? host.Rules.Landform + "-" + host.Rules.TerrainSeed : host.Rules.TerrainTemplates[host.Sim.TerrainIndex]) + "\""
                        + ",\"tickMsAvg\":" + (tickCount > 0 ? tickMsSum / tickCount : 0).ToString("0.###", CultureInfo.InvariantCulture)
                        + ",\"tickMsMax\":" + tickMsMax.ToString("0.###", CultureInfo.InvariantCulture)
                        + ",\"protocol\":" + Proto.Version + ",\"dataChannels\":" + openChannels + ",\"badMessages\":" + host.BadMessages
                        + ",\"lagCompMaxMs\":" + host.Rules.LagCompMaxMs.ToString(CultureInfo.InvariantCulture)
                        + (host.Rules.Pve.Active ? ",\"civ\":" + host.Rules.Pve.CivLevel + ",\"pvePhase\":\"" + host.Sim.Phase + "\",\"pveSecondsLeft\":" + host.Sim.MatchTicksLeft / host.Rules.TickHz
                            + ",\"monsters\":" + host.Sim.MonstersAlive + ",\"nativeKills\":" + host.Sim.NativeKills + ",\"octantsLost\":" + host.Sim.FortBuildingsLost : "") + "}";
                }
                await ctx.Response.WriteAsync(json);
                return;
            }
            if (path == "/telemetry" && ctx.Request.Method == "POST")
            {
                ctx.Response.ContentType = "application/json";
                string token = TokenOf(ctx); AccountInfo me = token != null ? accounts.Lookup(token, DateTime.UtcNow) : null;   // AccountApi.cs
                long account = me != null ? me.Id : 0;
                if (account == 0) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("{\"error\":\"log in first\"}"); return; }
                System.Text.Json.JsonDocument doc = await ReadJson(ctx, 16384);
                if (doc == null) return;
                using (doc)
                {
                    string bad = null; Record rec = null;
                    System.Text.Json.JsonElement kind, fields;
                    if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Object || !doc.RootElement.TryGetProperty("kind", out kind) || kind.ValueKind != System.Text.Json.JsonValueKind.String
                        || !doc.RootElement.TryGetProperty("fields", out fields) || fields.ValueKind != System.Text.Json.JsonValueKind.Object) bad = "expected {\"kind\": text, \"fields\": {...}}";
                    else
                    {
                        rec = new Record(kind.GetString()) { Account = account };
                        foreach (var f in fields.EnumerateObject())
                        {
                            if (f.Value.ValueKind == System.Text.Json.JsonValueKind.String) rec.Set(f.Name, f.Value.GetString());
                            else if (f.Value.ValueKind == System.Text.Json.JsonValueKind.Number) rec.Set(f.Name, f.Value.GetDouble());
                            else if (f.Value.ValueKind == System.Text.Json.JsonValueKind.True || f.Value.ValueKind == System.Text.Json.JsonValueKind.False) rec.Set(f.Name, f.Value.GetBoolean());
                            else { bad = "field '" + f.Name + "' is neither a number, a text nor true/false"; break; }
                        }
                        if (bad == null) bad = Schema.Check(rec, Schema.Source.Client);
                    }
                    if (bad != null) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("{\"error\":" + System.Text.Json.JsonSerializer.Serialize(bad) + "}"); return; }
                    telemetry.Add(activityContext, rec, Schema.Source.Client);
                    await ctx.Response.WriteAsync("{\"ok\":true}");
                }
                return;
            }
            // 带身份的文字接口（交易所、产区、载具、堡垒、关卡）：各自的处理在 Api.cs，按路径的头一段找
            foreach (var r in Routes) if (path == r.Key || path.StartsWith(r.Key + "/", StringComparison.Ordinal)) { await r.Value(ctx, path); return; }
            if (path == "/p0c-result" && ctx.Request.Method == "POST")
            {
                using (var ms = new MemoryStream())
                {
                    await ctx.Request.Body.CopyToAsync(ms);
                    if (ms.Length > 4 * 1024 * 1024) { ctx.Response.StatusCode = 413; return; }
                    Directory.CreateDirectory(resultsDir);
                    string name = "p0c_client_" + DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + ".json";
                    await File.WriteAllBytesAsync(Path.Combine(resultsDir, name), ms.ToArray());
                    Console.WriteLine("saved result: " + name);
                    await ctx.Response.WriteAsync("ok " + name);
                }
                return;
            }
            await ServeFile(ctx, wwwRoot, path);
        });

        Console.WriteLine("StarStaker arena server");
        Console.WriteLine("  ws://localhost:" + port + "/ws    status: http://localhost:" + port + "/status");
        Console.WriteLine("  arena " + rules.Name + "  |  bots " + host.WantedBots + "  |  " + "rewind cap " + rules.LagCompMaxMs + " ms  |  protocol v" + StarStaker.Sim.Net.Proto.Version + "  |  round " + rules.RoundSec + " s  |  terrain every " + rules.RoundsPerTerrain + " rounds"
            + (rules.Pve.Active ? "  |  PvE match: " + rules.Landform + ", civilisation " + rules.Pve.CivLevel + ", " + rules.Pve.MatchSec + " s, starts when the first player joins" : ""));
        Console.WriteLine(wwwRoot != null ? "  web build: " + wwwRoot + "  ->  http://localhost:" + port + "/" : "  no --www given: only the game socket is served");
        app.Run();
        GC.KeepAlive(purge);
        return 0;
    }

    static bool testData;   // --test-data
    static AccountStore accounts; static LoadoutStore loadouts; static LevelStore levels; static BlueprintStore vehicles, forts, sideLevels, boxLevels; static EstateStore estates;
    static string roomFailuresLog = "room-failures.log";   // 算坏了的房间记在这里（数据目录里；Main 里定）
    static Recorder telemetry; static RecordContext activityContext;
    /// <summary>拼装台上这一种的草稿存在哪个库（STN-R86.2“草稿每种一份存服务器”）。</summary>
    static BlueprintStore DraftStore(AssemblyKind kind) { return kind == AssemblyKind.Fort ? forts : kind == AssemblyKind.Level ? sideLevels : kind == AssemblyKind.BoxLevel ? boxLevels : vehicles; }
    const int MaxVehicleChars = AssemblyDraft.MaxTextChars;   // 一份载具、堡垒的蓝图文本最长多少字节（占位：几百个零件；对局里要整份发给客户端，一条消息装得下）
    static int telemetryFailedSeen;

    /// <summary>读请求体里的 JSON。太大回 413，不是 JSON 回 400，这两种情况返回 null（响应已经写好）。</summary>
    static async Task<System.Text.Json.JsonDocument> ReadJson(HttpContext ctx, int maxBytes)
    {
        using (var ms = new MemoryStream())
        {
            await ctx.Request.Body.CopyToAsync(ms);
            if (ms.Length > maxBytes) { ctx.Response.StatusCode = 413; await ctx.Response.WriteAsync("{\"error\":\"request larger than " + maxBytes + " bytes\"}"); return null; }
            try { return System.Text.Json.JsonDocument.Parse(ms.ToArray()); }
            catch (System.Text.Json.JsonException) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("{\"error\":\"the request body is not JSON\"}"); return null; }
        }
    }
}
