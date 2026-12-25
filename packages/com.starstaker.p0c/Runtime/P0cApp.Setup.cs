// 客户端：镜头的搭建、身份、连接与 WebRTC（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SetupCamera、PlayerKey、IdentityQuery、HttpBase、Connect、ConnectTo、Update、PumpRtc、DrawIdle
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Camera");
                cam = go.AddComponent<Camera>();
                go.tag = "MainCamera";
            }
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.07f, 0.09f);
            cam.fieldOfView = 50f;
            cam.farClipPlane = 300f;
            if (FindAnyObjectByType<Light>() == null)
            {
                var l = new GameObject("Sun").AddComponent<Light>();
                l.type = LightType.Directional;
                l.intensity = 1.2f;
                l.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
                l.shadows = LightShadows.None;
            }
            RenderSettings.ambientLight = new Color(0.45f, 0.47f, 0.52f);
        }


        /// <summary>服务器的网页地址（由对局地址换来：ws→http，去掉 /ws）。不是这种写法的地址返回 null。</summary>
        string HttpBase()
        {
            string http = url.Replace("wss://", "https://").Replace("ws://", "http://");
            return http.EndsWith("/ws") ? http.Substring(0, http.Length - 3) : null;
        }

        void Connect() { outerQuery = null; ConnectTo(summonGoing ? SummonedQuery : RoomQuery(), false); }

        /// <summary>连一个房间。innerPending：是内部关卡，先观战、播完闯入的镜头再进场。</summary>
        void ConnectTo(string query, bool innerPending)
        {
            if (NeedAccount(() => ConnectTo(query, innerPending))) return;   // 先知道是谁：没登录就先起昵称（TPL-R176）
            core = new ClientCore();
            terrainSeen = -1;
            feed.Clear();
            ResetVehicleViews(); BuildReset(); ParkingReset(); pressFrame = -1; pressOnGui = pressLanded = false; guiPressAt = float.NegativeInfinity;   // 换一局：上一局留下的画面、建造、停车场、按键状态都作废
            lastQuery = query;
            backToVisit = backNext; backNext = false;
            zoneBackMode = zoneBackNext; zoneBackNext = -1;   // 这一局是不是从自己产区的游历里开的 PvE（离开时回游历，STN-R87）：只有 StartZonePve 刚说过的那一次连接算
            string target = url + query;
            innerJoinPending = innerPending; CineStop();
            sock.Connect(target, SessionToken);   // 我是谁：客户端的令牌放在请求头里；网页版浏览器自己带 cookie（P0cApp.Account.cs）
            phase = Phase.Connecting;
            status = T("connecting " + target, "正在连接……");
            helloSent = false;
            rtcPhase = 0;
        }

        bool helloSent;

        void Update()
        {
            float dtf = Time.unscaledDeltaTime;
            clockMs += dtf * 1000.0;
            ChallengeRuns();   // 还没交上去的挑战成绩（P0cApp.LevelChallenge.cs）
            ChatStep();    // 聊天：也是（P0cApp.Chat.cs）
            PartyStep();   // 队伍：在宇宙里、休闲街里也要隔几秒问一次（P0cApp.Party.cs）
            if (InLeisure) return;   // 休闲街里：每帧和画面都是它自己的（P0cApp.StationRooms.cs）
            if (SpaceFrameOnly()) return;   // 宇宙、行星轨道上也是（P0cApp.Space.cs）；只有飞去好友产区时后台在连，往下收消息（P0cApp.SpaceArrive.cs）
            TransitStep();   // 进出建筑的通道（ARC-R215）：连接中也要走，镜头在这里摆
            if (phase == Phase.Menu || phase == Phase.Lost) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; DrawIdle(); return; }
            if (localMatch != null) { localMatch.Pump(clockMs); PlaytestWatch(); }   // 本机试玩：房间就开在这个进程里，按真实时间往前走
            if (localMatch != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame && !ChatTyping && !gearOpen) { LocalLeave(); return; }   // 试玩里按 Esc 回来的地方

            var st = NetStatus;
            if (st == NetSocket.State.Closed)
            {
                if (JoinRefused()) return;
                status = phase == Phase.Connecting ? T("cannot join " + url + ": the server is not running, or it refused this room (the reason is in the server window)", "连不上 " + url + "：服务器没开，或者不让进这一局（原因写在服务器的窗口里）")
                    : T("connection closed: the match was closed on the server (if it stopped mid-match, the server hit an error; see room-failures.log in its data folder)", "连接断了：这一局在服务器上关掉了（打到一半断的，是服务器出了错，见数据目录里的 room-failures.log）");
                phase = Phase.Lost;
                return;
            }
            if (st == NetSocket.State.Open && !helloSent)
            {
                int n = core.WriteHello(sendBuf, innerJoinPending ? Proto.SideSpectator : lastQuery.StartsWith("?mode=station") ? (int)Proto.SideAuto : side, tier, SystemInfo.deviceName ?? "player");   // 内部关卡：先观战，播完闯入的镜头再进场
                NetSend(sendBuf, n);
                helloSent = true;
            }

            // 收消息。记录校正前后的预测位置差，用于平滑
            int len;
            Vec2 before = core.Predicted.Pos;
            int corrBefore = core.M.Corrections, warpsBefore = core.M.Warps;
            while ((len = NetReceive(recvBuf)) > 0)
            {
                if (len >= 3 && recvBuf[0] == Proto.SRtcAnswer)
                {
                    int sn = recvBuf[1] | (recvBuf[2] << 8);
                    if (sn > 0 && sn <= len - 3) sock.RtcSetAnswer(Encoding.UTF8.GetString(recvBuf, 3, sn));
                    continue;
                }
                core.OnMessage(recvBuf, len, clockMs);
            }
            while ((len = sock.RtcReceive(recvBuf)) > 0) core.OnMessage(recvBuf, len, clockMs);
            { var before0 = core; EnterBuildingIfInside(); if (!ReferenceEquals(core, before0)) return; }   // 站满了入口的倒计时：换到那一栋的内部房间（ARC-R210）
            if (core.Rejected != 0 && !core.Welcomed)
            {
                // 服务器拒绝了握手（协议版本不符、单位或阵营无效）：它不会再发别的，停下来把原因显示出来
                if (core.Rejected == Proto.RejectInProgress && JoinRefused()) return;
                status = core.RejectText; NetClose(); phase = Phase.Lost;
                return;
            }
            PumpRtc();
            if (core.M.Corrections != corrBefore || core.M.Warps != warpsBefore)
            {
                Vec2 d = before - core.Predicted.Pos;
                bool warped = core.M.Warps != warpsBefore;   // 被传送走了：直接到那一头，不抹平
                if (warped) smoothOffset = Vector3.zero;
                else if (d.LenSq < 9f && !core.OwnShape.Shell) smoothOffset += new Vector3(d.X, 0, d.Z);
                currPos = core.Predicted.Pos; prevPos = currPos;
                currY = prevY = core.Predicted.Y;
            }

            if (core.Welcomed && phase == Phase.Connecting)
            {
                phase = Phase.Playing; status = "";
                if (InStation) devRoomUsed = true;   // 测试开关 start-room.txt 只管第一次进站（P0cApp.StationRooms.cs）
                SizeAnim(core.EntityCount);
                nextTickMs = clockMs; startedMs = clockMs;
                prevPos = currPos = core.Predicted.Pos;
                prevY = currY = core.Predicted.Y;
            }
            if (phase != Phase.Playing) return;
            if (SpaceHoldOrLand()) return;   // 连好了但人还在宇宙的画面里：等落地（P0cApp.SpaceArrive.cs）

            if (core.Terrain != null && core.TerrainVersionSeen != terrainSeen)
            {
                terrainSeen = core.TerrainVersionSeen;
                view.Room = core.Predicted.Room;   // 先换到新场地里的房间再建：从星球那一间离开关卡，回到站里没有那个编号的房间（Unity 第四十一次查看：报空、地面不画）
                view.BuildTerrain(core.Terrain, core.Rules);
                smoothOffset = Vector3.zero;
            }

            InnerEntryStep();
            view.Room = core.Predicted.Room;   // 画面看的是自己所在的房间：镜头、瞄准按这个房间换算，只画这个房间里的（ARC-R146、R155）。预测不换房间，换房间只在读快照时（传送）
            ReadInput();

            // 固定 30Hz 的客户端 tick；掉帧时最多补 4 个，再多就放弃（例如切到后台回来）
            int guard = 0;
            while (clockMs >= nextTickMs && guard++ < 4)
            {
                nextTickMs += TickMs;
                bool wasAlive = core.Alive;
                byte b = inButtons;
                if (dodgeLatch) { b |= InputCmd.Dodge; dodgeLatch = false; }
                if (jumpLatch) { b |= InputCmd.Jump; jumpLatch = false; }
                prevPos = core.Predicted.Pos; prevY = core.Predicted.Y;
                // MOBA 视角：升降来自 E/Q 键（ARN-20）
                if (LevelBuilding) { inMove = new Vec2(0f, 0f); inMoveY = 0f; b = 0; }   // 拼关卡：方向键归手用，人站着（P0cApp.AssemblyLevel.cs）
                int n = core.Tick(clockMs, inMove, inAim, b, sendBuf, inMoveY, inPitch, inAutoPitch);
                if (n > 0) { if (core.Unreliable) sock.RtcSend(sendBuf, n); else NetSend(sendBuf, n); }
                currPos = core.Predicted.Pos; currY = core.Predicted.Y;
                TraceTick(b);
                if (!wasAlive || core.LastResult.Flipped || FarApart(prevPos, prevY, currPos, currY)) { prevPos = currPos; prevY = currY; }
                if (core.LastResult.FiredLight || core.LastResult.FiredHeavy) { swingTimer = 0.18f; selfFired = true; selfFiredHeavy = core.LastResult.FiredHeavy; }
                if (core.LastResult.Finisher > 0) { finisherTimer = 0.8f; finisherLayers = core.LastResult.Finisher; }
            }
            if (clockMs - nextTickMs > 500) nextTickMs = clockMs;

            core.SampleRender(clockMs, dtf * 1000.0);
            ConsumeEvents();

            smoothOffset = Vector3.Lerp(smoothOffset, Vector3.zero, 1f - Mathf.Exp(-dtf * 14f));
            swingTimer = Mathf.Max(0f, swingTimer - dtf);
            finisherTimer = Mathf.Max(0f, finisherTimer - dtf);
            hitFlash = Mathf.Max(0f, hitFlash - dtf);
            HitStopStep(dtf);
            noteTimer = Mathf.Max(0f, noteTimer - dtf);
            feedTimer -= dtf;
            if (feedTimer <= 0f && feed.Count > 0) { feed.RemoveAt(0); feedTimer = 3f; }

            Render();
        }

        /// <summary>建立不可靠通道：握手完成后启动，offer 准备好就通过 WebSocket 发给服务器；通道打开后输入改走它。</summary>
        void PumpRtc()
        {
            if (localMatch != null || !wantRtc || !NetSocket.RtcSupported || !core.Welcomed) { core.Unreliable = false; return; }
            int st = sock.RtcState;
            if (rtcPhase == 0) { sock.RtcStart(); rtcPhase = 1; }
            else if (rtcPhase == 1 && st == 2)
            {
                int n = sock.RtcGetOffer(sdpBuf);
                if (n > 0 && n + 3 <= sendBuf2.Length)
                {
                    sendBuf2[0] = Proto.CRtcOffer; sendBuf2[1] = (byte)n; sendBuf2[2] = (byte)(n >> 8);
                    Buffer.BlockCopy(sdpBuf, 0, sendBuf2, 3, n);
                    NetSend(sendBuf2, n + 3);
                }
                rtcPhase = 2;
            }
            core.Unreliable = st == 3; // 通道断了就退回 WebSocket
        }
        readonly byte[] sendBuf2 = new byte[16384 + 3];

        void DrawIdle()
        {
            if (cam != null) { cam.transform.position = new Vector3(24, 40, -6); cam.transform.rotation = Quaternion.Euler(60, 0, 0); }
        }
    }
}
