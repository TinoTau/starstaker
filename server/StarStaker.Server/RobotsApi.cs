// PvP 机器人的接口（V0.27.6 第一百一十四节；规矩和价目在 RobotForge，存档在 EstateStore 的 Robots.cs）：空间站的机器人制造中心用。
//   GET  /robots                          头一行是仓库里的素材数（materials 后面按素材表的顺序），第二行 kits 加仓库里的修理包数，然后一行一台：
//                                         robot 编号 兵种 能不能用(1/0) 强化用的部位材料(-1 没有) 肉鸽维度(-1 没有) 主武器(- 没有) 强化词条(- 没有)
//   POST /robots/make                     造一台永久机器人（随机近战或远程，TPL-R104）
//   POST /robots/enhance?id=&material=    强化一台（material 是首领部位材料的名字）
//   POST /robots/kit                      买一个修理包放进仓库（开局前编组时装到机器人身上，一台一局一个，TPL-R102）
//   POST /robots/repair?id=               局外维修
//   POST /robots/dismantle?id=            拆解，退回强化用的那份部位材料
//   POST /robots/formation?slot=&name=&robots=&kits=   存一套编队（TPL-R138：10 套，slot 0 到 9；robots、kits 的写法同开房间时的名单）
//   POST /robots/formation-name?slot=&name=            只改一套编队的名字
//   POST /robots/formation-pick?slot=                  记下现在用第几套（TPL-R139）；存一套的时候带上 pick= 也行（同一次请求里先存再换）
// GET /robots 在机器人后面再回 10 行：formation 第几套 名字(转义过，空的写 -) 名单(空的写 -) 装修理包的(空的写 -)；最后一行 formation-pick 现在用第几套
// 改动都回最新的整张列表。仓库押在对局里的时候不能动（TPL-R59，和局外维修产区同一条）。
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    static string RobotList(string who)
    {
        var sb = new StringBuilder("materials");
        foreach (int n in estates.Get(who).Materials) sb.Append(' ').Append(n);
        sb.Append("\nkits ").Append(estates.RepairKits(who)).Append('\n');
        foreach (var r in estates.RobotsOf(who))
            sb.Append("robot ").Append(r.Id).Append(' ').Append(r.Kind).Append(' ').Append(r.Usable ? 1 : 0).Append(' ').Append(r.Part).Append(' ').Append(r.Rog).Append(' ')
              .Append(r.Weapon.Length > 0 ? r.Weapon : "-").Append(' ').Append(r.Enhanced ? r.Enhance : "-").Append('\n');
        foreach (var f in estates.FormationsOf(who))
            sb.Append("formation ").Append(f.Slot).Append(' ').Append(f.Name.Length > 0 ? Uri.EscapeDataString(f.Name) : "-").Append(' ')
              .Append(f.Robots.Length > 0 ? EstateStore.JoinIds(f.Robots) : "-").Append(' ').Append(f.Kits.Length > 0 ? EstateStore.JoinIds(f.Kits) : "-").Append('\n');
        sb.Append("formation-pick ").Append(estates.FormationPick(who)).Append('\n');
        return sb.ToString();
    }

    /// <summary>名单的写法：编号用逗号隔开，空着的位置是 0。</summary>
    static long[] IdList(string text, string what)
    {
        if (text.Length == 0) return new long[0];
        string[] parts = text.Split(','); var ids = new long[parts.Length];
        for (int k = 0; k < parts.Length; k++) if (parts[k].Length > 0 && (!long.TryParse(parts[k], out ids[k]) || ids[k] <= 0)) throw new ArgumentException(what + " must be robot numbers separated by commas");
        return ids;
    }

    // 改动都回最新的整张列表（RobotsApi）。编队只是名单，不动仓库：仓库押在对局里的时候也能改；别的押着就不能动（EstateStore 在事务里查，TPL-R59）
    static readonly Dictionary<string, Action<string, IQueryCollection>> robotPosts = new Dictionary<string, Action<string, IQueryCollection>>
    {
        { "/robots/formation", (who, q) =>
            {
                estates.SaveFormation(who, (int)QueryLong(q, "slot"), q["name"].ToString(), IdList(q["robots"].ToString(), "robots"), Array.FindAll(IdList(q["kits"].ToString(), "kits"), id => id != 0));
                if (q.ContainsKey("pick")) estates.PickFormation(who, (int)QueryLong(q, "pick"));
            } },
        { "/robots/formation-name", (who, q) => estates.RenameFormation(who, (int)QueryLong(q, "slot"), q["name"].ToString()) },
        { "/robots/formation-pick", (who, q) => estates.PickFormation(who, (int)QueryLong(q, "slot")) },
        { "/robots/make", (who, q) => estates.MakeRobot(who, NextSeed()) },
        { "/robots/enhance", (who, q) => estates.EnhanceRobot(who, QueryLong(q, "id"), MaterialIn(q), NextSeed()) },
        { "/robots/kit", (who, q) => estates.BuyRepairKit(who) },
        { "/robots/repair", (who, q) => estates.RepairRobot(who, QueryLong(q, "id")) },
        { "/robots/dismantle", (who, q) => estates.DismantleRobot(who, QueryLong(q, "id")) },
    };

    static async Task RobotsApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the robot workshop");
        if (who == null) return;
        Action<string, IQueryCollection> act;
        if (path == "/robots" && ctx.Request.Method == "GET") { await ctx.Response.WriteAsync(RobotList(who)); return; }
        if (ctx.Request.Method != "POST" || !robotPosts.TryGetValue(path, out act)) { await Say(ctx, 405, "GET /robots, or POST " + string.Join(", ", robotPosts.Keys)); return; }
        act(who, ctx.Request.Query);
        await ctx.Response.WriteAsync(RobotList(who));
    }

    /// <summary>
    /// 产区 PvP、双船开房间时交双方的机器人名单（V0.27.6 第一百一十六、一百一十九节）：真人一方用开房间的人（队长）排进运兵舱的那些
    /// （地址里 robots=编号,编号…，写法同编队：第 n 个就是第 n 个位置、每 10 个是一个运兵舱，空着的位置是临时机器人；没写就是不带）；
    /// kits=编号,编号… 是其中装了修理包的那几台。查法和存编队是同一份（EstateStore.RosterFor）。代打一方照对手档案带（老手、满配带强化机器人）。
    /// 带了自己机器人的队长，仓库押到这一局打完（和 PvE 的地主一样，TPL-R59）：不然局里用着这几台、局外又能拆、能卖、拿同一批修理包再开一局。
    /// 返回队长是谁（没带是 null），打完结算用。
    /// </summary>
    static string PvpRosters(StarStaker.Sim.Net.ArenaHost h, IQueryCollection q, string who, OpponentProfile foe, int seed)
    {
        int mine = h.PvpHumanSide, theirs = mine == h.Rules.Pve.Defenders ? h.Rules.Pve.Attackers : h.Rules.Pve.Defenders;
        bool pods = h.Rules.Factions[mine].HasPods;   // 小队没有运兵舱：两边都不带机器人
        if (pods && foe.EnhancedRobots > 0) h.Sim.SetRoster(theirs, OpponentProfiles.Roster(foe, seed));
        string text = q["robots"].ToString();
        if (text.Length == 0) return null;
        if (!pods) throw new ArgumentException("robots= and kits= go with a match that has drop pods; this one has none");
        var picked = estates.RosterFor(who, IdList(text, "robots"), Array.FindAll(IdList(q["kits"].ToString(), "kits"), id => id != 0));
        h.Sim.SetRoster(mine, picked);   // 没有使用资格的、超过额度的在这里被拒绝
        if (!h.HoldWarehouse(who)) throw new InvalidOperationException("your warehouse is in another match right now: finish or leave that match first");
        return who;
    }

    /// <summary>产区 PvP 打完：队长带进去的机器人，用掉的修理包扣掉，退出本局的收回使用资格。</summary>
    static void SettlePvpRoster(StarStaker.Sim.Net.ArenaHost h, string owner)
    {
        if (owner == null) return;
        var roster = h.Sim.RosterOf(h.PvpHumanSide);
        var ids = new long[roster.Length]; var used = new int[roster.Length]; var gone = new bool[roster.Length]; int kits = 0, lost = 0;
        for (int k = 0; k < roster.Length; k++) { if (roster[k] == null) continue; ids[k] = roster[k].Id; used[k] = h.Sim.RosterKitsUsed(h.PvpHumanSide, k); gone[k] = h.Sim.RosterOut(h.PvpHumanSide, k); kits += used[k]; if (gone[k]) lost++; }
        estates.SettleRobots(owner, ids, used, gone);
        h.ReleaseWarehouses();   // 开房间时押住的队长的仓库（PvpRosters）放开
        Console.WriteLine("pvp: " + owner + " brought " + roster.Length + " robots: " + kits + " repair kits used, " + lost + " need a repair");
    }
}
