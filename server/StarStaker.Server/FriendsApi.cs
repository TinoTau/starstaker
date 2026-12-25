// 好友（STN-R62、R63，归档 V0.27.5 STN-R63；表和规矩在 StarStaker.Telemetry/Accounts.Friends.cs）：
//   GET  /friends                         名单：好友（昵称、备注、在不在线、在哪儿、他标的最佳产区）、收到的请求、发出去的请求、屏蔽的人；
//                                         还有自己的产区（mine）和自己标的最佳产区（best）
//   POST /friends/request|accept|decline|cancel|remove|note|block|unblock   JSON：nickname（对方的昵称）、note（备注）
//   POST /friends/best-zone               JSON：zone（"星球:号"，必须是自己的产区；空的是不标了）（STN-R64）
//   在线（StarStaker.Telemetry/Presence.cs，一处）= 此刻有一条对局连接（空间站也是一局），或者没连着对局但隔几秒来问一次（GET /party?at=…：在宇宙里、休闲街、本机玩关卡，STN-R160）。
//   “在哪儿”：空间站写到哪一间，游历写到哪个产区，对局里只写“在对局中”（免得 PvP 被人盯上）；没连着对局的写他自己说的（space、leisure、level、away）。
//   上线、下线、收到请求、成为好友：服务器在对局连接上推一条提示（SNotice）；没连着对局的人先替他收着，他来问 GET /party 时带回去。
//   换房间时连接会断一下再连：不在线以后 Presence.OfflineGrace 内又在线的不算下线、也不算上线。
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
    /// <summary>此刻连着对局的人在哪一局、哪条连接（由 gate 保护；TakeOver、LetGo 维护）。</summary>
    static readonly Dictionary<string, KeyValuePair<Room, int>> liveAt = new Dictionary<string, KeyValuePair<Room, int>>();
    /// <summary>谁在线（由 gate 保护）：TakeOver、LetGo、GET /party?at= 告诉它，LobbyUpkeep 每秒清理一次（PartyApi.cs）。</summary>
    static readonly Presence presence = new Presence();

    /// <summary>在线状态变了以后（调用方拿着 gate）：刚上线、刚算下线的人，告诉他们在线的好友。</summary>
    static void PresenceNews()
    {
        foreach (var c in presence.TakeChanges()) TellFriends(c.Key, c.Value ? Proto.NoticeOnline : Proto.NoticeOffline);
    }

    /// <summary>告诉 who 的每个在线好友一件关于 who 的事（调用方拿着 gate）。</summary>
    static void TellFriends(string who, byte kind)
    {
        AccountInfo me = accounts.InfoOf(who);
        if (me == null || me.Nickname == null) return;
        foreach (string f in accounts.FriendIdentities(me.Id)) Tell(f, kind, me.Nickname);
    }
    /// <summary>
    /// 给一个在线的人一条提示（调用方拿着 gate）：连着对局的当场推；没连着的（在宇宙里、换房间的那一下）替他收着，他来问 GET /party 时带回去；
    /// 不在线就算了（下次打开名单看得到）。
    /// </summary>
    static void Tell(string who, byte kind, string about)
    {
        KeyValuePair<Room, int> at;
        if (who == null) return;
        if (liveAt.TryGetValue(who, out at)) at.Key.Host.Notice(at.Value, kind, about);
        else presence.Hold(who, kind, about, DateTime.UtcNow);
    }

    /// <summary>这个人此刻在哪儿（调用方拿着 gate）：null 不在线；"station:房间"、"station"、"zone:星球:号"、"zone"、"match"；没连着对局的是 Presence.AwayPlaces 里的词或 "away"。</summary>
    static string WhereIs(string who)
    {
        KeyValuePair<Room, int> at;
        if (!liveAt.TryGetValue(who, out at)) return presence.AwayWhere(who);
        return RoomWhere(at.Key, at.Value);
    }
    static string RoomWhere(Room room, int id)
    {
        if (room.Outer != null) return RoomWhere(room.Outer, -1);   // 建筑的内部世界：算在外面那一局
        string mode = room.Key.Substring(0, Math.Max(0, room.Key.IndexOf('|')));
        if (mode == "station")
        {
            Vec2 p; int ring, k;
            return id >= 0 && room.Host.PlaceOf(id, out p) && StationLayout.RoomAt(p, out ring, out k) ? "station:" + StationLayout.KindOf(ring, k) : "station";
        }
        if (mode == "level") return "level";   // 几个人一起挑战关卡：和一个人在本机玩时写的一样
        if (room.Key.Contains(MatchRuleSet.InnerLevelPrefix) || room.Key.Contains(MatchRuleSet.VehicleYardPrefix)) return "station";   // 从空间站进的试玩关卡、载具试驾场
        if (mode == "visit" || mode == "colony") return room.ZoneSlot.Valid ? "zone:" + room.ZoneSlot : "zone";
        return "match";
    }

    /// <summary>这个人标的最佳产区，还是他的才算（产区被占走了就不算了）；没有是 null。</summary>
    static string OwnedBest(long id, string identity)
    {
        string best = accounts.BestZone(id);
        return best != null && estates.ZonesOf(identity).Exists(z => z.Slot.ToString() == best) ? best : null;
    }

    static string JsonList(List<string> names)
    {
        var sb = new StringBuilder("[");
        for (int i = 0; i < names.Count; i++) sb.Append(i > 0 ? "," : "").Append(Json(names[i]));
        return sb.Append(']').ToString();
    }

    static async Task FriendsApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "application/json";
        var now = DateTime.UtcNow;
        string token = TokenOf(ctx);
        AccountInfo me = token != null ? accounts.Lookup(token, now) : null;
        if (me == null) { await Fail(ctx, 401, "log in first"); return; }
        if (path == "/friends" && ctx.Request.Method == "GET")
        {
            FriendList list = accounts.Friends(me.Id, now);
            var sb = new StringBuilder("{\"friends\":[");
            for (int i = 0; i < list.Friends.Count; i++)
            {
                var f = list.Friends[i];
                string where; lock (gate) where = WhereIs(f.Identity);
                string best = OwnedBest(f.Id, f.Identity);
                sb.Append(i > 0 ? "," : "").Append("{\"nickname\":").Append(Json(f.Nickname)).Append(",\"note\":").Append(Json(f.Note))
                  .Append(",\"online\":").Append(where != null ? "true" : "false").Append(",\"where\":").Append(Json(where ?? ""))
                  .Append(",\"zone\":").Append(Json(best ?? "")).Append('}');
            }
            var mine = new List<string>(); foreach (var z in estates.ZonesOf(me.Identity)) mine.Add(z.Slot.ToString());
            sb.Append("],\"mine\":").Append(JsonList(mine)).Append(",\"best\":").Append(Json(OwnedBest(me.Id, me.Identity) ?? ""));
            sb.Append(",\"incoming\":").Append(JsonList(list.Incoming)).Append(",\"outgoing\":").Append(JsonList(list.Outgoing)).Append(",\"blocked\":").Append(JsonList(list.Blocked)).Append('}');
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (ctx.Request.Method != "POST") { await Fail(ctx, 405, "GET /friends, or POST /friends/request, accept, decline, cancel, remove, note, block, unblock, best-zone"); return; }
        if (!accounts.Allow("friends:" + me.Id, now)) { await Fail(ctx, 429, "too many attempts, wait a minute"); return; }
        System.Text.Json.JsonDocument doc = await ReadJson(ctx, 1024);
        if (doc == null) return;
        using (doc)
        {
            string nick = Field(doc, "nickname"), bad; long other = 0; bool accepted = false;
            if (path == "/friends/best-zone")
            {
                string zone = Field(doc, "zone") ?? "";
                if (zone.Length > 0 && !estates.ZonesOf(me.Identity).Exists(z => z.Slot.ToString() == zone)) { await Fail(ctx, 400, "that zone is not yours"); return; }
                accounts.SetBestZone(me.Id, zone);
                await ctx.Response.WriteAsync("{\"ok\":true}");
                return;
            }
            switch (path)
            {
                case "/friends/request": bad = accounts.RequestFriend(me.Id, nick, now, out other, out accepted); break;
                case "/friends/accept": bad = accounts.AcceptFriend(me.Id, nick, now, out other); accepted = bad == null; break;
                case "/friends/decline": case "/friends/cancel": bad = accounts.DropFriendRequest(me.Id, nick); break;
                case "/friends/remove": bad = accounts.RemoveFriend(me.Id, nick); break;
                case "/friends/note": bad = accounts.NoteFriend(me.Id, nick, Field(doc, "note")); break;
                case "/friends/block": case "/friends/unblock": bad = accounts.BlockPlayer(me.Id, nick, path == "/friends/block"); break;
                default: await Fail(ctx, 404, "no such friends action: " + path); return;
            }
            if (bad != null) { await Fail(ctx, 400, bad); return; }
            if (other != 0)
            {
                AccountInfo them = accounts.Info(other);
                if (them != null) lock (gate) Tell(them.Identity, accepted ? Proto.NoticeFriends : Proto.NoticeRequest, me.Nickname);
            }
            await ctx.Response.WriteAsync("{\"ok\":true,\"friends\":" + (accepted ? "true" : "false") + "}");
        }
    }
}
