// PvP 机器人的接口（V0.27.6 第一百一十四节；规矩和价目在 RobotForge，存档在 EstateStore 的 Robots.cs）：空间站的机器人制造中心用。
//   GET  /robots                          头一行是仓库里的素材数（materials 后面按素材表的顺序），第二行 kits 加仓库里的修理包数，然后一行一台：
//                                         robot 编号 兵种 能不能用(1/0) 强化用的部位材料(-1 没有) 肉鸽维度(-1 没有) 主武器(- 没有) 强化词条(- 没有)
//   POST /robots/make                     造一台永久机器人（随机近战或远程，TPL-R104）
//   POST /robots/enhance?id=&material=    强化一台（material 是首领部位材料的名字）
//   POST /robots/kit                      买一个修理包放进仓库（开局前编组时装到机器人身上，一台一局一个，TPL-R102）
//   POST /robots/repair?id=               局外维修
//   POST /robots/dismantle?id=            拆解，退回强化用的那份部位材料
// 改动都回最新的整张列表。仓库押在对局里的时候不能动（TPL-R59，和局外维修产区同一条）。
using System;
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
        return sb.ToString();
    }

    static async Task RobotsApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the robot workshop");
        if (who == null) return;
        var q = ctx.Request.Query; string method = ctx.Request.Method;
        if (path == "/robots" && method == "GET") { await ctx.Response.WriteAsync(RobotList(who)); return; }
        if (method != "POST") { await Say(ctx, 405, "GET /robots, or POST /robots/make, enhance, kit, repair, dismantle"); return; }
        WarehouseLocks.CheckFree(who);
        if (path == "/robots/make") estates.MakeRobot(who, Environment.TickCount ^ who.GetHashCode());
        else if (path == "/robots/enhance")
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            int material = Array.IndexOf(names, q["material"].ToString());
            if (material < 0) throw new ArgumentException("material must be one of " + string.Join(", ", names));
            estates.EnhanceRobot(who, QueryLong(q, "id"), material, Environment.TickCount ^ (int)QueryLong(q, "id") * 7919);
        }
        else if (path == "/robots/kit") estates.BuyRepairKit(who);
        else if (path == "/robots/repair") estates.RepairRobot(who, QueryLong(q, "id"));
        else if (path == "/robots/dismantle") estates.DismantleRobot(who, QueryLong(q, "id"));
        else { await Say(ctx, 404, "no such robot action"); return; }
        await ctx.Response.WriteAsync(RobotList(who));
    }

    /// <summary>
    /// 产区 PvP 开房间时交双方的机器人名单（V0.27.6 第一百一十六、一百一十九节）：真人一方用开房间的人（队长）排进运兵舱的那些（地址里 robots=编号,编号…，
    /// 第 n 个就是第 n 个位置、每 10 个是一个运兵舱，空着不写的位置是临时机器人；
    /// 没写就是不带）——必须是他的、还有使用资格；kits=编号,编号… 是其中装了修理包的那几台（一台一个，TPL-R102），仓库里的修理包要够数。
    /// 代打一方照对手档案带（老手、满配带强化机器人）。返回队长是谁（没带是 null），打完结算用。
    /// </summary>
    static string PvpRosters(StarStaker.Sim.Net.ArenaHost h, IQueryCollection q, OpponentProfile foe, int seed)
    {
        int mine = h.PvpHumanSide, theirs = mine == h.Rules.Pve.Defenders ? h.Rules.Pve.Attackers : h.Rules.Pve.Defenders;
        bool pods = h.Rules.Factions[mine].HasPods;   // 小队没有运兵舱：两边都不带机器人
        if (pods && foe.EnhancedRobots > 0) h.Sim.SetRoster(theirs, OpponentProfiles.Roster(foe, seed));
        string text = q["robots"].ToString();
        if (text.Length == 0) return null;
        if (!pods) throw new ArgumentException("robots= and kits= go with a match that has drop pods; this one has none");
        string who = IdentityOf(q);
        var own = estates.RobotsOf(who); var picked = new System.Collections.Generic.List<ForgedRobot>();
        foreach (string part in text.Split(','))
        {
            if (part.Length == 0) { picked.Add(null); continue; }   // 空位：临时机器人
            long id; if (!long.TryParse(part, out id)) throw new ArgumentException("robots must be robot numbers separated by commas");
            var r = own.Find(x => x.Id == id);
            if (r == null) throw new ArgumentException("you have no robot " + id);
            if (picked.Contains(r)) throw new ArgumentException("robot " + id + " is listed twice");
            picked.Add(r);
        }
        int kits = 0; string kitText = q["kits"].ToString();
        foreach (string part in kitText.Length == 0 ? new string[0] : kitText.Split(','))
        {
            long id; if (!long.TryParse(part, out id)) throw new ArgumentException("kits must be robot numbers separated by commas");
            var r = picked.Find(x => x != null && x.Id == id);
            if (r == null) throw new ArgumentException("robot " + id + " gets a repair kit but is not in robots=");
            if (r.Kits >= RobotForge.MaxKits) throw new ArgumentException("robot " + id + " takes one repair kit a match");
            r.Kits++; kits++;
        }
        int stock = estates.RepairKits(who);
        if (kits > stock) throw new ArgumentException("you put " + kits + " repair kits on your robots but your warehouse holds " + stock);
        h.Sim.SetRoster(mine, picked.ToArray());   // 没有使用资格的、超过额度的在这里被拒绝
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
        Console.WriteLine("pvp: " + owner + " brought " + roster.Length + " robots: " + kits + " repair kits used, " + lost + " need a repair");
    }
}
