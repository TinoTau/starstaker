// 队伍里两边都要问的规矩（STN-R159、R160）：一支队伍最多几个人；哪几种对局只有队长能开、一方按几个人开；对着一个人（队伍框的一格、别人头顶的名字、好友名单的一行）此刻能做哪几件事。
// 真正算数的在服务器（StarStaker.Telemetry/Parties.cs）；这里只管按钮出不出现。画面和点击在客户端的 P0cApp.PartyGui.cs。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>对着一个人能做的事（菜单上一项一个，先后就是这个次序）。</summary>
    public enum PartyAct { Invite, Promote, Kick, Leave, AddFriend, Block }

    public static class PartyRules
    {
        /// <summary>一支队伍最多几个人（GDD-06-R049）。</summary>
        public const int Max = 4;

        /// <summary>昵称是不是同一个人：不分大小写（和服务器一样）。</summary>
        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        static bool Has(IReadOnlyList<string> names, string who) { for (int i = 0; i < names.Count; i++) if (Same(names[i], who)) return true; return false; }

        /// <summary>我（me）此刻能不能邀请 who：不是自己，不在我队里，还没邀请过；我没有队伍，或者我是队长而且没满。leader 空的是没有队伍。</summary>
        public static bool CanInvite(string me, string who, string leader, IReadOnlyList<string> members, IReadOnlyList<string> outgoing)
        {
            if (string.IsNullOrEmpty(who) || Same(me, who) || Has(members, who) || Has(outgoing, who)) return false;
            return string.IsNullOrEmpty(leader) || (Same(leader, me) && members.Count < Max);
        }

        /// <summary>点开 who 的菜单里有哪几项。自己：退队（有队伍才有）。队友：移交队长、请出（我是队长才有）。别人：邀请。不是自己的都能加好友（还不是好友）、屏蔽。</summary>
        public static List<PartyAct> ActsOn(string me, string who, string leader, IReadOnlyList<string> members, IReadOnlyList<string> outgoing, bool friend)
        {
            var acts = new List<PartyAct>();
            bool inParty = !string.IsNullOrEmpty(leader);
            if (Same(me, who)) { if (inParty) acts.Add(PartyAct.Leave); return acts; }
            if (CanInvite(me, who, leader, members, outgoing)) acts.Add(PartyAct.Invite);
            if (inParty && Same(leader, me) && Has(members, who)) { acts.Add(PartyAct.Promote); acts.Add(PartyAct.Kick); }
            if (!friend) acts.Add(PartyAct.AddFriend);
            acts.Add(PartyAct.Block);
            return acts;
        }

        /// <summary>有队伍时这一局是不是只有队长能开（GDD-06-R049“进攻方由队长发起”）：坐船来打的 PvP——产区 PvP 的进攻方、双船、战术小队。
        /// mode、side 是连接地址里的那两个词（side 没写算进攻）；守自己产区的（side=def）是地主开，PvE、占领、挑战关卡谁开都行。</summary>
        public static bool OnlyLeaderOpens(string mode, string side) { var e = MatchEntries.Find(mode); return e != null && e.ShipPvp && side != "def"; }

        /// <summary>坐船来打的 PvP 一方按几个人开：开局的人选的；一起去的人比选的多，就按去的人数（多出来的位子由代打补，对面也一样多）。</summary>
        public static int PerSide(int chosen, int going) { return Math.Max(chosen, going); }

        /// <summary>要点两下才做的：退队、请出、屏蔽。</summary>
        public static bool NeedsTwoTaps(PartyAct a) { return a == PartyAct.Leave || a == PartyAct.Kick || a == PartyAct.Block; }
    }
}
