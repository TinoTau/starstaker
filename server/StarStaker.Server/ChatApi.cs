// 聊天（STN-R170，参考魔兽世界；频道、自建、限速、留几句的规矩在 StarStaker.Telemetry/Chat.cs）：
//   GET  /chat[?after=编号]     我的标签（channels：key、name，世界、星系、小队、自建的，按这个次序）和 after 以后的话（lines：id、channel、from 昵称、text、items、at 秒）；屏蔽了的人说的不给
//   POST /chat/say              JSON：channel（键）、text、items（话里夹着的物品，没有可以不写；写法见 ChatItems.cs）。装备要真是他的，素材要真有这一种
//   POST /chat/join|leave       JSON：name（频道名：没有就建一个）；channel（要退的那个的键）。join 回 {"channel":键}
//   连着对局的人当场推（SChat）；没连着的（宇宙里、休闲街、本机玩关卡）隔几秒来取。
//   推送是从数据库里“上次推到哪一句”往后取：每说一句、每秒各一次。别的服务器上说的也走这条路，以后开几台不用改（STN-R167）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;

static partial class Program
{
    static ChatStore chat; static long chatSent;   // chatSent：推到了哪一句（由 gate 保护）
    const int ChatBatch = 200;                     // 占位：一次最多推几句，多的下一秒接着推

    /// <summary>这个人此刻在哪个星系。现在只有太阳系（ColonyWorld.StarSystem）；有了别的星系以后只改这里。</summary>
    static string GalaxyOf(string who) { return ColonyWorld.StarSystem; }

    /// <summary>who 听得到、说得了的频道，按标签的次序。调用方拿着 gate。</summary>
    static List<ChatChannel> ChannelsOf(string who)
    {
        var list = new List<ChatChannel> { new ChatChannel { Key = ChatLog.World }, new ChatChannel { Key = ChatLog.GalaxyPrefix + GalaxyOf(who) } };
        int party = parties.IdOf(who);
        if (party != 0) list.Add(new ChatChannel { Key = ChatLog.PartyPrefix + party });
        list.AddRange(chat.OwnOf(who));
        return list;
    }

    /// <summary>频道里连着对局的人。调用方拿着 gate。</summary>
    static List<string> ListenersOf(string key)
    {
        var all = new List<string>(liveAt.Keys);
        if (key == ChatLog.World) return all;
        if (ChatLog.IsGalaxy(key)) return all.FindAll(who => key == ChatLog.GalaxyPrefix + GalaxyOf(who));
        if (ChatLog.IsParty(key)) return all.FindAll(who => key == ChatLog.PartyPrefix + parties.IdOf(who));
        var inside = chat.MembersOf(key);
        return all.FindAll(inside.Contains);
    }

    /// <summary>还没推的话推给连着对局的人。调用方拿着 gate。</summary>
    static void ChatOut()
    {
        foreach (var line in chat.After(chatSent, ChatBatch))
        {
            chatSent = line.Id;
            var words = new ChatWords { Id = line.Id, Channel = line.Channel, Nickname = line.Nickname, Text = line.Text, Items = line.Items };
            var deaf = accounts.BlockersOf(line.From);
            foreach (string who in ListenersOf(line.Channel))
                if (!deaf.Contains(who)) { var at = liveAt[who]; at.Key.Host.Chat(at.Value, words); }
        }
    }

    /// <summary>say 带的物品：是不是都是真的。装备要在他的装备库里（身上、背包、仓库都算），素材只要有这一种。</summary>
    static string ItemsIn(System.Text.Json.JsonDocument doc, string who, out string[] items)
    {
        var list = new List<string>(); items = null; List<string> gear = null;
        if (doc.RootElement.TryGetProperty("items", out var given))
        {
            if (given.ValueKind != System.Text.Json.JsonValueKind.Array) return "items must be a list of texts";
            foreach (var one in given.EnumerateArray())
            {
                if (one.ValueKind != System.Text.Json.JsonValueKind.String) return "items must be a list of texts";
                string item = one.GetString(), material = ChatItems.MaterialOf(item);
                if (material == null ? !(gear ?? (gear = estates.GearOf(who))).Contains(item) : !ChatItems.IsMaterial(material))
                    return material == null ? "you do not have that piece of gear" : "there is no such material";
                list.Add(item);
            }
        }
        items = list.ToArray();
        return null;
    }

    static async Task ChatApi(HttpContext ctx, string path)
    {
        var now = DateTime.UtcNow;
        AccountInfo me = await SignedIn(ctx, now, true);
        if (me == null) return;
        if (path == "/chat" && ctx.Request.Method == "GET")
        {
            long after; string from = ctx.Request.Query["after"].ToString();
            if (!long.TryParse(from, NumberStyles.None, CultureInfo.InvariantCulture, out after)) after = 0;
            List<ChatChannel> mine; List<ChatLine> lines;
            lock (gate) mine = ChannelsOf(me.Identity);
            lines = chat.Lines(mine, after, accounts.BlockedBy(me.Identity));
            await ctx.Response.WriteAsync(JsonOf(new
            {
                channels = mine.Select(c => new { key = c.Key, name = c.Name }),
                lines = lines.Select(l => new { id = l.Id, channel = l.Channel, @from = l.Nickname, text = l.Text, items = l.Items, at = new DateTimeOffset(l.AtUtc).ToUnixTimeSeconds() }),
            }));
            return;
        }
        if (ctx.Request.Method != "POST" || (path != "/chat/say" && path != "/chat/join" && path != "/chat/leave")) { await Fail(ctx, 405, "GET /chat, or POST /chat/say, /chat/join, /chat/leave"); return; }
        if (path != "/chat/say" && !accounts.Allow("chat:" + me.Id, now)) { await Fail(ctx, 429, "too many attempts, wait a minute"); return; }   // 说话另有限速（ChatStore.Say）
        System.Text.Json.JsonDocument doc = await ReadJson(ctx, 4096);
        if (doc == null) return;
        using (doc)
        {
            string bad, key = Field(doc, "channel") ?? "";
            if (path == "/chat/join") bad = chat.Join(me.Identity, Field(doc, "name"), out key);
            else if (path == "/chat/leave") bad = chat.Leave(me.Identity, key);
            else if ((bad = ItemsIn(doc, me.Identity, out string[] items)) == null)
                lock (gate)
                {
                    bad = ChannelsOf(me.Identity).Exists(c => c.Key == key) ? chat.Say(me.Identity, me.Nickname, key, Field(doc, "text"), now, items) : "you are not in that channel";
                    if (bad == null) ChatOut();
                }
            if (bad != null) { await Fail(ctx, 400, bad); return; }
            await ctx.Response.WriteAsync("{\"ok\":true,\"channel\":" + Json(key) + "}");
        }
    }
}
