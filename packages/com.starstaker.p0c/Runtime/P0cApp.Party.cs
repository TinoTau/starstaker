// 队伍，客户端这一半里“知道什么、告诉服务器什么”（STN-R159、R160，归档 V0.27.5；服务器那一半在 server/StarStaker.Server/PartyApi.cs）：
//   GET /party 取自己眼里的队伍：进游戏、每连上一局、收到队伍的提示、每个操作以后各取一次；有队伍时隔 PartyEverySec 再取（队友在哪儿会变）。
//   没连着对局（宇宙里、休闲街、本机玩关卡）时每 AwayEverySec 带着 at= 问一次：问着就算在线，服务器替我收着的提示从回答里来，和推来的走同一段（ServerNotice）。
//   画在屏幕上的（队伍框、菜单、邀请弹窗）和点击在 P0cApp.PartyGui.cs；按钮出不出现的规矩在 StarStaker.Sim/PartyRules.cs。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        [Serializable] sealed class PartyMember { public string nickname = "", where = ""; public bool online, leader; }
        [Serializable] sealed class PartyNotice { public int kind = 0; public string about = ""; }
        [Serializable] sealed class PartyReply { public string leader = "", inviteFrom = ""; public float inviteLeft = 0f; public PartyMember[] members = new PartyMember[0]; public string[] outgoing = new string[0]; public PartyNotice[] notices = new PartyNotice[0]; public SummonReply summon = new SummonReply(); }

        const float AwayEverySec = 5f;     // 没连着对局时多久问一次（服务器 15 秒没来问就不算在线，r644 先定的第 6 条）
        const float PartyEverySec = 10f;   // 占位：连着对局、有队伍（或者有没答的邀请）时多久重取一次

        PartyReply partyNow = new PartyReply();
        readonly List<string> partyNames = new List<string>();   // 队里的人（连自己，按进队先后）；没有队伍是空的
        float partyNextAt, inviteUntil;                          // inviteUntil：手上那份邀请到什么时候作废（Time.unscaledTime）
        bool partyLoading, partyAgain, partyBusy;                // partyAgain：正在取的时候又该取了；partyBusy：有一个操作还没回来
        string partyAt, inviteMsg = "", awaySaid = "";           // inviteMsg：点“接受”没成的原因；awaySaid：没有消息栏的地方（宇宙、休闲街）写在队伍框下面的一句
        float awaySaidUntil;
        ClientCore partyCore;                                    // 上一次取队伍时连着的那一局：换了一局就重取

        /// <summary>没连着对局时人在哪（GET /party 的 at=，服务器的 Presence.AwayPlaces）；连着的是 null。</summary>
        string AwayAt { get { return InSpace ? "space" : InLeisure ? "leisure" : localMatch != null ? "level" : null; } }
        bool HasInvite { get { return partyNow.inviteFrom.Length > 0 && Time.unscaledTime < inviteUntil; } }
        bool IsTeammate(string nickname) { for (int i = 0; i < partyNames.Count; i++) if (PartyRules.Same(partyNames[i], nickname)) return true; return false; }
        bool CanInvite(string nickname) { return me != null && PartyRules.CanInvite(me.nickname, nickname, partyNow.leader, partyNames, partyNow.outgoing); }

        /// <summary>每帧一次（Update 开头，在宇宙里、休闲街里也走）：到时候了就取一次队伍。</summary>
        void PartyStep()
        {
            if (me == null) return;
            SummonStep();   // 召集出发了就走（P0cApp.Summon.cs）
            string at = AwayAt;
            if (at != partyAt) { partyAt = at; partyNextAt = 0f; }
            if (at == null)
            {
                if (phase != Phase.Playing) return;   // 正在连、在主菜单：连上了再取
                if (!ReferenceEquals(core, partyCore)) { partyCore = core; partyNextAt = 0f; }
            }
            if (Time.unscaledTime >= partyNextAt) LoadParty();
        }

        void LoadParty()
        {
            if (me == null) return;
            if (partyLoading) { partyAgain = true; return; }
            partyLoading = true; partyAgain = false;
            string at = AwayAt; long who = me.account;
            partyNextAt = Time.unscaledTime + (at != null ? AwayEverySec : PartyEverySec);
            StartCoroutine(Http("GET", "/party" + (at != null ? "?at=" + at : ""), text =>
            {
                partyLoading = false;
                if (me == null || me.account != who) return;   // 等回答的时候换了号
                TakeParty(JsonUtility.FromJson<PartyReply>(text) ?? new PartyReply());
                if (partyAgain) LoadParty();
            }, why => partyLoading = false));   // 没取到：到时候再取，屏幕上留着上一次的
        }

        void TakeParty(PartyReply r)
        {
            bool fresh = r.inviteFrom.Length > 0 && r.inviteFrom != partyNow.inviteFrom;
            partyNow = r; partyNames.Clear();
            foreach (var m in r.members) partyNames.Add(m.nickname);
            inviteUntil = Time.unscaledTime + r.inviteLeft;
            if (r.inviteFrom.Length == 0 || fresh) inviteMsg = "";
            if (fresh && InSpace) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }   // 手动飞的时候鼠标锁着：放开，才点得到“接受”“拒绝”
            if (AwayAt == null && partyNames.Count == 0 && r.outgoing.Length == 0) partyNextAt = float.PositiveInfinity;   // 连着对局、没有队伍：等推来的提示，不用隔一会儿问
            TakeSummon();
            ChatAfterParty();   // 进了队、出了队：聊天的标签跟着变
            bool friends = false;
            foreach (var n in r.notices) friends |= !ServerNotice((byte)n.kind, n.about);   // 队伍的提示：回答里已经是最新的队伍，不用再取
            if (friends) LoadFriends();
        }

        /// <summary>换号、退出登录：不留上一个号的队伍。</summary>
        void ForgetParty() { ForgetChat(); partyNow = new PartyReply(); partyNames.Clear(); partyMenu = null; partyCore = null; partyNextAt = 0f; inviteMsg = ""; awaySaid = ""; summonSeen = summonDone = 0; }

        /// <summary>发一个队伍的操作（邀请、答复、退队、请出、移交、召集）；nickname 是对方，答复和退队没有；body 是另有内容的（召集）。回来以后重取一次队伍。</summary>
        void PartyPost(string action, string nickname, string done = "", string body = null)
        {
            if (partyBusy) return;   // 上一下还没回来：连点两下不发两次
            partyBusy = true; inviteMsg = "";
            StartCoroutine(Http("POST", "/party/" + action, text => { partyBusy = false; if (done.Length > 0) Tell(done); LoadParty(); }, why =>
            {
                partyBusy = false; string said = Reason(why); if (action == "summon") SummonSay(said); else Tell(said); LoadParty();
                if (action == "accept" || action == "go") inviteMsg = said;
            }, body ?? (nickname != null ? "{\"nickname\":" + J(nickname) + "}" : "{}")));
        }
        void InviteToParty(string nickname) { PartyPost("invite", nickname, T("invited to your party: ", "发出了组队邀请：") + nickname); }

        /// <summary>告诉玩家一句（操作的结果）：好友面板开着就写在面板里（面板压着消息栏），消息栏也写。</summary>
        void Tell(string text) { if (friendsPanel) frMsg = text; SayFeed(text); }
        /// <summary>进消息栏；宇宙里、休闲街里没有消息栏，写在队伍框下面几秒。</summary>
        void SayFeed(string text)
        {
            if (!InSpace && !InLeisure) { Feed(text); return; }
            awaySaid = text; awaySaidUntil = Time.unscaledTime + 6f;
        }

        /// <summary>服务器来的一条提示（推来的、或者替我收着的）写成一句话。是队伍的返回 true（该重取队伍），别的返回 false（该重取好友名单）。</summary>
        bool ServerNotice(byte kind, string about)
        {
            bool self = me != null && PartyRules.Same(me.nickname, about);
            switch (kind)
            {
                case Proto.NoticePartyInvited: return true;   // 屏幕中间有弹窗，消息栏不写
                case Proto.NoticePartyDeclined: SayFeed(about + T(" declined your party invitation", " 拒绝了组队邀请")); return true;
                case Proto.NoticePartyExpired: SayFeed(about + T(" did not take your party invitation", " 没有接受组队邀请")); return true;
                case Proto.NoticePartyWithdrawn: SayFeed(T("the party invitation is off: ", "这份组队邀请作废了：") + about); return true;
                case Proto.NoticePartyJoined: SayFeed(self ? T("you joined the party", "你加入了队伍") : about + T(" joined the party", " 加入了队伍")); return true;
                case Proto.NoticePartyLeft: SayFeed(about + T(" left the party", " 退出了队伍")); return true;
                case Proto.NoticePartyKicked: SayFeed(self ? T("you were removed from the party", "你被请出了队伍") : about + T(" was removed from the party", " 被请出了队伍")); return true;
                case Proto.NoticePartyLeader: SayFeed(self ? T("you are the party leader now", "你现在是队长") : T("the party leader is now ", "队长换成了：") + about); return true;
                case Proto.NoticePartyDisbanded: SayFeed(T("the party is disbanded", "队伍解散了")); return true;
                case Proto.NoticeOnline: SayFeed(T("friend online: ", "好友上线了：") + about); return false;
                case Proto.NoticeOffline: SayFeed(T("friend offline: ", "好友下线了：") + about); return false;
                case Proto.NoticeRequest: SayFeed(T("friend request from ", "收到好友请求：") + about + T(" (FRIENDS key, right)", "（右侧“好友”键）")); return false;
                case Proto.NoticeFriends: SayFeed(T("you are now friends with ", "和你成为好友了：") + about); return false;
                default: return SummonNotice(kind, about);
            }
        }
    }
}
