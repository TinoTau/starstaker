// 服务器的房间（--rooms）：按查询串找到或开一个对局、玩家的身份、关卡与堡垒内部的房间（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：IdentityOf、AddRoom、RoomFor、HookLevelStats、FindLevel、FortInnerRoom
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
    // ---- 房间（--rooms）：一个进程里同时开多个对局，客户端用查询串选，换玩法不用重启服务器。只给本机测试用 ----
    sealed class Room
    {
        public string Key; public ArenaHost Host; public MatchRecorder Recorder; public int BadSeen; public double EmptySinceMs = -1;
        /// <summary>建筑的内部房间（mode=fortinner）：它是外面哪一局的哪一栋（ARC-R203）。别的房间为 null。</summary>
        public Room Outer; public int Building = -1;
        public readonly Dictionary<int, string> Players = new Dictionary<int, string>(); // 连接编号 → 玩家的身份（存装备用的键）；由 gate 保护
        /// <summary>这是谁的产区（zone= 开的房间）：守方胜时地上没捡的素材送进他的仓库（EQP-65.6）。别的房间为 null。</summary>
        public string Landlord;
        /// <summary>zone= 的 PvE 房间开局时产区里那一座的蓝图文本：结算时对得上才存损伤（ARC-R324）。</summary>
        public string ZoneLayout;
        /// <summary>在建的进度存回产区存到了第几次变化（Simulation.BuildPaceSeq；SaveBuildPace）。</summary>
        public int PaceSaved;
        /// <summary>这个房间是在哪一号有主人的产区里开的（zone= 开的房间；TPL-R37）。别的房间是 None。</summary>
        public ZoneId ZoneSlot = ZoneId.None;
        /// <summary>占领无主产区的那一局（mode=claim，STN-R51）：占的是第几号、谁登记的。别的房间是 -1、null。</summary>
        public ZoneId ClaimSlot = ZoneId.None; public string ClaimBy;
        /// <summary>召集开的房间（Summoning.cs）：请了谁（连开局的人）、最晚等到什么时候开战（-1 不等）。别的房间是 null、-1。</summary>
        public HashSet<string> Invited; public double StartByMs = -1;
        /// <summary>立着土著堡垒的产区（占领、游历）：每一栋这一局挂哪一关（按栋的编号；NativeLevels，STN-R149）。开房间时定下，之后池子变了也不换。别的房间是 null。</summary>
        public string[] NativeLevels;
        /// <summary>这个房间算坏了（ARC-R349）：取消它，房间里每条连接就断开，客户端自己退回大厅。默认房间坏了以后重开一局，所以取消完换一个新的。</summary>
        public CancellationTokenSource Broken = new CancellationTokenSource();
        /// <summary>房间里有人（有人在建筑的内部关卡里、身体停放着，也算）。</summary>
        public bool Occupied { get { return Host.SessionCount + Host.ParkedCount > 0; } }
        /// <summary>这一局还没分出胜负，里面有人，或者召集来的人正在路上。</summary>
        public bool Live { get { return !Host.Sim.Ended && (Occupied || StartByMs >= 0); } }
        /// <summary>产区上的对局（PvE、产区 PvP）正打着。</summary>
        public bool Fighting { get { return (Key.StartsWith("pve|", StringComparison.Ordinal) || Key.StartsWith("pvp|", StringComparison.Ordinal)) && Live; } }
    }
    static readonly List<Room> rooms = new List<Room>();   // 第 0 个是命令行指定的那一个，永不关；其余按需创建。由 gate 保护
    /// <summary>在 slot 这一号有主人的产区里开着的房间（对局、游历）；没有号数就是空的。调用的人拿着 gate。</summary>
    static List<Room> RoomsIn(ZoneId slot) { return slot.Valid ? rooms.FindAll(r => r.ZoneSlot == slot) : new List<Room>(); }
    /// <summary>这一号产区正在打（PvE、产区 PvP）：不能游历（TPL-R43），也不能从外面往里落建筑（ARC-R336）。调用的人拿着 gate。</summary>
    static bool ZoneInMatch(ZoneId slot) { return RoomsIn(slot).Exists(r => r.Fighting); }
    /// <summary>关掉一个房间：押着的仓库放开（TPL-R59），还没粘地的建筑收走、素材退给地主（STN-R126.2）。</summary>
    static void CloseRoom(Room room)
    {
        rooms.Remove(room);
        room.Host.ReleaseWarehouses();
        try { room.Host.ReturnLoose(); }
        catch (Exception e) { Console.WriteLine("unfinished buildings of that room could not be put away (their materials go back at the next start): " + e.Message); }
    }
    static bool roomsEnabled; static string tuningFile;
    const double RoomIdleSec = 5;                           // 房间空了这么久就关掉（PvE 开战后不能再进，留着也没用）
    const int MaxRooms = 8;
    static string gameVersion = "", recordGroup = "default";


    static Room AddRoom(string key, ArenaHost h)
    {
        var room = new Room { Key = key, Host = h, Recorder = new MatchRecorder(h, telemetry, gameVersion, recordGroup, entity => 0 /* 对局握手还不带账号：登录接进握手之后在这里返回账号编号 */) };
        h.Tap = room.Recorder;
        // 玩家在堡垒里换装成功：把这一身按玩家存起来，下一次对局（PvE、PvP 都是）直接用（EQP-69）
        h.LoadoutChanged = (id, text) => { string who; if (room.Players.TryGetValue(id, out who)) loadouts.Save(who, text); };
        // 对局里扔了、捡了一件装备，或者进场时身上穿着而装备库里没有的（第一次来的那把剑）：当场记进他的装备库（TPL-R150）
        h.GearChanged = (id, text, delta) =>
        {
            string who;
            if (!room.Players.TryGetValue(id, out who)) return;
            if (delta > 0) estates.AddGear(who, text); else estates.RemoveGear(who, text);
        };
        // PvE 对局结束：背包进各自的仓库，地上的、损伤、局内修花的记进产区主人那里（EstateStore.Settle）
        // 占领的那一局（HookClaim 记下 ClaimSlot、ClaimBy）：同一笔结算里，赢了这一号归他（EstateStore.Settle）
        h.PveSettled = settled =>
        {
            bool claim = room.ClaimBy != null;
            if (claim && room.NativeLevels != null && settled.BuiltLayout != null) settled.BuiltLayout = NativeLevels.Rehung(Blueprint.Parse(settled.BuiltLayout), room.NativeLevels).ToText();   // 存下来的挂着这一局真的那几关
            bool took = estates.Settle(room.Landlord, room.ZoneLayout, settled, claim ? room.ClaimSlot : room.ZoneSlot, room.ClaimBy);
            if (claim) Console.WriteLine("colony: " + room.ClaimBy + (took ? " took zone " + room.ClaimSlot + ", " + settled.Kept.Robots.Length + " robots and " + settled.Kept.Vehicles.Length + " vehicles kept" : " did not take zone " + room.ClaimSlot));
        };
        // 没打完就退出的人：背包里的素材和钱照样带走（ARC-R364）；建筑和花掉的素材在都退出时回滚（ARC-R332）
        h.PveLeft = estates.TakeHome;
        rooms.Add(room);
        return room;
    }

    /// <summary>开房间、连进来时地址里认的选项；别的名字报错（多半是打错了）。</summary>
    static readonly HashSet<string> RoomOptions = new HashSet<string> { "mode", "landform", "civ", "bots", "party", "set", "level", "vehicle", "fort", "zone", "planet", "number", "land", "landnear", "room", "side", "foe", "ally", "humans", "robots", "kits" };

    /// <summary>
    /// land=x,z：坐船来的玩家自己挑的落点（产区里的坐标，STN-R50）。它是这名玩家自己的事，不是房间的事（STN-R51：落点不同的两个人还在同一场游历里）。
    /// 没给返回 false。
    /// </summary>
    static bool LandingPick(IQueryCollection q, out Vec2 at)
    {
        at = default(Vec2);
        // room=房间：进空间站时直接出现在那一间（StationRoomKind 的名字，如 Leisure；TPL-R141：从编辑器、内部关卡、休闲街回来，回到出去的那一间）
        if (q.ContainsKey("room"))
        {
            if (q["mode"].ToString() != "station") throw new ArgumentException("room= goes with mode=station");
            StationRoomKind kind;
            if (!Enum.TryParse(q["room"].ToString(), out kind) || !Enum.IsDefined(typeof(StationRoomKind), kind)) throw new ArgumentException("room= takes one of " + string.Join(", ", Enum.GetNames(typeof(StationRoomKind))));
            at = StationLayout.EntryOf(kind);
            return true;
        }
        if (!q.ContainsKey("land")) return false;
        string mode = q["mode"].ToString();
        if (mode != "colony" && mode != "visit") throw new ArgumentException("land= goes with mode=colony or visit");
        string[] xz = q["land"].ToString().Split(',');
        float lx, lz; var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (xz.Length != 2 || !float.TryParse(xz[0], System.Globalization.NumberStyles.Float, inv, out lx) || !float.TryParse(xz[1], System.Globalization.NumberStyles.Float, inv, out lz) || !(lx >= 0f) || !(lz >= 0f) || lx > 100000f || lz > 100000f)
            throw new ArgumentException("land= takes x,z: a point in the zone, in metres");
        at = new Vec2(lx, lz);
        return true;
    }

    /// <summary>landnear=1（测试开关 start-land.txt 用，只在带 --test-data 启动时认）：land= 那一点落不了整艘船时，改落在它周围最近的一处空地（Terrain.NearestLanding）。</summary>
    static bool LandingNear(IQueryCollection q)
    {
        if (!q.ContainsKey("landnear")) return false;
        NeedTestData();
        if (!q.ContainsKey("land")) throw new ArgumentException("landnear= goes with land=");
        return q["landnear"].ToString() == "1";
    }

    /// <summary>mode=colony、mode=claim 的 planet= 和 number=：哪颗星球的第几号产区（1 到 60；TPL-R06，见 ColonyWorld）。</summary>
    static ZoneId ColonyZoneOf(IQueryCollection q)
    {
        int number;
        if (!q.ContainsKey("planet") || !q.ContainsKey("number") || !int.TryParse(q["number"].ToString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number))
            throw new ArgumentException("a colony zone needs planet= (" + string.Join(", ", ColonyWorld.Planets) + ") and number=1 to " + ColonyWorld.Zones);
        return ColonyWorld.Of(q["planet"].ToString(), number);
    }

    /// <summary>按查询串找到或创建房间。没有查询串：命令行的那一个。选项不对时抛 ArgumentException。调用方持有 gate。</summary>
    /// <para>own 不空：召集开的，只有请了的人进得来（写进房间的 key，别的地址撞不上）。</para>
    static Room RoomFor(IQueryCollection q, string who, string own = "")
    {
        // 地址里只说“哪个房间”；“谁”在请求头或 cookie 里（IdentityOf，AccountApi.cs；传进来的 who）。玩家关卡的 level= 跟着 mode=level
        if (q.Count == 0) return rooms[0];
        if (!roomsEnabled) throw new ArgumentException("this server was started without --rooms; connect to /ws without a query");
        string mode = q["mode"].ToString();
        if (mode == "summoned") return SummonedRoom(q, who);   // 队友召集我的那一局（Summoning.cs）
        var entry = MatchEntries.Find(mode);   // 入口 → 模版（MatchEntries、MatchTemplates）
        if (entry == null || !entry.Room) throw new ArgumentException("mode must be one of " + MatchEntries.RoomKeys + ", got '" + mode + "'");
        if (mode == "fortinner") return FortInnerRoom(q, who);
        // 玩家传上来的关卡（ARC-R186）：按编号取出蓝图、登记成规则集（与客户端同一个 SolidLevels.Register），开一个合作闯关的房间
        string levelRules = null;
        if (mode == "level")
        {
            string id = q["level"].ToString();
            string text = levels.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no uploaded level '" + id + "'");
            levelRules = SolidLevels.Register(LevelBlueprint.Parse(text));
        }
        else if (q.ContainsKey("level")) throw new ArgumentException("level= goes with mode=level");
        // 试开玩家存的载具（V1c，ARC-R249）：按编号取出蓝图、登记（与客户端同一个 Vehicles.Register），试验场里多停这一辆
        string yardVehicle = null;
        if (q.ContainsKey("vehicle"))
        {
            if (mode != "vehicleyard") throw new ArgumentException("vehicle= goes with mode=vehicleyard");
            string id = q["vehicle"].ToString();
            string text = vehicles.Blueprint(id);
            if (text == null) throw new ArgumentException("there is no saved vehicle '" + id + "'");
            yardVehicle = Vehicles.Register(Blueprint.Parse(text), MatchRuleSet.Create("vehicle-yard").Vehicles);
        }
        // 四 产区数据：这一局用哪块地、上面立着什么（ZonePick.cs：自己的产区、自己存的一座堡垒、内置的那一座；星球上的产区和测试场景由模版自己带）
        var zp = PickZone(q, entry, who);
        string landform = zp.Landform, landlord = zp.Landlord, zoneLayout = zp.Layout, fortSet = zp.FortSet; int zoneSeed = zp.Seed; var zoneSets = zp.Sets;
        int civ = q.ContainsKey("civ") ? int.Parse(q["civ"].ToString(), CultureInfo.InvariantCulture) : -1;
        // 占领无主产区的那一局（STN-R51、R52）：只有登记通过的人开得起来；文明等级是星球定的，不由玩家选
        if (mode == "claim")
        {
            if (q.ContainsKey("civ")) throw new ArgumentException("mode=claim takes no civ=: the planet's civilisation level is fixed");
            CheckClaim(ColonyZoneOf(q), who);
            civ = ColonyWorld.CivLevelOf(ColonyZoneOf(q));
        }
        // 有主人的产区存着自己的地貌、种子和堡垒（TPL-R37）：不按编号现算，走 zone=
        if (mode == "colony" && estates.Zone(ColonyZoneOf(q)) != null) throw new ArgumentException("zone " + ColonyZoneOf(q) + " has an owner: visit it with mode=visit&zone=" + ColonyZoneOf(q));
        int bots = q.ContainsKey("bots") ? int.Parse(q["bots"].ToString(), CultureInfo.InvariantCulture) : -1;
        int party = q.ContainsKey("party") ? int.Parse(q["party"].ToString(), CultureInfo.InvariantCulture) : 1;
        // 产区 PvP 的测试期入口（V0.27.6 第九十九节）：真人坐 side= 那一方（att 进攻、def 守），对面是 foe= 那一档代打，己方缺的人是 ally= 那一档；party 是每一方几个人。
        // 双船、小队（mode=dualship、squad；第一百四十八、一百五十五节）是同一套：没有攻守，真人都坐 0 方，不带 side=；小队没有机器人，不带 robots=、kits=
        bool shipPvp = entry.ShipPvp, zonePvp = mode == "pvp";
        string pvpSide = null; OpponentProfile pvpFoe = null, pvpAlly = null; int pvpHumans = 1;
        if (shipPvp)
        {
            pvpSide = !zonePvp ? "even" : q.ContainsKey("side") ? q["side"].ToString() : "att";
            if (zonePvp && pvpSide != "att" && pvpSide != "def") throw new ArgumentException("side= is att (attack the zone) or def (defend it), got '" + pvpSide + "'");
            if (!zonePvp && q.ContainsKey("side")) throw new ArgumentException("side= goes with mode=pvp: mode=" + mode + " has two equal sides");
            if (q.ContainsKey("civ") || q.ContainsKey("bots")) throw new ArgumentException("mode=" + mode + " takes no civ= or bots=: choose the opponents with foe= and the head count with party=");
            pvpFoe = OpponentProfiles.Find(q.ContainsKey("foe") ? q["foe"].ToString() : "skilled");
            pvpAlly = OpponentProfiles.Find(q.ContainsKey("ally") ? q["ally"].ToString() : "skilled");
            bots = 0;
            pvpHumans = q.ContainsKey("humans") ? int.Parse(q["humans"].ToString(), CultureInfo.InvariantCulture) : 1;
            if (pvpHumans < 1 || pvpHumans > party) throw new ArgumentException("humans= is how many real players the match waits for on your side: 1 to party (" + party + "), got " + pvpHumans);
        }
        else if (q.ContainsKey("side") || q.ContainsKey("foe") || q.ContainsKey("ally") || q.ContainsKey("humans") || q.ContainsKey("robots") || q.ContainsKey("kits")) throw new ArgumentException("side= goes with mode=pvp; foe=, ally=, humans=, robots= and kits= go with mode=pvp or dualship");
        var sets = new List<string>();
        // 调参候选文件（--tuning-file）对每个 PvE 房间生效，并且在开房间时重新读：改了文件，退出再进就是新数值，不用重启服务器
        if (entry.ZonePve && tuningFile != null) sets.AddRange(MatchRuleSet.ParseTuning(File.ReadAllText(tuningFile)));
        foreach (string v in q["set"]) sets.Add(v);
        // 不是谁的产区（内置堡垒、fort= 选的那一座）：守方胜时地上没捡的也消失（ARC-R319）
        if (entry.ZonePve && landlord == null) sets.Add("Pve.HasLandlord=false");
        sets.AddRange(zoneSets);
        if (fortSet != null) sets.Add(fortSet);   // 放在最后：调参文件、set= 里的 Layout 都让给房间选的这一座
        foreach (string k in q.Keys) if (!RoomOptions.Contains(k)) throw new ArgumentException("unknown room option '" + k + "'");
        string key = mode + "|" + (levelRules != null ? MatchRuleSet.InnerLevelPrefix + levelRules : yardVehicle != null ? MatchRuleSet.VehicleYardPrefix + yardVehicle : (mode == "colony" || mode == "claim" ? mode + ColonyZoneOf(q) : zp.Slot.Valid ? zp.Slot.ToString() : "")) + "|" + landform + "|" + zoneSeed + "|" + civ + "|" + bots + "|" + party + "|" + string.Join(";", sets) + (shipPvp ? "|" + pvpSide + "|" + pvpFoe.Name + "|" + pvpAlly.Name + "|" + pvpHumans : "") + own;
        // 正在打 PvE、PvP 的产区不能游历（WLD-68；TPL-R43 第 4 条“正在对局的产区是无法游历的”；审查 D3）
        if (mode == "visit" && ZoneInMatch(zp.Slot)) throw new InvalidOperationException("zone " + zp.Slot + " is in a match right now: it cannot be visited until the match is over");
        foreach (var r in rooms) if (r.Key == key) return r;
        NoOtherMatch(mode, mode == "claim" ? ColonyZoneOf(q) : zp.Slot);
        if (rooms.Count >= MaxRooms) throw new ArgumentException("this server already runs " + MaxRooms + " rooms; leave one and wait " + RoomIdleSec + " s");
        string ruleSet = entry.RuleSetFor(levelRules, yardVehicle, entry.Name == EntryName.PlanetVisit || entry.Name == EntryName.PlanetClaim ? ColonyZoneOf(q) : ZoneId.None);
        // 双船每开一个房间换一个对局种子：对称地貌按它从六种里挑一种（产区上的对局地貌、种子是产区定的，不动）
        var h = MakeHost(ruleSet, landform, zoneSeed, -1, civ, party, bots, sets.ToArray(), -1f, -1f, -1, shipPvp && !zonePvp ? (int)(Environment.TickCount64 & 0xFFFF) : -1);
        if (h.Rules.TickHz != rooms[0].Host.Rules.TickHz) throw new ArgumentException("rule set '" + h.Rules.Name + "' ticks at " + h.Rules.TickHz + " Hz, the server loop at " + rooms[0].Host.Rules.TickHz);
        // 没有外墙、外墙全是废墟的产区打不了产区 PvP（TPL-R80 第 7 条“在入口就排除这种没有外墙的产区”）：进攻方一进场就赢了
        // 封闭阶段（WLD-106）：PvP 里刚换了主人的产区，一个狂潮周期里不能再被打，也不能拿来应战
        if (mode == "pvp") CheckPvpOpen(zp.Slot);
        if (mode == "pvp" && h.Sim.OuterWallsStanding == 0) throw new ArgumentException("this zone has no outer wall standing: it cannot be attacked or defended in a PvP match");
        Console.WriteLine("room opened: " + key);
        var room = AddRoom(key, h);
        if (shipPvp)
        {
            h.PvpHumanSide = pvpSide == "att" ? h.Rules.Pve.Attackers : h.Rules.Pve.Defenders; h.PvpFoe = pvpFoe; h.PvpAlly = pvpAlly; h.PvpHumans = pvpHumans;   // 双船：真人坐 0 方
            string rosterOwner;
            try { rosterOwner = PvpRosters(h, q, who, pvpFoe, zoneSeed); }   // 双方带进来的机器人（RobotsApi.cs）
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { CloseRoom(room); throw; }   // 机器人带不了：这一间不留着（留着的没接上结算，马上再来一次会进到它里面）
            if (zonePvp) HookPvpSettle(h, zp.Slot, zoneLayout, pvpSide == "att" ? who : null, rosterOwner);
            else HookDualShipSettle(h, rosterOwner);   // 双船、小队：没有产区
        }
        // 还在建的照存着的进度接着建（STN-R72.2）：游历里换成在建的场地；守自己产区的 PvE 里建筑是实体，带着进度进对局
        if (zp.Building != null && mode == "visit") h.SwapZoneFort(zp.Building.Layout, zp.Building.Health, Now, BuildPace.LeftTicks(zp.Building.BuildLeft, h.Rules.TickHz));
        else if (zp.Building != null) h.Sim.ResumeConstruction(BuildPace.LeftTicks(zp.Building.BuildLeft, h.Rules.TickHz));
        h.LandlordKey = landlord;   // 停车场记“地主最后开过的那一台”（TPL-R44）
        room.Landlord = landlord; room.ZoneLayout = mode == "pve" ? zoneLayout : null; room.ZoneSlot = zp.Slot;
        // 这一号产区上留着的：PvE 开局时机器人在车间旁边（对局之外收着，TPL-R49）；对局、游历都是车收在停车场、车位上停一台、展示位上站模特（TPL-R37、R41、R43、R44、R50）
        if ((mode == "pve" || mode == "visit" || mode == "pvp") && zp.Slot.Valid)
        {
            var kept = estates.Kept(zp.Slot);
            foreach (string why in h.PlaceKept(kept)) Console.WriteLine("zone " + zp.Slot + ": left out of the match: " + why);
            // 游历没有结算：地主在游历里坐进哪一台留下来的车，车位上下次就停哪一台（TPL-R44，第五十五节 Claude 先定第 2 条“对局或游历里”）。
            // 一坐进去就存（ArenaHost.LandlordDroveKept 给的是存着的第几台），不等房间关掉（代码审查 12-17 第三节）
            if (mode != "visit") foreach (var r in RoomsIn(zp.Slot)) r.Host.ReturnLoose();   // 开打了：没粘地的建筑收走（STN-R126.2）
            if (mode == "visit")
            {
                HookLoose(h, zp.Slot);   // 产区里现场拼建筑（Placing.cs）
                var slot = zp.Slot; h.LandlordDroveKept = k => estates.SetShown(slot, k);
                // 游历里随地拼出来的车（STN-R93、R94.1）：一变成车就存进这个产区的停车场（在别人产区拼的归地主），不等房间关掉
                int max = h.Rules.Vehicles.BuildSlots; h.FieldCarKept = text => estates.KeepVehicle(slot, text, max);
            }
        }
        if (mode == "level") HookLevelStats(room, q["level"].ToString());
        if (mode == "claim") HookClaim(room, ColonyZoneOf(q), who);
        if ((mode == "claim" || mode == "colony") && ColonyWorld.IsNative(ColonyZoneOf(q)))
            room.NativeLevels = NativeLevels.For(ColonyZoneOf(q), h.Sim.Terrain.Fort, ColonyWorld.Fort(ColonyZoneOf(q)).Parts.Length, levels.NativePool("side"), levels.NativePool("box"));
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
    static Room FortInnerRoom(IQueryCollection q, string who)
    {
        if (who == null) throw new ArgumentException("entering a building needs who you are: log in first");
        foreach (string k in q.Keys) if (k != "mode" && k != "bots") throw new ArgumentException("unknown option '" + k + "' for mode=fortinner");
        Room outer = null; int b = -1;
        foreach (var r in rooms) { int bb = r.Host.ParkedBuilding(who); if (bb >= 0) { outer = r; b = bb; break; } }
        if (outer == null) throw new ArgumentException("you are not inside any building: stand at a building's entrance for " + MatchRuleSet.Create("pve-infiltration-test").Infiltration.EnterSec + " s first");
        string key = "fortinner|" + outer.Key + "|" + b;
        outer.Host.InnerStarted(who);
        foreach (var r in rooms) if (r.Key == key) return r;
        if (rooms.Count >= MaxRooms) throw new ArgumentException("this server already runs " + MaxRooms + " rooms; leave one and wait " + RoomIdleSec + " s");
        var unit = outer.Host.Sim.Terrain.Fort.Units[b];
        string levelName = unit.InnerLevel; LevelBlueprint bp; bool uploaded = false;
        // 土著的建筑：这一局挂的是池子里挑的那一关；开局以后被删掉了的，用占位的那一关
        var native = outer.NativeLevels;
        if (native != null && b < native.Length && native[b] != null && FindLevel(native[b]) != null) levelName = native[b];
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
}
