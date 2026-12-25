// 队伍（STN-R159“按魔兽世界的组队方式重新设计”、R160；归档 V0.27.5）：队伍只是一群人，和玩什么无关。
//   拉人：谁都能邀请（不限好友），被对方屏蔽的发不了（只说“发不了”）；对方得在线、没有队伍（PVE-63“该玩家已经有队伍了”）、手上没有别的邀请。
//   没有队伍的人邀请了别人，对方接受的那一下队伍成立，邀请的人是队长（GDD-06-R049）；最多 Max 人。邀请 InviteLife 没答作废。
//   队长：邀请、请出、移交。队员：随时退队。队长退了交给最早进队的人；只剩一个人就解散。
//   掉线的人留在队里（不自动踢）；全队都不在线满 EmptyLife 才收掉。
//   只记在内存里（服务器重启队伍就散），人按家当的键（AccountInfo.Identity）记。不加锁：调用方自己串行（服务器拿着 gate）。
//   每一步谁该知道什么记在 News 里，调用方取走（TakeNews）推给各人。召集（一起进对局）在 Parties.Summons.cs。
using System;
using System.Collections.Generic;
using StarStaker.Sim.Net;

namespace StarStaker.Telemetry
{
    /// <summary>队伍里出的事（值就是推给客户端的 SNotice 种类，一处定）。</summary>
    public enum PartyNews : byte
    {
        Invited = Proto.NoticePartyInvited, Declined = Proto.NoticePartyDeclined, Expired = Proto.NoticePartyExpired, Withdrawn = Proto.NoticePartyWithdrawn,
        Joined = Proto.NoticePartyJoined, Left = Proto.NoticePartyLeft, Kicked = Proto.NoticePartyKicked, Leader = Proto.NoticePartyLeader, Disbanded = Proto.NoticePartyDisbanded,
        Summoned = Proto.NoticeSummoned, SummonGo = Proto.NoticeSummonGo, SummonStay = Proto.NoticeSummonStay, SummonDepart = Proto.NoticeSummonDepart, SummonOff = Proto.NoticeSummonOff, SummonMissed = Proto.NoticeSummonMissed,
    }

    /// <summary>告诉 To 一件事，About 是说的谁（都是家当的键；解散没有 About）。</summary>
    public struct PartyEvent { public string To, About; public PartyNews What; }

    /// <summary>一个人眼里的队伍：成员（按进队先后）、队长；别人发给他、还没答的邀请；他这边发出去还没答的。</summary>
    public sealed class PartyView
    {
        public string Leader; public readonly List<string> Members = new List<string>();
        public string InviteFrom; public double InviteLeftSec;
        public readonly List<string> Outgoing = new List<string>();
    }

    public sealed partial class Parties
    {
        public const int Max = StarStaker.Sim.PartyRules.Max;
        public static readonly TimeSpan InviteLife = TimeSpan.FromSeconds(60);   // 占位：邀请多久没答作废
        public static readonly TimeSpan EmptyLife = TimeSpan.FromMinutes(30);    // 占位：全队都不在线多久收掉

        sealed class Party { public int Id; public string Leader; public readonly List<string> Members = new List<string>(); public DateTime SeenUtc; public Summons Summon; }
        /// <summary>Party：发的时候邀请的人所在的队伍（0 是他那时还没有队伍，对方接受时成立）。</summary>
        sealed class Invite { public string From; public int Party; public DateTime AtUtc; }

        readonly Dictionary<string, Party> partyOf = new Dictionary<string, Party>();
        readonly Dictionary<string, Invite> inviteTo = new Dictionary<string, Invite>();   // 一个人手上同时只有一份邀请
        readonly List<PartyEvent> news = new List<PartyEvent>();
        readonly Func<string, string, bool> blocks; readonly Func<string, bool> online;
        int nextId = 1;

        /// <summary>blocks(a, b)：a 是不是屏蔽了 b。online(who)：这个人此刻收不收得到邀请。</summary>
        public Parties(Func<string, string, bool> blocks, Func<string, bool> online) { this.blocks = blocks; this.online = online; }

        /// <summary>取走攒下的事（调用方推给各人）。</summary>
        public List<PartyEvent> TakeNews() { var got = new List<PartyEvent>(news); news.Clear(); return got; }
        void Say(string to, PartyNews what, string about) { news.Add(new PartyEvent { To = to, What = what, About = about }); }
        void SayAll(Party p, PartyNews what, string about) { foreach (string m in p.Members) Say(m, what, about); }

