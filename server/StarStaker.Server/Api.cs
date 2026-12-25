// 带身份的文字接口（代码审查 2026-12-14：原来写在 Program.cs 的请求处理里，九处各写一遍“回文字、取身份、没带身份回 401”）：
// 交易所、自己的产区、载具与堡垒的蓝图、关卡。Program.cs 按路径的头一段（Routes）找到这里的处理函数；
// “输入不对”在这里直接抛 ArgumentException、FormatException（400）或 InvalidOperationException（409），由 Program.cs 的那一层统一回。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    static readonly KeyValuePair<string, Func<HttpContext, string, Task>>[] Routes =
    {
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/account", AccountApi),   // AccountApi.cs
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/friends", FriendsApi),   // FriendsApi.cs
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/party", PartyApi),       // PartyApi.cs
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/chat", ChatApi),         // ChatApi.cs
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/exchange", ExchangeApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/zone", ZoneApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/colony", ColonyApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/robots", RobotsApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/gear", GearApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/trial", TrialApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/vehicles", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/forts", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/side-levels", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/box-levels", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/levels", LevelApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/looks", LooksApi),   // LooksApi.cs
    };

    // ---- 共用的小件 ----

    static Task Say(HttpContext ctx, int status, string text) { ctx.Response.StatusCode = status; return ctx.Response.WriteAsync(text); }

    /// <summary>这件事要知道是谁（登录了没有，AccountApi.cs）：没带就回 401（what 是这件事的说法，比如 “saving”），返回 null。</summary>
    static async Task<string> Who(HttpContext ctx, string what)
    {
        string who = IdentityOf(ctx);
        if (who == null) await Say(ctx, 401, what + " needs who you are: log in first");
        return who;
    }

    /// <summary>请求的正文读成文字；超过 maxBytes 回 413（tooLarge 是说法），返回 null。</summary>
    static async Task<string> Body(HttpContext ctx, long maxBytes, string tooLarge)
    {
        using (var ms = new MemoryStream())
        {
            await ctx.Request.Body.CopyToAsync(ms);
            if (ms.Length > maxBytes) { await Say(ctx, 413, tooLarge); return null; }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    static long QueryLong(IQueryCollection q, string key)
    {
        long v;
        if (!q.ContainsKey(key) || !long.TryParse(q[key].ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out v)) throw new ArgumentException(key + " must be a whole number");
        return v;
    }

    /// <summary>一个 POST 接口：谁、查询串 → 回的话。办不成就抛异常（外面统一回 400 加原因）。</summary>
    delegate string Post(string who, IQueryCollection q);

    /// <summary>一组 POST 接口照表办（路径 → 做什么）：在表里就做、把它回的话写出去；不在表里回 405，列出这一组有的（gets 是这一组的 GET，写在前面）。</summary>
    static async Task Posts(HttpContext ctx, string path, string who, Dictionary<string, Post> table, string gets)
    {
        Post act;
        if (ctx.Request.Method != "POST" || !table.TryGetValue(path, out act)) { await Say(ctx, 405, gets + ", or POST " + string.Join(", ", table.Keys)); return; }
        await ctx.Response.WriteAsync(act(who, ctx.Request.Query));
    }

    /// <summary>素材的名字，按素材表的次序（接口里素材都用名字说）。服务器只留这一份，不每个请求现造一套规则。</summary>
    static readonly string[] MaterialNames = MatchRuleSet.Create("pve-zone").Materials;
    static int MaterialIn(IQueryCollection q)
    {
        int material = Array.IndexOf(MaterialNames, q.ContainsKey("material") ? q["material"].ToString() : "");
        if (material < 0) throw new ArgumentException("material must be one of " + string.Join(", ", MaterialNames));
        return material;
    }

    static int seedCount;
    /// <summary>服务器掷随机（造装备、造机器人、领临时装备）用的种子：每次不一样（同一毫秒里的两次请求也不一样）。</summary>
    static int NextSeed() { return (System.Threading.Interlocked.Increment(ref seedCount) * 7919) ^ Environment.TickCount; }

    /// <summary>测试用的接口（/zone/test-materials、/exchange/test-data、/gear/test-grant）只在带 --test-data 启动时有。</summary>
    static void NeedTestData() { if (!testData) throw new InvalidOperationException("test data is off: start the server with --test-data"); }

    // ---- 交易所（ARC-R339、R340）：接口先做好，用测试数据跑通（ARC-R342）；大厅里还没有买卖的界面 ----

    // 测试数据（ARC-R342，占位）：点一次给多少货币；测试卖家每种素材挂几笔、每笔几份、各什么价
    const long TestCoinGrant = 1000; const int TestOrderCount = 5; const string TestSeller = "test:market";
    static readonly long[] TestOrderPrices = { 10, 12, 20 };

    static readonly Dictionary<string, Post> exchangePosts = new Dictionary<string, Post>
    {
        { "/exchange/sell", (who, q) => "ok " + estates.Sell(who, MaterialIn(q), (int)QueryLong(q, "count"), QueryLong(q, "price")) },
        { "/exchange/buy", (who, q) => { long cost; int got = estates.Buy(who, MaterialIn(q), (int)QueryLong(q, "count"), out cost); return "bought " + got + " for " + cost; } },
        { "/exchange/cancel", (who, q) => { estates.Cancel(who, QueryLong(q, "id")); return "cancelled"; } },
        // 机器人（TPL-R98）、装备（TPL-R149）：一件一笔（PieceMarket.cs）
        { "/exchange/sell-robot", (who, q) => "ok " + estates.SellRobot(who, QueryLong(q, "id"), QueryLong(q, "price")) },
        { "/exchange/buy-robot", (who, q) => "bought a robot for " + estates.BuyRobot(who, QueryLong(q, "order")) },
        { "/exchange/cancel-robot", (who, q) => { estates.CancelRobot(who, QueryLong(q, "order")); return "cancelled"; } },
        { "/exchange/sell-gear", SellGearPost }, { "/exchange/buy-gear", BuyGearPost }, { "/exchange/cancel-gear", CancelGearPost },   // GearApi.cs
        { "/exchange/test-data", (who, q) =>
            {
                // 给自己加货币；一个测试卖家每种素材挂三笔，价钱从低到高
                NeedTestData();
                estates.AddCoins(who, TestCoinGrant);
                for (int m = 0; m < MaterialNames.Length; m++) foreach (long price in TestOrderPrices) estates.SeedOrder(TestSeller, m, TestOrderCount, price);
                return ZoneOf(who).ToText();
            } },
    };

    static async Task ExchangeApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the exchange");
        if (who == null) return;
        if (path == "/exchange" && ctx.Request.Method == "GET")
        {
            var sb = new StringBuilder();
            foreach (var o in estates.Book()) sb.Append("order ").Append(o.Id).Append(' ').Append(MaterialNames[o.Material]).Append(' ').Append(o.Count).Append(' ').Append(o.Price).Append(' ').Append(o.Seller == who ? "mine" : "other").Append(' ').Append(o.HoursLeft).Append('\n');   // 最后一项：还剩几小时到期（TPL-R145）
            // 挂着的机器人：robot-order 挂单号 价钱 mine|other，后面和 /robots 里一台机器人的写法一样（编号 兵种 主武器 强化词条 肉鸽维度），最后是还剩几小时
            foreach (var o in estates.RobotBook())
                sb.Append("robot-order ").Append(o.Id).Append(' ').Append(o.Price).Append(' ').Append(o.Seller == who ? "mine" : "other").Append(' ').Append(o.Robot.Id).Append(' ').Append(o.Robot.Kind).Append(' ')
                  .Append(o.Robot.Weapon.Length > 0 ? o.Robot.Weapon : "-").Append(' ').Append(o.Robot.Enhanced ? o.Robot.Enhance : "-").Append(' ').Append(o.Robot.Rog).Append(' ').Append(o.HoursLeft).Append('\n');
            // 挂着的装备：gear-order 挂单号 价钱 mine|other 还剩几小时 装备的文本
            foreach (var o in estates.GearBook())
                sb.Append("gear-order ").Append(o.Id).Append(' ').Append(o.Price).Append(' ').Append(o.Seller == who ? "mine" : "other").Append(' ').Append(o.HoursLeft).Append(' ').Append(o.Item).Append('\n');
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (TradePaths.Contains(path)) NeedTrader(who);   // 买、卖要先设密码（TPL-R173）；取消自己挂的、测试数据不用
        await Posts(ctx, path, who, exchangePosts, "GET /exchange");
    }
    static readonly HashSet<string> TradePaths = new HashSet<string> { "/exchange/sell", "/exchange/buy", "/exchange/sell-robot", "/exchange/buy-robot", "/exchange/sell-gear", "/exchange/buy-gear" };

    // ---- 自己的产区与落地（ARC-R314 至 R318） ----

    /// <summary>测试入口（ARC-R331，正式版去掉）：给自己的仓库每种素材加这么多，用来搭第一座堡垒、测维修。</summary>
    const int TestMaterialGrant = 50;

    /// <summary>planet= 和 number=：说的是哪一号产区；都没给返回 None（这个人最早得到的那一个）。</summary>
    static ZoneId SlotIn(IQueryCollection q) { return q.ContainsKey("planet") || q.ContainsKey("number") ? ColonyZoneOf(q) : ZoneId.None; }

    /// <summary>
    /// 这个人的仓库、钱包，加上一个产区的内容（TPL-R37）。slot 不给：他最早得到的那一个（还没有产区：Slot 是 None、里面是空的）。
    /// slot 是别人的产区：内容是那一号的（只能看，Mine 为 false），仓库和钱包仍是问的这个人的。没有主人的产区报错（它没有存着的内容）。
    /// </summary>
    static ZoneState ZoneOf(string who, ZoneId slot = default(ZoneId))
    {
        if (slot.Valid)
        {
            var c = estates.Zone(slot);
            if (c == null) throw new ArgumentException("zone " + slot + " has no owner: there is nothing stored for it");
            if (c.Owner != who)
            {
                var seen = EstateStore.State(estates.Seen(who, slot), estates.UnixNow);
                seen.Mine = false;
                return WithCars(seen);
            }
        }
        return WithCars(EstateStore.State(estates.Get(who, slot), estates.UnixNow));
    }

    /// <summary>
    /// 带上这一号收着几台车（面板的用电要算上传送门，STN-R122.3；ZoneSummary），和此刻开着的房间（游历、对局）里实时的发电、用电（STN-R123.1）。
    /// </summary>
    static ZoneState WithCars(ZoneState z)
    {
        if (!z.Slot.Valid) return z;
        z.Cars = estates.Kept(z.Slot).Vehicles.Length;
        lock (gate)
            foreach (var room in RoomsIn(z.Slot))
            {
                var sim = room.Host.Sim;
                if (!sim.Terrain.HasFort || sim.Ended || sim.FortDown.Length == 0) continue;
                z.Live = true; z.LiveSupply = sim.PowerSupply; z.LiveDemand = sim.PowerDemand; break;
            }
        return z;
    }

    static async Task ZoneApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "your zone");
        if (who == null) return;
        string method = ctx.Request.Method;
        var slot = SlotIn(ctx.Request.Query);
        if (path == "/zone" && method == "GET") { await ctx.Response.WriteAsync(ZoneOf(who, slot).ToText()); return; }
        if (path == "/zone/place" && method == "POST") { await ctx.Response.WriteAsync(PlaceInZone(who, ctx.Request.Query)); return; }
        // 我在这一号产区里是什么人（客户端据此决定给不给“帮好友建造”的按钮）：landlord 地主、friend 地主的好友（能加建，STN-R72.1）、visitor 访客（不能建，只能站定帮着建，STN-R75）
        if (path == "/zone/builder" && method == "GET")
        {
            var c = slot.Valid ? estates.Zone(slot) : null;
            if (c == null) throw new ArgumentException("builder takes planet= and number= of a zone that has an owner");
            await ctx.Response.WriteAsync(c.Owner == who ? "landlord" : accounts.AreFriends(c.Owner, who) ? "friend" : "visitor");
            return;
        }
        // 局外维修（ARC-R330 大厅里点“维修”）、切换自动维修（切成自动时立刻修一次）、测试用的素材（ARC-R331）
        if (method == "POST" && (path == "/zone/repair" || path == "/zone/autorepair" || path == "/zone/test-materials" || path == "/zone/rename" || path == "/zone/power"))
        {
            if (path == "/zone/test-materials") NeedTestData();
            string on = ctx.Request.Query.ContainsKey("on") ? ctx.Request.Query["on"].ToString() : null;
            if (path == "/zone/autorepair" && on != "1" && on != "0") throw new ArgumentException("autorepair takes on=1 or on=0");
            // 给自己的产区起名字（STN-R70）：name= 空的是不起名、用回标准名字；规矩在 ZoneNaming
            string rename = path == "/zone/rename" ? ZoneNaming.Clean(ctx.Request.Query["name"].ToString()) : null;
            if (rename != null && !slot.Valid) throw new ArgumentException("rename takes planet= and number=: which of your zones");
            // 供电计划（STN-R67 第 3 步）：plan= 整份计划（ZonePower 的写法；空的是不要计划）。照这个产区立着的那一座规整以后存
            string plan = path == "/zone/power" ? ctx.Request.Query["plan"].ToString() : null;
            if (plan != null && !slot.Valid) throw new ArgumentException("power takes planet= and number=: which of your zones");
            var after = estates.Change(who, z =>
            {
                if (plan != null)
                {
                    if (!z.Slot.Valid) throw new ArgumentException("you have no zone to plan power for");
                    var st = EstateStore.State(z);
                    try { z.Power = ZonePower.Clean(st.Layout, plan, ZoneState.Rules(st.Landform, st.Seed)); } catch (FormatException e) { throw new ArgumentException(e.Message); }
                    return true;
                }
                if (rename != null) { if (!z.Slot.Valid) throw new ArgumentException("you have no zone to name"); z.Name = rename; return true; }
                if (path == "/zone/repair" || on == "1") WarehouseLocks.CheckFree(who);   // 局外维修从仓库扣：仓库押在对局里时不行（TPL-R59）；在结算的那把锁里问
                if (path == "/zone/test-materials") for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += TestMaterialGrant;
                if (path == "/zone/autorepair") z.AutoRepair = on == "1";
                if (path == "/zone/repair" || z.AutoRepair) estates.Repair(z);   // 素材不够的先去交易所买（ARC-R339）
                return true;
            }, slot);
            var state = WithCars(EstateStore.State(after, estates.UnixNow));
            if (path == "/zone/repair" || path == "/zone/autorepair") SwapLive(state);   // 修好了：在场的人当场看到修好的样子
            if (plan != null) RestartLivePower(after.Slot, after.Power ?? "");   // 改了供电计划：这个产区正在打的对局当场换，电力系统重启一次（STN-R118.2）
            await ctx.Response.WriteAsync(state.ToText());
            return;
        }
        await Say(ctx, 405, "GET /zone, or POST /zone/place, /zone/repair, /zone/autorepair, /zone/rename?name=, /zone/power?plan=, /zone/test-materials (each takes planet= and number= for which of your zones; without them, your first)");
    }

    /// <summary>
    /// 地主在局外改了产区里的那一座（落了蓝图、修了）：正有人在这个产区里游历的房间当场换成新的样子，人不用出去重进，被新建筑压着的挤到旁边（STN-R71）。
    /// 正在打的对局不换（落蓝图在那之前就被回绝了，ARC-R336；修理只改存档，照旧）。
    /// </summary>
    static void SwapLive(ZoneState now)
    {
        lock (gate)
            foreach (var room in RoomsIn(now.Slot))
            {
                if (!room.Host.SwapZoneFort(now.Layout.Parts.Length == 0 ? null : now.Layout, now.Health, Now, BuildPace.LeftTicks(now.BuildLeft, room.Host.Rules.TickHz))) continue;
                Console.WriteLine("zone " + now.Slot + ": the visit in progress now shows the new fortress (" + room.Host.SessionCount + " inside)");
                // 正在这座堡垒某栋建筑的内部关卡里的人：建筑变了，关卡直接结束，人传送出来（STN-R73）——通知他们的客户端离开里面那一局、连回外面
                foreach (var inner in rooms)
                    if (inner.Outer == room)
                        foreach (string who in new List<string>(inner.Players.Values)) Tell(who, StarStaker.Sim.Net.Proto.NoticeLevelClosed, "");
            }
    }

    /// <summary>
    /// 地主改了这个产区的供电计划（STN-R118.2“当场生效，只不过是一个电力系统重启的过程”）：这个产区正在打的 PvE、产区 PvP 对局和游历（STN-R119.2 游历也供电）
    /// 都换成新计划、电力系统重启一次（Simulation.RestartPower）。
    /// </summary>
    static void RestartLivePower(ZoneId slot, string plan)
    {
        lock (gate)
            foreach (var room in RoomsIn(slot))
            {
                if (!room.Host.Sim.Terrain.HasFort || room.Host.Sim.Ended) continue;
                room.Host.Sim.RestartPower(plan);
                Console.WriteLine("zone " + slot + ": the room in progress restarted its power with the new plan (" + room.Host.SessionCount + " inside)");
            }
    }

    /// <summary>
    /// 游历的房间里在建的进度变了快慢（有人站定帮着建、走开了、建成了；Simulation.BuildPaceSeq）：把每块零件什么时候建成存回产区（STN-R72）。
    /// 房间开着的时候以房间里的进度为准；存回去以后，柜台上看到的、房间关了再开的都接得上。在对局线程上（gate 里）调。
    /// </summary>
    static void SaveBuildPace(Room room)
    {
        var sim = room.Host.Sim;
        if (!room.ZoneSlot.Valid || !room.Host.Rules.Pve.Build.Swap || sim.BuildPaceSeq == room.PaceSaved) return;
        room.PaceSaved = sim.BuildPaceSeq;
        if (sim.FortLayout == null) return;
        long unix = estates.UnixNow; int hz = room.Host.Rules.TickHz;
        int[] left = sim.FortPartBuildLeft(); var at = new long[left.Length];
        for (int i = 0; i < left.Length; i++) if (left[i] > 0) at[i] = unix + (left[i] + hz - 1) / hz;
        estates.SetBuiltAt(room.ZoneSlot, sim.FortLayout.ToText(), BuildPace.BuiltAtText(at, unix));
    }

    // ---- 玩家的载具（ARC-R249）与堡垒（ARC-R299、R303）：同一段存取，只是验证不同（VehicleSpec、FortSpec） ----

    /// <summary>
    /// 存自己的一份横版关卡（STN-R135）或者箱庭关卡（STN-R142）：读得懂、是这一种的就存，搭了一半也行（ARC-R187）。一律算“没通关”，只有自己拿得到；要给别人玩、挂到建筑上，自己通关了走 /levels 上传（ARC-R72）。
    /// 回的话和存载具、堡垒一个样：第一行编号，第二行还差什么。
    /// </summary>
    static string SaveLevel(AssemblyKind kind, string who, string text)
    {
        LevelBlueprint level; string why = AssemblyDraft.ReadLevel(text, kind, out level); var store = DraftStore(kind);
        if (why != null) throw new ArgumentException("not accepted: " + why);
        string id = store.NewId(); bool added;
        string full = store.Add(id, level.Name, who, level.ToText(), DateTime.UtcNow, out added, false);
        if (full != null) throw new InvalidOperationException("not accepted: " + full);
        var problems = level.Validate();
        return "ok " + id + "\nincomplete: " + (problems.Count > 0 ? string.Join("; ", problems) : "clear it yourself, then upload it");
    }

    static async Task BlueprintApi(HttpContext ctx, string path)
    {
        var kind = (AssemblyKind)Array.FindIndex(AssemblyDraft.Paths, p => path == p || path.StartsWith(p + "/", StringComparison.Ordinal));   // 走到这里的都在表里（Routes）
        bool fortress = kind == AssemblyKind.Fort, isLevel = AssemblyDraft.IsLevel(kind);
        var store = DraftStore(kind);
        string noun = fortress ? "fortress" : isLevel ? "level" : "vehicle", root = AssemblyDraft.Paths[(int)kind], method = ctx.Request.Method;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        if (path == root && method == "GET")
        {
            // 自己存过的：一行一份，编号、名字、合不合规、什么时候存的
            string who = await Who(ctx, "listing");
            if (who == null) return;
            var sb = new StringBuilder();
            foreach (var e in store.ListOf(who)) sb.Append(e.Id).Append('\t').Append(e.Name).Append(e.Complete ? "\t" : "\tincomplete").Append('\t').Append(e.Uploaded.ToString("o")).Append('\n');   // 第三列：不合规的（只有自己用得了，TPL-R53）写 incomplete；第四列：什么时候存的
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (path == root && method == "POST")
        {
            // 存一份（保存后直接上传）：谁存的、用模拟验证、存起来。编号由蓝图文本算出来，同一份存两次是同一份
            string who = await Who(ctx, "saving");
            if (who == null) return;
            string text = await Body(ctx, MaxVehicleChars, "the " + noun + " is too large");
            if (text == null) return;
            if (isLevel) { await ctx.Response.WriteAsync(SaveLevel(kind, who, text)); return; }
            Blueprint bp;
            try { bp = Blueprint.Parse(text); }
            catch (FormatException e) { throw new FormatException("not accepted: " + e.Message); }
            // 零件都是目录里的、尺寸对（ARC-R248）：不合的存不了；再按载具或堡垒的规矩查（建筑挂的关卡在不在、外墙配横版、设施配箱庭，ARC-R14）：
            // 不合规矩的照样存，只是不能分享（TPL-R53：“编辑器里存的蓝图必须合规，不合规的可以保存但不能分享”）
            var bad = VehicleEditor.CatalogueProblems(bp, fortress);
            if (bad.Count > 0) throw new ArgumentException("not accepted: " + string.Join("; ", bad));
            int undressed = TidyFurniture(bp, who);
            var problems = VehicleEditor.UploadProblems(bp, fortress, MatchRuleSet.Create(fortress ? "pve-zone" : "vehicle-yard"), FindLevel);
            string id = store.NewId();   // 每存一次一份，不按内容去重（TPL-R60）
            bool added;
            string full = store.Add(id, bp.Name, who, bp.ToText(), DateTime.UtcNow, out added, problems.Count == 0);
            if (full != null) throw new InvalidOperationException("not accepted: " + full);
            if (added) Console.WriteLine(noun + " saved: " + id + " '" + bp.Name + "' by " + who + (problems.Count == 0 ? "" : " (incomplete: not shared)"));
            await ctx.Response.WriteAsync("ok " + id + (problems.Count == 0 ? "" : "\nincomplete: " + string.Join("; ", problems)) + (undressed == 0 ? "" : "\nlooks removed: " + undressed));   // 第一行是编号；不合规的第二行说缺什么
            return;
        }
        if (path.Length > root.Length + 1 && method == "DELETE")
        {
            // 删掉自己存的一份（ARC-R337）
            string who = await Who(ctx, "deleting");
            if (who == null) return;
            string why = store.Delete(path.Substring(root.Length + 1), who);
            if (why != null) { await Say(ctx, 404, why); return; }
            await ctx.Response.WriteAsync("deleted");
            return;
        }
        if (path == root + "/draft" && method == "GET")
        {
            // 自己在拼装台上最后拼的那一份（没有就回空的）：走进那间房、还没打开拼装台时就要——台子上摆着它，试验台、操作台也用它（Unity 第四十三次查看）
            string me = await Who(ctx, "your draft");
            if (me == null) return;
            await ctx.Response.WriteAsync(store.Draft(me) ?? "");
            return;
        }
        if (path.Length > root.Length + 1 && method == "GET")
        {
            // 带了身份的：自己存的不合规的也拿得到；别的只拿得到分享出来的（合规的，TPL-R53）
            string asker = IdentityOf(ctx);
            string text = asker != null ? store.Usable(path.Substring(root.Length + 1), asker) : store.Blueprint(path.Substring(root.Length + 1));
            if (text == null) { await Say(ctx, 404, "no such " + noun); return; }
            await ctx.Response.WriteAsync(text);
            return;
        }
        await Say(ctx, 405, "GET or POST " + root + ", GET or DELETE " + root + "/<id>");
    }

    // ---- 关卡（ARC-R186 起）：上传、列表、点赞、删除、取蓝图 ----

    static async Task LevelApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string method = ctx.Request.Method;
        if (path == "/levels" && method == "POST")
        {
            // 上传一关：谁传的（与存装备同一个身份，IdentityOf；以后接上登录只换身份从哪来）、核对通关录像、存起来
            string who = await Who(ctx, "uploading");
            if (who == null) return;
            string text = await Body(ctx, LevelUpload.MaxChars * 4L, "the upload is too large");
            if (text == null) return;
            // 每份上传都要重放一遍通关录像：按人限速（与登录同一个限速器，代码审查 2026-12-14 A6）
            if (!accounts.Allow("upload:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many uploads, wait a minute"); return; }
            LevelProof proof; string why;
            var bp = LevelUpload.Check(text, out proof, out why);   // 用正式的模拟重放通关录像（与编辑器保存同一个核对）
            if (bp == null) throw new ArgumentException("not accepted: " + why);
            string id = bp.Hash().ToString("x16", CultureInfo.InvariantCulture);
            bool added;
            string full = levels.Add(id, bp.Name, bp.Side ? "side" : "box", who, bp.ToText(), proof.ToText(), DateTime.UtcNow, out added);
            if (full != null) throw new InvalidOperationException("not accepted: " + full);
            if (added) Console.WriteLine("level uploaded: " + id + " '" + bp.Name + "' by " + who);
            await ctx.Response.WriteAsync("ok " + id);
            return;
        }
        if (path == "/levels" && method == "GET")
        {
            string me = null;
            try { me = IdentityOf(ctx); } catch (ArgumentException) { }   // 列表谁都能看：身份不对只是不标“mine”
            var sb = new StringBuilder();
            // 单人最快用时舍到 0.1 秒（不四舍五入），和对局里顶部的通关用时一样
            foreach (var e in levels.List())
                sb.Append(e.Id).Append('\t').Append(e.Kind).Append('\t').Append(me != null && e.Owner == me ? "mine" : "-").Append('\t').Append(e.Name)
                  .Append('\t').Append(e.Plays).Append('\t').Append(e.Clears).Append('\t').Append(e.Likes).Append('\t').Append(e.BestSec < 0 ? "-" : (Math.Floor(e.BestSec * 10.0) / 10.0).ToString("0.0", CultureInfo.InvariantCulture))
                  .Append('\t').Append(!testData ? "" : e.Native ? "native" : "-").Append('\n');   // 给不给土著堡垒用（STN-R149）：不是测试服务器就空着，客户端不出按钮
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (path.Length <= 8) { await Say(ctx, 405, "GET or POST /levels, GET or DELETE /levels/<id>, POST /levels/<id>/like, /play or /clear, POST /levels/<id>/native?on="); return; }
        if (path.EndsWith("/like", StringComparison.Ordinal) && method == "POST")
        {
            string who = await Who(ctx, "liking");
            if (who == null) return;
            string why = levels.Like(path.Substring(8, path.Length - 8 - 5), who);
            if (why != null) { await Say(ctx, 403, why); return; }
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (path.EndsWith("/play", StringComparison.Ordinal) && method == "POST")
        {
            // 在本机开始玩这一关（STN-R157）：游玩次数加一，和进服务器的房间一样算
            string who = await Who(ctx, "playing");
            if (who == null) return;
            string id = path.Substring(8, path.Length - 8 - 5);
            if (levels.Blueprint(id) == null) { await Say(ctx, 404, "no such level"); return; }
            if (!accounts.Allow("play:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many attempts, wait a minute"); return; }
            levels.AddPlay(id);
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (path.EndsWith("/clear", StringComparison.Ordinal) && method == "POST")
        {
            // 在本机走到了终点（STN-R157）：正文是录像。用服务器存着的那一关重放一遍，认了才记；用时也是重放出来的，不听客户端说
            string who = await Who(ctx, "reporting a clear");
            if (who == null) return;
            string id = path.Substring(8, path.Length - 8 - 6), level = levels.Blueprint(id);
            if (level == null) { await Say(ctx, 404, "no such level"); return; }
            string text = await Body(ctx, LevelUpload.MaxChars, "the recording is too large");
            if (text == null) return;
            if (!accounts.Allow("clear:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many attempts, wait a minute"); return; }
            LevelProof proof; float sec; string why;
            if (!LevelChallenge.Judge(LevelBlueprint.Parse(level), text, out proof, out sec, out why)) { await Say(ctx, 403, "the clear does not count: " + why); return; }
            string run = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(proof.ToText()))).ToLowerInvariant();
            bool best = levels.AddRun(id, who, run, sec);
            if (best) Console.WriteLine("level " + id + ": new solo best " + sec.ToString("0.0", CultureInfo.InvariantCulture) + " s by " + who + " (played on their own device)");
            await ctx.Response.WriteAsync("ok " + sec.ToString("0.000", CultureInfo.InvariantCulture) + (best ? " best" : ""));
            return;
        }
        if (path.EndsWith("/native", StringComparison.Ordinal) && method == "POST")
        {
            // 自己传的一关给土著堡垒用、收回（on=1、0；STN-R149.1）：搭正式关卡用的，只有带测试数据开的服务器有
            NeedTestData();
            string who = await Who(ctx, "marking a level");
            if (who == null) return;
            string id = path.Substring(8, path.Length - 8 - 7); bool on = QueryLong(ctx.Request.Query, "on") != 0;
            string text = levels.Blueprint(id), why = text == null ? "there is no such level" : on ? NativeLevels.Problem(LevelBlueprint.Parse(text)) : null;
            why = why ?? levels.SetNative(id, who, on);
            if (why != null) { await Say(ctx, 403, why); return; }
            Console.WriteLine("level " + id + (on ? " is now used by native fortresses" : " is no longer used by native fortresses"));
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (method == "DELETE")
        {
            string who = await Who(ctx, "deleting");
            if (who == null) return;
            string why = levels.Delete(path.Substring(8), who);
            if (why != null) { await Say(ctx, 403, why); return; }
            Console.WriteLine("level deleted: " + path.Substring(8) + " by " + who);
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (method == "GET")
        {
            string text = levels.Blueprint(path.Substring(8));
            if (text == null) { await Say(ctx, 404, "no such level"); return; }
            await ctx.Response.WriteAsync(text);
            return;
        }
        await Say(ctx, 405, "GET or POST /levels, GET or DELETE /levels/<id>, POST /levels/<id>/like, /play or /clear, POST /levels/<id>/native?on=");
    }
}
