// 召集（STN-R160，规矩在 server/StarStaker.Telemetry/Parties.Summons.cs）：谁能召集、问到谁、都答了自动出发、时间到、按“出发”不等、
// 赶不上、改主意、取消、离队和掉线、没开成、都到了才能再召集。
using System;
using System.Linq;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        static readonly SummonPlace Somewhere = new SummonPlace { Query = "?mode=pve&zone=Ganymede:3&civ=2", Mode = "pve", Zone = "Ganymede:3", Civ = 2 };

        /// <summary>a、b、c 一队（a 队长），攒下的事清掉。</summary>
        static PartyWorld Trio() { var w = new PartyWorld(); w.Join("a", "b"); w.Join("a", "c"); w.News(); return w; }
        /// <summary>该出发的，写成“谁开的:谁去”。</summary>
        static string[] Leaving(PartyWorld w) { return w.P.TakeDepartures().Select(d => d.By + ":" + string.Join(",", d.Going)).ToArray(); }
        static string Answers(PartyWorld w, string who) { var v = w.P.SummonOf(who, T0); return v == null ? null : string.Join(",", v.Answers.Select(x => x.Key + "=" + x.Value)); }

        [Fact]
        public void AnyMemberSummonsAndTheyLeaveOnceEveryoneHasAnswered()
        {
            var w = Trio();
            Assert.Contains("not in a party", w.P.Summon("z", Somewhere, T0));
            Assert.Null(w.P.SummonOf("a", T0));
            // 不是队长也能召集（“队里谁开局都行”）；问到别的每个人，自己不用答
            Assert.Null(w.P.Summon("b", Somewhere, T0));
            Assert.Equal(new[] { "a:Summoned:b", "c:Summoned:b" }, w.News());
            Assert.Equal("a=Waiting,c=Waiting", Answers(w, "b")); Assert.Equal("a=Waiting,c=Waiting", Answers(w, "c"));
            var v = w.P.SummonOf("a", T0 + TimeSpan.FromSeconds(10));
            Assert.Equal("b", v.By); Assert.Equal("Ganymede:3", v.Place.Zone); Assert.False(v.Departed); Assert.Equal(20, v.LeftSec); Assert.Equal(0, v.Size);
            // 一支队伍同时只有一次
            Assert.Contains("already being summoned", w.P.Summon("a", Somewhere, T0));
            // 一个去、一个不去：最后一个答完就出发；开局的人看得到每个人答了什么
            Assert.Null(w.P.AnswerSummon("a", true, T0));
            Assert.Equal(new[] { "b:SummonGo:a" }, w.News()); Assert.Empty(Leaving(w)); Assert.Equal("a=Go,c=Waiting", Answers(w, "b"));
            Assert.Contains("no summons", w.P.AnswerSummon("b", true, T0));   // 开局的人自己不用答
            Assert.Null(w.P.AnswerSummon("c", false, T0));
            Assert.Equal(new[] { "b:SummonStay:c" }, w.News());   // 房间开好之前谁也不通知出发
            Assert.Equal(new[] { "b:a" }, Leaving(w)); Assert.Empty(Leaving(w));
            w.P.Opened("b", true, T0);
            Assert.Equal(new[] { "a:SummonDepart:b", "b:SummonDepart:b" }, w.News());
            // 出发以后：去的人看得到“该进了”，答了不去的看不到
            Assert.True(w.P.SummonOf("a", T0).Departed); Assert.True(w.P.SummonOf("b", T0).Departed); Assert.Equal(2, w.P.SummonOf("a", T0).Size); Assert.Null(w.P.SummonOf("c", T0));
            // 到一个少一个；都到了这次就完了，队伍还在，可以再召集
            w.P.Arrived("b"); Assert.Null(w.P.SummonOf("b", T0)); Assert.NotNull(w.P.SummonOf("a", T0));
            Assert.Contains("already being summoned", w.P.Summon("c", Somewhere, T0));
            w.P.Arrived("a");
            Assert.Equal("a,b,c", w.Members("a"));
            Assert.Null(w.P.Summon("c", Somewhere, T0));
        }

        [Fact]
        public void SilenceForHalfAMinuteCountsAsStayingAndLateAnswersMissIt()
        {
            var w = Trio();
            Assert.Null(w.P.Summon("a", Somewhere, T0)); Assert.Null(w.P.AnswerSummon("b", true, T0)); w.News();
            var end = T0 + Parties.SummonLife;
            w.P.Expire(end - TimeSpan.FromSeconds(1)); Assert.Empty(Leaving(w));
            Assert.Contains("too late", w.P.AnswerSummon("c", true, end));   // 到点了、还没来得及收的那一下
            w.P.Expire(end);
            Assert.Equal(new[] { "a:b" }, Leaving(w));
            w.P.Opened("a", true, end);
            Assert.Equal(new[] { "a:SummonDepart:a", "b:SummonDepart:a", "c:SummonMissed:a" }, w.News());
            Assert.Contains("too late", w.P.AnswerSummon("c", true, end));
            // 答应了没来的：等 ArriveLife 就不等了，队伍可以再召集
            w.P.Arrived("a");
            w.P.Expire(end + Parties.ArriveLife - TimeSpan.FromSeconds(1)); Assert.NotNull(w.P.SummonOf("b", end));
            w.P.Expire(end + Parties.ArriveLife); Assert.Null(w.P.SummonOf("b", end));
            Assert.Null(w.P.Summon("b", Somewhere, end + Parties.ArriveLife));
        }

        [Fact]
        public void TheOneWhoSummonedCanLeaveNowOrCallItOff()
        {
            var w = Trio();
            Assert.Contains("not summoned anyone", w.P.DepartNow("a")); Assert.Contains("not summoned anyone", w.P.CancelSummon("a"));
            Assert.Null(w.P.Summon("a", Somewhere, T0)); w.News();
            Assert.Contains("not summoned anyone", w.P.DepartNow("b")); Assert.Contains("not summoned anyone", w.P.CancelSummon("b"));   // 别人按不了
            // 出发之前可以改主意；同一个答复答两遍不重复通知
            Assert.Null(w.P.AnswerSummon("b", true, T0)); Assert.Null(w.P.AnswerSummon("b", true, T0)); Assert.Null(w.P.AnswerSummon("b", false, T0)); Assert.Null(w.P.AnswerSummon("b", true, T0));
            Assert.Equal(new[] { "a:SummonGo:b", "a:SummonStay:b", "a:SummonGo:b" }, w.News());
            // 按“出发”：没答的不等了
            Assert.Null(w.P.DepartNow("a"));
            Assert.Equal(new[] { "a:b" }, Leaving(w));
            Assert.Contains("too late", w.P.DepartNow("a")); Assert.Contains("too late", w.P.CancelSummon("a")); Assert.Contains("too late", w.P.AnswerSummon("c", true, T0));
            // 房间没开成：答应了的、没答的都知道不算了，可以再来
            w.P.Opened("a", false, T0);
            Assert.Equal(new[] { "b:SummonOff:a", "c:SummonOff:a" }, w.News());
            Assert.Null(w.P.SummonOf("a", T0));
            // 取消：答了不去的不用再告诉他
            Assert.Null(w.P.Summon("a", Somewhere, T0)); Assert.Null(w.P.AnswerSummon("c", false, T0)); w.News();
            Assert.Null(w.P.CancelSummon("a"));
            Assert.Equal(new[] { "b:SummonOff:a" }, w.News()); Assert.Empty(Leaving(w)); Assert.Null(w.P.SummonOf("b", T0));
        }

        [Fact]
        public void OfflineMembersAreNotWaitedForAndLeavingThePartySettlesTheSummons()
        {
            // 不在线的算不去、不问他；都不在线：当场出发（就他一个人）
            var w = Trio();
            w.Offline.Add("b");
            Assert.Null(w.P.Summon("a", Somewhere, T0));
            Assert.Equal(new[] { "c:Summoned:a" }, w.News()); Assert.Equal("b=Stay,c=Waiting", Answers(w, "a"));
            Assert.Null(w.P.CancelSummon("a")); w.Offline.Add("c");
            Assert.Null(w.P.Summon("a", Somewhere, T0)); Assert.Equal(new[] { "a:" }, Leaving(w));
            w.P.Opened("a", true, T0); Assert.Equal(1, w.P.SummonOf("a", T0).Size);
            // 问着的时候掉线：不再等他。答应了又掉线的不带上
            w = Trio();
            Assert.Null(w.P.Summon("a", Somewhere, T0)); Assert.Null(w.P.AnswerSummon("b", true, T0));
            w.Offline.Add("b"); w.Offline.Add("c"); w.P.Expire(T0);
            Assert.Equal(new[] { "a:" }, Leaving(w));
            w.P.Opened("a", true, T0); Assert.Equal(1, w.P.SummonOf("a", T0).Size);   // 出发的人数不算答应了又掉线的
            // 开局的人掉线：取消
            w = Trio();
            Assert.Null(w.P.Summon("a", Somewhere, T0)); w.News();
            w.Offline.Add("a"); w.P.Expire(T0);
            Assert.Equal(new[] { "b:SummonOff:a", "c:SummonOff:a" }, w.News()); Assert.Empty(Leaving(w));
            // 开局的人退队：取消；没答的人退队：不等他了，别人都答了就出发
            w = Trio();
            Assert.Null(w.P.Summon("a", Somewhere, T0)); w.News();
            Assert.Null(w.P.Leave("a"));
            Assert.Equal(new[] { "b:SummonOff:a", "c:SummonOff:a", "b:Left:a", "c:Left:a", "b:Leader:b", "c:Leader:b" }, w.News());
            Assert.Null(w.P.SummonOf("b", T0)); Assert.Empty(Leaving(w));
            w = Trio();
            Assert.Null(w.P.Summon("b", Somewhere, T0)); Assert.Null(w.P.AnswerSummon("a", true, T0));
            Assert.Null(w.P.Kick("a", "c"));
            Assert.Equal(new[] { "b:a" }, Leaving(w));
            // 只剩一个人、队伍散了：召集也没了，不会自己出发
            w = new PartyWorld(); w.Join("a", "b");
            Assert.Null(w.P.Summon("a", Somewhere, T0)); Assert.Null(w.P.Leave("b"));
            Assert.Empty(Leaving(w)); Assert.Null(w.P.SummonOf("a", T0));
            // 召集以后才进队的人：没问到他，看不到，也答不了
            w = Trio();
            Assert.Null(w.P.Summon("a", Somewhere, T0)); w.Join("a", "d");
            Assert.Null(w.P.SummonOf("d", T0)); Assert.Contains("no summons", w.P.AnswerSummon("d", true, T0));
            // 出发以后有人离队：不用等他到
            Assert.Null(w.P.AnswerSummon("b", true, T0)); Assert.Null(w.P.AnswerSummon("c", false, T0)); Leaving(w); w.P.Opened("a", true, T0);
            w.P.Arrived("a"); Assert.Null(w.P.Leave("b"));
            Assert.Null(w.P.Summon("c", Somewhere, T0));
        }
    }
}