        /// <summary>这个人的队友（连自己，按进队先后）；没有队伍是 null。</summary>
        public IReadOnlyList<string> MembersOf(string who) { Party p; return partyOf.TryGetValue(who, out p) ? p.Members : null; }
        /// <summary>这个人所在队伍的编号（小队频道用）；没有队伍是 0。</summary>
        public int IdOf(string who) { Party p; return partyOf.TryGetValue(who, out p) ? p.Id : 0; }
        /// <summary>这个人所在队伍的队长；没有队伍是 null。</summary>
        public string LeaderOf(string who) { Party p; return partyOf.TryGetValue(who, out p) ? p.Leader : null; }
        public int PartyCount { get { var seen = new HashSet<int>(); foreach (var p in partyOf.Values) seen.Add(p.Id); return seen.Count; } }

        bool Live(Invite v, DateTime nowUtc) { return nowUtc - v.AtUtc < InviteLife; }

        /// <summary>from 邀请 to。成了返回 null（to 收到 Invited），否则是原因。</summary>
        public string InvitePlayer(string from, string to, DateTime nowUtc)
        {
            if (from == to) return "that is you";
            Party mine; partyOf.TryGetValue(from, out mine);
            if (mine != null && mine.Leader != from) return "only the party leader can invite";
            if (mine != null && mine.Members.Count >= Max) return "your party is full";
            if (blocks(from, to)) return "you blocked that player: unblock first";
            if (blocks(to, from)) return "you cannot invite that player";   // 不说被屏蔽了（STN-R63）
            if (!online(to)) return "that player is not online";
            Party theirs;
            if (partyOf.TryGetValue(to, out theirs)) return theirs == mine ? "that player is already in your party" : "that player is already in a party";   // PVE-63
            Invite had;
            if (inviteTo.TryGetValue(to, out had) && Live(had, nowUtc)) return had.From == from ? "you have already invited that player" : "that player is answering another invitation";
            Withdraw(to);   // 过了期还没收走的那一份：先作废
            inviteTo[to] = new Invite { From = from, Party = mine != null ? mine.Id : 0, AtUtc = nowUtc };
            Say(to, PartyNews.Invited, from);
            return null;
        }

        /// <summary>who 答他手上的那份邀请。接受：进队（邀请的人还没有队伍就成立一支，他是队长）。成了返回 null。</summary>
        public string Answer(string who, bool accept, DateTime nowUtc)
        {
            Invite v;
            if (!inviteTo.TryGetValue(who, out v) || !Live(v, nowUtc)) return "there is no invitation to answer (or it expired)";
            if (!accept) { inviteTo.Remove(who); Say(v.From, PartyNews.Declined, who); return null; }
            // 邀请的人后来退了队、被请出、进了别人的队，队伍散了：那时这份邀请就已经作废了（WithdrawBy、WithdrawOf），走不到这里
            Party p; partyOf.TryGetValue(v.From, out p);
            if (p != null && p.Members.Count >= Max) return "that party is full";
            inviteTo.Remove(who);
            if (p == null)
            {
                p = new Party { Id = nextId++, Leader = v.From, SeenUtc = nowUtc };
                p.Members.Add(v.From); partyOf[v.From] = p;
                foreach (var other in inviteTo.Values) if (other.From == v.From && other.Party == 0) other.Party = p.Id;   // 他发出去的别的邀请：进的就是这一支
                Withdraw(v.From);   // 他手上别人发来的那份：有队伍了，不算了
            }
            p.Members.Add(who); partyOf[who] = p;
            WithdrawBy(who);   // 进了别人的队：自己原来发出去的邀请作废
            SayAll(p, PartyNews.Joined, who);
            return null;
        }

        /// <summary>who 手上的那份邀请不算了（他有队伍了）：告诉邀请的人对方没接。</summary>
        void Withdraw(string who)
        {
            Invite v;
            if (!inviteTo.TryGetValue(who, out v)) return;
            inviteTo.Remove(who); Say(who, PartyNews.Withdrawn, v.From); Say(v.From, PartyNews.Expired, who);
        }
        /// <summary>from 发出去的邀请都作废（他进了别人的队、退了队），告诉收到的人。</summary>
        void WithdrawBy(string from) { WithdrawWhere(v => v.From == from); }
        /// <summary>请人进 party 这支队伍的邀请都作废（队伍散了）。</summary>
        void WithdrawOf(int party) { WithdrawWhere(v => v.Party == party); }
        void WithdrawWhere(Func<Invite, bool> which)
        {
            var gone = new List<string>();
            foreach (var kv in inviteTo) if (which(kv.Value)) gone.Add(kv.Key);
            foreach (string to in gone) { Say(to, PartyNews.Withdrawn, inviteTo[to].From); inviteTo.Remove(to); }
        }

