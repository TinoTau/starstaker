// 客户端：界面（大厅菜单、计分板……）（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：DrawEnemyBubbles、OnGUI、RoomQuery、Menu、Choice、Hud、Scoreboard、TouchButtons、Clock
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
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + 1f, e.Pos.Z)));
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
            bool down = Event.current.type == EventType.MouseDown;
            if (phase == Phase.Playing && !InSpace && !InLeisure && !Travelling && !ShipBoardOpen && !accountScreen) ScreenKeyClick(Event.current);   // 屏幕上的功能键：先于别的界面接鼠标（P0cApp.Interact.cs）
            DrawGui();
            NoteGuiPress(down);   // 界面接走了这一下按下：不算开火（P0cApp.Input.cs MouseFires）
        }

        void DrawGui()
        {
            if (InSpace || InLeisure) return;   // 在宇宙里、休闲街里：界面是它们自己的
            float s = Mathf.Max(1f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (big == null)
            {
                big = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
                small = new GUIStyle(GUI.skin.label) { fontSize = 13 };
                boxStyle = new GUIStyle(GUI.skin.box);
            }
            if (Travelling) { TravelOverlay(w, h); return; }
            ArrivalFlash(w, h);   // 落地镜头开头的一闪白（P0cApp.SpaceArrive.cs）
            if (accountScreen) { AccountScreen(w, h); return; }   // 先起昵称或登录（P0cApp.Account.cs）   // 坐运输船的过场（STN-R33 起）：盖住别的界面
            if (phase == Phase.Menu || phase == Phase.Lost || ShipBoardOpen) { Menu(w, h); return; }   // 没连上时，或者在空间站的运输船跟前按了 G：去向的面板（STN-R30）
            if (phase == Phase.Editor) { EditorGui(w, h); return; }
            TraceGui(s);
            if (phase == Phase.Connecting) { if (transit != null) TransitOverlay(w, h); else GUI.Label(new Rect(12, 8, w - 24, 30), status, big); return; }   // 连接中：在通道里就不显示“connecting …”（ARC-R215）
            Hud(w, h);
        }

        /// <summary>进入界面里选的 PvE 测试情况（PveTestCases）：每条覆盖一个 set=。主动 PvE 和占领无主产区的那一局都带。</summary>
        string TestCaseSets()
        {
            string q = "";
            foreach (string s in PveTestCases.Sets[pveCase].Split(' ')) if (s.Length > 0) q += "&set=" + System.Uri.EscapeDataString(s);
            return q;
        }

        /// <summary>连接地址后面的房间选择（服务器的 /ws 说明了各项）。选“server default”时为空。</summary>
        string RoomQuery()
        {
            string q = "?mode=" + ModeKeys[mode];
            bool pveMode = PveModeKey(ModeKeys[mode]);
            if (ModeKeys[mode] == "level") return q + "&level=" + levelPick + "&bots=0";
            string land = landAt.x >= 0f ? "&land=" + landAt.x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "," + landAt.y.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + (landNear ? "&landnear=1" : "") : "";   // 低空飞行时自己挑的落点（STN-R49）
            if (claimSlot.Valid) return "?mode=claim&planet=" + claimSlot.PlanetName + "&number=" + claimSlot.Number + "&bots=" + pveMates + TestCaseSets();   // 占领这一号无主产区的那一局（STN-R51）：文明等级是星球定的，不带 civ=；进入界面里选的测试情况照带
            if (ModeKeys[mode] == "visit" && colonySlot.Valid) return "?mode=colony&planet=" + colonySlot.PlanetName + "&number=" + colonySlot.Number + "&bots=0" + land;   // 木卫三上的第几号产区（STN-R45）
            if (ModeKeys[mode] == "visit") return q + (pveZone ? "&zone=" + zone.Slot + land : "&landform=" + LandformKeys[pveLandform]) + "&bots=0" + (pveFort != null ? "&fort=" + pveFort : "");   // 在产区里闲逛（ARC-R216）：选地貌，或者自己的产区；也能逛自己搭的堡垒、闯它挂的内部关卡（安保测试）
            if (ModeKeys[mode] == "landruin" || ModeKeys[mode] == "landfull") return q + "&bots=0";   // 运输船落点的测试场景（STN-R44）：地貌、堡垒都是场景自己定的
            if (ModeKeys[mode] == "airfort") return q + "&landform=plain&civ=1&bots=0";   // 空中堡垒的演示场景（ARC-R434）：平原、1 级文明、没有代打
            if (InnerModeKey(ModeKeys[mode])) return q + "&bots=0";   // 内部关卡：合作闯关，没有代打；成长线由规则集关着，没有别的选项
            if (ModeKeys[mode] == "solidyard" || ModeKeys[mode] == "vehicleyard") return q + "&bots=0";   // 测试场、载具试验场（ARC-R229、R230）：不要代打（进去就被打死，什么也试不了）
            if (ModeKeys[mode] == "station") return q + "&bots=0" + (stationRoom.Length > 0 ? "&room=" + stationRoom : "");   // 进站出现在哪一间（P0cApp.StationRooms.cs）
            if (ModeKeys[mode] == "squad") return q + SquadQuery();   // 战术小队：产区 PvP 那一套（对手档案、每方几个人；15 个升级道具是这个玩法自带的，P0cApp.ZonePvp.cs）
            if (ModeKeys[mode] == "dualship") return q + DualShipQuery();   // 双船：产区 PvP 那一套（对手档案、每方几个人、自己的机器人，P0cApp.ZonePvp.cs）
            if (ModeKeys[mode] == "pvp") return q + ZonePvpQuery();   // 产区 PvP（测试期对面是代打，P0cApp.ZonePvp.cs）
            if (!pveMode && !pvpGrowth) return q;
            if (pveMode)
            {
                q += (pveZone ? "&zone=" + zone.Slot : "&landform=" + LandformKeys[pveLandform]) + "&civ=" + pveCiv + "&bots=" + pveMates;   // 我的产区：地貌按存着的（ARC-R316）
                q += TestCaseSets();
                if (pveFort != null) q += "&fort=" + pveFort;   // 自己搭的堡垒（ARC-R303）；不带就是内置的
            }
            else q += "&set=" + System.Uri.EscapeDataString("Growth.Enabled=true");   // PvP 里开局内成长（副武器、套装、肉鸽、血瓶、装备界面）
            if (pveRogue > 0) q += "&set=" + System.Uri.EscapeDataString("Growth.StartMainLevel=" + pveRogue) + "&set=" + System.Uri.EscapeDataString("Growth.StartSecLevel=" + Mathf.Min(pveRogue, 5));
            return q;
        }

        void Menu(float w, float h)
        {
            GUILayout.BeginArea(new Rect(14, 14, Mathf.Min(480, w - 28), h - 28), boxStyle);
            menuScroll = GUILayout.BeginScrollView(menuScroll); // 选项多了一屏放不下：整个菜单可以滚动
            bool board = ShipBoardOpen;   // 在空间站的运输船跟前：这块面板就是“坐船去哪”
            GUILayout.Label(board ? T("transport ship: where to?", "运输船：去哪里？") : "StarStaker", big);
            if (status.Length > 0) GUILayout.Label(status);
            if (board)
            {
                if (GUILayout.Button(T("stay in the station (G or Esc)", "留在站里（G 或 Esc）"), GUILayout.Height(30))) stationLeaveOpen = false;
                // 坐船去自己的产区（STN-R33、R37）：落在产区里，或者直接开一局主动 PvE（文明等级、代打人数用下面 PvE 那几项选的）
                if (GUILayout.Button(T("FLY TO MY ZONE (land and look around)", "飞往我的产区（降落，游历经营）"), GUILayout.Height(36))) FlyToMyZone("visit");
                if (GUILayout.Button(T("START A PvE MATCH IN MY ZONE", "在我的产区开启主动 PvE 对局"), GUILayout.Height(36))) FlyToMyZone("pve");
                // 飞进宇宙（WLD-25、61；STN-R45）：太阳系里手动飞、快速旅行，到木卫三的轨道上挑产区降落
                if (GUILayout.Button(T("FLY OUT INTO SPACE (solar system, pick a zone from orbit)", "飞进宇宙（太阳系；到木卫三的轨道上挑产区降落）"), GUILayout.Height(36))) StartCoroutine(SpaceFromStation());
                ZonePvpMenu();   // 产区 PvP（测试期：对面是代打）
            }
            else if (GUILayout.Button(T("ENTER THE SPACE STATION", "进入空间站"), GUILayout.Height(40))) GoStation();   // 没连上（服务器没开、断线）：改好地址再进
            GUILayout.Space(6);
            GUILayout.Label("server");
            url = GUILayout.TextField(url);
            GUILayout.Label("side");
            side = Choice(new[] { "auto", "red", "blue", "watch" }, new[] { (int)Proto.SideAuto, 0, 1, (int)Proto.SideSpectator }, side);
            side = Choice(new[] { "yellow (4 teams)", "green (4 teams)" }, new[] { 2, 3 }, side); // 壳中斗和迷你星球有四支队伍
            GUILayout.Label("mode (start the server first: Unity menu StarStaker > 1 Start or restart the game server)");
            int listed = System.Array.IndexOf(ModeKeys, "station");   // 空间站自己不列；它后面的（产区 PvP）从运输船的面板进，也不列
            if (mode >= listed && travelNote == null) mode = 0;   // 正在坐船去产区 PvP（这一帧刚点了按钮，mode 已经是 pvp）：不清掉（r447 的毛病：清成了壳中斗）
            for (int row = 0; row < listed; row += 3)   // 每排三个；以后加玩法只改上面那张表
            {
                int n = Math.Min(3, listed - row);
                var names = new string[n]; var ids = new int[n];
                for (int k = 0; k < n; k++) { names[k] = ModeNames[row + k]; ids[k] = row + k; }
                mode = Choice(names, ids, mode);
            }
            if (ModeKeys[mode] == "vehicleyard")
                GUILayout.Label("vehicle yard: the built-in vehicles parked next to the spawn (four movers, strider transforms with T, warbuggy has weapons, rockets and a fan); jump next to one to get in, hold down + jump to get out. Ramps of 20/30/40/50 degrees in the north, steps of 0.25/0.5/1/1.5 m in the south, a low beam (2.3 m) east of the spawn, a pond in the east", small);
            if (ModeKeys[mode] == "visit")
            {
                GUILayout.Label("zone visit: walk around the zone; stand at a building's entrance for 5 s to enter its inner world (security test, no PvE match)", small);
                if (!pveZone) pveLandform = Choice(LandformKeys, new[] { 0, 1, 2, 3, 4 }, pveLandform);   // 我的产区：地貌按存着的
                FortList();
            }
            if (PveModeKey(ModeKeys[mode]))
            {
                GUILayout.Label("PvE: landform, civilisation level, bot teammates, test case", small);
                if (!pveZone) pveLandform = Choice(LandformKeys, new[] { 0, 1, 2, 3, 4 }, pveLandform);   // 我的产区：地貌按存着的
                pveCiv = Choice(new[] { "civ 1", "civ 2", "civ 3", "civ 4", "civ 5" }, new[] { 1, 2, 3, 4, 5 }, pveCiv);
                pveMates = Choice(new[] { "alone", "1 bot", "3 bots" }, new[] { 0, 1, 3 }, pveMates);
                for (int c = 0; c < PveTestCases.Names.Length; c += 2)
                    pveCase = c + 1 < PveTestCases.Names.Length ? Choice(new[] { PveTestCases.Names[c], PveTestCases.Names[c + 1] }, new[] { c, c + 1 }, pveCase) : Choice(new[] { PveTestCases.Names[c] }, new[] { c }, pveCase);
                FortList();
            }
            if (ModeKeys[mode] == "squad") SquadMenu();
            if (ModeKeys[mode] == "dualship") DualShipMenu();
            if (InnerModeKey(ModeKeys[mode]))
            {
                GUILayout.Label("inner world level: A/D walk, Space jump, mouse aims in the plane of the screen. Fall and you return to the last checkpoint. Press the red emergency stop to clear it.");
                GUILayout.Label("how you break in (test switch; later the fortress decides):", small);
                innerEntry = (InnerEntry)Choice(new[] { "hidden door", "wall panel", "blast" }, new[] { 0, 1, 2 }, (int)innerEntry);
            }
            if (ModeKeys[mode] != "pve" && ModeKeys[mode] != "squad" && ModeKeys[mode] != "dualship" && !InnerModeKey(ModeKeys[mode]))
                pvpGrowth = Choice(new[] { "PvP: no growth", "PvP: with growth (secondary, sets, roguelike, flask)" }, new[] { 0, 1 }, pvpGrowth ? 1 : 0) == 1;
            if (ModeKeys[mode] == "pve" || pvpGrowth)
            {
                GUILayout.Label("starting roguelike level (test switch). Armour, necklace and sets: wear them in the match (I opens the gear screen)", small);
                pveRogue = Choice(new[] { "level 0", "3", "5", "6" }, new[] { 0, 3, 5, 6 }, pveRogue);
            }
            if (ModeKeys[mode] == "level") LevelList();
            if (GUILayout.Button("JOIN  " + ModeNames[mode], GUILayout.Height(40))) // 放在玩法选择下面：选项多的时候不会被挤出屏幕
            {
                joinMsg = ""; LeaveStationQuietly();
                if ((PveModeKey(ModeKeys[mode]) || ModeKeys[mode] == "visit") && pveZone) { playingLevel = null; zoneWant = ZoneId.None; StartCoroutine(JoinMyZone()); }   // 先取回自己的产区、本机登记立着的那一座，再进房间
                else if ((PveModeKey(ModeKeys[mode]) || ModeKeys[mode] == "visit") && pveFort != null) { playingLevel = null; StartCoroutine(JoinWithFort(pveFort)); }   // 先取回那座堡垒、本机登记，再进房间
                else if (ModeKeys[mode] != "level") { playingLevel = null; Connect(); }
                else if (levelPick == null) levelMsg = "pick a level first";
                else StartCoroutine(JoinLevel(levelPick));
            }
            if (joinMsg.Length > 0) GUILayout.Label(joinMsg, small);   // 进不去的原因写在 JOIN 下面：写在上面的面板里点的时候看不到（2026-12-14 Unity 里看到的）
            if (!board && GUILayout.Button("EDITOR: inner-world levels and fortresses (levels need no server)", GUILayout.Height(30))) EditorOpen();   // 在空间站里：到蓝图试验场的蓝图台进（TPL-R140）；没连上服务器时这里还留着
            if (GUILayout.Button("BOX TEST LEVEL (inner world, 3D rooms; no server needed)", GUILayout.Height(30))) { LeaveStationQuietly(); StartLocal(Levels.BoxTest(), Phase.Menu); }
            GUILayout.Label("You enter wearing what you wore at the end of your last match (first time: a one-handed sword). Change it inside the fortress or your safe zone: I opens the gear screen.", small);
            GUILayout.Label("simulated network (server side)");
            tier = Choice(new[] { "none", "T1 20ms", "T2 80ms 0.5%", "T3 150ms 1%" }, new[] { (int)Proto.TierNone, 0, 1, 2 }, tier);
            tier = Choice(new[] { "T4 250ms 3%", "T5 400ms 5%" }, new[] { 3, 4 }, tier);
            GUILayout.Label("transport");
            bool rtcSupported = NetSocket.RtcSupported; // 取到变量里再判断：它是按平台定的编译期常量，直接写在条件里另一支会被报“执行不到”
            if (rtcSupported) wantRtc = Choice(new[] { "websocket only", "websocket + unreliable channel" }, new[] { 0, 1 }, wantRtc ? 1 : 0) == 1;
            else GUILayout.Label("websocket only (the unreliable channel exists in the web build)", small);
            GUILayout.Label("controls");
            touchUi = Choice(new[] { "keyboard + mouse", "touch" }, new[] { 0, 1 }, touchUi ? 1 : 0) == 1;
            GUILayout.Space(8);
            GUILayout.Label("PC: WASD move, mouse aim, left click light attack, right click heavy, Space jump (flight level 10: hold Space to fly up, also out of a dive), Left Shift dodge, F secondary weapon, 1/2/3 use a carried element on the main weapon (4/5/6 on the secondary, 7/8/9 drop it for a teammate), E take off, Q land (flight level 10 only), V switch view (top-down, third person, first person), Tab scoreboard.\nTouch: left half moves, right half aims and fires, buttons for dodge and heavy.", small);
            if (lastSaved.Length > 0) GUILayout.Label(lastSaved, small);
            GUILayout.EndScrollView();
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
            if (transit != null) { TransitOverlay(w, h); return; }   // 通道里不画对局的界面
            if (enteringBuilding >= 0) { CineOverlay(w, h); return; }   // 在外面那栋建筑的墙上播闯入镜头的前半段：也不画对局的界面
            CineOverlay(w, h);
            DrawEntrancePies(w, h);
            DrawBuildBars(w, h);   // 在建的建筑头顶的读条（STN-R72）
            topColumnBottom = 12f;   // 顶部正中那一块：PvE 的界面画的时候再记下它的下沿（P0cApp.HudFort.cs）
            TradeHud(w, h);        // 面对面交易（STN-R72.4）
            AssemblyHud(w, h);     // 蓝图试验场的拼装台（STN-R61、R86）
            LayGui(w, h);          // 车翻倒了：推一把、按方向键爬起来的按钮和提示（STN-R96.3、R99.2、R102.3，P0cApp.Lay.cs）
            DrawColumnChoice(w, h);   // 游历时站在光柱图案里：选进堡垒内部还是渗透（ARC-R425）
            int hz = c.Rules.TickHz;
            if (CloseView)
            {
                // 准星
                GUI.DrawTexture(new Rect(w * 0.5f - 1f, h * 0.5f - 9f, 2f, 18f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(w * 0.5f - 9f, h * 0.5f - 1f, 18f, 2f), Texture2D.whiteTexture);
            }
            // 画在角色身边的几样（聚焦、蓄力条、势能格、硬直）跟着角色在屏幕上的位置走：平时角色在屏幕中央；指挥机器人时拖动了地图（camPan），角色就不在中央了
            float pcx = w * 0.5f, pcy = h * 0.5f;
            if (c.Entity >= 0 && cam != null && camPan != Vector3.zero)
            {
                Vector3 self = SelfRenderPos();
                Vector3 a = cam.WorldToScreenPoint(view.ToWorld(self)), b = cam.WorldToScreenPoint(view.ToWorld(self + camPan));
                float gs = Mathf.Max(1f, Screen.height / 720f);
                pcx += (a.x - b.x) / gs; pcy -= (a.y - b.y) / gs;
            }
            if (c.Entity >= 0 && c.Rules.Weapons[c.Rules.UnitDefAt(c.Unit).Weapon].FocusSec > 0f)
                GUI.Label(new Rect(pcx - 60f, pcy + 40f, 160f, 22f), "focus " + Mathf.RoundToInt(c.Focus01 * 100f) + "%", small);
            DrawEnemyBubbles(w, h, Mathf.Max(1f, Screen.height / 720f));
            if (Event.current.type == EventType.Repaint) PlayerNames();   // 玩家头顶的昵称（P0cApp.Names.cs）：先画，面板都压在它上面
            bool pve = c.Pve.Seen; // PvE 对局有自己的一套信息界面（HudPve）：下面八角笼的状态条、回合标题、消息列表在这时不画
            // 底部的护盾条与那排格子所有玩法共用一套（用户 2026-12-11 21:31：“请把所有PVE和PVP模式的UI都更新”）：八角笼原来左下角的三条不再画
            if (pve) HudPve(w, h);
            else if (c.Rules != null) { ClayStyles(); HudBar(w, h); }
            if (c.Rules != null && c.Rules.Growth.Enabled) { ClayStyles(); StatusRow(w, h); GearUi(w, h); }
            if (c.Entity >= 0 && c.Alive)
            {
                var hw = c.Rules.Weapons[c.Rules.UnitDefAt(c.Unit).Weapon];
                if (hw.ChargeMaxSec > 0f && c.Predicted.ChargeTicks > 0)
                {
                    // 蓄力条：蓄满变金色，此时松开命中会造成硬直
                    float c01 = Mathf.Clamp01(c.Predicted.ChargeTicks / (hw.ChargeMaxSec * hz));
                    var old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(pcx - 61f, pcy + 43f, 122f, 10f), Texture2D.whiteTexture);
                    GUI.color = c01 >= 1f ? new Color(1f, 0.82f, 0.2f) : Color.white; GUI.DrawTexture(new Rect(pcx - 60f, pcy + 44f, 120f * c01, 8f), Texture2D.whiteTexture);
                    GUI.color = old;
                }
                if (hw.Momentum)
                {
                    // 势能：三个小格，攒到几层亮几格（GDD-02-R002）；刚放出终结技时闪一下字
                    var old2 = GUI.color;
                    for (int k = 0; k < c.Rules.MomentumMax; k++)
                    {
                        GUI.color = k < c.Predicted.Momentum ? new Color(1f, 0.82f, 0.2f) : new Color(0f, 0f, 0f, 0.5f);
                        GUI.DrawTexture(new Rect(pcx - 32f + k * 22f, pcy + 26f, 18f, 8f), Texture2D.whiteTexture);
                    }
                    GUI.color = old2;
                    if (finisherTimer > 0f) GUI.Label(new Rect(pcx - 60f, pcy - 60f, 200f, 22f), "FINISHER x" + finisherLayers, small);
                }
                if (c.Predicted.StaggerLeft > 0) GUI.Label(new Rect(pcx - 60f, pcy + 60f, 160f, 22f), "STAGGERED", small);
            }
            if (!touchUi && !pve) GUI.Label(new Rect(w - 250, h - 26, 240, 22), "view: " + (viewMode == 0 ? (BoxView ? "MOBA" : "top-down") : viewMode == 1 ? "third person" : "first person") + "  (V to switch)", small);
            // 顶部：回合与地形
            string top = "round " + c.RoundIndex + "   " + Clock(c.RoundTicksLeft / hz);
            if (InStation && !InStationCage && !StationSpectating) top = StationTop();   // 空间站：不在笼子里、不在场边，写自己在哪一间房（V0.27.5）
            else if (c.Terrain != null && c.Terrain.Course != null) top = InnerTop(c);   // 内部关卡没有回合：关卡名和用时（ARC-R191）
            else if (CameByShip && !c.Rules.Pve.Active) top = VisitTop();   // 游历产区：没有回合，写在哪个产区（Unity 查看 r545：原来写着不走的“round 1 0:00”）
            else if (c.TerrainTicksLeft >= 0)
            {
                int ts = c.TerrainTicksLeft / hz;
                top += ts <= 30 ? "      TERRAIN CHANGES IN " + ts + " s" : "      terrain " + Clock(ts);
            }
            // 顶部居中的黏土面板（UI-05）
            if (!pve)
            {
                ClayStyles();
                var tr = new Rect(w * 0.5f - 230f, 12f, 460f, 34f);
                Panel(tr); GUI.Label(tr, top, inkCentre);
            }
            if (Event.current.type == EventType.Repaint) PlateNumbers(w, h);
            // 内部关卡通关以后（ARC-R188）：一直提示已通关，可以接着玩（等后面的人也到终点），想走就点这里离开
            if (InnerAlarmOn)
            {
                ClayStyles();
                var cr = new Rect(w * 0.5f - 230f, 52f, 460f, 34f);
                Panel(cr);
                GUI.Label(new Rect(cr.x + 10f, cr.y, cr.width - 140f, cr.height), T("LEVEL CLEARED by " + Name(c.InnerClearedBy) + ". Keep playing, or", "已通关（" + Name(c.InnerClearedBy) + "）。可以接着玩，或者"), ink);
                // 和装备界面的格子同一种画法（黏土面板 + 字 + 透明按钮）：GUI.Button 自带的字体在网页版里没有中文，字会是空的（2026-12-13 网页版里看到）
                var lr = new Rect(cr.xMax - 128f, cr.y + 4f, 118f, 26f);
                Panel(lr, lr.Contains(Event.current.mousePosition) ? ClayAmber : Color.white); GUI.Label(lr, T("leave level", "离开关卡"), inkCentre);
                if (GUI.Button(lr, GUIContent.none, GUIStyle.none) && cine == null) { ExitStart(); return; }   // 破墙离开（ARC-R196）：播完撤离的镜头再走
                // 自己到过终点、这是大厅里选进来的玩家关卡、还没点过：可以点赞（ARC-R16a、R192）
                if (playingLevel != null && innerMyTime >= 0f && likedLevel != playingLevel)
                {
                    var kr = new Rect(cr.xMax + 8f, cr.y + 4f, 80f, 26f);
                    Panel(kr, kr.Contains(Event.current.mousePosition) ? ClayAmber : Color.white); GUI.Label(kr, T("like", "点赞"), inkCentre);
                    if (GUI.Button(kr, GUIContent.none, GUIStyle.none)) StartCoroutine(LikeLevel(playingLevel));
                }
            }

            // 左下：自己的状态
            if (c.Entity >= 0)
            {
                bool sweptNow = false;
                for (int k = 0; k < carried.Count; k++) sweptNow |= carried[k].Self;
                // 指挥室被毁：守方不能复活（ARC-R352）
                bool noRespawn = c.Terrain != null && c.Terrain.HasCommandRoom && !c.Terrain.CommandRoomOpen && c.Faction == c.Rules.Pve.Defenders && !c.Rules.Pve.Pvp;   // 产区 PvP 里指挥室被毁也能复活（TPL-R82）
                if (!c.Alive) GUI.Label(new Rect(w * 0.5f - 160, h * 0.4f, 320, 30), sweptNow ? T("swept away...", "被卷走了……") : noRespawn ? T("command room destroyed: no respawn", "指挥室被毁：不能复活") : "respawn in " + (c.RespawnTicks / hz + 1) + " s", big);
                if (c.Predicted.SafeLeft > 0 && !ZonePvpOver) GUI.Label(new Rect(14, h - 160f, 520, 24), T("protected " + (c.Predicted.SafeLeft / hz + 1) + " s (ends when you attack or leave)", "无敌 " + (c.Predicted.SafeLeft / hz + 1) + " 秒（按攻击或离开就没了）"), small);
                // 屋里的提示接在顶部正中那一块（和下面那排按钮）下面，不比那一列宽、能折行（Unity 查看 r564：原来固定在 96，和兑换、拆除按钮叠在一起）
                float cw = TopColumnW(w), cy = Mathf.Max(96f, topColumnBottom + 4f + (BuildButtonsShown ? 38f : 0f));
                if (InCommandRoom)
                {
                    bool wrap = small.wordWrap; small.wordWrap = true;
                    GUI.Label(new Rect(w * 0.5f - cw * 0.5f, cy, cw, 40f), T("command room: safe in here, walking only. Go out through the door (first time out after spawning: 30 s protected)", "指挥室：屋里安全，只能走路。从大门出去（出生、复活后第一次出去有 30 秒无敌）"), small);
                    string here = CommandHint();
                    if (here != null) GUI.Label(new Rect(w * 0.5f - cw * 0.5f, cy + 40f, cw, 40f), here, small);
                    small.wordWrap = wrap;
                }
                else if (IndoorRoom >= 0) GUI.Label(new Rect(w * 0.5f - cw * 0.5f, cy, cw, 24), T("inside a facility: safe in here, walking only. Go out through the door", "设施室内：屋里安全，只能走路。从大门出去"), small);
                if (hitFlash > 0f) { var col = GUI.color; GUI.color = new Color(1, 0.2f, 0.2f, hitFlash * 1.6f); GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture); GUI.color = col; }
            }
            else if (!innerJoinPending)   // 内部关卡还在播闯入的镜头：不显示“观战中”
            {
                ClayStyles();
                Panel(new Rect(8f, h - 78f, 520f, 74f));
                GUI.Label(new Rect(18, h - 72, 500, 26), c.RemovedReason != 0 ? "You held the gold edge two rounds in a row and were sent out." : c.Rejected != 0 ? c.RejectText : (c.Full ? "Arena is full: watching." : "Watching."), inkBold);
                var er = new Rect(18f, h - 44f, 160f, 32f);
                Panel(er, new Color(0.75f, 0.95f, 0.78f)); GUI.Label(er, T("enter arena", "进场"), inkCentre);
                if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && er.Contains(Event.current.mousePosition)) { Event.current.Use(); int n = c.WriteJoin(sendBuf, side == Proto.SideSpectator ? Proto.SideAuto : side); NetSend(sendBuf, n); }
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
                + "K " + m.Kills + "  D " + m.Deaths
                // 自己在场地里的位置和朝向（调试用，用户 2026-12-17 22:12 同意加）：在 Unity 里照着算好的坐标走过去测
                + (c.Entity >= 0 ? "\npos " + c.Predicted.Pos.X.ToString("F0") + ", " + c.Predicted.Pos.Z.ToString("F0") + "  room " + c.Predicted.Room + "  facing " + (c.Predicted.Facing * Mathf.Rad2Deg).ToString("F0") : "");
            // PvE 里右上角是战果面板：联网数据按住 Tab 才显示，按钮挪到面板下面
            float ny = pve ? 132f : 6f;
            if (!pve || showScore) GUI.Label(new Rect(w - 250, ny, 244, 150), net, small);
            float by = pve ? 100f : 136f;
            // 装备界面开着的时候不画这两个按钮：它们正好压在仓库的页签上，会把点击吃掉
            if (!gearOpen && GUI.Button(new Rect(w - 250, by, 116, 26), "save stats")) SaveStats();
            if (!gearOpen && !InStation && !CameByShip && GUI.Button(new Rect(w - 128, by, 116, 26), "leave")) { LeaveMatch(); return; }   // 空间站里要走到机库上运输船才能离开（STN-R06）
            if (InStation && StationPanels(w, h)) return;
            ZoneShipHud(w, h);   // 产区里：走到运输船边、站在指挥室里的提示（STN-R35、R37）
            ParkingHud(w, h);    // 载具车间门口的停车场（TPL-R44）
            if (core.Rules == null) return;   // 刚在船上选了“回空间站”：这一局已经断开（Unity 查看 r545：下面的造车按钮拿空规则报错）
            // 驾驶室：变形、闪避、近战、远程是护盾条下面载具自己的格子（VehicleSlots，ARC-R291）；断电的提示叠在护盾条上面
            if (Driving && core.Predicted.NoPower) GUI.Label(new Rect(w * 0.5f - 200f, h - 262f, 400f, 28f), "NO POWER: the fortress has no power left for this vehicle", big);   // 断电（ARC-R274）：开不动，浮空的落地
            if (!gearOpen && Simulation.VehicleSlotCount(core.Rules) > 0 && !ZonePvpMatch /* 产区 PvP 里不能新造车（TPL-R80 第 5 条） */ && GUI.Button(new Rect(w - 250, by + 30, 238, 26), vehPanel ? "close vehicles [N]" : "build a vehicle [N]")) VehPanelToggle();   // 对局里造载具（ARC-R250）
            VehiclePanel(w, h);
            BuildHud(w, h);   // 当场建造（TPL-R15）：船边的兑换面板、放置时的提示
            if (lastSaved.Length > 0 && !pve && Time.unscaledTime < lastSavedUntil) GUI.Label(new Rect(w - 250, 164, 244, 22), lastSaved, small);   // 只留几秒（Unity 查看 r545：一直留着，回空间站还在）

            // 击杀信息
            if (!pve && feed.Count > 0)
            {
                ClayStyles();
                Panel(new Rect(8f, 12f, 420f, 12f + feed.Count * 20f));
                for (int i = 0; i < feed.Count; i++) GUI.Label(new Rect(18, 18f + i * 20, 400, 22), feed[i], ink);
            }

            if (showScore || touchUi) Scoreboard(w, h);
            CommandHud(w, h, Mathf.Max(1f, Screen.height / 720f));
            if (touchUi) TouchButtons(w, h);
            if (accountPanel) AccountPanel(w, h);   // 账号面板（P0cApp.Account.cs）
            if (friendsPanel) FriendsPanel(w, h);   // 好友面板（P0cApp.Friends.cs）
            ScreenKeys();   // 互动键、背包键、账号键：三种操作方式都有（TPL-R171，P0cApp.Interact.cs）
        }

        /// <summary>计分牌上的字：每一方、每个人的累计击杀、死亡、本回合击杀、金边（ARE-08）。按 Tab 的面板和空间站大厅里的大屏用同一段。</summary>
        string ScoreText()
        {
            var sb = new StringBuilder("        K   D   round\n");
            int teams = 2, first = InStation ? StationLayout.Red : 0;   // 空间站里红蓝是 1、2 号阵营（0 号是访客，不上计分牌）
            for (int id = 0; id < core.EntityCount; id++) { RemoteEntity te; if (core.GetRemote(id, clockMs, out te) && te.Kind == EntityKind.Player && te.Faction - first >= 2) teams = 4; }
            for (int f = 0; f < teams; f++)
            {
                sb.Append(f == 0 ? "RED\n" : f == 1 ? "BLUE\n" : f == 2 ? "YELLOW\n" : "GREEN\n");
                for (int id = 0; id < core.EntityCount; id++)
                {
                    RemoteEntity e;
                    if (!core.GetRemote(id, clockMs, out e) || e.Kind != EntityKind.Player || e.Faction != f + first) continue;
                    sb.Append("  ").Append((id == core.Entity ? "you" : "#" + id).PadRight(5)).Append(e.Kills.ToString().PadLeft(3)).Append(e.Deaths.ToString().PadLeft(4))
                      .Append(e.RoundKills.ToString().PadLeft(6)).Append(e.Golden ? "  GOLD" : "").Append(e.Alive ? "" : "  (dead)").Append('\n');
                }
            }
            return sb.ToString();
        }

        void Scoreboard(float w, float h)
        {
            float x = touchUi ? w - 250 : w * 0.5f - 170, y = touchUi ? 160 : 60;
            string text = ScoreText();
            GUI.Box(new Rect(x, y, 240, 230), "");
            GUI.Label(new Rect(x + 8, y + 4, 230, 226), text, small);
        }

        void TouchButtons(float w, float h)
        {
            float scale = Mathf.Max(1f, Screen.height / 720f);
            Rect d = DodgeRect, hv = HeavyRect;
            GUI.Box(new Rect(d.x / scale, (Screen.height - d.yMax) / scale, d.width / scale, d.height / scale), "DODGE");
            GUI.Box(new Rect(hv.x / scale, (Screen.height - hv.yMax) / scale, hv.width / scale, hv.height / scale), "HEAVY");
            if (core.Rules != null && core.Rules.Growth.Enabled)
            {
                Rect sc = SecondaryRect;
                GUI.Box(new Rect(sc.x / scale, (Screen.height - sc.yMax) / scale, sc.width / scale, sc.height / scale), "2ND");
                Rect fr = FlaskRect;
                GUI.Box(new Rect(fr.x / scale, (Screen.height - fr.yMax) / scale, fr.width / scale, fr.height / scale), "FLASK");
            }
        }

        static string Clock(int sec) { return (sec / 60) + ":" + (sec % 60).ToString("00"); }
    }
}
