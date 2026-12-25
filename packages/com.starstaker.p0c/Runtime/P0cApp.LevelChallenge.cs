// 挑战别人传上来的一关（STN-R157）：一个人在本机玩，几个人进服务器上的房间（LevelChallenge，规矩和测试在模拟里）。有队友时先召集（P0cApp.Summon.cs），答了“去”的一起进。
// 本机玩：取蓝图 → 在这个进程里开房间（LocalMatch，和试玩自己的同一条路）→ 走到终点把录像发给服务器，它重放一遍认了才记通关、用时，之后才能点赞。
// 玩的时候断了网不要紧：录像留在手里，隔一会儿、回到操作台时再发（没发出去就关了游戏的不算）。
using System;
using System.Collections.Generic;
using System.Globalization;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>在操作台上按了“挑战选中的这一关”：有队友先召集，人留在站里；没有队伍就自己玩。</summary>
        void ChallengeLevel(string id)
        {
            if (SummonFirst("?mode=level&level=" + id + "&bots=0")) { CloseStationPanel(); return; }
            StartCoroutine(ChallengeAlone(id, false));
        }

        /// <summary>
        /// 自己一个人在本机挑战：先取蓝图（取不到就留在原地说原因），再开始。summoned：召集了、没人一起去——这时人可能已经不在操作台跟前，在哪都停下来。
        /// </summary>
        System.Collections.IEnumerator ChallengeAlone(string id, bool summoned)
        {
            levelMsg = T("fetching the level...", "正在取这一关……");
            LevelBlueprint bp = null;
            yield return Http("GET", "/levels/" + id,
                text => { try { bp = LevelBlueprint.Parse(text); } catch (Exception e) { levelMsg = T("the level could not be read: ", "这一关读不懂：") + e.Message; } },
                why => levelMsg = T("could not get the level: ", "没取到这一关：") + why);
            if (summoned && bp == null) SummonSay(levelMsg);   // 操作台的面板已经收起来了：原因写在看得到的地方
            if (bp == null || (!summoned && !InStation)) yield break;   // 等的时候人已经离开了空间站
            levelMsg = "";
            if (summoned) DropEverything(); else { CloseStationPanel(); LeaveStationQuietly(); }
            joinMsg = ""; innerEntry = InnerEntry.HiddenDoor;
            StartLocal(bp); localToLab = true; playingLevel = id;
            StartCoroutine(Http("POST", "/levels/" + id + "/play", _ => { }, why => Debug.Log("the play was not counted: " + why)));   // 次数没记上不打扰玩家
        }

        /// <summary>多人：进召集开的那一间（关卡的蓝图服务器在欢迎消息之前发来，客户端登记了就认得，SLevel）。离开后回安保测试房间。</summary>
        void ChallengeInRoom(string id)
        {
            stationRoom = StationRoomKind.Security.ToString(); playingLevel = id; joinMsg = ""; innerEntry = InnerEntry.HiddenDoor; outerQuery = null;
            ConnectTo(SummonedQuery, true);   // 不经过玩法表：mode 是运输船去向里选着的那一种（Unity 第三十九次查看：挑战进了壳中斗）
        }

        /// <summary>通关以后顶上那一条：谁按的停止按钮（他走了也还写他的昵称）；中途进来的不知道是谁，就不写。</summary>
        string LevelClearedText()
        {
            string by = core.InnerClearedByMe ? T("you", "你") : core.InnerClearedName;
            return T("LEVEL CLEARED" + (by != null ? " by " + by : "") + ". Keep playing, or", "已通关" + (by != null ? "（" + by + "）" : "") + "。可以接着玩，或者");
        }

        // ---- 成绩 ----

        sealed class Run { public string Id, Proof; public bool Sending; public float Again; }
        readonly List<Run> runs = new List<Run>(); const float RunAgainSec = 20f;   // 占位：没发出去的隔多久再发
        string clearedLevel;   // 最后一次服务器认了的那一关：这以后才能点赞

        /// <summary>在本机走到了终点（PlaytestWatch）。</summary>
        void ChallengeDone(string id, LevelProof proof)
        {
            if (proof == null) return;
            runs.Add(new Run { Id = id, Proof = proof.ToText() }); ChallengeRuns();
        }

        /// <summary>每帧：把还没交上去的成绩交上去。</summary>
        void ChallengeRuns()
        {
            for (int k = 0; k < runs.Count; k++)
                if (!runs[k].Sending && Time.unscaledTime >= runs[k].Again) { runs[k].Sending = true; StartCoroutine(SendRun(runs[k])); }
        }

        System.Collections.IEnumerator SendRun(Run run)
        {
            return Http("POST", "/levels/" + run.Id + "/clear",
                said =>
                {
                    runs.Remove(run); clearedLevel = run.Id;
                    var w = said.Split(' '); float sec; string time = w.Length > 1 && float.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out sec) ? (Mathf.Floor(sec * 10f) / 10f).ToString("0.0", CultureInfo.InvariantCulture) : "?";
                    Feed(w.Length > 2 ? T("a new solo best: " + time + " s", "新的单人最快：" + time + " 秒") : T("your clear is recorded: " + time + " s", "成绩记上了：" + time + " 秒"));
                },
                why =>
                {
                    run.Sending = false;
                    if (httpCode == 0 || httpCode == 429 || httpCode >= 500) { if (run.Again == 0f) Feed(T("the clear could not be sent yet, trying again: ", "成绩还没交上去，过一会儿再试：") + why); run.Again = Time.unscaledTime + RunAgainSec; return; }   // 网断了、太频繁、服务器出错：留着再发
                    runs.Remove(run); Feed(T("the clear was not counted: ", "成绩没算数：") + why);
                }, run.Proof);
        }

        bool liking;   // 点了赞、服务器还没回：按钮写“点赞中”，再点不重发
        void LikePressed()
        {
            if (liking) return;
            liking = true; string id = playingLevel;
            StartCoroutine(Http("POST", "/levels/" + id + "/like?", _ => { liking = false; likedLevel = id; Feed(T("liked", "已点赞")); }, why => { liking = false; if (httpCode == 403) likedLevel = id; /* 点过了（或者点不了）：按钮收起来 */ Feed(T("not liked: ", "没点上：") + why); }));
        }

        /// <summary>自己到过终点、服务器已经记上了、还没点过：可以点赞（ARC-R16a、R192）。在服务器的房间里玩的，到终点那一下就记上了。</summary>
        bool CanLike { get { return playingLevel != null && innerMyTime >= 0f && likedLevel != playingLevel && (localMatch == null || clearedLevel == playingLevel); } }
    }
}
