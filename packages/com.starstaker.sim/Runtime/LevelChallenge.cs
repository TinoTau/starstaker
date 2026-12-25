// 挑战别人传上来的一关（STN-R157“采用并行的方法，单人在本机玩，多人在服务器上建房间”）：
//   一个人：在本机开房间玩（LocalMatch），走到终点把录像发给服务器；服务器用正式的模拟重放一遍（比照着玩快得多，也不用一直开着房间），认了才记通关和用时。
//   两个人以上：进服务器上的房间（/ws?mode=level&level=编号，早就有），成绩由那个房间记。组队还没做，做好以后只要把人数交给 InServerRoom。
using System;

namespace StarStaker.Sim
{
    public static class LevelChallenge
    {
        /// <summary>这一队人（1 是自己一个）在哪玩：真是进服务器的房间，假是在本机。</summary>
        public static bool InServerRoom(int players)
        {
            if (players < 1) throw new ArgumentOutOfRangeException("players", "a challenge has at least one player, got " + players);
            return players > 1;
        }

        /// <summary>服务器收到一份录像：读懂、在它自己存着的那一关上重放。走到了终点返回 true，sec 是用时；不认返回 false，why 说明原因。</summary>
        public static bool Judge(LevelBlueprint level, string proofText, out LevelProof proof, out float sec, out string why)
        {
            sec = -1f; proof = null;
            if (string.IsNullOrEmpty(proofText)) { why = "nothing was sent"; return false; }
            if (proofText.Length > LevelUpload.MaxChars) { why = "the recording is longer than " + LevelUpload.MaxChars + " characters"; return false; }
            try { proof = LevelProof.Parse(proofText); }
            catch (Exception e) when (e is FormatException || e is OverflowException) { why = "not a recording: " + e.Message; return false; }
            return level.VerifyClear(proof, out sec, out why);
        }
    }
}
