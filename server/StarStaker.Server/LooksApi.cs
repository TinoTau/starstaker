// 玩家的“AI 识别的物体”的接口（STN-R128，设计归档 V0.27.5；存在 Looks.cs）。家具绑的就是它们的编号（Furniture.cs 的 furn 行）。
//   GET  /looks             自己有的：一行一个，制表符隔开：编号、名字、三个半边长（米）
//   GET  /looks/编号        随便哪一个（同一种写法）：在别人的产区里画他摆的家具要用
//   POST /looks/test-data   测试用（--test-data）：自己一个都没有时给三个。上传照片、AI 识别还没做
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    static LookStore looks;

    static readonly Dictionary<string, Post> lookPosts = new Dictionary<string, Post>
    {
        { "/looks/test-data", (who, q) =>
            {
                NeedTestData();
                if (looks.ListOf(who).Count == 0)
                {
                    looks.Add(who, "旧沙发（测试）", 1.0, 0.45, 0.45, DateTime.UtcNow);
                    looks.Add(who, "落地灯（测试）", 0.2, 0.9, 0.2, DateTime.UtcNow);
                    looks.Add(who, "大盆栽（测试）", 0.4, 0.6, 0.4, DateTime.UtcNow);
                }
                return LookRows(looks.ListOf(who));
            } },
    };

    static string LookRows(List<LookStore.Entry> list)
    {
        var sb = new StringBuilder();
        foreach (var e in list) sb.Append(e.Id).Append('\t').Append(e.Name.Replace('\t', ' ')).Append('\t').Append(FloatText.Of((float)e.HalfX)).Append('\t').Append(FloatText.Of((float)e.HalfY)).Append('\t').Append(FloatText.Of((float)e.HalfZ)).Append('\n');
        return sb.ToString();
    }

    static async Task LooksApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        if (ctx.Request.Method == "GET" && path.Length > "/looks/".Length)
        {
            var one = looks.Get(path.Substring("/looks/".Length));
            if (one == null) { await Say(ctx, 404, "no such look"); return; }
            await ctx.Response.WriteAsync(LookRows(new List<LookStore.Entry> { one }));
            return;
        }
        string who = await Who(ctx, "your looks");
        if (who == null) return;
        if (path == "/looks" && ctx.Request.Method == "GET") { await ctx.Response.WriteAsync(LookRows(looks.ListOf(who))); return; }
        await Posts(ctx, path, who, lookPosts, "GET /looks");
    }

    static readonly CommandRoomRules RoomRules = MatchRuleSet.Create("pve-zone").Pve.Fort.Command;

    /// <summary>
    /// 这份蓝图归 who 了（存成自己的、落到产区里）：堵着门口的家具移除（STN-R131）；家具上绑着的物体不是他的就取下来，换回占位的样子（STN-R128）。返回取下几件外观。
    /// </summary>
    static int TidyFurniture(Blueprint bp, string who) { Furnishings.ClearDoorways(bp, RoomRules); return Furnishings.KeepLooks(bp.Furniture, id => looks.Owns(who, id)); }

    /// <summary>启动时扫一遍以前存的堡垒蓝图和草稿：堵着门口的家具移除（STN-R131），别的不动。扫过的再扫一遍什么都不变。</summary>
    static void ClearOldDoorways()
    {
        int n = forts.Rewrite(text => { var bp = Blueprint.Parse(text); return Furnishings.ClearDoorways(bp, RoomRules) > 0 ? bp.ToText() : text; });
        if (n > 0) Console.WriteLine("furniture that blocked a doorway was removed from " + n + " saved blueprint(s)");
    }
}
