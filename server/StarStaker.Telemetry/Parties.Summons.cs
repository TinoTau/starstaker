// 召集（STN-R160，照魔兽世界的就位确认；归档 V0.27.5 r648）：队里有人要开一局，问队友“去”还是“不去”，点了“去”的人一起进同一局。
//   队里谁开局都行（开得了开不了是各玩法自己的规矩，调用方先查过）；一支队伍同时只有一次召集。
//   SummonLife 没答算不去、不在线算不去；都答了自动出发，开局的人也可以不等（DepartNow）。出发以后才答“去”的赶不上。
//   出发：把“谁开的、连哪一局、谁去”放进 TakeDepartures，调用方开好房间回 Opened；去的人各自连进来报 Arrived；ArriveLife 没到的不等了。
//   开局的人退队、被请出、掉线，队伍散了：召集取消。规矩和 Parties.cs 一样：只记在内存里，不加锁，时间由调用方给。
using System;
using System.Collections.Generic;

namespace StarStaker.Telemetry
{
    /// <summary>一个队员对召集的答复（值就是 GET /party 里的数）。</summary>
    public enum SummonAnswer : byte { Waiting = 0, Go = 1, Stay = 2 }

    /// <summary>召集去哪一局：Query 是开局的人自己要连的那一局的地址（服务器照它开房间）；别的是给队友看的——Mode 玩法、Zone 哪一号产区、Civ 文明等级、Side 产区 PvP 的攻守（att、def）、Level 哪一关（编号）、Title 关卡的名字；用不上的是空的。</summary>
    public sealed class SummonPlace { public string Query, Mode, Zone = "", Side = "", Level = "", Title = ""; public int Civ; }

    /// <summary>该出发了：By 开的局，Going 是一起去的人（不含 By）。</summary>
    public sealed class Departure { public int Id; public string By; public SummonPlace Place; public readonly List<string> Going = new List<string>(); }

    /// <summary>一个人眼里的召集。Departed：出发了，该他连进去了（到了就不再有）。Size：出发的一共几个人（连开局的；出发以前是 0）。Answers：别的队员的答复，按进队先后。</summary>
    public sealed class SummonView
    {
        public int Id; public string By; public SummonPlace Place; public bool Departed; public int Size; public double LeftSec;
        public readonly List<KeyValuePair<string, SummonAnswer>> Answers = new List<KeyValuePair<string, SummonAnswer>>();
    }

    public sealed partial class Parties
    {
        public static readonly TimeSpan SummonLife = TimeSpan.FromSeconds(30);   // 占位：多久没答算不去
        public static readonly TimeSpan ArriveLife = TimeSpan.FromSeconds(30);   // 占位：出发以后最多等多久，没到的不等了

        sealed class Summons
        {
            public int Id; public string By; public SummonPlace Place; public DateTime AtUtc; public bool Departed; public int Size;
            public readonly Dictionary<string, SummonAnswer> Answers = new Dictionary<string, SummonAnswer>();   // 不含 By
            public readonly HashSet<string> Coming = new HashSet<string>();                                      // 出发以后：还没到的人（含 By）
            /// <summary>who 答了什么；没问过他是 null。</summary>
            public SummonAnswer? Of(string who) { SummonAnswer a; return Answers.TryGetValue(who, out a) ? a : (SummonAnswer?)null; }
            public bool AllAnswered { get { foreach (var a in Answers.Values) if (a == SummonAnswer.Waiting) return false; return true; } }
        }
        int nextSummon = 1;
        readonly List<Departure> departures = new List<Departure>();

        /// <summary>取走该出发的（调用方开房间，开成没开成都要回 Opened）。</summary>
        public List<Departure> TakeDepartures() { var got = new List<Departure>(departures); departures.Clear(); return got; }

        /// <summary>who 召集队友去 place。成了返回 null；队友都不在线就当场出发。</summary>
        public string Summon(string who, SummonPlace place, DateTime nowUtc)
        {
            Party p;
            if (!partyOf.TryGetValue(who, out p)) return "you are not in a party";
            if (p.Summon != null) return "your party is already being summoned: wait a moment";
            var s = p.Summon = new Summons { Id = nextSummon++, By = who, Place = place, AtUtc = nowUtc };
            foreach (string m in p.Members)
            {
                if (m == who) continue;
                bool here = online(m);
                s.Answers[m] = here ? SummonAnswer.Waiting : SummonAnswer.Stay;
                if (here) Say(m, PartyNews.Summoned, who);
            }
            if (s.AllAnswered) Depart(p);
            return null;
        }

        /// <summary>who 答他队里的那次召集；出发之前可以改主意。最后一个人答完就出发。</summary>
        public string AnswerSummon(string who, bool go, DateTime nowUtc)
        {
            Party p; SummonAnswer had;
            if (!partyOf.TryGetValue(who, out p) || p.Summon == null || !p.Summon.Answers.TryGetValue(who, out had)) return "there is no summons to answer";
            if (p.Summon.Departed || nowUtc - p.Summon.AtUtc >= SummonLife) return "too late: they have already left";
            var now = go ? SummonAnswer.Go : SummonAnswer.Stay;
            if (had == now) return null;
            p.Summon.Answers[who] = now;
            Say(p.Summon.By, go ? PartyNews.SummonGo : PartyNews.SummonStay, who);
            if (p.Summon.AllAnswered) Depart(p);
            return null;
        }

