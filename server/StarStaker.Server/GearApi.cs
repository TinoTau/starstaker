// 装备库的接口（设计文档 V0.27.6 第一百七十节；TPL-R148、R150）：存档在 EstateStore 的 Gear.cs。
//   GET  /gear              第一行“stock expedition-material=几 raid-material=几”（远征材料、远征团本材料各有几个），后面是这个人的每一件装备，一行一件（装备的文本）
//   POST /gear/make?order=        照订单造一件（订单的写法、配方、随机都在模拟包的 GearForge）：从仓库扣素材，造出来的进装备库；人在站里就当场出现在他的仓库里。回的是造出来的那一件的文本
//   POST /gear/dismantle?item=    拆一件（装备的文本）：退首领部位材料。身上穿着的唯一一件、带在背包里的拆不了。回的是“素材名=几份”，逗号隔开（什么都不退是空的）
//                                 装备文本里的加号在查询串里要写成 %2B；写成了加号（到这里变成空格）也认
//   POST /exchange/sell-gear?item=&price=   把一件挂上拍卖行（一件一笔、一口价，PieceMarket.cs）；身上穿着的唯一一件、带在背包里的挂不了。回“ok 挂单号”
//   POST /exchange/buy-gear?order=          买下一件：回“bought gear for 价钱”；人在站里就当场出现在他的仓库里
//   POST /exchange/cancel-gear?order=       撤单：那一件回到自己的装备库（人在站里当场回到仓库）。回“cancelled”
//   POST /gear/test-grant   测试用（--test-data；开服前关）：发一小份装备（EquipRules.TestKit：五种主武器各一把、一套三角雷 A 套），已经有的不再发；回的是这次发了几件
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;

static partial class Program
{
    const int TestGearItems = 5;

    static readonly Dictionary<string, Post> gearPosts = new Dictionary<string, Post>
    {
        { "/gear/make", (who, q) => { string made = estates.MakeGear(who, q["order"].ToString(), NextSeed()); GiveLive(who, made); return made; } },
        { "/gear/dismantle", (who, q) =>
            {
                string item = ItemIn(q);
                int[] back = WithLiveTaken(who, item, "dismantling", () => estates.DismantleGear(who, item));
                var parts = new List<string>();
                for (int m = 0; m < back.Length; m++) if (back[m] > 0) parts.Add(MaterialNames[m] + "=" + back[m]);
                return string.Join(",", parts);
            } },
        { "/gear/test-grant", (who, q) =>
            {
                NeedTestData();
                var added = estates.AddMissingGear(who, EquipRules.TestKit());   // 只有一小份，有了的不再给（TPL-R153）
                foreach (string item in added) GiveLive(who, item);
                // 远征材料、远征团本材料现在打不到（TPL-R150、R152）：各补到 TestGearItems 个，够试着造几件套装
                estates.TopUpGearItem(who, GearForge.ExpeditionItem, TestGearItems); estates.TopUpGearItem(who, GearForge.RaidItem, TestGearItems);
                return added.Count.ToString();
            } },
    };

    static async Task GearApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string who = await Who(ctx, "the equipment storage");
        if (who == null) return;
        if (path == "/gear" && ctx.Request.Method == "GET")
        {
            await ctx.Response.WriteAsync("stock " + GearForge.ExpeditionItem + "=" + estates.GearItemStock(who, GearForge.ExpeditionItem) + " " + GearForge.RaidItem + "=" + estates.GearItemStock(who, GearForge.RaidItem)
                + "\n" + string.Join("\n", estates.GearOf(who)));
            return;
        }
        await Posts(ctx, path, who, gearPosts, "GET /gear");
    }

    // 拍卖行里装备的三个接口（/exchange 那一组里的，Api.cs 的 exchangePosts）
    static string SellGearPost(string who, IQueryCollection q)
    {
        string item = ItemIn(q); long price = QueryLong(q, "price");
        return "ok " + WithLiveTaken(who, item, "selling", () => estates.SellGear(who, item, price));
    }
    static string BuyGearPost(string who, IQueryCollection q) { var bought = estates.BuyGear(who, QueryLong(q, "order")); GiveLive(who, bought.Item); return "bought gear for " + bought.Price; }
    static string CancelGearPost(string who, IQueryCollection q) { GiveLive(who, estates.CancelGear(who, QueryLong(q, "order"))); return "cancelled"; }

    /// <summary>查询串里的 item=：一件装备的文本。加号写成了加号（到这里变成空格）的换回来；不是正好一件装备就报错。</summary>
    static string ItemIn(IQueryCollection q)
    {
        string item = q["item"].ToString().Replace(' ', '+');
        EquipRules.OneItem(item);
        return item;
    }

    /// <summary>
    /// 这个人要少一件装备（拆、卖）：先从他在场的仓库里拿掉，再办事（act：动装备库）；没办成就把那一件放回他在场的仓库，办成和没办成两边都对得上。
    /// 拿不了（只有身上穿着的那一件、带在背包里）就报错，act 不做。doing 是报错时这件事的说法。
    /// </summary>
    static T WithLiveTaken<T>(string who, string item, string doing, Func<T> act)
    {
        if (!TakeLive(who, item)) throw new InvalidOperationException("take it off, or put it back in the storage box, before " + doing + " it");
        try { return act(); }
        catch { GiveLive(who, item); throw; }
    }

    /// <summary>
    /// 这个人此刻在哪个房间里，就从他在那里的仓库里拿掉这一件；拿不了（只有身上穿着的那一件、带在背包里）返回 false，已经拿掉的放回去。
    /// 他哪个房间都不在：看他存着的那一身——身上穿着、库里又只有这一件的不行。
    /// </summary>
    static bool TakeLive(string who, string item)
    {
        var taken = new List<KeyValuePair<ArenaHost, int>>();
        lock (gate)
        {
            bool present = false;
            foreach (var room in rooms)
                foreach (var kv in room.Players)
                {
                    if (kv.Value != who) continue;
                    present = true;
                    if (room.Host.TakeGear(kv.Key, item)) { taken.Add(new KeyValuePair<ArenaHost, int>(room.Host, kv.Key)); continue; }
                    foreach (var back in taken) back.Key.GiveGear(back.Value, item);
                    return false;
                }
            if (present) return true;
        }
        string saved = loadouts.Load(who);
        if (saved == null || !Loadout.Parse(saved).ItemTexts().Contains(item)) return true;
        return estates.GearOf(who).FindAll(one => one == item).Count > 1;
    }

    /// <summary>这个人的装备库里刚多了一件：他人此刻在哪个房间里，就当场放进他在那里的仓库（不用重进）。</summary>
    static void GiveLive(string who, string item)
    {
        lock (gate)
            foreach (var room in rooms)
                foreach (var kv in room.Players)
                    if (kv.Value == who) room.Host.GiveGear(kv.Key, item);
    }
}