        /// <summary>退队。</summary>
        public string Leave(string who)
        {
            Party p;
            if (!partyOf.TryGetValue(who, out p)) return "you are not in a party";
            Remove(p, who); WithdrawBy(who); SayAll(p, PartyNews.Left, who);
            Settle(p);
            return null;
        }

        /// <summary>队长把 who 请出去。</summary>
        public string Kick(string leader, string who)
        {
            Party p;
            if (!partyOf.TryGetValue(leader, out p)) return "you are not in a party";
            if (p.Leader != leader) return "only the party leader can remove a member";
            if (who == leader) return "that is you: leave the party instead";
            if (!p.Members.Contains(who)) return "that player is not in your party";
            Remove(p, who); WithdrawBy(who); Say(who, PartyNews.Kicked, who); SayAll(p, PartyNews.Kicked, who);
            Settle(p);
            return null;
        }

        /// <summary>队长把队长交给 who。</summary>
        public string Promote(string leader, string who)
        {
            Party p;
            if (!partyOf.TryGetValue(leader, out p)) return "you are not in a party";
            if (p.Leader != leader) return "only the party leader can hand over the lead";
            if (who == leader) return "you are already the leader";
            if (!p.Members.Contains(who)) return "that player is not in your party";
            p.Leader = who; SayAll(p, PartyNews.Leader, who);
            return null;
        }

        void Remove(Party p, string who) { p.Members.Remove(who); partyOf.Remove(who); LeaveSummon(p, who); }

        /// <summary>有人走了以后：只剩一个人就解散（发出去的邀请一并作废）；队长走了交给最早进队的人。</summary>
        void Settle(Party p)
        {
            if (p.Members.Count <= 1)
            {
                WithdrawOf(p.Id);
                foreach (string m in p.Members) { partyOf.Remove(m); Say(m, PartyNews.Disbanded, ""); }
                p.Members.Clear();
                return;
            }
            if (p.Members.Contains(p.Leader)) return;
            p.Leader = p.Members[0]; SayAll(p, PartyNews.Leader, p.Leader);
        }

        /// <summary>隔一会儿叫一次：过期的邀请作废（两边都告诉）；全队都不在线满 EmptyLife 的队伍收掉。</summary>
        public void Expire(DateTime nowUtc)
        {
            List<string> old = null;
            foreach (var kv in inviteTo) if (!Live(kv.Value, nowUtc)) (old ?? (old = new List<string>())).Add(kv.Key);
            if (old != null) foreach (string to in old) Withdraw(to);
            var seen = new HashSet<Party>(); List<Party> dead = null;
            foreach (var p in partyOf.Values)
            {
                if (!seen.Add(p)) continue;
                ExpireSummon(p, nowUtc);
                bool any = false;
                foreach (string m in p.Members) if (online(m)) { any = true; break; }
                if (any) p.SeenUtc = nowUtc;
                else if (nowUtc - p.SeenUtc >= EmptyLife) (dead ?? (dead = new List<Party>())).Add(p);
            }
            if (dead == null) return;
            foreach (var p in dead) { WithdrawOf(p.Id); foreach (string m in p.Members) partyOf.Remove(m); p.Members.Clear(); }
        }

        /// <summary>who 眼里的队伍和邀请（界面每次问的就是这个）。</summary>
        public PartyView ViewOf(string who, DateTime nowUtc)
        {
            var view = new PartyView();
            Party p;
            if (partyOf.TryGetValue(who, out p)) { view.Leader = p.Leader; view.Members.AddRange(p.Members); }
            Invite v;
            if (inviteTo.TryGetValue(who, out v) && Live(v, nowUtc)) { view.InviteFrom = v.From; view.InviteLeftSec = (InviteLife - (nowUtc - v.AtUtc)).TotalSeconds; }
            foreach (var kv in inviteTo)
                if (Live(kv.Value, nowUtc) && (p != null ? kv.Value.Party == p.Id : kv.Value.From == who && kv.Value.Party == 0)) view.Outgoing.Add(kv.Key);
            view.Outgoing.Sort(StringComparer.Ordinal);
            return view;
        }
    }
}
