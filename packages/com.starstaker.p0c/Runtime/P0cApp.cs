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
        bool wantRtc = NetSocket.RtcSupported; // 网页版默认同时开不可靠通道；编辑器里没有
        int rtcPhase;   // 0 未开始 1 已启动，等 offer 2 offer 已发出
        readonly byte[] sdpBuf = new byte[16384];
        bool touchUi;

        readonly NetSocket sock = new NetSocket();
        ClientCore core;
        readonly ArenaView view = new ArenaView();
        Camera cam;
        readonly byte[] sendBuf = new byte[256];
        readonly byte[] recvBuf = new byte[65536];

        // 客户端 tick（30Hz）
        double clockMs, nextTickMs;
        const double TickMs = 1000.0 / 30.0;
        Vec2 prevPos, currPos;      // 自己角色上一 tick 与这一 tick 的预测位置，帧间插值
        Vector3 smoothOffset;       // 被服务器校正时不瞬移，而是把差值在一小段时间内抹平
        float swingTimer;           // 自己的挥砍动画
        int terrainSeen = -1;
        readonly List<RemoteProjectile> projs = new List<RemoteProjectile>();
        readonly List<Vec2> ownShots = new List<Vec2>();
        readonly List<string> feed = new List<string>();
        float feedTimer;
        double startedMs;
        float hitFlash;
        string lastSaved = "";

        // 输入
        Vec2 inMove; float inAim; byte inButtons; bool dodgeLatch;
        int moveTouch = -1, aimTouch = -1; Vector2 moveOrigin, aimOrigin;
        bool showScore;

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
                else if (k == "side") side = v == "red" ? 0 : v == "blue" ? 1 : v == "watch" ? Proto.SideSpectator : Proto.SideAuto;
                else if (k == "weapon") unit = v == "sword" ? 1 : 0;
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
            if (phase == Phase.Menu || phase == Phase.Lost) { DrawIdle(); return; }

            var st = sock.Status;
            if (st == NetSocket.State.Closed)
            {
                status = phase == Phase.Connecting ? "cannot reach " + url + " (is the server running?)" : "connection closed";
                phase = Phase.Lost;
                return;
            }
            if (st == NetSocket.State.Open && !helloSent)
            {
                int n = core.WriteHello(sendBuf, side, unit, tier, SystemInfo.deviceName ?? "player");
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
            PumpRtc();
            if (core.M.Corrections != corrBefore)
            {
                Vec2 d = before - core.Predicted.Pos;
                if (d.LenSq < 9f) smoothOffset += new Vector3(d.X, 0, d.Z);
                currPos = core.Predicted.Pos; prevPos = currPos;
            }

            if (core.Welcomed && phase == Phase.Connecting)
            {
                phase = Phase.Playing; status = "";
                nextTickMs = clockMs; startedMs = clockMs;
                prevPos = currPos = core.Predicted.Pos;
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
                prevPos = core.Predicted.Pos;
                int n = core.Tick(clockMs, inMove, inAim, b, sendBuf);
                if (n > 0) { if (core.Unreliable) sock.RtcSend(sendBuf, n); else sock.Send(sendBuf, n); }
                currPos = core.Predicted.Pos;
                if (!wasAlive || Vec2.DistSq(prevPos, currPos) > 4f) prevPos = currPos;
                if (core.LastResult.FiredLight || core.LastResult.FiredHeavy) swingTimer = 0.18f;
            }
            if (clockMs - nextTickMs > 500) nextTickMs = clockMs;

            core.SampleRender(clockMs, dtf * 1000.0);
            ConsumeEvents();

            smoothOffset = Vector3.Lerp(smoothOffset, Vector3.zero, 1f - Mathf.Exp(-dtf * 14f));
            swingTimer = Mathf.Max(0f, swingTimer - dtf);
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
            inMove = new Vec2(0, 0); inButtons = 0;
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            var ts = Touchscreen.current;
            if (kb != null)
            {
                float x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                float z = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                inMove = new Vec2(x, z);
                if (kb.spaceKey.wasPressedThisFrame) dodgeLatch = true;
                showScore = kb.tabKey.isPressed;
            }
            if (!touchUi && mouse != null && core.Entity >= 0)
            {
                Vector2 mp = mouse.position.ReadValue();
                var ray = cam.ScreenPointToRay(new Vector3(mp.x, mp.y, 0));
                if (Mathf.Abs(ray.direction.y) > 1e-4f)
                {
                    float t = (1.1f - ray.origin.y) / ray.direction.y;
                    Vector3 hit = ray.origin + ray.direction * t;
                    Vector3 me = SelfRenderPos();
                    inAim = Mathf.Atan2(hit.z - me.z, hit.x - me.x);
                }
                if (mouse.leftButton.isPressed && GUIUtility.hotControl == 0) inButtons |= InputCmd.Light;
                if (mouse.rightButton.isPressed) inButtons |= InputCmd.Heavy;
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
        Vector3 SelfRenderPos()
        {
            float a = Mathf.Clamp01((float)(1.0 - (nextTickMs - clockMs) / TickMs));
            Vec2 p = prevPos + (currPos - prevPos) * a;
            return new Vector3(p.X, 0, p.Z) + smoothOffset;
        }

        void Render()
        {
            if (!view.Ready || core.Terrain == null) return;
            view.DrawWorld();
            Vector3 focus = new Vector3(core.Rules.ArenaSize * 0.5f, 0, core.Rules.ArenaSize * 0.5f);
            float dist = 46f, pitch = 68f;
            if (core.Entity >= 0) { focus = SelfRenderPos(); dist = touchUi ? 26f : 24f; pitch = 58f; }
            var rot = Quaternion.Euler(pitch, 0, 0);
            Vector3 want = focus - rot * Vector3.forward * dist;
            cam.transform.position = Vector3.Lerp(cam.transform.position, want, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));
            cam.transform.rotation = rot;

            for (int id = 0; id < ClientCore.MaxEntities; id++)
            {
                RemoteEntity e;
                if (!core.GetRemote(id, clockMs, out e)) continue;
                float radius = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)].Radius;
                if (id == core.Entity)
                {
                    if (!core.Alive) continue;
                    view.DrawPlayer(SelfRenderPos(), core.Predicted.Facing, e.Faction, e.Unit, e.Golden, core.Predicted.SafeLeft > 0, core.Predicted.InvulnLeft > 0,
                        core.Shield / core.Rules.Units[e.Unit].MaxShield, true, radius, swingTimer / 0.18f);
                    continue;
                }
                if (!e.Alive || e.Hidden) continue;
                view.DrawPlayer(new Vector3(e.Pos.X, 0, e.Pos.Z), e.Facing, e.Faction, e.Unit, e.Golden, e.Safe, e.Dodging, e.Shield01, false, radius, 0f);
            }

            core.GetProjectiles(clockMs, projs);
            for (int i = 0; i < projs.Count; i++)
            {
                if (projs[i].Owner == core.Entity) continue; // 自己的子弹用本地预测的那一份，立即出现
                view.DrawProjectile(new Vector3(projs[i].Pos.X, 0, projs[i].Pos.Z), projs[i].Angle, false);
            }
            core.GetOwnGhosts(ownShots);
            for (int i = 0; i < ownShots.Count; i++)
                view.DrawProjectile(new Vector3(ownShots[i].X, 0, ownShots[i].Z), core.Predicted.Facing, true);
        }

        void ConsumeEvents()
        {
            for (int i = 0; i < core.Events.Count; i++)
            {
                var e = core.Events[i];
                switch (e.Type)
                {
                    case MatchEventType.Kill: Feed(Name(e.A) + " killed " + Name(e.B)); break;
                    case MatchEventType.RoundStart: Feed("round " + e.A + " started"); break;
                    case MatchEventType.TerrainChanged: Feed("terrain changed: everyone back to the safe zone"); break;
                    case MatchEventType.Removed: Feed(Name(e.A) + " held the gold edge two rounds in a row and was sent out"); break;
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
            GUILayout.Label("weapon");
            unit = Choice(new[] { "rifle", "sword" }, new[] { 0, 1 }, unit);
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
            GUILayout.Label("PC: WASD move, mouse aim, left click light attack, right click heavy, Space dodge, Tab scoreboard.\nTouch: left half moves, right half aims and fires, buttons for dodge and heavy.", small);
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
                GUI.Label(new Rect(14, h - 70, 500, 26), c.RemovedReason != 0 ? "You held the gold edge two rounds in a row and were sent out." : (c.Full ? "Arena is full: watching." : "Watching."), big);
                if (GUI.Button(new Rect(14, h - 40, 160, 32), "enter arena")) { int n = c.WriteJoin(sendBuf, side == Proto.SideSpectator ? Proto.SideAuto : side, unit); sock.Send(sendBuf, n); }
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
            for (int f = 0; f < 2; f++)
            {
                sb.Append(f == 0 ? "RED\n" : "BLUE\n");
                for (int id = 0; id < ClientCore.MaxEntities; id++)
                {
                    RemoteEntity e;
                    if (!core.GetRemote(id, clockMs, out e) || e.Faction != f) continue;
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
