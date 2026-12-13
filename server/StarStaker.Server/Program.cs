// 八角笼服务器（P0c）。一个进程一个八角笼实例：
//   /ws           对局的 WebSocket。带 --rooms 启动时可以加查询串选一个房间，不必重启服务器换玩法：
//                 /ws?mode=octagon|shell|planet|vehicleyard|pve[&landform=plain..][&civ=1..5][&bots=N][&party=N][&set=路径=数值][&fort=编号]...
//                 同样的查询串进同一个房间；房间在第一个人连上时创建，空了 RoomIdleSec 秒后关掉。不带查询串进命令行指定的那一个
//   /status       运行状态（JSON）
//   /p0c-result   客户端上传测量结果（POST），存到 results/
//   /account/register、/account/login   注册、登录（POST，JSON：name、password）；登录返回令牌（V0.27.0）
//   /telemetry    客户端上报对局之外的活动（POST，带令牌；记录种类见 StarStaker.Telemetry/Schema.cs）
//   /levels       玩家关卡（ARC-R186）：POST 上传（查询串带身份 player= 或 token=，正文是 LevelUpload.Pack 的写法；核对通关录像后才收）；
//                 GET 列出全部（纯文本，一关一行，制表符隔开：编号、横版 side 或箱庭 box、是不是自己传的 mine 或 -、名字、
//                 游玩次数、通关次数、点赞数、单人最快用时秒数（没有为 -）——ARC-R192、R195）
//   /vehicles     玩家的载具（ARC-R249）：POST 存一辆（带身份，正文是蓝图文本；验证不过不收），回“ok 编号”；GET 自己存过的（编号、名字）；
//   /vehicles/编号 GET 这一辆的蓝图文本（客户端登记后用 /ws?mode=vehicleyard&vehicle=编号 进试验场试开）；
//   /forts、/forts/编号  玩家的堡垒（ARC-R299、R303），用法与 /vehicles 一样（验证用 FortSpec，连建筑挂的关卡一起查）；PvE、产区闲逛、渗透测试的房间用 fort=编号 选它
//   /zone         自己的产区（WLD-48；ARC-R314 至 R318）：GET 地貌、种子、地主仓库里的素材、立着的那一座（ZoneState 的写法；第一次来就开一个新产区）
//   /zone/place   POST 把存过的一座堡垒落到自己的产区：fort=编号&x=&z=&turn=0..3&mode=replace（整座换掉）|add（在原地加建，重合的拆掉）；
//                 多退少补，素材从仓库扣；回新的产区（ZoneState）。PvE、产区闲逛、渗透测试的房间用 zone=mine 进自己的产区
//   /zone/repair  POST 用仓库里的素材修自己的堡垒（够多少修多少，ARC-R330）；/zone/autorepair?on=1|0 结算后自动修；/zone/test-materials 测试用：每种素材加一批（ARC-R331）
//   /levels/编号  GET 这一关的蓝图文本（客户端按它造出同一份规则集，再用 /ws?mode=level&level=编号 进房间）；
//                 DELETE 删关（只有上传者，带身份；ARC-R194）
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

