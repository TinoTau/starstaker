// 队伍的按钮出不出现（STN-R159、R160；PartyRules）：谁能邀请、点开一个人的菜单里有哪几项、哪几项要点两下。
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class PartyRulesTests
    {
        static readonly string[] None = new string[0];
        static readonly string[] Two = { "Ann", "Bob" }, Three = { "Ann", "Bob", "Cat" }, Four = { "Ann", "Bob", "Cat", "Dan" };
        static List<PartyAct> Acts(params PartyAct[] a) { return new List<PartyAct>(a); }

        [Fact]
        public void WithoutAPartyAnyoneElseCanBeInvitedOnce()
        {
            Assert.True(PartyRules.CanInvite("Ann", "Zed", "", None, None));
            Assert.True(PartyRules.CanInvite("Ann", "Zed", null, None, None));
            Assert.False(PartyRules.CanInvite("Ann", "ann", "", None, None));            // 自己
            Assert.False(PartyRules.CanInvite("Ann", "Zed", "", None, new[] { "zed" }));  // 已经邀请过
            Assert.False(PartyRules.CanInvite("Ann", "", "", None, None));
        }

        [Fact]
        public void InAPartyOnlyTheLeaderInvitesAndNotPastFour()
        {
            Assert.True(PartyRules.CanInvite("ann", "Zed", "Ann", Three, None));
            Assert.False(PartyRules.CanInvite("Bob", "Zed", "Ann", Three, None));
            Assert.False(PartyRules.CanInvite("Ann", "Zed", "Ann", Four, None));
            Assert.False(PartyRules.CanInvite("Ann", "BOB", "Ann", Two, None));           // 已经在队里
            Assert.Equal(4, PartyRules.Max);
        }

        [Fact]
        public void TheMenuOnAPersonFollowsWhoTheyAreAndWhoLeads()
        {
            Assert.Equal(Acts(PartyAct.Leave), PartyRules.ActsOn("Bob", "bob", "Ann", Two, None, false));
            Assert.Empty(PartyRules.ActsOn("Bob", "Bob", "", None, None, false));
            Assert.Equal(Acts(PartyAct.Promote, PartyAct.Kick, PartyAct.Block), PartyRules.ActsOn("Ann", "Bob", "Ann", Two, None, true));
            Assert.Equal(Acts(PartyAct.AddFriend, PartyAct.Block), PartyRules.ActsOn("Bob", "Ann", "Ann", Two, None, false));     // 队员对队长
            Assert.Equal(Acts(PartyAct.Invite, PartyAct.AddFriend, PartyAct.Block), PartyRules.ActsOn("Ann", "Zed", "Ann", Two, None, false));
            Assert.Equal(Acts(PartyAct.Block), PartyRules.ActsOn("Bob", "Zed", "Ann", Two, None, true));   // 队员不能拉人，路人不是队友
            Assert.Equal(Acts(PartyAct.Invite, PartyAct.Block), PartyRules.ActsOn("Ann", "Zed", "", None, None, true));
        }

        // 坐船来打的 PvP 队长开（GDD-06-R049），守自己产区的是地主开；别的谁开都行。一方几个人：选的和去的取大的
        [Fact]
        public void OnlyTheLeaderOpensShipPvpAndEveryoneWhoComesHasASeat()
        {
            foreach (string side in new[] { "att", "", null }) Assert.True(PartyRules.OnlyLeaderOpens("pvp", side));
            Assert.False(PartyRules.OnlyLeaderOpens("pvp", "def"));
            Assert.True(PartyRules.OnlyLeaderOpens("dualship", "")); Assert.True(PartyRules.OnlyLeaderOpens("squad", ""));
            foreach (string mode in new[] { "pve", "claim", "level", "visit", "station", "no-such-mode" }) Assert.False(PartyRules.OnlyLeaderOpens(mode, ""));
            Assert.Equal(3, PartyRules.PerSide(1, 3)); Assert.Equal(4, PartyRules.PerSide(4, 2)); Assert.Equal(1, PartyRules.PerSide(1, 1));
        }

        [Fact]
        public void LeavingKickingAndBlockingTakeTwoTaps()
        {
            foreach (var a in new[] { PartyAct.Leave, PartyAct.Kick, PartyAct.Block }) Assert.True(PartyRules.NeedsTwoTaps(a));
            foreach (var a in new[] { PartyAct.Invite, PartyAct.Promote, PartyAct.AddFriend }) Assert.False(PartyRules.NeedsTwoTaps(a));
        }
    }
}
