// 殖民星球上的产区归属与占领登记（STN-R51）：
//   无主产区不能直接占领——在运输船旁边向空间站登记（POST /colony/claim?planet=&number=），通过了才开占领的那一局 PvE（mode=claim&planet=&number=）；
//   空地：打死首领或守到时间到算占领成功（ARC-R322 的那种没有堡垒的 PvE），这一号产区归登记的人，当场建的那一座留在上面（TPL-R04、R37）；
//   立着土著堡垒的：拿下土著堡垒算占领成功（TPL-R04、R55），土著的建筑（打毁的是废墟、渗透的照原样）和当场建的合成一座留在上面，都归他；

//   别人正在占领时再来登记的人收到“已经被其他玩家申请占领”；正在那里游历的人由客户端按 GET /colony 的回答通知并送回星球上空（WLD-68）。
// GET /colony/outlines?planet=：这颗星球的堡垒轮廓记录（Outlines.cs）。
// GET /colony：这颗星球的文明等级、哪几号有主人（mine 或 other；按得到的先后排，自己的第一个就是默认的那一个）、哪几号正在被占领（mine 或 other）。
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Sim.Net;

static partial class Program
{
    sealed class PendingClaim { public string Who; public long AtMs; }
    /// <summary>登记通过、占领的那一局还没开起来的（号数 → 谁）；开起来以后看房间（Room.ClaimSlot）。由 gate 保护。</summary>
    static readonly Dictionary<ZoneId, PendingClaim> pendingClaims = new Dictionary<ZoneId, PendingClaim>();
    const int ClaimStartSec = 60;   // 登记通过以后这么久还没开打，登记作废（占位）

    /// <summary>这一号正在被谁占领（登记了还没作废，或者占领的那一局开着）；没有返回 null。调用的人拿着 gate。</summary>
    static string ClaimerOf(ZoneId slot)
    {
        foreach (var room in rooms) if (room.ClaimSlot == slot) return room.ClaimBy;
        PendingClaim p;
        if (!pendingClaims.TryGetValue(slot, out p)) return null;
        if (Environment.TickCount64 - p.AtMs > ClaimStartSec * 1000L) { pendingClaims.Remove(slot); return null; }
        return p.Who;
    }

    // POST 回的都是一个词，客户端按它说话；办不成抛 InvalidOperationException（回 409 加那个词）
    static readonly Dictionary<string, Post> colonyPosts = new Dictionary<string, Post>
    {
        // 登记占领（STN-R51）：ok 登记通过；yours 已经是你的；owned 有主人；claiming 别人正在占领。
        // 立着土著堡垒的也能登记：那一局玩家是进攻方（TPL-R03、R04、R55；V0.27.6 第六十五节第五步放开）
        { "/colony/claim", (who, q) =>
            {
                var slot = ColonyZoneOf(q);
                if (ColonyWorld.IsPlaceholder(slot)) throw new InvalidOperationException("owned");
                string owner = estates.ColonyOwner(slot);
                if (owner != null) throw new InvalidOperationException(owner == who ? "yours" : "owned");
                lock (gate)
                {
                    string by = ClaimerOf(slot);
                    if (by != null && by != who) throw new InvalidOperationException("claiming");
                    pendingClaims[slot] = new PendingClaim { Who = who, AtMs = Environment.TickCount64 };
                }
                Console.WriteLine("colony: " + who + " registered to claim zone " + slot);
                return "ok";
            } },
        // 打赢产区 PvP、接管以后放弃（旧档 D-W10）：只有刚接管的队长、在 PvpAbandonSec 秒以内。abandoned 放弃了；late 过了时限或者不是你刚接管的
        { "/colony/pvp-abandon", (who, q) =>
            {
                var slot = ColonyZoneOf(q);
                PvpTake t;
                if (!pvpTaken.TryGetValue(slot, out t) || t.Who != who || Environment.TickCount64 - t.AtMs > PvpAbandonSec * 1000L) throw new InvalidOperationException("late");
                pvpTaken.TryRemove(slot, out t);
                if (!estates.Abandon(slot, who)) throw new InvalidOperationException("late");
                Console.WriteLine("pvp: " + who + " gave up zone " + slot + ": it has no owner now");
                return "abandoned";
            } },
        // 测试用（--test-data；TPL-R87“生成一个其他玩家的产区就行了”）：给一个假想的别的玩家一块产区、立上内置的那一座堡垒，产区 PvP 拿它当进攻的对象。已经有了就不再生成；回的是“星球:编号”
        { "/colony/test-rival", (who, q) => { NeedTestData(); return TestRivalZone().ToString(); } },
    };

