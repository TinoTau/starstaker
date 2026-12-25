// 玩家关卡的接口（ARC-R186 起）：上传、列表、取蓝图、点赞、删除；在本机玩的次数和成绩（STN-R157）；给不给土著堡垒用（STN-R149.1）。用法见 Program.cs 开头。
// 存储在 StarStaker.Telemetry/Levels.cs。
using System;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using StarStaker.Sim;
using StarStaker.Telemetry;

static partial class Program
{
    const string LevelUsage = "GET or POST /levels, GET or DELETE /levels/<id>, POST /levels/<id>/like, /play or /clear, POST /levels/<id>/native?on=";
    /// <summary>POST /levels/编号/what 吗；是就给出编号。</summary>
    static bool LevelCall(string path, string method, string what, out string id)
    {
        bool hit = method == "POST" && path.Length > 8 && path.EndsWith("/" + what, StringComparison.Ordinal);
        id = hit ? path.Substring(8, Math.Max(0, path.Length - 8 - what.Length - 1)) : null;
        return hit;
    }

    static async Task LevelApi(HttpContext ctx, string path)
    {
        ctx.Response.ContentType = "text/plain; charset=utf-8";
        string method = ctx.Request.Method, id;
        if (path == "/levels" && method == "POST")
        {
            // 上传一关：谁传的（与存装备同一个身份，IdentityOf；以后接上登录只换身份从哪来）、核对通关录像、存起来
            string who = await Who(ctx, "uploading");
            if (who == null) return;
            string text = await Body(ctx, LevelUpload.MaxChars * 4L, "the upload is too large");
            if (text == null) return;
            // 每份上传都要重放一遍通关录像：按人限速（与登录同一个限速器，代码审查 2026-12-14 A6）
            if (!accounts.Allow("upload:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many uploads, wait a minute"); return; }
            LevelProof proof; string why;
            var bp = LevelUpload.Check(text, out proof, out why);   // 用正式的模拟重放通关录像（与编辑器保存同一个核对）
            if (bp == null) throw new ArgumentException("not accepted: " + why);
            id = bp.Hash().ToString("x16", CultureInfo.InvariantCulture);
            bool added;
            string full = levels.Add(id, bp.Name, bp.Side ? "side" : "box", who, bp.ToText(), proof.ToText(), DateTime.UtcNow, out added);
            if (full != null) throw new InvalidOperationException("not accepted: " + full);
            if (added) Console.WriteLine("level uploaded: " + id + " '" + bp.Name + "' by " + who);
            await ctx.Response.WriteAsync("ok " + id);
            return;
        }
        if (path == "/levels" && method == "GET")
        {
            string me = null;
            try { me = IdentityOf(ctx); } catch (ArgumentException) { }   // 列表谁都能看：身份不对只是不标“mine”
            var sb = new StringBuilder();
            // 单人最快用时舍到 0.1 秒（不四舍五入），和对局里顶部的通关用时一样
            foreach (var e in levels.List())
                sb.Append(e.Id).Append('\t').Append(e.Kind).Append('\t').Append(me != null && e.Owner == me ? "mine" : "-").Append('\t').Append(e.Name)
                  .Append('\t').Append(e.Plays).Append('\t').Append(e.Clears).Append('\t').Append(e.Likes).Append('\t').Append(e.BestSec < 0 ? "-" : (Math.Floor(e.BestSec * 10.0) / 10.0).ToString("0.0", CultureInfo.InvariantCulture))
                  .Append('\t').Append(!testData ? "" : e.Native ? "native" : "-").Append('\n');   // 给不给土著堡垒用（STN-R149）：不是测试服务器就空着，客户端不出按钮
            await ctx.Response.WriteAsync(sb.ToString());
            return;
        }
        if (path.Length <= 8) { await Say(ctx, 405, LevelUsage); return; }
        if (LevelCall(path, method, "like", out id))
        {
            string who = await Who(ctx, "liking");
            if (who == null) return;
            string why = levels.Like(id, who);
            if (why != null) { await Say(ctx, 403, why); return; }
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (LevelCall(path, method, "play", out id))
        {
            // 在本机开始玩这一关（STN-R157）：游玩次数加一，和进服务器的房间一样算
            string who = await Who(ctx, "playing");
            if (who == null) return;
            if (levels.Blueprint(id) == null) { await Say(ctx, 404, "no such level"); return; }
            if (!accounts.Allow("play:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many attempts, wait a minute"); return; }
            levels.AddPlay(id);
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (LevelCall(path, method, "clear", out id))
        {
            // 在本机走到了终点（STN-R157）：正文是录像。用服务器存着的那一关重放一遍，认了才记；用时也是重放出来的，不听客户端说
            string who = await Who(ctx, "reporting a clear");
            if (who == null) return;
            string level = levels.Blueprint(id);
            if (level == null) { await Say(ctx, 404, "no such level"); return; }
            string text = await Body(ctx, LevelUpload.MaxChars, "the recording is too large");
            if (text == null) return;
            if (!accounts.Allow("clear:" + who, DateTime.UtcNow)) { await Say(ctx, 429, "too many attempts, wait a minute"); return; }
            LevelProof proof; float sec; string why;
            if (!LevelChallenge.Judge(LevelBlueprint.Parse(level), text, out proof, out sec, out why)) { await Say(ctx, 403, "the clear does not count: " + why); return; }
            string run = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(proof.ToText()))).ToLowerInvariant();
            bool best = levels.AddRun(id, who, run, sec);
            if (best) Console.WriteLine("level " + id + ": new solo best " + sec.ToString("0.0", CultureInfo.InvariantCulture) + " s by " + who + " (played on their own device)");
            await ctx.Response.WriteAsync("ok " + sec.ToString("0.000", CultureInfo.InvariantCulture) + (best ? " best" : ""));
            return;
        }
        if (LevelCall(path, method, "native", out id))
        {
            // 自己传的一关给土著堡垒用、收回（on=1、0；STN-R149.1）：搭正式关卡用的，只有带测试数据开的服务器有
            NeedTestData();
            string who = await Who(ctx, "marking a level");
            if (who == null) return;
            bool on = QueryLong(ctx.Request.Query, "on") != 0;
            string text = levels.Blueprint(id), why = text == null ? "there is no such level" : on ? NativeLevels.Problem(LevelBlueprint.Parse(text)) : null;
            why = why ?? levels.SetNative(id, who, on);
            if (why != null) { await Say(ctx, 403, why); return; }
            Console.WriteLine("level " + id + (on ? " is now used by native fortresses" : " is no longer used by native fortresses"));
            await ctx.Response.WriteAsync("ok");
            return;
        }
        id = path.Substring(8);
        if (method == "DELETE")
        {
            string who = await Who(ctx, "deleting");
            if (who == null) return;
            string why = levels.Delete(id, who);
            if (why != null) { await Say(ctx, 403, why); return; }
            Console.WriteLine("level deleted: " + id + " by " + who);
            await ctx.Response.WriteAsync("ok");
            return;
        }
        if (method == "GET")
        {
            string text = levels.Blueprint(id);
            if (text == null) { await Say(ctx, 404, "no such level"); return; }
            await ctx.Response.WriteAsync(text);
            return;
        }
        await Say(ctx, 405, LevelUsage);
    }
}
