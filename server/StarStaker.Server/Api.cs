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
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/exchange", ExchangeApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/zone", ZoneApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/colony", ColonyApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/robots", RobotsApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/vehicles", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/forts", BlueprintApi),
        new KeyValuePair<string, Func<HttpContext, string, Task>>("/levels", LevelApi),
    };

    // ---- 共用的小件 ----

    static Task Say(HttpContext ctx, int status, string text) { ctx.Response.StatusCode = status; return ctx.Response.WriteAsync(text); }

    /// <summary>这件事要知道是谁（player=... 或 token=...）：没带就回 401（what 是这件事的说法，比如 “saving”），返回 null。</summary>
    static async Task<string> Who(HttpContext ctx, string what)
    {
        string who = IdentityOf(ctx.Request.Query);
        if (who == null) await Say(ctx, 401, what + " needs who you are: player=... or token=...");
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

    /// <summary>测试用的接口（/zone/test-materials、/exchange/test-data）只在带 --test-data 启动时有。</summary>
    static void NeedTestData() { if (!testData) throw new InvalidOperationException("test data is off: start the server with --test-data"); }

    // ---- 交易所（ARC-R339、R340）：接口先做好，用测试数据跑通（ARC-R342）；大厅里还没有买卖的界面 ----

    // 测试数据（ARC-R342，占位）：点一次给多少货币；测试卖家每种素材挂几笔、每笔几份、各什么价
    const long TestCoinGrant = 1000; const int TestOrderCount = 5; const string TestSeller = "test:market";
    static readonly long[] TestOrderPrices = { 10, 12, 20 };

    static async Task ExchangeApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the exchange");
        if (who == null) return;
        string[] names = MatchRuleSet.Create("pve-zone").Materials;
        string method = ctx.Request.Method;
        if (path == "/exchange" && method == "GET")
        {
            var sb = new StringBuilder();
            foreach (var o in estates.Book()) sb.Append("order ").Append(o.Id).Append(' ').Append(names[o.Material]).Append(' ').Append(o.Count).Append(' ').Append(o.Price).Append(' ').Append(o.Seller == who ? "mine" : "other").Append('\n');
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (method != "POST" || (path != "/exchange/sell" && path != "/exchange/buy" && path != "/exchange/cancel" && path != "/exchange/test-data"))
        {
            await Say(ctx, 405, "GET /exchange, or POST /exchange/sell, /exchange/buy, /exchange/cancel, /exchange/test-data");
            return;
        }
        if (path == "/exchange/test-data")
        {
            // 给自己加货币；一个测试卖家每种素材挂三笔，价钱从低到高
            NeedTestData();
            estates.AddCoins(who, TestCoinGrant);
            for (int m = 0; m < names.Length; m++) foreach (long price in TestOrderPrices) estates.SeedOrder(TestSeller, m, TestOrderCount, price);
            await ctx.Response.WriteAsync(ZoneOf(who).ToText());
            return;
        }
        if (path == "/exchange/cancel") { estates.Cancel(who, QueryLong(ctx.Request.Query, "id")); await ctx.Response.WriteAsync("cancelled"); return; }
        int material = Array.IndexOf(names, ctx.Request.Query.ContainsKey("material") ? ctx.Request.Query["material"].ToString() : "");
        if (material < 0) throw new ArgumentException("material must be one of " + string.Join(", ", names));
        int count = (int)QueryLong(ctx.Request.Query, "count");
        if (path == "/exchange/sell") { await ctx.Response.WriteAsync("ok " + estates.Sell(who, material, count, QueryLong(ctx.Request.Query, "price"))); return; }
        long cost; int got = estates.Buy(who, material, count, out cost);
        await ctx.Response.WriteAsync("bought " + got + " for " + cost);
    }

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
                var seen = EstateStore.State(estates.Seen(who, slot));
                seen.Mine = false;
                return seen;
            }
        }
        return EstateStore.State(estates.Get(who, slot));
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
        // 局外维修（ARC-R330 大厅里点“维修”）、切换自动维修（切成自动时立刻修一次）、测试用的素材（ARC-R331）
        if (method == "POST" && (path == "/zone/repair" || path == "/zone/autorepair" || path == "/zone/test-materials"))
        {
            if (path == "/zone/test-materials") NeedTestData();
            string on = ctx.Request.Query.ContainsKey("on") ? ctx.Request.Query["on"].ToString() : null;
            if (path == "/zone/autorepair" && on != "1" && on != "0") throw new ArgumentException("autorepair takes on=1 or on=0");
            var after = estates.Change(who, z =>
            {
                if (path == "/zone/repair" || on == "1") WarehouseLocks.CheckFree(who);   // 局外维修从仓库扣：仓库押在对局里时不行（TPL-R59）；在结算的那把锁里问
                if (path == "/zone/test-materials") for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += TestMaterialGrant;
                if (path == "/zone/autorepair") z.AutoRepair = on == "1";
                if (path == "/zone/repair" || z.AutoRepair) estates.Repair(z);   // 素材不够的先去交易所买（ARC-R339）
                return true;
            }, slot);
            await ctx.Response.WriteAsync(EstateStore.State(after).ToText());
            return;
        }
        await Say(ctx, 405, "GET /zone, or POST /zone/place, /zone/repair, /zone/autorepair, /zone/test-materials (each takes planet= and number= for which of your zones; without them, your first)");
    }

    /// <summary>
    /// 落地（ARC-R314 至 R318）：按存着的产区、选的那一座、位置与转角算出落完的样子和价钱（与客户端预览同一个 ZoneFort.Place），按产区的规矩查，再从仓库扣（多退少补）。
    /// 不合规矩抛 ArgumentException；素材不够抛 InvalidOperationException（说清每种差多少）。成功返回新的产区（ZoneState 的写法）。
    /// </summary>
    static string PlaceInZone(string who, IQueryCollection q)
    {
        foreach (string k in q.Keys) if (k != "player" && k != "token" && k != "fort" && k != "x" && k != "z" && k != "turn" && k != "mode" && k != "planet" && k != "number") throw new ArgumentException("unknown option '" + k + "'");
        foreach (string k in new[] { "fort", "x", "z", "turn", "mode" }) if (!q.ContainsKey(k)) throw new ArgumentException("missing " + k + "=");
        string mode = q["mode"].ToString();
        if (mode != "replace" && mode != "add") throw new ArgumentException("mode= is replace (the whole fortress) or add (build inside it)");
        // 对局进行中不能落地（ARC-R336，用户 2026-12-14）：打完或都退出以后才能
        var zone = ZoneOf(who, SlotIn(q));
        if (!zone.Slot.Valid) throw new InvalidOperationException("you have no zone yet: claim an unowned zone on a planet first");
        lock (gate) foreach (var room in rooms) if (room.Landlord == who && room.ZoneSlot == zone.Slot && room.ZoneLayout != null && !room.Host.Sim.Ended && room.Host.SessionCount + room.Host.ParkedCount > 0) throw new InvalidOperationException("a match is being fought in your zone: place after it ends");
        string text = forts.Usable(q["fort"].ToString(), who);   // 自己存的不合规的也能拿来加建（落完的那一座照样要合规，TPL-R53）
        if (text == null) throw new ArgumentException("there is no saved fortress '" + q["fort"] + "'");
        float x = FloatText.Parse(q["x"].ToString(), "x"), z = FloatText.Parse(q["z"].ToString(), "z");
        int turn;
        if (!int.TryParse(q["turn"].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out turn)) throw new ArgumentException("turn= is a whole number of quarter turns");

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
        int[] shortBy = estates.Spend(who, p.Pay, before, after, health, zone.Slot);
        if (shortBy != null)
        {
            var need = new List<string>();
            for (int m = 0; m < shortBy.Length; m++) if (shortBy[m] > 0) need.Add(shortBy[m] + " more " + rules.Materials[m]);
            throw new InvalidOperationException("not enough materials in your warehouse: " + string.Join(", ", need.ToArray()));
        }
        Console.WriteLine("zone " + zone.Slot + " of " + who + ": placed '" + q["fort"] + "' (" + mode + "), +" + p.Added + " parts, -" + p.Removed + " parts");
        return ZoneOf(who, zone.Slot).ToText();
    }

    // ---- 玩家的载具（ARC-R249）与堡垒（ARC-R299、R303）：同一段存取，只是验证不同（VehicleSpec、FortSpec） ----

    static async Task BlueprintApi(HttpContext ctx, string path)
    {
        bool fortress = path.StartsWith("/forts", StringComparison.Ordinal);
        var store = fortress ? forts : vehicles;
        string noun = fortress ? "fortress" : "vehicle", root = fortress ? "/forts" : "/vehicles", method = ctx.Request.Method;
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        if (path == root && method == "GET")
        {
            // 自己存过的：一行一份，编号、名字
            string who = await Who(ctx, "listing");
            if (who == null) return;
            var sb = new StringBuilder();
            foreach (var e in store.ListOf(who)) sb.Append(e.Id).Append('\t').Append(e.Name).Append(e.Complete ? "" : "\tincomplete").Append('\n');   // 不合规的（只有自己用得了，TPL-R53）后面多一列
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
            Blueprint bp;
            try { bp = Blueprint.Parse(text); }
            catch (FormatException e) { throw new FormatException("not accepted: " + e.Message); }
            // 零件都是目录里的、尺寸对（ARC-R248）：不合的存不了；再按载具或堡垒的规矩查（建筑挂的关卡在不在、外墙配横版、设施配箱庭，ARC-R14）：
            // 不合规矩的照样存，只是不能分享（TPL-R53：“编辑器里存的蓝图必须合规，不合规的可以保存但不能分享”）
            var bad = VehicleEditor.CatalogueProblems(bp, fortress);
            if (bad.Count > 0) throw new ArgumentException("not accepted: " + string.Join("; ", bad));
            var problems = VehicleEditor.UploadProblems(bp, fortress, MatchRuleSet.Create(fortress ? "pve-zone" : "vehicle-yard"), FindLevel);
            string id = store.NewId();   // 每存一次一份，不按内容去重（TPL-R60）
            bool added;
            string full = store.Add(id, bp.Name, who, bp.ToText(), DateTime.UtcNow, out added, problems.Count == 0);
            if (full != null) throw new InvalidOperationException("not accepted: " + full);
            if (added) Console.WriteLine(noun + " saved: " + id + " '" + bp.Name + "' by " + who + (problems.Count == 0 ? "" : " (incomplete: not shared)"));
            await ctx.Response.WriteAsync("ok " + id + (problems.Count == 0 ? "" : "\nincomplete: " + string.Join("; ", problems)));   // 第一行是编号；不合规的第二行说缺什么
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
        if (path.Length > root.Length + 1 && method == "GET")
        {
            // 带了身份的：自己存的不合规的也拿得到；别的只拿得到分享出来的（合规的，TPL-R53）
            string asker = IdentityOf(ctx.Request.Query);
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
            try { me = IdentityOf(ctx.Request.Query); } catch (ArgumentException) { }   // 列表谁都能看：身份不对只是不标“mine”
            var sb = new StringBuilder();
            // 单人最快用时舍到 0.1 秒（不四舍五入），和对局里顶部的通关用时一样
            foreach (var e in levels.List())
                sb.Append(e.Id).Append('\t').Append(e.Kind).Append('\t').Append(me != null && e.Owner == me ? "mine" : "-").Append('\t').Append(e.Name)
                  .Append('\t').Append(e.Plays).Append('\t').Append(e.Clears).Append('\t').Append(e.Likes).Append('\t').Append(e.BestSec < 0 ? "-" : (Math.Floor(e.BestSec * 10.0) / 10.0).ToString("0.0", CultureInfo.InvariantCulture)).Append('\n');
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (path.Length <= 8) { await Say(ctx, 405, "GET or POST /levels, GET or DELETE /levels/<id>, POST /levels/<id>/like"); return; }
        if (path.EndsWith("/like", StringComparison.Ordinal) && method == "POST")
        {
            string who = await Who(ctx, "liking");
            if (who == null) return;
            string why = levels.Like(path.Substring(8, path.Length - 8 - 5), who);
            if (why != null) { await Say(ctx, 403, why); return; }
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
        await Say(ctx, 405, "GET or POST /levels, GET or DELETE /levels/<id>, POST /levels/<id>/like");
    }
}