    static async Task ColonyApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the colony");
        if (who == null) return;
        string method = ctx.Request.Method;
        if (path == "/colony" && method == "GET")
        {
            var sb = new StringBuilder();
            // 一行一条：planet 星球 level 等级；zone 星球 编号 mine|other；claiming 星球 编号 mine|other
            for (int p = 0; p < ColonyWorld.Planets.Length; p++) sb.Append("planet ").Append(ColonyWorld.Planets[p]).Append(" level ").Append(ColonyWorld.CivLevelOf(p)).Append('\n');
            foreach (var z in estates.ColonyOwners())
            {
                sb.Append("zone ").Append(z.Planet).Append(' ').Append(z.Number).Append(z.Owner == who ? " mine\n" : " other\n");
                // 封闭阶段（WLD-106）：多一行 closed 星球 编号 还有几小时（向上取整），客户端在面板上标出来
                if (z.ClosedUntil > estates.Clock()) sb.Append("closed ").Append(z.Planet).Append(' ').Append(z.Number).Append(' ').Append((int)Math.Ceiling((z.ClosedUntil - estates.Clock()).TotalHours)).Append('\n');
            }
            lock (gate)
                foreach (var z in ColonyWorld.All())
                {
                    string by = ClaimerOf(z);
                    if (by != null) sb.Append("claiming ").Append(z.PlanetName).Append(' ').Append(z.Number).Append(by == who ? " mine\n" : " other\n");
                }
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (path == "/colony/outlines" && method == "GET")
        {
            // 这颗星球的堡垒轮廓记录（Outlines.cs，每 5 分钟更新一次）：一行一个有主人的产区“编号 轮廓文字”
            int planet = ColonyWorld.PlanetIndex(ctx.Request.Query["planet"].ToString());
            if (planet < 0) { await Say(ctx, 400, "planet= must be one of " + string.Join(", ", ColonyWorld.Planets)); return; }
            await ctx.Response.WriteAsync(OutlinesOf(planet));
            return;
        }
        await Posts(ctx, path, who, colonyPosts, "GET /colony, GET /colony/outlines?planet=");
    }

    /// <summary>封闭阶段（WLD-106）里的产区开不了产区 PvP。</summary>
    static void CheckPvpOpen(ZoneId slot)
    {
        if (slot.Valid && estates.PvpClosed(slot)) throw new ArgumentException("closed after changing hands: zone " + slot + " cannot be attacked or defended until " + estates.ClosedUntil(slot).ToString("u", CultureInfo.InvariantCulture));
    }

    // ---- 产区 PvP 的结算（V0.27.6 第一百零九节；TPL-R12 确认第 3 条“先只记输赢和产权归谁”）----
    sealed class PvpTake { public string Who; public long AtMs; }
    /// <summary>刚打赢、接管了产区的队长：这一段时间里可以放弃接管（产区变成无主，旧档 D-W10）。</summary>
    static readonly ConcurrentDictionary<ZoneId, PvpTake> pvpTaken = new ConcurrentDictionary<ZoneId, PvpTake>();
    const int PvpAbandonSec = 300;   // 占位：打赢以后多久以内可以放弃接管

    /// <summary>
    /// 产区 PvP 的房间打完时：实际损伤存回这一号产区（不论输赢，D-G10）；进攻方赢了并且队长是真人（captain 不是 null）——产权当场交给队长，
    /// 之后 PvpAbandonSec 秒里他可以放弃接管。captain 是 null：进攻的是代打（测试期“让代打来打我的产区”），打赢了也不接管，只存损伤。
    /// 内置的那一座（slot 不是哪一号产区）：什么都不存。
    /// </summary>
    static void HookPvpSettle(ArenaHost h, ZoneId slot, string layoutAtStart, string captain, string rosterOwner)
    {
        h.PveSettled = settled =>
        {
            SettlePvpRoster(h, rosterOwner);   // 先结机器人：用掉的修理包、退出本局的（RobotsApi.cs）；队长押着的仓库放开
            if (!slot.Valid) { Console.WriteLine("pvp: built-in fortress: " + (settled.DefendersWon ? "the defenders held" : "the attackers won") + " (nothing to save)"); return; }
            bool take = !settled.DefendersWon && captain != null;
            // 换主人时还给原主人的素材：留在产区上的机器人和载具拆掉全还（TPL-R96），加上建筑价值的 80%（TakeoverRefund，TPL-R145）
            string old = estates.SettlePvp(slot, layoutAtStart, settled.BuildingHealth, take ? captain : null, take ? TakeoverBack(estates.Kept(slot), layoutAtStart) : null);
            if (take && old != null) pvpTaken[slot] = new PvpTake { Who = captain, AtMs = Environment.TickCount64 };
            Console.WriteLine("pvp: zone " + slot + ": " + (settled.DefendersWon ? "the defenders held; " + old + " keeps it" : take ? "the attackers won; " + captain + " takes it from " + old : "the attackers (bots) won; " + old + " keeps it") + "; damage saved");
        };
    }

    /// <summary>
    /// 双船、小队的房间打完时（TPL-R124、R125、R131）：没有产区、没有产权变化、没有封闭阶段——只照产区 PvP 结队长带进去的机器人（用掉的修理包扣掉、被打掉的要维修）。
    /// 输赢和每个玩家的数据在客户端的结算面板上（快照里本来就有），服务器这里不存。
    /// </summary>
    static void HookDualShipSettle(ArenaHost h, string rosterOwner)
    {
        h.PveSettled = settled =>
        {
            SettlePvpRoster(h, rosterOwner);
            Console.WriteLine(h.Rules.Name + ": " + (h.Sim.Winner < 0 ? "a draw" : "side " + h.Sim.Winner + " won") + " (no zone, nothing else to save)");
        };
    }

