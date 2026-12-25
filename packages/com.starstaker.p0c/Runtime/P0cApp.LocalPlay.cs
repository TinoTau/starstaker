// 本机玩关卡（试玩自己的，一个人挑战别人的，STN-R157）：在这个进程里开一个房间（LocalMatch，ARC-09），走的就是联网对局的那套客户端代码，只是消息不过网络。
// 从安保测试房间的操作台来（P0cApp.LevelPlay.cs），退出回那一间。旧的关卡、堡垒编辑器 r641 删了（STN-R135.2、R156），这是从那里搬出来的。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ---- 网络的出入口：联网走 NetSocket，本机试玩走 LocalMatch（同一套客户端代码） ----
        LocalMatch localMatch;
        void NetSend(byte[] data, int len) { if (localMatch != null) localMatch.FromClient(data, len, clockMs); else sock.Send(data, len); }
        int NetReceive(byte[] buf) { return localMatch != null ? localMatch.ToClient(buf) : sock.Receive(buf); }
        NetSocket.State NetStatus { get { return localMatch != null ? NetSocket.State.Open : sock.Status; } }
        void NetClose() { if (localMatch != null) localMatch = null; else sock.Close(); }

        bool localToLab;                  // 从安保测试房间的操作台来试玩的：退出回那一间（Unity 第三十一次查看：原来回了主菜单）
        /// <summary>退出本机的试玩，回到来的地方。</summary>
        void LocalLeave()
        {
            NetClose(); phase = Phase.Menu; status = "";
            if (!localToLab) return;
            localToLab = false; stationRoom = StationRoomKind.Security.ToString(); GoStation();
        }
        /// <summary>在这个进程里开一个房间玩这张关卡（不用服务器）。from：从第几个检查点开始（-1 是起点；LocalMatch）。</summary>
        void StartLocal(LevelBlueprint level, int from = -1)
        {
            core = new ClientCore(); terrainSeen = -1; feed.Clear();
            localMatch = new LocalMatch(level, from); localToLab = false; playingLevel = null;
            innerJoinPending = true; CineStop();   // 试玩也先播闯入的镜头（和玩家看到的一样；空格跳过）
            phase = Phase.Connecting; status = T("starting the test room", "正在开房间……"); helloSent = false; rtcPhase = 0;
        }

        /// <summary>试玩的时候每帧看一眼：通关了就把录像收起来（回拼装台“上传”就亮）。</summary>
        void PlaytestWatch()
        {
            if (!localMatch.Cleared || ReferenceEquals(proofFrom, localMatch)) return;
            proofFrom = localMatch;
            if (playingLevel != null) { ChallengeDone(playingLevel, localMatch.Proof()); return; }   // 挑战别人的：成绩交给服务器
            Clears.Keep(localMatch.Level, localMatch.Proof());   // 拼装台的“上传”问 Clears（P0cApp.LevelPlay.cs）
        }
        LocalMatch proofFrom;
    }
}
