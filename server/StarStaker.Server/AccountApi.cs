// 登录（TPL-R173 起，归档 V0.27.6 第一百八十一节）：认人只有这一处（IdentityOf），账号的接口（/account），交易要有密码，一个账号同时只在一处进游戏。
//   令牌从哪来：请求头 Authorization: Bearer（客户端：网页请求和对局的 WebSocket 都带）、cookie（网页版：浏览器自己带，同一个域名下对局的 WebSocket 也带）。
//   不收地址里的 token=：地址会进日志。
//   原来的游客标识 player= 不再认人（第二步拿掉）：起昵称时交一次（/account/start 的 guest），原来的家当并进新账号。
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Telemetry;

static partial class Program
{
    const string SessionCookie = "starstaker_session";

    static string TokenOf(HttpContext ctx)
    {
        string auth = ctx.Request.Headers["Authorization"].ToString();
        if (auth.StartsWith("Bearer ", StringComparison.Ordinal)) return auth.Substring(7);
        string cookie = ctx.Request.Cookies[SessionCookie];
        return string.IsNullOrEmpty(cookie) ? null : cookie;
    }

    /// <summary>这个请求是谁（存家当用的键，AccountInfo.Identity）：没带令牌是 null；令牌不对就抛（回 400，客户端重新登录）。</summary>
    static string IdentityOf(HttpContext ctx)
    {
        string token = TokenOf(ctx);
        if (token == null) return null;
        AccountInfo me = accounts.Lookup(token, DateTime.UtcNow);
        if (me == null) throw new ArgumentException("the login is not valid or has expired: log in again");
        return me.Identity;
    }

    /// <summary>买卖（拍卖行）要先设密码（TPL-R173）：没设密码的账号、游客都不行。</summary>
    static void NeedTrader(string who)
    {
        AccountInfo me = accounts.InfoOf(who);
        if (me == null || !me.HasPassword) throw new InvalidOperationException("set a password before trading");
    }

    // ---- 一个账号同时只在一处进游戏（TPL-R173）：后进的把先进的那条对局连接断开 ----
    static readonly Dictionary<string, CancellationTokenSource> liveConnection = new Dictionary<string, CancellationTokenSource>();

    /// <summary>这个人的新对局连接进来了：他别处的那一条断开（调用方拿着 gate）。</summary>
    static void TakeOver(string who, CancellationTokenSource cts, Room room, int id)
    {
        CancellationTokenSource old;
        bool was = liveConnection.TryGetValue(who, out old);
        if (was && old != cts) { Console.WriteLine(who + " joined again elsewhere: the older connection is closed"); old.Cancel(); }
        liveConnection[who] = cts; liveAt[who] = new KeyValuePair<Room, int>(room, id);
        presence.Connected(who); PresenceNews();   // FriendsApi.cs：好友那边提示上线（换房间的那一下、从宇宙里回来不算）
    }
    static void LetGo(string who, CancellationTokenSource cts)
    {
        CancellationTokenSource now;
        if (!liveConnection.TryGetValue(who, out now) || now != cts) return;
        liveConnection.Remove(who); liveAt.Remove(who);
        presence.Disconnected(who, DateTime.UtcNow);   // 过 Presence.OfflineGrace 还没回来才算下线（LobbyUpkeep，PartyApi.cs）
    }

    // ---- /account ----

