// 客户端向游戏服务器发的请求（代码审查 2026-12-14：原来十几处各写一遍 UnityWebRequest、各自拼出错的说法）：都走 Http 这一个。
// 往别的地址报测试结果的 Post（P0cApp.cs）不在此列：它发的是 JSON、地址是整条给的。
using System;
using System.Collections.Generic;
using System.Text;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        long httpCode;   // 刚回来的那一个请求的状态码（0：没连上）；只在 ok、fail 里看

        /// <summary>
        /// 向游戏服务器发一个请求。pathAndQuery 是地址里主机后面的那一段（"/zone?..."；我是谁不写在地址里：请求头或 cookie）；body 不是 null 时作为文字正文发出去（保存蓝图、上传关卡）。
        /// 成功把回的文字交给 ok，否则把原因交给 fail：服务器说的话，没有就是网络的错；连不上时提醒看服务器开没开。
        /// 协程里要等它做完就 yield return Http(...)。
        /// </summary>
        System.Collections.IEnumerator Http(string method, string pathAndQuery, Action<string> ok, Action<string> fail, string body = null)
        {
            httpCode = 0; string http = HttpBase();
            if (http == null) { fail("the server address must end in /ws"); yield break; }
            using (var req = new UnityWebRequest(http + pathAndQuery, method))
            {
                req.downloadHandler = new DownloadHandlerBuffer();
                string token = SessionToken;   // 客户端带令牌；网页版浏览器自己带 cookie（P0cApp.Account.cs）
                if (token.Length > 0) req.SetRequestHeader("Authorization", "Bearer " + token);
                if (body != null)
                {
                    req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                    req.SetRequestHeader("Content-Type", "text/plain; charset=utf-8");
                }
                yield return req.SendWebRequest();
                string said = req.downloadHandler.text; httpCode = req.responseCode;
                if (req.result == UnityWebRequest.Result.Success) ok(said);
                else
                {
                    if (said.Contains("log in again")) AccountLost();   // 登录过期：下次连局时重新登录
                    fail(ServerSays(said.Length > 0 ? said : req.error) + (req.responseCode == 0 ? T(" (is the game server running?)", "（服务器开着吗？）") : ""));
                }
            }
        }

        /// <summary>
        /// 服务器、模拟回的英文原因里常见的几句换成中文（Unity 查看 r528：拆装备、背包满的提示照抄了英文）。按开头认，认不出来的照抄。
        /// 接口的失败回话（Http）和换装的回执（GearUi 的 core.GearReason）都走这里；界面统一以后改成带代号的回话。
        /// </summary>
        string ServerSays(string text)
        {
            if (!Cn || text == null) return text;
            return ZhOf(serverZh, text) ?? text;
        }
        /// <summary>翻译表里开头对得上的那一句中文；没有是 null。拼装台的那张表在 P0cApp.Assembly.cs。</summary>
        static string ZhOf(string[][] table, string text) { foreach (var kv in table) if (text.StartsWith(kv[0], StringComparison.Ordinal)) return kv[1]; return null; }
        static readonly string[][] serverZh =
        {
            new[] { "take it off, or put it back in the storage box, before dismantling", "先脱下来，或者放回仓库，才能拆" },
            new[] { "take it off, or put it back in the storage box, before selling", "先脱下来，或者放回仓库，才能卖" },
            new[] { "your pack is full", "背包已满：先在背包里扔掉一些临时装备" },
            new[] { "your warehouse is in a match right now", "仓库押在对局里：先打完或者离开那一局" },
            new[] { "your warehouse is in another match right now", "仓库押在别的对局里：先打完或者离开那一局" },
            new[] { "your equipment storage is full", "装备库满了：先拆掉或卖掉一些" },
            new[] { "not enough materials in your warehouse", "仓库里的素材不够" },
            new[] { "temporary gear is handed out at the trial box", "临时装备要在装备制造中心的试验箱跟前领" },
            new[] { "you are not in the station", "你不在空间站里" },
            // 上传关卡（Api.cs 的 LevelApi、Levels.cs）
            new[] { "too many uploads", "传得太频繁了，等一分钟" },
            new[] { "not accepted: you already uploaded", "你传的关卡太多了：先到安保测试房间的操作台删掉几个" },
            new[] { "the guards of a native fortress are natives", "土著堡垒里的守卫都是土著：先把机器人守卫换成土著、精英或首领" },
            new[] { "test data is off", "这台服务器没有开测试数据" },
            new[] { "not accepted: the server already holds", "服务器上的关卡满了，暂时传不了" },
            new[] { "not accepted: the recording", "服务器重放你的通关录像没走到终点：从起点再通关一遍" },
            new[] { "no fortress of yours", "你存的里面已经没有这一份了" },
            new[] { "no vehicle of yours", "你存的里面已经没有这一份了" },
            // 登录（AccountApi.cs、Accounts.cs）
            new[] { "set a password before trading", "设了密码才能交易（屏幕右侧的“账号”键）" },
            new[] { "that name is taken", "这个名字有人用了" },
            new[] { "a name must be", "名字要 2 到 24 个字" },
            new[] { "a name may only contain", "名字只能用字母、汉字、数字和 _" },
            new[] { "the password must be", "密码要 8 到 128 个字符" },
            new[] { "wrong name or password", "名字或密码不对" },
            new[] { "too many wrong passwords", "密码错太多次，这个账号先锁 15 分钟" },
            new[] { "too many names from here today", "今天起的名字太多了，明天再来" },
            new[] { "too many attempts", "试得太频繁了，等一分钟" },
            new[] { "the old password is wrong", "旧密码不对" },
            new[] { "set an account name (and a password) before", "先设账号名（和密码）才能改昵称" },
            new[] { "the account name is already set", "账号名已经设过了，不能改" },
            new[] { "set a password together with the account name", "设账号名要同时设密码" },
            new[] { "this device's old player data already belongs to an account", "这台设备原来的数据已经并进一个账号了：请登录那个账号" },
            new[] { "the login is not valid or has expired", "登录过期了，请重新登录" },
            // 好友（FriendsApi.cs、Accounts.Friends.cs；Unity 查看 r545：原来是英文）
            new[] { "there is no player with that nickname", "没有这个昵称的玩家" },
            new[] { "that is you", "这是你自己" },
            new[] { "you are already friends", "你们已经是好友了" },
            new[] { "you blocked that player", "你屏蔽了这个人：先取消屏蔽" },
            new[] { "you cannot send a request to that player", "没法向这个人发好友请求" },
            new[] { "your friend list is full", "你的好友满了（100 个）" },
            new[] { "that player's friend list is full", "对方的好友满了" },
            new[] { "that player has not sent you a request", "对方没有向你发请求（或者已经过期）" },
            new[] { "that player is not your friend", "这个人不是你的好友" },
            new[] { "a note is at most", "备注最多 40 个字，一行" },
            new[] { "that zone is not yours", "这不是你的产区" },
            // 队伍（PartyApi.cs、Parties.cs）
            new[] { "only the party leader can open", "有队伍时这种对局只有队长能开" },
            new[] { "only the party leader can", "只有队长能这样做" },
            new[] { "your party is full", "队伍满了（最多 4 人）" },
            new[] { "that party is full", "那支队伍满了：有人退了还能再点接受" },
            new[] { "you cannot invite that player", "没法邀请这个人" },
            new[] { "that player is not online", "对方不在线" },
            new[] { "that player is already in your party", "对方已经在你的队伍里" },
            new[] { "that player is already in a party", "该玩家已经有队伍了" },
            new[] { "you have already invited", "已经邀请过了，等对方答复" },
            new[] { "that player is answering", "对方正在答复另一份邀请" },
            new[] { "there is no invitation", "这份邀请已经不算了" },
            new[] { "you are not in a party", "你不在队伍里" },
            // 连不上（UnityWebRequest 自己的话）
            new[] { "Cannot connect to destination", "连不上服务器" },
            new[] { "Cannot resolve destination", "找不到服务器" },
            new[] { "Request timeout", "服务器没有回答" },
            // 面对面交易（ArenaHost.Trade.cs）
            new[] { "too far apart", "离得太远：走近一点再交易" },
            new[] { "that player is not here", "对方不在这里" },
            new[] { "you are already trading", "你正在交易" },
            new[] { "that player is busy", "对方正忙着" },
            new[] { "that player is not taking trade requests", "没法和这个人交易" },
            new[] { "the other player declined", "对方拒绝了" },
            new[] { "you closed the trade", "你关掉了交易" },
            new[] { "the other player closed the trade", "对方关掉了交易" },
            new[] { "the other player left", "对方走了" },
            new[] { "there is no trading during a match", "对局里不能交易：到空间站，或者游历时再交易" },
            new[] { "there is no trading inside the cage", "笼子里不能交易" },
            new[] { "both players have to be logged in", "两边都登录了才能交易" },
            new[] { "nothing was offered", "两边都没放东西" },
            // 召集（Summoning.cs、Parties.Summons.cs）
            new[] { "your party is already being summoned", "队里正在召集：等这一次完了再开" },
            new[] { "there is no summons to answer", "这次召集已经没有了" },
            new[] { "too late: they have already left", "已经出发了" },
            new[] { "you have not summoned anyone", "你没有在召集" },
            new[] { "a match is still being fought on zone", "这个产区上一局还在打：等队友打完或离开" },
            new[] { "that zone belongs to someone in your party", "这个产区是队友的：不打自己队里人的产区" },
            new[] { "closed after changing hands", "这个产区刚换了主人，封闭中：过一阵才能打" },
            new[] { "this zone has no outer wall standing", "这个产区一段外墙都不剩：打不了产区 PvP" },
            new[] { "you do not have that piece of gear", "你已经没有这件装备了" },
            new[] { "you are not in that channel", "你不在这个频道里" },
            new[] { "you are talking too fast", "说得太快了：等几秒" },
            new[] { "a message is at most", "一句话太长了" },
            new[] { "there is nothing to say", "没有写字" },
            new[] { "a channel name must be", "频道名要 2 到 12 个字" },
            new[] { "a channel name may only", "频道名只能用字母、数字、中文和 _" },
            new[] { "you are already in 3 channels", "自建频道最多加入 3 个：先退出一个" },
            new[] { "that channel is full", "这个频道满了" },
            new[] { "you already liked this level", "这一关你已经点过赞了" },
            new[] { "reach the goal of this level first", "先走到终点才能点赞" },
            new[] { "there is no uploaded level", "这一关已经被删掉了" },
            new[] { "register with the station first", "登记过期了：回到船边重新登记占领" },
            new[] { "you have no zone yet", "你还没有产区：先占领一个无主产区" },
            new[] { "this server already runs", "服务器的房间满了：等一会儿再开" },
            new[] { "that player is not in your party", "对方不在你的队伍里" },
            new[] { "you are already the leader", "你已经是队长了" },
            // 往产区里建（Placing.cs：摆蓝图、现场拼都回这两句）
            new[] { "only the landlord", "只有地主和地主的好友能在这个产区里建" },
            new[] { "a match is being fought", "这个产区正在打：打完再建" },
        };

        // ---- 隔一会儿取一次的（队伍、聊天） ----

        /// <summary>NextAt：下一次什么时候取（Time.unscaledTime；换了地方、换了一局就是马上）。Again：正在取的时候又该取了，回来以后再取一次。</summary>
        sealed class Poll { public float NextAt; public bool Loading, Again; public string At; public ClientCore Core; }

        /// <summary>每帧问一次：到时候了没有。正在连、在主菜单时不取，连上了再说。</summary>
        bool PollDue(Poll p)
        {
            string at = AwayAt;   // P0cApp.Party.cs
            if (at != p.At) { p.At = at; p.NextAt = 0f; }
            if (at == null)
            {
                if (phase != Phase.Playing) return false;
                if (!ReferenceEquals(core, p.Core)) { p.Core = core; p.NextAt = 0f; }
            }
            return Time.unscaledTime >= p.NextAt;
        }

        /// <summary>取一次：every 是没有别的事的话隔几秒再取；take 收下回的话；load 是再取一次的办法。没取到的留着上一次的，隔 AwayEverySec 再试。</summary>
        void PollLoad(Poll p, string pathAndQuery, float every, Action<string> take, Action load)
        {
            p.Loading = true; p.Again = false; p.NextAt = Time.unscaledTime + every;
            long who = me.account;
            StartCoroutine(Http("GET", pathAndQuery, text =>
            {
                p.Loading = false;
                if (me == null || me.account != who) return;   // 等回答的时候换了号
                take(text);
                if (p.Again) load();
            }, why => { p.Loading = false; p.NextAt = Mathf.Min(p.NextAt, Time.unscaledTime + AwayEverySec); }));
        }

        /// <summary>服务器回的表：一行一条、制表符分列。列数不到 minColumns 的行不要（末尾的空行）。</summary>
        static List<string[]> Rows(string text, int minColumns)
        {
            var rows = new List<string[]>();
            foreach (string line in text.Split('\n')) { var f = line.Split('\t'); if (f.Length >= minColumns) rows.Add(f); }
            return rows;
        }
    }
}