static class Program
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
    /// 按场地与选项开一个对局宿主（命令行的那一个、--rooms 的每个房间共用）。arena：octagon、shell、planet、cylinder，或规则集的名字。
    /// 负数、null 表示“没给”：用规则集的默认。选项不合规则集时抛 ArgumentException 并说明原因。
    /// </summary>
    static ArenaHost MakeHost(string arena, string landform, int terrainSeed, int monsters, int civ, int party, int bots, string[] tuning, float lagComp, float roundSec, int roundsPerTerrain)
    {
        // 四个场地的词各对应一个规则集；别的取值就是规则集的名字，不认识的名字由 MatchRuleSet.Create 报错并列出认识的
        string ruleSet = arena == "octagon" ? "public-arena" : arena == "shell" ? "shell-arena" : arena == "planet" ? "mini-planet" : arena == "cylinder" ? "cylinder-arena" : arena;
        var p = MatchRuleSet.Create(ruleSet).Params;
        if (lagComp >= 0f) p.LagCompMaxMs = lagComp;
        if (roundSec > 0) p.RoundSec = roundSec;
        if (roundsPerTerrain > 0) p.RoundsPerTerrain = roundsPerTerrain;
        if (landform != null) p.Landform = (Landform)Enum.Parse(typeof(Landform), landform, true);
        if (terrainSeed >= 0) p.TerrainSeed = terrainSeed;
        if (monsters >= 0) p.Monsters = monsters;
        // 有 PvE 对局的规则集默认开一局 1 级文明的；civ 0 明确不开。没有 PvE 对局的规则集给了文明等级由 MatchRuleSet.Create 报错
        if (civ >= 0) p.CivLevel = civ; else if (MatchRuleSet.Create(ruleSet).Pve.Enabled) p.CivLevel = 1;
        if (p.CivLevel > 0) p.Party = party;
        p.Tuning = tuning;
        var rules = MatchRuleSet.Create(ruleSet, p);
        if (!rules.LandformTerrain && (landform != null || terrainSeed >= 0)) throw new ArgumentException("landform and terrain seed apply to rule sets with generated terrain (pve-zone); '" + ruleSet + "' has fixed terrain");
        if (!rules.DynamicJoin) throw new ArgumentException("rule set '" + ruleSet + "' starts with every seat taken, so nobody could join over the network");
        // 没有指定机器人数量时：把所有队伍填满，留一个位置给玩家；PvE 对局里玩家是一队，默认不放机器人玩家
        if (bots < 0) { int slots = 0; for (int f = 0; f < rules.Factions.Length; f++) slots += rules.Factions[f].Players; bots = rules.Pve.Active ? 0 : slots - 1; }
        var host = new ArenaHost(rules, Math.Max(0, Math.Min(15, bots)));
        host.VehicleSource = id => vehicles != null ? vehicles.Blueprint(id) : null;   // 对局里造载具（ARC-R250）：玩家存过的载具从这里取
        return host;
    }

    // ---- 房间（--rooms）：一个进程里同时开多个对局，客户端用查询串选，换玩法不用重启服务器。只给本机测试用 ----
    sealed class Room
    {
        public string Key; public ArenaHost Host; public MatchRecorder Recorder; public int BadSeen; public double EmptySinceMs = -1;
        /// <summary>建筑的内部房间（mode=fortinner）：它是外面哪一局的哪一栋（ARC-R203）。别的房间为 null。</summary>
        public Room Outer; public int Building = -1;
        public readonly Dictionary<int, string> Players = new Dictionary<int, string>(); // 连接编号 → 玩家的身份（存装备用的键）；由 gate 保护
        /// <summary>这是谁的产区（zone=mine 开的房间）：守方胜时地上没捡的素材送进他的仓库（EQP-65.6）。别的房间为 null。</summary>
        public string Landlord;
        /// <summary>zone=mine 的 PvE 房间开局时产区里那一座的蓝图文本：结算时对得上才存损伤（ARC-R324）。</summary>
        public string ZoneLayout;
    }
    static readonly List<Room> rooms = new List<Room>();   // 第 0 个是命令行指定的那一个，永不关；其余按需创建。由 gate 保护
    static bool roomsEnabled; static string tuningFile;
    const double RoomIdleSec = 5;                           // 房间空了这么久就关掉（PvE 开战后不能再进，留着也没用）
    const int MaxRooms = 8;
    static string gameVersion = "", recordGroup = "default";

    /// <summary>
    /// 这条连接是谁（存装备用的键）：带着登录令牌的是账号；否则是客户端自己记住的访客标识（占位：登录接进对局握手之后去掉）；都没有返回 null（不存，每次都是第一次来的那一身）。
    /// 令牌无效、访客标识不合用时抛 ArgumentException：不悄悄当成没带。
    /// </summary>
    static string IdentityOf(IQueryCollection q)
    {
        if (q.ContainsKey("token"))
        {
            long account = accounts.AccountOf(q["token"].ToString(), DateTime.UtcNow);
            if (account == 0) throw new ArgumentException("the login token is not valid or has expired: log in again");
            return "account:" + account;
        }
        if (q.ContainsKey("player"))
        {
            string key = q["player"].ToString();
            if (!LoadoutStore.GuestKeyOk(key)) throw new ArgumentException("player must be 8 to 64 letters, digits or hyphens");
            return "guest:" + key;
        }
        return null;
    }

    static Room AddRoom(string key, ArenaHost h)
    {
        var room = new Room { Key = key, Host = h, Recorder = new MatchRecorder(h, telemetry, gameVersion, recordGroup, entity => 0 /* 对局握手还不带账号：登录接进握手之后在这里返回账号编号 */) };
        h.Tap = room.Recorder;
        // 玩家在堡垒里换装成功：把这一身按玩家存起来，下一次对局（PvE、PvP 都是）直接用（EQP-69）
        h.LoadoutChanged = (id, text) => { string who; if (room.Players.TryGetValue(id, out who)) loadouts.Save(who, text); };
        // PvE 对局结束（ARC-R314 地主仓库）：每人背包里的素材送进他自己的仓库；守方胜时地上没捡的送进产区主人的仓库（EQP-65.6）
        h.PveSettled = settled =>
        {
            foreach (var kv in settled.Packs)
            {
                string who;
                if (!room.Players.TryGetValue(kv.Key, out who) || who == null) continue;   // 没带身份的人：没有仓库，背包里的就没了
                ZoneOf(who); zones.AddMaterials(who, kv.Value);
            }
            if (room.Landlord == null) return;   // 不是谁的产区：地上的素材已经消失（规则集 HasLandlord 为 false，ARC-R319），损伤不存
            ZoneOf(room.Landlord);
            zones.Change(room.Landlord, z =>
            {
                for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += settled.Landlord[m];
                // 局内修花的从仓库扣（ARC-R329）：按比例扣（ARC-R333 每秒扣一部分），不满一份的零头记着，攒满一份才从仓库里少一份
                for (int m = 0; m < z.Materials.Length; m++)
                {
                    float owed = z.RepairOwed[m] + settled.RepairSpent[m];
                    int whole = Math.Min(z.Materials[m], (int)Math.Floor(owed + 1e-4f));
                    z.Materials[m] -= whole; z.RepairOwed[m] = Math.Max(0f, owed - whole);
                }
                // 损伤存进产区（ARC-R324 打坏多少留多少）；这一局期间产区里的堡垒被换过了就不存（对不上零件）
                if (room.ZoneLayout != null && z.Layout == room.ZoneLayout && settled.BuildingHealth.Length > 0)
                {
                    var hp = ZoneRepair.PerPart(Blueprint.Parse(z.Layout), settled.BuildingHealth);
                    bool full = true; foreach (float v in hp) if (v < 1f) full = false;
                    z.Health = full ? "" : ZoneRepair.ListText(hp);
                }
                if (z.AutoRepair) RepairZone(z);   // 切成自动维修的：结算后立刻修（ARC-R330）
                return true;
            });
        };
        rooms.Add(room);
        return room;
    }

    /// <summary>按查询串找到或创建房间。没有查询串：命令行的那一个。选项不对时抛 ArgumentException。调用方持有 gate。</summary>
    static Room RoomFor(IQueryCollection q)
    {
        // player、token 说的是“谁”，不是“哪个房间”（见 IdentityOf）
        int roomOptions = 0;
        foreach (string k in q.Keys) if (k != "player" && k != "token") roomOptions++;   // 身份只说是谁；玩家关卡的 level= 跟着 mode=level
        if (roomOptions == 0) return rooms[0];
        if (!roomsEnabled) throw new ArgumentException("this server was started without --rooms; connect to /ws without a query");
        string mode = q["mode"].ToString();
        if (mode != "octagon" && mode != "shell" && mode != "planet" && mode != "pve" && mode != "squad" && mode != "dualship" && mode != "solidyard" && mode != "vehicleyard" && mode != "innerside" && mode != "innerpuzzle" && mode != "innerbox" && mode != "level" && mode != "infiltration" && mode != "visit" && mode != "fortinner") throw new ArgumentException("mode must be octagon, shell, planet, pve, squad, dualship, solidyard, vehicleyard, innerside, innerpuzzle, innerbox, level, infiltration, visit or fortinner, got '" + mode + "'");
        if (mode == "fortinner") return FortInnerRoom(q);
        // 玩家传上来的关卡（ARC-R186）：按编号取出蓝图、登记成规则集（与客户端同一个 SolidLevels.Register），开一个合作闯关的房间
        string levelRules = null;
        if (mode == "level")
        {
            string id = q["level"].ToString();
            string text = levels.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no uploaded level '" + id + "'");
            levelRules = MatchRuleSet.InnerLevelPrefix + SolidLevels.Register(LevelBlueprint.Parse(text));
        }
        else if (q.ContainsKey("level")) throw new ArgumentException("level= goes with mode=level");
        // 试开玩家存的载具（V1c，ARC-R249）：按编号取出蓝图、登记（与客户端同一个 Vehicles.Register），试验场里多停这一辆
        string yardRules = null;
        if (q.ContainsKey("vehicle"))
        {
            if (mode != "vehicleyard") throw new ArgumentException("vehicle= goes with mode=vehicleyard");
            string id = q["vehicle"].ToString();
            string text = vehicles.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no saved vehicle '" + id + "'");
            yardRules = MatchRuleSet.VehicleYardPrefix + Vehicles.Register(Blueprint.Parse(text), MatchRuleSet.Create("vehicle-yard").Vehicles);
        }
        // 玩家搭的堡垒（ARC-R303 建房时选）：按编号取出蓝图、登记（与客户端同一个 Forts.Register），规则集用 Pve.Fort.Layout 选它
        string fortSet = null;
        if (q.ContainsKey("fort"))
        {
            if (mode != "pve" && mode != "visit" && mode != "infiltration") throw new ArgumentException("fort= goes with mode=pve, visit or infiltration");   // 产区闲逛（安保测试）、渗透测试也能用玩家的堡垒：进它挂的内部关卡
            string id = q["fort"].ToString();
            string text = forts.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no saved fortress '" + id + "'");
            fortSet = "Pve.Fort.Layout=" + Forts.Register(Blueprint.Parse(text), MatchRuleSet.Create("pve-zone"));
        }
        string landform = q.ContainsKey("landform") ? q["landform"].ToString() : null;
        // 进自己的产区（ARC-R314 至 R318）：地貌、种子、立着的那一座都按存着的；与 fort=、landform= 不同时用
        string landlord = null, zoneLayout = null; int zoneSeed = -1; var zoneSets = new List<string>();
        if (q.ContainsKey("zone"))
        {
            if (q["zone"].ToString() != "mine") throw new ArgumentException("zone= takes 'mine' (your own zone)");
            if (mode != "pve" && mode != "visit" && mode != "infiltration") throw new ArgumentException("zone= goes with mode=pve, visit or infiltration");
            if (fortSet != null || landform != null) throw new ArgumentException("zone=mine brings its own fortress and landform: leave out fort= and landform=");
            landlord = IdentityOf(q);
            if (landlord == null) throw new ArgumentException("zone=mine needs who you are: player=... or token=...");
            var z = ZoneOf(landlord);
            landform = z.Landform.ToString().ToLowerInvariant(); zoneSeed = z.Seed; zoneLayout = z.Layout.ToText();
            // PvE：上一局留下的损伤开局就在（ARC-R324），仓库里的素材带进对局给局内维修花（ARC-R329）
            if (mode == "pve" && z.Layout.Parts.Length > 0)
            {
                var per = ZoneRepair.PerBuilding(z.Layout, z.Health);
                if (per != null) zoneSets.Add("Pve.Fort.StartHealth=" + ZoneRepair.ListText(per));
                // 带进去的是仓库里有的减去还欠着的零头（ARC-R333）
                var owedNow = zones.Get(landlord).RepairOwed; var stock = new string[z.Materials.Length];
                for (int m = 0; m < stock.Length; m++) stock[m] = Math.Max(0f, z.Materials[m] - owedNow[m]).ToString("0.######", CultureInfo.InvariantCulture);
                zoneSets.Add("Pve.Fort.RepairStock=" + string.Join(",", stock));
                // 一局打完回大厅再开下一局：房间的规则集是开房时按产区定的（损伤、带进去的素材），自动再开一局会用过时的（Claude 先定）
                zoneSets.Add("Pve.RematchAfterSec=0");
            }
            // 还没建堡垒的产区（ARC-R320 新产区没有初始堡垒）：没有堡垒地打，时间到算失败（ARC-R322）
            fortSet = "Pve.Fort.Layout=" + (z.Layout.Parts.Length == 0 ? Forts.None : Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)));
        }
        int civ = q.ContainsKey("civ") ? int.Parse(q["civ"].ToString(), CultureInfo.InvariantCulture) : -1;
        int bots = q.ContainsKey("bots") ? int.Parse(q["bots"].ToString(), CultureInfo.InvariantCulture) : -1;
        int party = q.ContainsKey("party") ? int.Parse(q["party"].ToString(), CultureInfo.InvariantCulture) : 1;
        var sets = new List<string>();
        // 调参候选文件（--tuning-file）对每个 PvE 房间生效，并且在开房间时重新读：改了文件，退出再进就是新数值，不用重启服务器
        if ((mode == "pve" || mode == "infiltration") && tuningFile != null) sets.AddRange(MatchRuleSet.ParseTuning(File.ReadAllText(tuningFile)));
        foreach (string v in q["set"]) sets.Add(v);
        // 不是谁的产区（内置堡垒、fort= 选的那一座）：守方胜时地上没捡的也消失（ARC-R319）
        if ((mode == "pve" || mode == "infiltration") && landlord == null) sets.Add("Pve.HasLandlord=false");
        sets.AddRange(zoneSets);
        if (fortSet != null) sets.Add(fortSet);   // 放在最后：调参文件、set= 里的 Layout 都让给房间选的这一座
        foreach (string k in q.Keys) if (k != "mode" && k != "landform" && k != "civ" && k != "bots" && k != "party" && k != "set" && k != "player" && k != "token" && k != "level" && k != "vehicle" && k != "fort" && k != "zone") throw new ArgumentException("unknown room option '" + k + "'");
        string key = mode + "|" + (levelRules ?? yardRules ?? "") + "|" + landform + "|" + zoneSeed + "|" + civ + "|" + bots + "|" + party + "|" + string.Join(";", sets);
        foreach (var r in rooms) if (r.Key == key) return r;
        if (rooms.Count >= MaxRooms) throw new ArgumentException("this server already runs " + MaxRooms + " rooms; leave one and wait " + RoomIdleSec + " s");
        var h = MakeHost(levelRules != null ? levelRules : yardRules != null ? yardRules : mode == "pve" ? "pve-zone" : mode == "infiltration" ? "pve-infiltration-test" : mode == "visit" ? "zone-visit" : mode == "squad" ? "squad-4v4" : mode == "dualship" ? "dualship-4v4" : mode == "solidyard" ? "solid-yard" : mode == "vehicleyard" ? "vehicle-yard" : mode == "innerside" ? "inner-side-test" : mode == "innerpuzzle" ? "inner-puzzle-test" : mode == "innerbox" ? "inner-box-test" : mode, landform, zoneSeed, -1, civ, party, bots, sets.ToArray(), -1f, -1f, -1);
        if (h.Rules.TickHz != rooms[0].Host.Rules.TickHz) throw new ArgumentException("rule set '" + h.Rules.Name + "' ticks at " + h.Rules.TickHz + " Hz, the server loop at " + rooms[0].Host.Rules.TickHz);
        Console.WriteLine("room opened: " + key);
        var room = AddRoom(key, h);
        room.Landlord = landlord; room.ZoneLayout = mode == "pve" ? zoneLayout : null;
        if (mode == "level") HookLevelStats(room, q["level"].ToString());
        return room;
    }

    /// <summary>安保测试的数据（ARC-R192、R195）：进一次算一次游玩；每人第一次到终点算一次通关，单人的看是不是新的速通记录。</summary>
    static void HookLevelStats(Room room, string levelId)
    {
        var h = room.Host;
        h.PlayerEntered = id => levels.AddPlay(levelId);
        h.ReachedGoal = (id, e) =>
        {
            string who; room.Players.TryGetValue(id, out who);
            if (levels.AddClear(levelId, who, e.V, e.D == 1)) Console.WriteLine("level " + levelId + ": new solo best " + e.V.ToString("0.0", CultureInfo.InvariantCulture) + " s by " + who);
        };
    }

    /// <summary>
    /// 这名玩家的产区；第一次来就开一个新的：地貌平原（占位：星球与地貌的分配还没做），种子由身份算出来（同一个人每次同一张图；ARC-R321 照建议）。
    /// 里面没有堡垒（ARC-R320：“新产区里没有初始堡垒，是玩家打怪获得素材以后再开始建造的”）。
    /// </summary>
    /// <summary>
    /// 落地（ARC-R314 至 R318）：按存着的产区、选的那一座、位置与转角算出落完的样子和价钱（与客户端预览同一个 ZoneFort.Place），按产区的规矩查，再从仓库扣（多退少补）。
    /// 不合规矩抛 ArgumentException；素材不够抛 InvalidOperationException（说清每种差多少）。成功返回新的产区（ZoneState 的写法）。
    /// </summary>
    static string PlaceInZone(string who, IQueryCollection q)
    {
        foreach (string k in q.Keys) if (k != "player" && k != "token" && k != "fort" && k != "x" && k != "z" && k != "turn" && k != "mode") throw new ArgumentException("unknown option '" + k + "'");
        foreach (string k in new[] { "fort", "x", "z", "turn", "mode" }) if (!q.ContainsKey(k)) throw new ArgumentException("missing " + k + "=");
        string mode = q["mode"].ToString();
        if (mode != "replace" && mode != "add") throw new ArgumentException("mode= is replace (the whole fortress) or add (build inside it)");
        string text = forts.Blueprint(q["fort"].ToString());
        if (text == null) throw new ArgumentException("there is no saved fortress '" + q["fort"] + "'");
        float x = float.Parse(q["x"].ToString(), CultureInfo.InvariantCulture), z = float.Parse(q["z"].ToString(), CultureInfo.InvariantCulture);
        int turn = int.Parse(q["turn"].ToString(), CultureInfo.InvariantCulture);
        var zone = ZoneOf(who);
        var rules = ZoneState.Rules(zone.Landform, zone.Seed);
        var p = ZoneFort.Place(zone.Layout, Blueprint.Parse(text), x, z, turn, mode == "replace", rules, ZoneFort.Ground(rules), zone.Health);
        if (!p.Valid) throw new ArgumentException(string.Join("; ", p.Problems.ToArray()));
        string before = zone.Layout.ToText(), after = p.Result.ToText();
        // 留下的旧零件带着存着的损伤，新放的是满的（ARC-R324）
        string health = "";
        if (zone.Health != null)
        {
            var hp = new float[p.Result.Parts.Length]; bool full = true;
            for (int i = 0; i < hp.Length; i++) { hp[i] = p.OldIndex[i] >= 0 ? zone.Health[p.OldIndex[i]] : 1f; if (hp[i] < 1f) full = false; }
            if (!full) health = ZoneRepair.ListText(hp);
        }
        int[] shortBy = zones.Spend(who, p.Pay, before, after, health);
        if (shortBy != null)
        {
            var need = new List<string>();
            for (int m = 0; m < shortBy.Length; m++) if (shortBy[m] > 0) need.Add(shortBy[m] + " more " + rules.Materials[m]);
            throw new InvalidOperationException("not enough materials in your warehouse: " + string.Join(", ", need.ToArray()));
        }
        Console.WriteLine("zone of " + who + ": placed '" + q["fort"] + "' (" + mode + "), +" + p.Added + " parts, -" + p.Removed + " parts");
        return ZoneOf(who).ToText();
    }

    static ZoneState ZoneOf(string who)
    {
        var z = zones.Get(who);
        if (z == null)
        {
            ulong h = 1469598103934665603UL; foreach (char c in who) { h ^= c; h *= 1099511628211UL; }
            int seed = (int)(h & 0x7fffffff);
            z = zones.Create(who, "plain", seed, new Blueprint { Name = "zone" }.ToText());
            Console.WriteLine("zone opened for " + who + ": plain, seed " + seed);
        }
        return StateOf(z);
    }

    static ZoneState StateOf(ZoneStore.Zone z)
    {
        Landform lf = (Landform)Enum.Parse(typeof(Landform), z.Landform, true);
        var layout = Blueprint.Parse(z.Layout);
        return new ZoneState { Landform = lf, Seed = z.Seed, Materials = z.Materials, Layout = layout, Health = ZoneRepair.ParseHealth(z.Health, layout.Parts.Length), AutoRepair = z.AutoRepair };
    }

    /// <summary>局外维修（ARC-R325、R326、R330）：按仓库里有的修，够多少修多少（ZoneRepair.Apply，与客户端显示同一段）。修好了的存成“全满”。返回有没有修。</summary>
    static bool RepairZone(ZoneStore.Zone z)
    {
        var st = StateOf(z);
        if (st.Health == null) return false;
        var pay = ZoneRepair.Apply(st.Layout, st.Health, z.Materials, ZoneState.Rules(st.Landform, st.Seed));
        bool any = false;
        for (int m = 0; m < pay.Length; m++) { z.Materials[m] -= pay[m]; if (pay[m] > 0) any = true; }
        bool full = true; foreach (float h in st.Health) if (h < 1f) full = false;
        z.Health = full ? "" : ZoneRepair.ListText(st.Health);
        return any || full;
    }

    /// <summary>测试入口（ARC-R331，正式版去掉）：给自己的仓库每种素材加这么多，用来搭第一座堡垒、测维修。</summary>
    const int TestMaterialGrant = 50;

    /// <summary>按名字找关卡：内置的（SolidLevels），否则玩家上传的编号；都没有返回 null。堡垒存的时候查建筑挂的关卡用。</summary>
    static LevelBlueprint FindLevel(string name)
    {
        try { return SolidLevels.Blueprint(name); }
        catch (ArgumentException) { }
        string text = levels.Blueprint(name);
        return text == null ? null : LevelBlueprint.Parse(text);
    }

    /// <summary>
    /// 建筑的内部房间（ARC-R203 第 2 步）：这个人站满了入口的倒计时、断开了外面那一局（身体停放着），现在连进来。
    /// 按他停放在哪一局、哪一栋找到要开的关卡：同一局同一栋的人进同一个房间（合作，ARC-R195）。
    /// 外墙挂的必须是横版、功能设施挂的必须是箱庭（ARC-R14）；关卡是内置的名字或玩家上传的编号。
    /// </summary>
    static Room FortInnerRoom(IQueryCollection q)
    {
        string who = IdentityOf(q);
        if (who == null) throw new ArgumentException("entering a building needs who you are: player=... or token=...");
        foreach (string k in q.Keys) if (k != "mode" && k != "bots" && k != "player" && k != "token") throw new ArgumentException("unknown option '" + k + "' for mode=fortinner");
        Room outer = null; int b = -1;
        foreach (var r in rooms) { int bb = r.Host.ParkedBuilding(who); if (bb >= 0) { outer = r; b = bb; break; } }
        if (outer == null) throw new ArgumentException("you are not inside any building: stand at a building's entrance for " + MatchRuleSet.Create("pve-infiltration-test").Infiltration.EnterSec + " s first");
        string key = "fortinner|" + outer.Key + "|" + b;
        outer.Host.InnerStarted(who);
        foreach (var r in rooms) if (r.Key == key) return r;
        if (rooms.Count >= MaxRooms) throw new ArgumentException("this server already runs " + MaxRooms + " rooms; leave one and wait " + RoomIdleSec + " s");
        var unit = outer.Host.Sim.Terrain.Fort.Units[b];
        string levelName = unit.InnerLevel; LevelBlueprint bp; bool uploaded = false;
        try { bp = SolidLevels.Blueprint(levelName); }
        catch (ArgumentException)
        {
            string text = levels.Blueprint(levelName);
            if (text == null) throw new ArgumentException("building " + b + " has inner level '" + levelName + "', which is neither built in nor uploaded");
            bp = LevelBlueprint.Parse(text); uploaded = true;
        }
        bool wantSide = unit.Class == PartClass.Wall;
        if (bp.Side != wantSide) throw new ArgumentException("building " + b + " is a " + (wantSide ? "wall" : "facility") + " but its inner level '" + levelName + "' is a " + (bp.Side ? "side-scroller" : "box level") + " (ARC-R14)");
        string rulesName = MatchRuleSet.InnerLevelPrefix + (uploaded ? SolidLevels.Register(bp) : levelName);
        var h = MakeHost(rulesName, null, -1, -1, -1, 1, 0, new string[0], -1f, -1f, -1);
        Console.WriteLine("room opened: " + key + " (level " + levelName + ")");
        var room = AddRoom(key, h);
        room.Outer = outer; room.Building = b;
        if (uploaded) HookLevelStats(room, levelName);
        return room;
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        var botTuning = new List<string>(); var tuning = new List<string>();
        string dataDir = "data", group = "default"; int keepDays = 90;
        bool botsGiven = false; int port = 8080, bots = 7; float lagComp = -1f /* 小于 0：用规则集的默认值 */, roundSec = -1; int roundsPerTerrain = -1;
        string www = null, results = "results", arena = "octagon", landform = null; int terrainSeed = -1, monsters = -1, civ = -1, party = 1;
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
            else if (a == "--arena") { arena = v; i++; } // octagon（默认）、shell（壳中斗：球壳）、planet（迷你星球）、cylinder（最初的圆筒原型），或规则集的名字（例如 pve-zone）
            else if (a == "--landform") { landform = v; i++; }        // 产区的地貌：flat、plain、desert、canyon、archipelago、ruins
            else if (a == "--terrain-seed") { terrainSeed = int.Parse(v); i++; }
            else if (a == "--monsters") { monsters = int.Parse(v); i++; }
            else if (a == "--party") { party = int.Parse(v); i++; }     // 主动 PvE 的小队人数 1 到 4（默认 1）：全员入场时开战，开战后不再接受加入
            else if (a == "--civ") { civ = int.Parse(v); i++; }        // 文明等级 1 到 5：开 PvE 对局（pve-zone 默认 1）；0：不开对局，只有地形
            else if (a == "--results") { results = v; i++; }
            else if (a == "--rooms") roomsEnabled = true;                // 允许客户端用 /ws?mode=... 选房间（本机测试用）：一个服务器同时开多种玩法
            else if (a == "--data") { dataDir = v; i++; }                // 数据收集与账号的 SQLite 文件放在哪个目录（默认 data）
            else if (a == "--telemetry-keep-days") { keepDays = int.Parse(v); i++; } // 收集的数据保留多少天，更早的定期清掉（默认 90）
            else if (a == "--group") { group = v; i++; }                 // 分组对比：这台服务器开的对局记在哪一组名下（默认 default）
            else if (a == "--help" || a == "-h")
            {
                Console.WriteLine("StarStaker.Server [--port 8080] [--bots 7] [--www <网页构建目录>] [--lagcomp 300]");
                Console.WriteLine("                  [--round 180] [--rounds-per-terrain 10] [--results results]");
                Console.WriteLine("                  [--arena octagon|shell|planet|cylinder|<规则集名字>] [--landform plain] [--terrain-seed 1] [--monsters 0] [--civ 1] [--party 1] [--set 路径=数值]... [--bot 字段=数值]...");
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
        var recordStore = new SqliteRecordStore(Path.Combine(dataDir, "telemetry.db"));
        accounts = new AccountStore(Path.Combine(dataDir, "accounts.db"));
        loadouts = new LoadoutStore(Path.Combine(dataDir, "loadouts.db"));
        levels = new LevelStore(Path.Combine(dataDir, "levels.db"));
        vehicles = new BlueprintStore(Path.Combine(dataDir, "vehicles.db"), "vehicle");
        forts = new BlueprintStore(Path.Combine(dataDir, "forts.db"), "fortress");   // 玩家的堡垒（ARC-R299、R303）
        zones = new ZoneStore(Path.Combine(dataDir, "zones.db"), MatchRuleSet.Create("pve-zone").Materials.Length);   // 每人的产区与地主仓库（ARC-R314 至 R318）
        telemetry = new Recorder(recordStore);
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

        app.Run(async ctx =>
        {
            string path = ctx.Request.Path.Value ?? "/";
            if (path == "/ws")
            {
                if (!ctx.WebSockets.IsWebSocketRequest) { ctx.Response.StatusCode = 400; return; }
                Room room; string who;
                try { who = IdentityOf(ctx.Request.Query); lock (gate) room = RoomFor(ctx.Request.Query); }
                catch (Exception e) when (e is ArgumentException || e is FormatException)
                {
                    Console.WriteLine("room refused (" + ctx.Request.QueryString + "): " + e.Message);
                    // 也记进数据目录里的一个文件：服务器窗口常被最小化，看不到时从这里查（2026-12-13 Unity 里测渗透时遇到）
                    try { File.AppendAllText(Path.Combine(dataDir, "room-refusals.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + ctx.Request.QueryString + " : " + e.Message + "\n"); } catch (IOException) { }
                    ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return;
                }
                using (var ws = await ctx.WebSockets.AcceptWebSocketAsync()) await Serve(ws, room, who);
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
            if ((path == "/account/register" || path == "/account/login") && ctx.Request.Method == "POST")
            {
                ctx.Response.ContentType = "application/json";
                string source = ctx.Connection.RemoteIpAddress != null ? ctx.Connection.RemoteIpAddress.ToString() : "?";
                if (!accounts.Allow(source, DateTime.UtcNow)) { ctx.Response.StatusCode = 429; await ctx.Response.WriteAsync("{\"error\":\"too many attempts, wait a minute\"}"); return; }
                System.Text.Json.JsonDocument doc = await ReadJson(ctx, 4096);
                if (doc == null) return;
                using (doc)
                {
                    System.Text.Json.JsonElement n, pw;
                    string name = doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty("name", out n) && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() : null;
                    string password = doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty("password", out pw) && pw.ValueKind == System.Text.Json.JsonValueKind.String ? pw.GetString() : null;
                    if (path == "/account/register")
                    {
                        long id;
                        string bad = accounts.Register(name, password, out id);
                        if (bad != null) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("{\"error\":" + System.Text.Json.JsonSerializer.Serialize(bad) + "}"); return; }
                        await ctx.Response.WriteAsync("{\"account\":" + id + "}");
                    }
                    else
                    {
                        string token = accounts.Login(name, password, DateTime.UtcNow);
                        if (token == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("{\"error\":\"wrong account name or password\"}"); return; }
                        await ctx.Response.WriteAsync("{\"token\":\"" + token + "\"}");
                    }
                }
                return;
            }
            if (path == "/telemetry" && ctx.Request.Method == "POST")
            {
                ctx.Response.ContentType = "application/json";
                string auth = ctx.Request.Headers["Authorization"].ToString();
                long account = accounts.AccountOf(auth.StartsWith("Bearer ", StringComparison.Ordinal) ? auth.Substring(7) : null, DateTime.UtcNow);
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
            // 自己的产区与落地（ARC-R314 至 R318）
            if (path.StartsWith("/zone", StringComparison.Ordinal) && (path == "/zone" || path == "/zone/place" || path == "/zone/repair" || path == "/zone/autorepair" || path == "/zone/test-materials"))
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string who;
                try { who = IdentityOf(ctx.Request.Query); }
                catch (ArgumentException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return; }
                if (who == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("your zone needs who you are: player=... or token=..."); return; }
                if (path == "/zone" && ctx.Request.Method == "GET") { await ctx.Response.WriteAsync(ZoneOf(who).ToText()); return; }
                // 局外维修（ARC-R330 大厅里点“维修”）、切换自动维修（切成自动时立刻修一次）、测试用的素材（ARC-R331）
                if ((path == "/zone/repair" || path == "/zone/autorepair" || path == "/zone/test-materials") && ctx.Request.Method == "POST")
                {
                    ZoneOf(who);
                    string on = ctx.Request.Query.ContainsKey("on") ? ctx.Request.Query["on"].ToString() : null;
                    if (path == "/zone/autorepair" && on != "1" && on != "0") { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("autorepair takes on=1 or on=0"); return; }
                    var after = zones.Change(who, z =>
                    {
                        if (path == "/zone/test-materials") for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += TestMaterialGrant;
                        if (path == "/zone/autorepair") z.AutoRepair = on == "1";
                        if (path == "/zone/repair" || z.AutoRepair) RepairZone(z);
                        return true;
                    });
                    await ctx.Response.WriteAsync(StateOf(after).ToText());
                    return;
                }
                if (path == "/zone/place" && ctx.Request.Method == "POST")
                {
                    string answer; int status = 200;
                    try { answer = PlaceInZone(who, ctx.Request.Query); }
                    catch (ArgumentException e) { status = 400; answer = "not placed: " + e.Message; }
                    catch (InvalidOperationException e) { status = 409; answer = "not placed: " + e.Message; }
                    ctx.Response.StatusCode = status; await ctx.Response.WriteAsync(answer);
                    return;
                }
                ctx.Response.StatusCode = 405; await ctx.Response.WriteAsync("GET /zone, or POST /zone/place, /zone/repair, /zone/autorepair, /zone/test-materials");
                return;
            }
            // 玩家的载具（ARC-R249）与堡垒（ARC-R299、R303）：同一段存取，只是验证不同（VehicleSpec、FortSpec）
            string bpKind = path == "/vehicles" || path.StartsWith("/vehicles/", StringComparison.Ordinal) ? "vehicles" : path == "/forts" || path.StartsWith("/forts/", StringComparison.Ordinal) ? "forts" : null;
            if (bpKind != null)
            {
                var store = bpKind == "vehicles" ? vehicles : forts;
                string noun = bpKind == "vehicles" ? "vehicle" : "fortress";
                string root = "/" + bpKind;
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                if (path == root && (ctx.Request.Method == "POST" || ctx.Request.Method == "GET"))
                {
                    string who;
                    try { who = IdentityOf(ctx.Request.Query); }
                    catch (ArgumentException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return; }
                    if (who == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync((ctx.Request.Method == "POST" ? "saving" : "listing") + " needs who you are: player=... or token=..."); return; }
                    if (ctx.Request.Method == "GET")
                    {
                        // 自己存过的：一行一份，编号、名字
                        var sb = new StringBuilder();
                        foreach (var e in store.ListOf(who)) sb.Append(e.Id).Append('\t').Append(e.Name).Append('\n');
                        await ctx.Response.WriteAsync(sb.ToString());
                        return;
                    }
                    // 存一份（保存后直接上传）：谁存的、用模拟验证、存起来。编号由蓝图文本算出来，同一份存两次是同一份
                    string text;
                    using (var ms = new MemoryStream())
                    {
                        await ctx.Request.Body.CopyToAsync(ms);
                        if (ms.Length > MaxVehicleChars) { ctx.Response.StatusCode = 413; await ctx.Response.WriteAsync("the " + noun + " is too large"); return; }
                        text = Encoding.UTF8.GetString(ms.ToArray());
                    }
                    Blueprint bp;
                    try { bp = Blueprint.Parse(text); }
                    catch (FormatException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("not accepted: " + e.Message); return; }
                    List<string> problems;
                    if (bpKind == "vehicles") { var spec = VehicleSpec.Of(bp, MatchRuleSet.Create("vehicle-yard").Vehicles); problems = spec.Valid ? null : spec.Problems; }
                    else { var spec = FortSpec.Of(bp, MatchRuleSet.Create("pve-zone"), FindLevel); problems = spec.Valid ? null : spec.Problems; }   // 建筑挂的关卡在不在、外墙配横版、设施配箱庭（ARC-R14）
                    if (problems != null) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("not accepted: " + string.Join("; ", problems)); return; }
                    string id = bp.ContentId();
                    bool added;
                    string full = store.Add(id, bp.Name, who, bp.ToText(), DateTime.UtcNow, out added);
                    if (full != null) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsync("not accepted: " + full); return; }
                    if (added) Console.WriteLine(noun + " saved: " + id + " '" + bp.Name + "' by " + who);
                    await ctx.Response.WriteAsync("ok " + id);
                    return;
                }
                if (path.StartsWith(root + "/", StringComparison.Ordinal) && ctx.Request.Method == "GET")
                {
                    string text = store.Blueprint(path.Substring(root.Length + 1));
                    if (text == null) { ctx.Response.StatusCode = 404; await ctx.Response.WriteAsync("no such " + noun); return; }
                    await ctx.Response.WriteAsync(text);
                    return;
                }
            }
            if (path == "/levels" && ctx.Request.Method == "POST")
            {
                // 上传一关：谁传的（与存装备同一个身份，IdentityOf；以后接上登录只换身份从哪来）、核对通关录像、存起来
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string who;
                try { who = IdentityOf(ctx.Request.Query); }
                catch (ArgumentException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return; }
                if (who == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("uploading needs who you are: player=... or token=..."); return; }
                string text;
                using (var ms = new MemoryStream())
                {
                    await ctx.Request.Body.CopyToAsync(ms);
                    if (ms.Length > LevelUpload.MaxChars * 4L) { ctx.Response.StatusCode = 413; await ctx.Response.WriteAsync("the upload is too large"); return; }
                    text = Encoding.UTF8.GetString(ms.ToArray());
                }
                LevelProof proof; string why;
                var bp = LevelUpload.Check(text, out proof, out why);   // 用正式的模拟重放通关录像（与编辑器保存同一个核对）
                if (bp == null) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync("not accepted: " + why); return; }
                string id = bp.Hash().ToString("x16", CultureInfo.InvariantCulture);
                bool added;
                string full = levels.Add(id, bp.Name, bp.Side ? "side" : "box", who, bp.ToText(), proof.ToText(), DateTime.UtcNow, out added);
                if (full != null) { ctx.Response.StatusCode = 409; await ctx.Response.WriteAsync("not accepted: " + full); return; }
                if (added) Console.WriteLine("level uploaded: " + id + " '" + bp.Name + "' by " + who);
                await ctx.Response.WriteAsync("ok " + id);
                return;
            }
            if (path == "/levels" && ctx.Request.Method == "GET")
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string who = null;
                try { who = IdentityOf(ctx.Request.Query); } catch (ArgumentException) { }
                var sb = new StringBuilder();
                // 单人最快用时舍到 0.1 秒（不四舍五入），和对局里顶部的通关用时一样
                foreach (var e in levels.List())
                    sb.Append(e.Id).Append('\t').Append(e.Kind).Append('\t').Append(who != null && e.Owner == who ? "mine" : "-").Append('\t').Append(e.Name)
                      .Append('\t').Append(e.Plays).Append('\t').Append(e.Clears).Append('\t').Append(e.Likes).Append('\t').Append(e.BestSec < 0 ? "-" : (Math.Floor(e.BestSec * 10.0) / 10.0).ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
                await ctx.Response.WriteAsync(sb.ToString());
                return;
            }
            if (path.StartsWith("/levels/", StringComparison.Ordinal) && path.EndsWith("/like", StringComparison.Ordinal) && ctx.Request.Method == "POST")
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string who;
                try { who = IdentityOf(ctx.Request.Query); }
                catch (ArgumentException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return; }
                if (who == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("liking needs who you are: player=... or token=..."); return; }
                string why = levels.Like(path.Substring(8, path.Length - 8 - 5), who);
                if (why != null) { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsync(why); return; }
                await ctx.Response.WriteAsync("ok");
                return;
            }
            if (path.StartsWith("/levels/", StringComparison.Ordinal) && ctx.Request.Method == "DELETE")
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string who;
                try { who = IdentityOf(ctx.Request.Query); }
                catch (ArgumentException e) { ctx.Response.StatusCode = 400; await ctx.Response.WriteAsync(e.Message); return; }
                if (who == null) { ctx.Response.StatusCode = 401; await ctx.Response.WriteAsync("deleting needs who you are: player=... or token=..."); return; }
                string why = levels.Delete(path.Substring(8), who);
                if (why != null) { ctx.Response.StatusCode = 403; await ctx.Response.WriteAsync(why); return; }
                Console.WriteLine("level deleted: " + path.Substring(8) + " by " + who);
                await ctx.Response.WriteAsync("ok");
                return;
            }
            if (path.StartsWith("/levels/", StringComparison.Ordinal) && ctx.Request.Method == "GET")
            {
                ctx.Response.ContentType = "text/plain; charset=utf-8";
                string text = levels.Blueprint(path.Substring(8));
                if (text == null) { ctx.Response.StatusCode = 404; await ctx.Response.WriteAsync("no such level"); return; }
                await ctx.Response.WriteAsync(text);
                return;
            }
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

    static AccountStore accounts; static LoadoutStore loadouts; static LevelStore levels; static BlueprintStore vehicles, forts; static ZoneStore zones;
    static Recorder telemetry; static RecordContext activityContext;
    const int MaxVehicleChars = 48 * 1024;   // 一份载具、堡垒的蓝图文本最长多少字节（占位：几百个零件；对局里要整份发给客户端，一条消息装得下）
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

    static int badSeen;

    static void GameLoop()
    {
        double dt = 1000.0 / host.Rules.TickHz;
        double next = Now + dt;
        while (true)
        {
            double now = Now;
            if (now >= next)
            {
                long t0 = Stopwatch.GetTimestamp();
                lock (gate)
                {
                    for (int k = rooms.Count - 1; k >= 0; k--)
                    {
                        var room = rooms[k];
                        room.Host.Tick(now);
                        room.Recorder.AfterTick();
                        if (room.Host.BadMessages != room.BadSeen) { room.BadSeen = room.Host.BadMessages; Console.WriteLine("bad client message #" + room.BadSeen + (room.Key.Length > 0 ? " in room " + room.Key : "") + ": " + room.Host.LastBadMessage); }
                        if (k == 0) continue;
                        if (room.Host.SessionCount > 0 || room.Host.ParkedCount > 0) room.EmptySinceMs = -1;   // 有人在建筑的内部世界里（身体停放着）：外面这一局不关
                        else if (room.EmptySinceMs < 0) room.EmptySinceMs = now;
                        else if (now - room.EmptySinceMs > RoomIdleSec * 1000) { rooms.RemoveAt(k); Console.WriteLine("room closed: " + room.Key); }
                    }
                    if (telemetry.Failed != telemetryFailedSeen) { telemetryFailedSeen = telemetry.Failed; Console.WriteLine("telemetry: " + telemetryFailedSeen + " records could not be stored: " + telemetry.LastError); }
                }
                double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                tickMsSum += ms; tickCount++; if (ms > tickMsMax) tickMsMax = ms;
                next += dt;
                if (now - next > 250) next = now + dt; // 进程被挂起过：不追帧
            }
            else
            {
                lock (gate) foreach (var room in rooms) room.Host.Pump(now); // 放行到时间的模拟延迟数据
                Thread.Sleep(1);
            }
        }
    }

    static async Task Serve(WebSocket ws, Room room, string who)
    {
        var host = room.Host;
        var box = new WsOutbox();
        int id;
        lock (gate)
        {
            id = host.Connect(box);
            if (who != null)
            {
                room.Players[id] = who;
                host.SetSessionKey(id, who);   // 进了建筑的内部世界、断开这条连接时，按它把身体停放着（ARC-R203）
                // 存着的那一身：进场就穿上。从没存过的是第一次来（宿主默认给一把单手剑）
                string saved = loadouts.Load(who);
                if (saved != null)
                {
                    try { host.SetSavedLoadout(id, saved); }
                    catch (Exception e) when (e is ArgumentException || e is FormatException)
                    {
                        // 存着的那一身在现在的规则下不合规了（装备清单或规则改过）：说明原因，这一次按第一次来的那一身进场；他下次换装成功时会覆盖掉
                        Console.WriteLine("saved loadout of " + who + " is no longer usable (" + e.Message + "): entering with the first-time loadout");
                    }
                }
            }
        }
        var cts = new CancellationTokenSource();
        var sender = Task.Run(async () =>
        {
            try
            {
                foreach (var msg in box.Queue.GetConsumingEnumerable(cts.Token))
                    await ws.SendAsync(new ArraySegment<byte>(msg), WebSocketMessageType.Binary, true, cts.Token);
            }
            catch { }
        });
        var buf = new byte[Proto.MaxMessage];
        RTCPeerConnection pc = null;
        int lastType = -1, lastLen = 0; // 正在处理的那条消息：出错时写进日志
        try
        {
            while (ws.State == WebSocketState.Open)
            {
                var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), cts.Token);
                if (r.MessageType == WebSocketMessageType.Close) break;
                if (r.MessageType != WebSocketMessageType.Binary || !r.EndOfMessage || r.Count < 1)
                {
                    // 协议里没有文本帧、空消息，也没有比缓冲更长的客户端消息：说明原因后断开，不悄悄丢掉
                    Console.WriteLine("session " + id + ": closing, unusable frame (" + r.MessageType + ", " + r.Count + " bytes" + (r.EndOfMessage ? "" : ", longer than " + buf.Length) + ")");
                    break;
                }
                lastType = buf[0]; lastLen = r.Count;
                if (r.Count >= 3 && buf[0] == Proto.CRtcOffer)
                {
                    // 客户端请求建立不可靠通道：这是传输层的事，不进对局逻辑
                    int n = buf[1] | (buf[2] << 8);
                    if (n > 0 && n <= r.Count - 3)
                    {
                        if (pc != null) { try { pc.close(); } catch { } }
                        pc = await StartRtc(host, box, id, Encoding.UTF8.GetString(buf, 3, n));
                    }
                    continue;
                }
                lock (gate) host.Receive(id, buf, r.Count, Now);
            }
        }
        catch (WebSocketException e) { Console.WriteLine("session " + id + ": connection lost (" + e.WebSocketErrorCode + ")"); } // 对方掉线：预期之内
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            // 其余的都是服务器自己的错：带上正在处理的消息写进日志，再照常往上抛
            Console.Error.WriteLine("session " + id + ": failed while handling message type " + lastType + " (" + lastLen + " bytes): " + e);
            throw;
        }
        finally
        {
            lock (gate)
            {
                host.Disconnect(id);
                // 从建筑的内部房间出来（ARC-R212）：告诉外面那一局，里面按过停止按钮没有；他连回外面时回到入口
                if (room.Outer != null && who != null) room.Outer.Host.InnerDone(who, host.Sim.InnerClearedTick >= 0, Now);
                // 所有人都退出了：这一栋的内部世界重置（ARC-R220）——下一个进来的人从头开始（机关、守卫、检查点、用时）
                if (room.Outer != null && host.SessionCount == 0) host.Restart();
            }
            if (pc != null) { box.Dc = null; try { pc.close(); } catch { } }
            cts.Cancel();
            box.Queue.CompleteAdding();
            try { await sender; } catch { }
            try { if (ws.State == WebSocketState.Open) await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "", CancellationToken.None); } catch { }
        }
    }

    static int openChannels;

    static async Task<RTCPeerConnection> StartRtc(ArenaHost host, WsOutbox box, int id, string offerSdp)
    {
        try
        {
            var pc = new RTCPeerConnection(new RTCConfiguration());
            pc.ondatachannel += dc =>
            {
                dc.onmessage += (c, proto, data) => { lock (gate) host.Receive(id, data, data.Length, Now, true); };
                Interlocked.Increment(ref openChannels);
                dc.onclose += () => { if (box.Dc == dc) box.Dc = null; Interlocked.Decrement(ref openChannels); };
                box.Dc = dc;
            };
            var res = pc.setRemoteDescription(new RTCSessionDescriptionInit { type = RTCSdpType.offer, sdp = offerSdp });
            if (res != SetDescriptionResultEnum.OK) { Console.WriteLine("rtc: bad offer: " + res); pc.close(); return null; }
            var answer = pc.createAnswer(null);
            await pc.setLocalDescription(answer);
            var sdp = Encoding.UTF8.GetBytes(pc.localDescription.sdp.ToString());
            var msg = new byte[3 + sdp.Length];
            msg[0] = Proto.SRtcAnswer; msg[1] = (byte)sdp.Length; msg[2] = (byte)(sdp.Length >> 8);
            Buffer.BlockCopy(sdp, 0, msg, 3, sdp.Length);
            box.Send(msg, msg.Length);
            return pc;
        }
        catch (Exception e) { Console.WriteLine("rtc: " + e.Message); return null; }
    }

    static string Mime(string ext)
    {
        switch (ext)
        {
            case ".html": return "text/html; charset=utf-8";
            case ".js": return "application/javascript";
            case ".wasm": return "application/wasm";
            case ".json": return "application/json";
            case ".css": return "text/css";
            case ".png": return "image/png";
            case ".jpg": return "image/jpeg";
            case ".ico": return "image/x-icon";
            case ".svg": return "image/svg+xml";
            default: return "application/octet-stream";
        }
    }

    static async Task ServeFile(HttpContext ctx, string root, string path)
    {
        if (root == null) { ctx.Response.StatusCode = 404; await ctx.Response.WriteAsync("no web build configured (--www)"); return; }
        if (path.EndsWith("/")) path += "index.html";
        string full = Path.GetFullPath(Path.Combine(root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(root, StringComparison.Ordinal) || !File.Exists(full)) { ctx.Response.StatusCode = 404; return; }
        string ext = Path.GetExtension(full).ToLowerInvariant();
        if (ext == ".br" || ext == ".gz")
        {
            ctx.Response.Headers["Content-Encoding"] = ext == ".br" ? "br" : "gzip";
            ext = Path.GetExtension(Path.GetFileNameWithoutExtension(full)).ToLowerInvariant();
        }
        ctx.Response.ContentType = Mime(ext);
        // 跨域隔离：多线程网页构建需要
        ctx.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
        ctx.Response.Headers["Cross-Origin-Embedder-Policy"] = "require-corp";
        ctx.Response.Headers["Cache-Control"] = "no-cache";
        await ctx.Response.SendFileAsync(full);
    }
}
