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


        public static string PlayerKey()   // 编辑器菜单“把内置载具存进我的载具”也用它（同一个身份）
        {
            string key = PlayerPrefs.GetString("starstaker_player", "");
            if (key.Length == 0) { key = System.Guid.NewGuid().ToString("N"); PlayerPrefs.SetString("starstaker_player", key); PlayerPrefs.Save(); }
            return key;
        }

        /// <summary>
        /// 告诉服务器“我是谁”的那一段查询串（对局连接、上传关卡都用它；服务器那边是 IdentityOf）。它按这个存装备（EQP-69）、记关卡是谁传的（ARC-R186）。
        /// 占位：还没有登录界面，用本机记住的一串随机标识；接上账号之后只改这里，换成 "token=" + 登录拿到的令牌（ARC-R186：“留好换成账号的接口”）
        /// </summary>
        static string IdentityQuery() { return "player=" + PlayerKey(); }

        /// <summary>服务器的网页地址（由对局地址换来：ws→http，去掉 /ws）。不是这种写法的地址返回 null。</summary>
        string HttpBase()
        {
            string http = url.Replace("wss://", "https://").Replace("ws://", "http://");
            return http.EndsWith("/ws") ? http.Substring(0, http.Length - 3) : null;
        }

        void Connect() { outerQuery = null; ConnectTo(RoomQuery(), InnerModeKey(ModeKeys[mode])); }

        /// <summary>连一个房间。innerPending：是内部关卡，先观战、播完闯入的镜头再进场。</summary>
        void ConnectTo(string query, bool innerPending)
        {
            core = new ClientCore();
            terrainSeen = -1;
            feed.Clear();
            ResetVehicleViews(); BuildReset(); ParkingReset(); pressFrame = -1; pressOnGui = pressLanded = false; guiPressAt = float.NegativeInfinity;   // 换一局：上一局留下的画面、建造、停车场、按键状态都作废
            lastQuery = query;
            string target = url + query + (query.Length > 0 ? "&" : "?") + IdentityQuery();
            innerJoinPending = innerPending; CineStop();
            sock.Connect(target);
            phase = Phase.Connecting;
            status = "connecting " + target;
            helloSent = false;
            rtcPhase = 0;
        }

        bool helloSent;

        void Update()
        {
            float dtf = Time.unscaledDeltaTime;
            clockMs += dtf * 1000.0;
            if (InSpace) return;   // 在宇宙里、行星轨道上：每帧和画面都是星系场景的（P0cApp.Space.cs）
            TransitStep();   // 进出建筑的通道（ARC-R215）：连接中也要走，镜头在这里摆
            if (phase == Phase.Menu || phase == Phase.Lost) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; DrawIdle(); return; }
            if (phase == Phase.Editor) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; EditorUpdate(); return; }
            if (localMatch != null) { localMatch.Pump(clockMs); PlaytestWatch(); }   // 本机试玩：房间就开在这个进程里，按真实时间往前走
            if (localMatch != null && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { NetClose(); phase = localBack; status = ""; return; }   // 试玩里按 Esc 回编辑器

            var st = NetStatus;
            if (st == NetSocket.State.Closed)
            {
                status = phase == Phase.Connecting ? "cannot join " + url + ": the server is not running, or it refused this room (the reason is in the server window)" : "connection closed: the match was closed on the server (if it stopped mid-match, the server hit an error; see room-failures.log in its data folder)";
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
                SizeAnim(core.EntityCount);
                nextTickMs = clockMs; startedMs = clockMs;
                prevPos = currPos = core.Predicted.Pos;
                prevY = currY = core.Predicted.Y;
            }
            if (phase != Phase.Playing) return;

            if (core.Terrain != null && core.TerrainVersionSeen != terrainSeen)
            {
                terrainSeen = core.TerrainVersionSeen;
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