    static string Source(HttpContext ctx) { return ctx.Connection.RemoteIpAddress != null ? ctx.Connection.RemoteIpAddress.ToString() : "?"; }
    static string Field(System.Text.Json.JsonDocument doc, string key)
    {
        System.Text.Json.JsonElement v;
        return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
    }
    static bool Flag(System.Text.Json.JsonDocument doc, string key)
    {
        System.Text.Json.JsonElement v;
        return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && doc.RootElement.TryGetProperty(key, out v) && v.ValueKind == System.Text.Json.JsonValueKind.True;
    }
    static string Json(string s) { return System.Text.Json.JsonSerializer.Serialize(s); }
    /// <summary>一份回话写成 JSON：照匿名类型的字段名和次序；null 的字段不写。</summary>
    static string JsonOf(object reply) { return System.Text.Json.JsonSerializer.Serialize(reply, jsonReply); }
    static readonly System.Text.Json.JsonSerializerOptions jsonReply = new System.Text.Json.JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull };
    static string AccountJson(AccountInfo me, string token)
    {
        return "{" + (token != null ? "\"token\":" + Json(token) + "," : "") + "\"account\":" + me.Id + ",\"nickname\":" + Json(me.Nickname) + ",\"login\":" + Json(me.Login) + ",\"password\":" + (me.HasPassword ? "true" : "false") + "}";
    }

    /// <summary>令牌放进 cookie（网页版靠它认人）：脚本读不到、只在同一站点带、30 天。</summary>
    static void SetSessionCookie(HttpContext ctx, string token)
    {
        ctx.Response.Cookies.Append(SessionCookie, token ?? "", new CookieOptions
        {
            HttpOnly = true, Secure = ctx.Request.IsHttps, SameSite = SameSiteMode.Lax, Path = "/",
            MaxAge = token != null ? AccountStore.SessionLife : TimeSpan.Zero,
        });
    }

    static async Task Fail(HttpContext ctx, int status, string why) { ctx.Response.StatusCode = status; await ctx.Response.WriteAsync("{\"error\":" + Json(why) + "}"); }

    /// <summary>这个请求是哪个账号的；没登录、登录过期是 null。</summary>
    static AccountInfo AccountOf(HttpContext ctx, DateTime now) { string token = TokenOf(ctx); return token != null ? accounts.Lookup(token, now) : null; }
    /// <summary>队伍、聊天、好友的接口开头都是它：得登录了；named：还得起过昵称。不行的已经回了原因，返回 null。</summary>
    static async Task<AccountInfo> SignedIn(HttpContext ctx, DateTime now, bool named)
    {
        ctx.Response.ContentType = "application/json";
        AccountInfo me = AccountOf(ctx, now);
        if (me == null) { await Fail(ctx, 401, "log in first"); return null; }
        if (named && me.Nickname == null) { await Fail(ctx, 400, "pick a nickname first"); return null; }
        return me;
    }

    static async Task AccountApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "application/json";
        var now = DateTime.UtcNow;
        string token = TokenOf(ctx);
        AccountInfo me = AccountOf(ctx, now);
        if (path == "/account/me" && ctx.Request.Method == "GET")
        {
            if (me == null) { await Fail(ctx, 401, "not logged in"); return; }
            await ctx.Response.WriteAsync(AccountJson(me, null));
            return;
        }
        if (ctx.Request.Method != "POST") { await Fail(ctx, 405, "GET /account/me, or POST /account/start, login, logout, password, login-name, nickname"); return; }
        if (!accounts.Allow(Source(ctx), now)) { await Fail(ctx, 429, "too many attempts, wait a minute"); return; }
        System.Text.Json.JsonDocument doc = await ReadJson(ctx, 4096);
        if (doc == null) return;
        using (doc)
        {
            string bad = null, newToken = null;
            switch (path)
            {
                case "/account/start": bad = accounts.Start(Field(doc, "nickname"), Field(doc, "guest"), Source(ctx), now, out newToken); break;
                case "/account/login": bad = accounts.Login(Field(doc, "name"), Field(doc, "password"), now, out newToken); if (bad != null) { await Fail(ctx, 401, bad); return; } break;
                case "/account/logout": accounts.Logout(token, Flag(doc, "all")); SetSessionCookie(ctx, null); await ctx.Response.WriteAsync("{}"); return;
                case "/account/password": case "/account/login-name": case "/account/nickname":
                    if (me == null) { await Fail(ctx, 401, "log in first"); return; }
                    bad = path == "/account/password" ? accounts.SetPassword(me.Id, Field(doc, "old"), Field(doc, "password"), token)
                        : path == "/account/login-name" ? accounts.SetLogin(me.Id, Field(doc, "name"), Field(doc, "password"), token, now)
                        : accounts.Rename(me.Id, Field(doc, "nickname"), Source(ctx), now);
                    break;
                default: await Fail(ctx, 404, "no such account action: " + path); return;
            }
            if (bad != null) { await Fail(ctx, 400, bad); return; }
            if (newToken != null) { SetSessionCookie(ctx, newToken); me = accounts.Lookup(newToken, now); }
            else me = accounts.Info(me.Id);
            await ctx.Response.WriteAsync(AccountJson(me, newToken));
        }
    }
}
