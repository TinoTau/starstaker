// 试验箱的接口（设计文档 V0.27.6 第一百七十五节；TPL-R149、R156、R158）。人要在空间站里、站在装备制造中心的试验箱跟前（模拟查，Simulation.TrialKit.cs）。
//   POST /trial/piece?order=             领一件临时装备（TPL-R165：每个部位自己挑）：订单的写法和造装备一样（GearForge.cs 文件头：weapon:rifle、helmet:-、helmet:mine-A、
//                                         necklace:trait:sword、necklace:set:mine-B）。防具 A 档、词条随机；放进背包、当场换到那个部位（TPL-R166：超了属性上限也照换）。
//                                         再发一次就是再领一件。回的是这一件的文本
//   POST /trial/rogue?main=&sec=         手动点肉鸽等级：各是“范围-速度-追踪”三个数（如 6-6-6、5-5-5）
//   GET  /trial/favorites                收藏：一共 GearForge.FavoriteSlots 个编号（TPL-R166），挂着东西的一行一条：“fav 编号 这一身的文本”
//   POST /trial/favorite?slot=           把此刻身上的整套挂在这个编号下（自己的和临时的混着也行；原来挂着的换掉）。回“ok 编号”
//   POST /trial/claim?slot=              领这个编号下的那一身并穿上（自己没有的那几件是临时装备）。回的是这一身的文本
//   POST /trial/unfavorite?slot=         把这个编号清空
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;

static partial class Program
{
    static readonly Dictionary<string, Post> trialPosts = new Dictionary<string, Post>
    {
        { "/trial/piece", (who, q) =>
            {
                string piece = GearForge.RollTrial(q["order"].ToString(), new Rng(NextSeed()));
                TakeTrial(who, piece, null);
                return piece;
            } },
        { "/trial/claim", (who, q) =>
            {
                int slot = (int)QueryLong(q, "slot");
                string fav = slot >= 1 && slot <= GearForge.FavoriteSlots ? estates.FavoritesOf(who)[slot - 1] : null;
                if (fav == null) throw new InvalidOperationException("favourite " + slot + " is empty");
                TakeTrial(who, null, Loadout.Parse(fav));
                return fav;
            } },
        { "/trial/rogue", (who, q) =>
            {
                int[] main = TrialLevels(q["main"].ToString()), secLv = TrialLevels(q["sec"].ToString());
                if (!InStation(who, (host, id) => host.SetTrialRogue(id, main, secLv))) throw new InvalidOperationException("roguelike levels are set at the trial box in the gear forge");
                return "ok";
            } },
        { "/trial/favorite", (who, q) =>
            {
                int slot = (int)QueryLong(q, "slot"); string worn = null;
                InStation(who, (host, id) => { worn = host.WornText(id); return worn != null; });
                if (worn == null) throw new InvalidOperationException("you are not in the station");
                estates.SetFavorite(who, slot, worn);
                return "ok " + slot;
            } },
        { "/trial/unfavorite", (who, q) =>
            {
                if (!estates.ClearFavorite(who, (int)QueryLong(q, "slot"))) throw new InvalidOperationException("that favourite is already empty");
                return "ok";
            } },
    };

    static async Task TrialApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the trial box");
        if (who == null) return;
        if (path == "/trial/favorites" && ctx.Request.Method == "GET")
        {
            var sb = new StringBuilder(); string[] slots = estates.FavoritesOf(who);
            for (int k = 0; k < slots.Length; k++) if (slots[k] != null) sb.Append("fav ").Append(k + 1).Append(' ').Append(slots[k]).Append('\n');
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        await Posts(ctx, path, who, trialPosts, "GET /trial/favorites");
    }

    /// <summary>“范围-速度-追踪”三个数。</summary>
    static int[] TrialLevels(string text)
    {
        string[] f = (text ?? "").Split('-'); var lv = new int[Rog.Dims];
        if (f.Length != Rog.Dims) throw new ArgumentException("levels are written range-speed-tracking, like 6-6-6");
        for (int d = 0; d < Rog.Dims; d++) if (!int.TryParse(f[d], out lv[d]) || lv[d] < 0) throw new ArgumentException("levels are written range-speed-tracking, like 6-6-6");
        return lv;
    }

    /// <summary>这个人此刻在空间站的哪个房间里，就对那里的宿主和他的连接做一件事；返回做成了没有（不在站里是 false）。</summary>
    static bool InStation(string who, Func<ArenaHost, int, bool> act)
    {
        lock (gate)
            foreach (var room in rooms)
                if (room.Host.Rules.StationCage)
                    foreach (var kv in room.Players)
                        if (kv.Value == who) return act(room.Host, kv.Key);
        return false;
    }

    /// <summary>让在站里的这个人领临时装备（一件，或者一整身）；不成报错（不在站里、不在试验箱跟前、背包满了、不合规）。</summary>
    static void TakeTrial(string who, string piece, Loadout kit)
    {
        string why = "you are not in the station";
        if (!InStation(who, (host, id) => host.TakeTrialGear(id, piece, kit, Now, out why) == WearResult.Ok)) throw new InvalidOperationException(why);
    }
}