    /// <summary>产区换主人时一共还给原主人多少素材：拆掉的机器人和载具（DismantleValue）加上建筑价值的 80%（PartCost.TakeoverRefund）。蓝图读不了的那一份不算。</summary>
    static int[] TakeoverBack(ZoneKeeps kept, string layout)
    {
        int[] back = DismantleValue(kept);
        if (string.IsNullOrEmpty(layout)) return back;
        int[] built;
        try { built = PartCost.TakeoverRefund(Blueprint.Parse(layout), MatchRuleSet.Create("pve-zone")); }
        catch (Exception e) when (ArenaHost.Unreadable(e)) { Console.WriteLine("pvp: the fortress of the zone that changed hands cannot be read (" + e.Message + "): nothing refunded for its buildings"); return back; }
        for (int m = 0; m < back.Length; m++) back[m] += built[m];
        return back;
    }

    /// <summary>
    /// 留在产区上的机器人和载具拆掉值多少素材（按素材的序号；TPL-R96：产区换主人时拆掉、素材还给原主人）：和造它们时收的是同一张价目
    /// （Simulation.RobotCost、MatchRuleSet.VehicleCost，主动 PvE 的规则）。读不了的蓝图不算。
    /// </summary>
    static int[] DismantleValue(ZoneKeeps kept)
    {
        var rules = MatchRuleSet.Create("pve-zone");
        var sum = new int[rules.Materials.Length];
        int[] robot = Simulation.RobotCost(rules);
        for (int m = 0; m < sum.Length; m++) sum[m] = robot[m] * kept.Robots.Length;
        foreach (string text in kept.Vehicles)
        {
            int[] cost;
            try { cost = rules.VehicleCost(Blueprint.Parse(text)); }
            catch (Exception e) when (ArenaHost.Unreadable(e)) { Console.WriteLine("pvp: a vehicle kept on the zone cannot be read (" + e.Message + "): nothing refunded for it"); continue; }
            for (int m = 0; m < sum.Length; m++) sum[m] += cost[m];
        }
        return sum;
    }

    /// <summary>测试用的“别的玩家”（TPL-R87）：他名下的产区是产区 PvP 测试期进攻的对象。不是真人，登录不了。</summary>
    const string TestRival = "test:rival";

    /// <summary>
    /// 测试用的别人的产区：TestRival 名下已经有就用它；没有就挑木卫三上第一块无主、不是占位、没有土著堡垒、没人正在占领的，
    /// 把内置的那一座堡垒（Blueprints.Fort：主动 PvE 默认的那一座）用玩家落地的同一段代码（ZoneFort.Place）落在出生点，记到他名下。
    /// </summary>
    static ZoneId TestRivalZone()
    {
        var have = estates.ZonesOf(TestRival);
        if (have.Count > 0) return have[0].Slot;
        foreach (var slot in ColonyWorld.All())
        {
            if (ColonyWorld.IsPlaceholder(slot) || ColonyWorld.IsNative(slot) || estates.ColonyOwner(slot) != null) continue;
            lock (gate) if (ClaimerOf(slot) != null) continue;
            var rules = ZoneState.Rules(ColonyWorld.LandformOf(slot), ColonyWorld.SeedOf(slot));
            Vec2 at = Terrain.LandformSpawn(rules.Landform, rules.ArenaSize, rules.TerrainSeed, rules.Land);
            var p = ZoneFort.Place(null, Blueprints.Fort(MatchRuleSet.Create("pve-zone").Pve.Fort), at.X, at.Z, 0, true, rules, ZoneFort.Ground(rules));
            if (!p.Valid) continue;   // 这块地放不下（水、崖）：换下一块
            estates.Claim(slot, TestRival, p.Result.ToText());
            Console.WriteLine("colony: test rival zone " + slot + " made (" + p.Result.Parts.Length + " parts)");
            return slot;
        }
        throw new InvalidOperationException("no free zone could take the test rival's fortress");
    }

    /// <summary>mode=claim 的房间：只有登记通过的那个人开得起来。调用的人拿着 gate。</summary>
    static void CheckClaim(ZoneId slot, string who)
    {
        if (who == null) throw new ArgumentException("mode=claim needs who you are: log in first");
        string by = ClaimerOf(slot);
        if (by != who) throw new ArgumentException(by == null ? "register with the station first (POST /colony/claim): zone " + slot + " is not registered to you" : "zone " + slot + " is being claimed by another player");
    }

    /// <summary>占领的那一局开起来了：登记换成房间；打赢了这一号归他（结算时，AddRoom 里的 PveSettled → EstateStore.Settle 的 claimBy）。</summary>
    static void HookClaim(Room room, ZoneId slot, string who)
    {
        room.ClaimSlot = slot; room.ClaimBy = who; room.Host.ClaimerKey = who;   // 这一局里登记占领的人按地主算：仓库押到打完（TPL-R75）
        pendingClaims.Remove(slot);
    }
}