        /// <summary>开局的人按“出发”：不等没答的了。</summary>
        public string DepartNow(string who) { Party p; string bad = MySummon(who, out p); if (bad == null) Depart(p); return bad; }
        /// <summary>开局的人不开了。</summary>
        public string CancelSummon(string who) { Party p; string bad = MySummon(who, out p); if (bad == null) CallOff(p); return bad; }

        string MySummon(string who, out Party p)
        {
            if (!partyOf.TryGetValue(who, out p) || p.Summon == null || p.Summon.By != who) return "you have not summoned anyone";
            return p.Summon.Departed ? "too late: they have already left" : null;
        }

        /// <summary>出发：定下谁去，交给调用方开房间（Opened 之前谁也不通知）。</summary>
        void Depart(Party p)
        {
            var s = p.Summon; s.Departed = true;
            var d = new Departure { Id = s.Id, By = s.By, Place = s.Place };
            foreach (string m in p.Members) if (s.Of(m) == SummonAnswer.Go && online(m)) d.Going.Add(m);
            s.Coming.Add(s.By); foreach (string m in d.Going) s.Coming.Add(m);
            s.Size = d.Going.Count + 1;
            departures.Add(d);
        }

        /// <summary>by 的那一局开好了没有。开好了：告诉去的人该进了，没答的人“没赶上”；没开成：召集取消。</summary>
        public void Opened(string by, bool ok, DateTime nowUtc)
        {
            Party p;
            if (!partyOf.TryGetValue(by, out p) || p.Summon == null || p.Summon.By != by || !p.Summon.Departed) return;
            var s = p.Summon;
            if (!ok) { CallOff(p); return; }
            s.AtUtc = nowUtc;   // 从这时起等人到
            foreach (string m in p.Members)
                if (s.Coming.Contains(m)) Say(m, PartyNews.SummonDepart, by);
                else if (s.Of(m) == SummonAnswer.Waiting) Say(m, PartyNews.SummonMissed, by);
        }

        /// <summary>who 连进召集的那一局了。都到了，这次召集就完了（可以再开下一次）。</summary>
        public void Arrived(string who)
        {
            Party p;
            if (!partyOf.TryGetValue(who, out p) || p.Summon == null || !p.Summon.Departed) return;
            NotWaitedFor(p, who);
        }

        /// <summary>出发以后不再等 who（到了，或者离队了）；一个都不用等了，这次召集就完了。</summary>
        static void NotWaitedFor(Party p, string who) { p.Summon.Coming.Remove(who); if (p.Summon.Coming.Count == 0) p.Summon = null; }

        /// <summary>召集不算了：告诉问过的人（自己答了“不去”的不用告诉）。</summary>
        void CallOff(Party p)
        {
            var s = p.Summon; p.Summon = null;
            foreach (string m in p.Members) if (s.Of(m) == SummonAnswer.Waiting || s.Of(m) == SummonAnswer.Go) Say(m, PartyNews.SummonOff, s.By);
        }

        /// <summary>who 离队了：开局的是他就取消（已经出发的不受影响），否则不再等他答、不再等他到。</summary>
        void LeaveSummon(Party p, string who)
        {
            var s = p.Summon;
            if (s == null) return;
            if (s.Departed) { NotWaitedFor(p, who); return; }
            s.Answers.Remove(who);
            if (s.By == who || p.Members.Count <= 1) CallOff(p);
            else if (s.AllAnswered) Depart(p);
        }

        /// <summary>隔一会儿叫一次（Expire 里）：不在线的算不去；时间到了没答的算不去，出发；开局的人自己掉线了就取消；出发以后没到的不等了。</summary>
        void ExpireSummon(Party p, DateTime nowUtc)
        {
            var s = p.Summon;
            if (s == null) return;
            if (s.Departed) { if (nowUtc - s.AtUtc >= ArriveLife) p.Summon = null; return; }
            if (!online(s.By)) { CallOff(p); return; }
            foreach (string m in p.Members) if (s.Of(m) == SummonAnswer.Waiting && !online(m)) s.Answers[m] = SummonAnswer.Stay;
            if (s.AllAnswered || nowUtc - s.AtUtc >= SummonLife) Depart(p);
        }

        /// <summary>who 眼里的召集：正在问的（全队都看得到）；出发以后只有还没到的人看得到。没有是 null。</summary>
        public SummonView SummonOf(string who, DateTime nowUtc)
        {
            Party p;
            if (!partyOf.TryGetValue(who, out p) || p.Summon == null) return null;
            var s = p.Summon;
            if (s.Departed ? !s.Coming.Contains(who) : who != s.By && !s.Answers.ContainsKey(who)) return null;   // 召集以后才进队的人没被问到
            var v = new SummonView { Id = s.Id, By = s.By, Place = s.Place, Departed = s.Departed, Size = s.Size, LeftSec = Math.Max(0, ((s.Departed ? ArriveLife : SummonLife) - (nowUtc - s.AtUtc)).TotalSeconds) };
            foreach (string m in p.Members) { var a = s.Of(m); if (a != null) v.Answers.Add(new KeyValuePair<string, SummonAnswer>(m, a.Value)); }
            return v;
        }
    }
}
