// 队伍（STN-R159“按魔兽世界的组队方式重新设计”、R160；规矩和测试在 StarStaker.Telemetry/Parties.cs，谁在线在 Presence.cs）：
//   GET  /party[?at=space|leisure|level]   自己眼里的队伍：队长、成员（昵称、在不在线、在哪儿）、手上的邀请（谁发的、还剩几秒）、队伍发出去还没答的邀请、
//                                          替他收着的提示（notices：种类是 Proto.Notice*、说的谁）。带 at= 是“我没连着对局，人在这”：问着就算在线（客户端隔几秒问一次）。
//   POST /party/invite|kick|promote        JSON：nickname（对方的昵称）
//   POST /party/accept|decline|leave       JSON：{}
//   POST /party/summon                     JSON：query（自己要开的那一局的地址，?mode=pve&zone=…、?mode=claim&…、?mode=level&…、?mode=pvp&zone=…、?mode=dualship&…、?mode=squad&…）：召集队友一起去（Summoning.cs）
//   POST /party/go|stay                    答队友的召集：去、不去；/party/depart、/party/unsummon 开局的人：不等了出发、不开了
//                                          GET /party 的 summon：id（0 是没有）、谁开的、玩法、产区、文明等级、攻守、关卡的编号和名字、还剩几秒、出发了没有、出发的几个人、各人的答复（SummonAnswer）
//   队伍里出的事（有人邀请你、进队、退队、请出、换队长、解散）：连着对局的人当场推一条提示（SNotice），没连着的替他收着（FriendsApi.cs 的 Tell）。
//   队伍只记在内存里：服务器重启就散。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    static Parties parties; static Timer lobbyTimer;
    const double LobbyEverySec = 1;
    /// <summary>不用写对方是谁的操作。</summary>
    static readonly string[] PartyPlain = { "/party/accept", "/party/decline", "/party/leave", "/party/summon", "/party/go", "/party/stay", "/party/depart", "/party/unsummon" };

    /// <summary>队伍、谁在线：每 LobbyEverySec 清理一次（过期的邀请、很久没人在线的队伍；不在线满了时间的算下线，告诉好友）。</summary>
    static void StartLobby()
    {
        parties = new Parties((a, b) => accounts.Blocks(a, b), presence.Reachable);
        lobbyTimer = new Timer(_ => LobbyUpkeep(), null, TimeSpan.FromSeconds(LobbyEverySec), TimeSpan.FromSeconds(LobbyEverySec));
    }

    static void LobbyUpkeep()
    {
        try
        {
            lock (gate)
            {
                var now = DateTime.UtcNow;
                presence.Sweep(now); PresenceNews();
                parties.Expire(now); PartyNewsOut();
                ChatOut();   // ChatApi.cs
            }
        }
        catch (Exception e) { Console.WriteLine("lobby upkeep failed (parties, who is online): " + e); }   // 这一次没清成，下一秒再来；不让定时器的线程带着进程一起倒
    }

    static string NickOf(string identity) { AccountInfo a = accounts.InfoOf(identity); return a != null && a.Nickname != null ? a.Nickname : "?"; }

    /// <summary>队伍里刚出的事推给各人（调用方拿着 gate）。</summary>
    static void PartyNewsOut()
    {
        OpenSummoned();   // 该出发的先把房间开好，再告诉各人
        foreach (var e in parties.TakeNews()) Tell(e.To, (byte)e.What, string.IsNullOrEmpty(e.About) ? "" : NickOf(e.About));
    }

    static async Task PartyApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "application/json";
        var now = DateTime.UtcNow;
        string token = TokenOf(ctx);
        AccountInfo me = token != null ? accounts.Lookup(token, now) : null;
        if (me == null) { await Fail(ctx, 401, "log in first"); return; }
        if (me.Nickname == null) { await Fail(ctx, 400, "pick a nickname first"); return; }
        if (path == "/party" && ctx.Request.Method == "GET")
        {
            string at = ctx.Request.Query["at"].ToString();
            PartyView view; SummonView called; List<KeyValuePair<byte, string>> held;
            var online = new List<bool>(); var where = new List<string>();
            lock (gate)
            {
                if (at.Length > 0) { presence.Ping(me.Identity, at, now); PresenceNews(); }
                view = parties.ViewOf(me.Identity, now); called = parties.SummonOf(me.Identity, now);
                if (called != null && called.Departed && called.Place.Mode == "level" && !LevelChallenge.InServerRoom(called.Size)) parties.Arrived(me.Identity);   // 挑战关卡没人一起去：没有房间可进，告诉了他就算到了
                held = presence.TakeHeld(me.Identity, now);
                foreach (string m in view.Members) { online.Add(presence.Reachable(m)); where.Add(WhereIs(m) ?? ""); }
            }
            var sb = new StringBuilder("{\"leader\":").Append(Json(view.Leader != null ? NickOf(view.Leader) : "")).Append(",\"members\":[");
            for (int i = 0; i < view.Members.Count; i++)
                sb.Append(i > 0 ? "," : "").Append("{\"nickname\":").Append(Json(NickOf(view.Members[i]))).Append(",\"online\":").Append(online[i] ? "true" : "false")
                  .Append(",\"where\":").Append(Json(where[i])).Append(",\"leader\":").Append(view.Members[i] == view.Leader ? "true" : "false").Append('}');
            sb.Append("],\"inviteFrom\":").Append(Json(view.InviteFrom != null ? NickOf(view.InviteFrom) : ""))
              .Append(",\"inviteLeft\":").Append(view.InviteLeftSec.ToString("0.#", CultureInfo.InvariantCulture)).Append(",\"outgoing\":[");
            for (int i = 0; i < view.Outgoing.Count; i++) sb.Append(i > 0 ? "," : "").Append(Json(NickOf(view.Outgoing[i])));
            sb.Append(']');
            if (called != null)
            {
                sb.Append(",\"summon\":{\"id\":").Append(called.Id).Append(",\"by\":").Append(Json(NickOf(called.By))).Append(",\"mode\":").Append(Json(called.Place.Mode)).Append(",\"zone\":").Append(Json(called.Place.Zone))
                  .Append(",\"civ\":").Append(called.Place.Civ).Append(",\"side\":").Append(Json(called.Place.Side)).Append(",\"level\":").Append(Json(called.Place.Level)).Append(",\"title\":").Append(Json(called.Place.Title))
                  .Append(",\"size\":").Append(called.Size).Append(",\"left\":").Append(called.LeftSec.ToString("0.#", CultureInfo.InvariantCulture)).Append(",\"departed\":").Append(called.Departed ? "true" : "false").Append(",\"answers\":[");
                for (int i = 0; i < called.Answers.Count; i++) sb.Append(i > 0 ? "," : "").Append("{\"nickname\":").Append(Json(NickOf(called.Answers[i].Key))).Append(",\"answer\":").Append((int)called.Answers[i].Value).Append('}');
                sb.Append("]}");
            }
            sb.Append(",\"notices\":[");
            for (int i = 0; i < held.Count; i++) sb.Append(i > 0 ? "," : "").Append("{\"kind\":").Append(held[i].Key).Append(",\"about\":").Append(Json(held[i].Value)).Append('}');
            await ctx.Response.WriteAsync(sb.Append("]}").ToString());
            return;
        }
        if (ctx.Request.Method != "POST") { await Fail(ctx, 405, "GET /party, or POST /party/invite, accept, decline, leave, kick, promote, summon, go, stay, depart, unsummon"); return; }
        bool named = path == "/party/invite" || path == "/party/kick" || path == "/party/promote";
        if (!named && Array.IndexOf(PartyPlain, path) < 0) { await Fail(ctx, 404, "no such party action: " + path); return; }
        bool calling = path == "/party/summon" || path == "/party/go" || path == "/party/stay" || path == "/party/depart" || path == "/party/unsummon";   // 召集另算次数：刚组好队就开局，别因为邀请用完了次数答不了
        if (!accounts.Allow((calling ? "summon:" : "party:") + me.Id, now)) { await Fail(ctx, 429, "too many attempts, wait a minute"); return; }
        System.Text.Json.JsonDocument doc = await ReadJson(ctx, 8192);
        if (doc == null) return;
        using (doc)
        {
            AccountInfo them = named ? accounts.ByNickname(Field(doc, "nickname")) : null;
            if (named && them == null) { await Fail(ctx, 400, "there is no player with that nickname"); return; }
            string bad;
            lock (gate)
            {
                bad = path == "/party/invite" ? parties.InvitePlayer(me.Identity, them.Identity, now)
                    : path == "/party/kick" ? parties.Kick(me.Identity, them.Identity)
                    : path == "/party/promote" ? parties.Promote(me.Identity, them.Identity)
                    : path == "/party/leave" ? parties.Leave(me.Identity)
                    : path == "/party/summon" ? parties.Summon(me.Identity, SummonPlaceOf(Field(doc, "query"), me.Identity), now)
                    : path == "/party/go" || path == "/party/stay" ? parties.AnswerSummon(me.Identity, path == "/party/go", now)
                    : path == "/party/depart" ? parties.DepartNow(me.Identity)
                    : path == "/party/unsummon" ? parties.CancelSummon(me.Identity)
                    : parties.Answer(me.Identity, path == "/party/accept", now);
                PartyNewsOut();
            }
            if (bad != null) { await Fail(ctx, 400, bad); return; }
            await ctx.Response.WriteAsync("{\"ok\":true}");
        }
    }
}
