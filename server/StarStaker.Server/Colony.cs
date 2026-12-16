// 殖民星球上的产区归属与占领登记（STN-R51）：
//   无主产区不能直接占领——在运输船旁边向空间站登记（POST /colony/claim?planet=&number=），通过了才开占领的那一局 PvE（mode=claim&planet=&number=）；
//   打死首领算占领成功（ARC-R322 的那种没有堡垒的 PvE），这一号产区归登记的人，当场建的那一座留在上面（TPL-R04、R37）；
//   别人正在占领时再来登记的人收到“已经被其他玩家申请占领”；正在那里游历的人由客户端按 GET /colony 的回答通知并送回星球上空（WLD-68）。
// GET /colony/outlines?planet=：这颗星球的堡垒轮廓记录（Outlines.cs）。
// GET /colony：这颗星球的文明等级、哪几号有主人（mine 或 other；按得到的先后排，自己的第一个就是默认的那一个）、哪几号正在被占领（mine 或 other）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;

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
            foreach (var z in estates.ColonyOwners()) sb.Append("zone ").Append(z.Planet).Append(' ').Append(z.Number).Append(z.Owner == who ? " mine\n" : " other\n");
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
        if (path == "/colony/claim" && method == "POST")
        {
            var slot = ColonyZoneOf(ctx.Request.Query);
            // 回的是一个词，客户端按它说话：ok 登记通过；yours 已经是你的；owned 有主人；claiming 别人正在占领；native 上面有土著堡垒（进攻着占领的那种对局还没做，TPL-R03、R04）
            if (ColonyWorld.IsNative(slot)) { await Say(ctx, 409, "native"); return; }
            if (ColonyWorld.IsPlaceholder(slot)) { await Say(ctx, 409, "owned"); return; }
            string owner = estates.ColonyOwner(slot);
            if (owner != null) { await Say(ctx, 409, owner == who ? "yours" : "owned"); return; }
            lock (gate)
            {
                string by = ClaimerOf(slot);
                if (by != null && by != who) { ctx.Response.StatusCode = 409; }
                else pendingClaims[slot] = new PendingClaim { Who = who, AtMs = Environment.TickCount64 };
            }
            if (ctx.Response.StatusCode == 409) { await ctx.Response.WriteAsync("claiming"); return; }
            Console.WriteLine("colony: " + who + " registered to claim zone " + slot);
            await ctx.Response.WriteAsync("ok");
            return;
        }
        await Say(ctx, 405, "GET /colony, GET /colony/outlines?planet=, or POST /colony/claim?planet=&number=");
    }

    /// <summary>mode=claim 的房间：只有登记通过的那个人开得起来。调用的人拿着 gate。</summary>
    static void CheckClaim(ZoneId slot, string who)
    {
        if (who == null) throw new ArgumentException("mode=claim needs who you are: player=... or token=...");
        string by = ClaimerOf(slot);
        if (by != who) throw new ArgumentException(by == null ? "register with the station first (POST /colony/claim): zone " + slot + " is not registered to you" : "zone " + slot + " is being claimed by another player");
    }

    /// <summary>占领的那一局开起来了：登记换成房间；打赢了这一号归他。</summary>
    static void HookClaim(Room room, ZoneId slot, string who)
    {
        room.ClaimSlot = slot; room.ClaimBy = who;
        pendingClaims.Remove(slot);
        var settle = room.Host.PveSettled;
        room.Host.PveSettled = settled =>
        {
            settle(settled);   // 各人背包里的照常带回仓库
            if (!settled.DefendersWon) { Console.WriteLine("colony: " + who + " did not take zone " + slot); return; }
            // 当场建的那一座留在产区上，带着打完时的损伤（TPL-R04、R37；还在建的按建成算、血量是当时的；废墟留着；TPL-R41 确认）
            try
            {
                // 还活着的机器人、没坏的载具也留在这一号上，下一局开局就在车间旁边（5f-3，TPL-R37、R41）
                estates.Claim(slot, who, settled.BuiltLayout, settled.BuiltLayout == null ? "" : StarStaker.Telemetry.EstateStore.HealthText(settled.BuiltPartHealth), settled.Kept);
                Console.WriteLine("colony: zone " + slot + " now belongs to " + who + (settled.BuiltLayout == null ? " (nothing built on it)" : " with " + settled.BuiltPartHealth.Length + " parts built on it")
                    + ", " + settled.Kept.Robots.Length + " robots and " + settled.Kept.Vehicles.Length + " vehicles kept");
            }
            catch (InvalidOperationException e) { Console.WriteLine("colony: zone " + slot + " was not given to " + who + ": " + e.Message); }
        };
    }
}
