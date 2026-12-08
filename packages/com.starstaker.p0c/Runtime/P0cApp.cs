// P0c 客户端：公共八角笼的可玩版本，同时是联网手感的测量工具。
// 操作（PC）：WASD 移动，鼠标瞄准，左键轻击，右键重击，空格闪避，Tab 计分牌。
// 操作（触屏）：左半屏拖动移动；右半屏拖动瞄准并自动轻击；右下两个按钮是闪避和重击。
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
    public sealed class P0cApp : MonoBehaviour
    {
        enum Phase { Menu, Connecting, Playing, Lost }
        Phase phase = Phase.Menu;
        string status = "";

        // 菜单选项
        string url = "ws://localhost:8080/ws";
        int side = Proto.SideAuto, unit = 0, tier = Proto.TierNone;
        int flight;                 // 测试用飞行等级 0..3（没有装备系统之前的开关）
        bool wantRtc = NetSocket.RtcSupported; // 网页版默认同时开不可靠通道；编辑器里没有
        int rtcPhase;   // 0 未开始 1 已启动，等 offer 2 offer 已发出
        readonly byte[] sdpBuf = new byte[16384];
        bool touchUi;

        readonly NetSocket sock = new NetSocket();
        ClientCore core;
        readonly ArenaView view = new ArenaView();
        Camera cam;
        readonly byte[] sendBuf = new byte[256];
        readonly byte[] recvBuf = new byte[Proto.MaxMessage];

        // 客户端 tick（30Hz）
        double clockMs, nextTickMs;
        const double TickMs = 1000.0 / 30.0;
        float prevY, currY; float inMoveY; bool jumpLatch;
        int flyDir;                 // MOBA 视角：E 升到能到的最高处，Q 降回地面（ARN-23）
        Vec2 prevPos, currPos;      // 自己角色上一 tick 与这一 tick 的预测位置，帧间插值
        Vector3 smoothOffset;       // 被服务器校正时不瞬移，而是把差值在一小段时间内抹平
        // 简易人形的动作状态（ART-20）：每个实体一份。别人的动作由快照里的“前摇、硬直、闪避”标志推出来
        // 握手之后按服务器的实体总数分配（SizeAnim）
        float[] animPhase = new float[0], animMove = new float[0], animWindT = new float[0], animSwingT = new float[0];
        bool[] animWasWind = new bool[0], animHeavy = new bool[0], animSeen = new bool[0];
        Vector3[] animLast = new Vector3[0];
        void SizeAnim(int n)
        {
            animPhase = new float[n]; animMove = new float[n]; animWindT = new float[n]; animSwingT = new float[n];
            animWasWind = new bool[n]; animHeavy = new bool[n]; animSeen = new bool[n];
            animLast = new Vector3[n];
        }
        bool selfFired, selfFiredHeavy;

        ArenaView.Pose Animate(int id, Vector3 pos, bool wind, bool known, float known01, bool knownHeavy, bool fired, bool firedHeavy, bool stagger, bool dodging, bool beam, double clockMs)
        {
            float dt = Mathf.Max(1e-4f, Time.unscaledDeltaTime);
            float speed = 0f;
            if (animSeen[id]) speed = core.Shape.Delta(new Vec2(animLast[id].x, animLast[id].z), new Vec2(pos.x, pos.z)).Len / dt;
            if (speed > 30f) speed = 0f; // 重生或传送
            animLast[id] = pos; animSeen[id] = true;
            animMove[id] = Mathf.Lerp(animMove[id], Mathf.Clamp01(speed / 6f), Mathf.Clamp01(dt * 12f));
            animPhase[id] += speed * dt * 2.4f;
            if (wind) { if (!animWasWind[id]) animWindT[id] = 0f; animWindT[id] += dt; animHeavy[id] = known ? knownHeavy : animWindT[id] > 0.24f; }
            // 出手：自己的以预测结果为准；别人的按“前摇刚结束，而且不是被硬直或闪避打断”来判断
            bool swingNow = known ? fired : (animWasWind[id] && !wind && !stagger && !dodging);
            if (swingNow) { animSwingT[id] = 0.28f; if (known) animHeavy[id] = firedHeavy; }
            animSwingT[id] = Mathf.Max(0f, animSwingT[id] - dt);
            animWasWind[id] = wind;
            var pose = new ArenaView.Pose { Move01 = animMove[id], Phase = animPhase[id], Time = (float)(clockMs * 0.001), Heavy = animHeavy[id], Stagger = stagger, Air = pos.y > 0.2f && !dodging };
            if (wind) pose.Wind01 = known ? known01 : Mathf.Clamp01(animWindT[id] / (animHeavy[id] ? 1.2f : 0.2f));
            pose.Swing01 = animSwingT[id] / 0.28f;
            if (beam && pose.Swing01 < 0.25f && !wind) pose.Swing01 = 0.25f; // 激光持续照射：保持举枪
            return pose;
        }

        float finisherTimer; int finisherLayers; // 终结技提示
        float swingTimer;           // 自己的挥砍动画
        int terrainSeen = -1;
        readonly List<RemoteProjectile> projs = new List<RemoteProjectile>();
        readonly List<Vec2> ownShots = new List<Vec2>();
        readonly List<float> ownShotY = new List<float>();
        struct Blast { public Vector3 Pos; public float Radius; public double At; }
        readonly List<Blast> blasts = new List<Blast>();
        readonly List<string> feed = new List<string>();
        float feedTimer;
        double startedMs;
        float hitFlash;
        string lastSaved = "";

        // 输入
        Vec2 inMove; float inAim; byte inButtons; bool dodgeLatch;
        float inPitch; bool inAutoPitch = true; // 鼠标瞄准时由客户端算俯仰：朝鼠标指着的敌人或地面点；触屏仍由服务器取
        int moveTouch = -1, aimTouch = -1; Vector2 moveOrigin, aimOrigin;
        bool showScore;
        // 三种视角（GDD-01-R002.1）：0 俯视（MOBA），1 第三人称，2 第一人称。V 键切换；触屏只有俯视。切换视角不改变服务器的判定
        int viewMode;
        // 视线和镜头的方向都记在真实空间里：壳体里脚下的“上”一直在变，记在真实空间里才能随着移动连续地转，不会在某些位置突然甩一下
        Vector3 lookW = Vector3.forward;   // 第一、第三人称的视线方向
        Vector3 camUpW = Vector3.up;       // 镜头的“上”：慢慢跟上脚下的“上”（越过中心后是倒着的，再转正）
        Vector3 lastUpW = Vector3.up;      // 上一帧脚下的“上”
        Vector3 northW = Vector3.forward;  // 俯视视角里屏幕朝上的方向（贴着地面）
        bool lookInit;

        /// <summary>每帧一次：脚下的“上”变了多少，视线和屏幕朝向就跟着转多少（平行移动）。</summary>
        void UpdateFrames()
        {
            if (core.Entity < 0 || core.Terrain == null) { lookInit = false; return; }
            Vector3 sp = SelfRenderPos();
            Quaternion F = view.FrameRot(sp);
            Vector3 U = F * Vector3.up;
            if (!lookInit)
            {
                float f = core.Predicted.Facing;
                lookW = F * new Vector3(Mathf.Cos(f), 0, Mathf.Sin(f)); camUpW = U; lastUpW = U; northW = F * Vector3.forward; lookInit = true;
            }
            if (Vector3.Dot(lastUpW, U) > -0.5f)
            {
                Quaternion q = Quaternion.FromToRotation(lastUpW, U);
                lookW = q * lookW; northW = q * northW;
            }
            lastUpW = U;
            Vector3 n = Vector3.ProjectOnPlane(northW, U);
            northW = n.sqrMagnitude > 1e-6f ? n.normalized : F * Vector3.forward;
            camUpW = Vector3.RotateTowards(camUpW, U, 6.2832f * Time.unscaledDeltaTime, 0f);
        }
        const float LookSens = 0.12f;
        bool CloseView { get { return viewMode != 0 && !touchUi && core.Entity >= 0 && core.Alive; } }

        void Start()
        {
            Application.targetFrameRate = 60;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            status = view.Init() ?? "";
            SetupCamera();
            touchUi = WebEnv.IsMobile;
            if (WebEnv.IsWeb)
            {
                url = (WebEnv.Https ? "wss://" : "ws://") + WebEnv.Host + "/ws";
                ParseQuery(WebEnv.Query);
            }
        }

        void ParseQuery(string q)
        {
            if (string.IsNullOrEmpty(q)) return;
            bool auto = false;
            foreach (var kv in q.TrimStart('?').Split('&'))
            {
                var p = kv.Split('=');
                if (p.Length != 2) continue;
                string k = p[0], v = Uri.UnescapeDataString(p[1]);
                if (k == "server") url = v;
                else if (k == "side") side = v == "red" ? 0 : v == "blue" ? 1 : v == "yellow" ? 2 : v == "green" ? 3 : v == "watch" ? Proto.SideSpectator : Proto.SideAuto;
                else if (k == "weapon") unit = v == "sword" ? MatchRuleSet.UnitSword : v == "laser" ? MatchRuleSet.UnitLaser : v == "grenade" ? MatchRuleSet.UnitGrenade : v == "hammer" ? MatchRuleSet.UnitHammer : MatchRuleSet.UnitRifle;
                else if (k == "tier") { int t; if (int.TryParse(v, out t) && t >= 1 && t <= 5) tier = t - 1; }
                else if (k == "touch") touchUi = v == "1";
                else if (k == "rtc") wantRtc = v == "1" && NetSocket.RtcSupported;
                else if (k == "auto") auto = v == "1";
            }
            if (auto) Connect();
        }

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

        void Connect()
        {
            core = new ClientCore();
            terrainSeen = -1;
            feed.Clear();
            sock.Connect(url);
            phase = Phase.Connecting;
            status = "connecting " + url;
            helloSent = false;
            rtcPhase = 0;
        }

        bool helloSent;

        void Update()
        {
            float dtf = Time.unscaledDeltaTime;
            clockMs += dtf * 1000.0;
            if (phase == Phase.Menu || phase == Phase.Lost) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; DrawIdle(); return; }

            var st = sock.Status;
            if (st == NetSocket.State.Closed)
            {
                status = phase == Phase.Connecting ? "cannot reach " + url + " (is the server running?)" : "connection closed";
                phase = Phase.Lost;
                return;
            }
            if (st == NetSocket.State.Open && !helloSent)
            {
                int n = core.WriteHello(sendBuf, side, unit, tier, SystemInfo.deviceName ?? "player", flight);
                sock.Send(sendBuf, n);
                helloSent = true;
            }

            // 收消息。记录校正前后的预测位置差，用于平滑
            int len;
            Vec2 before = core.Predicted.Pos;
            int corrBefore = core.M.Corrections;
            while ((len = sock.Receive(recvBuf)) > 0)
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
            if (core.Rejected != 0 && !core.Welcomed)
            {
                // 服务器拒绝了握手（协议版本不符、单位或阵营无效）：它不会再发别的，停下来把原因显示出来
                status = core.RejectText; sock.Close(); phase = Phase.Lost;
                return;
            }
            PumpRtc();
            if (core.M.Corrections != corrBefore)
            {
                Vec2 d = before - core.Predicted.Pos;
                if (d.LenSq < 9f && !core.Shape.Shell) smoothOffset += new Vector3(d.X, 0, d.Z);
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
                if (n > 0) { if (core.Unreliable) sock.RtcSend(sendBuf, n); else sock.Send(sendBuf, n); }
                currPos = core.Predicted.Pos; currY = core.Predicted.Y;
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
            noteTimer = Mathf.Max(0f, noteTimer - dtf);
            feedTimer -= dtf;
            if (feedTimer <= 0f && feed.Count > 0) { feed.RemoveAt(0); feedTimer = 3f; }

            Render();
        }

        /// <summary>建立不可靠通道：握手完成后启动，offer 准备好就通过 WebSocket 发给服务器；通道打开后输入改走它。</summary>
        void PumpRtc()
        {
            if (!wantRtc || !NetSocket.RtcSupported || !core.Welcomed) { core.Unreliable = false; return; }
            int st = sock.RtcState;
            if (rtcPhase == 0) { sock.RtcStart(); rtcPhase = 1; }
            else if (rtcPhase == 1 && st == 2)
            {
                int n = sock.RtcGetOffer(sdpBuf);
                if (n > 0 && n + 3 <= sendBuf2.Length)
                {
                    sendBuf2[0] = Proto.CRtcOffer; sendBuf2[1] = (byte)n; sendBuf2[2] = (byte)(n >> 8);
                    Buffer.BlockCopy(sdpBuf, 0, sendBuf2, 3, n);
                    sock.Send(sendBuf2, n + 3);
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

        // ------------------------------------------------------------------ 输入
        void ReadInput()
        {
            inMove = new Vec2(0, 0); inButtons = 0; inMoveY = 0f; inAutoPitch = true; inPitch = 0f;
            UpdateFrames();
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var ts = Touchscreen.current;
            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                inMove = new Vec2(x, z);
                // 空格跳跃，左 Shift 闪避，E 升空，Q 降落
                if (kb.leftShiftKey.wasPressedThisFrame) dodgeLatch = true;
                if (kb.spaceKey.wasPressedThisFrame) jumpLatch = true;
                if (kb.eKey.wasPressedThisFrame) flyDir = 1;
                if (kb.qKey.wasPressedThisFrame) flyDir = -1;
                // 降落途中按空格：恢复飞行，重新升回飞行高度，而不是继续降到落地（ARN-41）。在地面上按空格同样直接起飞
                if (kb.spaceKey.wasPressedThisFrame && core.Predicted.Flight >= MatchRuleSet.MaxFlight) flyDir = 1;
                if (!core.Alive || (flyDir < 0 && core.Predicted.Y <= 0.01f)) flyDir = 0;
                // 俯视视角的飞行高度是固定的（ARN-24）：八角笼为天花板；壳体里没有天花板，占位取 12 米，不越过中心
                float mobaTop = core.Shape.Shell ? Mathf.Min(12f, core.Shape.Radius - 2.5f) : float.MaxValue;
                inMoveY = flyDir > 0 && core.Predicted.Y >= mobaTop ? 0 : flyDir;
                // 满级飞行：按住空格就是升空，俯冲途中按空格可以重新飞起来（ARN-40）。俯视视角到了固定高度就不再升
                bool canFly = core.Predicted.Flight >= MatchRuleSet.MaxFlight;
                bool capped = canFly && !CloseView && core.Predicted.Y >= mobaTop;
                if (capped) jumpLatch = false;
                else if (canFly && kb.spaceKey.isPressed) inButtons |= InputCmd.Jump;
                showScore = kb.tabKey.isPressed;
                if (kb.vKey.wasPressedThisFrame && !touchUi)
                {
                    viewMode = (viewMode + 1) % 3;
                    if (viewMode == 1) lookInit = false; // 从俯视切过来：朝角色面对的方向看
                }
            }
            bool close = CloseView && mouse != null && kb != null;
            bool wantLock = close && !showScore;
            Cursor.lockState = wantLock ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !wantLock;
            if (close)
            {
                // 鼠标转视线：左右绕镜头的“上”转，上下绕镜头的“右”转；俯仰限制在正负 80 度
                Vector2 md = mouse.delta.ReadValue();
                if (wantLock)
                {
                    lookW = Quaternion.AngleAxis(md.x * LookSens, camUpW) * lookW;
                    Vector3 rt = Vector3.Cross(camUpW, lookW);
                    if (rt.sqrMagnitude > 1e-6f) lookW = Quaternion.AngleAxis(-md.y * LookSens, rt.normalized) * lookW;
                }
                float sinP = Mathf.Clamp(Vector3.Dot(lookW, camUpW), -0.985f, 0.985f);
                Vector3 flat = Vector3.ProjectOnPlane(lookW, camUpW);
                if (flat.sqrMagnitude > 1e-6f) lookW = (flat.normalized * Mathf.Sqrt(1f - sinP * sinP) + camUpW * sinP).normalized;
                // 视线换到脚下的坐标系里：x、z 在地面内，y 是朝上的分量
                Vector3 ll = Quaternion.Inverse(view.FrameRot(SelfRenderPos())) * lookW;
                Vector2 f2 = new Vector2(ll.x, ll.z);
                f2 = f2.sqrMagnitude > 1e-6f ? f2.normalized : new Vector2(1, 0);
                Vec2 fwd = new Vec2(f2.x, f2.y), right = new Vec2(f2.y, -f2.x);
                float mx = inMove.X, mz = inMove.Z;
                bool hover = core.Predicted.Hover;
                // 飞行中只有“前进”沿着视线走：抬头前进就上升，低头前进就下降（俯冲，ARN-20）。后退和左右平移保持当前高度，平行于地面
                bool along = hover && mz > 0f;
                inMove = right * mx + fwd * (along ? mz * Mathf.Sqrt(Mathf.Max(0f, 1f - ll.y * ll.y)) : mz);
                float camVert = mz > 0f ? mz * ll.y : 0f;
                // 刚越过中心时服务器会把升降输入反向，直到松开（按住 E 就一路飞到对面）；视线的朝上分量已经随坐标系翻过来了，所以先抵消掉
                if (core.Predicted.FlipInvert) camVert = -camVert;
                inMoveY = Mathf.Clamp((kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0) + camVert, -1f, 1f);
                flyDir = 0;
            }
            else if (core.Entity >= 0 && core.Shape.Shell && lookInit)
            {
                // 俯视：WASD 相对屏幕方向；屏幕朝上的方向贴着地面、随移动连续地转，换到脚下的坐标系里交给模拟
                Vector3 mw = Quaternion.LookRotation(northW, lastUpW) * new Vector3(inMove.X, 0, inMove.Z);
                Vector3 ml = Quaternion.Inverse(view.FrameRot(SelfRenderPos())) * mw;
                inMove = new Vec2(ml.x, ml.z);
            }
            if (!touchUi && mouse != null && core.Entity >= 0)
            {
                // 俯视：瞄准点是鼠标；第一、第三人称：瞄准点是屏幕中心的准星
                Vector2 mp = close ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) : mouse.position.ReadValue();
                var ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0));
                float center = core.Rules.SightHeight;
                Vector3 me = SelfRenderPos(); me.y += center;
                // 下面的 la 是瞄准点相对自己身体中心的位置，按自己所在处的坐标系：x、z 在地面内，y 是高度差。壳体里各处的“上”不同，所以都换到自己这里来算
                Vector3 meW = view.ToWorld(me); Quaternion meInv = Quaternion.Inverse(view.FrameRot(me));
                Vector3 la = Vector3.zero;
                // 先看鼠标是不是指着某个敌人（按屏幕距离）：是的话直接朝他的身体瞄，不管他在地面还是空中，也不管自己在不在空中
                bool picked = false, pickedEnemy = false; float bestPx = Screen.height * 0.07f; Vector3 aimAt = Vector3.zero;
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || e.Faction == core.Faction) continue;
                    Vector3 w = view.ToWorld(new Vector3(e.Pos.X, e.Y + center, e.Pos.Z));
                    Vector3 s = cam.WorldToScreenPoint(w);
                    if (s.z <= 0f) continue;
                    float px = Vector2.Distance(new Vector2(s.x, s.y), mp);
                    if (px < bestPx) { bestPx = px; aimAt = w; picked = true; pickedEnemy = true; }
                }
                // 否则：第一、第三人称朝准星方向远处的一点；俯视朝鼠标指着的地面点（身体中心的高度）
                if (!picked && close) { aimAt = ray.origin + ray.direction * 30f; picked = true; }
                if (picked) la = meInv * (aimAt - meW);
                else
                {
                    // 鼠标射线与“自己身体中心所在的那层地面”的交点
                    Vector3 ro = meInv * (ray.origin - meW), rd = meInv * ray.direction;
                    if (Mathf.Abs(rd.y) > 1e-4f)
                    {
                        float t = -ro.y / rd.y;
                        la = ro + rd * t; picked = t > 0f;
                    }
                }
                if (picked)
                {
                    float dx = la.x, dz = la.z, h = Mathf.Sqrt(dx * dx + dz * dz);
                    inAim = Mathf.Atan2(dz, dx);
                    inPitch = Mathf.Atan2(la.y, Mathf.Max(h, 0.5f));
                    inAutoPitch = false;
                    // 榴弹：第一、第三人称由玩家自己抬头控制抛射角度，抬多高就抛多高，不替玩家换算（CMB-23）。
                    // 俯视视角不做高抛：固定落在前方一段距离，远近由玩家自己走位控制（CMB-25）
                    var aw = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(core.Unit, 0, core.Rules.Units.Length - 1)].Weapon];
                    if (aw.ArcGravity > 0f && !close)
                        inPitch = Ballistics.LowArc(aw.ProjectileSpeed, aw.ArcGravity, aw.MobaArcDistance, -core.Rules.SightHeight);
                }
                bool arcWeapon = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(core.Unit, 0, core.Rules.Units.Length - 1)].Weapon].ArcGravity > 0f;
                if (mouse.leftButton.isPressed && GUIUtility.hotControl == 0) inButtons |= InputCmd.Light;
                if (mouse.rightButton.isPressed && !arcWeapon) inButtons |= InputCmd.Heavy; // 榴弹炮没有重击
            }
            if (touchUi && ts != null) ReadTouch(ts);
        }

        Rect DodgeRect { get { float s = Screen.height * 0.16f; return new Rect(Screen.width - s * 1.25f, s * 0.35f, s, s); } }  // 屏幕坐标（原点左下）
        Rect HeavyRect { get { float s = Screen.height * 0.16f; return new Rect(Screen.width - s * 2.5f, s * 0.35f, s, s); } }

        void ReadTouch(Touchscreen ts)
        {
            bool moveSeen = false, aimSeen = false;
            float dead = Screen.height * 0.03f, full = Screen.height * 0.12f;
            foreach (var t in ts.touches)
            {
                if (!t.press.isPressed) continue;
                int id = t.touchId.ReadValue();
                Vector2 p = t.position.ReadValue();
                bool began = t.press.wasPressedThisFrame;
                if (began)
                {
                    if (DodgeRect.Contains(p)) { dodgeLatch = true; continue; }
                    if (HeavyRect.Contains(p)) { heavyTouch = id; continue; }
                    if (p.x < Screen.width * 0.5f && moveTouch < 0) { moveTouch = id; moveOrigin = p; }
                    else if (p.x >= Screen.width * 0.5f && aimTouch < 0) { aimTouch = id; aimOrigin = p; }
                }
                if (id == heavyTouch) { inButtons |= InputCmd.Heavy; heavySeen = true; continue; }
                if (id == moveTouch)
                {
                    moveSeen = true;
                    Vector2 d = p - moveOrigin;
                    if (d.magnitude > dead) { Vector2 v = Vector2.ClampMagnitude(d / full, 1f); inMove = new Vec2(v.x, v.y); }
                }
                else if (id == aimTouch)
                {
                    aimSeen = true;
                    Vector2 d = p - aimOrigin;
                    if (d.magnitude > dead) { inAim = Mathf.Atan2(d.y, d.x); inButtons |= InputCmd.Light; }
                }
            }
            if (!moveSeen) moveTouch = -1;
            if (!aimSeen) aimTouch = -1;
            if (!heavySeen) heavyTouch = -1;
            heavySeen = false;
        }

        int heavyTouch = -1; bool heavySeen;

        // ------------------------------------------------------------------ 画面
        bool FarApart(Vec2 a, float ay, Vec2 b, float by)
        {
            if (!core.Shape.Shell) return Vec2.DistSq(a, b) > 4f;
            return (view.ToWorld(new Vector3(a.X, ay, a.Z)) - view.ToWorld(new Vector3(b.X, by, b.Z))).sqrMagnitude > 4f;
        }

        Vector3 SelfRenderPos()
        {
            float a = Mathf.Clamp01((float)(1.0 - (nextTickMs - clockMs) / TickMs));
            if (core.Shape.Shell)
            {
                // 壳体：在真实空间里插值（地面坐标在接缝处不连续）
                Vector3 wa = view.ToWorld(new Vector3(prevPos.X, prevY, prevPos.Z)), wb = view.ToWorld(new Vector3(currPos.X, currY, currPos.Z));
                return view.ToChart(Vector3.Lerp(wa, wb, a));
            }
            Vec2 p = prevPos + (currPos - prevPos) * a;
            return new Vector3(p.X, prevY + (currY - prevY) * a, p.Z) + smoothOffset;
        }

        void Render()
        {
            if (!view.Ready || core.Terrain == null) return;
            view.DrawWorld();
            bool shell = core.Shape.Shell;
            Vector3 focus = new Vector3(core.Rules.ArenaSize * 0.5f, 0, core.Rules.ArenaSize * 0.5f);
            if (shell && core.Rules.Zones.Count > 0) focus = new Vector3(core.Rules.Zones[0].Center.X, 0, core.Rules.Zones[0].Center.Z);
            if (shell && !core.Shape.Sphere) focus = new Vector3(4f, 0, core.Shape.Width * 0.5f);
            float dist = shell ? 30f : 46f, pitch = 68f;
            if (core.Entity >= 0) { focus = SelfRenderPos(); dist = touchUi ? 26f : 24f; pitch = 58f; }
            // 镜头先在“脚下的坐标系”里摆好，再换到真实空间。俯视时屏幕朝上的方向用 northW（随移动连续地转）
            Quaternion frame = view.FrameRot(focus);
            if (core.Entity >= 0 && lookInit) frame = Quaternion.LookRotation(northW, lastUpW);
            if (CloseView)
            {
                // 第三人称：越肩；第一人称：眼睛的位置
                Vector3 eye = view.ToWorld(SelfRenderPos() + Vector3.up * 1.5f);
                var look = Quaternion.LookRotation(lookW, camUpW);
                Vector3 at = viewMode == 2 ? eye + look * Vector3.forward * 0.1f : eye - look * Vector3.forward * 5f + look * Vector3.right * 0.7f + look * Vector3.up * 0.3f;
                // 镜头不钻到地面（内壁）下面
                Vector3 atC = view.ToChart(at);
                if (atC.y < 0.3f) { atC.y = 0.3f; at = view.ToWorld(atC); }
                cam.transform.position = at;
                cam.transform.rotation = look;
                cam.fieldOfView = 65f;
            }
            else
            {
                var rot = Quaternion.Euler(pitch, 0, 0);
                Vector3 off = -(rot * Vector3.forward) * dist;
                // 壳体里镜头不能退到圆筒外面
                if (core.Shape.Inner && focus.y + off.y > 2f * core.Shape.Radius - 1.5f) off *= Mathf.Max(0.2f, (2f * core.Shape.Radius - 1.5f - focus.y) / off.y);
                Vector3 want = view.ToWorld(focus) + frame * off;
                cam.transform.position = shell ? want : Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
                cam.transform.rotation = frame * rot;
                cam.fieldOfView = 50f;
            }

            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (!core.GetRemote(id, clockMs, out e)) continue;
                float radius = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Radius;
                if (id == core.Entity)
                {
                    if (!core.Alive) continue;
                    Vector3 sp = SelfRenderPos();
                    if (sp.y > 0.05f) view.DrawMarker(new Vector3(sp.x, 0, sp.z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f); // 离地时在地面画影子，俯视时好判断高度
                    if (viewMode == 2 && CloseView) continue; // 第一人称不画自己的身体
                    view.DrawOccluded(sp, e.Faction, radius); // 自己被掩体挡住时的提示（ARN-31）
                    var sw = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Weapon];
                    int shz = core.Rules.TickHz;
                    bool sCharge = core.Predicted.ChargeTicks > 0, sWind = core.Predicted.WindLeft > 0 || sCharge, sHeavy = sCharge || core.Predicted.WindHeavy;
                    float sTotal = Mathf.Max(1f, (core.Predicted.WindHeavy ? sw.HeavyWindupSec : sw.WindupSec) * shz);
                    float s01 = sCharge ? Mathf.Clamp01(core.Predicted.ChargeTicks / Mathf.Max(1f, sw.ChargeMaxSec * shz)) : Mathf.Clamp01(1f - core.Predicted.WindLeft / sTotal);
                    var sPose = Animate(id, sp, sWind, true, s01, sHeavy, selfFired, selfFiredHeavy, core.Predicted.StaggerLeft > 0, core.Predicted.InvulnLeft > 0, clockMs < core.OwnBeamUntilMs, clockMs);
                    selfFired = false;
                    view.DrawPlayer(sp, core.Predicted.Facing, e.Faction, e.Unit, e.Golden, core.Predicted.SafeLeft > 0, core.Predicted.InvulnLeft > 0,
                        core.Shield / core.Rules.Units[e.Unit].MaxShield, true, radius, sPose);
                    if (core.Predicted.WindLeft > 0 || core.Predicted.ChargeTicks > 0) view.DrawWindup(sp, radius);
                    if (core.Predicted.StaggerLeft > 0) view.DrawStun(sp, (float)clockMs);
                    continue;
                }
                if (!e.Alive || e.Hidden) continue;
                if (e.Kind != EntityKind.Player)
                {
                    // 机器人与怪物：占位画法（一个带朝向的方块加护盾条），硬直照样提示
                    var unitPos = new Vector3(e.Pos.X, e.Y, e.Pos.Z);
                    view.DrawUnit(unitPos, e.Facing, e.Kind, e.Faction, e.Unit, e.Shield01, radius);
                    if (e.Staggered) view.DrawStun(unitPos, (float)clockMs);
                    continue;
                }
                if (e.Y > 0.05f) view.DrawMarker(new Vector3(e.Pos.X, 0, e.Pos.Z), new Color(0.15f, 0.15f, 0.18f), radius * 1.6f);
                if (e.Faction == core.Faction) view.DrawOccluded(new Vector3(e.Pos.X, e.Y, e.Pos.Z), e.Faction, radius); // 友军被挡住时的提示（ARN-31）
                var ep = new Vector3(e.Pos.X, e.Y, e.Pos.Z);
                view.DrawPlayer(ep, e.Facing, e.Faction, e.Unit, e.Golden, e.Safe, e.Dodging, e.Shield01, false, radius,
                    Animate(id, ep, e.Windup, false, 0f, false, false, false, e.Staggered, e.Dodging, e.Beam && e.BeamTarget != -2, clockMs));
                if (e.Windup) view.DrawWindup(new Vector3(e.Pos.X, e.Y, e.Pos.Z), radius); // 对手正在前摇或蓄力：看得见才有得博弈
                if (e.Staggered) view.DrawStun(new Vector3(e.Pos.X, e.Y, e.Pos.Z), (float)clockMs);
            }

            core.GetProjectiles(clockMs, projs);
            for (int i = 0; i < projs.Count; i++)
            {
                if (projs[i].Owner == core.Entity) continue; // 自己的子弹用本地预测的那一份，立即出现
                view.DrawProjectile(new Vector3(projs[i].Pos.X, projs[i].Y, projs[i].Pos.Z), projs[i].Angle, false);
            }
            // 激光束：自己的按本地预测立刻画，别人的按服务器给的状态画
            float bc = core.Rules.SightHeight;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e; Vector3 from, to; float facing, bpitch = 0f; int target; float glow = 0.5f;
                // 激光横扫：面前一个扇形（GDD-02-R006.3）
                bool sweep = false; Vector3 sFrom = Vector3.zero; float sFacing = 0f;
                if (id == core.Entity) { if (core.Alive && clockMs < core.OwnSweepUntilMs) { sweep = true; sFrom = SelfRenderPos() + Vector3.up * bc; sFacing = core.Predicted.Facing; } }
                else if (core.GetRemote(id, clockMs, out e) && e.Alive && !e.Hidden && e.Beam && e.BeamTarget == -2) { sweep = true; sFrom = new Vector3(e.Pos.X, e.Y + bc, e.Pos.Z); sFacing = e.Facing; }
                if (sweep)
                {
                    var lw = core.Rules.Weapons[4];
                    float half = Mathf.Acos(lw.SweepCos);
                    for (int k = -3; k <= 3; k++)
                    {
                        float an = sFacing + half * k / 3f;
                        Vec2 sp2; float spy;
                        core.Shape.FromLocal(new Vec2(sFrom.x, sFrom.z), sFrom.y, new Vec2(Mathf.Cos(an), Mathf.Sin(an)) * lw.SweepRange, 0f, out sp2, out spy);
                        view.DrawBeam(sFrom, new Vector3(sp2.X, spy, sp2.Z), new Color(0.6f, 0.95f, 1f), 0.09f);
                    }
                    continue;
                }
                if (id == core.Entity)
                {
                    if (!core.Alive || clockMs >= core.OwnBeamUntilMs) continue;
                    from = SelfRenderPos() + Vector3.up * bc; facing = core.Predicted.Facing; bpitch = core.OwnBeamPitch; target = core.OwnBeamTarget; glow = 0.4f + 0.6f * core.Focus01;
                    e = default(RemoteEntity); e.Unit = core.Unit;
                }
                else
                {
                    if (!core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || !e.Beam) continue;
                    from = new Vector3(e.Pos.X, e.Y + bc, e.Pos.Z); facing = e.Facing; target = e.BeamTarget;
                }
                RemoteEntity te;
                if (target == core.Entity && core.Alive) to = SelfRenderPos() + Vector3.up * bc;
                else if (target >= 0 && core.GetRemote(target, clockMs, out te) && te.Alive) to = new Vector3(te.Pos.X, te.Y + bc, te.Pos.Z);
                else
                {
                    float range = core.Rules.Weapons[core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Weapon].Range;
                    Vec2 bp2; float bpy;
                    core.Shape.FromLocal(new Vec2(from.x, from.z), from.y, new Vec2(Mathf.Cos(facing), Mathf.Sin(facing)) * (Mathf.Cos(bpitch) * range), Mathf.Sin(bpitch) * range, out bp2, out bpy);
                    to = new Vector3(bp2.X, bpy, bp2.Z);
                }
                view.DrawBeam(from, to, Color.Lerp(new Color(0.3f, 0.8f, 1f), Color.white, glow), 0.05f + 0.07f * glow);
            }
            // 爆炸：0.35 秒内从小放大
            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                float t = (float)(clockMs - blasts[i].At) / 350f;
                if (t >= 1f) { blasts.RemoveAt(i); continue; }
                view.DrawBlast(blasts[i].Pos + Vector3.up * 0.25f, blasts[i].Radius * (0.3f + 0.7f * t), new Color(1f, 0.6f, 0.2f, 0.55f * (1f - t)));
            }

            core.GetOwnGhosts(ownShots, ownShotY);
            for (int i = 0; i < ownShots.Count; i++)
                view.DrawProjectile(new Vector3(ownShots[i].X, ownShotY[i], ownShots[i].Z), core.Predicted.Facing, true);
        }

        void ConsumeEvents()
        {
            for (int i = 0; i < core.Events.Count; i++)
            {
                var e = core.Events[i];
                switch (e.Type)
                {
                    case MatchEventType.Kill:
                    {
                        // 只播报玩家被击杀：机器人与怪物成百上千，逐条播报会把这一栏刷满
                        RemoteEntity dead;
                        if (core.GetRemote(e.B, clockMs, out dead) && dead.Kind == EntityKind.Player) Feed(Name(e.A) + " killed " + Name(e.B));
                        break;
                    }
                    case MatchEventType.RoundStart: Feed("round " + e.A + " started"); break;
                    case MatchEventType.TerrainChanged: Feed("terrain changed: everyone back to the safe zone"); break;
                    case MatchEventType.Removed: Feed(Name(e.A) + " held the gold edge two rounds in a row and was sent out"); break;
                    case MatchEventType.Explode:
                        blasts.Add(new Blast { Pos = new Vector3(e.X, e.P / 100f, e.Z), Radius = e.V, At = clockMs });
                        break;
                    case MatchEventType.Hit:
                        if (e.B == core.Entity && e.D == (int)HitVerdict.Hit) hitFlash = 0.25f;
                        // 自己瞄中的出手没有造成伤害时，明确告诉玩家原因（NET-02）
                        if (e.A == core.Entity)
                        {
                            if (e.D == (int)HitVerdict.Dodged) Note("DODGED");
                            else if (e.D == (int)HitVerdict.Blocked) Note("BLOCKED BY COVER");
                            else if (e.D == (int)HitVerdict.SafeZone) Note("PROTECTED");
                            else if (e.D == (int)HitVerdict.Hit) Note("HIT " + Mathf.RoundToInt(e.V));
                        }
                        else if (e.B == core.Entity && e.D == (int)HitVerdict.Dodged) Note("you dodged");
                        break;
                }
            }
            core.Events.Clear();
        }

        string note = ""; float noteTimer;
        void Note(string t) { note = t; noteTimer = 0.9f; }

        string Name(int id) { return id == core.Entity ? "you" : ("#" + id); }
        void Feed(string s) { if (feed.Count == 0) feedTimer = 3f; feed.Add(s); if (feed.Count > 5) feed.RemoveAt(0); }

        // ------------------------------------------------------------------ 界面
        GUIStyle big, small, boxStyle;

        Texture2D bubbleTex;

        /// <summary>
        /// 敌方玩家被己方任何单位看到、但不在画面里时，在屏幕边缘画一个头像气泡指示他的方向（WLD-66）。
        /// 只提示玩家，不提示机器人与怪物（WLD-71）。看不看得见由服务器按己方共享视野与视线遮挡决定（WLD-65），这里只管画。
        /// 气泡是队伍颜色的圆，中间一个字母表示他拿的武器。
        /// </summary>
        void DrawEnemyBubbles(float w, float h, float scale)
        {
            if (cam == null || view == null || core == null || core.Entity < 0) return;
            if (bubbleTex == null)
            {
                const int n = 48;
                bubbleTex = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = x - (n - 1) * 0.5f, dy = y - (n - 1) * 0.5f;
                        float a = Mathf.Clamp01(n * 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                        bubbleTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                bubbleTex.Apply();
            }
            const float m = 34f; // 离屏幕边缘的距离
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Hidden || e.Faction == core.Faction) continue;
                if (!MatchRuleSet.IsPlayerUnit(e.Unit)) continue;
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(new Vector3(e.Pos.X, e.Y + 1f, e.Pos.Z)));
                float gx = sp.x / scale, gy = h - sp.y / scale;
                bool behind = sp.z <= 0f;
                if (!behind && gx > m && gx < w - m && gy > m && gy < h - m) continue; // 已经在画面里，不用提示
                var d = new Vector2(gx - w * 0.5f, gy - h * 0.5f);
                if (behind) d = -d; // 在镜头后面时投影是反的
                if (d.sqrMagnitude < 1e-4f) d = new Vector2(0f, 1f);
                float k = Mathf.Min((w * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.x)), (h * 0.5f - m) / Mathf.Max(1e-3f, Mathf.Abs(d.y)));
                Vector2 bp = new Vector2(w * 0.5f, h * 0.5f) + d * k;
                string letter = e.Unit == MatchRuleSet.UnitSword ? "S" : e.Unit == MatchRuleSet.UnitHammer ? "H" : e.Unit == MatchRuleSet.UnitLaser ? "L" : e.Unit == MatchRuleSet.UnitGrenade ? "G" : "R";
                var oldCol = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bp.x - 19f, bp.y - 19f, 38f, 38f), bubbleTex);
                GUI.color = ArenaView.FactionColor(e.Faction); GUI.DrawTexture(new Rect(bp.x - 16f, bp.y - 16f, 32f, 32f), bubbleTex);
                GUI.color = Color.black; GUI.Label(new Rect(bp.x - 5f, bp.y - 10f, 20f, 20f), letter, small);
                GUI.color = oldCol;
            }
        }

        void OnGUI()
        {
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
                boxStyle = new GUIStyle(GUI.skin.box);
            }
            if (phase == Phase.Menu || phase == Phase.Lost) { Menu(w, h); return; }
            if (phase == Phase.Connecting) { GUI.Label(new Rect(12, 8, w - 24, 30), status, big); return; }
            Hud(w, h);
        }

        void Menu(float w, float h)
        {
            GUILayout.BeginArea(new Rect(14, 14, Mathf.Min(460, w - 28), h - 28), boxStyle);
            GUILayout.Label("StarStaker - public arena (P0c)", big);
            if (status.Length > 0) GUILayout.Label(status);
            GUILayout.Space(6);
            GUILayout.Label("server");
            url = GUILayout.TextField(url);
            GUILayout.Label("side");
            side = Choice(new[] { "auto", "red", "blue", "watch" }, new[] { (int)Proto.SideAuto, 0, 1, (int)Proto.SideSpectator }, side);
            side = Choice(new[] { "yellow (4 teams)", "green (4 teams)" }, new[] { 2, 3 }, side); // 壳中斗和迷你星球有四支队伍；八角笼里选了也会自动分队
            GUILayout.Label("weapon");
            unit = Choice(new[] { "rifle", "sword", "laser", "grenade", "hammer" }, new[] { MatchRuleSet.UnitRifle, MatchRuleSet.UnitSword, MatchRuleSet.UnitLaser, MatchRuleSet.UnitGrenade, MatchRuleSet.UnitHammer }, unit);
            GUILayout.Label("flight level (test switch)");
            flight = Choice(new[] { "0", "1", "2", "3", "5", "10" }, new[] { 0, 1, 2, 3, 5, 10 }, flight);
            GUILayout.Label("simulated network (server side)");
            tier = Choice(new[] { "none", "T1 20ms", "T2 80ms 0.5%", "T3 150ms 1%" }, new[] { (int)Proto.TierNone, 0, 1, 2 }, tier);
            tier = Choice(new[] { "T4 250ms 3%", "T5 400ms 5%" }, new[] { 3, 4 }, tier);
            GUILayout.Label("transport");
            if (NetSocket.RtcSupported) wantRtc = Choice(new[] { "websocket only", "websocket + unreliable channel" }, new[] { 0, 1 }, wantRtc ? 1 : 0) == 1;
            else GUILayout.Label("websocket only (the unreliable channel exists in the web build)", small);
            GUILayout.Label("controls");
            touchUi = Choice(new[] { "keyboard + mouse", "touch" }, new[] { 0, 1 }, touchUi ? 1 : 0) == 1;
            GUILayout.Space(10);
            if (GUILayout.Button("JOIN", GUILayout.Height(44))) Connect();
            GUILayout.Space(8);
            GUILayout.Label("PC: WASD move, mouse aim, left click light attack, right click heavy, Space jump (flight level 10: hold Space to fly up, also out of a dive), Left Shift dodge, E take off, Q land (flight level 10 only), V switch view (top-down, third person, first person), Tab scoreboard.\nTouch: left half moves, right half aims and fires, buttons for dodge and heavy.", small);
            if (lastSaved.Length > 0) GUILayout.Label(lastSaved, small);
            GUILayout.EndArea();
        }

        static int Choice(string[] names, int[] values, int current)
        {
            GUILayout.BeginHorizontal();
            for (int i = 0; i < names.Length; i++)
            {
                bool on = values[i] == current;
                if (GUILayout.Toggle(on, names[i], GUI.skin.button, GUILayout.Height(30)) && !on) current = values[i];
            }
            GUILayout.EndHorizontal();
            return current;
        }

        void Hud(float w, float h)
        {
            var c = core;
            if (c.Rules == null) return;
            int hz = c.Rules.TickHz;
            if (CloseView)
            {
                // 准星
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 9f, 2f, 18f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 9f, h * 0.5f - 1f, 18f, 2f), Texture2D.whiteTexture);
            }
            if (c.Entity >= 0 && c.Rules.Weapons[c.Rules.Units[Mathf.Clamp(c.Unit, 0, c.Rules.Units.Length - 1)].Weapon].FocusSec > 0f)
                GUI.Label(new Rect(w * 0.5f - 60f, h * 0.5f + 40f, 160f, 22f), "focus " + Mathf.RoundToInt(c.Focus01 * 100f) + "%", small);
            DrawEnemyBubbles(w, h, Mathf.Max(1f, Screen.height / 720f));
            if (c.Entity >= 0 && c.Alive)
            {
                var hw = c.Rules.Weapons[c.Rules.Units[Mathf.Clamp(c.Unit, 0, c.Rules.Units.Length - 1)].Weapon];
                if (hw.ChargeMaxSec > 0f && c.Predicted.ChargeTicks > 0)
                {
                    // 蓄力条：蓄满变金色，此时松开命中会造成硬直
                    float c01 = Mathf.Clamp01(c.Predicted.ChargeTicks / (hw.ChargeMaxSec * hz));
                    var old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(w * 0.5f - 61f, h * 0.5f + 43f, 122f, 10f), Texture2D.whiteTexture);
                    GUI.color = c01 >= 1f ? new Color(1f, 0.82f, 0.2f) : Color.white; GUI.DrawTexture(new Rect(w * 0.5f - 60f, h * 0.5f + 44f, 120f * c01, 8f), Texture2D.whiteTexture);
                    GUI.color = old;
                }
                if (hw.Momentum)
                {
                    // 势能：三个小格，攒到几层亮几格（GDD-02-R002）；刚放出终结技时闪一下字
                    var old2 = GUI.color;
                    for (int k = 0; k < c.Rules.MomentumMax; k++)
                    {
                        GUI.color = k < c.Predicted.Momentum ? new Color(1f, 0.82f, 0.2f) : new Color(0f, 0f, 0f, 0.5f);
                        GUI.DrawTexture(new Rect(w * 0.5f - 32f + k * 22f, h * 0.5f + 26f, 18f, 8f), Texture2D.whiteTexture);
                    }
                    GUI.color = old2;
                    if (finisherTimer > 0f) GUI.Label(new Rect(w * 0.5f - 60f, h * 0.5f - 60f, 200f, 22f), "FINISHER x" + finisherLayers, small);
                }
                if (c.Predicted.StaggerLeft > 0) GUI.Label(new Rect(w * 0.5f - 60f, h * 0.5f + 60f, 160f, 22f), "STAGGERED", small);
            }
            if (!touchUi) GUI.Label(new Rect(w - 250, h - 26, 240, 22), "view: " + (viewMode == 0 ? "top-down" : viewMode == 1 ? "third person" : "first person") + "  (V to switch)", small);
            // 顶部：回合与地形
            string top = "round " + c.RoundIndex + "   " + Clock(c.RoundTicksLeft / hz);
            if (c.TerrainTicksLeft >= 0)
            {
                int ts = c.TerrainTicksLeft / hz;
                top += ts <= 30 ? "      TERRAIN CHANGES IN " + ts + " s" : "      terrain " + Clock(ts);
            }
            GUI.Label(new Rect(w * 0.5f - 220, 6, 440, 28), top, big);

            // 左下：自己的状态
            if (c.Entity >= 0)
            {
                var def = c.Rules.Units[c.Unit];
                var wpn = c.Rules.Weapons[def.Weapon];
                float y = h - 96;
                if (!c.Alive) GUI.Label(new Rect(w * 0.5f - 160, h * 0.4f, 320, 30), "respawn in " + (c.RespawnTicks / hz + 1) + " s", big);
                Bar(new Rect(14, y, 260, 18), c.Shield / def.MaxShield, new Color(0.35f, 0.9f, 1f), "shield " + Mathf.CeilToInt(c.Shield));
                float cd = c.Predicted.DodgeCd / (float)(c.Rules.DodgeCooldownSec * hz);
                Bar(new Rect(14, y + 24, 260, 14), 1f - cd, cd > 0 ? new Color(0.6f, 0.6f, 0.6f) : new Color(0.5f, 1f, 0.5f), cd > 0 ? "dodge " + (c.Predicted.DodgeCd / hz + 1) + " s" : "dodge ready");
                if (wpn.HeatMax > 0) Bar(new Rect(14, y + 44, 260, 14), c.Predicted.Heat / (float)wpn.HeatMax, c.Predicted.Heat >= wpn.HeatMax ? new Color(1f, 0.4f, 0.2f) : new Color(1f, 0.8f, 0.3f), c.Predicted.Heat >= wpn.HeatMax ? "OVERHEATED: heavy x2" : "heat");
                if (wpn.MagSize > 0)
                {
                    bool reloading = c.Predicted.AttackCd > wpn.CooldownSec * hz + 1 && wpn.ReloadSec > 0f && c.Predicted.AttackCd > wpn.HeavyCooldownSec * hz + 1;
                    int ammo = c.Predicted.Ammo == 0 ? wpn.MagSize : c.Predicted.Ammo;
                    GUI.Label(new Rect(284, y + 42, 220, 22), reloading ? "RELOADING" : "ammo " + ammo + " / " + wpn.MagSize, small);
                }
                if (c.Predicted.SafeLeft > 0) GUI.Label(new Rect(14, y - 26, 420, 24), "protected " + (c.Predicted.SafeLeft / hz + 1) + " s (cannot attack; ends when you leave)", small);
                if (hitFlash > 0f) { var col = GUI.color; GUI.color = new Color(1, 0.2f, 0.2f, hitFlash * 1.6f); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); GUI.color = col; }
            }
            else
            {
                GUI.Label(new Rect(14, h - 70, 500, 26), c.RemovedReason != 0 ? "You held the gold edge two rounds in a row and were sent out." : c.Rejected != 0 ? c.RejectText : (c.Full ? "Arena is full: watching." : "Watching."), big);
                if (GUI.Button(new Rect(14, h - 40, 160, 32), "enter arena")) { int n = c.WriteJoin(sendBuf, side == Proto.SideSpectator ? Proto.SideAuto : side, unit, flight); sock.Send(sendBuf, n); }
            }

            if (noteTimer > 0f) GUI.Label(new Rect(w * 0.5f - 150, h * 0.5f - 90, 300, 30), note, big);
            if (c.ViewDelayOverCap) GUI.Label(new Rect(w * 0.5f - 260, 34, 520, 22), "HIGH LATENCY: what you see is " + Mathf.RoundToInt(c.ViewDelayMs) + " ms old, hits are only compensated up to " + Mathf.RoundToInt(c.Rules.LagCompMaxMs) + " ms", small);

            // 右上：联网数据
            var m = c.M;
            float frozen = m.RenderSamples > 0 ? 100f * m.RenderStarved / m.RenderSamples : 0f;
            int contact = m.ShotAgree + m.ShotClientOnly + m.ShotServerOnly;
            string net = (core.Unreliable ? "transport: unreliable channel\n" : (wantRtc && NetSocket.RtcSupported ? "transport: websocket (channel " + (sock.RtcState == 4 ? "FAILED" : "connecting") + ")\n" : "transport: websocket\n")) + "confirm " + NetMetrics.Pct(m.RttMs, 0.5).ToString("F0") + " ms (p95 " + NetMetrics.Pct(m.RttMs, 0.95).ToString("F0") + ")\n"
                + "corrections " + m.Corrections + " (large " + m.LargeCorrections + ")\n"
                + "others frozen " + frozen.ToString("F1") + "%\n"
                + "dodged " + m.ShotDodged + "  cover " + m.ShotBlocked + "\n"
                + "shots " + m.Shots + "  disputed " + (contact > 0 ? (100f * (m.ShotClientOnly + m.ShotServerOnly) / contact).ToString("F0") : "0") + "%\n"
                + "K " + m.Kills + "  D " + m.Deaths;
            GUI.Label(new Rect(w - 250, 6, 244, 132), net, small);
            if (GUI.Button(new Rect(w - 250, 136, 116, 26), "save stats")) SaveStats();
            if (GUI.Button(new Rect(w - 128, 136, 116, 26), "leave")) { SaveStats(); sock.Close(); phase = Phase.Menu; status = ""; return; }
            if (lastSaved.Length > 0) GUI.Label(new Rect(w - 250, 164, 244, 22), lastSaved, small);

            // 击杀信息
            for (int i = 0; i < feed.Count; i++) GUI.Label(new Rect(14, 40 + i * 20, 600, 22), feed[i], small);

            if (showScore || touchUi) Scoreboard(w, h);
            if (touchUi) TouchButtons(w, h);
        }

        void Scoreboard(float w, float h)
        {
            float x = touchUi ? w - 250 : w * 0.5f - 170, y = touchUi ? 160 : 60;
            var sb = new StringBuilder("        K   D   round\n");
            int teams = 2;
            for (int id = 0; id < core.EntityCount; id++) { RemoteEntity te; if (core.GetRemote(id, clockMs, out te) && te.Kind == EntityKind.Player && te.Faction >= 2) teams = 4; }
            for (int f = 0; f < teams; f++)
            {
                sb.Append(f == 0 ? "RED\n" : f == 1 ? "BLUE\n" : f == 2 ? "YELLOW\n" : "GREEN\n");
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (!core.GetRemote(id, clockMs, out e) || e.Kind != EntityKind.Player || e.Faction != f) continue;
                    sb.Append("  ").Append((id == core.Entity ? "you" : "#" + id).PadRight(5)).Append(e.Kills.ToString().PadLeft(3)).Append(e.Deaths.ToString().PadLeft(4))
                      .Append(e.RoundKills.ToString().PadLeft(6)).Append(e.Golden ? "  GOLD" : "").Append(e.Alive ? "" : "  (dead)").Append('\n');
                }
            }
            GUI.Box(new Rect(x, y, 240, 230), "");
            GUI.Label(new Rect(x + 8, y + 4, 230, 226), sb.ToString(), small);
        }

        void TouchButtons(float w, float h)
        {
            float scale = Mathf.Max(1f, Screen.height / 720f);
            Rect d = DodgeRect, hv = HeavyRect;
            GUI.Box(new Rect(d.x / scale, (Screen.height - d.yMax) / scale, d.width / scale, d.height / scale), "DODGE");
            GUI.Box(new Rect(hv.x / scale, (Screen.height - hv.yMax) / scale, hv.width / scale, hv.height / scale), "HEAVY");
        }

        static string Clock(int sec) { return (sec / 60) + ":" + (sec % 60).ToString("00"); }

        void Bar(Rect r, float v, Color col, string label)
        {
            var c0 = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.6f); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = col; GUI.DrawTexture(new Rect(r.x + 1, r.y + 1, (r.width - 2) * Mathf.Clamp01(v), r.height - 2), Texture2D.whiteTexture);
            GUI.color = c0;
            GUI.Label(new Rect(r.x + 4, r.y - 2, r.width, r.height + 6), label, small);
        }

        // ------------------------------------------------------------------ 结果导出
        static string N(double v) { return double.IsNaN(v) || double.IsInfinity(v) ? "0" : v.ToString("0.###", CultureInfo.InvariantCulture); }

        void SaveStats()
        {
            if (core == null || core.M.Snapshots == 0) return;
            var m = core.M;
            double sec = (clockMs - startedMs) / 1000.0;
            int contact = m.ShotAgree + m.ShotClientOnly + m.ShotServerOnly;
            var sb = new StringBuilder();
            sb.Append("{\"test\":\"P0c\",\"device\":\"").Append((SystemInfo.deviceModel ?? "").Replace("\"", "'")).Append("\",\"platform\":\"").Append(Application.platform)
              .Append("\",\"tier\":\"").Append(tier == Proto.TierNone ? "none" : NetTier.All[tier].Name).Append("\",\"transport\":\"").Append(core.Unreliable ? "unreliable" : "websocket").Append("\",\"touch\":").Append(touchUi ? "true" : "false")
              .Append(",\"seconds\":").Append(N(sec)).Append(",\"inputs\":").Append(m.Inputs).Append(",\"snapshots\":").Append(m.Snapshots)
              .Append(",\"corrections\":").Append(m.Corrections).Append(",\"largeCorrections\":").Append(m.LargeCorrections)
              .Append(",\"correctionMeanCm\":").Append(N(m.Corrections > 0 ? m.CorrectionSum / m.Corrections * 100 : 0)).Append(",\"correctionMaxCm\":").Append(N(m.CorrectionMax * 100))
              .Append(",\"confirmP50Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.5))).Append(",\"confirmP95Ms\":").Append(N(NetMetrics.Pct(m.RttMs, 0.95)))
              .Append(",\"snapGapP95Ms\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 0.95))).Append(",\"snapGapMaxMs\":").Append(N(NetMetrics.Pct(m.SnapGapMs, 1.0)))
              .Append(",\"frozenPct\":").Append(N(m.RenderSamples > 0 ? 100.0 * m.RenderStarved / m.RenderSamples : 0))
              .Append(",\"shots\":").Append(m.Shots).Append(",\"shotAgree\":").Append(m.ShotAgree).Append(",\"shotClientOnly\":").Append(m.ShotClientOnly).Append(",\"shotServerOnly\":").Append(m.ShotServerOnly).Append(",\"shotDodged\":").Append(m.ShotDodged).Append(",\"shotBlockedByCover\":").Append(m.ShotBlocked)
              .Append(",\"shotDisputePct\":").Append(N(contact > 0 ? 100.0 * (m.ShotClientOnly + m.ShotServerOnly) / contact : 0))
              .Append(",\"incomingAgree\":").Append(m.IncomingAgree).Append(",\"incomingDisagree\":").Append(m.IncomingDisagree).Append(",\"incomingUnseen\":").Append(m.IncomingUnseen).Append(",\"incomingPhantom\":").Append(m.IncomingPhantom)
              .Append(",\"kills\":").Append(m.Kills).Append(",\"deaths\":").Append(m.Deaths)
              .Append(",\"fpsAvg\":").Append(N(sec > 0 ? Time.frameCount / Math.Max(1.0, Time.realtimeSinceStartupAsDouble) : 0)).Append("}");
            string json = sb.ToString();
            string name = "p0c_client_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".json";
            if (WebEnv.IsWeb)
            {
                string post = (WebEnv.Https ? "https://" : "http://") + WebEnv.Host + "/p0c-result";
                StartCoroutine(Post(post, json));
                lastSaved = "stats sent to server";
            }
            else
            {
                try
                {
                    string dir = System.IO.Path.Combine(Application.persistentDataPath, "p0c");
                    System.IO.Directory.CreateDirectory(dir);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(dir, name), json);
                    lastSaved = "saved " + System.IO.Path.Combine(dir, name);
                    // 同时发给服务器，结果集中在仓库的 results/ 下
                    string http = url.Replace("wss://", "https://").Replace("ws://", "http://");
                    if (http.EndsWith("/ws")) StartCoroutine(Post(http.Substring(0, http.Length - 3) + "/p0c-result", json));
                }
                catch (Exception e) { lastSaved = "save failed: " + e.Message; }
            }
        }

        System.Collections.IEnumerator Post(string to, string json)
        {
            using (var req = new UnityWebRequest(to, "POST"))
            {
                req.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                req.downloadHandler = new DownloadHandlerBuffer();
                req.SetRequestHeader("Content-Type", "application/json");
                yield return req.SendWebRequest();
            }
        }

        void OnDestroy() { sock.Close(); }
    }
}
